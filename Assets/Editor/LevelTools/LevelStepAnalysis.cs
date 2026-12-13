using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

/// <summary>
/// Editor-only measurement of "steps per Order". A step is a clearing move: a drag that takes a
/// product off a Cell (or matches in it) while that Cell still holds, deeper, a product the Order
/// uses. Moves between active layers, gathering the Order's products into one Cell and the final
/// matching drop are free; a drag that also matches and clears several products still counts once.
/// The steps of Order k are the fewest clearing moves from the state where Order k-1 finished (on a
/// reference path) until Order k is complete; an Order served entirely from Storage needs 0 steps.
/// </summary>
internal static class LevelStepAnalysis
{
    private const int Width = ShelfLimits.LanesPerCell;

    /// <summary>Proven bounds on the minimum steps of one Order. Lower == Upper means exact.</summary>
    internal sealed class StepRange
    {
        public int Lower, Upper, States;
        public long ElapsedMilliseconds;
        public bool Exact => Lower == Upper;
        public bool Within(int target, int tolerance) => Lower >= target - tolerance && Upper <= target + tolerance;
        public override string ToString() => Exact ? Lower.ToString() : $"{Lower}..{Upper}";
    }

    internal sealed class Diagnostics
    {
        public bool Solvable;
        public string Reason;
        public int Moves, StagingMoves, Promotions, PeakStorage, StorageSlack, ItemTypes;
        public float FrontRatio, OrderFrontRatio, MeanChoices, Score;
        public float[] MeanDepthByType;
        public StepRange[] Orders = Array.Empty<StepRange>();
    }

    // ---------------------------------------------------------------- dig plans

    private const int Unreachable = int.MaxValue / 4;
    private const int Vacant = int.MinValue;

    // Which products an Order uses decides which moves count. A dig plan opens, per Cell, the layers
    // above Depth (counted from the active layer; 0 leaves the Cell closed); the Order may use any
    // product exposed now or inside the opened layers. Blockers are the products above Depth.
    private sealed class DigPlan
    {
        public int[] Depth;
        public int Bound;
    }

    /// <summary>
    /// Admissible lower bound on the clearing moves needed to finish <paramref name="demand"/>
    /// (matches per type): the cheapest dig plan that exposes enough products of every type. One
    /// move clears products of one type only (a drag moves one product and can only match its own
    /// type) and at most three of them, so a plan needs at least ceil(blockers of a type / 3) moves
    /// per type. Products with a negative type are unknown and count as distinct types.
    /// </summary>
    internal static int ClearingLowerBound(string[] cells, int[] demand)
    {
        var plans = DigPlans(cells, demand, Unreachable, true);
        return plans.Count == 0 ? Unreachable : plans[0].Bound;
    }

    /// <summary>
    /// The cheapest dig plan for <paramref name="demand"/>: per Cell the layers it opens (its blockers
    /// sit above that depth) and its bound. Null when no plan exposes enough products. Read-only view
    /// of <see cref="ClearingLowerBound"/> for the Level Editor's blocker overlay.
    /// </summary>
    internal static (int[] depth, int bound)? CheapestPlan(string[] cells, int[] demand)
    {
        var plans = DigPlans(cells, demand, Unreachable, true);
        return plans.Count == 0 ? ((int[], int)?)null : (plans[0].Depth, plans[0].Bound);
    }

