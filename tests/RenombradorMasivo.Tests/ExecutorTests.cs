using System.Diagnostics;
using RenombradorMasivo.Core;
using Xunit.Abstractions;

namespace RenombradorMasivo.Tests;

public class ExecutorTests(ITestOutputHelper output)
{
    private static RenamePlan Plan(TestFolder t, IEnumerable<(string o, string n)> rows, RenameOptions? options = null) =>
        PlanBuilder.Build(rows.Select((r, i) => new NamePair(i + 1, r.o, r.n)).ToList(), t.Scan(), options);

    private static OperationResult Run(TestFolder t, RenamePlan plan, CancellationToken ct = default) =>
        t.Executor().Execute(plan.GetOperations(), t.Files, cancellationToken: ct);

    /// <summary>Comprueba que cada archivo nuevo contiene el texto de su original: correspondencia exacta.</summary>
    private static void AssertMapping(TestFolder t, IEnumerable<(string original, string final)> expected)
    {
        foreach (var (original, final) in expected)
        {
            Assert.True(t.Exists(final), $"Falta {final}");
            Assert.Equal(original, t.Read(final));
        }
    }

    [Fact]
    public void BasicRename_FromTheRequirementExample()
    {
        using var t = new TestFolder();
        t.Create("Documento_001.pdf"); t.Create("Documento_002.pdf");
        var plan = Plan(t, [("Documento_001.pdf", "MATRICULA_JUAN.pdf"), ("Documento_002.pdf", "MATRICULA_ANA.pdf")]);
        var r = Run(t, plan);
        Assert.True(r.FullySucceeded);
        Assert.Equal(["MATRICULA_ANA.pdf", "MATRICULA_JUAN.pdf"], t.Names());
        AssertMapping(t, [("Documento_001.pdf", "MATRICULA_JUAN.pdf"), ("Documento_002.pdf", "MATRICULA_ANA.pdf")]);
    }

    [Fact]
    public void Swap_And_Cycle_WithoutConflicts()
    {
        using var t = new TestFolder();
        t.Create("A.txt"); t.Create("B.txt"); t.Create("C.txt");
        var r = Run(t, Plan(t, [("A.txt", "B"), ("B.txt", "C"), ("C.txt", "A")]));
        Assert.True(r.FullySucceeded);
        AssertMapping(t, [("A.txt", "B.txt"), ("B.txt", "C.txt"), ("C.txt", "A.txt")]);
        Assert.Equal(3, t.Names().Length);
    }

    [Fact]
    public void CaseOnlyRename_Works()
    {
        using var t = new TestFolder();
        t.Create("informe.pdf");
        var r = Run(t, Plan(t, [("informe.pdf", "INFORME")]));
        Assert.True(r.FullySucceeded);
        Assert.Equal(["INFORME.pdf"], t.Names());
    }

