using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Vẽ tủ bằng art module (cột cạnh, cột giữa, ván) theo lưới ô gameplay hiện có.
/// Chỉ tạo/đặt SpriteRenderer con của chính nó; không bao giờ đụng Cell, SpawnPoint, collider hay item.
/// ModularCargoCabinet gọi Build() mỗi lần dựng lại (nạp level, đổi lưới); tự làm mới khi camera đổi tỉ lệ.
/// </summary>
[ExecuteAlways, DisallowMultipleComponent]
public sealed class CabinetArtView : MonoBehaviour
{
    public CabinetArtConfig config;
    [Tooltip("Camera gameplay (để lấy góc nhìn và làm tròn px). Trống = Camera.main.")]
    public Camera viewCamera;
    [Tooltip("Hạ art xuống dưới mặt sàn một chút để không tranh độ sâu với bóng item.")]
    public float planeOffset = .002f;

    [System.Serializable]
    private sealed class AuthoredShelf
    {
        public int rows, columns;
        public GameObject visual;
        public Mesh framingMesh;
    }

    [SerializeField] private AuthoredShelf[] authoredShelves = System.Array.Empty<AuthoredShelf>();
    [SerializeField, Range(.35f, .65f), Tooltip("Vị trí chân lớp trước theo mốc mặt ván chuẩn; ván sâu giữ vị trí này khi mở rộng về sau.")]
    private float shelfSurfaceOffset = ShelfVisualStandard.DefaultGroundFraction;
    private AuthoredShelf activeAuthoredShelf;
    private bool authoredDeepFloor;
    private bool refreshAuthoredSurface;
    private readonly List<Cell> authoredRow = new List<Cell>(ShelfLimits.MaxColumns);

    public CabinetLayoutSolver.Result LastResult { get; private set; }
    public string LastError { get; private set; } = "";

    private Transform container;
    private readonly List<SpriteRenderer> pool = new List<SpriteRenderer>(16);
    private ModularCargoCabinet owner;
    private CabinetLayoutSolver.Grid lastGrid;
    private Vector3 lastOrigin;
    private float lastPpu = -1, lastForeshorten = -1, lastAvailable = -1, lastRise = -1;
    private readonly Dictionary<Cell, Vector2Int> cellIndex = new Dictionary<Cell, Vector2Int>();
    private readonly Dictionary<Cell, float> floorOffset = new Dictionary<Cell, float>();
    private readonly Dictionary<Cell, float> boardFronts = new Dictionary<Cell, float>();
    private PremiumUiLayout bands;

    /// <summary>Độ lệch (đơn vị local z của cabinet) của chỗ đứng item trong ô so với lưới gameplay cũ.
    /// Cột cạnh = 0; cột giữa lệch theo bước hàng riêng của nó. Chỉ dùng cho trình bày (ShelfVisualStandard.SupportWorld).</summary>
    public float FloorOffsetZ(Cell cell) => cell && floorOffset.TryGetValue(cell, out var z) ? z : 0;

    public bool TryGetShelfSurface(out float localDepth, out float groundFraction)
    {
        groundFraction = shelfSurfaceOffset;
        localDepth = 0;
        if (activeAuthoredShelf == null || !activeAuthoredShelf.visual) return false;
        localDepth = (authoredDeepFloor ? ShelfVisualStandard.FloorArtSurface :
            ShelfVisualStandard.NormalShelfSurfaceDepth) * activeAuthoredShelf.visual.transform.localScale.y;
        if (authoredDeepFloor) groundFraction *= ShelfVisualStandard.FloorArtPlacementRatio;
        return localDepth > 0;
    }

    internal float NormalShelfSizingDepth => activeAuthoredShelf != null && activeAuthoredShelf.visual
        ? ShelfVisualStandard.NormalShelfSurfaceDepth * activeAuthoredShelf.visual.transform.localScale.y : 0f;
    internal float NormalShelfSizingFraction => shelfSurfaceOffset;

    internal bool HasDeepFloor(Cell cell) => activeAuthoredShelf != null ? authoredDeepFloor :
        config && ShelfVisualStandard.UsesDeepFloor(config.board) && boardFronts.ContainsKey(cell);

    internal bool TryGetSteppedFloorWalls(Cell cell, out Vector2 walls)
    {
        walls = default;
        if (!config || !ShelfVisualStandard.UsesDeepFloor(config.board) ||
            LastResult == null || !cellIndex.TryGetValue(cell, out var index))
            return false;
        walls = LastResult.wallFaces[index.y] + Vector2.one * lastOrigin.x;
        return true;
    }

