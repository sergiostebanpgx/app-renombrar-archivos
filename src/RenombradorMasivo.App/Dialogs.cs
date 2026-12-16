using System.Diagnostics;
using System.Runtime.ExceptionServices;
using RenombradorMasivo.App.UI;
using RenombradorMasivo.Core;

namespace RenombradorMasivo.App;

internal static class Dialogs
{
    public static Form Prepare(Form f, string title, Size size)
    {
        f.AutoScaleDimensions = new SizeF(96F, 96F);
        f.AutoScaleMode = AutoScaleMode.Dpi;
        f.Text = title;
        f.Font = Theme.Base;
        f.BackColor = Theme.Sheet;
        f.ForeColor = Theme.Text;
        Theme.DarkTitleBar(f);
        f.StartPosition = FormStartPosition.CenterParent;
        f.ShowInTaskbar = false;
        f.MinimizeBox = false;
        f.Size = size;
        f.Icon = MainForm.LoadIcon();
        return f;
    }

    public static string? AskSavePath(IWin32Window owner, AppSettings settings, string baseName)
    {
        using var dlg = new SaveFileDialog
        {
            Title = "Guardar",
            Filter = "Libro de Excel (*.xlsx)|*.xlsx|CSV para Excel (*.csv)|*.csv",
            FileName = $"{baseName}_{DateTime.Now:yyyy-MM-dd_HHmm}.xlsx",
            OverwritePrompt = true,
        };
        if (Directory.Exists(settings.LastExportFolder)) dlg.InitialDirectory = settings.LastExportFolder;
        if (dlg.ShowDialog(owner) != DialogResult.OK) return null;
        settings.LastExportFolder = Path.GetDirectoryName(dlg.FileName) ?? "";
        return dlg.FileName;
    }

    public static Label Paragraph(string text, Font? font = null, Color? color = null, int maxWidth = 520) => new()
    {
        Text = text, AutoSize = true, MaximumSize = new Size(maxWidth, 0), Font = font ?? Theme.Base,
        ForeColor = color ?? Theme.Text, Margin = new Padding(0, 0, 0, 8),
    };

    public static Control IconBadge(string glyph, Color color)
    {
        var l = new Label
        {
            Text = glyph, Font = Theme.IconFont(22f) ?? Theme.Title, ForeColor = color, AutoSize = true,
            Margin = new Padding(0, 2, 14, 0),
        };
        return l;
    }

    /// <summary>Punto de color (en lugar de usar un carácter como ícono).</summary>
    public static Control Dot(Color color)
    {
        var p = new Panel { Size = new Size(8, 8), Margin = new Padding(0, 9, 10, 0), BackColor = Theme.Sheet };
        p.Paint += (_, e) =>
        {
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var b = new SolidBrush(color);
            e.Graphics.FillEllipse(b, 0, 0, p.Width - 1, p.Height - 1);
        };
        return p;
    }

    public static void OpenFolder(string folder)
    {
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true }); } catch (Exception) { }
    }
}

/// <summary>Confirmación antes de renombrar, con el resumen y las advertencias.</summary>
internal sealed class ConfirmDialog : Form
{
    public ConfirmDialog(RenamePlan plan)
    {
        Dialogs.Prepare(this, "Confirmar renombrado", new Size(640, 470));
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowOnly;

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, Padding = new Padding(22, 20, 22, 16), AutoSize = true };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.Controls.Add(Dialogs.IconBadge(Theme.Glyph.Rename, Theme.Text), 0, 0);

