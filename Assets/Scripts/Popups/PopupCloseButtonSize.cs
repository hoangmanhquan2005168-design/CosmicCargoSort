using UnityEngine;

namespace CosmicCargo.Popups
{
    [DisallowMultipleComponent, RequireComponent(typeof(RectTransform))]
    public sealed class PopupCloseButtonSize : MonoBehaviour
    {
        public const float DesignWidth = 1080f;
        public const float DesignDiameter = 132f; // 44 dp visual (UiLayoutStandard.CloseDiameter); was 116
        public const float DesignGlyphSize = 70f; // was 62

        [SerializeField] private RectTransform responsiveLayout;
        [SerializeField, Min(.01f)] private float authoredLayoutScale = 1f;

        private RectTransform button;
        private Canvas canvas;
        private Vector2 authoredSize;

        private void Awake()
        {
            button = (RectTransform)transform;
            authoredSize = button.sizeDelta;
            var nearestCanvas = GetComponentInParent<Canvas>();
            if (nearestCanvas) canvas = nearestCanvas.rootCanvas;
        }

        private void OnEnable()
        {
            Canvas.willRenderCanvases += UpdateSize;
            UpdateSize();
        }

        private void OnDisable() => Canvas.willRenderCanvases -= UpdateSize;

        private void UpdateSize()
        {
            if (!canvas || canvas.pixelRect.width <= 0f || canvas.scaleFactor <= 0f) return;
            float layoutScale = responsiveLayout ? responsiveLayout.localScale.x : 1f;
            if (layoutScale <= 0f) return;

            // Giữ nguyên kích thước khi đổi Canvas Scaler hoặc khi bố cục Daily co theo safe area.
            // Chỉ sửa kích thước rect để animation vẫn có toàn quyền điều khiển scale của nút.
            float factor = canvas.pixelRect.width / (DesignWidth * canvas.scaleFactor);
            Vector2 size = authoredSize * (factor * authoredLayoutScale / layoutScale);
            if (button.sizeDelta != size) button.sizeDelta = size;
        }
    }
}
