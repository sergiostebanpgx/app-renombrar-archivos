using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace RenombradorMasivo.Core;

/// <summary>Lectura de texto pegado (listas y tablas copiadas de Excel).</summary>
public static class TextTable
{
    /// <summary>
    /// Divide un texto en líneas. Conserva las líneas vacías intermedias (para no desplazar posiciones)
    /// y elimina solo las vacías del final (Excel agrega un salto de línea al copiar).
    /// </summary>
    public static List<string> ParseLines(string? text)
    {
        var lines = new List<string>();
        if (string.IsNullOrEmpty(text)) return lines;
        int start = 0;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c != '\r' && c != '\n') continue;
            lines.Add(text[start..i]);
            if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
            start = i + 1;
        }
        lines.Add(text[start..]);
        while (lines.Count > 0 && string.IsNullOrWhiteSpace(lines[^1])) lines.RemoveAt(lines.Count - 1);
        return lines;
    }

    /// <summary>Divide texto delimitado (tabulaciones de Excel, CSV) respetando las comillas.</summary>
    public static List<string[]> Parse(string? text, char delimiter = '\t')
    {
        var rows = new List<string[]>();
        if (string.IsNullOrEmpty(text)) return rows;
        var row = new List<string>();
        var cell = new StringBuilder();
        bool quoted = false, cellStarted = false;

        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (quoted)
            {
                if (c == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; }
                    else quoted = false;
                }
                else cell.Append(c);
                continue;
            }

            if (c == '"' && !cellStarted && cell.Length == 0)
            {
                quoted = true;
                cellStarted = true;
            }
            else if (c == delimiter)
            {
                row.Add(cell.ToString());
                cell.Clear();
                cellStarted = false;
            }
            else if (c == '\r' || c == '\n')
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                row.Add(cell.ToString());
                rows.Add([.. row]);
                row.Clear();
                cell.Clear();
                cellStarted = false;
            }
            else
            {
                cell.Append(c);
                cellStarted = true;
            }
        }
        if (cellStarted || cell.Length > 0 || row.Count > 0)
        {
            row.Add(cell.ToString());
            rows.Add([.. row]);
        }
        while (rows.Count > 0 && rows[^1].All(string.IsNullOrWhiteSpace)) rows.RemoveAt(rows.Count - 1);
        return rows;
    }

    /// <summary>Detecta el separador de un CSV mirando la primera línea (fuera de comillas).</summary>
    public static char DetectDelimiter(string text)
    {
        int semicolons = 0, commas = 0, tabs = 0;
        bool quoted = false;
        foreach (char c in text)
        {
            if (c == '"') quoted = !quoted;
            else if (!quoted)
            {
                if (c is '\r' or '\n') break;
                if (c == ';') semicolons++;
                else if (c == ',') commas++;
                else if (c == '\t') tabs++;
            }
        }
        if (tabs >= semicolons && tabs >= commas && tabs > 0) return '\t';
        if (semicolons >= commas && semicolons > 0) return ';';
        return commas > 0 ? ',' : ';';
    }
}

/// <summary>Lectura y escritura de CSV compatibles con Excel en español.</summary>
public static class CsvFile
{
    static CsvFile() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public static List<string[]> Read(string path)
    {
        string text = DecodeText(FileUtil.ReadAllBytesShared(path));
        return TextTable.Parse(text, TextTable.DetectDelimiter(text));
    }

    /// <summary>Detecta UTF-8/UTF-16 (con o sin BOM) y si no, usa Windows-1252 (CSV de Excel en español).</summary>
    public static string DecodeText(byte[] bytes)
    {
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
        try
        {
            return new UTF8Encoding(false, true).GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            return Encoding.GetEncoding(1252).GetString(bytes);
        }
    }

