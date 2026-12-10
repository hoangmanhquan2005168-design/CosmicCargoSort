using System;
using System.Collections.Generic;
using System.Text;

/// <summary>
/// Runtime side of Order step validation. The Editor stores layouts already verified by the
/// solver; a run picks one and permutes Cells and lanes. The rules treat every Cell and every
/// lane alike (LevelSolver keys states by the same symmetry), so the permutation keeps the exact
/// step counts and solvability while the positions change on every run.
/// </summary>
internal static class LevelPlacement
{
    internal const char CellSeparator = '/';

    /// <summary>Active Cells in board order, or null to keep the authored layout.</summary>
    internal static CellData[] Pick(LevelData level, int seed, out string problem)
    {
        problem = null;
        if (!level || !level.randomizePlacement || level.placementVariants == null || level.placementVariants.Count == 0)
            return null;
        if (level.placementFingerprint != Fingerprint(level))
        {
            problem = $"Level '{level.name}': verified layouts no longer match its shelf, Orders or step targets. Using the authored layout; regenerate the layouts.";
            return null;
        }

        var random = new Random(seed);
        string variant = level.placementVariants[random.Next(level.placementVariants.Count)];
        string[] encoded = variant.Split(CellSeparator);
        if (encoded.Length != CountActiveCells(level))
        {
            problem = $"Level '{level.name}': a verified layout has {encoded.Length} Cells but the shelf has {CountActiveCells(level)}. Using the authored layout.";
            return null;
        }

        var cellOrder = new int[encoded.Length];
        for (int i = 0; i < cellOrder.Length; i++) cellOrder[i] = i;
        Shuffle(cellOrder, random);
        var lanes = new int[ShelfLimits.LanesPerCell];
        var cells = new CellData[encoded.Length];
        for (int i = 0; i < encoded.Length; i++)
        {
            for (int lane = 0; lane < lanes.Length; lane++) lanes[lane] = lane;
            Shuffle(lanes, random);
            cells[cellOrder[i]] = Decode(encoded[i], lanes);
            if (cells[cellOrder[i]] == null)
            {
                problem = $"Level '{level.name}': a verified layout contains an unreadable Cell '{encoded[i]}'. Using the authored layout.";
                return null;
            }
        }
        if (!SameSupply(cells, level))
        {
            problem = $"Level '{level.name}': a verified layout changes the product supply. Using the authored layout.";
            return null;
        }
        return cells;
    }

    /// <summary>
    /// Stable digest (FNV-1a, independent of string.GetHashCode) of everything a verified layout
    /// depends on: Cell shapes, supply, Orders, step targets and tolerance.
    /// </summary>
    internal static string Fingerprint(LevelData level)
    {
        var shapes = new List<string>();
        var supply = new int[ItemTypeCatalog.Count];
        foreach (var row in level.shelfData.rows)
            foreach (var cell in row.cells)
            {
                if (cell.inactive) continue;
                var counts = new int[ShelfLimits.LanesPerCell];
                for (int lane = 0; lane < counts.Length; lane++)
                {
                    counts[lane] = cell.GetStack(lane).Count;
                    foreach (var type in cell.GetStack(lane).items)
                        if (ItemTypeCatalog.IsValid(type)) supply[(int)type]++;
                }
                Array.Sort(counts);
                shapes.Add(string.Join(",", counts));
            }
        shapes.Sort(StringComparer.Ordinal);

        var text = new StringBuilder();
        text.Append(string.Join(";", shapes)).Append('|').Append(string.Join(",", supply)).Append('|');
        foreach (var order in level.orders)
        {
            foreach (var requirement in order.requirements)
                text.Append((int)requirement.type).Append('x').Append(requirement.quantity).Append(',');
            text.Append(';');
        }
        text.Append('|').Append(string.Join(",", level.orderStepTargets)).Append('|').Append(level.orderStepTolerance);

        uint hash = 2166136261;
        foreach (char c in text.ToString())
        {
            hash ^= c;
            hash *= 16777619;
        }
        return hash.ToString("x8");
    }

    internal static int CountActiveCells(LevelData level)
    {
        int count = 0;
        foreach (var row in level.shelfData.rows)
            foreach (var cell in row.cells)
                if (!cell.inactive) count++;
        return count;
    }

    /// <summary>One encoded Cell in its stored lane order, or null if it is unreadable.</summary>
    internal static CellData Decode(string encoded)
    {
        var lanes = new int[ShelfLimits.LanesPerCell];
        for (int lane = 0; lane < lanes.Length; lane++) lanes[lane] = lane;
        return Decode(encoded, lanes);
    }

    // Layers are active-first, three lanes each; a lane holds no product behind an empty slot.
    private static CellData Decode(string encoded, int[] lanes)
    {
        int width = ShelfLimits.LanesPerCell;
        if (encoded.Length == 0 || encoded.Length % width != 0) return null;
        int depth = encoded.Length / width;
        var cell = new CellData();
        for (int lane = 0; lane < width; lane++)
        {
            var items = cell.GetStack(lanes[lane]).items;
            for (int layer = depth - 1; layer >= 0; layer--)
            {
                char value = encoded[layer * width + lane];
                if (value == LevelSolver.Empty)
                {
                    if (items.Count > 0) return null;
                    continue;
                }
                int type = ItemTypeCatalog.Decode(value);
                if (type < 0 || type >= ItemTypeCatalog.Count) return null;
                items.Add((ItemType)type);
            }
        }
        return cell;
    }

    private static bool SameSupply(CellData[] cells, LevelData level)
    {
        var balance = new int[ItemTypeCatalog.Count];
        foreach (var row in level.shelfData.rows)
            foreach (var cell in row.cells)
                if (!cell.inactive) Count(cell, balance, 1);
        foreach (var cell in cells) Count(cell, balance, -1);
        foreach (int value in balance)
            if (value != 0) return false;
        return true;
    }

    private static void Count(CellData cell, int[] balance, int sign)
    {
        for (int lane = 0; lane < ShelfLimits.LanesPerCell; lane++)
            foreach (var type in cell.GetStack(lane).items)
                if (ItemTypeCatalog.IsValid(type)) balance[(int)type] += sign;
    }

    private static void Shuffle(int[] values, Random random)
    {
        for (int i = values.Length - 1; i > 0; i--)
        {
            int j = random.Next(i + 1);
            (values[i], values[j]) = (values[j], values[i]);
        }
    }
}
