using System;
using System.Collections.Generic;
using System.Linq;

internal sealed class LevelAudit
{
    public readonly List<string> Errors = new List<string>();
    public readonly List<string> Warnings = new List<string>();
    public readonly List<(int row, int column, CellData data)> Cells =
        new List<(int row, int column, CellData data)>();
    public int[][] Orders = Array.Empty<int[]>();
    public int Rows, Columns, ActiveCells, Items, MaximumDepth;
    public int TotalLanes => ActiveCells * ShelfLimits.LanesPerCell;
    public string Layout = "NOT ASSESSED";

    public static LevelAudit Inspect(LevelData level)
    {
        var report = new LevelAudit();
        if (!level || level.shelfData?.rows == null || level.shelfData.rows.Count == 0)
        {
            report.Errors.Add("Add at least one row.");
            return report;
        }

        if (level.levelNumber < 0) report.Errors.Add("Level number must be zero or positive.");
        if (float.IsNaN(level.timerSeconds) || float.IsInfinity(level.timerSeconds) || level.timerSeconds < 0)
            report.Errors.Add("Timer must be finite and nonnegative. Zero inherits the scene timer.");
        var supply = new int[ItemTypeCatalog.Count];
        var rows = level.shelfData.rows;
        report.Rows = rows.Count;
        for (int r = 0; r < rows.Count; r++)
        {
            var cells = rows[r]?.cells;
            if (cells == null || cells.Count == 0)
            {
                report.Errors.Add($"Row {r + 1} requires at least one column.");
                continue;
            }

            report.Columns = Math.Max(report.Columns, cells.Count);
            for (int c = 0; c < cells.Count; c++)
            {
                var cell = cells[c];
                string address = $"Row {r + 1}, column {c + 1}";
                if (cell == null)
                {
                    report.Errors.Add($"{address} has no CellData.");
                    continue;
                }
                if (!cell.inactive)
                {
                    report.Cells.Add((r, c, cell));
                    report.ActiveCells++;
                }
                for (int lane = 0; lane < 3; lane++)
                {
                    var items = cell.GetStack(lane)?.items;
                    if (items == null)
                    {
                        report.Errors.Add($"{address}, lane {lane + 1} has no stack.");
                        continue;
                    }
                    if (cell.inactive)
                    {
                        if (items.Count > 0) report.Errors.Add($"{address} is inactive but contains cargo.");
                        continue;
                    }
                    report.MaximumDepth = Math.Max(report.MaximumDepth, items.Count);
                    report.Items += items.Count;
                    foreach (var type in items)
                    {
                        if ((uint)type >= (uint)supply.Length) report.Errors.Add($"{address} uses unsupported product ID {(int)type}.");
                        else supply[(int)type]++;
                    }
                }
            }
        }
        if (report.Items == 0) report.Errors.Add("No playable products on the board.");
        if (report.MaximumDepth > 3) report.Warnings.Add("Depth above three needs an explicit visibility and reveal playtest.");
        var widths = rows.Where(r => r?.cells != null).Select(r => r.cells.Count).Distinct().ToArray();
        if (widths.Select(w => w % 2).Distinct().Count() > 1)
            report.Warnings.Add("Odd/even row widths use different column origins. Use same-width rows with inactive cells for aligned gaps.");
        if (ShelfLimits.Exceeds(report.Rows, report.Columns, report.ActiveCells))
        {
            report.Errors.Add($"Shelf is {report.Rows} rows x {report.Columns} columns with {report.ActiveCells} active cells; limit is {ShelfLimits.MaxRows} rows x {ShelfLimits.MaxColumns} columns and {ShelfLimits.MaxActiveCells} active cells. Split or redesign the level.");
            report.Layout = "OUTSIDE VALIDATED PORTRAIT ENVELOPE";
        }
        else if (report.Rows == ShelfLimits.MaxRows)
            report.Layout = "SHORT PORTRAIT NOT CERTIFIED";
        else if (widths.Length != 1 || report.Cells.Count != report.Rows * report.Columns)
            report.Layout = "CUSTOM SHAPE REQUIRES VIEWPORT QA";
        else
            report.Layout = "WITHIN KNOWN DIMENSIONS - CHECK IN SCENE";

        if (level.orders == null)
        {
            report.Errors.Add("Order list is missing. Use an empty list for legacy derived Orders.");
            return report;
        }
        var orders = new List<int[]>();
        if (level.orders.Count == 0)
        {
            var distinct = Enumerable.Range(0, supply.Length).Where(t => supply[t] >= 3).ToArray();
            for (int i = 0; i < distinct.Length; i += 2)
            {
                var order = new int[ItemTypeCatalog.Count];
                for (int j = i; j < Math.Min(i + 2, distinct.Length); j++)
                    order[distinct[j]] = supply[distinct[j]] / 3;
                orders.Add(order);
            }
            report.Warnings.Add("Orders use the legacy product-ID derivation. Author an explicit sequence for production levels.");
        }
        else
        {
            for (int i = 0; i < level.orders.Count; i++)
            {
                var order = new int[ItemTypeCatalog.Count];
                var requirements = level.orders[i]?.requirements;
                if (requirements != null)
                    foreach (var req in requirements)
                    {
                        if (req == null || (uint)req.type >= (uint)order.Length || req.quantity < 1)
                        {
                            report.Errors.Add($"Order {i + 1} contains an invalid requirement.");
                            continue;
                        }
                        int type = (int)req.type;
                        if (order[type] > 0) report.Warnings.Add($"Order {i + 1} merges repeated {req.type} requirements.");
                        if ((long)order[type] + req.quantity > int.MaxValue)
                            report.Errors.Add($"Order {i + 1} quantity overflows.");
                        else
                            order[type] += req.quantity;
                    }
                int types = order.Count(q => q > 0);
                if (types < 1 || types > 2) report.Errors.Add($"Order {i + 1} requires one or two distinct types.");
                orders.Add(order);
            }
        }

        if (orders.Count == 0) report.Errors.Add("No Order demand.");
        for (int type = 0; type < supply.Length; type++)
        {
            long demand = orders.Sum(order => (long)order[type]);
            if (supply[type] % 3 != 0 || supply[type] / 3 != demand)
                report.Errors.Add($"{(ItemType)type}: {supply[type]} products and {demand} requested matches cannot clear both board and Orders.");
        }
        report.Orders = orders.ToArray();
        InspectStepValidation(level, report);
        return report;
    }

