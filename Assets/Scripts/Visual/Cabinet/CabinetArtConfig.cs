using UnityEngine;

/// <summary>
/// Số đo của bộ art tủ module (đơn vị px gốc của PNG) và tham số dựng tủ.
/// Mọi con số đều đo từ ảnh nguồn; đổi ảnh thì đo lại và cập nhật ở đây.
/// </summary>
[CreateAssetMenu(menuName = "Cosmic Cargo/Cabinet Art Config")]
public sealed class CabinetArtConfig : ScriptableObject
{
    [Header("Sprites (Sliced, Full Rect)")]
    public Sprite sideColumn;   // cột trái, mép phải hở; cột phải = lật ngang
    public Sprite midColumn;    // cột giữa có vương miện
    public Sprite board;        // tấm ván (9-slice: mặt trên kéo dọc, hai đầu cố định)

    [Header("Cột cạnh (px gốc)")]
    public float sideWidth = 399, sideHeight = 644;
    public float sideWall = 44;            // tường ngoài (gồm vát)
    public float sideTopZone = 84;         // từ đỉnh tới mép trên ô mở
    public float sideBottomZone = 78;      // đế dưới ô mở

    [Header("Cột giữa (px gốc)")]
    public float midWidth = 450, midHeight = 724;
    public float midWall = 48;
    public float midTopZone = 90;
    public float midBottomZone = 78;
    [Tooltip("(Cũ, không còn dùng) Ô mở gốc của ảnh cột giữa cao hơn cột cạnh 74 px; nay chiều cao ô mở giữa do crownTotalRise quyết định.")]
    public float midExtraHeadroom = 74;
    [Tooltip("Tổng độ nhô của đỉnh cột giữa so với đỉnh cột cạnh (px gốc, ở scale 1). Mặc định 7,2% bề rộng tự nhiên tủ 3 cột (1240 px) ≈ 89 px. " +
             "Phần thêm E = crownTotalRise − (midTopZone − sideTopZone) nâng cả dãy ván giữa để mọi ô có cùng chiều cao.")]
    public float crownTotalRise = 89.3f;

    /// <summary>Bề rộng tự nhiên tủ 3 cột (px gốc): 2 cột cạnh + cột giữa − 2 phần chui.</summary>
    public float NaturalThreeColumnWidth => 2 * sideWidth + midWidth - 2 * tuck;

    [Header("Ghép cột")]
    [Tooltip("Mép hở của cột cạnh chui dưới tường cột giữa thêm bao nhiêu px gốc (che phần bóng ở mép cắt).")]
    public float tuck = 4;

    [Header("Tấm ván (px gốc)")]
    public float boardHeight = 86;
    [Tooltip("Viền trên không kéo (gờ trên mặt ván).")]
    public float boardTopEdge = 2;
    [Tooltip("Phần dưới không kéo: gờ sáng phía trước + mặt trước + bóng đáy.")]
    public float boardFront = 60;
    [Tooltip("(Cũ) Không còn dùng: thay bằng boardEndOverlap tính từ mép trong đo được.")]
    public float boardWallOverlap = 2;
    [Tooltip("Đầu ván (cắt thẳng) phủ lên gờ tường bao nhiêu px gốc, tính từ mép trong đo được của tường.")]
    public float boardEndOverlap = 3;
    [Tooltip("Bù phần đế có sẵn trong ảnh cột khi xác định đường đáy chung của khung, theo px gốc.")]
    [Min(0)] public float columnBaseTuck = 64;
    [Tooltip("Nâng ván cuối khỏi viền đáy chung (px gốc). Khoảng nâng được chia đều giữa các hàng để mọi ô luôn cùng chiều cao.")]
    [Min(0)] public float bottomBoardLift = 14f;

    [Header("Mép trong đo được của tường (px gốc, nơi gờ tường kết thúc và vách nền bắt đầu)")]
    [Tooltip("Cột cạnh: mép trong của tường ngoài (đo ở giữa ô mở).")]
    public float sideInnerFace = 44;
    [Tooltip("Cột giữa: mép trong của tường trái.")]
    public float midInnerFaceLeft = 47;
    [Tooltip("Cột giữa: mép trong của tường phải (x đầu tiên sau vách nền).")]
    public float midInnerFaceRight = 403;

    [Header("Khoảng trên hàng đầu (đơn vị cabinet, theo mặt phẳng nhìn)")]
    public float headroom = 0;

    [Header("Vừa màn hình")]
    [Min(0)] public float marginDesignUnits = 24;
    [Range(.5f, 1f)] public float minFitScale = .85f;
    [Min(1)] public int maxColumns = 3;

    [Header("Thứ tự vẽ (dưới item: item 0, sâu -4/-8, bóng -1..-9)")]
    public int sideColumnOrder = -30;
    public int midColumnOrder = -29;
    public int boardOrder = -25;

    /// <summary>Hệ số đổi px gốc → đơn vị cabinet sao cho tường cột giữa nằm trên ranh giới ô:
    /// một bước ô (columnPitch) = ô mở giữa + một tường giữa.</summary>
    public float UnitsPerPixel(float columnPitch) => columnPitch / ((midWidth - 2 * midWall) + midWall);
}
