using UnityEngine;
using UnityEngine.UI;
using CosmicCargo.Player;

// Owns stable Safe Area bands only. No board geometry or gameplay-camera projection drives them.
[ExecuteAlways, DefaultExecutionOrder(-20)]
public sealed class PremiumUiLayout : MonoBehaviour
{
    // Kept for existing scene references; never used to place fixed panels.
    public Camera gameplayCamera;
    public Transform shelf;
    public RectTransform safeRoot, order, storage;
    public RectTransform header, boosters, shelfViewport;
    [Tooltip("Use the Order and Storage RectTransforms placed in the scene.")]
    public bool useAuthoredPanels;
    [Tooltip("Keep the board viewport between Order and Storage. Disable to place the viewport by hand.")]
    public bool fitShelfBetweenPanels = true;
    public float orderGap=36, storageBoosterGap=48, shelfMargin=36, horizontalInset=27;
    public int LayoutRevision { get; private set; }
    public Rect ShelfLocalRect { get; private set; }
    public bool HasRegionLayout => regionEdges != Vector3.zero && header && order && boosters;
    private Vector3 regionEdges;
    [Header("Gameplay content spacing (canvas units)")]
    [SerializeField, Min(0f)] private float hudTopPadding = 16f;
    [SerializeField, Min(0f)] private float hudRowGap = 14f;
    [SerializeField, Min(0f)] private float hudBottomPadding = 16f;
    [SerializeField, Min(0f)] private float boosterPadding = 20f;
    [SerializeField, Min(0f)] private float storageRegionGap = 18f;
    [SerializeField, Range(.65f, 1f)] private float boosterSize = .92f;
    [SerializeField, Range(.65f, 1f)] private float orderSize = .82f;
    [Tooltip("Giữ nguyên vị trí, kích thước và scale đã chỉnh trực tiếp trên các panel gameplay. Layout chỉ đọc bounds để tính Safe Area, background và shelf; không tự kéo panel về tọa độ mặc định.")]
    [SerializeField] private bool preserveAuthoredGeometry = true;
    public bool PreservesAuthoredGeometry => preserveAuthoredGeometry;
    private Graphic[] headerGraphics, boosterGraphics, storageGraphics;
    private Rect headerArt, boosterArt, storageArt;
    private int lastWidth,lastHeight;
    private Rect lastSafe,lastRoot;
    private Vector2 lastOrderSize,lastStorageSize,lastBoosterSize;
    private Vector3 lastOrderScale,lastStorageScale,lastBoosterScale;
    private Vector3 lastBoosterPosition,lastOrderPosition,lastStoragePosition;
    private Vector4 lastSettings;
    private bool lastAuthored, lastAutoShelf;
    private Rect lastShelf;
    private readonly Vector3[] corners=new Vector3[4];

    private void LateUpdate()
    {
        if(!safeRoot)return;
        var pixels=SafeArea.ViewportPixels(safeRoot.GetComponentInParent<Canvas>());
        ApplyViewport((int)pixels.x,(int)pixels.y,Screen.safeArea);
    }
    private void OnValidate() { lastWidth=0; }
    public void SetRegionEdges(Vector3 edges)
    {
        if (regionEdges == edges) return;
        if (!preserveAuthoredGeometry && HasRegionLayout && edges == Vector3.zero)
            header.localScale = order.localScale = boosters.localScale = Vector3.one;
        regionEdges = edges;
        lastWidth = 0;
    }

