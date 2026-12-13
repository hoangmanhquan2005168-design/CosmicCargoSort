using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using UnityEngine.Profiling;
using T = LevelEditorText;

/// <summary>
/// Batch generation, not reached from the Level Editor for now (kept for the later step-target work).
/// Builds a range of levels from the profiles of
/// LevelGenerationConfig: a shelf shape, Orders and item types per profile, step targets from the
/// difficulty formula, layouts from LevelPlacementGenerator (each one replayed and measured), a Timer
/// that brings the measured score to the profile's target, then a save through LevelAssetStore (which
/// backs the old file up). A target the shelf cannot reach is lowered to the best reachable value and
/// noted. Heavy work runs on a worker thread, one level at a time; the main thread only builds and
/// saves assets, and collects memory between batches.
/// </summary>
internal static class LevelBatchGenerator
{
    private const string ConfigPath = "Assets/Settings/LevelGeneration/LevelGenerationConfig.asset";
    private const string ExportFolderKey = "LevelBatchGenerator.ExportFolder";
    private const string MetKey = "LevelBatchGenerator.Met";
    private const string ExportFolderName = "LevelWork", ExportSubfolder = "reports", ExportFile = "level_generation.csv";
    private const int OnboardingLevels = 5;
    // Seed spacing between levels and between the shelf shapes of one level.
    private const int LevelSeedStride = 1000, ShapeSeedStride = 97;
    // Products already on a layer below the front count once per Lane when the shape is spread.
    private const float ShapeDepthSlack = .5f;
    private const long Megabyte = 1024 * 1024;
    // The run stops before the editor runs out of room: system drive free space and managed memory.
    private const long StopBelowSystemFreeMb = 1024, StopAboveMonoMb = 2048;
    private const float PercentScale = 100f;
    // Times one Order stuck at zero steps may be raised by one while its targets are adjusted.
    private const int MaxRaises = 2;
    // Extra steps of tolerance tried when the configured one yields no layouts, and the rank that keeps a
    // wider tolerance behind every narrower result (no level has that many steps of gap).
    private const int FallbackTolerance = 1, WidenRank = 1000;

    internal enum Role { Warmup, Rise, Peak, Rest }
    internal enum State { Pending, Running, Met, Deviated, Skipped, Failed }

    internal sealed class Row
    {
        public int Level;
        public Role Role;
        public State State = State.Pending;
        public float TargetScore, MeasuredScore;
        public string Shape = string.Empty, Components = string.Empty, Note = string.Empty;
        public int Orders, Types, Items, Layouts, Timer, MinMoves, PeakStorage, StorageSlack;
        public float TimeSlack, OrderFrontRatio, Seconds;
        public List<int> Formula = new List<int>(), Targets = new List<int>(), Achieved = new List<int>();
    }

    // A level on its way: shelf candidates built on the main thread, the result filled by the worker.
    private sealed class Work
    {
        public int Level;
        public LevelData[] Shells;
        public int Chosen = -1;
        public List<LevelPlacementGenerator.Layout> Layouts;
        public List<int> Targets;
        public int Tolerance;
        public Row Row;
    }

    internal static readonly List<Row> Rows = new List<Row>();
    internal static string ProgressText = string.Empty;
    internal static float Progress;
    internal static event Action Changed;
    internal static bool Running => queue != null;

    private static Queue<int> queue;
    private static int total, inBatch;
    private static bool overwrite;
    private static LevelGenerationConfig config;
    private static CancellationTokenSource cancel;
    private static Task task;
    private static Work current;
    private static string stopReason;

    internal static string ExportFolder
    {
        get => EditorPrefs.GetString(ExportFolderKey, DefaultExportFolder());
        set => EditorPrefs.SetString(ExportFolderKey, value);
    }

    // Outside the project, next to it: reports never land in Assets or in git.
    private static string DefaultExportFolder()
    {
        string project = Directory.GetParent(Application.dataPath).FullName;
        string parent = Directory.GetParent(project)?.FullName ?? project;
        return Path.Combine(parent, ExportFolderName, ExportSubfolder);
    }

