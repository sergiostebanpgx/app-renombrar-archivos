using System.Data;
using RenombradorMasivo.App.UI;
using RenombradorMasivo.Core;

namespace RenombradorMasivo.App;

/// <summary>Ventana principal: 1 Carpeta → 2 Archivos → 3 Nuevos nombres → 4 Vista previa y renombrado.</summary>
internal sealed partial class MainForm : Form
{
    // ---- Estado ----
    private readonly AppSettings _settings;
    private readonly RenameExecutor _executor = new(AppPaths.Journals);
    private readonly OperationHistory _history = new(AppPaths.Journals);
    private ScanResult? _scan;
    private List<FileEntry> _view = [];
    /// <summary>Archivos desmarcados (ruta completa). Por defecto todos los archivos están marcados.</summary>
    private readonly HashSet<string> _unchecked = new(StringComparer.OrdinalIgnoreCase);
    private string _sortColumn = "Name";
    private bool _sortAscending = true;
    private RenamePlan? _plan;
    private List<PlanItem> _previewRows = [];
    private PlanMode _mode;
    private bool _originalsAuto = true;
    private bool _busy;
    private bool _loadingProfile;
    private bool _syncingScroll;
    private readonly DataTable _mappingTable = new();
    private readonly System.Windows.Forms.Timer _searchTimer = new() { Interval = 250 };
    private readonly System.Windows.Forms.Timer _planTimer = new() { Interval = 300 };
    private readonly string? _initialFolder;
    private readonly ToolTip _tips = new() { AutoPopDelay = 15000, InitialDelay = 400 };

    // ---- Controles ----
    private TextBox _folderBox = null!;
    private DarkCheck _subfoldersCheck = null!, _hiddenCheck = null!;
    private ModernButton _browseButton = null!, _reloadButton = null!;
    private StepHeader _filesHeader = null!, _namesHeader = null!, _previewHeader = null!;
    private TextBox _searchBox = null!;
    private ComboBox _extensionFilter = null!;
    private DataGridView _filesGrid = null!;
    private DarkCheck _copyExtensionCheck = null!;
    private ModernButton _copyAllButton = null!, _checkAllButton = null!, _uncheckAllButton = null!;
    private ModernButton _modePositionalButton = null!, _modeMappingButton = null!, _modeAutoButton = null!;
    private Label _modeHint = null!;
    private Panel _modeHost = null!;
    private Control _positionalPanel = null!, _mappingPanel = null!, _autoPanel = null!;
    private SyncTextBox _originalsBox = null!, _newNamesBox = null!;
    private Label _originalsCount = null!, _newNamesCount = null!;
    private DataGridView _mappingGrid = null!;
    private Label _mappingCount = null!;
    private DarkCheck _numberingRadio = null!, _fixExtensionsRadio = null!;
    private TextBox _baseNameBox = null!, _separatorBox = null!;
    private DarkCheck _keepOriginalCheck = null!;
    private NumericUpDown _startNumber = null!, _digitsNumber = null!;
    private ComboBox _positionCombo = null!;
    private Label _autoExample = null!, _autoScope = null!;
    private Panel _numberingOptionsPanel = null!;
    private StatChip _chipTotal = null!, _chipReady = null!, _chipWarnings = null!, _chipErrors = null!, _chipSkipped = null!;
    private ComboBox _previewFilter = null!;
    private Banner _banner = null!;
    private DataGridView _previewGrid = null!;
    private DarkCheck _stripExtensionCheck = null!, _replaceInvalidCheck = null!, _autoNumberCheck = null!;
    private ModernButton _renameButton = null!, _undoButton = null!, _exportPreviewButton = null!;
    private SplitContainer _leftSplit = null!, _rightSplit = null!;
    private Label _statusLabel = null!, _statusRight = null!;

    public MainForm(string? initialFolder)
    {
        _initialFolder = initialFolder;
        _settings = AppSettings.Load();
        _mode = _settings.Mode;
        _mappingTable.Columns.Add("Original", typeof(string));
        _mappingTable.Columns.Add("Nuevo", typeof(string));

        SuspendLayout();
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "Renombrador Masivo";
        Font = Theme.Base;
        BackColor = Theme.Window;
        ForeColor = Theme.Text;
        MinimumSize = new Size(1100, 640);
        Size = new Size(1400, 900);
        StartPosition = FormStartPosition.CenterScreen;
        KeyPreview = true;
        AllowDrop = true;
        Icon = LoadIcon();
        Theme.DarkTitleBar(this);
        DarkStyle.Tips(_tips);

        BuildLayout();
        ApplySettingsToControls();
        WireEvents();
        ResumeLayout(true);
        RestoreWindowBounds();
    }

    internal static Icon? LoadIcon()
    {
        using var s = typeof(MainForm).Assembly.GetManifestResourceStream("app.ico");
        return s == null ? null : new Icon(s);
    }

