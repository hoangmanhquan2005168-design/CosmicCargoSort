using UnityEngine;

/// <summary>
/// Đặt khoảng đệm từ mép trên Safe Area tới đỉnh nhìn thấy của cụm header, theo loại máy:
/// máy có tai thỏ / Dynamic Island / lỗ camera (safe area có inset trên) dùng đệm nhỏ, máy không có dùng đệm rộng hơn.
/// Cả cụm (Header, OrderPanel) dịch cùng một khoảng theo trục Y nên giữ nguyên khoảng cách bên trong;
/// không đổi kích thước hay rect con. Các layout có sẵn (PremiumUiLayout) tự giãn vùng shelf theo.
/// </summary>
[DisallowMultipleComponent, DefaultExecutionOrder(-30)]
public sealed class HeaderSafePadding : MonoBehaviour
{
    [Tooltip("Safe Area mà cụm header neo vào (Safe Area Panel).")]
    [SerializeField] private RectTransform safeArea;
    [Tooltip("Các panel của cụm header, neo mép trên Safe Area, dịch cùng nhau (Header, OrderPanel).")]
    [SerializeField] private RectTransform[] group = new RectTransform[0];
    [Tooltip("Các phần tử nhìn thấy cao nhất của header (Level, Timer, Pause). Đỉnh cao nhất là đỉnh header.")]
    [SerializeField] private RectTransform[] visualTop = new RectTransform[0];
    [Tooltip("Đệm từ mép dưới vùng che (mép trên Safe Area) tới đỉnh header khi máy có tai thỏ/Dynamic Island/lỗ camera (đơn vị canvas).")]
    [SerializeField, Min(0f)] private float headerTopPaddingNotch = 10f;
    [Tooltip("Đệm từ mép trên màn hình tới đỉnh header khi máy không có vùng che (đơn vị canvas).")]
    [SerializeField, Min(0f)] private float headerTopPaddingNoNotch = 18f;
    [Tooltip("Inset trên tối thiểu (pixel màn hình) để coi là máy có vùng che.")]
    [SerializeField, Min(0f)] private float notchThresholdPixels = 1f;

    private static readonly Vector3[] Corners = new Vector3[4];
    private Canvas canvas;
    private PremiumUiLayout regionLayout;
    private bool captured;
    private float[] authoredY = new float[0];
    private float authoredVisualGap;

    /// <summary>Khoảng cụm header đang được dịch lên so với vị trí thiết kế (đơn vị canvas).</summary>
    public float CurrentShift { get; private set; }
    /// <summary>Khoảng cách thiết kế từ mép trên Safe Area tới đỉnh nhìn thấy của header (đơn vị canvas).</summary>
    public float AuthoredVisualGap { get { Capture(); return authoredVisualGap; } }

    /// <summary>Khoảng dịch cho một loại máy (dùng cả cho công cụ đo trong Editor).</summary>
    public float ShiftFor(bool hasNotch) => Mathf.Max(0f, AuthoredVisualGap - (hasNotch ? headerTopPaddingNotch : headerTopPaddingNoNotch));

    private void Awake() => Capture();

    private void Capture()
    {
        if (captured || !safeArea) return;
        canvas = GetComponentInParent<Canvas>();
        if (canvas) regionLayout = canvas.GetComponent<PremiumUiLayout>();
        authoredY = new float[group.Length];
        for (int i = 0; i < group.Length; i++) authoredY[i] = group[i] ? group[i].anchoredPosition.y : 0f;
        float top = float.MinValue;
        foreach (var r in visualTop)
        {
            if (!r) continue;
            r.GetWorldCorners(Corners);
            top = Mathf.Max(top, safeArea.InverseTransformPoint(Corners[1]).y);
        }
        authoredVisualGap = top > float.MinValue ? safeArea.rect.yMax - top : 0f;
        captured = true;
    }

    private bool HasNotch()
    {
        var viewport = SafeArea.ViewportPixels(canvas);
        return viewport.y - Screen.safeArea.yMax > notchThresholdPixels;
    }

    private void LateUpdate()
    {
        Capture();
        if (!captured || (regionLayout && regionLayout.HasRegionLayout)) return;
        float shift = ShiftFor(HasNotch());
        if (Mathf.Approximately(shift, CurrentShift) && Mathf.Approximately(group.Length > 0 && group[0] ? group[0].anchoredPosition.y : 0f, (authoredY.Length > 0 ? authoredY[0] : 0f) + shift)) return;
        CurrentShift = shift;
        for (int i = 0; i < group.Length; i++)
        {
            if (!group[i]) continue;
            var p = group[i].anchoredPosition;
            group[i].anchoredPosition = new Vector2(p.x, authoredY[i] + shift);
        }
    }

    private void OnDisable()
    {
        if (!captured || (regionLayout && regionLayout.HasRegionLayout)) return;
        for (int i = 0; i < group.Length; i++)
            if (group[i]) group[i].anchoredPosition = new Vector2(group[i].anchoredPosition.x, authoredY[i]);
        CurrentShift = 0f;
    }
}
