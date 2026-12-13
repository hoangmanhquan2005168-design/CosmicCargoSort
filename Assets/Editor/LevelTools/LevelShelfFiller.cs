using System;
using System.Collections.Generic;

/// <summary>
/// Fills and reshuffles a shelf for the Level Editor without the solver. Items come from the Orders
/// (three per match). A few lanes stay empty, gathered into whole Cells: a move drops an item into an
/// empty front slot, so a shelf with every lane filled has no first move. The other lanes' sizes are
/// drawn within a per-lane minimum and maximum, then the item types are dealt at random. Reshuffling keeps every lane's size and the item multiset and only
/// swaps positions; it can keep the first wave's items off the front layer. Lanes stay packed from the
/// front, as the game requires: the last element of a lane list is its front item (layer 1).
/// </summary>
internal static class LevelShelfFiller
{
    internal const int Width = ShelfLimits.LanesPerCell;
    internal const int MatchSize = ShelfLimits.LanesPerCell;
    // Deepest lane the game supports for production levels.
    internal const int MaxLayers = ShelfLimits.FirstTenMaxDepth;
    // Passes that swap front items away from ready triples (a warning in LevelAudit).
    private const int TripleBreakPasses = 8;

    internal enum Problem { None, NoOrders, NoCells, NoFreeLane, ShelfTooSmall, LayersAboveRule, MinAboveMax, MaxAboveLayers, MinTooHigh, MaxTooLow }
    internal enum WaveError { None, Count, NotNumber, Negative }

    /// <summary>Whether a fill can be done, with the lane limits it uses.</summary>
    internal sealed class Plan
    {
        public Problem Problem;
        // Lanes: every active lane; Free of them stay empty and the limits apply to the rest.
        public int Items, Lanes, Free, Min, Max, LayerCap;
        public int Filled => Math.Max(0, Lanes - Free);
        public bool Ok => Problem == Problem.None;
        public float Mean => Filled > 0 ? (float)Items / Filled : 0f;
    }

    /// <summary>A lane whose item count is outside the limits.</summary>
    internal readonly struct LaneIssue
    {
        public readonly int Row, Column, Lane, Count;
        public LaneIssue(int row, int column, int lane, int count) { Row = row; Column = column; Lane = lane; Count = count; }
    }

    /// <summary>Cheap checks of a level, without the solver.</summary>
    internal sealed class Health
    {
        public int Items, Demanded, Lanes, Capacity, Deepest, FreeLanes;
        public readonly List<ItemType> NotTriple = new List<ItemType>();
        // Types the shelf holds too few or too many of for its Orders.
        public List<LevelItemBalance.Difference> Differences = new List<LevelItemBalance.Difference>();
        public readonly List<LaneIssue> OutsideLanes = new List<LaneIssue>();
        public bool ShelfTooSmall => Demanded > Capacity;
        public bool LayersAboveRule => Deepest > MaxLayers;
        // Every lane holds an item: the front layer is full and no first move exists.
        public bool NoFreeLane => Items > 0 && FreeLanes == 0;
        public bool Clean => !ShelfTooSmall && !LayersAboveRule && !NoFreeLane && Differences.Count == 0 && NotTriple.Count == 0 && OutsideLanes.Count == 0;
    }

    // ---------------------------------------------------------------- counts and limits

    /// <summary>Items each type needs: three per match, summed over the Orders.</summary>
    public static int[] Demand(IList<CargoOrder> orders)
    {
        var demand = new int[ItemTypeCatalog.Count];
        foreach (var order in orders)
            if (order?.requirements != null)
                foreach (var requirement in order.requirements)
                    if (requirement != null && ItemTypeCatalog.IsValid(requirement.type) && requirement.quantity > 0)
                        demand[(int)requirement.type] += requirement.quantity * MatchSize;
        return demand;
    }

    public static int Total(int[] counts)
    {
        int total = 0;
        foreach (int count in counts) total += count;
        return total;
    }

    public static List<CellData> ActiveCells(ShelfData shelf)
    {
        var cells = new List<CellData>();
        foreach (var row in shelf.rows)
            foreach (var cell in row.cells)
                if (cell != null && !cell.inactive) cells.Add(cell);
        return cells;
    }

    /// <summary>Balanced limits: lanes differ by at most one item.</summary>
    public static (int min, int max) Balanced(int items, int lanes) =>
        lanes <= 0 ? (0, 0) : (items / lanes, (items + lanes - 1) / lanes);