    internal static LevelGenerationConfig Config()
    {
        var asset = AssetDatabase.LoadAssetAtPath<LevelGenerationConfig>(ConfigPath);
        if (asset) asset.EnsureDefaults();
        return asset;
    }

    // ---------------------------------------------------------------- plan

    /// <summary>Rows for the range, from the profiles alone (nothing generated yet).</summary>
    internal static List<Row> PlanRows(int first, int last)
    {
        var c = Config();
        var rows = new List<Row>();
        if (!c) return rows;
        for (int level = first; level <= last; level++)
        {
            var profile = c.ProfileFor(level);
            var row = new Row { Level = level, Role = RoleOf(c, level), TargetScore = c.TargetScore(level) };
            if (profile == null) { row.State = State.Failed; row.Note = T.BatchNoProfile; rows.Add(row); continue; }
            var (orders, _) = OrdersOf(c, profile);
            row.Orders = orders.Count;
            row.Types = TypesOf(c, profile).Count;
            row.Items = ItemsOf(profile);
            row.Shape = T.BatchShape(profile.maxRows, profile.maxColumns, profile.maxDepth);
            row.Formula = Capped(c, level, orders, profile.maxDepth);
            row.Timer = 0;
            float previous = level > 1 ? c.TargetScore(level - 1) : row.TargetScore;
            if (row.TargetScore - previous > c.generationMaxScoreJump) row.Note = T.BatchJump(row.TargetScore - previous, c.generationMaxScoreJump);
            rows.Add(row);
        }
        return rows;
    }

    internal static Role RoleOf(LevelGenerationConfig c, int level)
    {
        float score = c.TargetScore(level), curve = c.CurveScore(level);
        if (score >= curve + c.peakBonus / 2) return Role.Peak;
        if (score <= curve - c.recoveryPenalty / 2) return Role.Rest;
        return level <= OnboardingLevels ? Role.Warmup : Role.Rise;
    }

    private static int ItemsOf(LevelGenerationProfile profile) =>
        profile.maxTotalItems / ShelfLimits.LanesPerCell * ShelfLimits.LanesPerCell;

    private static List<ItemType> TypesOf(LevelGenerationConfig c, LevelGenerationProfile profile) =>
        c.generationItemTypes.Take(Math.Max(1, profile.maxItemTypes)).ToList();

    // Matches per Order: the first and the last Order take one match, the middle ones share the rest.
    // Each Order gets its own type while there are types left; repeats fall on the last Orders.
    private static (List<int> matches, List<List<(ItemType type, int quantity)>> requirements) OrdersOf(LevelGenerationConfig c, LevelGenerationProfile profile)
    {
        var types = TypesOf(c, profile);
        int matchTotal = ItemsOf(profile) / ShelfLimits.LanesPerCell;
        int count = Math.Max(1, Math.Min(profile.orderCount > 0 ? profile.orderCount : types.Count, matchTotal));
        var matches = Enumerable.Repeat(1, count).ToList();
        int extra = matchTotal - count;
        var middle = count > 2 ? Enumerable.Range(1, count - 2).ToList() : Enumerable.Range(0, count).ToList();
        for (int i = 0; extra > 0; i++, extra--) matches[middle[i % middle.Count]]++;
        var requirements = new List<List<(ItemType, int)>>(count);
        for (int k = 0; k < count; k++) requirements.Add(new List<(ItemType, int)> { (types[k % types.Count], matches[k]) });
        // Types beyond the Order count join the largest Orders as their second type.
        for (int t = count; t < types.Count; t++)
        {
            int k = Enumerable.Range(0, count).Where(i => requirements[i].Count == 1 && requirements[i][0].Item2 > 1)
                .OrderByDescending(i => requirements[i][0].Item2).DefaultIfEmpty(-1).First();
            if (k < 0) break;
            var (first, quantity) = requirements[k][0];
            requirements[k][0] = (first, quantity - 1);
            requirements[k].Add((types[t], 1));
        }
        return (matches, requirements);
    }

