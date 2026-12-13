using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

/// <summary>
/// Guided playouts that look at many lines side by side. Each run plays move by move and keeps only the most
/// promising positions: few moves left, little in Storage, the current Order's items in reach. Runs widen and
/// vary with their number, so an easy shelf is won at once and a hard one gets a deeper look. Positions are
/// packed into a few integers and every buffer is reused, so a run leaves nothing for the garbage collector.
/// A won line is only a proposal: <see cref="LevelProver"/> replays it under the game's rules.
/// </summary>
internal sealed class LevelBeam
{
    private const int Lanes = ShelfLimits.LanesPerCell;
    // Positions kept per move in the first runs; later runs repeat the last two with other weights.
    private static readonly int[] Widths = { 6, 24, 96, 384, 1536 };
    private const int RepeatedWidths = 2, SpareMoves = 8, CheckEvery = 256;
    // What a position costs, in moves.
    private const float StoredCost = 0.3f, CrowdedCost = 1f, Decay = 0.75f, HiddenCost = 3f, FreeSlotGain = 0.25f, EmptyCellGain = 0.5f, Noise = 1f, Variation = 0.8f;
    private const float MoveSlack = 1.6f;
    private const int UsefulFreeSlots = 9, UsefulEmptyCells = 2, RoomyStorage = 3;
    private const int RunSeedStride = 7919, ItemBits = 8;
    private const uint ItemMask = 255, FrontMask = 0xFFFFFF;

    private struct Candidate { public int Parent; public short From, To; }

    private readonly int cellCount, typeCount, capacity;
    // Per Cell and layer (front first): the three items as type numbers from 1, 0 for empty, with the layer on top.
    private readonly uint[][] layers;
    private readonly int[] typeOf, total;
    private readonly int[][] demand;
    public readonly int Items;

    private uint[] shelf, nextShelf;
    private byte[] matches, nextMatches;
    private float[] scores = new float[1024];
    private Candidate[] candidates = new Candidate[1024];
    // Every kept position of the run, to read the line back.
    private int[] parents = new int[1024];
    private short[] froms = new short[1024], tos = new short[1024];
    private readonly HashSet<ulong> seen = new HashSet<ulong>();
    private readonly uint[] trial;
    private readonly byte[] trialMatches;
    // Counts of the position being played from: see Measure.
    private readonly int[] pairs, singles, front, left, leftAfter, spare, shown;
    // The types each Order asks for.
    private readonly int[][] wanted;
    private int freeSlots, emptyCells;
    private readonly ulong[] matchKeys;

    private List<LevelSolver.Move> best = new List<LevelSolver.Move>();
    private int bestOrder = -1, bestMatches = -1;

    /// <summary>Positions looked at so far, over all runs.</summary>
    public long Positions { get; private set; }

    /// <summary>The attempt that finished the most Orders, then made the most matches.</summary>
    public List<LevelSolver.Move> Best() => best;

    public LevelBeam(string[] cells, int[][] orders, int storageCapacity)
    {
        cellCount = cells.Length;
        capacity = storageCapacity;
        var numbers = new int[ItemTypeCatalog.Count];
        var types = new List<int>();
        layers = new uint[cellCount][];
        for (int c = 0; c < cellCount; c++)
        {
            var packed = new List<uint>();
            for (int i = 0; i < cells[c].Length; i += Lanes)
            {
                uint layer = 0;
                for (int lane = 0; lane < Lanes; lane++)
                {
                    int type = ItemTypeCatalog.Decode(cells[c][i + lane]);
                    if (type < 0) continue;
                    if (numbers[type] == 0) { types.Add(type); numbers[type] = types.Count; }
                    layer |= (uint)numbers[type] << (lane * ItemBits);
                    Items++;
                }
                // An empty layer behind others opens straight onto the next one.
                if (layer != 0 || i == 0) packed.Add(layer);
            }
            layers[c] = packed.ToArray();
            for (int l = 0; l < layers[c].Length; l++) layers[c][l] |= (uint)l << (Lanes * ItemBits);
        }
        typeCount = types.Count;
        typeOf = types.ToArray();
        var numbered = new int[typeCount];
        for (int t = 0; t < typeCount; t++) numbered[t] = t;
        total = new int[typeCount];
        demand = new int[orders.Length][];
        wanted = new int[orders.Length][];
        for (int k = 0; k < orders.Length; k++)
        {
            demand[k] = new int[typeCount];
            for (int t = 0; t < typeCount; t++) total[t] += demand[k][t] = orders[k][typeOf[t]];
            wanted[k] = Array.FindAll(numbered, t => demand[k][t] > 0);
        }
        trial = new uint[cellCount];
        trialMatches = new byte[typeCount];
        pairs = new int[typeCount + 1];
        singles = new int[typeCount + 1];
        front = new int[typeCount + 1];
        left = new int[typeCount];
        leftAfter = new int[typeCount];
        spare = new int[typeCount];
        shown = new int[typeCount];
        matchKeys = new ulong[typeCount];
        for (int t = 0; t < typeCount; t++) matchKeys[t] = Mix((ulong)(t + 1) << 40);
    }

