using UnityEngine;

// Canonical cabinet-local geometry and design-space magnification, independent of grid counts.
public static class ShelfVisualStandard
{
    public const float ColumnPitch=1.33f,RowPitch=.89f,PointSpacing=.435f;
    public const float PlaneHeight=.18f,FloorDepth=.22f,Divider=.028f,OuterDivider=.055f;
    // Keep the calibrated projection scale when changing the physical cell pitch.
    public const float CellWidthDesignUnits = ColumnPitch * (336f / 1.35f);
    public const float DisplayPointSpacing = .406f;
    // Keep enlarged input volumes inside their lane, leaving a small gap to neighbors.
    public const float InputLaneMargin = .008f;
    public const float ShadowDepth=.032f,ShadowLift=.001f,FloorFrontInset=.035f;
    public const float NormalCellInnerWidth = 1.24f;
    public const float NormalShelfSurfaceDepth = .125f;
    public const float NormalShelfFrontFace = .075f;
    // download.png: source rows [270, 549), with highlight at row 469.
    internal const string FloorSpriteName = "ShelfPlatformNew";
    internal const float FloorSourceTopPixels = 199f;
    internal const float FloorSourceFacePixels = 80f;
    internal const float FloorArtUnitsPerPixel = NormalShelfFrontFace / FloorSourceFacePixels;
    internal const float FloorArtSurface = FloorSourceTopPixels * FloorArtUnitsPerPixel;
    // Ground anchors are authored from the inside of the painted top surface:
    // 0 = inner/back edge, 1 = outer/front edge.  The local shelf coordinate
    // runs in the opposite direction, so the runtime converts these values
    // before placing the item standing base.
    public const float FrontGroundPositionNormalized = .80f;
    public const float RearGroundPositionNormalized = .40f;
    internal const float FloorArtFrontGroundFraction = 1f - FrontGroundPositionNormalized;
    internal const float FloorArtRearGroundFraction = 1f - RearGroundPositionNormalized;
    // Preserve the old inspector offset as a small delta around the new anchor.
    internal const float FloorArtPlacementRatio = NormalShelfSurfaceDepth / FloorArtSurface;
    internal const float FloorArtRearLimit = FloorArtRearGroundFraction;
    internal static bool UsesDeepFloor(Sprite sprite) => sprite && sprite.name == FloorSpriteName;
    public const float DefaultGroundFraction = .48f;
    // The Cosmic item slicer leaves this exact border around the nonzero-alpha silhouette.
    internal const int CosmicSpritePaddingPixels = 3;
    public static float SupportFraction(int depth){return depth==0?.25f:depth==1?7f/12f:11f/12f;}
    public static float FloorZ(int depth){return -RowPitch*.5f+FloorFrontInset+FloorDepth*SupportFraction(depth);}
    public static float ShadowAlpha(int depth){return depth==0?.65f:.50f;}
    public enum SizeClass { Small, Medium, Large }

    public readonly struct ProductProfile
    {
        public readonly SizeClass Size;
        public readonly float Scale;
        public readonly float ShadowWidth;
        public readonly RectInt AlphaBounds;

        public ProductProfile(SizeClass size, float scale, float shadowWidth, RectInt alphaBounds)
        {
            Size = size;
            Scale = scale;
            ShadowWidth = shadowWidth;
            AlphaBounds = alphaBounds;
        }
    }

    // Alpha >= 32 on the original source sprites. Add and measure a profile when authoring a product.
    public static ProductProfile Profile(ItemType type)
    {
        switch (type)
        {
            case ItemType.Cake: return new ProductProfile(SizeClass.Medium, .58f, .24f, new RectInt(113,26,286,460));
            case ItemType.Cookie: return new ProductProfile(SizeClass.Large, .515f, .25f, new RectInt(135,26,241,461));
            case ItemType.Cupcake: return new ProductProfile(SizeClass.Small, .552f, .26f, new RectInt(90,25,332,463));
            case ItemType.Donut: return new ProductProfile(SizeClass.Large, .48f, .25f, new RectInt(145,26,222,461));
            // New cosmic items use their trimmed sprite bounds at runtime. Keep a
            // conservative fallback profile so older authored scenes remain stable
            // while the Item Library can grow without another enum switch.
            default: return new ProductProfile(SizeClass.Medium, .58f, .24f, new RectInt());
        }
    }