        var body = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Margin = new Padding(0) };
        body.Controls.Add(Dialogs.Paragraph($"Se renombrarán {Theme.N(plan.ReadyCount)} archivo{(plan.ReadyCount == 1 ? "" : "s")}", Theme.Title));
        body.Controls.Add(Dialogs.Paragraph($"Carpeta: {plan.RootFolder}", null, Theme.Muted));

        var facts = new TableLayoutPanel { AutoSize = true, ColumnCount = 3, Margin = new Padding(0, 6, 0, 12) };
        void Fact(string label, int value, Color color)
        {
            facts.Controls.Add(Dialogs.Dot(color));
            facts.Controls.Add(new Label { Text = label, AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(0, 3, 28, 3) });
            facts.Controls.Add(new Label { Text = Theme.N(value), AutoSize = true, Font = Theme.Medium, ForeColor = Theme.Text, Margin = new Padding(0, 3, 0, 3) });
        }
        Fact("Filas en la lista", plan.Total, Theme.Text);
        Fact("Se renombrarán", plan.ReadyCount, Theme.Success);
        if (plan.WarningCount > 0) Fact("…de ellos para revisar", plan.WarningCount, Theme.Warning);
        Fact("Con errores (no se tocarán)", plan.ErrorCount, plan.ErrorCount > 0 ? Theme.Danger : Theme.Neutral);
        Fact("Sin cambios o sin nombre nuevo", plan.UnchangedCount + plan.NoNewNameCount, Theme.Neutral);
        body.Controls.Add(facts);

        var warnings = new List<string>();
        if (plan.HasCountMismatch)
            warnings.Add($"Las listas tienen distinta cantidad de líneas ({Theme.N(plan.OriginalLineCount)} originales y {Theme.N(plan.NewLineCount)} nuevos). Si falta o sobra una línea, los nombres quedarían desplazados.");
        if (plan.ErrorCount > 0)
            warnings.Add($"{Theme.N(plan.ErrorCount)} fila(s) tienen errores y se omitirán. Los demás archivos sí se renombrarán.");
        if (plan.WarningCount > 0)
            warnings.Add($"{Theme.N(plan.WarningCount)} fila(s) están marcadas «Revisar» (por ejemplo, numeradas automáticamente o con caracteres reemplazados).");
        foreach (var w in warnings)
        {
            var banner = new Banner { Dock = DockStyle.None, Width = 500, Margin = new Padding(0, 0, 0, 8) };
            body.Controls.Add(banner);
            banner.ShowMessage(w, BannerKind.Warning);
        }

        body.Controls.Add(Dialogs.Paragraph("Las extensiones originales se conservan y ningún archivo existente se sobrescribe. " +
            "Si algo sale mal, podrá revertirlo con el botón Deshacer.", null, Theme.Muted));

        DarkCheck? acknowledge = null;
        if (plan.HasCountMismatch)
        {
            acknowledge = new DarkCheck { Text = "Revisé la vista previa y el orden es correcto", AutoSize = true, Font = Theme.Medium, ForeColor = Theme.Text, Margin = new Padding(0, 4, 0, 8), Cursor = Cursors.Hand };
            body.Controls.Add(acknowledge);
        }
        root.Controls.Add(body, 1, 0);

        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 10, 0, 0) };
        var ok = new ModernButton($"Sí, renombrar {Theme.N(plan.ReadyCount)}", Theme.Glyph.Check, ButtonVariant.Success) { DialogResult = DialogResult.OK, Margin = new Padding(0) };
        var cancel = new ModernButton("Cancelar") { DialogResult = DialogResult.Cancel };
        buttons.Controls.Add(ok);
        buttons.Controls.Add(cancel);
        root.Controls.Add(buttons, 0, 1);
        root.SetColumnSpan(buttons, 2);
        Controls.Add(root);
        AcceptButton = ok;
        CancelButton = cancel;
        if (acknowledge != null)
        {
            ok.Enabled = false;
            acknowledge.CheckedChanged += (_, _) => ok.Enabled = acknowledge.Checked;
        }
        Shown += (_, _) => cancel.Focus();
    }
}

/// <summary>Ventana de progreso que ejecuta el trabajo en segundo plano sin bloquear la interfaz.</summary>
internal sealed class ProgressDialog : Form
{
    private readonly PillProgress _bar;
    private readonly Label _stage, _file;
    private readonly ModernButton _cancel;
    private readonly CancellationTokenSource _cts = new();
    private bool _finished;

