using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using T = LevelEditorText;

/// <summary>
/// The right-hand column of the Level Editor, one light scroll without tabs: the shelf (size, timer,
/// layers, items per Lane), the Orders in waves, the main buttons (Sinh item, Sinh lại, Sinh đến khi giải
/// được), the proof with every Order (LevelEditorWindow.Proof.cs), the selected Cell layer by layer, and a
/// cheap validity line. It is rebuilt from the working copy after
/// every change.
/// </summary>
internal sealed partial class LevelEditorWindow
{
    private static readonly (int rows, int columns)[] ShelfPresets = { (2, 2), (3, 2), (3, 3), (4, 3) };
    private const int MaxOrderTypes = 2;
    private const float PickerMaxHeight = 280f;

    [SerializeField] private bool laneAuto = true, layersAuto = true, hideFirstWave = true, purposeOpen;
    [SerializeField] private int laneMin = 1, laneMax = LevelShelfFiller.MaxLayers, layerCount = LevelShelfFiller.MaxLayers;
    // Empty lanes when the limits are set by hand; balancing starts from the generation config's count.
    [SerializeField] private int laneFree;
    // The count typed last (-1: none yet). A small shelf may force laneFree lower; growing it goes back to this.
    [SerializeField] private int laneFreeTyped = -1;
    // Shelf size laneFree was last fitted to.
    private (int rows, int columns) fittedShape;
    // A minimum below 1 was typed and raised; its note stays until the next change of the minimum.
    private bool laneMinRaised;
    [SerializeField] private int selectedRow = -1, selectedColumn = -1, selectedLane = -1, selectedLayer = -1, extraLayers;

    private ScrollView panelScroll;
    private VisualElement panelPage, picker;
    // Slots of the selected Cell's layer list, for drag and drop inside the Cell.
    private readonly List<(VisualElement element, int lane, int layer)> cellSlots = new List<(VisualElement, int, int)>();
    private (int lane, int layer)? cellDrag;

    private void BuildPanel(ScrollView view)
    {
        panelScroll = view;
        panelPage = new VisualElement();
        panelScroll.Add(panelPage);
    }

    private void ResetPanel()
    {
        selectedRow = selectedColumn = selectedLane = selectedLayer = -1;
        extraLayers = 0;
        cellDrag = null;
        ClosePicker();
    }

    private (int row, int column)? SelectedCell =>
        working && selectedRow >= 0 && selectedRow < working.shelfData.rows.Count &&
        selectedColumn >= 0 && selectedColumn < working.shelfData.rows[selectedRow].cells.Count &&
        !working.shelfData.rows[selectedRow].cells[selectedColumn].inactive
            ? (selectedRow, selectedColumn) : ((int, int)?)null;

    private void SelectCell(int row, int column)
    {
        if (row == selectedRow && column == selectedColumn) return;
        selectedRow = row;
        selectedColumn = column;
        selectedLane = selectedLayer = -1;
        extraLayers = 0;
        RequestRefresh();
    }

    private LevelShelfFiller.Plan Plan() => LevelShelfFiller.Check(working, laneAuto, laneMin, laneMax, layersAuto ? 0 : layerCount, FreeLanes);

    private int FreeLanes => laneAuto ? config.generationFreeLanes : laneFree;

    private LevelShelfFiller.Health Health()
    {
        var plan = Plan();
        return LevelShelfFiller.Inspect(working, plan.Min, plan.Max);
    }

    private void RefreshPanel(LevelShelfFiller.Health health)
    {
        if (panelPage == null || !working) return;
        var offset = panelScroll.scrollOffset;
        panelPage.Clear();
        cellSlots.Clear();
        var plan = Plan();
        BuildShelf(plan, health.FreeLanes);
        BuildOrders();
        BuildActions(plan);
        BuildProof();
        BuildCell(plan);
        BuildStatus(health, plan);
        panelScroll.schedule.Execute(() => panelScroll.scrollOffset = offset);
    }

    // ---------------------------------------------------------------- 1. shelf

