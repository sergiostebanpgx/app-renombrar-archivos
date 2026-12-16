namespace RenombradorMasivo.Core;

/// <summary>
/// Ejecuta renombrados masivos de forma segura.
/// <list type="number">
/// <item>Verifica de nuevo cada archivo en disco (existe, no hay choques, nunca sobrescribe).</item>
/// <item>Fase 1: los archivos cuyo nombre actual otro archivo va a ocupar (intercambios A↔B, cadenas A→B→C)
/// pasan primero a un nombre temporal único, para que no haya choques.</item>
/// <item>Fase 2: cada archivo toma su nombre definitivo (directo si estaba libre, o desde el temporal).</item>
/// <item>Si algo falla, el archivo vuelve a su nombre original (o a uno seguro si quedó ocupado). Ningún archivo se pierde.</item>
/// </list>
/// Cada paso se escribe en un registro en disco antes de continuar, de modo que un cierre inesperado se puede revertir.
/// </summary>
public sealed class RenameExecutor
{
    private readonly string _journalDirectory;

    public RenameExecutor(string journalDirectory)
    {
        _journalDirectory = journalDirectory;
        Directory.CreateDirectory(journalDirectory);
    }

    public string JournalDirectory => _journalDirectory;

    private enum WorkState { Pending, InTemp, Done, Failed, NotProcessed }

    private sealed class Work(RenameOperation op, ItemResult result)
    {
        public RenameOperation Op { get; } = op;
        public ItemResult Result { get; } = result;
        public WorkState State { get; set; }
        public string TempPath { get; set; } = "";
        public string FailReason { get; set; } = "";
    }

