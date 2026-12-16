namespace RenombradorMasivo.Core;

public sealed class RenameOptions
{
    /// <summary>"informe.pdf" para un .pdf queda "informe.pdf" (no "informe.pdf.pdf").</summary>
    public bool StripDuplicateExtension { get; set; } = true;
    /// <summary>Reemplaza \ / : * ? " &lt; &gt; | por "_" en lugar de marcar error.</summary>
    public bool ReplaceInvalidCharacters { get; set; }
    /// <summary>Agrega " (2)", " (3)"… a los nombres repetidos en lugar de marcar error.</summary>
    public bool AutoNumberDuplicates { get; set; }
}

/// <summary>Plan de renombrado = la vista previa completa.</summary>
public sealed class RenamePlan
{
    internal RenamePlan(PlanMode mode, string rootFolder, List<PlanItem> items, int unreferenced)
    {
        Mode = mode;
        RootFolder = rootFolder;
        Items = items;
        UnreferencedFileCount = unreferenced;
    }

    public PlanMode Mode { get; }
    public string RootFolder { get; }
    public IReadOnlyList<PlanItem> Items { get; }
    /// <summary>Archivos de la carpeta que no aparecen en la lista (no se modifican).</summary>
    public int UnreferencedFileCount { get; }
    /// <summary>Solo modo por posición: cantidad de líneas en cada lista.</summary>
    public int OriginalLineCount { get; set; }
    public int NewLineCount { get; set; }
    public bool HasCountMismatch => Mode == PlanMode.Positional && OriginalLineCount != NewLineCount;

    public int Total => Items.Count;
    public int ReadyCount => Items.Count(i => i.WillRename);
    public int WarningCount => Items.Count(i => i.Status == PlanStatus.Warning);
    public int ErrorCount => Items.Count(i => i.Status == PlanStatus.Error);
    public int UnchangedCount => Items.Count(i => i.Status == PlanStatus.Unchanged);
    public int NoNewNameCount => Items.Count(i => i.Status == PlanStatus.NoNewName);

    public List<RenameOperation> GetOperations() =>
        Items.Where(i => i.WillRename)
             .Select(i => new RenameOperation(i.Row, i.Source!.FullPath, i.TargetPath!, i.Source.RelativePath, i.TargetName!))
             .ToList();

    /// <summary>Huella de las operaciones; sirve para detectar si la carpeta cambió desde la vista previa.</summary>
    public string Signature => string.Join("\n", GetOperations().Select(o => o.SourcePath + "\t" + o.TargetPath));
}

/// <summary>Encuentra el archivo al que se refiere un texto (nombre, nombre sin extensión o ruta relativa).</summary>
public sealed class NameResolver
{
    private readonly Dictionary<string, List<FileEntry>> _byName = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<FileEntry>> _byBaseName = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<FileEntry>> _byPath = new(StringComparer.OrdinalIgnoreCase);

    public NameResolver(IEnumerable<FileEntry> files)
    {
        foreach (var f in files)
        {
            Add(_byName, f.Name, f);
            Add(_byBaseName, f.BaseName, f);
            Add(_byPath, f.RelativePath, f);
            Add(_byPath, f.FullPath, f);
        }
    }

    private static void Add(Dictionary<string, List<FileEntry>> d, string key, FileEntry f)
    {
        key = FileNameRules.ComparisonKey(key);
        if (!d.TryGetValue(key, out var list)) d[key] = list = [];
        if (!list.Contains(f)) list.Add(f);
    }

    /// <summary>Busca primero por nombre exacto con extensión y, si no, por nombre sin extensión.</summary>
    public IReadOnlyList<FileEntry> Find(string text)
    {
        string t = FileNameRules.ComparisonKey(FileNameRules.CleanInput(text).Replace('/', '\\'));
        if (t.Length == 0) return [];
        if (t.Contains('\\'))
        {
            if (_byPath.TryGetValue(t, out var byPath)) return byPath;
            // Ruta relativa sin extensión
            string dir = PathUtil.DirectoryOf(t), last = PathUtil.FileNameOf(t);
            if (_byBaseName.TryGetValue(last, out var candidates))
                return candidates.Where(c => PathUtil.Same(c.RelativeDirectory, dir)).ToList();
            return [];
        }
        if (_byName.TryGetValue(t, out var byName)) return byName;
        if (_byBaseName.TryGetValue(t, out var byBase)) return byBase;
        return [];
    }
}

