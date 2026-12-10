using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

/// <summary>
/// Level Editor logic without any UI: fits a level to per-Order step targets with
/// LevelPlacementGenerator, explains targets the shelf cannot reach (with fixes that can be applied
/// to the level), lists level warnings and safe repairs, and writes verified layouts into a level.
/// Everything except <see cref="Apply"/> and the fixes works on a LevelAudit snapshot, so it can run
/// on a background thread while the level keeps being edited.
/// </summary>
internal static class LevelAutoFit
{
    private const int Width = ShelfLimits.LanesPerCell;
    // A reference route that leaves this few Storage slots free is one misstep away from overflowing.
    private const int TightStorageSlack = 1;
    // Bound on FixAll passes; every fix removes its own warning, so a handful always suffices.
    private const int FixPasses = 8;

    internal enum Status { Met, WithinTolerance, Missed }

    internal sealed class OrderRow
    {
        public int Target, Achieved;
        public bool Exact;
        public Status Status;
        public int Difference => Achieved - Target;
    }

    internal sealed class Suggestion
    {
        public string Text;
        // Null when the change needs a designer; otherwise edits the level in place.
        public Action<LevelData> Apply;
    }

    internal sealed class Outcome
    {
        public List<LevelPlacementGenerator.Layout> Layouts = new List<LevelPlacementGenerator.Layout>();
        public List<int> Targets;
        public int Tolerance;
        public readonly List<OrderRow> Rows = new List<OrderRow>();
        // Null when the targets were met; otherwise the reason, per-Order causes and fixes.
        public string Failure;
        public List<int> Best;
        public readonly List<string> Causes = new List<string>();
        public readonly List<Suggestion> Suggestions = new List<Suggestion>();
        public bool Succeeded => Failure == null;
    }

    internal sealed class Settings
    {
        public int Seed, Variants = 1, Tolerance;
        public int Attempts = 200, ProofStates = 100000, ProofMilliseconds = 2000;
        public bool[][] Locked;
        public Action<string, float> Progress;
    }

    /// <summary>
    /// Finds <c>settings.Variants</c> distinct verified layouts meeting <paramref name="targets"/>.
    /// When the shelf cannot, the closest reachable targets are measured and turned into causes and
    /// suggestions.
    /// </summary>
    internal static Outcome Run(LevelAudit audit, IReadOnlyList<int> targets, Settings settings, CancellationToken cancellation)
    {
        var outcome = new Outcome { Targets = targets?.ToList(), Tolerance = settings.Tolerance };
        var request = new LevelPlacementGenerator.Request
        {
            Audit = audit, Targets = targets, Tolerance = settings.Tolerance, Seed = settings.Seed,
            Attempts = settings.Attempts, ProofStates = settings.ProofStates, ProofMilliseconds = settings.ProofMilliseconds,
            Locked = settings.Locked,
            Progress = found => settings.Progress?.Invoke($"Layouts {found}/{settings.Variants}", (float)found / settings.Variants)
        };
        settings.Progress?.Invoke("Generating layouts", 0);
        outcome.Layouts = LevelPlacementGenerator.GenerateVariants(request, settings.Variants, cancellation, out string failure);
        if (outcome.Layouts.Count == settings.Variants && failure == null)
        {
            FillRows(outcome, outcome.Layouts[0].Steps);
            return outcome;
        }

        outcome.Failure = failure ?? $"Only {outcome.Layouts.Count} of {settings.Variants} layouts meet the targets.";
        outcome.Layouts.Clear();
        if (audit.Errors.Count > 0 || targets == null || targets.Count != audit.Orders.Length) return outcome;
        settings.Progress?.Invoke("Measuring the closest reachable targets", 0);
        outcome.Best = LevelPlacementGenerator.FitTargets(request, settings.Variants, cancellation, out _, out _);
        Explain(audit, outcome);
        return outcome;
    }

    private static void FillRows(Outcome outcome, LevelStepAnalysis.StepRange[] steps)
    {
        outcome.Rows.Clear();
        for (int k = 0; k < outcome.Targets.Count; k++)
            outcome.Rows.Add(Row(outcome.Targets[k], steps[k].Lower, steps[k].Exact, outcome.Tolerance));
    }

    internal static OrderRow Row(int target, int achieved, bool exact, int tolerance)
    {
        var status = exact && achieved == target ? Status.Met
            : exact && Math.Abs(achieved - target) <= tolerance ? Status.WithinTolerance : Status.Missed;
        return new OrderRow { Target = target, Achieved = achieved, Exact = exact, Status = status };
    }

    // ---------------------------------------------------------------- unreachable targets

