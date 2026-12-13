using System.Collections.Generic;
using System.Text.RegularExpressions;

/// <summary>
/// Every string the Level Editor shows, in Vietnamese, in one place. Game terms stay in English
/// (Level, Item, Cell, Lane, Layer, Storage, Booster, Combo, Seed) and so do item names. Messages that
/// come from runtime code (LevelAudit, LevelSolver) and from the generator are translated by
/// <see cref="Translate"/>.
/// </summary>
internal static class LevelEditorText
{
    // ---------------------------------------------------------------- window, list and toolbar

    private static readonly System.Globalization.CultureInfo Vietnamese = System.Globalization.CultureInfo.GetCultureInfo("vi-VN");

    public const string WindowTitle = "Trình sửa Level";
    public const string LevelsHeading = "Danh sách Level";
    public const string SearchLevels = "Tìm Level";
    public const string NoLevel = "Chưa chọn Level";
    public const string EmptyBoard = "Chọn một Level ở cột trái, hoặc bấm Mới để tạo Level.";
    public const string Unsaved = "Chưa lưu";
    public const string UnsavedQuestion = "Level có thay đổi chưa lưu. Lưu lại không?";
    public const string LevelOkTip = "Không có lỗi";
    public static string LevelErrorsTip(int count) => $"{count} lỗi";
    public static string LevelTitle(int number, string name) => $"{number}. {name}";
    public static string ReleaseNote(int released) => $"Game đang phát hành Level 1 đến {released}; các Level sau chưa được chơi.";
    public static string MissingLayout(string layout, string style) => $"Thiếu {layout} hoặc {style}.";

    public const string New = "Mới", NewTip = "Tạo Level mới";
    public const string Duplicate = "Nhân bản", DuplicateTip = "Nhân bản Level đang chọn";
    public const string Delete = "Xóa", DeleteTip = "Xóa Level đang chọn (có sao lưu trước)";
    public const string Up = "Lên", UpTip = "Đưa Level lên trên";
    public const string Down = "Xuống", DownTip = "Đưa Level xuống dưới";
    public const string Save = "Lưu", SaveTip = "Ghi Level vào asset (có sao lưu trước). Phím tắt Ctrl+S";
    public const string Revert = "Hoàn lại", RevertTip = "Bỏ các thay đổi chưa lưu";
    public const string RestoreBackup = "Khôi phục bản sao lưu", RestoreBackupTip = "Đưa bản sao lưu mới nhất về đè lên asset";
    public const string Restore = "Khôi phục";
    public const string Playtest = "Chơi thử", PlaytestTip = "Chơi kệ đang hiển thị trong Play Mode";
    public const string Solve = "Kiểm tra giải được", SolveTip = "Tìm bằng chứng kệ đang hiển thị giải được và xem từng đơn hoàn thành lúc nào (chạy nền, có nút Hủy)";
    public const string Cancel = "Hủy", CancelTip = "Dừng việc đang chạy";
    public const string Discard = "Bỏ thay đổi";
    public const string ShortcutsButton = "?";
    public const string ShortcutsTip = "Phím tắt: Ctrl+S lưu, Ctrl+Z hoàn tác, Ctrl+Y làm lại, 1 đến 9 chọn cọ gần dùng (chuyển sang Vẽ), " +
                                       "Esc về chế độ Chọn và bỏ chọn Cell, Delete xóa item đang chọn trong Cell.";
    public const string Heatmap = "Bản đồ độ sâu", HeatmapTip = "Tô màu mỗi Lane theo số Layer đang chứa item";
    public const string ZoomOut = "Thu nhỏ", ZoomOutTip = "Thu nhỏ bàn chơi";
    public const string ZoomIn = "Phóng to", ZoomInTip = "Phóng to bàn chơi";
    public static string ZoomPercent(int percent) => $"{percent}%";
    public static string ZoomFitted(int percent) => $"{percent}% (vừa khung)";
    public const string ZoomFittedTip = "Bàn chơi được thu nhỏ cho vừa bề ngang; nới rộng cửa sổ để phóng to lại";

    public static string DeleteQuestion(string name) => $"Xóa {name}? Một bản sao lưu được giữ trong Library.";
    public const string RevertQuestion = "Bỏ các thay đổi chưa lưu?";
    public static string RestoreQuestion(string name, string backup) => $"Khôi phục {name} từ bản sao lưu mới nhất ({backup})?";
    public const string NoBackupName = "chưa có", NoBackup = "Chưa có bản sao lưu";
    public static string SaveWithErrorsQuestion(int count, string first) => $"Level còn {count} lỗi đỏ, ví dụ: {first}\nVẫn lưu?";
    public static string Saved(string name) => $"Đã lưu {name}";
    public const string FixErrorsFirst = "Hãy sửa lỗi đỏ của Level trước";

    // Shortcut manager entry (Edit > Shortcuts).
    public const string ShortcutSave = "Trình sửa Level/Lưu";

    // ---------------------------------------------------------------- 1. shelf