    /// <summary>
    /// Empty lanes when balancing: <paramref name="preferred"/>, fewer when the items would not fit the
    /// other lanes, never below one.
    /// </summary>
    public static int AutoFree(int items, int lanes, int cap, int preferred) =>
        Math.Max(1, Math.Min(preferred, lanes - (items + cap - 1) / Math.Max(1, cap)));

    /// <summary>
    /// Checks that <paramref name="items"/> fit the <paramref name="lanes"/> lanes left after
    /// <paramref name="free"/> empty ones, within the limits (balanced when <paramref name="auto"/>, which
    /// also lowers <paramref name="free"/> when needed) and the layer cap (<paramref name="layers"/>, 0 for
    /// the game's rule). A filled lane holds at least one item, so a minimum of 0 counts as 1 and lanes
    /// the items cannot reach stay empty: <see cref="Plan.Free"/> is the count the shelf really gets.
    /// </summary>
    public static Plan Check(int items, int lanes, bool auto, int min, int max, int layers, int free)
    {
        var plan = new Plan { Items = items, Lanes = lanes, LayerCap = layers > 0 ? layers : MaxLayers };
        plan.Free = auto ? AutoFree(items, lanes, plan.LayerCap, free) : free;
        if (items > 0 && plan.Free >= 1) plan.Free = Math.Max(plan.Free, lanes - items);
        int filled = plan.Filled;
        (plan.Min, plan.Max) = auto ? Balanced(items, filled) : (min == 0 ? 1 : min, max);
        if (items <= 0) plan.Problem = Problem.NoOrders;
        else if (lanes <= 0) plan.Problem = Problem.NoCells;
        else if (plan.Free < 1) plan.Problem = Problem.NoFreeLane;
        else if (plan.LayerCap > MaxLayers) plan.Problem = Problem.LayersAboveRule;
        else if (items > filled * plan.LayerCap) plan.Problem = Problem.ShelfTooSmall;
        else if (plan.Min < 0 || plan.Max < plan.Min) plan.Problem = Problem.MinAboveMax;
        else if (plan.Max > plan.LayerCap) plan.Problem = Problem.MaxAboveLayers;
        else if (plan.Min * filled > items) plan.Problem = Problem.MinTooHigh;
        else if (plan.Max * filled < items) plan.Problem = Problem.MaxTooLow;
        return plan;
    }

    public static Plan Check(LevelData level, bool auto, int min, int max, int layers, int free) =>
        Check(Total(Demand(level.orders)), ActiveCells(level.shelfData).Count * Width, auto, min, max, layers, free);

    // ---------------------------------------------------------------- fill

    /// <summary>
    /// Replaces every active lane of <paramref name="level"/> with items for its Orders: the empty lanes
    /// are picked a whole Cell at a time, the other lane sizes are drawn within the limits so they sum to
    /// the item count, then types are dealt at random. Nothing changes when the plan has a problem. The
    /// same seed gives the same shelf.
    /// </summary>
    public static Plan Fill(LevelData level, bool auto, int min, int max, int layers, int free, int seed)
    {
        var plan = Check(level, auto, min, max, layers, free);
        if (plan.Ok) Deal(level, plan, Demand(level.orders), seed);
        return plan;
    }

