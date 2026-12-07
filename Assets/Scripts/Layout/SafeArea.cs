using UnityEngine;

[ExecuteAlways, RequireComponent(typeof(RectTransform))]
public class SafeArea : MonoBehaviour
{
    private RectTransform rectTransform;
    private Canvas canvas;
    private Rect lastSafeArea;
    private Vector2 lastViewport;
    private DrivenRectTransformTracker tracker;

    // Simulator can briefly report game-view dimensions and device safe-area pixels
    // from different frames. Use the matching canvas viewport during that handoff.
    public static Vector2 ViewportPixels(Canvas owner)
    {
        var screen = new Vector2(Screen.width, Screen.height);
        var safe = Screen.safeArea;
        if(safe.xMax <= screen.x + 1 && safe.yMax <= screen.y + 1) return screen;
        if(owner) {
            var pixels = owner.rootCanvas.pixelRect.size;
            if(pixels.x > 0 && pixels.y > 0 && safe.xMax <= pixels.x + 1 && safe.yMax <= pixels.y + 1) return pixels;
        }
        return screen;
    }
    private void OnEnable()
    {
        rectTransform=GetComponent<RectTransform>();
        canvas=GetComponentInParent<Canvas>();
        Refresh();
    }
    private void OnDisable() => tracker.Clear();
    private void Update()
    {
        if(Screen.safeArea!=lastSafeArea || ViewportPixels(canvas)!=lastViewport) Refresh();
    }
    private void Refresh()
    {
        var safe=Screen.safeArea;
        var viewport=ViewportPixels(canvas);
        if(viewport.x<=0 || viewport.y<=0 || safe.width<=0 || safe.height<=0 || safe.xMax>viewport.x+1 || safe.yMax>viewport.y+1) return;
        tracker.Clear();
        tracker.Add(this, rectTransform, DrivenTransformProperties.Anchors);
        rectTransform.anchorMin=new Vector2(Mathf.Clamp01(safe.xMin/viewport.x),Mathf.Clamp01(safe.yMin/viewport.y));
        rectTransform.anchorMax=new Vector2(Mathf.Clamp01(safe.xMax/viewport.x),Mathf.Clamp01(safe.yMax/viewport.y));
        lastSafeArea=safe;lastViewport=viewport;
    }
}
