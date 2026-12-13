using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

// Level Editor quick generation: Sinh item (lane sizes within limits, items from the Orders), Sinh lại
// (positions only), waves. Every test builds its own unsaved level; no asset is written.
public sealed class LevelShelfFillerTests
{
    private const int Width = ShelfLimits.LanesPerCell;
    private const int Seed = 1234, Runs = 200, SweepConfigs = 1000;
    // Empty lanes asked for; balancing may lower it on a full shelf, never below one.
    private const int Free = 3, MaxSweepFree = 6;
    private const double FillBudgetMs = 100, ShuffleBudgetMs = 50;
    // The first-wave front share with hiding must be well under the plain shuffle's.
    private const double HiddenShareCeiling = .5;
    private readonly List<Object> created = new List<Object>();

    [TearDown] public void DestroyLevels()
    {
        foreach (var level in created) if (level) Object.DestroyImmediate(level);
        created.Clear();
    }

    private LevelData Level(int rows, int columns, params (int type, int matches, int wave)[] orders)
    {
        var level = ScriptableObject.CreateInstance<LevelData>();
        created.Add(level);
        for (int r = 0; r < rows; r++)
        {
            var row = new RowData();
            for (int c = 0; c < columns; c++) row.cells.Add(new CellData());
            level.shelfData.rows.Add(row);
        }
        foreach (var (type, matches, wave) in orders)
            level.orders.Add(new CargoOrder { requirements = { new CargoRequirement(ItemTypeCatalog.All[type], matches) }, wave = wave });
        return level;
    }

    // Six Orders over a 4x3 shelf: 18 matches, 54 items on 36 lanes; the first wave holds 18 items.
    private LevelData Standard() => Level(4, 3, (0, 3, 0), (1, 3, 0), (2, 3, 1), (3, 3, 1), (4, 3, 1), (5, 3, 2));

    private static List<int> LaneSizes(LevelData level) =>
        LevelShelfFiller.ActiveCells(level.shelfData).SelectMany(cell => Enumerable.Range(0, Width).Select(lane => cell.GetStack(lane).Count)).ToList();

    private static int[] Supply(LevelData level)
    {
        var supply = new int[ItemTypeCatalog.Count];
        foreach (var cell in LevelShelfFiller.ActiveCells(level.shelfData))
            for (int lane = 0; lane < Width; lane++)
                foreach (var type in cell.GetStack(lane).items) supply[(int)type]++;
        return supply;
    }

    private static string Positions(LevelData level) =>
        string.Join("/", LevelShelfFiller.ActiveCells(level.shelfData).Select(cell =>
            string.Join("|", Enumerable.Range(0, Width).Select(lane => string.Join(",", cell.GetStack(lane).items.Select(t => (int)t))))));

    // Share of first-wave items that sit on the front layer.
    private static double FrontShare(LevelData level)
    {
        var first = LevelShelfFiller.FirstWaveTypes(level.orders);
        int front = 0, total = 0;
        foreach (var cell in LevelShelfFiller.ActiveCells(level.shelfData))
            for (int lane = 0; lane < Width; lane++)
            {
                var items = cell.GetStack(lane).items;
                for (int i = 0; i < items.Count; i++)
                    if (first.Contains(items[i])) { total++; if (i == items.Count - 1) front++; }
            }
        return total == 0 ? 0 : (double)front / total;
    }

    private static void AssertValid(LevelData level, LevelShelfFiller.Plan plan)
    {
        var audit = LevelAudit.Inspect(level);
        Assert.That(audit.Errors, Is.Empty, string.Join("; ", audit.Errors));
        var sizes = LaneSizes(level);
        Assert.That(sizes.Sum(), Is.EqualTo(plan.Items));
        // Empty lanes are the room to move; every other lane is within the limits.
        Assert.That(sizes.Count(size => size == 0), Is.EqualTo(plan.Free), string.Join(",", sizes));
        Assert.That(sizes.Where(size => size > 0).All(size => size >= plan.Min && size <= plan.Max && size <= plan.LayerCap), Is.True, string.Join(",", sizes));
        Assert.That(LevelShelfFiller.Inspect(level, plan.Min, plan.Max).NoFreeLane, Is.False);
        Assert.That(audit.MaximumDepth, Is.LessThanOrEqualTo(LevelShelfFiller.MaxLayers));
        var demand = LevelShelfFiller.Demand(level.orders);
        Assert.That(Supply(level), Is.EqualTo(demand));
        Assert.That(demand.All(count => count % LevelShelfFiller.MatchSize == 0), Is.True);
    }