    /// <summary>Replaces the whole shelf with <paramref name="counts"/> items of each type, spread as the plan says.</summary>
    internal static void Deal(LevelData level, Plan plan, int[] counts, int seed)
    {
        var random = new Random(seed);
        foreach (var row in level.shelfData.rows)
            foreach (var cell in row.cells)
                for (int lane = 0; lane < Width; lane++) cell.GetStack(lane).items.Clear();
        var cells = ActiveCells(level.shelfData);

        // Empty lanes fill whole Cells first, so a Cell can park three items while the player sorts.
        var cellOrder = new List<int>(cells.Count);
        for (int c = 0; c < cells.Count; c++) cellOrder.Add(c);
        Shuffle(cellOrder, random);
        var empty = new HashSet<int>();
        foreach (int c in cellOrder)
            for (int lane = 0; lane < Width && empty.Count < plan.Free; lane++) empty.Add(c * Width + lane);

        var sizes = new int[plan.Lanes];
        var openings = new List<int>(plan.Filled * (plan.Max - plan.Min));
        for (int lane = 0; lane < sizes.Length; lane++)
        {
            if (empty.Contains(lane)) continue;
            sizes[lane] = plan.Min;
            // Each filled lane can take up to (max - min) more; the remainder picks those openings at random.
            for (int extra = plan.Min; extra < plan.Max; extra++) openings.Add(lane);
        }
        int remainder = plan.Items - plan.Min * plan.Filled;
        for (int i = 0; i < remainder; i++)
        {
            int pick = random.Next(i, openings.Count);
            (openings[i], openings[pick]) = (openings[pick], openings[i]);
            sizes[openings[i]]++;
        }

        var types = new List<ItemType>(plan.Items);
        for (int type = 0; type < counts.Length; type++)
            for (int i = 0; i < counts[type]; i++) types.Add((ItemType)type);
        Shuffle(types, random);

        int next = 0;
        for (int c = 0; c < cells.Count; c++)
            for (int lane = 0; lane < Width; lane++)
            {
                var items = cells[c].GetStack(lane).items;
                for (int i = 0; i < sizes[c * Width + lane]; i++) items.Add(types[next++]);
            }
        BreakReadyTriples(cells, random);
    }

    // ---------------------------------------------------------------- reshuffle

    /// <summary>
    /// Swaps item positions over the whole shelf, keeping every lane's size and the item multiset. With
    /// <paramref name="hideFirstWave"/>, items of the first wave's Orders take deeper slots first and
    /// reach the front layer only when no deeper slot is left. With too few filled Cells hiding can force
    /// three of a kind onto one Cell's front; the shelf is then dealt without hiding and this returns false.
    /// </summary>
    public static bool Reshuffle(LevelData level, bool hideFirstWave, int seed)
    {
        var random = new Random(seed);
        var cells = ActiveCells(level.shelfData);
        Swap(level, cells, hideFirstWave, random);
        if (!hideFirstWave || !cells.Exists(ReadyTriple)) return true;
        Swap(level, cells, false, random);
        return false;
    }

    private static void Swap(LevelData level, List<CellData> cells, bool hideFirstWave, Random random)
    {
        var front = new List<(List<ItemType> items, int index)>();
        var deeper = new List<(List<ItemType> items, int index)>();
        var all = new List<ItemType>();
        foreach (var cell in cells)
            for (int lane = 0; lane < Width; lane++)
            {
                var items = cell.GetStack(lane).items;
                for (int i = 0; i < items.Count; i++)
                {
                    (i == items.Count - 1 ? front : deeper).Add((items, i));
                    all.Add(items[i]);
                }
            }
        Shuffle(front, random);
        Shuffle(deeper, random);
        Shuffle(all, random);

        var hidden = hideFirstWave ? FirstWaveTypes(level.orders) : new HashSet<ItemType>();
        var first = new List<ItemType>();
        var rest = new List<ItemType>();
        foreach (var type in all) (hidden.Contains(type) ? first : rest).Add(type);
        var slots = new List<(List<ItemType> items, int index)>(deeper);
        slots.AddRange(front);
        // First-wave items take the deeper slots first; the rest fill what is left, in random order.
        var left = slots.GetRange(first.Count, slots.Count - first.Count);
        Shuffle(left, random);
        for (int i = 0; i < first.Count; i++) slots[i].items[slots[i].index] = first[i];
        for (int i = 0; i < rest.Count; i++) left[i].items[left[i].index] = rest[i];
        BreakReadyTriples(cells, random);
    }

    /// <summary>Item types of the Orders in the lowest wave.</summary>
    public static HashSet<ItemType> FirstWaveTypes(IList<CargoOrder> orders)
    {
        var types = new HashSet<ItemType>();
        var waves = EffectiveWaves(orders);
        int lowest = int.MaxValue;
        foreach (int wave in waves) lowest = Math.Min(lowest, wave);
        for (int k = 0; k < orders.Count; k++)
            if (waves[k] == lowest && orders[k]?.requirements != null)
                foreach (var requirement in orders[k].requirements) types.Add(requirement.type);
        return types;
    }

