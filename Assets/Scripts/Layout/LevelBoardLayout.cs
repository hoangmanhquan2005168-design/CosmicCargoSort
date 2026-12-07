using UnityEngine;
using System.Collections.Generic;

// Minimal compatibility between authored row data and the existing modular board.
// Does not change Cell point transforms, product capacity or stack ordering.
public static class LevelBoardLayout
{
    public static bool Configure(Transform shelf, LevelData data)
    {
        if (shelf == null || data == null || data.shelfData == null ||
            data.shelfData.rows == null || data.shelfData.rows.Count == 0)
        {
            Debug.LogError("Level board requires non-empty row data and an authored shelf template.");
            return false;
        }

        int rows = data.shelfData.rows.Count;
        int widest = 0;
        foreach (RowData row in data.shelfData.rows)
            if (row?.cells != null) widest = Mathf.Max(widest, row.cells.Count);
        if (ShelfLimits.Exceeds(rows, widest))
            // Chỉ cảnh báo: vẫn nạp nguyên dữ liệu, không cắt bớt. Level cần được chia lại trong Editor.
            Debug.LogWarning($"Level '{data.name}' có shelf {rows} hàng x {widest} cột, vượt giới hạn {ShelfLimits.MaxRows} hàng x {ShelfLimits.MaxColumns} cột. Vẫn nạp đầy đủ; cần chia lại level này.", data);
        foreach (RowData row in data.shelfData.rows)
        {
            if (row == null || row.cells == null || row.cells.Count == 0 || row.cells.Exists(cell => cell == null))
            {
                Debug.LogError("Each authored board row requires at least one valid CellData.");
                return false;
            }
            foreach (var cell in row.cells)
                for (int lane = 0; lane < 3; lane++)
                {
                    var stack = cell.GetStack(lane);
                    if (stack == null || stack.items == null || (cell.inactive && stack.Count != 0))
                    {
                        Debug.LogError("Level stacks must be defined and inactive cells must be empty.");
                        return false;
                    }
                }
        }
        if (shelf.childCount == 0)
        {
            Debug.LogError("Cannot configure a board without its authored row template.");
            return false;
        }
        foreach (Transform row in shelf)
        {
            int cells = row.GetComponentsInChildren<Cell>(true).Length;
            if (cells == 0 || row.GetComponentsInChildren<SpawnPoint>(true).Length != cells * 3)
            {
                Debug.LogError("Authored rows must retain three independent Points per Cell.");
                return false;
            }
        }
        bool resize = shelf.childCount != rows;
        if (!resize)
            for (int i = 0; i < rows; i++)
                if (shelf.GetChild(i).GetComponentsInChildren<Cell>(true).Length != data.shelfData.rows[i].cells.Count) resize = true;
        if (resize)
        {
            foreach (SpawnPoint point in shelf.GetComponentsInChildren<SpawnPoint>(true))
            {
                if (point.Count > 0 || point.GetComponentsInChildren<Item>(true).Length > 0)
                {
                    Debug.LogError("Clear spawned products before resizing a board.");
                    return false;
                }
            }
            while (shelf.childCount > rows)
            {
                GameObject excess = shelf.GetChild(shelf.childCount - 1).gameObject;
                excess.SetActive(false);
                excess.transform.SetParent(null, false);
                if (Application.isPlaying) Object.Destroy(excess);
                else Object.DestroyImmediate(excess);
            }
            Transform template = shelf.GetChild(0);
            while (shelf.childCount < rows)
            {
                GameObject row = Object.Instantiate(template.gameObject, shelf);
                row.name = "Row_" + shelf.childCount;
            }
        }
        // Grid shape changes only clone/retire empty authored Cell templates. Never scale them.
        for (int rowIndex = 0; rowIndex < rows; rowIndex++)
        {
            Transform row = shelf.GetChild(rowIndex);
            int required = data.shelfData.rows[rowIndex].cells.Count;
            var authored = new System.Collections.Generic.List<Cell>(row.GetComponentsInChildren<Cell>(true));
            while (authored.Count > required)
            {
                Cell excess = authored[authored.Count - 1]; authored.RemoveAt(authored.Count - 1);
                excess.gameObject.SetActive(false); excess.transform.SetParent(null, false);
                if (Application.isPlaying) Object.Destroy(excess.gameObject); else Object.DestroyImmediate(excess.gameObject);
            }
            while (authored.Count < required)
            {
                var clone = Object.Instantiate(authored[0].gameObject, row);
                clone.name = "Cell_" + (authored.Count + 1); authored.Add(clone.GetComponent<Cell>());
            }
            for (int col = 0; col < required; col++)
                authored[col].gameObject.SetActive(!data.shelfData.rows[rowIndex].cells[col].inactive);
        }
        foreach (Transform row in shelf)
        {
            RowLayout layout = row.GetComponent<RowLayout>();
            if (layout != null) layout.Arrange();
        }
        ShelfLayout shelfLayout = shelf.GetComponent<ShelfLayout>();
        if (shelfLayout != null) shelfLayout.Arrange();
        return true;
    }

    // Include inactive children when mapping data indexes so holes never shift the next cell.
    public static IEnumerable<(Cell cell, CellData data)> AuthoredCells(Transform shelf, LevelData level)
    {
        for (int row = 0; row < level.shelfData.rows.Count; row++)
        {
            var cells = shelf.GetChild(row).GetComponentsInChildren<Cell>(true);
            for (int col = 0; col < cells.Length; col++)
                yield return (cells[col], level.shelfData.rows[row].cells[col]);
        }
    }
}
