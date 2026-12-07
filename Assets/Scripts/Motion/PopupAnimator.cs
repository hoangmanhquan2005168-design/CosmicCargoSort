using System.Collections;
using CosmicCargo.Popups;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace CosmicCargo.Motion
{
    public enum PopupAccentStyle { None, Gears, Leaves, Clouds, Rockets, Coins, Sparkles, Hearts }

    /// <summary>
    /// Hiệu ứng mở/đóng popup và header (chỉ trình bày, không có logic game). Mở chạy trong OnEnable;
    /// đóng chạy <see cref="Play"/> hoặc <see cref="CloseOrDeactivate"/> là chuỗi mở chạy ngược.
    /// Chỉ đổi transform và alpha (không đổi kích thước, pivot) để không làm layout tính lại; dùng thời gian
    /// không phụ thuộc timeScale nên vẫn chạy khi game tạm dừng. Khi tắt popup, mọi giá trị trả về trạng thái gốc.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PopupAnimator : MonoBehaviour
    {
        public enum Phase { Hidden, Opening, Open, Closing, Closed }

        private const int MaxRows = 6;
        private const int SparkleCount = 4;

        [Tooltip("Profile dùng chung cho mọi popup.")]
        [SerializeField] private PopupAnimationProfile profile;
        [Tooltip("Tùy chọn: profile riêng cho popup này (để trống = dùng profile chung).")]
        [SerializeField] private PopupAnimationProfile overrideProfile;

        [Header("Tham chiếu")]
        [SerializeField] private PopupHeaderView header;
        [Tooltip("Khung popup: rơi xuống / co giãn / lắc. Không được là con trực tiếp của LayoutGroup.")]
        [SerializeField] private RectTransform body;
        [Tooltip("Alpha + interactable của khung popup (tùy chọn).")]
        [SerializeField] private CanvasGroup bodyGroup;
        [Tooltip("Lớp nền tối (alpha qua CanvasRenderer, không đổi màu đã đặt).")]
        [SerializeField] private Graphic dim;
        [Tooltip("Các hàng nội dung hiện lần lượt (tối đa 6). Mỗi hàng nên có CanvasGroup để mờ dần.")]
        [SerializeField] private RectTransform[] contentRows = new RectTransform[0];
        [SerializeField] private PopupAccentStyle accentStyle;
        [Tooltip("Tắt nếu có code cần popup tắt ngay khi đóng: khi đó chỉ animate lúc mở.")]
        [SerializeField] private bool animateExit = true;
        [Tooltip("Ngôi sao lấp lánh (tùy chọn, thường là con của phụ họa): nhịp scale/xoay nhẹ trong vòng idle.")]
        [SerializeField] private RectTransform[] twinkles = new RectTransform[0];

        [Header("Âm thanh (tùy chọn)")]
        public UnityEvent onShowStart = new UnityEvent();
        public UnityEvent onLand = new UnityEvent();
        public UnityEvent onTilePop = new UnityEvent();
        public UnityEvent onCloseStart = new UnityEvent();

        /// <summary>Nguồn delta thời gian (mặc định unscaled). Test có thể gọi <see cref="Step"/> trực tiếp.</summary>
        public static float FrameDelta() => Time.unscaledDeltaTime;

        private struct Part
        {
            public RectTransform rt;
            public CanvasRenderer cr;
            public CanvasGroup cg;
            public Vector2 restPos, fromPos;
            public Vector3 restScale, fromScale;
            public Quaternion restRot;
            public float fromRot;
            public float restAlpha, fromAlpha;
            public bool restInteractable;
            public float px;          // đơn vị local trên 1 px canvas
            public float sign;        // phụ họa: +1 bên trái (hướng vào tâm là +x), -1 bên phải
            public bool valid, captured;
        }

        private Part bodyPart, dimPart, plate, tile, glyph, title;
        private readonly Part[] accents = new Part[2];
        private readonly Part[] rows = new Part[MaxRows];
        private Part[] twinkleParts = new Part[0];
        private readonly Image[] sparkles = new Image[SparkleCount];
        private readonly Vector2[] sparkleStart = new Vector2[SparkleCount];
        private readonly Vector2[] sparkleDir = new Vector2[SparkleCount];
        private int rowCount;
        private bool initialized, glyphOnTile, landed, tilePopped, rowsCaptured, bodyCaptured, freshOpen, sparklesBuilt;
        private Phase phase = Phase.Hidden;
        private float time;
        private GameObject deactivateWhenClosed;

        public PopupAnimationProfile Profile => overrideProfile ? overrideProfile : profile;
        public Phase State => phase;
        public bool IsOpening => phase == Phase.Opening;
        public bool IsClosing => phase == Phase.Closing;
        public bool IsInteractive => phase == Phase.Open || (phase == Phase.Opening && Profile && time >= Profile.interactiveAt);
        public bool AnimatesExit => animateExit;
        public PopupHeaderView Header => header;
        public RectTransform Body => body;
        public float Elapsed => time;

        private static bool Reduced => MotionRuntime.Settings && MotionRuntime.Settings.reducedMotion;
        private bool Usable => Profile && !Reduced;

        // ---------------------------------------------------------------- API tĩnh cho controller

        /// <summary>
        /// Giao animation mở/đóng của popup <paramref name="root"/> cho animator (nếu có).
        /// Mở: trả về true và bắt đầu chuỗi mở (controller đặt ngay trạng thái nghỉ của nó; animator ghi đè hình ảnh
        /// trong LateUpdate). <paramref name="wait"/> chờ tới lúc tương tác được. Đóng: <paramref name="wait"/> chờ chuỗi
        /// đóng xong (controller tự tắt popup sau đó). Trả về false = không có animator → controller chạy code cũ.
        /// </summary>
        public static bool Play(GameObject root, bool open, out IEnumerator wait)
        {
            wait = null;
            var animator = root ? root.GetComponent<PopupAnimator>() : null;
            if (!animator || !animator.isActiveAndEnabled || !animator.Usable || (!open && !animator.animateExit)) return false;
            if (open) { animator.Open(); wait = animator.WaitInteractive(); }
            else { animator.Close(null); wait = animator.WaitClosed(); }
            return true;
        }

        /// <summary>
        /// Đóng <paramref name="target"/> bằng animator của nó hoặc của popup cha, rồi tắt <paramref name="target"/> khi xong.
        /// Trả về false nếu không có animator phù hợp (gọi code đóng cũ).
        /// </summary>
        public static bool TryClose(GameObject target)
        {
            if (!target || !target.activeInHierarchy) return false;
            var animator = target.GetComponentInParent<PopupAnimator>();
            if (!animator || !animator.Usable || !animator.animateExit) return false;
            animator.Close(target);
            return true;
        }

        /// <summary>Có animator: chạy chuỗi đóng rồi tắt. Không có: SetActive(false) như cũ.</summary>
        public static void CloseOrDeactivate(GameObject target)
        {
            if (!TryClose(target) && target) target.SetActive(false);
        }

        /// <summary>Popup <paramref name="root"/> đang chạy chuỗi đóng (với code coi "đang đóng" là "không còn hiện").</summary>
        public static bool IsClosingOn(GameObject root)
        {
            var animator = root ? root.GetComponent<PopupAnimator>() : null;
            return animator && animator.IsClosing;
        }

        /// <summary>
        /// Phát lại chuỗi mở cho popup đang hiện (vd. panel Tạm dừng quay lại sau "Ở LẠI"). <paramref name="keepDim"/>:
        /// giữ nguyên nền tối (đã hiện sẵn) thay vì mờ vào lại. Không có animator → không làm gì.
        /// </summary>
        public static void Replay(GameObject root, bool keepDim)
        {
            var animator = root ? root.GetComponent<PopupAnimator>() : null;
            if (animator && animator.isActiveAndEnabled && animator.Usable) animator.Replay(keepDim);
        }

        private IEnumerator WaitInteractive() { while (phase == Phase.Opening && !IsInteractive) yield return null; }
        private IEnumerator WaitClosed() { while (phase == Phase.Closing) yield return null; }

        // ---------------------------------------------------------------- vòng đời

        private void Awake() => Initialize();

        private void OnEnable()
        {
            if (!Application.isPlaying) return;
            Initialize();
            if (Usable) Open();
        }

        private void OnDisable() => Restore();

        private void LateUpdate()
        {
            if (phase == Phase.Hidden || phase == Phase.Closed) return;
            Step(Mathf.Min(FrameDelta(), 1f / 15f));
        }

        /// <summary>Lưu giá trị gốc của các lớp header và alpha. Gọi một lần (Awake); an toàn khi gọi lại.</summary>
        public void Initialize()
        {
            if (initialized) return;
            initialized = true;
            bodyPart = Make(body, bodyGroup);
            dimPart = Make(dim ? dim.rectTransform : null, null, dim);
            if (header)
            {
                plate = Make(header.Plate);
                tile = Make(header.TileBody);
                glyph = Make(header.Glyph);
                title = Make(header.TitleText);
                accents[0] = Make(header.AccentLeft);
                accents[1] = Make(header.AccentRight);
                CaptureHeader();
            }
            rowCount = 0;
            if (contentRows != null)
                foreach (var row in contentRows)
                {
                    if (!row || rowCount >= MaxRows) continue;
                    rows[rowCount++] = Make(row, row.GetComponent<CanvasGroup>());
                }
            int twinkleCount = 0;
            if (twinkles != null) foreach (var t in twinkles) if (t) twinkleCount++;
            twinkleParts = new Part[twinkleCount];
            twinkleCount = 0;
            if (twinkles != null)
                foreach (var t in twinkles)
                    if (t) { twinkleParts[twinkleCount] = Make(t); Capture(ref twinkleParts[twinkleCount++], false); }
            // Alpha gốc (CanvasGroup / CanvasRenderer) lưu ngay; vị trí thân + hàng lưu khi mở.
            CaptureAlpha(ref bodyPart); CaptureAlpha(ref dimPart);
            for (int i = 0; i < rowCount; i++) CaptureAlpha(ref rows[i]);
        }

        private static Part Make(Component c, CanvasGroup group = null, Graphic graphic = null)
        {
            var p = new Part();
            if (!c) return p;
            p.rt = c.transform as RectTransform;
            if (!p.rt) return p;
            p.valid = true;
            var g = graphic ? graphic : c as Graphic;
            if (!g) g = c.GetComponent<Graphic>();
            if (g && !group) p.cr = g.canvasRenderer;
            p.cg = group;
            return p;
        }

        private void CaptureHeader()
        {
            Capture(ref plate); Capture(ref tile); Capture(ref glyph); Capture(ref title);
            Capture(ref accents[0]); Capture(ref accents[1]);
            glyphOnTile = !(glyph.valid && glyph.rt.gameObject.activeInHierarchy && header.Glyph && header.Glyph.enabled && header.Glyph.sprite);
            // Bên trái/phải theo vị trí (không theo dấu scale X: art có thể được lật để hướng ra ngoài).
            float centre = plate.valid ? plate.restPos.x : 0;
            for (int i = 0; i < 2; i++)
                if (accents[i].valid) accents[i].sign = accents[i].restPos.x <= centre ? 1 : -1;
        }

        private static void Capture(ref Part p, bool alpha = true)
        {
            if (!p.valid) return;
            p.restPos = p.rt.anchoredPosition;
            p.restScale = p.rt.localScale;
            p.restRot = p.rt.localRotation;
            p.px = PxToLocal(p.rt);
            if (alpha) CaptureAlpha(ref p);
            p.captured = true;
        }

        private static void CaptureAlpha(ref Part p)
        {
            if (!p.valid) return;
            if (p.cg) { p.restAlpha = p.cg.alpha; p.restInteractable = p.cg.interactable; }
            else if (p.cr) p.restAlpha = p.cr.GetAlpha();
            else p.restAlpha = 1;
        }

        private static float PxToLocal(RectTransform rt)
        {
            var parent = rt.parent;
            var canvas = rt.GetComponentInParent<Canvas>(true);
            if (!parent || !canvas) return 1;
            float root = Mathf.Abs(canvas.rootCanvas.transform.lossyScale.y);
            float own = Mathf.Abs(parent.lossyScale.y);
            return own > 1e-6f && root > 1e-6f ? root / own : 1;
        }

        // ---------------------------------------------------------------- mở / đóng

        /// <summary>Bắt đầu (hoặc tiếp tục) chuỗi mở. Đang đóng → huỷ đóng, mở từ trạng thái hiện tại.</summary>
        public void Open()
        {
            Initialize();
            if (phase == Phase.Opening || phase == Phase.Open) return;
            deactivateWhenClosed = null;
            freshOpen = phase == Phase.Hidden;
            time = 0; landed = tilePopped = false;
            if (freshOpen)
            {
                bodyCaptured = rowsCaptured = false;
                ApplyStartPose();
            }
            else SnapshotFrom();
            phase = Phase.Opening;
            onShowStart.Invoke();
        }

        /// <summary>Mở lại từ đầu khi đang hiện; <paramref name="keepDim"/> giữ nền tối ở mức đang có.</summary>
        public void Replay(bool keepDim)
        {
            Initialize();
            Restore();
            Open();
            if (keepDim) { dimPart.fromAlpha = dimPart.restAlpha; SetAlpha(ref dimPart, dimPart.restAlpha); }
        }

        /// <summary>Bắt đầu chuỗi đóng từ trạng thái hiện tại. <paramref name="deactivate"/> được tắt khi xong (tùy chọn).</summary>
        public void Close(GameObject deactivate)
        {
            Initialize();
            if (phase == Phase.Hidden || phase == Phase.Closed)
            {
                if (deactivate) deactivate.SetActive(false);
                return;
            }
            if (deactivate) deactivateWhenClosed = deactivate; // lệnh đóng lặp lại không xoá đích đã có
            if (phase == Phase.Closing) return;
            if (!bodyCaptured) CaptureBody();
            if (!rowsCaptured) CaptureRows();
            SnapshotFrom();
            time = 0;
            phase = Phase.Closing;
            if (bodyPart.cg) bodyPart.cg.interactable = false;
            HideSparkles();
            RestoreTwinkles();
            onCloseStart.Invoke();
        }

        /// <summary>Trả mọi giá trị về gốc, về trạng thái ẩn (gọi khi popup bị tắt).</summary>
        public void Restore()
        {
            if (!initialized) return;
            if (bodyCaptured) RestorePart(ref bodyPart, true); else RestoreAlpha(ref bodyPart);
            RestoreAlpha(ref dimPart);
            RestorePart(ref plate, true); RestorePart(ref tile, true); RestorePart(ref glyph, true); RestorePart(ref title, true);
            RestorePart(ref accents[0], true); RestorePart(ref accents[1], true);
            for (int i = 0; i < rowCount; i++)
                if (rowsCaptured) RestorePart(ref rows[i], true); else RestoreAlpha(ref rows[i]);
            HideSparkles();
            RestoreTwinkles();
            phase = Phase.Hidden;
            time = 0;
            deactivateWhenClosed = null;
        }

        private static void RestorePart(ref Part p, bool alpha, bool interactable = true)
        {
            if (!p.valid || !p.captured) { if (alpha) RestoreAlpha(ref p, interactable); return; }
            p.rt.anchoredPosition = p.restPos;
            p.rt.localScale = p.restScale;
            p.rt.localRotation = p.restRot;
            if (alpha) RestoreAlpha(ref p, interactable);
        }

        /// <summary>
        /// interactable chỉ trả về giá trị gốc khi popup bị tắt; lúc mở xong thì không đụng tới
        /// (controller tự bật tương tác, vd. Daily CompleteOpening ở 0.35 s).
        /// </summary>
        private static void RestoreAlpha(ref Part p, bool interactable = true)
        {
            if (!p.valid) return;
            if (p.cg) { p.cg.alpha = p.restAlpha; if (interactable) p.cg.interactable = p.restInteractable; }
            else if (p.cr) p.cr.SetAlpha(p.restAlpha);
        }

        // Thân + hàng: chỉ lưu transform (lúc này alpha đang ở tư thế bắt đầu); alpha gốc đã lưu lúc Awake.
        private void CaptureBody()
        {
            Capture(ref bodyPart, false);
            bodyCaptured = true;
        }

        private void CaptureRows()
        {
            for (int i = 0; i < rowCount; i++) Capture(ref rows[i], false);
            rowsCaptured = true;
        }

        /// <summary>Tư thế bắt đầu của lần mở mới (alpha + scale/xoay của header; vị trí thân/hàng áp khi đã lưu).</summary>
        private void ApplyStartPose()
        {
            var pr = Profile;
            SetAlpha(ref dimPart, 0); SetAlpha(ref bodyPart, 0);
            for (int i = 0; i < rowCount; i++) SetAlpha(ref rows[i], 0);
            SetAlpha(ref title, 0); SetAlpha(ref plate, 0); SetAlpha(ref tile, 0);
            if (title.valid) { title.fromScale = title.restScale * pr.titleStartScale; title.rt.localScale = title.fromScale; title.fromAlpha = 0; }
            if (plate.valid) { plate.fromScale = Scale(plate.restScale, pr.plateStartScaleX, 1); plate.rt.localScale = plate.fromScale; plate.fromAlpha = 0; }
            if (tile.valid)
            {
                tile.fromScale = Scale(tile.restScale, 0, 1); tile.rt.localScale = tile.fromScale;
                tile.fromPos = tile.restPos + new Vector2(0, pr.tileDrop * tile.px); tile.rt.anchoredPosition = tile.fromPos; tile.fromAlpha = 0;
            }
            if (glyph.valid && !glyphOnTile) { glyph.fromScale = Vector3.zero; glyph.rt.localScale = Vector3.zero; }
            for (int i = 0; i < 2; i++)
            {
                if (!accents[i].valid) continue;
                AccentHidden(ref accents[i], pr.accentStartScale, out accents[i].fromPos, out accents[i].fromScale, out accents[i].fromRot);
                accents[i].rt.anchoredPosition = accents[i].fromPos;
                accents[i].rt.localScale = accents[i].fromScale;
                accents[i].rt.localRotation = accents[i].restRot * Quaternion.Euler(0, 0, accents[i].fromRot);
                SetAlpha(ref accents[i], 0); accents[i].fromAlpha = 0;
            }
            dimPart.fromAlpha = 0; bodyPart.fromAlpha = 0;
            for (int i = 0; i < rowCount; i++) rows[i].fromAlpha = 0;
        }

        /// <summary>Lưu trạng thái hiện tại làm điểm xuất phát (đóng, hoặc mở lại giữa chừng).</summary>
        private void SnapshotFrom()
        {
            Snap(ref bodyPart); Snap(ref dimPart); Snap(ref plate); Snap(ref tile); Snap(ref glyph); Snap(ref title);
            Snap(ref accents[0]); Snap(ref accents[1]);
            for (int i = 0; i < rowCount; i++) Snap(ref rows[i]);
            // Thân đang lắc: bỏ phần bù vị trí của con lắc để có vị trí "gốc" lúc xuất phát.
            if (bodyPart.valid && bodyCaptured) bodyPart.fromPos -= SwingOffset(bodyPart.fromRot, bodyPart.fromScale);
        }

        private static void Snap(ref Part p)
        {
            if (!p.valid) return;
            p.fromPos = p.rt.anchoredPosition;
            p.fromScale = p.rt.localScale;
            p.fromRot = DeltaZ(p.restRot, p.rt.localRotation);
            p.fromAlpha = p.cg ? p.cg.alpha : p.cr ? p.cr.GetAlpha() : 1;
        }

        private static float DeltaZ(Quaternion rest, Quaternion now) => Mathf.DeltaAngle(0, (Quaternion.Inverse(rest) * now).eulerAngles.z);

        private void AccentHidden(ref Part a, float scale, out Vector2 pos, out Vector3 sc, out float rot)
        {
            var pr = Profile;
            var size = a.rt.rect.size;
            float s = a.sign;
            Vector2 offset;
            rot = 0;
            switch (accentStyle)
            {
                case PopupAccentStyle.Gears: offset = new Vector2(s * .45f * size.x, -.40f * size.y); rot = s * pr.gearSpin; break;
                case PopupAccentStyle.Leaves: offset = new Vector2(s * .25f * size.x, -.30f * size.y); break;
                case PopupAccentStyle.Clouds: offset = new Vector2(s * .60f * size.x, -.05f * size.y); break;
                case PopupAccentStyle.Rockets: offset = new Vector2(s * .25f * size.x, -.50f * size.y); rot = s * pr.rocketTilt; break;
                case PopupAccentStyle.Coins: offset = new Vector2(s * .35f * size.x, -.45f * size.y); break;
                case PopupAccentStyle.Sparkles: offset = new Vector2(s * .45f * size.x, -.25f * size.y); break;
                default: offset = new Vector2(s * .40f * size.x, -.35f * size.y); break;
            }
            pos = a.restPos + offset;
            sc = a.restScale * scale;
        }

        /// <summary>
        /// Bù vị trí khi xoay thân quanh tâm mép trên (pivot không đổi): p' = p + d − R(θ)·d, d = mép trên − pivot.
        /// </summary>
        private Vector2 SwingOffset(float degrees, Vector3 scale)
        {
            if (!bodyPart.valid || Mathf.Abs(degrees) < 1e-5f) return Vector2.zero;
            var rect = bodyPart.rt.rect;
            var pivot = bodyPart.rt.pivot;
            Vector3 d = bodyPart.restRot * new Vector3(rect.width * (.5f - pivot.x) * scale.x, rect.height * (1 - pivot.y) * scale.y, 0);
            Vector3 r = Quaternion.Euler(0, 0, degrees) * d;
            return new Vector2(d.x - r.x, d.y - r.y);
        }

        private void SetBody(Vector2 basePos, Vector3 scale, float degrees)
        {
            bodyPart.rt.localScale = scale;
            bodyPart.rt.localRotation = bodyPart.restRot * Quaternion.Euler(0, 0, degrees);
            bodyPart.rt.anchoredPosition = basePos + SwingOffset(degrees, scale);
        }

        // ---------------------------------------------------------------- khung hình

        /// <summary>Tiến animation một bước (LateUpdate gọi với delta unscaled; test có thể gọi trực tiếp).</summary>
        public void Step(float dt)
        {
            if (!initialized || !Profile) return;
            if (phase == Phase.Opening || phase == Phase.Open) StepOpen(dt);
            else if (phase == Phase.Closing) StepClose(dt);
        }

        private void StepOpen(float dt)
        {
            var pr = Profile;
            time += Mathf.Max(0, dt);
            float t = time;
            if (phase == Phase.Open) { StepIdle(t); return; }
            if (!bodyCaptured)
            {
                // Khung đầu sau khi bật: controller/layout đã đặt vị trí nghỉ → lưu làm gốc, rồi đặt tư thế bắt đầu.
                CaptureBody();
                if (bodyPart.valid)
                {
                    bodyPart.fromPos = bodyPart.restPos + new Vector2(0, pr.bodyFallHeight * bodyPart.px);
                    bodyPart.fromScale = Vector3.Scale(bodyPart.restScale, new Vector3(pr.bodyFallStretch.x, pr.bodyFallStretch.y, 1));
                    bodyPart.fromRot = 0;
                }
            }
            if (!rowsCaptured && t >= pr.rowsDelay)
            {
                CaptureRows();
                for (int i = 0; i < rowCount; i++)
                {
                    rows[i].fromPos = rows[i].restPos - new Vector2(0, pr.rowOffset * rows[i].px);
                    rows[i].fromScale = rows[i].restScale * pr.rowStartScale;
                }
            }

            // Nền tối.
            SetAlpha(ref dimPart, Mathf.Lerp(dimPart.fromAlpha, dimPart.restAlpha, PopupTween.Ease(PopupEase.OutCubic, PopupTween.Progress(t, 0, pr.dimFadeIn))));

            // Thân: thùng hàng rơi (giãn) → chạm đất nén → hồi → lắc con lắc quanh mép trên.
            if (bodyPart.valid)
            {
                SetAlpha(ref bodyPart, Mathf.Lerp(bodyPart.fromAlpha, bodyPart.restAlpha, PopupTween.Progress(t, 0, pr.bodyFadeIn)));
                float fall = PopupTween.Progress(t, 0, pr.bodyFall);
                var basePos = Vector2.Lerp(bodyPart.fromPos, bodyPart.restPos, PopupTween.Ease(PopupEase.InQuad, fall));
                var stretch = Vector3.Scale(bodyPart.restScale, new Vector3(pr.bodyFallStretch.x, pr.bodyFallStretch.y, 1));
                var squash = Vector3.Scale(bodyPart.restScale, new Vector3(pr.bodyLandScale.x, pr.bodyLandScale.y, 1));
                Vector3 scale;
                if (fall < 1) scale = Vector3.Lerp(bodyPart.fromScale, stretch, PopupTween.Ease(PopupEase.OutCubic, fall));
                else
                {
                    float land = PopupTween.Progress(t, pr.bodyFall, pr.bodyLandSquash);
                    float recover = PopupTween.Progress(t, pr.bodyFall + pr.bodyLandSquash, pr.bodyRecover);
                    scale = land < 1 ? Vector3.Lerp(stretch, squash, PopupTween.Ease(PopupEase.OutCubic, land))
                                     : Vector3.LerpUnclamped(squash, bodyPart.restScale, PopupTween.OutBack(recover, pr.RecoverBack));
                }
                float swing = 0;
                float sq = PopupTween.Progress(t, pr.bodyFall, pr.swingDuration);
                if (fall >= 1 && sq < 1)
                {
                    float decay = (1 - sq) * (1 - sq);
                    swing = pr.swingStartAngle * Mathf.Cos(sq * pr.swingOscillations * 2 * Mathf.PI) * decay;
                }
                else if (fall < 1) swing = Mathf.Lerp(bodyPart.fromRot, 0, fall);
                SetBody(basePos, scale, swing);
                if (!landed && fall >= 1) { landed = true; StartSparkles(); onLand.Invoke(); }
            }
            StepSparkles(t - pr.bodyFall);

            // Hàng nội dung: lần lượt mờ vào + trượt lên + phóng từ 0.92 (OutBack).
            if (rowsCaptured)
                for (int i = 0; i < rowCount; i++)
                {
                    float q = PopupTween.Progress(t, pr.rowsDelay + pr.rowStagger * i, pr.rowDuration);
                    float e = PopupTween.Ease(PopupEase.OutCubic, q);
                    SetAlpha(ref rows[i], Mathf.Lerp(rows[i].fromAlpha, rows[i].restAlpha, e));
                    rows[i].rt.anchoredPosition = Vector2.Lerp(rows[i].fromPos, rows[i].restPos, e);
                    rows[i].rt.localScale = Vector3.LerpUnclamped(rows[i].fromScale, rows[i].restScale, PopupTween.OutBack(q, pr.RowBack));
                }

            // Tấm ribbon bung ngang.
            if (plate.valid)
            {
                float q = PopupTween.Progress(t, pr.plateDelay, pr.plateDuration);
                plate.rt.localScale = Vector3.LerpUnclamped(plate.fromScale, plate.restScale, PopupTween.OutBack(q, pr.PlateBack));
                SetAlpha(ref plate, Mathf.Lerp(plate.fromAlpha, plate.restAlpha, PopupTween.Progress(t, pr.plateDelay, .12f)));
            }

            // Tiêu đề.
            if (title.valid)
            {
                float q = PopupTween.Ease(PopupEase.OutCubic, PopupTween.Progress(t, pr.titleDelay, pr.titleDuration));
                title.rt.localScale = Vector3.Lerp(title.fromScale, title.restScale, q);
                SetAlpha(ref title, Mathf.Lerp(title.fromAlpha, title.restAlpha, q));
            }

            // Phụ họa.
            for (int i = 0; i < 2; i++) StepAccentOpen(ref accents[i], t, pr.accentDelay + pr.accentSideOffset * (accents[i].sign > 0 ? 0 : 1));

            // Ô icon lật vào + rơi xuống; pop của glyph (hoặc chính ô icon nếu glyph vẽ sẵn trong ô).
            float pop = 1, wobble = 0;
            {
                float g = PopupTween.Progress(t, pr.glyphDelay, pr.glyphDuration);
                if (g > 0)
                {
                    float peak = glyphOnTile ? pr.tileGlyphPeak : pr.glyphPeak, start = glyphOnTile ? 1 : 0;
                    pop = g < .6f ? Mathf.Lerp(start, peak, PopupTween.Ease(PopupEase.OutCubic, g / .6f))
                                  : Mathf.Lerp(peak, 1, PopupTween.Ease(PopupEase.InOutSine, (g - .6f) / .4f));
                    wobble = pr.glyphWobble * Mathf.Sin(g * Mathf.PI * 3) * (1 - g);
                }
                else if (!glyphOnTile) pop = 0;
            }
            if (tile.valid)
            {
                float q = PopupTween.Progress(t, pr.tileDelay, pr.tileDuration);
                if (!tilePopped && q > 0) { tilePopped = true; onTilePop.Invoke(); }
                var flip = Vector3.LerpUnclamped(tile.fromScale, tile.restScale, PopupTween.OutBack(q, pr.TileBack));
                flip.y = Mathf.Lerp(tile.fromScale.y, tile.restScale.y, PopupTween.Ease(PopupEase.OutCubic, q));
                tile.rt.localScale = flip * (glyphOnTile ? pop : 1);
                tile.rt.anchoredPosition = Vector2.Lerp(tile.fromPos, tile.restPos, PopupTween.Ease(PopupEase.OutCubic, q));
                tile.rt.localRotation = tile.restRot * Quaternion.Euler(0, 0, glyphOnTile ? wobble : 0);
                SetAlpha(ref tile, Mathf.Lerp(tile.fromAlpha, tile.restAlpha, PopupTween.Progress(t, pr.tileDelay, .06f)));
            }
            if (glyph.valid && !glyphOnTile)
            {
                glyph.rt.localScale = glyph.restScale * pop;
                glyph.rt.localRotation = glyph.restRot * Quaternion.Euler(0, 0, wobble);
            }

            if (t >= pr.OpenDuration)
            {
                phase = Phase.Open;
                SettleOpen();
            }
        }

        /// <summary>Kết thúc mở: đặt chính xác giá trị gốc (idle chỉ cộng thêm sau idleStart).</summary>
        private void SettleOpen()
        {
            RestorePart(ref bodyPart, true, false); RestoreAlpha(ref dimPart, false);
            RestorePart(ref plate, true, false); RestorePart(ref tile, true, false); RestorePart(ref glyph, true, false); RestorePart(ref title, true, false);
            RestorePart(ref accents[0], true, false); RestorePart(ref accents[1], true, false);
            for (int i = 0; i < rowCount; i++) RestorePart(ref rows[i], true, false);
            HideSparkles();
            RestoreTwinkles();
            freshOpen = false;
        }

        private void RestoreTwinkles()
        {
            for (int i = 0; i < twinkleParts.Length; i++) RestorePart(ref twinkleParts[i], false);
        }

        private static float Pulse(float tau, float period) => .5f * (1 - Mathf.Cos(tau * 2 * Mathf.PI / Mathf.Max(.1f, period)));

        private float Breath(float t)
        {
            var pr = Profile;
            float tau = t - pr.idleStart;
            if (tau <= 0) return 1;
            return 1 + pr.idleBreath * .5f * (1 - Mathf.Cos(tau * 2 * Mathf.PI / Mathf.Max(.1f, pr.idleBreathPeriod)));
        }

        /// <summary>Vòng idle rất nhẹ sau idleStart; chỉ cộng thêm quanh giá trị gốc, dừng khi đóng.</summary>
        private void StepIdle(float t)
        {
            if (t < Profile.idleStart) return;
            StepAccentIdle(ref accents[0], t);
            StepAccentIdle(ref accents[1], t);
            var pr = Profile;
            float tau = t - pr.idleStart;
            for (int i = 0; i < twinkleParts.Length; i++)
            {
                if (!twinkleParts[i].valid) continue;
                // Lệch pha theo chỉ số để hai ngôi sao không nháy cùng lúc.
                float phase01 = tau / Mathf.Max(.1f, pr.twinklePeriod) + i * .5f;
                twinkleParts[i].rt.localScale = twinkleParts[i].restScale * (1 + pr.twinkleScale * Pulse(phase01, 1));
                twinkleParts[i].rt.localRotation = twinkleParts[i].restRot * Quaternion.Euler(0, 0, pr.twinkleAngle * Mathf.Sin(phase01 * 2 * Mathf.PI));
            }
            float breath = Breath(t);
            if (glyphOnTile) { if (tile.valid) tile.rt.localScale = tile.restScale * breath; }
            else if (glyph.valid) glyph.rt.localScale = glyph.restScale * breath;
        }

        private void StepAccentOpen(ref Part a, float t, float delay)
        {
            if (!a.valid) return;
            var pr = Profile;
            float q = PopupTween.Progress(t, delay, pr.accentDuration);
            float e = PopupTween.OutBack(q, pr.AccentBack);
            var pos = Vector2.LerpUnclamped(a.fromPos, a.restPos, e);
            var scale = Vector3.LerpUnclamped(a.fromScale, a.restScale, e);
            float rot = Mathf.Lerp(a.fromRot, 0, PopupTween.Ease(PopupEase.OutCubic, q));
            switch (accentStyle)
            {
                case PopupAccentStyle.Leaves: rot += a.sign * pr.leafSway * Mathf.Sin(q * Mathf.PI * 2) * (1 - q); break;
                case PopupAccentStyle.Coins: scale *= 1 + pr.coinBounce * Mathf.Sin(Mathf.Clamp01(q * 1.4f) * Mathf.PI) * (1 - q); break;
                case PopupAccentStyle.Sparkles:
                case PopupAccentStyle.Hearts: scale *= 1 + pr.sparklePulse * Mathf.Sin(q * Mathf.PI * 2) * (1 - q); break;
            }
            a.rt.anchoredPosition = pos;
            a.rt.localScale = scale;
            a.rt.localRotation = a.restRot * Quaternion.Euler(0, 0, rot);
            SetAlpha(ref a, Mathf.Lerp(a.fromAlpha, a.restAlpha, PopupTween.Progress(t, delay, .08f)));
        }

        private void StepAccentIdle(ref Part a, float t)
        {
            if (!a.valid) return;
            var pr = Profile;
            float tau = t - pr.idleStart;
            if (tau <= 0) return;
            float side = a.sign > 0 ? 0 : .5f;
            switch (accentStyle)
            {
                case PopupAccentStyle.Gears:
                    a.rt.localRotation = a.restRot * Quaternion.Euler(0, 0, Mathf.Repeat(-a.sign * pr.idleGearSpeed * tau, 360));
                    break;
                case PopupAccentStyle.Leaves:
                    a.rt.localRotation = a.restRot * Quaternion.Euler(0, 0, a.sign * pr.idleLeafSway * Mathf.Sin((tau / pr.idleLeafPeriod + side) * 2 * Mathf.PI));
                    break;
                case PopupAccentStyle.Clouds:
                    a.rt.anchoredPosition = a.restPos + new Vector2(-a.sign * pr.idleCloudDrift * a.px * Mathf.Sin((tau / pr.idleCloudPeriod + side) * 2 * Mathf.PI), 0);
                    break;
                case PopupAccentStyle.Rockets:
                    a.rt.anchoredPosition = a.restPos + new Vector2(0, pr.idleRocketBob * a.px * Mathf.Sin((tau / pr.idleRocketPeriod + side) * 2 * Mathf.PI));
                    break;
                case PopupAccentStyle.Hearts: // nhịp tim: hai bên cùng pha
                    a.rt.localScale = a.restScale * (1 + pr.idleHeartbeat * Pulse(tau, pr.idleHeartbeatPeriod));
                    break;
            }
        }

        /// <summary>Đóng = mở chạy ngược: ô icon → phụ họa → tiêu đề → hàng (ngược thứ tự) → ribbon → thân → nền tối.</summary>
        private void StepClose(float dt)
        {
            var pr = Profile;
            time += Mathf.Max(0, dt);
            float t = time;

            // Ô icon (và glyph vẽ trong ô): nén nhẹ rồi lật scaleX 1 → 0 (InBack).
            if (tile.valid)
            {
                float q = PopupTween.Progress(t, pr.closeTileDelay, pr.closeTile);
                var sc = tile.fromScale;
                sc.x = Mathf.LerpUnclamped(tile.fromScale.x, 0, PopupTween.InBack(q, pr.closeTileBack));
                sc.y = tile.fromScale.y * (1 - .06f * Mathf.Sin(q * Mathf.PI));
                tile.rt.localScale = sc;
                tile.rt.localRotation = tile.restRot * Quaternion.Euler(0, 0, Mathf.Lerp(tile.fromRot, 0, q));
            }
            if (glyph.valid && !glyphOnTile)
                glyph.rt.localScale = Vector3.Lerp(glyph.fromScale, Vector3.zero, PopupTween.Ease(PopupEase.InCubic, PopupTween.Progress(t, pr.closeTileDelay, pr.closeTile)));

            // Phụ họa nấp lại sau ribbon (trái rồi phải), chuyển động đảo ngược lúc mở.
            for (int i = 0; i < 2; i++)
            {
                if (!accents[i].valid) continue;
                float delay = pr.closeAccentDelay + pr.closeAccentSideOffset * (accents[i].sign > 0 ? 0 : 1);
                float q = PopupTween.Progress(t, delay, pr.closeAccents);
                float e = PopupTween.InBack(q, pr.AccentBack);
                AccentHidden(ref accents[i], pr.closeAccentScale, out var pos, out var sc, out var hiddenRot);
                float rot = Mathf.Lerp(accents[i].fromRot, hiddenRot, PopupTween.Ease(PopupEase.InCubic, q));
                if (accentStyle == PopupAccentStyle.Leaves) rot -= accents[i].sign * pr.leafSway * Mathf.Sin(q * Mathf.PI * 2) * q;
                accents[i].rt.anchoredPosition = Vector2.LerpUnclamped(accents[i].fromPos, pos, e);
                accents[i].rt.localScale = Vector3.LerpUnclamped(accents[i].fromScale, sc, e);
                accents[i].rt.localRotation = accents[i].restRot * Quaternion.Euler(0, 0, rot);
                SetAlpha(ref accents[i], Mathf.Lerp(accents[i].fromAlpha, 0, PopupTween.Progress(t, delay + pr.closeAccents - .08f, .08f)));
            }

            // Tiêu đề: mờ + thu về 0.9.
            if (title.valid)
            {
                float q = PopupTween.Ease(PopupEase.InCubic, PopupTween.Progress(t, pr.closeTitleDelay, pr.closeTitle));
                title.rt.localScale = Vector3.Lerp(title.fromScale, title.restScale * pr.titleStartScale, q);
                SetAlpha(ref title, Mathf.Lerp(title.fromAlpha, 0, q));
            }

            // Hàng nội dung: ngược thứ tự lúc mở.
            for (int i = 0; i < rowCount; i++)
            {
                float q = PopupTween.Ease(PopupEase.InCubic, PopupTween.Progress(t, pr.closeRowsDelay + pr.closeRowStagger * (rowCount - 1 - i), pr.closeRow));
                SetAlpha(ref rows[i], Mathf.Lerp(rows[i].fromAlpha, 0, q));
                rows[i].rt.anchoredPosition = Vector2.Lerp(rows[i].fromPos, rows[i].restPos - new Vector2(0, pr.rowOffset * rows[i].px), q);
                rows[i].rt.localScale = Vector3.Lerp(rows[i].fromScale, rows[i].restScale * pr.rowStartScale, q);
            }

            // Tấm ribbon gập lại.
            if (plate.valid)
            {
                float q = PopupTween.Progress(t, pr.closePlateDelay, pr.closePlate);
                var sc = plate.fromScale;
                sc.x = Mathf.LerpUnclamped(plate.fromScale.x, plate.restScale.x * pr.plateStartScaleX, PopupTween.InBack(q, pr.closePlateBack));
                plate.rt.localScale = sc;
                SetAlpha(ref plate, Mathf.Lerp(plate.fromAlpha, 0, PopupTween.Ease(PopupEase.InQuad, q)));
            }

            // Thân: chùng xuống một chút rồi bị kéo lên, thu nhỏ, mờ.
            if (bodyPart.valid)
            {
                float dip = PopupTween.Progress(t, pr.closeBodyDelay, pr.closeBodyDip);
                float pull = PopupTween.Progress(t, pr.closeBodyDelay + pr.closeBodyDip, pr.closeBody);
                var low = bodyPart.fromPos - new Vector2(0, pr.closeBodyDipOffset * bodyPart.px);
                var basePos = pull <= 0 ? Vector2.Lerp(bodyPart.fromPos, low, PopupTween.Ease(PopupEase.OutCubic, dip))
                                        : Vector2.Lerp(low, bodyPart.restPos + new Vector2(0, pr.closeBodyOffset * bodyPart.px), PopupTween.Ease(PopupEase.InCubic, pull));
                var scale = Vector3.Lerp(bodyPart.fromScale, bodyPart.restScale * pr.closeBodyScale, PopupTween.Ease(PopupEase.InCubic, pull));
                float rot = Mathf.Lerp(bodyPart.fromRot, 0, PopupTween.Progress(t, 0, pr.closeBodyDelay + pr.closeBodyDip));
                SetBody(basePos, scale, rot);
                SetAlpha(ref bodyPart, Mathf.Lerp(bodyPart.fromAlpha, 0, PopupTween.Ease(PopupEase.InQuad, pull)));
            }
            SetAlpha(ref dimPart, Mathf.Lerp(dimPart.fromAlpha, 0, PopupTween.Ease(PopupEase.InOutSine, PopupTween.Progress(t, pr.closeDimDelay, pr.closeDim))));

            if (t >= pr.CloseDuration)
            {
                phase = Phase.Closed;
                var target = deactivateWhenClosed;
                deactivateWhenClosed = null;
                // Giữ hình ở trạng thái ẩn cho tới khi popup bị tắt; OnDisable trả về giá trị gốc.
                if (target) target.SetActive(false);
            }
        }

        // ---------------------------------------------------------------- lấp lánh khi chạm đất

        private void StartSparkles()
        {
            var pr = Profile;
            if (!Application.isPlaying || !plate.valid || !BuildSparkles()) return;
            var size = plate.rt.rect.size;
            var corner = new Vector2(size.x * .40f, size.y * .30f);
            // Tâm plate trong toạ độ cha (neo giữa), đúng cả khi plate neo kéo giãn.
            var parentRect = ((RectTransform)plate.rt.parent).rect;
            Vector2 centre = (Vector2)plate.rt.localPosition + plate.rt.rect.center - parentRect.center;
            for (int i = 0; i < SparkleCount; i++)
            {
                var dir = new Vector2(i % 2 == 0 ? -1 : 1, i < 2 ? 1 : -1);
                sparkleStart[i] = centre + Vector2.Scale(corner, dir);
                sparkleDir[i] = dir.normalized;
                var rt = sparkles[i].rectTransform;
                rt.sizeDelta = Vector2.one * pr.sparkleSize * plate.px;
                rt.anchoredPosition = sparkleStart[i];
                rt.localScale = Vector3.zero;
                sparkles[i].canvasRenderer.SetAlpha(1);
                sparkles[i].enabled = true;
            }
        }

        /// <summary>Tạo 4 Image một lần (lazily, chỉ lúc chạy) rồi dùng lại; không bao giờ lưu vào scene.</summary>
        private bool BuildSparkles()
        {
            if (sparklesBuilt) return sparkles[0];
            sparklesBuilt = true;
            var sprite = Profile.sparkleSprite ? Profile.sparkleSprite : MotionRuntime.Settings ? MotionRuntime.Settings.sparkle : null;
            if (!sprite || !plate.valid) return false;
            var parent = plate.rt.parent;
            for (int i = 0; i < SparkleCount; i++)
            {
                var go = new GameObject("Landing Sparkle", typeof(RectTransform), typeof(Image)) { hideFlags = HideFlags.DontSave };
                var rt = (RectTransform)go.transform;
                rt.SetParent(parent, false);
                rt.SetSiblingIndex(plate.rt.GetSiblingIndex() + 1);
                rt.anchorMin = rt.anchorMax = new Vector2(.5f, .5f);
                var img = go.GetComponent<Image>();
                img.sprite = sprite; img.preserveAspect = true; img.raycastTarget = false; img.enabled = false;
                sparkles[i] = img;
            }
            return true;
        }

        private void StepSparkles(float since)
        {
            if (!sparklesBuilt || !sparkles[0] || !sparkles[0].enabled) return;
            var pr = Profile;
            float q = Mathf.Clamp01(since / Mathf.Max(.01f, pr.sparkleDuration));
            if (since < 0) return;
            if (q >= 1) { HideSparkles(); return; }
            float s = Mathf.Sin(q * Mathf.PI);
            for (int i = 0; i < SparkleCount; i++)
            {
                var rt = sparkles[i].rectTransform;
                rt.anchoredPosition = sparkleStart[i] + sparkleDir[i] * (pr.sparkleDrift * plate.px * PopupTween.Ease(PopupEase.OutCubic, q));
                rt.localScale = Vector3.one * s;
                rt.localRotation = Quaternion.Euler(0, 0, 40 * q * (i % 2 == 0 ? 1 : -1));
                sparkles[i].canvasRenderer.SetAlpha(1 - q * q);
            }
        }

        private void HideSparkles()
        {
            if (!sparklesBuilt) return;
            for (int i = 0; i < SparkleCount; i++) if (sparkles[i]) sparkles[i].enabled = false;
        }

        // ---------------------------------------------------------------- tiện ích

        private static Vector3 Scale(Vector3 v, float x, float y) => new Vector3(v.x * x, v.y * y, v.z);

        private static void SetAlpha(ref Part p, float a)
        {
            if (!p.valid) return;
            if (p.cg) p.cg.alpha = a;
            else if (p.cr) p.cr.SetAlpha(a);
        }

        // ---------------------------------------------------------------- xem trước (Editor)

        /// <summary>Xem trước: mở → giữ → đóng → trả về gốc, không đổi trạng thái bật/tắt của popup (Play mode).</summary>
        public IEnumerator PreviewCycle(float hold = .9f)
        {
            if (!Usable) yield break;
            Restore();
            Open();
            for (float t = 0; t < Profile.OpenDuration + hold; t += FrameDelta()) yield return null;
            Close(null);
            while (phase == Phase.Closing) yield return null;
            for (float t = 0; t < .35f; t += FrameDelta()) yield return null;
            Restore();
            Open();
        }

#if UNITY_EDITOR
        /// <summary>Cấu hình từ Editor (công cụ thiết lập); không dùng lúc chạy.</summary>
        public void Configure(PopupAnimationProfile shared, PopupHeaderView headerView, RectTransform bodyRect, CanvasGroup group,
            Graphic dimGraphic, RectTransform[] rowRects, PopupAccentStyle style, bool exit, RectTransform[] twinkleRects = null)
        {
            profile = shared; header = headerView; body = bodyRect; bodyGroup = group; dim = dimGraphic;
            contentRows = rowRects; accentStyle = style; animateExit = exit;
            twinkles = twinkleRects ?? new RectTransform[0];
        }
#endif
    }
}