    public const string SectionShelf = "Kệ";
    public static string ShelfPreset(int rows, int columns) => $"{rows}×{columns}";
    public static string ShelfPresetTip(int rows, int columns) => $"Kệ {rows} hàng × {columns} cột";
    public const string Rows = "Hàng", RowsTip = "Số hàng Cell (tối đa theo luật game)";
    public const string Columns = "Cột", ColumnsTip = "Số cột Cell (tối đa theo luật game)";
    public const string ShelfPreviewTip = "Hình xem trước của kệ: mỗi ô là một Cell";
    public const string Timer = "Thời gian (giây)", TimerTip = "0 dùng thời gian của scene";
    public const string Layers = "Số Layer";
    public static string LayersTip(int max) => $"Số Layer tối đa của mỗi Lane, từ 1 đến {max}";
    public const string LayersAuto = "Tự động", LayersAutoTip = "Số Layer bằng số item nhiều nhất của một Lane sau khi sinh";
    public const string Purpose = "Mục đích", PurposeTip = "Mục đích thiết kế của Level";
    public const string SectionLaneLimits = "Giới hạn item mỗi Lane";
    public const string LaneMin = "Tối thiểu", LaneMinTip = "Số item ít nhất của mỗi Lane";
    public const string LaneMax = "Tối đa", LaneMaxTip = "Số item nhiều nhất của mỗi Lane";
    public const string LaneAuto = "Tự động cân bằng", LaneAutoTip = "Tự tính từ tổng item và số Lane: các Lane chênh nhau tối đa 1 item";
    public const string LaneFree = "Lane trống", LaneFreeTip = "Số Lane để trống lúc bắt đầu, gom thành cả Cell. Người chơi chỉ đặt được item vào ô trống ở lớp trước, nên cần ít nhất 1";
    public static string LaneFreeActual(int planned, int onShelf, int items, int lanes) =>
        (planned > 0 ? $"Lane trống thực tế: {planned} khi sinh" + (planned == lanes - items ? $" (chỉ có {items} item cho {lanes} Lane)" : string.Empty) + ", " : "Lane trống thực tế: ") +
        $"{onShelf} trên kệ hiện tại";
    public const string LaneMinRaised = "Tối thiểu phải từ 1 item vì Lane có hàng không thể rỗng. Đã đổi về 1; muốn thêm Lane rỗng, hãy tăng Lane trống.";
    public static string LaneHint(int items, int lanes, int free, float mean) =>
        $"{items} item trên {lanes} Lane có hàng, {free} Lane trống: trung bình {mean.ToString("0.##", Vietnamese)} item mỗi Lane";
    public const string ProblemNoOrders = "Chưa có đơn hàng: hãy thêm đơn để biết cần bao nhiêu item.";
    public const string ProblemNoCells = "Kệ chưa có Cell hoạt động: hãy chọn kích thước kệ.";
    public const string ProblemNoFreeLane = "Cần ít nhất 1 Lane trống: người chơi chỉ đặt được item vào ô trống ở lớp trước.";
    public static string ProblemLayersAboveRule(int layers, int rule) => $"{layers} Layer vượt luật game ({rule} Layer). Hãy giảm số Layer.";
    public static string ProblemShelfTooSmall(int items, int lanes, int layers) =>
        $"Kệ không đủ chỗ: {items} item nhưng {lanes} Lane x {layers} Layer chỉ chứa {lanes * layers}. Hãy tăng kích thước kệ, thêm Layer hoặc bớt đơn.";
    public static string ProblemMinAboveMax(int min, int max) => $"Tối thiểu ({min}) lớn hơn tối đa ({max}). Hãy sửa lại giới hạn.";
    public static string ProblemMaxAboveLayers(int max, int layers) => $"Tối đa {max} item mỗi Lane vượt {layers} Layer. Hãy giảm tối đa hoặc tăng số Layer.";
    public static string ProblemMinTooHigh(int min, int lanes, int items) =>
        $"Tối thiểu {min} x {lanes} Lane = {min * lanes} item, nhiều hơn {items} item của đơn. Hãy giảm tối thiểu, thu nhỏ kệ hoặc thêm đơn.";
    public static string ProblemMaxTooLow(int max, int lanes, int items) =>
        $"Tối đa {max} x {lanes} Lane = {max * lanes} item, ít hơn {items} item của đơn. Hãy tăng tối đa hoặc tăng kích thước kệ.";

    public static string Resized(int items, int rows, int columns, int free) =>
        $"Đã chia lại {items} item vào kệ {ShelfPreset(rows, columns)}, {free} Lane trống. Nhấn Ctrl+Z để quay về kệ trước";
    /// <summary>Why the shelf kept its size: what the new one holds, and the smallest one that would do.</summary>
    public static string ResizeRefused(int rows, int columns, LevelShelfFiller.Plan plan, (int rows, int columns, int layers)? smallest)
    {
        int lanes = System.Math.Max(0, plan.Lanes - 1), perLane = System.Math.Min(plan.Max, plan.LayerCap);
        string text = $"Không đổi được, kệ giữ nguyên: kệ {ShelfPreset(rows, columns)} chứa tối đa {lanes * perLane} item " +
                      $"({lanes} Lane × {perLane} item, chừa 1 Lane trống), đang có {plan.Items} item.";
        int needed = lanes > 0 ? (plan.Items + lanes - 1) / lanes : int.MaxValue;
        if (needed <= LevelShelfFiller.MaxLayers && needed > perLane) text += $" Hãy cho mỗi Lane chứa tới {needed} item (tối đa và số Layer), hoặc chọn kệ lớn hơn.";
        return text + (smallest.HasValue
            ? $" Kệ nhỏ nhất chứa được: {ShelfPreset(smallest.Value.rows, smallest.Value.columns)}, cần {smallest.Value.layers} Layer."
            : " Không cỡ kệ nào chứa được với giới hạn hiện tại.");
    }
    public static string ResizeLimits(string problem) => "Không đổi được, kệ giữ nguyên. " + problem;

    // ---------------------------------------------------------------- 2. orders

