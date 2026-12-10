using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Shelf grid of the Level Editor (IMGUI). Shows one layer of every Cell (0 is the front, the layer
/// the player sees first), with product sprites from the item visual library or a colour fallback.
/// Click paints the brush, right click removes, dragging swaps or moves a product, and Lock mode
/// marks products that Auto-complete keeps. Lanes stay packed from the front, as the game requires:
/// a product placed behind an empty slot falls forward, and removing one pulls the deeper ones up.
/// </summary>
internal sealed class LevelEditorBoardView
{
    private const int Width = ShelfLimits.LanesPerCell;
    private const float SlotSize = 46f, SlotGap = 3f, CellPadding = 6f, CellHeader = 20f, CellFooter = 18f, CellGap = 10f;
    private const float PaletteSize = 30f, ToolbarHeight = 22f;
    private const float FallbackSaturation = .55f, FallbackValue = .85f, GoldenRatio = .618034f;
    private const float LockBorder = 3f, LockAlpha = .9f, HeaderButton = 18f;
    private static readonly Color CellColor = new Color(.18f, .18f, .2f), InactiveColor = new Color(.12f, .12f, .12f),
        EmptySlot = new Color(.28f, .28f, .3f), OutOfDepth = new Color(.15f, .15f, .16f), LockColor = new Color(1f, .75f, .1f);

    internal enum Mode { Paint, Lock }

    public int Layer;
    public Mode Tool;
    public ItemType Brush;
    // Locks by (row, column, lane, layer); editor-only, they steer Auto-complete and are not saved.
    public readonly HashSet<(int row, int column, int lane, int layer)> Locks = new HashSet<(int, int, int, int)>();
    // Extra empty layers a Cell shows beyond its products, so products can be placed deeper.
    private readonly Dictionary<(int row, int column), int> capacity = new Dictionary<(int, int), int>();
    private (int row, int column, int lane)? dragFrom;
    private readonly ItemVisualLibrary visuals;

    public LevelEditorBoardView(ItemVisualLibrary visuals) { this.visuals = visuals; }

    // ---------------------------------------------------------------- geometry

    private static float CellWidth => CellPadding * 2 + Width * SlotSize + (Width - 1) * SlotGap;
    private static float CellHeight => CellHeader + SlotSize + CellFooter + CellPadding;

    internal static int Depth(CellData cell)
    {
        int depth = 0;
        for (int lane = 0; lane < Width; lane++) depth = Math.Max(depth, cell.GetStack(lane).Count);
        return depth;
    }

    private int Capacity(int row, int column, CellData cell) =>
        Math.Max(Math.Max(1, Depth(cell)), capacity.TryGetValue((row, column), out int shown) ? shown : 0);

    internal int MaxCapacity(LevelData level)
    {
        int max = 1;
        for (int r = 0; r < level.shelfData.rows.Count; r++)
            for (int c = 0; c < level.shelfData.rows[r].cells.Count; c++)
                max = Math.Max(max, Capacity(r, c, level.shelfData.rows[r].cells[c]));
        return max;
    }

    /// <summary>Per active Cell (board order) and slot (layer-major, front first): locked or not.</summary>
    internal bool[][] LockedSlots(LevelAudit audit)
    {
        var locked = new bool[audit.Cells.Count][];
        for (int i = 0; i < locked.Length; i++)
        {
            var (row, column, data) = audit.Cells[i];
            locked[i] = new bool[Math.Max(1, Depth(data)) * Width];
            for (int slot = 0; slot < locked[i].Length; slot++)
                locked[i][slot] = Locks.Contains((row, column, slot % Width, slot / Width));
        }
        return locked;
    }

    // ---------------------------------------------------------------- drawing

    /// <summary>Draws toolbar, palette and grid; <paramref name="record"/> runs before every change.</summary>
    public void Draw(LevelData level, Action<string> record)
    {
        DrawToolbar(level);
        DrawPalette();
        var rows = level.shelfData.rows;
        for (int r = 0; r < rows.Count; r++)
        {
            GUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            for (int c = 0; c < rows[r].cells.Count; c++)
            {
                var rect = GUILayoutUtility.GetRect(CellWidth, CellHeight, GUILayout.Width(CellWidth), GUILayout.Height(CellHeight));
                DrawCell(rect, level, r, c, record);
                GUILayout.Space(CellGap);
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.Space(CellGap);
        }
        if (Event.current.type == EventType.MouseUp) dragFrom = null;
    }

    private void DrawToolbar(LevelData level)
    {
        int layers = MaxCapacity(level);
        Layer = Mathf.Clamp(Layer, 0, layers - 1);
        GUILayout.BeginHorizontal(GUILayout.Height(ToolbarHeight));
        GUILayout.Label("Layer", GUILayout.ExpandWidth(false));
        var labels = new string[layers];
        for (int i = 0; i < layers; i++) labels[i] = i == 0 ? "1 (front)" : (i + 1).ToString();
        Layer = GUILayout.Toolbar(Layer, labels);
        GUILayout.FlexibleSpace();
        Tool = (Mode)GUILayout.Toolbar((int)Tool, new[] { "Paint", "Lock" });
        if (GUILayout.Button("Clear locks", GUILayout.ExpandWidth(false))) Locks.Clear();
        GUILayout.EndHorizontal();
    }

    private void DrawPalette()
    {
        GUILayout.BeginHorizontal();
        foreach (var type in ItemTypeCatalog.All)
        {
            var rect = GUILayoutUtility.GetRect(PaletteSize, PaletteSize, GUILayout.Width(PaletteSize), GUILayout.Height(PaletteSize));
            DrawProduct(rect, type);
            if (type == Brush) DrawBorder(rect, Color.white, LockBorder);
            GUI.Label(rect, new GUIContent(string.Empty, type.ToString()));
            if (Event.current.type == EventType.MouseDown && rect.Contains(Event.current.mousePosition))
            {
                Brush = type;
                Tool = Mode.Paint;
                Event.current.Use();
            }
        }
        GUILayout.FlexibleSpace();
        GUILayout.EndHorizontal();
        GUILayout.Label($"Brush: {Brush}", EditorStyles.miniLabel);
    }

    private void DrawCell(Rect rect, LevelData level, int row, int column, Action<string> record)
    {
        var cell = level.shelfData.rows[row].cells[column];
        EditorGUI.DrawRect(rect, cell.inactive ? InactiveColor : CellColor);
        var header = new Rect(rect.x + CellPadding, rect.y + 1, rect.width - CellPadding * 2, CellHeader - 2);
        int depth = Depth(cell), shown = Capacity(row, column, cell), products = 0;
        for (int lane = 0; lane < Width; lane++) products += cell.GetStack(lane).Count;
        const float button = HeaderButton;
        bool active = GUI.Toggle(new Rect(header.x, header.y, button, button), !cell.inactive, new GUIContent(string.Empty, "Active Cell"));
        bool inactive = !active;
        if (inactive != cell.inactive)
        {
            if (inactive && products > 0)
                EditorUtility.DisplayDialog("Level Editor", "Empty the Cell before making it inactive.", "OK");
            else { record("Toggle Cell"); cell.inactive = inactive; }
        }
        GUI.Label(new Rect(header.x + button, header.y, header.width - button * 5, button), $"R{row + 1}C{column + 1}", EditorStyles.miniBoldLabel);
        if (!cell.inactive)
        {
            float x = header.xMax - button * 4;
            if (GUI.Button(new Rect(x, header.y, button, button), new GUIContent("-", "Remove the back layer (its products too)"))) RemoveLayer(row, column, cell, record);
            if (GUI.Button(new Rect(x + button, header.y, button, button), new GUIContent("+", "Show one more layer"))) capacity[(row, column)] = shown + 1;
            if (GUI.Button(new Rect(x + button * 2, header.y, button, button), new GUIContent("L", "Fill this layer with the brush"))) FillLayer(cell, record);
            if (GUI.Button(new Rect(x + button * 3, header.y, button, button), new GUIContent("K", "Lock or unlock every product of this Cell"))) ToggleCellLock(row, column, cell);
        }

        for (int lane = 0; lane < Width; lane++)
        {
            var slot = new Rect(rect.x + CellPadding + lane * (SlotSize + SlotGap), rect.y + CellHeader, SlotSize, SlotSize);
            DrawSlot(slot, level, row, column, lane, cell, shown, record);
        }
        var footer = new Rect(rect.x + CellPadding, rect.y + CellHeader + SlotSize, rect.width - CellPadding * 2, CellFooter);
        if (!cell.inactive)
        {
            GUI.Label(new Rect(footer.x, footer.y, footer.width - button * Width, footer.height), $"{depth} layer(s), {products}", EditorStyles.miniLabel);
            for (int lane = 0; lane < Width; lane++)
            {
                var fill = new Rect(footer.xMax - (Width - lane) * button, footer.y, button, button - 2);
                if (GUI.Button(fill, new GUIContent("v", $"Fill lane {lane + 1} on every shown layer"))) FillLane(cell, lane, shown, record);
            }
        }
    }

    private void DrawSlot(Rect rect, LevelData level, int row, int column, int lane, CellData cell, int shown, Action<string> record)
    {
        if (cell.inactive) return;
        var items = cell.GetStack(lane).items;
        bool inDepth = Layer < shown;
        bool occupied = Layer < items.Count;
        EditorGUI.DrawRect(rect, inDepth ? EmptySlot : OutOfDepth);
        if (occupied) DrawProduct(rect, items[items.Count - 1 - Layer]);
        if (occupied && Locks.Contains((row, column, lane, Layer)))
            DrawBorder(rect, new Color(LockColor.r, LockColor.g, LockColor.b, LockAlpha), LockBorder);
        if (occupied) GUI.Label(rect, new GUIContent(string.Empty, items[items.Count - 1 - Layer].ToString()));
        if (!inDepth) return;

        var e = Event.current;
        if (!rect.Contains(e.mousePosition)) return;
        if (e.type == EventType.MouseDown && e.button == 0)
        {
            if (Tool == Mode.Lock)
            {
                if (occupied && !Locks.Remove((row, column, lane, Layer))) Locks.Add((row, column, lane, Layer));
            }
            else if (occupied) dragFrom = (row, column, lane);
            else Place(level, row, column, lane, Brush, record, "Paint product");
            e.Use();
        }
        else if (e.type == EventType.MouseUp && e.button == 0 && Tool == Mode.Paint && occupied && dragFrom == (row, column, lane))
        {
            // A click without a drag repaints the product.
            record("Paint product");
            items[items.Count - 1 - Layer] = Brush;
            dragFrom = null;
            e.Use();
        }
        else if (e.type == EventType.MouseUp && e.button == 0 && dragFrom.HasValue && dragFrom != (row, column, lane))
        {
            Drop(level, dragFrom.Value, (row, column, lane), record);
            dragFrom = null;
            e.Use();
        }
        else if (e.type == EventType.MouseDown && e.button == 1 && occupied)
        {
            record("Remove product");
            items.RemoveAt(items.Count - 1 - Layer);
            ShiftLocks(row, column, lane, Layer);
            e.Use();
        }
    }

    // ---------------------------------------------------------------- edits

    private void Place(LevelData level, int row, int column, int lane, ItemType type, Action<string> record, string action)
    {
        var items = level.shelfData.rows[row].cells[column].GetStack(lane).items;
        record(action);
        // Index 0 is the back of a lane; a product behind an empty slot falls forward to the back.
        if (Layer < items.Count) items[items.Count - 1 - Layer] = type;
        else items.Insert(0, type);
    }

    private void Drop(LevelData level, (int row, int column, int lane) from, (int row, int column, int lane) to, Action<string> record)
    {
        var source = level.shelfData.rows[from.row].cells[from.column].GetStack(from.lane).items;
        var target = level.shelfData.rows[to.row].cells[to.column].GetStack(to.lane).items;
        if (Layer >= source.Count) return;
        int sourceIndex = source.Count - 1 - Layer;
        record("Move product");
        if (Layer < target.Count)
        {
            int targetIndex = target.Count - 1 - Layer;
            (source[sourceIndex], target[targetIndex]) = (target[targetIndex], source[sourceIndex]);
            return;
        }
        var type = source[sourceIndex];
        source.RemoveAt(sourceIndex);
        ShiftLocks(from.row, from.column, from.lane, Layer);
        target.Insert(0, type);
    }

    private void RemoveLayer(int row, int column, CellData cell, Action<string> record)
    {
        int shown = Capacity(row, column, cell);
        if (shown <= 1) return;
        int keep = shown - 1;
        capacity[(row, column)] = keep;
        if (Depth(cell) <= keep) return;
        record("Remove layer");
        for (int lane = 0; lane < Width; lane++)
        {
            var items = cell.GetStack(lane).items;
            while (items.Count > keep) items.RemoveAt(0);
            Locks.Remove((row, column, lane, keep));
        }
    }

    private void FillLayer(CellData cell, Action<string> record)
    {
        record("Fill layer");
        for (int lane = 0; lane < Width; lane++)
        {
            var items = cell.GetStack(lane).items;
            if (Layer < items.Count) items[items.Count - 1 - Layer] = Brush;
            else while (items.Count <= Layer) items.Insert(0, Brush);
        }
    }

    private void FillLane(CellData cell, int lane, int shown, Action<string> record)
    {
        record("Fill lane");
        var items = cell.GetStack(lane).items;
        items.Clear();
        for (int i = 0; i < shown; i++) items.Add(Brush);
    }

    private void ToggleCellLock(int row, int column, CellData cell)
    {
        bool any = false;
        foreach (var key in Locks) if (key.row == row && key.column == column) { any = true; break; }
        Locks.RemoveWhere(key => key.row == row && key.column == column);
        if (any) return;
        for (int lane = 0; lane < Width; lane++)
            for (int layer = 0; layer < cell.GetStack(lane).Count; layer++) Locks.Add((row, column, lane, layer));
    }

    // Removing a product pulls the deeper ones forward; their locks move with them.
    private void ShiftLocks(int row, int column, int lane, int removedLayer)
    {
        Locks.Remove((row, column, lane, removedLayer));
        var moved = new List<(int, int, int, int)>();
        Locks.RemoveWhere(key =>
        {
            if (key.row != row || key.column != column || key.lane != lane || key.layer <= removedLayer) return false;
            moved.Add((row, column, lane, key.layer - 1));
            return true;
        });
        foreach (var key in moved) Locks.Add(key);
    }

    // ---------------------------------------------------------------- products

    private void DrawProduct(Rect rect, ItemType type)
    {
        var sprite = visuals ? visuals.Find(type)?.sprite : null;
        if (sprite && sprite.texture)
        {
            var texture = sprite.texture;
            var source = sprite.textureRect;
            var uv = new Rect(source.x / texture.width, source.y / texture.height, source.width / texture.width, source.height / texture.height);
            float aspect = source.width / source.height;
            var fit = aspect > 1 ? new Rect(rect.x, rect.center.y - rect.width / aspect / 2, rect.width, rect.width / aspect)
                                 : new Rect(rect.center.x - rect.height * aspect / 2, rect.y, rect.height * aspect, rect.height);
            GUI.DrawTextureWithTexCoords(fit, texture, uv);
            return;
        }
        var color = Color.HSVToRGB((int)type * GoldenRatio % 1f, FallbackSaturation, FallbackValue);
        EditorGUI.DrawRect(rect, color);
        GUI.Label(rect, ItemTypeCatalog.Encode(type).ToString(), EditorStyles.centeredGreyMiniLabel);
    }

    private static void DrawBorder(Rect rect, Color color, float thickness)
    {
        EditorGUI.DrawRect(new Rect(rect.x, rect.y, rect.width, thickness), color);
        EditorGUI.DrawRect(new Rect(rect.x, rect.yMax - thickness, rect.width, thickness), color);
        EditorGUI.DrawRect(new Rect(rect.x, rect.y, thickness, rect.height), color);
        EditorGUI.DrawRect(new Rect(rect.xMax - thickness, rect.y, thickness, rect.height), color);
    }
}