    private static void InspectStepValidation(LevelData level, LevelAudit report)
    {
        foreach (var (row, column, cell) in report.Cells)
        {
            var top = new int[ShelfLimits.LanesPerCell];
            for (int lane = 0; lane < top.Length; lane++)
                top[lane] = cell.GetStack(lane).Count > 0 ? (int)cell.GetStack(lane).GetTop() : -1;
            if (CargoRules.FormsMatch(top[0], top[1], top[2]))
                report.Warnings.Add($"Row {row + 1}, column {column + 1} starts with a ready triple; it only matches after two extra moves.");
        }

        var targets = level.orderStepTargets;
        bool hasTargets = targets != null && targets.Count > 0;
        bool hasVariants = level.placementVariants != null && level.placementVariants.Count > 0;
        if (hasTargets)
        {
            if (targets.Count != report.Orders.Length)
                report.Errors.Add($"Order step targets list {targets.Count} values for {report.Orders.Length} Orders.");
            for (int i = 0; i < Math.Min(targets.Count, report.Orders.Length); i++)
                if (targets[i] < 0)
                    report.Errors.Add($"Order {i + 1} step target {targets[i]} cannot be negative.");
            if (!hasVariants)
                report.Warnings.Add("Order step targets have no verified layouts yet; the authored layout is used until layouts are generated.");
        }
        // Structural errors (null rows/cells) are reported above and would break the digest.
        if (hasVariants && report.Errors.Count == 0 && level.placementFingerprint != LevelPlacement.Fingerprint(level))
            report.Errors.Add("Verified layouts no longer match the shelf, Orders or step targets. Regenerate them.");
    }
}
