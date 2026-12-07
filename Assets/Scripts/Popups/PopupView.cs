using System;
using System.Collections.Generic;
using CosmicCargo.Motion;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CosmicCargo.Popups
{
    internal sealed class PopupView
    {
        private const float Inset = 34;
        private const float Gap = 14;
        private readonly PopupTheme theme;
        private readonly PopupFamily family;
        private readonly bool hasSignboard;
        private readonly RectTransform titleBoard;
        private readonly TMP_Text title, message, detail, value;
        private readonly LayoutElement titleHeight, messageHeight, detailHeight, viewportHeight, actionHeight;
        private readonly RectTransform body, actions;
        private readonly ScrollRect scroll;
        private readonly List<Button> buttons = new();
        private readonly List<TMP_Text> actionLabels = new();
        private readonly float heroHeight, customHeight;
        private readonly Button close;

        internal RectTransform Card { get; }
        internal CanvasGroup Group { get; }
        internal Button Primary { get; }
        internal Button FocusTarget => !Primary.IsInteractable() && close ? close : Primary;

        internal PopupView(RectTransform parent, PopupTheme theme, PopupRequest request,
            Action<PopupAction> action, Action dismiss, Action back)
        {
            this.theme = theme;
            family = request.Family;
            hasSignboard = request.TitleArtwork;
            Card = Rect($"{family} Popup", parent);
            Group = Card.gameObject.AddComponent<CanvasGroup>();
            Group.interactable = false;
            Sprite skin = hasSignboard ? theme.systemPanel : family switch
            {
                PopupFamily.Action => theme.actionPanel,
                PopupFamily.Reward => theme.rewardPanel,
                _ => theme.systemPanel
            };
            var shadow = Image("Panel Shadow", Card, skin, new Color32(5, 19, 43, 115));
            Stretch(shadow.rectTransform);
            shadow.rectTransform.anchoredPosition = new Vector2(0, -9);
            Stretch(Image("Panel Frame", Card, skin, Color.white, true).rectTransform);

            if (hasSignboard)
            {
                var ornament = Image("Title Artwork", Card, request.TitleArtwork, Color.white);
                ornament.preserveAspect = true;
                ornament.rectTransform.anchorMin = ornament.rectTransform.anchorMax = new Vector2(.5f, 1);
                ornament.rectTransform.anchoredPosition = new Vector2(0, 44);
                ornament.rectTransform.sizeDelta = new Vector2(184, 164);
            }

            var stack = Rect("Popup Content", Card);
            Stretch(stack, ContentInset, hasSignboard ? 26 : 32);
            Column(stack, Gap);
            string badge = family switch
            {
                PopupFamily.Action => "BOOSTER BAY",
                PopupFamily.Reward => "MISSION REWARD",
                _ => "MISSION CONTROL"
            };
            if (!hasSignboard)
            {
                var eyebrowRow = Rect("Family Header", stack);
                Size(eyebrowRow, 37);
                var eyebrow = Image("Family Badge", eyebrowRow, theme.inset, theme.badge).rectTransform;
                eyebrow.sizeDelta = new Vector2(236, 36);
                var tag = Text("Family Label", eyebrow, theme, badge, 22, family == PopupFamily.Reward ? theme.gold : theme.cyan);
                Stretch(tag.rectTransform, 8, 0);
            }

            var heading = Rect("Title Row", stack);
            titleHeight = Size(heading, 58);
            if (hasSignboard)
            {
                titleBoard = PopupSignboard.Create("Daily Supply Signboard", heading, theme.secondary, new Color32(125, 183, 255, 255));
                title = Text("Popup Title", titleBoard, theme, request.Title, 49, Color.white);
                PopupSignboard.Letter(title, 27, 49);
                Stretch(title.rectTransform, 45, 3);
                Star(titleBoard, .081f, .50f, 29, -10);
                Star(titleBoard, .919f, .50f, 29, 10);
            }
            else
            {
                title = Text("Popup Title", heading, theme, request.Title, family == PopupFamily.Reward ? 52 : 47, theme.ink);
                Stretch(title.rectTransform, 5, 0);
            }

            var view = Image("Scrollable Body", stack, null, Color.clear, true);
            view.canvasRenderer.cullTransparentMesh = false;
            viewportHeight = Size(view.rectTransform, 100);
            view.gameObject.AddComponent<RectMask2D>();
            scroll = view.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 32;
            scroll.viewport = view.rectTransform;
            body = Rect("Body Content", view.transform);
            body.anchorMin = new Vector2(0, 1);
            body.anchorMax = Vector2.one;
            body.pivot = new Vector2(.5f, 1);
            body.sizeDelta = Vector2.zero;
            Column(body, 12);
            scroll.content = body;

            if (request.Hero)
            {
                heroHeight = family == PopupFamily.Reward ? 236 : 204;
                var hero = Image("Hero Stage", body, theme.inset,
                    family == PopupFamily.Reward ? new Color32(255, 244, 207, 255) : new Color32(214, 242, 255, 255));
                Size(hero.rectTransform, heroHeight);
                var icon = Image("Hero Icon", hero.transform, request.Hero, Color.white);
                icon.type = UnityEngine.UI.Image.Type.Simple;
                icon.preserveAspect = true;
                float iconInset = family == PopupFamily.Reward ? .13f : .20f;
                icon.rectTransform.anchorMin = new Vector2(iconInset, 0);
                icon.rectTransform.anchorMax = new Vector2(1 - iconInset, 1);
                icon.rectTransform.offsetMin = new Vector2(0, 16);
                icon.rectTransform.offsetMax = new Vector2(0, -16);
                if (family == PopupFamily.Reward && theme.star)
                {
                    Star(hero.transform, .19f, .64f, 43, 13);
                    Star(hero.transform, .81f, .74f, 34, -14);
                }
            }
            if (!string.IsNullOrEmpty(request.Value))
            {
                var valueRow = Rect("Value Row", body);
                Size(valueRow, 59);
                var plate = Image("Value Plate", valueRow, theme.inset, theme.badge).rectTransform;
                plate.sizeDelta = new Vector2(254, 54);
                value = Text("Popup Value", plate, theme, request.Value, 32, theme.gold);
                Stretch(value.rectTransform, 14, 0);
                if (request.ValueIcon)
                {
                    var currency = Image("Value Icon", plate, request.ValueIcon, Color.white);
                    currency.preserveAspect = true;
                    currency.rectTransform.anchorMin = currency.rectTransform.anchorMax = new Vector2(0, .5f);
                    currency.rectTransform.anchoredPosition = new Vector2(35, 0);
                    currency.rectTransform.sizeDelta = Vector2.one * 37;
                    value.rectTransform.offsetMin = new Vector2(62, 0);
                }
            }
            if (!hasSignboard || !string.IsNullOrEmpty(request.Message))
            {
                message = Text("Popup Message", body, theme, request.Message, 29, theme.ink);
                messageHeight = Size(message.rectTransform, 45);
            }
            if (request.BuildContent != null)
            {
                var content = Rect("Custom Content", body);
                customHeight = request.ContentHeight;
                Size(content, customHeight);
                request.BuildContent(content);
            }
            if (!string.IsNullOrEmpty(request.Detail))
            {
                detail = Text("Popup Detail", body, theme, request.Detail, 24, theme.mutedInk);
                detailHeight = Size(detail.rectTransform, 40);
            }

            actions = Rect("Popup Actions", stack);
            actionHeight = Size(actions, theme.actionHeight);
            if (request.Secondary != null)
                AddAction("Secondary Action", theme.secondary, theme.ink, request.Secondary, action);
            Primary = AddAction("Primary Action", theme.primary, new Color32(12, 57, 50, 255), request.Primary, action);
            if (hasSignboard)
            {
                var caption = actionLabels[actionLabels.Count - 1];
                caption.fontSizeMax = 43;
                caption.fontSizeMin = 23;
                caption.textWrappingMode = TextWrappingModes.NoWrap;
            }
            if (request.ShowClose)
            {
                close = MakeButton("Close Popup", Card, theme.closePlate);
                close.gameObject.AddComponent<TouchTargetSize>();
                var rect = (RectTransform)close.transform;
                rect.anchorMin = rect.anchorMax = Vector2.one;
                rect.anchoredPosition = new Vector2(-48, -48);
                float closeScale = PopupHost.ReferenceWidth / PopupCloseButtonSize.DesignWidth;
                rect.sizeDelta = Vector2.one * (PopupCloseButtonSize.DesignDiameter * closeScale);
                var mark = Image("Close Icon", rect, theme.closeIcon, Color.white);
                mark.preserveAspect = true;
                mark.rectTransform.sizeDelta = Vector2.one * (PopupCloseButtonSize.DesignGlyphSize * closeScale);
                close.onClick.AddListener(() => dismiss());
            }
            ConfigureNavigation(back);
        }

        private float ContentInset => hasSignboard ? 26 : Inset;
        private float MinimumActionHeight =>
            UiDesignTokens.MinTouchCanvasUnits * PopupHost.ReferenceWidth / PopupCloseButtonSize.DesignWidth;

        internal void Fit(Vector2 safeSize)
        {
            float limit = hasSignboard ? 656 : family == PopupFamily.System ? 556 : family == PopupFamily.Action ? 604 : 632;
            float margin = hasSignboard ? 16 : theme.margin;
            float width = Mathf.Max(1, Mathf.Min(limit, safeSize.x - margin * 2));
            float contentWidth = Mathf.Max(1, width - ContentInset * 2);
            bool vertical = buttons.Count > 1 &&
                (contentWidth < 424 || actionLabels[0].preferredWidth + actionLabels[1].preferredWidth + 92 > contentWidth);
            SetActionLayout(vertical, contentWidth);

            titleHeight.preferredHeight = hasSignboard ? 90 : Mathf.Max(57,
                title.GetPreferredValues(title.text, Mathf.Max(1, contentWidth - 10), 0).y);
            if (hasSignboard)
                titleBoard.sizeDelta = new Vector2(Mathf.Clamp(contentWidth - 102, 1, 448), 86);
            if (message)
                messageHeight.preferredHeight = Mathf.Max(42, message.GetPreferredValues(message.text, contentWidth, 0).y + 4);
            if (detail)
                detailHeight.preferredHeight = Mathf.Max(33, detail.GetPreferredValues(detail.text, contentWidth, 0).y + 4);
            float contentHeight = message ? messageHeight.preferredHeight : 0;
            if (heroHeight > 0) contentHeight += heroHeight + 12;
            if (value) contentHeight += 59 + 12;
            if (detail) contentHeight += detailHeight.preferredHeight + 12;
            if (customHeight > 0) contentHeight += customHeight + (contentHeight > 0 ? 12 : 0);
            float chrome = (hasSignboard ? 52 + Gap * 2 : 64 + 37 + Gap * 3) +
                titleHeight.preferredHeight + actionHeight.preferredHeight;
            float artworkRoom = hasSignboard ? 134 : 0;
            viewportHeight.preferredHeight = Mathf.Min(contentHeight, Mathf.Max(40, safeSize.y - margin * 2 - chrome - artworkRoom));
            Card.sizeDelta = new Vector2(width, chrome + viewportHeight.preferredHeight);
            if (hasSignboard) Card.anchoredPosition = new Vector2(0, -artworkRoom * .42f);
            body.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, contentHeight);
            scroll.vertical = contentHeight > viewportHeight.preferredHeight + .5f;
        }

        internal void SetPrimary(string label, bool enabled)
        {
            CosmicCargo.Home.UiText.Write(actionLabels[actionLabels.Count - 1], label);
            Primary.interactable = enabled;
            if (hasSignboard && Primary.targetGraphic is Image image)
            {
                image.sprite = enabled ? theme.primary : theme.inset;
                image.color = enabled ? Color.white : new Color32(218, 230, 248, 255);
                actionLabels[actionLabels.Count - 1].color = enabled ? new Color32(12, 57, 50, 255) : theme.ink;
            }
            else Primary.targetGraphic.color = enabled ? Color.white : new Color32(146, 167, 177, 255);
        }

        private void SetActionLayout(bool vertical, float contentWidth)
        {
            for (int i = 0; i < buttons.Count; i++)
            {
                var rect = (RectTransform)buttons[i].transform;
                float start = i / (float)buttons.Count;
                float end = (i + 1) / (float)buttons.Count;
                rect.anchorMin = vertical ? new Vector2(0, 1 - end) : new Vector2(start, 0);
                rect.anchorMax = vertical ? new Vector2(1, 1 - start) : new Vector2(end, 1);
                rect.offsetMin = vertical ? new Vector2(0, i == buttons.Count - 1 ? 0 : 6)
                    : new Vector2(i == 0 ? 0 : 6, 0);
                rect.offsetMax = vertical ? new Vector2(0, i == 0 ? 0 : -6)
                    : new Vector2(i == buttons.Count - 1 ? 0 : -6, 0);
                if (hasSignboard && buttons.Count == 1)
                {
                    rect.anchorMin = new Vector2(.12f, 0);
                    rect.anchorMax = new Vector2(.88f, 1);
                }
            }
            // CTA actions use a content-driven 2.8:1 ratio. The touch floor is retained for
            // accessibility; this only clamps very narrow devices where the ratio would
            // otherwise produce a target smaller than the minimum touch size.
            float gapWidth = 12f;
            float buttonWidth = vertical
                ? contentWidth
                : (contentWidth - gapWidth * Mathf.Max(0, buttons.Count - 1)) / Mathf.Max(1, buttons.Count);
            if (hasSignboard && buttons.Count == 1) buttonWidth = contentWidth * .76f;
            float buttonHeight = Mathf.Max(MinimumActionHeight, buttonWidth / 2.8f);
            actionHeight.preferredHeight = vertical
                ? buttonHeight * buttons.Count + 12 * (buttons.Count - 1)
                : buttonHeight;
        }

        private Button AddAction(string name, Sprite skin, Color color, PopupAction model, Action<PopupAction> action)
        {
            Button button = MakeButton(name, actions, skin);
            button.gameObject.AddComponent<TouchTargetSize>();
            var label = Text("Action Label", button.transform, theme, model.Label, 30, color);
            label.enableAutoSizing = true;
            label.fontSizeMin = 21;
            label.fontSizeMax = 30;
            Stretch(label.rectTransform, 16, 6);
            button.onClick.AddListener(() => action(model));
            buttons.Add(button);
            actionLabels.Add(label);
            return button;
        }

        private void ConfigureNavigation(Action back)
        {
            var focus = new List<Button>(buttons);
            if (close) focus.Add(close);
            for (int i = 0; i < focus.Count; i++)
            {
                var previous = focus[(i + focus.Count - 1) % focus.Count];
                var next = focus[(i + 1) % focus.Count];
                focus[i].navigation = new Navigation
                {
                    mode = Navigation.Mode.Explicit, selectOnLeft = previous, selectOnUp = previous,
                    selectOnRight = next, selectOnDown = next
                };
                focus[i].gameObject.AddComponent<PopupBackHandler>().Dismiss = back;
            }
        }

        private void Star(Transform parent, float x, float y, float size, float angle)
        {
            var star = Image("Reward Star", parent, theme.star, Color.white);
            star.preserveAspect = true;
            var rect = star.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(x, y);
            rect.sizeDelta = Vector2.one * size;
            rect.localRotation = Quaternion.Euler(0, 0, angle);
        }

        internal static Button MakeButton(string name, Transform parent, Sprite skin)
        {
            var image = Image(name, parent, skin, Color.white, true);
            if (image.type == UnityEngine.UI.Image.Type.Sliced && !image.GetComponent<PillSliceFitter>())
                image.gameObject.AddComponent<PillSliceFitter>();
            var button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            var colors = button.colors;
            colors.selectedColor = new Color32(228, 244, 255, 255);
            colors.pressedColor = new Color32(200, 222, 241, 255);
            // Opening and closing already communicate non-interactivity through the card fade.
            colors.disabledColor = Color.white;
            colors.fadeDuration = .11f;
            button.colors = colors;
            image.gameObject.AddComponent<UiMotion>().buttonFeedback = true;
            return button;
        }

        private static void Column(RectTransform parent, float spacing)
        {
            var layout = parent.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = spacing;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
        }

        private static LayoutElement Size(RectTransform rect, float height)
        {
            var element = rect.gameObject.AddComponent<LayoutElement>();
            element.preferredHeight = height;
            return element;
        }

        internal static RectTransform Rect(string name, Transform parent)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            return rect;
        }

        internal static Image Image(string name, Transform parent, Sprite sprite, Color color, bool raycast = false)
        {
            var image = Rect(name, parent).gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.raycastTarget = raycast;
            if (sprite && sprite.border != Vector4.zero) image.type = UnityEngine.UI.Image.Type.Sliced;
            return image;
        }

        internal static TextMeshProUGUI Text(string name, Transform parent, PopupTheme theme, string copy, float size, Color color)
        {
            var text = Rect(name, parent).gameObject.AddComponent<TextMeshProUGUI>();
            text.font = theme.font;
            CosmicCargo.Home.UiText.Write(text, copy);
            text.fontSize = size;
            text.color = color;
            text.alignment = TextAlignmentOptions.Center;
            text.raycastTarget = false;
            return text;
        }

        internal static void Stretch(RectTransform rect, float x = 0, float y = 0)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(x, y);
            rect.offsetMax = new Vector2(-x, -y);
        }
    }
}