    internal bool TryGetShelfFloor(Cell cell, out float localFront, out float localDepth, out float groundFraction)
    {
        localFront = 0f;
        if (TryGetShelfSurface(out localDepth, out groundFraction))
        {
            localFront = transform.InverseTransformPoint(cell.transform.position).z + ShelfVisualStandard.FloorZ(0);
            if (authoredDeepFloor)
            {
                // Keep the existing inspector offset meaningful while moving
                // its default anchor to the new physical top surface.
                groundFraction = ShelfVisualStandard.FloorArtFrontGroundFraction +
                    (shelfSurfaceOffset - ShelfVisualStandard.DefaultGroundFraction) *
                    ShelfVisualStandard.FloorArtPlacementRatio;
            }
            return true;
        }
        if (!config || !ShelfVisualStandard.UsesDeepFloor(config.board) || !boardFronts.TryGetValue(cell, out localFront))
            return false;
        localDepth = ShelfVisualStandard.FloorArtSurface / lastForeshorten;
        groundFraction = ShelfVisualStandard.FloorArtFrontGroundFraction +
            (shelfSurfaceOffset - ShelfVisualStandard.DefaultGroundFraction) *
            ShelfVisualStandard.FloorArtPlacementRatio;
        return true;
    }

    /// <summary>Cho hiện một mẫu sprite đã lưu, chỉ khi các ô còn khớp hình chữ nhật được soạn.</summary>
    public bool TryShowAuthored(ModularCargoCabinet cabinet, out Mesh framingMesh)
    {
        owner = cabinet;
        framingMesh = null;
        AuthoredShelf selected = null;
        if (cabinet.useArtCabinet && cabinet.shelf && authoredShelves.Length > 0 && TryGetRectangle(cabinet, out int rows, out int columns))
        {
            foreach (var candidate in authoredShelves)
            {
                if (candidate == null || candidate.rows != rows || candidate.columns != columns ||
                    !candidate.visual || !candidate.framingMesh) continue;
                selected = candidate;
                break;
            }
        }
        foreach (var candidate in authoredShelves)
        {
            if (candidate == null || !candidate.visual) continue;
            bool show = candidate == selected;
            if (candidate.visual.activeSelf != show) candidate.visual.SetActive(show);
        }
        bool presetChanged = selected != activeAuthoredShelf;
        activeAuthoredShelf = selected;
        if (selected == null) return false;

        var firstPlatform = selected.visual.transform.Find("Platforms/Platform_1");
        authoredDeepFloor = firstPlatform && ShelfVisualStandard.UsesDeepFloor(firstPlatform.GetComponent<SpriteRenderer>()?.sprite);
        framingMesh = selected.framingMesh;
        Hide();
        bool hadOffsets = floorOffset.Count > 0;
        floorOffset.Clear();
        boardFronts.Clear();
        LastResult = null;
        LastError = "";
        if (presetChanged || hadOffsets) RefreshAuthoredItems();
        cellIndex.Clear();
        return true;
    }

    private bool TryGetRectangle(ModularCargoCabinet cabinet, out int rows, out int columns)
    {
        rows = cabinet.shelf.childCount;
        columns = 0;
        for (int r = 0; r < rows; r++)
        {
            var row = cabinet.shelf.GetChild(r);
            if (!row.gameObject.activeSelf) return false;
            authoredRow.Clear();
            row.GetComponentsInChildren(true, authoredRow);
            if (r == 0) columns = authoredRow.Count;
            if (columns == 0 || authoredRow.Count != columns) return false;
            for (int c = 0; c < columns; c++)
            {
                var cell = authoredRow[c];
                if (!cell.gameObject.activeInHierarchy) return false;
                var position = cabinet.transform.InverseTransformPoint(cell.transform.position);
                var expected = new Vector3((c - (columns - 1) * .5f) * cabinet.columnPitch, 0,
                    ((rows - 1) * .5f - r) * cabinet.rowPitch);
                if ((position - expected).sqrMagnitude > .0001f) return false;
            }
        }
        return rows > 0;
    }

