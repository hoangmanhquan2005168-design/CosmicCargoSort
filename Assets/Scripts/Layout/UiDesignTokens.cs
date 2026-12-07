/// <summary>
/// Token kích thước chung của UI (xem Docs/UI/COSMIC_CARGO_UI_UX_DESIGN_SYSTEM.md).
/// Đơn vị canvas theo tham chiếu 1080×1920. Với Canvas Match = 0 (theo chiều rộng), 1080 đơn vị ≈ 360 dp,
/// tức 3 đơn vị ≈ 1 dp/pt. Component dùng các giá trị này làm mặc định và vẫn chỉnh được trong Inspector.
/// </summary>
public static class UiDesignTokens
{
    public const float UnitsPerDp = 3f;

    // Khoảng cách (dp → đơn vị canvas = dp × 3).
    public const float SpaceXS = 4 * UnitsPerDp, SpaceS = 8 * UnitsPerDp, SpaceM = 12 * UnitsPerDp, SpaceL = 16 * UnitsPerDp,
                       SpaceXL = 24 * UnitsPerDp, SpaceXXL = 32 * UnitsPerDp, SpaceSection = 48 * UnitsPerDp;

    // Vùng chạm tối thiểu.
    public const float MinTouchDp = 48f;
    public const float MinTouchCanvasUnits = MinTouchDp * UnitsPerDp;
    public const float MinTouchGapDp = 8f;

    // Chữ (pt/dp). 11 là sàn tuyệt đối, không phải mặc định.
    public const float TextFloorDp = 11f, TextSecondaryDp = 12f, TextBodyDp = 14f, TextButtonDp = 16f, TextTitleDp = 24f;
}