    public const string SectionOrders = "Đơn hàng";
    public const string WaveSequence = "Dãy đợt", WaveSequenceTip = "Đợt của từng đơn theo thứ tự, cách nhau bằng dấu cách, ví dụ 0 0 0 1 1";
    public static string WaveError(LevelShelfFiller.WaveError error, int orders) =>
        error == LevelShelfFiller.WaveError.Count ? $"Dãy đợt cần đúng {orders} số, mỗi đơn một số. Đã giữ giá trị cũ." :
        error == LevelShelfFiller.WaveError.Negative ? "Đợt phải từ 0 trở lên. Đã giữ giá trị cũ." :
        "Dãy đợt chỉ gồm các số nguyên, ví dụ 0 0 0 1 1. Đã giữ giá trị cũ.";
    public static string WaveSummary(IEnumerable<(int wave, int count)> waves, int items)
    {
        var parts = new List<string>();
        // Counted from 1 for reading ("Đợt 1" is the first wave), while the fields hold the stored value from 0.
        foreach (var (wave, count) in waves) parts.Add($"Đợt {wave + 1}: {count} đơn");
        parts.Add($"Tổng item: {items}");
        return string.Join(" · ", parts);
    }
    public const string EmptyOrders = "Chưa có đơn hàng. Bấm + Thêm đơn; item của đơn mới là cọ đang chọn.";
    public const string OrderItem = "Item", Matches = "Ghép", Wave = "Đợt";
    public const string MatchesTip = "Số lần ghép 3 item";
    public const string WaveTip = "Đợt của đơn: các đơn cùng đợt xuất hiện cùng lúc";
    public const string OrderNoItem = "Chưa có item";
    public const string AddOrder = "+ Thêm đơn", AddOrderTip = "Thêm đơn với item là cọ đang chọn";
    public const string AddType = "+ loại", AddTypeTip = "Thêm loại item thứ hai cho đơn (cọ đang chọn)";
    public const string RemoveMark = "×";
    public const string DragOrderTip = "Kéo để đổi thứ tự đơn";
    public const string DeleteOrderTip = "Xóa đơn này";
    public const string RemoveItemTip = "Bỏ loại item này khỏi đơn";
    public const string RequirementTypeTip = "Bấm để chọn item (có ô tìm kiếm)";

    // ---------------------------------------------------------------- 3. main buttons

    public const string FillItems = "Sinh item", FillItemsTip = "Đặt item của mọi đơn lên kệ theo giới hạn item mỗi Lane (thay các item đang có)";
    public const string Reshuffle = "Sinh lại (xáo)", ReshuffleTip = "Xáo vị trí item trên toàn kệ, giữ số item mỗi Lane và mỗi loại";
    public const string HideFirstWave = "Ưu tiên giấu item của đơn đang hiện";
    public const string HideFirstWaveTip = "Item của các đơn ở đợt đầu được ưu tiên xếp xuống Layer sâu hơn";
    public static string FilledItems(int items) => $"Đã sinh {items} item";
    public const string Reshuffled = "Đã xáo lại vị trí item";
    public const string HideSkipped = "Không giấu được item của đợt đầu vì kệ còn quá ít Cell có hàng: giấu sẽ tạo sẵn bộ ba ở Layer trước. Đã bỏ qua bước giấu";
    public const string ReadyTriple = "Kệ có sẵn bộ ba ở Layer trước. Hãy Sinh lại hoặc giảm Lane trống";

    public const string FillUntil = "Sinh đến khi giải được";
    public const string FillUntilTip = "Sinh item lặp lại với đúng các giới hạn đang đặt, kiểm từng bố cục và dừng khi có bố cục chứng minh được là giải được. " +
                                       "Bố cục bị kẹt được đổi chỗ vài item trước khi bỏ. Ctrl+Z đưa kệ về như trước";
    public const string FillTries = "Số lần tối đa", FillTriesTip = "Số bố cục sinh thử nhiều nhất cho một lần bấm";
    public const string FillSeconds = "Tối đa (giây)", FillSecondsTip = "Thời gian nhiều nhất cho một lần bấm, gồm cả phần đo gợi ý khi không tìm được";
    public static string FillProgress(int tried, int tries, int proven) => $"đã thử {tried}/{tries} bố cục, {proven} chứng minh được";
    public const string FillAdvising = "chưa có bố cục nào, đang đo thử các gợi ý";
    private static string FillCount(LevelFillSearch.Result r) =>
        $"{r.Proven}/{r.Tries} bố cục chứng minh được ({(r.Tries > 0 ? 100 * r.Proven / r.Tries : 0)}%), {Seconds(r.ElapsedMilliseconds)}";
    public static string FillDone(LevelFillSearch.Result r) =>
        $"Đã sinh kệ giải được: thử {r.Tries} bố cục trong {Seconds(r.ElapsedMilliseconds)}. Nhấn Ctrl+Z để quay về kệ trước" +
        (r.HideSkipped ? ". " + HideSkipped : string.Empty) + (r.ReadyTriple ? ". " + ReadyTriple : string.Empty);
    public static string FillFailed(LevelFillSearch.Result r) =>
        $"Không tìm được kệ giải được sau {r.Tries} bố cục ({Seconds(r.ElapsedMilliseconds)}). Kệ giữ nguyên; xem gợi ý ở cột phải.";
    public static string FillSummary(LevelFillSearch.Result r) => r.Cells != null
        ? FillCount(r) + (r.Swaps > 0 ? $". Đã đổi chỗ {r.Swaps} cặp item để gỡ chỗ kẹt." : ".")
        : "Không tìm được kệ giải được: " + FillCount(r) + ". Giới hạn của bạn được giữ nguyên." + (r.Advice.Count > 0 ? " Gợi ý, đã đo thử:" : string.Empty);
    public static string FillAdvice(LevelFillSearch.Advice a, bool balanced)
    {
        string change = a.Change == LevelFillSearch.Change.MoreFreeLanes
            ? $"Tăng Lane trống từ {a.From} lên {a.To}" + (balanced ? $" (tắt {LaneAuto} để nhập)" : string.Empty)
            : a.Change == LevelFillSearch.Change.NoHiding ? $"Tắt \"{HideFirstWave}\"" : $"Bớt một đơn (còn {a.To})";
        return $"• {change}: {a.Proven}/{a.Tried} bố cục chứng minh được";
    }

    // ---------------------------------------------------------------- proof

