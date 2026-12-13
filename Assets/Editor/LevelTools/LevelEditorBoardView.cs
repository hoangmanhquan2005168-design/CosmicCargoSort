using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using T = LevelEditorText;

/// <summary>
/// Item palette and shelf grid of the Level Editor (UI Toolkit). Every Cell shows one layer (0 is
/// the front, the layer the player sees first) with the deeper items peeking out behind it, item
/// sprites framed in their type colour, and dashed empty slots. In Select mode a click selects the
/// Cell; in Paint mode (on as soon as a brush is picked) a click places the brush. In both modes right
/// click removes and dragging swaps or moves an item. Lanes stay packed from the front, as the game
/// requires: an item placed behind an empty slot falls forward, and removing one pulls the deeper ones
/// up. The selected Cell is outlined, Lanes outside the item limits get a red border, and a depth
/// heatmap is optional.
/// </summary>
internal sealed class LevelEditorBoardView
{
    private const int Width = ShelfLimits.LanesPerCell;
    // Deeper layers peek out up and to the right; the .le-slot sizes in the style sheet leave room for them.
    private const int MaxPeek = 2;
    private const float PeekOffset = 6f, PeekOpacity = .45f;
    private const float DashLength = 5f, DashGap = 4f, DashWidth = 1.5f;
    private const float TypeSaturation = .6f, TypeValue = .78f, GoldenRatio = .618034f;
    // Zoom steps; the style sheet sizes slots per step (.le-zoom-0 .. .le-zoom-2).
    private static readonly float[] ZoomFactors = { .75f, 1f, 1.25f };
    internal const int DefaultZoom = 1;
    internal static int ZoomLevels => ZoomFactors.Length;
    private const float Percent = 100f;
    internal static int ZoomPercent(int zoom) => Mathf.RoundToInt(ZoomFactors[zoom] * Percent);

    internal enum Mode { Select, Paint }

    public int Layer;
    public Mode Tool;
    public ItemType Brush;
    // Extra empty layers a Cell shows beyond its items, so items can be placed deeper.
    private readonly Dictionary<(int row, int column), int> capacity = new Dictionary<(int, int), int>();
    private (int row, int column, int lane)? dragFrom;
    private readonly ItemVisualLibrary visuals;
    private readonly VisualElement swatches, catalog, catalogTiles, tools;
    private readonly ScrollView grid;
    private readonly Button catalogButton;
    private readonly Action<string> record, refuse;
    private readonly Action<ItemType> chosen;
    private readonly Action<int, int> select;
    private LevelData level;
    private bool heatmap;
    // zoom is the step on screen: the chosen step, lowered while the board would be wider than its view.
    private int zoom = DefaultZoom, chosenZoom = DefaultZoom;
    // Per step, the view width at which that step last overflowed; it is tried again only on a wider view.
    private readonly float[] overflowWidth = new float[ZoomFactors.Length];
    private IReadOnlyList<ItemType> recent = Array.Empty<ItemType>();
    private (int row, int column)? selected;
    private readonly HashSet<(int row, int column, int lane)> outside = new HashSet<(int, int, int)>();
    private string filter = string.Empty;
    private bool rebuildQueued, catalogOpen;