public static class PlanBuilder
{
    /// <param name="isSelected">
    /// Opcional: indica qué archivos marcó el usuario. Un archivo no marcado nunca se renombra,
    /// aunque aparezca en la lista o en la tabla de Excel.
    /// </param>
    public static RenamePlan Build(IReadOnlyList<NamePair> pairs, ScanResult scan, RenameOptions? options = null,
        PlanMode mode = PlanMode.Mapping, Func<FileEntry, bool>? isSelected = null)
    {
        options ??= new RenameOptions();
        var resolver = new NameResolver(scan.Files);
        var items = new List<PlanItem>(pairs.Count);

        foreach (var pair in pairs)
        {
            string original = FileNameRules.CleanInput(pair.OriginalText);
            string newText = FileNameRules.CleanInput(pair.NewText);
            var source = pair.Source;
            if (source == null && original.Length == 0 && newText.Length == 0) continue;

            var item = new PlanItem { Row = pair.Row, OriginalText = source?.RelativePath ?? original, NewText = newText, Source = source };
            items.Add(item);

            if (source == null)
            {
                if (original.Length == 0)
                {
                    item.Error(PlanIssue.MissingOriginal, mode == PlanMode.Positional
                        ? "Sobra este nombre nuevo: no hay un nombre original en la misma posición."
                        : "Falta el nombre original en esta fila.");
                    continue;
                }
                var found = resolver.Find(original);
                if (found.Count > 1)
                {
                    item.Error(PlanIssue.SourceAmbiguous, "Coincide con varios archivos: " +
                        string.Join("; ", found.Take(4).Select(f => f.RelativePath)) + (found.Count > 4 ? "…" : "") +
                        ". Escriba el nombre con su extensión o ruta.");
                    continue;
                }
                if (found.Count == 0)
                {
                    if (newText.Length > 0 && LooksAlreadyRenamed(original, newText, resolver, options, out var existing))
                    {
                        item.TargetName = existing!.Name;
                        item.Set(PlanStatus.Unchanged, PlanIssue.AlreadyRenamed,
                            "El original ya no está, pero existe un archivo con el nombre nuevo (probablemente ya se renombró).");
                    }
                    else
                    {
                        item.Error(PlanIssue.SourceNotFound, "No existe un archivo con este nombre en la carpeta.");
                    }
                    continue;
                }
                item.Source = source = found[0];
            }

            if (isSelected != null && !isSelected(source))
            {
                item.Set(PlanStatus.NoNewName, PlanIssue.NotSelected, "No está marcado en el paso 2: no se modificará.");
                continue;
            }

            if (newText.Length == 0)
            {
                item.Set(PlanStatus.NoNewName, PlanIssue.None, "Sin nombre nuevo: el archivo no se modificará.");
                continue;
            }
            ComputeTarget(item, source, options);
        }

        MarkRepeatedSources(items);
        ResolveDuplicateTargets(items, scan, options);
        ResolveExistingNames(items, scan, options);

        var referenced = new HashSet<FileEntry>(items.Where(i => i.Source != null).Select(i => i.Source!));
        int unreferenced = scan.Files.Count(f => !referenced.Contains(f));
        return new RenamePlan(mode, scan.RootFolder, items, unreferenced);
    }

    /// <summary>Calcula el nombre final conservando siempre la extensión original.</summary>
    private static void ComputeTarget(PlanItem item, FileEntry source, RenameOptions options)
    {
        string ext = source.Extension;
        string stem = item.NewText;
        PlanIssue warning = PlanIssue.None;
        string warningText = "";

        if (options.StripDuplicateExtension && ext.Length > 0)
            stem = FileNameRules.StripTrailingExtension(stem, ext);

        if (stem.Length == 0)
        {
            item.Error(PlanIssue.EmptyNewName, "El nombre nuevo está vacío (solo contiene la extensión).");
            return;
        }

        string innerExt = FileNameRules.GetExtension(stem);
        if (innerExt.Length > 0 && !innerExt.Equals(ext, StringComparison.OrdinalIgnoreCase) && FileNameRules.IsCommonExtension(innerExt))
        {
            warning = PlanIssue.DifferentExtensionInName;
            warningText = $"El nombre nuevo incluye «{innerExt}»; se conserva la extensión original «{(ext.Length > 0 ? ext : "(ninguna)")}».";
        }

        if (options.ReplaceInvalidCharacters)
        {
            string clean = FileNameRules.Sanitize(stem);
            if (clean != stem)
            {
                stem = clean;
                warning = PlanIssue.CharactersReplaced;
                warningText = "Se reemplazaron caracteres no permitidos por «_».";
            }
        }

        string name = stem + ext;
        var issue = FileNameRules.Validate(name, out string message);
        if (issue != PlanIssue.None)
        {
            item.TargetName = name;
            item.Error(issue, message);
            return;
        }

        item.TargetName = name;
        item.TargetPath = PathUtil.Combine(source.Directory, name);
        if (item.TargetPath.Length > FileNameRules.MaxPathLength)
        {
            item.Error(PlanIssue.PathTooLong, $"La ruta completa sería demasiado larga ({item.TargetPath.Length} caracteres; máximo {FileNameRules.MaxPathLength}).");
            return;
        }

        if (string.Equals(name, source.Name, StringComparison.Ordinal))
            item.Set(PlanStatus.Unchanged, PlanIssue.SameName, "El nombre nuevo es igual al actual.");
        else if (warning != PlanIssue.None)
            item.Set(PlanStatus.Warning, warning, warningText);
        else if (string.Equals(name, source.Name, StringComparison.OrdinalIgnoreCase))
            item.Set(PlanStatus.Ready, PlanIssue.CaseOnly, "Solo cambian mayúsculas/minúsculas.");
        else
            item.Set(PlanStatus.Ready, PlanIssue.None, "");
    }