    public const string SectionProof = "Kết quả từng đơn";
    public const string ProofHint = "Bấm Kiểm tra giải được để xem từng đơn hoàn thành ở nước thứ mấy.";
    public const string ProofSeconds = "Giới hạn kiểm (giây)", ProofSecondsTip = "Thời gian nhiều nhất cho một lần Kiểm tra giải được. Kệ dễ xong sớm hơn nhiều";
    public const string ProofOrder = "Đơn", ProofMove = "Nước", ProofSteps = "Bước dọn";
    public static string ProofMoveTip(bool proven) => proven ? "Đơn hoàn thành ở nước đi thứ mấy trên đường thắng" : "Đơn hoàn thành ở nước đi thứ mấy trong lượt chơi thử đi xa nhất";
    public const string ProofStepsTip = "Số bước dọn item che ít nhất để xong đơn, tính từ lúc đơn trước vừa xong. Chỉ để tham khảo, không chặn";
    public const string ProofNotFinished = "chưa";
    public static string ProofNeed(string name, int matches) => $"{name}: {matches} lần ghép";
    public static string ProofStepCount(LevelStepAnalysis.StepRange steps) => steps == null ? "–" : steps.Exact ? steps.Lower.ToString() : $"{steps.Lower}–{steps.Upper}";
    public static string ProofStage(LevelProver.Stage stage, int run) =>
        stage == LevelProver.Stage.Conditions ? "xét điều kiện cần" :
        stage == LevelProver.Stage.Playouts ? $"chơi thử, lượt {run + 1}" :
        stage == LevelProver.Stage.Solver ? "duyệt bằng bộ giải" : "ghi kết quả từng đơn";
    public static string ProofVerdict(LevelProver.Report r) =>
        r.Verdict == LevelProver.Verdict.Proven ? $"Giải được: {r.Moves.Count} nước" :
        r.Verdict == LevelProver.Verdict.Impossible ? "Chắc chắn không giải được" : "Chưa chứng minh được";
    public static string ProofDetail(LevelProver.Report r)
    {
        string time = Seconds(r.ElapsedMilliseconds);
        if (r.Verdict == LevelProver.Verdict.Proven)
            return $"Bằng chứng: đường đi tìm bằng {(r.Method == LevelProver.Method.Solver ? "bộ giải" : $"chơi thử (lượt {r.Runs})")} trong {time}, đã phát lại đúng luật tới lúc thắng. " +
                   $"Storage cao nhất {r.PeakStorage}/{GameManager.StorageCapacity}. Có thể còn đường ngắn hơn.";
        return r.Positions == 0 ? $"Phát hiện ngay ở bước xét điều kiện ({time})." : $"Đã thử {r.Runs} lượt chơi, xét {r.Positions.ToString("N0", Vietnamese)} thế trong {time}.";
    }
    /// <summary>The first Order that is stuck, and roughly why.</summary>
    public static string ProofCause(LevelProver.Report r)
    {
        string item = r.Type >= 0 ? ((ItemType)r.Type).ToString() : string.Empty, order = $"Đơn {r.Order + 1}";
        string buried = r.Count > 0 ? $"còn {r.Count} item cần ({item}) nằm ở Layer sau, dưới tối đa {r.Blockers} item khác" : "các item cần đã lộ ra nhưng chưa gom kịp";
        switch (r.Obstacle)
        {
            case LevelProver.Obstacle.MissingItems: return $"{order} không thể xong: kệ thiếu {r.Count} {item}.";
            case LevelProver.Obstacle.SpareItems: return $"Thừa {r.Count} {item} không đơn nào cần nên không thể dọn hết kệ.";
            case LevelProver.Obstacle.NoFreeSlot: return r.Verdict == LevelProver.Verdict.Impossible
                ? "Layer trước kín hết nên không có nước đi đầu tiên. Hãy để trống ít nhất 1 Lane."
                : $"Kẹt ở {order}: Layer trước hết ô trống; {buried}.";
            case LevelProver.Obstacle.Exhausted: return $"Đã duyệt hết mọi thế đi tới được mà không thế nào thắng. Đi xa nhất thì kẹt ở {order}.";
            case LevelProver.Obstacle.StorageFull: return $"Kẹt ở {order}: Storage đầy {r.Stored}/{GameManager.StorageCapacity} vì phải ghép trước item của đơn sau; {buried}.";
            default: return $"Kẹt ở {order}: {buried}. Storage đang giữ {r.Stored}/{GameManager.StorageCapacity}.";
        }
    }
    public static string ProofEnding(LevelProver.Report r) => r.Verdict == LevelProver.Verdict.Proven
        ? $"Cả {r.Orders.Length} đơn đều hoàn thành được."
        : $"Còn {r.Unfinished} đơn chưa chứng minh được" + (r.Unfinished < r.Orders.Length ? "; các đơn đã xong tính theo lượt chơi thử đi xa nhất." : ".");
    public static string ProofToast(LevelProver.Report r) => r.Verdict == LevelProver.Verdict.Proven
        ? $"{ProofVerdict(r)}, tìm trong {Seconds(r.ElapsedMilliseconds)}. {ProofEnding(r)}"
        : $"{ProofVerdict(r)}. {ProofCause(r)}";
    private static string Seconds(long milliseconds) => (milliseconds / 1000f).ToString("0.0", Vietnamese) + " giây";

    // ---------------------------------------------------------------- 4. selected Cell

    public const string SectionCell = "Cell đang chọn";
    public const string CellHint = "Bấm một Cell trên bàn để xem và chỉnh từng Layer của nó.";
    public const string FrontLayerName = "Layer 1 (trước)";
    public static string LayerName(int layer) => $"Layer {layer}";
    public const string LayerMinusEmptyTip = "Bỏ Layer cuối khi Layer đó trống";
    public const string RemoveItemButton = "Xóa item", RemoveItemButtonTip = "Xóa item đang chọn (hoặc chuột phải vào item). Phím Delete";
    public static string LaneCount(int lane, int count, bool first) => first ? $"Lane {lane}: {count} item" : $"Lane {lane}: {count}";
    public static string CellSlotTip(string name, int lane, int layer) => $"{name}, Lane {lane}, Layer {layer}. Kéo sang ô khác để đổi chỗ, chuột phải để xóa.";
    public static string CellEmptySlotTip(int lane, int layer) => $"Ô trống, Lane {lane}, Layer {layer}: thả item vào đây để chuyển sang.";

    // ---------------------------------------------------------------- 5. validity

