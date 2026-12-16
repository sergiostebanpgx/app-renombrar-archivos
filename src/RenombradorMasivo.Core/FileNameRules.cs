using System.Globalization;
using System.Text;

namespace RenombradorMasivo.Core;

/// <summary>Reglas de Windows para nombres de archivo y utilidades de extensiones.</summary>
public static class FileNameRules
{
    /// <summary>Longitud máxima de un nombre de archivo en NTFS.</summary>
    public const int MaxNameLength = 255;

    /// <summary>
    /// Longitud máxima de ruta compatible con el Explorador y la mayoría de programas (MAX_PATH - 1).
    /// Se usa como límite conservador para no crear archivos que luego otros programas no puedan abrir.
    /// </summary>
    public const int MaxPathLength = 259;

    private const string VisibleInvalidChars = "<>:\"/\\|?*";

    private static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM0", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "COM¹", "COM²", "COM³",
        "LPT0", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9", "LPT¹", "LPT²", "LPT³",
    };

    private static readonly HashSet<string> CommonExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".pdf", ".doc", ".docx", ".docm", ".dot", ".dotx", ".odt", ".rtf", ".txt", ".md",
        ".xls", ".xlsx", ".xlsm", ".xlsb", ".csv", ".ods",
        ".ppt", ".pptx", ".pps", ".ppsx", ".odp",
        ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".tif", ".tiff", ".webp", ".heic", ".svg", ".ico", ".raw", ".cr2", ".nef",
        ".mp3", ".wav", ".ogg", ".m4a", ".flac", ".aac", ".wma",
        ".mp4", ".mov", ".avi", ".mkv", ".wmv", ".webm", ".m4v",
        ".zip", ".rar", ".7z", ".tar", ".gz",
        ".xml", ".json", ".html", ".htm", ".msg", ".eml", ".dwg", ".dxf", ".psd", ".ai", ".eps", ".exe", ".msi",
    };

    public static bool IsInvalidChar(char c) => c < 32 || VisibleInvalidChars.Contains(c);

    /// <summary>
    /// Extensión con punto ("" si no tiene). A diferencia de <see cref="Path.GetExtension(string)"/>
    /// no lanza excepciones con caracteres no válidos y no considera extensión un final con espacios
    /// (p. ej. "Contrato Sr. Pérez" no tiene extensión).
    /// </summary>
    public static string GetExtension(string? name)
    {
        if (string.IsNullOrEmpty(name)) return "";
        int dot = name.LastIndexOf('.');
        if (dot < 0 || dot == name.Length - 1) return "";
        if (name.IndexOf('\\', dot) >= 0 || name.IndexOf('/', dot) >= 0) return "";
        string ext = name[dot..];
        if (ext.Length > 16) return "";
        foreach (char c in ext)
            if (char.IsWhiteSpace(c)) return "";
        return ext;
    }

    public static bool IsCommonExtension(string ext) => CommonExtensions.Contains(ext);

    /// <summary>
    /// Limpia un texto pegado: quita espacios al inicio y final (incluidos los invisibles que deja Excel o la web)
    /// y las comillas envolventes.
    /// </summary>
    public static string CleanInput(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var sb = new StringBuilder(text.Length);
        foreach (char c in text)
        {
            switch (c)
            {
                case '​' or '‌' or '‍' or '‎' or '‏' or '﻿' or '⁠':
                    continue; // caracteres invisibles
                case ' ' or ' ' or ' ':
                    sb.Append(' ');
                    break;
                default:
                    sb.Append(c);
                    break;
            }
        }
        string s = sb.ToString().Trim();
        if (s.Length >= 2 && s[0] == '"' && s[^1] == '"')
            s = s[1..^1].Replace("\"\"", "\"").Trim();
        return s;
    }

    /// <summary>Devuelve un texto legible con los caracteres no permitidos que contiene el nombre (o "").</summary>
    public static string DescribeInvalidChars(string name)
    {
        var found = new List<string>();
        foreach (char c in name)
        {
            if (!IsInvalidChar(c)) continue;
            string label = c switch
            {
                '\t' => "tabulación",
                '\r' or '\n' => "salto de línea",
                < ' ' => "carácter de control",
                _ => c.ToString(),
            };
            if (!found.Contains(label)) found.Add(label);
        }
        return string.Join(" ", found);
    }

    public static bool IsReservedName(string name)
    {
        int dot = name.IndexOf('.');
        string stem = (dot >= 0 ? name[..dot] : name).TrimEnd(' ');
        return ReservedNames.Contains(stem);
    }

    /// <summary>Valida un nombre de archivo completo. Devuelve <see cref="PlanIssue.None"/> si es válido.</summary>
    public static PlanIssue Validate(string name, out string message)
    {
        message = "";
        if (string.IsNullOrWhiteSpace(name))
        {
            message = "El nombre nuevo está vacío.";
            return PlanIssue.EmptyNewName;
        }
        string invalid = DescribeInvalidChars(name);
        if (invalid.Length > 0)
        {
            message = $"Contiene caracteres no permitidos por Windows: {invalid}";
            return PlanIssue.InvalidCharacters;
        }
        if (name is "." or ".." || name.EndsWith(' ') || name.EndsWith('.'))
        {
            message = "Windows no permite nombres que terminen en punto o espacio.";
            return PlanIssue.EndsWithDotOrSpace;
        }
        if (IsReservedName(name))
        {
            message = "Es un nombre reservado por Windows (CON, PRN, AUX, NUL, COM1, LPT1…).";
            return PlanIssue.ReservedName;
        }
        if (name.Length > MaxNameLength)
        {
            message = $"El nombre es demasiado largo ({name.Length} caracteres; máximo {MaxNameLength}).";
            return PlanIssue.NameTooLong;
        }
        return PlanIssue.None;
    }

    /// <summary>Reemplaza caracteres no permitidos y corrige finales/nombres reservados.</summary>
    public static string Sanitize(string stem, char replacement = '_')
    {
        var sb = new StringBuilder(stem.Length);
        foreach (char c in stem) sb.Append(IsInvalidChar(c) ? replacement : c);
        string s = sb.ToString().TrimEnd(' ', '.');
        if (s.Length == 0) s = replacement.ToString();
        if (IsReservedName(s)) s += replacement;
        return s;
    }

    /// <summary>
    /// Quita del final las repeticiones de la extensión indicada: "foto.JPG.jpg" con ".jpg" → "foto".
    /// Si el texto es solo la extensión devuelve "".
    /// </summary>
    public static string StripTrailingExtension(string name, string extension)
    {
        if (extension.Length == 0) return name;
        string s = name;
        while (s.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            s = s[..^extension.Length].TrimEnd(' ');
        return s;
    }

    /// <summary>Clave de comparación: normalización Unicode NFC (Excel/macOS pueden usar NFD).</summary>
    public static string ComparisonKey(string s)
    {
        try { return s.Normalize(NormalizationForm.FormC); }
        catch (ArgumentException) { return s; }
    }
}