    // Dig plans that expose enough products, sorted by bound, with bound below `limit`. With
    // `cheapestOnly` the search keeps tightening the limit and returns the best plan alone.
    private static List<DigPlan> DigPlans(string[] cells, int[] demand, int limit, bool cheapestOnly)
    {
        var plans = new List<DigPlan>();
        var need = new int[demand.Length];
        bool any = false;
        for (int type = 0; type < demand.Length; type++)
        {
            need[type] = demand[type] * Width;
            any |= need[type] > 0;
        }
        if (!any) { plans.Add(new DigPlan { Depth = new int[cells.Length] }); return plans; }
        foreach (string cell in cells)
            for (int lane = 0; lane < Width; lane++)
            {
                int type = TypeAt(cell, lane);
                if (type >= 0 && type < need.Length) need[type]--;
            }

        // Only Cells hiding a demanded product can be part of a plan; their options are the layers
        // that hold one.
        var candidates = new List<int>();
        var options = new List<List<int>>();
        for (int c = 0; c < cells.Length; c++)
        {
            var depths = new List<int>();
            for (int layer = 1; layer < cells[c].Length / Width; layer++)
                for (int lane = 0; lane < Width; lane++)
                {
                    int type = TypeAt(cells[c], layer * Width + lane);
                    if (type >= 0 && type < demand.Length && demand[type] > 0) { depths.Add(layer); break; }
                }
            if (depths.Count == 0) continue;
            candidates.Add(c);
            options.Add(depths);
        }
        var depth = new int[cells.Length];
        var blockers = new int[ItemTypeCatalog.Count];
        int bound = 0, bestLimit = limit;
        Choose(0);
        plans.Sort((x, y) => x.Bound.CompareTo(y.Bound));
        return plans;

        void Block(int type, int sign)
        {
            if (type < 0) { bound += sign; return; }
            bound -= Ceiling(blockers[type]);
            blockers[type] += sign;
            bound += Ceiling(blockers[type]);
        }
        void Use(int type, int sign) { if (type >= 0 && type < need.Length) need[type] -= sign; }
        bool Covered()
        {
            foreach (int missing in need) if (missing > 0) return false;
            return true;
        }
        // Depth-first over candidate Cells; the bound only grows as layers open.
        void Choose(int index)
        {
            if (bound >= bestLimit) return;
            if (Covered() && (cheapestOnly || index == candidates.Count))
            {
                // Opening more layers only adds blockers, so the cheapest plan stops here; the full
                // list also keeps wider plans, which a route may need.
                plans.Add(new DigPlan { Depth = (int[])depth.Clone(), Bound = bound });
                if (cheapestOnly) bestLimit = bound;
                return;
            }
            if (index == candidates.Count) return;
            Choose(index + 1);
            int c = candidates[index], opened = 0;
            string cell = cells[c];
            foreach (int target in options[index])
            {
                // Layers above the target become blockers (and usable once exposed); the target
                // layer becomes usable.
                for (; opened < target; opened++)
                    for (int lane = 0; lane < Width; lane++)
                    {
                        int type = TypeAt(cell, opened * Width + lane);
                        if (type == Vacant) continue;
                        Block(type, 1);
                        if (opened > 0) Use(type, 1);
                    }
                for (int lane = 0; lane < Width; lane++) Use(TypeAt(cell, target * Width + lane), 1);
                depth[c] = target;
                Choose(index + 1);
                for (int lane = 0; lane < Width; lane++) Use(TypeAt(cell, target * Width + lane), -1);
            }
            depth[c] = 0;
            for (int layer = 0; layer < opened; layer++)
                for (int lane = 0; lane < Width; lane++)
                {
                    int type = TypeAt(cell, layer * Width + lane);
                    if (type == Vacant) continue;
                    Block(type, -1);
                    if (layer > 0) Use(type, -1);
                }
        }
    }

    private static int Ceiling(int blockers) => (blockers + Width - 1) / Width;

    // A code outside the catalog reads as unknown (negative), like an unassigned product.
    private static int TypeAt(string cell, int index)
    {
        char value = cell[index];
        if (value == LevelSolver.Empty) return Vacant;
        int type = ItemTypeCatalog.Decode(value);
        return type < ItemTypeCatalog.Count ? type : -1;
    }

    // ---------------------------------------------------------------- exact search

    /// <summary>
    /// Fewest clearing moves to finish the current Order. Every dig plan cheaper than the best found
    /// is searched by A* (plan blockers as heuristic) in increasing bound order. Under a plan, a
    /// demanded product exposed outside it may be moved but not delivered: delivering it would make
    /// its Cell part of a wider plan. Stops once the next plan's bound reaches
    /// <paramref name="enough"/> or the best found, which proves the minimum; on budget exhaustion the
    /// range stays open.
    /// </summary>
    internal static StepRange MinimumClearingSteps(LevelSolver.State start, int[][] orders, int knownUpper, int enough,
        int maxStates, int milliseconds, CancellationToken cancellation)
    {
        var watch = Stopwatch.StartNew();
        if (Done(start, start.Order)) return new StepRange();
        int best = knownUpper, states = 0;
        foreach (var plan in DigPlans(start.Cells, start.Demand, knownUpper, false))
        {
            if (plan.Bound >= Math.Min(best, enough))
                return new StepRange { Lower = Math.Min(plan.Bound, best), Upper = best, States = states, ElapsedMilliseconds = watch.ElapsedMilliseconds };
            int found = SearchPlan(start, orders, plan, best, maxStates, milliseconds, watch, ref states, cancellation, out bool complete);
            best = Math.Min(best, found);
            if (!complete)
                return new StepRange { Lower = Math.Min(plan.Bound, best), Upper = best, States = states, ElapsedMilliseconds = watch.ElapsedMilliseconds };
        }
        return new StepRange { Lower = best, Upper = best, States = states, ElapsedMilliseconds = watch.ElapsedMilliseconds };
    }