    public static void Write(string path, IEnumerable<string[]> rows, char? delimiter = null)
    {
        char d = delimiter ?? DefaultDelimiter;
        var sb = new StringBuilder();
        foreach (var row in rows)
        {
            for (int i = 0; i < row.Length; i++)
            {
                if (i > 0) sb.Append(d);
                string v = row[i] ?? "";
                bool quote = v.IndexOfAny([d, '"', '\r', '\n']) >= 0 || v.StartsWith(' ') || v.EndsWith(' ');
                sb.Append(quote ? "\"" + v.Replace("\"", "\"\"") + "\"" : v);
            }
            sb.Append("\r\n");
        }
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
    }

    /// <summary>Separador de listas de la configuración regional (";" en español), como espera Excel.</summary>
    public static char DefaultDelimiter
    {
        get
        {
            string s = CultureInfo.CurrentCulture.TextInfo.ListSeparator;
            return string.IsNullOrEmpty(s) ? ';' : s[0];
        }
    }
}

/// <summary>Lector/escritor mínimo de libros .xlsx (primera hoja), sin dependencias externas.</summary>
public static class XlsxFile
{
    private static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace Rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace PkgRel = "http://schemas.openxmlformats.org/package/2006/relationships";

    public static List<string[]> ReadFirstSheet(string path)
    {
        using var stream = new MemoryStream(FileUtil.ReadAllBytesShared(path));
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read);

        var shared = new List<string>();
        var sst = zip.GetEntry("xl/sharedStrings.xml");
        if (sst != null)
        {
            var doc = LoadXml(sst);
            foreach (var si in doc.Root!.Elements(Main + "si"))
                shared.Add(string.Concat(si.Descendants(Main + "t")
                    .Where(t => t.Parent?.Name != Main + "rPh")
                    .Select(t => t.Value)));
        }

        string sheetPath = FindFirstSheetPath(zip);
        var sheetEntry = zip.GetEntry(sheetPath) ?? throw new InvalidDataException("El libro de Excel no contiene hojas.");
        var sheet = LoadXml(sheetEntry);
        var rows = new List<string[]>();
        var sheetData = sheet.Root!.Element(Main + "sheetData");
        if (sheetData == null) return rows;