    public Vector3 MeasureRegionEdges(float screenHeight, float safeTop, float safeBottom, float bannerHeight)
    {
        if (!header || !boosters || !storage || screenHeight <= 0f) return Vector3.zero;
        headerGraphics ??= header.GetComponentsInChildren<Graphic>(true);
        boosterGraphics ??= boosters.GetComponentsInChildren<Graphic>(true);
        storageGraphics ??= storage.GetComponentsInChildren<Graphic>(true);
        Rect newHeader = VisualBounds(header, headerGraphics);
        Rect newBooster = VisualBounds(boosters, boosterGraphics, boosterFootprint: true);
        Rect newStorage = VisualBounds(storage, storageGraphics, traysOnly: true);
        if (VerticalBoundsChanged(headerArt, newHeader) ||
            VerticalBoundsChanged(boosterArt, newBooster) || VerticalBoundsChanged(storageArt, newStorage))
            lastWidth = 0;
        headerArt = newHeader;
        boosterArt = newBooster;
        storageArt = newStorage;
        float floor = safeBottom + bannerHeight / screenHeight;
        if (preserveAuthoredGeometry && safeRoot && order)
        {
            // Read authored geometry in the same Safe Area coordinate space as the
            // background. Moving a control must move its background boundary too.
            float headerBottom = Mathf.Min(ArtBounds(header, headerArt).yMin, StaticBounds(order, true).yMin);
            var grid = order.GetComponent<OrderTicketView>();
            if (grid && grid.CompactGrid)
                headerBottom = Mathf.Min(ArtBounds(header, headerArt).yMin, grid.ReservedGridBounds.yMin);
            Rect boosterBounds = ArtBounds(boosters, boosterArt);
            float screenBottom = safeRoot.rect.yMin - safeBottom * screenHeight;
            // Preserve authored geometry, but keep the full button footprint above
            // the footer/banner on shorter or differently scaled Android viewports.
            float lift = screenBottom + floor * screenHeight + boosterPadding - boosterBounds.yMin;
            if (Application.isPlaying && lift > .01f)
            {
                MoveCenterY(boosters, boosterBounds.center.y + lift, boosterArt);
                MoveCenterY(storage, ArtBounds(storage, storageArt).center.y + lift, storageArt);
                boosterBounds = ArtBounds(boosters, boosterArt);
            }
            float actualFloor = Mathf.Max(floor,
                (boosterBounds.yMin - boosterPadding - screenBottom) / screenHeight);
            float actualBoosterTop = (boosterBounds.yMax + boosterPadding - screenBottom) / screenHeight;
            float actualHeaderBottom = (headerBottom - hudBottomPadding - screenBottom) / screenHeight;
            return new Vector3(actualFloor, actualBoosterTop, actualHeaderBottom);
        }
        float authoredBoosterScale = preserveAuthoredGeometry && boosters
            ? Mathf.Abs(boosters.localScale.y) : boosterSize;
        float authoredOrderScale = preserveAuthoredGeometry && order
            ? Mathf.Abs(order.localScale.y) : orderSize;
        float boosterTop = floor + (boosterArt.height * authoredBoosterScale + 2f * boosterPadding) / screenHeight;
        // OrderPanel sits in its own row below the HUD; include its scaled height so the
        // modular background stops just below it.
        float orderHeight = order ? order.rect.height * authoredOrderScale : 0f;
        float headerHeight = headerArt.height + orderHeight + hudTopPadding + hudRowGap + hudBottomPadding;
        return new Vector3(floor, boosterTop, safeTop - headerHeight / screenHeight);
    }

    private static bool VerticalBoundsChanged(Rect previous, Rect current) =>
        Mathf.Abs(previous.yMin - current.yMin) > .05f || Mathf.Abs(previous.yMax - current.yMax) > .05f;