    private static bool LooksAlreadyRenamed(string original, string newText, NameResolver resolver, RenameOptions options, out FileEntry? existing)
    {
        existing = null;
        string ext = FileNameRules.GetExtension(original);
        string stem = options.StripDuplicateExtension && ext.Length > 0 ? FileNameRules.StripTrailingExtension(newText, ext) : newText;
        if (stem.Length == 0) return false;
        var matches = resolver.Find(ext.Length > 0 ? stem + ext : stem);
        if (matches.Count != 1) return false;
        existing = matches[0];
        return true;
    }

    private static void MarkRepeatedSources(List<PlanItem> items)
    {
        foreach (var group in items.Where(i => i.Source != null).GroupBy(i => i.Source!.FullPath, StringComparer.OrdinalIgnoreCase))
        {
            if (group.Count() < 2) continue;
            string rows = string.Join(", ", group.Select(g => g.Row));
            foreach (var item in group)
                item.Error(PlanIssue.SourceRepeated, $"Este archivo aparece varias veces en la lista (filas {rows}).");
        }
    }

    private static void ResolveDuplicateTargets(List<PlanItem> items, ScanResult scan, RenameOptions options)
    {
        var groups = items.Where(i => i.WillRename)
                          .GroupBy(i => i.TargetPath!, StringComparer.OrdinalIgnoreCase)
                          .Where(g => g.Count() > 1)
                          .ToList();
        if (groups.Count == 0) return;
        var usedTargets = new HashSet<string>(items.Where(i => i.WillRename).Select(i => i.TargetPath!), StringComparer.OrdinalIgnoreCase);

        foreach (var group in groups)
        {
            var list = group.ToList();
            if (options.AutoNumberDuplicates)
            {
                foreach (var item in list.Skip(1))
                {
                    string name = MakeUnique(item, scan, usedTargets);
                    item.TargetName = name;
                    item.TargetPath = PathUtil.Combine(item.Source!.Directory, name);
                    usedTargets.Add(item.TargetPath);
                    item.Set(PlanStatus.Warning, PlanIssue.AutoNumbered, "Nombre repetido en la lista: se numeró automáticamente.");
                }
            }
            else
            {
                string rows = string.Join(", ", list.Select(i => i.Row));
                foreach (var item in list)
                    item.Error(PlanIssue.DuplicateTarget, $"Nombre nuevo repetido (filas {rows}). Dos archivos no pueden llamarse igual.");
            }
        }
    }

