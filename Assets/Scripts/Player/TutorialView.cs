using System;
using CosmicCargo.Motion;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CosmicCargo.Player
{
    internal sealed class TutorialView
    {
        [Serializable]
        internal sealed class Panel
        {
            public RectTransform card;
            public TMP_Text title, body;
            public Button next, skip;

            internal bool IsAssigned => card && title && body && next && skip;
        }

        private readonly Canvas canvas;
        private readonly RectTransform root, safe, card, content;
        private readonly Image dim;
        private readonly TMP_Text title, body, nextLabel;
        private readonly Button next, skip;
        private readonly UiMotion animation;
        private readonly Vector2 authoredSize;
        private readonly bool useSceneLayout;
        private readonly TutorialHandPointer pointer;
        private readonly VerticalLayoutGroup stack;
        private readonly HorizontalLayoutGroup actions;
        private readonly LayoutElement titleSize, bodySize, actionsSize, skipSize, nextSize;
        private readonly PremiumUiLayout bands;
        private readonly MeshFilter shelf;
        private readonly Camera gameCamera;
        private Aim source, destination;
        private bool modal, showing, showHand;
        private readonly Color dimColor;
        private Image[] spotlightShades;
        private RectTransform coachTail;
        private bool boosterSpotlight, boosterIntroduction;
        private TMP_Text tapHint;
        private CanvasGroup tapHintGroup;
        private bool tapToAdvance;
        private bool layoutDirty;
        private Rect lastRect;
        private int lastRevision = -1;
        // Thẻ không được che vùng cần nhìn: đích (+24), đường kéo, khung tay chỉ; HUD là vùng "mềm".
        private const float TargetClearance = 24f, CardGap = 16f;
        private readonly Vector2 authoredPosition;
        private bool targetSpotlight, keepShelfClear;
        private readonly Rect[] hardAreas = new Rect[3];
        private readonly System.Collections.Generic.List<Collider> cellColliders = new System.Collections.Generic.List<Collider>();
        private readonly Rect[] softAreas = new Rect[5];
        private readonly float[] softWeights = new float[5];
        internal RectTransform Card => card;
        internal bool TapToAdvance => tapToAdvance;

        private readonly struct Aim
        {
            internal readonly Transform Transform;
            internal readonly RectTransform Rect;
            internal readonly Item Item;
            internal readonly ItemDrag Drag;
            internal readonly ProductMotion Motion;
            internal readonly SpriteRenderer Sprite;
            internal readonly bool IsSlot, IsCell;

            internal Aim(Transform transform)
            {
                Transform = transform;
                Rect = transform as RectTransform;
                Item = transform ? transform.GetComponent<Item>() : null;
                Drag = Item ? Item.GetComponent<ItemDrag>() : null;
                Motion = Item ? Item.GetComponent<ProductMotion>() : null;
                Sprite = Motion && Motion.Visual ? Motion.Visual.GetComponent<SpriteRenderer>() : null;
                IsSlot = transform && transform.GetComponent<SpawnPoint>();
                IsCell = transform && transform.GetComponent<Cell>();
            }
        }

        internal TutorialView(RectTransform root, Canvas canvas, RectTransform card, Image dim, TutorialHandPointer pointer,
            TMP_Text title, TMP_Text body, Button next, Button skip, bool useSceneLayout)
        {
            this.root = root;
            this.canvas = canvas;
            safe = (RectTransform)root.parent;
            this.card = card;
            this.dim = dim;
            this.title = title;
            this.body = body;
            this.next = next;
            this.skip = skip;
            dimColor = dim.color;
            this.useSceneLayout = useSceneLayout;
            authoredSize = card.rect.size;
            authoredPosition = card.anchoredPosition;
            this.pointer = pointer;
            animation = card.GetComponent<UiMotion>();
            content = (RectTransform)title.transform.parent;
            stack = content.GetComponent<VerticalLayoutGroup>();
            actions = next.transform.parent.GetComponent<HorizontalLayoutGroup>();
            titleSize = title.GetComponent<LayoutElement>();
            bodySize = body.GetComponent<LayoutElement>();
            actionsSize = actions.GetComponent<LayoutElement>();
            skipSize = skip.GetComponent<LayoutElement>();
            nextSize = next.GetComponent<LayoutElement>();
            nextLabel = next.GetComponentInChildren<TMP_Text>(true);
            bands = UnityEngine.Object.FindFirstObjectByType<PremiumUiLayout>();
            var cabinet = UnityEngine.Object.FindFirstObjectByType<ModularCargoCabinet>();
            shelf = cabinet ? cabinet.GetComponent<MeshFilter>() : null;
            gameCamera = bands && bands.gameplayCamera ? bands.gameplayCamera : Camera.main;
            Hide();
        }

        internal void Show(string heading, string copy, bool blocking, string action, bool allowTapAdvance = false)
        {
            CosmicCargo.Home.UiText.Write(title, heading);
            CosmicCargo.Home.UiText.Write(body, copy);
            CosmicCargo.Home.UiText.Write(nextLabel, action ?? "");
            tapToAdvance = allowTapAdvance;
            next.gameObject.SetActive(false);
            skip.gameObject.SetActive(false);
            if (actions) actions.gameObject.SetActive(false);
            dim.color = dimColor;
            dim.raycastTarget = true;
            ShowAuthored(blocking, allowTapAdvance);
        }

        internal bool ShowBoosterIntroduction(string name, string heading, string copy, float opacity)
        {
            if (!PrepareTargets(FindTarget(name), null, false)) return false;
            CosmicCargo.Home.UiText.Write(title, heading);
            CosmicCargo.Home.UiText.Write(body, copy);
            boosterIntroduction = true;
            boosterSpotlight = true;
            tapToAdvance = true;
            next.gameObject.SetActive(false);
            skip.gameObject.SetActive(false);
            if (actions) actions.gameObject.SetActive(false);
            ShowTapHint();
            dim.color = WithAlpha(dimColor, Mathf.Clamp(opacity, .45f, .75f));
            dim.raycastTarget = true;
            ShowAuthored(blocking: true, allowTapAdvance: true);
            return true;
        }

        internal bool ShowBoosterGuided(string name, string heading, string copy, float opacity)
        {
            if (!PrepareTargets(FindTarget(name), null, true)) return false;
            boosterIntroduction = false;
            ShowTapHint(trial: true);
            CosmicCargo.Home.UiText.Write(title, heading);
            CosmicCargo.Home.UiText.Write(body, copy);
            next.gameObject.SetActive(false);
            skip.gameObject.SetActive(false);
            if (actions) actions.gameObject.SetActive(false);
            boosterSpotlight = true;
            tapToAdvance = false;
            ShowAuthored(blocking: false, allowTapAdvance: false);
            dim.color = WithAlpha(dimColor, Mathf.Clamp(opacity, .45f, .75f));
            dim.raycastTarget = false;
            root.SetAsLastSibling();
            Fit();
            return true;
        }

        /// <summary>Hint thường (có nút) kèm tay chỉ và vùng sáng như bài booster, nhưng không chặn thao tác
        /// và giữ thẻ ngoài vùng kệ.</summary>
        internal bool ShowSpotlightNamed(string name, string heading, string copy, float opacity)
        {
            targetSpotlight = keepShelfClear = true;
            if (!ShowTarget(heading, copy, FindTarget(name), showHand: true))
            {
                targetSpotlight = keepShelfClear = false;
                return false;
            }
            dim.color = WithAlpha(dimColor, Mathf.Clamp(opacity, .45f, .75f));
            dim.raycastTarget = false;
            Fit();
            return true;
        }

        private void ShowTapHint(bool trial = false)
        {
            if (!tapHint)
            {
                var hint = new GameObject("Tutorial Tap Instruction", typeof(RectTransform));
                hint.transform.SetParent(root, false);
                tapHint = hint.AddComponent<TextMeshProUGUI>();
                tapHint.font = body.font;
                tapHint.fontSharedMaterial = body.fontSharedMaterial;
                tapHint.alignment = TextAlignmentOptions.Center;
                tapHint.fontSize = 36f;
                tapHint.fontStyle = FontStyles.Bold;
                tapHint.color = Color.white;
                tapHint.outlineWidth = .18f;
                tapHint.outlineColor = new Color(.08f, .12f, .30f, .9f);
                tapHint.raycastTarget = false;
                var rect = tapHint.rectTransform;
                rect.anchorMin = rect.anchorMax = root.pivot;
                rect.pivot = new Vector2(.5f, .5f);
                rect.sizeDelta = new Vector2(Mathf.Min(authoredSize.x, 720f), 58f);
                tapHintGroup = hint.AddComponent<CanvasGroup>();
            }
            tapHint.text = CosmicCargo.Home.CosmicPreferences.Instance.Language == "vi"
                ? (trial ? "Chạm để thử" : "Chạm vào màn hình để tiếp tục")
                : (trial ? "Tap to try" : "Tap the screen to continue");
            tapHint.gameObject.SetActive(true);
            tapHint.transform.SetAsLastSibling();
        }

        private void ClearTapHint()
        {
            boosterIntroduction = false;
            if (tapHint) tapHint.gameObject.SetActive(false);
            if (actions) actions.gameObject.SetActive(false);
        }

        private void UpdateBoosterSpotlight(Rect target)
        {
            if (spotlightShades == null)
            {
                spotlightShades = new Image[4];
                for (int i = 0; i < spotlightShades.Length; i++)
                {
                    var shade = new GameObject("BoosterSpotlightShade", typeof(Image)).GetComponent<Image>();
                    shade.transform.SetParent(root, false);
                    shade.transform.SetAsFirstSibling();
                    spotlightShades[i] = shade;
                }
                var tail = new GameObject("BoosterCoachTail", typeof(Image)).GetComponent<Image>();
                tail.color = new Color(1f, .95f, .83f);
                tail.raycastTarget = false;
                coachTail = tail.rectTransform;
                coachTail.SetParent(root, false);
                coachTail.SetSiblingIndex(card.GetSiblingIndex());
                coachTail.localRotation = Quaternion.Euler(0, 0, 45);
            }
            Rect area = UiBounds((RectTransform)canvas.transform);
            const float margin = 7f;
            float left = Mathf.Clamp(target.xMin - margin, area.xMin, area.xMax);
            float right = Mathf.Clamp(target.xMax + margin, left, area.xMax);
            float bottom = Mathf.Clamp(target.yMin - margin, area.yMin, area.yMax);
            float top = Mathf.Clamp(target.yMax + margin, bottom, area.yMax);
            SetShade(0, Rect.MinMaxRect(area.xMin, area.yMin, left, area.yMax));
            SetShade(1, Rect.MinMaxRect(right, area.yMin, area.xMax, area.yMax));
            SetShade(2, Rect.MinMaxRect(left, area.yMin, right, bottom));
            SetShade(3, Rect.MinMaxRect(left, top, right, area.yMax));

            Rect panel = UiBounds(card);
            float x = Mathf.Clamp(target.center.x, panel.xMin + 36, panel.xMax - 36);
            float y = target.center.y < panel.center.y ? panel.yMin + 4 : panel.yMax - 4;
            SetOverlayRect(coachTail, new Rect(x - 15, y - 15, 30, 30));
            coachTail.gameObject.SetActive(card.gameObject.activeSelf);
        }

        private void SetShade(int index, Rect bounds)
        {
            Image shade = spotlightShades[index];
            shade.color = dim.color;
            // Vùng sáng của hint thường chỉ để nhìn: thao tác kéo trên kệ vẫn đi qua.
            shade.raycastTarget = !targetSpotlight;
            SetOverlayRect(shade.rectTransform, bounds);
            shade.gameObject.SetActive(bounds.width > 0 && bounds.height > 0);
        }

        private void SetOverlayRect(RectTransform rect, Rect bounds)
        {
            rect.anchorMin = rect.anchorMax = root.pivot;
            rect.anchoredPosition = bounds.center;
            rect.sizeDelta = bounds.size;
        }

        private static Color WithAlpha(Color color, float alpha) => MotionRuntime.WithAlpha(color, alpha);

        internal void ShowAuthored(bool blocking, bool allowTapAdvance = false)
        {
            bool entrance = !showing || modal != blocking;
            modal = blocking;
            showing = true;
            tapToAdvance = allowTapAdvance;
            layoutDirty = true;
            dim.gameObject.SetActive(blocking || allowTapAdvance);
            // Intro still catches taps across the screen; its visual shade is
            // supplied by the same four spotlight pieces as Guided Interaction.
            // Contextual lessons still use the transparent full-screen catcher so a
            // tap anywhere advances, but they must not darken the board. Modal intro
            // and the spotlight shades retain their authored dimming.
            dim.canvasRenderer.SetAlpha(boosterSpotlight || (allowTapAdvance && !blocking) ? .001f : 1f);
            card.gameObject.SetActive(true);
            if (actions) actions.gameObject.SetActive(false);
            next.gameObject.SetActive(false);
            skip.gameObject.SetActive(false);
            if (allowTapAdvance) ShowTapHint();
            else if (tapHint && !boosterSpotlight) tapHint.gameObject.SetActive(false);
            if (entrance && blocking) CosmicCargo.Audio.GameAudio.PlayPopupOpen();
            root.SetAsLastSibling();
            Fit();
            if (entrance && !useSceneLayout) animation.PlayEntrance();
        }

        internal bool ShowNamed(string name, string heading, string copy, bool showHand = false)
            => ShowTarget(heading, copy, FindTarget(name), showHand: showHand);

        internal bool ShowAuthoredNamed(string name)
            => ShowAuthoredTarget(FindTarget(name));

        private RectTransform FindTarget(string name)
        {
            foreach (var rect in safe.GetComponentsInChildren<RectTransform>(true))
                if (rect.name == name && rect.gameObject.activeInHierarchy)
                    return rect;
            return null;
        }

        internal bool ShowTarget(string heading, string copy, Transform from, Transform to = null,
            bool canAcknowledge = true, bool showHand = false)
        {
            if (!PrepareTargets(from, to, showHand)) return false;
            Show(heading, copy, false, null, canAcknowledge);
            return true;
        }

        internal bool ShowAuthoredTarget(Transform from, Transform to = null)
        {
            if (!PrepareTargets(from, to, showHand: true)) return false;
            ShowAuthored(blocking: false);
            return true;
        }

        private bool PrepareTargets(Transform from, Transform to, bool showHand)
        {
            SetTargets(from, to);
            this.showHand = showHand;
            return TryLocate(source, out _, out _) && (!to || TryLocate(destination, out _, out _));
        }

        internal void SetTargets(Transform from, Transform to)
        {
            source = new Aim(from);
            destination = new Aim(to);
            pointer.Stop();
            if (from) layoutDirty = true;
        }

        internal void Hide()
        {
            ClearTapHint();
            showing = false;
            tapToAdvance = false;
            boosterSpotlight = false;
            targetSpotlight = keepShelfClear = false;
            if (spotlightShades != null)
                foreach (var shade in spotlightShades) shade.gameObject.SetActive(false);
            if (coachTail) coachTail.gameObject.SetActive(false);
            SetTargets(null, null);
            dim.gameObject.SetActive(false);
            dim.color = dimColor;
            dim.canvasRenderer.SetAlpha(1f);
            dim.raycastTarget = true;
            next.gameObject.SetActive(false);
            skip.gameObject.SetActive(false);
            card.gameObject.SetActive(false);
        }

        internal void Fit() => FitAt(Time.unscaledTimeAsDouble);

        internal void FitAt(double now)
        {
            if (!showing || root.rect.width <= 0) return;
            Vector2 first = default, second = default;
            Rect firstBounds = default, secondBounds = default;
            bool fromVisible = (!modal || boosterSpotlight) && TryLocate(source, out first, out firstBounds);
            bool hasDestination = destination.Transform;
            bool toVisible = hasDestination && TryLocate(destination, out second, out secondBounds);
            int revision = bands ? bands.LayoutRevision : 0;
            if (!useSceneLayout && (layoutDirty || lastRect != root.rect || lastRevision != revision))
            {
                Reflow(fromVisible ? firstBounds : default, toVisible ? secondBounds : default);
                lastRevision = revision;
                lastRect = root.rect;
                layoutDirty = false;
            }
            if (useSceneLayout) PlaceAuthoredCard(fromVisible ? firstBounds : default, toVisible ? secondBounds : default,
                first, toVisible ? second : first);
            UpdateTapHint();
            if ((boosterSpotlight || targetSpotlight) && fromVisible) UpdateBoosterSpotlight(firstBounds);
            if (!showHand || !fromVisible || (hasDestination && !toVisible) ||
                (source.Drag && source.Drag.IsDragging) || (source.Item && source.Item.HasUnsettledMotion))
            {
                pointer.Stop();
                return;
            }
            if (boosterSpotlight || targetSpotlight)
                first.y = Mathf.Lerp(firstBounds.yMin, firstBounds.center.y, .76f);
            pointer.Present(first, toVisible ? second : first, toVisible, root.rect, now);
        }

        private void Reflow(Rect sourceBounds, Rect destinationBounds)
        {
            var safeArea = root.rect;
            float width = Mathf.Max(1, Mathf.Min(authoredSize.x, safeArea.width - 32));
            float contentHeight = MeasureContent(width, compact: false);
            bool textOnly = boosterIntroduction || boosterSpotlight;
            float height = textOnly ? contentHeight : Mathf.Max(authoredSize.y, contentHeight);
            float y = safeArea.center.y;
            bool fits = modal || TryCoachPosition(height, sourceBounds, destinationBounds, true, out y);
            if (!fits || contentHeight > authoredSize.y || height > safeArea.height - 32)
            {
                contentHeight = MeasureContent(width, compact: true);
                height = textOnly ? contentHeight : Mathf.Max(authoredSize.y, contentHeight);
                if (modal) height = Mathf.Max(1, Mathf.Min(height, safeArea.height - 32));
                else
                {
                    fits = TryCoachPosition(height, sourceBounds, destinationBounds, false, out y);
                    if (!fits && contentHeight < height)
                    {
                        height = contentHeight;
                        fits = TryCoachPosition(height, sourceBounds, destinationBounds, false, out y);
                    }
                }
            }
            if (!modal)
            {
                // Giữ vị trí đã tìm nếu không che vùng cần nhìn; nếu che thì dời theo chiều dọc.
                int hardCount = CollectHardAreas(sourceBounds, destinationBounds, sourceBounds.center,
                    destinationBounds.width > 0 ? destinationBounds.center : sourceBounds.center);
                int softCount = CollectSoftAreas();
                var area = Inset(safeArea, CardGap);
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    var preferred = new Rect(safeArea.center.x - width * .5f, (fits ? y : safeArea.center.y) - height * .5f, width, height);
                    if (TryPlaceCard(area, preferred, hardAreas, hardCount, softAreas, softWeights, softCount, CardGap, out float placed))
                    {
                        y = placed;
                        fits = true;
                        break;
                    }
                    if (contentHeight >= height) break;
                    height = contentHeight;
                }
            }
            if (card.gameObject.activeSelf != fits) card.gameObject.SetActive(fits);
            if (!fits) return;
            card.anchoredPosition = new Vector2(0, y - safeArea.center.y);
            card.sizeDelta = new Vector2(width, height);
            LayoutRebuilder.ForceRebuildLayoutImmediate(content);
        }

        private float MeasureContent(float width, bool compact)
        {
            float factor = Mathf.Clamp(width / 900, .78f, 1.1f);
            int horizontal = Mathf.RoundToInt((compact ? 40 : 52) * factor);
            int vertical = Mathf.RoundToInt((compact ? 32 : 44) * factor);
            stack.padding = new RectOffset(horizontal, horizontal, vertical, vertical);
            stack.spacing = (compact ? 8 : modal ? 26 : 18) * factor;
            title.fontSize = (modal ? 72 : compact ? 50 : 60) * factor;
            body.fontSize = (modal ? 45 : compact ? 32 : 38) * factor;
            title.color = body.color = new Color(.08f, .13f, .36f, 1f);
            title.alignment = TextAlignmentOptions.Center;
            body.alignment = TextAlignmentOptions.Center;
            float lineWidth = width - horizontal * 2;
            titleSize.preferredHeight = Mathf.Ceil(title.GetPreferredValues(lineWidth, float.PositiveInfinity).y + 8);
            bodySize.preferredHeight = Mathf.Ceil(body.GetPreferredValues(lineWidth, float.PositiveInfinity).y + 8);
            if (boosterIntroduction || boosterSpotlight)
                return vertical * 2 + stack.spacing + titleSize.preferredHeight + bodySize.preferredHeight
                    + 0f;
            // ≥ 132 canvas units (44 dp visible, secondary-button floor); TouchTargetSize extends the tap area to 48 dp.
            float buttonHeight = Mathf.Max(132, (modal ? 132 : 124) * factor);
            actions.spacing = 24 * factor;
            actionsSize.preferredHeight = buttonHeight;
            float pairWidth = Mathf.Min(270 * factor, (lineWidth - actions.spacing) * .5f);
            skipSize.preferredWidth = pairWidth;
            // A lone action (no Skip) gets a CTA width so its label stays on one line.
            nextSize.preferredWidth = skip.gameObject.activeSelf ? pairWidth : Mathf.Min(460 * factor, lineWidth);
            skipSize.preferredHeight = nextSize.preferredHeight = buttonHeight;
            float actionHeight = actions && actions.gameObject.activeSelf ? buttonHeight : 0f;
            return vertical * 2 + stack.spacing * 2 + titleSize.preferredHeight + bodySize.preferredHeight + actionHeight;
        }

        private void UpdateTapHint()
        {
            if (!tapHint || !tapHint.gameObject.activeSelf) return;
            Rect panel = UiBounds(card);
            Rect area = Inset(root.rect, 12f);
            RectTransform rect = tapHint.rectTransform;
            float width = Mathf.Min(rect.sizeDelta.x > 0 ? rect.sizeDelta.x : authoredSize.x, area.width);
            float height = rect.sizeDelta.y > 0 ? rect.sizeDelta.y : 58f;
            float x = Mathf.Clamp(panel.center.x, area.xMin + width * .5f, area.xMax - width * .5f);
            float y = panel.yMin - 20f - height * .5f;
            y = Mathf.Clamp(y, area.yMin + height * .5f, area.yMax - height * .5f);
            rect.anchorMin = rect.anchorMax = root.pivot;
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(width, height);
            if (tapHintGroup)
                tapHintGroup.alpha = .42f + .58f * (.5f + .5f * Mathf.Sin(Time.unscaledTime * 4.2f));
            tapHint.transform.SetAsLastSibling();
        }

        private bool TryCoachPosition(float height, Rect sourceBounds, Rect destinationBounds, bool outsideShelfOnly, out float y)
        {
            var area = root.rect;
            float bottom = area.yMin + 22, top = area.yMax - 22;
            if (bands)
            {
                if (bands.boosters) bottom = Mathf.Max(bottom, UiBounds(bands.boosters).yMax + 16);
                if (bands.header) top = Mathf.Min(top, UiBounds(bands.header).yMin - 16);
            }
            float outerBottom = bottom, outerTop = top;
            if (bands && bands.storage) bottom = Mathf.Max(bottom, UiBounds(bands.storage).yMax + 16);
            if (bands && bands.order) top = Mathf.Min(top, UiBounds(bands.order).yMin - 16);
            var shelfBounds = ShelfBounds();
            float belowTarget = area.yMax, aboveTarget = area.yMin;
            if (sourceBounds.width > 0)
            {
                belowTarget = Mathf.Min(belowTarget, sourceBounds.yMin - 24);
                aboveTarget = Mathf.Max(aboveTarget, sourceBounds.yMax + 24);
            }
            if (destinationBounds.width > 0)
            {
                belowTarget = Mathf.Min(belowTarget, destinationBounds.yMin - 24);
                aboveTarget = Mathf.Max(aboveTarget, destinationBounds.yMax + 24);
            }
            float belowShelf = shelfBounds.yMin - 14;
            float aboveShelf = shelfBounds.yMax + 14;
            if (TryBand(bottom, Mathf.Min(top, Mathf.Min(belowShelf, belowTarget)), belowShelf - height * .5f, height, out y) ||
                TryBand(Mathf.Max(bottom, Mathf.Max(aboveShelf, aboveTarget)), top, aboveShelf + height * .5f, height, out y))
                return true;
            if (outsideShelfOnly) return false;
            if (TryBand(bottom, Mathf.Min(top, belowTarget), belowShelf - height * .5f, height, out y) ||
                TryBand(Mathf.Max(bottom, aboveTarget), top, aboveShelf + height * .5f, height, out y))
                return true;
            if (destinationBounds.width > 0) return false;
            // A single-target hint may use the wider safe bands on a constrained Editor viewport.
            if (TryBand(outerBottom, Mathf.Min(outerTop, belowTarget), outerBottom + height * .5f, height, out y) ||
                TryBand(Mathf.Max(outerBottom, aboveTarget), outerTop, outerTop - height * .5f, height, out y))
                return true;
            if (TryBand(area.yMin + 16, belowTarget, area.yMin + height * .5f + 16, height, out y) ||
                TryBand(aboveTarget, area.yMax - 16, area.yMax - height * .5f - 16, height, out y))
                return true;
            // Keep the tip and dismissal accessible when a wide HUD target occupies most of a short preview.
            float tip = sourceBounds.center.y;
            return TryBand(area.yMin + 16, tip - 42, area.yMin + height * .5f + 16, height, out y) ||
                TryBand(tip + 42, area.yMax - 16, area.yMax - height * .5f - 16, height, out y);
        }

        // Thẻ đặt sẵn trong scene: giữ vị trí authored, chỉ dời theo chiều dọc khi chồng vùng cần nhìn.
        private void PlaceAuthoredCard(Rect sourceBounds, Rect destinationBounds, Vector2 sourceTip, Vector2 destinationTip)
        {
            if (!card.parent) return;
            Vector2 position = authoredPosition;
            if (!modal && sourceBounds.width > 0)
            {
                Rect current = UiBounds(card);
                Vector2 toAuthored = root.InverseTransformVector(card.parent.TransformVector(authoredPosition - card.anchoredPosition));
                Rect authored = new Rect(current.position + toAuthored, current.size);
                int hardCount = CollectHardAreas(sourceBounds, destinationBounds, sourceTip, destinationTip);
                int softCount = CollectSoftAreas();
                if (TryPlaceCard(Inset(root.rect, CardGap), authored, hardAreas, hardCount, softAreas, softWeights, softCount, CardGap, out float y))
                    position.y += card.parent.InverseTransformVector(root.TransformVector(new Vector3(0, y - authored.center.y))).y;
            }
            if ((card.anchoredPosition - position).sqrMagnitude > .01f) card.anchoredPosition = position;
        }

        private int CollectHardAreas(Rect sourceBounds, Rect destinationBounds, Vector2 sourceTip, Vector2 destinationTip)
        {
            int count = 0;
            bool hasSource = sourceBounds.width > 0, hasDestination = destinationBounds.width > 0;
            if (hasSource || hasDestination)
            {
                // Hộp bao nguồn + đích chứa cả đường kéo thẳng giữa hai điểm.
                Rect target = hasSource && hasDestination ? Union(sourceBounds, destinationBounds) : hasSource ? sourceBounds : destinationBounds;
                hardAreas[count++] = Expand(target, TargetClearance);
            }
            if (showHand && hasSource) hardAreas[count++] = pointer.Envelope(sourceTip, destinationTip, root.rect);
            if (keepShelfClear) hardAreas[count++] = ShelfBounds();
            return count;
        }

        private int CollectSoftAreas()
        {
            int count = 0;
            if (!bands) return 0;
            AddSoft(bands.header, 10, ref count);
            AddSoft(bands.order, 10, ref count);
            AddSoft(bands.storage, 1, ref count);
            AddSoft(bands.boosters, 1, ref count);
            return count;
        }

        private void AddSoft(RectTransform rect, float weight, ref int count)
        {
            if (!rect || !rect.gameObject.activeInHierarchy || count >= softAreas.Length) return;
            softAreas[count] = UiBounds(rect);
            softWeights[count++] = weight;
        }

        /// <summary>Chọn tâm Y cho thẻ: không giao vùng "cứng", trong <paramref name="area"/>, ít chồng vùng "mềm"
        /// nhất rồi gần vị trí ưu tiên nhất. Vị trí ưu tiên được giữ nguyên khi nó đã hợp lệ.</summary>
        internal static bool TryPlaceCard(Rect area, Rect card, Rect[] hard, int hardCount, Rect[] soft, float[] softWeight,
            int softCount, float gap, out float centerY)
        {
            centerY = card.center.y;
            float half = card.height * .5f, minY = area.yMin + half, maxY = area.yMax - half;
            if (card.yMin >= area.yMin && card.yMax <= area.yMax && !Blocks(card, hard, hardCount)) return true;
            if (minY > maxY) return false;
            float best = float.PositiveInfinity;
            bool found = false;
            for (int i = 0, count = hardCount * 2 + 3; i < count; i++)
            {
                float y = i == 0 ? card.center.y : i == 1 ? minY : i == 2 ? maxY :
                    ((i - 3) & 1) == 0 ? hard[(i - 3) / 2].yMax + gap + half : hard[(i - 3) / 2].yMin - gap - half;
                y = Mathf.Clamp(y, minY, maxY);
                var candidate = new Rect(card.x, y - half, card.width, card.height);
                if (Blocks(candidate, hard, hardCount)) continue;
                float score = Mathf.Abs(y - card.center.y);
                for (int s = 0; s < softCount; s++) score += OverlapArea(candidate, soft[s]) * softWeight[s];
                if (score < best)
                {
                    best = score;
                    centerY = y;
                    found = true;
                }
            }
            return found;
        }

        private static bool Blocks(Rect card, Rect[] hard, int count)
        {
            for (int i = 0; i < count; i++) if (card.Overlaps(hard[i])) return true;
            return false;
        }

        private static float OverlapArea(Rect a, Rect b) =>
            Mathf.Max(0, Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin)) *
            Mathf.Max(0, Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin));

        private static Rect Union(Rect a, Rect b) =>
            Rect.MinMaxRect(Mathf.Min(a.xMin, b.xMin), Mathf.Min(a.yMin, b.yMin), Mathf.Max(a.xMax, b.xMax), Mathf.Max(a.yMax, b.yMax));

        private static Rect Expand(Rect r, float by) => Rect.MinMaxRect(r.xMin - by, r.yMin - by, r.xMax + by, r.yMax + by);

        private static Rect Inset(Rect r, float by) => Expand(r, -by);

        private static bool TryBand(float bottom, float top, float preferred, float height, out float center)
        {
            float half = height * .5f;
            center = top - bottom >= height ? Mathf.Clamp(preferred, bottom + half, top - half) : 0;
            return top - bottom >= height;
        }

        private Camera UiCamera => canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;

        private Rect UiBounds(RectTransform rect)
        {
            var min = (Vector2)root.InverseTransformPoint(rect.TransformPoint(rect.rect.min));
            var max = (Vector2)root.InverseTransformPoint(rect.TransformPoint(rect.rect.max));
            return Rect.MinMaxRect(Mathf.Min(min.x, max.x), Mathf.Min(min.y, max.y), Mathf.Max(min.x, max.x), Mathf.Max(min.y, max.y));
        }

        private Rect ShelfBounds()
        {
            if (!shelf || !shelf.sharedMesh || !gameCamera)
                return bands && bands.shelfViewport ? UiBounds(bands.shelfViewport) : root.rect;
            var bounds = shelf.sharedMesh.bounds;
            Vector2 min = new Vector2(float.PositiveInfinity, float.PositiveInfinity), max = -min;
            for (int corner = 0; corner < 8; corner++)
            {
                var pointOnMesh = new Vector3((corner & 1) == 0 ? bounds.min.x : bounds.max.x,
                    (corner & 2) == 0 ? bounds.min.y : bounds.max.y, (corner & 4) == 0 ? bounds.min.z : bounds.max.z);
                var world = shelf.transform.TransformPoint(pointOnMesh);
                RectTransformUtility.ScreenPointToLocalPointInRectangle(root, gameCamera.WorldToScreenPoint(world), UiCamera, out var point);
                min = Vector2.Min(min, point);
                max = Vector2.Max(max, point);
            }
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        private bool TryLocate(Aim target, out Vector2 center, out Rect footprint)
        {
            center = Vector2.zero;
            footprint = default;
            if (!target.Transform || !target.Transform.gameObject.activeInHierarchy) return false;
            if (target.Rect)
            {
                footprint = UiBounds(target.Rect);
                center = footprint.center;
                return root.rect.Contains(center);
            }
            if (!gameCamera) return false;
            Vector3 position = target.Transform.position;
            if (target.Sprite) position = ProductCenter(target);
            if (target.IsSlot && source.Sprite) position += ProductCenter(source) - source.Transform.position;
            var screen = gameCamera.WorldToScreenPoint(position);
            screen.x = gameCamera.WorldToScreenPoint(target.Transform.position).x;
            if (screen.z <= 0 || !RectTransformUtility.ScreenPointToLocalPointInRectangle(root, screen, UiCamera, out center))
                return false;
            var size = target.IsCell ? new Vector2(260, 134) : new Vector2(112, 136);
            footprint = new Rect(center - size * .5f, size);
            // Sản phẩm thật có thể lớn hơn hộp cố định trên màn cao: bao cả sprite (ô trống dùng sprite của món nguồn).
            if (target.Sprite) footprint = Union(footprint, Projected(target.Sprite.bounds, Vector3.zero));
            else if (target.IsSlot && source.Sprite)
                footprint = Union(footprint, Projected(source.Sprite.bounds, target.Transform.position - source.Transform.position));
            else if (target.IsCell)
            {
                target.Transform.GetComponentsInChildren(false, cellColliders);
                foreach (var lane in cellColliders) footprint = Union(footprint, Projected(lane.bounds, Vector3.zero));
            }
            return root.rect.Contains(center);
        }

        private Rect Projected(Bounds bounds, Vector3 offset)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(root, gameCamera.WorldToScreenPoint(bounds.min + offset), UiCamera, out var a);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(root, gameCamera.WorldToScreenPoint(bounds.max + offset), UiCamera, out var b);
            return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
        }

        private static Vector3 ProductCenter(Aim item) =>
            Vector3.Lerp(item.Sprite.bounds.center, item.Motion.StandingBaseWorld, .30f);
    }
}