    /// <summary>One run; the winning moves, or null when it ran dry, out of time or past the move limit.</summary>
    public List<LevelSolver.Move> Run(int run, int seed, Stopwatch watch, long limitMilliseconds, CancellationToken token)
    {
        int width = Widths[run < Widths.Length ? run : Widths.Length - RepeatedWidths + (run - Widths.Length) % RepeatedWidths];
        var random = new Random(seed + run * RunSeedStride);
        // The first pass uses the plain weights; repeats lean a little differently each time.
        float Vary(float weight) => run < Widths.Length ? weight : weight * (1 + Variation * ((float)random.NextDouble() - 0.5f) * 2);
        float stored = Vary(StoredCost), crowded = Vary(CrowdedCost), hidden = Vary(HiddenCost), free = Vary(FreeSlotGain), empty = Vary(EmptyCellGain);

        Reserve(width);
        seen.Clear();
        for (int c = 0; c < cellCount; c++) shelf[c] = layers[c][0];
        Array.Clear(matches, 0, typeCount);
        Array.Copy(shelf, trial, cellCount);
        Array.Clear(trialMatches, 0, typeCount);
        seen.Add(Key(trial, trialMatches));
        int count = 1, kept = 0, previous = -1, checks = 0;
        Measure(0);
        // A line much longer than the fewest possible moves is wandering.
        int limit = (int)(MovesLeft(-1) * MoveSlack) + SpareMoves;
        for (int move = 0; move < limit; move++)
        {
            int found = 0;
            for (int node = 0; node < count; node++)
            {
                if (++checks % CheckEvery == 0 || node == 0)
                {
                    token.ThrowIfCancellationRequested();
                    if (watch.ElapsedMilliseconds >= limitMilliseconds) return null;
                }
                int at = node * cellCount, parent = previous < 0 ? -1 : previous + node;
                Buffer.BlockCopy(matches, node * typeCount, trialMatches, 0, typeCount);
                int nodeStored = Stored(trialMatches, left, out int nodeOrder);
                Measure(at);
                for (int from = 0; from < cellCount; from++)
                    for (int lane = 0; lane < Lanes; lane++)
                    {
                        uint item = shelf[at + from] >> (lane * ItemBits) & ItemMask;
                        if (item == 0 || Repeated(shelf[at + from], lane, item)) continue;
                        bool triedEmpty = false;
                        for (int to = 0; to < cellCount; to++)
                        {
                            uint target = shelf[at + to];
                            int slot = FreeLane(target);
                            // Moving inside a Cell changes nothing, and all empty Cells are alike.
                            if (to == from || slot < 0) continue;
                            if ((target & FrontMask) == 0) { if (triedEmpty) continue; triedEmpty = true; }
                            Buffer.BlockCopy(shelf, at * sizeof(uint), trial, 0, cellCount * sizeof(uint));
                            Positions++;
                            bool match = Play(trial, trialMatches, from, lane, to, slot);
                            int inStorage = nodeStored, order = nodeOrder;
                            var delivered = left;
                            if (match)
                            {
                                delivered = leftAfter;
                                inStorage = Stored(trialMatches, leftAfter, out order);
                                trialMatches[item - 1]--;
                                if (inStorage > capacity) continue;
                            }
                            ulong key = Key(trial, trialMatches) + (match ? matchKeys[item - 1] : 0);
                            if (!seen.Add(key)) continue;
                            // Only the two touched Cells differ from the position played from.
                            Count(shelf[at + from], trial[from], -1);
                            Count(shelf[at + to], trial[to], -1);
                            int remaining = MovesLeft(match ? (int)item - 1 : -1);
                            float outlook = Outlook(order, delivered, stored, hidden);
                            float room = free * Math.Min(freeSlots, UsefulFreeSlots) + empty * Math.Min(emptyCells, UsefulEmptyCells);
                            Count(shelf[at + from], trial[from], 1);
                            Count(shelf[at + to], trial[to], 1);
                            if (move + 1 + remaining > limit) continue;
                            if (found == scores.Length) { Array.Resize(ref scores, found * 2); Array.Resize(ref candidates, found * 2); }
                            candidates[found] = new Candidate { Parent = parent, From = (short)(from * Lanes + lane), To = (short)(to * Lanes + slot) };
                            if (remaining == 0) return Line(parent, candidates[found]);
                            scores[found++] = remaining + outlook + crowded * Math.Max(0, inStorage - RoomyStorage) - room + Noise * (float)random.NextDouble();
                        }
                    }
            }
            if (found == 0) return null;
            Array.Sort(scores, candidates, 0, found);
            int keep = Math.Min(found, width);
            if (kept + keep > parents.Length)
            {
                int size = Math.Max(parents.Length * 2, kept + keep);
                Array.Resize(ref parents, size);
                Array.Resize(ref froms, size);
                Array.Resize(ref tos, size);
            }
            for (int i = 0; i < keep; i++)
            {
                var candidate = candidates[i];
                int node = candidate.Parent < 0 ? 0 : candidate.Parent - previous;
                Buffer.BlockCopy(shelf, node * cellCount * sizeof(uint), trial, 0, cellCount * sizeof(uint));
                Buffer.BlockCopy(matches, node * typeCount, trialMatches, 0, typeCount);
                Play(trial, trialMatches, candidate.From / Lanes, candidate.From % Lanes, candidate.To / Lanes, candidate.To % Lanes);
                Buffer.BlockCopy(trial, 0, nextShelf, i * cellCount * sizeof(uint), cellCount * sizeof(uint));
                Buffer.BlockCopy(trialMatches, 0, nextMatches, i * typeCount, typeCount);
                (parents[kept + i], froms[kept + i], tos[kept + i]) = (candidate.Parent, candidate.From, candidate.To);
                Remember(candidate);
            }
            (shelf, nextShelf) = (nextShelf, shelf);
            (matches, nextMatches) = (nextMatches, matches);
            previous = kept;
            kept += keep;
            count = keep;
        }
        return null;
    }