public static class PathUtil
{
    public static string NormalizeFolder(string folder)
    {
        string full = Path.GetFullPath(folder);
        string? root = Path.GetPathRoot(full);
        if (!string.Equals(full, root, StringComparison.OrdinalIgnoreCase))
            full = full.TrimEnd('\\', '/');
        return full;
    }

    public static string GetRelativePath(string root, string path)
    {
        if (string.IsNullOrEmpty(root)) return path;
        if (string.Equals(path.TrimEnd('\\'), root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return "";
        string prefix = root.EndsWith('\\') ? root : root + "\\";
        return path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? path[prefix.Length..] : path;
    }

    /// <summary>Combina sin validar caracteres (los nombres se validan aparte).</summary>
    public static string Combine(string directory, string name) =>
        directory.EndsWith('\\') ? directory + name : directory + "\\" + name;

    public static string FileNameOf(string path)
    {
        int i = path.LastIndexOf('\\');
        return i >= 0 ? path[(i + 1)..] : path;
    }

    public static string DirectoryOf(string path)
    {
        int i = path.LastIndexOf('\\');
        if (i < 0) return "";
        return i == 2 && path.Length > 1 && path[1] == ':' ? path[..3] : path[..i];
    }

    public static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    public static bool Exists(string path) => File.Exists(path) || Directory.Exists(path);
}

/// <summary>Orden "natural" como el del Explorador: Documento_2 antes que Documento_10.</summary>
public sealed class NaturalStringComparer : IComparer<string>
{
    public static readonly NaturalStringComparer Instance = new();
    private readonly CompareInfo _compare = CultureInfo.CurrentCulture.CompareInfo;

    private static bool IsDigit(char c) => c is >= '0' and <= '9';

    public int Compare(string? x, string? y)
    {
        if (ReferenceEquals(x, y)) return 0;
        if (x is null) return -1;
        if (y is null) return 1;
        int i = 0, j = 0;
        while (i < x.Length && j < y.Length)
        {
            if (IsDigit(x[i]) && IsDigit(y[j]))
            {
                int si = i, sj = j;
                while (si < x.Length && x[si] == '0') si++;
                while (sj < y.Length && y[sj] == '0') sj++;
                int ei = si, ej = sj;
                while (ei < x.Length && IsDigit(x[ei])) ei++;
                while (ej < y.Length && IsDigit(y[ej])) ej++;
                int lx = ei - si, ly = ej - sj;
                if (lx != ly) return lx < ly ? -1 : 1;
                for (int k = 0; k < lx; k++)
                    if (x[si + k] != y[sj + k]) return x[si + k] < y[sj + k] ? -1 : 1;
                i = ei;
                j = ej;
            }
            else
            {
                int ei = i, ej = j;
                while (ei < x.Length && !IsDigit(x[ei])) ei++;
                while (ej < y.Length && !IsDigit(y[ej])) ej++;
                int c = _compare.Compare(x, i, ei - i, y, j, ej - j, CompareOptions.IgnoreCase);
                if (c != 0) return c;
                i = ei;
                j = ej;
            }
        }
        if (i < x.Length) return 1;
        if (j < y.Length) return -1;
        return string.CompareOrdinal(x, y);
    }
}
