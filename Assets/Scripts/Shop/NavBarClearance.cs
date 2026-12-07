using UnityEngine;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

namespace CosmicCargo.Shop
{
    /// <summary>
    /// Giữ một phần tử màn hình ở trên thanh điều hướng theo chiều cao thanh thực tế (BottomNavigation),
    /// thay vì số cứng: nút "Màn 1" ở Home (đáy nút cách đỉnh icon tab chọn một khoảng theo chiều cao màn), vùng cuộn Shop
    /// (đáy cách mép trên thanh) và padding đáy nội dung. Chỉ bố cục. Ở Edit mode chạy dạng preview: chụp giá trị gốc,
    /// trả lại trước khi lưu scene, vào Play hay reload code → không ghi giá trị theo máy vào file.
    /// </summary>
    [DisallowMultipleComponent]
    [ExecuteAlways]
    public sealed class NavBarClearance : MonoBehaviour
    {
        public enum Mode
        {
            [Tooltip("Phần tử neo đáy: đáy rect = inset + thanh + phần nhô + gap.")] AboveSelectedIcon,
            [Tooltip("Rect giãn: offsetMin.y = inset + thanh + gap.")] BottomOffsetAboveBar
        }

        [SerializeField] private BottomNavigation navigation;
        [SerializeField] private Mode mode;
        [SerializeField] private float gap;
        [Tooltip("Không còn dùng: vị trí luôn tính từ đáy màn hình rồi quy về khung cha (tự đúng khi khung cha nằm trong SafeArea).")]
#pragma warning disable 0414 // giữ trường đã serialize trong scene; không còn dùng
        [SerializeField] private bool includeInset = true;
#pragma warning restore 0414
        [Tooltip("Tuỳ chọn: padding đáy = phần icon nhô vào vùng này + paddingExtra.")]
        [SerializeField] private LayoutGroup paddingTarget;
        [SerializeField] private float paddingExtra = 6;
        [Header("Nút \"Màn 1\": kích thước theo canvas (MotionSettings.bottomNav.play*)")]
        [Tooltip("Bật: rộng/cao/cỡ chữ theo bề rộng canvas W; khoảng tới đỉnh icon chọn theo chiều cao canvas (playGapHeightRatio, kẹp min/max).")]
        [SerializeField] private bool sizeByCanvasWidth;
        [SerializeField] private TMPro.TMP_Text sizedLabel;

        private float lastBar = -1, lastInset = -1, lastProtrusion = -1;
        private Vector2 lastCanvas;

        private void OnEnable()
        {
            lastBar = -1;
#if UNITY_EDITOR
            if (!Application.isPlaying) Snapshot.Restore(); // sau reload code: trả giá trị gốc còn lưu trước khi preview chụp lại
#endif
        }

        private void LateUpdate()
        {
            if (!navigation) return;
            float bar, inset, protrusion; Vector2 canvas;
            if (Application.isPlaying)
            {
                bar = navigation.BarHeight;
                inset = navigation.BottomInset;
                protrusion = navigation.SelectedProtrusion;
                canvas = CanvasSize();
            }
            else
            {
#if UNITY_EDITOR
                if (!navigation.TryPeekLayout(out bar, out inset, out protrusion, out canvas)) return;
                if (!PreviewAllowed()) return;
                CapturePreview();
#else
                return;
#endif
            }
            if (bar <= 0) return;
            var parentRect = transform.parent as RectTransform;
            float parentBottom = ParentBottomAboveScreen(parentRect);
            if (Mathf.Approximately(bar, lastBar) && Mathf.Approximately(inset, lastInset) && Mathf.Approximately(protrusion, lastProtrusion) && canvas == lastCanvas && Mathf.Approximately(parentBottom, lastParentBottom)) return;
            lastBar = bar; lastInset = inset; lastProtrusion = protrusion; lastCanvas = canvas; lastParentBottom = parentBottom;
            float g = gap;
            var p = navigation.NavProfile;
            if (sizeByCanvasWidth && p != null && canvas.x > 0)
            {
                SizeByWidth(p, canvas.x);
                g = PlayGap(p, canvas.y);
            }
            // Mọi số tính từ ĐÁY MÀN HÌNH (đáy ô tab = inset, mép trên thanh = inset + bar), rồi trừ đáy khung cha
            // (khung cha có thể bị SafeArea co lên) → đúng trên mọi máy, có hay không có notch.
            Apply(bar, inset - parentBottom, protrusion, g);
        }

        private float lastParentBottom = float.NaN;

        /// <summary>Đáy khung cha cao hơn đáy màn hình bao nhiêu (đơn vị canvas).</summary>
        private float ParentBottomAboveScreen(RectTransform parent)
        {
            var canvas = GetComponentInParent<Canvas>();
            if (!parent || !canvas) return 0;
            var root = (RectTransform)canvas.rootCanvas.transform;
            parent.GetWorldCorners(Corners);
            return root.InverseTransformPoint(Corners[0]).y - root.rect.yMin;
        }