    // Cheapest completion under one plan, or `limit` if none is cheaper; `complete` is false when the
    // shared budget ran out first. Each node carries, per Cell, which products may not be delivered.
    private static int SearchPlan(LevelSolver.State start, int[][] orders, DigPlan plan, int limit, int maxStates,
        int milliseconds, Stopwatch watch, ref int states, CancellationToken cancellation, out bool complete)
    {
        complete = true;
        int order = start.Order;
        var layers = new int[start.Cells.Length];
        var untouched = new string[start.Cells.Length];
        for (int c = 0; c < layers.Length; c++)
        {
            layers[c] = start.Cells[c].Length / Width;
            untouched[c] = new string(Usable, start.Cells[c].Length);
        }
        var best = new Dictionary<string, int> { [NodeKey(start, untouched)] = 0 };
        var frontier = new SortedDictionary<int, Stack<(LevelSolver.State state, string[] barred, int cost)>>();
        Push(frontier, (start, untouched, 0), Priority(start, 0, plan, layers, order));
        while (frontier.Count > 0)
        {
            cancellation.ThrowIfCancellationRequested();
            var bucket = First(frontier, out int priority);
            if (priority / PriorityScale >= limit) return limit;
            if (states >= maxStates || watch.ElapsedMilliseconds >= milliseconds) { complete = false; return limit; }
            var (state, barred, cost) = bucket.Pop();
            if (bucket.Count == 0) frontier.Remove(priority);
            if (best.TryGetValue(NodeKey(state, barred), out int recorded) && recorded < cost) continue;
            if (Done(state, order)) return cost;
            foreach (var move in LevelSolver.LegalMoves(state, null))
            {
                var next = LevelSolver.Apply(state, move, orders, -1);
                if (next.Overflow) continue;
                var nextBarred = Bar(state, move, next, barred, plan, layers);
                if (nextBarred == null) continue;
                int nextCost = cost + (Clears(state, move, next, plan, layers) ? 1 : 0);
                string key = NodeKey(next, nextBarred);
                if (best.TryGetValue(key, out int known) && known <= nextCost) continue;
                best[key] = nextCost;
                states++;
                Push(frontier, (next, nextBarred, nextCost), Priority(next, nextCost, plan, layers, order));
            }
        }
        return limit;
    }

    // Frontier order: estimate first (A*); among equal estimates fewer blockers left, then fewer
    // gathering moves left. The tie-breaks change the visit order only.
    private const int PriorityScale = 1 << 16, BlockerScale = 1 << 8;

    private static int Priority(LevelSolver.State state, int cost, DigPlan plan, int[] layers, int order)
    {
        if (Done(state, order)) return cost * PriorityScale;
        int blockers = PlanBlockers(state, plan, layers), gathering = 0;
        for (int type = 0; type < state.Demand.Length; type++)
        {
            if (state.Demand[type] == 0) continue;
            // Cheapest Cell to finish a match in: drops still missing, plus products to move out when
            // the active layer has too few free lanes for them.
            int cheapest = Width * 2;
            foreach (string cell in state.Cells)
            {
                int same = 0, free = 0;
                for (int lane = 0; lane < Width; lane++)
                {
                    int value = TypeAt(cell, lane);
                    if (value == type) same++;
                    else if (value == Vacant) free++;
                }
                int missing = Width - same;
                cheapest = Math.Min(cheapest, missing + Math.Max(0, missing - free));
            }
            gathering += cheapest;
        }
        return (cost + blockers) * PriorityScale + blockers * BlockerScale + gathering;
    }

    private const char Usable = '.', Barred = 'x';

    private static string NodeKey(LevelSolver.State state, string[] barred) =>
        LevelSolver.Key(state, null, false) + "#" + string.Join("/", barred);

    // Layers already removed from Cell c since the plan's start state.
    private static int Opened(LevelSolver.State state, int c, int[] layers) => layers[c] - state.Cells[c].Length / Width;