    [Test] public void FillPlacesThreeItemsPerMatchWithinTheLaneLimits()
    {
        var level = Standard();
        var plan = LevelShelfFiller.Fill(level, false, 1, 2, 0, Free, Seed);
        Assert.That(plan.Ok, Is.True, plan.Problem.ToString());
        Assert.That(plan.Items, Is.EqualTo(54));
        AssertValid(level, plan);
    }

    [Test] public void BalancedLanesDifferByAtMostOneItem()
    {
        for (int seed = 0; seed < Runs; seed++)
        {
            var level = Standard();
            var plan = LevelShelfFiller.Fill(level, true, 0, 0, 0, Free, seed);
            Assert.That((plan.Min, plan.Max, plan.Free), Is.EqualTo((1, 2, Free)));
            var sizes = LaneSizes(level).Where(size => size > 0).ToList();
            Assert.That(sizes.Max() - sizes.Min(), Is.LessThanOrEqualTo(1));
            AssertValid(level, plan);
            Object.DestroyImmediate(level);
        }
    }

    [Test] public void ManualLayerCountCapsEveryLane()
    {
        var level = Level(4, 3, (0, 4, 0), (1, 4, 0), (2, 4, 1));
        var plan = LevelShelfFiller.Fill(level, false, 0, 2, 2, Free, Seed);
        Assert.That(plan.Ok, Is.True, plan.Problem.ToString());
        Assert.That(LaneSizes(level).Max(), Is.LessThanOrEqualTo(2));
        AssertValid(level, plan);
    }

    [TestCase(false, 2, 3, 0, "MinTooHigh")]
    [TestCase(false, 0, 1, 0, "MaxTooLow")]
    [TestCase(false, 0, 4, 0, "MaxAboveLayers")]
    [TestCase(false, 3, 2, 0, "MinAboveMax")]
    [TestCase(false, 0, 2, 4, "LayersAboveRule")]
    [TestCase(true, 0, 0, 1, "ShelfTooSmall")]
    // The reason is named, since the enum is internal to the editor tools.
    public void InfeasibleLimitsAreRejectedWithTheirReason(bool auto, int min, int max, int layers, string expected)
    {
        var level = Standard();
        var before = Positions(level);
        var plan = LevelShelfFiller.Fill(level, auto, min, max, layers, Free, Seed);
        Assert.That(plan.Problem.ToString(), Is.EqualTo(expected));
        Assert.That(Positions(level), Is.EqualTo(before), "A rejected fill must leave the shelf alone.");
    }

    [Test] public void EmptyLanesGatherIntoWholeCells()
    {
        var level = Standard();
        var plan = LevelShelfFiller.Fill(level, true, 0, 0, 0, Free, Seed);
        var emptyCells = LevelShelfFiller.ActiveCells(level.shelfData).Count(cell => Enumerable.Range(0, Width).All(lane => cell.GetStack(lane).Count == 0));
        Assert.That(emptyCells, Is.EqualTo(plan.Free / Width));
    }

    [Test] public void AShelfWithoutAnEmptyLaneIsRejectedAndReported()
    {
        var level = Standard();
        Assert.That(LevelShelfFiller.Fill(level, false, 1, 2, 0, 0, Seed).Problem, Is.EqualTo(LevelShelfFiller.Problem.NoFreeLane));
        // Balancing lowers the empty lanes on a nearly full shelf, but keeps one.
        int lanes = LevelShelfFiller.ActiveCells(level.shelfData).Count * Width, full = (lanes - 1) * LevelShelfFiller.MaxLayers;
        Assert.That(LevelShelfFiller.Check(full, lanes, true, 0, 0, 0, Free).Free, Is.EqualTo(1));
        Assert.That(LevelShelfFiller.Check(full + LevelShelfFiller.MatchSize, lanes, true, 0, 0, 0, Free).Problem, Is.EqualTo(LevelShelfFiller.Problem.ShelfTooSmall));
        foreach (var cell in LevelShelfFiller.ActiveCells(level.shelfData))
            for (int lane = 0; lane < Width; lane++) cell.GetStack(lane).items.Add(ItemTypeCatalog.All[0]);
        Assert.That(LevelShelfFiller.Inspect(level, 1, 2).NoFreeLane, Is.True);
    }

