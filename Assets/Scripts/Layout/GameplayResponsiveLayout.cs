using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Defines the full-bleed regions shared by the background and content layout.
/// </summary>
[ExecuteAlways, DisallowMultipleComponent]
public sealed class GameplayResponsiveLayout : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private Canvas canvas;
    [SerializeField] private RectTransform safeArea;
    [SerializeField] private RectTransform layoutRoot;
    [SerializeField] private RectTransform headerRegion;
    [SerializeField] private RectTransform gameplayRegion;
    [SerializeField] private RectTransform boosterRegion;
    [SerializeField] private RectTransform footerRegion;
    [Tooltip("Existing stable content-band solver. Reused; this component does not replace gameplay layout logic.")]
    [SerializeField] private PremiumUiLayout contentLayout;

    [Header("Viewport diagnostics")]
    [SerializeField, Min(1f)] private float referenceWidth = 941f;
    [SerializeField, HideInInspector] private float referenceHeight = 1672f;
    [SerializeField, HideInInspector] private float headerHeight = 250.8f;
    [SerializeField, HideInInspector] private float gameplayHeight = 1086.8f;
    [SerializeField, HideInInspector] private float boosterHeight = 167.2f;
    [SerializeField, HideInInspector] private float footerHeight = 167.2f;

    [Header("Safe-area/content reserves")]
    [SerializeField, Min(0f)] private float minHeaderContentHeight = 196f;
    [SerializeField, Min(0f)] private float minBoosterContentHeight = 220f;
    [SerializeField, Min(0f)] private float minFooterContentHeight = 160f;
    [SerializeField] private bool warnWhenViewportCannotFit = true;

    private Rect lastSafeArea;
    private Vector2 lastViewport;
    private Vector2 lastCanvasSize;
    private bool initialized;
    private bool warned;
    private BannerReserve bannerReserve;
    private Vector3 lastEdges;

    public RectTransform SafeArea => safeArea;
    public RectTransform HeaderRegion => headerRegion;
    public RectTransform GameplayRegion => gameplayRegion;
    public RectTransform BoosterRegion => boosterRegion;
    public RectTransform FooterRegion => footerRegion;
    public bool IsViewportSupported { get; private set; } = true;
    public string ViewportStatus { get; private set; } = "Not measured";
    public int LayoutRevision { get; private set; }

    private void OnEnable()
    {
        initialized = false;
        if (safeArea) bannerReserve = safeArea.GetComponentInChildren<BannerReserve>(true);
        Canvas.willRenderCanvases -= SyncForRender;
        Canvas.willRenderCanvases += SyncForRender;
        Refresh();
    }

    private void OnDisable()
    {
        Canvas.willRenderCanvases -= SyncForRender;
        if (contentLayout) contentLayout.SetRegionEdges(Vector3.zero);
    }

    private void OnValidate()
    {
        initialized = false;
#if UNITY_EDITOR
        if (isActiveAndEnabled)
        {
            UnityEditor.EditorApplication.delayCall -= DelayedValidateRefresh;
            UnityEditor.EditorApplication.delayCall += DelayedValidateRefresh;
        }
#else
        if (isActiveAndEnabled) Refresh();
#endif
    }

#if UNITY_EDITOR
    private void DelayedValidateRefresh()
    {
        if (this && isActiveAndEnabled) Refresh();
    }