    private static bool Covering(LevelSolver.State state, int c, DigPlan plan, int[] layers) => Opened(state, c, layers) < plan.Depth[c];

    // A drag counts when it takes a product off a Cell that still covers its planned depth, or matches
    // inside such a Cell; a drag between lanes of one Cell clears nothing.
    private static bool Clears(LevelSolver.State state, LevelSolver.Move move, LevelSolver.State next, DigPlan plan, int[] layers)
    {
        int source = move.From / Width, target = move.To / Width;
        if (source != target && Covering(state, source, plan, layers)) return true;
        return next.Matches > state.Matches && Covering(state, target, plan, layers);
    }

    // Follows the barred marks through the move (LevelSolver.Apply only drops leading layers, so each
    // Cell keeps its suffix), bars demanded products newly exposed outside the plan, and returns null
    // when the move would deliver a barred product.
    private static string[] Bar(LevelSolver.State state, LevelSolver.Move move, LevelSolver.State next, string[] barred,
        DigPlan plan, int[] layers)
    {
        int source = move.From / Width, target = move.To / Width;
        var marks = new char[barred.Length][];
        for (int c = 0; c < marks.Length; c++) marks[c] = barred[c].ToCharArray();
        char moved = marks[source][move.From % Width];
        marks[source][move.From % Width] = Usable;
        marks[target][move.To % Width] = moved;
        if (next.Matches > state.Matches)
        {
            bool delivered = Occupied(next.Storage) <= Occupied(state.Storage);
            for (int lane = 0; lane < Width; lane++)
            {
                if (delivered && marks[target][lane] == Barred) return null;
                marks[target][lane] = Usable;
            }
        }
        var result = new string[marks.Length];
        for (int c = 0; c < marks.Length; c++)
        {
            var cell = new string(marks[c], marks[c].Length - next.Cells[c].Length, next.Cells[c].Length).ToCharArray();
            int opened = Opened(next, c, layers);
            if (opened != Opened(state, c, layers) && opened > plan.Depth[c])
                for (int lane = 0; lane < Width; lane++)
                {
                    int type = TypeAt(next.Cells[c], lane);
                    if (type >= 0 && type < next.Demand.Length && next.Demand[type] > 0) cell[lane] = Barred;
                }
            result[c] = new string(cell);
        }
        return result;
    }

    // Heuristic: the plan's remaining blockers, at most three of one type per move.
    private static int PlanBlockers(LevelSolver.State state, DigPlan plan, int[] layers)
    {
        var blockers = new int[ItemTypeCatalog.Count];
        int bound = 0;
        for (int c = 0; c < state.Cells.Length; c++)
        {
            int above = plan.Depth[c] - Opened(state, c, layers);
            for (int index = 0; index < above * Width; index++)
            {
                int type = TypeAt(state.Cells[c], index);
                if (type == Vacant) continue;
                if (type < 0) bound++;
                else blockers[type]++;
            }
        }
        foreach (int count in blockers) bound += Ceiling(count);
        return bound;
    }

    private static bool Done(LevelSolver.State state, int order) => state.Order > order || state.Demand.Length == 0;

    private static void Push<T>(SortedDictionary<int, Stack<T>> frontier, T item, int estimate)
    {
        if (!frontier.TryGetValue(estimate, out var bucket)) frontier.Add(estimate, bucket = new Stack<T>());
        bucket.Push(item);
    }

    private static Stack<T> First<T>(SortedDictionary<int, Stack<T>> frontier, out int key)
    {
        foreach (var pair in frontier) { key = pair.Key; return pair.Value; }
        throw new InvalidOperationException("Empty frontier.");
    }


    // ---------------------------------------------------------------- path measurement

    /// <summary>Plays <paramref name="moves"/>; returns null and a reason if a move is illegal or loses.</summary>
    internal static List<LevelSolver.State> Walk(string[] cells, int[][] orders, IReadOnlyList<LevelSolver.Move> moves, out string reason)
    {
        reason = null;
        var state = LevelSolver.Start(cells, orders);
        var path = new List<LevelSolver.State>(moves.Count + 1) { state };
        for (int i = 0; i < moves.Count; i++)
        {
            var move = moves[i];
            int slots = state.Cells.Length * Width;
            if (move.From < 0 || move.To < 0 || move.From >= slots || move.To >= slots ||
                state.Cells[move.From / Width][move.From % Width] == LevelSolver.Empty ||
                state.Cells[move.To / Width][move.To % Width] != LevelSolver.Empty)
            {
                reason = $"Move {i + 1} is not legal.";
                return null;
            }
            state = LevelSolver.Apply(state, move, orders, -1);
            if (state.Overflow)
            {
                reason = $"Move {i + 1} overflows Storage.";
                return null;
            }
            path.Add(state);
        }
        return path;
    }

