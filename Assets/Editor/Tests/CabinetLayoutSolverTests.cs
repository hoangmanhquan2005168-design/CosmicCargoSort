using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

public sealed class CabinetLayoutSolverTests
{
    // Một đơn vị cabinet = 331/1.33 đơn vị thiết kế (cùng công thức SceneMainVisualLayout).
    private const float DesignPerUnit = ShelfVisualStandard.CellWidthDesignUnits / ShelfVisualStandard.ColumnPitch;
    // Dải trống cho tủ (đơn vị thiết kế, ShelfViewport đo live, đã trừ lề 27/bên) ở 1080x1920, 1080x2400, 1080x1600.
    private static readonly Vector2[] Bands = { new Vector2(1026, 827), new Vector2(1026, 1307), new Vector2(1242, 827) };

    private CabinetArtConfig art;

    [SetUp] public void SetUp() => art = ScriptableObject.CreateInstance<CabinetArtConfig>();
    [TearDown] public void TearDown() => Object.DestroyImmediate(art);

    private static CabinetLayoutSolver.Grid Grid(int rows, int cols, float ppu = 0, float availableDesignHeight = 0) => new CabinetLayoutSolver.Grid
    {
        rows = rows, cols = cols, columnPitch = ShelfVisualStandard.ColumnPitch, rowPitch = ShelfVisualStandard.RowPitch,
        floorFrontInset = ShelfVisualStandard.FloorFrontInset, floorDepth = ShelfVisualStandard.FloorDepth,
        slotSpacing = ShelfVisualStandard.DisplayPointSpacing, slotsPerCell = 3,
        foreshorten = Mathf.Sin(70 * Mathf.Deg2Rad), pixelsPerUnit = ppu,
        availableHeight = availableDesignHeight / DesignPerUnit
    };

    private static float SideTop(CabinetLayoutSolver.Result res, int cols)
    {
        for (int c = 0; c < cols; c++) if (res.pieces.Find(p => p.row < 0 && p.column == c).kind != CabinetLayoutSolver.PieceKind.Mid) return res.columnOpeningTop[c];
        return float.NaN;
    }

    private static int MidColumn(CabinetLayoutSolver.Result res) => res.pieces.Find(p => p.kind == CabinetLayoutSolver.PieceKind.Mid).column;

    private static IEnumerable<TestCaseData> Matrix()
    {
        for (int r = 1; r <= ShelfLimits.MaxRows; r++)
            for (int c = 1; c <= 3; c++)
                for (int s = 0; s < 3; s++)
                    yield return new TestCaseData(r, c, s).SetName($"Solve_{r}x{c}_screen{s}");
    }

