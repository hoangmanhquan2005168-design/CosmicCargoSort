using CosmicCargo.Audio;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CosmicCargo.Motion
{
    /// <summary>
    /// Đoạn trình diễn "CHIẾN THẮNG" chèn trước màn Hoàn thành (chỉ trình bày, không quyết định kết quả).
    /// GameManager gọi <see cref="Arm"/> và đưa GameObject này cho SceneMotionDirector bật thay cho panel Win;
    /// khi chạy xong (hoặc người chơi chạm để bỏ qua) nó tự tắt rồi bật panel Win như cũ.
    /// Dùng unscaled time; không bao giờ ghi Time.timeScale. Phần tử pháo hoa lấy từ pool tạo sẵn (≤ 150), không cấp phát mỗi frame.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class VictorySequence : MonoBehaviour, IPointerClickHandler
    {
        [SerializeField] private VictorySequenceConfig config;
        [Tooltip("Vùng phủ toàn màn (thường là chính object này).")]
        [SerializeField] private RectTransform area;
        [SerializeField] private Image dim;
        [SerializeField] private RectTransform fxLayer;
        [SerializeField] private Image rays;
        [SerializeField] private RectTransform ribbon;
        [SerializeField] private CanvasGroup ribbonGroup;
        [Tooltip("Phần bề rộng sprite dải băng có hình (chóp đuôi tới chóp đuôi, alpha > 40). Win_Ribbon_Victory: cột 4–1256 / 1260 = 0.9944.")]
        [SerializeField, Range(.5f, 1f)] private float ribbonArtWidth = .9944f;

        [Header("Sprite pháo hoa (phaohoa.png)")]
        [Tooltip("vàng, hồng, cyan, xanh lá, trắng — quả thứ i dùng bursts[i % n] và shellColors[i % n].")]
        [SerializeField] private Sprite[] bursts = new Sprite[0];
        [SerializeField] private Sprite ring;
        [SerializeField] private Sprite trail;
        [SerializeField] private Sprite glow;
        [SerializeField] private Sprite[] sparks = new Sprite[0];
        [SerializeField] private Sprite[] confetti = new Sprite[0];

        private enum Kind : byte { Trail, Glow, Burst, Ring, Spark, Confetti }

        private struct Fx
        {
            public bool active;
            public Kind kind;
            public float delay, age, life, size, rot, spin, gravity;
            public Vector2 from, to, vel;
            public Color color;
        }

        private struct Shell
        {
            public float at, flight;
            public Vector2 launch, center;
            public float size;
            public int style;
            public bool launched, exploded;
        }

        private Image[] pool;
        private Fx[] fx;
        private Shell[] shellList;
        private GameObject target;
        private float time, ribbonRestScale = 1;
        private bool playing;
        private Vector2 ribbonRestPos;
        private System.Random random;

        public VictorySequenceConfig Config { get => config; set => config = value; }
        public bool IsPlaying => playing;
        public float Elapsed => time;
        public int ActiveCount { get; private set; }
        public int MaxActiveSeen { get; private set; }
        public int PoolSize => pool != null ? pool.Length : 0;

        /// <summary>Ghi nhớ panel Win, tắt chính nó và trả về GameObject để bên gọi bật lên khi tới lượt.</summary>
        public GameObject Arm(GameObject winPanel)
        {
            Stop();
            target = winPanel;
            return gameObject;
        }

        /// <summary>Huỷ (Restart / ván mới): không bật panel Win.</summary>
        public void Cancel()
        {
            target = null;
            Stop();
        }

        private void OnEnable()
        {
            if (Application.isPlaying) Begin();
        }

        private void OnDisable()
        {
            GameAudio.StopVictoryFireworks();
            playing = false;
            HideAll();
        }

        private void Update()
        {
            if (playing) Tick(Time.unscaledDeltaTime);
        }

        public void OnPointerClick(PointerEventData eventData) => TrySkip();

        /// <summary>Chạm để bỏ qua: chỉ nhận sau config.skipAfter giây.</summary>
        public bool TrySkip()
        {
            if (!playing || !config || time < config.skipAfter) return false;
            Finish();
            return true;
        }

        public void Begin()
        {
            if (!config) { Finish(); return; }
            EnsurePool();
            HideAll();
            time = 0;
            MaxActiveSeen = ActiveCount = 0;
            random = new System.Random(config.seed);
            if (!area) area = (RectTransform)transform;
            var size = area.rect.size;
            float w = size.x > 0 ? size.x : 1080f, h = size.y > 0 ? size.y : 1920f;

            int n = Mathf.Clamp(config.shells, 1, 7);
            if (shellList == null || shellList.Length != n) shellList = new Shell[n];
            for (int i = 0; i < n; i++)
            {
                // Xen kẽ trái/phải: phóng từ mép ngoài, phần thấp, bay chéo lên và vào trong tới điểm nổ ở nửa trên.
                float side = i % 2 == 0 ? -1 : 1;
                float launchX = side * (w * .5f - Range(config.launchX) * w);
                float launchY = -h * .5f + Range(config.launchY) * h;
                float burstX = side * (w * .5f - Range(config.shellX) * w);
                float burstY = -h * .5f + Range(config.shellY) * h;
                float shellSize = Range(config.shellSize) * w;
                // Cạnh trên quả nổ không vượt burstTopLimit (chừa thanh sao, ô thời gian, nút Pause).
                burstY = Mathf.Min(burstY, -h * .5f + config.burstTopLimit * h - shellSize * .5f);
                float at = config.firstShell + config.shellSpread * i / n + (float)(random.NextDouble() * 2 - 1) * config.shellJitter;
                shellList[i] = new Shell
                {
                    at = Mathf.Max(0, at), flight = Range(config.trailTime), launch = new Vector2(launchX, launchY),
                    center = new Vector2(burstX, burstY), size = shellSize, style = i
                };
            }

            if (dim) { dim.color = WithAlpha(config.dimColor, 0); dim.enabled = true; }
            if (ribbon)
            {
                // Giữ nguyên tỉ lệ dải băng gốc, scale để phần có hình (chóp đuôi tới chóp đuôi) = RibbonScreenWidth × chiều rộng màn hình.
                float drawnWidth = RibbonDrawnWidth();
                ribbonRestScale = config.RibbonScreenWidth * w / Mathf.Max(1, drawnWidth * ribbonArtWidth);
                ribbonRestPos = new Vector2(0, config.ribbonY * h);
                ribbon.anchoredPosition = ribbonRestPos;
                ribbon.localScale = Vector3.zero;
                if (rays)
                {
                    var rt = rays.rectTransform;
                    // Tia sáng theo bề rộng dải băng, nhưng chóp nhìn thấy không vượt raysTopLimit (chừa khoảng hở với HUD).
                    float raysSize = drawnWidth * ribbonRestScale * config.raysScale;
                    float maxHalf = (config.raysTopLimit * h - h * .5f - ribbonRestPos.y) / Mathf.Max(.1f, config.raysVisibleRadius);
                    if (maxHalf > 0) raysSize = Mathf.Min(raysSize, maxHalf * 2);
                    rt.sizeDelta = Vector2.one * raysSize;
                    rt.anchoredPosition = ribbonRestPos;
                    rays.color = WithAlpha(rays.color, 0);
                }
            }
            if (ribbonGroup) ribbonGroup.alpha = 0;
            playing = true;
            GameAudio.BeginVictoryFireworks();
            Tick(0);
        }

        public void Tick(float dt)
        {
            if (!playing || !config) return;
            time += Mathf.Max(0, dt);

            // Nền tối.
            if (dim) dim.color = WithAlpha(config.dimColor, config.dimAlpha * Mathf.Clamp01(time / Mathf.Max(.0001f, config.dimFade)));

            // Lịch pháo hoa.
            for (int i = 0; i < shellList.Length; i++)
            {
                ref var s = ref shellList[i];
                if (!s.launched && time >= s.at) { s.launched = true; Launch(ref s); }
                if (!s.exploded && time >= s.at + s.flight) { s.exploded = true; Explode(ref s); }
            }

            float outro = Mathf.Clamp01((time - config.ribbonOutAt) / config.ribbonOut);
            StepFx(dt, 1 - outro);
            StepRibbon(outro);

            if (time >= config.showWinAt) Finish();
        }

        // ───────────── Pháo hoa ─────────────

        private void Launch(ref Shell s)
        {
            var color = ShellColor(s.style);
            // Vệt bay thẳng chéo từ điểm phóng tới điểm nổ; đầu sáng của sprite (phía trên) quay theo hướng bay.
            var path = s.center - s.launch;
            var dir = path.sqrMagnitude > 1e-4f ? path.normalized : Vector2.up;
            float length = config.trailLength * s.size;
            float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90f;
            var back = dir * length * .5f; // sprite có pivot giữa: lùi nửa vệt để đầu vệt trùng vị trí quả pháo
            Spawn(Kind.Trail, trail, 0, s.flight, length, s.launch - back, s.center - back, Vector2.zero, angle, 0, 0, Color.Lerp(color, Color.white, .5f));
        }

        private void Explode(ref Shell s)
        {
            // Chỉ phát ở lần nổ sau khoảng nghỉ; không tích lượt phát về sau.
            if (Application.isPlaying) GameAudio.PlayVictoryFirework();
            var color = ShellColor(s.style);
            var burstSprite = bursts.Length > 0 ? bursts[s.style % bursts.Length] : null;
            bool tint = bursts.Length > 0 && s.style % bursts.Length == bursts.Length - 1; // burst trắng → tô màu
            Spawn(Kind.Glow, glow, 0, config.glowTime, s.size * 1.1f, s.center, s.center, Vector2.zero, 0, 0, 0, WithAlpha(color, .9f));
            Spawn(Kind.Burst, burstSprite, 0, config.burstGrow + config.burstFade, s.size, s.center, s.center, Vector2.zero, Rand(0, 360), 0, 0, tint ? color : Color.white);
            var ringOffset = new Vector2(Rand(-.15f, .15f), Rand(-.1f, .2f)) * s.size;
            Spawn(Kind.Ring, ring, config.ringDelay, config.ringTime, s.size * .55f, s.center + ringOffset, s.center + ringOffset, Vector2.zero, Rand(0, 360), 0, 0, Color.Lerp(color, Color.white, .3f));

            int sparkCount = random.Next(config.sparks.x, config.sparks.y + 1);
            for (int i = 0; i < sparkCount; i++)
            {
                float angle = (i + Rand(0, .8f)) / sparkCount * Mathf.PI * 2;
                var dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                float speed = config.sparkSpeed * s.size * Rand(.55f, 1f);
                var sprite = sparks.Length > 0 ? sparks[i % sparks.Length] : null;
                Spawn(Kind.Spark, sprite, Rand(0, .08f), config.sparkLife * Rand(.75f, 1.1f), config.sparkSize * s.size * Rand(.7f, 1.2f),
                    s.center + dir * s.size * .15f, Vector2.zero, dir * speed, Rand(0, 360), Rand(-90, 90), config.sparkGravity * s.size,
                    Color.Lerp(color, Color.white, Rand(.2f, .6f)));
            }
            int confettiCount = random.Next(config.confetti.x, config.confetti.y + 1);
            for (int i = 0; i < confettiCount; i++)
            {
                float angle = Rand(0, Mathf.PI * 2);
                var dir = new Vector2(Mathf.Cos(angle), Mathf.Abs(Mathf.Sin(angle)) * .6f + .2f);
                var sprite = confetti.Length > 0 ? confetti[random.Next(confetti.Length)] : null;
                Spawn(Kind.Confetti, sprite, Rand(.05f, .15f), config.confettiLife * Rand(.8f, 1.1f), config.confettiSize * s.size * Rand(.8f, 1.2f),
                    s.center, Vector2.zero, dir.normalized * config.confettiSpeed * s.size * Rand(.6f, 1f), Rand(0, 360),
                    config.confettiSpin * Rand(-1f, 1f), config.confettiGravity * s.size, Color.white);
            }
        }

        private void Spawn(Kind kind, Sprite sprite, float delay, float life, float size, Vector2 from, Vector2 to, Vector2 vel, float rot, float spin, float gravity, Color color)
        {
            if (!sprite || pool == null) return;
            for (int i = 0; i < fx.Length; i++)
            {
                if (fx[i].active) continue;
                fx[i] = new Fx { active = true, kind = kind, delay = delay, life = life, size = size, from = from, to = to, vel = vel, rot = rot, spin = spin, gravity = gravity, color = color };
                var image = pool[i];
                image.sprite = sprite;
                image.rectTransform.sizeDelta = kind == Kind.Trail
                    ? new Vector2(size * sprite.rect.width / sprite.rect.height, size)
                    : new Vector2(size, size * sprite.rect.height / sprite.rect.width);
                image.enabled = false;
                return;
            }
            // Pool đầy: bỏ phần tử (giới hạn cứng ≤ maxActive).
        }

        private void StepFx(float dt, float globalAlpha)
        {
            int active = 0;
            for (int i = 0; i < fx.Length; i++)
            {
                if (!fx[i].active) continue;
                ref var f = ref fx[i];
                var image = pool[i];
                if (f.delay > 0) { f.delay -= dt; image.enabled = false; active++; continue; }
                f.age += dt;
                float t = f.age / f.life;
                if (t >= 1) { f.active = false; image.enabled = false; continue; }
                active++;
                var rt = image.rectTransform;
                float alpha = 1, scale = 1;
                Vector2 pos = f.from;
                switch (f.kind)
                {
                    case Kind.Trail:
                        pos = Vector2.LerpUnclamped(f.from, f.to, 1 - (1 - t) * (1 - t));
                        alpha = t < .8f ? 1 : 1 - (t - .8f) / .2f;
                        break;
                    case Kind.Glow:
                        scale = Mathf.Lerp(.6f, 1.2f, t);
                        alpha = 1 - t * t;
                        break;
                    case Kind.Burst:
                    {
                        float grow = Mathf.Clamp01(f.age / config.burstGrow);
                        scale = Mathf.Lerp(config.burstStartScale, 1, MotionRuntime.Ease(grow, MotionEase.OutCubic));
                        alpha = f.age <= config.burstGrow ? 1 : 1 - (f.age - config.burstGrow) / config.burstFade;
                        break;
                    }
                    case Kind.Ring:
                        scale = Mathf.Lerp(.3f, 1, MotionRuntime.Ease(t, MotionEase.OutCubic));
                        alpha = t < .4f ? 1 : 1 - (t - .4f) / .6f;
                        break;
                    default: // Spark, Confetti: rơi có trọng lực
                        f.vel.y -= f.gravity * dt;
                        f.from += f.vel * dt;
                        f.rot += f.spin * dt;
                        pos = f.from;
                        alpha = t < .6f ? 1 : 1 - (t - .6f) / .4f;
                        break;
                }
                rt.anchoredPosition = pos;
                rt.localScale = new Vector3(scale, scale, 1);
                rt.localRotation = Quaternion.Euler(0, 0, f.rot);
                image.color = WithAlpha(f.color, f.color.a * Mathf.Clamp01(alpha) * globalAlpha);
                image.enabled = true;
            }
            ActiveCount = active;
            if (active > MaxActiveSeen) MaxActiveSeen = active;
        }

        // ───────────── Dải băng ─────────────

        private void StepRibbon(float outro)
        {
            if (!ribbon) return;
            float scale, alpha;
            if (time < config.ribbonIn) { scale = 0; alpha = 0; }
            else if (outro <= 0)
            {
                float t = Mathf.Clamp01((time - config.ribbonIn) / config.ribbonPop);
                // 0.6 → overshoot (60% thời gian, ease-out) → 1 (40%, ease-in-out).
                // Overshoot không được đẩy chóp đuôi ra ngoài mép màn hình (dải băng đã rộng gần hết màn).
                float overshoot = Mathf.Min(config.ribbonOvershoot, 1f / Mathf.Max(.01f, config.RibbonScreenWidth));
                scale = t < .6f
                    ? Mathf.Lerp(config.ribbonStartScale, overshoot, 1 - Mathf.Pow(1 - t / .6f, 3))
                    : Mathf.Lerp(overshoot, 1, Mathf.SmoothStep(0, 1, (t - .6f) / .4f));
                alpha = Mathf.Clamp01(t / .4f);
            }
            else
            {
                // Đảo ngược lúc vào: thu về startScale và mờ dần.
                scale = Mathf.Lerp(1, config.ribbonStartScale, outro * outro);
                alpha = 1 - outro;
            }
            ribbon.localScale = Vector3.one * scale * ribbonRestScale;
            if (ribbonGroup) ribbonGroup.alpha = alpha;
            if (rays)
            {
                var rt = rays.rectTransform;
                rt.localRotation = Quaternion.Euler(0, 0, -time * config.raysSpeed);
                rt.localScale = Vector3.one * Mathf.Clamp01(scale); // không nảy quá cỡ để giữ khoảng hở với HUD
                // (rays nằm ngoài dải băng nên không nhân ribbonRestScale: sizeDelta đã tính theo cỡ hiển thị)
                rays.color = WithAlpha(rays.color, config.raysAlpha * alpha);
                rays.enabled = alpha > 0;
            }
        }

        /// <summary>Bề rộng hình dải băng vẽ ra trong rect (preserveAspect), đơn vị local.</summary>
        private float RibbonDrawnWidth()
        {
            var size = ribbon.rect.size;
            if (size.x <= 0 || size.y <= 0) return 760f;
            var image = ribbon.GetComponent<Image>();
            if (!image || !image.sprite || !image.preserveAspect) return size.x;
            float aspect = image.sprite.rect.width / image.sprite.rect.height;
            return Mathf.Min(size.x, size.y * aspect);
        }

        /// <summary>Bề rộng phần có hình của dải băng trên màn hình (× chiều rộng vùng hiển thị) ở scale nghỉ.</summary>
        public float RibbonScreenWidthAtRest()
        {
            if (!ribbon) return 0;
            float w = area && area.rect.width > 0 ? area.rect.width : 1080f;
            return RibbonDrawnWidth() * ribbonArtWidth * ribbonRestScale / w;
        }

        // ───────────── Kết thúc ─────────────

        private void Finish()
        {
            var panel = target;
            target = null;
            // Enable Win first: its OnEnable/BeginResult is the boundary at
            // which both the victory fireworks and BGM are stopped.
            if (panel)
            {
                panel.SetActive(true);
                GameAudio.BeginResult();
            }
            Stop();
        }

        private void Stop()
        {
            GameAudio.StopVictoryFireworks();
            playing = false;
            HideAll();
            if (gameObject.activeSelf) gameObject.SetActive(false);
        }

        private void HideAll()
        {
            if (fx != null) for (int i = 0; i < fx.Length; i++) { fx[i].active = false; if (pool[i]) pool[i].enabled = false; }
            ActiveCount = 0;
            if (dim) dim.color = WithAlpha(dim.color, 0);
            if (ribbon) ribbon.localScale = Vector3.zero;
            if (ribbonGroup) ribbonGroup.alpha = 0;
            if (rays) rays.enabled = false;
        }

        private void EnsurePool()
        {
            int size = Mathf.Clamp(config ? config.maxActive : 150, 1, 150);
            if (pool != null && pool.Length == size && (size == 0 || pool[0])) return;
            if (pool != null) foreach (var image in pool) if (image) DestroyPooled(image.gameObject);
            var parent = fxLayer ? fxLayer : (RectTransform)transform;
            pool = new Image[size];
            fx = new Fx[size];
            for (int i = 0; i < size; i++)
            {
                var go = new GameObject("Fx", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                go.hideFlags = HideFlags.DontSave;
                go.transform.SetParent(parent, false);
                var image = go.GetComponent<Image>();
                image.raycastTarget = false;
                image.preserveAspect = false;
                image.enabled = false;
                pool[i] = image;
            }
        }

        private static void DestroyPooled(GameObject go)
        {
            if (Application.isPlaying) Destroy(go); else DestroyImmediate(go);
        }

        private void OnDestroy()
        {
            if (pool == null) return;
            foreach (var image in pool) if (image) DestroyPooled(image.gameObject);
            pool = null;
        }

        private Color ShellColor(int style)
        {
            var colors = config.shellColors;
            return colors != null && colors.Length > 0 ? colors[style % colors.Length] : Color.white;
        }

        private float Range(Vector2 range) => Mathf.Lerp(range.x, range.y, (float)random.NextDouble());
        private float Rand(float min, float max) => Mathf.Lerp(min, max, (float)random.NextDouble());
        private static Color WithAlpha(Color c, float a) => MotionRuntime.WithAlpha(c, a);
    }
}