        private static readonly Vector3[] Corners = new Vector3[4];

        /// <summary>Khoảng nút → đỉnh icon chọn: tỉ lệ chiều cao canvas, kẹp min/max (đủ thoáng, không thừa, không sát).</summary>
        internal static float PlayGap(CosmicCargo.Motion.BottomNavMotion p, float canvasHeight) =>
            Mathf.Clamp(p.playGapHeightRatio * canvasHeight, p.playGapMin, p.playGapMax);

        private Vector2 CanvasSize()
        {
            var canvas = GetComponentInParent<Canvas>();
            return canvas ? ((RectTransform)canvas.rootCanvas.transform).rect.size : Vector2.zero;
        }

        /// <summary>Rộng = playWidthRatio × W (qua anchor), cao = playHeightRatio × W, cỡ chữ autosize × W/1080. Bo góc do PillSliceFitter giữ.</summary>
        private void SizeByWidth(CosmicCargo.Motion.BottomNavMotion p, float width)
        {
            var rt = (RectTransform)transform;
            float half = p.playWidthRatio * .5f;
            rt.anchorMin = new Vector2(.5f - half, rt.anchorMin.y); rt.anchorMax = new Vector2(.5f + half, rt.anchorMax.y);
            rt.sizeDelta = new Vector2(0, p.playHeightRatio * width);
            if (sizedLabel)
            {
                float k = width / 1080f;
                sizedLabel.fontSizeMin = p.playFontMinAt1080 * k; sizedLabel.fontSizeMax = p.playFontMaxAt1080 * k;
                if (!sizedLabel.enableAutoSizing) sizedLabel.fontSize = p.playFontMaxAt1080 * k;
            }
        }

        internal void Apply(float bar, float inset, float protrusion) => Apply(bar, inset, protrusion, gap);

        internal void Apply(float bar, float inset, float protrusion, float gap)
        {
            var rt = (RectTransform)transform;
            if (mode == Mode.AboveSelectedIcon)
            {
                float bottom = inset + bar + protrusion + gap;
                rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, bottom + rt.rect.height * rt.pivot.y);
            }
            else
            {
                rt.offsetMin = new Vector2(rt.offsetMin.x, inset + bar + gap);
            }
            if (paddingTarget)
            {
                // Phần icon chọn nhô lên trên mép thanh, trừ khoảng gap đã chừa ở dưới vùng cuộn.
                int pad = Mathf.RoundToInt(Mathf.Max(0, protrusion - (mode == Mode.BottomOffsetAboveBar ? gap : 0)) + paddingExtra);
                if (paddingTarget.padding.bottom != pad)
                {
                    paddingTarget.padding.bottom = pad;
                    LayoutRebuilder.MarkLayoutForRebuild((RectTransform)paddingTarget.transform);
                }
            }
        }

#if UNITY_EDITOR
        // ── Preview ở Edit mode: chụp giá trị gốc, trả lại trước khi lưu / vào Play / reload. ──
        private EditorPreviewSnapshot snapshot;
        private EditorPreviewSnapshot Snapshot => snapshot ??= new EditorPreviewSnapshot(this, "clearance");
        private bool hooked, suspended;

        private bool PreviewAllowed() =>
            !suspended && !EditorPreviewSnapshot.Busy &&!EditorApplication.isPlayingOrWillChangePlaymode && gameObject.scene.IsValid() && PrefabUtility.IsPartOfPrefabAsset(this) == false;

        private void CapturePreview()
        {
            if (!hooked)
            {
                hooked = true;
                EditorSceneManager.sceneSaving += OnSceneSaving;
                EditorApplication.playModeStateChanged += OnPlayModeChanged;
                AssemblyReloadEvents.beforeAssemblyReload += RestorePreview;
            }
            if (Snapshot.Captured) return;
            var list = new System.Collections.Generic.List<Object> { transform };
            if (sizedLabel) list.Add(sizedLabel);
            if (paddingTarget) list.Add(paddingTarget);
            Snapshot.Capture(list);
        }

        /// <summary>Trả giá trị gốc (cả khi vừa reload code: lấy từ SessionState).</summary>
        private void RestorePreview()
        {
            Snapshot.Restore();
            lastBar = -1;
        }

        private void OnSceneSaving(UnityEngine.SceneManagement.Scene scene, string path)
        {
            if (scene != gameObject.scene) return;
            suspended = true;
            RestorePreview();
            EditorApplication.delayCall -= Resume;
            EditorApplication.delayCall += Resume;
        }

        private void Resume() { suspended = false; lastBar = -1; EditorApplication.QueuePlayerLoopUpdate(); }

        private void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingEditMode) RestorePreview();
        }

        private void OnDisable()
        {
            if (Application.isPlaying) return;
            RestorePreview();
            if (!hooked) return;
            hooked = false;
            EditorSceneManager.sceneSaving -= OnSceneSaving;
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            AssemblyReloadEvents.beforeAssemblyReload -= RestorePreview;
            EditorApplication.delayCall -= Resume;
        }
#endif
    }
}
