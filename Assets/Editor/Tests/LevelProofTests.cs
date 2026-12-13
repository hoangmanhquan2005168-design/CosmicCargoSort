using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

// Proving that a shelf can be won: the three answers, the result of every Order, and the Level Editor's two
// commands that use it. Levels are in-memory copies; the window is never shown and nothing is saved.
public sealed class LevelProofTests
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const int Width = ShelfLimits.LanesPerCell, Free = 6, Seed = 20261212;
    // Longest the main thread may be held by one call, and the longest wait for a worker to react.
    private const int MaxStallMs = 200, WorkerReactionMs = 1000, JobTimeoutMs = 60000;
    private static readonly int[] Levels = { 5, 10, 15, 20, 30 };
    private readonly List<Object> created = new List<Object>();
    private LevelEditorWindow window;

    [TearDown] public void CleanUp()
    {
        if (window) Object.DestroyImmediate(window);
        window = null;
        foreach (var item in created) if (item) Object.DestroyImmediate(item);
        created.Clear();
    }

    private LevelData Copy(int number)
    {
        var copy = Object.Instantiate(Resources.Load<LevelData>($"Levels/Level_{number:000}"));
        copy.hideFlags = HideFlags.HideAndDontSave;
        copy.placementVariants.Clear();
        created.Add(copy);
        return copy;
    }

    private static int[][] Matches(params (ItemType type, int matches)[] orders) => orders.Select(order =>
    {
        var demand = new int[ItemTypeCatalog.Count];
        demand[(int)order.type] = order.matches;
        return demand;
    }).ToArray();

    private static LevelProver.Report Prove(string[] cells, int[][] orders, int milliseconds = 3000) =>
        LevelProver.Prove(cells, orders, new LevelProver.Settings { Milliseconds = milliseconds, Seed = Seed }, CancellationToken.None);

    private static readonly char A = ItemTypeCatalog.Encode(ItemType.Cake), B = ItemTypeCatalog.Encode(ItemType.Donut);
    private static string[] Shelf(params string[] cells) => cells.Select(cell => cell.Replace('A', A).Replace('B', B)).ToArray();

    // ---------------------------------------------------------------- three answers

    [Test] public void ProvenLinesReplayToAWinAndTheOrderTableFollowsThem()
    {
        int proven = 0;
        foreach (int number in Levels)
            for (int seed = 0; seed < 4; seed++)
            {
                var level = Copy(number);
                LevelShelfFiller.Fill(level, true, 0, 0, 0, Free, Seed + seed);
                if (seed % 2 == 1) LevelShelfFiller.Reshuffle(level, true, Seed + seed);
                var audit = LevelAudit.Inspect(level);
                var cells = LevelFillSearch.Encode(level);
                Assert.That(LevelFillSearch.Orders(level), Is.EqualTo(audit.Orders));
                var report = LevelProver.Prove(cells, audit.Orders, new LevelProver.Settings { Milliseconds = 1500, Seed = seed, UseSolver = false }, CancellationToken.None);
                string context = $"Level {number}, seed {seed}: {report.Verdict}";
                Assert.That(report.Verdict, Is.Not.EqualTo(LevelProver.Verdict.Impossible), context);
                Assert.That(report.Orders.Length, Is.EqualTo(audit.Orders.Length), context);
                // The game's own replay is the judge, for wins and for the best attempt alike.
                var states = LevelSolver.Replay(audit, report.Moves).ToArray();
                bool won = states.Last().Won;
                Assert.That(report.Verdict == LevelProver.Verdict.Proven, Is.EqualTo(won), context);
                Assert.That(report.PeakStorage, Is.LessThanOrEqualTo(GameManager.StorageCapacity), context);
                for (int k = 0; k < audit.Orders.Length; k++)
                {
                    int move = report.Orders[k].FinishedAt;
                    if (move == 0) Assert.That(states.Last().Order, Is.LessThanOrEqualTo(k), context);
                    else Assert.That(states[move].Order > k && states[move - 1].Order <= k, Is.True, $"{context}: Order {k + 1} at move {move}");
                }
                if (won) { proven++; Assert.That(report.Unfinished, Is.Zero, context); }
                else Assert.That(report.Order, Is.EqualTo(states.Last().Order), context);
            }
        Assert.That(proven, Is.GreaterThanOrEqualTo(12));
    }

    [Test] public void ALineThatDoesNotWinIsNoProof()
    {
        var cells = Shelf("AA-", "A--", "BB-", "B--");
        var orders = Matches((ItemType.Cake, 1), (ItemType.Donut, 1));
        var report = Prove(cells, orders);
        Assert.That(report.Verdict, Is.EqualTo(LevelProver.Verdict.Proven));
        Assert.That(report.Moves.Count, Is.EqualTo(2));
        Assert.That(LevelProver.Wins(cells, orders, report.Moves), Is.True);
        Assert.That(LevelProver.Wins(cells, orders, report.Moves.Take(1).ToList()), Is.False, "It stops before the win.");
        Assert.That(LevelProver.Wins(cells, orders, report.Moves.Concat(report.Moves).ToList()), Is.False, "It has an illegal move.");
        Assert.That(LevelProver.Wins(cells, orders, new List<LevelSolver.Move>()), Is.False);
    }

    [Test] public void BrokenShelvesAreImpossibleForTheRightReason()
    {
        var orders = Matches((ItemType.Cake, 1), (ItemType.Donut, 1));
        void Expect(string[] cells, LevelProver.Obstacle obstacle, int order, int count = -1)
        {
            var report = Prove(cells, orders);
            Assert.That(report.Verdict, Is.EqualTo(LevelProver.Verdict.Impossible), obstacle.ToString());
            Assert.That(report.Obstacle, Is.EqualTo(obstacle));
            Assert.That(report.Order, Is.EqualTo(order), obstacle.ToString());
            if (count >= 0) Assert.That(report.Count, Is.EqualTo(count), obstacle.ToString());
            Assert.That(report.Unfinished, Is.EqualTo(orders.Length));
            Assert.That(LevelEditorText.ProofCause(report), Is.Not.Empty);
        }
        Expect(Shelf("AA-", "A--", "B--"), LevelProver.Obstacle.MissingItems, 1, 2);
        Expect(Shelf("AA-", "AA-", "BB-", "B--"), LevelProver.Obstacle.SpareItems, -1, 1);
        Expect(Shelf("ABA", "BAB"), LevelProver.Obstacle.NoFreeSlot, 0);
        // One Cell: nothing can be dropped into another, so every position is visited quickly and none wins.
        orders = Matches((ItemType.Cake, 1));
        Expect(Shelf("AA-A--"), LevelProver.Obstacle.Exhausted, 0);
    }

    [Test] public void RunningOutOfTimeIsNeitherYesNorNo()
    {
        var level = Copy(30);
        LevelShelfFiller.Fill(level, true, 0, 0, 0, Free, Seed);
        var report = LevelProver.Prove(LevelFillSearch.Encode(level), LevelFillSearch.Orders(level), new LevelProver.Settings { Milliseconds = 1, Seed = Seed }, CancellationToken.None);
        Assert.That(report.Verdict, Is.EqualTo(LevelProver.Verdict.Unproven));
        Assert.That(report.Unfinished, Is.GreaterThan(0));
        Assert.That(LevelEditorText.ProofEnding(report), Does.Contain($"Còn {report.Unfinished} đơn"));
    }

    [Test] public void CancellingStopsTheWorkSoon()
    {
        var level = Copy(30);
        LevelShelfFiller.Fill(level, true, 0, 0, 0, Free, Seed);
        var cells = LevelFillSearch.Encode(level);
        var orders = LevelFillSearch.Orders(level);
        using (var source = new CancellationTokenSource(100))
        {
            var watch = Stopwatch.StartNew();
            try { LevelProver.Prove(cells, orders, new LevelProver.Settings { Milliseconds = JobTimeoutMs, Seed = Seed }, source.Token); }
            catch (OperationCanceledException) { }
            Assert.That(watch.ElapsedMilliseconds, Is.LessThan(WorkerReactionMs));
        }
    }

    // ---------------------------------------------------------------- repair

    [Test] public void SwapsKeepItemsLaneSizesAndHiding()
    {
        var random = new System.Random(Seed);
        int swapped = 0;
        foreach (int number in Levels)
            for (int seed = 0; seed < 10; seed++)
            {
                var level = Copy(number);
                LevelShelfFiller.Fill(level, true, 0, 0, 0, Free, Seed + seed);
                if (!LevelShelfFiller.Reshuffle(level, true, Seed + seed)) continue;
                var hidden = new HashSet<int>(LevelShelfFiller.FirstWaveTypes(level.orders).Select(type => (int)type));
                var orders = LevelFillSearch.Orders(level);
                var before = LevelFillSearch.Encode(level);
                var after = (string[])before.Clone();
                for (int k = 0; k < orders.Length; k++) if (LevelShelfRepair.Help(after, orders, k, hidden, random)) swapped++;
                Assert.That(Sorted(after), Is.EqualTo(Sorted(before)), "The same items.");
                Assert.That(after.Select(cell => new string(cell.Select(item => item == LevelSolver.Empty ? '-' : 'x').ToArray())),
                    Is.EqualTo(before.Select(cell => new string(cell.Select(item => item == LevelSolver.Empty ? '-' : 'x').ToArray()))), "The same slots.");
                int Shown(string[] cells) => cells.Sum(cell => cell.Take(Width).Count(item => hidden.Contains(ItemTypeCatalog.Decode(item))));
                Assert.That(Shown(after), Is.LessThanOrEqualTo(Shown(before)), "Hidden items stay off the front.");
            }
        Assert.That(swapped, Is.GreaterThan(0));
    }

    private static string Sorted(string[] cells) => new string(string.Concat(cells).OrderBy(item => item).ToArray());

    // ---------------------------------------------------------------- the window

    private object Call(string name, params object[] arguments) =>
        typeof(LevelEditorWindow).GetMethods(Any).First(m => m.Name == name && m.GetParameters().Length == arguments.Length).Invoke(window, arguments);
    private object Get(string name) => typeof(LevelEditorWindow).GetField(name, Any).GetValue(window);
    private void Set(string name, object value) => typeof(LevelEditorWindow).GetField(name, Any).SetValue(window, value);
    private LevelData Working => (LevelData)Get("working");
    private LevelProver.Report Proof => (LevelProver.Report)Get("proof");
    private VisualElement Root => window.rootVisualElement;
    private string State => JsonUtility.ToJson(Working.shelfData);

    private void OpenWindow(LevelData level)
    {
        window = ScriptableObject.CreateInstance<LevelEditorWindow>();
        Call("CreateGUI");
        Call("Select", level, false);
        Set("laneAuto", true);
        Set("layersAuto", true);
        Set("hideFirstWave", true);
        Call("RefreshView");
        Undo.IncrementCurrentGroup();
    }

    // Runs the window's frames until its job is done; returns the longest one.
    private long Finish()
    {
        var total = Stopwatch.StartNew();
        long longest = 0;
        while (Get("job") != null)
        {
            Assert.That(total.ElapsedMilliseconds, Is.LessThan(JobTimeoutMs));
            var frame = Stopwatch.StartNew();
            Call("Update");
            longest = Math.Max(longest, frame.ElapsedMilliseconds);
            Thread.Sleep(5);
        }
        // Ends the frame the result was applied in.
        Set("edited", false);
        Call("Changed", true, false);
        Undo.FlushUndoRecordObjects();
        Call("RefreshView");
        return longest;
    }

    [Test] public void CheckingShowsEveryOrderAndAnEditDropsTheResult()
    {
        OpenWindow(Copy(10));
        string shelf = State;
        Call("CheckSolvable");
        Assert.That(Get("job"), Is.Not.Null);
        Assert.That(Root.Q("progress-row").ClassListContains("le-hidden"), Is.False);
        Assert.That(Finish(), Is.LessThan(MaxStallMs));
        Assert.That(State, Is.EqualTo(shelf), "Checking changes nothing.");
        Assert.That(Proof.Verdict, Is.EqualTo(LevelProver.Verdict.Proven));
        Assert.That(Root.Q<Label>("proof-verdict").text, Does.Contain("Giải được"));
        Assert.That(Root.Q<Label>("proof-ending").text, Is.EqualTo($"Cả {Working.orders.Count} đơn đều hoàn thành được."));
        for (int k = 0; k < Working.orders.Count; k++)
            Assert.That(Root.Q("proof-order-" + k).Query<Label>().ToList().Select(label => label.text), Does.Contain(Proof.Orders[k].FinishedAt.ToString()));
        // Changing only the purpose keeps the proof; moving an item drops it.
        Working.purpose += " ";
        Call("Changed", true, false);
        Assert.That(Proof, Is.Not.Null);
        Call("Reshuffle");
        Set("edited", false);
        Call("Changed", true, false);
        Assert.That(Proof, Is.Null);
    }

    [Test] public void EditingDuringACheckStopsIt()
    {
        OpenWindow(Copy(30));
        Call("FillItems");
        Set("edited", false);
        Call("Changed", true, false);
        Call("CheckSolvable");
        Call("Reshuffle");
        Set("edited", false);
        Call("Changed", true, false);
        Assert.That(Get("job"), Is.Null);
        Assert.That(Proof, Is.Null);
    }

    [Test] public void CancellingAHundredTimesNeitherBlocksNorLeaks()
    {
        OpenWindow(Copy(30));
        Call("FillItems");
        Set("edited", false);
        Call("Changed", true, false);
        string shelf = State;
        int levels = Resources.FindObjectsOfTypeAll<LevelData>().Length;
        long before = 0, longest = 0;
        for (int i = 0; i < 100; i++)
        {
            var watch = Stopwatch.StartNew();
            Call(i % 2 == 0 ? "CheckSolvable" : "FillUntilProven");
            longest = Math.Max(longest, watch.ElapsedMilliseconds);
            var worker = (System.Threading.Tasks.Task)Get("job");
            Assert.That(worker, Is.Not.Null);
            Thread.Sleep(10);
            watch.Restart();
            // The job itself is cancelled, so a shelf proven in those few milliseconds is not applied.
            Call("CancelJob");
            longest = Math.Max(longest, watch.ElapsedMilliseconds);
            Assert.That(Get("job"), Is.Null);
            Assert.That(worker.Wait(WorkerReactionMs), Is.True, "The worker stops.");
            if (i == 19) before = GC.GetTotalMemory(true);
        }
        long grown = GC.GetTotalMemory(true) - before;
        Assert.That(longest, Is.LessThan(MaxStallMs));
        Assert.That(State, Is.EqualTo(shelf));
        Assert.That(Resources.FindObjectsOfTypeAll<LevelData>().Length, Is.EqualTo(levels), "No copy of the level is left.");
        Assert.That(grown, Is.LessThan(8 << 20), "bytes kept over 80 cancelled jobs");
        UnityEngine.Debug.Log($"LevelProofTests: 100 cancelled jobs, longest call {longest} ms, memory {grown / 1024} KB.");
    }

    [TestCase(15, true, 0, 0, 0)] [TestCase(20, false, 1, 3, 6)] [TestCase(15, false, 1, 3, 9)]
    public void FillUntilProvenKeepsTheLimitsAndIsOneUndoStep(int number, bool auto, int min, int max, int free)
    {
        OpenWindow(Copy(number));
        if (!auto) foreach (var (name, value) in new[] { ("laneMin", min), ("laneMax", max), ("laneFree", free), ("laneFreeTyped", free) }) Set(name, value);
        Set("laneAuto", auto);
        var plan = (LevelShelfFiller.Plan)Call("Plan");
        Assert.That(plan.Ok, Is.True);
        string before = State;
        Call("FillUntilProven");
        Finish();
        Assert.That(State, Is.Not.EqualTo(before));
        Assert.That(LevelItemBalance.Differences(Working), Is.Empty);
        var health = LevelShelfFiller.Inspect(Working, plan.Min, plan.Max);
        Assert.That(health.OutsideLanes, Is.Empty);
        Assert.That(health.FreeLanes, Is.EqualTo(plan.Free));
        Assert.That(LevelShelfFiller.HasReadyTriple(Working), Is.False);
        Assert.That(Proof, Is.Not.Null, "The proof of the new shelf is shown with it.");
        Assert.That(LevelSolver.Replay(LevelAudit.Inspect(Working), Proof.Moves).Last().Won, Is.True);
        Assert.That(Root.Q<Label>("fill-summary").text, Does.Contain("chứng minh được"));
        // The limits are the designer's.
        Assert.That(Get("laneAuto"), Is.EqualTo(auto));
        if (!auto) Assert.That((Get("laneMin"), Get("laneMax"), Get("laneFree")), Is.EqualTo(((object)min, (object)max, (object)free)));
        Undo.PerformUndo();
        Assert.That(State, Is.EqualTo(before), "One Ctrl+Z brings the earlier shelf back.");
    }

    [Test] public void WithoutAWinnableShelfNothingChangesAndAdviceIsMeasured()
    {
        // One Cell can never be won: an item has nowhere else to go.
        var level = Copy(5);
        level.shelfData.rows.RemoveRange(1, level.shelfData.rows.Count - 1);
        level.shelfData.rows[0].cells.RemoveRange(1, level.shelfData.rows[0].cells.Count - 1);
        level.shelfData.rows[0].cells[0].inactive = false;
        level.orders.RemoveRange(1, level.orders.Count - 1);
        level.orders[0].requirements.RemoveRange(1, level.orders[0].requirements.Count - 1);
        level.orders[0].requirements[0].quantity = 1;
        level.orderStepTargets.Clear();
        OpenWindow(level);
        Set("fillTries", 3);
        Set("fillSeconds", 5);
        string before = State;
        Call("FillUntilProven");
        Finish();
        Assert.That(State, Is.EqualTo(before));
        Assert.That(Root.Q<Label>("fill-summary").text, Does.Contain("Không tìm được"));
        var result = (LevelFillSearch.Result)Get("fillResult");
        Assert.That((result.Tries, result.Proven), Is.EqualTo((3, 0)));
        Assert.That(result.Advice.Select(advice => advice.Change), Does.Contain(LevelFillSearch.Change.NoHiding));
        Assert.That(result.Advice.All(advice => advice.Tried > 0 && advice.Proven == 0), Is.True);
    }
}