    private void BuildShelf(LevelShelfFiller.Plan plan, int freeOnShelf)
    {
        var card = Card(T.SectionShelf);
        var rows = working.shelfData.rows;
        int rowCount = rows.Count, columns = rows.Count > 0 ? rows.Max(r => r.cells.Count) : 0;

        var presets = Row("le-row--wrap");
        foreach (var (presetRows, presetColumns) in ShelfPresets)
        {
            int r = presetRows, c = presetColumns;
            var chip = LevelEditorBoardView.Button(T.ShelfPreset(r, c), T.ShelfPresetTip(r, c), () => SetShelf(r, c), "le-chip");
            chip.name = "shelf-" + r + "x" + c;
            chip.EnableInClassList("le-chip--on", r == rowCount && c == columns);
            presets.Add(chip);
        }
        card.Add(presets);

        var size = Row("le-shelf-size");
        var fields = new VisualElement();
        fields.AddToClassList("le-grow");
        var rowField = IntInput(T.Rows, T.RowsTip, rowCount, value => SetShelf(value, columns));
        rowField.name = "shelf-rows";
        fields.Add(rowField);
        var columnField = IntInput(T.Columns, T.ColumnsTip, columns, value => SetShelf(rowCount, value));
        columnField.name = "shelf-columns";
        fields.Add(columnField);
        size.Add(fields);
        size.Add(ShelfPreview());
        card.Add(size);

        card.Add(FloatInput(T.Timer, T.TimerTip, working.timerSeconds, value => { Record(T.UndoLevelSettings); working.timerSeconds = Mathf.Max(0, value); }));
        var layers = Row("le-row");
        var autoLayers = new Toggle(T.LayersAuto) { value = layersAuto, tooltip = T.LayersAutoTip, name = "layers-auto" };
        autoLayers.AddToClassList("le-toggle");
        autoLayers.RegisterValueChangedCallback(change => { layersAuto = change.newValue; RequestRefresh(); });
        var layerField = IntInput(T.Layers, T.LayersTip(LevelShelfFiller.MaxLayers), layersAuto ? Math.Max(1, plan.Max) : layerCount,
            value => { layerCount = Mathf.Clamp(value, 1, LevelShelfFiller.MaxLayers); RequestRefresh(); });
        layerField.name = "layers";
        layerField.AddToClassList("le-grow");
        layerField.SetEnabled(!layersAuto);
        layers.Add(layerField);
        layers.Add(autoLayers);
        card.Add(layers);

        var purpose = new Foldout { text = T.Purpose, value = purposeOpen };
        purpose.AddToClassList("le-foldout");
        purpose.RegisterValueChangedCallback(change => purposeOpen = change.newValue);
        var purposeText = new TextField { value = working.purpose, isDelayed = true, multiline = true, tooltip = T.PurposeTip };
        purposeText.AddToClassList("le-field--multiline");
        purposeText.RegisterValueChangedCallback(change => { Record(T.UndoLevelSettings); working.purpose = change.newValue; });
        purpose.Add(purposeText);
        card.Add(purpose);

        // Items per Lane, right under the shelf and before Sinh item.
        var limits = new VisualElement();
        limits.AddToClassList("le-limits");
        limits.Add(LevelEditorBoardView.Text(T.SectionLaneLimits, "le-card__title"));
        var line = Row("le-row");
        var min = IntInput(T.LaneMin, T.LaneMinTip, laneAuto ? plan.Min : Math.Max(1, laneMin), value => { laneMinRaised = value < 1; laneMin = Math.Max(1, value); RequestRefresh(); });
        var max = IntInput(T.LaneMax, T.LaneMaxTip, laneAuto ? plan.Max : laneMax, value => { laneMax = Math.Max(0, value); RequestRefresh(); });
        min.name = "lane-min";
        max.name = "lane-max";
        foreach (var field in new[] { min, max })
        {
            field.AddToClassList("le-field--compact");
            field.SetEnabled(!laneAuto);
            line.Add(field);
        }
        var balance = new Toggle(T.LaneAuto) { value = laneAuto, tooltip = T.LaneAutoTip, name = "lane-auto" };
        balance.AddToClassList("le-toggle");
        balance.RegisterValueChangedCallback(change =>
        {
            laneAuto = change.newValue;
            laneMinRaised = false;
            // Turning it off starts from the balanced values.
            if (!laneAuto) (laneMin, laneMax, laneFree, laneFreeTyped) = (plan.Min, plan.Max, plan.Free, plan.Free);
            RequestRefresh();
        });
        line.Add(balance);
        limits.Add(line);
        if (laneMinRaised)
        {
            var raised = LevelEditorBoardView.Text(T.LaneMinRaised, "le-hint-text");
            raised.name = "lane-min-raised";
            limits.Add(raised);
        }
        var free = IntInput(T.LaneFree, T.LaneFreeTip, laneAuto ? plan.Free : laneFree, value => { laneFree = laneFreeTyped = Math.Max(0, value); RequestRefresh(); });
        free.name = "lane-free";
        free.AddToClassList("le-field--compact");
        free.SetEnabled(!laneAuto);
        var freeLine = Row("le-row");
        freeLine.Add(free);
        limits.Add(freeLine);
        var actual = LevelEditorBoardView.Text(T.LaneFreeActual(plan.Ok ? plan.Free : 0, freeOnShelf, plan.Items, plan.Lanes), "le-hint-text");
        actual.name = "lane-free-actual";
        limits.Add(actual);
        if (plan.Filled > 0 && plan.Items > 0) limits.Add(LevelEditorBoardView.Text(T.LaneHint(plan.Items, plan.Filled, plan.Free, plan.Mean), "le-hint-text"));
        if (!plan.Ok)
        {
            var problem = LevelEditorBoardView.Text(PlanProblem(plan), "le-problem");
            problem.name = "lane-problem";
            limits.Add(problem);
        }
        card.Add(limits);
    }

