using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

// The rule behind the Level Editor: three items per match, always. Resizing deals the same items onto the new
// shelf or is refused; topping up matches the Orders again; a shelf that does not match cannot be saved,
// played or checked. Levels are in-memory copies; no asset is written.
public sealed class LevelItemBalanceTests
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const int Width = ShelfLimits.LanesPerCell, MatchSize = ShelfLimits.LanesPerCell, Seed = 4711;
    private const int Chains = 300, MinResizes = 10, MaxResizes = 20, Runs = 400, AuthoredLevels = 30;
    private static readonly int[] Levels = { 5, 10, 15, 20, 30 };
    private static readonly (int rows, int columns)[] Presets = { (2, 2), (3, 2), (3, 3), (4, 3) };
    private readonly List<Object> created = new List<Object>();

    [TearDown] public void DestroyObjects()
    {
        foreach (var item in created) if (item) Object.DestroyImmediate(item);
        created.Clear();
    }

    private LevelData Copy(int number)
    {
        var copy = Object.Instantiate(Resources.Load<LevelData>($"Levels/Level_{number:000}"));
        copy.hideFlags = HideFlags.HideAndDontSave;
        created.Add(copy);
        return copy;
    }

    private static List<List<ItemType>> Lanes(LevelData level) =>
        LevelShelfFiller.ActiveCells(level.shelfData).SelectMany(cell => Enumerable.Range(0, Width).Select(lane => cell.GetStack(lane).items)).ToList();

    private static List<int> Sizes(LevelData level) => Lanes(level).Select(items => items.Count).ToList();

    // ---------------------------------------------------------------- counts

    [Test] public void EveryAuthoredLevelHoldsThreeItemsPerMatch()
    {
        for (int number = 1; number <= AuthoredLevels; number++)
        {
            var level = Resources.Load<LevelData>($"Levels/Level_{number:000}");
            Assert.That(LevelItemBalance.Differences(level), Is.Empty, level.name);
            Assert.That(LevelItemBalance.OnShelf(level).Sum(), Is.EqualTo(MatchSize * level.orders.Sum(order => order.requirements.Sum(r => r.quantity))));
        }
    }

    [Test] public void DifferencesNameTheTypeAndBothCounts()
    {
        var level = Copy(11);
        var lane = Lanes(level).First(items => items.Count > 0);
        var type = lane[0];
        lane.RemoveAt(0);
        var difference = LevelItemBalance.Differences(level).Single();
        int need = LevelItemBalance.Needed(level)[(int)type];
        Assert.That((difference.Type, difference.Have, difference.Need), Is.EqualTo((type, need - 1, need)));
        Assert.That(LevelEditorText.Mismatch(LevelItemBalance.Differences(level)), Does.Contain($"{type} thiếu 1 ({need - 1}/{need})"));
    }

    // ---------------------------------------------------------------- resize

    // Whether any count of empty lanes satisfies the limits, checked one by one.
    private static bool Holds(int items, int lanes, bool auto, int min, int max, int layers)
    {
        int cap = layers > 0 ? layers : LevelShelfFiller.MaxLayers;
        for (int filled = 1; filled < lanes; filled++)
            if (auto ? items <= filled * cap && items >= filled : max <= cap && min <= max && min * filled <= items && items <= max * filled) return true;
        return false;
    }

    /// <summary>
    /// Through the window, with its undo: every resize either deals the same items within the limits and the
    /// empty lanes on display, or changes nothing and says which shelf would do. Undoing all of them, one by
    /// one, returns every earlier level exactly.
    /// </summary>
    [Test] public void RandomResizesConserveItemsOrAreRefused()
    {
        var random = new System.Random(Seed);
        var tally = new SortedDictionary<string, (int done, int refused)>();
        int resizes = 0, warned = 0, undone = 0;
        var window = Window();
        for (int chain = 0; chain < Chains; chain++)
        {
            Open(window, Levels[chain % Levels.Length]);
            var level = Working(window);
            // Half the sessions use limits set by hand, a third a fixed layer count.
            bool auto = chain % 2 == 0, layersAuto = chain % 3 != 0;
            int max = random.Next(2, 4), min = random.Next(1, 3), layers = random.Next(2, 4), free = random.Next(1, 10);
            Set(window, ("laneAuto", auto), ("layersAuto", layersAuto), ("laneMin", min), ("laneMax", max), ("layerCount", layers),
                ("laneFree", free), ("laneFreeTyped", free), ("hideFirstWave", chain % 4 < 2));
            int cap = layersAuto ? 0 : layers;
            var counts = LevelItemBalance.OnShelf(level);
            int items = counts.Sum();
            var states = new List<string> { EditorJsonUtility.ToJson(level) };
            for (int i = random.Next(MinResizes, MaxResizes + 1); i > 0; i--)
            {
                int fromRows = level.shelfData.rows.Count, fromColumns = level.shelfData.rows[0].cells.Count, rows, columns;
                do (rows, columns) = random.Next(4) > 0 ? Presets[random.Next(Presets.Length)] : (random.Next(1, ShelfLimits.MaxRows + 1), random.Next(1, ShelfLimits.MaxColumns + 1));
                while ((rows, columns) == (fromRows, fromColumns));
                string before = EditorJsonUtility.ToJson(level), context = $"session {chain}: {items} items, {fromRows}x{fromColumns} to {rows}x{columns}, auto {auto}, {min}-{max}, layers {cap}, free {free}";
                Resize(window, rows, columns);
                resizes++;
                string toast = Toast(window), pair = $"{fromRows}x{fromColumns} > {rows}x{columns}";
                tally.TryGetValue(pair, out var count);
                bool possible = Holds(items, rows * columns * Width, auto, min, max, cap);
                if (level.shelfData.rows.Count == rows && level.shelfData.rows[0].cells.Count == columns)
                {
                    tally[pair] = (count.done + 1, count.refused);
                    Assert.That(possible, Is.True, context);
                    Assert.That(LevelItemBalance.OnShelf(level), Is.EqualTo(counts), context);
                    AssertWithinPlan(level, (LevelShelfFiller.Plan)Method(window, "Plan", 0).Invoke(window, null), auto, min, max, context);
                    if (LevelShelfFiller.HasReadyTriple(level)) { warned++; Assert.That(toast, Does.Contain(LevelEditorText.ReadyTriple), context); }
                    Assert.That(toast, Does.Contain($"{items} item vào kệ {rows}×{columns}"), context);
                    states.Add(EditorJsonUtility.ToJson(level));
                }
                else
                {
                    tally[pair] = (count.done, count.refused + 1);
                    Assert.That(possible, Is.False, context);
                    Assert.That(EditorJsonUtility.ToJson(level), Is.EqualTo(before), context);
                    Assert.That(toast, Does.Contain("kệ giữ nguyên"), context);
                    var smallest = LevelItemBalance.SmallestShelf(items, auto, min, max, cap, free);
                    int fewest = Enumerable.Range(1, ShelfLimits.MaxRows).SelectMany(r => Enumerable.Range(1, ShelfLimits.MaxColumns).Select(c => r * c))
                        .Where(cells => Holds(items, cells * Width, auto, min, max, cap)).DefaultIfEmpty(0).Min();
                    Assert.That(smallest.HasValue ? smallest.Value.rows * smallest.Value.columns : 0, Is.EqualTo(fewest), context);
                    if (smallest.HasValue && toast.Contains("nhỏ nhất"))
                        Assert.That(toast, Does.Contain($"{smallest.Value.rows}×{smallest.Value.columns}, cần {smallest.Value.layers} Layer"), context);
                }
            }
            for (int i = states.Count - 2; i >= 0; i--, undone++)
            {
                Undo.PerformUndo();
                Assert.That(EditorJsonUtility.ToJson(level), Is.EqualTo(states[i]), $"session {chain}, undo to {i}");
            }
        }
        Debug.Log($"LevelItemBalanceTests: {Chains} sessions, {resizes} resizes, {undone} undone exactly, {warned} with a ready triple (warned). Done/refused: " +
                  string.Join(", ", tally.Select(pair => $"{pair.Key} {pair.Value.done}/{pair.Value.refused}")));
    }

    private static void AssertWithinPlan(LevelData level, LevelShelfFiller.Plan plan, bool auto, int min, int max, string context)
    {
        Assert.That(plan.Ok, Is.True, context + ": " + plan.Problem);
        var sizes = Sizes(level);
        var filled = sizes.Where(size => size > 0).ToList();
        Assert.That(sizes.Count - filled.Count, Is.EqualTo(plan.Free), context);
        Assert.That(plan.Free, Is.GreaterThanOrEqualTo(1), context);
        Assert.That(filled.All(size => size >= plan.Min && size <= plan.Max && size <= plan.LayerCap), Is.True, context);
        if (auto) Assert.That(filled.Max() - filled.Min(), Is.LessThanOrEqualTo(1), context);
        else Assert.That((plan.Min, plan.Max), Is.EqualTo((min, max)), "Limits typed by hand stay as typed. " + context);
    }

    [Test] public void RefusalNamesTheSmallestShelfAndItsLayers()
    {
        var level = Copy(30);
        string before = EditorJsonUtility.ToJson(level);
        var result = LevelItemBalance.Resize(level, 2, 2, true, 0, 0, 0, 6, true, Seed, () => Assert.Fail("Nothing may be recorded."));
        Assert.That(result.Ok, Is.False);
        Assert.That(EditorJsonUtility.ToJson(level), Is.EqualTo(before));
        // 72 items need 24 lanes of three and an empty one: 25 lanes, so nine Cells.
        Assert.That(result.Smallest, Is.EqualTo((3, 3, 3)));
        string text = LevelEditorText.ResizeRefused(2, 2, result.Plan, result.Smallest);
        Assert.That(text, Does.Contain("chứa tối đa 33 item").And.Contain("đang có 72 item").And.Contain("3×3, cần 3 Layer"));
        // With one layer allowed the same shelf would do with two, and the message says so.
        result = LevelItemBalance.Resize(Copy(11), 3, 3, true, 0, 0, 1, 6, true, Seed);
        Assert.That(LevelEditorText.ResizeRefused(3, 3, result.Plan, result.Smallest), Does.Contain("chứa tới 2 item"));
    }

    [Test] public void ResizingAMismatchedShelfKeepsItsCountsAndStaysBlocked()
    {
        var window = Window();
        Open(window, 11);
        var level = Working(window);
        level.orders[0].requirements[0].quantity++;
        var counts = LevelItemBalance.OnShelf(level);
        foreach (var (rows, columns) in new[] { (3, 3), (4, 3), (3, 2) })
        {
            Resize(window, rows, columns);
            Assert.That(level.shelfData.rows.Count, Is.EqualTo(rows));
            Assert.That(LevelItemBalance.OnShelf(level), Is.EqualTo(counts));
        }
        Assert.That(LevelItemBalance.Differences(level), Is.Not.Empty);
        Assert.That(Method(window, "Save", 0).Invoke(window, null), Is.False);
    }

    [Test] public void GrowingAgainBringsTheTypedEmptyLanesBack()
    {
        var window = Window();
        Open(window, 11);
        Set(window, ("laneAuto", false), ("laneMin", 1), ("laneMax", 3), ("laneFree", 6), ("laneFreeTyped", 6));
        Resize(window, 2, 2);
        Assert.That(Get(window, "laneFree"), Is.EqualTo(1));
        Undo.PerformUndo();
        Assert.That(Get(window, "laneFree"), Is.EqualTo(6));
        Resize(window, 2, 2);
        Resize(window, 4, 3);
        Assert.That(Get(window, "laneFree"), Is.EqualTo(6));
        Assert.That(Sizes(Working(window)).Count(size => size == 0), Is.EqualTo(6));
    }

    [Test] public void ResizingKeepsTheSelectedCellOnlyWhileItExists()
    {
        var window = Window();
        Open(window, 11);
        Method(window, "SelectCell", 2).Invoke(window, new object[] { 1, 1 });
        Resize(window, 3, 3);
        Assert.That((Get(window, "selectedRow"), Get(window, "selectedColumn")), Is.EqualTo(((object)1, (object)1)));
        Method(window, "SelectCell", 2).Invoke(window, new object[] { 2, 2 });
        Resize(window, 3, 2);
        Assert.That(Get(window, "selectedRow"), Is.EqualTo(-1));
    }

    [Test] public void AnEmptyShelfResizesWithoutItems()
    {
        var level = ScriptableObject.CreateInstance<LevelData>();
        created.Add(level);
        LevelItemBalance.Resize(level, 3, 2, true, 0, 0, 0, 6, true, Seed);
        Assert.That(level.shelfData.rows.Select(row => row.cells.Count), Is.EqualTo(new[] { 2, 2, 2 }));
    }

    // ---------------------------------------------------------------- top up and blocking

    [TestCase(1)] [TestCase(-1)]
    public void ChangedOrdersBlockSavingUntilToppedUp(int change)
    {
        var window = Window();
        Open(window, 15);
        var level = Working(window);
        Assert.That(Enabled(window), Is.EqualTo(new[] { true, true, true }));
        var requirement = level.orders.SelectMany(order => order.requirements).First(r => change > 0 || r.quantity > 1);
        requirement.quantity += change;
        Method(window, "RefreshView", 0).Invoke(window, null);
        Assert.That(Enabled(window), Is.EqualTo(new[] { false, false, false }), "Save, Playtest and the solver check are off.");
        var root = window.rootVisualElement;
        Assert.That(root.Q("mismatch").ClassListContains("le-hidden"), Is.False);
        Assert.That(root.Q<Label>("mismatch-text").text, Does.Contain($"{requirement.type} {(change > 0 ? "thiếu" : "thừa")} {MatchSize}"));
        // The shortcut path is blocked too, and the asset stays as it was.
        string asset = EditorJsonUtility.ToJson((LevelData)Get(window, "asset"));
        Assert.That(Method(window, "Save", 0).Invoke(window, null), Is.False);
        Assert.That(EditorJsonUtility.ToJson((LevelData)Get(window, "asset")), Is.EqualTo(asset));
        Method(window, "CheckSolvable", 0).Invoke(window, null);
        Assert.That(Get(window, "job"), Is.Null);
        Method(window, "Playtest", 0).Invoke(window, null);
        Assert.That(EditorApplication.isPlayingOrWillChangePlaymode, Is.False);

        Set(window, ("edited", false));
        Method(window, "TopUp", 0).Invoke(window, null);
        Method(window, "RefreshView", 0).Invoke(window, null);
        Assert.That(LevelItemBalance.Differences(level), Is.Empty);
        Assert.That(Enabled(window), Is.EqualTo(new[] { true, true, true }));
        Assert.That(root.Q("mismatch").ClassListContains("le-hidden"), Is.True);
    }

    [Test] public void RemovingAnItemByHandBlocksSavingAndUndoUnblocks()
    {
        var window = Window();
        Open(window, 11);
        var level = Working(window);
        var cell = LevelShelfFiller.ActiveCells(level.shelfData).First(c => c.GetStack(0).Count > 0);
        Set(window, ("edited", false));
        Method(window, "RemoveItem", 3).Invoke(window, new object[] { cell, 0, 0 });
        Set(window, ("edited", false));
        Method(window, "RefreshView", 0).Invoke(window, null);
        Assert.That(Enabled(window)[0], Is.False);
        Undo.PerformUndo();
        Method(window, "RefreshView", 0).Invoke(window, null);
        Assert.That(Enabled(window)[0], Is.True);
    }

    [Test] public void AFileThatDoesNotMatchIsReportedWhenOpened()
    {
        var window = Window();
        var broken = Copy(11);
        broken.orders[0].requirements[0].quantity++;
        Method(window, "Select", 2).Invoke(window, new object[] { broken, false });
        Assert.That(Toast(window), Does.Contain("Số item lệch so với đơn"));
        Assert.That(Method(window, "Save", 0).Invoke(window, null), Is.False);
    }

    /// <summary>Random Order changes, topped up: the shelf matches within the limits, or stays untouched.</summary>
    [Test] public void ToppingUpMatchesTheOrdersWithinTheLimits()
    {
        var random = new System.Random(Seed);
        int done = 0, refused = 0;
        for (int run = 0; run < Runs; run++)
        {
            var level = Copy(Levels[run % Levels.Length]);
            bool auto = run % 2 == 0;
            int min = random.Next(1, 3), max = random.Next(2, 4), free = random.Next(1, 8);
            for (int i = random.Next(1, 5); i > 0; i--)
            {
                var requirement = level.orders[random.Next(level.orders.Count)].requirements[0];
                if (random.Next(2) == 0) requirement.quantity = Math.Max(1, requirement.quantity + random.Next(-1, 4));
                else requirement.type = ItemTypeCatalog.All[random.Next(ItemTypeCatalog.Count)];
            }
            if (random.Next(3) == 0) level.orders.RemoveAt(random.Next(level.orders.Count));
            string before = EditorJsonUtility.ToJson(level);
            var plan = LevelItemBalance.TopUp(level, auto, min, max, 0, free, run);
            if (!plan.Ok)
            {
                refused++;
                Assert.That(EditorJsonUtility.ToJson(level), Is.EqualTo(before), plan.Problem.ToString());
                continue;
            }
            done++;
            Assert.That(LevelItemBalance.Differences(level), Is.Empty, "run " + run);
            AssertWithinPlan(level, plan, auto, min, max, "run " + run);
            Assert.That(LevelShelfFiller.HasReadyTriple(level), Is.False, "run " + run);
        }
        Debug.Log($"LevelItemBalanceTests: {Runs} top-ups, {done} matched, {refused} refused untouched");
        Assert.That(done, Is.GreaterThan(0));
        Assert.That(refused, Is.GreaterThan(0));
    }

    [Test] public void ToppingUpLeavesTheOtherItemsInPlaceWhenThereIsRoom()
    {
        var level = Copy(11);
        LevelShelfFiller.Fill(level, true, 0, 0, 0, 6, Seed);
        var before = Lanes(level).Select(items => items.ToList()).ToList();
        level.orders[0].requirements[0].quantity++;
        Assert.That(LevelItemBalance.TopUp(level, true, 0, 0, 0, 6, Seed).Ok, Is.True);
        var after = Lanes(level);
        // New items join the back of a lane; the items in front keep their places.
        for (int lane = 0; lane < before.Count; lane++)
            Assert.That(after[lane].Skip(after[lane].Count - before[lane].Count), Is.EqualTo(before[lane]), "lane " + lane);
    }

    [Test] public void ToppingUpIsRefusedWhenTheShelfIsTooSmall()
    {
        var window = Window();
        Open(window, 11);
        // 33 items fill a 2x2 shelf up to its one empty lane.
        Resize(window, 2, 2);
        var level = Working(window);
        level.orders[0].requirements[0].quantity++;
        string before = EditorJsonUtility.ToJson(level);
        Method(window, "TopUp", 0).Invoke(window, null);
        Assert.That(EditorJsonUtility.ToJson(level), Is.EqualTo(before));
        Assert.That(Toast(window), Does.Contain("Không bù được").And.Contain("Kệ không đủ chỗ"));
    }

    // ---------------------------------------------------------------- gather

    [Test] public void GatheringTakesItemsFromElsewhereOrChangesNothing()
    {
        var random = new System.Random(Seed);
        int done = 0, refused = 0;
        for (int run = 0; run < Runs; run++)
        {
            var level = Copy(Levels[run % Levels.Length]);
            var cells = LevelShelfFiller.ActiveCells(level.shelfData);
            var cell = cells[random.Next(cells.Count)];
            var type = level.orders[random.Next(level.orders.Count)].requirements[0].type;
            int last = random.Next(LevelShelfFiller.MaxLayers), first = random.Next(2) == 0 ? last : 0;
            var lanes = Enumerable.Range(0, random.Next(1, Width + 1)).Select(lane => cell.GetStack(lane).items).ToList();
            var counts = LevelItemBalance.OnShelf(level);
            string before = EditorJsonUtility.ToJson(level);
            int missing = LevelItemBalance.Gather(level, type, lanes, first, last, () => { });
            Assert.That(LevelItemBalance.OnShelf(level), Is.EqualTo(counts), "run " + run);
            if (missing > 0) { refused++; Assert.That(EditorJsonUtility.ToJson(level), Is.EqualTo(before)); continue; }
            done++;
            foreach (var items in lanes)
                for (int layer = first; layer <= last; layer++) Assert.That(items[items.Count - 1 - layer], Is.EqualTo(type), "run " + run);
        }
        Assert.That(done, Is.GreaterThan(0));
        Assert.That(refused, Is.GreaterThan(0));
    }

    // ---------------------------------------------------------------- the window, never shown

    private LevelEditorWindow Window()
    {
        var window = ScriptableObject.CreateInstance<LevelEditorWindow>();
        created.Insert(0, window);
        Method(window, "CreateGUI", 0).Invoke(window, null);
        return window;
    }

    private void Open(LevelEditorWindow window, int number)
    {
        Method(window, "Select", 2).Invoke(window, new object[] { Copy(number), false });
        Method(window, "RefreshView", 0).Invoke(window, null);
    }

    // One command per frame: without a running panel the frame is ended by hand.
    private static void Resize(LevelEditorWindow window, int rows, int columns)
    {
        Set(window, ("edited", false));
        Method(window, "SetShelf", 2).Invoke(window, new object[] { rows, columns });
        Set(window, ("edited", false));
        Undo.FlushUndoRecordObjects();
    }

    private static void Set(LevelEditorWindow window, params (string name, object value)[] fields)
    {
        foreach (var (name, value) in fields) typeof(LevelEditorWindow).GetField(name, Any).SetValue(window, value);
    }

    private static object Get(LevelEditorWindow window, string name) => typeof(LevelEditorWindow).GetField(name, Any).GetValue(window);
    private static LevelData Working(LevelEditorWindow window) => (LevelData)Get(window, "working");
    private static string Toast(LevelEditorWindow window) => ((Label)Get(window, "toastText")).text;
    private static bool[] Enabled(EditorWindow window) => new[] { "save", "playtest", "solve" }.Select(name => window.rootVisualElement.Q<Button>(name).enabledSelf).ToArray();
    private static MethodInfo Method(LevelEditorWindow window, string name, int parameters) =>
        typeof(LevelEditorWindow).GetMethods(Any).First(m => m.Name == name && m.GetParameters().Length == parameters);
}