    public OperationResult Execute(
        IReadOnlyList<RenameOperation> operations,
        string rootFolder,
        OperationKind kind = OperationKind.Rename,
        string? relatedOperationId = null,
        IProgress<RenameProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        string id = RenameJournal.NewOperationId();
        var result = new OperationResult { OperationId = id, Kind = kind, RootFolder = rootFolder, Started = DateTime.Now };
        var work = new List<Work>(operations.Count);
        foreach (var op in operations)
        {
            var r = new ItemResult
            {
                Row = op.Row, SourcePath = op.SourcePath, TargetPath = op.TargetPath,
                OriginalText = op.OriginalText, NewText = op.NewText, FinalPath = op.SourcePath,
            };
            result.Items.Add(r);
            work.Add(new Work(op, r));
        }

        using (var journal = RenameJournal.Create(_journalDirectory, id, kind, rootFolder, relatedOperationId))
        {
            result.JournalPath = journal.FilePath;
            foreach (var w in work) journal.WriteOperation(w.Op);

            progress?.Report(new RenameProgress(0, Math.Max(1, work.Count * 2), "Verificando archivos…", ""));
            var listing = new DirectoryListing(work.Select(w => PathUtil.DirectoryOf(w.Op.SourcePath)));
            PreCheck(work, listing);

            var active = work.Where(w => w.State == WorkState.Pending).ToList();
            // Solo pasan por un nombre temporal los que deben ocupar el nombre actual de otro archivo de la operación
            // (intercambios A↔B, cadenas A→B→C, ciclos) o que solo cambian mayúsculas. El resto se renombra directo.
            var movingSources = new HashSet<string>(active.Select(w => w.Op.SourcePath), StringComparer.OrdinalIgnoreCase);
            var viaTemp = active.Where(w => movingSources.Contains(w.Op.TargetPath)).ToList();
            var direct = active.Where(w => !movingSources.Contains(w.Op.TargetPath)).ToList();
            int total = Math.Max(1, viaTemp.Count * 2 + direct.Count), done = 0;
            string tag = id[^4..];

            // ---- Fase 1: liberar los nombres que otros archivos van a ocupar ----
            foreach (var w in viaTemp)
            {
                if (cancellationToken.IsCancellationRequested) { result.Cancelled = true; break; }
                if (done % 25 == 0) progress?.Report(new RenameProgress(done, total, "Preparando intercambios de nombres…", PathUtil.FileNameOf(w.Op.SourcePath)));
                string temp = MakeTempPath(w.Op.SourcePath, tag, w.Op.Row, listing);
                try
                {
                    File.Move(w.Op.SourcePath, temp);
                    listing.Moved(w.Op.SourcePath, temp);
                    journal.WriteStep(1, w.Op.Row, w.Op.SourcePath, temp);
                    w.TempPath = temp;
                    w.State = WorkState.InTemp;
                }
                catch (Exception ex)
                {
                    Fail(w, ErrorText.Describe(ex) + " Conserva su nombre original.");
                }
                done++;
            }

            // ---- Fase 2a: renombrado directo (el nombre nuevo está libre) ----
            if (!result.Cancelled)
            {
                foreach (var w in direct)
                {
                    if (cancellationToken.IsCancellationRequested) { result.Cancelled = true; break; }
                    if (done % 25 == 0) progress?.Report(new RenameProgress(done, total, "Renombrando…", PathUtil.FileNameOf(w.Op.SourcePath)));
                    if (listing.Exists(w.Op.TargetPath))
                    {
                        Fail(w, "Ya existe un archivo con el nombre nuevo (no se sobrescribe). Conserva su nombre original.");
                    }
                    else
                    {
                        try
                        {
                            File.Move(w.Op.SourcePath, w.Op.TargetPath); // nunca sobrescribe: falla si el destino existe
                            listing.Moved(w.Op.SourcePath, w.Op.TargetPath);
                            journal.WriteStep(2, w.Op.Row, w.Op.SourcePath, w.Op.TargetPath);
                            Succeed(w);
                        }
                        catch (Exception ex)
                        {
                            Fail(w, ErrorText.Describe(ex) + " Conserva su nombre original.");
                        }
                    }
                    done++;
                }
            }

            // ---- Fase 2b: de nombre temporal a nombre definitivo ----
            if (!result.Cancelled)
            {
                foreach (var w in viaTemp.Where(x => x.State == WorkState.InTemp))
                {
                    if (done % 25 == 0) progress?.Report(new RenameProgress(done, total, "Renombrando…", PathUtil.FileNameOf(w.Op.TargetPath)));
                    if (listing.Exists(w.Op.TargetPath))
                    {
                        w.FailReason = "Ya existe un archivo con el nombre nuevo (no se sobrescribe).";
                    }
                    else
                    {
                        try
                        {
                            File.Move(w.TempPath, w.Op.TargetPath);
                            listing.Moved(w.TempPath, w.Op.TargetPath);
                            journal.WriteStep(2, w.Op.Row, w.TempPath, w.Op.TargetPath);
                            Succeed(w);
                        }
                        catch (Exception ex)
                        {
                            w.FailReason = ErrorText.Describe(ex);
                        }
                    }
                    done++;
                }
                // Los que no pudieron tomar su nombre nuevo vuelven al original.
                foreach (var w in viaTemp.Where(x => x.State == WorkState.InTemp))
                    RestoreFromTemp(w, journal, listing, w.FailReason, ItemOutcome.Failed);
            }
            else
            {
                // Cancelado: todo lo hecho vuelve a su nombre original.
                foreach (var w in direct.Where(x => x.State == WorkState.Done))
                {
                    w.TempPath = w.Op.TargetPath;
                    RestoreFromTemp(w, journal, listing, "Cancelado por el usuario.", ItemOutcome.NotProcessed);
                }
                foreach (var w in viaTemp.Where(x => x.State == WorkState.InTemp))
                    RestoreFromTemp(w, journal, listing, "Cancelado por el usuario.", ItemOutcome.NotProcessed);
                foreach (var w in active.Where(x => x.State == WorkState.Pending))
                {
                    w.State = WorkState.NotProcessed;
                    w.Result.Outcome = ItemOutcome.NotProcessed;
                    w.Result.Message = "Cancelado por el usuario. Conserva su nombre original.";
                }
            }

            foreach (var w in work) journal.WriteResult(w.Result);
            journal.WriteEnd(result.Cancelled ? JournalEndState.Cancelled : JournalEndState.Completed);
            progress?.Report(new RenameProgress(total, total, "Terminado", ""));
        }

        result.Finished = DateTime.Now;
        return result;
    }