    /// <summary>
    /// Un nombre nuevo choca si ya existe en la carpeta y ese archivo NO se va a renombrar en esta misma operación.
    /// Se repite hasta estabilizar: un error libera menos nombres y puede provocar otros choques.
    /// </summary>
    private static void ResolveExistingNames(List<PlanItem> items, ScanResult scan, RenameOptions options)
    {
        var moving = new HashSet<string>(items.Where(i => i.WillRename).Select(i => i.Source!.FullPath), StringComparer.OrdinalIgnoreCase);
        var usedTargets = new HashSet<string>(items.Where(i => i.WillRename).Select(i => i.TargetPath!), StringComparer.OrdinalIgnoreCase);
        bool changed;
        do
        {
            changed = false;
            foreach (var item in items)
            {
                if (!item.WillRename) continue;
                var src = item.Source!;
                if (PathUtil.Same(item.TargetPath, src.FullPath)) continue; // solo cambia mayúsculas
                if (!scan.NameExists(src.Directory, item.TargetName!) || moving.Contains(item.TargetPath!)) continue;

                if (options.AutoNumberDuplicates)
                {
                    usedTargets.Remove(item.TargetPath!);
                    string name = MakeUnique(item, scan, usedTargets);
                    item.TargetName = name;
                    item.TargetPath = PathUtil.Combine(src.Directory, name);
                    usedTargets.Add(item.TargetPath);
                    item.Set(PlanStatus.Warning, PlanIssue.AutoNumbered, "Ya existía un archivo con ese nombre: se numeró automáticamente.");
                }
                else
                {
                    item.Error(PlanIssue.TargetExists, "Ya existe otro archivo con este nombre en la carpeta (no se sobrescribe).");
                    moving.Remove(src.FullPath);
                    changed = true;
                }
            }
        } while (changed);
    }

    private static string MakeUnique(PlanItem item, ScanResult scan, HashSet<string> usedTargets)
    {
        var src = item.Source!;
        string ext = src.Extension;
        string stem = item.TargetName![..^ext.Length];
        for (int n = 2; ; n++)
        {
            string candidate = $"{stem} ({n}){ext}";
            string path = PathUtil.Combine(src.Directory, candidate);
            bool takenOnDisk = scan.NameExists(src.Directory, candidate) && !PathUtil.Same(path, src.FullPath);
            if (!takenOnDisk && !usedTargets.Contains(path)) return candidate;
        }
    }
}

/// <summary>Crea los pares de cada modalidad.</summary>
public static class PairFactory
{
    /// <summary>Modalidad 2: relaciona ambas listas estrictamente por posición (línea 1 con línea 1…).</summary>
    public static List<NamePair> FromLists(IReadOnlyList<string> originals, IReadOnlyList<string> newNames)
    {
        int count = Math.Max(originals.Count, newNames.Count);
        var pairs = new List<NamePair>(count);
        for (int i = 0; i < count; i++)
            pairs.Add(new NamePair(i + 1, i < originals.Count ? originals[i] : null, i < newNames.Count ? newNames[i] : null));
        return pairs;
    }
}

public enum NumberPosition { After, Before }

public sealed class NumberingOptions
{
    public string BaseName { get; set; } = "Documento";
    public bool KeepOriginalName { get; set; }
    public int Start { get; set; } = 1;
    public int Step { get; set; } = 1;
    public int Digits { get; set; } = 3;
    public string Separator { get; set; } = "_";
    public NumberPosition Position { get; set; } = NumberPosition.After;
}

/// <summary>Modalidad automática: numeración consecutiva y corrección de extensiones duplicadas.</summary>
public static class NameGenerator
{
    public static string FormatNumber(int value, int digits) =>
        value.ToString("D" + Math.Clamp(digits, 1, 9), System.Globalization.CultureInfo.InvariantCulture);

    public static string NumberedName(string stem, int number, NumberingOptions o)
    {
        string num = FormatNumber(number, o.Digits);
        if (string.IsNullOrEmpty(stem)) return num;
        return o.Position == NumberPosition.After ? stem + o.Separator + num : num + o.Separator + stem;
    }

    public static List<NamePair> Sequential(IEnumerable<FileEntry> filesInOrder, NumberingOptions o)
    {
        var pairs = new List<NamePair>();
        int i = 0;
        foreach (var f in filesInOrder)
        {
            int number = o.Start + i * Math.Max(1, o.Step);
            string stem = o.KeepOriginalName ? f.BaseName : FileNameRules.CleanInput(o.BaseName);
            pairs.Add(new NamePair(i + 1, f.RelativePath, NumberedName(stem, number, o)) { Source = f });
            i++;
        }
        return pairs;
    }

    /// <summary>"factura.pdf.pdf" → "factura.pdf". Solo incluye los archivos afectados.</summary>
    public static List<NamePair> FixDuplicateExtensions(IEnumerable<FileEntry> files)
    {
        var pairs = new List<NamePair>();
        int row = 1;
        foreach (var f in files)
        {
            if (f.Extension.Length == 0 || !f.BaseName.EndsWith(f.Extension, StringComparison.OrdinalIgnoreCase)) continue;
            string stem = FileNameRules.StripTrailingExtension(f.BaseName, f.Extension);
            if (stem.Length == 0) continue;
            pairs.Add(new NamePair(row++, f.RelativePath, stem) { Source = f });
        }
        return pairs;
    }
}
