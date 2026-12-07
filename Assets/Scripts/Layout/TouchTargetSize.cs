using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Đảm bảo vùng chạm tối thiểu theo kích thước vật lý (mặc định 48 dp ≈ 44 pt) mà không đổi hình vẽ:
/// mở rộng Graphic.raycastPadding của hình nhận chạm. Tính lại chỉ khi màn hình, dpi, scale hoặc kích thước đổi
/// (hoạt ảnh scale của popup vẫn giữ đúng kích thước vật lý). Không đổi layout, sự kiện hay thứ tự vẽ.
/// </summary>
[DisallowMultipleComponent, RequireComponent(typeof(RectTransform))]
public sealed class TouchTargetSize : MonoBehaviour
{
    [Tooltip("Hình nhận chạm. Để trống: targetGraphic của Selectable, hoặc Graphic trên chính object.")]
    [SerializeField] private Graphic target;
    [Tooltip("Vùng chạm tối thiểu theo dp (Android 48 dp, iOS 44 pt).")]
    [SerializeField, Min(0f)] private float minimumDp = UiDesignTokens.MinTouchDp;
    [Tooltip("Dự phòng khi thiết bị không báo dpi: kích thước tối thiểu theo đơn vị canvas (1080 rộng ≈ 360 dp).")]
    [SerializeField, Min(0f)] private float fallbackCanvasUnits = UiDesignTokens.MinTouchCanvasUnits;

    private Vector4 authoredPadding;
    private bool captured;
    private Vector3 lastScale, lastPosition;
    private Vector2 lastScreen, lastSize;
    private float lastDpi;
    private static readonly Vector3[] Corners = new Vector3[4];

    public float MinimumDp => minimumDp;

    private void OnEnable()
    {
        if (!target)
        {
            var selectable = GetComponent<Selectable>();
            target = selectable && selectable.targetGraphic ? selectable.targetGraphic : GetComponent<Graphic>();
        }
        if (target && !captured) { authoredPadding = target.raycastPadding; captured = true; }
        lastScreen = Vector2.zero;
        Refresh();
    }

    private void OnDisable()
    {
        if (target && captured) target.raycastPadding = authoredPadding;
    }

    private void LateUpdate() => Refresh();

    private void Refresh()
    {
        if (!target) return;
        var rt = target.rectTransform;
        var screen = new Vector2(Screen.width, Screen.height);
        var scale = rt.lossyScale;
        var size = rt.rect.size;
        var position = rt.position;
        if (screen == lastScreen && scale == lastScale && size == lastSize && position == lastPosition && Mathf.Approximately(Screen.dpi, lastDpi)) return;
        lastScreen = screen; lastScale = scale; lastSize = size; lastPosition = position; lastDpi = Screen.dpi;
        if (size.x <= 0f || size.y <= 0f) return;

        var canvas = target.canvas ? target.canvas.rootCanvas : null;
        if (!canvas) return;
        var scaler = canvas.GetComponent<CanvasScaler>();
        float referenceRatio = scaler && scaler.uiScaleMode == CanvasScaler.ScaleMode.ScaleWithScreenSize
            ? scaler.referenceResolution.x / 1080f : 1f;
        float minPixels = MinimumPixels(canvas.scaleFactor * referenceRatio);
        Camera cam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        rt.GetWorldCorners(Corners);
        Vector2 a = RectTransformUtility.WorldToScreenPoint(cam, Corners[0]), b = RectTransformUtility.WorldToScreenPoint(cam, Corners[2]);
        float pxPerUnitX = Mathf.Abs(b.x - a.x) / size.x, pxPerUnitY = Mathf.Abs(b.y - a.y) / size.y;
        if (pxPerUnitX <= 1e-5f || pxPerUnitY <= 1e-5f) return;
        float growX = Mathf.Max(0f, minPixels / pxPerUnitX - size.x) * .5f;
        float growY = Mathf.Max(0f, minPixels / pxPerUnitY - size.y) * .5f;
        float left = growX, right = growX, bottom = growY, top = growY;
        // Keep the enlarged area inside the safe area: shift growth to the opposite side instead of cutting it.
        var safe = Screen.safeArea;
        float x0 = Mathf.Min(a.x, b.x), x1 = Mathf.Max(a.x, b.x), y0 = Mathf.Min(a.y, b.y), y1 = Mathf.Max(a.y, b.y);
        Shift(ref left, ref right, (safe.xMin - (x0 - left * pxPerUnitX)) / pxPerUnitX, ((x1 + right * pxPerUnitX) - safe.xMax) / pxPerUnitX);
        Shift(ref bottom, ref top, (safe.yMin - (y0 - bottom * pxPerUnitY)) / pxPerUnitY, ((y1 + top * pxPerUnitY) - safe.yMax) / pxPerUnitY);
        target.raycastPadding = new Vector4(
            Mathf.Min(authoredPadding.x, -left), Mathf.Min(authoredPadding.y, -bottom),
            Mathf.Min(authoredPadding.z, -right), Mathf.Min(authoredPadding.w, -top));
    }

    /// <summary>
    /// Physical minimum in pixels: minimumDp by the reported dpi, raised to the canvas-unit floor (144 units at
    /// 1080 width ≈ 48 dp) when a device under-reports dpi, but never more than 1.5× the dp size (tablets).
    /// </summary>
    private float MinimumPixels(float scaleFactor)
    {
        float canvasPixels = fallbackCanvasUnits * scaleFactor;
        if (Screen.dpi <= 1f) return canvasPixels + 2f;
        float dpPixels = minimumDp * Screen.dpi / 160f;
        return Mathf.Max(dpPixels, Mathf.Min(canvasPixels, dpPixels * 1.5f)) + 2f;
    }

    // Moves growth from a side that crosses the safe edge (overflow > 0) to the other side, never below zero.
    private static void Shift(ref float low, ref float high, float overflowLow, float overflowHigh)
    {
        if (overflowLow > 0f) { float moved = Mathf.Min(low, overflowLow); low -= moved; high += moved; }
        if (overflowHigh > 0f) { float moved = Mathf.Min(high, overflowHigh); high -= moved; low += moved; low = Mathf.Max(0f, low); }
    }
}
