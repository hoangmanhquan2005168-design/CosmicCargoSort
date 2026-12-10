using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using UnityEngine;

// Order step validation end to end: the generator returns only layouts whose per-Order minimum
// steps are proven equal to their targets and whose plan wins; the runtime pick permutes Cells and
// lanes without changing them, keeps the authored layout when the data is missing or stale, and
// the same seed always gives the same result.
public sealed class LevelPlacementGeneratorTests
{
    private const int Width = ShelfLimits.LanesPerCell;
    // L6 has a one-layer shelf (every target is 0 steps); L7 is the first level that can bury products.
    private const int FirstValidatedLevel = 6, FirstLayeredLevel = 7, LastValidatedLevel = 10, Variants = 3;
    private const int FitSeedBase = 1000, PickSeeds = 200, ProvenPicks = 5, SameSeed = 4242;
    private const int InfeasibleAttempts = 20;
    private const long InfeasibleMilliseconds = 10000;
    private const int Unbounded = 1000;
    private LevelGenerationConfig config;
    private readonly Dictionary<int, (LevelData level, LevelAudit audit, List<int> targets, List<LevelPlacementGenerator.Layout> layouts)> generated =
        new Dictionary<int, (LevelData, LevelAudit, List<int>, List<LevelPlacementGenerator.Layout>)>();
    private readonly List<Object> copies = new List<Object>();

    private static LevelData Load(int id) =>
        Resources.Load<LevelData>(CosmicCargo.Player.LevelCatalog.ReleasedResourcePath(id));

    private LevelPlacementGenerator.Request Request(LevelAudit audit, IReadOnlyList<int> targets, int seed) =>
        new LevelPlacementGenerator.Request
        {
            Audit = audit, Targets = targets, Tolerance = 0, Seed = seed, Attempts = config.maxAttempts,
            ProofStates = config.solverStateBudget, ProofMilliseconds = config.solverTimeBudgetMs
        };

    [OneTimeSetUp] public void GenerateEveryValidatedLevel()
    {
        config = LevelGenerationConfig.CreateDefaults();
        for (int id = FirstValidatedLevel; id <= LastValidatedLevel; id++)
        {
            var level = Load(id);
            var audit = LevelAudit.Inspect(level);
            var desired = config.OrderStepTargets(id, audit.Orders.Select(o => o.Sum()).ToList());
            var request = Request(audit, desired, FitSeedBase + id);
            var targets = LevelPlacementGenerator.FitTargets(request, Variants, CancellationToken.None,
                out var layouts, out string fitFailure);
            Assert.IsNotNull(targets, $"Level {id}: {fitFailure}");
            for (int k = 0; k < targets.Count; k++)
                Assert.That(targets[k], Is.InRange(0, desired[k]), $"Level {id} Order {k + 1}");
            Assert.AreEqual(Variants, layouts.Count, $"Level {id}");
            generated[id] = (level, audit, targets, layouts);
        }
    }

    [OneTimeTearDown] public void Release() { if (config) Object.DestroyImmediate(config); }

    [TearDown] public void DestroyCopies()
    {
        foreach (var copy in copies) if (copy) Object.DestroyImmediate(copy);
        copies.Clear();
    }

    private LevelData WithVariants(int id)
    {
        var (level, _, targets, layouts) = generated[id];
        var copy = Object.Instantiate(level);
        copies.Add(copy);
        copy.orderStepTargets = new List<int>(targets);
        copy.orderStepTolerance = 0;
        copy.randomizePlacement = true;
        copy.placementVariants = layouts.Select(l => l.Encoded).ToList();
        copy.placementFingerprint = LevelPlacement.Fingerprint(copy);
        return copy;
    }

    private static string[] Encode(IEnumerable<CellData> cells) => cells.Select(LevelSolver.Encode).ToArray();

    private static int[] Supply(IEnumerable<string> cells)
    {
        var supply = new int[ItemTypeCatalog.Count];
        foreach (var cell in cells)
            foreach (char value in cell)
                if (value != LevelSolver.Empty) supply[ItemTypeCatalog.Decode(value)]++;
        return supply;
    }

    // Lane lengths per Cell, sorted: the shape that Cell and lane permutations keep.
    private static string Shape(IEnumerable<string> cells) => string.Join("/", cells.Select(cell =>
    {
        var lengths = new int[Width];
        for (int i = 0; i < cell.Length; i++)
            if (cell[i] != LevelSolver.Empty) lengths[i % Width]++;
        return string.Join(",", lengths.OrderBy(x => x));
    }).OrderBy(x => x));