    private string PlanProblem(LevelShelfFiller.Plan plan)
    {
        switch (plan.Problem)
        {
            case LevelShelfFiller.Problem.NoOrders: return T.ProblemNoOrders;
            case LevelShelfFiller.Problem.NoCells: return T.ProblemNoCells;
            case LevelShelfFiller.Problem.NoFreeLane: return T.ProblemNoFreeLane;
            case LevelShelfFiller.Problem.LayersAboveRule: return T.ProblemLayersAboveRule(plan.LayerCap, LevelShelfFiller.MaxLayers);
            case LevelShelfFiller.Problem.ShelfTooSmall: return T.ProblemShelfTooSmall(plan.Items, plan.Filled, plan.LayerCap);
            case LevelShelfFiller.Problem.MinAboveMax: return T.ProblemMinAboveMax(plan.Min, plan.Max);
            case LevelShelfFiller.Problem.MaxAboveLayers: return T.ProblemMaxAboveLayers(plan.Max, plan.LayerCap);
            case LevelShelfFiller.Problem.MinTooHigh: return T.ProblemMinTooHigh(plan.Min, plan.Filled, plan.Items);
            case LevelShelfFiller.Problem.MaxTooLow: return T.ProblemMaxTooLow(plan.Max, plan.Filled, plan.Items);
            default: return string.Empty;
        }
    }

    // A small picture of the shelf: one box per Cell, inactive Cells dimmed.
    private VisualElement ShelfPreview()
    {
        var preview = new VisualElement { tooltip = T.ShelfPreviewTip };
        preview.AddToClassList("le-preview");
        foreach (var row in working.shelfData.rows)
        {
            var line = Row("le-preview__row");
            foreach (var cell in row.cells)
            {
                var box = new VisualElement { pickingMode = PickingMode.Ignore };
                box.AddToClassList("le-preview__cell");
                box.EnableInClassList("le-preview__cell--off", cell.inactive);
                line.Add(box);
            }
            preview.Add(line);
        }
        return preview;
    }

    private (int rows, int columns) Shape()
    {
        if (!working) return (0, 0);
        var rows = working.shelfData.rows;
        return (rows.Count, rows.Count > 0 ? rows.Max(r => r.cells.Count) : 0);
    }

    // With limits set by hand, the empty lanes follow the shelf's size: the typed count, or the closest that fits.
    private void FitFreeLanes()
    {
        fittedShape = Shape();
        if (laneAuto) return;
        var plan = LevelItemBalance.Fit(LevelShelfFiller.Total(LevelItemBalance.OnShelf(working)), LevelShelfFiller.ActiveCells(working.shelfData).Count * LevelShelfFiller.Width,
            false, laneMin, laneMax, layersAuto ? 0 : layerCount, laneFreeTyped >= 0 ? laneFreeTyped : laneFree);
        if (plan.Ok) laneFree = plan.Free;
    }

    // Resizes the shelf within the game's limits and deals the same items over the new one, as one undo step.
    private void SetShelf(int rows, int columns)
    {
        rows = Mathf.Clamp(rows, 1, ShelfLimits.MaxRows);
        columns = Mathf.Clamp(columns, 1, ShelfLimits.MaxColumns);
        var current = working.shelfData.rows;
        if (current.Count == rows && current.All(r => r.cells.Count == columns)) { RequestRefresh(); return; }
        int items = LevelShelfFiller.Total(LevelItemBalance.OnShelf(working));
        var result = LevelItemBalance.Resize(working, rows, columns, laneAuto, laneMin, laneMax, layersAuto ? 0 : layerCount,
            !laneAuto && laneFreeTyped >= 0 ? laneFreeTyped : FreeLanes, hideFirstWave, NewSeed(), () => { Record(T.UndoShelf); ForgetLayouts(); });
        if (items > 0 && !result.Ok)
        {
            bool full = result.Plan.Problem == LevelShelfFiller.Problem.ShelfTooSmall || result.Plan.Problem == LevelShelfFiller.Problem.MaxTooLow;
            Toast(full ? T.ResizeRefused(rows, columns, result.Plan, result.Smallest) : T.ResizeLimits(PlanProblem(result.Plan)), true);
            // Puts the typed size back to the shelf's.
            RequestRefresh();
            return;
        }
        FitFreeLanes();
        if (!SelectedCell.HasValue) selectedRow = selectedColumn = -1;
        selectedLane = selectedLayer = -1;
        extraLayers = 0;
        cellDrag = null;
        board?.ForgetCells();
        if (items > 0) ToastShuffled(T.Resized(items, rows, columns, result.Plan.Free), result.Hidden);
    }

