namespace RenombradorMasivo.Core;

public sealed class ScanOptions
{
    public bool IncludeSubfolders { get; set; }
    public bool IncludeHidden { get; set; }
}

/// <summary>Resultado de escanear una carpeta.</summary>
public sealed class ScanResult
{
    // Todos los nombres presentes en cada carpeta (archivos y subcarpetas, incluidos ocultos y filtrados):
    // se usan para detectar choques de nombres sin volver a consultar el disco.
    private readonly Dictionary<string, HashSet<string>> _namesByDirectory = new(StringComparer.OrdinalIgnoreCase);

    public ScanResult(string rootFolder, ScanOptions options)
    {
        RootFolder = rootFolder;
        Options = options;
    }

    public string RootFolder { get; }
    public ScanOptions Options { get; }
    public List<FileEntry> Files { get; } = [];
    public List<string> Warnings { get; } = [];
    public DateTime ScannedAt { get; } = DateTime.Now;

    public void RegisterName(string directory, string name)
    {
        if (!_namesByDirectory.TryGetValue(directory, out var set))
            _namesByDirectory[directory] = set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        set.Add(name);
    }

    /// <summary>¿Existe un archivo o carpeta con ese nombre en esa carpeta (sin distinguir mayúsculas)?</summary>
    public bool NameExists(string directory, string name) =>
        _namesByDirectory.TryGetValue(directory, out var set) && set.Contains(name);
}

public static class FileScanner
{
    public static ScanResult Scan(string folder, ScanOptions? options = null, CancellationToken cancellationToken = default)
    {
        options ??= new ScanOptions();
        string root = PathUtil.NormalizeFolder(folder);
        if (!Directory.Exists(root))
            throw new DirectoryNotFoundException($"La carpeta no existe: {root}");

        var result = new ScanResult(root, options);
        var pending = new Stack<string>();
        pending.Push(root);

        while (pending.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string dir = pending.Pop();
            FileSystemInfo[] entries;
            try
            {
                entries = new DirectoryInfo(dir).GetFileSystemInfos();
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
            {
                if (dir == root) throw;
                result.Warnings.Add($"No se pudo leer la subcarpeta «{PathUtil.GetRelativePath(root, dir)}»: {ErrorText.Describe(ex)}");
                continue;
            }

            foreach (var entry in entries)
            {
                result.RegisterName(dir, entry.Name);
                bool hidden = (entry.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0;
                if (entry is DirectoryInfo sub)
                {
                    bool isLink = (sub.Attributes & FileAttributes.ReparsePoint) != 0;
                    if (options.IncludeSubfolders && !isLink && (options.IncludeHidden || !hidden))
                        pending.Push(sub.FullName);
                }
                else if (entry is FileInfo file && (options.IncludeHidden || !hidden))
                {
                    result.Files.Add(new FileEntry(file.FullName, root, file.Length, file.LastWriteTime, file.CreationTime, file.Attributes));
                }
            }
        }

        result.Files.Sort((a, b) =>
        {
            int c = NaturalStringComparer.Instance.Compare(a.RelativeDirectory, b.RelativeDirectory);
            return c != 0 ? c : NaturalStringComparer.Instance.Compare(a.Name, b.Name);
        });
        return result;
    }
}

/// <summary>Traduce excepciones de E/S a mensajes claros en español.</summary>
public static class ErrorText
{
    public static string Describe(Exception ex)
    {
        switch (ex)
        {
            case FileNotFoundException:
            case DirectoryNotFoundException:
                return "No se encontró el archivo o la carpeta.";
            case UnauthorizedAccessException:
                return "Acceso denegado: no tiene permisos o el archivo está protegido.";
            case PathTooLongException:
                return "La ruta es demasiado larga.";
            case IOException io:
                int code = io.HResult & 0xFFFF;
                return code switch
                {
                    32 or 33 => "El archivo está abierto o en uso por otro programa.",
                    80 or 183 => "Ya existe un archivo con ese nombre.",
                    112 => "No hay espacio suficiente en el disco.",
                    123 => "El nombre no es válido para Windows.",
                    19 => "El disco está protegido contra escritura.",
                    _ => io.Message,
                };
            case ArgumentException:
                return "El nombre o la ruta no son válidos.";
            default:
                return ex.Message;
        }
    }
}
