using System;
using UnityEngine;

namespace CosmicCargo.Player
{
    /// <summary>Ordered release allowlist. Unlocks are derived from saved completions.</summary>
    public sealed class LevelCatalog
    {
        private readonly (int id, LevelData data)[] entries;

        public LevelCatalog(params (int id, LevelData data)[] entries)
        {
            this.entries = ((int, LevelData)[])entries.Clone();
            int previous = 0;
            foreach (var entry in this.entries)
            {
                if (entry.id <= previous || (entry.data && entry.data.levelNumber > 0 && entry.data.levelNumber != entry.id))
                    throw new ArgumentException("Catalog IDs must be positive, ascending and match authored IDs.", nameof(entries));
                previous = entry.id;
            }
        }

        // Released levels: Resources/Levels/Level_001..Level_010, one asset per level.
        // A missing asset is reported and left unavailable; there is no fallback data.
        internal const int ReleasedLevelCount = 10;
        internal static string ReleasedResourcePath(int id) => $"Levels/Level_{id:000}";

        internal static LevelCatalog Released()
        {
            var entries = new (int id, LevelData data)[ReleasedLevelCount];
            for (int i = 0; i < entries.Length; i++)
            {
                int id = i + 1;
                var data = Resources.Load<LevelData>(ReleasedResourcePath(id));
                if (!data) Debug.LogError($"Released level {id} is missing at Resources/{ReleasedResourcePath(id)}.");
                entries[i] = (id, data);
            }
            return new LevelCatalog(entries);
        }

        internal static LevelCatalog ForSession()
        {
            var released = Released();
#if UNITY_EDITOR
            if (EditorPlaytestEnabled)
            {
                string folder = FirstTenFolder;
                var levels = new System.Collections.Generic.List<(int id, LevelData data)>();
                levels.Add(released.At(0));
                foreach (string guid in UnityEditor.AssetDatabase.FindAssets("t:LevelData", new[] { folder }))
                {
                    var path = UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
                    if (System.IO.Path.GetDirectoryName(path)?.Replace('\\', '/') != folder) continue;
                    var level = UnityEditor.AssetDatabase.LoadAssetAtPath<LevelData>(path);
                    if (level && level.levelNumber >= 2 && level.levelNumber <= ReleasedLevelCount)
                        levels.Add((level.levelNumber, level));
                }
                levels.Sort((a, b) => a.id.CompareTo(b.id));
                if (levels.Count != ReleasedLevelCount)
                    throw new InvalidOperationException($"Editor playtest requires all {ReleasedLevelCount} authored levels.");
                return new LevelCatalog(levels.ToArray());
            }
#endif
            return released;
        }

#if UNITY_EDITOR
        internal const string FirstTenFolder = "Assets/GeneratedLevels/HandcraftedFirst10";
        internal const string EditorPlaytestKey = "CosmicCargo.FirstTen.Playtest";
        internal const string EditorPlaytestProfileKey = "CosmicCargo.FirstTen.Profile";
        internal static bool EditorPlaytestEnabled => UnityEditor.SessionState.GetBool(EditorPlaytestKey, false);
#endif
        internal int Count => entries.Length;
        internal (int id, LevelData data) At(int index) => entries[index];
        internal int IndexOf(int id) => Array.FindIndex(entries, entry => entry.id == id);
        internal bool HasContent(int id)
        {
            int index = IndexOf(id);
            return index >= 0 && entries[index].data;
        }
    }
}