#endif

    private void LateUpdate() => Refresh();

    private void SyncForRender() => SyncBackgroundCanvas();

    public void Refresh()
    {
        if (!canvas) canvas = GetComponent<Canvas>();
        if (!canvas) return;
        SyncBackgroundCanvas();
        var viewport = global::SafeArea.ViewportPixels(canvas);
        var safe = Screen.safeArea;
        var canvasSize = canvas.rootCanvas ? canvas.rootCanvas.pixelRect.size : viewport;
        if (viewport.x < 1f || viewport.y < 1f || canvasSize.x < 1f || canvasSize.y < 1f) return;
        if (!contentLayout || !(canvas.transform is RectTransform canvasRect) ||
            safe.width <= 0f || safe.height <= 0f || safe.yMax > viewport.y + 1f) return;
        float banner = bannerReserve
            ? bannerReserve.ComputeTargetHeight(Screen.dpi, canvas.scaleFactor)
            : BannerReserve.DpToUnits(50f, Screen.dpi, canvas.scaleFactor);
        const float floorPadding = 12f;
        // Keep a visible floor below the booster band even when an Android device
        // reports a smaller dp-to-canvas banner height than the reference viewport.
        float footerReserve = Mathf.Max(minFooterContentHeight,
            banner > 0f ? banner + floorPadding : floorPadding);
        Vector3 edges = contentLayout.MeasureRegionEdges(canvasRect.rect.height, safe.yMax / viewport.y,
            safe.yMin / viewport.y, footerReserve);
        if (edges.z <= edges.y) return;
        bool geometryChanged = !initialized || viewport != lastViewport || safe != lastSafeArea ||
            canvasSize != lastCanvasSize || (edges - lastEdges).sqrMagnitude > 1e-9f;
        if (geometryChanged)
        {
            ApplyBackgroundBands(edges);
            lastEdges = edges;
            UpdateViewportStatus(viewport, safe);
            LayoutRevision++;
        }

        contentLayout.ApplyViewport(Mathf.RoundToInt(viewport.x), Mathf.RoundToInt(viewport.y), safe);
        lastViewport = viewport;
        lastSafeArea = safe;
        lastCanvasSize = canvasSize;
        initialized = true;
    }

    /// <summary>
    /// The background is intentionally kept on its own Canvas at sorting order -100,
    /// but it must use the exact same viewport geometry as the gameplay Canvas.
    /// Copying the scaler/rect geometry prevents the background bands from drifting
    /// off-screen on portrait aspect ratios while keeping the gameplay Canvas order
    /// and all input bindings untouched.
    /// </summary>
    private void SyncBackgroundCanvas()
    {
        if (!layoutRoot || !canvas) return;
        var backgroundCanvas = layoutRoot.GetComponentInParent<Canvas>();
        if (!backgroundCanvas || backgroundCanvas == canvas) return;

        // Keep the background canvas on the same camera plane as gameplay, just
        // behind it. A large legacy plane distance places the modular bands outside
        // the visible ScreenSpaceCamera range on portrait viewports.
        backgroundCanvas.renderMode = canvas.renderMode;
        backgroundCanvas.worldCamera = canvas.worldCamera;
        backgroundCanvas.planeDistance = Mathf.Max(0.1f, canvas.planeDistance - 0.1f);

        var sourceScaler = canvas.GetComponent<CanvasScaler>();
        var targetScaler = backgroundCanvas.GetComponent<CanvasScaler>();
        if (sourceScaler && targetScaler)
        {
            targetScaler.uiScaleMode = sourceScaler.uiScaleMode;
            targetScaler.referenceResolution = sourceScaler.referenceResolution;
            targetScaler.screenMatchMode = sourceScaler.screenMatchMode;
            targetScaler.matchWidthOrHeight = sourceScaler.matchWidthOrHeight;
            targetScaler.referencePixelsPerUnit = sourceScaler.referencePixelsPerUnit;
            targetScaler.physicalUnit = sourceScaler.physicalUnit;
            targetScaler.fallbackScreenDPI = sourceScaler.fallbackScreenDPI;
            targetScaler.defaultSpriteDPI = sourceScaler.defaultSpriteDPI;
        }

        var sourceRect = canvas.GetComponent<RectTransform>();
        var targetRect = backgroundCanvas.GetComponent<RectTransform>();
        if (!sourceRect || !targetRect) return;
        targetRect.anchorMin = sourceRect.anchorMin;
        targetRect.anchorMax = sourceRect.anchorMax;
        targetRect.pivot = sourceRect.pivot;
        targetRect.offsetMin = sourceRect.offsetMin;
        targetRect.offsetMax = sourceRect.offsetMax;
        targetRect.anchoredPosition = sourceRect.anchoredPosition;
        targetRect.sizeDelta = sourceRect.sizeDelta;
        targetRect.localRotation = sourceRect.localRotation;
        targetRect.localScale = sourceRect.localScale;
        var sourceLocal = sourceRect.localPosition;
        var targetLocal = targetRect.localPosition;
        targetRect.localPosition = new Vector3(sourceLocal.x, sourceLocal.y, targetLocal.z);
    }

    private void ApplyBackgroundBands(Vector3 edges)
    {
        contentLayout.SetRegionEdges(edges);
        SetFullBleedBand(footerRegion, 0f, edges.x);
        SetFullBleedBand(boosterRegion, edges.x, edges.y);
        SetFullBleedBand(gameplayRegion, edges.y, edges.z);
        SetFullBleedBand(headerRegion, edges.z, 1f);
        // The rear camera plane projects the top slightly inside the viewport.
        // Bleed only the outer edge so the header/gameplay seam stays aligned.
        if (headerRegion) headerRegion.offsetMax = new Vector2(0f, 12f);
        if (layoutRoot)
        {
            layoutRoot.anchorMin = Vector2.zero;
            layoutRoot.anchorMax = Vector2.one;
            layoutRoot.offsetMin = Vector2.zero;
            layoutRoot.offsetMax = Vector2.zero;
        }
    }

    private static void SetFullBleedBand(RectTransform region, float minY, float maxY)
    {
        if (!region) return;
        region.anchorMin = new Vector2(0f, Mathf.Clamp01(minY));
        region.anchorMax = new Vector2(1f, Mathf.Clamp01(maxY));
        region.offsetMin = Vector2.zero;
        region.offsetMax = Vector2.zero;
        region.pivot = new Vector2(.5f, .5f);
    }

    private void UpdateViewportStatus(Vector2 viewport, Rect safe)
    {
        float widthScale = viewport.x / Mathf.Max(1f, referenceWidth);
        float safeHeight = Mathf.Max(0f, safe.height / Mathf.Max(1f, canvas.rootCanvas ? canvas.rootCanvas.scaleFactor : 1f));
        float contentHeight = safeHeight;
        float required = minHeaderContentHeight + minBoosterContentHeight + minFooterContentHeight;
        IsViewportSupported = widthScale > 0.45f && contentHeight >= required;
        ViewportStatus = IsViewportSupported
            ? $"SUPPORTED {Mathf.RoundToInt(viewport.x)}x{Mathf.RoundToInt(viewport.y)}"
            : $"MIN SIZE WARNING {Mathf.RoundToInt(viewport.x)}x{Mathf.RoundToInt(viewport.y)}";
        if (warnWhenViewportCannotFit && !IsViewportSupported && !warned)
        {
            warned = true;
            Debug.LogWarning($"GameplayResponsiveLayout: {ViewportStatus}; keep content in Safe Area and compact spacing.", this);
        }
        else if (IsViewportSupported) warned = false;
    }
}
