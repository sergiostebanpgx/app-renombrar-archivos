using System.Data;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using RenombradorMasivo.App.UI;
using RenombradorMasivo.Core;

namespace RenombradorMasivo.App;

internal sealed partial class MainForm
{
    // =====================================================================
    // Inicialización
    // =====================================================================

    private void ApplySettingsToControls()
    {
        _loadingProfile = true;
        _subfoldersCheck.Checked = _settings.IncludeSubfolders;
        _hiddenCheck.Checked = _settings.IncludeHidden;
        _copyExtensionCheck.Checked = _settings.CopyWithExtension;
        _stripExtensionCheck.Checked = _settings.Options.StripDuplicateExtension;
        _replaceInvalidCheck.Checked = _settings.Options.ReplaceInvalidCharacters;
        _autoNumberCheck.Checked = _settings.Options.AutoNumberDuplicates;
        ApplyNumbering(_settings.Numbering, _settings.AutomaticFixExtensions);
        _loadingProfile = false;
        SetMode(_settings.Mode, rebuild: false);
    }

    private void ApplyNumbering(NumberingOptions n, bool fixExtensions)
    {
        _baseNameBox.Text = n.BaseName;
        _keepOriginalCheck.Checked = n.KeepOriginalName;
        _separatorBox.Text = n.Separator;
        _startNumber.Value = Math.Clamp(n.Start, (int)_startNumber.Minimum, (int)_startNumber.Maximum);
        _digitsNumber.Value = Math.Clamp(n.Digits, 1, 9);
        _positionCombo.SelectedIndex = n.Position == NumberPosition.Before ? 1 : 0;
        _fixExtensionsRadio.Checked = fixExtensions;
        _numberingRadio.Checked = !fixExtensions;
    }

    private NumberingOptions CurrentNumbering() => new()
    {
        BaseName = _baseNameBox.Text,
        KeepOriginalName = _keepOriginalCheck.Checked,
        Separator = _separatorBox.Text,
        Start = (int)_startNumber.Value,
        Digits = (int)_digitsNumber.Value,
        Position = _positionCombo.SelectedIndex == 1 ? NumberPosition.Before : NumberPosition.After,
    };

    private RenameOptions CurrentOptions() => new()
    {
        StripDuplicateExtension = _stripExtensionCheck.Checked,
        ReplaceInvalidCharacters = _replaceInvalidCheck.Checked,
        AutoNumberDuplicates = _autoNumberCheck.Checked,
    };

    private void WireEvents()
    {
        _browseButton.Click += (_, _) => BrowseFolder();
        _reloadButton.Click += async (_, _) => await ReloadFolderAsync();
        _folderBox.KeyDown += async (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            await LoadFolderAsync(_folderBox.Text.Trim().Trim('"'));
        };
        _subfoldersCheck.CheckedChanged += async (_, _) => { if (!_loadingProfile) await ReloadFolderAsync(); };
        _hiddenCheck.CheckedChanged += async (_, _) => { if (!_loadingProfile) await ReloadFolderAsync(); };

        _searchTimer.Tick += (_, _) => { _searchTimer.Stop(); RefreshView(); };
        _planTimer.Tick += (_, _) => { _planTimer.Stop(); BuildPlanNow(); };
        _searchBox.TextChanged += (_, _) => { _searchTimer.Stop(); _searchTimer.Start(); };
        _extensionFilter.SelectedIndexChanged += (_, _) => RefreshView();

        _filesGrid.CellValueNeeded += FilesGrid_CellValueNeeded;
        _filesGrid.ColumnHeaderMouseClick += FilesGrid_ColumnHeaderMouseClick;
        _filesGrid.KeyDown += (_, e) =>
        {
            if (e.Control && e.KeyCode == Keys.C) { CopySelectedNames(); e.Handled = true; }
            else if (e.Control && e.KeyCode == Keys.A) { _filesGrid.SelectAll(); e.Handled = true; }
            else if (e.KeyCode == Keys.Space && !e.Control)
            {
                var sel = SelectedFiles();
                SetCheckedForSelection(!sel.All(IsChecked));
                e.Handled = e.SuppressKeyPress = true;
            }
        };
        _filesGrid.CellMouseClick += FilesGrid_CellMouseClick;
        _filesGrid.Resize += (_, _) => AdaptColumns();
        _previewGrid.Resize += (_, _) => AdaptColumns();
        // El detalle de cada fila siempre está disponible: como tooltip y en la barra de estado al seleccionarla.
        _previewGrid.CellToolTipTextNeeded += (_, e) =>
        {
            if (e.RowIndex >= 0 && e.RowIndex < _previewRows.Count) e.ToolTipText = _previewRows[e.RowIndex].Message;
        };
        _previewGrid.SelectionChanged += (_, _) =>
        {
            if (_previewGrid.SelectedRows.Count != 1) return;
            int r = _previewGrid.SelectedRows[0].Index;
            if (r >= 0 && r < _previewRows.Count && _previewRows[r].Message.Length > 0)
                SetStatus($"Fila {_previewRows[r].Row}: {_previewRows[r].Message}");
        };
        _filesGrid.CellFormatting += FilesGrid_CellFormatting;
        _filesGrid.CellPainting += FilesGrid_CellPainting;
        _checkAllButton.Click += (_, _) => SetChecked(_view, true);
        _uncheckAllButton.Click += (_, _) => SetChecked(_view, false);
        _filesGrid.SelectionChanged += (_, _) => UpdateFilesHeader();
        _copyAllButton.Click += (_, _) => CopyAllNames();
        _copyExtensionCheck.CheckedChanged += (_, _) => { if (_originalsAuto && _newNamesBox.TextLength == 0) FillOriginalsFromView(force: false); };

        _modePositionalButton.Click += (_, _) => SetMode(PlanMode.Positional);
        _modeMappingButton.Click += (_, _) => SetMode(PlanMode.Mapping);
        _modeAutoButton.Click += (_, _) => SetMode(PlanMode.Automatic);

        _originalsBox.TextChanged += (_, _) => { if (!_syncingScroll) SchedulePlan(); UpdateListCounts(); };
        _originalsBox.KeyPress += (_, _) => _originalsAuto = false;
        _originalsBox.Pasting += (_, e) => { _originalsAuto = false; e.Cancel = OfferTwoColumnPaste(); };
        _newNamesBox.TextChanged += (_, _) => { SchedulePlan(); UpdateListCounts(); };
        _newNamesBox.Pasting += (_, e) => e.Cancel = OfferTwoColumnPaste();
        _originalsBox.Scrolled += (_, _) => SyncScroll(_originalsBox, _newNamesBox);
        _newNamesBox.Scrolled += (_, _) => SyncScroll(_newNamesBox, _originalsBox);

        _mappingTable.RowChanged += (_, _) => SchedulePlan();
        _mappingTable.RowDeleted += (_, _) => SchedulePlan();
        _mappingTable.TableCleared += (_, _) => SchedulePlan();
        _mappingGrid.KeyDown += MappingGrid_KeyDown;
        _mappingGrid.RowPostPaint += (_, e) =>
        {
            if (e.RowIndex >= _mappingTable.Rows.Count) return;
            var r = new Rectangle(e.RowBounds.Left, e.RowBounds.Top, _mappingGrid.RowHeadersWidth - 8, e.RowBounds.Height);
            TextRenderer.DrawText(e.Graphics, (e.RowIndex + 1).ToString("N0"), Theme.Small, r, Theme.Muted, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        };
        _mappingGrid.CellEndEdit += (_, _) => SchedulePlan();

        foreach (Control c in new Control[] { _baseNameBox, _separatorBox })
            c.TextChanged += (_, _) => AutoOptionsChanged();
        _keepOriginalCheck.CheckedChanged += (_, _) => AutoOptionsChanged();
        _startNumber.ValueChanged += (_, _) => AutoOptionsChanged();
        _digitsNumber.ValueChanged += (_, _) => AutoOptionsChanged();
        _positionCombo.SelectedIndexChanged += (_, _) => AutoOptionsChanged();
        _numberingRadio.CheckedChanged += (_, _) => AutoOptionsChanged();

        foreach (var c in new[] { _stripExtensionCheck, _replaceInvalidCheck, _autoNumberCheck })
            c.CheckedChanged += (_, _) => SchedulePlan(immediate: true);

        _previewGrid.CellValueNeeded += PreviewGrid_CellValueNeeded;
        _previewGrid.CellPainting += PreviewGrid_CellPainting;
        _previewGrid.CellFormatting += PreviewGrid_CellFormatting;
        _previewGrid.Paint += PreviewGrid_Paint;
        _previewGrid.KeyDown += (_, e) => { if (e.Control && e.KeyCode == Keys.C) { CopyPreviewRows(); e.Handled = true; } };
        _previewFilter.SelectedIndexChanged += (_, _) => ApplyPreviewFilter();

        _renameButton.Click += async (_, _) => await RenameAsync();
        _undoButton.Click += async (_, _) => await UndoLastAsync();
        _exportPreviewButton.Click += (_, _) => ExportPreview();

        DragEnter += OnDragEnter;
        DragDrop += OnDragDrop;
        RegisterDropTargets(this);
    }

    private void RestoreWindowBounds()
    {
        if (_settings.WindowWidth > 0 && _settings.WindowHeight > 0 && _settings.WindowX != int.MinValue)
        {
            var bounds = new Rectangle(_settings.WindowX, _settings.WindowY, _settings.WindowWidth, _settings.WindowHeight);
            if (Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(bounds)))
            {
                StartPosition = FormStartPosition.Manual;
                Bounds = bounds;
            }
        }
        else
        {
            // Primera vez: en pantallas bajas (portátiles) se abre maximizada para aprovechar el espacio.
            var area = Screen.FromPoint(Cursor.Position).WorkingArea;
            Size = new Size(Math.Min(Width, area.Width - 40), Math.Min(Height, area.Height - 40));
            if (area.Height * 96 / DeviceDpi < 950) _settings.Maximized = true;
        }
        if (_settings.Maximized) WindowState = FormWindowState.Maximized;
    }