    /// <summary>Revierte los archivos renombrados de una operación registrada que aún no se hayan revertido.</summary>
    public OperationResult Undo(OperationLog log, IProgress<RenameProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        var ops = log.Items
            .Where(i => i.Outcome == ItemOutcome.Renamed && !i.Undone)
            .Select(i => new RenameOperation(i.Row, i.FinalPath, i.SourcePath, i.NewText, i.OriginalText))
            .ToList();
        var result = Execute(ops, log.RootFolder, OperationKind.Undo, log.OperationId, progress, cancellationToken);
        var reverted = result.Items.Where(i => i.Outcome == ItemOutcome.Renamed).Select(i => i.Row).ToList();
        if (reverted.Count > 0) RenameJournal.AppendUndone(log.JournalPath, reverted, result.OperationId);
        return result;
    }

    /// <summary>Devuelve a su nombre original los archivos de una operación interrumpida (cierre inesperado, corte de luz…).</summary>
    public OperationResult Recover(OperationLog log, IProgress<RenameProgress>? progress = null)
    {
        var ops = new List<RenameOperation>();
        foreach (var item in log.Items)
        {
            string current = item.CurrentPath;
            if (!string.Equals(current, item.SourcePath, StringComparison.Ordinal) && File.Exists(current))
                ops.Add(new RenameOperation(item.Row, current, item.SourcePath, item.NewText, item.OriginalText));
        }
        var result = Execute(ops, log.RootFolder, OperationKind.Recovery, log.OperationId, progress);
        RenameJournal.AppendEnd(log.JournalPath, JournalEndState.Recovered, result.OperationId);
        return result;
    }

    /// <summary>Marca una operación interrumpida como revisada sin tocar los archivos.</summary>
    public static void Dismiss(OperationLog log) => RenameJournal.AppendEnd(log.JournalPath, JournalEndState.Dismissed, "");

    /// <summary>
    /// Contenido de las carpetas afectadas, leído una sola vez y actualizado con cada movimiento.
    /// Evita miles de consultas al disco. La seguridad no depende de esto: File.Move nunca sobrescribe.
    /// </summary>
    private sealed class DirectoryListing
    {
        private readonly Dictionary<string, HashSet<string>> _names = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _files = new(StringComparer.OrdinalIgnoreCase);

