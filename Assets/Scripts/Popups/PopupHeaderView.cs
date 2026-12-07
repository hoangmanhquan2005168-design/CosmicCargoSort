using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CosmicCargo.Popups
{
    public enum PopupHeaderKind { Settings, Pause, Daily, Chest, LevelStart, QuitConfirm, Revive }

    /// <summary>
    /// Dữ liệu trình bày cho cụm header popup (tấm + ô icon + hình + phụ họa).
    /// Giữ các lớp sprite và tùy chọn khớp popup với bề rộng vùng an toàn.
    /// Các lớp tách riêng để sau này làm animation.
    /// </summary>
    [ExecuteAlways, DisallowMultipleComponent]
    public sealed class PopupHeaderView : MonoBehaviour
    {
        internal const float ViewportSideGap = 24f;
        internal const float AnimatedSideGap = 8f;
        private const float VerticalGap = 20f;

        [SerializeField] private PopupHeaderKind kind;

        [Header("Lớp (vẽ từ sau ra trước)")]
        [SerializeField] private Image accentLeft;
        [SerializeField] private Image accentRight;
        [SerializeField] private Image plate;
        [SerializeField] private Image tileBody;
        [SerializeField] private Image glyph;
        [Tooltip("Chữ tiêu đề có sẵn của popup (không thuộc prefab).")]
        [SerializeField] private TMP_Text titleText;

        [Header("Sprite của nhóm")]
        [SerializeField] private Sprite plateSprite;
        [SerializeField] private Sprite tileSprite;
        [SerializeField] private Sprite glyphSprite;
        [Tooltip("Phụ họa bên trái; bên phải dùng cùng sprite, lật bằng scale x = -1.")]
        [SerializeField] private Sprite accentSprite;

        [Tooltip("Vùng an toàn bao cả khung popup. Dùng khi popup cố định cần thu đồng tỷ lệ để đuôi ribbon vừa màn hình.")]
        [SerializeField] private RectTransform viewportFitRoot;
        [Tooltip("Khoảng hở từ đuôi dải băng tới mép an toàn, tính theo đơn vị canvas.")]
        [SerializeField, Min(0)] private float viewportSideGap = ViewportSideGap;
        [Tooltip("Khung cần kiểm tra thêm chiều cao khi màn hình thấp. Để trống nếu chỉ cần căn ngang.")]
        [SerializeField] private RectTransform viewportHeightFrame;
        private Vector3 viewportRestScale;
        private Rect ribbonRestBounds;
        private Rect contentRestBounds;
        private Canvas viewportCanvas;
        private RectTransform activeFitRoot;
        private readonly Vector3[] corners = new Vector3[4];
#if UNITY_EDITOR
        private DrivenRectTransformTracker previewTracker;
        private bool previewDrivingScale;
#endif

        public PopupHeaderKind Kind => kind;
        public Image AccentLeft => accentLeft;
        public Image AccentRight => accentRight;
        public Image Plate => plate;
        public Image TileBody => tileBody;
        public Image Glyph => glyph;
        public TMP_Text TitleText => titleText;

        private void OnEnable()
        {
            if (!plate || !viewportFitRoot || !viewportFitRoot.parent) return;
            var canvas = GetComponentInParent<Canvas>();
            if (!canvas) return;
            activeFitRoot = viewportFitRoot;
            if (!activeFitRoot) return;
            viewportRestScale = activeFitRoot.localScale;
            viewportCanvas = canvas.rootCanvas;
            MeasureRestBounds();
            Canvas.willRenderCanvases += FitToViewport;
        }

        private void OnDisable()
        {
            Canvas.willRenderCanvases -= FitToViewport;
#if UNITY_EDITOR
            previewTracker.Clear();
            previewDrivingScale = false;
#endif
            if (activeFitRoot) activeFitRoot.localScale = viewportRestScale;
            activeFitRoot = null;
            viewportCanvas = null;
        }

        private void MeasureRestBounds()
        {
            // The animator may already have folded the plate when this component is enabled.
            ribbonRestBounds = LocalBounds(plate.rectTransform, ignoreScale: true);
            if (!viewportHeightFrame) return;
            var frameBounds = LocalBounds(viewportHeightFrame, ignoreScale: true);
            var headerBounds = LocalBounds((RectTransform)transform, ignoreScale: false);
            contentRestBounds = Rect.MinMaxRect(frameBounds.xMin, Mathf.Min(frameBounds.yMin, headerBounds.yMin),
                frameBounds.xMax, Mathf.Max(frameBounds.yMax, headerBounds.yMax + headerBounds.height * .6f));
        }

        private Rect LocalBounds(RectTransform rect, bool ignoreScale)
        {
            rect.GetLocalCorners(corners);
            var matrix = ignoreScale
                ? rect.parent.localToWorldMatrix * Matrix4x4.TRS(rect.localPosition, rect.localRotation, Vector3.one)
                : rect.localToWorldMatrix;
            matrix = activeFitRoot.worldToLocalMatrix * matrix;
            var min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            var max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            foreach (var corner in corners)
            {
                Vector2 point = matrix.MultiplyPoint3x4(corner);
                min = Vector2.Min(min, point);
                max = Vector2.Max(max, point);
            }
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        private void FitToViewport()
        {
            if (!activeFitRoot || !viewportCanvas) return;
            var canvasRect = (RectTransform)viewportCanvas.transform;
            if (canvasRect.rect.width <= 0 || canvasRect.rect.height <= 0) return;
            bool playing = Application.IsPlaying(gameObject);
            if (!playing) MeasureRestBounds();
            if (ribbonRestBounds.width <= 0) return;

            var safe = SafeAreaFitter.CurrentNormalizedSafeArea(viewportCanvas);
            float left = Mathf.Lerp(canvasRect.rect.xMin, canvasRect.rect.xMax, safe.xMin);
            float right = Mathf.Lerp(canvasRect.rect.xMin, canvasRect.rect.xMax, safe.xMax);
            var center = canvasRect.InverseTransformPoint(activeFitRoot.position);
            var authored = Matrix4x4.TRS(activeFitRoot.localPosition, activeFitRoot.localRotation, viewportRestScale);
            var toCanvas = canvasRect.worldToLocalMatrix * activeFitRoot.parent.localToWorldMatrix * authored;
            float unitsX = Mathf.Abs(toCanvas.MultiplyVector(Vector3.right).x);
            float scale = FitAxis(center.x - left, right - center.x, -ribbonRestBounds.xMin * unitsX,
                ribbonRestBounds.xMax * unitsX, viewportSideGap);
            if (viewportHeightFrame)
            {
                float bottom = Mathf.Lerp(canvasRect.rect.yMin, canvasRect.rect.yMax, safe.yMin);
                float top = Mathf.Lerp(canvasRect.rect.yMin, canvasRect.rect.yMax, safe.yMax);
                float unitsY = Mathf.Abs(toCanvas.MultiplyVector(Vector3.up).y);
                scale = Mathf.Min(scale, FitAxis(center.y - bottom, top - center.y,
                    -contentRestBounds.yMin * unitsY, contentRestBounds.yMax * unitsY, VerticalGap));
            }
            if (playing)
            {
                var animated = LocalBounds(plate.rectTransform, ignoreScale: false);
                scale = Mathf.Min(scale, FitAxis(center.x - left, right - center.x, -animated.xMin * unitsX,
                    animated.xMax * unitsX, Mathf.Min(viewportSideGap, AnimatedSideGap)));
            }
            var target = viewportRestScale * scale;
            if (activeFitRoot.localScale == target) return;
#if UNITY_EDITOR
            if (!playing && !previewDrivingScale)
            {
                previewTracker.Add(this, activeFitRoot, DrivenTransformProperties.Scale);
                previewDrivingScale = true;
            }
#endif
            activeFitRoot.localScale = target;
        }

        internal static float FitAxis(float spaceBefore, float spaceAfter, float extentBefore, float extentAfter, float gap)
        {
            float before = extentBefore > 0 ? Mathf.Max(1f, spaceBefore - gap) / extentBefore : 1f;
            float after = extentAfter > 0 ? Mathf.Max(1f, spaceAfter - gap) / extentAfter : 1f;
            return Mathf.Min(1f, Mathf.Min(before, after));
        }

        [ContextMenu("Apply Sprites")]
        public void Apply()
        {
            Set(plate, plateSprite);
            Set(tileBody, tileSprite);
            Set(glyph, glyphSprite);
            Set(accentLeft, accentSprite);
            Set(accentRight, accentSprite);
        }

        private static void Set(Image image, Sprite sprite)
        {
            if (!image) return;
            image.sprite = sprite;
            image.type = Image.Type.Simple;
            image.preserveAspect = true;
            image.raycastTarget = false;
            image.enabled = sprite;
        }
    }
}