        int nextRow = 1;
        foreach (var r in sheetData.Elements(Main + "row"))
        {
            int rowNumber = int.TryParse((string?)r.Attribute("r"), out int rn) ? rn : nextRow;
            while (rows.Count < rowNumber - 1) rows.Add([]); // filas vacías omitidas en el XML
            nextRow = rowNumber + 1;

            var cells = new List<string>();
            int nextCol = 0;
            foreach (var c in r.Elements(Main + "c"))
            {
                string? reference = (string?)c.Attribute("r");
                int col = reference != null ? ColumnIndex(reference) : nextCol;
                while (cells.Count < col) cells.Add("");
                cells.Add(CellText(c, shared));
                nextCol = col + 1;
            }
            rows.Add([.. cells]);
        }
        while (rows.Count > 0 && rows[^1].All(string.IsNullOrWhiteSpace)) rows.RemoveAt(rows.Count - 1);
        return rows;
    }

    private static string FindFirstSheetPath(ZipArchive zip)
    {
        var wbEntry = zip.GetEntry("xl/workbook.xml");
        var relsEntry = zip.GetEntry("xl/_rels/workbook.xml.rels");
        if (wbEntry != null && relsEntry != null)
        {
            var wb = LoadXml(wbEntry);
            string? rid = (string?)wb.Root?.Element(Main + "sheets")?.Elements(Main + "sheet").FirstOrDefault()?.Attribute(Rel + "id");
            var rels = LoadXml(relsEntry);
            string? target = rels.Root?.Elements(PkgRel + "Relationship")
                .FirstOrDefault(x => (string?)x.Attribute("Id") == rid)?.Attribute("Target")?.Value;
            if (target != null)
                return target.StartsWith('/') ? target.TrimStart('/') : "xl/" + target;
        }
        return "xl/worksheets/sheet1.xml";
    }

    private static string CellText(XElement c, List<string> shared)
    {
        string type = (string?)c.Attribute("t") ?? "n";
        string? v = c.Element(Main + "v")?.Value;
        switch (type)
        {
            case "s":
                return int.TryParse(v, out int idx) && idx >= 0 && idx < shared.Count ? shared[idx] : "";
            case "inlineStr":
                return string.Concat(c.Element(Main + "is")?.Descendants(Main + "t").Select(t => t.Value) ?? []);
            case "b":
                return v == "1" ? "VERDADERO" : "FALSO";
            case "n":
                if (v != null && decimal.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d))
                    return d.ToString(CultureInfo.InvariantCulture);
                return v ?? "";
            default:
                return v ?? "";
        }
    }

    private static int ColumnIndex(string cellReference)
    {
        int col = 0;
        foreach (char ch in cellReference)
        {
            if (ch is >= 'A' and <= 'Z') col = col * 26 + (ch - 'A' + 1);
            else if (ch is >= 'a' and <= 'z') col = col * 26 + (ch - 'a' + 1);
            else break;
        }
        return Math.Max(0, col - 1);
    }

    private static XDocument LoadXml(ZipArchiveEntry entry)
    {
        using var s = entry.Open();
        return XDocument.Load(s);
    }

    private static string ColumnName(int index)
    {
        string name = "";
        index++;
        while (index > 0)
        {
            int m = (index - 1) % 26;
            name = (char)('A' + m) + name;
            index = (index - 1) / 26;
        }
        return name;
    }

    /// <summary>Escribe un libro con una hoja: encabezado en negrita, fila inmovilizada y autofiltro.</summary>
    public static void Write(string path, string sheetName, IReadOnlyList<string> headers, IEnumerable<string[]> rows, IReadOnlyList<double>? columnWidths = null)
    {
        sheetName = new string(sheetName.Where(ch => "[]:*?/\\".IndexOf(ch) < 0).ToArray());
        if (sheetName.Length == 0) sheetName = "Hoja1";
        if (sheetName.Length > 31) sheetName = sheetName[..31];
        var allRows = rows.ToList();
        string lastCell = ColumnName(headers.Count - 1) + (allRows.Count + 1);

        using var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        using var zip = new ZipArchive(fs, ZipArchiveMode.Create);

        WriteEntry(zip, "[Content_Types].xml",
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
            "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">" +
            "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>" +
            "<Default Extension=\"xml\" ContentType=\"application/xml\"/>" +
            "<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>" +
            "<Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>" +
            "<Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/>" +
            "</Types>");
        WriteEntry(zip, "_rels/.rels",
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
            "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
            "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/>" +
            "</Relationships>");
        WriteEntry(zip, "xl/workbook.xml",
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
            "<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">" +
            $"<sheets><sheet name=\"{SecurityEscape(sheetName)}\" sheetId=\"1\" r:id=\"rId1\"/></sheets>" +
            $"<definedNames><definedName name=\"_xlnm._FilterDatabase\" localSheetId=\"0\" hidden=\"1\">'{SecurityEscape(sheetName.Replace("'", "''"))}'!$A$1:${ColumnName(headers.Count - 1)}${allRows.Count + 1}</definedName></definedNames>" +
            "</workbook>");
        WriteEntry(zip, "xl/_rels/workbook.xml.rels",
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
            "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
            "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet1.xml\"/>" +
            "<Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles\" Target=\"styles.xml\"/>" +
            "</Relationships>");
        WriteEntry(zip, "xl/styles.xml",
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
            "<styleSheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">" +
            "<fonts count=\"2\"><font><sz val=\"11\"/><name val=\"Calibri\"/><family val=\"2\"/></font>" +
            "<font><b/><sz val=\"11\"/><color rgb=\"FFFFFFFF\"/><name val=\"Calibri\"/><family val=\"2\"/></font></fonts>" +
            "<fills count=\"3\"><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"gray125\"/></fill>" +
            "<fill><patternFill patternType=\"solid\"><fgColor rgb=\"FF2563EB\"/><bgColor indexed=\"64\"/></patternFill></fill></fills>" +
            "<borders count=\"1\"><border><left/><right/><top/><bottom/><diagonal/></border></borders>" +
            "<cellStyleXfs count=\"1\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\"/></cellStyleXfs>" +
            "<cellXfs count=\"2\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\"/>" +
            "<xf numFmtId=\"0\" fontId=\"1\" fillId=\"2\" borderId=\"0\" xfId=\"0\" applyFont=\"1\" applyFill=\"1\"/></cellXfs>" +
            "<cellStyles count=\"1\"><cellStyle name=\"Normal\" xfId=\"0\" builtinId=\"0\"/></cellStyles>" +
            "</styleSheet>");

        var sheetEntry = zip.CreateEntry("xl/worksheets/sheet1.xml", CompressionLevel.Optimal);
        using var es = sheetEntry.Open();
        using var w = XmlWriter.Create(es, new XmlWriterSettings { Encoding = new UTF8Encoding(false) });
        string ns = Main.NamespaceName;
        w.WriteStartDocument(true);
        w.WriteStartElement("worksheet", ns);
        w.WriteStartElement("dimension", ns); w.WriteAttributeString("ref", "A1:" + lastCell); w.WriteEndElement();
        w.WriteStartElement("sheetViews", ns);
        w.WriteStartElement("sheetView", ns); w.WriteAttributeString("workbookViewId", "0");
        w.WriteStartElement("pane", ns);
        w.WriteAttributeString("ySplit", "1"); w.WriteAttributeString("topLeftCell", "A2");
        w.WriteAttributeString("activePane", "bottomLeft"); w.WriteAttributeString("state", "frozen");
        w.WriteEndElement(); w.WriteEndElement(); w.WriteEndElement();
        w.WriteStartElement("cols", ns);
        for (int i = 0; i < headers.Count; i++)
        {
            double width = columnWidths != null && i < columnWidths.Count ? columnWidths[i] : 20;
            w.WriteStartElement("col", ns);
            w.WriteAttributeString("min", (i + 1).ToString(CultureInfo.InvariantCulture));
            w.WriteAttributeString("max", (i + 1).ToString(CultureInfo.InvariantCulture));
            w.WriteAttributeString("width", width.ToString(CultureInfo.InvariantCulture));
            w.WriteAttributeString("customWidth", "1");
            w.WriteEndElement();
        }
        w.WriteEndElement();
        w.WriteStartElement("sheetData", ns);
        WriteRow(w, ns, 1, headers, style: 1);
        int rowNumber = 2;
        foreach (var row in allRows) WriteRow(w, ns, rowNumber++, row, style: 0);
        w.WriteEndElement();
        w.WriteStartElement("autoFilter", ns); w.WriteAttributeString("ref", "A1:" + lastCell); w.WriteEndElement();
        w.WriteEndElement();
        w.WriteEndDocument();
    }

    private static void WriteRow(XmlWriter w, string ns, int rowNumber, IReadOnlyList<string> cells, int style)
    {
        w.WriteStartElement("row", ns);
        w.WriteAttributeString("r", rowNumber.ToString(CultureInfo.InvariantCulture));
        for (int i = 0; i < cells.Count; i++)
        {
            string value = XmlSafe(cells[i] ?? "");
            w.WriteStartElement("c", ns);
            w.WriteAttributeString("r", ColumnName(i) + rowNumber.ToString(CultureInfo.InvariantCulture));
            w.WriteAttributeString("t", "inlineStr");
            if (style != 0) w.WriteAttributeString("s", style.ToString(CultureInfo.InvariantCulture));
            w.WriteStartElement("is", ns);
            w.WriteStartElement("t", ns);
            if (value.Length > 0 && (char.IsWhiteSpace(value[0]) || char.IsWhiteSpace(value[^1])))
                w.WriteAttributeString("xml", "space", null, "preserve");
            w.WriteString(value);
            w.WriteEndElement(); w.WriteEndElement(); w.WriteEndElement();
        }
        w.WriteEndElement();
    }

    private static string XmlSafe(string s) => new(s.Where(XmlConvert.IsXmlChar).ToArray());

    private static string SecurityEscape(string s) => System.Security.SecurityElement.Escape(s) ?? s;

    private static void WriteEntry(ZipArchive zip, string name, string content)
    {
        var e = zip.CreateEntry(name, CompressionLevel.Optimal);
        using var s = e.Open();
        var bytes = new UTF8Encoding(false).GetBytes(content);
        s.Write(bytes, 0, bytes.Length);
    }
}

