using TMPro;
using UnityEngine;

namespace CosmicCargo.Popups
{
    internal static class PopupSignboard
    {
        internal static RectTransform Create(string name, Transform parent, Sprite skin, Color color)
        {
            var plate = PopupView.Rect(name, parent);
            var shadow = PopupView.Image("Signboard Shadow", plate, skin, new Color32(14, 43, 91, 125));
            PopupView.Stretch(shadow.rectTransform);
            shadow.rectTransform.anchoredPosition = new Vector2(0, -4);
            // The face covers the shadow except for its lower edge.
            PopupView.Stretch(PopupView.Image("Signboard Face", plate, skin, color).rectTransform);
            return plate;
        }

        internal static void Letter(TMP_Text label, float min, float max)
        {
            label.color = new Color32(249, 252, 255, 255);
            label.enableAutoSizing = true;
            label.fontSizeMin = min;
            label.fontSizeMax = max;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.alignment = TextAlignmentOptions.Center;
        }
    }
}
