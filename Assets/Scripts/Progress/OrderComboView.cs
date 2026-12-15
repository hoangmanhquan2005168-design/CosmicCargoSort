using TMPro;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

// Reads the run's combo. Only the green fill width changes; the authored outer bar stays editable.
[DisallowMultipleComponent]
public sealed class OrderComboView : MonoBehaviour
{
    [SerializeField] private GameManager game;
    [SerializeField] private Image fill;
    [SerializeField] private RectTransform fillTrack;
    [SerializeField] private TMP_Text multiplier;
    private int displayedMultiplier = -1;
    private float authoredFillAlpha = 1f;
    private Vector3 multiplierBaseScale = Vector3.one;
    private Coroutine multiplierPulse;
    private Coroutine multiplierAdvance;
    private float lastFraction;
    private bool hasFractionSample;

    private void Awake()
    {
        if (fill) authoredFillAlpha = fill.color.a;
        if (multiplier) multiplierBaseScale = multiplier.rectTransform.localScale;
    }

    private void OnEnable()
    {
        displayedMultiplier = -1;
        lastFraction = 0f;
        hasFractionSample = false;
        if (multiplier) multiplier.gameObject.SetActive(false);
    }

    private void OnDisable()
    {
        if (multiplierAdvance != null) StopCoroutine(multiplierAdvance);
        multiplierAdvance = null;
    }

    private void LateUpdate()
    {
        if (!game) return;
        float fraction = game.OrderComboFraction;
        bool refilled = hasFractionSample && fraction > lastFraction + 0.15f;
        if (fill && fillTrack)
        {
            float available = fillTrack.rect.width;
            float diameter = Mathf.Min(available, fillTrack.rect.height);
            float width = available * fraction;
            // Keep circular caps at the tail instead of squeezing them into a point.
            // The last cap fades away; game timing still uses the exact fraction.
            fill.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, Mathf.Max(diameter, width));
            var tint = fill.color;
            tint.a = authoredFillAlpha * (diameter > 0f ? Mathf.Clamp01(width / diameter) : 0f);
            fill.color = tint;
        }
        else if (fill) fill.fillAmount = game.OrderComboFraction;
        bool comboActive = game.OrderComboMultiplier > 0 && game.OrderComboRemaining > 0f;
        if (multiplier && !comboActive)
        {
            if (multiplierAdvance != null) StopCoroutine(multiplierAdvance);
            multiplierAdvance = null;
            displayedMultiplier = -1;
            multiplier.gameObject.SetActive(false);
        }
        else if (multiplier && comboActive)
        {
            multiplier.gameObject.SetActive(true);
            if (displayedMultiplier != game.OrderComboMultiplier && multiplierAdvance == null)
                multiplierAdvance = StartCoroutine(AdvanceMultiplierDisplay());
            else if (refilled && multiplierAdvance == null)
            {
                // Refill detection still gives the player the same confirmation pulse.
                StartMultiplierPulse();
            }
        }
        lastFraction = fraction;
        hasFractionSample = true;
    }

    private IEnumerator AdvanceMultiplierDisplay()
    {
        while (game && game.OrderComboMultiplier > 0 && game.OrderComboRemaining > 0f)
        {
            int target = game.OrderComboMultiplier;
            int next = displayedMultiplier < 1 ? 1 : displayedMultiplier + 1;
            if (next > target) break;
            bool animate = displayedMultiplier >= 1;
            displayedMultiplier = next;
            ApplyMultiplierStyle(next, animate);
            if (displayedMultiplier >= target) break;
            yield return new WaitForSecondsRealtime(.14f);
        }
        multiplierAdvance = null;
    }

    private void ApplyMultiplierStyle(int value, bool animate)
    {
        if (!multiplier) return;
        multiplier.SetText("x{0}", value);
        switch (value)
        {
            case 2:
                multiplier.color = new Color(0.45f, 0.96f, 0.40f, 1f); // green x2
                break;
            case 3:
                multiplier.color = new Color(0.35f, 0.78f, 1f, 1f); // blue x3
                break;
            case 4:
                multiplier.color = new Color(1f, 0.86f, 0.25f, 1f); // yellow x4
                break;
            case 5:
                multiplier.color = new Color(1f, 0.55f, 0.18f, 1f); // orange x5
                break;
            case 6:
                multiplier.color = new Color(0.72f, 0.42f, 1f, 1f); // violet x6
                break;
            case 7:
                multiplier.color = new Color(1f, 0.38f, 0.72f, 1f); // magenta x7
                break;
            case 8:
                multiplier.color = new Color(0.25f, 0.95f, 0.95f, 1f); // cyan x8
                break;
            default:
                multiplier.color = Color.white; // x1 (and safe fallback)
                break;
        }

        multiplier.rectTransform.localScale = multiplierBaseScale;
        if (animate) StartMultiplierPulse();
    }

    private void StartMultiplierPulse()
    {
        if (!multiplier) return;
        if (multiplierPulse != null) StopCoroutine(multiplierPulse);
        multiplier.rectTransform.localScale = multiplierBaseScale;
        multiplierPulse = StartCoroutine(PulseMultiplier());
    }

    private IEnumerator PulseMultiplier()
    {
        const float duration = 0.24f;
        const float overshoot = 0.16f;
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float bump = Mathf.Sin(t * Mathf.PI) * overshoot;
            multiplier.rectTransform.localScale = multiplierBaseScale * (1f + bump);
            yield return null;
        }
        multiplier.rectTransform.localScale = multiplierBaseScale;
        multiplierPulse = null;
    }
}