    /// <summary>
    /// <paramref name="record"/> runs before every change to the level, <paramref name="chosen"/> after a
    /// brush pick, <paramref name="select"/> when a Cell is clicked (-1, -1 for the empty board),
    /// <paramref name="refuse"/> with the reason when an edit would drop or invent items.
    /// </summary>
    public LevelEditorBoardView(ItemVisualLibrary visuals, VisualElement palette, VisualElement tools, ScrollView grid,
        Action<string> record, Action<ItemType> chosen, Action<int, int> select, Action<string> refuse)
    {
        this.visuals = visuals;
        this.tools = tools;
        this.grid = grid;
        this.record = record;
        this.chosen = chosen;
        this.select = select;
        this.refuse = refuse;
        var header = new VisualElement();
        header.AddToClassList("le-row");
        header.Add(Text(T.Palette, "le-card__title"));
        swatches = new VisualElement();
        swatches.AddToClassList("le-swatches");
        header.Add(swatches);
        catalogButton = Button(T.AddItemToPalette, T.AddItemToPaletteTip, () => { catalogOpen = !catalogOpen; RequestRebuild(); }, "le-button");
        header.Add(catalogButton);
        palette.Add(header);
        catalog = new VisualElement();
        catalog.AddToClassList("le-catalog");
        var search = new TextField { tooltip = T.SearchItemsTip };
        search.textEdition.placeholder = T.SearchItems;
        search.AddToClassList("le-search");
        search.RegisterValueChangedCallback(change => { filter = change.newValue; BuildPalette(); });
        catalog.Add(search);
        catalogTiles = new VisualElement();
        catalogTiles.AddToClassList("le-swatches");
        catalogTiles.AddToClassList("le-row--wrap");
        catalog.Add(catalogTiles);
        palette.Add(catalog);
        grid.contentViewport.RegisterCallback<GeometryChangedEvent>(_ => FitWidth());
        grid.contentContainer.RegisterCallback<GeometryChangedEvent>(_ => FitWidth());
        // A drag released outside any slot is dropped.
        grid.RegisterCallback<PointerUpEvent>(_ =>
        {
            if (!dragFrom.HasValue) return;
            dragFrom = null;
            RequestRebuild();
        });
        // A click on the board outside every Cell clears the selection.
        grid.RegisterCallback<PointerDownEvent>(down => { if (down.button == 0) select(-1, -1); });
    }

    // ---------------------------------------------------------------- shared helpers

    internal static Label Text(string text, string className)
    {
        var label = new Label(text) { pickingMode = PickingMode.Ignore };
        label.AddToClassList(className);
        return label;
    }

    internal static Button Button(string text, string tooltip, Action click, string className)
    {
        var button = new Button(click) { text = text, tooltip = tooltip };
        button.AddToClassList(className);
        return button;
    }

    internal static Color TypeColor(ItemType type) => Color.HSVToRGB((int)type * GoldenRatio % 1f, TypeSaturation, TypeValue);

    /// <summary>An item picture framed in its type colour (a lettered colour tile without a sprite).</summary>
    internal VisualElement Icon(ItemType type)
    {
        var product = new VisualElement { pickingMode = PickingMode.Ignore };
        product.AddToClassList("le-product");
        var color = TypeColor(type);
        product.style.borderTopColor = color;
        product.style.borderRightColor = color;
        product.style.borderBottomColor = color;
        product.style.borderLeftColor = color;
        var sprite = visuals ? visuals.Find(type)?.sprite : null;
        if (sprite) product.style.backgroundImage = new StyleBackground(sprite);
        else
        {
            product.style.backgroundColor = color;
            product.Add(Text(ItemTypeCatalog.Encode(type).ToString(), "le-product__code"));
        }
        return product;
    }

    // ---------------------------------------------------------------- geometry

    internal static int Depth(CellData cell)
    {
        int depth = 0;
        for (int lane = 0; lane < Width; lane++) depth = Math.Max(depth, cell.GetStack(lane).Count);
        return depth;
    }

    private int Capacity(int row, int column, CellData cell) =>
        Math.Max(Math.Max(1, Depth(cell)), capacity.TryGetValue((row, column), out int shown) ? shown : 0);

    internal int MaxCapacity(LevelData shown)
    {
        int max = 1;
        for (int r = 0; r < shown.shelfData.rows.Count; r++)
            for (int c = 0; c < shown.shelfData.rows[r].cells.Count; c++)
                max = Math.Max(max, Capacity(r, c, shown.shelfData.rows[r].cells[c]));
        return max;
    }

    // ---------------------------------------------------------------- building

    /// <summary>
    /// Shows <paramref name="shown"/> (null clears the view) with the selected Cell outlined and the
    /// <paramref name="outsideLanes"/> (item count outside the limits) bordered in red.
    /// </summary>
    public void Show(LevelData shown, bool depthMap, int zoomStep, IReadOnlyList<ItemType> recentBrushes,
        (int row, int column)? selectedCell, IReadOnlyList<LevelShelfFiller.LaneIssue> outsideLanes)
    {
        level = shown;
        heatmap = depthMap;
        int requested = Mathf.Clamp(zoomStep, 0, ZoomLevels - 1);
        if (requested != chosenZoom) ResetFit(requested);
        recent = recentBrushes;
        selected = selectedCell;
        outside.Clear();
        if (outsideLanes != null) foreach (var lane in outsideLanes) outside.Add((lane.Row, lane.Column, lane.Lane));
        Rebuild();
    }