    protected override async void OnShown(EventArgs e)
    {
        base.OnShown(e);
        ApplySplitters();
        UpdateUndoButton();
        UpdatePreview();
        CheckInterruptedOperations();
        string? folder = _initialFolder ?? (Directory.Exists(_settings.LastFolder) ? _settings.LastFolder : null);
        if (folder != null) await LoadFolderAsync(folder);
    }

    private void ApplySplitters()
    {
        try
        {
            // Los mínimos se asignan aquí, cuando los paneles ya tienen su tamaño real.
            _leftSplit.Panel1MinSize = Theme.Scale(this, 280);
            _leftSplit.Panel2MinSize = Theme.Scale(this, 640);
            _rightSplit.Panel1MinSize = Theme.Scale(this, 280);
            _rightSplit.Panel2MinSize = Theme.Scale(this, 340);
            SetSplit(_leftSplit, _settings.FilesWidth);
            SetSplit(_rightSplit, _settings.NamesWidth);
        }
        catch (InvalidOperationException) { }

        static void SetSplit(SplitContainer split, double fraction)
        {
            int max = Math.Max(split.Panel1MinSize, split.Width - split.Panel2MinSize - split.SplitterWidth);
            split.SplitterDistance = Math.Clamp((int)(split.Width * fraction), split.Panel1MinSize, max);
        }
    }

