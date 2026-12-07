using UnityEngine;

/// <summary>
/// Chừa chỗ cho banner quảng cáo ở đáy Safe Area và nâng cả nhóm panel đáy lên trên banner.
/// Nhóm panel (ví dụ BoosterPanel + hàng slot) được dời cùng một khoảng nên giữ nguyên khoảng
/// cách tương đối. Các layout có sẵn (PremiumUiLayout, SceneMainVisualLayout) tự co vùng giữa theo.
/// Chỉ đặt vị trí Y của panel; không đổi kích thước, parent hay logic gameplay.
/// </summary>
[DisallowMultipleComponent, DefaultExecutionOrder(-30)]
public sealed class BannerReserve : MonoBehaviour
{
    [Tooltip("Vùng banner: con của Safe Area, neo đáy, kéo giãn ngang. Chiều cao do component này đặt.")]
    [SerializeField] private RectTransform reserveArea;
    [Tooltip("Panel thấp nhất của nhóm đáy (BoosterPanel). Đáy panel này luôn nằm trên banner.")]
    [SerializeField] private RectTransform lowestPanel;
    [Tooltip("Các panel đáy khác dời theo cùng một khoảng (ví dụ hàng slot đĩa).")]
    [SerializeField] private RectTransform[] followers = new RectTransform[0];

    [Header("Chiều cao banner")]
    [Tooltip("Chiều cao banner dự phòng (dp) khi chưa có SDK hoặc banner chưa tải. Banner thích ứng trên điện thoại thường khoảng 50–60 dp.")]
    [SerializeField, Min(0f)] private float fallbackBannerDp = 50f;
    [Tooltip("Kẹp chiều cao dự phòng tối thiểu (đơn vị canvas).")]
    [SerializeField, Min(0f)] private float minBannerUnits = 90f;
    [Tooltip("Kẹp chiều cao dự phòng tối đa (đơn vị canvas).")]
    [SerializeField, Min(0f)] private float maxBannerUnits = 180f;
    [Tooltip("Khoảng hở giữa đỉnh banner và đáy panel thấp nhất (đơn vị canvas).")]
    [SerializeField, Min(0f)] private float panelGap = 12f;
    [Tooltip("Bật: luôn chừa chỗ banner (kể cả khi banner chưa hiện). Tắt: người chơi đã mua gỡ quảng cáo.")]
    [SerializeField] private bool reserveEnabled = true;
    [Tooltip("Khoảng chừa khi đã tắt quảng cáo (đơn vị canvas). Safe Area vẫn né vạch Home.")]
    [SerializeField, Min(0f)] private float minReserveUnits = 0f;

    [Header("Hiển thị")]
    [Tooltip("Thời gian chuyển mượt khi chiều cao banner đổi (giây, không phụ thuộc timeScale).")]
    [SerializeField, Min(0f)] private float smoothSeconds = .2f;
    [Tooltip("Cảnh báo khi UI bị co dưới tỉ lệ này so với khớp chiều rộng (máy màn ngắn).")]
    [SerializeField, Range(.3f, 1f)] private float minScaleWarning = .8f;
    [Tooltip("Chiều rộng reference của Canvas Scaler, dùng để tính tỉ lệ co ở máy ngắn.")]
    [SerializeField, Min(1f)] private float referenceWidth = 1080f;

    private Canvas canvas;
    private PremiumUiLayout regionLayout;
    private bool captured;
    private float authoredLowestBottom;
    private float[] authoredFollowerY = new float[0];
    private float lowestAuthoredY;
    private bool hasSdkHeight;
    private float sdkHeight;
    private float current = -1f;
    private bool warned;

    /// <summary>Chiều cao banner đang áp dụng (đơn vị canvas).</summary>
    public float CurrentHeight => Mathf.Max(0f, current);
    /// <summary>Khoảng nhóm đáy đang được nâng so với vị trí thiết kế (đơn vị canvas).</summary>
    public float CurrentLift { get; private set; }
    public bool ReserveEnabled => reserveEnabled;

    /// <summary>SDK quảng cáo gọi khi banner đã tải: chiều cao theo đơn vị canvas.</summary>
    public void SetBannerHeight(float canvasUnits)
    {
        hasSdkHeight = true;
        sdkHeight = Mathf.Max(0f, canvasUnits);
    }

    /// <summary>SDK trả chiều cao theo dp (Android) hoặc point (iOS): đổi sang đơn vị canvas.</summary>
    public void SetBannerHeightDp(float dp) => SetBannerHeight(DpToUnits(dp, Screen.dpi, ScaleFactor));

    /// <summary>Banner bị huỷ hoặc ẩn: quay lại chiều cao dự phòng (vẫn chừa chỗ nếu reserve bật).</summary>
    public void ClearBannerHeight() => hasSdkHeight = false;

    /// <summary>Bật/tắt chừa chỗ banner (ví dụ sau khi mua gỡ quảng cáo).</summary>
    public void SetReserveEnabled(bool enabled) => reserveEnabled = enabled;

