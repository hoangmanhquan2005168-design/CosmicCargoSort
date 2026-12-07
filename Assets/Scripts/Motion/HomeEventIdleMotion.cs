using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CosmicCargo.Motion
{
    /// <summary>
    /// Hiệu ứng chờ của nút sự kiện ở Home (rương, Hằng ngày). Gốc icon đứng yên; theo từng đợt, các lớp chi tiết
    /// (xu, quầng sáng, hộp quà, trang lịch) chạy một đoạn ngắn rồi về đúng vị trí nghỉ, tuỳ trạng thái đọc từ badge.
    /// Các nút dùng chung một lịch để không bao giờ chạy cùng lúc. Chỉ trình bày, không đụng logic.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HomeEventIdleMotion : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        public enum EventKind { Chest, Daily }

        [SerializeField] private MotionSettings settings;
        [SerializeField] private EventKind kind;
        [Tooltip("Gốc icon (con của nút). Đứng yên; chỉ co khi nhấn.")]
        [SerializeField] private RectTransform icon;
        [Tooltip("Chấm sáng chính (rương: trên huy hiệu). Con của icon, ẩn khi nghỉ.")]
        [SerializeField] private Image sparkle;
        [Tooltip("Badge bật = rương mở được / Hằng ngày chưa nhận.")]
        [SerializeField] private GameObject attentionBadge;
        [Tooltip("Popup / panel đang mở thì ngắt đợt và giữ đứng yên.")]
        [SerializeField] private GameObject[] blockers = new GameObject[0];
        [Tooltip("Lệch pha đợt đầu (giây).")]
        [SerializeField] private float phase;
        [SerializeField] private int seed = 1;

        [Header("Lớp hình")]
        [SerializeField] private Image iconImage;
        [SerializeField] private Sprite normalSprite, readySprite;
        [SerializeField] private Image shadow;
        [Tooltip("Rương: chùm sáng và quầng trong (tĩnh khi mở được, ló ra theo đợt khi khoá).")]
        [SerializeField] private Image beam, glow;
        [Tooltip("Hằng ngày: hộp quà (pivot ở chân), dấu tích, trang lịch lật.")]
        [SerializeField] private RectTransform giftBox, checkMark;
        [SerializeField] private Image pageFlip;
        [Tooltip("Lớp vệt sáng: Image con của iconImage, material CosmicCargo/UI/IconShine.")]
        [SerializeField] private Image shine;
        [Tooltip("Glow nền phía sau icon.")]
        [SerializeField] private Image idleGlow;
        [Tooltip("Rương: xu (con của icon, ẩn khi nghỉ).")]
        [SerializeField] private Image[] coins = new Image[0];
        [Tooltip("Rương mở được: thêm chấm sáng (con của icon).")]
        [SerializeField] private Image[] extraSparkles = new Image[0];
        [Tooltip("Điểm trong rect icon (0..1): huy hiệu (rương khoá), xu bên trong (rương mở được), khe nắp.")]
        [SerializeField] private Vector2 accentPoint = new Vector2(.4f, .43f), accentPointReady = new Vector2(.47f, .62f), slitPoint = new Vector2(.5f, .58f);
        [SerializeField] private Vector2[] readyCoinPoints = { new Vector2(.42f, .64f), new Vector2(.6f, .66f) };
        [SerializeField] private Vector2[] readySparklePoints = { new Vector2(.28f, .78f), new Vector2(.72f, .74f), new Vector2(.52f, .9f) };

        // ── Lịch chung: chỉ một nút chạy đợt tại một thời điểm ──
        internal static float TestClock = float.NaN;
        private static HomeEventIdleMotion activeBurst;
        private static float lastBurstEnd = -999f;
        private static float Now => float.IsNaN(TestClock) ? Time.realtimeSinceStartup : TestClock;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { activeBurst = null; lastBurstEnd = -999f; TestClock = float.NaN; }
        internal static void ResetScheduler() { activeBurst = null; lastBurstEnd = -999f; }
        internal static bool AnyBurst => activeBurst;

        private static readonly int ProgressId = Shader.PropertyToID("_Progress"), WidthId = Shader.PropertyToID("_Width"),
            AngleId = Shader.PropertyToID("_Angle"), IntensityId = Shader.PropertyToID("_Intensity"), UVRectId = Shader.PropertyToID("_UVRect");

        private struct Rest
        {
            public bool valid; public Vector2 pos, amin, amax; public Quaternion rot; public Vector3 scale;
        }
        private Rest iconRest, giftRest, checkRest, pageRest, beamRest, glowRest, sparkleRest;
        private Rest[] coinRest, extraRest;
        private bool captured, paused, stateApplied, hot, held, shineThisBurst;
        private float restUntil, burstAge = -1, burstLength = 1, stateAge = -1, press, releaseAge = -1;
        private int burstCount;
        private uint rng;
        private Material shineInstance;

        public bool IsPaused => paused;
        public bool InBurst => burstAge >= 0;
        public bool Hot => hot;
        public EventKind Kind => kind;

        private HomeEventIdle Profile => settings ? settings.homeEventIdle : null;
        private bool Reduced => settings && settings.reducedMotion;
        private float IconHeight => iconImage ? Mathf.Max(1, iconImage.rectTransform.rect.height) : 100;

        private void OnEnable()
        {
            Capture();
            paused = false;
            stateApplied = false;
            rng = (uint)(seed * 2654435761u + 1013904223u) | 1u;
            RestoreDetails();
        }

        private void OnDisable()
        {
            Abort();
            press = 0; held = false; releaseAge = -1;
            if (captured && icon) Write(icon, iconRest);
        }

        private void OnDestroy()
        {
            if (activeBurst == this) activeBurst = null;
            if (shineInstance) { if (Application.isPlaying) Destroy(shineInstance); else DestroyImmediate(shineInstance); }
        }

        private void Update() => Tick(Time.unscaledDeltaTime);

        public void OnPointerDown(PointerEventData e) { if (e == null || e.button == PointerEventData.InputButton.Left) held = true; }
        public void OnPointerUp(PointerEventData e) => Release();
        public void OnPointerExit(PointerEventData e) => Release();
        private void Release() { if (!held) return; held = false; releaseAge = 0; }

        /// <summary>Một bước (public để test EditMode).</summary>
        public void Tick(float dt)
        {
            var p = Profile;
            if (!icon || p == null) return;
            Capture();
            bool nowHot = attentionBadge && attentionBadge.activeSelf;
            if (Blocked())
            {
                if (!paused) { paused = true; Abort(); }
                // Popup nhận thưởng chặn idle motion, nhưng chỉ báo trạng thái vẫn phải cập nhật.
                if (kind == EventKind.Daily && (!stateApplied || nowHot != hot))
                {
                    hot = nowHot;
                    stateAge = -1;
                    ApplyState();
                    stateApplied = true;
                    Schedule(phase);
                }
                return;
            }
            paused = false;
            dt = Mathf.Max(0, dt);

            if (!stateApplied) { hot = nowHot; stateAge = -1; ApplyState(); stateApplied = true; Schedule(phase); }
            else if (nowHot != hot)
            {
                hot = nowHot; Abort();
                ApplyState();
                if (kind == EventKind.Daily && !hot && checkMark && !Reduced) stateAge = 0;
                Schedule(0);
            }

            // Gốc icon: chỉ co khi nhấn.
            press = Mathf.MoveTowards(press, held ? 1 : 0, dt / .08f);
            float pressMul = Mathf.Lerp(1, p.pressScale, press);
            if (releaseAge >= 0)
            {
                releaseAge += dt;
                float r = Mathf.Clamp01(releaseAge / p.releaseDuration);
                pressMul *= 1 + .07f * Mathf.Sin(r * Mathf.PI) * (1 - r);
                if (r >= 1) releaseAge = -1;
            }
            var s = new Vector3(iconRest.scale.x * pressMul, iconRest.scale.y * pressMul, iconRest.scale.z);
            if (icon.localScale != s) icon.localScale = s;

            if (stateAge >= 0) TickClaimTransition(p, dt);

            float now = Now;
            if (burstAge < 0 && stateAge < 0 && now >= restUntil && !activeBurst && now - lastBurstEnd >= p.minGapBetweenButtons) StartBurst(p);
            if (burstAge >= 0)
            {
                burstAge += dt;
                if (burstAge >= burstLength) EndBurst();
                else ApplyBurst(p, burstAge);
            }
        }

        // ── Đợt ──
        private void StartBurst(HomeEventIdle p)
        {
            activeBurst = this;
            burstAge = 0;
            burstCount++;
            burstLength = kind == EventKind.Chest ? p.chestBurstDuration : p.dailyBurstDuration;
            int nth = kind == EventKind.Daily && !hot ? p.shineEveryNthClaimed : p.shineEveryNth;
            shineThisBurst = p.shineEnabled && (burstCount % Mathf.Max(1, nth)) == 1 % Mathf.Max(1, nth);
            float amp = Reduced ? p.reducedScale : 1;
            if (shine && shineThisBurst && iconImage && iconImage.sprite)
            {
                if (!shineInstance && shine.material) { shineInstance = new Material(shine.material) { name = shine.material.name + " (Instance)" }; shine.material = shineInstance; }
                shine.sprite = iconImage.sprite;
                shine.preserveAspect = iconImage.preserveAspect;
                if (shineInstance)
                {
                    shineInstance.SetVector(UVRectId, UnityEngine.Sprites.DataUtility.GetOuterUV(iconImage.sprite));
                    shineInstance.SetFloat(WidthId, p.shineWidth);
                    shineInstance.SetFloat(AngleId, p.shineAngle);
                    shineInstance.SetFloat(IntensityId, p.shineIntensity * amp);
                    shineInstance.SetFloat(ProgressId, 0);
                }
                shine.enabled = true;
            }
            if (idleGlow && p.glowEnabled) { SetAlpha(idleGlow, 0); idleGlow.enabled = true; }
            if (kind == EventKind.Chest && !hot)
            {
                if (beam) { beam.enabled = true; SetAlpha(beam, 0); }
                if (glow) { glow.enabled = true; SetAlpha(glow, 0); }
            }
        }

        private void ApplyBurst(HomeEventIdle p, float time)
        {
            float amp = Reduced ? p.reducedScale : 1;
            float k = time / burstLength;
            if (shineInstance && shine && shine.enabled) shineInstance.SetFloat(ProgressId, Smooth(k));
            if (idleGlow && idleGlow.enabled) SetAlpha(idleGlow, p.glowPeak * amp * (kind == EventKind.Chest && hot ? p.readyGlowBoost : 1) * Mathf.Sin(k * Mathf.PI));
            float h = IconHeight;
            if (kind == EventKind.Chest) { if (hot) ChestReady(p, time, h, amp); else ChestLocked(p, time, h, amp); }
            else { if (hot) DailyGift(p, time, h, amp); else DailyClaimed(p, time, amp); }
        }

        private void ChestLocked(HomeEventIdle p, float time, float h, float amp)
        {
            float u = Seg(time, p.chestBeamWindow.x, p.chestBeamWindow.y);
            float env = Mathf.Sin(u * Mathf.PI);
            if (beam)
            {
                SetAlpha(beam, p.chestBeamPeak * amp * env);
                float sy = Mathf.LerpUnclamped(.35f, 1, BackOut(Mathf.Clamp01(u * 2)));
                beam.rectTransform.localScale = new Vector3(beamRest.scale.x, beamRest.scale.y * sy, beamRest.scale.z);
            }
            if (glow) SetAlpha(glow, p.chestGlowPeak * amp * env);
            for (int i = 0; i < coins.Length; i++)
            {
                var c = coins[i]; if (!c) continue;
                float start = p.coinStart + i * p.coinStagger;
                float v = (time - start) / Mathf.Max(.05f, p.coinLife);
                bool on = v > 0 && v < 1;
                if (c.enabled != on) c.enabled = on;
                if (!on) continue;
                float dir = (i & 1) == 0 ? -1 : 1;
                var rt = c.rectTransform;
                rt.anchorMin = rt.anchorMax = slitPoint;
                rt.anchoredPosition = new Vector2(dir * p.coinDrift * h * v, p.coinRise * h * amp * (1 - (1 - v) * (1 - v) * (1 - v)));
                float pop = v < .2f ? BackOut(v / .2f) : 1;
                float spin = Mathf.Max(.15f, Mathf.Abs(Mathf.Cos(v * Mathf.PI * 2))); // quay giả 3D
                float size = p.coinSize * h / Mathf.Max(1, rt.rect.height);
                rt.localScale = new Vector3(size * pop * spin, size * pop, 1);
                SetAlpha(c, v < .65f ? 1 : 1 - (v - .65f) / .35f);
            }
            Flash(sparkle, accentPoint, time, p.sparkleWindow.x, p.sparkleWindow.y, p, amp);
        }

        private void ChestReady(HomeEventIdle p, float time, float h, float amp)
        {
            float k = time / burstLength;
            if (glow) glow.rectTransform.localScale = glowRest.scale * (1 + p.readyGlowPulse * amp * Mathf.Sin(k * Mathf.PI));
            if (beam) SetAlpha(beam, Mathf.Lerp(p.beamAlpha, 1, Mathf.Sin(k * Mathf.PI)));
            for (int i = 0; i < coins.Length; i++)
            {
                var c = coins[i]; if (!c) continue;
                float v = (time - (p.readyCoinStart + i * p.coinStagger)) / Mathf.Max(.05f, p.readyCoinLife);
                bool on = v > 0 && v < 1;
                if (c.enabled != on) c.enabled = on;
                if (!on) continue;
                var rt = c.rectTransform;
                var pt = readyCoinPoints != null && i < readyCoinPoints.Length ? readyCoinPoints[i] : accentPointReady;
                rt.anchorMin = rt.anchorMax = pt;
                float hop = Mathf.Sin(v * Mathf.PI);
                rt.anchoredPosition = new Vector2(0, p.readyCoinHop * h * amp * hop);
                float size = p.coinSize * h / Mathf.Max(1, rt.rect.height) * (1 + p.readyCoinFlash * hop);
                float spin = Mathf.Max(.3f, Mathf.Abs(Mathf.Cos(v * Mathf.PI)));
                rt.localScale = new Vector3(size * spin, size, 1);
                SetAlpha(c, Mathf.Clamp01(Mathf.Min(v / .15f, (1 - v) / .2f)));
            }
            Flash(sparkle, accentPointReady, time, p.readySparkleStart, p.readySparkleStart + p.readySparkleLife, p, amp);
            for (int i = 0; i < extraSparkles.Length; i++)
            {
                var pt = readySparklePoints != null && i < readySparklePoints.Length ? readySparklePoints[i] : accentPointReady;
                float a = p.readySparkleStart + (i + 1) * p.readySparkleStep;
                Flash(extraSparkles[i], pt, time, a, a + p.readySparkleLife, p, amp);
            }
        }

        private void DailyGift(HomeEventIdle p, float time, float h, float amp)
        {
            if (giftBox && giftBox.gameObject.activeSelf)
            {
                float y = 0, sy = 1;
                float t0 = p.squashTime, t1 = t0 + p.riseTime, t2 = t1 + p.fallTime, t3 = t2 + p.landTime, t4 = t3 + p.secondHopTime, t5 = t4 + p.settleTime;
                float hop = p.hopHeight * h * amp;
                if (time < t0) sy = Mathf.Lerp(1, p.squashY, Smooth(time / t0));                                   // ép (anticipation)
                else if (time < t1) { float v = (time - t0) / p.riseTime; y = hop * (1 - (1 - v) * (1 - v)); sy = Mathf.Lerp(p.stretchY, 1, v); if (v < .25f) sy = Mathf.Lerp(p.squashY, p.stretchY, v / .25f); } // bật, kéo dài
                else if (time < t2) { float v = (time - t1) / p.fallTime; y = hop * (1 - v * v); sy = Mathf.Lerp(1, p.stretchY * .98f, v); }  // rơi
                else if (time < t3) { float v = (time - t2) / p.landTime; sy = Mathf.Lerp(p.landSquashY, 1, Smooth(v)); if (v < .35f) sy = Mathf.Lerp(p.stretchY * .98f, p.landSquashY, v / .35f); } // đáp ép
                else if (time < t4) { float v = (time - t3) / p.secondHopTime; y = hop * p.secondHop * Mathf.Sin(v * Mathf.PI); sy = 1 + (p.stretchY - 1) * .5f * Mathf.Sin(v * Mathf.PI); } // nhảy nhỏ
                else if (time < t5) { float v = (time - t4) / p.settleTime; sy = 1 - (1 - p.landSquashY) * .5f * Mathf.Exp(-4 * v) * Mathf.Sin(v * Mathf.PI); } // lắng
                sy = Mathf.LerpUnclamped(1, sy, amp);
                float sx = 1 + (1 - sy) * .6f;
                giftBox.anchoredPosition = giftRest.pos + new Vector2(0, y);
                giftBox.localScale = new Vector3(giftRest.scale.x * sx, giftRest.scale.y * sy, giftRest.scale.z);
            }
            PageFlip(p, time, 1, amp);
        }

        private void DailyClaimed(HomeEventIdle p, float time, float amp)
        {
            if (checkMark && checkMark.gameObject.activeSelf)
            {
                float v = Mathf.Clamp01(time / Mathf.Max(.05f, p.checkPopTime));
                float peak = Mathf.LerpUnclamped(1, p.checkPopPeak, amp), low = Mathf.LerpUnclamped(1, .8f, amp);
                float sc;
                if (v < .2f) sc = Mathf.Lerp(1, low, Smooth(v / .2f));                                             // ép nhẹ (anticipation)
                else if (v < .6f) { float q = (v - .2f) / .4f; sc = Mathf.LerpUnclamped(low, peak, 1 - (1 - q) * (1 - q) * (1 - q)); } // bật vọt quá
                else sc = Mathf.Lerp(peak, 1, Smooth((v - .6f) / .4f));                                           // lắng
                checkMark.localScale = checkRest.scale * sc;
            }
            PageFlip(p, time, .6f, amp);
        }

        private void PageFlip(HomeEventIdle p, float time, float strength, float amp)
        {
            if (!pageFlip) return;
            float u = (time - p.pageFlipWindow.x) / Mathf.Max(.05f, p.pageFlipWindow.y - p.pageFlipWindow.x);
            bool on = u > 0 && u < 1;
            if (pageFlip.enabled != on) pageFlip.enabled = on;
            if (!on) return;
            float env = Mathf.Sin(u * Mathf.PI);
            SetAlpha(pageFlip, env * strength);
            var rt = pageFlip.rectTransform;
            rt.localRotation = pageRest.rot * Quaternion.Euler(0, 0, -p.pageFlipAngle * amp * strength * (1 - BackOut(u)));
            rt.localScale = new Vector3(pageRest.scale.x, pageRest.scale.y * Mathf.Lerp(.9f, 1, BackOut(u)), pageRest.scale.z);
        }

        private void Flash(Image img, Vector2 point, float time, float a, float b, HomeEventIdle p, float amp)
        {
            if (!img) return;
            float u = (time - a) / Mathf.Max(.05f, b - a);
            bool on = u > 0 && u < 1 && !Reduced;
            if (img.enabled != on) img.enabled = on;
            if (!on) return;
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = point; rt.anchoredPosition = Vector2.zero;
            float sc = p.sparkleScale * Mathf.Sin(u * Mathf.PI);
            rt.localScale = new Vector3(sc, sc, 1);
            rt.localRotation = Quaternion.Euler(0, 0, -p.sparkleSpin * u);
        }

        private void EndBurst()
        {
            RestoreDetails();
            burstAge = -1;
            if (activeBurst == this) { activeBurst = null; lastBurstEnd = Now; }
            Schedule(0);
        }

        /// <summary>Ngắt đợt đang chạy (ẩn nút, popup, đổi trạng thái) và trả mọi lớp về transform nghỉ.</summary>
        private void Abort()
        {
            if (burstAge >= 0 && activeBurst == this) { activeBurst = null; lastBurstEnd = Now; }
            burstAge = -1;
            if (stateApplied && stateAge >= 0) { stateAge = -1; ApplyState(); }
            RestoreDetails();
        }

        /// <summary>Đưa mọi lớp chi tiết về đúng trạng thái nghỉ (transform gốc, ẩn lớp phụ, beam/glow theo trạng thái).</summary>
        private void RestoreDetails()
        {
            if (shine) shine.enabled = false;
            if (shineInstance) shineInstance.SetFloat(ProgressId, 0);
            if (idleGlow) { idleGlow.enabled = false; SetAlpha(idleGlow, 0); }
            if (!captured) return;
            HideAt(sparkle, sparkleRest);
            if (coins != null) for (int i = 0; i < coins.Length; i++) if (coins[i]) HideAt(coins[i], coinRest[i]);
            if (extraSparkles != null) for (int i = 0; i < extraSparkles.Length; i++) if (extraSparkles[i]) HideAt(extraSparkles[i], extraRest[i]);
            if (giftBox && stateAge < 0) Write(giftBox, giftRest);
            if (checkMark && stateAge < 0) Write(checkMark, checkRest);
            if (pageFlip) { Write(pageFlip.rectTransform, pageRest); pageFlip.enabled = false; }
            if (beam) Write(beam.rectTransform, beamRest);
            if (glow) Write(glow.rectTransform, glowRest);
            if (stateApplied) ApplyBeamGlow();
        }

        private void ApplyBeamGlow()
        {
            if (kind != EventKind.Chest) return;
            var p = Profile;
            if (beam) { beam.enabled = hot; SetAlpha(beam, hot && p != null ? p.beamAlpha : 0); }
            if (glow) { glow.enabled = hot; SetAlpha(glow, hot ? 1 : 0); }
        }

        private static void HideAt(Image img, Rest r)
        {
            if (!img) return;
            img.enabled = false;
            var rt = img.rectTransform;
            if (r.valid) { rt.anchorMin = r.amin; rt.anchorMax = r.amax; Write(rt, r); }
        }

        private void Schedule(float extra)
        {
            var p = Profile;
            if (p == null) return;
            var range = hot ? p.restIntervalHot : p.restInterval;
            restUntil = Now + Mathf.Max(0, extra) + Mathf.Lerp(range.x, range.y, NextRandom());
        }

        // ── Trạng thái ──
        private void ApplyState()
        {
            if (kind == EventKind.Chest)
            {
                if (iconImage && normalSprite && readySprite) iconImage.sprite = hot ? readySprite : normalSprite;
                ApplyBeamGlow();
            }
            else
            {
                if (giftBox) { giftBox.gameObject.SetActive(true); Write(giftBox, giftRest); }
                if (checkMark) { checkMark.gameObject.SetActive(!hot); Write(checkMark, checkRest); }
            }
            if (pageFlip) pageFlip.enabled = false;
        }

        /// <summary>Vừa nhận quà: dấu tích pop nhẹ, hộp quà luôn giữ nguyên trạng thái hiển thị.</summary>
        private void TickClaimTransition(HomeEventIdle p, float dt)
        {
            stateAge += dt;
            float k = Mathf.Clamp01(stateAge / Mathf.Max(.05f, p.stateChangeDuration));
            if (checkMark)
            {
                float c = 1 - k / .6f;
                float sc = k < .6f ? Mathf.Lerp(.8f, 1.15f, 1 - c * c * c) : Mathf.Lerp(1.15f, 1, Smooth((k - .6f) / .4f));
                checkMark.localScale = checkRest.scale * sc;
            }
            if (k >= 1) { stateAge = -1; ApplyState(); }
        }

        private bool Blocked()
        {
            if (blockers == null) return false;
            for (int i = 0; i < blockers.Length; i++) if (blockers[i] && blockers[i].activeInHierarchy) return true;
            return false;
        }

        private float NextRandom()
        {
            rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
            return (rng & 0xFFFFFF) / (float)0x1000000;
        }

        private void Capture()
        {
            if (captured || !icon) return;
            iconRest = Read(icon);
            giftRest = Read(giftBox); checkRest = Read(checkMark);
            pageRest = Read(pageFlip ? pageFlip.rectTransform : null);
            beamRest = Read(beam ? beam.rectTransform : null); glowRest = Read(glow ? glow.rectTransform : null);
            sparkleRest = Read(sparkle ? sparkle.rectTransform : null);
            coinRest = new Rest[coins != null ? coins.Length : 0];
            for (int i = 0; i < coinRest.Length; i++) coinRest[i] = Read(coins[i] ? coins[i].rectTransform : null);
            extraRest = new Rest[extraSparkles != null ? extraSparkles.Length : 0];
            for (int i = 0; i < extraRest.Length; i++) extraRest[i] = Read(extraSparkles[i] ? extraSparkles[i].rectTransform : null);
            captured = true;
        }

        private static Rest Read(RectTransform t) =>
            t ? new Rest { valid = true, pos = t.anchoredPosition, amin = t.anchorMin, amax = t.anchorMax, rot = t.localRotation, scale = t.localScale }
              : new Rest { rot = Quaternion.identity, scale = Vector3.one };

        private static void Write(RectTransform t, Rest r)
        {
            if (!t || !r.valid) return;
            t.anchoredPosition = r.pos; t.localRotation = r.rot; t.localScale = r.scale;
        }

        private static void SetAlpha(Graphic g, float a) => MotionRuntime.SetAlphaIfChanged(g, a);

        private static float Seg(float t, float a, float b) => Mathf.Clamp01((t - a) / Mathf.Max(.0001f, b - a));
        private static float Smooth(float x) { x = Mathf.Clamp01(x); return x * x * (3 - 2 * x); }
        private static float BackOut(float x) { x = Mathf.Clamp01(x); const float s = 1.70158f; float y = x - 1; return 1 + (s + 1) * y * y * y + s * y * y; }
    }
}