    // ---------------------------------------------------------------- 2. orders

    private void BuildOrders()
    {
        var card = Card(T.SectionOrders);
        var orders = working.orders;
        var waves = LevelShelfFiller.EffectiveWaves(orders);

        var sequence = new TextField(T.WaveSequence) { value = LevelShelfFiller.FormatWaves(waves), isDelayed = true, tooltip = T.WaveSequenceTip, name = "wave-sequence" };
        sequence.AddToClassList("le-field");
        sequence.RegisterValueChangedCallback(change =>
        {
            var error = LevelShelfFiller.ParseWaves(change.newValue, orders.Count, out var parsed);
            if (error != LevelShelfFiller.WaveError.None)
            {
                Toast(T.WaveError(error, orders.Count), false);
                RequestRefresh();
                return;
            }
            Record(T.UndoWaves);
            for (int k = 0; k < orders.Count; k++) orders[k].wave = parsed[k];
        });
        card.Add(sequence);
        var summary = LevelEditorBoardView.Text(T.WaveSummary(waves.GroupBy(w => w).OrderBy(g => g.Key).Select(g => (g.Key, g.Count())),
            LevelShelfFiller.Total(LevelShelfFiller.Demand(orders))), "le-hint-text");
        summary.name = "wave-summary";
        card.Add(summary);

        if (orders.Count == 0) card.Add(Empty(T.EmptyOrders));
        else
        {
            var head = Row("le-order-head");
            head.Add(LevelEditorBoardView.Text(T.OrderItem, "le-order-head__item"));
            head.Add(LevelEditorBoardView.Text(T.Matches, "le-order-head__number"));
            head.Add(LevelEditorBoardView.Text(T.Wave, "le-order-head__number"));
            card.Add(head);
        }
        var lines = new List<VisualElement>();
        for (int k = 0; k < orders.Count; k++)
        {
            var line = OrderLine(k, waves, lines);
            lines.Add(line);
            card.Add(line);
        }
        var add = LevelEditorBoardView.Button(T.AddOrder, T.AddOrderTip, AddOrder, "le-button");
        add.name = "add-order";
        add.AddToClassList("le-button--wide");
        card.Add(add);
    }

    private VisualElement OrderLine(int k, int[] waves, List<VisualElement> lines)
    {
        var order = working.orders[k];
        var block = new VisualElement();
        block.AddToClassList("le-order");
        var requirements = order.requirements;
        for (int i = 0; i < Math.Max(1, requirements.Count); i++)
        {
            int index = i;
            var line = Row("le-order__line");
            if (i == 0)
            {
                var grip = new VisualElement { tooltip = T.DragOrderTip };
                grip.AddToClassList("le-grip");
                for (int bar = 0; bar < LevelShelfFiller.MatchSize; bar++) grip.Add(new VisualElement { pickingMode = PickingMode.Ignore });
                DragToReorder(grip, k, lines);
                line.Add(grip);
            }
            else line.Add(Indent());
            if (i < requirements.Count)
            {
                var requirement = requirements[i];
                line.Add(TypeButton(requirement.type, type => { Record(T.UndoRequirement); requirements[index].type = type; }));
                var matches = IntInput(null, T.MatchesTip, requirement.quantity, value => { Record(T.UndoRequirement); requirements[index].quantity = Math.Max(1, value); });
                matches.AddToClassList("le-order__number");
                line.Add(matches);
            }
            else line.Add(LevelEditorBoardView.Text(T.OrderNoItem, "le-hint-text"));
            if (i == 0)
            {
                var wave = IntInput(null, T.WaveTip, waves[k], value => SetWave(k, value));
                wave.name = "order-wave-" + k;
                wave.AddToClassList("le-order__number");
                line.Add(wave);
                line.Add(LevelEditorBoardView.Button(T.RemoveMark, T.DeleteOrderTip, () => { Record(T.UndoRemoveOrder); RemoveOrder(k); }, "le-mini"));
            }
            else
            {
                line.Add(Indent());
                line.Add(LevelEditorBoardView.Button(T.RemoveMark, T.RemoveItemTip, () => { Record(T.UndoRequirement); requirements.RemoveAt(index); }, "le-mini"));
            }
            block.Add(line);
        }
        if (requirements.Count < MaxOrderTypes)
        {
            var more = LevelEditorBoardView.Button(T.AddType, T.AddTypeTip, () => { Record(T.UndoRequirement); requirements.Add(new CargoRequirement(board.Brush, 1)); }, "le-mini");
            more.AddToClassList("le-order__more");
            block.Add(more);
        }
        return block;
    }