    private Rect VisualBounds(RectTransform panel, Graphic[] graphics, bool boosterFootprint = false, bool traysOnly = false)
    {
        float bottom = float.PositiveInfinity;
        float top = float.NegativeInfinity;
        if (boosterFootprint)
        {
            // The full button is the minimum footprint, including when its artwork
            // is dimmed/locked. Do not let visible child art shrink the band.
            foreach (var hud in panel.GetComponentsInChildren<BoosterHud>(true))
            {
                if (!hud.gameObject.activeInHierarchy || !(hud.transform is RectTransform card)) continue;
                Vector3 restingScale = hud.AuthoredLayoutScale != Vector3.zero
                    ? hud.AuthoredLayoutScale : card.localScale;
                var matrix = panel.worldToLocalMatrix * card.parent.localToWorldMatrix *
                    Matrix4x4.TRS(card.localPosition, card.localRotation, restingScale);
                var bounds = card.rect;
                for (int i = 0; i < 4; i++)
                {
                    float y = matrix.MultiplyPoint3x4(new Vector3(
                        (i & 1) == 0 ? bounds.xMin : bounds.xMax,
                        (i & 2) == 0 ? bounds.yMin : bounds.yMax)).y;
                    bottom = Mathf.Min(bottom, y);
                    top = Mathf.Max(top, y);
                }
            }
        }
        foreach (var graphic in graphics)
        {
            // Disabled legacy artwork must not reserve responsive band space. The
            // old BoosterFrame is intentionally kept in the hierarchy for rollback,
            // but its Image is disabled after the modular background migration; using
            // it as a footprint made the full-bleed booster band unnecessarily tall.
            if (!graphic || !graphic.enabled || !graphic.gameObject.activeInHierarchy ||
                (!boosterFootprint && graphic.color.a <= .01f)) continue;
            var rect = graphic.rectTransform.rect;
            if (graphic is Image image)
            {
                if (traysOnly && image.name != "Storage Tray") continue;
                var sprite = image.overrideSprite;
                if (!sprite) continue;
                if (!boosterFootprint && image.preserveAspect && rect.width > 0f && rect.height > 0f)
                {
                    float aspect = sprite.rect.width / sprite.rect.height;
                    Vector2 size = new Vector2(Mathf.Min(rect.width, rect.height * aspect),
                        Mathf.Min(rect.height, rect.width / aspect));
                    rect.position += Vector2.Scale(rect.size - size, graphic.rectTransform.pivot);
                    rect.size = size;
                }
            }
            else if (!boosterFootprint && graphic is TMPro.TMP_Text label && label.textBounds.size.y > 0f)
            {
                var bounds = label.textBounds;
                rect = Rect.MinMaxRect(bounds.min.x, bounds.min.y, bounds.max.x, bounds.max.y);
            }
            else continue;

            var matrix = panel.worldToLocalMatrix * graphic.rectTransform.localToWorldMatrix;
            if (boosterFootprint && Application.isPlaying)
            {
                var hud = graphic.GetComponentInParent<BoosterHud>(true);
                if (hud && hud.AuthoredLayoutScale != Vector3.zero)
                {
                    var card = hud.transform;
                    // Measure the resting card, including both badge states. A press or pulse must
                    // never change the band extent, which is also the input to the shelf viewport.
                    matrix = panel.worldToLocalMatrix * card.parent.localToWorldMatrix *
                        Matrix4x4.TRS(card.localPosition, card.localRotation, hud.AuthoredLayoutScale) *
                        card.worldToLocalMatrix * graphic.rectTransform.localToWorldMatrix;
                }
            }
            for (int i = 0; i < 4; i++)
            {
                float y = matrix.MultiplyPoint3x4(new Vector3(
                    (i & 1) == 0 ? rect.xMin : rect.xMax, (i & 2) == 0 ? rect.yMin : rect.yMax)).y;
                bottom = Mathf.Min(bottom, y);
                top = Mathf.Max(top, y);
            }
        }
        return float.IsInfinity(bottom) ? panel.rect : Rect.MinMaxRect(0f, bottom, 0f, top);
    }
    private Rect StaticBounds(RectTransform panel, bool scaled = false)
    {
        // These fixed-band panels are direct Safe Area children. Ignore their temporary
        // entrance scale so a popup/entrance tick cannot change the band's anchor.
        var matrix=safeRoot.worldToLocalMatrix*panel.parent.localToWorldMatrix*
            Matrix4x4.TRS(panel.localPosition,panel.localRotation,scaled ? panel.localScale : Vector3.one);
        var r=panel.rect;var a=matrix.MultiplyPoint3x4(new Vector3(r.xMin,r.yMin));
        var b=matrix.MultiplyPoint3x4(new Vector3(r.xMax,r.yMax));
        return Rect.MinMaxRect(Mathf.Min(a.x,b.x),Mathf.Min(a.y,b.y),Mathf.Max(a.x,b.x),Mathf.Max(a.y,b.y));
    }
    private Rect ArtBounds(RectTransform panel, Rect art)
    {
        var matrix = safeRoot.worldToLocalMatrix * panel.localToWorldMatrix;
        float min = float.PositiveInfinity, max = float.NegativeInfinity;
        for (int i = 0; i < 4; i++)
        {
            float y = matrix.MultiplyPoint3x4(new Vector3(
                (i & 1) == 0 ? art.xMin : art.xMax, (i & 2) == 0 ? art.yMin : art.yMax)).y;
            min = Mathf.Min(min, y); max = Mathf.Max(max, y);
        }
        return Rect.MinMaxRect(0f, min, 0f, max);
    }
    public void ApplyViewport(int width,int height,Rect safeArea)
    {
        if(!safeRoot||!order||!storage||!header||!boosters||!shelfViewport||width<1||height<1||safeArea.width<1||safeArea.height<1)return;
        if(safeArea.xMax>width+1||safeArea.yMax>height+1)return;
        var settings=new Vector4(orderGap,storageBoosterGap,shelfMargin,horizontalInset);
        var manualShelf = fitShelfBetweenPanels ? default : StaticBounds(shelfViewport);
        if(lastWidth==width&&lastHeight==height&&lastSafe==safeArea&&lastRoot==safeRoot.rect&&
            lastOrderSize==order.rect.size&&lastStorageSize==storage.rect.size&&
            lastBoosterSize==boosters.rect.size&&
            lastBoosterPosition==boosters.localPosition&&lastOrderPosition==order.localPosition&&
            lastStoragePosition==storage.localPosition&&lastSettings==settings&&
            lastOrderScale==order.localScale&&lastStorageScale==storage.localScale&&
            lastBoosterScale==boosters.localScale&&lastAuthored==useAuthoredPanels&&
            lastAutoShelf==fitShelfBetweenPanels&&lastShelf==manualShelf)return;
        var root=safeRoot.rect;
        if(root.width<1||root.height<1)return;
        const float approvedOrderBandHeight=221.833f;
        float orderCenter=StaticBounds(header).yMin-orderGap-approvedOrderBandHeight*.5f;
        float storageBottom=StaticBounds(boosters).yMax+storageBoosterGap;
        if (HasRegionLayout)
            PlaceRegionContent(root, height, safeArea);
        else if (!useAuthoredPanels && !preserveAuthoredGeometry)
        {
            order.anchorMin=order.anchorMax=new Vector2(.5f,1);
            order.anchoredPosition=new Vector2(0,orderCenter-root.yMax);
            storage.anchorMin=storage.anchorMax=new Vector2(.5f,0);
            storage.anchoredPosition=new Vector2(0,storageBottom+storage.rect.height*.5f-root.yMin);
        }
        if (fitShelfBetweenPanels)
        {
            float top = StaticBounds(order, HasRegionLayout || preserveAuthoredGeometry).yMin - shelfMargin;
            // Header also owns the combo below Order. Reserve its actual authored
            // footprint so a tight viewport cannot fit the shelf over the combo.
            if (preserveAuthoredGeometry) top = Mathf.Min(top, ArtBounds(header, headerArt).yMin - shelfMargin);
            float bottom = StaticBounds(storage, preserveAuthoredGeometry).yMax + shelfMargin;
            ShelfLocalRect = Rect.MinMaxRect(root.xMin + horizontalInset, bottom, root.xMax - horizontalInset, top);
            shelfViewport.anchorMin=shelfViewport.anchorMax=new Vector2(.5f,.5f);
            shelfViewport.pivot=new Vector2(.5f,.5f);
            shelfViewport.anchoredPosition=ShelfLocalRect.center-root.center;
            shelfViewport.sizeDelta=new Vector2(ShelfLocalRect.width,Mathf.Max(0,ShelfLocalRect.height));
        }
        else ShelfLocalRect = manualShelf;
        lastWidth=width;lastHeight=height;lastSafe=safeArea;lastRoot=root;lastSettings=settings;
        lastOrderSize=order.rect.size;lastStorageSize=storage.rect.size;lastBoosterSize=boosters.rect.size;
        lastOrderScale=order.localScale;lastStorageScale=storage.localScale;lastBoosterScale=boosters.localScale;
        lastBoosterPosition=boosters.localPosition;
        lastOrderPosition=order.localPosition;lastStoragePosition=storage.localPosition;
        lastAuthored=useAuthoredPanels;lastAutoShelf=fitShelfBetweenPanels;lastShelf=manualShelf;
        LayoutRevision++;
    }

