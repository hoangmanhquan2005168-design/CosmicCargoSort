using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

/// <summary>
/// Helps a generated shelf that could not be proven: it looks at the Order the best attempt got stuck on and
/// brings one of its items forward, trading places with an item that is needed later, then proves again. When
/// hiding forbids that, it makes the items easier to dig out where they are. Two items swap places each time,
/// so the item counts, every Lane's size and the empty Lanes stay as generated. Works on
/// the solver's Cell strings (front layer first), away from the level asset.
/// </summary>
internal static class LevelShelfRepair
{
    private const int Width = ShelfLimits.LanesPerCell;
    // Playout time of the first proof and of each one after a swap. A shelf that became easy is won quickly.
    internal const int ProofMilliseconds = 1500, RetryMilliseconds = 1000;
    internal const int Swaps = 12;

    internal sealed class Outcome
    {
        public string[] Cells;
        public LevelProver.Report Report;
        public int Swaps;
        public bool Proven => Report.Verdict == LevelProver.Verdict.Proven;
    }

    /// <summary>
    /// Proves <paramref name="cells"/>, swapping items while that fails, at most <paramref name="swaps"/> times.
    /// Types in <paramref name="hidden"/> are never brought onto a front layer.
    /// </summary>
    internal static Outcome Prove(string[] cells, int[][] orders, HashSet<int> hidden, int swaps, int milliseconds, int seed, CancellationToken token)
    {
        var watch = Stopwatch.StartNew();
        var random = new Random(seed);
        var outcome = new Outcome { Cells = (string[])cells.Clone() };
        while (true)
        {
            int budget = Math.Min(outcome.Swaps == 0 ? ProofMilliseconds : RetryMilliseconds, milliseconds - (int)watch.ElapsedMilliseconds);
            if (budget < 1 && outcome.Report != null) return outcome;
            outcome.Report = LevelProver.Prove(outcome.Cells, orders, new LevelProver.Settings { Milliseconds = Math.Max(1, budget), Seed = seed + outcome.Swaps, UseSolver = false }, token);
            if (outcome.Proven || outcome.Swaps >= swaps || !Help(outcome.Cells, orders, Math.Max(0, outcome.Report.Order), hidden, random)) return outcome;
            outcome.Swaps++;
        }
    }

    /// <summary>One swap that helps Order <paramref name="stuck"/>; false when none does.</summary>
    internal static bool Help(string[] cells, int[][] orders, int stuck, HashSet<int> hidden, Random random)
    {
        if (stuck >= orders.Length) return false;
        // The first Order that asks for each type.
        var firstNeed = new int[ItemTypeCatalog.Count];
        for (int type = 0; type < firstNeed.Length; type++)
        {
            firstNeed[type] = orders.Length;
            for (int k = orders.Length - 1; k >= 0; k--) if (orders[k][type] > 0) firstNeed[type] = k;
        }
        if (BringForward(cells, orders, stuck, firstNeed, hidden, random)) return true;
        return random.Next(2) == 0
            ? Gather(cells, orders, stuck, random) || Uncover(cells, orders, stuck, firstNeed, random)
            : Uncover(cells, orders, stuck, firstNeed, random) || Gather(cells, orders, stuck, random);
    }

    private static bool BringForward(string[] cells, int[][] orders, int stuck, int[] firstNeed, HashSet<int> hidden, Random random)
    {
        // The stuck Order's deepest items first; ties in random order.
        var deep = new List<(int cell, int index)>();
        for (int c = 0; c < cells.Length; c++)
            for (int i = Width; i < cells[c].Length; i++)
            {
                int type = ItemTypeCatalog.Decode(cells[c][i]);
                if (type >= 0 && orders[stuck][type] > 0) deep.Add((c, i));
            }
        LevelShelfFiller.Shuffle(deep, random);
        deep.Sort((a, b) => (b.index / Width).CompareTo(a.index / Width));
        foreach (var (cell, index) in deep)
        {
            int type = ItemTypeCatalog.Decode(cells[cell][index]);
            var partners = new List<(int cell, int index, int need)>();
            for (int c = 0; c < cells.Length; c++)
                for (int i = hidden.Contains(type) ? Width : 0; i < index / Width * Width && i < cells[c].Length; i++)
                {
                    int other = ItemTypeCatalog.Decode(cells[c][i]);
                    if (other >= 0 && firstNeed[other] > stuck) partners.Add((c, i, firstNeed[other]));
                }
            // The item needed last makes way first.
            LevelShelfFiller.Shuffle(partners, random);
            partners.Sort((a, b) => b.need.CompareTo(a.need));
            foreach (var partner in partners) if (TrySwap(cells, (cell, index), (partner.cell, partner.index))) return true;
        }
        return false;
    }

