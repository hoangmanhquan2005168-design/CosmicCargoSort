using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CosmicCargo.Loading
{
    /// <summary>
    /// Visual layer of the Loading screen. Reads progress from <see cref="LoadingPresentation"/>
    /// (which owns the load flow) and drives the bar, robot, logo, label dots and ambient FX.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LoadingScreenView : MonoBehaviour
    {
        private const float MaxFrameStep = 1f / 15f;
        private const string Ellipsis = "...";

        [Header("Progress source")]
        [SerializeField] private LoadingPresentation presentation;

        [Header("Loading bar")]
        [SerializeField] private Image fill;
        [SerializeField] private RectTransform fillArea;
        [SerializeField] private RectTransform star;
        [SerializeField, Min(1f)] private float fillSharpness = 12f;
        [SerializeField, Min(0.05f)] private float completePopSeconds = .35f;

        [Header("Robot")]
        [SerializeField] private RectTransform robot;
        [SerializeField] private Graphic robotShadow;
        [SerializeField] private Graphic jetFlame;
        [Tooltip("Canvas units. The canvas reference is 720 wide, so 8 ≈ 12 px at 1080.")]
        [SerializeField, Min(0f)] private float bobDistance = 8f;
        [SerializeField, Min(0.1f)] private float bobPeriod = 2f;

        [Header("Logo")]
        [SerializeField] private RectTransform logo;
        [SerializeField, Range(0f, .1f)] private float logoBreath = .03f;
        [SerializeField, Min(0.1f)] private float logoPeriod = 3f;

        [Header("Label")]
        [SerializeField] private TMP_Text label;
        [SerializeField, Min(0.05f)] private float dotInterval = .4f;

        [Header("Ambient")]
        [SerializeField] private Graphic[] twinkles = new Graphic[0];
        [SerializeField] private RectTransform[] dust = new RectTransform[0];
        [SerializeField, Min(0f)] private float dustRise = 70f;
        [SerializeField, Min(0f)] private float dustSpeed = 9f;
        [SerializeField, Min(0f)] private float dustSway = 10f;

        private float shown;
        private float manualProgress = -1f;
        private float age;
        private float popAge = -1f;
        private bool wasComplete;
        private bool paused;
        private bool captured;

        private Vector2 robotRest;
        private Vector3 shadowScale, flameScale, logoScale, starScale;
        private float shadowAlpha, flameAlpha;
        private Vector3[] twinkleScale;
        private float[] twinkleAlpha;
        private Vector2[] dustRest;
        private float[] dustAlpha;
        private string labelSource;
        private int labelLength;

        public float ShownProgress => shown;

        /// <summary>Drives the bar directly (0..1), overriding the presentation source.</summary>
        public void SetProgress(float fraction)
        {
            if (!float.IsFinite(fraction)) return;
            manualProgress = Mathf.Clamp01(fraction);
        }

        private void OnEnable()
        {
            Capture();
            shown = 0f;
            popAge = -1f;
            wasComplete = false;
            ApplyProgress();
        }

        private void OnDisable() => Restore();

        private void OnApplicationPause(bool value) => paused = value;

        private void Update()
        {
            if (paused) return;
            float delta = Mathf.Min(Time.unscaledDeltaTime, MaxFrameStep);
            age += delta;
            bool reduced = CosmicCargo.Motion.MotionRuntime.Settings &&
                           CosmicCargo.Motion.MotionRuntime.Settings.reducedMotion;

            float target = manualProgress >= 0f ? manualProgress
                : presentation ? presentation.DisplayedProgress : 0f;
            shown = Mathf.Lerp(shown, target, 1f - Mathf.Exp(-fillSharpness * delta));
            if (Mathf.Abs(shown - target) < .0005f) shown = target;
            ApplyProgress();
            AnimateStar(delta, reduced);
            AnimateLabel();
            if (reduced) return;
            AnimateRobot();
            AnimateLogo();
            AnimateAmbient();
        }

        private void ApplyProgress()
        {
            if (fill) fill.fillAmount = shown;
            if (star && fillArea)
                star.anchoredPosition = new Vector2(fillArea.rect.width * shown, star.anchoredPosition.y);
        }

        private void AnimateStar(float delta, bool reduced)
        {
            if (!star) return;
            bool complete = presentation && presentation.IsComplete;
            if (complete && !wasComplete) popAge = 0f;
            wasComplete = complete;

            float scale = 1f;
            if (popAge >= 0f)
            {
                popAge += delta;
                float t = Mathf.Clamp01(popAge / completePopSeconds);
                scale = 1f + .25f * Mathf.Sin(Mathf.PI * t);
                if (t >= 1f) popAge = -1f;
            }
            else if (!reduced && presentation && presentation.IsIndeterminate && manualProgress < 0f)
            {
                scale = 1f + .06f * Mathf.Sin(age * Mathf.PI * 2f / 1.2f);
            }
            star.localScale = starScale * scale;
        }

        private void AnimateLabel()
        {
            if (!label) return;
            string text = label.text;
            if (!ReferenceEquals(text, labelSource) || labelLength == 0)
            {
                labelSource = text;
                labelLength = -1;
                if (text != null && text.EndsWith(Ellipsis, System.StringComparison.Ordinal))
                {
                    // The first frame can arrive before TMP has generated text info.
                    if (label.textInfo == null || label.textInfo.characterCount == 0) label.ForceMeshUpdate();
                    labelLength = label.textInfo != null ? label.textInfo.characterCount : 0;
                }
            }
            if (labelLength < Ellipsis.Length)
            {
                label.maxVisibleCharacters = 99999;
                return;
            }
            int dots = 1 + (int)(age / dotInterval) % 3;
            label.maxVisibleCharacters = labelLength - Ellipsis.Length + dots;
        }

        private void AnimateRobot()
        {
            // Sine is already ease-in-out at both turning points.
            float wave = Mathf.Sin(age * Mathf.PI * 2f / bobPeriod);
            if (robot) robot.anchoredPosition = robotRest + Vector2.up * (wave * bobDistance);
            float up01 = wave * .5f + .5f;
            if (robotShadow)
            {
                robotShadow.rectTransform.localScale = shadowScale * Mathf.Lerp(1.05f, .88f, up01);
                SetAlpha(robotShadow, shadowAlpha * Mathf.Lerp(1f, .7f, up01));
            }
            if (jetFlame)
            {
                float flicker = Mathf.PerlinNoise(age * 12f, .37f);
                jetFlame.rectTransform.localScale = flameScale * Mathf.Lerp(.9f, 1.1f, flicker);
                SetAlpha(jetFlame, flameAlpha * Mathf.Lerp(.6f, 1f, flicker));
            }
        }

        private void AnimateLogo()
        {
            if (!logo) return;
            float breath = .5f - .5f * Mathf.Cos(age * Mathf.PI * 2f / logoPeriod);
            logo.localScale = logoScale * (1f + logoBreath * breath);
        }

        private void AnimateAmbient()
        {
            for (int i = 0; i < twinkles.Length; i++)
            {
                var g = twinkles[i];
                if (!g) continue;
                float speed = 1.4f + (i * .61f) % 1.3f;
                float f = .5f + .5f * Mathf.Sin(age * speed + i * 2.17f);
                SetAlpha(g, twinkleAlpha[i] * Mathf.Lerp(.3f, 1f, f));
                g.rectTransform.localScale = twinkleScale[i] * Mathf.Lerp(.8f, 1.1f, f);
            }

            int count = dust.Length;
            for (int i = 0; i < count; i++)
            {
                var d = dust[i];
                if (!d || dustRise <= 0f) continue;
                float speed = dustSpeed * (.7f + (i % 3) * .2f);
                float travel = Mathf.Repeat(age * speed + i * dustRise / Mathf.Max(1, count), dustRise);
                float sway = Mathf.Sin(age * .8f + i * 1.3f) * dustSway;
                d.anchoredPosition = dustRest[i] + new Vector2(sway, travel - dustRise * .5f);
                if (d.TryGetComponent<Graphic>(out var g))
                    SetAlpha(g, dustAlpha[i] * Mathf.Sin(Mathf.PI * travel / dustRise));
            }
        }

        private static void SetAlpha(Graphic graphic, float alpha)
        {
            var c = graphic.color;
            c.a = alpha;
            graphic.color = c;
        }

        private void Capture()
        {
            if (captured) return;
            captured = true;
            robotRest = robot ? robot.anchoredPosition : Vector2.zero;
            shadowScale = robotShadow ? robotShadow.rectTransform.localScale : Vector3.one;
            shadowAlpha = robotShadow ? robotShadow.color.a : 1f;
            flameScale = jetFlame ? jetFlame.rectTransform.localScale : Vector3.one;
            flameAlpha = jetFlame ? jetFlame.color.a : 1f;
            logoScale = logo ? logo.localScale : Vector3.one;
            starScale = star ? star.localScale : Vector3.one;

            twinkleScale = new Vector3[twinkles.Length];
            twinkleAlpha = new float[twinkles.Length];
            for (int i = 0; i < twinkles.Length; i++)
            {
                twinkleScale[i] = twinkles[i] ? twinkles[i].rectTransform.localScale : Vector3.one;
                twinkleAlpha[i] = twinkles[i] ? twinkles[i].color.a : 1f;
            }

            dustRest = new Vector2[dust.Length];
            dustAlpha = new float[dust.Length];
            for (int i = 0; i < dust.Length; i++)
            {
                dustRest[i] = dust[i] ? dust[i].anchoredPosition : Vector2.zero;
                dustAlpha[i] = dust[i] && dust[i].TryGetComponent<Graphic>(out var g) ? g.color.a : 1f;
            }
        }

        private void Restore()
        {
            if (!captured) return;
            if (robot) robot.anchoredPosition = robotRest;
            if (robotShadow)
            {
                robotShadow.rectTransform.localScale = shadowScale;
                SetAlpha(robotShadow, shadowAlpha);
            }
            if (jetFlame)
            {
                jetFlame.rectTransform.localScale = flameScale;
                SetAlpha(jetFlame, flameAlpha);
            }
            if (logo) logo.localScale = logoScale;
            if (star) star.localScale = starScale;
            if (label) label.maxVisibleCharacters = 99999;
            for (int i = 0; i < twinkles.Length; i++)
            {
                if (!twinkles[i]) continue;
                twinkles[i].rectTransform.localScale = twinkleScale[i];
                SetAlpha(twinkles[i], twinkleAlpha[i]);
            }
            for (int i = 0; i < dust.Length; i++)
            {
                if (!dust[i]) continue;
                dust[i].anchoredPosition = dustRest[i];
                if (dust[i].TryGetComponent<Graphic>(out var g)) SetAlpha(g, dustAlpha[i]);
            }
        }
    }
}