    public static float FrontScale(ItemType type) => Profile(type).Scale;
    public static float FootprintWidth(ItemType type) => Profile(type).ShadowWidth;

    public static float NormalShelfScale(Sprite sprite, ItemType type, float surfaceDepth, float groundFraction)
    {
        ProductProfile product = Profile(type);
        bool dynamic = (int)type >= ItemTypeCatalog.LegacyCount;
        float halfWidth = dynamic ? sprite.rect.width * .5f / sprite.pixelsPerUnit :
            Mathf.Max(sprite.rect.width * .5f - product.AlphaBounds.xMin,
                product.AlphaBounds.xMax - sprite.rect.width * .5f) / sprite.pixelsPerUnit;
        const float itemGap = .022f;
        const float sidePadding = .02f;
        float availableHalfWidth = Mathf.Min((DisplayPointSpacing - itemGap) * .5f,
            NormalCellInnerWidth * .5f - DisplayPointSpacing - sidePadding);
        float itemHeight = dynamic ? sprite.rect.height / sprite.pixelsPerUnit : product.AlphaBounds.height / sprite.pixelsPerUnit;
        return Mathf.Min(product.Scale * 1.10f, Mathf.Min(availableHalfWidth / halfWidth, ClearanceScale(itemHeight, surfaceDepth, groundFraction)));
    }

    private static float ClearanceScale(float itemHeight, float surfaceDepth, float groundFraction) =>
        .89f * (RowPitch - surfaceDepth * (groundFraction + NormalShelfFrontFace / NormalShelfSurfaceDepth)) / itemHeight;

    // Display height normalization. Cosmic items are width-limited by the lane, so wide
    // silhouettes read short. Boost = reference shelf height of the alpha bounds (mean of
    // EnergyBattery, CargoCase and AlienTank, .588 u) / the type's measured height. It is applied
    // uniformly up to the neighbor-gap limit, the remainder as a height-only stretch.
    public const float MaxDisplayUniform = 1.07f, MaxDisplayStretch = 1.12f;

    internal static float DisplayHeightBoost(ItemType type) => type switch
    {
        ItemType.RocketRed => 1.046f,
        ItemType.Key => 1.057f,
        ItemType.Communicator => 1.128f,
        ItemType.RobotHappy => 1.135f,
        ItemType.Astronaut => 1.164f,
        ItemType.SpaceBoot => 1.171f,
        ItemType.Glove => 1.230f,
        ItemType.Medkit => 1.237f,
        ItemType.Satellite => 1.245f,
        _ => 1f,
    };

    /// <summary>x = uniform factor, y = extra height-only stretch (scaleY / scaleX).</summary>
    public static Vector2 DisplayFactors(ItemType type)
    {
        float boost = DisplayHeightBoost(type);
        float uniform = Mathf.Min(boost, MaxDisplayUniform);
        return new Vector2(uniform, Mathf.Min(boost / uniform, MaxDisplayStretch));
    }

    public static Vector3 NormalShelfDisplayScale(Sprite sprite, ItemType type, float surfaceDepth, float groundFraction)
    {
        float scale = NormalShelfScale(sprite, type, surfaceDepth, groundFraction);
        var factors = DisplayFactors(type);
        float width = scale * factors.x;
        if ((int)type < ItemTypeCatalog.LegacyCount) return Vector3.one * width;
        // The boosted height still respects the shelf-above clearance used by NormalShelfScale.
        float cap = ClearanceScale(sprite.rect.height / sprite.pixelsPerUnit, surfaceDepth, groundFraction);
        return new Vector3(width, Mathf.Min(width * factors.y, Mathf.Max(cap, width)), width);
    }

