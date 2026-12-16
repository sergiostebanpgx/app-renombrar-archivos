using System.Text;
using RenombradorMasivo.Core;

namespace RenombradorMasivo.Tests;

public class ParsingTests
{
    [Fact]
    public void ParseLines_RemovesOnlyTrailingEmptyLines_KeepsMiddleBlanks()
    {
        var lines = TextTable.ParseLines("A\r\n\r\nC\r\n\r\n");
        Assert.Equal(["A", "", "C"], lines);
    }

    [Fact]
    public void ParseLines_HandlesMixedLineEndings()
    {
        Assert.Equal(["a", "b", "c", "d"], TextTable.ParseLines("a\nb\rc\r\nd"));
    }

    [Fact]
    public void Parse_ExcelClipboard_TwoColumnsWithQuotes()
    {
        string text = "Documento_001.pdf\tMATRICULA_JUAN\r\n\"Nombre \"\"raro\"\".pdf\"\tX\r\nDoc3.pdf\t\r\n";
        var rows = TextTable.Parse(text);
        Assert.Equal(3, rows.Count);
        Assert.Equal(["Documento_001.pdf", "MATRICULA_JUAN"], rows[0]);
        Assert.Equal("Nombre \"raro\".pdf", rows[1][0]);
        Assert.Equal(["Doc3.pdf", ""], rows[2]);
    }

    [Theory]
    [InlineData("a;b;c", ';')]
    [InlineData("a,b", ',')]
    [InlineData("a\tb", '\t')]
    [InlineData("\"x;y\",b", ',')]
    public void DetectDelimiter(string line, char expected) => Assert.Equal(expected, TextTable.DetectDelimiter(line));

    [Fact]
    public void NameTable_DetectsHeaderInAnyOrder_AndKeepsSpreadsheetRowNumbers()
    {
        var rows = new List<string[]>
        {
            new[] { "Nuevo nombre", "Nombre original" },
            new[] { "ANA", "Documento_002.pdf" },
            new[] { "", "" },
            new[] { "JUAN", "Documento_001.pdf" },
        };
        var pairs = NameTable.FromRows(rows);
        Assert.Equal(2, pairs.Count);
        Assert.Equal(("Documento_002.pdf", "ANA", 2), (pairs[0].OriginalText, pairs[0].NewText, pairs[0].Row));
        Assert.Equal(("Documento_001.pdf", "JUAN", 4), (pairs[1].OriginalText, pairs[1].NewText, pairs[1].Row));
    }

    [Fact]
    public void NameTable_FirstRowOfFileNamesIsNotTreatedAsHeader()
    {
        var pairs = NameTable.FromRows([["actualizacion.pdf", "nuevo.pdf"], ["b.pdf", "c"]]);
        Assert.Equal(2, pairs.Count);
        Assert.Equal("actualizacion.pdf", pairs[0].OriginalText);
    }

    [Fact]
    public void Csv_ReadsWindows1252AndUtf8()
    {
        using var t = new TestFolder();
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        string ansi = Path.Combine(t.Root, "ansi.csv");
        File.WriteAllText(ansi, "Nombre original;Nuevo nombre\r\nPeña.pdf;Muñoz Ávila\r\n", Encoding.GetEncoding(1252));
        var a = NameTable.LoadFile(ansi);
        Assert.Equal(("Peña.pdf", "Muñoz Ávila"), (a[0].OriginalText, a[0].NewText));

        string utf = Path.Combine(t.Root, "utf.csv");
        CsvFile.Write(utf, [["Nombre original", "Nuevo nombre"], ["Peña.pdf", "Muñoz; Ávila"]], ';');
        var u = NameTable.LoadFile(utf);
        Assert.Equal(("Peña.pdf", "Muñoz; Ávila"), (u[0].OriginalText, u[0].NewText));
    }

    [Fact]
    public void Xlsx_WriteThenRead_RoundTrip()
    {
        using var t = new TestFolder();
        string path = Path.Combine(t.Root, "lista.xlsx");
        var rows = Enumerable.Range(1, 500).Select(i => new[] { $"Documento_{i:D3}.pdf", $"MATRÍCULA_{i} ñ" }).ToList();
        XlsxFile.Write(path, "Lista", ["Nombre original", "Nuevo nombre"], rows);
        var pairs = NameTable.LoadFile(path);
        Assert.Equal(500, pairs.Count);
        Assert.Equal("Documento_001.pdf", pairs[0].OriginalText);
        Assert.Equal("MATRÍCULA_500 ñ", pairs[499].NewText);
        Assert.Equal(501, pairs[499].Row);
    }

    [Fact]
    public void Xlsx_RejectsOldXlsWithClearMessage()
    {
        using var t = new TestFolder();
        string path = Path.Combine(t.Root, "viejo.xls");
        File.WriteAllText(path, "x");
        var ex = Assert.Throws<InvalidDataException>(() => NameTable.LoadFile(path));
        Assert.Contains(".xlsx", ex.Message);
    }
}

public class RulesTests
{
    [Theory]
    [InlineData("informe.pdf", ".pdf")]
    [InlineData("foto.tar.gz", ".gz")]
    [InlineData("sin extension", "")]
    [InlineData("Contrato Sr. Pérez", "")]
    [InlineData("termina.", "")]
    public void GetExtension(string name, string expected) => Assert.Equal(expected, FileNameRules.GetExtension(name));

    [Theory]
    [InlineData("bueno.pdf", PlanIssue.None)]
    [InlineData("a:b.pdf", PlanIssue.InvalidCharacters)]
    [InlineData("a?b.pdf", PlanIssue.InvalidCharacters)]
    [InlineData("a\tb.pdf", PlanIssue.InvalidCharacters)]
    [InlineData("CON.pdf", PlanIssue.ReservedName)]
    [InlineData("lpt1", PlanIssue.ReservedName)]
    [InlineData("termina.", PlanIssue.EndsWithDotOrSpace)]
    [InlineData("termina ", PlanIssue.EndsWithDotOrSpace)]
    [InlineData("", PlanIssue.EmptyNewName)]
    public void Validate(string name, PlanIssue expected) => Assert.Equal(expected, FileNameRules.Validate(name, out _));

    [Fact]
    public void Validate_TooLong() => Assert.Equal(PlanIssue.NameTooLong, FileNameRules.Validate(new string('a', 256), out _));

    [Fact]
    public void CleanInput_RemovesInvisibleCharactersAndQuotes()
    {
        Assert.Equal("MATRICULA JUAN", FileNameRules.CleanInput(" \"MATRICULA JUAN\"​ \r"));
    }

    [Fact]
    public void StripTrailingExtension_RemovesRepeatedCopies()
    {
        Assert.Equal("foto", FileNameRules.StripTrailingExtension("foto.JPG.jpg", ".jpg"));
        Assert.Equal("", FileNameRules.StripTrailingExtension(".pdf", ".pdf"));
    }

    [Fact]
    public void NaturalSort_LikeExplorer()
    {
        var list = new List<string> { "Doc_10.pdf", "Doc_2.pdf", "doc_1.pdf", "Doc_002b.pdf" };
        list.Sort(NaturalStringComparer.Instance);
        Assert.Equal(["doc_1.pdf", "Doc_2.pdf", "Doc_002b.pdf", "Doc_10.pdf"], list);
    }
}