    public const string SectionStatus = "Trạng thái";
    public const string Valid = "Hợp lệ";
    public static string StatusShelfTooSmall(int items, int capacity) => $"Kệ không đủ chỗ: đơn cần {items} item, kệ chứa tối đa {capacity}.";
    public static string StatusLayersAboveRule(int depth, int rule) => $"Có Lane sâu {depth} Layer, vượt luật {rule} Layer.";
    public const string StatusNoFreeLane = "Không còn Lane trống: lớp trước kín hết nên người chơi không đi được nước nào.";
    /// <summary>Which items are short or in excess, and by how many.</summary>
    public static string Mismatch(IReadOnlyList<LevelItemBalance.Difference> differences)
    {
        var parts = new List<string>();
        foreach (var d in differences)
            parts.Add($"{d.Type} {(d.Have < d.Need ? "thiếu" : "thừa")} {System.Math.Abs(d.Need - d.Have)} ({d.Have}/{d.Need})");
        return "Số item lệch so với đơn: " + string.Join(", ", parts) + ".";
    }
    public const string MismatchBlocks = "Chưa thể Lưu, Chơi thử hay Kiểm tra giải được cho tới khi khớp.";
    public const string TopUp = "Bù item cho khớp đơn";
    public const string TopUpTip = "Thêm item còn thiếu và bớt item thừa, giữ nguyên phần còn lại của kệ nhiều nhất có thể";
    public static string ToppedUp(int added, int removed) => $"Đã bù cho khớp đơn: thêm {added}, bớt {removed} item";
    public static string TopUpRefused(string problem) => "Không bù được, kệ giữ nguyên. " + problem;
    public static string StatusLane(int row, int column, int lane, int count, int min, int max) =>
        $"{CellName(row, column)} Lane {lane}: {count} item, ngoài giới hạn {min} đến {max}";
    public const string StatusLaneTip = "Bấm để chọn Cell này";

    // ---------------------------------------------------------------- jobs

    public const string ProgressStarting = "bắt đầu";
    public static string Progress(string job, string state, int seconds, int limit) => $"{job}: {state} ({System.Math.Min(seconds, limit)}/{limit} giây)";
    public const string ProgressGenerating = "Đang sinh bố cục", ProgressClosest = "Đang đo mục tiêu gần nhất đạt được";
    public static string ProgressLayouts(int found, int wanted) => $"Bố cục {found}/{wanted}";
    public const string Cancelled = "đã hủy hoặc hết thời gian";
    public static string JobFailed(string job, string error) => $"{job}: {error}";
    public static string JobCancelled(string job) => $"Đã hủy: {job}";
    public static string JobOutdated(string job) => $"Đã dừng {job} vì kệ hoặc đơn vừa thay đổi";
    public const string AlreadyPlaying = "Đang ở Play Mode.";
    public const string PlaytestCancelled = "Đã hủy chơi thử.";
    public static string PlaytestNeedsBoard(string scene) => $"Chơi thử cần một BoardManager trong {scene}.";

    // ---------------------------------------------------------------- board and palette

    public const string Palette = "Bảng item";
    public const string AddItemToPalette = "Thêm item", AddItemToPaletteTip = "Mở danh sách đầy đủ để chọn item khác làm cọ";
    public const string CloseCatalog = "Đóng danh sách";
    public const string SearchItems = "Tìm item", SearchItemsTip = "Lọc item theo tên";
    public static string SwatchTip(string name, int supply, int demand, int key) =>
        $"{name}: {supply} trên kệ, đơn cần {demand}. Bấm để vẽ bằng item này" + (key > 0 ? $". Phím {key}" : string.Empty);
    public static string ItemCount(int supply, int demand) => $"{supply}/{demand}";
    public const string LayerLabel = "Layer", FrontLayer = "1 (trước)";
    public static string EditLayerTip(int layer) => $"Hiện và sửa Layer {layer}";
    public const string SelectMode = "Chọn", SelectModeTip = "Bấm một Cell để chọn nó; kéo item để đổi chỗ. Phím Esc";
    public const string Paint = "Vẽ";
    public static string PaintTip(string brush) => $"Bấm ô trống để đặt {brush}, bấm item để vẽ lại; chọn một item ở Bảng item cũng chuyển sang Vẽ";
    public const string ActiveCellTip = "Cell hoạt động";
    public static string CellName(int row, int column) => $"H{row} C{column}";
    public const string Inactive = "không hoạt động";
    public static string CellInfo(int layers, int items) => $"{layers} Layer, {items} item";
    public const string LayerMinus = "Bớt Layer", LayerMinusTip = "Bỏ Layer sau cùng khi Layer đó đã trống";
    public static string LayerHasItems(int row, int column, int layer, int items) =>
        $"{CellName(row, column)}: Layer {layer} còn {items} item, bớt Layer sẽ làm mất item của đơn. Kệ giữ nguyên; hãy kéo item sang Lane khác trước.";
    public const string LayerPlus = "Thêm Layer", LayerPlusTip = "Hiện thêm một Layer";
    public const string FillLayer = "Lấp Layer", FillLayerTip = "Lấp Layer đang sửa bằng item của cọ, lấy từ chỗ khác trên kệ";
    public static string GatherShort(string name, int missing) =>
        $"Không lấp được, kệ giữ nguyên: còn thiếu {missing} {name} ở chỗ khác trên kệ. Muốn thêm item mới, hãy đặt từng ô ở chế độ Vẽ.";
    public const string Fill = "Lấp";
    public static string FillLaneTip(int lane) => $"Lấp Lane {lane} trên mọi Layer đang hiện, lấy item của cọ từ chỗ khác trên kệ";
    public const string OutOfDepthTip = "Ngoài số Layer của Cell; bấm Thêm Layer để đặt item ở đây";
    public static string SlotTip(string name, int layer, int deeper, int depth, bool paint) =>
        $"{name}, Layer {layer}. Phía sau còn {deeper} item." + (depth >= 0 ? $" Lane sâu {depth} Layer." : string.Empty) +
        (paint ? " Bấm để vẽ lại, kéo để đổi chỗ, chuột phải để xóa." : " Bấm để chọn Cell, kéo để đổi chỗ, chuột phải để xóa.");
    public static string EmptySlotTip(string brush) => $"Ô trống: bấm để đặt {brush}";
    public const string EmptySlotSelectTip = "Ô trống: chọn một item ở Bảng item (chế độ Vẽ) để đặt vào đây";
    public const string EmptyCellFirst = "Hãy xóa hết item của Cell trước khi tắt nó.";
    public const string Plus = "+";