    /// <summary>A newly opened level starts on the front layer, in Select mode.</summary>
    public void Reset()
    {
        Layer = 0;
        Tool = Mode.Select;
        capacity.Clear();
        dragFrom = null;
        ResetFit(chosenZoom);
    }

    /// <summary>After a resize the Cells are new ones: drops their extra empty layers and any drag; zoom and mode stay.</summary>
    public void ForgetCells()
    {
        capacity.Clear();
        dragFrom = null;
    }

    /// <summary>The zoom step on screen; below the chosen one while the board would not fit its width.</summary>
    public int ShownZoom => zoom;

    /// <summary>Raised when the board steps its zoom to fit its view.</summary>
    public event Action ShownZoomChanged;

    private void ResetFit(int requested)
    {
        chosenZoom = zoom = requested;
        for (int i = 0; i < overflowWidth.Length; i++) overflowWidth[i] = 0f;
    }

    // Steps the zoom down while the widest row overflows the view, and back up when the view grows.
    private void FitWidth()
    {
        float view = grid.contentViewport.layout.width, needed = 0f;
        if (!level || grid.childCount == 0 || float.IsNaN(view) || view <= 0f) return;
        foreach (var row in grid.Children())
            if (row.childCount > 0)
            {
                var last = row[row.childCount - 1];
                needed = Math.Max(needed, last.layout.xMax + last.resolvedStyle.marginRight + row.resolvedStyle.paddingRight);
            }
        int next = zoom;
        if (needed > view && zoom > 0)
        {
            overflowWidth[zoom] = view;
            next = zoom - 1;
        }
        // A wider view tries the next step; if that still overflows it steps back and records the width.
        else if (zoom < chosenZoom && view > overflowWidth[zoom + 1])
            next = zoom + 1;
        if (next == zoom) return;
        zoom = next;
        BuildGrid();
        ShownZoomChanged?.Invoke();
    }

    /// <summary>Picks a brush; the board switches to Paint mode.</summary>
    public void Choose(ItemType type)
    {
        Brush = type;
        Tool = Mode.Paint;
        chosen(type);
        RequestRebuild();
    }

    /// <summary>Back to Select mode: clicks select Cells instead of painting.</summary>
    public void SelectMode()
    {
        Tool = Mode.Select;
        RequestRebuild();
    }

    private void RequestRebuild()
    {
        if (rebuildQueued) return;
        rebuildQueued = true;
        grid.schedule.Execute(() => { rebuildQueued = false; Rebuild(); });
    }

    private void Rebuild()
    {
        BuildTools();
        BuildPalette();
        BuildGrid();
    }

    private void BuildTools()
    {
        tools.Clear();
        if (!level) return;
        int layers = MaxCapacity(level);
        Layer = Mathf.Clamp(Layer, 0, layers - 1);
        tools.Add(Text(T.LayerLabel, "le-label"));
        for (int i = 0; i < layers; i++)
        {
            int layer = i;
            var chip = Button(i == 0 ? T.FrontLayer : (i + 1).ToString(), T.EditLayerTip(i + 1), () => { Layer = layer; RequestRebuild(); }, "le-chip");
            chip.EnableInClassList("le-chip--on", i == Layer);
            tools.Add(chip);
        }
        var spacer = new VisualElement();
        spacer.AddToClassList("le-spacer");
        tools.Add(spacer);
        var selectMode = Button(T.SelectMode, T.SelectModeTip, SelectMode, "le-chip");
        selectMode.name = "mode-select";
        selectMode.EnableInClassList("le-chip--on", Tool == Mode.Select);
        var paint = Button(T.Paint, T.PaintTip(Brush.ToString()), () => { Tool = Mode.Paint; RequestRebuild(); }, "le-chip");
        paint.name = "mode-paint";
        paint.EnableInClassList("le-chip--on", Tool == Mode.Paint);
        tools.Add(selectMode);
        tools.Add(paint);
    }

