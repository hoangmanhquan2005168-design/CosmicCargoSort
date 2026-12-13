using System;
using System.Collections.Generic;

/// <summary>
/// The Level Editor's one rule about items: the shelf holds exactly three items per match its Orders ask
/// for. This is the only place that counts the shelf against the Orders, and every edit that could drop or
/// invent items goes through here: resizing the shelf deals the same items onto the new one, gathering
/// (Lấp Layer, Lấp Lane) borrows items from elsewhere on the shelf, and topping up adds what the Orders miss
/// and removes what they do not need. An edit that cannot keep the counts leaves the shelf untouched.
/// </summary>
internal static class LevelItemBalance
{
    private const int Width = ShelfLimits.LanesPerCell;
    // Enum reflection allocates; the number of item types cannot change while the editor runs.
    private static readonly int Types = ItemTypeCatalog.Count;

    /// <summary>An item type whose count on the shelf differs from what the Orders need.</summary>
    internal readonly struct Difference
    {
        public readonly ItemType Type;
        public readonly int Have, Need;
        public Difference(ItemType type, int have, int need) { Type = type; Have = have; Need = need; }
    }

    /// <summary>Outcome of a resize; on a problem the shelf was not touched.</summary>
    internal sealed class ResizeResult
    {
        public LevelShelfFiller.Plan Plan;
        // False when hiding the first wave had to be skipped (see LevelShelfFiller.Reshuffle).
        public bool Hidden = true;
        // For a refusal: the smallest shelf that holds the items, and the layers its lanes need.
        public (int rows, int columns, int layers)? Smallest;
        public bool Ok => Plan.Ok;
    }

    // ---------------------------------------------------------------- counts

    /// <summary>Items each type needs: three per match, summed over the Orders.</summary>
    public static int[] Needed(LevelData level) => LevelShelfFiller.Demand(level.orders);

    /// <summary>Items of each type on the shelf. Cells switched off count too, so nothing hides from the check.</summary>
    public static int[] OnShelf(LevelData level)
    {
        var supply = new int[Types];
        foreach (var row in level.shelfData.rows)
            foreach (var cell in row.cells)
                for (int lane = 0; cell != null && lane < Width; lane++)
                    foreach (var type in cell.GetStack(lane).items)
                        if ((int)type >= 0 && (int)type < Types) supply[(int)type]++;
        return supply;
    }

    /// <summary>Every type that is short or in excess; empty when the shelf matches the Orders.</summary>
    public static List<Difference> Differences(LevelData level)
    {
        var differences = new List<Difference>();
        int[] have = OnShelf(level), need = Needed(level);
        for (int type = 0; type < Types; type++)
            if (have[type] != need[type]) differences.Add(new Difference((ItemType)type, have[type], need[type]));
        return differences;
    }

    // ---------------------------------------------------------------- resize

    /// <summary>
    /// Changes the shelf to <paramref name="rows"/> x <paramref name="columns"/> and deals the items it holds
    /// now onto the whole new shelf, as Sinh item would. The counts per type never change, even when they do
    /// not match the Orders. Cells that stay keep their on/off state. <paramref name="change"/> runs right
    /// before the first edit, and not at all when the shelf cannot hold the items.
    /// </summary>
    public static ResizeResult Resize(LevelData level, int rows, int columns, bool auto, int min, int max, int layers, int free,
        bool hideFirstWave, int seed, Action change = null)
    {
        var shelf = level.shelfData.rows;
        var counts = OnShelf(level);
        int items = LevelShelfFiller.Total(counts), lanes = 0;
        for (int r = 0; r < rows; r++)
            for (int c = 0; c < columns; c++)
                if (r >= shelf.Count || c >= shelf[r].cells.Count || !shelf[r].cells[c].inactive) lanes += Width;
        var result = new ResizeResult { Plan = Fit(items, lanes, auto, min, max, layers, free) };
        if (items > 0 && !result.Ok)
        {
            result.Smallest = SmallestShelf(items, auto, min, max, layers, free);
            return result;
        }
        change?.Invoke();
        while (shelf.Count > rows) shelf.RemoveAt(shelf.Count - 1);
        while (shelf.Count < rows) shelf.Add(new RowData());
        foreach (var row in shelf)
        {
            while (row.cells.Count > columns) row.cells.RemoveAt(row.cells.Count - 1);
            while (row.cells.Count < columns) row.cells.Add(new CellData());
        }
        if (items == 0) return result;
        LevelShelfFiller.Deal(level, result.Plan, counts, seed);
        result.Hidden = !hideFirstWave || LevelShelfFiller.Reshuffle(level, true, seed);
        return result;
    }

