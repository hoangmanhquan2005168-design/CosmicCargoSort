using System.Collections.Generic;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using UnityEngine;

// Level Editor logic: fitting to targets, explaining unreachable ones with fixes that work, locks,
// level warnings and safe repairs. Every test edits copies; no level asset is written.
public sealed class LevelAutoFitTests
{
    private const int Width = ShelfLimits.LanesPerCell;
    // Seeds the generator tests already proved reproducible for these levels.
    private const int SeedBase = 1000, Variants = 2;
    private const int OneLayerLevel = 6, LayeredLevel = 7, DeepLevel = 8;
    private readonly List<Object> copies = new List<Object>();
    private LevelGenerationConfig config;

    [SetUp] public void CreateConfig() => config = LevelGenerationConfig.CreateDefaults();

    [TearDown] public void DestroyCopies()
    {
        foreach (var copy in copies) if (copy) Object.DestroyImmediate(copy);
        copies.Clear();
        if (config) Object.DestroyImmediate(config);
    }

    private LevelData Copy(int id)
    {
        var copy = Object.Instantiate(Resources.Load<LevelData>(CosmicCargo.Player.LevelCatalog.ReleasedResourcePath(id)));
        copies.Add(copy);
        return copy;
    }

    private LevelAutoFit.Settings Settings(int id, int variants = Variants, bool[][] locked = null) => new LevelAutoFit.Settings
    {
        Seed = SeedBase + id, Variants = variants, Attempts = config.maxAttempts,
        ProofStates = config.solverStateBudget, ProofMilliseconds = config.solverTimeBudgetMs, Locked = locked
    };

    private static int[] Supply(LevelData level)
    {
        var supply = new int[ItemTypeCatalog.Count];
        foreach (var row in level.shelfData.rows)
            foreach (var cell in row.cells)
                for (int lane = 0; lane < Width; lane++)
                    foreach (var type in cell.GetStack(lane).items) supply[(int)type]++;
        return supply;
    }

    [Test] public void ReachableTargetsAreMetAndAppliedAsAPlayableLevel()
    {
        var level = Copy(DeepLevel);
        var targets = new List<int> { 4, 0, 3, 0, 0, 0 };
        var outcome = LevelAutoFit.Run(LevelAudit.Inspect(level), targets, Settings(DeepLevel), CancellationToken.None);
        Assert.IsTrue(outcome.Succeeded, outcome.Failure);
        Assert.AreEqual(Variants, outcome.Layouts.Count);
        Assert.IsTrue(outcome.Rows.All(row => row.Status == LevelAutoFit.Status.Met));
        foreach (var layout in outcome.Layouts)
            CollectionAssert.AreEqual(targets, layout.Steps.Select(step => step.Lower).ToList());

        var supply = Supply(level);
        LevelAutoFit.Apply(level, outcome);
        Assert.IsEmpty(LevelAudit.Inspect(level).Errors);
        CollectionAssert.AreEqual(supply, Supply(level), "Auto-fit keeps the product counts");
        CollectionAssert.AreEqual(outcome.Layouts[0].Cells, LevelAudit.Inspect(level).Cells.Select(c => LevelSolver.Encode(c.data)));
        Assert.IsNotNull(LevelPlacement.Pick(level, SeedBase, out string problem), problem);
    }

    [Test] public void UnreachableTargetIsExplainedAndItsSuggestedFixFits()
    {
        var level = Copy(LayeredLevel);
        var audit = LevelAudit.Inspect(level);
        var targets = Enumerable.Repeat(0, audit.Orders.Length).ToList();
        int last = targets.Count - 1;
        // The last Order has no later products left to cover it.
        targets[last] = Width;
        var settings = Settings(LayeredLevel, 1);
        var outcome = LevelAutoFit.Run(audit, targets, settings, CancellationToken.None);
        Assert.IsFalse(outcome.Succeeded);
        Assert.IsNotNull(outcome.Best);
        Assert.Less(outcome.Best[last], targets[last]);
        Assert.AreEqual(LevelAutoFit.Status.Missed, outcome.Rows[last].Status);
        // No Order follows the last one, so no later products are left to bury it.
        string label = LevelEditorText.CauseLabel(last + 1, targets[last], outcome.Best[last]);
        CollectionAssert.Contains(outcome.Causes, LevelEditorText.CauseFewLater(label, 0), string.Join("\n", outcome.Causes));

        level.orderStepTargets = targets;
        var lower = outcome.Suggestions.Single(s => s.Text == LevelEditorText.SuggestLower(last + 1, targets[last], outcome.Best[last]));
        Assert.IsNotNull(lower.Apply);
        lower.Apply(level);
        Assert.AreEqual(outcome.Best[last], level.orderStepTargets[last]);
        var refit = LevelAutoFit.Run(LevelAudit.Inspect(level), level.orderStepTargets, settings, CancellationToken.None);
        Assert.IsTrue(refit.Succeeded, refit.Failure);
    }

