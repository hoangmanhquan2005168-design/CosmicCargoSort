using UnityEngine;
using UnityEngine.UI;
using CosmicCargo.Motion;
using CosmicCargo.Player;
using TMPro;

namespace CosmicCargo.Home
{
    [RequireComponent(typeof(Button))]
    public sealed class HomePlayNavigation : MonoBehaviour
    {
        private Button button;
        [SerializeField] private TMP_Text status;
        [Tooltip("Optional. When set, Play() opens this confirmation first; leave empty to start the level directly.")]
        [SerializeField] private CosmicCargo.Popups.LevelStartPanel confirmPanel;
        private HomeLevelLabel levelLabel;
        private PlayerService profile;
        private void OnEnable()
        {
            button = GetComponent<Button>();
            button.onClick.AddListener(Play);
            levelLabel = GetComponent<HomeLevelLabel>();
            profile = PlayerSession.Data;
            if (profile != null) profile.Changed += RefreshLevel;
            RefreshLevel();
        }

        private void OnDisable()
        {
            if (button) button.onClick.RemoveListener(Play);
            if (profile != null) profile.Changed -= RefreshLevel;
        }

        private void RefreshLevel()
        {
            if (levelLabel) levelLabel.Refresh();
            // The home CTA already communicates progression. Keep the status binding
            // for save/error feedback, but do not show a completion banner after the
            // catalog reaches its last authored level.
            if (status && profile != null && profile.CanStartLevel)
                UiText.Write(status, "");
        }
        public void Play()
        {
            if (confirmPanel && PlayerSession.Data != null)
            { int level = PlayerSession.Data.HighestPlayableLevel; confirmPanel.Show(level, () => PlayLevel(level)); return; }
            if (PlayerSession.Data != null) PlayLevel(PlayerSession.Data.HighestPlayableLevel);
        }

        public void PlayLevel(int levelId)
        {
            if (!PlayerSession.CanEnterLevel())
            {
                if (status)
                    CosmicCargo.Home.UiText.Write(status, PlayerSession.Data?.Hearts == 0 ? "No hearts. Wait for the next heart." : "Save unavailable. Try again.");
                return;
            }
            if (!UiSceneTransition.Busy && PlayerSession.SelectLevel(levelId))
                UiSceneTransition.Navigate("SceneMain");
        }
    }
}