    // An item lying on one the stuck Order needs trades places, within its layer, with one needed sooner: that
    // one is matched earlier and gets out of the way.
    private static bool Uncover(string[] cells, int[][] orders, int stuck, int[] firstNeed, Random random)
    {
        var swaps = new List<((int cell, int index) a, (int cell, int index) b, int gain)>();
        for (int c = 0; c < cells.Length; c++)
        {
            int deepest = DeepestNeeded(cells[c], orders[stuck]);
            for (int i = 0; i < deepest; i++)
            {
                int above = ItemTypeCatalog.Decode(cells[c][i]);
                if (above < 0 || firstNeed[above] <= stuck) continue;
                for (int other = 0; other < cells.Length; other++)
                {
                    if (DeepestNeeded(cells[other], orders[stuck]) > 0) continue;
                    for (int j = i / Width * Width; j < i / Width * Width + Width && j < cells[other].Length; j++)
                    {
                        int sooner = ItemTypeCatalog.Decode(cells[other][j]);
                        if (sooner >= 0 && firstNeed[sooner] < firstNeed[above]) swaps.Add(((c, i), (other, j), firstNeed[above] - firstNeed[sooner]));
                    }
                }
            }
        }
        return TryBest(cells, swaps, random);
    }

    // A hidden item the stuck Order needs moves, within its layer, into a Cell that hides another one: fewer
    // Cells have to be opened.
    private static bool Gather(string[] cells, int[][] orders, int stuck, Random random)
    {
        var count = new int[cells.Length];
        for (int c = 0; c < cells.Length; c++)
            for (int i = Width; i < cells[c].Length; i++) if (Needed(cells[c][i], orders[stuck])) count[c]++;
        var swaps = new List<((int cell, int index) a, (int cell, int index) b, int gain)>();
        for (int c = 0; c < cells.Length; c++)
            for (int i = Width; i < cells[c].Length; i++)
            {
                if (!Needed(cells[c][i], orders[stuck])) continue;
                for (int other = 0; other < cells.Length; other++)
                    for (int j = i / Width * Width; other != c && count[other] >= count[c] && j < i / Width * Width + Width && j < cells[other].Length; j++)
                        if (cells[other][j] != LevelSolver.Empty && !Needed(cells[other][j], orders[stuck])) swaps.Add(((c, i), (other, j), count[other] - count[c]));
            }
        return TryBest(cells, swaps, random);
    }

    private static bool TryBest(string[] cells, List<((int cell, int index) a, (int cell, int index) b, int gain)> swaps, Random random)
    {
        LevelShelfFiller.Shuffle(swaps, random);
        swaps.Sort((x, y) => y.gain.CompareTo(x.gain));
        foreach (var (a, b, _) in swaps) if (TrySwap(cells, a, b)) return true;
        return false;
    }

    private static bool Needed(char item, int[] order) => item != LevelSolver.Empty && order[ItemTypeCatalog.Decode(item)] > 0;

    // Where the layer of the Order's deepest item behind the front starts; 0 when none is hidden here.
    private static int DeepestNeeded(string cell, int[] order)
    {
        for (int i = cell.Length - 1; i >= Width; i--) if (Needed(cell[i], order)) return i / Width * Width;
        return 0;
    }

    // Swaps unless a Cell would start with three of a kind.
    private static bool TrySwap(string[] cells, (int cell, int index) a, (int cell, int index) b)
    {
        Swap(cells, a, b);
        if (!ReadyTriple(cells[a.cell]) && !ReadyTriple(cells[b.cell])) return true;
        Swap(cells, a, b);
        return false;
    }

    private static void Swap(string[] cells, (int cell, int index) a, (int cell, int index) b)
    {
        char first = cells[a.cell][a.index], second = cells[b.cell][b.index];
        Put(cells, a, second);
        Put(cells, b, first);
    }

    private static void Put(string[] cells, (int cell, int index) slot, char item)
    {
        var items = cells[slot.cell].ToCharArray();
        items[slot.index] = item;
        cells[slot.cell] = new string(items);
    }

    private static bool ReadyTriple(string cell) => cell[0] != LevelSolver.Empty && cell[0] == cell[1] && cell[1] == cell[2];
}