    // A Cell whose three front items match only clears after two extra moves; swap one away.
    // Swaps stay among front items, so hidden items stay hidden.
    internal static void BreakReadyTriples(List<CellData> cells, Random random)
    {
        for (int pass = 0; pass < TripleBreakPasses; pass++)
        {
            bool found = false;
            foreach (var cell in cells)
            {
                if (!ReadyTriple(cell)) continue;
                found = true;
                var mine = cell.GetStack(random.Next(Width)).items;
                var type = mine[mine.Count - 1];
                var others = new List<List<ItemType>>();
                foreach (var other in cells)
                    if (other != cell)
                        for (int lane = 0; lane < Width; lane++)
                        {
                            var items = other.GetStack(lane).items;
                            if (items.Count > 0 && items[items.Count - 1] != type) others.Add(items);
                        }
                if (others.Count == 0) continue;
                var swap = others[random.Next(others.Count)];
                (mine[mine.Count - 1], swap[swap.Count - 1]) = (swap[swap.Count - 1], mine[mine.Count - 1]);
            }
            if (!found) return;
        }
    }

    /// <summary>Whether a Cell starts with three of a kind on its front layer.</summary>
    public static bool HasReadyTriple(LevelData level) => ActiveCells(level.shelfData).Exists(ReadyTriple);

    private static bool ReadyTriple(CellData cell)
    {
        for (int lane = 0; lane < Width; lane++) if (cell.GetStack(lane).Count == 0) return false;
        var top = cell.GetStack(0).GetTop();
        return cell.GetStack(1).GetTop() == top && cell.GetStack(2).GetTop() == top;
    }

    internal static void Shuffle<TItem>(List<TItem> list, Random random)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = random.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }

    // ---------------------------------------------------------------- waves

    /// <summary>
    /// The wave of each Order. A negative wave (older levels) follows the previous Order's wave plus one,
    /// which is how the game shows Orders: one after another.
    /// </summary>
    public static int[] EffectiveWaves(IList<CargoOrder> orders)
    {
        var waves = new int[orders.Count];
        for (int k = 0; k < waves.Length; k++)
        {
            int wave = orders[k]?.wave ?? -1;
            waves[k] = wave >= 0 ? wave : k == 0 ? 0 : waves[k - 1] + 1;
        }
        return waves;
    }

    /// <summary>Waves typed as numbers separated by spaces or commas, one per Order.</summary>
    public static WaveError ParseWaves(string text, int count, out int[] waves)
    {
        waves = null;
        var parts = (text ?? string.Empty).Split(new[] { ' ', ',', ';', '\t' }, StringSplitOptions.RemoveEmptyEntries);
        var parsed = new int[parts.Length];
        for (int i = 0; i < parts.Length; i++)
        {
            if (!int.TryParse(parts[i], System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out parsed[i]))
                return WaveError.NotNumber;
            if (parsed[i] < 0) return WaveError.Negative;
        }
        if (parts.Length != count) return WaveError.Count;
        waves = parsed;
        return WaveError.None;
    }

    public static string FormatWaves(int[] waves) => string.Join(" ", waves);

    // ---------------------------------------------------------------- cheap checks

    /// <summary>An empty lane is room to move, not a lane outside the limits.</summary>
    public static bool OutsideLimits(int count, int min, int max) => count > 0 && (count < min || count > max);

    /// <summary>Item counts, capacity, deepest lane and lanes outside [min, max], without the solver.</summary>
    public static Health Inspect(LevelData level, int min, int max)
    {
        var health = new Health();
        var supply = LevelItemBalance.OnShelf(level);
        var rows = level.shelfData.rows;
        for (int r = 0; r < rows.Count; r++)
            for (int c = 0; c < rows[r].cells.Count; c++)
            {
                var cell = rows[r].cells[c];
                if (cell == null || cell.inactive) continue;
                for (int lane = 0; lane < Width; lane++)
                {
                    var items = cell.GetStack(lane).items;
                    health.Lanes++;
                    health.Deepest = Math.Max(health.Deepest, items.Count);
                    if (items.Count == 0) health.FreeLanes++;
                    if (OutsideLimits(items.Count, min, max)) health.OutsideLanes.Add(new LaneIssue(r, c, lane, items.Count));
                }
            }
        health.Capacity = health.Lanes * MaxLayers;
        health.Demanded = Total(Demand(level.orders));
        health.Differences = LevelItemBalance.Differences(level);
        for (int type = 0; type < supply.Length; type++)
        {
            health.Items += supply[type];
            if (supply[type] % MatchSize != 0) health.NotTriple.Add((ItemType)type);
        }
        return health;
    }
}
