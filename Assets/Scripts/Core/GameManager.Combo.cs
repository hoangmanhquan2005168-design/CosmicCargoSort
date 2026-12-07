using UnityEngine;

public partial class GameManager
{
    [Header("Order combo (presentation only)")]
    [Tooltip("Số giây hoàn thành Order tiếp theo để nối chuỗi; dừng cùng đồng hồ màn chơi.")]
    [SerializeField, Min(.1f)] private float orderComboSeconds = 10f;
    public int OrderComboMultiplier { get; private set; } = 1;
    public float OrderComboRemaining { get; private set; }
    private float orderComboElapsed;
    public float OrderComboFraction => Mathf.Clamp01(OrderComboRemaining / Mathf.Max(.1f, orderComboSeconds));

    private void ResetOrderCombo()
    {
        OrderComboMultiplier = 1;
        OrderComboRemaining = 0f;
        orderComboElapsed = 0f;
    }

    // One call per satisfied Order, including Orders completed by draining Storage.
    // This counter never changes rewards, requirements or the level countdown.
    private void CompleteOrderCombo()
    {
        OrderComboMultiplier = OrderComboRemaining > 0f ? OrderComboMultiplier + 1 : 1;
        OrderComboRemaining = Mathf.Max(.1f, orderComboSeconds);
    }

    internal void AdvanceOrderCombo(float seconds)
    {
        if (!CanInteract || TutorialTimerHeld) return;
        float elapsed = Mathf.Max(0f, seconds);
        orderComboElapsed += elapsed;
        OrderComboRemaining = Mathf.Max(0f, OrderComboRemaining - elapsed);
        if (OrderComboRemaining <= 0f) OrderComboMultiplier = 1;
    }

    private void RestoreOrderCombo(int multiplier, float remainingSeconds, float elapsedAtSnapshot)
    {
        // Undo/overflow rollback removes later completions without refunding elapsed playing time.
        // A revive can add time to the level countdown, so use monotonic active-play time.
        OrderComboRemaining = Mathf.Max(0f, remainingSeconds - Mathf.Max(0f, orderComboElapsed - elapsedAtSnapshot));
        OrderComboMultiplier = OrderComboRemaining > 0f ? Mathf.Max(1, multiplier) : 1;
    }
}