    private static VisualElement Indent()
    {
        var indent = new VisualElement { pickingMode = PickingMode.Ignore };
        indent.AddToClassList("le-indent");
        return indent;
    }

    // Writes every wave explicitly, then the edited one, so the sequence field and the rows agree.
    private void SetWave(int order, int wave)
    {
        var waves = LevelShelfFiller.EffectiveWaves(working.orders);
        Record(T.UndoWaves);
        for (int k = 0; k < waves.Length; k++) working.orders[k].wave = waves[k];
        working.orders[order].wave = Math.Max(0, wave);
    }

    private void RemoveOrder(int k)
    {
        working.orders.RemoveAt(k);
        if (k < working.orderStepTargets.Count) working.orderStepTargets.RemoveAt(k);
    }

    private void AddOrder()
    {
        var waves = LevelShelfFiller.EffectiveWaves(working.orders);
        Record(T.UndoAddOrder);
        working.orders.Add(new CargoOrder { requirements = { new CargoRequirement(board.Brush, 1) }, wave = waves.Length > 0 ? waves[waves.Length - 1] : 0 });
        // Step targets stay one per Order for the later step validation.
        if (working.orderStepTargets.Count > 0) working.orderStepTargets.Add(0);
    }

    // Dragging an Order's grip onto another Order moves it there.
    private void DragToReorder(VisualElement grip, int from, List<VisualElement> lines)
    {
        grip.RegisterCallback<PointerDownEvent>(down =>
        {
            grip.CapturePointer(down.pointerId);
            down.StopPropagation();
        });
        grip.RegisterCallback<PointerUpEvent>(up =>
        {
            if (grip.HasPointerCapture(up.pointerId)) grip.ReleasePointer(up.pointerId);
            int to = from;
            for (int i = 0; i < lines.Count; i++)
                if (up.position.y >= lines[i].worldBound.yMin && up.position.y <= lines[i].worldBound.yMax) to = i;
            up.StopPropagation();
            if (to == from) return;
            Record(T.UndoMoveOrder);
            for (int k = from; k < to; k++) LevelAutoFit.SwapOrders(working, k);
            for (int k = from; k > to; k--) LevelAutoFit.SwapOrders(working, k - 1);
        });
    }

    // An item icon and name; clicking opens a searchable list of every item.
    private Button TypeButton(ItemType type, Action<ItemType> picked)
    {
        var button = new Button { tooltip = T.RequirementTypeTip };
        button.AddToClassList("le-type");
        var icon = board.Icon(type);
        icon.AddToClassList("le-type__icon");
        button.Add(icon);
        button.Add(LevelEditorBoardView.Text(type.ToString(), "le-type__name"));
        button.clicked += () => OpenPicker(button, picked);
        return button;
    }

