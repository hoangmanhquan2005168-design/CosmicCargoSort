using System;
using System.Globalization;
using CosmicCargo.Player;
using TMPro;
using UnityEngine;

namespace CosmicCargo.Home
{
    /// <summary>Read-only Home binding. Does not unlock levels, write save data or navigate scenes.</summary>
    public sealed class HomeLevelLabel : MonoBehaviour
    {
        public TMP_Text label;
        public LevelData currentLevel;
        public LevelData[] availableLevels;
        public int DisplayedLevel { get; private set; }
        private CosmicPreferences preferences;

        private void OnEnable()
        {
            preferences = CosmicPreferences.Instance;
            preferences.Changed += Refresh;
            Refresh();
        }

        private void OnDisable() { if (preferences != null) preferences.Changed -= Refresh; }
        public void SetCurrentLevel(LevelData level) { currentLevel = level; Refresh(); }
        public void Refresh()
        {
            DisplayedLevel = PlayerSession.Data?.HighestPlayableLevel ?? ResolveLevel(currentLevel, availableLevels);
            if (label != null)
                UiText.Write(label, DisplayedLevel > 0 ? "Level " + DisplayedLevel : "Level");
        }

        public static int ResolveLevel(LevelData current, LevelData[] catalog)
        {
            if (current == null || catalog == null || Array.IndexOf(catalog, current) < 0) return 0;
            string name = current.name;
            int split = name.LastIndexOf('_');
            return split >= 0 && int.TryParse(name.Substring(split + 1), NumberStyles.None,
                CultureInfo.InvariantCulture, out int number) && number > 0 ? number : 0;
        }
    }
}
