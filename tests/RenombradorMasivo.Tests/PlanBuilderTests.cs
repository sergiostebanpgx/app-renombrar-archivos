using RenombradorMasivo.Core;

namespace RenombradorMasivo.Tests;

public class PlanBuilderTests
{
    private static RenamePlan Positional(TestFolder t, string originals, string news, RenameOptions? o = null)
    {
        var plan = PlanBuilder.Build(PairFactory.FromLists(TextTable.ParseLines(originals), TextTable.ParseLines(news)), t.Scan(), o, PlanMode.Positional);
        return plan;
    }

    private static RenamePlan Mapping(TestFolder t, params (string o, string n)[] rows) =>
        PlanBuilder.Build(rows.Select((r, i) => new NamePair(i + 1, r.o, r.n)).ToList(), t.Scan(), null, PlanMode.Mapping);

    [Fact]
    public void Positional_PairsStrictlyByLine_AndKeepsExtension()
    {
        using var t = new TestFolder();
        t.Create("Documento_001.pdf"); t.Create("Documento_002.pdf"); t.Create("Documento_010.pdf");
        var plan = Positional(t, "Documento_010.pdf\r\nDocumento_001.pdf\r\nDocumento_002.pdf\r\n", "DIEZ\r\nUNO\r\nDOS\r\n");
        Assert.Equal(3, plan.ReadyCount);
        Assert.Equal(("Documento_010.pdf", "DIEZ.pdf"), (plan.Items[0].Source!.Name, plan.Items[0].TargetName));
        Assert.Equal(("Documento_001.pdf", "UNO.pdf"), (plan.Items[1].Source!.Name, plan.Items[1].TargetName));
        Assert.Equal(("Documento_002.pdf", "DOS.pdf"), (plan.Items[2].Source!.Name, plan.Items[2].TargetName));
        Assert.False(plan.HasCountMismatch);
    }

    [Fact]
    public void Positional_BlankLineKeepsAlignment()
    {
        using var t = new TestFolder();
        t.Create("a.pdf"); t.Create("b.pdf"); t.Create("c.pdf");
        var plan = Positional(t, "a.pdf\nb.pdf\nc.pdf", "A1\n\nC1");
        Assert.Equal("A1.pdf", plan.Items[0].TargetName);
        Assert.Equal(PlanStatus.NoNewName, plan.Items[1].Status);
        Assert.Equal("C1.pdf", plan.Items[2].TargetName);
        Assert.Equal("c.pdf", plan.Items[2].Source!.Name);
    }

    [Fact]
    public void Positional_CountMismatch_ExtraNewNameIsErrorAndMissingIsNoNewName()
    {
        using var t = new TestFolder();
        t.Create("a.pdf"); t.Create("b.pdf");
        var plan = Positional(t, "a.pdf\nb.pdf", "X\nY\nZ");
        plan.OriginalLineCount = 2; plan.NewLineCount = 3;
        Assert.True(plan.HasCountMismatch);
        Assert.Equal(PlanIssue.MissingOriginal, plan.Items[2].Issue);

        var plan2 = Positional(t, "a.pdf\nb.pdf", "X");
        Assert.Equal(PlanStatus.NoNewName, plan2.Items[1].Status);
        Assert.Equal(1, plan2.ReadyCount);
    }

    [Fact]
    public void Mapping_MatchesByNameWithOrWithoutExtension_CaseInsensitive()
    {
        using var t = new TestFolder();
        t.Create("Documento_001.pdf"); t.Create("Documento_002.pdf"); t.Create("otro.docx");
        var plan = Mapping(t, ("documento_002", "ANA"), ("DOCUMENTO_001.PDF", "JUAN"));
        Assert.Equal(2, plan.ReadyCount);
        Assert.Equal("Documento_002.pdf", plan.Items[0].Source!.Name);
        Assert.Equal("ANA.pdf", plan.Items[0].TargetName);
        Assert.Equal("JUAN.pdf", plan.Items[1].TargetName);
        Assert.Equal(1, plan.UnreferencedFileCount);
    }

    [Fact]
    public void Mapping_UnicodeNormalizationDifferencesStillMatch()
    {
        using var t = new TestFolder();
        t.Create("Peña.pdf"); // NFC
        var plan = Mapping(t, ("Peña.pdf", "X")); // NFD (como algunos textos copiados)
        Assert.Equal(1, plan.ReadyCount);
    }