    /// <summary>
    /// Steps per Order along a reference path. The clearing moves of a path segment are an upper bound;
    /// the lower bound proves it optimal, otherwise the plan search runs until the minimum is pinned or
    /// the budget ends. With targets, the search stops as soon as the target window is proven; with
    /// <paramref name="stopAtFirstMiss"/>, Orders after the first one outside its window stay null.
    /// </summary>
    internal static StepRange[] MeasureOrders(List<LevelSolver.State> path, int[][] orders, IReadOnlyList<int> targets,
        int tolerance, int maxStates, int milliseconds, CancellationToken cancellation, bool stopAtFirstMiss = false)
    {
        var start = new int[orders.Length];
        var end = new int[orders.Length];
        for (int k = 0; k < orders.Length; k++) start[k] = end[k] = -1;
        start[0] = 0;
        for (int i = 1; i < path.Count; i++)
            for (int k = path[i - 1].Order; k < Math.Min(path[i].Order, orders.Length); k++)
            {
                end[k] = i;
                if (k + 1 < orders.Length) start[k + 1] = i;
            }

        var result = new StepRange[orders.Length];
        for (int k = 0; k < orders.Length; k++)
        {
            if (start[k] < 0 || end[k] < 0)
            {
                result[k] = new StepRange { Lower = int.MaxValue, Upper = int.MaxValue };
                continue;
            }
            var from = path[start[k]];
            if (from.Order > k) { result[k] = new StepRange(); continue; }
            int planned = ClearingAlongPath(path, start[k], end[k]);
            int lower = ClearingLowerBound(from.Cells, from.Demand);
            if (lower >= planned) { result[k] = new StepRange { Lower = planned, Upper = planned }; continue; }
            int enough = targets != null && k < targets.Count ? Math.Min(planned, targets[k] - tolerance) : planned;
            if (lower >= enough) { result[k] = new StepRange { Lower = lower, Upper = planned }; continue; }
            result[k] = MinimumClearingSteps(from, orders, planned, enough, maxStates, milliseconds, cancellation);
            if (stopAtFirstMiss && targets != null && !result[k].Within(targets[k], tolerance)) break;
        }
        return result;
    }

    // Clearing moves of path[from..to): replays the segment with product identities, finds the
    // products delivered to the Order (matches not sent to Storage), then counts the drags that take a
    // product off a Cell, or match in it, while a delivered product still lies deeper in that Cell.
    private static int ClearingAlongPath(List<LevelSolver.State> path, int from, int to)
    {
        var ids = new int[path[from].Cells.Length][];
        int nextId = 0;
        for (int c = 0; c < ids.Length; c++)
        {
            ids[c] = new int[path[from].Cells[c].Length];
            for (int i = 0; i < ids[c].Length; i++) ids[c][i] = path[from].Cells[c][i] == LevelSolver.Empty ? -1 : nextId++;
        }
        var delivered = new HashSet<int>();
        var covered = new List<(List<int> source, List<int> target)>(to - from);
        for (int i = from + 1; i <= to; i++)
        {
            LevelSolver.State before = path[i - 1], after = path[i];
            int source = after.Move.From / Width, target = after.Move.To / Width;
            bool matched = after.Matches > before.Matches;
            covered.Add((source != target ? Deeper(ids[source]) : null, matched ? Deeper(ids[target]) : null));
            int id = ids[source][after.Move.From % Width];
            ids[source][after.Move.From % Width] = -1;
            ids[target][after.Move.To % Width] = id;
            if (source != target) ids[source] = Promote(ids[source]);
            if (matched)
            {
                bool stored = Occupied(after.Storage) > Occupied(before.Storage);
                for (int lane = 0; lane < Width; lane++)
                {
                    if (!stored) delivered.Add(ids[target][lane]);
                    ids[target][lane] = -1;
                }
            }
            ids[target] = Promote(ids[target]);
        }
        int clearing = 0;
        foreach (var (source, target) in covered)
            if (Overlaps(source, delivered) || Overlaps(target, delivered)) clearing++;
        return clearing;
    }