    // ---------------------------------------------------------------- undo names

    public const string UndoPaint = "Vẽ item", UndoRemoveItem = "Xóa item", UndoMoveItem = "Đổi chỗ item";
    public const string UndoToggleCell = "Bật tắt Cell", UndoFillLayer = "Lấp Layer", UndoFillLane = "Lấp Lane";
    public const string UndoLevelSettings = "Thiết lập Level", UndoShelf = "Đổi kích thước kệ";
    public const string UndoRequirement = "Item của đơn", UndoWaves = "Đợt của đơn";
    public const string UndoAddOrder = "Thêm đơn", UndoRemoveOrder = "Xóa đơn", UndoMoveOrder = "Đổi thứ tự đơn";
    public const string UndoFillItems = "Sinh item", UndoFillUntil = "Sinh đến khi giải được", UndoTopUp = "Bù item cho khớp đơn", UndoReshuffle = "Sinh lại (xáo)";

    // ---------------------------------------------------------------- LevelAutoFit

    public static string TooFewLayouts(int found, int wanted) => $"Chỉ {found}/{wanted} bố cục đạt mục tiêu.";
    public static string CauseLabel(int order, int target, int best) => $"Đơn {order} (mục tiêu {target}, tốt nhất {(best >= 0 ? best.ToString() : "không có")})";
    public static string CauseOneLayer(string label) => $"{label}: kệ chỉ có một Layer nên không item nào của đơn bị che.";
    public static string CauseCeiling(string label, int depth, int ceiling) => $"{label}: vượt trần {ceiling} bước của kệ {depth} Layer.";
    public static string CauseFewLater(string label, int later) =>
        $"{label}: chỉ còn {later} item của các đơn sau để che nó, nên phần lớn chỉ item của chính nó che được.";
    public static string CauseShared(string label, string type, int other) =>
        $"{label}: dùng chung {type} với Đơn {other}, nên đơn trước luôn tìm được lối tắt qua item của nó.";
    public static string CauseShallow(string label) => $"{label}: tại thời điểm đó kệ không đủ item nằm sâu.";
    public static string SuggestSwap(int a, int b) => $"Đổi chỗ Đơn {a} và Đơn {b} (kèm mục tiêu).";
    public static string SuggestLower(int order, int from, int to) => $"Giảm mục tiêu của Đơn {order} từ {from} xuống {to}.";
    public static string LayerOpensNote(int width) => $"Một Layer chỉ mở khi đã dọn hết {width} item của nó, nên số bước tăng theo nhóm tối đa {width}.";
    public static string SuggestLayer(int row, int column, int width) =>
        $"Thêm một Layer cho Cell hàng {row}, cột {column} (lấy {width} item ở sau cùng của các Cell ít item nhất). " + LayerOpensNote(width);
    public static string SuggestDepthLimit(int depth) => $"Mọi Cell đã đủ {depth} Layer: thêm Cell hoặc item để che được nhiều hơn.";
    public static string SuggestTolerance(int tolerance) => $"Tăng dung sai lên {tolerance}.";
    public static string WarnNotTriple(string name, int supply, int width) => $"{name}: {supply} item, không chia hết cho {width}.";
    public static string WarnOrphan(string name, int supply) => $"{name}: {supply} item thừa, không đơn nào cần.";
    public static string WarnShort(string name, int need, int supply) => $"{name}: đơn cần {need} item, kệ chỉ có {supply}.";
    public static string WarnSurplus(string name, int extra) => $"{name}: thừa {extra} item so với đơn.";
    public static string WarnTargetCount(int targets, int orders) => $"{targets} mục tiêu bước cho {orders} đơn.";
    public static string WarnNegativeTarget(int order, int target) => $"Đơn {order}: mục tiêu âm {target}.";
    public static string WarnAboveCeiling(int order, int target, int depth, int ceiling) => $"Đơn {order}: mục tiêu {target} vượt trần {ceiling} của kệ {depth} Layer.";
    public const string WarnNoLayouts = "Đã có mục tiêu bước nhưng chưa có bố cục đã kiểm chứng: hãy Tự xếp.";
    public const string WarnStaleLayouts = "Bố cục đã kiểm chứng đã cũ (kệ, đơn hoặc mục tiêu đã đổi): hãy Tự xếp lại.";
    public static string FindingDeadEnd(string reason) => "Ngõ cụt: không chuỗi nước đi nào dọn hết Level. " + reason;
    public static string FindingStorage(int peak, int capacity) => $"Storage suýt tràn: lời giải tham chiếu dùng tới {peak}/{capacity} ô.";
    public const string ApplyNeedsSuccess = "Chỉ áp dụng được kết quả Tự xếp thành công.";

    // ---------------------------------------------------------------- runtime and generator messages