    private static void Explain(LevelAudit audit, Outcome outcome)
    {
        var targets = outcome.Targets;
        var best = outcome.Best;
        for (int k = 0; k < targets.Count; k++)
            outcome.Rows.Add(best != null ? Row(targets[k], best[k], true, outcome.Tolerance) : new OrderRow { Target = targets[k], Achieved = -1, Status = Status.Missed });

        bool deepen = false;
        int widest = 0;
        for (int k = 0; k < targets.Count; k++)
        {
            int reached = best?[k] ?? -1;
            if (reached >= 0 && targets[k] - reached <= outcome.Tolerance) continue;
            string label = $"Order {k + 1} (target {targets[k]}, best {(reached >= 0 ? reached.ToString() : "none")})";
            int ceiling = LevelPlacementGenerator.Ceiling(audit, k);
            int later = Products(audit, k + 1);
            int shared = SharedEarlierOrder(audit, k);
            if (audit.MaximumDepth <= 1)
            {
                outcome.Causes.Add($"{label}: the shelf has one layer, so no product of any Order is ever covered.");
                deepen = true;
            }
            else if (targets[k] > ceiling)
            {
                outcome.Causes.Add($"{label}: above the {audit.MaximumDepth}-layer shelf's ceiling of {ceiling}.");
                deepen = true;
            }
            else if (later < targets[k])
                outcome.Causes.Add($"{label}: only {later} products of later Orders are left to bury it, so mostly its own products can cover it.");
            else if (shared >= 0)
            {
                outcome.Causes.Add($"{label}: it shares {SharedType(audit, shared, k)} with Order {shared + 1}, so the earlier Order keeps finding shortcuts through its products.");
                int a = k - 1;
                outcome.Suggestions.Add(new Suggestion
                {
                    Text = $"Swap Order {a + 1} and Order {a + 2} (with their targets).",
                    Apply = level => SwapOrders(level, a)
                });
            }
            else
            {
                outcome.Causes.Add($"{label}: too few products sit deep enough on this shelf at that point of the level.");
                deepen = true;
            }
            if (reached >= 0)
            {
                int order = k, value = reached;
                outcome.Suggestions.Add(new Suggestion
                {
                    Text = $"Lower Order {k + 1}'s target from {targets[k]} to {reached}.",
                    Apply = level => SetTarget(level, order, value)
                });
                widest = Math.Max(widest, targets[k] - reached);
            }
        }
        if (deepen)
        {
            int cell = DeepeningCell(audit);
            if (cell >= 0)
            {
                var (row, column, _) = audit.Cells[cell];
                outcome.Suggestions.Add(new Suggestion
                {
                    Text = $"Add a layer to Cell row {row + 1}, column {column + 1} (moves {Width} back products from the emptiest Cells behind it). " +
                           $"A full layer opens only after all {Width} of its products are cleared, so it adds steps in groups of up to {Width}.",
                    Apply = level => AddLayer(level, row, column)
                });
            }
            else outcome.Suggestions.Add(new Suggestion { Text = $"Every Cell is at the {ShelfLimits.FirstTenMaxDepth}-layer limit: add Cells or products to bury more." });
        }
        if (widest > outcome.Tolerance)
        {
            int tolerance = widest;
            outcome.Suggestions.Add(new Suggestion { Text = $"Raise the tolerance to {tolerance}.", Apply = level => level.orderStepTolerance = tolerance });
        }
    }

    // Products demanded by Orders from `first` on (each match is a triple).
    private static int Products(LevelAudit audit, int first)
    {
        int count = 0;
        for (int k = first; k < audit.Orders.Length; k++) count += audit.Orders[k].Sum() * Width;
        return count;
    }

    private static int SharedEarlierOrder(LevelAudit audit, int order)
    {
        for (int k = order - 1; k >= 0; k--)
            for (int type = 0; type < audit.Orders[order].Length; type++)
                if (audit.Orders[order][type] > 0 && audit.Orders[k][type] > 0) return k;
        return -1;
    }

    private static string SharedType(LevelAudit audit, int a, int b)
    {
        for (int type = 0; type < audit.Orders[a].Length; type++)
            if (audit.Orders[a][type] > 0 && audit.Orders[b][type] > 0) return ((ItemType)type).ToString();
        return string.Empty;
    }

    // The fullest Cell below the depth limit gets the extra layer.
    private static int DeepeningCell(LevelAudit audit)
    {
        int best = -1, bestCount = -1;
        for (int c = 0; c < audit.Cells.Count; c++)
        {
            var data = audit.Cells[c].data;
            int depth = 0, count = 0;
            for (int lane = 0; lane < Width; lane++)
            {
                depth = Math.Max(depth, data.GetStack(lane).Count);
                count += data.GetStack(lane).Count;
            }
            if (depth < ShelfLimits.FirstTenMaxDepth && count > bestCount) { best = c; bestCount = count; }
        }
        return best;
    }

