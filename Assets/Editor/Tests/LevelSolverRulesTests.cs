using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using CosmicCargo.Motion;
using NUnit.Framework;
using UnityEngine;

// LevelSolver is the simulator behind Order step validation: the same moves played on real Cells,
// SpawnPoints, Items and GameManager must give the same shelf, Storage and Order progress. Steps are
// clearing moves (see LevelStepAnalysis); their lower bound must never exceed the true minimum.
public sealed class LevelSolverRulesTests
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const int Width = ShelfLimits.LanesPerCell;
    private const int FirstValidatedLevel = 6, LastValidatedLevel = 10;
    private const int RandomWalks = 3, RandomWalkMoves = 40;
    private const int ProofStates = 200000, ProofMilliseconds = 10000, Unbounded = 1000;
    private static readonly FieldInfo ItemTypeField = typeof(Item).GetField("_type", Any);
    private readonly List<GameObject> owned = new List<GameObject>();
    private SceneMotionDirector savedDirector;

    [SetUp] public void SetUp()
    {
        // No scene presentation may react to the test board.
        savedDirector = MotionRuntime.Director;
        MotionRuntime.Director = null;
    }

    [TearDown] public void TearDown()
    {
        foreach (var root in owned) if (root) UnityEngine.Object.DestroyImmediate(root);
        owned.Clear();
        MotionRuntime.Director = savedDirector;
    }

    private sealed class Board
    {
        public Cell[] Cells;
        public GameManager Game;
    }

    private static LevelData Load(int id) =>
        Resources.Load<LevelData>(CosmicCargo.Player.LevelCatalog.ReleasedResourcePath(id));

    private Board Build(string[] cells, IEnumerable<CargoOrder> orders)
    {
        var root = new GameObject("SolverRulesBoard");
        owned.Add(root);
        var game = root.AddComponent<GameManager>();
        ((List<CargoOrder>)typeof(GameManager).GetField("sequence", Any).GetValue(game)).AddRange(orders);
        typeof(GameManager).GetMethod("LoadOrder", Any).Invoke(game, null);
        var built = new Cell[cells.Length];
        for (int c = 0; c < cells.Length; c++)
        {
            var cellObject = new GameObject("Cell" + c);
            cellObject.transform.SetParent(root.transform);
            var cell = cellObject.AddComponent<Cell>();
            var points = new SpawnPoint[Width];
            for (int lane = 0; lane < Width; lane++)
            {
                var point = new GameObject("Lane" + lane);
                point.transform.SetParent(cellObject.transform);
                points[lane] = point.AddComponent<SpawnPoint>();
            }
            cell.spawnLeft = points[0];
            cell.spawnMid = points[1];
            cell.spawnRight = points[2];
            cell.BeginLayerInitialization();
            int depth = cells[c].Length / Width;
            // Authored order is back-to-front, as in BoardManager.
            for (int lane = 0; lane < Width; lane++)
                for (int layer = depth - 1; layer >= 0; layer--)
                {
                    char value = cells[c][layer * Width + lane];
                    if (value == LevelSolver.Empty) continue;
                    var item = new GameObject("Item").AddComponent<Item>();
                    item.transform.SetParent(points[lane].transform);
                    ItemTypeField.SetValue(item, (ItemType)ItemTypeCatalog.Decode(value));
                    points[lane].PushItem(item);
                }
            cell.CompleteLayerInitialization();
            built[c] = cell;
        }
        return new Board { Cells = built, Game = game };
    }

    // The mutation of SpawnPoint.TryTransferTo and the match of MatchSystem.CheckMatchAfterDrop,
    // without drag, motion and audio. Routing is the real GameManager.ResolveCompleted.
    private static void Play(Board board, LevelSolver.Move move)
    {
        var sourceCell = board.Cells[move.From / Width];
        var targetCell = board.Cells[move.To / Width];
        var source = sourceCell.GetSpawnPoints()[move.From % Width];
        var target = targetCell.GetSpawnPoints()[move.To % Width];
        var item = source.TopItem;
        Assert.IsTrue(item && target.IsEmpty(), "the solver offered a move the board does not allow");
        sourceCell.BeginMutation();
        if (targetCell != sourceCell) targetCell.BeginMutation();
        source.RemoveItem(item);
        target.PushItem(item);
        if (targetCell != sourceCell) targetCell.EndMutation();
        sourceCell.EndMutation();

        var top = targetCell.GetTopItems();
        if (!top[0] || !top[1] || !top[2] || !CargoRules.FormsMatch((int)top[0].Type, (int)top[1].Type, (int)top[2].Type)) return;
        targetCell.BeginMutation();
        foreach (var product in top) product.currentSpawn.RemoveItem(product);
        targetCell.EndMutation();
        Assert.IsTrue(board.Game.ResolveCompleted(top[1]), "GameManager refused the match (CanInteract)");
    }

    private static void AssertSame(Board board, LevelSolver.State state, int[][] orders, string step)
    {
        for (int c = 0; c < board.Cells.Length; c++)
        {
            var cell = board.Cells[c];
            int active = cell.ActiveLayerIndex, last = Math.Max(active, cell.GetMaxLayerCount() - 1);
            var chars = new char[(last - active + 1) * Width];
            for (int layer = 0; layer <= last - active; layer++)
            {
                var items = cell.GetItemsAtLayer(active + layer);
                for (int lane = 0; lane < Width; lane++)
                    chars[layer * Width + lane] = items[lane] ? ItemTypeCatalog.Encode(items[lane].Type) : LevelSolver.Empty;
            }
            Assert.AreEqual(state.Cells[c], new string(chars), $"{step}: Cell {c}");
        }
        var storage = (StoredCargo[])typeof(GameManager).GetField("storage", Any).GetValue(board.Game);
        for (int slot = 0; slot < state.Storage.Length; slot++)
            Assert.AreEqual(state.Storage[slot], storage[slot] == null ? LevelSolver.Empty : ItemTypeCatalog.Encode(storage[slot].type), $"{step}: Storage {slot}");
        Assert.AreEqual(state.Order, board.Game.ActiveOrderIndex, $"{step}: Order");
        if (state.Order >= orders.Length) return;
        var remaining = (CargoRequirement[])typeof(GameManager).GetField("remaining", Any).GetValue(board.Game);
        var demand = new int[state.Demand.Length];
        foreach (var requirement in remaining) demand[(int)requirement.type] += requirement.quantity;
        CollectionAssert.AreEqual(state.Demand, demand, $"{step}: demand");
    }

    private static string[] Encode(LevelAudit audit) => audit.Cells.Select(c => LevelSolver.Encode(c.data)).ToArray();

    [Test] public void SolverWitnessPlaysTheSameOnTheRealBoard()
    {
        var config = LevelGenerationConfig.CreateDefaults();
        try
        {
            for (int id = FirstValidatedLevel; id <= LastValidatedLevel; id++)
            {
                var level = Load(id);
                var audit = LevelAudit.Inspect(level);
                var witness = LevelSolver.Search(audit, config.solverStateBudget, config.solverTimeBudgetMs);
                Assert.AreEqual(LevelSolver.Status.SOLVABLE, witness.Outcome, $"Level {id}: {witness.Reason}");
                var board = Build(Encode(audit), level.orders);
                var state = LevelSolver.Start(Encode(audit), audit.Orders);
                for (int i = 0; i < witness.Moves.Count; i++)
                {
                    Play(board, witness.Moves[i]);
                    state = LevelSolver.Apply(state, witness.Moves[i], audit.Orders, -1);
                    AssertSame(board, state, audit.Orders, $"Level {id} move {i + 1}");
                }
                Assert.IsTrue(board.Game.AllOrdersComplete, $"Level {id}: witness did not finish the Orders");
            }
        }
        finally { UnityEngine.Object.DestroyImmediate(config); }
    }

    [Test] public void RandomLegalMovesPlayTheSameOnTheRealBoard()
    {
        var random = new System.Random(20261210);
        for (int id = FirstValidatedLevel; id <= LastValidatedLevel; id++)
        {
            var level = Load(id);
            var audit = LevelAudit.Inspect(level);
            for (int walk = 0; walk < RandomWalks; walk++)
            {
                var board = Build(Encode(audit), level.orders);
                var state = LevelSolver.Start(Encode(audit), audit.Orders);
                for (int i = 0; i < RandomWalkMoves && state.Order < audit.Orders.Length; i++)
                {
                    // Overflow ends the run on both sides; the walk stays inside the playable states.
                    var moves = LevelSolver.LegalMoves(state, null)
                        .Where(m => !LevelSolver.Apply(state, m, audit.Orders, -1).Overflow).ToList();
                    if (moves.Count == 0) break;
                    var move = moves[random.Next(moves.Count)];
                    Play(board, move);
                    state = LevelSolver.Apply(state, move, audit.Orders, -1);
                    AssertSame(board, state, audit.Orders, $"Level {id} walk {walk} move {i + 1}");
                }
            }
        }
    }

    private static int[] Demand(char type)
    {
        var demand = new int[ItemTypeCatalog.Count];
        demand[ItemTypeCatalog.Decode(type)] = 1;
        return demand;
    }

    // Clearing steps are counted for the Order "one match of A" (A and the blockers B-F are valid
    // catalog codes); every board leaves enough free lanes to park what is cleared.
    private static LevelStepAnalysis.StepRange Exact(string shelf, params int[][] orders)
    {
        if (orders.Length == 0) orders = new[] { Demand('A') };
        var start = LevelSolver.Start(shelf.Split('/'), orders);
        return LevelStepAnalysis.MinimumClearingSteps(start, orders, Unbounded, Unbounded, ProofStates, ProofMilliseconds, CancellationToken.None);
    }

    private static LevelStepAnalysis.StepRange[] AlongPath(string shelf, int[][] orders, params (int from, int to)[] moves)
    {
        var path = LevelStepAnalysis.Walk(shelf.Split('/'), orders, moves.Select(m => new LevelSolver.Move(m.from, m.to)).ToList(), out string reason);
        Assert.IsNotNull(path, reason);
        Assert.AreEqual(orders.Length, path[path.Count - 1].Order, "the path must finish every Order");
        return LevelStepAnalysis.MeasureOrders(path, orders, null, 0, ProofStates, ProofMilliseconds, CancellationToken.None);
    }

    private static void AssertSteps(int expected, LevelStepAnalysis.StepRange steps)
    {
        Assert.IsTrue(steps.Exact, $"not proven: {steps}");
        Assert.AreEqual(expected, steps.Lower);
    }

    [Test] public void ThreeExposedTargetsInThreeCellsNeedNoSteps()
    {
        // Gathering them into one Cell is free.
        AssertSteps(0, Exact("A--/A--/A--"));
        Assert.AreEqual(0, LevelStepAnalysis.ClearingLowerBound("A--/A--/A--".Split('/'), Demand('A')));
    }

    [Test] public void MovingAnExposedProductToAnotherCellIsFree()
    {
        // B and C cover the third A. D moves from Cell 3 to Cell 4 and stays on top: nothing opens.
        const string before = "BC-A--/A--/A--/D--/---", after = "BC-A--/A--/A--/---/D--";
        AssertSteps(2, Exact(before));
        AssertSteps(2, Exact(after));
        var steps = AlongPath(before, new[] { Demand('A') }, (9, 12), (0, 13), (1, 14), (3, 1), (6, 2));
        AssertSteps(2, steps[0]);
    }

    [Test] public void FiveBlockersAboveTheTargetNeedFiveSteps()
    {
        // Cell 0: B C D on the front layer, E F behind, then A. Five distinct blockers, none can match.
        const string shelf = "BCDEF-A--/A--/A--/---/---";
        AssertSteps(5, AlongPath(shelf, new[] { Demand('A') }, (0, 9), (1, 10), (2, 11), (0, 12), (1, 13), (3, 1), (6, 2))[0]);
        AssertSteps(5, Exact(shelf));
        Assert.AreEqual(5, LevelStepAnalysis.ClearingLowerBound(shelf.Split('/'), Demand('A')));
    }

    [Test] public void AClearingMoveThatMatchesSeveralBlockersCountsOnce()
    {
        // Dropping the B from Cell 1 into Cell 0 matches B B B: both blockers leave in one move.
        const string shelf = "BB-A--/B--/A--/A--";
        AssertSteps(1, AlongPath(shelf, new[] { Demand('A') }, (3, 2), (6, 1), (9, 2))[0]);
        AssertSteps(1, Exact(shelf));
    }

    [Test] public void ATargetAboveAnotherTargetCountsOnlyWhenTheLowerOneIsNeeded()
    {
        // Cell 0 holds A on top of A. With only one other A exposed, the lower A is needed: moving the
        // upper one away (even to gather it) uncovers a target, so it is one step. With a third A
        // exposed elsewhere the lower one is not needed and every move is gathering: zero steps.
        AssertSteps(1, Exact("A--A--/A--"));
        AssertSteps(0, Exact("A--A--/A--/A--"));
    }

    [Test] public void ExposingAnUnusedTargetIsNotAStep()
    {
        // Three A are exposed; gathering the upper A of Cell 0 or 1 reveals another A that is not used.
        AssertSteps(0, Exact("A--A-----/A--A-----/--A/--A"));
    }

    [Test] public void OrderServedFromStorageTakesNoSteps()
    {
        // The first move matches B, which goes to Storage; finishing A then completes the B Order.
        var steps = AlongPath("BB-/B--/AA-/A--", new[] { Demand('A'), Demand('B') }, (3, 2), (9, 8));
        AssertSteps(0, steps[0]);
        AssertSteps(0, steps[1]);
    }

    [Test] public void LowerBoundNeverExceedsTheExactMinimum()
    {
        var random = new System.Random(12345);
        const int Samples = 40, MinimumChecked = 20;
        int checkedCount = 0;
        for (int sample = 0; sample < Samples; sample++)
        {
            // Small random boards: 3-4 Cells of depth 1-3, two to four types, one or two Orders of one
            // match, plus up to two extra triples.
            int cellCount = 3 + random.Next(2), types = 2 + random.Next(3);
            var orders = new int[1 + random.Next(2)][];
            var tokens = new List<char>();
            for (int k = 0; k < orders.Length; k++)
            {
                orders[k] = new int[ItemTypeCatalog.Count];
                int type = random.Next(types);
                orders[k][type]++;
                for (int n = 0; n < Width; n++) tokens.Add(ItemTypeCatalog.Encode((ItemType)type));
            }
            for (int extra = random.Next(3); extra > 0; extra--)
            {
                char type = ItemTypeCatalog.Encode((ItemType)random.Next(types));
                for (int n = 0; n < Width; n++) tokens.Add(type);
            }
            var cells = new char[cellCount][];
            int capacity = 0;
            for (int c = 0; c < cellCount; c++)
            {
                cells[c] = new string(LevelSolver.Empty, Width * (1 + random.Next(3))).ToCharArray();
                capacity += cells[c].Length;
            }
            if (capacity < tokens.Count + Width) continue;
            // Lanes fill front-first, so no product sits behind an empty slot.
            foreach (char token in tokens.OrderBy(_ => random.Next()))
                for (bool placed = false; !placed;)
                {
                    int c = random.Next(cellCount), lane = random.Next(Width);
                    for (int layer = 0; layer < cells[c].Length / Width && !placed; layer++)
                        if (cells[c][layer * Width + lane] == LevelSolver.Empty)
                        {
                            cells[c][layer * Width + lane] = token;
                            placed = true;
                        }
                }
            string shelf = string.Join("/", cells.Select(x => new string(x)));
            var exact = Exact(shelf, orders);
            if (!exact.Exact || exact.Lower >= Unbounded) continue;
            checkedCount++;
            Assert.LessOrEqual(LevelStepAnalysis.ClearingLowerBound(shelf.Split('/'), orders[0]), exact.Lower, shelf);
        }
        Assert.GreaterOrEqual(checkedCount, MinimumChecked, "too few boards were solved exactly");
    }
}
