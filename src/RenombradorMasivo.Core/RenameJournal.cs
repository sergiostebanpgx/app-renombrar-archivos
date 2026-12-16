using System.Globalization;
using System.Text;

namespace RenombradorMasivo.Core;

public enum JournalEndState { Completed, Cancelled, Recovered, Dismissed }

/// <summary>
/// Registro en disco (texto separado por tabulaciones) de cada operación. Se escribe línea a línea
/// mientras ocurre el renombrado: si el programa se cierra inesperadamente, el registro permite revertir.
/// Mientras la operación está en curso existe un archivo «.pendiente» junto al registro.
/// </summary>
public sealed class RenameJournal : IDisposable
{
    public const string Extension = ".rmlog";
    public const string PendingExtension = ".pendiente";
    private readonly StreamWriter _writer;
    private readonly string _pendingMarker;

    private RenameJournal(string path, StreamWriter writer, string pendingMarker)
    {
        FilePath = path;
        _writer = writer;
        _pendingMarker = pendingMarker;
    }

    public string FilePath { get; }

    private static int _counter;

    public static string NewOperationId() =>
        DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) + "-" +
        (Interlocked.Increment(ref _counter) % 10000).ToString("D4", CultureInfo.InvariantCulture);

    public static RenameJournal Create(string directory, string id, OperationKind kind, string rootFolder, string? relatedId)
    {
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, id + Extension);
        string marker = Path.Combine(directory, id + PendingExtension);
        File.WriteAllText(marker, path);
        var fs = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
        var writer = new StreamWriter(fs, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\r\n" };
        var j = new RenameJournal(path, writer, marker);
        j.Line("RMLOG", "1");
        j.Line("ID", id);
        j.Line("KIND", kind.ToString());
        j.Line("ROOT", rootFolder);
        j.Line("STARTED", Now());
        if (relatedId != null) j.Line("RELATED", relatedId);
        return j;
    }

    public void WriteOperation(RenameOperation op) =>
        Line("OP", Num(op.Row), op.SourcePath, op.TargetPath, op.OriginalText, op.NewText);

    public void WriteStep(int phase, int row, string from, string to) => Line("S" + phase, Num(row), from, to);

    public void WriteResult(ItemResult r) => Line("RES", Num(r.Row), r.Outcome.ToString(), r.FinalPath, r.Message);

    public void WriteEnd(JournalEndState state)
    {
        Line("END", state.ToString(), Now());
        _writer.Flush();
        try { File.Delete(_pendingMarker); } catch (IOException) { }
    }

    public void Dispose() => _writer.Dispose();

    public static void AppendUndone(string path, IEnumerable<int> rows, string undoId)
    {
        var sb = new StringBuilder();
        string now = Now();
        foreach (int row in rows) sb.Append("UNDONE\t").Append(Num(row)).Append('\t').Append(undoId).Append('\t').Append(now).Append("\r\n");
        File.AppendAllText(path, sb.ToString(), new UTF8Encoding(false));
    }

    public static void AppendEnd(string path, JournalEndState state, string relatedId)
    {
        File.AppendAllText(path, $"END\t{state}\t{Now()}\t{relatedId}\r\n", new UTF8Encoding(false));
        string marker = Path.ChangeExtension(path, PendingExtension);
        try { File.Delete(marker); } catch (IOException) { }
    }

    private void Line(params string[] fields) => _writer.WriteLine(string.Join("\t", fields.Select(Clean)));

    private static string Clean(string? s) => s == null ? "" : s.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');

    private static string Num(int n) => n.ToString(CultureInfo.InvariantCulture);

    private static string Now() => DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);
}

public sealed class LogItem
{
    public int Row { get; set; }
    public string SourcePath { get; set; } = "";
    public string TargetPath { get; set; } = "";
    public string OriginalText { get; set; } = "";
    public string NewText { get; set; } = "";
    public ItemOutcome Outcome { get; set; } = ItemOutcome.Pending;
    public string FinalPath { get; set; } = "";
    public string Message { get; set; } = "";
    public bool Undone { get; set; }
    /// <summary>Última ubicación conocida según los pasos registrados.</summary>
    public string CurrentPath { get; set; } = "";
}

/// <summary>Operación leída desde su registro.</summary>
public sealed class OperationLog
{
    public string OperationId { get; private set; } = "";
    public string JournalPath { get; private set; } = "";
    public OperationKind Kind { get; private set; }
    public string RootFolder { get; private set; } = "";
    public string? RelatedId { get; private set; }
    public DateTime Started { get; private set; }
    public DateTime? Finished { get; private set; }
    public JournalEndState? EndState { get; private set; }
    public List<LogItem> Items { get; } = [];

    public bool IsInterrupted => EndState == null;
    public int RenamedCount => Items.Count(i => i.Outcome == ItemOutcome.Renamed);
    public int FailedCount => Items.Count(i => i.Outcome == ItemOutcome.Failed);
    public int UndoneCount => Items.Count(i => i.Undone);
    public int UndoableCount => Items.Count(i => i.Outcome == ItemOutcome.Renamed && !i.Undone);
    public bool CanUndo => Kind == OperationKind.Rename && !IsInterrupted && UndoableCount > 0;