    // ---------------------------------------------------------------- level edits

    internal static void SetTarget(LevelData level, int order, int value)
    {
        Resize(level.orderStepTargets, level.orders.Count);
        level.orderStepTargets[order] = Math.Max(0, value);
    }

    internal static void SwapOrders(LevelData level, int first)
    {
        (level.orders[first], level.orders[first + 1]) = (level.orders[first + 1], level.orders[first]);
        if (level.orderStepTargets.Count > first + 1)
            (level.orderStepTargets[first], level.orderStepTargets[first + 1]) = (level.orderStepTargets[first + 1], level.orderStepTargets[first]);
    }

    /// <summary>
    /// Deepens one Cell by a layer without changing the supply: the back products of the emptiest
    /// other Cells move behind each of its lanes. False when no other Cell has products to give.
    /// </summary>
    internal static bool AddLayer(LevelData level, int row, int column)
    {
        var target = level.shelfData.rows[row].cells[column];
        var donors = new List<CellData>();
        foreach (var r in level.shelfData.rows)
            foreach (var cell in r.cells)
                if (!cell.inactive && cell != target) donors.Add(cell);
        donors.Sort((a, b) => Count(a).CompareTo(Count(b)));
        var taken = new List<(List<ItemType> lane, ItemType type)>(Width);
        foreach (var donor in donors)
        {
            // Back products first: index 0 is the deepest product of a lane.
            for (int depth = Depth(donor); depth > 0 && taken.Count < Width; depth--)
                for (int lane = 0; lane < Width && taken.Count < Width; lane++)
                {
                    var items = donor.GetStack(lane).items;
                    if (items.Count != depth) continue;
                    taken.Add((items, items[0]));
                    items.RemoveAt(0);
                }
            if (taken.Count == Width) break;
        }
        if (taken.Count < Width)
        {
            for (int i = taken.Count - 1; i >= 0; i--) taken[i].lane.Insert(0, taken[i].type);
            return false;
        }
        for (int lane = 0; lane < Width; lane++) target.GetStack(lane).items.Insert(0, taken[lane].type);
        return true;
    }

    private static int Count(CellData cell)
    {
        int count = 0;
        for (int lane = 0; lane < Width; lane++) count += cell.GetStack(lane).Count;
        return count;
    }

    private static int Depth(CellData cell)
    {
        int depth = 0;
        for (int lane = 0; lane < Width; lane++) depth = Math.Max(depth, cell.GetStack(lane).Count);
        return depth;
    }

    private static void Resize(List<int> values, int count)
    {
        while (values.Count < count) values.Add(0);
        if (values.Count > count) values.RemoveRange(count, values.Count - count);
    }

    /// <summary>
    /// Writes a fit into the level: the first layout becomes the authored shelf (so the level plays
    /// it with randomisation off), and every layout is stored as a verified variant.
    /// </summary>
    internal static void Apply(LevelData level, Outcome outcome)
    {
        if (!outcome.Succeeded || outcome.Layouts.Count == 0) throw new InvalidOperationException("Only a successful fit can be applied.");
        var cells = outcome.Layouts[0].Cells;
        int active = 0;
        foreach (var row in level.shelfData.rows)
            for (int c = 0; c < row.cells.Count; c++)
                if (!row.cells[c].inactive) row.cells[c] = LevelPlacement.Decode(cells[active++]);
        level.orderStepTargets = new List<int>(outcome.Targets);
        level.orderStepTolerance = outcome.Tolerance;
        level.placementVariants = outcome.Layouts.Select(layout => layout.Encoded).ToList();
        level.placementFingerprint = LevelPlacement.Fingerprint(level);
    }

    // ---------------------------------------------------------------- targets from the formula

    /// <summary>Formula targets per Order, and the shelf's ceiling for each.</summary>
    internal static (List<int> targets, List<int> ceilings) FormulaTargets(LevelAudit audit, int levelNumber, LevelGenerationConfig config)
    {
        var targets = config.OrderStepTargets(levelNumber, audit.Orders.Select(order => order.Sum()).ToList());
        var ceilings = Enumerable.Range(0, audit.Orders.Length).Select(k => LevelPlacementGenerator.Ceiling(audit, k)).ToList();
        return (targets, ceilings);
    }

    // ---------------------------------------------------------------- warnings and safe fixes

    internal sealed class Warning
    {
        public string Text;
        public Action<LevelData> Fix;
    }