    [Test] public void VariantsWinAndProveEveryTargetExactly()
    {
        foreach (var (id, (_, audit, targets, layouts)) in generated)
        {
            var authored = Encode(audit.Cells.Select(c => c.data));
            foreach (var layout in layouts)
            {
                var path = LevelStepAnalysis.Walk(layout.Cells, audit.Orders, layout.Plan, out string reason);
                Assert.IsNotNull(path, $"Level {id}: {reason}");
                Assert.IsTrue(path[path.Count - 1].Won, $"Level {id}: plan does not win");
                var steps = LevelStepAnalysis.MeasureOrders(path, audit.Orders, null, 0,
                    config.solverStateBudget, config.solverTimeBudgetMs, CancellationToken.None);
                for (int k = 0; k < targets.Count; k++)
                {
                    Assert.IsTrue(steps[k].Exact, $"Level {id} Order {k + 1}: not proven");
                    Assert.AreEqual(targets[k], steps[k].Lower, $"Level {id} Order {k + 1}");
                }
                CollectionAssert.AreEqual(Supply(authored), Supply(layout.Cells), $"Level {id}: supply");
                Assert.AreEqual(Shape(authored), Shape(layout.Cells), $"Level {id}: shelf shape");
                foreach (var cell in layout.Cells)
                    Assert.IsFalse(CargoRules.FormsMatch(ItemTypeCatalog.Decode(cell[0]), ItemTypeCatalog.Decode(cell[1]), ItemTypeCatalog.Decode(cell[2])),
                        $"Level {id}: a Cell starts with a ready triple");
            }
        }
    }

    [Test] public void GeneratedLevelsNeedMoreStepsThanTheAuthoredLayout()
    {
        foreach (var (id, (level, audit, targets, layouts)) in generated)
        {
            var authored = Encode(audit.Cells.Select(c => c.data));
            var witness = LevelSolver.Search(audit, config.solverStateBudget, config.solverTimeBudgetMs);
            Assert.AreEqual(LevelSolver.Status.SOLVABLE, witness.Outcome, $"Level {id}: {witness.Reason}");
            var before = LevelStepAnalysis.Diagnose(authored, audit.Orders, witness.Moves, config, level.timerSeconds, null, 0,
                config.solverStateBudget, config.solverTimeBudgetMs, CancellationToken.None);
            var after = LevelStepAnalysis.Diagnose(layouts[0].Cells, audit.Orders, layouts[0].Plan, config, level.timerSeconds, null, 0,
                config.solverStateBudget, config.solverTimeBudgetMs, CancellationToken.None);
            // Tracked, not a pass condition: share of each Order's products on an active layer.
            TestContext.WriteLine($"Level {id}: authored steps [{string.Join(",", before.Orders.Select(s => s.ToString()))}] " +
                $"order front {before.OrderFrontRatio:P0}; generated [{string.Join(",", targets)}] order front {after.OrderFrontRatio:P0}");
            if (audit.MaximumDepth == 1)
            {
                Assert.That(targets, Has.All.EqualTo(0), $"Level {id}: a one-layer shelf hides nothing");
                continue;
            }
            Assert.Greater(targets.Sum(), before.Orders.Sum(s => s.Upper), $"Level {id}");
        }
    }

    [Test] public void PickPermutesCellsAndLanesWithoutChangingTheLayout()
    {
        foreach (var id in generated.Keys)
        {
            var level = WithVariants(id);
            var (_, audit, targets, layouts) = generated[id];
            var signatures = new HashSet<string>(layouts.Select(l => LevelSolver.LayoutSignature(l.Cells)));
            var authoredSupply = Supply(Encode(audit.Cells.Select(c => c.data)));
            var seen = new HashSet<string>();
            for (int seed = 0; seed < PickSeeds; seed++)
            {
                var cells = LevelPlacement.Pick(level, seed, out string problem);
                Assert.IsNull(problem, $"Level {id} seed {seed}");
                Assert.AreEqual(audit.ActiveCells, cells.Length);
                var encoded = Encode(cells);
                Assert.IsTrue(signatures.Contains(LevelSolver.LayoutSignature(encoded)), $"Level {id} seed {seed}: not a verified layout");
                CollectionAssert.AreEqual(authoredSupply, Supply(encoded), $"Level {id} seed {seed}: supply");
                seen.Add(string.Join("/", encoded));
                if (seed >= ProvenPicks) continue;
                var start = LevelSolver.Start(encoded, audit.Orders);
                var first = LevelStepAnalysis.MinimumClearingSteps(start, audit.Orders, Unbounded, Unbounded,
                    config.solverStateBudget, config.solverTimeBudgetMs, CancellationToken.None);
                Assert.IsTrue(first.Exact, $"Level {id} seed {seed}: first Order not proven");
                Assert.AreEqual(targets[0], first.Lower, $"Level {id} seed {seed}: first Order steps");
            }
            Assert.Greater(seen.Count, 1, $"Level {id}: every run got the same positions");
        }
    }