/// <summary>Lee pares "Nombre original / Nuevo nombre" desde Excel, CSV o texto pegado.</summary>
public static class NameTable
{
    public static List<NamePair> LoadFile(string path)
    {
        string ext = Path.GetExtension(path).ToLowerInvariant();
        List<string[]> rows = ext switch
        {
            ".xlsx" or ".xlsm" => XlsxFile.ReadFirstSheet(path),
            ".xls" => throw new InvalidDataException("El formato .xls (Excel 97-2003) no es compatible. Guarde el archivo como .xlsx o .csv."),
            _ => CsvFile.Read(path),
        };
        return FromRows(rows);
    }

    public static List<NamePair> FromClipboardText(string? text) => FromRows(TextTable.Parse(text));

    /// <summary>
    /// Convierte filas en pares. Si la primera fila es un encabezado (p. ej. «Nombre original» / «Nuevo nombre»)
    /// se omite y se usan esas columnas. El número de fila coincide con el de la hoja de cálculo.
    /// </summary>
    public static List<NamePair> FromRows(List<string[]> rows)
    {
        var pairs = new List<NamePair>();
        if (rows.Count == 0) return pairs;
        int originalCol = 0, newCol = 1, first = 0;
        if (TryDetectHeader(rows[0], out int oc, out int nc))
        {
            originalCol = oc;
            newCol = nc;
            first = 1;
        }
        for (int i = first; i < rows.Count; i++)
        {
            var r = rows[i];
            string o = originalCol < r.Length ? r[originalCol] : "";
            string n = newCol < r.Length ? r[newCol] : "";
            if (string.IsNullOrWhiteSpace(o) && string.IsNullOrWhiteSpace(n)) continue;
            pairs.Add(new NamePair(i + 1, o, n));
        }
        return pairs;
    }