    // Formula targets per Order, held under the ceiling of the planned depth.
    private static List<int> Capped(LevelGenerationConfig c, int level, List<int> matches, int depth) =>
        c.OrderStepTargets(level, matches)
            .Select((target, k) => Math.Min(target, matches[k] * ShelfLimits.LanesPerCell * ShelfLimits.LanesPerCell * Math.Max(0, depth - 1)))
            .ToList();

    // ---------------------------------------------------------------- shelf shapes

    /// <summary>
    /// An unsaved level with the profile's shelf: Lanes filled front to back so Layers vary in size,
    /// a few Lanes left empty for blockers, Orders and their products in place. Each shape index
    /// spreads the products differently.
    /// </summary>
    private static LevelData Shell(LevelGenerationConfig c, LevelGenerationProfile profile, int level, int shape)
    {
        var random = new System.Random(c.baseSeed + level * LevelSeedStride + shape * ShapeSeedStride);
        int rows = Mathf.Clamp(profile.maxRows, 1, ShelfLimits.MaxRows), columns = Mathf.Clamp(profile.maxColumns, 1, ShelfLimits.MaxColumns);
        int cells = rows * columns, lanes = cells * ShelfLimits.LanesPerCell;
        int depth = Mathf.Clamp(profile.maxDepth, 1, ShelfLimits.FirstTenMaxDepth), items = ItemsOf(profile);
        // Free Lanes never cut into the room the products need.
        int fewest = Mathf.CeilToInt(items / (float)depth), most = Math.Max(fewest, Math.Min(items, lanes - c.generationFreeLanes));
        int filled = Mathf.Clamp(Mathf.CeilToInt(items / Math.Max(1f, depth - ShapeDepthSlack)), fewest, most);

        // Whole Cells first, so the empty Lanes gather into Cells that can park three blockers.
        var counts = new int[lanes];
        var cellOrder = Enumerable.Range(0, cells).OrderBy(_ => random.Next()).ToList();
        int placedLanes = 0;
        foreach (int cell in cellOrder)
            for (int lane = 0; lane < ShelfLimits.LanesPerCell && placedLanes < filled; lane++, placedLanes++)
                counts[cell * ShelfLimits.LanesPerCell + lane] = 1;
        var used = Enumerable.Range(0, lanes).Where(i => counts[i] > 0).OrderBy(_ => random.Next()).ToList();
        for (int left = items - used.Count, i = 0; left > 0 && used.Count > 0; i++)
        {
            int lane = used[i % used.Count];
            if (counts[lane] < depth) { counts[lane]++; left--; }
            else if (used.All(l => counts[l] >= depth)) break;
        }

        var (_, requirements) = OrdersOf(c, profile);
        var supply = new List<ItemType>();
        var data = ScriptableObject.CreateInstance<LevelData>();
        data.hideFlags = HideFlags.HideAndDontSave;
        data.levelNumber = level;
        foreach (var list in requirements)
        {
            var order = new CargoOrder();
            foreach (var (type, quantity) in list)
            {
                order.requirements.Add(new CargoRequirement(type, quantity));
                for (int n = 0; n < quantity * ShelfLimits.LanesPerCell; n++) supply.Add(type);
            }
            data.orders.Add(order);
        }
        int next = 0;
        for (int r = 0; r < rows; r++)
        {
            var row = new RowData();
            for (int col = 0; col < columns; col++)
            {
                var cell = new CellData();
                int index = r * columns + col;
                for (int lane = 0; lane < ShelfLimits.LanesPerCell; lane++)
                    for (int n = 0; n < counts[index * ShelfLimits.LanesPerCell + lane] && next < supply.Count; n++)
                        cell.GetStack(lane).items.Add(supply[next++]);
                row.cells.Add(cell);
            }
            data.shelfData.rows.Add(row);
        }
        return data;
    }

    // ---------------------------------------------------------------- run