    [TestCaseSource(nameof(Matrix))]
    public void Layout_IsConsistent(int rows, int cols, int screen)
    {
        var grid = Grid(rows, cols, 0, Bands[screen].y);
        var res = CabinetLayoutSolver.Solve(grid, art, ShelfLimits.MaxRows);
        Assert.IsTrue(res.valid, res.reason);

        // Vừa màn hình: hoặc vừa sau khi thu nhỏ trong [0.85, 1], hoặc solver báo không vừa (không cắt xén).
        var natural = res.bounds.size * DesignPerUnit;
        float scale = CabinetLayoutSolver.FitScale(natural, Bands[screen], art.minFitScale, out bool fits);
        Assert.That(scale, Is.InRange(art.minFitScale, 1f));
        if (fits) Assert.LessOrEqual(natural.x * scale, Bands[screen].x + .5f);
        if (fits) Assert.LessOrEqual(natural.y * scale, Bands[screen].y + .5f);
        // Thứ tự nhường: chỉ thu nhỏ khi E đã về 0.
        if (scale < 1f - 1e-4f && natural.y > Bands[screen].y) Assert.AreEqual(0, res.riseExtra, 1e-5f, "Phải giảm E về 0 trước khi thu nhỏ.");
        Assert.That(res.riseExtra, Is.InRange(0f, res.riseExtraMax + 1e-6f));
        if (cols == 1) Assert.AreEqual(0, res.riseExtraMax, 1e-6f, "Một cột giữa: E = 0.");

        // Cùng bước hàng cho mọi ô, kể cả cột giữa.
        for (int c = 0; c < cols; c++)
            for (int r = 0; r < rows; r++)
                Assert.AreEqual(res.columnRowPitch[0], res.bays[r, c].height, 1f / DesignPerUnit, $"Ô {r},{c} khác chiều cao chuẩn.");
        float lift = Mathf.Min(art.bottomBoardLift * res.unitsPerPixel, grid.rowPitch * grid.foreshorten * .25f);
        if (cols > 1)
        {
            int mid = MidColumn(res);
            float sideTop = SideTop(res, cols);
            Assert.AreEqual(res.riseExtra, res.columnOpeningTop[mid] - sideTop, 1e-4f, "Ô mở cột giữa phải cao hơn cột cạnh đúng E.");
            var midPiece = res.pieces.Find(p => p.kind == CabinetLayoutSolver.PieceKind.Mid);
            var sidePiece = res.pieces.Find(p => p.row < 0 && p.kind != CabinetLayoutSolver.PieceKind.Mid);
            Assert.AreEqual(res.riseExtra + (art.midTopZone - art.sideTopZone) * res.unitsPerPixel, midPiece.rect.yMax - sidePiece.rect.yMax, 1e-4f, "Đỉnh cột giữa phải cao hơn đỉnh cột cạnh đúng E + độ nhô sẵn của art.");
            Assert.AreEqual(res.columnRowPitch[sidePiece.column], res.columnRowPitch[mid], 1e-4f);
            for (int r = 0; r < rows; r++)
            {
                Assert.AreEqual(lift * (r + 1) / rows, res.slots[r, sidePiece.column, 0].y - res.legacySlotY[r], 1e-4f);
                Assert.AreEqual(res.riseExtra, res.slots[r, mid, 0].y - res.slots[r, sidePiece.column, 0].y, 1e-4f);
            }
        }
        // Khung giữ đường đáy chung, các ván giữa được nâng theo phần nhô trên.
        foreach (var col in res.pieces.FindAll(p => p.row < 0))
            Assert.AreEqual(res.openingBottom - lift - (art.sideBottomZone - CabinetLayoutSolver.BaseTuck(art)) * res.unitsPerPixel, col.rect.yMin, 1e-4f, "Các cột không chung đường đế.");

        // Mọi mảnh nằm trong bao.
        foreach (var p in res.pieces)
        {
            Assert.GreaterOrEqual(p.rect.xMin, res.bounds.xMin - 1e-4f);
            Assert.LessOrEqual(p.rect.xMax, res.bounds.xMax + 1e-4f);
            Assert.GreaterOrEqual(p.rect.yMin, res.bounds.yMin - 1e-4f);
            Assert.LessOrEqual(p.rect.yMax, res.bounds.yMax + 1e-4f);
        }

        // Cột: chỉ chồng nhau đúng phần chui dưới tường cột giữa (≤ tường giữa + tuck).
        var columns = res.pieces.FindAll(p => p.kind != CabinetLayoutSolver.PieceKind.Board);
        Assert.AreEqual(cols, columns.Count);
        float maxOverlap = (art.midWall + art.tuck) * res.unitsPerPixel + 1e-4f;
        for (int i = 1; i < columns.Count; i++)
            Assert.LessOrEqual(columns[i - 1].rect.xMax - columns[i].rect.xMin, maxOverlap, "Cột chồng quá phần tuck.");

        // Ván: mỗi hàng × mỗi cột một tấm, đặt theo bước hàng chung.
        for (int r = 0; r < rows; r++)
        {
            var boards = res.pieces.FindAll(p => p.kind == CabinetLayoutSolver.PieceKind.Board && p.row == r);
            Assert.AreEqual(cols, boards.Count);
            foreach (var b in boards)
                Assert.AreEqual(res.columnOpeningTop[b.column] - (r + 1) * res.columnRowPitch[b.column], b.rect.yMin, 1e-4f, $"Ván {r},{b.column} lệch bước hàng của cột.");
        }
        foreach (var b in res.pieces.FindAll(p => p.kind == CabinetLayoutSolver.PieceKind.Board && p.row == rows - 1))
        {
            var column = res.pieces.Find(p => p.row < 0 && p.column == b.column);
            float rise = column.kind == CabinetLayoutSolver.PieceKind.Mid ? res.riseExtra : 0f;
            Assert.AreEqual(res.openingBottom + rise, b.rect.yMin, 1e-4f);
            Assert.Greater(b.rect.yMin - column.rect.yMin, (art.sideBottomZone - CabinetLayoutSolver.BaseTuck(art)) * res.unitsPerPixel,
                $"Cột {b.column}: ván cuối phải chừa viền đáy.");
        }
        // Mỗi đầu ván phủ lên mép trong đo được của tường trong [0, boardEndOverlap], không lệch, không hở;
        // kiểm cả khi không làm tròn và khi làm tròn px (ppu thực tế ở 1080x1920).
        foreach (float ppu in new[] { 0f, 1080f / 4.3f, 173.37f })
        {
            var snapped = ppu > 0 ? CabinetLayoutSolver.Solve(Grid(rows, cols, ppu, Bands[screen].y), art, ShelfLimits.MaxRows) : res;
            float maxOver = art.boardEndOverlap * snapped.unitsPerPixel + 1e-4f;
            foreach (var b in snapped.pieces.FindAll(p => p.kind == CabinetLayoutSolver.PieceKind.Board))
            {
                var face = snapped.wallFaces[b.column];
                float overL = face.x - b.rect.xMin, overR = b.rect.xMax - face.y;
                Assert.That(overL, Is.InRange(-1e-4f, maxOver), $"ppu {ppu}: ván {b.row},{b.column} đầu trái lệch mép tường {overL / snapped.unitsPerPixel:F2} px gốc");
                Assert.That(overR, Is.InRange(-1e-4f, maxOver), $"ppu {ppu}: ván {b.row},{b.column} đầu phải lệch mép tường {overR / snapped.unitsPerPixel:F2} px gốc");
            }
        }

        // Slot nằm trong ô mở của chính nó (gồm cả bề rộng item ~0.13 mỗi bên).
        const float itemHalf = .13f;
        for (int r = 0; r < rows; r++)
            for (int c = 0; c < cols; c++)
                for (int j = 0; j < 3; j++)
                {
                    var bay = res.bays[r, c]; var s = res.slots[r, c, j];
                    Assert.GreaterOrEqual(s.x - itemHalf, bay.xMin, $"Slot {r},{c},{j} tràn trái ô.");
                    Assert.LessOrEqual(s.x + itemHalf, bay.xMax, $"Slot {r},{c},{j} tràn phải ô.");
                    Assert.That(s.y, Is.InRange(bay.yMin, bay.yMax), $"Slot {r},{c},{j} ngoài chiều dọc ô.");
                }
    }