    // ---- Storage slot display, separate from the shelf standard ----
    // Slot items are drawn smaller than shelf items (~0.9 x the 116.7-unit shelf reference) and stay
    // inside their slot container. Every type targets the same alpha-bbox height; wide silhouettes stop
    // at the width limit first. Limits keep SlotMargin on every side at the storage pulse peak, and the
    // item foot stays where the authored icon puts it (standing on the tray).
    public const float SlotItemHeight = 105f, SlotMargin = 8f, SlotPulse = 1.08f;

    /// <summary>Size a preserveAspect Image draws <paramref name="sprite"/> at inside <paramref name="iconSize"/>.</summary>
    public static Vector2 SlotDrawnSize(Sprite sprite, Vector2 iconSize)
    {
        float aspect = sprite.rect.width / sprite.rect.height;
        float height = Mathf.Min(iconSize.y, iconSize.x / aspect);
        return new Vector2(height * aspect, height);
    }

    /// <summary>Alpha-bbox fraction of the sprite rect (Cosmic sprites keep a 3 px transparent border).</summary>
    private static Vector2 SlotArtFraction(Sprite sprite)
    {
        float pad = 2f * CosmicSpritePaddingPixels;
        var rect = sprite.rect.size;
        return new Vector2(rect.x > pad ? (rect.x - pad) / rect.x : 1f, rect.y > pad ? (rect.y - pad) / rect.y : 1f);
    }

    /// <summary>Uniform scale for the slot icon. <paramref name="footToTop"/> is the distance from the drawn
    /// foot to the slot's top edge, in slot units.</summary>
    public static float SlotDisplayScale(Sprite sprite, Vector2 iconSize, float slotWidth, float footToTop)
    {
        if (!sprite || iconSize.x <= 0f || iconSize.y <= 0f) return 1f;
        var art = Vector2.Scale(SlotDrawnSize(sprite, iconSize), SlotArtFraction(sprite));
        float byHeight = SlotItemHeight / art.y;
        float byWidth = (slotWidth - 2f * SlotMargin) / (SlotPulse * art.x);
        float byTop = (footToTop - SlotMargin) / (SlotPulse * art.y);
        return Mathf.Clamp(Mathf.Min(byHeight, Mathf.Min(byWidth, byTop)), .05f, 1f);
    }

    /// <summary>Local y offset that keeps the drawn foot in place when the icon is scaled by <paramref name="fit"/>.</summary>
    public static float SlotFootShift(Sprite sprite, RectTransform icon, float fit)
    {
        if (!sprite) return 0f;
        var rect = icon.rect;
        float footFromPivot = rect.center.y - SlotDrawnSize(sprite, rect.size).y * .5f;
        return (1f - fit) * footFromPivot;
    }

    public static Vector3 StandingBase(Sprite sprite, ItemType type, bool trimCosmicPadding = true)
    {
        var bounds = Profile(type).AlphaBounds;
        if ((int)type >= ItemTypeCatalog.LegacyCount)
            return new Vector3((sprite.rect.width * .5f - sprite.pivot.x) / sprite.pixelsPerUnit,
                ((trimCosmicPadding ? CosmicSpritePaddingPixels : 0) - sprite.pivot.y) / sprite.pixelsPerUnit, 0);
        return new Vector3((sprite.rect.width * .5f - sprite.pivot.x) / sprite.pixelsPerUnit,
            (bounds.yMin - sprite.pivot.y) / sprite.pixelsPerUnit, 0);
    }

    // Bounds of the painted product relative to its own standing base.
    internal static Rect ProductFootprint(Sprite sprite, ItemType type)
    {
        var art = Profile(type).AlphaBounds;
        float width = art.width > 0 ? art.width : Mathf.Max(0f, sprite.rect.width - 2 * CosmicSpritePaddingPixels);
        float height = art.height > 0 ? art.height : Mathf.Max(0f, sprite.rect.height - 2 * CosmicSpritePaddingPixels);
        float left = art.width > 0 ? art.xMin - sprite.rect.width * .5f : -width * .5f;
        return new Rect(left / sprite.pixelsPerUnit, 0, width / sprite.pixelsPerUnit, height / sprite.pixelsPerUnit);
    }