    private void BuildPalette()
    {
        swatches.Clear();
        catalogTiles.Clear();
        catalog.EnableInClassList("le-hidden", !catalogOpen);
        catalogButton.text = catalogOpen ? T.CloseCatalog : T.AddItemToPalette;
        if (!level) return;
        int[] supply = LevelItemBalance.OnShelf(level), demand = LevelItemBalance.Needed(level);
        var used = ItemTypeCatalog.All.Where(type => supply[(int)type] > 0 || demand[(int)type] > 0 || type == Brush).ToList();
        foreach (var type in used) swatches.Add(Swatch(type, supply, demand, true));
        if (!catalogOpen) return;
        foreach (var type in ItemTypeCatalog.All)
            if (filter.Length == 0 || type.ToString().IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0)
                catalogTiles.Add(Swatch(type, supply, demand, false));
    }

    private VisualElement Swatch(ItemType type, int[] supply, int[] demand, bool counted)
    {
        int index = (int)type, key = -1;
        for (int i = 0; i < recent.Count; i++) if (recent[i] == type) { key = i + 1; break; }
        var swatch = new VisualElement { tooltip = T.SwatchTip(type.ToString(), supply[index], demand[index], key) };
        swatch.AddToClassList("le-swatch");
        swatch.EnableInClassList("le-swatch--brush", type == Brush);
        var icon = Icon(type);
        icon.AddToClassList("le-swatch__icon");
        swatch.Add(icon);
        if (counted)
        {
            var count = Text(T.ItemCount(supply[index], demand[index]), "le-swatch__count");
            count.EnableInClassList("le-count--bad", supply[index] != demand[index]);
            swatch.Add(count);
        }
        else swatch.Add(Text(type.ToString(), "le-swatch__name"));
        // The catalog stays open after a pick, so several new items can be chosen in a row.
        swatch.RegisterCallback<ClickEvent>(_ => { if (counted) catalogOpen = false; Choose(type); });
        return swatch;
    }

    private void BuildGrid()
    {
        grid.Clear();
        for (int i = 0; i < ZoomLevels; i++) grid.EnableInClassList("le-zoom-" + i, i == zoom);
        if (!level) return;
        var rows = level.shelfData.rows;
        for (int r = 0; r < rows.Count; r++)
        {
            var line = new VisualElement();
            line.AddToClassList("le-board-row");
            for (int c = 0; c < rows[r].cells.Count; c++) line.Add(BuildCell(r, c));
            grid.Add(line);
        }
    }

    private VisualElement BuildCell(int row, int column)
    {
        var cell = level.shelfData.rows[row].cells[column];
        int depth = Depth(cell), shown = Capacity(row, column, cell), products = 0;
        for (int lane = 0; lane < Width; lane++) products += cell.GetStack(lane).Count;

        var card = new VisualElement { name = $"board-cell-{row}-{column}" };
        card.AddToClassList("le-cell");
        card.EnableInClassList("le-cell--inactive", cell.inactive);
        card.EnableInClassList("le-cell--selected", selected == (row, column));
        card.RegisterCallback<PointerDownEvent>(down =>
        {
            if (down.button != 0) return;
            select(cell.inactive ? -1 : row, cell.inactive ? -1 : column);
            down.StopPropagation();
        });
        var header = new VisualElement();
        header.AddToClassList("le-cell__header");
        var active = new Toggle { value = !cell.inactive, tooltip = T.ActiveCellTip };
        active.RegisterValueChangedCallback(change => SetActive(cell, change.newValue, products));
        header.Add(active);
        header.Add(Text(T.CellName(row + 1, column + 1), "le-cell__name"));
        header.Add(Text(cell.inactive ? T.Inactive : T.CellInfo(depth, products), "le-cell__info"));
        card.Add(header);
        if (cell.inactive) return card;

        var actions = new VisualElement();
        actions.AddToClassList("le-cell__actions");
        actions.Add(Button(T.LayerMinus, T.LayerMinusTip, () => RemoveLayer(row, column, cell), "le-mini"));
        actions.Add(Button(T.LayerPlus, T.LayerPlusTip, () => { capacity[(row, column)] = shown + 1; RequestRebuild(); }, "le-mini"));
        actions.Add(Button(T.FillLayer, T.FillLayerTip, () => FillLayer(cell), "le-mini"));
        card.Add(actions);

        var lanes = new VisualElement();
        lanes.AddToClassList("le-lanes");
        for (int lane = 0; lane < Width; lane++)
        {
            int target = lane;
            var box = new VisualElement();
            box.AddToClassList("le-lane");
            box.EnableInClassList("le-lane--bad", outside.Contains((row, column, lane)));
            box.Add(BuildSlot(row, column, lane, cell, shown));
            box.Add(Button(T.Fill, T.FillLaneTip(lane + 1), () => FillLane(cell, target, shown), "le-mini"));
            lanes.Add(box);
        }
        card.Add(lanes);
        return card;
    }

