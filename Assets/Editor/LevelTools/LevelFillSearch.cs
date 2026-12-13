using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

/// <summary>
/// "Sinh đến khi giải được": generates shelves with the limits the designer set and proves each one, until one
/// is proven or the tries or the time run out. The limits are never changed. When nothing was proven, a few
/// shelves are tried with each setting loosened, so the advice comes with a measured effect. Runs on a worker
/// thread and only touches a scratch level; the Level Editor copies the result onto the level as one edit.
/// </summary>
internal static class LevelFillSearch
{
    // Share of the time limit kept for the advice, and shelves tried per suggestion.
    private const float AdviceShare = 0.25f;
    private const int AdviceShelves = 3;
    private const int SeedStride = 104729;

    internal enum Change { MoreFreeLanes, FewerOrders, NoHiding }

    internal sealed class Settings
    {
        public bool Auto, Hide;
        public int Min, Max, Layers, Free, Tries, Milliseconds, Seed;
        // Shelves tried and shelves proven so far.
        public Action<int, int> Progress;
        public Action Advising;
    }

    /// <summary>What one loosened setting would do: how many of a few shelves were proven with it.</summary>
    internal readonly struct Advice
    {
        public readonly Change Change;
        public readonly int From, To, Proven, Tried;
        public Advice(Change change, int from, int to, int proven, int tried) { Change = change; From = from; To = to; Proven = proven; Tried = tried; }
    }

    internal sealed class Result
    {
        public int Tries, Proven, Swaps;
        public long ElapsedMilliseconds;
        // The shelf to use (solver strings of the active Cells) and its proof; null when nothing was proven.
        public string[] Cells;
        public LevelProver.Report Report;
        // The first wave could not be hidden on the chosen shelf, or a Cell starts with three of a kind.
        public bool HideSkipped, ReadyTriple;
        public readonly List<Advice> Advice = new List<Advice>();
        public bool Clean => Cells != null && !HideSkipped && !ReadyTriple;
    }

    /// <summary>
    /// <paramref name="scratch"/> is overwritten with every try. <paramref name="keep"/> is told about the result
    /// as soon as it exists, so a cancelled search still hands over a shelf it has proven.
    /// </summary>
    internal static Result Run(LevelData scratch, Settings settings, Action<Result> keep, CancellationToken token)
    {
        var watch = Stopwatch.StartNew();
        var result = new Result();
        keep?.Invoke(result);
        long limit = (long)(settings.Milliseconds * (1 - AdviceShare));
        for (int i = 0; i < settings.Tries && !result.Clean && (i == 0 || watch.ElapsedMilliseconds < limit); i++)
        {
            token.ThrowIfCancellationRequested();
            settings.Progress?.Invoke(i, result.Proven);
            var outcome = Try(scratch, settings, settings.Seed + i * SeedStride, (int)Math.Max(1, limit - watch.ElapsedMilliseconds), token, out bool hidden);
            result.Tries = i + 1;
            if (outcome.Proven)
            {
                result.Proven++;
                bool triple = LevelShelfFiller.HasReadyTriple(scratch);
                // A proven shelf with a blemish is kept in hand while a clean one is looked for.
                if (result.Cells == null || hidden && !triple)
                {
                    (result.HideSkipped, result.ReadyTriple) = (!hidden, triple);
                    (result.Report, result.Swaps, result.Cells) = (outcome.Report, outcome.Swaps, outcome.Cells);
                }
            }
            result.ElapsedMilliseconds = watch.ElapsedMilliseconds;
            settings.Progress?.Invoke(i + 1, result.Proven);
        }
        if (result.Cells == null) Advise(scratch, settings, result, watch, token);
        else LevelProver.CountSteps(result.Report, result.Cells, Orders(scratch), token);
        result.ElapsedMilliseconds = watch.ElapsedMilliseconds;
        return result;
    }