    // =====================================================================
    // Diseño: barra superior · tres columnas a toda la altura · barra de acciones
    //
    //   [ marca | carpeta ........................ | Seleccionar | ↻ | abrir guardar historial ayuda ]
    //   [ 2 Archivos       ][ 3 Nuevos nombres   ][ 4 Vista previa                                 ]
    //   [ (tabla completa) ][ (listas / tabla)   ][ (tabla completa)                               ]
    //   [ Deshacer | Exportar | opciones ..................................... RENOMBRAR N ARCHIVOS ]
    // =====================================================================

    private void BuildLayout()
    {
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Margin = new Padding(0), Padding = new Padding(0) };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.Controls.Add(BuildTopBar(), 0, 0);
        root.Controls.Add(BuildWorkArea(), 0, 1);
        root.Controls.Add(BuildActionBar(), 0, 2);
        root.Controls.Add(BuildStatusBar(), 0, 3);
        Controls.Add(root);
    }

    /// <summary>Barra flotante de vidrio: marca, carpeta (paso 1) y accesos del proceso.</summary>
    private Control BuildTopBar()
    {
        var host = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 1, AutoSize = true, BackColor = Theme.Window, Padding = new Padding(10, 10, 10, 2), Margin = new Padding(0) };
        host.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var bar = new RoundedTable(glassPill: true) { Dock = DockStyle.Fill, ColumnCount = 9, RowCount = 1, AutoSize = true, Padding = new Padding(22, 7, 7, 7), Margin = new Padding(0) };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i = 0; i < 7; i++) bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var brand = new Label { Text = "Renombrador Masivo", Font = Theme.Brand, ForeColor = Theme.Text, BackColor = Theme.Glass, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, 20, 2) };
        _folderBox = new TextBox { Font = Theme.Base };
        var folderShell = new InputShell(_folderBox) { Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(0, 0, 8, 0) };
        SyncTextBox.SetCue(_folderBox, "1 · Seleccione o arrastre aquí la carpeta con los archivos…");
        _browseButton = new ModernButton("Seleccionar carpeta", Theme.Glyph.Folder, ButtonVariant.Primary) { Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, 6, 0) };
        _reloadButton = new ModernButton("", Theme.Glyph.Refresh) { Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, 18, 0) };
        var open = new ModernButton("", Theme.Glyph.Open) { Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, 6, 0) };
        var save = new ModernButton("", Theme.Glyph.Save) { Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, 6, 0) };
        var history = new ModernButton("Historial", Theme.Glyph.History) { Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, 6, 0) };
        var help = new ModernButton("", Theme.Glyph.Help) { Anchor = AnchorStyles.Left, Margin = new Padding(0) };
        open.Click += (_, _) => OpenProfile();
        save.Click += (_, _) => SaveProfile();
        history.Click += (_, _) => ShowHistory();
        help.Click += (_, _) => ShowHelp();
        _tips.SetToolTip(_browseButton, "Paso 1: elegir la carpeta con los archivos a renombrar (Ctrl+O). También puede arrastrarla a la ventana.");
        _tips.SetToolTip(_reloadButton, "Volver a leer la carpeta (F5).");
        _tips.SetToolTip(open, "Abrir proceso guardado: carpeta, listas de nombres y opciones (Ctrl+Shift+O).");
        _tips.SetToolTip(save, "Guardar proceso: la carpeta, las listas y las opciones para reutilizarlas después (Ctrl+S).");
        _tips.SetToolTip(history, "Ver operaciones anteriores, exportar registros a Excel/CSV o deshacerlas.");
        _tips.SetToolTip(help, "Guía rápida de uso (F1).");

        // Opciones de lectura de la carpeta: se muestran en el menú del paso 2.
        _subfoldersCheck = new DarkCheck { Text = "Incluir subcarpetas" };
        _hiddenCheck = new DarkCheck { Text = "Mostrar ocultos" };

        bar.Controls.Add(brand, 0, 0);
        bar.Controls.Add(folderShell, 1, 0);
        bar.Controls.Add(_browseButton, 2, 0);
        bar.Controls.Add(_reloadButton, 3, 0);
        bar.Controls.Add(open, 4, 0);
        bar.Controls.Add(save, 5, 0);
        bar.Controls.Add(history, 6, 0);
        bar.Controls.Add(help, 7, 0);
        host.Controls.Add(bar, 0, 0);
        return host;
    }

    private Control BuildWorkArea()
    {
        var host = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 8, 10, 0), Margin = new Padding(0), BackColor = Theme.Window };
        _leftSplit = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Vertical, SplitterWidth = 8, BackColor = Theme.Window };
        _rightSplit = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Vertical, SplitterWidth = 8, BackColor = Theme.Window };
        _leftSplit.Panel1.Controls.Add(BuildFilesCard());
        _rightSplit.Panel1.Controls.Add(BuildNamesCard());
        _rightSplit.Panel2.Controls.Add(BuildPreviewCard());
        _leftSplit.Panel2.Controls.Add(_rightSplit);
        host.Controls.Add(_leftSplit);
        return host;
    }

    private Control BuildFilesCard()
    {
        var card = new Card();
        var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, BackColor = Theme.Surface, Margin = new Padding(0) };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _filesHeader = new StepHeader(2, "Archivos") { Dock = DockStyle.Fill };
        t.Controls.Add(_filesHeader, 0, 0);

        var tools = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, AutoSize = true, Margin = new Padding(0, 0, 0, 8), BackColor = Theme.Surface };
        tools.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
        tools.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));
        tools.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _searchBox = new TextBox { Font = Theme.Base };
        var searchShell = new InputShell(_searchBox) { Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(0, 0, 6, 0) };
        SyncTextBox.SetCue(_searchBox, "Buscar…  (Ctrl+F)");
        _extensionFilter = DarkStyle.Input(new ComboBox { Anchor = AnchorStyles.Left | AnchorStyles.Right, DropDownStyle = ComboBoxStyle.DropDownList, Margin = new Padding(0, 0, 6, 0) });
        _tips.SetToolTip(_extensionFilter, "Mostrar solo un tipo de archivo (PDF, DOCX, JPG…).");
        var options = new ModernButton("", Theme.Glyph.Settings) { Anchor = AnchorStyles.Left, Margin = new Padding(0) };
        _tips.SetToolTip(options, "Opciones de lectura: incluir subcarpetas, mostrar archivos ocultos.");
        var optionsMenu = DarkMenuRenderer.Create();
        var subItem = new ToolStripMenuItem("Incluir subcarpetas") { CheckOnClick = true };
        var hiddenItem = new ToolStripMenuItem("Mostrar archivos ocultos") { CheckOnClick = true };
        subItem.Click += (_, _) => _subfoldersCheck.Checked = subItem.Checked;
        hiddenItem.Click += (_, _) => _hiddenCheck.Checked = hiddenItem.Checked;
        optionsMenu.Items.AddRange([subItem, hiddenItem]);
        optionsMenu.Opening += (_, _) => { subItem.Checked = _subfoldersCheck.Checked; hiddenItem.Checked = _hiddenCheck.Checked; };
        options.Click += (_, _) => optionsMenu.Show(options, new Point(0, options.Height + 4));
        tools.Controls.Add(searchShell, 0, 0);
        tools.Controls.Add(_extensionFilter, 1, 0);
        tools.Controls.Add(options, 2, 0);
        t.Controls.Add(tools, 0, 1);

        _filesGrid = new DataGridView { Dock = DockStyle.Fill, VirtualMode = true, ReadOnly = true, MultiSelect = true, Margin = new Padding(0) };
        Theme.StyleGrid(_filesGrid);
        _filesGrid.ClipboardCopyMode = DataGridViewClipboardCopyMode.Disable;
        _filesGrid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "Check", HeaderText = "", FillWeight = 5, MinimumWidth = 34, Resizable = DataGridViewTriState.False, ToolTipText = "Marque los archivos que desea renombrar. Clic aquí para marcar o desmarcar todos." });
        _filesGrid.Columns.Add(new DataGridViewImageColumn { Name = "Icon", HeaderText = "", FillWeight = 5, MinimumWidth = 26, Resizable = DataGridViewTriState.False, ImageLayout = DataGridViewImageCellLayout.Normal, DefaultCellStyle = { NullValue = null } });
        AddTextColumn(_filesGrid, "Name", "Nombre", 52, 140);
        AddTextColumn(_filesGrid, "Extension", "Ext.", 9, 48);
        AddTextColumn(_filesGrid, "Size", "Tamaño", 11, 70).DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        AddTextColumn(_filesGrid, "Type", "Tipo", 17, 80);
        AddTextColumn(_filesGrid, "Modified", "Modificado", 16, 110);
        AddTextColumn(_filesGrid, "Folder", "Subcarpeta", 16, 80).Visible = false;
        foreach (DataGridViewColumn c in _filesGrid.Columns) c.SortMode = c.Name is "Icon" or "Check" ? DataGridViewColumnSortMode.NotSortable : DataGridViewColumnSortMode.Programmatic;
        _filesGrid.Columns["Check"]!.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
        _filesGrid.ContextMenuStrip = BuildFilesMenu();
        t.Controls.Add(_filesGrid, 0, 2);

        var bottom = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true, Margin = new Padding(0, 10, 0, 0), BackColor = Theme.Surface };
        _copyAllButton = new ModernButton("Copiar nombres marcados", Theme.Glyph.Copy) { Margin = new Padding(0, 0, 6, 4) };
        _checkAllButton = new ModernButton("Todos", Theme.Glyph.Check, ButtonVariant.Ghost) { Padding = new Padding(8, 7, 8, 7), Margin = new Padding(0, 0, 0, 4) };
        _uncheckAllButton = new ModernButton("Ninguno", null, ButtonVariant.Ghost) { Padding = new Padding(8, 7, 8, 7), Margin = new Padding(0, 0, 4, 4) };
        _copyExtensionCheck = new DarkCheck { Text = "Con extensión", Margin = new Padding(4, 7, 0, 4) };
        _tips.SetToolTip(_copyAllButton, "Copia los nombres de los archivos marcados, en el orden de la tabla (A→Z), uno por línea, listos para pegar en Excel.");
        _tips.SetToolTip(_checkAllButton, "Marcar todos los archivos visibles en la tabla.");
        _tips.SetToolTip(_uncheckAllButton, "Desmarcar todos los archivos visibles. Luego marque solo los que desea renombrar.");
        _tips.SetToolTip(_copyExtensionCheck, "Incluir «.pdf», «.docx»… al copiar. Sin extensión también funciona: el programa la conserva al renombrar.");
        bottom.Controls.AddRange([_copyAllButton, _checkAllButton, _uncheckAllButton, _copyExtensionCheck]);
        t.Controls.Add(bottom, 0, 3);

        card.Controls.Add(t);
        return card;
    }

    private Control BuildNamesCard()
    {
        var card = new Card();
        var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, BackColor = Theme.Surface, Margin = new Padding(0) };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        _namesHeader = new StepHeader(3, "Nuevos nombres") { Dock = DockStyle.Fill };
        t.Controls.Add(_namesHeader, 0, 0);

        var modes = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true, Margin = new Padding(0, 0, 0, 2), BackColor = Theme.Surface };
        _modePositionalButton = new ModernButton("Listas", Theme.Glyph.List, ButtonVariant.Toggle) { Margin = new Padding(0, 0, 6, 4) };
        _modeMappingButton = new ModernButton("Excel", Theme.Glyph.Table, ButtonVariant.Toggle) { Margin = new Padding(0, 0, 6, 4) };
        _modeAutoButton = new ModernButton("Automático", Theme.Glyph.Magic, ButtonVariant.Toggle) { Margin = new Padding(0, 0, 0, 4) };
        foreach (var b in new[] { _modePositionalButton, _modeMappingButton, _modeAutoButton }) { b.Font = Theme.Base; b.Padding = new Padding(11, 7, 11, 7); b.Margin = new Padding(0, 0, 4, 4); }
        _tips.SetToolTip(_modePositionalButton, "Dos listas, por posición: pegue los nombres nuevos y la línea 1 corresponde al original de la línea 1, y así sucesivamente.");
        _tips.SetToolTip(_modeMappingButton, "Tabla de Excel: pegue dos columnas (nombre original | nuevo nombre) o cargue un .xlsx/.csv. Se relacionan por nombre, en cualquier orden.");
        _tips.SetToolTip(_modeAutoButton, "Numeración consecutiva o corrección de extensiones duplicadas (archivo.pdf.pdf).");
        modes.Controls.AddRange([_modePositionalButton, _modeMappingButton, _modeAutoButton]);
        t.Controls.Add(modes, 0, 1);

        _modeHint = new Label { Dock = DockStyle.Fill, AutoSize = false, Height = Theme.Small.Height * 2 + 4, Font = Theme.Small, ForeColor = Theme.Neutral, Margin = new Padding(2, 0, 0, 6) };
        t.Controls.Add(_modeHint, 0, 2);

        _modeHost = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0), BackColor = Theme.Surface };
        _positionalPanel = BuildPositionalPanel();
        _mappingPanel = BuildMappingPanel();
        _autoPanel = BuildAutoPanel();
        _modeHost.Controls.AddRange([_positionalPanel, _mappingPanel, _autoPanel]);
        t.Controls.Add(_modeHost, 0, 3);

        card.Controls.Add(t);
        return card;
    }

    private Control BuildPositionalPanel()
    {
        var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3, Margin = new Padding(0), BackColor = Theme.Surface };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        Control ListHeader(string title, params ModernButton[] buttons)
        {
            var h = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1 + buttons.Length, RowCount = 1, AutoSize = true, Margin = new Padding(0, 0, 0, 4), BackColor = Theme.Surface };
            h.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            h.Controls.Add(new Label { Text = title, Font = Theme.Label, ForeColor = Theme.Neutral, AutoSize = false, Dock = DockStyle.Fill, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(4, 0, 0, 0) }, 0, 0);
            for (int i = 0; i < buttons.Length; i++)
            {
                h.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                buttons[i].Padding = new Padding(8, 5, 8, 5);
                buttons[i].Margin = new Padding(2, 0, 0, 0);
                buttons[i].Font = Theme.Small;
                h.Controls.Add(buttons[i], i + 1, 0);
            }
            return h;
        }

        var fromTable = new ModernButton("", Theme.Glyph.Download, ButtonVariant.Ghost);
        var clearOriginals = new ModernButton("", Theme.Glyph.Delete, ButtonVariant.Ghost);
        var pasteNew = new ModernButton("", Theme.Glyph.Paste, ButtonVariant.Ghost);
        var clearNew = new ModernButton("", Theme.Glyph.Delete, ButtonVariant.Ghost);
        _tips.SetToolTip(fromTable, "Traer de la tabla: llena esta lista con los archivos marcados, en el orden de la tabla.");
        _tips.SetToolTip(clearOriginals, "Vaciar la lista de nombres originales.");
        _tips.SetToolTip(pasteNew, "Pegar los nombres nuevos copiados (Ctrl+V).");
        _tips.SetToolTip(clearNew, "Vaciar la lista de nombres nuevos.");
        fromTable.Click += (_, _) => FillOriginalsFromView(force: true);
        clearOriginals.Click += (_, _) => { _originalsBox.Clear(); _originalsAuto = false; };
        pasteNew.Click += (_, _) => PasteIntoNewNames();
        clearNew.Click += (_, _) => _newNamesBox.Clear();

        t.Controls.Add(ListHeader("ORIGINALES", fromTable, clearOriginals), 0, 0);
        t.Controls.Add(ListHeader("NUEVOS", pasteNew, clearNew), 1, 0);

        _originalsBox = new SyncTextBox();
        _newNamesBox = new SyncTextBox();
        SyncTextBox.SetCue(_newNamesBox, "Pegue aquí los nuevos nombres, uno por línea");
        SyncTextBox.SetCue(_originalsBox, "Nombres de los archivos, uno por línea");
        t.Controls.Add(new InputShell(_originalsBox, pill: false) { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 4, 0) }, 0, 1);
        t.Controls.Add(new InputShell(_newNamesBox, pill: false) { Dock = DockStyle.Fill, Margin = new Padding(4, 0, 0, 0) }, 1, 1);

        _originalsCount = new Label { AutoSize = true, ForeColor = Theme.Neutral, Font = Theme.Small, Margin = new Padding(4, 6, 0, 0) };
        _newNamesCount = new Label { AutoSize = true, ForeColor = Theme.Neutral, Font = Theme.Small, Margin = new Padding(8, 6, 0, 0) };
        t.Controls.Add(_originalsCount, 0, 2);
        t.Controls.Add(_newNamesCount, 1, 2);
        return t;
    }

    private Control BuildMappingPanel()
    {
        var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Margin = new Padding(0), BackColor = Theme.Surface };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var tools = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, Margin = new Padding(0, 0, 0, 6), BackColor = Theme.Surface };
        var paste = new ModernButton("Pegar", Theme.Glyph.Paste) { Margin = new Padding(0, 0, 6, 4) };
        var load = new ModernButton("Cargar Excel/CSV", Theme.Glyph.Open) { Margin = new Padding(0, 0, 6, 4) };
        var template = new ModernButton("", Theme.Glyph.Download) { Margin = new Padding(0, 0, 6, 4) };
        var clear = new ModernButton("", Theme.Glyph.Delete, ButtonVariant.Ghost) { Margin = new Padding(0, 0, 0, 4) };
        _tips.SetToolTip(paste, "Pegar desde Excel dos columnas: nombre original y nuevo nombre (también Ctrl+V sobre la tabla).");
        _tips.SetToolTip(load, "Carga un .xlsx o .csv con las columnas «Nombre original» y «Nuevo nombre».");
        _tips.SetToolTip(template, "Usar los archivos marcados: llena la primera columna para escribir o pegar los nombres nuevos al lado.");
        _tips.SetToolTip(clear, "Vaciar la tabla.");
        paste.Click += (_, _) => PasteIntoMapping(fromButton: true);
        load.Click += (_, _) => LoadMappingFile();
        template.Click += (_, _) => FillMappingFromView();
        clear.Click += (_, _) => { if (ConfirmClearMapping()) { _mappingTable.Rows.Clear(); SchedulePlan(); } };
        tools.Controls.AddRange([paste, load, template, clear]);
        t.Controls.Add(tools, 0, 0);

        _mappingGrid = new DataGridView { Dock = DockStyle.Fill, Margin = new Padding(0), DataSource = _mappingTable };
        Theme.StyleGrid(_mappingGrid);
        _mappingGrid.AllowUserToAddRows = true;
        _mappingGrid.AllowUserToDeleteRows = true;
        _mappingGrid.SelectionMode = DataGridViewSelectionMode.CellSelect;
        _mappingGrid.ClipboardCopyMode = DataGridViewClipboardCopyMode.EnableWithoutHeaderText;
        _mappingGrid.RowHeadersVisible = true;
        _mappingGrid.RowHeadersWidthSizeMode = DataGridViewRowHeadersWidthSizeMode.DisableResizing;
        _mappingGrid.RowHeadersWidth = 56;
        _mappingGrid.RowHeadersDefaultCellStyle.ForeColor = Theme.Neutral;
        _mappingGrid.EditMode = DataGridViewEditMode.EditOnKeystrokeOrF2;
        _mappingGrid.DataBindingComplete += (_, _) =>
        {
            if (_mappingGrid.Columns.Count < 2) return;
            _mappingGrid.Columns[0].HeaderText = "NOMBRE ORIGINAL";
            _mappingGrid.Columns[1].HeaderText = "NUEVO NOMBRE";
            foreach (DataGridViewColumn c in _mappingGrid.Columns) c.SortMode = DataGridViewColumnSortMode.NotSortable;
        };
        t.Controls.Add(_mappingGrid, 0, 1);

        _mappingCount = new Label { Dock = DockStyle.Fill, AutoSize = true, ForeColor = Theme.Neutral, Font = Theme.Small, Margin = new Padding(4, 6, 0, 0), Text = "En Excel seleccione las dos columnas, copie (Ctrl+C) y pulse «Pegar»." };
        t.Controls.Add(_mappingCount, 0, 2);
        return t;
    }

    /// <summary>Modalidad automática en una sola columna, para que quepa en la columna central.</summary>
    private Control BuildAutoPanel()
    {
        var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Margin = new Padding(0), BackColor = Theme.Surface, AutoScroll = true };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i = 0; i < 5; i++) t.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _numberingRadio = new DarkCheck(radio: true) { Text = "Numeración consecutiva", Font = Theme.Medium, ForeColor = Theme.Text, Checked = true, Margin = new Padding(0, 0, 0, 8) };
        t.Controls.Add(_numberingRadio, 0, 0);

        var grid = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, RowCount = 6, Margin = new Padding(22, 0, 0, 6), BackColor = Theme.Surface };
        _numberingOptionsPanel = grid;
        _baseNameBox = DarkStyle.Input(new TextBox { Width = 160 });
        _keepOriginalCheck = new DarkCheck { Text = "Usar el nombre actual" };
        _separatorBox = DarkStyle.Input(new TextBox { Width = 50 });
        _startNumber = DarkStyle.Input(new NumericUpDown { Width = 100, Minimum = 0, Maximum = 99_999_999 });
        _digitsNumber = DarkStyle.Input(new NumericUpDown { Width = 60, Minimum = 1, Maximum = 9 });
        _positionCombo = DarkStyle.Input(new ComboBox { Width = 160, DropDownStyle = ComboBoxStyle.DropDownList });
        _positionCombo.Items.AddRange(["Al final", "Al inicio"]);
        Label L(string s) => new() { Text = s, AutoSize = true, Anchor = AnchorStyles.Left, ForeColor = Theme.Muted, Margin = new Padding(0, 6, 10, 6) };
        grid.Controls.Add(L("Nombre base"), 0, 0); grid.Controls.Add(_baseNameBox, 1, 0);
        grid.Controls.Add(_keepOriginalCheck, 1, 1);
        grid.Controls.Add(L("Número inicial"), 0, 2); grid.Controls.Add(_startNumber, 1, 2);
        grid.Controls.Add(L("Dígitos"), 0, 3); grid.Controls.Add(_digitsNumber, 1, 3);
        grid.Controls.Add(L("Separador"), 0, 4); grid.Controls.Add(_separatorBox, 1, 4);
        grid.Controls.Add(L("Número"), 0, 5); grid.Controls.Add(_positionCombo, 1, 5);
        foreach (Control c in grid.Controls) if (c is not Label) { c.Anchor = AnchorStyles.Left; c.Margin = new Padding(0, 3, 0, 3); }
        t.Controls.Add(grid, 0, 1);

        _autoExample = new Label { AutoSize = true, Font = Theme.Medium, ForeColor = Theme.Text, Margin = new Padding(24, 2, 0, 16), MaximumSize = new Size(380, 0) };
        t.Controls.Add(_autoExample, 0, 2);

        _fixExtensionsRadio = new DarkCheck(radio: true) { Text = "Corregir extensiones duplicadas (.pdf.pdf)", Font = Theme.Medium, ForeColor = Theme.Text, Margin = new Padding(0, 0, 0, 8) };
        _tips.SetToolTip(_fixExtensionsRadio, "factura.pdf.pdf → factura.pdf");
        t.Controls.Add(_fixExtensionsRadio, 0, 3);

        _autoScope = new Label { AutoSize = true, ForeColor = Theme.Neutral, Font = Theme.Small, Margin = new Padding(0, 4, 0, 0), MaximumSize = new Size(380, 0) };
        t.Controls.Add(_autoScope, 0, 4);
        return t;
    }

    private Control BuildPreviewCard()
    {
        var card = new Card();
        var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, BackColor = Theme.Surface, Margin = new Padding(0) };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var top = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, AutoSize = true, Margin = new Padding(0), BackColor = Theme.Surface };
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _previewHeader = new StepHeader(4, "Vista previa") { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 10, 6) };
        top.Controls.Add(_previewHeader, 0, 0);
        _previewFilter = DarkStyle.Input(new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 190, Anchor = AnchorStyles.Right, Margin = new Padding(0) });
        _previewFilter.Items.AddRange(["Mostrar: todos", "Solo listos", "Solo errores", "Solo para revisar", "Sin cambios / sin nombre"]);
        _previewFilter.SelectedIndex = 0;
        top.Controls.Add(_previewFilter, 1, 0);
        t.Controls.Add(top, 0, 0);

        var chips = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true, Margin = new Padding(0, 0, 0, 8), BackColor = Theme.Surface };
        _chipTotal = new StatChip("Total", Theme.Text) { Margin = new Padding(0, 0, 6, 4) };
        _chipReady = new StatChip("Listos", Theme.Success) { Margin = new Padding(0, 0, 6, 4) };
        _chipWarnings = new StatChip("Revisar", Theme.Warning) { Margin = new Padding(0, 0, 6, 4) };
        _chipErrors = new StatChip("Errores", Theme.Danger) { Margin = new Padding(0, 0, 6, 4) };
        _chipSkipped = new StatChip("Sin cambios", Theme.Neutral) { Margin = new Padding(0, 0, 6, 4) };
        chips.Controls.AddRange([_chipTotal, _chipReady, _chipWarnings, _chipErrors, _chipSkipped]);
        t.Controls.Add(chips, 0, 1);

        _banner = new Banner();
        t.Controls.Add(_banner, 0, 2);

        _previewGrid = new DataGridView { Dock = DockStyle.Fill, VirtualMode = true, ReadOnly = true, MultiSelect = true, Margin = new Padding(0) };
        Theme.StyleGrid(_previewGrid);
        _previewGrid.ClipboardCopyMode = DataGridViewClipboardCopyMode.Disable;
        AddTextColumn(_previewGrid, "Row", "Fila", 6, 44).DefaultCellStyle.ForeColor = Theme.Neutral;
        AddTextColumn(_previewGrid, "Original", "Nombre original", 30, 120);
        var arrow = AddTextColumn(_previewGrid, "Arrow", "", 3, 34);
        arrow.DefaultCellStyle.ForeColor = Theme.Neutral;
        arrow.DefaultCellStyle.Font = Theme.IconFont(8f) ?? Theme.Small;
        arrow.DefaultCellStyle.Padding = new Padding(1, 0, 0, 0); // Padding.Empty heredaría el relleno de la tabla
        arrow.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
        AddTextColumn(_previewGrid, "New", "Nuevo nombre", 30, 120).DefaultCellStyle.Font = Theme.Medium;
        AddTextColumn(_previewGrid, "Status", "Estado", 11, 104);
        AddTextColumn(_previewGrid, "Detail", "Detalle", 30, 120).DefaultCellStyle.ForeColor = Theme.Muted;
        foreach (DataGridViewColumn c in _previewGrid.Columns) c.SortMode = DataGridViewColumnSortMode.NotSortable;
        _previewGrid.ContextMenuStrip = BuildPreviewMenu();
        t.Controls.Add(_previewGrid, 0, 3);

        card.Controls.Add(t);
        return card;
    }

    /// <summary>Barra de acciones fija abajo: la acción principal siempre está a la vista.</summary>
    private Control BuildActionBar()
    {
        var host = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 1, AutoSize = true, BackColor = Theme.Window, Padding = new Padding(10, 8, 10, 2), Margin = new Padding(0) };
        host.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var bar = new RoundedTable(glassPill: true) { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, AutoSize = true, Padding = new Padding(8, 7, 7, 7), Margin = new Padding(0) };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        _undoButton = new ModernButton("Deshacer", Theme.Glyph.Undo) { Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, 6, 0) };
        _exportPreviewButton = new ModernButton("Exportar", Theme.Glyph.Export) { Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, 16, 0) };
        _renameButton = new ModernButton("RENOMBRAR ARCHIVOS", Theme.Glyph.Rename, ButtonVariant.Success)
        {
            Font = Theme.Big, Padding = new Padding(28, 11, 28, 11), Margin = new Padding(8, 0, 0, 0), Anchor = AnchorStyles.Right,
        };
        _tips.SetToolTip(_exportPreviewButton, "Exportar vista previa: la guarda en Excel o CSV para revisarla o compartirla.");

        var options = new FlowLayoutPanel { Anchor = AnchorStyles.Left | AnchorStyles.Right, AutoSize = true, WrapContents = false, Margin = new Padding(0), BackColor = Theme.Glass };
        _stripExtensionCheck = new DarkCheck { Text = "Evitar .pdf.pdf", BackColor = Theme.Glass, Margin = new Padding(0, 2, 14, 2) };
        _replaceInvalidCheck = new DarkCheck { Text = "Reemplazar no válidos", BackColor = Theme.Glass, Margin = new Padding(0, 2, 14, 2) };
        _autoNumberCheck = new DarkCheck { Text = "Numerar repetidos", BackColor = Theme.Glass, Margin = new Padding(0, 2, 0, 2) };
        _tips.SetToolTip(_stripExtensionCheck, "Si el nombre nuevo ya trae la extensión (MATRICULA.pdf) no se agrega otra vez. La extensión original siempre se conserva.");
        _tips.SetToolTip(_replaceInvalidCheck, "Reemplazar caracteres no válidos: Windows no permite \\ / : * ? \" < > |. Si se activa, se cambian por «_» en lugar de marcar error.");
        _tips.SetToolTip(_autoNumberCheck, "Numerar nombres repetidos: si dos archivos reciben el mismo nombre, o ese nombre ya existe, se agrega (2), (3)… en lugar de marcar error.");
        options.Controls.AddRange([_stripExtensionCheck, _replaceInvalidCheck, _autoNumberCheck]);

        bar.Controls.Add(_undoButton, 0, 0);
        bar.Controls.Add(_exportPreviewButton, 1, 0);
        bar.Controls.Add(options, 2, 0);
        bar.Controls.Add(_renameButton, 3, 0);
        host.Controls.Add(bar, 0, 0);
        return host;
    }

    private Control BuildStatusBar()
    {
        var bar = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, AutoSize = true, BackColor = Theme.Window, Padding = new Padding(24, 2, 24, 6), Margin = new Padding(0) };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _statusLabel = new Label { Text = "Seleccione una carpeta para comenzar.", Dock = DockStyle.Fill, AutoSize = false, Height = Theme.Small.Height + 2, Font = Theme.Small, AutoEllipsis = true, ForeColor = Theme.Neutral, TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(0) };
        _statusRight = new Label { Text = "", AutoSize = true, Font = Theme.Small, ForeColor = Theme.Neutral, Anchor = AnchorStyles.Right, Margin = new Padding(12, 0, 0, 0) };
        bar.Controls.Add(_statusLabel, 0, 0);
        bar.Controls.Add(_statusRight, 1, 0);
        return bar;
    }

    private static DataGridViewTextBoxColumn AddTextColumn(DataGridView grid, string name, string header, float weight, int minWidth)
    {
        var c = new DataGridViewTextBoxColumn { Name = name, HeaderText = header, FillWeight = weight, MinimumWidth = minWidth };
        grid.Columns.Add(c);
        return c;
    }

    private ContextMenuStrip BuildFilesMenu()
    {
        var m = DarkMenuRenderer.Create();
        m.Items.Add(new ToolStripMenuItem("Marcar las filas seleccionadas", null, (_, _) => SetCheckedForSelection(true)) { ShortcutKeyDisplayString = "Espacio" });
        m.Items.Add("Desmarcar las filas seleccionadas", null, (_, _) => SetCheckedForSelection(false));
        m.Items.Add("Marcar solo las filas seleccionadas", null, (_, _) => CheckOnlySelection());
        m.Items.Add(new ToolStripSeparator());
        m.Items.Add(new ToolStripMenuItem("Copiar nombres de las filas seleccionadas", null, (_, _) => CopySelectedNames()) { ShortcutKeyDisplayString = "Ctrl+C" });
        m.Items.Add("Copiar nombres marcados", null, (_, _) => CopyAllNames());
        m.Items.Add(new ToolStripSeparator());
        m.Items.Add("Mostrar en el Explorador", null, (_, _) => RevealSelectedFile());
        return m;
    }

    private ContextMenuStrip BuildPreviewMenu()
    {
        var m = DarkMenuRenderer.Create();
        m.Items.Add(new ToolStripMenuItem("Copiar filas seleccionadas", null, (_, _) => CopyPreviewRows()) { ShortcutKeyDisplayString = "Ctrl+C" });
        m.Items.Add("Copiar nombres nuevos seleccionados", null, (_, _) => CopyPreviewNewNames());
        m.Items.Add(new ToolStripSeparator());
        m.Items.Add("Mostrar solo errores", null, (_, _) => _previewFilter.SelectedIndex = 2);
        m.Items.Add("Mostrar en el Explorador", null, (_, _) => RevealPreviewFile());
        return m;
    }
}
