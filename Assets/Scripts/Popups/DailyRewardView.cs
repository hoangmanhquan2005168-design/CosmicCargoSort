using CosmicCargo.Motion;
using CosmicCargo.Player;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CosmicCargo.Popups
{
    /// <summary>
    /// Presentation-only layer for the daily reward popup. Reads the current reward state
    /// (never writes it) to tint the day pills, spins the day 7 light rays and plays the
    /// help pulse. Claiming, tiles and the claim button stay owned by DailyRewardHome.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DailyRewardView : MonoBehaviour
    {
        [SerializeField] private DailyRewardConfig config;
        [SerializeField] private Image[] dayPills = new Image[0];
        [SerializeField] private TMP_Text[] dayLabels = new TMP_Text[0];
        [SerializeField] private Sprite pillUpcoming, pillCurrent, pillClaimed;
        [SerializeField] private RectTransform rays;
        [SerializeField, Min(0f)] private float raysDegreesPerSecond = 14f;
        [SerializeField] private RectTransform helpTarget;
        [SerializeField, Min(0.1f)] private float helpPulseSeconds = .55f;

        private float age;
        private float helpAge = -1f;
        private Vector3 helpScale = Vector3.one;
        private Vector3[] pillScale;

        private static bool Reduced => MotionRuntime.Settings && MotionRuntime.Settings.reducedMotion;

        /// <summary>Hooked to the "?" button. Draws attention to the existing status line.</summary>
        public void ShowHelp()
        {
            if (!helpTarget) return;
            if (helpAge < 0f) helpScale = helpTarget.localScale;
            helpAge = 0f;
        }

        private void OnEnable()
        {
            pillScale = new Vector3[dayPills.Length];
            for (int i = 0; i < dayPills.Length; i++)
                pillScale[i] = dayPills[i] ? dayPills[i].rectTransform.localScale : Vector3.one;
            if (helpTarget) helpScale = helpTarget.localScale;
            helpAge = -1f;
        }

        private void OnDisable()
        {
            for (int i = 0; i < dayPills.Length && pillScale != null; i++)
                if (dayPills[i]) dayPills[i].rectTransform.localScale = pillScale[i];
            if (helpTarget) helpTarget.localScale = helpScale;
            helpAge = -1f;
        }

        private void LateUpdate()
        {
            float delta = Mathf.Min(Time.unscaledDeltaTime, 1f / 15f);
            age += delta;
            bool reduced = Reduced;

            var player = PlayerSession.Data;
            if (player != null && config)
            {
                var state = player.GetDailyReward(config);
                for (int i = 0; i < dayPills.Length; i++)
                {
                    var pill = dayPills[i];
                    if (!pill) continue;
                    bool claimed = i < state.Collected;
                    bool current = state.CanClaim && i == state.Collected;
                    var sprite = current ? pillCurrent : claimed ? pillClaimed : pillUpcoming;
                    if (sprite && pill.sprite != sprite) pill.sprite = sprite;
                    float pulse = current && !reduced ? 1f + .04f * Mathf.Sin(age * Mathf.PI * 2f / 1.4f) : 1f;
                    pill.rectTransform.localScale = pillScale[i] * pulse;
                }
            }

            // The tile logic tints day numbers for a light card; every pill here is saturated.
            foreach (var label in dayLabels)
                if (label && label.color != Color.white) label.color = Color.white;

            if (rays && !reduced) rays.localRotation = Quaternion.Euler(0f, 0f, -age * raysDegreesPerSecond);

            if (helpAge >= 0f && helpTarget)
            {
                helpAge += delta;
                float t = Mathf.Clamp01(helpAge / helpPulseSeconds);
                float scale = reduced ? 1f : 1f + .12f * Mathf.Sin(Mathf.PI * t);
                helpTarget.localScale = helpScale * scale;
                if (t >= 1f) helpAge = -1f;
            }
        }
    }
}