    /// <summary>Audit errors and warnings plus the Order step checks; safe repairs carry a Fix.</summary>
    internal static List<Warning> Inspect(LevelData level, LevelAudit audit)
    {
        var list = new List<Warning>();
        var supply = new int[ItemTypeCatalog.Count];
        foreach (var (_, _, cell) in audit.Cells)
            for (int lane = 0; lane < Width; lane++)
                foreach (var type in cell.GetStack(lane).items)
                    if (ItemTypeCatalog.IsValid(type)) supply[(int)type]++;
        var demand = new int[ItemTypeCatalog.Count];
        foreach (var order in audit.Orders)
            for (int type = 0; type < order.Length; type++) demand[type] += order[type];
        var supplyIssues = new HashSet<string>();
        for (int type = 0; type < supply.Length; type++)
        {
            string name = ((ItemType)type).ToString();
            int before = list.Count;
            if (supply[type] % Width != 0) list.Add(new Warning { Text = $"{name}: {supply[type]} products is not a multiple of {Width}." });
            if (supply[type] > 0 && demand[type] == 0) list.Add(new Warning { Text = $"{name}: {supply[type]} orphan products, no Order asks for them." });
            else if (demand[type] * Width > supply[type]) list.Add(new Warning { Text = $"{name}: Orders need {demand[type] * Width} products, the shelf has {supply[type]}." });
            else if (demand[type] * Width < supply[type]) list.Add(new Warning { Text = $"{name}: {supply[type] - demand[type] * Width} products more than the Orders need." });
            if (list.Count > before) supplyIssues.Add(name + ":");
        }
        // The audit repeats the supply balance and the step-target checks below; keep its other findings.
        foreach (string finding in audit.Errors.Concat(audit.Warnings))
            if (!supplyIssues.Any(finding.StartsWith) && !StepFinding(finding)) list.Add(new Warning { Text = finding });

        var targets = level.orderStepTargets;
        if (targets.Count > 0 && targets.Count != audit.Orders.Length)
            list.Add(new Warning { Text = $"{targets.Count} step targets for {audit.Orders.Length} Orders.", Fix = l => Resize(l.orderStepTargets, l.orders.Count) });
        for (int k = 0; k < Math.Min(targets.Count, audit.Orders.Length); k++)
        {
            int order = k, ceiling = LevelPlacementGenerator.Ceiling(audit, k);
            if (targets[k] < 0)
                list.Add(new Warning { Text = $"Order {k + 1}: negative target {targets[k]}.", Fix = l => SetTarget(l, order, 0) });
            else if (targets[k] > ceiling)
                list.Add(new Warning { Text = $"Order {k + 1}: target {targets[k]} is above this {audit.MaximumDepth}-layer shelf's ceiling {ceiling}.", Fix = l => SetTarget(l, order, ceiling) });
        }
        bool hasVariants = level.placementVariants.Count > 0;
        if (targets.Count > 0 && !hasVariants)
            list.Add(new Warning { Text = "Step targets have no verified layouts yet: run Auto-fit." });
        if (hasVariants && audit.Errors.Count == 0 && level.placementFingerprint != LevelPlacement.Fingerprint(level))
            list.Add(new Warning
            {
                Text = "Verified layouts are stale (shelf, Orders or targets changed): run Auto-fit again.",
                Fix = l => { l.placementVariants.Clear(); l.placementFingerprint = string.Empty; }
            });
        return list;
    }

    private static bool StepFinding(string finding) =>
        finding.IndexOf("step target", StringComparison.OrdinalIgnoreCase) >= 0 ||
        finding.IndexOf("verified layouts", StringComparison.OrdinalIgnoreCase) >= 0;

    /// <summary>Applies every safe fix; returns how many were applied.</summary>
    internal static int FixAll(LevelData level)
    {
        int applied = 0;
        // A fix can change what the next check sees (for example resizing the targets), so re-inspect.
        for (int pass = 0; pass < FixPasses; pass++)
        {
            var fix = Inspect(level, LevelAudit.Inspect(level)).FirstOrDefault(w => w.Fix != null);
            if (fix == null) break;
            fix.Fix(level);
            applied++;
        }
        return applied;
    }

    /// <summary>Findings that need a solved route: a dead end, or a route that nearly fills the Storage.</summary>
    internal static List<string> RouteFindings(LevelSolver.Result route, LevelStepAnalysis.Diagnostics measured)
    {
        var list = new List<string>();
        if (route != null && route.Outcome == LevelSolver.Status.UNSOLVABLE)
            list.Add("Dead end: no sequence of moves clears this level. " + route.Reason);
        if (measured != null && measured.Solvable && measured.StorageSlack <= TightStorageSlack)
            list.Add($"Storage nearly overflows: the reference route peaks at {measured.PeakStorage} of {GameManager.StorageCapacity} slots.");
        return list;
    }
}
