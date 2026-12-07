using CosmicCargo.Motion;
using CosmicCargo.Player;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CosmicCargo.Popups
{
    public sealed class LevelChestProgressView : MonoBehaviour
    {
        [SerializeField] private LevelChestConfig config;
        [SerializeField] private Image fill;
        [SerializeField] private LevelChestSegments segments;
        [SerializeField] private TMP_Text caption;
        private float target, start, age;
        private int segmentTarget;
        private const float Duration = .42f;

        internal LevelChestState State(PlayerService player) => player?.GetLevelChest(config) ?? default;

        internal void Show(PlayerService player, bool animate = false)
        {
            var state = State(player);
            if (segments)
            {
                segmentTarget = Mathf.Max(0, state.Target);
                animate &= segments.Target == segmentTarget;
                start = segments.Progress;
                target = segmentTarget > 0 ? state.Progress : 0;
                CosmicCargo.Home.UiText.Write(caption, segmentTarget > 0 ? $"{state.Progress}/{segmentTarget}" : state.Caption);
            }
            else
            {
                start = fill.fillAmount;
                target = state.Fraction;
                CosmicCargo.Home.UiText.Write(caption, state.Caption);
            }
            age = animate && !MotionRuntime.Reduced ? 0 : Duration;
            if (age >= Duration) SetProgress(target);
        }

        private void Update()
        {
            if (age >= Duration || Mathf.Approximately(start, target)) return;
            age += Time.unscaledDeltaTime;
            SetProgress(Mathf.Lerp(start, target, MotionRuntime.Ease(age / Duration, MotionEase.OutCubic)));
        }

        private void SetProgress(float progress)
        {
            if (segments) segments.SetDisplay(segmentTarget, progress);
            else fill.fillAmount = progress;
        }
    }
}