    /// <summary>
    /// Columnas que se adaptan al ancho: en una columna angosta se ocultan las secundarias
    /// para que el nombre del archivo se lea completo, sin barra de desplazamiento horizontal.
    /// </summary>
    private void AdaptColumns()
    {
        double k = DeviceDpi / 96.0;
        int files = (int)(_filesGrid.ClientSize.Width / k);
        bool sub = _scan?.Options.IncludeSubfolders == true;
        _filesGrid.Columns["Type"]!.Visible = files >= 760;
        _filesGrid.Columns["Modified"]!.Visible = files >= 600;
        _filesGrid.Columns["Size"]!.Visible = files >= 470;
        _filesGrid.Columns["Extension"]!.Visible = files >= 380;
        _filesGrid.Columns["Folder"]!.Visible = sub && files >= 520;
        int preview = (int)(_previewGrid.ClientSize.Width / k);
        _previewGrid.Columns["Detail"]!.Visible = preview >= 760;
        _previewGrid.Columns["Row"]!.Visible = preview >= 470;
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (_busy)
        {
            e.Cancel = true;
            Msg.Show(this, "Espere a que termine la operación en curso.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        SaveSettings();
        base.OnFormClosing(e);
    }

    private void SaveSettings()
    {
        _settings.IncludeSubfolders = _subfoldersCheck.Checked;
        _settings.IncludeHidden = _hiddenCheck.Checked;
        _settings.CopyWithExtension = _copyExtensionCheck.Checked;
        _settings.Options = CurrentOptions();
        _settings.Numbering = CurrentNumbering();
        _settings.AutomaticFixExtensions = _fixExtensionsRadio.Checked;
        _settings.Mode = _mode;
        _settings.Maximized = WindowState == FormWindowState.Maximized;
        var b = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
        (_settings.WindowX, _settings.WindowY, _settings.WindowWidth, _settings.WindowHeight) = (b.X, b.Y, b.Width, b.Height);
        if (_leftSplit.Width > 0) _settings.FilesWidth = (double)_leftSplit.SplitterDistance / _leftSplit.Width;
        if (_rightSplit.Width > 0) _settings.NamesWidth = (double)_rightSplit.SplitterDistance / _rightSplit.Width;
        if (_scan != null) _settings.LastFolder = _scan.RootFolder;
        _settings.Save();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Control | Keys.O: BrowseFolder(); return true;
            case Keys.Control | Keys.Shift | Keys.O: OpenProfile(); return true;
            case Keys.Control | Keys.S: SaveProfile(); return true;
            case Keys.Control | Keys.F: _searchBox.Focus(); _searchBox.SelectAll(); return true;
            case Keys.F5: _ = ReloadFolderAsync(); return true;
            case Keys.F1: ShowHelp(); return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    // =====================================================================
    // Paso 1-2: carpeta y tabla de archivos
    // =====================================================================

    private async void BrowseFolder()
    {
        using var dlg = new FolderBrowserDialog
        {
            Description = "Seleccione la carpeta que contiene los archivos a renombrar",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = false,
        };
        string current = _scan?.RootFolder ?? _settings.LastFolder;
        if (Directory.Exists(current)) dlg.InitialDirectory = current;
        if (dlg.ShowDialog(this) == DialogResult.OK) await LoadFolderAsync(dlg.SelectedPath);
    }

    private Task ReloadFolderAsync() => _scan != null ? LoadFolderAsync(_scan.RootFolder) :
        Directory.Exists(_folderBox.Text.Trim()) ? LoadFolderAsync(_folderBox.Text.Trim()) : Task.CompletedTask;

    private async Task LoadFolderAsync(string folder)
    {
        if (_busy) return;
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
        {
            Msg.Show(this, $"No se encontró la carpeta:\n{folder}", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        var options = new ScanOptions { IncludeSubfolders = _subfoldersCheck.Checked, IncludeHidden = _hiddenCheck.Checked };
        SetBusy(true, "Leyendo la carpeta…");
        try
        {
            var sw = Stopwatch.StartNew();
            var scan = await Task.Run(() => FileScanner.Scan(folder, options));
            bool sameFolder = _scan != null && PathUtil.Same(_scan.RootFolder, scan.RootFolder);
            if (!sameFolder) _unchecked.Clear(); // carpeta nueva: todos los archivos empiezan marcados
            _scan = scan;
            _folderBox.Text = scan.RootFolder;
            _settings.LastFolder = scan.RootFolder;
            if (!sameFolder) _searchBox.Text = "";
            FillExtensionFilter(sameFolder);
            AdaptColumns();
            RefreshView();
            SetStatus($"Se encontraron {Theme.N(scan.Files.Count)} archivos en {sw.ElapsedMilliseconds:N0} ms." +
                      (scan.Warnings.Count > 0 ? $"  Atención: {scan.Warnings.Count} subcarpeta(s) no se pudieron leer." : ""));
        }
        catch (Exception ex)
        {
            Msg.Show(this, $"No se pudo leer la carpeta:\n{ErrorText.Describe(ex)}", Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void FillExtensionFilter(bool keepSelection)
    {
        string? previous = keepSelection ? _extensionFilter.SelectedItem as string : null;
        _extensionFilter.BeginUpdate();
        _extensionFilter.Items.Clear();
        _extensionFilter.Items.Add($"Todos los tipos ({Theme.N(_scan!.Files.Count)})");
        foreach (var g in _scan.Files.GroupBy(f => f.Extension.ToLowerInvariant()).OrderByDescending(g => g.Count()).ThenBy(g => g.Key))
            _extensionFilter.Items.Add($"{(g.Key.Length > 0 ? g.Key.ToUpperInvariant() : "(sin extensión)")} ({Theme.N(g.Count())})");
        int index = 0;
        if (previous != null)
        {
            string prefix = previous.Split(' ')[0];
            for (int i = 1; i < _extensionFilter.Items.Count; i++)
                if (((string)_extensionFilter.Items[i]!).StartsWith(prefix + " ", StringComparison.Ordinal)) index = i;
        }
        _extensionFilter.SelectedIndex = index;
        _extensionFilter.EndUpdate();
    }

    private string? SelectedExtension()
    {
        if (_extensionFilter.SelectedIndex <= 0 || _extensionFilter.SelectedItem is not string s) return null;
        string key = s[..s.LastIndexOf(" (", StringComparison.Ordinal)];
        return key == "(sin extensión)" ? "" : key;
    }

    /// <summary>Aplica búsqueda, filtro de tipo y orden a la tabla de archivos.</summary>
    private void RefreshView()
    {
        if (_scan == null) return;
        IEnumerable<FileEntry> q = _scan.Files;
        string? ext = SelectedExtension();
        if (ext != null) q = q.Where(f => f.Extension.Equals(ext, StringComparison.OrdinalIgnoreCase));
        string search = _searchBox.Text.Trim();
        if (search.Length > 0) q = q.Where(f => f.RelativePath.Contains(search, StringComparison.CurrentCultureIgnoreCase));

        var cmp = NaturalStringComparer.Instance;
        Comparison<FileEntry> comparison = _sortColumn switch
        {
            "Extension" => (a, b) => Tie(cmp.Compare(a.Extension, b.Extension), a, b),
            "Size" => (a, b) => Tie(a.Size.CompareTo(b.Size), a, b),
            "Type" => (a, b) => Tie(cmp.Compare(ShellInfo.TypeName(a.Extension), ShellInfo.TypeName(b.Extension)), a, b),
            "Modified" => (a, b) => Tie(a.Modified.CompareTo(b.Modified), a, b),
            "Folder" => (a, b) => Tie(cmp.Compare(a.RelativeDirectory, b.RelativeDirectory), a, b),
            _ => (a, b) => Tie(0, a, b),
        };
        var list = q.ToList();
        list.Sort((a, b) => _sortAscending ? comparison(a, b) : comparison(b, a));
        _view = list;

        foreach (DataGridViewColumn c in _filesGrid.Columns)
            c.HeaderCell.SortGlyphDirection = c.Name == _sortColumn ? (_sortAscending ? SortOrder.Ascending : SortOrder.Descending) : SortOrder.None;
        _filesGrid.RowCount = 0;
        _filesGrid.RowCount = _view.Count;
        _filesGrid.Invalidate();
        UpdateFilesHeader();
        UpdateAutoScope();

        if (_originalsAuto && _newNamesBox.TextLength == 0) FillOriginalsFromView(force: false);
        if (_mode == PlanMode.Automatic) SchedulePlan(immediate: true);
        else SchedulePlan();

        int Tie(int c, FileEntry a, FileEntry b)
        {
            if (c != 0) return c;
            int d = cmp.Compare(a.RelativeDirectory, b.RelativeDirectory);
            return d != 0 ? d : cmp.Compare(a.Name, b.Name);
        }
    }

    private void UpdateFilesHeader()
    {
        if (_scan == null) { _filesHeader.Detail = ""; return; }
        string shown = _view.Count == _scan.Files.Count ? $"{Theme.N(_view.Count)} archivos" : $"mostrando {Theme.N(_view.Count)} de {Theme.N(_scan.Files.Count)}";
        _filesHeader.Detail = $"{shown} · {Theme.N(_view.Count(IsChecked))} marcados para renombrar";
    }

    private void FilesGrid_CellValueNeeded(object? sender, DataGridViewCellValueEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _view.Count) return;
        var f = _view[e.RowIndex];
        e.Value = _filesGrid.Columns[e.ColumnIndex].Name switch
        {
            "Check" => IsChecked(f),
            "Icon" => ShellInfo.SmallIcon(f.Extension),
            "Name" => f.Name,
            "Extension" => f.Extension.TrimStart('.').ToUpperInvariant(),
            "Size" => Theme.FormatSize(f.Size),
            "Type" => ShellInfo.TypeName(f.Extension),
            "Modified" => f.Modified.ToString("dd/MM/yyyy HH:mm"),
            "Folder" => f.RelativeDirectory.Length == 0 ? "(raíz)" : f.RelativeDirectory,
            _ => null,
        };
    }

    private void FilesGrid_ColumnHeaderMouseClick(object? sender, DataGridViewCellMouseEventArgs e)
    {
        string name = _filesGrid.Columns[e.ColumnIndex].Name;
        if (name == "Check")
        {
            SetChecked(_view, !_view.All(IsChecked));
            return;
        }
        if (name == "Icon") return;
        if (_sortColumn == name) _sortAscending = !_sortAscending;
        else { _sortColumn = name; _sortAscending = true; }
        RefreshView();
    }

    // ---- Archivos marcados ----

    private bool IsChecked(FileEntry f) => !_unchecked.Contains(f.FullPath);

    /// <summary>Archivos marcados, en el orden de la tabla (por defecto: nombre A→Z).</summary>
    private List<FileEntry> MarkedView() => _view.Where(IsChecked).ToList();

    private void SetChecked(IEnumerable<FileEntry> files, bool check)
    {
        foreach (var f in files)
        {
            if (check) _unchecked.Remove(f.FullPath);
            else _unchecked.Add(f.FullPath);
        }
        CheckedChanged();
    }

    private void SetCheckedForSelection(bool check)
    {
        var files = SelectedFiles();
        if (files.Count == 0) { SetStatus("Seleccione una o más filas (clic, Mayús+clic o Ctrl+clic) y pulse Espacio para marcarlas."); return; }
        SetChecked(files, check);
    }

    private void CheckOnlySelection()
    {
        var files = SelectedFiles();
        if (files.Count == 0) return;
        foreach (var f in _scan?.Files ?? []) _unchecked.Add(f.FullPath);
        SetChecked(files, true);
    }

    private void CheckedChanged()
    {
        _filesGrid.Invalidate();
        UpdateFilesHeader();
        UpdateAutoScope();
        if (_originalsAuto && _newNamesBox.TextLength == 0) FillOriginalsFromView(force: false);
        else if (_mode == PlanMode.Positional && _newNamesBox.TextLength > 0)
            SetStatus("Cambió la selección de archivos. Si los nombres nuevos corresponden a la nueva selección, pulse «Traer de la tabla» en el paso 3.");
        SchedulePlan();
    }

    private void FilesGrid_CellMouseClick(object? sender, DataGridViewCellMouseEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _view.Count || e.Button != MouseButtons.Left) return;
        if (_filesGrid.Columns[e.ColumnIndex].Name != "Check") return;
        var f = _view[e.RowIndex];
        // Si la fila forma parte de varias seleccionadas, se aplica a todas ellas.
        var selected = SelectedFiles();
        var targets = selected.Count > 1 && selected.Contains(f) ? selected : [f];
        SetChecked(targets, !IsChecked(f));
    }

    /// <summary>Casillas con el estilo del sistema; la del encabezado refleja si todo está marcado.</summary>
    private void FilesGrid_CellPainting(object? sender, DataGridViewCellPaintingEventArgs e)
    {
        if (e.ColumnIndex < 0 || e.Graphics == null || _filesGrid.Columns[e.ColumnIndex].Name != "Check") return;
        bool isChecked;
        if (e.RowIndex < 0) isChecked = _view.Count > 0 && _view.All(IsChecked);
        else if (e.RowIndex < _view.Count) isChecked = IsChecked(_view[e.RowIndex]);
        else return;
        e.PaintBackground(e.CellBounds, e.RowIndex >= 0 && (e.State & DataGridViewElementStates.Selected) != 0);
        CheckPainter.Paint(e.Graphics, e.CellBounds, isChecked, Theme.Scale(_filesGrid, 16));
        e.Handled = true;
    }

    private void FilesGrid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _view.Count || e.CellStyle == null) return;
        if (!IsChecked(_view[e.RowIndex]))
        {
            e.CellStyle.ForeColor = Theme.Neutral;
            e.CellStyle.SelectionForeColor = Theme.Muted;
        }
    }

    private string NameForCopy(FileEntry f)
    {
        string text = _scan?.Options.IncludeSubfolders == true ? f.RelativePath : f.Name;
        return _copyExtensionCheck.Checked || f.Extension.Length == 0 ? text : text[..^f.Extension.Length];
    }

    private List<FileEntry> SelectedFiles() =>
        _filesGrid.SelectedRows.Cast<DataGridViewRow>().Select(r => r.Index).Where(i => i >= 0 && i < _view.Count).OrderBy(i => i).Select(i => _view[i]).ToList();

    private void CopyAllNames() => CopyNames(MarkedView(), "los nombres marcados");

    private void CopySelectedNames()
    {
        var files = SelectedFiles();
        if (files.Count == 0) { SetStatus("Seleccione uno o más archivos en la tabla para copiarlos."); return; }
        CopyNames(files, files.Count == 1 ? "el nombre" : "los nombres seleccionados");
    }

    private void CopyNames(List<FileEntry> files, string what)
    {
        if (files.Count == 0) { SetStatus("No hay archivos para copiar."); return; }
        var names = files.Select(NameForCopy).ToList();
        if (!ClipboardHelper.SetText(string.Join("\r\n", names)))
        {
            Msg.Show(this, "No se pudo acceder al portapapeles. Inténtelo de nuevo.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        SetStatus($"Se copió {what} ({Theme.N(names.Count)}). Péguelos en Excel, prepare los nombres nuevos y péguelos en el paso 3.");
        // La lista de originales del paso 3 queda igual a lo copiado, para que el orden coincida exactamente.
        SyncOriginalsWith(names);
    }

    private void SyncOriginalsWith(List<string> names)
    {
        string text = string.Join("\r\n", names);
        if (_originalsBox.Text == text) return;
        if (_newNamesBox.TextLength > 0 && _originalsBox.TextLength > 0)
        {
            var answer = Msg.Show(this,
                "Ya hay nombres nuevos escritos en el paso 3.\n\n¿Desea reemplazar la lista de «Nombres originales» por los " + Theme.N(names.Count) +
                " nombres que acaba de copiar?\n\n(Elija «Sí» si va a preparar los nombres nuevos a partir de esta copia.)",
                "Actualizar nombres originales", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (answer != DialogResult.Yes) return;
        }
        SetOriginalsText(text, auto: true);
    }

    private void FillOriginalsFromView(bool force)
    {
        if (_scan == null) return;
        string text = string.Join("\r\n", MarkedView().Select(NameForCopy));
        if (force && _newNamesBox.TextLength > 0 && _originalsBox.TextLength > 0 && _originalsBox.Text != text)
        {
            if (Msg.Show(this, "Se reemplazará la lista de nombres originales por los archivos marcados, en el orden de la tabla.\nVerifique que los nombres nuevos sigan ese mismo orden.\n\n¿Continuar?",
                    "Traer de la tabla", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        }
        SetOriginalsText(text, auto: true);
    }

    private void SetOriginalsText(string text, bool auto)
    {
        _originalsBox.Text = text;
        _originalsAuto = auto;
    }

    private void RevealSelectedFile()
    {
        var f = SelectedFiles().FirstOrDefault();
        if (f != null) Reveal(f.FullPath);
    }

    private static void Reveal(string path)
    {
        try { Process.Start("explorer.exe", $"/select,\"{path}\""); } catch (Exception) { }
    }

    // =====================================================================
    // Paso 3: nuevos nombres
    // =====================================================================

    private void SetMode(PlanMode mode, bool rebuild = true)
    {
        _mode = mode;
        _modePositionalButton.Checked = mode == PlanMode.Positional;
        _modeMappingButton.Checked = mode == PlanMode.Mapping;
        _modeAutoButton.Checked = mode == PlanMode.Automatic;
        _positionalPanel.Visible = mode == PlanMode.Positional;
        _mappingPanel.Visible = mode == PlanMode.Mapping;
        _autoPanel.Visible = mode == PlanMode.Automatic;
        _modeHint.Text = mode switch
        {
            PlanMode.Positional => "La línea 1 de los originales se relaciona con la línea 1 de los nuevos, la 2 con la 2… Marque los archivos (paso 2), copie sus nombres, prepare los nuevos en Excel y péguelos a la derecha.",
            PlanMode.Mapping => "Pegue desde Excel dos columnas (nombre original | nuevo nombre) o cargue un .xlsx/.csv. Se relacionan por nombre, en cualquier orden.",
            _ => "Genere los nombres automáticamente para los archivos marcados en el paso 2, en el orden de la tabla.",
        };
        _tips.SetToolTip(_modeHint, _modeHint.Text);
        if (rebuild) SchedulePlan(immediate: true);
    }

    private void UpdateListCounts()
    {
        int o = TextTable.ParseLines(_originalsBox.Text).Count;
        int n = TextTable.ParseLines(_newNamesBox.Text).Count;
        bool mismatch = o > 0 && n > 0 && o != n;
        _originalsCount.Text = $"{Theme.N(o)} nombres · línea {Theme.N(_originalsBox.CaretLine)}";
        _newNamesCount.Text = $"{Theme.N(n)} nombres · línea {Theme.N(_newNamesBox.CaretLine)}" + (mismatch ? "  ·  cantidades distintas" : "");
        _newNamesCount.ForeColor = mismatch ? Theme.Warning : Theme.Muted;
    }

    private void SyncScroll(SyncTextBox from, SyncTextBox to)
    {
        if (_syncingScroll) return;
        BeginInvoke(() =>
        {
            _syncingScroll = true;
            try { to.ScrollToLine(from.FirstVisibleLine); }
            finally { _syncingScroll = false; }
            UpdateListCounts();
        });
    }

    private void PasteIntoNewNames()
    {
        string text = ClipboardHelper.GetText();
        if (text.Length == 0) { SetStatus("El portapapeles no contiene texto."); return; }
        if (text.Contains('\t') && OfferTwoColumnPaste()) return;
        _newNamesBox.Text = SyncTextBox.NormalizeNewLines(text);
        _newNamesBox.Focus();
    }

    /// <summary>Si el portapapeles trae dos columnas, ofrece usarlas en la tabla de correspondencia. Devuelve true si lo hizo.</summary>
    private bool OfferTwoColumnPaste()
    {
        string text = ClipboardHelper.GetText();
        if (!text.Contains('\t')) return false;
        var rows = TextTable.Parse(text);
        if (rows.Count == 0 || rows.All(r => r.Length < 2)) return false;
        var answer = Msg.Show(this,
            $"El texto copiado tiene {rows.Max(r => r.Length)} columnas ({Theme.N(rows.Count)} filas).\n\n" +
            "¿Desea usarlo como «Tabla de correspondencia» (columna 1 = nombre original, columna 2 = nuevo nombre)?",
            "Se detectaron columnas", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (answer != DialogResult.Yes) return false;
        LoadMappingPairs(NameTable.FromClipboardText(text), "el portapapeles");
        return true;
    }

    private void MappingGrid_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Control && e.KeyCode == Keys.V)
        {
            PasteIntoMapping(fromButton: false);
            e.Handled = true;
        }
        else if (e.KeyCode == Keys.Delete && !_mappingGrid.IsCurrentCellInEditMode)
        {
            foreach (DataGridViewCell cell in _mappingGrid.SelectedCells)
                if (cell.RowIndex < _mappingTable.Rows.Count) _mappingTable.Rows[cell.RowIndex][cell.ColumnIndex] = "";
            e.Handled = true;
        }
    }

    /// <summary>Pega celdas copiadas de Excel en la tabla de correspondencia.</summary>
    private void PasteIntoMapping(bool fromButton)
    {
        string text = ClipboardHelper.GetText();
        var rows = TextTable.Parse(text);
        if (rows.Count == 0) { SetStatus("El portapapeles no contiene texto para pegar."); return; }
        int width = rows.Max(r => r.Length);

        if (fromButton || width >= 2)
        {
            if (width >= 2)
            {
                if (_mappingTable.Rows.Count > 0 && !ConfirmClearMapping("Se reemplazará el contenido actual de la tabla.")) return;
                LoadMappingPairs(NameTable.FromRows(rows), "el portapapeles");
                return;
            }
            if (fromButton && _mappingGrid.CurrentCell == null)
            {
                Msg.Show(this, "Lo copiado tiene una sola columna. Seleccione la celda donde desea pegar (por ejemplo la primera celda de «Nuevo nombre») y vuelva a pegar.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
        }

        // Una columna: se pega desde la celda seleccionada hacia abajo.
        _mappingGrid.EndEdit();
        int startRow = Math.Max(0, _mappingGrid.CurrentCell?.RowIndex ?? 0);
        int col = Math.Clamp(_mappingGrid.CurrentCell?.ColumnIndex ?? 0, 0, 1);
        _mappingTable.BeginLoadData();
        while (_mappingTable.Rows.Count < startRow + rows.Count) _mappingTable.Rows.Add("", "");
        for (int i = 0; i < rows.Count; i++)
            _mappingTable.Rows[startRow + i][col] = rows[i].Length > 0 ? rows[i][0] : "";
        _mappingTable.EndLoadData();
        SetStatus($"Se pegaron {Theme.N(rows.Count)} celdas en la columna «{(col == 0 ? "Nombre original" : "Nuevo nombre")}» desde la fila {startRow + 1}.");
        SchedulePlan(immediate: true);
    }

    private void LoadMappingPairs(List<NamePair> pairs, string source)
    {
        _mappingTable.BeginLoadData();
        _mappingTable.Rows.Clear();
        foreach (var p in pairs) _mappingTable.Rows.Add(p.OriginalText ?? "", p.NewText ?? "");
        _mappingTable.EndLoadData();
        SetMode(PlanMode.Mapping);
        _mappingCount.Text = $"{Theme.N(pairs.Count)} filas cargadas desde {source}.";
        SetStatus($"Se cargaron {Theme.N(pairs.Count)} pares de nombres desde {source}.");
        SchedulePlan(immediate: true);
    }

    private bool ConfirmClearMapping(string? message = null)
    {
        if (_mappingTable.Rows.Count == 0) return true;
        return Msg.Show(this, (message ?? "Se vaciará la tabla de correspondencia.") + "\n\n¿Continuar?", Text,
            MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
    }

    private void LoadMappingFile(string? path = null)
    {
        if (path == null)
        {
            using var dlg = new OpenFileDialog
            {
                Title = "Cargar lista de nombres",
                Filter = "Excel o CSV (*.xlsx;*.xlsm;*.csv;*.txt)|*.xlsx;*.xlsm;*.csv;*.txt|Todos los archivos (*.*)|*.*",
            };
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            path = dlg.FileName;
        }
        try
        {
            var pairs = NameTable.LoadFile(path);
            if (pairs.Count == 0)
            {
                Msg.Show(this, "El archivo no contiene filas con nombres.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (_mappingTable.Rows.Count > 0 && !ConfirmClearMapping("Se reemplazará el contenido actual de la tabla.")) return;
            LoadMappingPairs(pairs, Path.GetFileName(path));
        }
        catch (Exception ex)
        {
            Msg.Show(this, $"No se pudo leer el archivo:\n{(ex is InvalidDataException ? ex.Message : ErrorText.Describe(ex))}", Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void FillMappingFromView()
    {
        if (_scan == null) { SetStatus("Primero seleccione una carpeta."); return; }
        if (_mappingTable.Rows.Count > 0 && !ConfirmClearMapping("Se reemplazará el contenido actual de la tabla.")) return;
        _mappingTable.BeginLoadData();
        _mappingTable.Rows.Clear();
        foreach (var f in MarkedView()) _mappingTable.Rows.Add(NameForCopy(f), "");
        _mappingTable.EndLoadData();
        if (_mappingGrid.Rows.Count > 0 && _mappingGrid.Columns.Count > 1) _mappingGrid.CurrentCell = _mappingGrid.Rows[0].Cells[1];
        _mappingGrid.Focus();
        _mappingCount.Text = "Escriba los nombres nuevos o pegue una columna desde Excel en «Nuevo nombre» (seleccione la primera celda y Ctrl+V).";
        SchedulePlan(immediate: true);
    }

    private void AutoOptionsChanged()
    {
        if (_loadingProfile) return;
        _numberingOptionsPanel.Enabled = _numberingRadio.Checked;
        _baseNameBox.Enabled = !_keepOriginalCheck.Checked;
        UpdateAutoScope();
        if (_mode == PlanMode.Automatic) SchedulePlan();
    }

    private void UpdateAutoScope()
    {
        var o = CurrentNumbering();
        var marked = MarkedView();
        string stem = o.KeepOriginalName ? (marked.FirstOrDefault()?.BaseName ?? "Archivo") : FileNameRules.CleanInput(o.BaseName);
        string ext = marked.FirstOrDefault()?.Extension ?? ".pdf";
        _autoExample.Text = "Ejemplo:  " + NameGenerator.NumberedName(stem, o.Start, o) + ext + ",  " + NameGenerator.NumberedName(stem, o.Start + 1, o) + ext + ",  …";
        _autoScope.Text = $"Se aplica a los {Theme.N(marked.Count)} archivos marcados en el paso 2, en el orden de la tabla (por defecto A→Z). " +
                          "Desmarque los que no desea cambiar; haga clic en un encabezado para cambiar el orden.";
    }

    // =====================================================================
    // Paso 4: vista previa
    // =====================================================================

    private void SchedulePlan(bool immediate = false)
    {
        if (_loadingProfile) return;
        _planTimer.Stop();
        if (immediate) BuildPlanNow();
        else _planTimer.Start();
    }

    private List<NamePair> CurrentPairs(out int originalCount, out int newCount)
    {
        originalCount = newCount = 0;
        switch (_mode)
        {
            case PlanMode.Positional:
                var o = TextTable.ParseLines(_originalsBox.Text);
                var n = TextTable.ParseLines(_newNamesBox.Text);
                originalCount = o.Count;
                newCount = n.Count;
                return n.Count == 0 ? [] : PairFactory.FromLists(o, n);
            case PlanMode.Mapping:
                var pairs = new List<NamePair>(_mappingTable.Rows.Count);
                for (int i = 0; i < _mappingTable.Rows.Count; i++)
                {
                    var r = _mappingTable.Rows[i];
                    if (r.RowState == DataRowState.Deleted) continue;
                    pairs.Add(new NamePair(i + 1, r[0] as string, r[1] as string));
                }
                return pairs;
            default:
                return _fixExtensionsRadio.Checked
                    ? NameGenerator.FixDuplicateExtensions(MarkedView())
                    : NameGenerator.Sequential(MarkedView(), CurrentNumbering());
        }
    }

    private void BuildPlanNow()
    {
        _planTimer.Stop();
        if (_scan == null) { _plan = null; UpdatePreview(); return; }
        var pairs = CurrentPairs(out int o, out int n);
        _plan = PlanBuilder.Build(pairs, _scan, CurrentOptions(), _mode, IsChecked);
        _plan.OriginalLineCount = o;
        _plan.NewLineCount = n;
        UpdatePreview();
    }

    private void UpdatePreview()
    {
        var p = _plan;
        _chipTotal.Value = Theme.N(p?.Total ?? 0);
        _chipReady.Value = Theme.N(p?.ReadyCount ?? 0);
        _chipWarnings.Value = Theme.N(p?.WarningCount ?? 0);
        _chipErrors.Value = Theme.N(p?.ErrorCount ?? 0);
        _chipSkipped.Value = Theme.N((p?.UnchangedCount ?? 0) + (p?.NoNewNameCount ?? 0));
        _chipWarnings.Visible = (p?.WarningCount ?? 0) > 0;

        var messages = new List<string>();
        var kind = BannerKind.Info;
        if (p != null)
        {
            if (p.HasCountMismatch)
            {
                messages.Add($"Las listas no tienen la misma cantidad de líneas: {Theme.N(p.OriginalLineCount)} originales y {Theme.N(p.NewLineCount)} nuevos. " +
                             "Revise que el orden coincida: la línea 1 se relaciona con la línea 1, la 2 con la 2…");
                kind = BannerKind.Warning;
            }
            if (p.ErrorCount > 0)
            {
                messages.Add($"{Theme.N(p.ErrorCount)} fila(s) con errores no se renombrarán. Use el filtro «Solo errores» para revisarlas.");
                kind = BannerKind.Error;
            }
            if (p.Mode == PlanMode.Mapping && p.Total > 0 && p.UnreferencedFileCount > 0)
                messages.Add($"{Theme.N(p.UnreferencedFileCount)} archivo(s) de la carpeta no están en la tabla: no se modificarán.");
        }
        if (messages.Count > 0) _banner.ShowMessage(string.Join(Environment.NewLine, messages), kind);
        else _banner.HideMessage();

        _previewHeader.Detail = "";
        int ready = p?.ReadyCount ?? 0;
        _renameButton.Text = ready > 0 ? $"RENOMBRAR {Theme.N(ready)} ARCHIVO{(ready == 1 ? "" : "S")}" : "RENOMBRAR ARCHIVOS";
        _renameButton.Enabled = ready > 0 && !_busy;
        _exportPreviewButton.Enabled = (p?.Total ?? 0) > 0;
        ApplyPreviewFilter();
    }

    private void ApplyPreviewFilter()
    {
        IEnumerable<PlanItem> items = _plan?.Items ?? [];
        items = _previewFilter.SelectedIndex switch
        {
            1 => items.Where(i => i.Status == PlanStatus.Ready),
            2 => items.Where(i => i.Status == PlanStatus.Error),
            3 => items.Where(i => i.Status == PlanStatus.Warning),
            4 => items.Where(i => i.Status is PlanStatus.Unchanged or PlanStatus.NoNewName),
            _ => items,
        };
        _previewRows = items.ToList();
        _previewGrid.RowCount = 0;
        _previewGrid.RowCount = _previewRows.Count;
        _previewGrid.Invalidate();
    }

    private void PreviewGrid_CellValueNeeded(object? sender, DataGridViewCellValueEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _previewRows.Count) return;
        var item = _previewRows[e.RowIndex];
        e.Value = _previewGrid.Columns[e.ColumnIndex].Name switch
        {
            "Row" => item.Row.ToString("N0"),
            "Original" => item.OriginalDisplay,
            "Arrow" => Theme.Glyph.Arrow,
            "New" => item.NewDisplay,
            "Status" => StatusLabel(item),
            "Detail" => item.Message,
            _ => null,
        };
    }

    private static string StatusLabel(PlanItem item) => item.Issue == PlanIssue.NotSelected ? "No marcado" : Theme.StatusText(item.Status);

    private void PreviewGrid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _previewRows.Count || e.CellStyle == null) return;
        var item = _previewRows[e.RowIndex];
        e.CellStyle.BackColor = Theme.StatusSoft(item.Status);
        string col = _previewGrid.Columns[e.ColumnIndex].Name;
        if (col == "New" && item.Status == PlanStatus.Error) e.CellStyle.ForeColor = Theme.Danger;
        if (col == "New" && !item.WillRename && item.Status != PlanStatus.Error) e.CellStyle.ForeColor = Theme.Muted;
        if (col == "Detail" && item.Status == PlanStatus.Error) e.CellStyle.ForeColor = Theme.Blend(Theme.Danger, Color.White, 0.75);
    }

    /// <summary>Dibuja el estado como una etiqueta de color.</summary>
    private void PreviewGrid_CellPainting(object? sender, DataGridViewCellPaintingEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _previewRows.Count || e.Graphics == null) return;
        if (_previewGrid.Columns[e.ColumnIndex].Name != "Status") return;
        var item = _previewRows[e.RowIndex];
        e.PaintBackground(e.CellBounds, true);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        string text = StatusLabel(item);
        var size = TextRenderer.MeasureText(text, Theme.Small, Size.Empty, TextFormatFlags.NoPadding);
        int padX = Theme.Scale(_previewGrid, 8);
        int h = size.Height + Theme.Scale(_previewGrid, 6);
        var rect = new Rectangle(e.CellBounds.X + Theme.Scale(_previewGrid, 6), e.CellBounds.Y + (e.CellBounds.Height - h) / 2, size.Width + padX * 2, h);
        var color = item.Issue == PlanIssue.NotSelected || item.Status is PlanStatus.Unchanged or PlanStatus.NoNewName ? Theme.Muted : Theme.StatusColor(item.Status);
        using (var path = Theme.RoundRect(rect, h / 2f))
        using (var b = new SolidBrush(Theme.Blend(color, Theme.Surface, 0.16)))
        using (var pen = new Pen(Theme.Blend(color, Theme.Surface, 0.32)))
        {
            g.FillPath(b, path);
            g.DrawPath(pen, path);
        }
        TextRenderer.DrawText(g, text, Theme.Small, rect, color, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        e.Handled = true;
    }

    private void PreviewGrid_Paint(object? sender, PaintEventArgs e)
    {
        if (_previewGrid.RowCount > 0) return;
        string message = _scan == null
            ? "Seleccione una carpeta (paso 1) para comenzar."
            : _plan == null || _plan.Total == 0
                ? _mode switch
                {
                    PlanMode.Positional => "Pegue los nuevos nombres en el paso 3 para ver aquí la correspondencia.",
                    PlanMode.Mapping => "Pegue o cargue la tabla de nombres en el paso 3 para ver aquí la correspondencia.",
                    _ => _fixExtensionsRadio.Checked ? "Ningún archivo visible tiene extensiones duplicadas." : "No hay archivos visibles para numerar.",
                }
                : "Ninguna fila coincide con el filtro seleccionado.";
        var r = _previewGrid.ClientRectangle;
        r.Y += _previewGrid.ColumnHeadersHeight;
        r.Height -= _previewGrid.ColumnHeadersHeight;
        TextRenderer.DrawText(e.Graphics, message, Theme.Section, r, Theme.Neutral, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
    }

    private List<PlanItem> SelectedPreviewItems() =>
        _previewGrid.SelectedRows.Cast<DataGridViewRow>().Select(r => r.Index).Where(i => i >= 0 && i < _previewRows.Count).OrderBy(i => i).Select(i => _previewRows[i]).ToList();

    private void CopyPreviewRows()
    {
        var items = SelectedPreviewItems();
        if (items.Count == 0) return;
        ClipboardHelper.SetText(string.Join("\r\n", items.Select(i => $"{i.Row}\t{i.OriginalDisplay}\t{i.NewDisplay}\t{Theme.StatusText(i.Status)}\t{i.Message}")));
        SetStatus($"Se copiaron {Theme.N(items.Count)} filas de la vista previa.");
    }

    private void CopyPreviewNewNames()
    {
        var items = SelectedPreviewItems();
        if (items.Count == 0) return;
        ClipboardHelper.SetText(string.Join("\r\n", items.Select(i => i.NewDisplay)));
        SetStatus($"Se copiaron {Theme.N(items.Count)} nombres nuevos.");
    }

    private void RevealPreviewFile()
    {
        var item = SelectedPreviewItems().FirstOrDefault();
        if (item?.Source != null) Reveal(item.Source.FullPath);
    }

    private void ExportPreview()
    {
        if (_plan == null || _plan.Total == 0) return;
        string? path = AskSavePath("vista_previa_renombrado");
        if (path == null) return;
        try
        {
            ReportExporter.SavePlan(path, _plan);
            SetStatus($"Vista previa exportada: {path}");
        }
        catch (Exception ex)
        {
            Msg.Show(this, $"No se pudo guardar el archivo:\n{ErrorText.Describe(ex)}", Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    internal string? AskSavePath(string baseName) => Dialogs.AskSavePath(this, _settings, baseName);

    // =====================================================================
    // Renombrar / deshacer
    // =====================================================================

    private async Task RenameAsync()
    {
        if (_busy || _plan == null || _scan == null || _plan.ReadyCount == 0) return;
        BuildPlanNow();
        string signature = _plan!.Signature;

        // Se vuelve a leer la carpeta: si algo cambió desde la vista previa, se avisa en lugar de continuar.
        SetBusy(true, "Verificando la carpeta antes de renombrar…");
        ScanResult fresh;
        try { fresh = await Task.Run(() => FileScanner.Scan(_scan.RootFolder, _scan.Options)); }
        catch (Exception ex)
        {
            SetBusy(false);
            Msg.Show(this, $"No se pudo leer la carpeta:\n{ErrorText.Describe(ex)}", Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        SetBusy(false);
        _scan = fresh;
        RefreshView();
        BuildPlanNow();
        if (_plan == null || _plan.Signature != signature)
        {
            Msg.Show(this, "El contenido de la carpeta cambió desde la última vista previa.\n\nSe actualizó la vista previa: revísela y vuelva a pulsar «RENOMBRAR».",
                "La carpeta cambió", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (_plan.ReadyCount == 0) return;

        using (var confirm = new ConfirmDialog(_plan))
            if (confirm.ShowDialog(this) != DialogResult.OK) return;

        var ops = _plan.GetOperations();
        string root = _scan.RootFolder;
        OperationResult result;
        SetBusy(true, "Renombrando archivos…");
        try
        {
            result = ProgressDialog.Run(this, "Renombrando archivos", true, (progress, ct) => _executor.Execute(ops, root, OperationKind.Rename, null, progress, ct));
        }
        catch (Exception ex)
        {
            SetBusy(false);
            Msg.Show(this, $"Ocurrió un error inesperado:\n{ex.Message}\n\nRevise el Historial: cada paso quedó registrado.", Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            await ReloadFolderAsync();
            return;
        }
        SetBusy(false);
        await ReloadFolderAsync();
        UpdateUndoButton();
        using var rd = new ResultDialog(result, this);
        rd.ShowDialog(this);
    }

    private async Task UndoLastAsync()
    {
        if (_busy) return;
        var log = _history.GetLastRename();
        if (log == null || !log.CanUndo)
        {
            Msg.Show(this, "No hay ningún renombrado pendiente de deshacer.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            UpdateUndoButton();
            return;
        }
        await UndoAsync(log);
    }

    internal async Task UndoAsync(OperationLog log)
    {
        string message = $"Se devolverán a su nombre anterior {Theme.N(log.UndoableCount)} archivo(s) renombrados el {log.Started:dd/MM/yyyy} a las {log.Started:HH:mm} en:\n{log.RootFolder}\n\n¿Desea continuar?";
        if (Msg.Show(this, message, "Deshacer renombrado", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        OperationResult result;
        SetBusy(true, "Deshaciendo…");
        try
        {
            result = ProgressDialog.Run(this, "Deshaciendo el renombrado", true, (progress, ct) => _executor.Undo(log, progress, ct));
        }
        finally
        {
            SetBusy(false);
        }
        if (_scan != null && PathUtil.Same(_scan.RootFolder, log.RootFolder)) await ReloadFolderAsync();
        UpdateUndoButton();
        using var rd = new ResultDialog(result, this);
        rd.ShowDialog(this);
    }

    internal void UpdateUndoButton()
    {
        OperationLog? last = null;
        try { last = _history.GetLastRename(); } catch (Exception) { }
        bool can = last?.CanUndo == true;
        _undoButton.Enabled = can && !_busy;
        _tips.SetToolTip(_undoButton, can
            ? $"Deshacer último renombrado: revierte el renombrado del {last!.Started:dd/MM/yyyy HH:mm} ({Theme.N(last.UndoableCount)} archivos) en {last.RootFolder}"
            : "Deshacer último renombrado: no hay renombrados para deshacer.");
        _statusRight.Text = last != null ? $"Último renombrado: {last.Started:dd/MM/yyyy HH:mm} · {last.StateText}" : "";
    }

    /// <summary>Al iniciar, revisa si el programa se cerró en medio de un renombrado y ofrece restaurar.</summary>
    private void CheckInterruptedOperations()
    {
        List<OperationLog> pending;
        try { pending = _history.GetInterrupted(); } catch (Exception) { return; }
        foreach (var log in pending)
        {
            var answer = Msg.Show(this,
                $"El programa se cerró mientras trabajaba con {Theme.N(log.Items.Count)} archivo(s) el {log.Started:dd/MM/yyyy HH:mm} en:\n{log.RootFolder}\n\n" +
                "Sí: restaurar los nombres que tenían antes de esa operación (recomendado).\n" +
                "No: dejar los archivos como están y cerrar este aviso.\n" +
                "Cancelar: volver a preguntar la próxima vez.",
                "Operación interrumpida", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning);
            if (answer == DialogResult.Yes)
            {
                var result = ProgressDialog.Run(this, "Restaurando nombres", false, (progress, _) => _executor.Recover(log, progress));
                using var rd = new ResultDialog(result, this);
                rd.ShowDialog(this);
            }
            else if (answer == DialogResult.No)
            {
                RenameExecutor.Dismiss(log);
            }
        }
    }

    private void SetBusy(bool busy, string? status = null)
    {
        _busy = busy;
        UseWaitCursor = busy;
        foreach (var c in new Control[] { _browseButton, _reloadButton, _subfoldersCheck, _hiddenCheck, _folderBox })
            c.Enabled = !busy;
        _renameButton.Enabled = !busy && (_plan?.ReadyCount ?? 0) > 0;
        if (busy) _undoButton.Enabled = false;
        else UpdateUndoButton(); // al terminar, el botón Deshacer vuelve a reflejar si hay algo que deshacer
        if (status != null) SetStatus(status);
    }

    internal void SetStatus(string text) => _statusLabel.Text = text;

    // ---- Utilidades para las capturas de prueba (Program --captura) ----
    internal void ShowOnlyErrors() => _previewFilter.SelectedIndex = 2;
    internal RenamePlan? CurrentPlan => _plan;
    internal void SetModeForTest(PlanMode mode) => SetMode(mode);
    internal void LoadMappingForTest(string path) => LoadMappingFile(path);
    internal OperationResult ExecuteForTest() => _executor.Execute(_plan!.GetOperations(), _scan!.RootFolder);
    internal Task ReloadForTest() => ReloadFolderAsync();

    /// <summary>Simula: desmarcar archivos (la lista de originales se llena con los marcados, A→Z) y pegar nombres nuevos.</summary>
    internal void SelectionDemoForTest(Func<FileEntry, bool> uncheck, Func<int, string> newName)
    {
        SetMode(PlanMode.Positional);
        _newNamesBox.Clear();
        _originalsAuto = true;
        SetChecked(_scan!.Files.Where(uncheck).ToList(), false);
        int count = MarkedView().Count;
        _newNamesBox.Text = string.Join(Environment.NewLine, Enumerable.Range(1, count).Select(newName));
        BuildPlanNow();
    }

    // =====================================================================
    // Procesos guardados, historial y ayuda
    // =====================================================================

    private void SaveProfile()
    {
        using var dlg = new SaveFileDialog
        {
            Title = "Guardar proceso de renombrado",
            Filter = "Proceso de renombrado (*.renombrador)|*.renombrador",
            FileName = "proceso" + RenameProfile.FileExtension,
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        var profile = new RenameProfile
        {
            FolderPath = _scan?.RootFolder ?? _folderBox.Text,
            IncludeSubfolders = _subfoldersCheck.Checked,
            Mode = _mode,
            OriginalsText = _originalsBox.Text,
            NewNamesText = _newNamesBox.Text,
            Pairs = _mappingTable.Rows.Cast<DataRow>().Where(r => r.RowState != DataRowState.Deleted)
                .Select(r => new ProfilePair { Original = r[0] as string ?? "", New = r[1] as string ?? "" }).ToList(),
            AutomaticFixExtensions = _fixExtensionsRadio.Checked,
            UncheckedFiles = _scan?.Files.Where(f => !IsChecked(f)).Select(f => f.RelativePath).ToList() ?? [],
            Numbering = CurrentNumbering(),
            Options = CurrentOptions(),
        };
        try
        {
            profile.Save(dlg.FileName);
            SetStatus($"Proceso guardado: {dlg.FileName}");
        }
        catch (Exception ex)
        {
            Msg.Show(this, $"No se pudo guardar:\n{ex.Message}", Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async void OpenProfile()
    {
        using var dlg = new OpenFileDialog { Title = "Abrir proceso de renombrado", Filter = "Proceso de renombrado (*.renombrador)|*.renombrador|Todos los archivos (*.*)|*.*" };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        await OpenProfileAsync(dlg.FileName);
    }

    internal async Task OpenProfileAsync(string path)
    {
        RenameProfile profile;
        try { profile = RenameProfile.Load(path); }
        catch (Exception ex)
        {
            Msg.Show(this, $"No se pudo abrir el proceso:\n{ex.Message}", Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        _loadingProfile = true;
        try
        {
            _subfoldersCheck.Checked = profile.IncludeSubfolders;
            _stripExtensionCheck.Checked = profile.Options.StripDuplicateExtension;
            _replaceInvalidCheck.Checked = profile.Options.ReplaceInvalidCharacters;
            _autoNumberCheck.Checked = profile.Options.AutoNumberDuplicates;
            ApplyNumbering(profile.Numbering, profile.AutomaticFixExtensions);
            _newNamesBox.Text = SyncTextBox.NormalizeNewLines(profile.NewNamesText);
            SetOriginalsText(SyncTextBox.NormalizeNewLines(profile.OriginalsText), auto: false);
            _mappingTable.BeginLoadData();
            _mappingTable.Rows.Clear();
            foreach (var p in profile.Pairs) _mappingTable.Rows.Add(p.Original, p.New);
            _mappingTable.EndLoadData();
        }
        finally
        {
            _loadingProfile = false;
        }
        SetMode(profile.Mode, rebuild: false);
        if (Directory.Exists(profile.FolderPath))
        {
            await LoadFolderAsync(profile.FolderPath);
            if (_scan != null)
            {
                _unchecked.Clear();
                foreach (var rel in profile.UncheckedFiles) _unchecked.Add(PathUtil.Combine(_scan.RootFolder, rel));
                _filesGrid.Invalidate();
                UpdateFilesHeader();
                UpdateAutoScope();
            }
        }
        else if (!string.IsNullOrEmpty(profile.FolderPath))
            Msg.Show(this, $"La carpeta guardada en el proceso ya no existe:\n{profile.FolderPath}\n\nSeleccione la carpeta manualmente.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
        UpdateListCounts();
        BuildPlanNow();
        SetStatus($"Proceso cargado: {Path.GetFileName(path)}");
    }

    private void ShowHistory()
    {
        using var form = new HistoryForm(_history, this);
        form.ShowDialog(this);
        UpdateUndoButton();
    }

    private void ShowHelp()
    {
        using var form = new HelpForm();
        form.ShowDialog(this);
    }

    // =====================================================================
    // Arrastrar y soltar
    // =====================================================================

    private void RegisterDropTargets(Control parent)
    {
        foreach (Control c in parent.Controls)
        {
            if (c is TextBoxBase) continue;
            c.AllowDrop = true;
            c.DragEnter += OnDragEnter;
            c.DragDrop += OnDragDrop;
            RegisterDropTargets(c);
        }
    }

    private void OnDragEnter(object? sender, DragEventArgs e)
    {
        e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true && !_busy ? DragDropEffects.Copy : DragDropEffects.None;
    }

    private async void OnDragDrop(object? sender, DragEventArgs e)
    {
        if (_busy || e.Data?.GetData(DataFormats.FileDrop) is not string[] paths || paths.Length == 0) return;
        string first = paths[0];
        if (Directory.Exists(first))
        {
            await LoadFolderAsync(first);
            return;
        }
        if (!File.Exists(first)) return;
        string ext = Path.GetExtension(first).ToLowerInvariant();
        if (paths.Length == 1 && ext is ".renombrador")
        {
            await OpenProfileAsync(first);
            return;
        }
        if (paths.Length == 1 && ext is ".xlsx" or ".xlsm" or ".csv")
        {
            var answer = Msg.Show(this,
                $"¿Qué desea hacer con «{Path.GetFileName(first)}»?\n\nSí: cargarlo como lista de nombres (tabla de correspondencia).\nNo: abrir la carpeta que lo contiene.",
                "Archivo soltado", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (answer == DialogResult.Yes) { LoadMappingFile(first); return; }
            if (answer == DialogResult.Cancel) return;
        }
        string? folder = Path.GetDirectoryName(first);
        if (folder != null) await LoadFolderAsync(folder);
    }
}