    [Test] public void SmallShelfAndEmptyOrdersAreRejected()
    {
        // 2x2 shelf: 12 lanes x 3 layers hold 36 items; 13 matches need 39.
        Assert.That(LevelShelfFiller.Fill(Level(2, 2, (0, 7, 0), (1, 6, 0)), true, 0, 0, 0, Free, Seed).Problem, Is.EqualTo(LevelShelfFiller.Problem.ShelfTooSmall));
        Assert.That(LevelShelfFiller.Fill(Level(2, 2), true, 0, 0, 0, Free, Seed).Problem, Is.EqualTo(LevelShelfFiller.Problem.NoOrders));
    }

    [Test] public void SameSeedGivesTheSameShelf()
    {
        var a = Standard();
        var b = Standard();
        LevelShelfFiller.Fill(a, true, 0, 0, 0, Free, Seed);
        LevelShelfFiller.Fill(b, true, 0, 0, 0, Free, Seed);
        Assert.That(Positions(a), Is.EqualTo(Positions(b)));
        var c = Standard();
        LevelShelfFiller.Fill(c, true, 0, 0, 0, Free, Seed + 1);
        Assert.That(Positions(c), Is.Not.EqualTo(Positions(a)));
    }

    [Test] public void ReshuffleKeepsItemsShapeAndLaneSizesButMovesItems()
    {
        var level = Standard();
        LevelShelfFiller.Fill(level, false, 1, 2, 0, Free, Seed);
        var supply = Supply(level);
        var sizes = LaneSizes(level);
        var before = Positions(level);
        int cells = LevelShelfFiller.ActiveCells(level.shelfData).Count;
        foreach (bool hide in new[] { false, true })
        {
            LevelShelfFiller.Reshuffle(level, hide, Seed + (hide ? 1 : 0));
            Assert.That(Supply(level), Is.EqualTo(supply));
            Assert.That(LaneSizes(level), Is.EqualTo(sizes));
            Assert.That(LevelShelfFiller.ActiveCells(level.shelfData).Count, Is.EqualTo(cells));
            Assert.That(Positions(level), Is.Not.EqualTo(before));
            Assert.That(LevelAudit.Inspect(level).Errors, Is.Empty);
            before = Positions(level);
        }
    }

    [Test] public void HidingKeepsFirstWaveItemsOffTheFrontLayer()
    {
        double plain = 0, hidden = 0;
        for (int run = 0; run < Runs; run++)
        {
            var level = Standard();
            LevelShelfFiller.Fill(level, true, 0, 0, 0, Free, run);
            LevelShelfFiller.Reshuffle(level, false, run);
            plain += FrontShare(level);
            LevelShelfFiller.Reshuffle(level, true, run);
            hidden += FrontShare(level);
            Object.DestroyImmediate(level);
        }
        plain /= Runs;
        hidden /= Runs;
        TestContext.WriteLine($"First-wave items on the front layer over {Runs} runs: plain shuffle {plain:P1}, hiding {hidden:P1}");
        UnityEngine.Debug.Log($"LevelShelfFillerTests: first-wave front share plain {plain:P1}, hiding {hidden:P1} ({Runs} runs)");
        Assert.That(hidden, Is.LessThan(plain * HiddenShareCeiling));
    }

    [Test] public void WaveSequenceParses()
    {
        Assert.That(LevelShelfFiller.ParseWaves("0 0 0 1 1", 5, out var waves), Is.EqualTo(LevelShelfFiller.WaveError.None));
        Assert.That(waves, Is.EqualTo(new[] { 0, 0, 0, 1, 1 }));
        Assert.That(waves.Count(w => w == 0), Is.EqualTo(3));
        Assert.That(waves.Count(w => w == 1), Is.EqualTo(2));
        Assert.That(LevelShelfFiller.ParseWaves("0,0, 1", 3, out _), Is.EqualTo(LevelShelfFiller.WaveError.None));
        Assert.That(LevelShelfFiller.ParseWaves("0 0 1", 5, out _), Is.EqualTo(LevelShelfFiller.WaveError.Count));
        Assert.That(LevelShelfFiller.ParseWaves("0 a 1", 3, out _), Is.EqualTo(LevelShelfFiller.WaveError.NotNumber));
        Assert.That(LevelShelfFiller.ParseWaves("0 1.5 1", 3, out _), Is.EqualTo(LevelShelfFiller.WaveError.NotNumber));
        Assert.That(LevelShelfFiller.ParseWaves("0 -1 1", 3, out var none), Is.EqualTo(LevelShelfFiller.WaveError.Negative));
        Assert.That(none, Is.Null);
    }