        public DirectoryListing(IEnumerable<string> directories)
        {
            foreach (var dir in directories.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                _names[dir] = set;
                try
                {
                    foreach (var e in new DirectoryInfo(dir).EnumerateFileSystemInfos())
                    {
                        set.Add(e.Name);
                        if (e is FileInfo) _files.Add(PathUtil.Combine(dir, e.Name));
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }

        public bool FileExists(string path) => _files.Contains(path);

        public bool Exists(string path) =>
            _names.TryGetValue(PathUtil.DirectoryOf(path), out var set) ? set.Contains(PathUtil.FileNameOf(path)) : PathUtil.Exists(path);

        public void Moved(string from, string to)
        {
            if (_names.TryGetValue(PathUtil.DirectoryOf(from), out var a)) a.Remove(PathUtil.FileNameOf(from));
            if (_names.TryGetValue(PathUtil.DirectoryOf(to), out var b)) b.Add(PathUtil.FileNameOf(to));
            _files.Remove(from);
            _files.Add(to);
        }
    }

    private static void PreCheck(List<Work> work, DirectoryListing listing)
    {
        var sources = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var w in work)
        {
            if (!listing.FileExists(w.Op.SourcePath)) { Fail(w, "El archivo ya no existe con su nombre original (¿se movió, renombró o eliminó?)."); continue; }
            if (!sources.Add(w.Op.SourcePath)) { Fail(w, "El archivo aparece más de una vez en la operación."); continue; }
            var issue = FileNameRules.Validate(PathUtil.FileNameOf(w.Op.TargetPath), out string msg);
            if (issue != PlanIssue.None) { Fail(w, msg); continue; }
            if (!PathUtil.Same(PathUtil.DirectoryOf(w.Op.SourcePath), PathUtil.DirectoryOf(w.Op.TargetPath)))
                Fail(w, "El nombre nuevo debe quedar en la misma carpeta.");
        }

        foreach (var group in work.Where(w => w.State == WorkState.Pending)
                                  .GroupBy(w => w.Op.TargetPath, StringComparer.OrdinalIgnoreCase)
                                  .Where(g => g.Count() > 1))
            foreach (var w in group) Fail(w, "Nombre nuevo repetido en la operación.");

        var moving = new HashSet<string>(work.Where(w => w.State == WorkState.Pending).Select(w => w.Op.SourcePath), StringComparer.OrdinalIgnoreCase);
        bool changed;
        do
        {
            changed = false;
            foreach (var w in work)
            {
                if (w.State != WorkState.Pending || PathUtil.Same(w.Op.SourcePath, w.Op.TargetPath)) continue;
                if (listing.Exists(w.Op.TargetPath) && !moving.Contains(w.Op.TargetPath))
                {
                    Fail(w, "Ya existe un archivo con el nombre nuevo (no se sobrescribe).");
                    moving.Remove(w.Op.SourcePath);
                    changed = true;
                }
            }
        } while (changed);
    }

    private static void Fail(Work w, string message)
    {
        w.State = WorkState.Failed;
        w.Result.Outcome = ItemOutcome.Failed;
        w.Result.Message = message;
    }

    private static void Succeed(Work w)
    {
        w.State = WorkState.Done;
        w.Result.Outcome = ItemOutcome.Renamed;
        w.Result.FinalPath = w.Op.TargetPath;
        w.Result.Message = "";
    }

    private static void RestoreFromTemp(Work w, RenameJournal journal, DirectoryListing listing, string reason, ItemOutcome outcome)
    {
        string destination = w.Op.SourcePath;
        if (listing.Exists(destination) || PathUtil.Exists(destination)) destination = MakeRecoveryPath(w.Op.SourcePath);
        try
        {
            File.Move(w.TempPath, destination);
            listing.Moved(w.TempPath, destination);
            journal.WriteStep(3, w.Op.Row, w.TempPath, destination);
            w.Result.FinalPath = destination;
            w.Result.Message = PathUtil.Same(destination, w.Op.SourcePath)
                ? $"{reason} Conserva su nombre original."
                : $"{reason} Su nombre original quedó ocupado; se guardó como «{PathUtil.FileNameOf(destination)}».";
        }
        catch (Exception ex)
        {
            w.Result.FinalPath = w.TempPath;
            w.Result.Message = $"{reason} No se pudo restaurar ({ErrorText.Describe(ex)}); quedó como «{PathUtil.FileNameOf(w.TempPath)}».";
        }
        w.State = outcome == ItemOutcome.NotProcessed ? WorkState.NotProcessed : WorkState.Failed;
        w.Result.Outcome = outcome;
    }

    private static string MakeTempPath(string source, string tag, int row, DirectoryListing listing)
    {
        string dir = PathUtil.DirectoryOf(source);
        for (int n = 0; ; n++)
        {
            string candidate = PathUtil.Combine(dir, $"~ren{tag}_{row}{(n > 0 ? "_" + n : "")}.tmp");
            if (!listing.Exists(candidate)) return candidate;
        }
    }

    private static string MakeRecoveryPath(string original)
    {
        string dir = PathUtil.DirectoryOf(original);
        string name = PathUtil.FileNameOf(original);
        string ext = FileNameRules.GetExtension(name);
        string stem = name[..^ext.Length];
        for (int n = 1; ; n++)
        {
            string candidate = PathUtil.Combine(dir, $"{stem} (original {n}){ext}");
            if (!PathUtil.Exists(candidate)) return candidate;
        }
    }
}