    private void PlaceRegionContent(Rect root, int height, Rect safeArea)
    {
        float screenHeight = root.height * height / safeArea.height;
        float screenBottom = root.yMin - screenHeight * safeArea.yMin / height;
        float boosterTop = screenBottom + regionEdges.y * screenHeight;
        float boosterBottom = Mathf.Max(root.yMin, screenBottom + regionEdges.x * screenHeight);
        if (preserveAuthoredGeometry) return;
        header.localScale = Vector3.one;
        float hudTop = root.yMax - hudTopPadding;
        MoveCenterY(header, hudTop - headerArt.height * .5f, headerArt);

        // Keep the authored item/ticket size; OrderPanel is centered in its own row.
        order.localScale = Vector3.one * orderSize;
        float orderHeight = order.rect.height * orderSize;
        float rowCenter = hudTop - headerArt.height - hudRowGap - orderHeight * .5f;
        MoveCenterX(order, root.center.x, order.rect);
        MoveCenterY(order, rowCenter, order.rect);

        boosters.localScale = Vector3.one * boosterSize;
        MoveCenterY(boosters, (boosterTop + boosterBottom) * .5f, boosterArt);
        MoveCenterY(storage, boosterTop + storageRegionGap + storageArt.height * .5f, storageArt);
    }