    [Fact]
    public void Mapping_NotFound_Ambiguous_Repeated()
    {
        using var t = new TestFolder();
        t.Create("foto.jpg"); t.Create("foto.png"); t.Create("a.pdf");
        var plan = Mapping(t, ("noexiste.pdf", "X"), ("foto", "Y"), ("a.pdf", "B1"), ("a", "B2"));
        Assert.Equal(PlanIssue.SourceNotFound, plan.Items[0].Issue);
        Assert.Equal(PlanIssue.SourceAmbiguous, plan.Items[1].Issue);
        Assert.Equal(PlanIssue.SourceRepeated, plan.Items[2].Issue);
        Assert.Equal(PlanIssue.SourceRepeated, plan.Items[3].Issue);
        Assert.Equal(0, plan.ReadyCount);
    }

    [Fact]
    public void DuplicateTargets_AreErrors_OrAutoNumbered()
    {
        using var t = new TestFolder();
        t.Create("a.pdf"); t.Create("b.pdf"); t.Create("c.pdf");
        var plan = Mapping(t, ("a.pdf", "MISMO"), ("b.pdf", "mismo"), ("c.pdf", "OTRO"));
        Assert.Equal(PlanIssue.DuplicateTarget, plan.Items[0].Issue);
        Assert.Equal(PlanIssue.DuplicateTarget, plan.Items[1].Issue);
        Assert.Equal(1, plan.ReadyCount);

        var auto = PlanBuilder.Build([new(1, "a.pdf", "MISMO"), new(2, "b.pdf", "MISMO")], t.Scan(), new RenameOptions { AutoNumberDuplicates = true });
        Assert.Equal("MISMO.pdf", auto.Items[0].TargetName);
        Assert.Equal("MISMO (2).pdf", auto.Items[1].TargetName);
        Assert.Equal(2, auto.ReadyCount);
    }

    [Fact]
    public void ExistingFileOutsideTheList_IsNeverOverwritten()
    {
        using var t = new TestFolder();
        t.Create("a.pdf"); t.Create("ocupado.pdf");
        var plan = Mapping(t, ("a.pdf", "ocupado"));
        Assert.Equal(PlanIssue.TargetExists, plan.Items[0].Issue);
    }

    [Fact]
    public void Swap_And_Chain_AreAllowed()
    {
        using var t = new TestFolder();
        t.Create("A.pdf"); t.Create("B.pdf"); t.Create("C.pdf");
        var swap = Mapping(t, ("A.pdf", "B"), ("B.pdf", "A"));
        Assert.Equal(2, swap.ReadyCount);
        var cycle = Mapping(t, ("A.pdf", "B"), ("B.pdf", "C"), ("C.pdf", "A"));
        Assert.Equal(3, cycle.ReadyCount);
    }

    [Fact]
    public void Chain_BlockedWhenTheFileThatWouldFreeTheNameHasAnError()
    {
        using var t = new TestFolder();
        t.Create("A.pdf"); t.Create("B.pdf");
        // B no puede renombrarse (carácter no válido) → su nombre sigue ocupado → A→B también debe fallar.
        var plan = Mapping(t, ("A.pdf", "B"), ("B.pdf", "mal:nombre"));
        Assert.Equal(PlanIssue.InvalidCharacters, plan.Items[1].Issue);
        Assert.Equal(PlanIssue.TargetExists, plan.Items[0].Issue);
        Assert.Equal(0, plan.ReadyCount);
    }

    [Fact]
    public void ExtensionHandling()
    {
        using var t = new TestFolder();
        t.Create("a.pdf"); t.Create("b.jpg"); t.Create("c.pdf");
        var plan = Mapping(t, ("a.pdf", "MATRICULA_JUAN.pdf"), ("b.jpg", "foto.png"), ("c.pdf", "X.pdf.pdf"));
        Assert.Equal("MATRICULA_JUAN.pdf", plan.Items[0].TargetName);
        Assert.Equal(PlanStatus.Ready, plan.Items[0].Status);
        Assert.Equal("foto.png.jpg", plan.Items[1].TargetName);
        Assert.Equal(PlanIssue.DifferentExtensionInName, plan.Items[1].Issue);
        Assert.Equal("X.pdf", plan.Items[2].TargetName);
    }

    [Fact]
    public void InvalidCharacters_ErrorOrReplaced()
    {
        using var t = new TestFolder();
        t.Create("a.pdf");
        var plan = Mapping(t, ("a.pdf", "Juan/Pérez: 2024?"));
        Assert.Equal(PlanIssue.InvalidCharacters, plan.Items[0].Issue);
        var fixedPlan = PlanBuilder.Build([new(1, "a.pdf", "Juan/Pérez: 2024?")], t.Scan(), new RenameOptions { ReplaceInvalidCharacters = true });
        Assert.Equal("Juan_Pérez_ 2024_.pdf", fixedPlan.Items[0].TargetName);
        Assert.Equal(PlanStatus.Warning, fixedPlan.Items[0].Status);
    }