    /// <summary>
    /// <see cref="LevelShelfFiller.Check(int,int,bool,int,int,int,int)"/> with the empty lanes moved to the
    /// closest count the limits allow, never below one. Balancing already does that; with limits set by hand
    /// only the empty lanes give way, the minimum, maximum and layers stay as typed.
    /// </summary>
    public static LevelShelfFiller.Plan Fit(int items, int lanes, bool auto, int min, int max, int layers, int free)
    {
        if (!auto && items > 0 && max > 0)
        {
            int fewest = (items + max - 1) / max, most = items / Math.Max(1, min);
            int filled = Math.Min(Math.Max(fewest, Math.Min(lanes - free, most)), lanes - 1);
            free = lanes - filled;
        }
        return LevelShelfFiller.Check(items, lanes, auto, min, max, layers, free);
    }

    /// <summary>
    /// The shelf with the fewest Cells (all on) that holds the items within the same limits, with the layers
    /// its fullest lane needs; the squarest one among equals, taller before wider. Null when none does.
    /// </summary>
    public static (int rows, int columns, int layers)? SmallestShelf(int items, bool auto, int min, int max, int layers, int free)
    {
        (int rows, int columns, int layers)? best = null;
        int bestCells = int.MaxValue, bestSkew = int.MaxValue;
        for (int rows = ShelfLimits.MaxRows; rows >= 1; rows--)
            for (int columns = 1; columns <= ShelfLimits.MaxColumns; columns++)
            {
                int cells = rows * columns, skew = Math.Abs(rows - columns);
                if (cells > bestCells || (cells == bestCells && skew >= bestSkew)) continue;
                var plan = Fit(items, cells * Width, auto, min, max, layers, free);
                if (!plan.Ok) continue;
                best = (rows, columns, (items + plan.Filled - 1) / plan.Filled);
                (bestCells, bestSkew) = (cells, skew);
            }
        return best;
    }

    // ---------------------------------------------------------------- top up

    /// <summary>
    /// Adds the items the Orders miss and removes the ones they do not need, moving as little else as
    /// possible: surplus goes from the deepest layer first, missing items go to the back of the shortest
    /// lanes, and every lane ends within the plan's limits with the plan's empty lanes. The shelf stays
    /// untouched when the plan has a problem.
    /// </summary>
    public static LevelShelfFiller.Plan TopUp(LevelData level, bool auto, int min, int max, int layers, int free, int seed, Action change = null)
    {
        var plan = LevelShelfFiller.Check(level, auto, min, max, layers, free);
        if (!plan.Ok) return plan;
        change?.Invoke();
        var random = new Random(seed);
        var differences = Differences(level);
        // Leftovers in a Cell that is switched off never reach the player.
        foreach (var row in level.shelfData.rows)
            foreach (var cell in row.cells)
                for (int lane = 0; cell.inactive && lane < Width; lane++) cell.GetStack(lane).items.Clear();
        var lanes = new List<List<ItemType>>();
        foreach (var cell in LevelShelfFiller.ActiveCells(level.shelfData))
            for (int lane = 0; lane < Width; lane++) lanes.Add(cell.GetStack(lane).items);

        var supply = OnShelf(level);
        var bag = new List<ItemType>();
        foreach (var difference in differences)
        {
            for (int extra = supply[(int)difference.Type] - difference.Need; extra > 0; extra--) RemoveDeepest(lanes, difference.Type);
            for (int missing = difference.Need - supply[(int)difference.Type]; missing > 0; missing--) bag.Add(difference.Type);
        }

        // What is above a lane's target size joins the missing items, then lanes below theirs take from the bag.
        var sizes = TargetSizes(lanes, plan);
        for (int lane = 0; lane < lanes.Count; lane++)
            while (lanes[lane].Count > sizes[lane]) { bag.Add(lanes[lane][0]); lanes[lane].RemoveAt(0); }
        LevelShelfFiller.Shuffle(bag, random);
        for (int lane = 0; lane < lanes.Count; lane++)
            while (lanes[lane].Count < sizes[lane]) { lanes[lane].Insert(0, bag[bag.Count - 1]); bag.RemoveAt(bag.Count - 1); }
        LevelShelfFiller.BreakReadyTriples(LevelShelfFiller.ActiveCells(level.shelfData), random);
        return plan;
    }

