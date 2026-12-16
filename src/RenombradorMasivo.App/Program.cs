using RenombradorMasivo.App.UI;
using RenombradorMasivo.Core;

namespace RenombradorMasivo.App;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        // Sistema visual oscuro: controles nativos en modo oscuro y DM Sans como fuente por defecto.
        Application.SetColorMode(SystemColorMode.Dark);
        try { Application.SetDefaultFont(Theme.Base); } catch (Exception) { }
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => ShowCrash(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => { if (e.ExceptionObject is Exception ex) ShowCrash(ex); };

        // Uso interno para pruebas visuales: RenombradorMasivo.exe --captura salida.png proceso.renombrador [modo]
        if (args.Length >= 3 && args[0] == "--captura")
        {
            Screenshot.Run(args[1], args[2], args.Length > 3 ? args[3] : null);
            return;
        }

        // Se puede abrir con una carpeta (arrastrándola sobre el .exe) o con un proceso guardado.
        string? folder = null, profile = null;
        if (args.Length > 0)
        {
            if (Directory.Exists(args[0])) folder = args[0];
            else if (File.Exists(args[0]) && args[0].EndsWith(RenameProfile.FileExtension, StringComparison.OrdinalIgnoreCase)) profile = args[0];
        }
        var form = new MainForm(folder);
        if (profile != null) form.Shown += async (_, _) => await form.OpenProfileAsync(profile);
        Application.Run(form);
    }

    private static void ShowCrash(Exception ex)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.DataDirectory);
            File.AppendAllText(Path.Combine(AppPaths.DataDirectory, "errores.log"), $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {ex}\r\n\r\n");
        }
        catch (Exception) { }
        Msg.Show(
            "Ocurrió un error inesperado:\n\n" + ex.Message +
            "\n\nSus archivos están protegidos: cada operación queda registrada y puede revertirse desde «Historial».\nSe guardó el detalle en " +
            Path.Combine(AppPaths.DataDirectory, "errores.log"),
            "Renombrador Masivo", MessageBoxButtons.OK, MessageBoxIcon.Error);
    }
}

/// <summary>Abre la ventana con un proceso, espera a que cargue y guarda una captura (para documentación y pruebas).</summary>
internal static class Screenshot
{
    public static void Run(string output, string profile, string? mode)
    {
        // Datos aislados: la captura nunca modifica la configuración ni el historial del usuario.
        AppPaths.DataDirectory = Path.Combine(Path.GetTempPath(), "RenombradorMasivo-captura");
        // Se dibuja fuera de la pantalla visible: no interfiere con lo que el usuario tenga abierto.
        var size = new Size(1400, 860);
        if (mode != null && mode.Contains('@'))
        {
            // modo@ANCHOxALTO (píxeles), para revisar el diseño en distintas resoluciones.
            var parts = mode[(mode.IndexOf('@') + 1)..].Split('x');
            size = new Size(int.Parse(parts[0]), int.Parse(parts[1]));
            mode = mode[..mode.IndexOf('@')];
        }
        var form = new MainForm(null) { StartPosition = FormStartPosition.Manual, Location = new Point(-6000, 0), ShowInTaskbar = false, Size = size };
        form.Load += (_, _) => form.WindowState = FormWindowState.Normal;
        form.Shown += async (_, _) =>
        {
            await form.OpenProfileAsync(profile);
            Form? dialog = null;
            switch (mode)
            {
                case "errores": form.ShowOnlyErrors(); break;
                case "tabla": form.LoadMappingForTest(Path.Combine(Path.GetDirectoryName(profile)!, "lista_nombres.csv")); break;
                case "auto": form.SetModeForTest(PlanMode.Automatic); break;
                case "seleccion":
                case "seleccion-renombrar":
                    form.SelectionDemoForTest(
                        f => !f.Name.StartsWith("Documento_", StringComparison.Ordinal) || f.Name is "Documento_003.pdf" or "Documento_007.pdf",
                        i => $"ACTA_{i:D2}");
                    if (mode == "seleccion-renombrar")
                    {
                        var r = form.ExecuteForTest();
                        await form.ReloadForTest();
                        dialog = new ResultDialog(r, form);
                    }
                    break;
                case "confirmar": dialog = new ConfirmDialog(form.CurrentPlan!); break;
                case "mensaje":
                    dialog = Msg.CreateForTest("Ya hay nombres nuevos escritos en el paso 3. ¿Desea reemplazar la lista de «Nombres originales» por los 20 nombres que acaba de copiar?",
                        "Actualizar nombres originales", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                    break;
                case "ayuda": dialog = new HelpForm(); break;
                case "renombrar":
                    var result = form.ExecuteForTest();
                    await form.ReloadForTest();
                    dialog = new ResultDialog(result, form);
                    break;
            }
            if (dialog != null)
            {
                dialog.StartPosition = FormStartPosition.Manual;
                dialog.Location = new Point(-6000, 0);
                dialog.ShowInTaskbar = false;
                dialog.Show(form);
            }
            await Task.Delay(1200);
            form.Refresh();
            dialog?.Refresh();
            Capture(form, output);
            File.WriteAllText(Path.ChangeExtension(output, ".fuentes.txt"),
                $"Base={Theme.Base.FontFamily.Name} Medium={Theme.Medium.FontFamily.Name} Marca={Theme.Brand.FontFamily.Name} || {AppFonts.Describe()}");
            if (dialog != null) Capture(dialog, Path.ChangeExtension(output, ".dialogo.png"));
            dialog?.Close();
            form.Close();
        };
        Application.Run(form);
    }

    private static void Capture(Form f, string output)
    {
        using var bmp = new Bitmap(f.Width, f.Height);
        f.DrawToBitmap(bmp, new Rectangle(Point.Empty, f.Size));
        bmp.Save(output, System.Drawing.Imaging.ImageFormat.Png);
    }
}