    internal static void Start(int first, int last, bool replace)
    {
        if (Running) return;
        config = Config();
        if (!config) { Debug.LogError(T.BatchNoConfig(ConfigPath)); return; }
        overwrite = replace;
        Rows.Clear();
        Rows.AddRange(PlanRows(first, last));
        var met = new HashSet<int>(SessionState.GetIntArray(MetKey, Array.Empty<int>()));
        queue = new Queue<int>();
        foreach (var row in Rows)
        {
            if (row.State == State.Failed) continue;
            if (met.Contains(row.Level)) { row.State = State.Skipped; row.Note = T.BatchAlreadyMet; continue; }
            queue.Enqueue(row.Level);
        }
        total = queue.Count;
        inBatch = 0;
        stopReason = null;
        cancel = new CancellationTokenSource();
        EditorApplication.update += Tick;
        Report(T.BatchStarting(total));
    }

    internal static void Cancel()
    {
        if (!Running) return;
        stopReason = T.Cancelled;
        cancel?.Cancel();
    }

    internal static void ForgetMet() => SessionState.EraseIntArray(MetKey);

    private static void Tick()
    {
        if (task != null)
        {
            if (!task.IsCompleted) return;
            Finish(current, task.Exception?.GetBaseException());
            task = null;
            current = null;
        }
        if (stopReason != null || queue.Count == 0) { End(); return; }
        if (inBatch >= config.generationBatchSize)
        {
            inBatch = 0;
            string limit = Collect();
            if (limit != null) { stopReason = limit; End(); return; }
        }
        int level = queue.Dequeue();
        inBatch++;
        var row = Rows.First(r => r.Level == level);
        var existing = AssetDatabase.LoadAssetAtPath<LevelData>(LevelAssetStore.PathOf(level));
        if (existing && !overwrite) { row.State = State.Skipped; row.Note = T.BatchExists; Report(null); return; }
        var profile = config.ProfileFor(level);
        current = new Work
        {
            Level = level, Row = row,
            Shells = Enumerable.Range(0, config.generationShapeTries).Select(shape => Shell(config, profile, level, shape)).ToArray()
        };
        row.State = State.Running;
        Progress = (float)(total - queue.Count - 1) / Math.Max(1, total);
        Report(T.BatchLevel(level, total - queue.Count, total));
        var work = current;
        var c = config;
        var token = cancel.Token;
        task = Task.Run(() => Generate(work, c, token));
    }