    // One generated shelf, as Sinh item makes it, proven with the help of a few swaps.
    private static LevelShelfRepair.Outcome Try(LevelData level, Settings settings, int seed, int milliseconds, CancellationToken token, out bool hidden)
    {
        LevelShelfFiller.Fill(level, settings.Auto, settings.Min, settings.Max, settings.Layers, settings.Free, seed);
        hidden = !settings.Hide || LevelShelfFiller.Reshuffle(level, true, seed);
        var hiddenTypes = new HashSet<int>();
        if (settings.Hide && hidden) foreach (var type in LevelShelfFiller.FirstWaveTypes(level.orders)) hiddenTypes.Add((int)type);
        var outcome = LevelShelfRepair.Prove(Encode(level), Orders(level), hiddenTypes, LevelShelfRepair.Swaps, milliseconds, seed, token);
        Apply(level, outcome.Cells);
        return outcome;
    }

    private static void Advise(LevelData level, Settings settings, Result result, Stopwatch watch, CancellationToken token)
    {
        settings.Advising?.Invoke();
        var plan = LevelShelfFiller.Check(level, settings.Auto, settings.Min, settings.Max, settings.Layers, settings.Free);
        var changes = new List<(Change change, int from, int to, Settings settings, bool dropOrder)>();
        int more = plan.Free + LevelShelfFiller.Width, orders = level.orders.Count;
        var wider = LevelShelfFiller.Check(level, settings.Auto, settings.Min, settings.Max, settings.Layers, more);
        if (wider.Ok && wider.Free == more)
            changes.Add((Change.MoreFreeLanes, plan.Free, more, With(settings, more, settings.Hide), false));
        if (settings.Hide) changes.Add((Change.NoHiding, 0, 0, With(settings, settings.Free, false), false));
        if (orders > 1) changes.Add((Change.FewerOrders, orders, orders - 1, settings, true));
        for (int c = 0; c < changes.Count; c++)
        {
            var (change, from, to, loosened, dropOrder) = changes[c];
            // The time left is shared by the suggestions still to come.
            long until = watch.ElapsedMilliseconds + Math.Max(0, settings.Milliseconds - watch.ElapsedMilliseconds) / (changes.Count - c);
            if (dropOrder)
            {
                level.orders.RemoveAt(orders - 1);
                if (!LevelShelfFiller.Check(level, settings.Auto, settings.Min, settings.Max, settings.Layers, settings.Free).Ok) continue;
            }
            int proven = 0, tried = 0;
            for (; tried < AdviceShelves && watch.ElapsedMilliseconds < until; tried++)
                if (Try(level, loosened, settings.Seed - (tried + 1) * SeedStride, (int)Math.Max(1, until - watch.ElapsedMilliseconds), token, out _).Proven) proven++;
            if (tried > 0) result.Advice.Add(new Advice(change, from, to, proven, tried));
        }
    }

    private static Settings With(Settings from, int free, bool hide) => new Settings
    {
        Auto = from.Auto, Hide = hide, Min = from.Min, Max = from.Max, Layers = from.Layers, Free = free
    };

    /// <summary>Matches per type of each Order, as the solver takes them.</summary>
    internal static int[][] Orders(LevelData level) => level.orders.ConvertAll(order =>
        Array.ConvertAll(LevelShelfFiller.Demand(new[] { order }), items => items / LevelShelfFiller.MatchSize)).ToArray();

    /// <summary>The solver strings of the active Cells, in shelf order.</summary>
    internal static string[] Encode(LevelData level) => LevelShelfFiller.ActiveCells(level.shelfData).ConvertAll(LevelSolver.Encode).ToArray();

    /// <summary>Writes solver strings back onto the active Cells.</summary>
    internal static void Apply(LevelData level, string[] shelf)
    {
        var cells = LevelShelfFiller.ActiveCells(level.shelfData);
        if (cells.Count != shelf.Length) throw new ArgumentException("The shelf has a different number of Cells.");
        for (int c = 0; c < shelf.Length; c++)
            for (int lane = 0; lane < LevelShelfFiller.Width; lane++)
            {
                var items = cells[c].GetStack(lane).items;
                items.Clear();
                // Lanes list their items back to front; the solver strings start at the front layer.
                for (int i = shelf[c].Length - LevelShelfFiller.Width + lane; i >= 0; i -= LevelShelfFiller.Width)
                    if (shelf[c][i] != LevelSolver.Empty) items.Add((ItemType)ItemTypeCatalog.Decode(shelf[c][i]));
            }
    }
}