    [Test] public void SameSeedGivesTheSameResult()
    {
        foreach (var (id, (_, audit, targets, _)) in generated)
        {
            var first = LevelPlacementGenerator.Generate(Request(audit, targets, SameSeed), CancellationToken.None);
            var second = LevelPlacementGenerator.Generate(Request(audit, targets, SameSeed), CancellationToken.None);
            Assert.IsNotNull(first.Layout, $"Level {id}: {first.Failure}");
            Assert.AreEqual(first.Layout.Encoded, second.Layout?.Encoded, $"Level {id}: generator");
            var level = WithVariants(id);
            var a = LevelPlacement.Pick(level, SameSeed, out _);
            var b = LevelPlacement.Pick(level, SameSeed, out _);
            CollectionAssert.AreEqual(Encode(a), Encode(b), $"Level {id}: pick");
        }
    }

    [Test] public void InvalidTargetsAreRejectedWithAReason()
    {
        var audit = generated[FirstValidatedLevel].audit;
        var matches = audit.Orders.Select(o => o.Sum()).ToList();
        var tooFew = new List<int>(matches); tooFew.RemoveAt(0);
        var negative = new List<int>(matches); negative[0] = -1;
        var aboveCeiling = new List<int>(matches); aboveCeiling[0] = int.MaxValue / 2;
        foreach (var targets in new[] { tooFew, negative, aboveCeiling })
        {
            var result = LevelPlacementGenerator.Generate(Request(audit, targets, SameSeed), CancellationToken.None);
            Assert.IsNull(result.Layout);
            Assert.IsNotEmpty(result.Failure);
            Assert.AreEqual(-1, result.FailedOrder, "invalid requests fail before planning");
        }
    }

    [Test] public void UnreachableTargetFailsFastAndNamesTheOrder()
    {
        var (_, audit, targets, _) = generated[FirstLayeredLevel];
        // Valid on paper (the loose ceiling: every product under every layer but the last), but the
        // shelf cannot make that Order this long.
        var unreachable = new List<int>(targets);
        int order = unreachable.Count - 1;
        unreachable[order] = audit.Orders[order].Sum() * Width * Width * (audit.MaximumDepth - 1);
        var request = Request(audit, unreachable, SameSeed);
        request.Attempts = InfeasibleAttempts;
        var watch = Stopwatch.StartNew();
        var result = LevelPlacementGenerator.Generate(request, CancellationToken.None);
        Assert.IsNull(result.Layout);
        Assert.AreEqual(order, result.FailedOrder);
        StringAssert.Contains($"Order {order + 1}", result.Failure);
        Assert.Less(watch.ElapsedMilliseconds, InfeasibleMilliseconds);
    }

    [Test] public void MissingOrStaleLayoutsKeepTheAuthoredLayout()
    {
        var level = WithVariants(FirstValidatedLevel);
        Assert.IsNotNull(LevelPlacement.Pick(level, SameSeed, out _));
        Assert.IsEmpty(LevelAudit.Inspect(level).Errors);

        level.randomizePlacement = false;
        Assert.IsNull(LevelPlacement.Pick(level, SameSeed, out string problem));
        Assert.IsNull(problem);
        level.randomizePlacement = true;

        level.orderStepTargets[0]++;
        Assert.IsNull(LevelPlacement.Pick(level, SameSeed, out problem), "targets changed after generation");
        Assert.IsNotNull(problem);
        Assert.IsNotEmpty(LevelAudit.Inspect(level).Errors);
        level.orderStepTargets[0]--;

        level.orderStepTargets.RemoveAt(0);
        StringAssert.Contains("Order step targets", string.Join("\n", LevelAudit.Inspect(level).Errors));

        level.placementVariants.Clear();
        Assert.IsNull(LevelPlacement.Pick(level, SameSeed, out problem));
        Assert.IsNull(problem);
    }
}
