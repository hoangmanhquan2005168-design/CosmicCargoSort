using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;

[assembly: InternalsVisibleTo("Assembly-CSharp-Editor")]

internal static class LevelSolver
{
    internal enum Status { SOLVABLE, UNSOLVABLE, UNKNOWN }
    internal readonly struct Move
    {
        public readonly int From, To;
        public Move(int from, int to) { From = from; To = to; }
    }

    internal sealed class Result
    {
        public Status Outcome;
        public string Reason;
        public int States, Expanded, PeakStorage, Promotions, Matches, StagingMoves;
        public long ElapsedMilliseconds;
        public int OpeningChoices;
        public readonly List<Move> Moves = new List<Move>();
    }

    // Each Cell string contains triples in active-to-back order. Empty leading
    // triples are removed only after a committed mutation of that Cell.
    internal const char Empty = '-';
    internal sealed class State
    {
        public string[] Cells;
        public string Storage = new string(Empty, GameManager.StorageCapacity);
        public int Order;
        public int[] Demand;
        public int PeakStorage, Promotions, Matches;
        public int Parent, Steps, ProductsLeft;
        public Move Move;
        public bool Overflow;
        public bool Won => !Overflow && Demand.Length == 0 && Storage.All(x => x == Empty) && Cells.All(x => x.Length == 3 && x.All(c => c == Empty));

    }

    // A future static restriction can filter concrete lane addresses. The
    // default game has no restrictions beyond ownership and active depth.
    internal static Result Search(LevelAudit audit, int maxStates, int milliseconds, Func<Move, bool> allowsMove = null)
    {
        if (audit.Errors.Count != 0)
            return new Result { Outcome = Status.UNKNOWN, Reason = "Correct structural errors before search." };
        if (maxStates < 1 || milliseconds < 1)
            return Limited(0, "Search budget must be positive.");
        if (audit.Items > 300 || audit.Cells.Count > 64 || audit.MaximumDepth > 30)
            return Limited(0, "Outside the bounded tool envelope of 300 products, 64 cells and 30 layers.");

        return Search(Initial(audit), audit.Orders, maxStates, milliseconds, allowsMove, CancellationToken.None);
    }

    internal static Result SearchRemaining(string[] cells, string storage, int[][] orders,
        int maxStates, int milliseconds, CancellationToken cancellation)
    {
        if (cells.Length > 64 || cells.Any(cell => cell.Length > 90) ||
            storage.Length < GameManager.StorageCapacity || storage.Length > GameManager.StorageCapacity + 1 ||
            orders.Length == 0 || maxStates < 1 || milliseconds < 1)
            return Limited(0, "Outside the bounded runtime search envelope.");
        int products = cells.Sum(cell => cell.Count(product => product != Empty));
        if (products > 300) return Limited(0, "Outside the bounded runtime search envelope.");
        var first = new State
        {
            Cells = cells, Storage = storage, Demand = orders[0], ProductsLeft = products,
            PeakStorage = storage.Count(product => product != Empty), Parent = -1
        };
        return Search(first, orders, maxStates, milliseconds, null, cancellation);
    }

    private static Result Search(State first, int[][] orders, int maxStates, int milliseconds,
        Func<Move, bool> allowsMove, CancellationToken cancellation)
    {
        var watch = Stopwatch.StartNew();
        var nodes = new List<State> { first };
        var cache = new Dictionary<string, string>(512);
        var seen = new HashSet<string> { Key(first, cache, allowsMove == null) };
        var frontier = new SortedDictionary<int, Queue<int>>();
        Enqueue(frontier, first, 0);
        int expanded = 0;
        int openingChoices = LegalMoves(first, allowsMove).Count();
        Result Finish(Result result)
        {
            result.States = nodes.Count;
            result.Expanded = expanded;
            result.ElapsedMilliseconds = watch.ElapsedMilliseconds;
            result.OpeningChoices = openingChoices;
            return result;
        }

        while (frontier.Count > 0)
        {
            cancellation.ThrowIfCancellationRequested();
            if (watch.ElapsedMilliseconds >= milliseconds)
                return Finish(Limited(nodes.Count, "Time budget exhausted."));
            var firstBucket = frontier.First();
            int parent = firstBucket.Value.Dequeue();
            if (firstBucket.Value.Count == 0) frontier.Remove(firstBucket.Key);
            expanded++;
            foreach (var move in LegalMoves(nodes[parent], allowsMove))
            {
                if (watch.ElapsedMilliseconds >= milliseconds)
                    return Finish(Limited(nodes.Count, "Time budget exhausted."));
                var next = Apply(nodes[parent], move, orders, parent);
                if (next.Overflow) continue;
                if (next.Won) return Finish(Trace(next, nodes));
                if (!seen.Add(Key(next, cache, allowsMove == null))) continue;
                if (nodes.Count >= maxStates)
                    return Finish(Limited(nodes.Count, "State budget exhausted."));
                Enqueue(frontier, next, nodes.Count);
                nodes.Add(next);
            }
        }
        return Finish(new Result { Outcome = Status.UNSOLVABLE, Reason = "All reachable logical states exhausted." });
    }