    [Fact]
    public void SameName_IsUnchanged_CaseOnly_IsReady()
    {
        using var t = new TestFolder();
        t.Create("a.pdf"); t.Create("b.pdf");
        var plan = Mapping(t, ("a.pdf", "a"), ("b.pdf", "B"));
        Assert.Equal(PlanStatus.Unchanged, plan.Items[0].Status);
        Assert.Equal(PlanIssue.CaseOnly, plan.Items[1].Issue);
        Assert.True(plan.Items[1].WillRename);
    }

    [Fact]
    public void AlreadyRenamed_IsDetectedAfterARun()
    {
        using var t = new TestFolder();
        t.Create("JUAN.pdf");
        var plan = Mapping(t, ("Documento_001.pdf", "JUAN"));
        Assert.Equal(PlanIssue.AlreadyRenamed, plan.Items[0].Issue);
        Assert.Equal(PlanStatus.Unchanged, plan.Items[0].Status);
    }

    [Fact]
    public void Subfolders_ResolveByRelativePath_AndRenameInPlace()
    {
        using var t = new TestFolder();
        t.Create(@"2023\foto.jpg"); t.Create(@"2024\foto.jpg");
        var scan = t.Scan(subfolders: true);
        var plan = PlanBuilder.Build([new(1, "foto.jpg", "X"), new(2, @"2024\foto.jpg", "Y")], scan);
        Assert.Equal(PlanIssue.SourceAmbiguous, plan.Items[0].Issue);
        Assert.Equal(Path.Combine(t.Files, "2024", "Y.jpg"), plan.Items[1].TargetPath);
    }

    [Fact]
    public void UnselectedFiles_AreNeverRenamed_AndKeepTheirNameOccupied()
    {
        using var t = new TestFolder();
        t.Create("a.pdf"); t.Create("b.pdf"); t.Create("c.pdf");
        var scan = t.Scan();
        // b.pdf no está marcado: no se renombra, y por eso su nombre sigue ocupado para a→b.
        var plan = PlanBuilder.Build([new(1, "a.pdf", "b"), new(2, "b.pdf", "X"), new(3, "c.pdf", "Y")], scan, null,
            PlanMode.Mapping, f => f.Name != "b.pdf");
        Assert.Equal(PlanIssue.NotSelected, plan.Items[1].Issue);
        Assert.False(plan.Items[1].WillRename);
        Assert.Equal(PlanIssue.TargetExists, plan.Items[0].Issue);
        Assert.Equal("Y.pdf", plan.Items[2].TargetName);
        Assert.Single(plan.GetOperations());
    }

    [Fact]
    public void Positional_OnlyCheckedFiles_InAlphabeticalOrder()
    {
        using var t = new TestFolder();
        foreach (var n in new[] { "Doc_10.pdf", "Doc_2.pdf", "Doc_1.pdf", "Anexo.pdf" }) t.Create(n);
        var scan = t.Scan();
        // El escaneo entrega orden natural A→Z (como el Explorador): Anexo, Doc_1, Doc_2, Doc_10
        Assert.Equal(["Anexo.pdf", "Doc_1.pdf", "Doc_2.pdf", "Doc_10.pdf"], scan.Files.Select(f => f.Name));
        var marked = scan.Files.Where(f => f.Name != "Anexo.pdf").Select(f => f.Name).ToList();
        var plan = PlanBuilder.Build(PairFactory.FromLists(marked, ["UNO", "DOS", "DIEZ"]), scan, null, PlanMode.Positional);
        Assert.Equal([("Doc_1.pdf", "UNO.pdf"), ("Doc_2.pdf", "DOS.pdf"), ("Doc_10.pdf", "DIEZ.pdf")],
            plan.Items.Select(i => (i.Source!.Name, i.TargetName!)));
    }

    [Fact]
    public void Numbering_And_FixDuplicateExtensions()
    {
        using var t = new TestFolder();
        t.Create("b.pdf"); t.Create("a.pdf"); t.Create("x.pdf.pdf");
        var scan = t.Scan();
        var pairs = NameGenerator.Sequential(scan.Files, new NumberingOptions { BaseName = "FACTURA", Start = 7, Digits = 3 });
        var plan = PlanBuilder.Build(pairs, scan, null, PlanMode.Automatic);
        Assert.Equal(["FACTURA_007.pdf", "FACTURA_008.pdf", "FACTURA_009.pdf"], plan.Items.Select(i => i.TargetName));
        Assert.Equal(["a.pdf", "b.pdf", "x.pdf.pdf"], plan.Items.Select(i => i.Source!.Name));

        var fix = PlanBuilder.Build(NameGenerator.FixDuplicateExtensions(scan.Files), scan, null, PlanMode.Automatic);
        Assert.Single(fix.Items);
        Assert.Equal("x.pdf", fix.Items[0].TargetName);
    }
}