    private static readonly (Regex pattern, string replacement)[] Messages = Table(new[]
    {
        // LevelAudit
        (@"^Add at least one row\.$", "Thêm ít nhất một hàng."),
        (@"^Level number must be zero or positive\.$", "Số Level phải từ 0 trở lên."),
        (@"^Timer must be finite and nonnegative\. Zero inherits the scene timer\.$", "Thời gian phải hữu hạn và không âm. Giá trị 0 dùng thời gian của scene."),
        (@"^Row (\d+) requires at least one column\.$", "Hàng $1 cần ít nhất một cột."),
        (@"^Row (\d+), column (\d+) has no CellData\.$", "Hàng $1, cột $2 thiếu dữ liệu Cell."),
        (@"^Row (\d+), column (\d+), lane (\d+) has no stack\.$", "Hàng $1, cột $2, Lane $3 thiếu ngăn xếp."),
        (@"^Row (\d+), column (\d+) is inactive but contains cargo\.$", "Hàng $1, cột $2 không hoạt động nhưng còn item."),
        (@"^Row (\d+), column (\d+) uses unsupported product ID (-?\d+)\.$", "Hàng $1, cột $2 dùng mã item không hỗ trợ $3."),
        (@"^No playable products on the board\.$", "Bàn không có item nào chơi được."),
        (@"^Depth above three needs an explicit visibility and reveal playtest\.$", "Sâu hơn 3 Layer cần chơi thử riêng về hiển thị và lộ Layer."),
        (@"^Odd/even row widths use different column origins\..*$", "Các hàng dài ngắn khác nhau sẽ lệch cột. Dùng hàng cùng độ dài với Cell không hoạt động để tạo khoảng trống."),
        (@"^Shelf is (\d+) rows x (\d+) columns with (\d+) active cells; limit is (\d+) rows x (\d+) columns and (\d+) active cells\..*$",
            "Kệ $1 hàng x $2 cột với $3 Cell hoạt động; giới hạn là $4 hàng x $5 cột và $6 Cell. Hãy chia nhỏ hoặc thiết kế lại Level."),
        (@"^Order list is missing\..*$", "Thiếu danh sách đơn. Dùng danh sách rỗng cho đơn suy ra kiểu cũ."),
        (@"^Orders use the legacy product-ID derivation\..*$", "Đơn đang suy ra theo mã item kiểu cũ. Hãy nhập danh sách đơn rõ ràng cho Level chính thức."),
        (@"^Order (\d+) contains an invalid requirement\.$", "Đơn $1 có item không hợp lệ."),
        (@"^Order (\d+) merges repeated (\w+) requirements\.$", "Đơn $1 gộp các dòng $2 lặp lại."),
        (@"^Order (\d+) quantity overflows\.$", "Số lượng của Đơn $1 bị tràn."),
        (@"^Order (\d+) requires one or two distinct types\.$", "Đơn $1 phải có một hoặc hai loại item."),
        (@"^No Order demand\.$", "Chưa có đơn nào."),
        (@"^(\w+): (\d+) products and (\d+) requested matches cannot clear both board and Orders\.$", "$1: $2 item và $3 lần ghép được yêu cầu không thể vừa dọn bàn vừa xong đơn."),
        (@"^Row (\d+), column (\d+) starts with a ready triple; it only matches after two extra moves\.$", "Hàng $1, cột $2 có sẵn bộ ba ngay từ đầu; nó chỉ ghép được sau hai nước thừa."),
        (@"^Order step targets list (\d+) values for (\d+) Orders\.$", "Danh sách mục tiêu có $1 giá trị cho $2 đơn."),
        (@"^Order (\d+) step target (-?\d+) cannot be negative\.$", "Mục tiêu $2 của Đơn $1 không được âm."),
        (@"^Order step targets have no verified layouts yet;.*$", "Đã có mục tiêu bước nhưng chưa có bố cục đã kiểm chứng; game dùng bố cục gốc cho tới khi sinh bố cục."),
        (@"^Verified layouts no longer match the shelf, Orders or step targets\..*$", "Bố cục đã kiểm chứng không còn khớp với kệ, đơn hoặc mục tiêu. Hãy sinh lại."),
        // LevelSolver and LevelStepAnalysis
        (@"^Correct structural errors before search\.$", "Hãy sửa lỗi cấu trúc trước khi giải."),
        (@"^Search budget must be positive\.$", "Ngân sách tìm kiếm phải dương."),
        (@"^Outside the bounded .*envelope.*$", "Level vượt giới hạn kích thước mà bộ giải xử lý được."),
        (@"^Time budget exhausted\.$", "Hết ngân sách thời gian."),
        (@"^State budget exhausted\.$", "Hết ngân sách trạng thái."),
        (@"^All reachable logical states exhausted\.$", "Đã duyệt hết mọi trạng thái đi tới được."),
        (@"^Reproducible logical solution, without Timer\.$", "Có lời giải tái lập được (không tính thời gian)."),
        (@"^Move (\d+) is not legal\.$", "Nước $1 không hợp lệ."),
        (@"^Move (\d+) overflows Storage\.$", "Nước $1 làm tràn Storage."),
        (@"^The reference path does not clear the level\.$", "Lời giải tham chiếu không dọn hết Level."),
        // LevelPlacementGenerator
        (@"^No attempt out of (\d+) produced exactly measured steps;.*$", "Trong $1 lần thử không lần nào đo được số bước chính xác; hãy tăng ngân sách chứng minh hoặc đơn giản hóa kệ."),
        (@"^None of the (\d+) achievable step vectors could be reproduced in (\d+) layouts;.*$", "Không bộ mục tiêu nào trong $1 bộ đạt được tái lập được trong $2 bố cục; hãy tăng số lần thử, dung sai, hoặc giảm số bố cục."),
        (@"^No layout met every step target after (\d+) attempts\. Order (\d+) \(target (\d+)\): no placement on this shelf reaches that many steps at that point of the level\..*$",
            "Sau $1 lần thử không bố cục nào đạt mọi mục tiêu. Đơn $2 (mục tiêu $3): không cách xếp nào trên kệ này đạt ngần ấy bước ở thời điểm đó. Hãy giảm mục tiêu, tăng dung sai hoặc làm kệ sâu hơn."),
        (@"^No layout met every step target after (\d+) attempts\. Order (\d+) \(target (\d+)\): every placement found leaves a shorter route\..*$",
            "Sau $1 lần thử không bố cục nào đạt mọi mục tiêu. Đơn $2 (mục tiêu $3): mọi cách xếp tìm được đều có đường ngắn hơn. Hãy giảm mục tiêu, tăng dung sai hoặc làm kệ sâu hơn."),
        (@"^No level to generate\.$", "Không có Level để sinh."),
        (@"^Need one step target per Order \((\d+)\), found (\d+)\.$", "Cần một mục tiêu cho mỗi đơn ($1), đang có $2."),
        (@"^Step tolerance cannot be negative\.$", "Dung sai không được âm."),
        (@"^Generator budgets must be positive\.$", "Ngân sách của bộ sinh phải dương."),
        (@"^Locks list (\d+) Cells for (\d+) active Cells\.$", "Danh sách khóa có $1 Cell cho $2 Cell hoạt động."),
        (@"^Locks of Cell (\d+) do not match its shape\.$", "Khóa của Cell $1 không khớp hình dạng của nó."),
        (@"^Order (\d+): target (-?\d+) cannot be negative\.$", "Đơn $1: mục tiêu $2 không được âm."),
        (@"^Order (\d+): target (\d+) exceeds what a (\d+)-layer shelf can require \((\d+)\)\.$", "Đơn $1: mục tiêu $2 vượt mức kệ $3 Layer có thể đòi ($4)."),
    });

