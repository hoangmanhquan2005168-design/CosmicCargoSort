using UnityEngine;

namespace CosmicCargo.Shop
{
    [ExecuteAlways]
    public sealed class ShopResponsiveLayout : MonoBehaviour
    {
        public RectTransform safeArea, column, dialogSafeArea, dialogPanel;
        [Min(1)] public float maxColumnWidth = 1080;
        [Min(1)] public float maxDialogWidth = 850;
        private void OnEnable() => Canvas.willRenderCanvases += ApplyLayout;
        private void OnDisable() => Canvas.willRenderCanvases -= ApplyLayout;

        private void LateUpdate() => ApplyLayout();

        internal void ApplyLayout()
        {
            if (safeArea == null || column == null) return;
            FitWidth(column, Mathf.Min(maxColumnWidth, safeArea.rect.width));
            if (dialogSafeArea != null && dialogPanel != null)
                FitWidth(dialogPanel, Mathf.Clamp(dialogSafeArea.rect.width - 64, 1, maxDialogWidth));
        }

        private static void FitWidth(RectTransform rect, float width)
        {
            if (!Mathf.Approximately(rect.rect.width, width))
                rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
        }
    }
}