    [Test]
    public void Output_IsDeterministic()
    {
        foreach (float avail in new[] { 0f, 827f, 1307f })
        {
            var a = CabinetLayoutSolver.Solve(Grid(3, 3, 120, avail), art, ShelfLimits.MaxRows);
            var b = CabinetLayoutSolver.Solve(Grid(3, 3, 120, avail), art, ShelfLimits.MaxRows);
            Assert.AreEqual(a.pieces.Count, b.pieces.Count);
            for (int i = 0; i < a.pieces.Count; i++) Assert.AreEqual(a.pieces[i].rect, b.pieces[i].rect);
            Assert.AreEqual(a.bounds, b.bounds);
            Assert.AreEqual(a.riseExtra, b.riseExtra);
            for (int r = 0; r < 3; r++) for (int c = 0; c < 3; c++) for (int j = 0; j < 3; j++) Assert.AreEqual(a.slots[r, c, j], b.slots[r, c, j]);
        }
    }

    [Test]
    public void CrownRise_DefaultsToConfiguredTotal_WhenRoomAllows()
    {
        // Không giới hạn chiều cao: đỉnh giữa cao hơn đỉnh cạnh đúng crownTotalRise (7,2% bề rộng tự nhiên 3 cột).
        Assert.AreEqual(.072f * art.NaturalThreeColumnWidth, art.crownTotalRise, .5f);
        foreach (int cols in new[] { 2, 3 })
        {
            var res = CabinetLayoutSolver.Solve(Grid(2, cols), art, ShelfLimits.MaxRows);
            var mid = res.pieces.Find(p => p.kind == CabinetLayoutSolver.PieceKind.Mid);
            var side = res.pieces.Find(p => p.row < 0 && p.kind != CabinetLayoutSolver.PieceKind.Mid);
            Assert.AreEqual(art.crownTotalRise * res.unitsPerPixel, mid.rect.yMax - side.rect.yMax, 1e-4f);
            Assert.AreEqual(res.riseExtraMax, res.riseExtra, 1e-6f);
        }
        Assert.AreEqual(0, CabinetLayoutSolver.Solve(Grid(2, 1), art, ShelfLimits.MaxRows).riseExtra, 1e-6f);
    }

    [Test]
    public void PixelSnapping_RoundsToWholePixels()
    {
        const float ppu = 173.37f;
        var res = CabinetLayoutSolver.Solve(Grid(2, 3, ppu), art, ShelfLimits.MaxRows);
        foreach (var p in res.pieces)
            foreach (var v in new[] { p.rect.xMin, p.rect.xMax, p.rect.yMin, p.rect.yMax })
                Assert.AreEqual(Mathf.Round(v * ppu), v * ppu, 1e-2f);
    }

    [Test]
    public void ThreeColumns_NaturalWidth_MatchesMeasuredArt()
    {
        // Đo trên art: cột cạnh 399 + cột giữa 450 + cột cạnh 399, trừ 2 × (phần chui tuck 4) ... = 1240 px gốc;
        // 1 px gốc = 331/402 đơn vị thiết kế (tường giữa nằm trên ranh giới ô) → 1021.
        var res = CabinetLayoutSolver.Solve(Grid(2, 3), art, ShelfLimits.MaxRows);
        Assert.AreEqual(1240f * ShelfVisualStandard.CellWidthDesignUnits / 402f, res.bounds.width * DesignPerUnit, 1f);
    }