    private ProgressDialog(string title, bool allowCancel)
    {
        Dialogs.Prepare(this, title, new Size(560, 230));
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        ControlBox = false;
        var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(22, 18, 22, 14) };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i = 0; i < 4; i++) t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _stage = new Label { Text = "Preparando…", AutoSize = true, Font = Theme.Section, Margin = new Padding(0, 0, 0, 10) };
        _bar = new PillProgress { Dock = DockStyle.Fill, Height = 10, Maximum = 1000, Margin = new Padding(0, 2, 0, 10) };
        _file = new Label { AutoSize = false, Dock = DockStyle.Fill, Height = 22, ForeColor = Theme.Muted, AutoEllipsis = true };
        _cancel = new ModernButton("Cancelar", null) { Anchor = AnchorStyles.Right, Visible = allowCancel, Margin = new Padding(0, 6, 0, 0) };
        _cancel.Click += (_, _) =>
        {
            _cts.Cancel();
            _cancel.Enabled = false;
            _stage.Text = "Cancelando y restaurando nombres…";
        };
        t.Controls.Add(_stage, 0, 0);
        t.Controls.Add(_bar, 0, 1);
        t.Controls.Add(_file, 0, 2);
        t.Controls.Add(_cancel, 0, 3);
        Controls.Add(t);
    }

    private void Report(RenameProgress p)
    {
        if (_finished) return;
        _bar.Value = p.Total <= 0 ? 0 : Math.Clamp((int)(1000L * p.Done / p.Total), 0, 1000);
        if (!_cts.IsCancellationRequested) _stage.Text = $"{p.Stage}  {Theme.N(Math.Min(p.Done, p.Total))} de {Theme.N(p.Total)} pasos";
        _file.Text = p.CurrentFile;
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_finished) e.Cancel = true; // no se puede cerrar a mitad de proceso
        base.OnFormClosing(e);
    }

    public static T Run<T>(IWin32Window owner, string title, bool allowCancel, Func<IProgress<RenameProgress>, CancellationToken, T> work)
    {
        using var dlg = new ProgressDialog(title, allowCancel);
        var progress = new Progress<RenameProgress>(dlg.Report);
        T result = default!;
        ExceptionDispatchInfo? error = null;
        dlg.Shown += async (_, _) =>
        {
            try { result = await Task.Run(() => work(progress, dlg._cts.Token)); }
            catch (Exception ex) { error = ExceptionDispatchInfo.Capture(ex); }
            dlg._finished = true;
            dlg.Close();
        };
        dlg.ShowDialog(owner);
        error?.Throw();
        return result;
    }
}