    private void MoveCenterY(RectTransform panel, float center, Rect localArt)
    {
        var position = panel.anchoredPosition;
        position.y += center - safeRoot.InverseTransformPoint(panel.TransformPoint(localArt.center)).y;
        panel.anchoredPosition = position;
    }

    private void MoveCenterX(RectTransform panel, float center, Rect localArt)
    {
        var position = panel.anchoredPosition;
        position.x += center - safeRoot.InverseTransformPoint(panel.TransformPoint(localArt.center)).x;
        panel.anchoredPosition = position;
    }
    public bool TryGetShelfViewportPixels(out Rect result)
    {
        result=default(Rect);
        if(!shelfViewport||shelfViewport.rect.width<=0||shelfViewport.rect.height<=0)return false;
        var canvas=safeRoot.GetComponentInParent<Canvas>().rootCanvas;
        var uiCamera=canvas.renderMode==RenderMode.ScreenSpaceOverlay?null:canvas.worldCamera;
        shelfViewport.GetWorldCorners(corners);
        Vector2 min=new Vector2(float.PositiveInfinity,float.PositiveInfinity),max=-min;
        for(int i=0;i<4;i++){var p=RectTransformUtility.WorldToScreenPoint(uiCamera,corners[i]);min=Vector2.Min(min,p);max=Vector2.Max(max,p);}
        result=Rect.MinMaxRect(min.x,min.y,max.x,max.y);return result.width>0&&result.height>0;
    }
}