    // Worker, per shape and tolerance (the configured one, then one step wider): the formula targets; else
    // the closest reachable targets (FitTargets); else the targets moved one step at a time from the Order
    // that blocks them. The narrowest tolerance wins, then the shape closest to the formula.
    private static void Generate(Work work, LevelGenerationConfig c, CancellationToken outer)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(outer);
        limit.CancelAfter(TimeSpan.FromSeconds(c.generationLevelSeconds));
        var token = limit.Token;
        var row = work.Row;
        string lastFailure = null;
        int best = int.MaxValue;
        // A small shelf may hold fewer distinct layouts than asked for; the largest such set at the formula
        // targets is kept in case no shape reaches the full count.
        (int shape, List<LevelPlacementGenerator.Layout> layouts, List<int> formula) few = (-1, null, null);
        try
        {
            for (int shape = 0; shape < work.Shells.Length && best > 0; shape++)
            {
                var audit = LevelAudit.Inspect(work.Shells[shape]);
                if (audit.Errors.Count > 0) { lastFailure = audit.Errors[0]; continue; }
                var formula = Capped(c, work.Level, audit.Orders.Select(order => order.Sum()).ToList(), audit.MaximumDepth);
                for (int widen = 0; widen <= FallbackTolerance; widen++)
                {
                    var request = new LevelPlacementGenerator.Request
                    {
                        Audit = audit, Targets = new List<int>(formula), Tolerance = c.generationTolerance + widen,
                        Seed = c.baseSeed + work.Level * LevelSeedStride + shape * ShapeSeedStride,
                        Attempts = c.generationAttempts, ProofStates = c.solverStateBudget, ProofMilliseconds = c.solverTimeBudgetMs
                    };
                    var layouts = Bounded(request, c, token, cap => (LevelPlacementGenerator.GenerateVariants(request, c.layoutVariantCount, cap, out string reason), reason), out lastFailure)
                        ?? new List<LevelPlacementGenerator.Layout>();
                    var targets = new List<int>(formula);
                    if (widen == 0 && layouts.Count > 0 && layouts.Count < c.layoutVariantCount && (few.layouts == null || layouts.Count > few.layouts.Count))
                        few = (shape, layouts, formula);
                    if (layouts.Count < c.layoutVariantCount)
                    {
                        var fit = Bounded(request, c, token, cap =>
                        {
                            var vector = LevelPlacementGenerator.FitTargets(request, c.layoutVariantCount, cap, out var found, out string failure);
                            return ((vector, found), failure);
                        }, out string fitFailure);
                        lastFailure = fitFailure ?? lastFailure;
                        layouts = fit.found;
                        if (fit.vector != null) targets = fit.vector;
                        else layouts = Adjust(request, targets, c, widen == FallbackTolerance, token, ref lastFailure);
                    }
                    if (layouts == null || layouts.Count < c.layoutVariantCount) continue;
                    // A wider tolerance always ranks behind any result at a narrower one.
                    int rank = widen * WidenRank + formula.Select((f, k) => Math.Abs(f - targets[k])).Sum();
                    if (rank < best)
                    {
                        best = rank;
                        work.Chosen = shape;
                        work.Layouts = layouts;
                        work.Targets = targets;
                        work.Tolerance = request.Tolerance;
                        row.Formula = formula;
                    }
                    break;
                }
            }
            if (work.Layouts == null && few.layouts != null)
            {
                work.Chosen = few.shape;
                work.Layouts = few.layouts;
                work.Targets = new List<int>(few.formula);
                work.Tolerance = c.generationTolerance;
                row.Formula = few.formula;
                row.Note = T.BatchFewLayouts(few.layouts.Count, c.layoutVariantCount);
            }
            if (work.Layouts == null) { row.State = State.Failed; row.Note = T.Translate(lastFailure ?? T.BatchNoLayout); return; }
            Measure(work, c, token);
        }
        catch (OperationCanceledException)
        {
            if (work.Layouts == null) { row.State = State.Failed; row.Note = outer.IsCancellationRequested ? T.Cancelled : T.BatchTimedOut(c.generationLevelSeconds); }
            else Measure(work, c, CancellationToken.None);
        }
        finally { row.Seconds = (float)watch.Elapsed.TotalSeconds; }
    }

    // Moves the targets one step at a time from the Order the generator blames: down while it has steps,
    // up a little when it is stuck at zero (its own products stack), else an earlier Order gives way.
    // Below the widest tolerance, targets that one layout meets but too few variants reproduce are left
    // to the wider pass, since the tolerance rather than the targets is what falls short.
    private static List<LevelPlacementGenerator.Layout> Adjust(LevelPlacementGenerator.Request request, List<int> targets,
        LevelGenerationConfig c, bool widest, CancellationToken token, ref string lastFailure)
    {
        var raised = new int[targets.Count];
        int seed = request.Seed;
        for (int round = 1; round <= c.generationLowerings; round++)
        {
            request.Targets = targets;
            request.Seed = seed + round;
            var single = LevelPlacementGenerator.Generate(request, token);
            int blocked = single.FailedOrder;
            if (single.Layout != null)
            {
                var all = Bounded(request, c, token, cap => (LevelPlacementGenerator.GenerateVariants(request, c.layoutVariantCount, cap, out string reason), reason), out string failure)
                    ?? new List<LevelPlacementGenerator.Layout>();
                if (all.Count == c.layoutVariantCount) return all;
                lastFailure = failure ?? T.TooFewLayouts(all.Count, c.layoutVariantCount);
                if (!widest) return null;
                blocked = Largest(targets, targets.Count - 1);
            }
            else lastFailure = single.Failure;
            if (blocked < 0) return null;
            if (targets[blocked] > 0 && raised[blocked] == 0) targets[blocked]--;
            else if (raised[blocked] < MaxRaises) { targets[blocked]++; raised[blocked]++; }
            else
            {
                int earlier = Largest(targets, blocked - 1);
                if (earlier < 0) return null;
                targets[earlier]--;
            }
        }
        return null;
    }

    // One search for distinct layouts may not eat the whole Level budget: past generationSearchSeconds its
    // targets count as too rare on this shelf and the caller moves on. The request comes back unchanged.
    private static TResult Bounded<TResult>(LevelPlacementGenerator.Request request, LevelGenerationConfig c, CancellationToken token,
        Func<CancellationToken, (TResult result, string failure)> search, out string failure)
    {
        int seed = request.Seed;
        var targets = request.Targets;
        using var cap = CancellationTokenSource.CreateLinkedTokenSource(token);
        cap.CancelAfter(TimeSpan.FromSeconds(c.generationSearchSeconds));
        try
        {
            var outcome = search(cap.Token);
            failure = outcome.failure;
            return outcome.result;
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            failure = T.BatchSearchCapped(c.generationSearchSeconds);
            return default;
        }
        finally
        {
            request.Seed = seed;
            request.Targets = targets;
        }
    }

    private static int Largest(List<int> targets, int upTo)
    {
        int best = -1;
        for (int k = 0; k <= upTo && k < targets.Count; k++)
            if (targets[k] > 0 && (best < 0 || targets[k] > targets[best])) best = k;
        return best;
    }

    // Solver route on the first layout, a Timer that brings the score to its target, and the score parts.
    private static void Measure(Work work, LevelGenerationConfig c, CancellationToken token)
    {
        var row = work.Row;
        var layout = work.Layouts[0];
        var audit = LevelAudit.Inspect(work.Shells[work.Chosen]);
        string storage = new string(LevelSolver.Empty, GameManager.StorageCapacity);
        var route = LevelSolver.SearchRemaining(layout.Cells, storage, audit.Orders, c.retryStateBudget, c.retryTimeBudgetMs, token);
        var moves = route.Outcome == LevelSolver.Status.SOLVABLE ? (IReadOnlyList<LevelSolver.Move>)route.Moves : layout.Plan;
        var measured = LevelStepAnalysis.Diagnose(layout.Cells, audit.Orders, moves, c, 0, work.Targets, work.Tolerance,
            c.solverStateBudget, c.solverTimeBudgetMs, token);
        int types = measured.ItemTypes;
        float required = c.readingSeconds + measured.Moves * c.secondsPerMove + measured.Promotions * c.secondsPerReveal;
        float untimed = c.Score(measured.Moves, measured.StagingMoves, measured.Promotions, measured.PeakStorage, types, 0);
        float timeWeight = c.WeightSum > 0 ? PercentScale * c.weightTime / c.WeightSum : 0;
        float pressure = timeWeight > 0 ? Mathf.Clamp((row.TargetScore - untimed) / timeWeight, 0, c.generationMaxTimePressure) : 0;
        float timer = required / (c.timeLow + c.timeSpan * pressure);
        timer = Mathf.Max(timer, c.generationMinTimeSlack * measured.Moves * c.secondsPerMove);
        int rounded = Mathf.Clamp(Mathf.CeilToInt(timer / c.generationTimerStep) * c.generationTimerStep, c.minTimerSeconds, c.maxTimerSeconds);

        row.Timer = rounded;
        row.MeasuredScore = c.Score(measured.Moves, measured.StagingMoves, measured.Promotions, measured.PeakStorage, types, rounded);
        row.Components = Components(c, measured, types, rounded);
        row.MinMoves = measured.Moves;
        row.PeakStorage = measured.PeakStorage;
        row.StorageSlack = measured.StorageSlack;
        row.OrderFrontRatio = measured.OrderFrontRatio;
        row.TimeSlack = measured.Moves > 0 ? rounded / (measured.Moves * c.secondsPerMove) : 0;
        row.Targets = new List<int>(work.Targets);
        row.Achieved = layout.Steps.Select(step => step.Lower).ToList();
        row.Layouts = work.Layouts.Count;
        bool fewer = work.Layouts.Count < c.layoutVariantCount;
        bool everyLayout = work.Layouts.All(l => l.Steps.Select((step, k) => step.Within(work.Targets[k], work.Tolerance)).All(ok => ok));
        var deviations = new List<string>();
        if (!work.Targets.SequenceEqual(row.Formula)) deviations.Add(T.BatchLowered(string.Join("/", row.Formula)));
        if (work.Tolerance > c.generationTolerance) deviations.Add(T.BatchWidened(work.Tolerance));
        if (route.Outcome != LevelSolver.Status.SOLVABLE) deviations.Add(T.BatchRouteUnknown);
        if (!everyLayout) deviations.Add(T.BatchLayoutOutside);
        if (measured.StorageSlack < 1) deviations.Add(T.BatchStorageTight);
        if (Math.Abs(row.MeasuredScore - row.TargetScore) > c.difficultyTolerance) deviations.Add(T.BatchScoreOff(row.MeasuredScore - row.TargetScore));
        row.State = deviations.Count == 0 && !fewer ? State.Met : State.Deviated;
        // A note from the plan (a steep rise) is kept in front of what the generation found.
        if (!string.IsNullOrEmpty(row.Note)) deviations.Insert(0, row.Note);
        row.Note = string.Join("; ", deviations);
    }

    // Each part of the score, as the difference it makes on its own (the formula itself stays in the config).
    private static string Components(LevelGenerationConfig c, LevelStepAnalysis.Diagnostics d, int types, int timer)
    {
        float baseline = c.Score(d.Moves, 0, 0, 0, 1, 0);
        float staging = c.Score(d.Moves, d.StagingMoves, 0, 0, 1, 0) - baseline;
        float reveal = c.Score(d.Moves, 0, d.Promotions, 0, 1, 0) - baseline;
        float storage = c.Score(d.Moves, 0, 0, d.PeakStorage, 1, 0) - baseline;
        float variety = c.Score(d.Moves, 0, 0, 0, types, 0) - baseline;
        float time = c.Score(d.Moves, d.StagingMoves, d.Promotions, d.PeakStorage, types, timer) - c.Score(d.Moves, d.StagingMoves, d.Promotions, d.PeakStorage, types, 0);
        return T.BatchComponents(baseline, staging, reveal, storage, variety, time);
    }

    // Main thread: write the chosen shelf, Orders, Timer, targets and layouts to the level asset.
    private static void Finish(Work work, Exception error)
    {
        var row = work.Row;
        try
        {
            if (error != null) { row.State = State.Failed; row.Note = error.Message; Debug.LogException(error); return; }
            if (work.Layouts == null) return;
            var profile = config.ProfileFor(work.Level);
            var shell = work.Shells[work.Chosen];
            shell.timerSeconds = row.Timer;
            shell.purpose = profile.purpose;
            shell.stage = profile.stage;
            shell.targetDifficulty = profile.targetDifficulty;
            shell.randomizePlacement = true;
            LevelAutoFit.Apply(shell, new LevelAutoFit.Outcome { Layouts = work.Layouts, Targets = work.Targets, Tolerance = work.Tolerance });
            var asset = LevelAssetStore.LoadOrCreate(work.Level);
            shell.hideFlags = HideFlags.None;
            LevelAssetStore.Save(shell, asset);
            if (row.State == State.Met || row.State == State.Deviated)
            {
                var met = new HashSet<int>(SessionState.GetIntArray(MetKey, Array.Empty<int>())) { work.Level };
                SessionState.SetIntArray(MetKey, met.ToArray());
            }
        }
        finally
        {
            foreach (var shell in work.Shells) if (shell) UnityEngine.Object.DestroyImmediate(shell);
            Debug.Log(T.BatchRowLog(Line(row)));
            Export();
            Report(null);
        }
    }

    private static void End()
    {
        EditorApplication.update -= Tick;
        if (current != null) foreach (var shell in current.Shells) if (shell) UnityEngine.Object.DestroyImmediate(shell);
        current = null;
        task = null;
        queue = null;
        cancel?.Dispose();
        cancel = null;
        AssetDatabase.SaveAssets();
        Collect();
        Export();
        Progress = 1;
        string summary = T.BatchDone(Rows.Count(r => r.State == State.Met), Rows.Count(r => r.State == State.Deviated),
            Rows.Count(r => r.State == State.Failed), Rows.Count(r => r.State == State.Skipped), stopReason);
        Debug.Log(summary + "\n" + Table());
        Report(summary);
    }

    // Collects memory and reports it; returns a reason to stop when the editor is out of room.
    private static string Collect()
    {
        GC.Collect();
        Resources.UnloadUnusedAssets();
        long mono = Profiler.GetMonoUsedSizeLong() / Megabyte, heap = Profiler.GetMonoHeapSizeLong() / Megabyte;
        long free = SystemDriveFreeMb();
        Debug.Log(T.BatchMemory(mono, heap, free));
        if (free >= 0 && free < StopBelowSystemFreeMb) return T.BatchDiskStop(free);
        if (heap > StopAboveMonoMb) return T.BatchMonoStop(heap);
        return null;
    }

    private static long SystemDriveFreeMb()
    {
        try { return new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)).AvailableFreeSpace / Megabyte; }
        catch (Exception) { return -1; }
    }

    private static void Report(string text)
    {
        if (text != null) ProgressText = text;
        Changed?.Invoke();
    }

    // ---------------------------------------------------------------- output

    internal static string RoleName(Role role) => T.BatchRoles[(int)role];
    internal static string StateName(State state) => T.BatchStates[(int)state];

    private static string Line(Row r) =>
        $"L{r.Level} | {RoleName(r.Role)} | {r.TargetScore:0.0} / {r.MeasuredScore:0.0} | {string.Join("/", r.Targets)} / {string.Join("/", r.Achieved)} | " +
        $"{r.Layouts} | {r.Timer}s | {r.TimeSlack:0.00} | {r.Seconds:0}s | {StateName(r.State)} | {r.Note}";

    private static string Table() => string.Join("\n", Rows.Select(Line));

    internal static string Export()
    {
        if (Rows.Count == 0) return null;
        var csv = new StringBuilder(T.BatchCsvHeader + "\n");
        var invariant = System.Globalization.CultureInfo.InvariantCulture;
        foreach (var r in Rows)
            csv.Append(string.Join(",", new[]
            {
                r.Level.ToString(), RoleName(r.Role), r.TargetScore.ToString("0.0", invariant), r.MeasuredScore.ToString("0.0", invariant),
                Quote(r.Components), Quote(string.Join("/", r.Formula)), Quote(string.Join("/", r.Targets)), Quote(string.Join("/", r.Achieved)),
                r.Orders.ToString(), r.Types.ToString(), r.Items.ToString(), Quote(r.Shape), r.Layouts.ToString(), r.Timer.ToString(),
                r.TimeSlack.ToString("0.00", invariant), r.MinMoves.ToString(), r.PeakStorage.ToString(), r.StorageSlack.ToString(),
                r.OrderFrontRatio.ToString("0.00", invariant), r.Seconds.ToString("0", invariant), StateName(r.State), Quote(r.Note)
            })).Append('\n');
        string folder = ExportFolder;
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, ExportFile);
        File.WriteAllText(path, csv.ToString(), new UTF8Encoding(true));
        return path;
    }

    private static string Quote(string text) => "\"" + (text ?? string.Empty).Replace("\"", "\"\"") + "\"";
}
