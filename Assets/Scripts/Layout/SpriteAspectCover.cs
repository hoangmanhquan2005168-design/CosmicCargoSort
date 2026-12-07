using UnityEngine;
using UnityEngine.UI;

[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(Image), typeof(AspectRatioFitter))]
public sealed class SpriteAspectCover : MonoBehaviour
{
    private Image artwork;
    private AspectRatioFitter fitter;
    private bool refreshPending;

    private void OnEnable()
    {
        artwork = GetComponent<Image>();
        fitter = GetComponent<AspectRatioFitter>();
        artwork.RegisterDirtyVerticesCallback(QueueRefresh);
        Canvas.preWillRenderCanvases += RefreshIfNeeded;
        QueueRefresh();
        RefreshIfNeeded();
    }

    private void OnDisable()
    {
        Canvas.preWillRenderCanvases -= RefreshIfNeeded;
        if (artwork)
            artwork.UnregisterDirtyVerticesCallback(QueueRefresh);
    }

    private void QueueRefresh() => refreshPending = true;

    private void RefreshIfNeeded()
    {
        if (!refreshPending)
            return;

        refreshPending = false;
        var sprite = artwork.overrideSprite;
        if (!sprite || sprite.rect.height <= 0f)
            return;

        float ratio = sprite.rect.width / sprite.rect.height;
        if (!Mathf.Approximately(fitter.aspectRatio, ratio))
            fitter.aspectRatio = ratio;
    }
}