    public string KindText => Kind switch
    {
        OperationKind.Undo => "Deshacer",
        OperationKind.Recovery => "Recuperación",
        _ => "Renombrado",
    };

    public string StateText
    {
        get
        {
            if (IsInterrupted) return "Interrumpida";
            if (Kind == OperationKind.Rename && RenamedCount > 0 && UndoableCount == 0) return "Deshecha";
            if (Kind == OperationKind.Rename && UndoneCount > 0) return "Deshecha en parte";
            return EndState switch
            {
                JournalEndState.Cancelled => "Cancelada",
                JournalEndState.Recovered => "Recuperada",
                JournalEndState.Dismissed => "Revisada",
                _ => FailedCount > 0 ? "Completada con errores" : "Completada",
            };
        }
    }

    public static OperationLog Load(string path)
    {
        var log = new OperationLog { JournalPath = path };
        var byRow = new Dictionary<int, LogItem>();
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(fs, Encoding.UTF8);
        string? line;
        while ((line = reader.ReadLine()) != null)
        {
            var f = line.Split('\t');
            string F(int i) => i < f.Length ? f[i] : "";
            int R() => int.TryParse(F(1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int r) ? r : 0;
            switch (f[0])
            {
                case "ID": log.OperationId = F(1); break;
                case "KIND": log.Kind = Enum.TryParse(F(1), out OperationKind k) ? k : OperationKind.Rename; break;
                case "ROOT": log.RootFolder = F(1); break;
                case "RELATED": log.RelatedId = F(1); break;
                case "STARTED": log.Started = ParseDate(F(1)) ?? File.GetCreationTime(path); break;
                case "OP":
                    var item = new LogItem { Row = R(), SourcePath = F(2), TargetPath = F(3), OriginalText = F(4), NewText = F(5), CurrentPath = F(2), FinalPath = F(2) };
                    log.Items.Add(item);
                    byRow[item.Row] = item;
                    break;
                case "S1" or "S2" or "S3":
                    if (byRow.TryGetValue(R(), out var s)) s.CurrentPath = F(3);
                    break;
                case "RES":
                    if (byRow.TryGetValue(R(), out var res))
                    {
                        res.Outcome = Enum.TryParse(F(2), out ItemOutcome o) ? o : ItemOutcome.Pending;
                        res.FinalPath = F(3);
                        res.Message = F(4);
                    }
                    break;
                case "UNDONE":
                    if (byRow.TryGetValue(R(), out var u)) u.Undone = true;
                    break;
                case "END":
                    if (Enum.TryParse(F(1), out JournalEndState st))
                    {
                        // Una recuperación o revisión posterior no oculta el resultado original.
                        if (log.EndState == null || st is JournalEndState.Recovered or JournalEndState.Dismissed) log.EndState = st;
                        log.Finished ??= ParseDate(F(2));
                    }
                    break;
            }
        }
        if (string.IsNullOrEmpty(log.OperationId)) log.OperationId = Path.GetFileNameWithoutExtension(path);
        return log;
    }

    private static DateTime? ParseDate(string s) =>
        DateTime.TryParseExact(s, "yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
}

/// <summary>Historial de operaciones guardadas en la carpeta de registros.</summary>
public sealed class OperationHistory(string journalDirectory)
{
    public string JournalDirectory { get; } = journalDirectory;

    public List<OperationLog> LoadAll()
    {
        var list = new List<OperationLog>();
        if (!Directory.Exists(JournalDirectory)) return list;
        foreach (var path in Directory.GetFiles(JournalDirectory, "*" + RenameJournal.Extension).OrderByDescending(p => p, StringComparer.Ordinal))
        {
            try { list.Add(OperationLog.Load(path)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        return list;
    }

    /// <summary>La operación de renombrado más reciente (para «Deshacer último renombrado»).</summary>
    public OperationLog? GetLastRename()
    {
        if (!Directory.Exists(JournalDirectory)) return null;
        foreach (var path in Directory.GetFiles(JournalDirectory, "*" + RenameJournal.Extension).OrderByDescending(p => p, StringComparer.Ordinal))
        {
            OperationLog log;
            try { log = OperationLog.Load(path); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { continue; }
            if (log.Kind == OperationKind.Rename && !log.IsInterrupted) return log;
        }
        return null;
    }

    /// <summary>Operaciones que no terminaron (el programa se cerró a mitad de proceso).</summary>
    public List<OperationLog> GetInterrupted()
    {
        var list = new List<OperationLog>();
        if (!Directory.Exists(JournalDirectory)) return list;
        foreach (var marker in Directory.GetFiles(JournalDirectory, "*" + RenameJournal.PendingExtension).OrderByDescending(p => p, StringComparer.Ordinal))
        {
            string path = Path.ChangeExtension(marker, RenameJournal.Extension);
            if (!File.Exists(path)) { try { File.Delete(marker); } catch (IOException) { } continue; }
            try
            {
                var log = OperationLog.Load(path);
                if (log.IsInterrupted) list.Add(log);
                else File.Delete(marker);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        return list;
    }
}