    [Theory]
    [InlineData(1)]
    [InlineData(10)]
    [InlineData(1000)]
    [InlineData(5000)]
    public void Massive_PositionalRename_KeepsExactCorrespondence_AndUndoRestores(int count)
    {
        using var t = new TestFolder();
        var originals = Enumerable.Range(1, count).Select(i => $"Documento_{i:D5}.pdf").ToList();
        foreach (var o in originals) t.Create(o);

        // Lista de originales en orden inverso para detectar cualquier inversión o desplazamiento.
        var listOriginals = originals.AsEnumerable().Reverse().ToList();
        var listNew = listOriginals.Select(o => "NUEVO_" + o.Replace(".pdf", "")).ToList();
        var plan = PlanBuilder.Build(PairFactory.FromLists(listOriginals, listNew), t.Scan(), null, PlanMode.Positional);
        Assert.Equal(count, plan.ReadyCount);

        var sw = Stopwatch.StartNew();
        var r = Run(t, plan);
        output.WriteLine($"{count} archivos renombrados en {sw.ElapsedMilliseconds} ms");
        Assert.True(r.FullySucceeded);
        Assert.Equal(count, t.Names().Length);
        AssertMapping(t, listOriginals.Zip(listNew, (o, n) => (o, n + ".pdf")));

        var log = new OperationHistory(t.Journals).GetLastRename()!;
        Assert.True(log.CanUndo);
        sw.Restart();
        var undo = t.Executor().Undo(log);
        output.WriteLine($"Deshacer {count} archivos en {sw.ElapsedMilliseconds} ms");
        Assert.True(undo.FullySucceeded);
        AssertMapping(t, originals.Select(o => (o, o)));
        Assert.Equal(count, t.Names().Length);
        Assert.False(new OperationHistory(t.Journals).GetLastRename()!.CanUndo);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void Randomized_PermutationsAndNewNames_NeverLoseOrMixFiles(int seed)
    {
        using var t = new TestFolder();
        var rnd = new Random(seed);
        int n = 300;
        var names = Enumerable.Range(0, n).Select(i => $"f{i:D3}.dat").ToList();
        foreach (var name in names) t.Create(name);

        // Mezcla: muchos intercambian nombres entre sí, otros reciben nombres nuevos, algunos no cambian.
        var shuffled = names.OrderBy(_ => rnd.Next()).ToList();
        var rows = new List<(string o, string n)>();
        for (int i = 0; i < n; i++)
        {
            int kind = rnd.Next(3);
            string target = kind switch
            {
                0 => shuffled[i].Replace(".dat", ""),
                1 => $"nuevo_{i}",
                _ => names[i].Replace(".dat", ""),
            };
            rows.Add((names[i], target));
        }
        var plan = Plan(t, rows);
        var expected = plan.Items.Where(i => i.WillRename).Select(i => (i.Source!.Name, i.TargetName!)).ToList();
        var kept = plan.Items.Where(i => !i.WillRename).Select(i => i.Source!.Name).ToList();

        var r = Run(t, plan);
        Assert.Equal(0, r.FailedCount);
        AssertMapping(t, expected);
        Assert.Equal(n, t.Names().Length);
        // Ningún archivo con error o sin cambios fue tocado.
        foreach (var k in kept) Assert.Equal(k, t.Read(k));

        var undo = t.Executor().Undo(new OperationHistory(t.Journals).GetLastRename()!);
        Assert.Equal(0, undo.FailedCount);
        AssertMapping(t, names.Select(x => (x, x)));
    }

    [Fact]
    public void Chain_MixesDirectAndTemporaryRenames()
    {
        using var t = new TestFolder();
        t.Create("A.txt"); t.Create("B.txt"); t.Create("D.txt");
        // B→C es directo (C está libre); A→B debe esperar a que B quede libre; D↔? no participa.
        var r = Run(t, Plan(t, [("A.txt", "B"), ("B.txt", "C")]));
        Assert.True(r.FullySucceeded);
        AssertMapping(t, [("A.txt", "B.txt"), ("B.txt", "C.txt"), ("D.txt", "D.txt")]);
        Assert.Equal(3, t.Names().Length);
    }

    [Fact]
    public void Cancel_WithSwapsAndDirectRenames_RestoresEverything()
    {
        using var t = new TestFolder();
        var rows = new List<(string, string)>();
        for (int i = 0; i < 60; i++) t.Create($"f{i}.txt");
        for (int i = 0; i < 20; i += 2) { rows.Add(($"f{i}.txt", $"f{i + 1}")); rows.Add(($"f{i + 1}.txt", $"f{i}")); } // intercambios
        for (int i = 20; i < 60; i++) rows.Add(($"f{i}.txt", $"nuevo{i}"));                                            // directos
        var plan = Plan(t, rows);
        using var cts = new CancellationTokenSource();
        int reports = 0;
        // Se cancela en plena fase de renombrado directo (después de preparar los intercambios).
        var progress = new SyncProgress(p => { if (p.Stage.StartsWith("Renombrando") && ++reports == 2) cts.Cancel(); });
        var r = t.Executor().Execute(plan.GetOperations(), t.Files, progress: progress, cancellationToken: cts.Token);
        Assert.True(r.Cancelled);
        Assert.Equal(0, r.RenamedCount);
        AssertMapping(t, Enumerable.Range(0, 60).Select(i => ($"f{i}.txt", $"f{i}.txt")));
        Assert.Equal(60, t.Names().Length);
    }

    [Fact]
    public void FileInUse_IsReported_OthersSucceed_NothingLost()
    {
        using var t = new TestFolder();
        t.Create("A.txt"); t.Create("B.txt"); t.Create("C.txt");
        var plan = Plan(t, [("A.txt", "B"), ("B.txt", "A"), ("C.txt", "Z")]);
        OperationResult r;
        using (new FileStream(Path.Combine(t.Files, "A.txt"), FileMode.Open, FileAccess.Read, FileShare.None))
            r = Run(t, plan); // A está bloqueado: no se puede mover

        var a = r.Items.Single(i => i.Row == 1);
        Assert.Equal(ItemOutcome.Failed, a.Outcome);
        Assert.Contains("en uso", a.Message);
        Assert.Equal(ItemOutcome.Renamed, r.Items.Single(i => i.Row == 3).Outcome);
        // B quería llamarse A, pero A sigue ocupado: B vuelve a su nombre original. Nadie se pierde.
        Assert.Equal(ItemOutcome.Failed, r.Items.Single(i => i.Row == 2).Outcome);
        AssertMapping(t, [("A.txt", "A.txt"), ("B.txt", "B.txt"), ("C.txt", "Z.txt")]);
        Assert.Equal(3, t.Names().Length);
    }

    [Fact]
    public void TargetCreatedAfterPreview_IsNotOverwritten()
    {
        using var t = new TestFolder();
        t.Create("a.pdf");
        var plan = Plan(t, [("a.pdf", "nuevo")]);
        t.Create("nuevo.pdf", "otro archivo importante");
        var r = Run(t, plan);
        Assert.Equal(ItemOutcome.Failed, r.Items[0].Outcome);
        Assert.Equal("otro archivo importante", t.Read("nuevo.pdf"));
        Assert.Equal("a.pdf", t.Read("a.pdf"));
    }

    [Fact]
    public void SourceDeletedAfterPreview_IsReported()
    {
        using var t = new TestFolder();
        t.Create("a.pdf"); t.Create("b.pdf");
        var plan = Plan(t, [("a.pdf", "X"), ("b.pdf", "Y")]);
        File.Delete(Path.Combine(t.Files, "a.pdf"));
        var r = Run(t, plan);
        Assert.Equal(ItemOutcome.Failed, r.Items[0].Outcome);
        Assert.Equal(ItemOutcome.Renamed, r.Items[1].Outcome);
    }

    [Fact]
    public void Cancel_RestoresEverything()
    {
        using var t = new TestFolder();
        for (int i = 0; i < 50; i++) t.Create($"f{i}.txt");
        var plan = Plan(t, Enumerable.Range(0, 50).Select(i => ($"f{i}.txt", $"g{i}")));
        using var cts = new CancellationTokenSource();
        int seen = 0;
        var progress = new SyncProgress(p => { if (++seen == 2) cts.Cancel(); });
        var r = t.Executor().Execute(plan.GetOperations(), t.Files, progress: progress, cancellationToken: cts.Token);
        Assert.True(r.Cancelled);
        Assert.Equal(0, r.RenamedCount);
        AssertMapping(t, Enumerable.Range(0, 50).Select(i => ($"f{i}.txt", $"f{i}.txt")));
        Assert.Equal(50, t.Names().Length);
    }

    [Fact]
    public void InterruptedOperation_IsDetectedAndRecovered()
    {
        using var t = new TestFolder();
        t.Create("A.txt"); t.Create("B.txt"); t.Create("C.txt");
        // Simula un cierre inesperado a mitad de proceso: A→B terminado, B en temporal, C sin tocar.
        using (var j = RenameJournal.Create(t.Journals, RenameJournal.NewOperationId(), OperationKind.Rename, t.Files, null))
        {
            string P(string n) => Path.Combine(t.Files, n);
            j.WriteOperation(new RenameOperation(1, P("A.txt"), P("B.txt")));
            j.WriteOperation(new RenameOperation(2, P("B.txt"), P("A.txt")));
            j.WriteOperation(new RenameOperation(3, P("C.txt"), P("Z.txt")));
            File.Move(P("A.txt"), P("~t1.tmp")); j.WriteStep(1, 1, P("A.txt"), P("~t1.tmp"));
            File.Move(P("B.txt"), P("~t2.tmp")); j.WriteStep(1, 2, P("B.txt"), P("~t2.tmp"));
            File.Move(P("~t1.tmp"), P("B.txt")); j.WriteStep(2, 1, P("~t1.tmp"), P("B.txt"));
            // ← aquí "se cierra" el programa: no hay END
        }
        var history = new OperationHistory(t.Journals);
        var interrupted = history.GetInterrupted();
        Assert.Single(interrupted);
        Assert.Null(history.GetLastRename());

        var r = t.Executor().Recover(interrupted[0]);
        Assert.Equal(0, r.FailedCount);
        AssertMapping(t, [("A.txt", "A.txt"), ("B.txt", "B.txt"), ("C.txt", "C.txt")]);
        Assert.Equal(3, t.Names().Length);
        Assert.Empty(new OperationHistory(t.Journals).GetInterrupted());
    }

    [Fact]
    public void Undo_SkipsFilesChangedSinceAndReportsThem()
    {
        using var t = new TestFolder();
        t.Create("a.txt"); t.Create("b.txt");
        Run(t, Plan(t, [("a.txt", "X"), ("b.txt", "Y")]));
        File.Delete(Path.Combine(t.Files, "X.txt")); // el usuario borró uno después
        var undo = t.Executor().Undo(new OperationHistory(t.Journals).GetLastRename()!);
        Assert.Equal(1, undo.RenamedCount);
        Assert.Equal(1, undo.FailedCount);
        Assert.Equal("b.txt", t.Read("b.txt"));
    }

    [Fact]
    public void Log_ExportsToExcelAndCsv()
    {
        using var t = new TestFolder();
        t.Create("a.txt"); t.Create("b.txt");
        Run(t, Plan(t, [("a.txt", "X"), ("b.txt", "Y")]));
        var log = new OperationHistory(t.Journals).GetLastRename()!;
        Assert.Equal("Completada", log.StateText);
        string xlsx = Path.Combine(t.Root, "registro.xlsx");
        string csv = Path.Combine(t.Root, "registro.csv");
        ReportExporter.SaveLog(xlsx, log);
        ReportExporter.SaveLog(csv, log);
        var rows = XlsxFile.ReadFirstSheet(xlsx);
        Assert.Equal(3, rows.Count);
        Assert.Equal("Nombre original", rows[0][3]);
        Assert.Equal(["a.txt", "X.txt", "Renombrado"], rows[1][3..6]);
        Assert.Contains("Renombrado", File.ReadAllText(csv));
    }

    private sealed class SyncProgress(Action<RenameProgress> action) : IProgress<RenameProgress>
    {
        public void Report(RenameProgress value) => action(value);
    }
}
