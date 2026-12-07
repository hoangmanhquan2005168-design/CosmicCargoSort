using UnityEngine;

/// <summary>
/// Chỉ để xem trong Scene view: vẽ khung Safe Area, TopZone, MiddleZone, BottomZone và banner.
/// Không ảnh hưởng runtime hay build (phần vẽ nằm trong UNITY_EDITOR).
/// </summary>
[DisallowMultipleComponent]
public sealed class LayoutZonesGizmo : MonoBehaviour
{
    [SerializeField] private RectTransform safeArea;
    [Tooltip("Panel thấp nhất của cụm đầu (đáy TopZone), ví dụ OrderPanel.")]
    [SerializeField] private RectTransform topZoneBottom;
    [SerializeField] private RectTransform middleZone;
    [Tooltip("Panel cao nhất của cụm đáy (đỉnh BottomZone), ví dụ hàng slot đĩa.")]
    [SerializeField] private RectTransform bottomZoneTop;
    [SerializeField] private RectTransform bannerArea;
    [SerializeField] private bool drawGizmos = true;

#if UNITY_EDITOR
    private static readonly Vector3[] Corners = new Vector3[4];

    private void OnDrawGizmos()
    {
        if (!drawGizmos || !safeArea) return;
        safeArea.GetWorldCorners(Corners);
        Vector3 bl = Corners[0], tr = Corners[2];
        Draw(bl, tr, new Color(0f, 1f, 0f, .9f));                       // Safe Area
        if (topZoneBottom)
        {
            topZoneBottom.GetWorldCorners(Corners);
            Draw(new Vector3(bl.x, Corners[0].y, bl.z), tr, new Color(0f, .7f, 1f, .6f));   // TopZone
        }
        if (middleZone)
        {
            middleZone.GetWorldCorners(Corners);
            Draw(Corners[0], Corners[2], new Color(1f, .9f, 0f, .6f));                       // MiddleZone
        }
        if (bottomZoneTop)
        {
            bottomZoneTop.GetWorldCorners(Corners);
            Draw(bl, new Vector3(tr.x, Corners[2].y, tr.z), new Color(1f, .4f, 0f, .6f));   // BottomZone
        }
        if (bannerArea && bannerArea.rect.height > 0f)
        {
            bannerArea.GetWorldCorners(Corners);
            Draw(Corners[0], Corners[2], new Color(1f, 0f, 1f, .8f));                        // Banner
        }
    }

    private static void Draw(Vector3 min, Vector3 max, Color color)
    {
        Gizmos.color = color;
        var a = new Vector3(min.x, min.y, min.z); var b = new Vector3(max.x, min.y, min.z);
        var c = new Vector3(max.x, max.y, min.z); var d = new Vector3(min.x, max.y, min.z);
        Gizmos.DrawLine(a, b); Gizmos.DrawLine(b, c); Gizmos.DrawLine(c, d); Gizmos.DrawLine(d, a);
    }
#endif
}