    private static State Initial(LevelAudit audit) => Start(audit.Cells.Select(c => Encode(c.data)).ToArray(), audit.Orders);

    internal static State Start(string[] cells, int[][] orders) => new State
    {
        Cells = cells,
        Demand = (int[])orders[0].Clone(),
        ProductsLeft = cells.Sum(cell => cell.Count(product => product != Empty)),
        Parent = -1
    };

    internal static IEnumerable<Move> LegalMoves(State state, Func<Move, bool> allowsMove)
    {
        int slots = state.Cells.Length * 3;
        for (int from = 0; from < slots; from++)
        {
            if (state.Cells[from / 3][from % 3] == Empty) continue;
            for (int to = 0; to < slots; to++)
            {
                if (state.Cells[to / 3][to % 3] != Empty) continue;
                var move = new Move(from, to);
                if (allowsMove == null || allowsMove(move)) yield return move;
            }
        }
    }

    private static void Enqueue(SortedDictionary<int, Queue<int>> frontier, State state, int index)
    {
        // Prioritize progress and ready pairs. This affects visit order only.
        int pairs = 0;
        foreach (var cell in state.Cells)
        {
            int count = (cell[0] != Empty && cell[0] == cell[1] ? 1 : 0) +
                        (cell[0] != Empty && cell[0] == cell[2] ? 1 : 0) +
                        (cell[1] != Empty && cell[1] == cell[2] ? 1 : 0);
            pairs += count == 1 ? 1 : 0;
        }
        int priority = state.Steps + state.ProductsLeft * 6 - pairs * 2 + state.Storage.Count(c => c != Empty);
        if (!frontier.TryGetValue(priority, out var bucket))
        {
            bucket = new Queue<int>();
            frontier.Add(priority, bucket);
        }
        bucket.Enqueue(index);
    }

    internal static string Key(State state, Dictionary<string, string> cache, bool useSymmetry)
    {
        // Only the base rules use lane/cell symmetry. Preserve concrete addresses
        // in each state so witnesses can still be replayed in the authored layout.
        var cells = state.Cells;
        if (useSymmetry)
        {
            cells = new string[state.Cells.Length];
            for (int i = 0; i < cells.Length; i++)
            {
                string cell = state.Cells[i];
                if (!cache.TryGetValue(cell, out var encoded))
                {
                    encoded = CanonicalCell(cell);
                    if (cache.Count < 8192) cache.Add(cell, encoded);
                }
                cells[i] = encoded;
            }
            Array.Sort(cells, StringComparer.Ordinal);
        }
        return string.Join("/", cells) + "|" + state.Storage + "|" + state.Order + ":" + string.Join(",", state.Demand);
    }

    internal sealed class Snapshot
    {
        public string[] Cells;
        public string Storage;
        public int Order;
        public int[] Demand;
        public int Matches, Promotions;
        public bool Won, Overflow;
        public Move[] Legal;
    }

    internal static IEnumerable<Snapshot> Replay(LevelAudit audit, IEnumerable<Move> moves, Func<Move, bool> allowsMove = null)
    {
        var state = Initial(audit);
        Snapshot Capture() => new Snapshot
        {
            Cells = state.Cells, Storage = state.Storage, Order = state.Order, Demand = state.Demand,
            Matches = state.Matches, Promotions = state.Promotions, Won = state.Won,
            Overflow = state.Overflow, Legal = state.Won || state.Overflow ? Array.Empty<Move>() : LegalMoves(state, allowsMove).ToArray()
        };
        yield return Capture();
        foreach (var move in moves)
        {
            if (state.Won || state.Overflow || !LegalMoves(state, allowsMove).Any(m => m.From == move.From && m.To == move.To))
                throw new ArgumentException("Witness contains an illegal move.");
            state = Apply(state, move, audit.Orders, -1);
            yield return Capture();
        }
    }

    internal static string Describe(LevelAudit audit, Move move)
    {
        string Address(int slot)
        {
            var cell = audit.Cells[slot / 3];
            return $"R{cell.row+1}C{cell.column+1}.{new[] {"L","M","R"}[slot % 3]}";
        }
        return Address(move.From) + " -> " + Address(move.To);
    }

    internal static string Encode(CellData cell)
    {
        int depth = Math.Max(1, Enumerable.Range(0, 3).Max(lane => cell.GetStack(lane).Count));
        var values = new char[depth * 3];
        for (int layer = 0; layer < depth; layer++)
            for (int lane = 0; lane < 3; lane++)
            {
                var stack = cell.GetStack(lane);
                int index = stack.Count - 1 - layer;
                values[layer * 3 + lane] = index < 0 ? Empty : ItemTypeCatalog.Encode(stack.items[index]);
            }
        return new string(values);
    }

