using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CosmicCargo.Loading
{
    [DisallowMultipleComponent]
    public sealed class LoadingPresentation : MonoBehaviour
    {
        private const float RampIn = .36f;
        private const float RampOut = .32f;
        private const float VelocityArea = 1f - (RampIn + RampOut) / 2f;
        private const float RampInEnd = RampIn / (2f * VelocityArea);
        private const float RampOutStart = 1f - RampOut / (2f * VelocityArea);
        private const float MaxFrameStep = 1f / 15f;

        [SerializeField] private Canvas canvas;
        [SerializeField] private RectTransform safeContent;
        [SerializeField] private RectTransform mascot;
        [SerializeField] private Image fill;
        [SerializeField] private TMP_Text status;
        [SerializeField] private RectTransform spinner;
        [SerializeField] private CanvasGroup loadingFade;
        [SerializeField] private Image inputShield;
        [SerializeField] private Button retryButton;
        [SerializeField, Min(0)] private float spinnerDegreesPerSecond = 165f;
        [SerializeField, Range(.8f, 3f)] private float fillDurationSeconds = 2.2f;
        [SerializeField, Range(0f, .6f)] private float completionHoldSeconds = .20f;
        [SerializeField, Range(.08f, .25f)] private float homeFadeSeconds = .15f;
        [SerializeField, Min(0)] private float floatDistance = 7f;
        [SerializeField, Min(0.1f)] private float floatPeriod = 4.8f;
        [SerializeField] private bool animateMascot = true;

        private enum DisplayMode { Indeterminate, Progress, Complete, Failed }
        private DisplayMode mode;
        private float actual;
        private float displayed;
        private float travelPhase;
        private float targetPhase;
        private float motionAge;
        private float completionAge;
        private bool paused;
        private CanvasGroup handoff;
        private Camera loadingCamera;
        private Rect lastViewport;
        private Rect lastSafeArea;
        private bool layoutDirty = true;
        private Vector2 mascotRest;
        private Quaternion spinnerRest;
        private bool capturedRest;
#if UNITY_EDITOR
        private bool usePreviewViewport;
        private Rect previewViewport;
        private Rect previewSafeArea;
#endif

        public float ActualProgress => actual;
        public float DisplayedProgress => displayed;
        public bool IsIndeterminate => mode == DisplayMode.Indeterminate;
        public bool IsComplete => mode == DisplayMode.Complete;
        internal bool IsReadyToRetire => IsComplete && handoff && handoff.alpha <= 0f;

        private void OnEnable()
        {
            if (!capturedRest)
            {
                mascotRest = mascot ? mascot.anchoredPosition : Vector2.zero;
                spinnerRest = spinner ? spinner.localRotation : Quaternion.identity;
                capturedRest = true;
            }
            layoutDirty = true;
            RefreshLayout();
            DrawFill();
        }

        private void OnDisable()
        {
            if (mascot) mascot.anchoredPosition = mascotRest;
            if (spinner) spinner.localRotation = spinnerRest;
            if (fill) fill.rectTransform.localScale = Vector3.one;
        }

        private void OnApplicationPause(bool value) => paused = value;

        private void Update()
        {
            RefreshLayout();
            if (paused) return;

            // Keep a resumed or stalled frame from consuming the entire visible animation.
            float delta = Mathf.Min(Time.unscaledDeltaTime, MaxFrameStep);
            motionAge += delta;
            if (mode == DisplayMode.Progress)
            {
                AdvanceFill(delta);
                if (travelPhase >= 1f)
                {
                    mode = DisplayMode.Complete;
                    ApplyLabel();
                }
            }
            else if (IsComplete)
            {
                UpdateCompletion(delta);
            }

            DrawFill();
            if (spinner && mode != DisplayMode.Failed && !IsComplete &&
                !(CosmicCargo.Motion.MotionRuntime.Settings && CosmicCargo.Motion.MotionRuntime.Settings.reducedMotion))
                spinner.localRotation = spinnerRest * Quaternion.Euler(0f, 0f, -motionAge * spinnerDegreesPerSecond);
            if (mascot && animateMascot)
            {
                float phase = Mathf.Repeat(motionAge, floatPeriod) / floatPeriod;
                mascot.anchoredPosition = mascotRest + Vector2.up * (Mathf.Sin(phase * 2 * Mathf.PI) * floatDistance);
            }
        }

        private void AdvanceFill(float delta)
        {
            if (travelPhase >= targetPhase) return;

            // Stop the clock at the phase earned by actual work, so waiting cannot bank movement.
            travelPhase = Mathf.Min(targetPhase, travelPhase + delta / fillDurationSeconds);
            displayed = travelPhase == targetPhase ? actual : Mathf.Clamp(ProgressAtPhase(travelPhase), displayed, actual);
        }

        // Integrate a velocity ramp, a constant middle, then a ramp back to rest.
        private static float ProgressAtPhase(float phase)
        {
            if (phase < RampIn) return phase * phase / (2f * RampIn * VelocityArea);
            if (phase <= 1f - RampOut) return (phase - RampIn / 2f) / VelocityArea;
            float remaining = 1f - phase;
            return 1f - remaining * remaining / (2f * RampOut * VelocityArea);
        }

        private static float PhaseAtProgress(float progress)
        {
            if (progress < RampInEnd) return Mathf.Sqrt(progress * 2f * RampIn * VelocityArea);
            if (progress <= RampOutStart) return progress * VelocityArea + RampIn / 2f;
            return 1f - Mathf.Sqrt((1f - progress) * 2f * RampOut * VelocityArea);
        }

        private void UpdateCompletion(float delta)
        {
            float duration = completionHoldSeconds + (handoff ? homeFadeSeconds : 0f);
            if (completionAge >= duration) return;
            completionAge = Mathf.Min(duration, completionAge + delta);
            float pulseSeconds = Mathf.Min(.20f, completionHoldSeconds);
            if (fill && pulseSeconds > 0f)
            {
                float t = Mathf.Clamp01(completionAge / pulseSeconds);
                float pulse = Mathf.Sin(Mathf.PI * t);
                fill.rectTransform.localScale = new Vector3(1f, 1f + .10f * pulse, 1f);
            }
            if (handoff)
            {
                float fade = Mathf.Clamp01((completionAge - completionHoldSeconds) / homeFadeSeconds);
                handoff.alpha = completionAge >= duration ? 0f : 1f - Mathf.SmoothStep(0f, 1f, fade);
            }
        }

        /// <summary>Advances the known progress. Only Complete signals that Home is ready.</summary>
        public void ReportProgress(float fraction)
        {
            if (IsComplete || mode == DisplayMode.Failed || !float.IsFinite(fraction)) return;
            BeginMeasuredProgress();
            float measured = Mathf.Clamp(fraction, 0f, .99f);
            if (measured <= actual) return;
            actual = measured;
            targetPhase = PhaseAtProgress(actual);
        }

        private void BeginMeasuredProgress()
        {
            if (!IsIndeterminate) return;
            mode = DisplayMode.Progress;
            DrawFill();
        }

        public void ShowIndeterminate()
        {
            mode = DisplayMode.Indeterminate;
            actual = displayed = completionAge = travelPhase = targetPhase = 0f;
            if (fill) fill.rectTransform.localScale = Vector3.one;
            if (handoff) handoff.alpha = 1f;
            ApplyLabel();
            if (isActiveAndEnabled) DrawFill();
        }

        public void Complete()
        {
            if (IsComplete || mode == DisplayMode.Failed) return;
            BeginMeasuredProgress();
            actual = targetPhase = 1f;
            if (loadingCamera) loadingCamera.enabled = false;
        }

        internal void ShowFailure(string message)
        {
            mode = DisplayMode.Failed;
            if (status)
            {
                status.enableAutoSizing = true;
                status.fontSizeMin = 22;
                status.fontSizeMax = 36;
                status.textWrappingMode = TextWrappingModes.Normal;
                CosmicCargo.Home.UiText.Write(status, message);
            }
            DrawFill();
        }

        internal void HoldAboveHome()
        {
            if (handoff) return;
            loadingCamera = canvas.worldCamera;
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 31000;
            handoff = loadingFade;
            handoff.alpha = 1f;
            inputShield.raycastTarget = true;
        }

        internal Button RetryButton => retryButton;

        private void ApplyLabel()
        {
            if (!status) return;
            status.enableAutoSizing = false;
            status.textWrappingMode = TextWrappingModes.NoWrap;
            CosmicCargo.Home.UiText.Write(status, IsComplete ? "Ready!" : "Loading...");
        }

        private void DrawFill()
        {
            if (!fill) return;
            if (IsIndeterminate)
            {
                const float segment = .26f;
                float sweep = Mathf.PingPong(motionAge / 1.7f, 1f);
                float left = Mathf.SmoothStep(0f, 1f - segment, sweep);
                SetFillSpan(left, left + segment);
            }
            else SetFillSpan(0f, displayed);
        }

        private void SetFillSpan(float left, float right)
        {
            fill.enabled = right > left;
            var rect = fill.rectTransform;
            if (rect.anchorMin.x == left && rect.anchorMax.x == right) return;
            rect.anchorMin = new Vector2(left, 0f);
            rect.anchorMax = new Vector2(right, 1f);
        }

        private void RefreshLayout()
        {
            if (!canvas || !safeContent) return;
            Rect viewport = canvas.pixelRect;
            Rect safeArea = Screen.safeArea;
#if UNITY_EDITOR
            if (usePreviewViewport)
            {
                viewport = previewViewport;
                safeArea = previewSafeArea;
            }
#endif
            if (viewport.width <= 0f || viewport.height <= 0f) return;
            if (!layoutDirty && viewport == lastViewport && safeArea == lastSafeArea) return;
            layoutDirty = false;
            lastViewport = viewport;
            lastSafeArea = safeArea;

            Vector2 min = (safeArea.min - viewport.min) / viewport.size;
            Vector2 max = (safeArea.max - viewport.min) / viewport.size;
            min = new Vector2(Mathf.Clamp01(min.x), Mathf.Clamp01(min.y));
            max = new Vector2(Mathf.Clamp01(max.x), Mathf.Clamp01(max.y));
            if (max.x <= min.x || max.y <= min.y)
            {
                min = Vector2.zero;
                max = Vector2.one;
            }
            safeContent.anchorMin = min;
            safeContent.anchorMax = max;
        }

#if UNITY_EDITOR
        public void SeekEditorProgress(float fraction)
        {
            ShowIndeterminate();
            actual = displayed = Mathf.Clamp01(fraction);
            travelPhase = targetPhase = PhaseAtProgress(displayed);
            mode = displayed >= 1f ? DisplayMode.Complete : DisplayMode.Progress;
            ApplyLabel();
            DrawFill();
        }

        public void SetEditorViewport(Rect viewport, Rect safeArea)
        {
            usePreviewViewport = true;
            previewViewport = viewport;
            previewSafeArea = safeArea;
            layoutDirty = true;
            RefreshLayout();
        }

        public void ClearEditorViewport()
        {
            usePreviewViewport = false;
            layoutDirty = true;
            RefreshLayout();
        }
#endif
    }
}
