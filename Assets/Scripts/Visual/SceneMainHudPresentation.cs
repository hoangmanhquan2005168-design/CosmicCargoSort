using TMPro;
using UnityEngine;

// Read-only UI binding. Does not change timer, level data, or any gameplay state.
public sealed class SceneMainHudPresentation : MonoBehaviour
{
    public LevelData currentLevel;
    public TMP_Text levelLabel;
    public TMP_Text timerLabel;
    public GameManager gameManager;
    private LevelData displayedLevel;
    private bool lowTime;
    private LevelData PresentedLevel => Application.isPlaying && gameManager && gameManager.CurrentLevel
        ? gameManager.CurrentLevel : currentLevel;

    private void OnEnable() { RefreshLevel(); }
    private void LateUpdate()
    {
        if (displayedLevel != PresentedLevel) RefreshLevel();
        if (GetComponent<CosmicCargo.Motion.HudMotion>()) return;
        if (!gameManager || !timerLabel) return;
        bool low = gameManager.GetCurrentTime() <= 10f;
        if (low != lowTime)
        {
            lowTime = low;
            timerLabel.color = low ? new Color32(175, 79, 76, 255) : new Color32(41, 67, 87, 255);
        }
    }

    public void RefreshLevel()
    {
        displayedLevel = PresentedLevel;
        if (!levelLabel) return;
        // Keep a small inset either side of the compact level text.
        const float minimumPillWidth = 242f;
        const float horizontalPadding = 8f;
        var textRect = levelLabel.rectTransform;
        if (textRect.parent is RectTransform pill && pill.name == "Level")
        {
            if (pill.rect.width < minimumPillWidth)
                pill.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, minimumPillWidth);
            float textWidth = pill.rect.width - 2f * horizontalPadding;
            if (!Mathf.Approximately(textRect.rect.width, textWidth))
                textRect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, textWidth);
        }
        int number = displayedLevel ? displayedLevel.levelNumber : 0;
        CosmicCargo.Home.UiText.Write(levelLabel, number > 0 ? $"Lv.{number}" : "Lv.");
    }
}