    // ---------------------------------------------------------------- automatic generation

    public static string BatchNoConfig(string path) => $"Thiếu asset cấu hình độ khó: {path}";
    public const string BatchNoProfile = "Chưa có profile cho Level này";
    public static string BatchShape(int rows, int columns, int depth) => $"{rows}×{columns}, {depth} Layer";
    public static string BatchJump(float rise, float limit) => $"Điểm tăng {rise:0.0} so với Level trước (trần {limit:0.0})";
    public const string BatchAlreadyMet = "Đã sinh xong trong lần chạy này";
    public const string BatchExists = "Level đã có, không ghi đè";
    public static string BatchStarting(int count) => $"Bắt đầu sinh {count} Level";
    public static string BatchLevel(int level, int index, int count) => $"Đang sinh Level {level} ({index}/{count})";
    public const string BatchNoLayout = "Không hình dạng kệ nào cho ra bố cục";
    public static string BatchTimedOut(int seconds) => $"Quá {seconds} giây cho một Level";
    public static string BatchSearchCapped(int seconds) => $"Tìm bố cục khác nhau quá {seconds} giây, mục tiêu quá hiếm trên kệ này";
    public static string BatchLowered(string formula) => $"Hạ mục tiêu bước từ {formula} (kệ không chứa nổi)";
    public const string BatchRouteUnknown = "Bộ giải chưa tìm xong đường ngắn nhất, dùng đường của bộ sinh";
    public const string BatchLayoutOutside = "Có bố cục lệch mục tiêu bước";
    public static string BatchWidened(int tolerance) => $"Dung sai nới thành ±{tolerance} bước để có đủ bố cục";
    public static string BatchFewLayouts(int found, int wanted) => $"Kệ nhỏ chỉ có {found} bố cục khác nhau (yêu cầu {wanted})";
    public const string BatchStorageTight = "Storage sát giới hạn trên đường giải";
    public static string BatchScoreOff(float difference) => $"Điểm đo lệch {difference:+0.0;-0.0} so với mục tiêu";
    public static string BatchComponents(float moves, float staging, float reveal, float storage, float variety, float time) =>
        $"lượt {moves:0.0}, xếp tạm {staging:0.0}, lộ Layer {reveal:0.0}, Storage {storage:0.0}, loại item {variety:0.0}, thời gian {time:0.0}";
    public static string BatchRowLog(string line) => "Sinh level: " + line;
    public static string BatchDone(int met, int deviated, int failed, int skipped, string reason) =>
        $"Sinh level xong: {met} đạt, {deviated} lệch có ghi chú, {failed} lỗi, {skipped} bỏ qua" + (reason != null ? $". Dừng: {reason}" : string.Empty);
    public static string BatchMemory(long used, long heap, long free) => $"Sinh level: bộ nhớ Mono {used}/{heap} MB, ổ hệ thống còn {free} MB";
    public static string BatchDiskStop(long free) => $"ổ hệ thống chỉ còn {free} MB";
    public static string BatchMonoStop(long heap) => $"bộ nhớ Mono {heap} MB, hãy khởi động lại Unity";
    public static readonly string[] BatchRoles = { "khởi động", "tăng", "đỉnh", "nghỉ" };
    public static readonly string[] BatchStates = { "chưa sinh", "đang sinh", "đạt", "lệch có ghi chú", "bỏ qua", "lỗi" };
    public const string BatchCsvHeader = "level,vai_tro,diem_muc_tieu,diem_do,thanh_phan_diem,buoc_phuong_trinh,buoc_muc_tieu,buoc_dat,so_don,so_loai,so_item,ke,so_bo_cuc,timer,do_du_thoi_gian,so_luot_giai,storage_dinh,storage_du,ty_le_lop_dau,giay_sinh,trang_thai,ghi_chu";

    private const string FixErrorsPrefix = "Fix the level errors first: ";
    public const string UntranslatedPrefix = "Thông báo: ";

    private static (Regex, string)[] Table((string pattern, string replacement)[] rows)
    {
        var table = new List<(Regex, string)>(rows.Length);
        foreach (var (pattern, replacement) in rows) table.Add((new Regex(pattern, RegexOptions.CultureInvariant), replacement));
        return table.ToArray();
    }

    /// <summary>Vietnamese for a message from LevelAudit, LevelSolver or the generator; other text passes through.</summary>
    public static string Translate(string message)
    {
        if (string.IsNullOrEmpty(message)) return message;
        if (message.StartsWith(FixErrorsPrefix)) return FixErrorsFirst + ": " + Translate(message.Substring(FixErrorsPrefix.Length));
        foreach (var (pattern, replacement) in Messages)
            if (pattern.IsMatch(message)) return pattern.Replace(message, replacement);
        return Ascii(message) ? UntranslatedPrefix + message : message;
    }

    // Our own Vietnamese text always carries a non-ASCII letter; an all-ASCII message came from elsewhere.
    private static bool Ascii(string text)
    {
        foreach (char c in text) if (c > '\u007f') return false;
        return true;
    }
}
