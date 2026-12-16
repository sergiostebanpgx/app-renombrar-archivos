using System.Text.Json;
using RenombradorMasivo.Core;

namespace RenombradorMasivo.App;

internal static class AppPaths
{
    /// <summary>Carpeta de datos. Las capturas de prueba la cambian por una temporal para no tocar los datos reales.</summary>
    public static string DataDirectory { get; set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RenombradorMasivo");

    /// <summary>Registros de cada operación (permiten deshacer y exportar).</summary>
    public static string Journals => Path.Combine(DataDirectory, "Registros");

    public static string SettingsFile => Path.Combine(DataDirectory, "configuracion.json");
}

/// <summary>Preferencias del usuario (última carpeta, opciones, tamaño de ventana…).</summary>
internal sealed class AppSettings
{
    public string LastFolder { get; set; } = "";
    public bool IncludeSubfolders { get; set; }
    public bool IncludeHidden { get; set; }
    public bool CopyWithExtension { get; set; } = true;
    public PlanMode Mode { get; set; } = PlanMode.Positional;
    public RenameOptions Options { get; set; } = new();
    public NumberingOptions Numbering { get; set; } = new();
    public bool AutomaticFixExtensions { get; set; }
    public int WindowX { get; set; } = int.MinValue;
    public int WindowY { get; set; } = int.MinValue;
    public int WindowWidth { get; set; }
    public int WindowHeight { get; set; }
    public bool Maximized { get; set; }
    /// <summary>Ancho de la columna de archivos (fracción de la ventana).</summary>
    public double FilesWidth { get; set; } = 0.30;
    /// <summary>Ancho de la columna de nombres nuevos (fracción del espacio restante).</summary>
    public double NamesWidth { get; set; } = 0.40;
    public string LastExportFolder { get; set; } = "";

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(AppPaths.SettingsFile))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(AppPaths.SettingsFile), JsonOptions) ?? new AppSettings();
        }
        catch (Exception) { /* configuración dañada: se usan valores por defecto */ }
        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(AppPaths.DataDirectory);
            File.WriteAllText(AppPaths.SettingsFile, JsonSerializer.Serialize(this, JsonOptions));
        }
        catch (Exception) { }
    }
}
