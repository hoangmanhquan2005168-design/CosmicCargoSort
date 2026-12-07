using System.Collections;
using CosmicCargo.Home;
using CosmicCargo.Player;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CosmicCargo.Motion
{
    /// <summary>
    /// Chuỗi animation của Board Fail. Chỉ hiển thị: không gọi logic thua/trừ tim/nút, không đổi Button.interactable
    /// (khóa bấm bằng CanvasGroup tới mốc mở của từng nút). Mọi trạng thái tính từ thời gian t nên chạm nền chỉ cần nhảy t tới cuối.
    /// Số tim chỉ ĐỌC từ PlayerSession.Data. Số lần thua liên tiếp chỉ đếm trong phiên chơi (biến tĩnh, không lưu).
    /// </summary>
    public sealed class FailSequenceView : MonoBehaviour, IPointerClickHandler
    {
        [Header("Nền")]
        [SerializeField] private CanvasGroup background;
        [Tooltip("Vignette (UiRadialVignette). Alpha nhân theo pha tối dần.")]
        [SerializeField] private CanvasGroup vignette;
        [Tooltip("Thời lượng nền và vignette tối dần vào (giây).")]
        [SerializeField, Min(.01f)] private float fadeDuration = .2f;
        [Tooltip("Khung chứa nội dung để rung màn hình (không phải SafeArea).")]
        [SerializeField] private RectTransform shakeRoot;

        [Header("Rương")]
        [Tooltip("Rương (Broken Chest). Pivot ở đáy.")]
        [SerializeField] private Image chest;
        [Tooltip("Sprite rương lúc rơi. Dùng rương nứt chính diện để không bị đổi mẫu khi nứt.")]
        [SerializeField] private Sprite intactSprite;
        [Tooltip("Kích thước hiển thị rương lúc rơi.")]
        [SerializeField] private Vector2 intactSize = new Vector2(330, 285);
        [Tooltip("Sprite rương nứt ghép (Fail_ChestCracked), dùng từ lúc nứt.")]
        [SerializeField] private Sprite crackedSprite;
        [Tooltip("Kích thước hiển thị rương nứt ghép.")]
        [SerializeField] private Vector2 crackedSize = new Vector2(340, 276);
        [SerializeField] private RectTransform halfLeft;
        [SerializeField] private RectTransform halfRight;
        [Tooltip("Bóng tiếp xúc dưới rương.")]
        [SerializeField] private RectTransform contactShadow;
        [SerializeField] private CanvasGroup contactShadowGroup;
        [Tooltip("Đèn bệ nhấp đỏ khi rương chạm.")]
        [SerializeField] private CanvasGroup pedestalFlash;
        [SerializeField] private RectTransform[] dust = new RectTransform[0];
        [SerializeField] private RectTransform[] debris = new RectTransform[0];
        [Tooltip("Lóe sáng lúc nứt.")]
        [SerializeField] private CanvasGroup crackFlash;
        [SerializeField] private RectTransform redGlow;
        [SerializeField] private CanvasGroup redGlowGroup;
        [SerializeField] private RectTransform redBurst;
        [SerializeField] private CanvasGroup redBurstGroup;

        [Header("Nhịp rương")]
        [Tooltip("Bắt đầu rơi (giây).")]
        [SerializeField, Min(0)] private float dropStart = .1f;
        [Tooltip("Thời lượng rơi (giây).")]
        [SerializeField, Min(.05f)] private float dropDuration = .26f;
        [Tooltip("Rơi từ độ cao (đơn vị UI) phía trên vị trí nghỉ.")]
        [SerializeField] private float dropHeight = 700f;
        [Tooltip("Squash khi chạm bệ (tỉ lệ).")]
        [SerializeField, Range(0, .4f)] private float landSquash = .12f;
        [Tooltip("Thời lượng squash (giây).")]
        [SerializeField, Min(.05f)] private float squashDuration = .14f;
        [Tooltip("Thời điểm nứt (giây).")]
        [SerializeField, Min(0)] private float crackTime = .44f;
        [Tooltip("Thời điểm bắt đầu tách hai nửa (giây).")]
        [SerializeField, Min(0)] private float splitStart = .48f;
        [Tooltip("Thời lượng tách (giây).")]
        [SerializeField, Min(.05f)] private float splitDuration = .26f;
        [Tooltip("Hai nửa nghiêng ra (độ).")]
        [SerializeField] private float splitTilt = 6f;
        [Tooltip("Hai nửa trượt ra (đơn vị UI).")]
        [SerializeField] private float splitSlide = 14f;
        [Tooltip("Mảnh vỡ bay lên cao bao nhiêu trước khi rơi xuống mặt bệ.")]
        [SerializeField] private float debrisPeak = 90f;
        [Tooltip("Thời lượng bay của mảnh vỡ (giây).")]
        [SerializeField, Min(.05f)] private float debrisFlight = .34f;
        [Tooltip("Độ nảy lại một lần sau khi chạm bệ (đơn vị UI).")]
        [SerializeField] private float debrisHop = 12f;
        [Tooltip("Rung màn hình: biên độ (đơn vị UI) và thời lượng (giây).")]
        [SerializeField] private float shakeAmplitude = 6f;
        [SerializeField, Min(.01f)] private float shakeDuration = .15f;

        [Header("Ribbon, pill, tim vỡ")]
        [SerializeField] private RectTransform ribbon;
        [SerializeField] private CanvasGroup ribbonGroup;
        [Tooltip("Ribbon vào lúc (giây).")]
        [SerializeField, Min(0)] private float ribbonStart = .7f;
        [Tooltip("Thời lượng ribbon vào (giây).")]
        [SerializeField, Min(.05f)] private float ribbonDuration = .35f;
        [SerializeField] private RectTransform levelGroup;
        [SerializeField] private CanvasGroup levelGroupFade;
        [SerializeField] private RectTransform heartGroup;
        [SerializeField] private CanvasGroup heartGroupFade;
        [SerializeField] private RectTransform heartLeft;
        [SerializeField] private RectTransform heartRight;
        [Tooltip("Tim rơi vào lúc (giây).")]
        [SerializeField, Min(0)] private float heartStart = .9f;
        [Tooltip("Tim tách hai nửa lúc (giây).")]
        [SerializeField, Min(0)] private float heartBreakTime = 1.06f;
        [SerializeField] private RectTransform[] rays = new RectTransform[0];
        [Tooltip("Tia đầu tiên bật ra lúc (giây); các tia sau cách nhau rayStagger.")]
        [SerializeField, Min(0)] private float rayStart = 1.1f;
        [SerializeField, Min(0)] private float rayStagger = .06f;
        [Tooltip("Thời lượng bật mỗi tia (giây).")]
        [SerializeField, Min(.02f)] private float rayPop = .12f;

        [Header("Khích lệ và tim còn lại")]
        [Tooltip("Dòng khích lệ một dòng dưới pill.")]
        [SerializeField] private TMP_Text encourage;
        [SerializeField] private CanvasGroup encourageGroup;
        [Tooltip("Hiện dần sau khi ribbon vào xong bao lâu (giây).")]
        [SerializeField, Min(0)] private float encourageDelay = 0f;
        [Tooltip("Thời lượng hiện dần (giây).")]
        [SerializeField, Min(.01f)] private float encourageFade = .25f;
        [Tooltip("Câu khích lệ (tiếng Anh gốc, dịch qua UiText). Xoay ngẫu nhiên, không lặp câu vừa dùng.")]
        [SerializeField] private string[] encourageLines = { "Just a little more!", "You'll get it next time!", "Try again!" };
        [Tooltip("Câu khi hết tim (chuỗi có sẵn của project).")]
        [SerializeField] private string noHeartsLine = "No hearts. Wait for the next heart.";
        [SerializeField] private CanvasGroup heartsGroup;
        [SerializeField] private RectTransform heartIcon;
        [SerializeField] private TMP_Text heartCount;
        [Tooltip("Hàng tim hiện sau dòng khích lệ bao lâu (giây).")]
        [SerializeField, Min(0)] private float heartsDelay = .1f;
        [Tooltip("Tim nhỏ rung và số giảm sau khi hàng tim hiện bao lâu (giây).")]
        [SerializeField, Min(0)] private float heartTickDelay = .15f;
        [Tooltip("Đồng hồ 'Tim hồi sau mm:ss' khi hết tim.")]
        [SerializeField] private TMP_Text heartTimer;
        [SerializeField] private CanvasGroup heartTimerGroup;
        [SerializeField] private string heartTimerCopy = "Next heart in {0}";

        [Header("Nút")]
        [Tooltip("Thử lại, Tiếp tục (theo thứ tự xuất hiện).")]
        [SerializeField] private RectTransform[] buttons = new RectTransform[0];
        [SerializeField] private CanvasGroup[] buttonGroups = new CanvasGroup[0];
        [Tooltip("Nút đầu tiên phồng vào lúc (giây).")]
        [SerializeField, Min(0)] private float buttonStart = 1.5f;
        [SerializeField, Min(0)] private float buttonStagger = .12f;
        [Tooltip("Mốc từng nút bấm được (giây), cùng thứ tự với buttons.")]
        [SerializeField] private float[] buttonUnlock = { 1.55f, 1.7f };
        [Tooltip("Nút nhịp phồng khích lệ khi idle (Thử lại).")]
        [SerializeField] private Button pulseButton;
        [Tooltip("Ảnh nền nút Thử lại; đổi sang sprite xám khi hết tim (nút vẫn bấm được, vẫn về Home như logic cũ).")]
        [SerializeField] private Image retryImage;
        [SerializeField] private Sprite retryNormalSprite;
        [SerializeField] private Sprite retryEmptySprite;
        [Tooltip("Ảnh nền nút Tiếp tục (nút phụ). Khi hết tim đổi sang sprite nổi bật vì Thử lại đã xám.")]
        [SerializeField] private Image continueImage;
        [SerializeField] private Sprite continueNormalSprite;
        [SerializeField] private Sprite continueEmptySprite;
        [Tooltip("Tổng thời lượng (giây).")]
        [SerializeField, Min(.5f)] private float end = 2f;
        [Tooltip("Tốc độ phát từ lần thua thứ 2 liên tiếp cùng màn (2.0 s / 1.67 ≈ 1.2 s).")]
        [SerializeField, Min(1)] private float repeatSpeed = 1.67f;

        [Header("Sự kiện animation")]
        [SerializeField] private UnityEvent onLand = new UnityEvent();
        [SerializeField] private UnityEvent onCrack = new UnityEvent();
        [SerializeField] private UnityEvent onHeartBreak = new UnityEvent();

        [Header("Đường cong")]
        [SerializeField] private AnimationCurve easeOut = new AnimationCurve(new Keyframe(0, 0, 0, 2.2f), new Keyframe(1, 1, 0, 0));
        [Tooltip("Vượt đỉnh: đỉnh 1.2 → 0.6 + 0.4×1.2 = 1.08 với ribbon; 0.7 + 0.3×1.2 = 1.06 với nút.")]
        [SerializeField] private AnimationCurve overshoot = new AnimationCurve(
            new Keyframe(0, 0, 0, 3.4f), new Keyframe(.62f, 1.2f, 0, 0), new Keyframe(.84f, .97f, 0, 0), new Keyframe(1, 1, 0, 0));

        private const int SettleFrames = 10;
        private static int streakLevel = -1, streak, lastLine = -1;

        private bool cached, running, outOfHearts;
        private float time, previous, rate = 1, timerClock;
        private int heartsBefore, heartsAfter, maxHearts;
        private Coroutine routine;
        private Vector2 chestRest, halfLeftRest, halfRightRest, levelRest, heartRest, heartLeftRest, heartRightRest, shakeRest;
        private Vector2[] debrisRest, dustRest;
        private Vector3[] rayScales, debrisScales, dustScales;
        private Vector3 shadowScale, glowScale, burstScale, heartIconScale;
        private UiMotion pulseMotion;

        public bool IsPlaying => running;
        public static int ConsecutiveFailures => streak;

        /// <summary>Gọi khi thắng (WinSequenceView) để đếm lại chuỗi thua liên tiếp.</summary>
        public static void ResetStreak() { streak = 0; streakLevel = -1; }

        private void Cache()
        {
            if (cached) return;
            // UiMotion chụp alpha/scale trung tính ở Awake; khởi tạo trước khi Apply(0) đặt alpha 0 / scale 0.7.
            foreach (var motion in GetComponentsInChildren<UiMotion>(true)) motion.Initialize();
            chestRest = chest ? chest.rectTransform.anchoredPosition : Vector2.zero;
            halfLeftRest = halfLeft ? halfLeft.anchoredPosition : Vector2.zero;
            halfRightRest = halfRight ? halfRight.anchoredPosition : Vector2.zero;
            levelRest = levelGroup ? levelGroup.anchoredPosition : Vector2.zero;
            heartRest = heartGroup ? heartGroup.anchoredPosition : Vector2.zero;
            heartLeftRest = heartLeft ? heartLeft.anchoredPosition : Vector2.zero;
            heartRightRest = heartRight ? heartRight.anchoredPosition : Vector2.zero;
            shakeRest = shakeRoot ? shakeRoot.anchoredPosition : Vector2.zero;
            shadowScale = contactShadow ? contactShadow.localScale : Vector3.one;
            glowScale = redGlow ? redGlow.localScale : Vector3.one;
            burstScale = redBurst ? redBurst.localScale : Vector3.one;
            heartIconScale = heartIcon ? heartIcon.localScale : Vector3.one;
            debrisRest = new Vector2[debris.Length]; debrisScales = new Vector3[debris.Length];
            for (int i = 0; i < debris.Length; i++) if (debris[i]) { debrisRest[i] = debris[i].anchoredPosition; debrisScales[i] = debris[i].localScale; }
            dustRest = new Vector2[dust.Length]; dustScales = new Vector3[dust.Length];
            for (int i = 0; i < dust.Length; i++) if (dust[i]) { dustRest[i] = dust[i].anchoredPosition; dustScales[i] = dust[i].localScale; }
            rayScales = new Vector3[rays.Length];
            for (int i = 0; i < rays.Length; i++) if (rays[i]) rayScales[i] = rays[i].localScale;
            if (pulseButton) pulseMotion = pulseButton.GetComponent<UiMotion>();
            // Bấm nút khi animation còn chạy: phần còn lại nhảy tới cuối (listener lúc chạy, không lưu vào scene).
            foreach (var rect in buttons)
            {
                var button = rect ? rect.GetComponent<Button>() : null;
                if (button) button.onClick.AddListener(SkipToEnd);
            }
            cached = true;
        }

        private void OnEnable()
        {
            CosmicCargo.Audio.GameAudio.StopVictoryFireworks();
            CosmicCargo.Audio.GameAudio.BeginResult();
            Cache();
            CountStreak();
            ReadHearts();
            WriteTexts();
            rate = streak >= 2 ? repeatSpeed : 1;
            time = previous = MotionRuntime.Reduced ? end : 0;
            running = time < end;
            timerClock = 0;
            Apply(time);
            routine = StartCoroutine(Run());
        }

        private void CountStreak()
        {
            PlayerSession.StartingLevel(out int level);
            if (level == streakLevel) streak++;
            else { streakLevel = level; streak = 1; }
        }

        private void ReadHearts()
        {
            var data = PlayerSession.Data;
            maxHearts = data != null ? data.MaxHearts : 0;
            heartsAfter = data != null ? data.Hearts : 0;
            // Lượt thua đã trừ 1 tim trước khi panel hiện (BoosterEconomy.ChargeOnFailure).
            heartsBefore = BoosterEconomy.ChargeOnFailure ? Mathf.Min(maxHearts, heartsAfter + 1) : heartsAfter;
            outOfHearts = data != null && heartsAfter <= 0;
        }

        private void WriteTexts()
        {
            if (encourage)
            {
                if (outOfHearts) UiText.Write(encourage, noHeartsLine);
                else if (encourageLines.Length > 0)
                {
                    int pick = Random.Range(0, encourageLines.Length);
                    if (encourageLines.Length > 1 && pick == lastLine) pick = (pick + 1 + Random.Range(0, encourageLines.Length - 1)) % encourageLines.Length;
                    lastLine = pick;
                    UiText.Write(encourage, encourageLines[pick]);
                }
            }
            if (heartsGroup) heartsGroup.gameObject.SetActive(maxHearts > 0);
            WriteHeartCount(heartsBefore);
            if (heartTimer) heartTimer.gameObject.SetActive(outOfHearts);
            UpdateHeartTimer();
            if (retryImage)
            {
                var sprite = outOfHearts ? retryEmptySprite : retryNormalSprite;
                if (sprite) retryImage.sprite = sprite;
            }
            if (continueImage)
            {
                var sprite = outOfHearts ? continueEmptySprite : continueNormalSprite;
                if (sprite) continueImage.sprite = sprite;
            }
        }

        private void WriteHeartCount(int hearts)
        {
            if (heartCount) heartCount.text = hearts + "/" + maxHearts;
        }

        private void UpdateHeartTimer()
        {
            if (!heartTimer || !outOfHearts) return;
            var seconds = PlayerSession.Data?.SecondsToNextHeart;
            int value = Mathf.Max(0, seconds ?? 0);
            string clock = (value / 60).ToString("00") + ":" + (value % 60).ToString("00");
            UiText.Write(heartTimer, string.Format(heartTimerCopy, clock));
        }

        private void OnDisable()
        {
            if (routine != null) StopCoroutine(routine);
            routine = null;
            running = false;
            if (!cached) return;
            Apply(end);
            if (shakeRoot) shakeRoot.anchoredPosition = shakeRest;
            if (pulseButton && (!pulseMotion || !pulseMotion.IsAnimating)) pulseButton.transform.localScale = Vector3.one;
        }

        public void OnPointerClick(PointerEventData eventData) => SkipToEnd();

        private void SkipToEnd()
        {
            if (!running) return;
            time = previous = end;
            Apply(time);
        }

        private IEnumerator Run()
        {
            if (running)
            {
                // Chờ qua khung khựng lúc bật panel để animation không bị nhảy cóc.
                for (int frame = 0; frame < SettleFrames; frame++)
                {
                    yield return null;
                    if (frame > 0 && Time.unscaledDeltaTime <= 1f / 15f) break;
                }
            }
            while (true)
            {
                if (running)
                {
                    previous = time;
                    time = Mathf.Min(end, time + Time.unscaledDeltaTime * rate);
                    if (MotionRuntime.Reduced) time = previous = end;
                    FireEvents(previous, time);
                    Apply(time);
                    if (time >= end) running = false;
                }
                else Idle();
                TickHeartTimer();
                yield return null;
            }
        }

        private void TickHeartTimer()
        {
            if (!outOfHearts) return;
            timerClock += Time.unscaledDeltaTime;
            if (timerClock < 1) return;
            timerClock -= 1;
            UpdateHeartTimer();
        }

        private float Phase(float t, float start, float duration) => Mathf.Clamp01((t - start) / duration);
        private float LandTime => dropStart + dropDuration;
        private float EncourageStart => ribbonStart + ribbonDuration + encourageDelay;
        private float HeartsStart => EncourageStart + heartsDelay;
        private float HeartTick => HeartsStart + heartTickDelay;

        private void FireEvents(float from, float to)
        {
            if (from < LandTime && to >= LandTime) onLand.Invoke();
            if (from < crackTime && to >= crackTime) onCrack.Invoke();
            if (from < heartBreakTime && to >= heartBreakTime) onHeartBreak.Invoke();
        }

        private void Apply(float t)
        {
            float fade = easeOut.Evaluate(Phase(t, 0, fadeDuration));
            if (background) background.alpha = fade;
            if (vignette) vignette.alpha = fade;
            ApplyChest(t);
            ApplyTitle(t);
            ApplyInfo(t);
            ApplyButtons(t);
            if (shakeRoot)
            {
                float q = Phase(t, splitStart, shakeDuration);
                float wave = t >= splitStart && q < 1 ? Mathf.Sin(q * Mathf.PI * 5) * (1 - q) : 0;
                shakeRoot.anchoredPosition = shakeRest + new Vector2(wave, -.4f * wave) * shakeAmplitude;
            }
        }

        private void ApplyChest(float t)
        {
            float land = LandTime;
            bool split = t >= splitStart;
            if (chest)
            {
                var rect = chest.rectTransform;
                bool cracked = t >= crackTime + .02f;
                var sprite = cracked ? crackedSprite : intactSprite;
                if (sprite && chest.sprite != sprite) chest.sprite = sprite;
                rect.sizeDelta = cracked ? crackedSize : intactSize;
                float y; Vector3 scale = Vector3.one; float alpha;
                if (t < dropStart) { y = dropHeight; alpha = 0; }
                else if (t < land) { float u = Phase(t, dropStart, dropDuration); y = dropHeight * (1 - u * u); alpha = Mathf.Clamp01(u * 4); scale = new Vector3(.96f, 1.05f, 1); }
                else { y = 0; alpha = 1; }
                if (t >= land && t < land + squashDuration)
                {
                    float s = Mathf.Sin(Phase(t, land, squashDuration) * Mathf.PI) * landSquash;
                    scale = new Vector3(1 + s, 1 - s, 1);
                }
                float jitter = t >= crackTime && t < splitStart ? Mathf.Sin((t - crackTime) * 120f) * 3f : 0;
                rect.anchoredPosition = chestRest + new Vector2(jitter, y);
                rect.localScale = scale;
                SetAlpha(chest, split ? 0 : alpha);
            }
            float splitProgress = easeOut.Evaluate(Phase(t, splitStart, splitDuration));
            if (halfLeft)
            {
                halfLeft.gameObject.SetActive(split);
                halfLeft.anchoredPosition = halfLeftRest + new Vector2(-splitSlide * splitProgress, 0);
                halfLeft.localRotation = Quaternion.Euler(0, 0, splitTilt * splitProgress);
            }
            if (halfRight)
            {
                halfRight.gameObject.SetActive(split);
                halfRight.anchoredPosition = halfRightRest + new Vector2(splitSlide * splitProgress, 0);
                halfRight.localRotation = Quaternion.Euler(0, 0, -splitTilt * splitProgress);
            }
            if (contactShadow)
            {
                float u = t < dropStart ? 0 : Mathf.Clamp01((t - dropStart) / dropDuration);
                contactShadow.localScale = shadowScale * Mathf.Lerp(.45f, 1, u * u);
                if (contactShadowGroup) contactShadowGroup.alpha = Mathf.Lerp(.1f, 1, u * u);
            }
            if (pedestalFlash) pedestalFlash.alpha = t >= land ? Mathf.Sin(Phase(t, land, .3f) * Mathf.PI) : 0;
            for (int i = 0; i < dust.Length; i++)
            {
                if (!dust[i]) continue;
                float q = Phase(t, land, .38f);
                bool visible = t >= land && q < 1;
                dust[i].gameObject.SetActive(visible);
                float side = dust.Length > 1 ? Mathf.Lerp(-1, 1, i / (float)(dust.Length - 1)) : 0;
                dust[i].anchoredPosition = dustRest[i] + new Vector2(side * 70 * easeOut.Evaluate(q), 14 * easeOut.Evaluate(q));
                dust[i].localScale = dustScales[i] * Mathf.Lerp(.5f, 1.25f, easeOut.Evaluate(q));
                var g = dust[i].GetComponent<Graphic>();
                if (g) SetAlpha(g, .55f * (1 - q));
            }
            for (int i = 0; i < debris.Length; i++)
            {
                if (!debris[i]) continue;
                float start = splitStart + .02f + i * .03f;
                bool visible = t >= start;
                debris[i].gameObject.SetActive(visible);
                if (!visible) continue;
                Vector2 from = chestRest + new Vector2((i - 1) * 24, 110);
                float flight = Phase(t, start, debrisFlight);
                Vector2 pos = Vector2.Lerp(from, debrisRest[i], flight) + new Vector2(0, debrisPeak * 4 * flight * (1 - flight));
                float hop = Phase(t, start + debrisFlight, .14f);
                if (flight >= 1 && hop < 1) pos.y += debrisHop * 4 * hop * (1 - hop);
                debris[i].anchoredPosition = pos;
                debris[i].localRotation = Quaternion.Euler(0, 0, (1 - flight) * (i % 2 == 0 ? 160 : -140));
                debris[i].localScale = debrisScales[i];
            }
            if (crackFlash)
            {
                float rise = Phase(t, crackTime, .04f), fall = Phase(t, crackTime + .04f, .1f);
                crackFlash.alpha = t < crackTime ? 0 : rise < 1 ? rise : 1 - fall;
            }
            if (redBurst)
            {
                float q = Phase(t, crackTime, .32f);
                redBurst.localScale = burstScale * Mathf.Lerp(.5f, 1.4f, easeOut.Evaluate(q));
                if (redBurstGroup) redBurstGroup.alpha = t >= crackTime && q < 1 ? .9f * (1 - q) : 0;
            }
            if (redGlow)
            {
                float q = Phase(t, splitStart, .36f);
                redGlow.localScale = glowScale * Mathf.LerpUnclamped(.6f, 1, overshoot.Evaluate(q));
                if (redGlowGroup) redGlowGroup.alpha = .9f * easeOut.Evaluate(q);
            }
        }

        private void ApplyTitle(float t)
        {
            if (ribbon)
            {
                float q = Phase(t, ribbonStart, ribbonDuration);
                ribbon.localScale = Vector3.one * Mathf.LerpUnclamped(.6f, 1, overshoot.Evaluate(q));
                ribbon.localRotation = Quaternion.Euler(0, 0, -4 * (1 - easeOut.Evaluate(q)));
            }
            if (ribbonGroup) ribbonGroup.alpha = easeOut.Evaluate(Phase(t, ribbonStart, .16f));
            float level = easeOut.Evaluate(Phase(t, ribbonStart + .08f, .28f));
            if (levelGroup) levelGroup.anchoredPosition = levelRest + new Vector2(0, -36 * (1 - level));
            if (levelGroupFade) levelGroupFade.alpha = level;

            float drop = Phase(t, heartStart, .22f);
            if (heartGroup) heartGroup.anchoredPosition = heartRest + new Vector2(0, 90 * (1 - overshoot.Evaluate(drop)));
            if (heartGroupFade) heartGroupFade.alpha = easeOut.Evaluate(Phase(t, heartStart, .1f));
            float apart = easeOut.Evaluate(Phase(t, heartBreakTime, .16f));
            float sway = t >= heartBreakTime + .16f ? Mathf.Sin((t - heartBreakTime - .16f) * Mathf.PI * 2 / 1.6f) * 3f : 0;
            if (heartLeft)
            {
                heartLeft.anchoredPosition = heartLeftRest + new Vector2(-12 * apart, 0);
                heartLeft.localRotation = Quaternion.Euler(0, 0, 8 * apart + sway);
            }
            if (heartRight)
            {
                heartRight.anchoredPosition = heartRightRest + new Vector2(12 * apart, 0);
                heartRight.localRotation = Quaternion.Euler(0, 0, -8 * apart - sway);
            }
            for (int i = 0; i < rays.Length; i++)
            {
                if (!rays[i]) continue;
                float q = Phase(t, rayStart + i * rayStagger, rayPop);
                rays[i].localScale = rayScales[i] * (q <= 0 ? 0 : Mathf.LerpUnclamped(0, 1, overshoot.Evaluate(q)));
            }
        }

        private void ApplyInfo(float t)
        {
            if (encourageGroup) encourageGroup.alpha = easeOut.Evaluate(Phase(t, EncourageStart, encourageFade));
            float hearts = easeOut.Evaluate(Phase(t, HeartsStart, .2f));
            if (heartsGroup) heartsGroup.alpha = hearts;
            if (heartTimerGroup) heartTimerGroup.alpha = hearts;
            bool ticked = t >= HeartTick;
            WriteHeartCount(ticked ? heartsAfter : heartsBefore);
            if (heartIcon)
            {
                float q = Phase(t, HeartTick, .32f);
                bool shaking = ticked && q < 1 && heartsBefore != heartsAfter;
                heartIcon.localRotation = Quaternion.Euler(0, 0, shaking ? Mathf.Sin(q * Mathf.PI * 6) * 14 * (1 - q) : 0);
                heartIcon.localScale = heartIconScale * (shaking ? 1 - .15f * Mathf.Sin(q * Mathf.PI) : 1);
            }
        }

        private void ApplyButtons(float t)
        {
            for (int i = 0; i < buttons.Length; i++)
            {
                float q = Phase(t, buttonStart + i * buttonStagger, .32f);
                if (buttons[i] && (!running || !Pressed(buttons[i]))) buttons[i].localScale = Vector3.one * Mathf.LerpUnclamped(.7f, 1, overshoot.Evaluate(q));
                if (i < buttonGroups.Length && buttonGroups[i])
                {
                    bool unlocked = t >= (i < buttonUnlock.Length ? buttonUnlock[i] : end);
                    buttonGroups[i].alpha = easeOut.Evaluate(Mathf.Clamp01(q * 2));
                    buttonGroups[i].interactable = buttonGroups[i].blocksRaycasts = unlocked;
                }
            }
        }

        private static bool Pressed(RectTransform button)
        {
            var motion = button.GetComponent<UiMotion>();
            return motion && motion.IsAnimating;
        }

        private void Idle()
        {
            float now = Time.unscaledTime;
            bool reduced = MotionRuntime.Reduced;
            if (redGlow && !reduced)
            {
                float breathe = .5f + .5f * Mathf.Sin(now * Mathf.PI * 2 / 2f);
                redGlow.localScale = glowScale * Mathf.Lerp(1, 1.04f, breathe);
                if (redGlowGroup) redGlowGroup.alpha = Mathf.Lerp(.72f, .92f, breathe);
            }
            if (heartGroup) heartGroup.anchoredPosition = heartRest + new Vector2(0, reduced ? 0 : 4 * Mathf.Sin(now * Mathf.PI * 2 / 1.8f));
            if (pulseButton && (!pulseMotion || !pulseMotion.IsAnimating))
            {
                bool pulse = !reduced && !outOfHearts && pulseButton.IsInteractable();
                pulseButton.transform.localScale = Vector3.one * (pulse ? 1.025f + .025f * Mathf.Sin(now * Mathf.PI * 2 / 1.4f) : 1);
            }
        }

        private static void SetAlpha(Graphic graphic, float alpha) => MotionRuntime.SetAlphaIfChanged(graphic, alpha);
    }
}
