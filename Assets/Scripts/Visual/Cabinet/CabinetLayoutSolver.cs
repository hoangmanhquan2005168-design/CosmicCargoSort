using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Tính bố cục tủ module từ lưới ô gameplay. Thuần (không UI, không đổi Transform nào), dùng được trong EditMode test.
/// Không gian kết quả "S": gốc ở tâm lưới ô, x = trục x của cabinet, y = trục z của cabinet × foreshorten
/// (tức là đúng tỉ lệ như nhìn trên màn hình). Ô/slot gameplay KHÔNG do solver quyết định; solver chỉ đọc bước ô.
/// </summary>
public static class CabinetLayoutSolver
{
    public enum PieceKind { SideLeft, SideRight, Mid, Board }

    public struct Grid
    {
        public int rows, cols;
        public float columnPitch;       // khoảng cách tâm ô theo x (đơn vị cabinet)
        public float rowPitch;          // khoảng cách tâm hàng theo z (đơn vị cabinet)
        public float floorFrontInset;   // từ mép trước hàng tới mép trước sàn (theo z)
        public float floorDepth;        // độ sâu sàn (theo z)
        public float slotSpacing;       // khoảng cách hiển thị giữa các slot trong ô (theo x)
        public int slotsPerCell;
        public float foreshorten;       // sin(góc nghiêng camera); 1 = nhìn thẳng
        public float pixelsPerUnit;     // px màn hình trên 1 đơn vị S; <= 0 thì không làm tròn px
        public float availableHeight;   // chiều cao trống (đơn vị S) ở scale 1; > 0 thì E nhường trước để vừa
    }

    public struct Piece
    {
        public PieceKind kind;
        public int column, row;         // row = -1 với cột
        public Rect rect;               // không gian S
        public bool mirrored;
        public int sortingOrder;
    }

    public sealed class Result
    {
        public bool valid;
        public string reason = "";
        public float unitsPerPixel;
        public readonly List<Piece> pieces = new List<Piece>();
        public Rect[,] bays;            // [row, col] vùng ô mở nhìn thấy của từng hàng
        public Vector2[,,] slots;       // [row, col, slot] điểm đứng hàng trước (không gian S)
        public Rect bounds;             // bao toàn bộ art (không gian S)
        public Vector2[] wallFaces;     // [col] (x mép trong tường trái, x mép trong tường phải) đo được, không gian S
        public float[] columnOpeningTop;    // [col] mép trên ô mở của từng cột (S)
        public float[] columnRowPitch;      // [col] bước hàng dùng chung giữa mọi ô
        public float[] legacySlotY;         // [row] y slot theo lưới gameplay để tính độ bù hình ảnh
        public float riseExtra, riseExtraMax;   // E đã dùng / E tối đa (S)
        public float riseExtraPx;           // E đã dùng (px gốc)
        public float midSliceStretch;       // tỉ lệ kéo lát giữa của cột giữa
        public float openingTop, openingBottom;
    }

    /// <summary>Kiểm tra hình dạng lưới. rowLengths: số ô của từng hàng trong dữ liệu level.</summary>
    public static bool IsValid(int rows, IList<int> rowLengths, int maxRows, int maxColumns, out string reason)
    {
        reason = "";
        if (rows < 1) { reason = "Lưới không có hàng nào."; return false; }
        if (rows > maxRows) { reason = $"{rows} hàng vượt giới hạn {maxRows} hàng."; return false; }
        if (rowLengths == null || rowLengths.Count != rows) { reason = "Thiếu số ô của từng hàng."; return false; }
        int cols = rowLengths[0];
        for (int i = 0; i < rowLengths.Count; i++)
            if (rowLengths[i] != cols) { reason = $"Hàng {i} có {rowLengths[i]} ô, khác hàng 0 ({cols} ô); tủ module cần mọi hàng cùng số cột."; return false; }
        if (cols < 1) { reason = "Hàng không có ô nào."; return false; }
        if (cols > maxColumns) { reason = $"{cols} cột vượt giới hạn {maxColumns} cột."; return false; }
        return true;
    }