    private void Reserve(int width)
    {
        if (shelf != null && shelf.Length >= width * cellCount) return;
        shelf = new uint[width * cellCount];
        nextShelf = new uint[width * cellCount];
        matches = new byte[width * typeCount];
        nextMatches = new byte[width * typeCount];
    }

    // ---------------------------------------------------------------- rules on packed positions

    private static bool Repeated(uint cell, int lane, uint item)
    {
        for (int other = 0; other < lane; other++) if ((cell >> (other * ItemBits) & ItemMask) == item) return true;
        return false;
    }

    private static int FreeLane(uint cell)
    {
        for (int lane = 0; lane < Lanes; lane++) if ((cell >> (lane * ItemBits) & ItemMask) == 0) return lane;
        return -1;
    }

    // Same outcome as LevelSolver.Apply: drop, clear three of a kind at the target, open emptied layers.
    // True when the drop made a match.
    private bool Play(uint[] cells, byte[] made, int from, int lane, int to, int slot)
    {
        uint item = cells[from] >> (lane * ItemBits) & ItemMask;
        cells[from] = Open(from, cells[from] & ~(ItemMask << (lane * ItemBits)));
        uint target = cells[to] | item << (slot * ItemBits);
        bool match = (target & FrontMask) == item * 0x010101u;
        if (match) { made[item - 1]++; target &= ~FrontMask; }
        cells[to] = match ? Open(to, target) : target;
        return match;
    }

    private uint Open(int cell, uint value)
    {
        int layer = (int)(value >> (Lanes * ItemBits)) + 1;
        return (value & FrontMask) == 0 && layer < layers[cell].Length ? layers[cell][layer] : value;
    }

    // Matches waiting in Storage. It depends only on how many matches each type has: the current Order takes
    // what it needs first, and a finished Order hands over to the next, which empties Storage the same way.
    // `rest` keeps the matches not used up by finished Orders.
    private int Stored(byte[] made, int[] rest, out int order)
    {
        for (int t = 0; t < typeCount; t++) rest[t] = made[t];
        for (order = 0; order < demand.Length; order++)
        {
            bool full = true;
            int waiting = 0;
            for (int t = 0; t < typeCount; t++)
            {
                full &= rest[t] >= demand[order][t];
                waiting += Math.Max(0, rest[t] - demand[order][t]);
            }
            if (!full) return waiting;
            for (int t = 0; t < typeCount; t++) rest[t] -= demand[order][t];
        }
        return 0;
    }

    // ---------------------------------------------------------------- judging a position

    // Counts over the whole position at `at`: layers holding two of a type or one, front items, free slots.
    private void Measure(int at)
    {
        Array.Clear(pairs, 0, pairs.Length);
        Array.Clear(singles, 0, singles.Length);
        Array.Clear(front, 0, front.Length);
        freeSlots = emptyCells = 0;
        for (int c = 0; c < cellCount; c++)
        {
            uint cell = shelf[at + c];
            Group(cell, 1);
            Front(cell, 1);
            for (int layer = (int)(cell >> (Lanes * ItemBits)) + 1; layer < layers[c].Length; layer++) Group(layers[c][layer], 1);
        }
    }