    private static string CanonicalCell(string layers)
    {
        var lanes = new string[3];
        for (int lane = 0; lane < 3; lane++)
        {
            var values = new char[layers.Length / 3];
            for (int depth = 0; depth < values.Length; depth++)
                values[depth] = layers[depth * 3 + lane];
            lanes[lane] = new string(values);
        }
        Array.Sort(lanes, StringComparer.Ordinal);
        return string.Join(",", lanes);
    }

    internal static string LayoutSignature(string[] cells) =>
        string.Join("/", cells.Select(CanonicalCell).OrderBy(cell => cell, StringComparer.Ordinal));

    internal static State Apply(State state, Move move, int[][] orders, int parent)
    {
        var cells = (string[])state.Cells.Clone();
        int source = move.From / 3, target = move.To / 3;
        char cargo = cells[source][move.From % 3];
        cells[source] = Set(cells[source], move.From % 3, Empty);
        cells[target] = Set(cells[target], move.To % 3, cargo);
        var next = new State
        {
            Cells = cells, Storage = state.Storage, Order = state.Order, Demand = state.Demand,
            Parent = parent, Move = move, PeakStorage = state.PeakStorage,
            Promotions = state.Promotions, Matches = state.Matches,
            Steps = state.Steps + 1, ProductsLeft = state.ProductsLeft
        };
        if (source != target) Promote(next, source);
        // Runtime matches only the destination after an actual drop. A newly
        // exposed triple does not resolve until a later legal matching drop.
        if (CargoRules.FormsMatch(ItemTypeCatalog.Decode(cells[target][0]), ItemTypeCatalog.Decode(cells[target][1]), ItemTypeCatalog.Decode(cells[target][2])))
        {
            cells[target] = "---" + cells[target].Substring(3);
            next.Matches++;
            next.ProductsLeft -= 3;
            next.Overflow = !Route(next, cargo, orders);
        }
        Promote(next, target);
        return next;
    }

    private static bool Route(State next, char cargo, int[][] orders)
    {
        int type = ItemTypeCatalog.Decode(cargo);
        var demand = (int[])next.Demand.Clone();
        bool required = demand.Length > 0 && demand[type] > 0;
        int vacantSlot = required ? -1 : next.Storage.IndexOf(Empty);
        var destination = CargoRules.CompletionDestination(required, vacantSlot);
        if (destination == CargoDestination.Overflow) return false;
        if (destination == CargoDestination.Order) demand[type]--;
        else
        {
            next.Storage = Set(next.Storage, vacantSlot, cargo);
            next.PeakStorage = Math.Max(next.PeakStorage, next.Storage.Count(x => x != Empty));
        }
        while (demand.Length > 0 && demand.All(q => q == 0))
        {
            next.Order++;
            demand = next.Order == orders.Length ? Array.Empty<int>() : (int[])orders[next.Order].Clone();
            if (demand.Length == 0) break;
            for (int slot = 0; slot < next.Storage.Length; slot++)
            {
                char stored = next.Storage[slot];
                int storedType = ItemTypeCatalog.Decode(stored);
                if (stored == Empty || storedType < 0 || storedType >= demand.Length || demand[storedType] == 0) continue;
                demand[storedType]--;
                next.Storage = Set(next.Storage, slot, Empty);
            }
        }
        next.Demand = demand;
        return true;
    }

    private static void Promote(State state, int cell)
    {
        string layers = state.Cells[cell];
        int first = 0;
        while (first + 3 < layers.Length && layers[first] == Empty &&
               layers[first+1] == Empty && layers[first+2] == Empty)
            first += 3;
        if (first == 0) return;
        state.Cells[cell] = layers.Substring(first);
        state.Promotions++;
    }

    private static string Set(string source, int index, char value)
    {
        var chars = source.ToCharArray();
        chars[index] = value;
        return new string(chars);
    }

    private static Result Limited(int states, string reason) =>
        new Result { Outcome = Status.UNKNOWN, Reason = reason, States = states };

    private static Result Trace(State end, List<State> nodes)
    {
        var result = new Result
        {
            Outcome = Status.SOLVABLE, Reason = "Reproducible logical solution, without Timer.",
            States = nodes.Count, PeakStorage = end.PeakStorage, Promotions = end.Promotions,
            Matches = end.Matches
        };
        for (var state = end; state.Parent >= 0; state = nodes[state.Parent])
            result.Moves.Add(state.Move);
        result.Moves.Reverse();
        result.StagingMoves = result.Moves.Count - result.Matches;
        return result;
    }
}