/// <summary>Resumen al terminar: cuántos se renombraron, cuáles no y por qué.</summary>
internal sealed class ResultDialog : Form
{
    public ResultDialog(OperationResult result, MainForm main)
    {
        Dialogs.Prepare(this, "Resultado", new Size(860, 560));
        MinimumSize = new Size(620, 380);
        MaximizeBox = true;

        string verb = result.Kind switch
        {
            OperationKind.Undo => "revirtieron",
            OperationKind.Recovery => "restauraron",
            _ => "renombraron",
        };
        bool ok = result.FullySucceeded;
        string title = result.Cancelled
            ? "Operación cancelada: los archivos conservan su nombre original"
            : ok ? $"¡Listo! Se {verb} {Theme.N(result.RenamedCount)} archivo{(result.RenamedCount == 1 ? "" : "s")}"
                 : $"Se {verb} {Theme.N(result.RenamedCount)} de {Theme.N(result.Total)} archivos";
        if (result.Total == 0) title = "No había archivos que procesar";

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3, Padding = new Padding(22, 18, 22, 14) };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        root.Controls.Add(Dialogs.IconBadge(ok ? Theme.Glyph.Check : Theme.Glyph.Warning, ok ? Theme.Success : Theme.Warning), 0, 0);
        var head = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Margin = new Padding(0) };
        head.Controls.Add(Dialogs.Paragraph(title, Theme.Title, null, 720));
        var problems = result.Items.Where(i => i.Outcome != ItemOutcome.Renamed).ToList();
        string detail = $"Tiempo: {(result.Finished - result.Started).TotalSeconds:N1} s.  ";
        detail += problems.Count == 0
            ? (result.Kind == OperationKind.Rename ? "Si necesita revertirlo, use el botón «Deshacer»." : "")
            : $"{Theme.N(problems.Count)} archivo(s) no se procesaron; abajo se indica el motivo. Ningún archivo se perdió ni se sobrescribió.";
        head.Controls.Add(Dialogs.Paragraph(detail, null, Theme.Muted, 720));
        root.Controls.Add(head, 1, 0);

        if (problems.Count > 0)
        {
            var grid = new DataGridView { Dock = DockStyle.Fill, ReadOnly = true, Margin = new Padding(0, 6, 0, 6) };
            Theme.StyleGrid(grid);
            grid.Columns.Add("Row", "Fila");
            grid.Columns.Add("File", "Archivo");
            grid.Columns.Add("Target", "Nombre nuevo");
            grid.Columns.Add("Reason", "Motivo");
            grid.Columns[0].FillWeight = 8;
            grid.Columns[1].FillWeight = 28;
            grid.Columns[2].FillWeight = 28;
            grid.Columns[3].FillWeight = 50;
            foreach (var p in problems)
                grid.Rows.Add(p.Row, PathUtil.FileNameOf(p.SourcePath), PathUtil.FileNameOf(p.TargetPath), p.Message);
            root.Controls.Add(grid, 0, 1);
            root.SetColumnSpan(grid, 2);
        }

        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 8, 0, 0) };
        var close = new ModernButton("Cerrar", null, ButtonVariant.Primary) { DialogResult = DialogResult.OK, Margin = new Padding(0) };
        var export = new ModernButton("Exportar registro…", Theme.Glyph.Export);
        var open = new ModernButton("Abrir carpeta", Theme.Glyph.Folder);
        export.Click += (_, _) =>
        {
            string? path = main.AskSavePath("registro_renombrado");
            if (path == null) return;
            try
            {
                ReportExporter.SaveLog(path, OperationLog.Load(result.JournalPath));
                main.SetStatus($"Registro exportado: {path}");
                Msg.Show(this, $"Registro guardado en:\n{path}", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                Msg.Show(this, $"No se pudo guardar:\n{ErrorText.Describe(ex)}", Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        };
        open.Click += (_, _) => Dialogs.OpenFolder(result.RootFolder);
        buttons.Controls.AddRange([close, export, open]);
        root.Controls.Add(buttons, 0, 2);
        root.SetColumnSpan(buttons, 2);
        Controls.Add(root);
        AcceptButton = close;
        CancelButton = close;
        if (problems.Count == 0) { MinimumSize = new Size(620, 200); Size = new Size(760, 230); }
    }
}

/// <summary>Historial de operaciones: detalle, exportación y deshacer.</summary>
internal sealed class HistoryForm : Form
{
    private readonly OperationHistory _history;
    private readonly MainForm _main;
    private readonly DataGridView _ops, _items;
    private readonly ModernButton _undo, _exportXlsx;
    private List<OperationLog> _logs = [];

    public HistoryForm(OperationHistory history, MainForm main)
    {
        _history = history;
        _main = main;
        Dialogs.Prepare(this, "Historial de operaciones", new Size(1100, 720));
        MinimumSize = new Size(800, 500);
        MaximizeBox = true;
        BackColor = Theme.Window;

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(16) };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 40));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 60));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.Controls.Add(Dialogs.Paragraph("Cada renombrado queda registrado. Seleccione una operación para ver su detalle, exportarla a Excel/CSV o deshacerla.", null, Theme.Muted, 1000), 0, 0);

        _ops = new DataGridView { Dock = DockStyle.Fill, ReadOnly = true, MultiSelect = false, Margin = new Padding(0, 0, 0, 10) };
        Theme.StyleGrid(_ops);
        _ops.Columns.Add("Date", "Fecha");
        _ops.Columns.Add("Kind", "Tipo");
        _ops.Columns.Add("Folder", "Carpeta");
        _ops.Columns.Add("Ok", "Correctos");
        _ops.Columns.Add("Err", "Con error");
        _ops.Columns.Add("State", "Estado");
        float[] w = [14, 10, 46, 9, 9, 14];
        for (int i = 0; i < w.Length; i++) _ops.Columns[i].FillWeight = w[i];
        root.Controls.Add(_ops, 0, 1);

        _items = new DataGridView { Dock = DockStyle.Fill, ReadOnly = true, VirtualMode = true, Margin = new Padding(0) };
        Theme.StyleGrid(_items);
        _items.Columns.Add("Row", "Fila");
        _items.Columns.Add("Original", "Nombre original");
        _items.Columns.Add("New", "Nuevo nombre");
        _items.Columns.Add("Result", "Resultado");
        _items.Columns.Add("Detail", "Detalle");
        float[] w2 = [6, 28, 28, 14, 40];
        for (int i = 0; i < w2.Length; i++) _items.Columns[i].FillWeight = w2[i];
        _items.CellValueNeeded += Items_CellValueNeeded;
        root.Controls.Add(_items, 0, 2);

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, Margin = new Padding(0, 12, 0, 0) };
        _exportXlsx = new ModernButton("Exportar…", Theme.Glyph.Export, ButtonVariant.Primary);
        _undo = new ModernButton("Deshacer esta operación", Theme.Glyph.Undo, ButtonVariant.Danger);
        var folder = new ModernButton("Abrir carpeta de registros", Theme.Glyph.Folder);
        var close = new ModernButton("Cerrar") { DialogResult = DialogResult.OK };
        _exportXlsx.Click += (_, _) => Export();
        _undo.Click += async (_, _) => await UndoSelected();
        folder.Click += (_, _) => { Directory.CreateDirectory(_history.JournalDirectory); Dialogs.OpenFolder(_history.JournalDirectory); };
        buttons.Controls.AddRange([_exportXlsx, _undo, folder, close]);
        root.Controls.Add(buttons, 0, 3);
        Controls.Add(root);
        CancelButton = close;

        _ops.SelectionChanged += (_, _) => ShowSelected();
        Shown += (_, _) => LoadLogs();
    }

    private OperationLog? Selected => _ops.CurrentRow != null && _ops.CurrentRow.Index < _logs.Count ? _logs[_ops.CurrentRow.Index] : null;

    private void LoadLogs()
    {
        UseWaitCursor = true;
        _logs = _history.LoadAll();
        _ops.Rows.Clear();
        foreach (var l in _logs)
            _ops.Rows.Add(l.Started.ToString("dd/MM/yyyy HH:mm:ss"), l.KindText, l.RootFolder, Theme.N(l.RenamedCount), Theme.N(l.FailedCount), l.StateText);
        UseWaitCursor = false;
        ShowSelected();
    }

    private void ShowSelected()
    {
        var log = Selected;
        _items.RowCount = 0;
        _items.RowCount = log?.Items.Count ?? 0;
        _items.Invalidate();
        _undo.Enabled = log?.CanUndo == true;
        _exportXlsx.Enabled = log != null;
    }

    private void Items_CellValueNeeded(object? sender, DataGridViewCellValueEventArgs e)
    {
        var log = Selected;
        if (log == null || e.RowIndex >= log.Items.Count) return;
        var i = log.Items[e.RowIndex];
        e.Value = e.ColumnIndex switch
        {
            0 => i.Row,
            1 => PathUtil.FileNameOf(i.SourcePath),
            2 => PathUtil.FileNameOf(i.TargetPath),
            3 => ReportExporter.OutcomeText(i.Outcome, i.Undone),
            _ => i.Message,
        };
    }

    private void Export()
    {
        var log = Selected;
        if (log == null) return;
        string? path = _main.AskSavePath("registro_" + log.Started.ToString("yyyy-MM-dd_HHmm"));
        if (path == null) return;
        try
        {
            ReportExporter.SaveLog(path, log);
            Msg.Show(this, $"Registro guardado en:\n{path}", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            Msg.Show(this, $"No se pudo guardar:\n{ErrorText.Describe(ex)}", Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task UndoSelected()
    {
        var log = Selected;
        if (log == null || !log.CanUndo) return;
        var newer = _logs.TakeWhile(l => l != log).Where(l => l.Kind == OperationKind.Rename && l.CanUndo).ToList();
        if (newer.Count > 0 && Msg.Show(this,
                "Hay renombrados más recientes que no se han deshecho. Deshacer una operación anterior puede no ser posible para los archivos que cambiaron después.\n\n¿Continuar de todos modos?",
                Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
            return;
        await _main.UndoAsync(log);
        LoadLogs();
    }
}

/// <summary>Guía rápida integrada.</summary>
internal sealed class HelpForm : Form
{
    public HelpForm()
    {
        Dialogs.Prepare(this, "Guía rápida — Renombrador Masivo", new Size(780, 720));
        MaximizeBox = true;
        var box = new RichTextBox { Dock = DockStyle.Fill, ReadOnly = true, BorderStyle = BorderStyle.None, BackColor = Theme.Sheet, ForeColor = Theme.Muted, Font = Theme.Base, DetectUrls = false };
        var panel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(28, 22, 18, 12), BackColor = Theme.Sheet };
        panel.Controls.Add(box);
        Controls.Add(panel);

        void H(string text) { box.SelectionFont = Theme.Section; box.SelectionColor = Theme.Text; box.AppendText(text + "\n"); }
        void P(string text) { box.SelectionFont = Theme.Base; box.SelectionColor = Theme.Muted; box.AppendText(text + "\n\n"); }

        H("Flujo de trabajo en 4 pasos");
        P("1. Carpeta: pulse «Seleccionar carpeta» (o arrastre la carpeta a la ventana). El programa muestra todos los archivos.\n" +
          "2. Archivos: marque con la casilla los archivos que desea renombrar (vienen todos marcados; con «Ninguno» puede desmarcarlos y marcar solo los que necesite). La tabla se ordena por nombre de menor a mayor (A→Z). Pulse «Copiar nombres marcados»: se copian uno por línea, en ese orden, listos para pegar en Excel.\n" +
          "3. Nuevos nombres: en Excel escriba el nombre nuevo de cada archivo (en el mismo orden), copie esa columna y péguela en «Nuevos nombres».\n" +
          "4. Vista previa: revise la tabla. Verde = se renombrará; rojo = tiene un problema y no se tocará. Pulse «RENOMBRAR ARCHIVOS» y confirme.");
        H("Marcar los archivos a renombrar");
        P("• Clic en la casilla de una fila para marcarla o desmarcarla. Clic en la casilla del encabezado para marcar o desmarcar todos.\n" +
          "• Para varios a la vez: seleccione las filas (Mayús+clic para un rango, Ctrl+clic para sueltas) y pulse Espacio, o use el menú del clic derecho.\n" +
          "• Los archivos desmarcados se ven en gris y nunca se renombran, en ninguna modalidad, aunque aparezcan en una lista o en el Excel.\n" +
          "• El orden de la tabla (por defecto Nombre A→Z, como el Explorador: Doc_2 antes que Doc_10) es el orden de la lista de originales.");
        H("Las tres modalidades del paso 3");
        P("• Listas (por posición): la línea 1 de «Nombres originales» se relaciona con la línea 1 de «Nuevos nombres», la 2 con la 2, etc. " +
          "Al copiar los nombres en el paso 2, la lista de originales se actualiza sola con ese mismo orden. Las dos listas se desplazan juntas.\n" +
          "• Excel (tabla): pegue desde Excel dos columnas (nombre original | nuevo nombre) o cargue un .xlsx/.csv. " +
          "Las filas pueden estar en cualquier orden: se relacionan por el nombre. Si la primera fila dice «Nombre original» y «Nuevo nombre», se reconoce como encabezado.\n" +
          "• Automático: numeración consecutiva (FACTURA_001, FACTURA_002…) o corrección de extensiones duplicadas (archivo.pdf.pdf → archivo.pdf).");
        H("Seguridad");
        P("• La extensión original siempre se conserva. Si escribe «MATRICULA.pdf» para un PDF, no queda «.pdf.pdf».\n" +
          "• Nunca se sobrescribe un archivo existente. Los nombres repetidos, caracteres no permitidos (\\ / : * ? \" < > |), nombres reservados y rutas demasiado largas se detectan antes.\n" +
          "• Los intercambios de nombres (A→B y B→A) se hacen con nombres temporales, sin conflictos.\n" +
          "• Antes de renombrar se vuelve a revisar la carpeta. Si algo cambió, se avisa.\n" +
          "• El botón «Deshacer» (barra inferior) devuelve todos los archivos a su nombre anterior.\n" +
          "• Si el equipo se apaga a mitad de proceso, al abrir el programa se ofrece restaurar los nombres.\n" +
          "• Cada operación queda en el Historial y se puede exportar a Excel o CSV.");
        H("Atajos de teclado");
        P("Ctrl+O seleccionar carpeta · F5 actualizar · Ctrl+F buscar · Ctrl+C copiar nombres seleccionados · Ctrl+V pegar · Ctrl+S guardar proceso · Ctrl+Shift+O abrir proceso · F1 ayuda.");
        H("Consejos");
        P("• Puede copiar los nombres sin extensión (desmarque «Con extensión»): el programa igual los reconoce.\n" +
          "• Use la búsqueda o el filtro de tipo para trabajar solo con algunos archivos.\n" +
          "• «Guardar proceso» guarda la carpeta, las listas y las opciones para repetir el trabajo más tarde.\n" +
          "• Si la vista previa muestra «Ya renombrado», ese archivo ya tiene el nombre nuevo y no se toca.");
        box.SelectionStart = 0;
        box.ScrollToCaret();
    }
}