    // The instance furthest from the front; index 0 is the back of a lane.
    private static void RemoveDeepest(List<List<ItemType>> lanes, ItemType type)
    {
        List<ItemType> best = null;
        int bestIndex = -1, bestLayer = -1;
        foreach (var items in lanes)
        {
            int index = items.IndexOf(type);
            if (index < 0 || items.Count - 1 - index <= bestLayer) continue;
            (best, bestIndex, bestLayer) = (items, index, items.Count - 1 - index);
        }
        best.RemoveAt(bestIndex);
    }

    // Lane sizes of the plan closest to the current ones.
    private static int[] TargetSizes(List<List<ItemType>> lanes, LevelShelfFiller.Plan plan)
    {
        // The emptiest lanes stay or become empty, whole Cells first among equals.
        var order = new List<int>();
        for (int lane = 0; lane < lanes.Count; lane++) order.Add(lane);
        int InCell(int lane)
        {
            int first = lane / Width * Width, total = 0;
            for (int i = 0; i < Width; i++) total += lanes[first + i].Count;
            return total;
        }
        var cellTotals = new int[lanes.Count];
        for (int lane = 0; lane < lanes.Count; lane++) cellTotals[lane] = InCell(lane);
        order.Sort((a, b) => lanes[a].Count != lanes[b].Count ? lanes[a].Count.CompareTo(lanes[b].Count) :
            cellTotals[a] != cellTotals[b] ? cellTotals[a].CompareTo(cellTotals[b]) : a.CompareTo(b));

        var sizes = new int[lanes.Count];
        var filled = order.GetRange(plan.Free, order.Count - plan.Free);
        int total = 0;
        foreach (int lane in filled) total += sizes[lane] = Math.Min(plan.Max, Math.Max(plan.Min, lanes[lane].Count));
        // The plan holds the items, so some lane can always give or take until the sizes add up.
        for (; total < plan.Items; total++) sizes[Extreme(filled, sizes, true)]++;
        for (; total > plan.Items; total--) sizes[Extreme(filled, sizes, false)]--;
        return sizes;
    }

    private static int Extreme(List<int> lanes, int[] sizes, bool smallest)
    {
        int best = lanes[0];
        foreach (int lane in lanes) if (smallest ? sizes[lane] < sizes[best] : sizes[lane] > sizes[best]) best = lane;
        return best;
    }

    // ---------------------------------------------------------------- gather

    /// <summary>
    /// Puts <paramref name="type"/> on the given <paramref name="layers"/> (0 is the front) of the given lanes
    /// with items of that type taken from elsewhere on the shelf: a filled slot swaps, an empty one takes the
    /// item. Returns how many items are missing for that; above zero nothing changed.
    /// </summary>
    public static int Gather(LevelData level, ItemType type, IReadOnlyList<List<ItemType>> targets, int firstLayer, int lastLayer, Action change)
    {
        int needed = 0;
        foreach (var items in targets)
        {
            // A lane stays packed, so reaching a layer also fills the empty ones before it.
            for (int layer = Math.Min(firstLayer, items.Count); layer <= lastLayer; layer++)
                if (layer >= items.Count || (layer >= firstLayer && items[items.Count - 1 - layer] != type)) needed++;
        }
        var donors = new List<(List<ItemType> items, int layer)>();
        foreach (var row in level.shelfData.rows)
            foreach (var cell in row.cells)
                for (int lane = 0; lane < Width; lane++)
                {
                    var items = cell.GetStack(lane).items;
                    // Taking from the wanted layers, or in front of them, would undo the gathering.
                    int from = IsTarget(targets, items) ? lastLayer + 1 : 0;
                    for (int layer = from; layer < items.Count; layer++)
                        if (items[items.Count - 1 - layer] == type) donors.Add((items, layer));
                }
        if (donors.Count < needed) return needed - donors.Count;
        if (needed == 0) return 0;
        change();
        // Deepest donors first: taking one leaves the layers in front of it where they are.
        donors.Sort((a, b) => b.layer.CompareTo(a.layer));
        int next = 0;
        foreach (var items in targets)
            for (int layer = firstLayer; layer <= lastLayer && layer < items.Count; layer++)
            {
                int index = items.Count - 1 - layer;
                if (items[index] == type) continue;
                var (donor, donorLayer) = donors[next++];
                donor[donor.Count - 1 - donorLayer] = items[index];
                items[index] = type;
            }
        foreach (var items in targets)
            while (items.Count <= lastLayer)
            {
                var (donor, donorLayer) = donors[next++];
                donor.RemoveAt(donor.Count - 1 - donorLayer);
                items.Insert(0, type);
            }
        return 0;
    }

    private static bool IsTarget(IReadOnlyList<List<ItemType>> targets, List<ItemType> items)
    {
        foreach (var target in targets) if (ReferenceEquals(target, items)) return true;
        return false;
    }
}