    /// <summary>Dựng art theo lưới ô của cabinet. Trả về false (và để cabinet dùng mesh cũ) nếu lưới không hợp lệ.
    /// localBounds: bao của art trong không gian local của cabinet, không làm tròn px (ổn định cho việc căn camera).</summary>
    public bool Build(ModularCargoCabinet cabinet, out Bounds localBounds)
    {
        localBounds = default;
        owner = cabinet;
        if (!cabinet || !cabinet.shelf || !config || !config.sideColumn || !config.midColumn || !config.board)
            return Fail("Thiếu cabinet, shelf hoặc sprite trong CabinetArtConfig.");

        // Lưới thật: mỗi con của shelf là một hàng; tính cả ô inactive để giữ đúng cột.
        var rowLengths = new List<int>();
        var centers = new List<Vector3>();
        cellIndex.Clear();
        foreach (Transform row in cabinet.shelf)
        {
            if (!row.gameObject.activeSelf) continue;
            var cells = row.GetComponentsInChildren<Cell>(true);
            for (int c = 0; c < cells.Length; c++) cellIndex[cells[c]] = new Vector2Int(rowLengths.Count, c);
            rowLengths.Add(cells.Length);
            foreach (var cell in cells) centers.Add(transform.InverseTransformPoint(cell.transform.position));
        }
        int rows = rowLengths.Count;
        if (!CabinetLayoutSolver.IsValid(rows, rowLengths, ShelfLimits.MaxRows, config.maxColumns, out var reason))
            return Fail(reason);
        int cols = rowLengths[0];

        // Bước ô đo từ Transform thật trong không gian cabinet (không giả định tỉ lệ shelf = cabinet).
        float colPitch = cols > 1 ? Mathf.Abs(centers[1].x - centers[0].x) : ScaledPitch(cabinet, ShelfVisualStandard.ColumnPitch);
        float rowPitch = rows > 1 ? Mathf.Abs(centers[cols].z - centers[0].z) : ScaledPitch(cabinet, ShelfVisualStandard.RowPitch);
        Vector3 origin = Vector3.zero;
        foreach (var c in centers) origin += c;
        origin /= centers.Count;

        var grid = new CabinetLayoutSolver.Grid
        {
            rows = rows, cols = cols, columnPitch = colPitch, rowPitch = rowPitch,
            floorFrontInset = ShelfVisualStandard.FloorFrontInset, floorDepth = cabinet.floorDepth,
            slotSpacing = ShelfVisualStandard.DisplayPointSpacing, slotsPerCell = 3,
            foreshorten = Foreshorten(), pixelsPerUnit = 0, availableHeight = AvailableHeight(colPitch)
        };
        lastAvailable = grid.availableHeight;
        // Bao không làm tròn: dùng cho căn camera, không đổi khi chỉ đổi tỉ lệ màn hình.
        var raw = CabinetLayoutSolver.Solve(grid, config, ShelfLimits.MaxRows);
        if (!raw.valid) return Fail(raw.reason);
        var b = raw.bounds;
        float f = grid.foreshorten;
        localBounds = new Bounds(origin + new Vector3(b.center.x, cabinet.planeHeight, b.center.y / f),
            new Vector3(b.width, .01f, b.height / f));

        lastGrid = grid; lastOrigin = origin; LastError = "";
        Refresh(true);
        return true;
    }

    public void Hide()
    {
        if (container) container.gameObject.SetActive(false);
    }

    private void OnValidate() => refreshAuthoredSurface = true;

    private void LateUpdate()
    {
        if (refreshAuthoredSurface)
        {
            refreshAuthoredSurface = false;
            if (activeAuthoredShelf != null && owner && owner.shelf) RefreshAuthoredItems();
        }
        // Chỉ làm tròn lại px khi camera đổi tỉ lệ (đổi màn hình / căn lại); không dựng lại mesh cabinet.
        if (!container || !container.gameObject.activeSelf || lastGrid.rows == 0) return;
        // Vùng trống đổi (đổi màn hình) → E có thể đổi → dựng lại cabinet để bounds/camera theo kịp.
        float available = AvailableHeight(lastGrid.columnPitch);
        if (owner && Mathf.Abs(available - lastAvailable) > 1e-3f)
        {
            var probe = lastGrid; probe.availableHeight = available;
            var res = CabinetLayoutSolver.Solve(probe, config, ShelfLimits.MaxRows);
            lastAvailable = available;
            if (res.valid && Mathf.Abs(res.riseExtra - lastRise) > 1e-4f) { owner.Rebuild(); return; }
            lastGrid.availableHeight = available;
        }
        float ppu = PixelsPerUnit(), fs = Foreshorten();
        if (Mathf.Abs(ppu - lastPpu) > .01f || Mathf.Abs(fs - lastForeshorten) > 1e-4f) Refresh(false);
    }

