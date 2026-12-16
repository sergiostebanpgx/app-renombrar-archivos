using System.Globalization;
using System.Xml.Serialization;

namespace RenombradorMasivo.Core;

/// <summary>Exporta registros y vistas previas a Excel (.xlsx) o CSV.</summary>
public static class ReportExporter
{
    public static readonly string[] LogHeaders =
        ["N°", "Fila en la lista", "Carpeta", "Nombre original", "Nuevo nombre", "Resultado", "Ubicación final", "Detalle", "Fecha y hora"];

    public static readonly string[] PlanHeaders =
        ["Fila", "Carpeta", "Nombre original", "Nuevo nombre", "Estado", "Detalle"];

    public static string OutcomeText(ItemOutcome outcome, bool undone) => undone ? "Revertido" : outcome switch
    {
        ItemOutcome.Renamed => "Renombrado",
        ItemOutcome.Failed => "Error (no renombrado)",
        ItemOutcome.NotProcessed => "No procesado",
        _ => "Pendiente",
    };

    public static string StatusText(PlanStatus status) => status switch
    {
        PlanStatus.Ready => "Listo",
        PlanStatus.Warning => "Revisar",
        PlanStatus.Unchanged => "Sin cambios",
        PlanStatus.NoNewName => "Sin nombre nuevo",
        _ => "Error",
    };

    public static List<string[]> LogRows(OperationLog log)
    {
        string date = (log.Finished ?? log.Started).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        var rows = new List<string[]>(log.Items.Count);
        int n = 1;
        foreach (var i in log.Items)
        {
            rows.Add([
                (n++).ToString(CultureInfo.InvariantCulture),
                i.Row.ToString(CultureInfo.InvariantCulture),
                PathUtil.DirectoryOf(i.SourcePath),
                PathUtil.FileNameOf(i.SourcePath),
                PathUtil.FileNameOf(i.TargetPath),
                OutcomeText(i.Outcome, i.Undone),
                i.FinalPath,
                i.Message,
                date,
            ]);
        }
        return rows;
    }

    public static List<string[]> PlanRows(RenamePlan plan) =>
        plan.Items.Select(i => new[]
        {
            i.Row.ToString(CultureInfo.InvariantCulture),
            i.Source != null ? i.Source.Directory : "",
            i.OriginalDisplay,
            i.NewDisplay,
            StatusText(i.Status),
            i.Message,
        }).ToList();

    /// <summary>Guarda según la extensión del archivo: .xlsx o .csv.</summary>
    public static void Save(string path, string sheetName, IReadOnlyList<string> headers, List<string[]> rows, IReadOnlyList<double>? widths = null)
    {
        if (Path.GetExtension(path).Equals(".xlsx", StringComparison.OrdinalIgnoreCase))
            XlsxFile.Write(path, sheetName, headers, rows, widths);
        else
            CsvFile.Write(path, new[] { headers.ToArray() }.Concat(rows));
    }

    public static void SaveLog(string path, OperationLog log) =>
        Save(path, "Registro", LogHeaders, LogRows(log), [6, 10, 40, 40, 40, 20, 60, 60, 20]);

    public static void SavePlan(string path, RenamePlan plan) =>
        Save(path, "Vista previa", PlanHeaders, PlanRows(plan), [8, 40, 40, 40, 16, 70]);
}

public sealed class ProfilePair
{
    public string Original { get; set; } = "";
    public string New { get; set; } = "";
}

/// <summary>Proceso de renombrado guardado para reutilizarlo (archivo .renombrador).</summary>
[XmlRoot("ProcesoRenombrado")]
public sealed class RenameProfile
{
    public const string FileExtension = ".renombrador";

    public string FolderPath { get; set; } = "";
    public bool IncludeSubfolders { get; set; }
    public PlanMode Mode { get; set; } = PlanMode.Positional;
    public string OriginalsText { get; set; } = "";
    public string NewNamesText { get; set; } = "";
    public List<ProfilePair> Pairs { get; set; } = [];
    /// <summary>Archivos que el usuario desmarcó (ruta relativa a la carpeta).</summary>
    public List<string> UncheckedFiles { get; set; } = [];
    public bool AutomaticFixExtensions { get; set; }
    public NumberingOptions Numbering { get; set; } = new();
    public RenameOptions Options { get; set; } = new();

    public void Save(string path)
    {
        var serializer = new XmlSerializer(typeof(RenameProfile));
        using var fs = new FileStream(path, FileMode.Create, FileAccess.Write);
        serializer.Serialize(fs, this);
    }

    public static RenameProfile Load(string path)
    {
        var serializer = new XmlSerializer(typeof(RenameProfile));
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return (RenameProfile?)serializer.Deserialize(fs) ?? new RenameProfile();
    }
}