    private VisualElement BuildSlot(int row, int column, int lane, CellData cell, int shown)
    {
        var slot = new VisualElement();
        slot.AddToClassList("le-slot");
        var items = cell.GetStack(lane).items;
        if (heatmap && items.Count > 0) slot.AddToClassList("le-heat-" + Math.Min(items.Count, ShelfLimits.FirstTenMaxDepth));
        if (Layer >= shown)
        {
            slot.AddToClassList("le-slot--out");
            slot.tooltip = T.OutOfDepthTip;
            return slot;
        }
        bool occupied = Layer < items.Count;
        // Deepest first, so the edited layer is drawn on top.
        for (int behind = Math.Min(MaxPeek, items.Count - 1 - Layer); behind >= 1; behind--)
            slot.Add(Tile(items, Layer + behind, behind));
        if (occupied)
        {
            var type = items[items.Count - 1 - Layer];
            slot.Add(Tile(items, Layer, 0));
            slot.tooltip = T.SlotTip(type.ToString(), Layer + 1, items.Count - 1 - Layer, heatmap ? items.Count : -1, Tool == Mode.Paint);
        }
        else
        {
            slot.Add(EmptyTile());
            slot.tooltip = Tool == Mode.Paint ? T.EmptySlotTip(Brush.ToString()) : T.EmptySlotSelectTip;
        }
        slot.EnableInClassList("le-slot--drag", dragFrom == (row, column, lane));
        slot.RegisterCallback<PointerDownEvent>(down => PointerDown(down, row, column, lane));
        slot.RegisterCallback<PointerUpEvent>(up => PointerUp(up, row, column, lane));
        return slot;
    }

    private VisualElement Tile(List<ItemType> items, int layer, int behind)
    {
        var tile = Icon(items[items.Count - 1 - layer]);
        tile.AddToClassList("le-tile");
        if (behind > 0)
        {
            float offset = behind * PeekOffset * ZoomFactors[zoom];
            tile.style.left = offset;
            tile.style.bottom = offset;
            tile.style.opacity = Mathf.Pow(PeekOpacity, behind);
        }
        tile.Add(Text((layer + 1).ToString(), "le-tile__depth"));
        return tile;
    }

    private static VisualElement EmptyTile()
    {
        var tile = new VisualElement { pickingMode = PickingMode.Ignore };
        tile.AddToClassList("le-tile");
        tile.AddToClassList("le-tile--empty");
        tile.generateVisualContent += DrawDashes;
        tile.Add(Text(T.Plus, "le-tile__plus"));
        return tile;
    }

    // Dashed outline in the element's text colour.
    private static void DrawDashes(MeshGenerationContext context)
    {
        var element = context.visualElement;
        float inset = DashWidth / 2, right = element.layout.width - inset, bottom = element.layout.height - inset;
        var painter = context.painter2D;
        painter.strokeColor = element.resolvedStyle.color;
        painter.lineWidth = DashWidth;
        painter.BeginPath();
        Dash(painter, new Vector2(inset, inset), new Vector2(right, inset));
        Dash(painter, new Vector2(right, inset), new Vector2(right, bottom));
        Dash(painter, new Vector2(right, bottom), new Vector2(inset, bottom));
        Dash(painter, new Vector2(inset, bottom), new Vector2(inset, inset));
        painter.Stroke();
    }

    private static void Dash(Painter2D painter, Vector2 from, Vector2 to)
    {
        float length = Vector2.Distance(from, to);
        if (length <= 0) return;
        var direction = (to - from) / length;
        for (float t = 0; t < length; t += DashLength + DashGap)
        {
            painter.MoveTo(from + direction * t);
            painter.LineTo(from + direction * Mathf.Min(t + DashLength, length));
        }
    }