    internal static Vector3 PreviewSupport(ModularCargoCabinet cabinet, Cell cell, Vector3 front,
        Vector3 lowSide, Vector3 highSide, float xRatio, float floorTravel)
    {
        var frame = cabinet.transform;
        var anchor = frame.InverseTransformPoint(front);
        var center = frame.InverseTransformPoint(cell.transform.position);
        float left = frame.InverseTransformVector(lowSide).x;
        float right = frame.InverseTransformVector(highSide).x;
        float lane = cabinet.columnPitch / 3f;
        // Outer lanes lean inward. Keep the painted silhouette inside the compartment.
        float direction = anchor.x > center.x + lane * .25f ? -1f : 1f;
        float halfOpening = NormalCellInnerWidth * .5f - .02f;
        float minShift = center.x - halfOpening - anchor.x - Mathf.Min(left, right);
        float maxShift = center.x + halfOpening - anchor.x - Mathf.Max(left, right);
        if (cabinet.artView && cabinet.artView.TryGetSteppedFloorWalls(cell, out var walls))
        {
            minShift = walls.x + .003f - anchor.x - Mathf.Min(left, right);
            maxShift = walls.y - .003f - anchor.x - Mathf.Max(left, right);
        }
        anchor.x += minShift <= maxShift ? Mathf.Clamp(direction * lane * xRatio, minShift, maxShift) : 0f;

        // Ground travel is along the existing surface, at cabinet plane height.
        // Leave a strip behind the foot so the soft contact shadow fits on the plank.
        float surface = cabinet.floorDepth;
        float ground = SupportFraction(0);
        float rearLimit = .88f;
        if (cabinet.artView && cabinet.artView.TryGetShelfFloor(cell, out _, out float authoredDepth, out float authoredGround))
        {
            surface = authoredDepth;
            ground = authoredGround;
            if (cabinet.artView.HasDeepFloor(cell))
                rearLimit = ground + (FloorArtRearGroundFraction - FloorArtFrontGroundFraction);
        }
        anchor.z += surface * Mathf.Clamp(floorTravel, 0f, Mathf.Max(0f, rearLimit - ground));
        return frame.TransformPoint(anchor);
    }

    public static Vector3 SupportWorld(ModularCargoCabinet cabinet,Cell cell,SpawnPoint point,int depth,bool authoredSurface = true)
    {
        Vector3 center=cabinet.transform.InverseTransformPoint(cell.transform.position);
        Vector3 position=cabinet.transform.InverseTransformPoint(point.transform.position);
        // Compress only the visual rhythm; logical Points remain at +/- .435.
        // Keep the canonical lip as the hitbox reference. Art and contact shadow stand inside the surface.
        position.x=center.x+(position.x-center.x)*(DisplayPointSpacing/PointSpacing);
        float floorZ=center.z-cabinet.rowPitch*.5f+FloorFrontInset+cabinet.floorDepth*SupportFraction(depth)+cabinet.ArtFloorOffset(cell);
        if (authoredSurface && cabinet.artView && cabinet.artView.TryGetShelfFloor(cell, out float floorFront, out float surfaceDepth, out float groundFraction))
        {
            float depthFraction = depth <= 0 ? groundFraction :
                cabinet.artView.HasDeepFloor(cell)
                    ? groundFraction + (FloorArtRearGroundFraction - FloorArtFrontGroundFraction)
                    : Mathf.Lerp(groundFraction, .92f, Mathf.Clamp01(depth / 2f));
            floorZ = floorFront + surfaceDepth * depthFraction;
            if (cabinet.artView.TryGetSteppedFloorWalls(cell, out var walls))
            {
                int lane = point == cell.spawnLeft ? -1 : point == cell.spawnRight ? 1 : 0;
                position.x = (walls.x + walls.y) * .5f + lane * Mathf.Min(DisplayPointSpacing, (walls.y - walls.x) / 3f);
            }
        }
        return cabinet.transform.TransformPoint(new Vector3(position.x,cabinet.planeHeight,floorZ));
    }
}