    // Moves the counts from a Cell's old front layer to its new one (sign -1), or back (1).
    private void Count(uint old, uint now, int sign)
    {
        Group(old, sign);
        // A layer that just opened was already counted behind the front.
        if (old >> (Lanes * ItemBits) == now >> (Lanes * ItemBits)) Group(now, -sign);
        Front(old, sign);
        Front(now, -sign);
    }

    private void Group(uint cell, int sign)
    {
        uint a = cell & ItemMask, b = cell >> ItemBits & ItemMask, c = cell >> (2 * ItemBits) & ItemMask;
        if (a != 0 && (a == b || a == c)) { pairs[a] += sign; if (a != b) singles[b] += sign; else if (a != c) singles[c] += sign; }
        else if (b != 0 && b == c) { pairs[b] += sign; singles[a] += sign; }
        else { singles[a] += sign; singles[b] += sign; singles[c] += sign; }
    }

    private void Front(uint cell, int sign)
    {
        uint a = cell & ItemMask, b = cell >> ItemBits & ItemMask, c = cell >> (2 * ItemBits) & ItemMask;
        front[a] += sign;
        front[b] += sign;
        front[c] += sign;
        freeSlots += sign * ((a == 0 ? 1 : 0) + (b == 0 ? 1 : 0) + (c == 0 ? 1 : 0));
        if ((cell & FrontMask) == 0) emptyCells += sign;
    }

    // Fewest moves that could still win: every item moves once, but two of a match may already lie together.
    // `justMatched` is the type of a match not yet in trialMatches, or -1.
    private int MovesLeft(int justMatched)
    {
        int moves = 0;
        for (int t = 0; t < typeCount; t++)
        {
            int open = total[t] - trialMatches[t] - (t == justMatched ? 1 : 0), two = Math.Min(open, pairs[t + 1]);
            moves += Lanes * open - 2 * two - Math.Min(open - two, singles[t + 1]);
        }
        return moves;
    }

    // What the coming Orders still ask for: a match waiting in Storage costs more the later its Order comes,
    // and an item behind others costs more the sooner its Order comes.
    private float Outlook(int order, int[] delivered, float stored, float hidden)
    {
        Array.Copy(delivered, spare, typeCount);
        Array.Copy(front, 1, shown, 0, typeCount);
        float cost = 0, weight = hidden;
        for (int k = order; k < demand.Length; k++, weight *= Decay)
            foreach (int t in wanted[k])
            {
                int ready = Math.Min(spare[t], demand[k][t]), missing = Lanes * (demand[k][t] - ready), visible = Math.Min(shown[t], missing);
                spare[t] -= ready;
                shown[t] -= visible;
                cost += stored * ready * (k - order) + weight * (missing - visible);
            }
        return cost;
    }

    // ---------------------------------------------------------------- keys and lines

    private static ulong Mix(ulong value)
    {
        value ^= value >> 30;
        value *= 0xBF58476D1CE4E5B9UL;
        value ^= value >> 27;
        value *= 0x94D049BB133111EBUL;
        return value ^ value >> 31;
    }

    // Lane order inside a front layer does not matter, nor which Cell a layer sits in once nothing lies behind it.
    private ulong Key(uint[] cells, byte[] made)
    {
        ulong key = 0;
        for (int c = 0; c < cellCount; c++)
        {
            uint cell = cells[c], a = cell & ItemMask, b = cell >> ItemBits & ItemMask, d = cell >> (2 * ItemBits) & ItemMask;
            uint low = Math.Min(a, Math.Min(b, d)), high = Math.Max(a, Math.Max(b, d)), middle = a + b + d - low - high;
            uint layer = cell >> (Lanes * ItemBits);
            ulong place = layer + 1 >= layers[c].Length ? 0UL : (ulong)(c * 256 + layer + 1);
            key += Mix((place << 24 | low | middle << ItemBits | high << (2 * ItemBits)) + 0x9E3779B97F4A7C15UL);
        }
        for (int t = 0; t < typeCount; t++) key += matchKeys[t] * made[t];
        return key;
    }

    private List<LevelSolver.Move> Line(int parent, Candidate last)
    {
        var moves = new List<LevelSolver.Move> { new LevelSolver.Move(last.From, last.To) };
        for (int node = parent; node >= 0; node = parents[node]) moves.Add(new LevelSolver.Move(froms[node], tos[node]));
        moves.Reverse();
        return moves;
    }

    private void Remember(Candidate candidate)
    {
        int made = 0;
        for (int t = 0; t < typeCount; t++) made += trialMatches[t];
        if (made <= bestMatches && bestOrder >= demand.Length) return;
        Stored(trialMatches, leftAfter, out int order);
        if (order < bestOrder || order == bestOrder && made <= bestMatches) return;
        (bestOrder, bestMatches) = (order, made);
        best = Line(candidate.Parent, candidate);
    }
}
