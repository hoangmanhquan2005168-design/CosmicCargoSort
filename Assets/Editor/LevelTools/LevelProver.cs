using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

/// <summary>
/// Decides whether a shelf can be won, in three stages: quick conditions that rule a shelf out, many guided
/// playouts (<see cref="LevelBeam"/>), then the game's solver with the time that is left. The result says
/// "proven" only for a line of moves that was replayed to a win under <see cref="LevelSolver.Apply"/>, and
/// "impossible" only for a broken condition or a search that visited every position. It also says when each
/// Order is finished on that line, or where the best attempt got stuck. Plain C#: safe on a worker thread.
/// </summary>
internal static class LevelProver
{
    private const int Width = ShelfLimits.LanesPerCell;
    // Positions of the first solver look. It settles shelves that hardly move, won or exhausted, at once.
    private const int QuickStates = 2000, QuickMilliseconds = 250;
    // Share of the time limit for the playouts; the solver gets the rest.
    private const float PlayoutShare = 0.85f;
    // Shelves up to this many items are cheap enough to look for a shorter line after the first win.
    private const int SmallShelfItems = 18, ShortenStates = 30000, ShortenMilliseconds = 700;
    // Budget of the clearing-step count per Order; past it the count stays a range.
    private const int StepStates = 2000, StepMilliseconds = 40;

    internal enum Verdict { Proven, Impossible, Unproven }
    internal enum Method { None, Playout, Solver }
    internal enum Stage { Conditions, Playouts, Solver, Orders }
    internal enum Obstacle { None, MissingItems, SpareItems, NoFreeSlot, Exhausted, StorageFull, Buried, OutOfTime }

    /// <summary>One Order on the winning line, or on the best attempt when nothing was won.</summary>
    internal struct OrderResult
    {
        // The move that finishes the Order, counted from 1; 0 when it was not finished.
        public int FinishedAt;
        // Clearing steps as the level design counts them; null when not finished.
        public LevelStepAnalysis.StepRange Steps;
    }

    internal sealed class Report
    {
        public Verdict Verdict = Verdict.Unproven;
        public Method Method;
        // The winning line, or the best attempt when nothing was won.
        public List<LevelSolver.Move> Moves = new List<LevelSolver.Move>();
        public OrderResult[] Orders = Array.Empty<OrderResult>();
        public int PeakStorage, Runs;
        public long Positions, ElapsedMilliseconds;
        // Why it failed. Order is the first one not finished; the item counts belong to it.
        public Obstacle Obstacle;
        public int Order = -1, Type = -1, Count, Blockers, Stored;
        public int Unfinished
        {
            get { int left = 0; foreach (var order in Orders) if (order.FinishedAt == 0) left++; return left; }
        }
    }

    internal sealed class Settings
    {
        // Every solver state stays in memory until the search ends; 60000 are about 120 MB on a large shelf.
        public int Milliseconds = 15000, SolverStates = 60000, Seed = 1;
        // Off for the quick check between generated layouts: conditions and playouts only, no step counts.
        public bool UseSolver = true;
        public Action<Stage, int> Progress;
    }

    internal static Report Prove(string[] cells, int[][] orders, Settings settings, CancellationToken token)
    {
        var watch = Stopwatch.StartNew();
        settings.Progress?.Invoke(Stage.Conditions, 0);
        var report = Refute(cells, orders);
        if (report == null)
        {
            report = new Report();
            Search(report, cells, orders, settings, watch, token);
            settings.Progress?.Invoke(Stage.Orders, report.Runs);
            Settle(report, cells, orders);
            if (settings.UseSolver) CountSteps(report, cells, orders, token);
        }
        report.ElapsedMilliseconds = watch.ElapsedMilliseconds;
        return report;
    }

    // ---------------------------------------------------------------- 1. conditions

    /// <summary>A shelf that cannot be won whatever is played, with the reason; null when nothing rules it out.</summary>
    internal static Report Refute(string[] cells, int[][] orders)
    {
        Report Broken(Obstacle obstacle, int order, int type, int count) => new Report
        {
            Verdict = Verdict.Impossible, Obstacle = obstacle, Order = order, Type = type, Count = count, Orders = new OrderResult[orders.Length]
        };
        var supply = new int[ItemTypeCatalog.Count];
        int items = 0;
        bool room = false;
        foreach (string cell in cells)
        {
            for (int lane = 0; lane < Width; lane++) room |= cell[lane] == LevelSolver.Empty;
            foreach (char item in cell)
            {
                int type = ItemTypeCatalog.Decode(item);
                if (type < 0 || type >= supply.Length) continue;
                supply[type]++;
                items++;
            }
        }
        // Orders are served in turn, so the first one that runs short is the one that can never finish.
        for (int k = 0; k < orders.Length; k++)
            for (int type = 0; type < orders[k].Length; type++)
            {
                supply[type] -= orders[k][type] * Width;
                if (supply[type] < 0) return Broken(Obstacle.MissingItems, k, type, -supply[type]);
            }
        for (int type = 0; type < supply.Length; type++)
            if (supply[type] > 0) return Broken(Obstacle.SpareItems, -1, type, supply[type]);
        if (items > 0 && !room) return Broken(Obstacle.NoFreeSlot, 0, -1, 0);
        return null;
    }

    // ---------------------------------------------------------------- 2 and 3. playouts, then the solver

