using System.Collections;
using CosmicCargo.Popups;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CosmicCargo.Motion
{
    /// <summary>
    /// Chuỗi animation vào màn của Board Win. Chỉ hiển thị: đọc trạng thái có sẵn (tiến độ rương,
    /// nút có interactable không) và chỉnh vị trí/scale/alpha. Không gọi logic thưởng, không đổi Button.interactable.
    /// Chạm nền trong lúc chạy thì nhảy tới trạng thái cuối.
    /// </summary>
    public sealed class WinSequenceView : MonoBehaviour, IPointerClickHandler
    {
        [Header("Phần tử")]
        [SerializeField] private CanvasGroup background;
        [SerializeField] private RectTransform chest;
        [Tooltip("Bóng tiếp xúc dưới rương. To dần khi rương rơi xuống, co nhẹ khi rương nhún lên.")]
        [SerializeField] private RectTransform contactShadow;
        [SerializeField] private CanvasGroup contactShadowGroup;
        [SerializeField] private RectTransform pedestal;
        [SerializeField] private RectTransform glow;
        [SerializeField] private CanvasGroup glowGroup;
        [SerializeField] private RectTransform[] impactSparkles = new RectTransform[0];
        [SerializeField] private RectTransform ribbon;
        [SerializeField] private CanvasGroup ribbonGroup;
        [SerializeField] private RectTransform levelGroup;
        [SerializeField] private CanvasGroup levelGroupFade;
        [SerializeField] private RectTransform infoGroup;
        [SerializeField] private CanvasGroup infoGroupFade;
        [SerializeField] private LevelChestSegments chestSegments;
        [SerializeField] private RectTransform chestFill;
        [SerializeField] private float chestFillPadding = 10;
        [SerializeField] private CanvasGroup multiplierGroup;
        [SerializeField] private CanvasGroup pointerGroup;
        [SerializeField] private RectTransform[] buttons = new RectTransform[0];
        [SerializeField] private CanvasGroup[] buttonGroups = new CanvasGroup[0];
        [SerializeField] private Button pulseButton;
        [Tooltip("Mặt nút xám, hiện khi GameManager đặt pulseButton.interactable = false (đang quay, đã nhận thưởng...).")]
        [SerializeField] private GameObject pulseButtonDisabledFace;
        [Tooltip("Làm mờ khi nút bị khóa (ví dụ icon TV).")]
        [SerializeField] private Graphic[] pulseButtonDimWhenDisabled = new Graphic[0];
        [SerializeField, Range(0, 1)] private float disabledDimAlpha = .45f;
        [Header("Trạng thái 'Đã nhận' của nút Nhận x2 (chỉ đọc bản ghi LevelWinBonus có sẵn)")]
        [Tooltip("Mặt nút nâu-be khi màn đã có bản ghi thưởng nhân.")]
        [SerializeField] private GameObject claimedFace;
        [Tooltip("Dấu tick nhỏ cạnh chữ 'Đã nhận'.")]
        [SerializeField] private GameObject claimedTick;
        [Tooltip("Nhãn nút Nhận x2 (ghi qua UiText).")]
        [SerializeField] private TMP_Text claimLabel;
        [SerializeField] private string claimCopy = "Claim x2";
        [SerializeField] private string claimedCopy = "Claimed";

        [Header("Đường cong")]
        [SerializeField] private AnimationCurve easeOut = new AnimationCurve(new Keyframe(0, 0, 0, 2.2f), new Keyframe(1, 1, 0, 0));
        [SerializeField] private AnimationCurve overshoot = new AnimationCurve(
            new Keyframe(0, 0, 0, 3.4f), new Keyframe(.62f, 1.12f, 0, 0), new Keyframe(.84f, .97f, 0, 0), new Keyframe(1, 1, 0, 0));

        private const float End = 2.95f;
        private const float ChestDropFrom = 620f;
        private const float BounceHigh = 22f, BounceLow = 7f, IdleBob = 3f;
        private const int SettleFrames = 10;
        private bool cached, running;
        private float time;
        private int labelState = -1;
        private Coroutine routine;
        private Vector2 chestRest, levelRest, infoRest;
        private Vector3[] sparkleRest;
        private UiMotion pulseMotion;

        public bool IsPlaying => running;

        private void Cache()
        {
            if (cached) return;
            // UiMotion chụp alpha/scale "trung tính" ở Awake. Lần bật đầu, OnEnable của root chạy trước Awake của con,
            // nên khởi tạo chúng ngay bây giờ (khi còn giá trị gốc), trước khi Apply(0) đặt alpha 0 / scale 0.7.
            // Nếu không, UiMotion.Cancel() (Esc/Back, chế độ giảm chuyển động) sẽ trả nút về alpha 0 và nút biến mất.
            foreach (var motion in GetComponentsInChildren<UiMotion>(true)) motion.Initialize();
            chestRest = chest ? chest.anchoredPosition : Vector2.zero;
            levelRest = levelGroup ? levelGroup.anchoredPosition : Vector2.zero;
            infoRest = infoGroup ? infoGroup.anchoredPosition : Vector2.zero;
            sparkleRest = new Vector3[impactSparkles.Length];
            for (int i = 0; i < impactSparkles.Length; i++) if (impactSparkles[i]) sparkleRest[i] = impactSparkles[i].localScale;
            if (pulseButton) pulseMotion = pulseButton.GetComponent<UiMotion>();
            cached = true;
        }

        private void OnEnable()
        {
            CosmicCargo.Audio.GameAudio.StopVictoryFireworks();
            CosmicCargo.Audio.GameAudio.BeginResult();
            Cache();
            labelState = -1;
            FailSequenceView.ResetStreak(); // Thắng thì chuỗi thua liên tiếp (chỉ trong phiên) bắt đầu lại.
            time = MotionRuntime.Reduced ? End : 0;
            running = time < End;
            Apply(time);
            // Chờ qua khung bật panel (thường khựng vì dựng UI và nạp texture) rồi mới khởi động timeline.
            routine = StartCoroutine(Run());
        }

        private IEnumerator WaitForSteadyFrame()
        {
            for (int frame = 0; frame < SettleFrames; frame++)
            {
                yield return null;
                if (frame > 0 && Time.unscaledDeltaTime <= 1f / 15f) break;
            }
        }

        private void OnDisable()
        {
            if (routine != null) StopCoroutine(routine);
            routine = null;
            running = false;
            Apply(End);
            if (chest) chest.anchoredPosition = chestRest;
            if (pulseButton && (!pulseMotion || !pulseMotion.IsAnimating)) pulseButton.transform.localScale = Vector3.one;
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (running) time = End;
        }

        private IEnumerator Run()
        {
            if (running) yield return WaitForSteadyFrame();
            while (true)
            {
                if (running)
                {
                    time = Mathf.Min(End, time + Time.unscaledDeltaTime);
                    if (MotionRuntime.Reduced) time = End;
                    Apply(time);
                    if (time >= End) running = false;
                }
                else Idle();
                yield return null;
            }
        }

        private float Phase(float t, float start, float duration) => Mathf.Clamp01((t - start) / duration);

        private void Apply(float t)
        {
            if (background) background.alpha = easeOut.Evaluate(Phase(t, 0, .25f));

            // Rương rơi 0.2s → 0.62s (ease-in), đáp đúng vị trí nghỉ trên bệ, nảy nhẹ hai lần tới 0.92s.
            // Pivot của rương ở đáy nên co giãn khi chạm không làm đáy nhấc khỏi mặt bệ.
            if (chest)
            {
                float y; Vector3 scale = Vector3.one;
                if (t < .2f) y = ChestDropFrom;
                else if (t < .62f) { float u = Phase(t, .2f, .42f); y = ChestDropFrom * (1 - u * u); }
                else if (t < .8f) { float u = Phase(t, .62f, .18f); y = BounceHigh * Mathf.Sin(u * Mathf.PI); }
                else if (t < .92f) { float u = Phase(t, .8f, .12f); y = BounceLow * Mathf.Sin(u * Mathf.PI); }
                else y = 0;
                DrawShadow(y);
                if (t >= .62f && t < .78f)
                {
                    float s = Mathf.Sin(Phase(t, .62f, .16f) * Mathf.PI);
                    scale = new Vector3(1 + .12f * s, 1 - .12f * s, 1);
                }
                else if (t < .62f && t >= .2f) scale = new Vector3(.95f, 1.06f, 1);
                chest.anchoredPosition = chestRest + new Vector2(0, y);
                chest.localScale = scale;
            }
            if (pedestal)
            {
                float flash = t >= .62f ? Mathf.Sin(Phase(t, .62f, .22f) * Mathf.PI) : 0;
                pedestal.localScale = Vector3.one * (1 + .05f * flash);
            }
            if (glowGroup) glowGroup.alpha = easeOut.Evaluate(Phase(t, .62f, .3f));
            if (glow)
            {
                glow.localScale = Vector3.one * Mathf.Lerp(.6f, 1, easeOut.Evaluate(Phase(t, .62f, .4f)));
                if (!MotionRuntime.Reduced) glow.localRotation = Quaternion.Euler(0, 0, -Time.unscaledTime * 10f);
            }
            for (int i = 0; i < impactSparkles.Length; i++)
            {
                if (!impactSparkles[i]) continue;
                float u = Phase(t, .62f, .45f);
                bool visible = u > 0 && u < 1;
                impactSparkles[i].gameObject.SetActive(visible);
                impactSparkles[i].localScale = sparkleRest[i] * Mathf.Sin(u * Mathf.PI);
            }

            // Ribbon 0.9s: scale 0.6 → overshoot → 1. Pill "Màn n" trượt lên.
            if (ribbon) ribbon.localScale = Vector3.one * Mathf.LerpUnclamped(.6f, 1, overshoot.Evaluate(Phase(t, .9f, .42f)));
            if (ribbonGroup) ribbonGroup.alpha = easeOut.Evaluate(Phase(t, .9f, .18f));
            float level = easeOut.Evaluate(Phase(t, 1.0f, .32f));
            if (levelGroup) levelGroup.anchoredPosition = levelRest + new Vector2(0, -36 * (1 - level));
            if (levelGroupFade) levelGroupFade.alpha = level;

            // Thanh tiến độ rương, đường kẻ, chữ 2.0s: fade + trượt lên 20 px, phần tiến độ chạy lên.
            float info = easeOut.Evaluate(Phase(t, 2.0f, .32f));
            if (infoGroup) infoGroup.anchoredPosition = infoRest + new Vector2(0, -20 * (1 - info));
            if (infoGroupFade) infoGroupFade.alpha = info;
            DrawChestFill(easeOut.Evaluate(Phase(t, 2.1f, .5f)));

            // Thanh nhân thưởng và hai nút 2.4s. Khoá bấm tới khi xong.
            if (multiplierGroup) multiplierGroup.alpha = easeOut.Evaluate(Phase(t, 2.35f, .3f));
            if (pointerGroup) pointerGroup.alpha = easeOut.Evaluate(Phase(t, 2.45f, .3f));
            DrawDisabledFace();
            bool unlocked = t >= End;
            for (int i = 0; i < buttons.Length; i++)
            {
                float u = Phase(t, 2.45f + i * .08f, .38f);
                if (buttons[i] && (!running || !ButtonPressed(buttons[i]))) buttons[i].localScale = Vector3.one * Mathf.LerpUnclamped(.7f, 1, overshoot.Evaluate(u));
                if (i < buttonGroups.Length && buttonGroups[i])
                {
                    buttonGroups[i].alpha = easeOut.Evaluate(Mathf.Clamp01(u * 2));
                    buttonGroups[i].interactable = buttonGroups[i].blocksRaycasts = unlocked;
                }
            }
        }

        private static bool ButtonPressed(RectTransform button)
        {
            var motion = button.GetComponent<UiMotion>();
            return motion && motion.IsAnimating;
        }

        private void DrawChestFill(float reveal)
        {
            if (!chestFill || !chestSegments) return;
            var track = (RectTransform)chestFill.parent;
            float inner = Mathf.Max(0, track.rect.width - chestFillPadding * 2);
            float fraction = chestSegments.Target > 0 ? chestSegments.Progress / chestSegments.Target : 0;
            fraction *= reveal;
            chestFill.gameObject.SetActive(fraction > 0.001f);
            float minimum = chestFill.rect.height;
            chestFill.sizeDelta = new Vector2(Mathf.Max(minimum, inner * fraction), chestFill.sizeDelta.y);
        }

        // Bóng tiếp xúc: đầy đủ khi rương nằm trên bệ, nhỏ và mờ dần khi rương ở cao.
        private void DrawShadow(float height)
        {
            float lift = Mathf.Clamp01(height / ChestDropFrom);
            float near = 1 - Mathf.Clamp01(height / (BounceHigh * 4));
            if (contactShadow) contactShadow.localScale = Vector3.one * (Mathf.Lerp(.45f, 1, 1 - lift) * Mathf.Lerp(.85f, 1, near));
            if (contactShadowGroup) contactShadowGroup.alpha = Mathf.Lerp(.15f, 1, (1 - lift) * (1 - lift)) * Mathf.Lerp(.7f, 1, near);
        }

        private void DrawDisabledFace()
        {
            if (!pulseButton) return;
            bool claimed = IsBonusClaimed();
            bool locked = !pulseButton.interactable;
            // Đã nhận: mặt nâu-be + tick + "Đã nhận". Bị khóa vì lý do khác (đang quay...): mặt xám như cũ.
            if (claimedFace) claimedFace.SetActive(claimed);
            if (claimedTick) claimedTick.SetActive(claimed);
            if (pulseButtonDisabledFace) pulseButtonDisabledFace.SetActive(locked && !claimed);
            foreach (var graphic in pulseButtonDimWhenDisabled)
            {
                if (!graphic) continue;
                var color = graphic.color;
                color.a = locked || claimed ? disabledDimAlpha : 1;
                graphic.color = color;
            }
            int state = claimed ? 1 : 0;
            if (claimLabel && state != labelState)
            {
                labelState = state;
                CosmicCargo.Home.UiText.Write(claimLabel, claimed ? claimedCopy : claimCopy);
            }
        }

        // Chỉ đọc: màn hiện tại đã có bản ghi LevelWinBonus trong save hay chưa.
        private static bool IsBonusClaimed()
        {
            var data = CosmicCargo.Player.PlayerSession.Data;
            if (data == null) return false;
            CosmicCargo.Player.PlayerSession.StartingLevel(out int level);
            return level > 0 && data.TryGetWinBonus(level, out _, out int multiplier) && multiplier != 0;
        }

        private void Idle()
        {
            float now = Time.unscaledTime;
            bool reduced = MotionRuntime.Reduced;
            float bob = reduced ? 0 : IdleBob * Mathf.Sin(now * Mathf.PI * 2 / 1.8f);
            if (chest) chest.anchoredPosition = chestRest + new Vector2(0, bob);
            DrawShadow(Mathf.Max(0, bob));
            DrawDisabledFace();
            if (glow && !reduced) glow.localRotation = Quaternion.Euler(0, 0, -now * 10f);
            DrawChestFill(1);
            if (pulseButton && (!pulseMotion || !pulseMotion.IsAnimating))
            {
                bool pulse = !reduced && pulseButton.IsInteractable();
                pulseButton.transform.localScale = Vector3.one * (pulse ? 1 + .035f * Mathf.Sin(now * Mathf.PI * 2 / 1.1f) : 1);
            }
        }
    }
}