    [Test] public void OneLayerShelfSuggestsALayerThatKeepsTheSupply()
    {
        var level = Copy(OneLayerLevel);
        var audit = LevelAudit.Inspect(level);
        var targets = Enumerable.Repeat(0, audit.Orders.Length).ToList();
        targets[0] = 1;
        var outcome = LevelAutoFit.Run(audit, targets, Settings(OneLayerLevel, 1), CancellationToken.None);
        Assert.IsFalse(outcome.Succeeded);
        string label = LevelEditorText.CauseLabel(1, targets[0], outcome.Best?[0] ?? -1);
        CollectionAssert.Contains(outcome.Causes, LevelEditorText.CauseOneLayer(label), string.Join("\n", outcome.Causes));
        var deepen = outcome.Suggestions.Single(s => s.Text.Contains(LevelEditorText.LayerOpensNote(Width)));
        var supply = Supply(level);
        deepen.Apply(level);
        var after = LevelAudit.Inspect(level);
        Assert.IsEmpty(after.Errors);
        Assert.AreEqual(audit.MaximumDepth + 1, after.MaximumDepth);
        CollectionAssert.AreEqual(supply, Supply(level));
    }

    [Test] public void LockedProductsStayInEveryLayout()
    {
        var level = Copy(LayeredLevel);
        var audit = LevelAudit.Inspect(level);
        var authored = audit.Cells.Select(c => LevelSolver.Encode(c.data)).ToArray();
        // Lock the whole front layer of the first two Cells.
        var locked = authored.Select(cell => new bool[cell.Length]).ToArray();
        for (int c = 0; c < 2; c++)
            for (int lane = 0; lane < Width; lane++) locked[c][lane] = true;
        var targets = Enumerable.Repeat(0, audit.Orders.Length).ToList();
        var outcome = LevelAutoFit.Run(audit, targets, Settings(LayeredLevel, Variants, locked), CancellationToken.None);
        Assert.IsTrue(outcome.Succeeded, outcome.Failure);
        foreach (var layout in outcome.Layouts)
            for (int c = 0; c < locked.Length; c++)
                for (int slot = 0; slot < locked[c].Length; slot++)
                    if (locked[c][slot]) Assert.AreEqual(authored[c][slot], layout.Cells[c][slot], $"Cell {c + 1} slot {slot}");
    }

    [Test] public void SwappingOrdersMovesTheirTargets()
    {
        var level = Copy(DeepLevel);
        var first = level.orders[0];
        level.orderStepTargets = new List<int> { 4, 0, 3, 0, 0, 0 };
        LevelAutoFit.SwapOrders(level, 0);
        Assert.AreSame(first, level.orders[1]);
        CollectionAssert.AreEqual(new[] { 0, 4, 3, 0, 0, 0 }, level.orderStepTargets);
    }

    [Test] public void WarningsNameSupplyProblemsAndSafeFixesRepairTargets()
    {
        var level = ScriptableObject.CreateInstance<LevelData>();
        copies.Add(level);
        var row = new RowData();
        var cell = new CellData();
        cell.leftStack.items.AddRange(new[] { ItemType.Cake, ItemType.Cake });
        cell.midStack.items.AddRange(new[] { ItemType.Cake, ItemType.Cake });
        cell.rightStack.items.AddRange(new[] { ItemType.Cookie, ItemType.Cookie, ItemType.Cookie });
        row.cells.Add(cell);
        row.cells.Add(new CellData());
        level.shelfData.rows.Add(row);
        level.orders.Add(new CargoOrder { requirements = { new CargoRequirement(ItemType.Cake, 2) } });
        level.orderStepTargets = new List<int> { -1, 7 };

        var texts = LevelAutoFit.Inspect(level, LevelAudit.Inspect(level)).Select(w => w.Text).ToList();
        CollectionAssert.Contains(texts, LevelEditorText.WarnNotTriple(nameof(ItemType.Cake), 4, Width), string.Join("\n", texts));
        CollectionAssert.Contains(texts, LevelEditorText.WarnOrphan(nameof(ItemType.Cookie), 3), string.Join("\n", texts));
        CollectionAssert.Contains(texts, LevelEditorText.WarnShort(nameof(ItemType.Cake), 6, 4), string.Join("\n", texts));

        Assert.Greater(LevelAutoFit.FixAll(level), 0);
        CollectionAssert.AreEqual(new[] { 0 }, level.orderStepTargets);
        Assert.IsFalse(LevelAutoFit.Inspect(level, LevelAudit.Inspect(level)).Any(w => w.Fix != null));
    }
}