    /// <summary>Tỉ lệ thu nhỏ để vừa vùng trống: min(availW/natW, availH/natH) kẹp trong [minScale, 1].
    /// fits = false nếu ngay cả minScale vẫn không vừa.</summary>
    public static float FitScale(Vector2 natural, Vector2 available, float minScale, out bool fits)
    {
        if (natural.x <= 0 || natural.y <= 0 || available.x <= 0 || available.y <= 0) { fits = false; return 1; }
        float raw = Mathf.Min(available.x / natural.x, available.y / natural.y);
        fits = raw >= minScale - 1e-4f;
        return Mathf.Clamp(raw, minScale, 1f);
    }

    public static Result Solve(Grid grid, CabinetArtConfig art, int maxRows)
    {
        var result = new Result();
        var lengths = new int[Mathf.Max(0, grid.rows)];
        for (int i = 0; i < lengths.Length; i++) lengths[i] = grid.cols;
        int maxCols = art ? art.maxColumns : 3;
        if (!art) { result.reason = "Thiếu CabinetArtConfig."; return result; }
        if (!IsValid(grid.rows, lengths, maxRows, maxCols, out result.reason)) return result;
        if (grid.columnPitch <= 0 || grid.rowPitch <= 0 || grid.foreshorten <= 0 || grid.slotsPerCell < 1)
        { result.reason = "Bước ô, bước hàng, foreshorten và số slot phải dương."; return result; }

        float k = art.UnitsPerPixel(grid.columnPitch);
        result.unitsPerPixel = k;
        float f = grid.foreshorten;
        float rowS = grid.rowPitch * f, insetS = grid.floorFrontInset * f, depthS = grid.floorDepth * f;
        float midOpen = (art.midWidth - 2 * art.midWall) * k;           // bề rộng ô mở cột giữa
        float sideOpen = (art.sideWidth - art.sideWall) * k;            // phần hở của cột cạnh (gồm phần chui)

        float CellX(int c) => (c - (grid.cols - 1) * .5f) * grid.columnPitch;
        float CellY(int r) => ((grid.rows - 1) * .5f - r) * rowS;
        float FrontY(int r) => CellY(r) - rowS * .5f + insetS;          // mép trước sàn (thấp nhất trên màn hình)

        float frontS = art.boardFront * k, topEdgeS = art.boardTopEdge * k;
        // Giữ nguyên đường đáy khung và trần cột cạnh; nâng ván trong khoảng trống có sẵn.
        float frameBottomLine = Snap(FrontY(grid.rows - 1) - frontS, grid.pixelsPerUnit);
        float lift = Mathf.Clamp(art.bottomBoardLift * k, 0, rowS * .25f);
        result.openingBottom = frameBottomLine + lift;
        float sideOpenTop = frameBottomLine + grid.rows * rowS;
        result.openingTop = sideOpenTop;

        // Bộ cột theo số cột: 3 → [Trái, Giữa, Phải]; 2 → [Giữa, Phải]; 1 → [Giữa].
        var kinds = new PieceKind[grid.cols];
        if (grid.cols == 1) kinds[0] = PieceKind.Mid;
        else if (grid.cols == 2) { kinds[0] = PieceKind.Mid; kinds[1] = PieceKind.SideRight; }
        else
        {
            // Hơn 3 cột chỉ khi config cho phép: cột giữa lặp lại, hai đầu là cột cạnh.
            for (int c = 0; c < grid.cols; c++) kinds[c] = c == 0 ? PieceKind.SideLeft : c == grid.cols - 1 ? PieceKind.SideRight : PieceKind.Mid;
        }
        bool hasSide = grid.cols > 1;

        // Độ nhô cột giữa: tổng nhô (đỉnh giữa − đỉnh cạnh) = crownTotalRise; art đã nhô sẵn (dải trên giữa − dải trên cạnh).
        // Phần thêm E chỉ có khi có cột cạnh; E là thứ nhường đầu tiên khi không đủ chỗ (trước khi phải thu nhỏ).
        float artRise = art.midTopZone - art.sideTopZone;
        float eMax = hasSide ? Mathf.Max(0, art.crownTotalRise - artRise) * k : 0;
        float midTopAboveOpen = art.midTopZone * k;
        float bottomZone = (Mathf.Max(art.sideBottomZone, art.midBottomZone) - BaseTuck(art)) * k;
        float baseHeight = sideOpenTop - frameBottomLine + bottomZone;
        float heightNoE = baseHeight + Mathf.Max(hasSide ? art.sideTopZone * k : 0, midTopAboveOpen);
        float e = eMax;
        if (grid.availableHeight > 0 && heightNoE + eMax > grid.availableHeight)
            e = Mathf.Clamp(grid.availableHeight - heightNoE, 0, eMax);
        result.riseExtra = e; result.riseExtraMax = eMax;
        result.riseExtraPx = e / k;

        float midOpenTop = sideOpenTop + e;
        float bayPitch = (sideOpenTop - result.openingBottom) / grid.rows;
        result.columnOpeningTop = new float[grid.cols];
        result.columnRowPitch = new float[grid.cols];
        for (int c = 0; c < grid.cols; c++)
        {
            bool mid = kinds[c] == PieceKind.Mid;
            result.columnOpeningTop[c] = mid ? midOpenTop : sideOpenTop;
            result.columnRowPitch[c] = bayPitch;
        }
        result.legacySlotY = new float[grid.rows];
        for (int r = 0; r < grid.rows; r++) result.legacySlotY[r] = FrontY(r) + depthS * .25f;
        float openH = sideOpenTop - result.openingBottom;

        result.bays = new Rect[grid.rows, grid.cols];
        result.slots = new Vector2[grid.rows, grid.cols, grid.slotsPerCell];
        float minX = float.PositiveInfinity, maxX = float.NegativeInfinity, maxY = float.NegativeInfinity;
        float baseBottom = frameBottomLine - bottomZone;

        for (int c = 0; c < grid.cols; c++)
        {
            float cx = CellX(c);
            Rect rect; bool mirrored = false; int order;
            if (kinds[c] == PieceKind.Mid)
            {
                float w = art.midWidth * k;
                float top = result.columnOpeningTop[c] + art.midTopZone * k;
                float bottom = frameBottomLine - (art.midBottomZone - BaseTuck(art)) * k;
                rect = Rect.MinMaxRect(cx - w * .5f, bottom, cx + w * .5f, top);
                order = art.midColumnOrder;
                // Tỉ lệ kéo của lát giữa (chỉ lát giữa kéo; lát trên có dải vàng/bóng và lát dưới giữ nguyên).
                var border = art.midColumn ? art.midColumn.border : new Vector4(0, 81, 0, 139);
                float nativeSlice = art.midHeight - border.y - border.w;
                result.midSliceStretch = (rect.height / k - border.y - border.w) / Mathf.Max(1, nativeSlice);
            }
            else
            {
                // Mép hở chui dưới tường ngoài của cột giữa bên cạnh thêm 'tuck' px.
                bool left = kinds[c] == PieceKind.SideLeft;
                float neighbourOuter = left ? CellX(c + 1) - art.midWidth * k * .5f : CellX(c - 1) + art.midWidth * k * .5f;
                float w = art.sideWidth * k, tuck = art.tuck * k;
                float x0 = left ? neighbourOuter + tuck - w : neighbourOuter - tuck;
                float top = result.columnOpeningTop[c] + art.sideTopZone * k;
                float bottom = frameBottomLine - (art.sideBottomZone - BaseTuck(art)) * k;
                rect = Rect.MinMaxRect(x0, bottom, x0 + w, top);
                mirrored = !left;
                order = art.sideColumnOrder;
            }
            rect = Snap(rect, grid.pixelsPerUnit);
            result.pieces.Add(new Piece { kind = kinds[c], column = c, row = -1, rect = rect, mirrored = mirrored, sortingOrder = order });
            minX = Mathf.Min(minX, rect.xMin); maxX = Mathf.Max(maxX, rect.xMax); maxY = Mathf.Max(maxY, rect.yMax);
            baseBottom = Mathf.Min(baseBottom, rect.yMin);
        }

        // Mép trong đo được của từng tường. Phía tường giữa của cột cạnh là mép NGOÀI của cột giữa
        // (đó là mặt tường nhìn thấy từ ô cột cạnh), không phải mép sprite của chính cột cạnh.
        result.wallFaces = new Vector2[grid.cols];
        var columnRects = new Rect[grid.cols];
        foreach (var p in result.pieces) columnRects[p.column] = p.rect;
        for (int c = 0; c < grid.cols; c++)
        {
            var rc = columnRects[c];
            switch (kinds[c])
            {
                case PieceKind.Mid: result.wallFaces[c] = new Vector2(rc.xMin + art.midInnerFaceLeft * k, rc.xMin + art.midInnerFaceRight * k); break;
                case PieceKind.SideLeft: result.wallFaces[c] = new Vector2(rc.xMin + art.sideInnerFace * k, columnRects[c + 1].xMin); break;
                default: result.wallFaces[c] = new Vector2(columnRects[c - 1].xMax, rc.xMax - art.sideInnerFace * k); break;
            }
        }

        float overlap = art.boardEndOverlap * k;
        for (int r = 0; r < grid.rows; r++)
        {
            for (int c = 0; c < grid.cols; c++)
            {
                // Chung bước hàng; toàn bộ ván và slot cột giữa đi lên cùng trần cột.
                float top = result.columnOpeningTop[c], pitch = result.columnRowPitch[c];
                float boardBottom = top - (r + 1) * pitch;
                float rowTop = top - r * pitch;
                var bx = result.wallFaces[c];
                // Làm tròn px VÀO TRONG từ (mép - overlap): đầu ván luôn phủ lên gờ tường trong [0, overlap], không có khe chân tóc.
                var board = Rect.MinMaxRect(SnapUp(bx.x - overlap, grid.pixelsPerUnit), Snap(boardBottom, grid.pixelsPerUnit),
                    SnapDown(bx.y + overlap, grid.pixelsPerUnit), Snap(boardBottom + frontS + depthS + topEdgeS, grid.pixelsPerUnit));
                result.pieces.Add(new Piece { kind = PieceKind.Board, column = c, row = r, rect = board, sortingOrder = art.boardOrder });
                result.bays[r, c] = Rect.MinMaxRect(bx.x, boardBottom, bx.y, rowTop);
                float cx = CellX(c);
                // Slot: x giữ nguyên nhịp hiển thị cũ; y = mặt trên ván của chính cột + cùng độ lùi như cũ.
                for (int j = 0; j < grid.slotsPerCell; j++)
                    result.slots[r, c, j] = new Vector2(cx + (j - (grid.slotsPerCell - 1) * .5f) * grid.slotSpacing, boardBottom + frontS + depthS * .25f);
            }
        }
        result.bounds = Rect.MinMaxRect(minX, baseBottom, maxX, maxY);
        result.valid = openH > 0;
        if (!result.valid) result.reason = "Ô mở có chiều cao không dương.";
        return result;
    }

    /// <summary>Phần bù của bệ trong ảnh cột (px gốc) dùng để giữ đáy khung gọn.</summary>
    public static float BaseTuck(CabinetArtConfig art) =>
        Mathf.Clamp(art.columnBaseTuck, 0, Mathf.Min(Mathf.Min(art.sideBottomZone, art.midBottomZone), art.boardFront + art.boardTopEdge + 24));

    private static float Snap(float v, float ppu) => ppu > 0 ? Mathf.Round(v * ppu) / ppu : v;
    private static float SnapUp(float v, float ppu) => ppu > 0 ? Mathf.Ceil(v * ppu - 1e-4f) / ppu : v;
    private static float SnapDown(float v, float ppu) => ppu > 0 ? Mathf.Floor(v * ppu + 1e-4f) / ppu : v;
    private static Rect Snap(Rect r, float ppu) => ppu > 0 ? Rect.MinMaxRect(Snap(r.xMin, ppu), Snap(r.yMin, ppu), Snap(r.xMax, ppu), Snap(r.yMax, ppu)) : r;
}
