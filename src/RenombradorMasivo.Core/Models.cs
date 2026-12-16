namespace RenombradorMasivo.Core;

/// <summary>Archivo encontrado al escanear una carpeta.</summary>
public sealed class FileEntry
{
    public FileEntry(string fullPath, string rootFolder, long size, DateTime modified, DateTime created, FileAttributes attributes)
    {
        FullPath = fullPath;
        Directory = Path.GetDirectoryName(fullPath) ?? rootFolder;
        Name = Path.GetFileName(fullPath);
        Extension = FileNameRules.GetExtension(Name);
        BaseName = Name[..^Extension.Length];
        RelativePath = PathUtil.GetRelativePath(rootFolder, fullPath);
        RelativeDirectory = PathUtil.GetRelativePath(rootFolder, Directory);
        Size = size;
        Modified = modified;
        Created = created;
        Attributes = attributes;
    }

    public string FullPath { get; }
    public string Directory { get; }
    /// <summary>Nombre con extensión, p. ej. "Documento_001.pdf".</summary>
    public string Name { get; }
    /// <summary>Nombre sin extensión, p. ej. "Documento_001".</summary>
    public string BaseName { get; }
    /// <summary>Extensión con punto, p. ej. ".pdf" (vacía si no tiene).</summary>
    public string Extension { get; }
    /// <summary>Ruta relativa a la carpeta elegida (igual a <see cref="Name"/> si está en la raíz).</summary>
    public string RelativePath { get; }
    /// <summary>Subcarpeta relativa ("" para la carpeta raíz).</summary>
    public string RelativeDirectory { get; }
    public long Size { get; }
    public DateTime Modified { get; }
    public DateTime Created { get; }
    public FileAttributes Attributes { get; }

    public override string ToString() => RelativePath;
}

public enum PlanMode
{
    /// <summary>Dos listas relacionadas estrictamente por posición.</summary>
    Positional,
    /// <summary>Tabla de dos columnas (nombre original → nombre nuevo) relacionada por nombre.</summary>
    Mapping,
    /// <summary>Nombres generados automáticamente (numeración, limpieza de extensiones).</summary>
    Automatic,
}

public enum PlanStatus
{
    /// <summary>Se renombrará.</summary>
    Ready,
    /// <summary>Se renombrará, pero conviene revisarlo.</summary>
    Warning,
    /// <summary>No necesita cambios (mismo nombre o ya renombrado).</summary>
    Unchanged,
    /// <summary>No se indicó nombre nuevo: no se tocará.</summary>
    NoNewName,
    /// <summary>No se puede renombrar.</summary>
    Error,
}

public enum PlanIssue
{
    None,
    SourceNotFound,
    SourceAmbiguous,
    SourceRepeated,
    MissingOriginal,
    EmptyNewName,
    InvalidCharacters,
    ReservedName,
    EndsWithDotOrSpace,
    NameTooLong,
    PathTooLong,
    DuplicateTarget,
    TargetExists,
    AlreadyRenamed,
    SameName,
    CaseOnly,
    DifferentExtensionInName,
    CharactersReplaced,
    AutoNumbered,
    /// <summary>El archivo no está marcado para renombrar.</summary>
    NotSelected,
}

/// <summary>Una fila de entrada: texto original y texto nuevo tal como los dio el usuario.</summary>
public sealed class NamePair
{
    public NamePair() { }

    public NamePair(int row, string? originalText, string? newText)
    {
        Row = row;
        OriginalText = originalText;
        NewText = newText;
    }

    /// <summary>Posición (1, 2, 3…) en la lista o fila de la hoja de cálculo.</summary>
    public int Row { get; set; }
    public string? OriginalText { get; set; }
    public string? NewText { get; set; }
    /// <summary>Archivo ya identificado (modo automático). Si es null se busca por <see cref="OriginalText"/>.</summary>
    public FileEntry? Source { get; set; }
}

/// <summary>Una fila de la vista previa.</summary>
public sealed class PlanItem
{
    public int Row { get; internal set; }
    public string OriginalText { get; internal set; } = "";
    public string NewText { get; internal set; } = "";
    public FileEntry? Source { get; internal set; }
    /// <summary>Nombre final con extensión.</summary>
    public string? TargetName { get; internal set; }
    public string? TargetPath { get; internal set; }
    public PlanStatus Status { get; internal set; } = PlanStatus.Ready;
    public PlanIssue Issue { get; internal set; }
    public string Message { get; internal set; } = "";

    public bool WillRename => Status is PlanStatus.Ready or PlanStatus.Warning;
    public string OriginalDisplay => Source?.RelativePath ?? OriginalText;
    public string NewDisplay => TargetName ?? NewText;

    internal void Set(PlanStatus status, PlanIssue issue, string message)
    {
        Status = status;
        Issue = issue;
        Message = message;
    }

    internal void Error(PlanIssue issue, string message) => Set(PlanStatus.Error, issue, message);

    public override string ToString() => $"{Row}: {OriginalDisplay} -> {NewDisplay} [{Status}] {Message}";
}

/// <summary>Una operación concreta de renombrado (rutas completas).</summary>
public sealed record RenameOperation(int Row, string SourcePath, string TargetPath, string OriginalText = "", string NewText = "");

public enum OperationKind { Rename, Undo, Recovery }

public enum ItemOutcome
{
    /// <summary>Aún no procesado (operación interrumpida).</summary>
    Pending,
    Renamed,
    Failed,
    /// <summary>No se procesó (cancelado).</summary>
    NotProcessed,
}

public sealed class ItemResult
{
    public int Row { get; init; }
    public string SourcePath { get; init; } = "";
    public string TargetPath { get; init; } = "";
    public string OriginalText { get; init; } = "";
    public string NewText { get; init; } = "";
    /// <summary>Dónde quedó realmente el archivo al terminar.</summary>
    public string FinalPath { get; set; } = "";
    public ItemOutcome Outcome { get; set; } = ItemOutcome.Pending;
    public string Message { get; set; } = "";
}

public sealed class OperationResult
{
    public string OperationId { get; init; } = "";
    public OperationKind Kind { get; init; }
    public string RootFolder { get; init; } = "";
    public string JournalPath { get; set; } = "";
    public DateTime Started { get; init; }
    public DateTime Finished { get; set; }
    public bool Cancelled { get; set; }
    public List<ItemResult> Items { get; } = [];

    public int Total => Items.Count;
    public int RenamedCount => Items.Count(i => i.Outcome == ItemOutcome.Renamed);
    public int FailedCount => Items.Count(i => i.Outcome == ItemOutcome.Failed);
    public int NotProcessedCount => Items.Count(i => i.Outcome == ItemOutcome.NotProcessed);
    public bool FullySucceeded => !Cancelled && Items.All(i => i.Outcome == ItemOutcome.Renamed);
}

public readonly record struct RenameProgress(int Done, int Total, string Stage, string CurrentFile);