    public static float DpToUnits(float dp, float dpi, float scaleFactor)
    {
        if (dpi <= 0f) dpi = 160f;
        if (scaleFactor <= 0f) scaleFactor = 1f;
        return dp * (dpi / 160f) / scaleFactor;
    }

    /// <summary>Chiều cao mục tiêu cho một màn hình (dùng cả cho công cụ đo trong Editor).</summary>
    public float ComputeTargetHeight(float dpi, float scaleFactor)
    {
        if (!reserveEnabled) return minReserveUnits;
        if (hasSdkHeight) return sdkHeight;
        return Mathf.Clamp(DpToUnits(fallbackBannerDp, dpi, scaleFactor), minBannerUnits, maxBannerUnits);
    }

    /// <summary>Áp dụng ngay một chiều cao, bỏ qua chuyển mượt (dùng khi đo hoặc khi vào scene).</summary>
    public void ApplyImmediate(float canvasUnits)
    {
        Capture();
        current = Mathf.Max(0f, canvasUnits);
        Apply(current);
    }

    private float ScaleFactor => canvas ? canvas.rootCanvas.scaleFactor : 1f;

    private void Awake() => Capture();

    private void Capture()
    {
        if (captured || !lowestPanel) return;
        canvas = GetComponentInParent<Canvas>();
        if (canvas) regionLayout = canvas.GetComponent<PremiumUiLayout>();
        lowestAuthoredY = lowestPanel.anchoredPosition.y;
        authoredLowestBottom = BottomOf(lowestPanel, lowestAuthoredY);
        authoredFollowerY = new float[followers.Length];
        for (int i = 0; i < followers.Length; i++)
            authoredFollowerY[i] = followers[i] ? followers[i].anchoredPosition.y : 0f;
        captured = true;
    }

    // Đáy panel tính trong hệ toạ độ neo đáy của Safe Area (panel neo y = 0).
    private static float BottomOf(RectTransform panel, float anchoredY) => anchoredY - panel.rect.height * panel.pivot.y;

    private void LateUpdate()
    {
        Capture();
        if (!captured) return;
        float target = ComputeTargetHeight(Screen.dpi, ScaleFactor);
        if (current < 0f || smoothSeconds <= 0f) current = target;
        else current = Mathf.MoveTowards(current, target, Mathf.Max(maxBannerUnits, 1f) / smoothSeconds * Time.unscaledDeltaTime);
        Apply(current);
        WarnIfShort();
    }

    private void Apply(float height)
    {
        if (reserveArea && !Mathf.Approximately(reserveArea.sizeDelta.y, height))
            reserveArea.sizeDelta = new Vector2(reserveArea.sizeDelta.x, height);
        if (!lowestPanel) return;
        if (regionLayout && regionLayout.HasRegionLayout)
        {
            // The responsive layout may become ready after the initial banner lift.
            // Remove only our previous offset once; otherwise it permanently consumes
            // shelf space even though CurrentLift reports zero.
            if (CurrentLift > 0f && regionLayout.PreservesAuthoredGeometry)
            {
                SetY(lowestPanel, lowestPanel.anchoredPosition.y - CurrentLift);
                for (int i = 0; i < followers.Length; i++)
                    if (followers[i]) SetY(followers[i], followers[i].anchoredPosition.y - CurrentLift);
            }
            CurrentLift = 0f;
            return;
        }

        // Nâng nhóm đáy vừa đủ để đáy panel thấp nhất nằm trên banner; không bao giờ thấp hơn vị trí thiết kế.
        float required = height > 0f ? height + panelGap : 0f;
        float lift = Mathf.Max(0f, required - authoredLowestBottom);
        CurrentLift = lift;
        SetY(lowestPanel, lowestAuthoredY + lift);
        for (int i = 0; i < followers.Length; i++)
            if (followers[i]) SetY(followers[i], authoredFollowerY[i] + lift);
    }

    private static void SetY(RectTransform panel, float y)
    {
        var p = panel.anchoredPosition;
        if (!Mathf.Approximately(p.y, y)) panel.anchoredPosition = new Vector2(p.x, y);
    }

    private void WarnIfShort()
    {
        if (warned || Screen.width <= 0) return;
        float widthMatched = Screen.width / referenceWidth;
        if (widthMatched > 0f && ScaleFactor / widthMatched < minScaleWarning)
        {
            warned = true;
            Debug.LogWarning($"Màn hình ngắn: UI đang co còn {ScaleFactor / widthMatched:P0} so với khớp chiều rộng.", this);
        }
    }

    private void OnDisable()
    {
        // Trả nhóm đáy về vị trí thiết kế khi tắt component.
        if (!captured || !lowestPanel || (regionLayout && regionLayout.HasRegionLayout)) return;
        SetY(lowestPanel, lowestAuthoredY);
        for (int i = 0; i < followers.Length; i++)
            if (followers[i]) SetY(followers[i], authoredFollowerY[i]);
        CurrentLift = 0f;
    }
}