    private static void Search(Report report, string[] cells, int[][] orders, Settings settings, Stopwatch watch, CancellationToken token)
    {
        bool settled = Solve(report, cells, orders, QuickStates, Math.Min(QuickMilliseconds, settings.Milliseconds), token);
        if (settled && report.Verdict == Verdict.Proven) return;
        var beam = new LevelBeam(cells, orders, GameManager.StorageCapacity);
        if (settled)
        {
            // One playout to show how far the shelf gets.
            beam.Run(0, settings.Seed, watch, settings.Milliseconds, token);
            report.Moves = beam.Best();
            return;
        }
        long limit = settings.UseSolver ? (long)(settings.Milliseconds * PlayoutShare) : settings.Milliseconds;
        for (int run = 0; watch.ElapsedMilliseconds < limit; run++)
        {
            settings.Progress?.Invoke(Stage.Playouts, run);
            var won = beam.Run(run, settings.Seed, watch, limit, token);
            report.Runs = run + 1;
            report.Positions = beam.Positions;
            if (won == null || !Wins(cells, orders, won)) continue;
            Accept(report, won, Method.Playout);
            break;
        }
        if (report.Verdict == Verdict.Proven)
        {
            if (settings.UseSolver && beam.Items <= SmallShelfItems)
                Solve(report, cells, orders, ShortenStates, (int)Math.Min(ShortenMilliseconds, settings.Milliseconds - watch.ElapsedMilliseconds), token);
            return;
        }
        report.Moves = beam.Best();
        if (!settings.UseSolver) return;
        settings.Progress?.Invoke(Stage.Solver, report.Runs);
        Solve(report, cells, orders, settings.SolverStates, (int)(settings.Milliseconds - watch.ElapsedMilliseconds), token);
    }

    // True when the solver settled it. A win it finds is kept only when shorter than the one at hand.
    private static bool Solve(Report report, string[] cells, int[][] orders, int states, int milliseconds, CancellationToken token)
    {
        if (milliseconds < 1) return false;
        string storage = new string(LevelSolver.Empty, GameManager.StorageCapacity);
        var result = LevelSolver.SearchRemaining(cells, storage, orders, states, milliseconds, token);
        report.Positions += result.States;
        if (result.Outcome == LevelSolver.Status.UNSOLVABLE && report.Verdict != Verdict.Proven)
        {
            report.Verdict = Verdict.Impossible;
            report.Obstacle = Obstacle.Exhausted;
            return true;
        }
        if (result.Outcome != LevelSolver.Status.SOLVABLE || !Wins(cells, orders, result.Moves)) return false;
        if (report.Verdict != Verdict.Proven || result.Moves.Count < report.Moves.Count) Accept(report, result.Moves, Method.Solver);
        return true;
    }

    private static void Accept(Report report, List<LevelSolver.Move> moves, Method method)
    {
        report.Verdict = Verdict.Proven;
        report.Method = method;
        report.Moves = moves;
    }

    /// <summary>Whether the moves, replayed one by one under the game's rules, are all legal and end in a win.</summary>
    internal static bool Wins(string[] cells, int[][] orders, List<LevelSolver.Move> moves)
    {
        var path = LevelStepAnalysis.Walk(cells, orders, moves, out _);
        return path != null && path[path.Count - 1].Won;
    }

    // ---------------------------------------------------------------- Orders

    // Reads the line move by move: when each Order finishes, and for a failure what holds the next one up.
    private static void Settle(Report report, string[] cells, int[][] orders)
    {
        report.Orders = new OrderResult[orders.Length];
        var path = LevelStepAnalysis.Walk(cells, orders, report.Moves, out _);
        if (path == null) throw new InvalidOperationException("The line to report is not legal.");
        for (int move = 1; move < path.Count; move++)
            for (int k = path[move - 1].Order; k < Math.Min(path[move].Order, orders.Length); k++) report.Orders[k].FinishedAt = move;
        var last = path[path.Count - 1];
        report.PeakStorage = last.PeakStorage;
        if (report.Verdict != Verdict.Proven) Explain(report, last);
    }

    /// <summary>Adds the clearing steps of every finished Order. Left out of the quick check, which does not show them.</summary>
    internal static void CountSteps(Report report, string[] cells, int[][] orders, CancellationToken token)
    {
        var path = LevelStepAnalysis.Walk(cells, orders, report.Moves, out _);
        var steps = LevelStepAnalysis.MeasureOrders(path, orders, null, 0, StepStates, StepMilliseconds, token);
        for (int k = 0; k < orders.Length; k++) if (report.Orders[k].FinishedAt > 0) report.Orders[k].Steps = steps[k];
    }

    // What the best attempt ran into: an approximate cause, read off its last position.
    private static void Explain(Report report, LevelSolver.State last)
    {
        report.Order = last.Order;
        foreach (char slot in last.Storage) if (slot != LevelSolver.Empty) report.Stored++;
        if (report.Obstacle == Obstacle.Exhausted) return;
        bool room = false;
        foreach (string cell in last.Cells)
        {
            int above = 0;
            for (int i = 0; i < cell.Length; i++)
            {
                if (i % Width == 0 && i > 0)
                    for (int lane = 0; lane < Width; lane++) if (cell[i - Width + lane] != LevelSolver.Empty) above++;
                int type = ItemTypeCatalog.Decode(cell[i]);
                if (type < 0) { room |= i < Width; continue; }
                if (i < Width || type >= last.Demand.Length || last.Demand[type] == 0) continue;
                report.Count++;
                report.Type = type;
                report.Blockers = Math.Max(report.Blockers, above);
            }
        }
        report.Obstacle = !room ? Obstacle.NoFreeSlot : report.Stored >= last.Storage.Length ? Obstacle.StorageFull :
            report.Count > 0 ? Obstacle.Buried : Obstacle.OutOfTime;
    }
}