    private void OpenPicker(VisualElement anchor, Action<ItemType> picked)
    {
        ClosePicker();
        var root = rootVisualElement;
        picker = new VisualElement { name = "item-picker" };
        picker.AddToClassList("le-picker");
        var bounds = root.WorldToLocal(anchor.worldBound);
        picker.style.left = Mathf.Max(0, Mathf.Min(bounds.xMin, root.layout.width - anchor.worldBound.width));
        picker.style.top = Mathf.Min(bounds.yMax, Mathf.Max(0, root.layout.height - PickerMaxHeight));
        picker.style.maxHeight = PickerMaxHeight;
        var find = new TextField { tooltip = T.SearchItemsTip };
        find.textEdition.placeholder = T.SearchItems;
        find.AddToClassList("le-search");
        var list = new ScrollView();
        list.AddToClassList("le-picker__list");
        void Fill(string filter)
        {
            list.Clear();
            foreach (var type in ItemTypeCatalog.All)
            {
                if (filter.Length > 0 && type.ToString().IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;
                var chosen = type;
                var row = Row("le-picker__row");
                var icon = board.Icon(type);
                icon.AddToClassList("le-type__icon");
                row.Add(icon);
                row.Add(LevelEditorBoardView.Text(type.ToString(), "le-type__name"));
                row.RegisterCallback<ClickEvent>(_ => { ClosePicker(); picked(chosen); });
                list.Add(row);
            }
        }
        find.RegisterValueChangedCallback(change => Fill(change.newValue));
        find.RegisterCallback<KeyDownEvent>(key => { if (key.keyCode == KeyCode.Escape) ClosePicker(); }, TrickleDown.TrickleDown);
        Fill(string.Empty);
        picker.Add(find);
        picker.Add(list);
        // A click anywhere else closes the list.
        root.RegisterCallback<PointerDownEvent>(ClosePickerOutside, TrickleDown.TrickleDown);
        root.Add(picker);
        find.schedule.Execute(() => find.Focus());
    }

    private void ClosePickerOutside(PointerDownEvent down)
    {
        if (picker != null && !picker.worldBound.Contains(down.position)) ClosePicker();
    }

    private void ClosePicker()
    {
        rootVisualElement.UnregisterCallback<PointerDownEvent>(ClosePickerOutside, TrickleDown.TrickleDown);
        picker?.RemoveFromHierarchy();
        picker = null;
    }

    // ---------------------------------------------------------------- 3. main buttons

    private void BuildActions(LevelShelfFiller.Plan plan)
    {
        var card = Card(null);
        var buttons = Row("le-row");
        var fill = LevelEditorBoardView.Button(T.FillItems, T.FillItemsTip, FillItems, "le-button");
        fill.name = "fill-items";
        fill.AddToClassList("le-button--primary");
        fill.SetEnabled(plan.Ok);
        var shuffle = LevelEditorBoardView.Button(T.Reshuffle, T.ReshuffleTip, Reshuffle, "le-button");
        shuffle.name = "reshuffle";
        shuffle.AddToClassList("le-button--primary");
        shuffle.SetEnabled(working.GetTotalItemCount() > 0);
        buttons.Add(fill);
        buttons.Add(shuffle);
        card.Add(buttons);
        var hide = new Toggle(T.HideFirstWave) { value = hideFirstWave, tooltip = T.HideFirstWaveTip, name = "hide-first-wave" };
        hide.AddToClassList("le-toggle");
        hide.RegisterValueChangedCallback(change => hideFirstWave = change.newValue);
        card.Add(hide);
        BuildFillUntil(card, plan);
    }

    private static int NewSeed() => Environment.TickCount ^ Guid.NewGuid().GetHashCode();

    private void FillItems()
    {
        var check = Plan();
        if (!check.Ok) { Toast(PlanProblem(check), true); return; }
        Record(T.UndoFillItems);
        var plan = LevelShelfFiller.Fill(working, laneAuto, laneMin, laneMax, layersAuto ? 0 : layerCount, FreeLanes, NewSeed());
        bool hidden = !hideFirstWave || LevelShelfFiller.Reshuffle(working, true, NewSeed());
        extraLayers = 0;
        ToastShuffled(T.FilledItems(plan.Items), hidden);
    }

    // Adds what the Orders miss and removes what they do not need; the rest of the shelf stays where it fits.
    private void TopUp()
    {
        var differences = LevelItemBalance.Differences(working);
        if (differences.Count == 0) return;
        var plan = LevelItemBalance.TopUp(working, laneAuto, laneMin, laneMax, layersAuto ? 0 : layerCount, FreeLanes, NewSeed(), () => Record(T.UndoTopUp));
        if (!plan.Ok) { Toast(T.TopUpRefused(PlanProblem(plan)), true); return; }
        ToastShuffled(T.ToppedUp(differences.Sum(d => Math.Max(0, d.Need - d.Have)), differences.Sum(d => Math.Max(0, d.Have - d.Need))), true);
    }

    private void Reshuffle()
    {
        if (working.GetTotalItemCount() == 0) return;
        Record(T.UndoReshuffle);
        bool hidden = LevelShelfFiller.Reshuffle(working, hideFirstWave, NewSeed());
        ToastShuffled(T.Reshuffled, hidden);
    }

    // The result, with a warning when hiding was skipped or a Cell still starts with three of a kind.
    private void ToastShuffled(string done, bool hidden)
    {
        bool triple = LevelShelfFiller.HasReadyTriple(working);
        if (!hidden) done += ". " + T.HideSkipped;
        if (triple) done += ". " + T.ReadyTriple;
        Toast(done, triple || !hidden);
    }

    // ---------------------------------------------------------------- 4. selected Cell

    private void BuildCell(LevelShelfFiller.Plan plan)
    {
        var selected = SelectedCell;
        var card = Card(selected.HasValue ? T.CellName(selected.Value.row + 1, selected.Value.column + 1) : T.SectionCell);
        card.name = "cell-card";
        if (!selected.HasValue) { card.Add(LevelEditorBoardView.Text(T.CellHint, "le-hint-text")); return; }
        var (row, column) = selected.Value;
        var cell = working.shelfData.rows[row].cells[column];
        int depth = LevelEditorBoardView.Depth(cell);
        int shown = Mathf.Clamp(Math.Max(1, depth) + extraLayers, 1, LevelShelfFiller.MaxLayers);
        for (int layer = 0; layer < shown; layer++)
        {
            var line = Row("le-cell-layer");
            line.Add(LevelEditorBoardView.Text(layer == 0 ? T.FrontLayerName : T.LayerName(layer + 1), "le-cell-layer__name"));
            for (int lane = 0; lane < LevelShelfFiller.Width; lane++) line.Add(CellSlot(cell, lane, layer));
            card.Add(line);
        }
        var actions = Row("le-row--wrap");
        var addLayer = LevelEditorBoardView.Button(T.LayerPlus, T.LayerPlusTip, () => { extraLayers++; RequestRefresh(); }, "le-mini");
        addLayer.SetEnabled(shown < LevelShelfFiller.MaxLayers);
        var removeLayer = LevelEditorBoardView.Button(T.LayerMinus, T.LayerMinusEmptyTip, () => { extraLayers--; RequestRefresh(); }, "le-mini");
        removeLayer.SetEnabled(shown > Math.Max(1, depth));
        var removeItem = LevelEditorBoardView.Button(T.RemoveItemButton, T.RemoveItemButtonTip, () => RemoveSelectedItem(), "le-mini");
        removeItem.SetEnabled(selectedLane >= 0 && selectedLayer >= 0 && selectedLayer < cell.GetStack(selectedLane).Count);
        actions.Add(addLayer);
        actions.Add(removeLayer);
        actions.Add(removeItem);
        card.Add(actions);

        var counts = Row("le-row--wrap");
        counts.name = "lane-counts";
        for (int lane = 0; lane < LevelShelfFiller.Width; lane++)
        {
            int count = cell.GetStack(lane).Count;
            var label = LevelEditorBoardView.Text(T.LaneCount(lane + 1, count, lane == 0), "le-lane-count");
            label.EnableInClassList("le-lane-count--bad", LevelShelfFiller.OutsideLimits(count, plan.Min, plan.Max));
            counts.Add(label);
        }
        card.Add(counts);
    }

    private VisualElement CellSlot(CellData cell, int lane, int layer)
    {
        var items = cell.GetStack(lane).items;
        bool occupied = layer < items.Count;
        var slot = new VisualElement { name = $"cell-slot-{lane}-{layer}" };
        slot.AddToClassList("le-cell-slot");
        slot.EnableInClassList("le-cell-slot--selected", lane == selectedLane && layer == selectedLayer);
        slot.EnableInClassList("le-cell-slot--drag", cellDrag == (lane, layer));
        if (occupied)
        {
            var type = items[items.Count - 1 - layer];
            var icon = board.Icon(type);
            icon.AddToClassList("le-cell-slot__icon");
            slot.Add(icon);
            slot.tooltip = T.CellSlotTip(type.ToString(), lane + 1, layer + 1);
        }
        else slot.tooltip = T.CellEmptySlotTip(lane + 1, layer + 1);
        cellSlots.Add((slot, lane, layer));
        slot.RegisterCallback<PointerDownEvent>(down =>
        {
            if (down.button == 1) { if (occupied) RemoveItem(cell, lane, layer); down.StopPropagation(); return; }
            if (down.button != 0) return;
            selectedLane = lane;
            selectedLayer = layer;
            if (occupied) { cellDrag = (lane, layer); slot.CapturePointer(down.pointerId); }
            down.StopPropagation();
            RequestRefresh();
        });
        slot.RegisterCallback<PointerUpEvent>(up =>
        {
            if (up.button != 0) return;
            if (slot.HasPointerCapture(up.pointerId)) slot.ReleasePointer(up.pointerId);
            var from = cellDrag;
            cellDrag = null;
            up.StopPropagation();
            if (!from.HasValue) return;
            foreach (var (element, toLane, toLayer) in cellSlots)
                if (element.worldBound.Contains(up.position) && (toLane, toLayer) != from.Value)
                {
                    MoveInCell(cell, from.Value, (toLane, toLayer));
                    break;
                }
            RequestRefresh();
        });
        return slot;
    }

    /// <summary>
    /// Inside one Cell: onto an item swaps, onto an empty slot moves. Lanes stay packed from the front,
    /// so a moved item lands right behind the target lane's last item and the source lane closes up.
    /// </summary>
    private void MoveInCell(CellData cell, (int lane, int layer) from, (int lane, int layer) to)
    {
        var source = cell.GetStack(from.lane).items;
        var target = cell.GetStack(to.lane).items;
        if (from.layer >= source.Count) return;
        int sourceIndex = source.Count - 1 - from.layer;
        if (to.layer < target.Count)
        {
            Record(T.UndoMoveItem);
            int targetIndex = target.Count - 1 - to.layer;
            (source[sourceIndex], target[targetIndex]) = (target[targetIndex], source[sourceIndex]);
        }
        else
        {
            if (from.lane == to.lane) return;
            Record(T.UndoMoveItem);
            var type = source[sourceIndex];
            source.RemoveAt(sourceIndex);
            target.Insert(0, type);
            to.layer = target.Count - 1;
        }
        selectedLane = to.lane;
        selectedLayer = to.layer;
    }

    private bool RemoveSelectedItem()
    {
        var selected = SelectedCell;
        if (!selected.HasValue || selectedLane < 0 || selectedLayer < 0) return false;
        var cell = working.shelfData.rows[selected.Value.row].cells[selected.Value.column];
        if (selectedLayer >= cell.GetStack(selectedLane).Count) return false;
        RemoveItem(cell, selectedLane, selectedLayer);
        return true;
    }

    private void RemoveItem(CellData cell, int lane, int layer)
    {
        var items = cell.GetStack(lane).items;
        Record(T.UndoRemoveItem);
        items.RemoveAt(items.Count - 1 - layer);
        selectedLane = selectedLayer = -1;
    }

    // ---------------------------------------------------------------- 5. validity

    private void BuildStatus(LevelShelfFiller.Health health, LevelShelfFiller.Plan plan)
    {
        var card = Card(T.SectionStatus);
        card.name = "status";
        var lines = new List<(string text, (int row, int column)? cell)>();
        if (health.ShelfTooSmall) lines.Add((T.StatusShelfTooSmall(health.Demanded, health.Capacity), null));
        if (health.LayersAboveRule) lines.Add((T.StatusLayersAboveRule(health.Deepest, LevelShelfFiller.MaxLayers), null));
        if (health.NoFreeLane) lines.Add((T.StatusNoFreeLane, null));
        if (health.Differences.Count > 0) lines.Add((T.Mismatch(health.Differences), null));
        foreach (var lane in health.OutsideLanes)
            lines.Add((T.StatusLane(lane.Row + 1, lane.Column + 1, lane.Lane + 1, lane.Count, plan.Min, plan.Max), (lane.Row, lane.Column)));
        // Structural rules the cheap checks above do not cover (Order types, shelf size, timer).
        if (lines.Count == 0)
            foreach (string error in LevelAudit.Inspect(working).Errors) lines.Add((T.Translate(error), null));
        if (lines.Count == 0) card.Add(Pill(T.Valid, "le-pill--ok"));
        foreach (var (text, cell) in lines)
        {
            var pill = Pill(text, "le-pill--bad");
            if (cell.HasValue)
            {
                var target = cell.Value;
                pill.pickingMode = PickingMode.Position;
                pill.AddToClassList("le-pill--link");
                pill.tooltip = T.StatusLaneTip;
                pill.RegisterCallback<ClickEvent>(_ => SelectCell(target.row, target.column));
            }
            card.Add(pill);
        }
    }

    // ---------------------------------------------------------------- builders

    private VisualElement Card(string title)
    {
        var card = new VisualElement();
        card.AddToClassList("le-card");
        if (title != null) card.Add(LevelEditorBoardView.Text(title, "le-card__title"));
        panelPage.Add(card);
        return card;
    }

    private static VisualElement Row(string className)
    {
        var row = new VisualElement();
        row.AddToClassList("le-row");
        row.AddToClassList(className);
        return row;
    }

    private static Label Pill(string text, string className)
    {
        var pill = LevelEditorBoardView.Text(text, "le-pill");
        pill.AddToClassList(className);
        return pill;
    }

    private static Label Empty(string text) => LevelEditorBoardView.Text(text, "le-empty");

    private static IntegerField IntInput(string label, string tooltip, int value, Action<int> set)
    {
        var field = new IntegerField(label) { value = value, isDelayed = true, tooltip = tooltip };
        field.AddToClassList("le-field");
        field.RegisterValueChangedCallback(change => set(change.newValue));
        return field;
    }

    private static FloatField FloatInput(string label, string tooltip, float value, Action<float> set)
    {
        var field = new FloatField(label) { value = value, isDelayed = true, tooltip = tooltip };
        field.AddToClassList("le-field");
        field.RegisterValueChangedCallback(change => set(change.newValue));
        return field;
    }
}
