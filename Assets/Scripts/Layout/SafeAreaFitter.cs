using UnityEngine;

/// <summary>
/// Neo một RectTransform (kéo giãn full Canvas) theo Screen.safeArea, có bật/tắt từng cạnh và
/// padding thêm theo đơn vị canvas. Dùng lại cho các scene/popup sau này. Trong Editor có thể
/// nhận safe area giả lập (menu Cosmic Cargo/Layout/Simulate Device) để xem trước bố cục.
/// SceneMain vẫn dùng SafeArea có sẵn vì SceneMainVisualLayout cùng điều khiển rect đó.
/// </summary>
[ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(RectTransform))]
public sealed class SafeAreaFitter : MonoBehaviour
{
    [Tooltip("Né cạnh trên (tai thỏ, Dynamic Island, lỗ camera).")]
    [SerializeField] private bool fitTop = true;
    [Tooltip("Né cạnh dưới (vạch Home, thanh điều hướng).")]
    [SerializeField] private bool fitBottom = true;
    [Tooltip("Né cạnh trái (máy xoay ngang).")]
    [SerializeField] private bool fitLeft = true;
    [Tooltip("Né cạnh phải (máy xoay ngang).")]
    [SerializeField] private bool fitRight = true;
    [Tooltip("Padding thêm bên trong safe area (đơn vị canvas): trái, dưới, phải, trên.")]
    [SerializeField] private Vector4 padding = Vector4.zero;

#if UNITY_EDITOR
    /// <summary>Safe area giả lập theo tỉ lệ (0..1) cho Editor; null = dùng Screen.safeArea.</summary>
    public static Rect? EditorSimulatedNormalized;
#endif

    private RectTransform rectTransform;
    private Canvas canvas;
    private Rect lastNormalized;
    private Vector4 lastPadding;
    private float lastScale;
    private DrivenRectTransformTracker tracker;

    private void OnEnable()
    {
        rectTransform = (RectTransform)transform;
        canvas = GetComponentInParent<Canvas>();
        lastNormalized = default;
        Refresh();
    }

    private void OnDisable() => tracker.Clear();

    // Rất nhẹ: chỉ tính lại khi safe area, kích thước màn hình hoặc padding đổi.
    private void Update() => Refresh();

    /// <summary>Safe area theo tỉ lệ 0..1 của màn hình hiện tại (dùng chung cách xử lý Simulator của SafeArea).</summary>
    public static Rect CurrentNormalizedSafeArea(Canvas owner)
    {
#if UNITY_EDITOR
        if (EditorSimulatedNormalized.HasValue && !Application.isPlaying) return EditorSimulatedNormalized.Value;
#endif
        var viewport = SafeArea.ViewportPixels(owner);
        var safe = Screen.safeArea;
        if (viewport.x <= 0f || viewport.y <= 0f || safe.width <= 0f || safe.height <= 0f) return new Rect(0, 0, 1, 1);
        return Rect.MinMaxRect(Mathf.Clamp01(safe.xMin / viewport.x), Mathf.Clamp01(safe.yMin / viewport.y),
                               Mathf.Clamp01(safe.xMax / viewport.x), Mathf.Clamp01(safe.yMax / viewport.y));
    }

    private void Refresh()
    {
        if (!rectTransform) return;
        var normalized = CurrentNormalizedSafeArea(canvas);
        float scale = canvas ? canvas.rootCanvas.scaleFactor : 1f;
        if (normalized == lastNormalized && padding == lastPadding && Mathf.Approximately(scale, lastScale)) return;
        lastNormalized = normalized; lastPadding = padding; lastScale = scale;

        var min = new Vector2(fitLeft ? normalized.xMin : 0f, fitBottom ? normalized.yMin : 0f);
        var max = new Vector2(fitRight ? normalized.xMax : 1f, fitTop ? normalized.yMax : 1f);
        tracker.Clear();
        tracker.Add(this, rectTransform, DrivenTransformProperties.Anchors | DrivenTransformProperties.SizeDelta | DrivenTransformProperties.AnchoredPosition);
        rectTransform.anchorMin = min;
        rectTransform.anchorMax = max;
        // Padding theo đơn vị canvas: thu nhỏ rect vào trong từ mỗi cạnh.
        rectTransform.offsetMin = new Vector2(padding.x, padding.y);
        rectTransform.offsetMax = new Vector2(-padding.z, -padding.w);
    }
}
