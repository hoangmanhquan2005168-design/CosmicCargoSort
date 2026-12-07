using CosmicCargo.Motion;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CosmicCargo.Shop
{
    /// <summary>
    /// Hình của một tab thanh điều hướng dưới: icon thường / icon được chọn, quầng sáng tĩnh, chữ tên tab.
    /// Mọi kích thước tính theo chiều cao thực của ô tab (= chiều cao thanh B) và theo bbox alpha của sprite
    /// (<see cref="normalBounds"/>, <see cref="selectedBounds"/>), nên 3 icon bằng nhau về thị giác và co giãn đồng bộ.
    /// Khi có các layer phụ, icon gốc giữ nguyên sprite, phóng/lift liên tục và các layer hiện dần.
    /// Chỉ trình bày: BottomNavigation quyết định tab nào được chọn và điều hướng. Gắn trên IconMotion của tab.
    /// </summary>
    [DisallowMultipleComponent]
    [ExecuteAlways] // Edit mode: chỉ chạy khi BottomNavigation gọi preview (giá trị gốc được trả lại trước khi lưu)
    public sealed class NavTabVisual : MonoBehaviour
    {
        [SerializeField] private MotionSettings settings;
        [Tooltip("Ô tab (Button) — chỉ đọc kích thước.")]
        [SerializeField] private RectTransform tab;
        [SerializeField] private Image normalImage, selectedImage, glow;
        [Tooltip("Các Image con trực tiếp của Icon, căn bằng RectTransform. Chỉ hiện khi tab được chọn.")]
        [SerializeField] private Image[] decorationImages = System.Array.Empty<Image>();
        [Tooltip("Thời gian chuyển icon dạng layer, giây unscaled.")]
        [SerializeField, Range(.1f, .35f)] private float layeredDuration = .18f;
        [Tooltip("Ô nền tab chọn (sprite nav_cell_selected, Sliced), con đầu tiên của ô tab; crossfade cùng icon chọn.")]
        [SerializeField] private Image cell;
        [Tooltip("Lề của ô chọn trong ô tab (px canvas).")]
        [SerializeField] private float cellMargin = 5f;
        [Tooltip("Lề ngang của ô chọn. Để 0 để panel xanh phủ đúng 1/3 thanh, không tạo khe lệch giữa các ô.")]
        [SerializeField, Min(0)] private float cellHorizontalMargin;
        [Tooltip("Khoảng cách từ đỉnh sprite đến tâm viền sáng, tính bằng pixel của sprite.")]
        [SerializeField, Min(0)] private float cellTopStrokePixels;
        [SerializeField] private TMP_Text label;
        [Tooltip("Bbox pixel alpha > 16 trong sprite, chuẩn hoá 0..1 theo rect sprite (đo trong Editor).")]
        [SerializeField] private Rect normalBounds = new Rect(0, 0, 1, 1), selectedBounds = new Rect(0, 0, 1, 1);
        [Header("Icon chính — trạng thái thường (riêng từng tab)")]
        [Tooltip("Chỉ thay chiều rộng icon chính thường. Giữ nguyên chiều cao.")]
        [SerializeField, Min(0)] private float normalWidthScale;
        [Tooltip("Chỉ thay chiều cao icon chính thường. Giữ nguyên chiều rộng.")]
        [SerializeField, Min(.1f)] private float normalHeightScale = 1;
        [Header("Icon chính — trạng thái chọn (riêng từng tab)")]
        [Tooltip("Bật để kích thước/vị trí icon chính độc lập với kích thước các chi tiết phụ họa.")]
        [SerializeField] private bool independentSelectedPose;
        [HideInInspector, SerializeField] private float selectedHeightScale = 1f; // dữ liệu tương thích prefab cũ
        [Tooltip("Hệ số phóng đều X/Y từ kích thước ở trạng thái thường. Ví dụ 1.2 = lớn hơn 20%, giữ hình dáng vừa chỉnh.")]
        [SerializeField, Min(0)] private float selectedUniformScale;
        [Tooltip("Dịch vị trí icon chính theo tỉ lệ chiều cao thanh: X dương sang phải, Y dương lên trên. Chi tiết con đi theo icon.")]
        [SerializeField] private Vector2 selectedPositionOffsetRatio;

        // ── Bàn giao giữa hai scene (chỉ cho phần hình) ──
        private static int handoffFrom = -1;
        private static float handoffTime;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { handoffFrom = -1; handoffTime = 0; }

        /// <summary>Ghi tab cũ ngay trước khi chuyển scene bằng nav.</summary>
        public static void RecordHandoff(int from) => RecordHandoff(from, Time.realtimeSinceStartup);
        internal static void RecordHandoff(int from, float now) { handoffFrom = from; handoffTime = now; }
        public static void ClearHandoff() => handoffFrom = -1;
        internal static int PendingHandoff => handoffFrom;

        /// <summary>Lấy và xoá tab cũ; false nếu không có, trùng tab, lệch hoặc quá hạn → scene mới đặt thẳng.</summary>
        public static bool TakeHandoff(int selected, out int from)
        {
            var s = MotionRuntime.Settings;
            return TakeHandoff(selected, Time.realtimeSinceStartup, s ? s.bottomNav.handoffMaxAge : 2f, out from);
        }

        internal static bool TakeHandoff(int selected, out int from, out float elapsed)
        {
            elapsed = Mathf.Max(0, Time.realtimeSinceStartup - handoffTime);
            return TakeHandoff(selected, out from);
        }

        internal static bool TakeHandoff(int selected, float now, float maxAge, out int from)
        {
            from = handoffFrom;
            float age = now - handoffTime;
            handoffFrom = -1;
            bool ok = from >= 0 && from <= 2 && selected >= 0 && selected <= 2 && from != selected && age >= 0 && age <= maxAge;
            if (!ok) from = -1;
            return ok;
        }

        // ── Trạng thái ──
        private bool target, hasState, fitted;
        private float age = -1, press;
        private float cNormalA = 1, cSelA, cLabelA, cGlowA;
        private float sNormalA, sSelA, sLabelA, sGlowA;
        private Vector2 lastTabSize;
        private const float BaseSelectedIconScale = 1.08f;
        private const float MaxExtraSelectedScale = .10f;
        private const float BottomInsetRatioAtMaxScale = .45f;
        private const float DarkPanelTopPaddingFraction = 8f / 29f;
        private float boost = 1, extendDown, bandTopStrokeInset;
        private bool extendOuterCellEdge;
        private Rect normalShown, selectedShown;
        private Vector2 normalPosition, selectedPosition;
        private float selectedIconScale = 1;
        private Vector3[] detailRestScales;
        private bool Layered => decorationImages != null && decorationImages.Length > 0;
        private float Duration(BottomNavMotion p) => Layered ? layeredDuration : p.duration;
        private bool HasArtwork => normalImage && (Layered || selectedImage);
        private bool Reduced => settings ? settings.reducedMotion : MotionRuntime.Reduced;
        // Width = 0 chỉ dành cho dữ liệu cũ chưa nâng cấp; giữ nguyên tỉ lệ sprite trong trường hợp đó.
        private float NormalWidthFactor => normalWidthScale > 0 ? normalWidthScale / Mathf.Max(.01f, normalHeightScale) : 1;

        public bool Selected => target;
        public bool Animating => age >= 0;
        public float NormalAlpha => cNormalA;
        public float SelectedAlpha => cSelA;
        public float LabelAlpha => cLabelA;
        public float GlowAlpha => cGlowA;
        /// <summary>Bbox hiển thị (toạ độ ô tab) của icon thường / icon chọn, sau Fit.</summary>
        internal Rect NormalShownBounds => normalShown;
        internal Rect SelectedShownBounds => selectedShown;

        internal BottomNavMotion Profile
        {
            get
            {
                var s = settings ? settings : MotionRuntime.Settings;
                return s ? s.bottomNav : null;
            }
        }

        private void OnEnable()
        {
            fitted = false;
            if (Application.IsPlaying(gameObject) && Layered)
            {
                detailRestScales = new Vector3[decorationImages.Length];
                for (int i = 0; i < decorationImages.Length; i++)
                    detailRestScales[i] = decorationImages[i] ? decorationImages[i].rectTransform.localScale : Vector3.one;
            }
        }

        private void OnValidate() => fitted = false;

        private void OnDisable()
        {
            if (!Application.IsPlaying(gameObject)) return;
            if (hasState) { age = -1; press = 0; Final(); Apply(); }
            if (detailRestScales != null && decorationImages != null)
                for (int i = 0; i < Mathf.Min(detailRestScales.Length, decorationImages.Length); i++)
                    if (decorationImages[i]) decorationImages[i].rectTransform.localScale = detailRestScales[i];
            detailRestScales = null;
        }

        private void Update() { if (Application.isPlaying) Tick(Time.unscaledDeltaTime); }

        /// <summary>Edit mode: đặt thẳng trạng thái (BottomNavigation gọi khi preview).</summary>
        internal void PreviewSelected(bool selected) => SetSelected(selected, false);

        /// <summary>Edit mode: sau khi giá trị gốc được trả lại, tính lại từ đầu ở lần preview sau.</summary>
        internal void ResetPreview() { hasState = false; fitted = false; age = -1; press = 0; }

        /// <summary>Các component mà bố cục ghi đè (để preview chụp / trả lại giá trị gốc).</summary>
        internal void CollectPreviewTargets(System.Collections.Generic.List<Object> list)
        {
            void Add(Component c) { if (c && !list.Contains(c)) list.Add(c); }
            Add(transform);
            foreach (var g in new Graphic[] { normalImage, selectedImage, glow, cell, label })
                if (g) { Add(g.rectTransform); Add(g); }
            // Preview không sở hữu RectTransform của chi tiết: chỉnh tay anchor, size, position, scale phải được lưu.
            if (decorationImages != null) foreach (var g in decorationImages)
                if (g) Add(g);
        }

#if UNITY_EDITOR
        [ContextMenu("Preview Selected Pose")]
        private void PreviewOwnSelectedPose()
        {
            var nav = GetComponentInParent<BottomNavigation>();
            if (!nav || nav.tabVisuals == null) return;
            int index = System.Array.IndexOf(nav.tabVisuals, this);
            if (index >= 0) nav.SetEditorPreviewTab(index);
        }

        [ContextMenu("Preview Normal Pose")]
        private void PreviewOwnNormalPose()
        {
            var nav = GetComponentInParent<BottomNavigation>();
            if (!nav || nav.tabVisuals == null) return;
            int index = System.Array.IndexOf(nav.tabVisuals, this);
            if (index >= 0 && nav.tabVisuals.Length > 1) nav.SetEditorPreviewTab((index + 1) % nav.tabVisuals.Length);
        }
#endif

        /// <summary>Đặt trạng thái chọn. animate=false: đặt thẳng. animate=true: crossfade ngắn từ hình đang hiện (ngắt được).</summary>
        public void SetSelected(bool selected, bool animate)
        {
            var p = Profile;
            if (p == null || !HasArtwork) return;
            Fit(p);
            if (!hasState || !animate || Duration(p) <= 0 || Reduced)
            {
                target = selected; hasState = true; age = -1;
                Final(); Apply();
                return;
            }
            if (selected == target) return; // đang chạy / đã ở đúng hướng
            target = selected;
            sNormalA = cNormalA; sSelA = cSelA; sLabelA = cLabelA; sGlowA = cGlowA;
            age = 0;
        }

        /// <summary>Cấu hình phần ô chọn tràn ở đáy và ở mép ngoài của thanh, cùng hệ số icon cho máy dài.</summary>
        public void SetBand(float iconBoost, float extendBelow, bool extendOuterEdge = false, float topStrokeInset = 0)
        {
            if (Mathf.Approximately(boost, iconBoost) && Mathf.Approximately(extendDown, extendBelow) &&
                extendOuterCellEdge == extendOuterEdge && Mathf.Approximately(bandTopStrokeInset, topStrokeInset)) return;
            boost = Mathf.Max(.5f, iconBoost);
            extendDown = Mathf.Max(0, extendBelow);
            extendOuterCellEdge = extendOuterEdge;
            bandTopStrokeInset = topStrokeInset;
            fitted = false;
        }

        /// <summary>Độ nhấn 0..1 (BottomNavigation cấp mỗi frame).</summary>
        public void SetPress(float value) => press = Mathf.Clamp01(value);

        /// <summary>Một bước (public để test EditMode).</summary>
        public void Tick(float dt)
        {
            var p = Profile;
            if (p == null || !HasArtwork) return;
            Fit(p);
            if (!hasState) { target = false; hasState = true; Final(); }
            if (age >= 0)
            {
                age += Mathf.Max(0, dt);
                float duration = Duration(p);
                float t = duration > 0 && !Reduced ? Mathf.Clamp01(age / duration) : 1;
                float phase = Layered ? MotionRuntime.Ease(t, MotionEase.OutCubic) : t;
                float n = Layered || !target ? 1 : 0, s = target ? 1 : 0, g = target ? p.glowOpacity : 0;
                cNormalA = Mathf.Lerp(sNormalA, n, phase); cSelA = Mathf.Lerp(sSelA, s, phase);
                cLabelA = Mathf.Lerp(sLabelA, s, phase); cGlowA = Mathf.Lerp(sGlowA, g, phase);
                if (t >= 1) { age = -1; Final(); }
            }
            Apply();
        }

        private void Final()
        {
            var p = Profile;
            cNormalA = Layered || !target ? 1 : 0;
            cSelA = cLabelA = target ? 1 : 0;
            cGlowA = target && p != null ? p.glowOpacity : 0;
        }

        private void Apply()
        {
            var p = Profile;
            float pressMul = p != null ? Mathf.Lerp(1, p.pressScale, press) : 1;
            if (Layered)
            {
                normalImage.rectTransform.anchoredPosition = Vector2.Lerp(normalPosition, selectedPosition, cSelA);
                Show(normalImage, Mathf.Lerp(1, selectedIconScale, cSelA) * pressMul, 1);
                if (selectedImage) Show(selectedImage, 1, 0);
                for (int i = 0; i < decorationImages.Length; i++)
                {
                    var detail = decorationImages[i];
                    if (!detail) continue;
                    // Chi tiết bám vào icon gốc, xuất hiện nhẹ, không bay khỏi vị trí đã căn trong prefab.
                    float reveal = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.12f, .92f, cSelA));
                    // Editor chỉ hiện/ẩn; không ghi đè scale mà artist đang chỉnh trong prefab.
                    if (Application.IsPlaying(gameObject) && detailRestScales != null && i < detailRestScales.Length)
                    {
                        float k = Mathf.Lerp(.78f, 1, reveal);
                        var rest = detailRestScales[i];
                        detail.rectTransform.localScale = new Vector3(rest.x * k, rest.y * k, rest.z);
                    }
                    SetAlpha(detail, reveal);
                }
            }
            else
            {
                Show(normalImage, pressMul, cNormalA);
                Show(selectedImage, pressMul, cSelA);
            }
            if (glow) Show(glow, 1, cGlowA);
            if (cell) Show(cell, 1, cSelA);
            if (label && !Mathf.Approximately(label.alpha, cLabelA)) label.alpha = cLabelA;
        }

        private static void Show(Image img, float scale, float alpha)
        {
            var rt = img.rectTransform;
            var s = new Vector3(scale, scale, 1);
            if (rt.localScale != s) rt.localScale = s;
            SetAlpha(img, alpha);
        }

        private static void SetAlpha(Image img, float alpha)
        {
            var c = img.color;
            if (!Mathf.Approximately(c.a, alpha)) { c.a = alpha; img.color = c; }
            bool on = alpha > .001f;
            if (img.enabled != on) img.enabled = on;
        }

        // ── Bố cục theo chiều cao ô tab B và bbox alpha ──
        private void Fit(BottomNavMotion p)
        {
            var size = tab ? tab.rect.size : Vector2.zero;
            if (fitted && size == lastTabSize) return;
            fitted = true; lastTabSize = size;
            var self = (RectTransform)transform;
            self.localScale = Vector3.one; self.localRotation = Quaternion.identity; self.anchoredPosition = Vector2.zero;
            float b = Mathf.Max(1, size.y);
            float bottom = tab ? self.InverseTransformPoint(tab.TransformPoint(new Vector3(0, tab.rect.yMin, 0))).y : -b * .5f;
            float tabBottomLocal = tab ? tab.rect.yMin : bottom;

            float nH = p.normalHeightRatio * normalHeightScale * boost * b;
            float visibleTopPadding = bandTopStrokeInset * DarkPanelTopPaddingFraction;
            float normalCenter = bottom + (b - extendDown - visibleTopPadding) * .5f;
            normalShown = Place(normalImage, normalBounds, nH, normalCenter - nH * .5f,
                tabBottomLocal - bottom, NormalWidthFactor);
            float sH = p.selectedHeightRatio * boost * b;
            float selectedGrowth = SelectedIconGrowth(b, extendDown);
            if (Layered)
            {
                var rt = normalImage.rectTransform;
                normalPosition = rt.anchoredPosition;
                Vector2 sizeOfIcon = rt.rect.size;
                var composition = CompositionBounds(sizeOfIcon);
                // Ở chế độ độc lập, phụ họa không còn quyết định độ lớn/độ cao của thân icon.
                Rect fitBounds = independentSelectedPose ? normalBounds : composition;
                float fitHeight = independentSelectedPose ? (selectedUniformScale > 0 ? nH * selectedUniformScale : sH * selectedHeightScale) : sH;
                Vector2 shift = independentSelectedPose ? selectedPositionOffsetRatio * (boost * b) : Vector2.zero;
                float extraHeight = fitHeight * (selectedGrowth - 1);
                selectedIconScale = (fitHeight + extraHeight) / Mathf.Max(1, fitBounds.height * sizeOfIcon.y);
                float selectedBottom = bottom + p.selectedBottomRatio * b + shift.y - extraHeight * .5f;
                // Side tabs center the complete artwork, including accessories
                // that project beyond the main sprite, over the unchanged cell.
                bool sideTab = tab && (Mathf.Approximately(tab.anchorMin.x, 0f) ||
                    Mathf.Approximately(tab.anchorMax.x, 1f));
                float selectedCenterX = sideTab ? composition.center.x : fitBounds.center.x;
                selectedPosition = new Vector2(shift.x - (selectedCenterX - .5f) * sizeOfIcon.x * selectedIconScale,
                    selectedBottom - fitBounds.yMin * sizeOfIcon.y * selectedIconScale);
                selectedShown = new Rect(selectedPosition.x + (composition.xMin - .5f) * sizeOfIcon.x * selectedIconScale,
                    selectedPosition.y + composition.yMin * sizeOfIcon.y * selectedIconScale + tabBottomLocal - bottom,
                    composition.width * sizeOfIcon.x * selectedIconScale, composition.height * sizeOfIcon.y * selectedIconScale);
            }
            else
                selectedShown = Place(selectedImage, selectedBounds, sH * selectedGrowth,
                    bottom + p.selectedBottomRatio * b - sH * (selectedGrowth - 1) * .5f, tabBottomLocal - bottom);
            if (glow)
            {
                var g = glow.rectTransform;
                g.anchorMin = g.anchorMax = new Vector2(.5f, .5f); g.pivot = new Vector2(.5f, .5f);
                float gs = p.glowRatio * boost * b;
                g.sizeDelta = new Vector2(gs, gs);
                g.anchoredPosition = selectedShown.center - new Vector2(0, tabBottomLocal - bottom);
                glow.raycastTarget = false; glow.preserveAspect = true;
            }
            if (label && tab)
            {
                var lr = label.rectTransform;
                float h = p.labelHeightRatio * boost * b;
                if (!Mathf.Approximately(lr.sizeDelta.y, h)) lr.sizeDelta = new Vector2(lr.sizeDelta.x, h);
                float fs = p.labelFontRatio * boost * b;
                if (!Mathf.Approximately(label.fontSize, fs)) label.fontSize = fs;
                float desired = tab.rect.yMin + p.labelCenterRatio * b;
                float current = tab.InverseTransformPoint(lr.TransformPoint(new Vector3(0, lr.rect.center.y, 0))).y;
                if (!Mathf.Approximately(desired, current)) lr.anchoredPosition += new Vector2(0, desired - current);
                label.raycastTarget = false;
            }
            if (cell && tab)
            {
                var c = cell.rectTransform;
                c.anchorMin = Vector2.zero; c.anchorMax = Vector2.one; c.pivot = new Vector2(.5f, .5f);
                // Phần nhìn thấy: từ mép trên ô (cách mép trên ô tab cellMargin) xuống tới đáy màn hình (gồm phần inset).
                // Như nền thanh: kéo thêm xuống dưới màn hình đúng bằng viền dưới 9-slice hiển thị → góc bo/viền dưới nằm ngoài màn hình.
                float topMargin = cellMargin;
                float visible = Mathf.Max(1, b - topMargin + extendDown), bleed = 0;
                float leftOffset = cellHorizontalMargin, rightOffset = -cellHorizontalMargin;
                if (cell.sprite && cell.type == Image.Type.Sliced)
                {
                    var sprite = cell.sprite;
                    var border = sprite.border;
                    float sh = Mathf.Max(1, sprite.rect.height);
                    float under = Mathf.Clamp(border.y / sh, 0, .9f);
                    float total = visible / (1 - under) + p.panelBleedExtra;
                    bleed = total - visible;
                    float ppum = sh / total;
                    if (cellTopStrokePixels > 0 && bandTopStrokeInset > 0)
                    {
                        // The dark dock sprite has eight transparent pixels above
                        // its edge and its highlight is at about pixel 29.
                        topMargin = visibleTopPadding;
                        float strokeDepth = bandTopStrokeInset - topMargin;
                        ppum = cellTopStrokePixels / (strokeDepth * cell.pixelsPerUnit);
                        bleed = border.y * strokeDepth / cellTopStrokePixels + p.panelBleedExtra;
                    }
                    cell.pixelsPerUnitMultiplier = Mathf.Max(.01f, ppum);
                    if (extendOuterCellEdge)
                    {
                        // Đưa góc bo ngoài ra khỏi màn hình, giữ cạnh trong tại ranh giới ô tab.
                        float unitsPerPixel = 1f / (cell.pixelsPerUnit * cell.pixelsPerUnitMultiplier);
                        if (Mathf.Approximately(tab.anchorMin.x, 0f))
                            leftOffset = -(border.x * unitsPerPixel + p.panelBleedExtra);
                        if (Mathf.Approximately(tab.anchorMax.x, 1f))
                            rightOffset = border.z * unitsPerPixel + p.panelBleedExtra;
                    }
                }
                c.offsetMin = new Vector2(leftOffset, -extendDown - bleed);
                c.offsetMax = new Vector2(rightOffset, -topMargin);
                cell.raycastTarget = false;
            }
        }

        // Bbox các chi tiết ở pose tác giả (không dùng scale đang tween). Không thay đổi transform khi đo.
        private Rect CompositionBounds(Vector2 iconSize)
        {
            var bounds = normalBounds;
            if (!Layered || !normalImage) return bounds;
            iconSize.x = Mathf.Max(1, iconSize.x); iconSize.y = Mathf.Max(1, iconSize.y);
            for (int i = 0; i < decorationImages.Length; i++)
            {
                var detail = decorationImages[i];
                if (!detail || detail.rectTransform.parent != normalImage.rectTransform) continue;
                var dr = detail.rectTransform;
                Vector2 min = dr.anchorMin + new Vector2(dr.offsetMin.x / iconSize.x, dr.offsetMin.y / iconSize.y);
                Vector2 max = dr.anchorMax + new Vector2(dr.offsetMax.x / iconSize.x, dr.offsetMax.y / iconSize.y);
                Vector3 scale = detailRestScales != null && i < detailRestScales.Length ? detailRestScales[i] : dr.localScale;
                Vector2 pivot = min + Vector2.Scale(max - min, dr.pivot);
                min = pivot + Vector2.Scale(min - pivot, new Vector2(Mathf.Abs(scale.x), Mathf.Abs(scale.y)));
                max = pivot + Vector2.Scale(max - pivot, new Vector2(Mathf.Abs(scale.x), Mathf.Abs(scale.y)));
                bounds = Rect.MinMaxRect(Mathf.Min(bounds.xMin, min.x), Mathf.Min(bounds.yMin, min.y),
                    Mathf.Max(bounds.xMax, max.x), Mathf.Max(bounds.yMax, max.y));
            }
            return bounds;
        }

        private static float SelectedIconGrowth(float barHeight, float bottomInset)
        {
            // The full panel includes the bottom safe inset, while the icon row does not.
            float extraRoom = Mathf.Clamp01(bottomInset / (Mathf.Max(1, barHeight) * BottomInsetRatioAtMaxScale));
            return BaseSelectedIconScale * (1 + MaxExtraSelectedScale * extraRoom);
        }

        internal float PeekSelectedProtrusion(float barHeight, float iconBoost, float bottomInset = 0)
        {
            var p = Profile;
            if (p == null || barHeight <= 0) return 0;
            float selectedHeight = p.selectedHeightRatio * iconBoost * barHeight;
            float selectedGrowth = SelectedIconGrowth(barHeight, bottomInset);
            float top = p.selectedBottomRatio * barHeight + selectedHeight * (1 + selectedGrowth) * .5f;
            if (Layered && independentSelectedPose && normalImage && normalImage.sprite)
            {
                float normalRectH = p.normalHeightRatio * normalHeightScale * iconBoost * barHeight / Mathf.Max(.01f, normalBounds.height);
                Vector2 spriteSize = normalImage.sprite.rect.size;
                Rect composition = CompositionBounds(new Vector2(normalRectH * spriteSize.x / Mathf.Max(1, spriteSize.y) * NormalWidthFactor, normalRectH));
                float selectedRectH = selectedUniformScale > 0 ? normalRectH * selectedUniformScale :
                    p.selectedHeightRatio * selectedHeightScale * iconBoost * barHeight / Mathf.Max(.01f, normalBounds.height);
                top = (p.selectedBottomRatio + selectedPositionOffsetRatio.y * iconBoost) * barHeight +
                    (composition.yMax - normalBounds.yMin) * selectedRectH * selectedGrowth -
                    normalBounds.height * selectedRectH * (selectedGrowth - 1) * .5f;
            }
            return Mathf.Max(0, top - barHeight);
        }

        /// <summary>Đặt Image sao cho bbox alpha cao đúng bboxHeight, đáy bbox ở bboxBottom, tâm bbox giữa tab. Trả bbox (toạ độ ô tab).</summary>
        private static Rect Place(Image img, Rect bounds, float bboxHeight, float bboxBottom, float toTab, float widthFactor = 1f)
        {
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(.5f, .5f);
            rt.pivot = new Vector2(.5f, 0);
            // Cho phép artist chỉnh chiều rộng/cao độc lập. Khi hai hệ số bằng nhau thì vẫn giữ aspect gốc.
            img.preserveAspect = Mathf.Approximately(widthFactor, 1f);
            img.raycastTarget = false;
            var r = img.sprite ? img.sprite.rect.size : new Vector2(1, 1);
            float bh = Mathf.Max(.01f, bounds.height);
            float rectH = bboxHeight / bh;
            float rectW = rectH * r.x / Mathf.Max(1, r.y) * widthFactor;
            rt.sizeDelta = new Vector2(rectW, rectH);
            float x = -(bounds.center.x - .5f) * rectW;     // tâm bbox (không phải tâm rect) giữa tab
            float y = bboxBottom - bounds.yMin * rectH;
            rt.anchoredPosition = new Vector2(x, y);
            return new Rect(x + (bounds.xMin - .5f) * rectW, bboxBottom + toTab, bounds.width * rectW, bboxHeight);
        }
    }
}