    // ---------------------------------------------------------------- pointer

    private void PointerDown(PointerDownEvent down, int row, int column, int lane)
    {
        var items = level.shelfData.rows[row].cells[column].GetStack(lane).items;
        bool occupied = Layer < items.Count;
        if (down.button == 0)
        {
            select(row, column);
            if (occupied) { dragFrom = (row, column, lane); RequestRebuild(); }
            else if (Tool == Mode.Paint) Place(row, column, lane, Brush, T.UndoPaint);
        }
        else if (down.button == 1 && occupied)
        {
            record(T.UndoRemoveItem);
            items.RemoveAt(items.Count - 1 - Layer);
        }
        down.StopPropagation();
    }

    private void PointerUp(PointerUpEvent up, int row, int column, int lane)
    {
        if (up.button != 0 || !dragFrom.HasValue) return;
        var from = dragFrom.Value;
        dragFrom = null;
        var items = level.shelfData.rows[row].cells[column].GetStack(lane).items;
        if (from != (row, column, lane)) Drop(from, (row, column, lane));
        else if (Tool == Mode.Paint && Layer < items.Count)
        {
            // A click without a drag repaints the item.
            record(T.UndoPaint);
            items[items.Count - 1 - Layer] = Brush;
        }
        RequestRebuild();
        up.StopPropagation();
    }

    // ---------------------------------------------------------------- edits

    private void SetActive(CellData cell, bool active, int products)
    {
        if (!active && products > 0)
        {
            refuse(T.EmptyCellFirst);
            RequestRebuild();
            return;
        }
        record(T.UndoToggleCell);
        cell.inactive = !active;
    }

    private void Place(int row, int column, int lane, ItemType type, string action)
    {
        var items = level.shelfData.rows[row].cells[column].GetStack(lane).items;
        record(action);
        // Index 0 is the back of a lane; an item behind an empty slot falls forward to the back.
        if (Layer < items.Count) items[items.Count - 1 - Layer] = type;
        else items.Insert(0, type);
    }

    private void Drop((int row, int column, int lane) from, (int row, int column, int lane) to)
    {
        var source = level.shelfData.rows[from.row].cells[from.column].GetStack(from.lane).items;
        var target = level.shelfData.rows[to.row].cells[to.column].GetStack(to.lane).items;
        if (Layer >= source.Count) return;
        int sourceIndex = source.Count - 1 - Layer;
        record(T.UndoMoveItem);
        if (Layer < target.Count)
        {
            int targetIndex = target.Count - 1 - Layer;
            (source[sourceIndex], target[targetIndex]) = (target[targetIndex], source[sourceIndex]);
            return;
        }
        var type = source[sourceIndex];
        source.RemoveAt(sourceIndex);
        target.Insert(0, type);
    }

    private void RemoveLayer(int row, int column, CellData cell)
    {
        int shown = Capacity(row, column, cell);
        if (shown <= 1) return;
        int keep = shown - 1, held = 0;
        for (int lane = 0; lane < Width; lane++) held += Math.Max(0, cell.GetStack(lane).Count - keep);
        if (held > 0) { refuse(T.LayerHasItems(row + 1, column + 1, shown, held)); return; }
        capacity[(row, column)] = keep;
        RequestRebuild();
    }

    private void FillLayer(CellData cell)
    {
        var lanes = new List<List<ItemType>>();
        for (int lane = 0; lane < Width; lane++) lanes.Add(cell.GetStack(lane).items);
        Gather(lanes, Layer, Layer, T.UndoFillLayer);
    }

    private void FillLane(CellData cell, int lane, int shown)
    {
        Gather(new List<List<ItemType>> { cell.GetStack(lane).items }, 0, shown - 1, T.UndoFillLane);
    }

    // Fills with the brush's items from elsewhere on the shelf, so no count changes.
    private void Gather(List<List<ItemType>> lanes, int firstLayer, int lastLayer, string action)
    {
        int missing = LevelItemBalance.Gather(level, Brush, lanes, firstLayer, lastLayer, () => record(action));
        if (missing > 0) refuse(T.GatherShort(Brush.ToString(), missing));
    }
}