    private static bool TryDetectHeader(string[] row, out int originalCol, out int newCol)
    {
        originalCol = newCol = -1;
        for (int i = 0; i < row.Length; i++)
        {
            string h = Simplify(row[i]);
            // Un encabezado es texto corto y no parece un nombre de archivo (evita omitir la primera fila de datos).
            if (h.Length == 0 || h.Length > 40 || FileNameRules.GetExtension(h).Length > 0) continue;
            if (newCol < 0 && (h.Contains("nuevo") || h.Contains("nueva") || h.Contains("new") || h.Contains("destino") || h.Contains("renombrar a")))
                newCol = i;
            else if (originalCol < 0 && (h.Contains("original") || h.Contains("actual") || h.Contains("anterior") || h.Contains("old") || h.Contains("origen") || h == "nombre" || h == "archivo"))
                originalCol = i;
        }
        return originalCol >= 0 && newCol >= 0 && originalCol != newCol;
    }

    private static string Simplify(string s)
    {
        var normalized = s.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        return new string(normalized.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray());
    }
}

internal static class FileUtil
{
    /// <summary>Lee un archivo aunque esté abierto en Excel.</summary>
    public static byte[] ReadAllBytesShared(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var ms = new MemoryStream();
        fs.CopyTo(ms);
        return ms.ToArray();
    }
}