    [Test] public void OlderOrdersWithoutWavesFollowOneAnother()
    {
        var level = Level(2, 2, (0, 1, -1), (1, 1, -1), (2, 1, -1));
        Assert.That(LevelShelfFiller.EffectiveWaves(level.orders), Is.EqualTo(new[] { 0, 1, 2 }));
        Assert.That(LevelShelfFiller.FirstWaveTypes(level.orders), Is.EquivalentTo(new[] { ItemTypeCatalog.All[0] }));
        Assert.That(new CargoOrder().wave, Is.LessThan(0), "A new Order keeps the legacy one-after-another wave.");
    }

    [Test] public void LaneOutsideLimitsIsReported()
    {
        var level = Standard();
        LevelShelfFiller.Fill(level, true, 0, 0, 0, Free, Seed);
        var cell = LevelShelfFiller.ActiveCells(level.shelfData).First(c => c.GetStack(0).Count > 0 && c.GetStack(1).Count > 0);
        var donor = cell.GetStack(0).items;
        var item = donor[donor.Count - 1];
        donor.RemoveAt(donor.Count - 1);
        cell.GetStack(1).items.Insert(0, item);
        cell.GetStack(1).items.Insert(0, item);
        var health = LevelShelfFiller.Inspect(level, 1, 2);
        int row = level.shelfData.rows.FindIndex(r => r.cells.Contains(cell)), column = level.shelfData.rows[row].cells.IndexOf(cell);
        Assert.That(health.OutsideLanes.Any(lane => lane.Row == row && lane.Column == column && lane.Lane == 1), Is.True);
        Assert.That(health.NotTriple, Is.Not.Empty);
    }

    // Random shelves, Orders and limits: every fill is valid, or rejected with the reason its numbers give.
    [Test] public void RandomConfigurationsFillValidlyOrAreRejectedCorrectly()
    {
        var random = new System.Random(Seed);
        int filled = 0, rejected = 0;
        for (int i = 0; i < SweepConfigs; i++)
        {
            int rows = random.Next(2, ShelfLimits.MaxRows + 1), columns = random.Next(2, ShelfLimits.MaxColumns + 1);
            int count = random.Next(1, 13);
            var orders = new (int, int, int)[count];
            for (int k = 0; k < count; k++) orders[k] = (random.Next(ItemTypeCatalog.Count), random.Next(1, 4), random.Next(0, 3));
            var level = Level(rows, columns, orders);
            bool auto = random.Next(2) == 0;
            int min = random.Next(0, 3), max = random.Next(0, 4), layers = random.Next(0, LevelShelfFiller.MaxLayers + 1);
            int free = random.Next(0, MaxSweepFree + 1);
            var plan = LevelShelfFiller.Fill(level, auto, min, max, layers, free, i);
            int lanes = rows * columns * Width, items = plan.Items, cap = layers > 0 ? layers : LevelShelfFiller.MaxLayers, filledLanes = lanes - plan.Free;
            if (plan.Ok)
            {
                filled++;
                AssertValid(level, plan);
            }
            else
            {
                rejected++;
                bool fits = items > 0 && plan.Free >= 1 && items <= filledLanes * cap && cap <= LevelShelfFiller.MaxLayers &&
                            plan.Min >= 0 && plan.Min <= plan.Max && plan.Max <= cap && plan.Min * filledLanes <= items && plan.Max * filledLanes >= items;
                Assert.That(fits, Is.False, $"Rejected a feasible configuration: {plan.Problem}");
                Assert.That(Positions(level).Replace(",", string.Empty).Replace("|", string.Empty).Replace("/", string.Empty), Is.Empty);
            }
            Object.DestroyImmediate(level);
        }
        UnityEngine.Debug.Log($"LevelShelfFillerTests: {SweepConfigs} random configurations, {filled} filled and valid, {rejected} rejected with a reason");
        Assert.That(filled, Is.GreaterThan(0));
        Assert.That(rejected, Is.GreaterThan(0));
    }