    private void RefreshAuthoredItems()
    {
        foreach (var cell in owner.shelf.GetComponentsInChildren<Cell>()) RefreshItemPresentation(cell);
    }

    private void Refresh(bool force)
    {
        var grid = lastGrid;
        grid.foreshorten = Foreshorten();
        grid.pixelsPerUnit = PixelsPerUnit();
        lastPpu = grid.pixelsPerUnit; lastForeshorten = grid.foreshorten;
        var result = CabinetLayoutSolver.Solve(grid, config, ShelfLimits.MaxRows);
        if (!result.valid) { Fail(result.reason); return; }
        LastResult = result;
        lastRise = result.riseExtra;
        EnsureContainer();
        container.gameObject.SetActive(true);
        // Container nằm trên mặt phẳng cabinet: trục Y của sprite → trục Z của cabinet, giãn 1/foreshorten
        // để art hiện đúng tỉ lệ dưới camera nghiêng.
        float plane = owner ? owner.planeHeight - planeOffset : 0;
        container.localPosition = new Vector3(lastOrigin.x, plane, lastOrigin.z);
        container.localRotation = Quaternion.Euler(90, 0, 0);
        container.localScale = new Vector3(1, 1 / grid.foreshorten, 1);

        int sortingLayer = owner ? owner.GetComponent<MeshRenderer>().sortingLayerID : 0;
        for (int i = 0; i < result.pieces.Count; i++)
        {
            var piece = result.pieces[i];
            var sr = Renderer(i);
            sr.sprite = piece.kind == CabinetLayoutSolver.PieceKind.Board ? config.board
                : piece.kind == CabinetLayoutSolver.PieceKind.Mid ? config.midColumn : config.sideColumn;
            sr.drawMode = SpriteDrawMode.Sliced;
            // Scale đều trên cả hai trục: viền 9-slice = px gốc × k theo cả ngang lẫn dọc (shrinkX = shrinkY).
            float s = result.unitsPerPixel * sr.sprite.pixelsPerUnit;
            var visualRect = piece.rect;
            if (piece.kind == CabinetLayoutSolver.PieceKind.Board && ShelfVisualStandard.UsesDeepFloor(sr.sprite))
            {
                s = ShelfVisualStandard.FloorArtUnitsPerPixel * sr.sprite.pixelsPerUnit;
                visualRect.height = ShelfVisualStandard.FloorArtSurface + ShelfVisualStandard.NormalShelfFrontFace;
                // Hide the tiny join under the existing wall edge. The stretched
                // middle has no end bevel or second vertical seam.
                var walls = result.wallFaces[piece.column];
                visualRect.xMin = walls.x - .002f;
                visualRect.xMax = walls.y + .002f;
            }
            sr.transform.localScale = new Vector3(piece.mirrored ? -s : s, s, 1);
            sr.size = visualRect.size / s;
            sr.transform.localPosition = new Vector3(visualRect.center.x, visualRect.center.y, 0);
            sr.sortingLayerID = sortingLayer;
            sr.sortingOrder = piece.sortingOrder;
            sr.gameObject.name = piece.kind + (piece.row >= 0 ? $"_r{piece.row}" : "") + $"_c{piece.column}";
            sr.gameObject.SetActive(true);
        }
        for (int i = result.pieces.Count; i < pool.Count; i++) if (pool[i]) pool[i].gameObject.SetActive(false);
        UpdateFloorOffsets(result, grid.foreshorten);
    }

    /// <summary>Lệch chỗ đứng theo từng ô = y slot của solver − y slot lưới cũ (đổi về z local).
    /// Nếu có thay đổi, cập nhật lại vị trí hiển thị/hitbox của item đang đứng trong ô (chỉ trình bày).</summary>
    private void UpdateFloorOffsets(CabinetLayoutSolver.Result result, float f)
    {
        bool changed = false;
        foreach (var pair in cellIndex)
        {
            if (!pair.Key) continue;
            int r = pair.Value.x, c = pair.Value.y;
            float z = (result.slots[r, c, 0].y - result.legacySlotY[r]) / f;
            if (Mathf.Abs(z) < 1e-5f) z = 0;
            if (!floorOffset.TryGetValue(pair.Key, out var old) || Mathf.Abs(old - z) > 1e-5f) changed = true;
            floorOffset[pair.Key] = z;
            // Board pieces follow the column pieces in row-major order.
            var board = result.pieces[result.wallFaces.Length + r * result.wallFaces.Length + c];
            float front = lastOrigin.z + (board.rect.yMin + ShelfVisualStandard.NormalShelfFrontFace) / f;
            if (!boardFronts.TryGetValue(pair.Key, out float oldFront) || Mathf.Abs(oldFront - front) > 1e-5f)
                changed = true;
            boardFronts[pair.Key] = front;
        }
        if (changed && Application.isPlaying) RefreshItemPresentation();
    }