    [Test]
    public void ColumnSets_FollowColumnCount()
    {
        var one = CabinetLayoutSolver.Solve(Grid(1, 1), art, ShelfLimits.MaxRows).pieces.FindAll(p => p.row < 0);
        Assert.AreEqual(CabinetLayoutSolver.PieceKind.Mid, one[0].kind);
        var two = CabinetLayoutSolver.Solve(Grid(1, 2), art, ShelfLimits.MaxRows).pieces.FindAll(p => p.row < 0);
        Assert.AreEqual(CabinetLayoutSolver.PieceKind.Mid, two[0].kind);
        Assert.AreEqual(CabinetLayoutSolver.PieceKind.SideRight, two[1].kind);
        Assert.IsTrue(two[1].mirrored);
        var three = CabinetLayoutSolver.Solve(Grid(1, 3), art, ShelfLimits.MaxRows).pieces.FindAll(p => p.row < 0);
        Assert.AreEqual(CabinetLayoutSolver.PieceKind.SideLeft, three[0].kind);
        Assert.AreEqual(CabinetLayoutSolver.PieceKind.Mid, three[1].kind);
        Assert.AreEqual(CabinetLayoutSolver.PieceKind.SideRight, three[2].kind);
    }

    [Test]
    public void Invalid_Grids_AreRejectedWithReason()
    {
        string reason;
        Assert.IsFalse(CabinetLayoutSolver.IsValid(0, new int[0], 4, 3, out reason)); Assert.IsNotEmpty(reason);
        Assert.IsFalse(CabinetLayoutSolver.IsValid(5, new[] { 3, 3, 3, 3, 3 }, 4, 3, out reason)); Assert.IsNotEmpty(reason);
        Assert.IsFalse(CabinetLayoutSolver.IsValid(2, new[] { 3, 2 }, 4, 3, out reason)); Assert.IsNotEmpty(reason);
        Assert.IsFalse(CabinetLayoutSolver.IsValid(1, new[] { 4 }, 4, 3, out reason)); Assert.IsNotEmpty(reason);
        Assert.IsTrue(CabinetLayoutSolver.IsValid(2, new[] { 3, 3 }, 4, 3, out reason));
        Assert.IsFalse(CabinetLayoutSolver.Solve(Grid(5, 3), art, ShelfLimits.MaxRows).valid);
    }

    // Vùng kệ (ShelfViewport) đo trong Play ở 1080x1920, 1170x2532, 1080x2400, 1080x1600 (đơn vị thiết kế).
    // Kệ 4×3 của L9/L10 phải vừa ở mọi kích thước này.
    private static readonly Vector2[] OwnerBands = { new Vector2(1026, 1025.5f), new Vector2(1026, 1441.8f), new Vector2(1026, 1504.6f), new Vector2(1242, 1024.6f) };

    [TestCase(0)] [TestCase(1)] [TestCase(2)] [TestCase(3)]
    public void FourByThree_FitsLiveViewportWithMargin(int screen)
    {
        var band = OwnerBands[screen];
        var res = CabinetLayoutSolver.Solve(Grid(4, 3, 0, band.y), art, ShelfLimits.MaxRows);
        Assert.IsTrue(res.valid, res.reason);
        var natural = res.bounds.size * DesignPerUnit;
        float scale = CabinetLayoutSolver.FitScale(natural, band, art.minFitScale, out bool fits);
        Assert.IsTrue(fits, $"4×3 {natural} không vừa {band}");
        Assert.Greater(scale, art.minFitScale, "4×3 không được phải dùng tới scale tối thiểu");
        Assert.GreaterOrEqual(band.y - natural.y * scale, 20f, "Dư địa dọc 4×3 phải ≥ 20 u");
        Assert.LessOrEqual(natural.x * scale, band.x + .5f);
    }

    [Test]
    public void FitScale_ClampsAndReports()
    {
        bool fits;
        Assert.AreEqual(1f, CabinetLayoutSolver.FitScale(new Vector2(500, 500), new Vector2(1000, 1000), .85f, out fits)); Assert.IsTrue(fits);
        Assert.AreEqual(.9f, CabinetLayoutSolver.FitScale(new Vector2(1000, 1000), new Vector2(900, 2000), .85f, out fits), 1e-4f); Assert.IsTrue(fits);
        Assert.AreEqual(.85f, CabinetLayoutSolver.FitScale(new Vector2(1000, 1000), new Vector2(500, 2000), .85f, out fits), 1e-4f); Assert.IsFalse(fits);
    }
}