    // ---------------------------------------------------------------- empty lanes, limits and ready triples

    // The 42 items and 7 types of Level 10: 14 matches.
    private LevelData LikeLevelTen() => Level(4, 3, (0, 2, 0), (1, 2, 0), (2, 2, 1), (3, 2, 1), (4, 2, 2), (5, 2, 2), (6, 2, 3));
    private LevelData Few(int rows, int columns, int types) => Level(rows, columns, Enumerable.Range(0, types).Select(t => (t, 1, t / 2)).ToArray());
    private LevelData Shelf(string name) =>
        name == "L10" ? LikeLevelTen() : name == "3x3" ? Few(3, 3, 6) : name == "4x3" ? Few(4, 3, 8) : Few(2, 2, 3);

    private static bool StartsWithTriple(LevelData level) => LevelShelfFiller.ActiveCells(level.shelfData).Any(cell =>
        Enumerable.Range(0, Width).All(lane => cell.GetStack(lane).Count > 0) && Enumerable.Range(0, Width).Select(lane => cell.GetStack(lane).GetTop()).Distinct().Count() == 1);

    [TestCase("L10", 3)] [TestCase("L10", 6)] [TestCase("L10", 9)]
    public void AMinimumOfZeroKeepsTheEmptyLanesAskedFor(string shelf, int free)
    {
        for (int seed = 0; seed < Runs; seed++)
        {
            var level = Shelf(shelf);
            var plan = LevelShelfFiller.Fill(level, false, 0, 3, 0, free, seed);
            Assert.That(plan.Ok, Is.True, plan.Problem.ToString());
            Assert.That(LaneSizes(level).Count(size => size == 0), Is.EqualTo(free), "seed " + seed);
            Assert.That(plan.Min, Is.EqualTo(1));
            Object.DestroyImmediate(level);
        }
    }

    [TestCase("3x3", true, 0, 9)] [TestCase("4x3", true, 0, 12)] [TestCase("3x3", false, 0, 9)] [TestCase("4x3", false, 1, 12)]
    [TestCase("L10", true, 0, 6)]
    public void ThePlanStatesTheEmptyLanesTheShelfGets(string shelf, bool auto, int min, int expected)
    {
        for (int seed = 0; seed < Runs; seed++)
        {
            var level = Shelf(shelf);
            var plan = LevelShelfFiller.Fill(level, auto, min, 3, 0, 6, seed);
            Assert.That(plan.Ok, Is.True, plan.Problem.ToString());
            Assert.That(LaneSizes(level).Count(size => size == 0), Is.EqualTo(expected));
            Assert.That(plan.Free, Is.EqualTo(expected), "The plan is what the window shows.");
            Object.DestroyImmediate(level);
        }
    }

    [Test] public void HidingOnASingleFilledCellNoLongerForcesATriple()
    {
        int triples = 0;
        for (int seed = 0; seed < Runs; seed++)
        {
            var level = Shelf("2x2");
            LevelShelfFiller.Fill(level, false, 1, 3, 0, 9, seed);
            LevelShelfFiller.Reshuffle(level, true, seed);
            if (StartsWithTriple(level)) triples++;
            Object.DestroyImmediate(level);
        }
        // Plain dealing of nine items of three types gives a triple in 3 of 84 front layers.
        Assert.That(triples, Is.LessThan(Runs / 10));
    }

    // API-BEGIN
    [Test] public void SkippedHidingAndReadyTriplesAreReported()
    {
        var single = Shelf("2x2");
        LevelShelfFiller.Fill(single, false, 1, 3, 0, 9, Seed);
        int skipped = 0;
        for (int seed = 0; seed < Runs; seed++)
        {
            var sizes = LaneSizes(single);
            if (!LevelShelfFiller.Reshuffle(single, true, seed)) skipped++;
            Assert.That(LaneSizes(single), Is.EqualTo(sizes));
            Assert.That(LevelShelfFiller.HasReadyTriple(single), Is.EqualTo(StartsWithTriple(single)));
            Assert.That(LevelShelfFiller.Reshuffle(single, false, seed), Is.True, "Nothing was asked to be hidden.");
        }
        Assert.That(skipped, Is.EqualTo(Runs), "The first wave fills every deeper slot, so the front is always three of the last type.");
        // With room to swap, hiding still works and nothing is reported.
        var wide = LikeLevelTen();
        for (int seed = 0; seed < Runs; seed++)
        {
            LevelShelfFiller.Fill(wide, true, 0, 0, 0, 6, seed);
            Assert.That(LevelShelfFiller.Reshuffle(wide, true, seed), Is.True);
            Assert.That(LevelShelfFiller.HasReadyTriple(wide), Is.False);
        }
        // One type only: every deal is a triple.
        var one = Level(2, 2, (0, 1, 0));
        LevelShelfFiller.Fill(one, false, 1, 1, 0, 9, Seed);
        Assert.That(LevelShelfFiller.HasReadyTriple(one), Is.True);
    }