    private void RefreshItemPresentation()
    {
        foreach (var pair in cellIndex)
            RefreshItemPresentation(pair.Key);
    }

    private static void RefreshItemPresentation(Cell cell)
    {
        if (!cell || !cell.LayersInitialized) return;
        foreach (var point in cell.GetSpawnPoints())
        {
            if (!point) continue;
            foreach (var item in point.GetAllItems())
            {
                if (!item) continue;
                var drag = item.GetComponent<ItemDrag>(); if (drag && drag.IsDragging) continue;
                var motion = item.GetComponent<CosmicCargo.Motion.ProductMotion>();
                if (motion && motion.enabled) motion.SetShelfDepth(item.ShelfDepth - cell.ActiveLayerIndex);
            }
        }
    }

    /// <summary>Chiều cao trống cho tủ ở scale 1, đổi về đơn vị S (đơn vị thiết kế / (331 / bước ô)).</summary>
    private float AvailableHeight(float columnPitch)
    {
        if (!bands) bands = FindFirstObjectByType<PremiumUiLayout>();
        if (!bands || columnPitch <= 0) return 0;
        float designPerUnit = ShelfVisualStandard.CellWidthDesignUnits / columnPitch;
        return bands.ShelfLocalRect.height > 0 ? bands.ShelfLocalRect.height / designPerUnit : 0;
    }

    private bool Fail(string reason)
    {
        LastError = reason;
        floorOffset.Clear();
        boardFronts.Clear();
        Hide();
        Debug.LogError("Tủ art module: " + reason + " Dùng lại tủ mesh cũ.", this);
        return false;
    }

    private void EnsureContainer()
    {
        if (container) return;
        var existing = transform.Find("Cabinet_Art");
        if (existing) container = existing;
        else
        {
            var go = new GameObject("Cabinet_Art");
            go.hideFlags = HideFlags.DontSave;
            container = go.transform;
            container.SetParent(transform, false);
        }
        pool.Clear();
        foreach (Transform child in container) { var sr = child.GetComponent<SpriteRenderer>(); if (sr) pool.Add(sr); }
    }

    private SpriteRenderer Renderer(int index)
    {
        while (pool.Count <= index)
        {
            var go = new GameObject("Piece", typeof(SpriteRenderer));
            go.hideFlags = HideFlags.DontSave;
            go.transform.SetParent(container, false);
            var sr = go.GetComponent<SpriteRenderer>();
            sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            sr.receiveShadows = false;
            pool.Add(sr);
        }
        return pool[index];
    }

    private Camera Cam => viewCamera ? viewCamera : Camera.main;

    /// <summary>sin của góc giữa mặt phẳng cabinet và hướng nhìn: độ co của trục z trên màn hình.</summary>
    private float Foreshorten()
    {
        var cam = Cam;
        if (!cam) return 1;
        float f = Mathf.Abs(Vector3.Dot(cam.transform.up, transform.forward.normalized));
        return f > .05f ? f : 1;
    }

    /// <summary>Số px màn hình trên 1 đơn vị local của cabinet (camera orthographic).</summary>
    private float PixelsPerUnit()
    {
        var cam = Cam;
        if (!cam || !cam.orthographic || cam.orthographicSize <= 0) return 0;
        return cam.pixelHeight / (2 * cam.orthographicSize) * Mathf.Abs(transform.lossyScale.x);
    }

    private float ScaledPitch(ModularCargoCabinet cabinet, float pitch)
    {
        float shelfScale = Mathf.Abs(cabinet.shelf.lossyScale.x), own = Mathf.Abs(transform.lossyScale.x);
        return own > 0 ? pitch * shelfScale / own : pitch;
    }

    private void OnDestroy()
    {
        if (!container) return;
        if (Application.isPlaying) Destroy(container.gameObject); else DestroyImmediate(container.gameObject);
    }
}