    private static List<int> Deeper(int[] cell)
    {
        var deeper = new List<int>(cell.Length);
        for (int i = Width; i < cell.Length; i++) if (cell[i] >= 0) deeper.Add(cell[i]);
        return deeper;
    }

    // Same rule as LevelSolver.Promote: drop empty leading layers, keep the last one.
    private static int[] Promote(int[] cell)
    {
        int first = 0;
        while (first + Width < cell.Length && cell[first] < 0 && cell[first + 1] < 0 && cell[first + 2] < 0) first += Width;
        if (first == 0) return cell;
        var promoted = new int[cell.Length - first];
        Array.Copy(cell, first, promoted, 0, promoted.Length);
        return promoted;
    }

    private static int Occupied(string storage)
    {
        int count = 0;
        foreach (char value in storage) if (value != LevelSolver.Empty) count++;
        return count;
    }

    private static bool Overlaps(List<int> products, HashSet<int> delivered)
    {
        if (products == null) return false;
        foreach (int product in products) if (delivered.Contains(product)) return true;
        return false;
    }

    // ---------------------------------------------------------------- diagnostics

    internal static Diagnostics Diagnose(string[] cells, int[][] orders, IReadOnlyList<LevelSolver.Move> moves,
        LevelGenerationConfig config, float timerSeconds, IReadOnlyList<int> targets, int tolerance,
        int maxStates, int milliseconds, CancellationToken cancellation)
    {
        var report = new Diagnostics();
        var path = Walk(cells, orders, moves, out report.Reason);
        if (path == null) return report;
        var last = path[path.Count - 1];
        report.Solvable = last.Won;
        if (!report.Solvable) report.Reason = "The reference path does not clear the level.";
        report.Moves = moves.Count;
        report.Promotions = last.Promotions;
        report.PeakStorage = last.PeakStorage;
        report.StagingMoves = moves.Count - last.Matches;
        report.StorageSlack = GameManager.StorageCapacity - last.PeakStorage;

        var depthSum = new float[ItemTypeCatalog.Count];
        var depthCount = new int[ItemTypeCatalog.Count];
        int products = 0, front = 0;
        foreach (string cell in cells)
            for (int index = 0; index < cell.Length; index++)
            {
                int type = TypeAt(cell, index);
                if (type < 0) continue;
                products++;
                if (index < Width) front++;
                depthSum[type] += index / Width;
                depthCount[type]++;
            }
        report.FrontRatio = products > 0 ? (float)front / products : 0;
        report.MeanDepthByType = new float[depthSum.Length];
        for (int type = 0; type < depthSum.Length; type++)
        {
            report.MeanDepthByType[type] = depthCount[type] > 0 ? depthSum[type] / depthCount[type] : float.NaN;
            if (depthCount[type] > 0) report.ItemTypes++;
        }

        report.OrderFrontRatio = OrderFrontRatio(path, orders);
        long choices = 0;
        for (int i = 0; i + 1 < path.Count; i++)
            foreach (var _ in LevelSolver.LegalMoves(path[i], null)) choices++;
        report.MeanChoices = path.Count > 1 ? (float)choices / (path.Count - 1) : 0;
        if (config)
            report.Score = config.Score(report.Moves, report.StagingMoves, report.Promotions, report.PeakStorage, report.ItemTypes, timerSeconds);
        report.Orders = MeasureOrders(path, orders, targets, tolerance, maxStates, milliseconds, cancellation);
        return report;
    }

    // Share of the products an Order still needs that sit on an active layer when the Order starts.
    private static float OrderFrontRatio(List<LevelSolver.State> path, int[][] orders)
    {
        float sum = 0;
        int counted = 0, order = -1;
        foreach (var state in path)
        {
            if (state.Order == order || state.Demand.Length == 0) continue;
            order = state.Order;
            int needed = 0, front = 0;
            foreach (string cell in state.Cells)
                for (int index = 0; index < cell.Length; index++)
                {
                    int type = TypeAt(cell, index);
                    if (type < 0 || type >= state.Demand.Length || state.Demand[type] == 0) continue;
                    needed++;
                    if (index < Width) front++;
                }
            if (needed == 0) continue;
            sum += (float)front / needed;
            counted++;
        }
        return counted > 0 ? sum / counted : 0;
    }
}