    [TestCase(0, 1, 2, false)] [TestCase(1, 1, 2, false)] [TestCase(2, 1, 2, false)] [TestCase(3, 1, 2, true)] [TestCase(1, 2, 3, true)]
    public void OnlyLanesWithItemsCanBeOutsideTheLimits(int count, int min, int max, bool outside) =>
        Assert.That(LevelShelfFiller.OutsideLimits(count, min, max), Is.EqualTo(outside));

    [Test] public void EmptyLanesAreNotReportedAsOutsideTheLimits()
    {
        var level = LikeLevelTen();
        var plan = LevelShelfFiller.Fill(level, false, 1, 3, 0, 6, Seed);
        var health = LevelShelfFiller.Inspect(level, plan.Min, plan.Max);
        Assert.That(health.OutsideLanes, Is.Empty);
        Assert.That(health.FreeLanes, Is.EqualTo(plan.Free));
        foreach (var cell in LevelShelfFiller.ActiveCells(level.shelfData))
            for (int lane = 0; lane < Width; lane++)
                Assert.That(LevelShelfFiller.OutsideLimits(cell.GetStack(lane).Count, plan.Min, plan.Max), Is.False);
    }
    // API-END

    [TestCase("L10", true, 0, 0, 6)] [TestCase("L10", false, 1, 3, 6)] [TestCase("L10", false, 0, 3, 6)]
    [TestCase("3x3", true, 0, 0, 6)] [TestCase("3x3", false, 0, 3, 6)]
    [TestCase("4x3", true, 0, 0, 6)] [TestCase("4x3", false, 0, 3, 6)]
    [TestCase("2x2", true, 0, 0, 6)] [TestCase("2x2", false, 1, 3, 9)] [TestCase("2x2", false, 0, 3, 3)]
    public void FillThenReshuffleStaysValidEveryRun(string shelf, bool auto, int min, int max, int free)
    {
        var level = Shelf(shelf);
        for (int seed = 0; seed < Runs; seed++)
        {
            var plan = LevelShelfFiller.Fill(level, auto, min, max, 0, free, seed);
            Assert.That(plan.Ok, Is.True, plan.Problem.ToString());
            AssertValid(level, plan);
            AssertCanMove(level);
            LevelShelfFiller.Reshuffle(level, seed % 2 == 0, seed);
            AssertValid(level, plan);
            AssertCanMove(level);
        }
    }

    // A front item in one Cell and an empty front slot in another.
    private static void AssertCanMove(LevelData level)
    {
        var sizes = LaneSizes(level);
        Assert.That(sizes.Any(size => size > 0) && Enumerable.Range(0, sizes.Count).Any(lane => sizes[lane] == 0), Is.True);
    }

    [Test] public void FillAndReshuffleAreFast()
    {
        var level = Standard();
        LevelShelfFiller.Fill(level, true, 0, 0, 0, Free, Seed);
        LevelShelfFiller.Reshuffle(level, true, Seed);
        var watch = Stopwatch.StartNew();
        for (int i = 0; i < Runs; i++) LevelShelfFiller.Fill(level, true, 0, 0, 0, Free, i);
        double fill = watch.Elapsed.TotalMilliseconds / Runs;
        watch.Restart();
        for (int i = 0; i < Runs; i++) LevelShelfFiller.Reshuffle(level, true, i);
        double shuffle = watch.Elapsed.TotalMilliseconds / Runs;
        UnityEngine.Debug.Log($"LevelShelfFillerTests: 4x3 shelf, 54 items: Sinh item {fill:0.000} ms, Sinh lại {shuffle:0.000} ms on average");
        Assert.That(fill, Is.LessThan(FillBudgetMs));
        Assert.That(shuffle, Is.LessThan(ShuffleBudgetMs));
    }
}
