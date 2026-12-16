using RenombradorMasivo.Core;

namespace RenombradorMasivo.Tests;

/// <summary>
/// Carpeta temporal de prueba. Cada archivo creado contiene como texto su propio nombre original,
/// así después de renombrar se puede comprobar que cada nombre nuevo quedó en el archivo correcto.
/// </summary>
public sealed class TestFolder : IDisposable
{
    public TestFolder()
    {
        Root = Path.Combine(Path.GetTempPath(), "RenombradorTests", Guid.NewGuid().ToString("N")[..10]);
        Directory.CreateDirectory(Root);
        Journals = Path.Combine(Root, "_registros");
        Files = Path.Combine(Root, "archivos");
        Directory.CreateDirectory(Files);
    }

    public string Root { get; }
    public string Files { get; }
    public string Journals { get; }

    public string Create(string name, string? content = null)
    {
        string path = Path.Combine(Files, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content ?? name);
        return path;
    }

    public string Read(string name) => File.ReadAllText(Path.Combine(Files, name));

    public bool Exists(string name) => File.Exists(Path.Combine(Files, name));

    public string[] Names() => Directory.GetFiles(Files).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal).ToArray()!;

    public ScanResult Scan(bool subfolders = false) => FileScanner.Scan(Files, new ScanOptions { IncludeSubfolders = subfolders });

    public RenameExecutor Executor() => new(Journals);

    public void Dispose()
    {
        try { Directory.Delete(Root, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
