using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using CosmicCargo.Loading;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CosmicCargo.Player
{
    public sealed class PlayerSession : MonoBehaviour
    {
        private static PlayerSession instance;
        private PlayerService service;
        private int selectedLevel;
        private readonly Dictionary<int, (int stars, int elapsedMs)> pendingWins = new Dictionary<int, (int, int)>();
        private readonly List<TMP_Text> coins = new List<TMP_Text>();
        private readonly List<TMP_Text> hearts = new List<TMP_Text>();
        private readonly List<TMP_Text> countdowns = new List<TMP_Text>();
        private readonly HashSet<string> pendingFailures = new HashSet<string>();
        private readonly Dictionary<string, TutorialProgress> pendingTutorials = new Dictionary<string, TutorialProgress>();
        private double nextHeartCheck;

        public static PlayerService Data => instance ? instance.service : null;
        internal static bool TutorialsEnabled
        {
            get
            {
#if UNITY_EDITOR
                if (Application.isBatchMode)
                {
                    var args = Environment.GetCommandLineArgs();
                    return Array.IndexOf(args, "-cargoPhase2") < 0 && Array.IndexOf(args, "-cargoPhase3") < 0 &&
                        Array.IndexOf(args, "-cargoPhase4") < 0;
                }
#endif
                return true;
            }
        }
#if UNITY_EDITOR
        internal static bool HasExplicitLevelSelection => instance && instance.selectedLevel > 0;
#endif

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetInstance() => instance = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void InitializeDirectScene()
        {
            if (instance) return;
            string scenePath = SceneManager.GetActiveScene().path;
            if (scenePath == LoadingStartup.ScenePath) return;
#if UNITY_EDITOR
            if (scenePath == CosmicCargo.Popups.PopupPreview.ScenePath) return;
#endif
            Install(new PlayerService(SaveDirectory(), LevelCatalog.ForSession(), EconomyPolicy(), UtcSeconds));
            instance.RefreshOnForeground();
        }

        internal static Task<(PlayerSaveStore store, (PlayerSave save, SaveLoadStatus status) loaded)> ReadStartupSave()
        {
            string directory = SaveDirectory();
            // Only read and validate here. A cancelled Play session cannot leave a writer on the worker.
            return Task.Run(() =>
            {
                var store = new PlayerSaveStore(directory);
                return (store, store.Load());
            });
        }

        internal static string FinishStartupSave(PlayerSaveStore store, (PlayerSave save, SaveLoadStatus status) loaded)
        {
            if (instance) return null;
            switch (loaded.status)
            {
                case SaveLoadStatus.Corrupt: return "Could not recover your save.";
                case SaveLoadStatus.NewerVersion: return "Update the game to open this save.";
                case SaveLoadStatus.Unavailable: return "Could not read your save.";
            }

            var catalog = LevelCatalog.ForSession();
            if (!catalog.HasContent(1))
                throw new InvalidOperationException("The released starting level is missing.");

            var policy = EconomyPolicy();
            var candidate = new PlayerService(store, catalog, policy, UtcSeconds, loaded);
            if ((loaded.status == SaveLoadStatus.FirstLaunch && policy.StartingCoins > 0 && candidate.Revision == 0) ||
                candidate.ReconcileHearts() == PlayerResult.SaveFailed)
                return "Could not save your profile.";

            Install(candidate);
            return null;
        }

        private static long UtcSeconds() => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        private static void Install(PlayerService player)
        {
            instance = new GameObject("Player Session").AddComponent<PlayerSession>();
            DontDestroyOnLoad(instance.gameObject);
            instance.service = player;
            instance.service.Changed += instance.RefreshBalances;
            SceneManager.sceneLoaded += instance.BindSceneBalances;
            SceneManager.sceneUnloaded += instance.ReleaseSceneBalances;
            if (!instance.service.CanWrite || instance.service.LoadStatus == SaveLoadStatus.Recovered)
                Debug.LogWarning($"Player save load status: {instance.service.LoadStatus}.");
        }

        private static PlayerEconomyPolicy EconomyPolicy()
        {
#if UNITY_EDITOR
            var args = Environment.GetCommandLineArgs();
            if (Application.isBatchMode && (Array.IndexOf(args, "-cargoPhase2") >= 0 || Array.IndexOf(args, "-cargoPhase3") >= 0))
                return new PlayerEconomyPolicy(maxHearts: 5, heartPeriodSeconds: 0, enforceBoosterMilestones: false);
#endif
            return new PlayerEconomyPolicy(BoosterEconomy.MaximumHearts, BoosterEconomy.HeartPeriodSeconds,
                _ => BoosterEconomy.FirstClearCoins, BoosterEconomy.StartingCoins, BoosterEconomy.ChargeOnFailure, TutorialsEnabled);
        }

        private static string SaveDirectory()
        {
#if UNITY_EDITOR
            if (LevelCatalog.EditorPlaytestEnabled)
            {
                var profile = UnityEditor.SessionState.GetString(LevelCatalog.EditorPlaytestProfileKey, "");
                string folder = Guid.TryParseExact(profile, "N", out var id) ? id.ToString("N") : "Owner";
                return Path.GetFullPath(Path.Combine("Library", "FirstTenPlaytest", folder));
            }
            // Editor test profiles use their own save folder so the real save is never touched.
            var qaProfile = UnityEditor.SessionState.GetString(LevelCatalog.EditorPlaytestProfileKey, "");
            if (Guid.TryParseExact(qaProfile, "N", out _)) return ProductionQaSaveDirectory(qaProfile);
            if (Application.isBatchMode)
            {
                var args = Environment.GetCommandLineArgs();
                string folder = Array.IndexOf(args, "-cargoPhase5") >= 0 ? "TutorialSystemPhase5" :
                    Array.IndexOf(args, "-cargoPhase4") >= 0 ? "BoosterEconomyPhase4" :
                    Array.IndexOf(args, "-cargoPhase3") >= 0 ? "PlayerSystemsPhase3" : "CargoPlayerBatch";
                return Path.GetFullPath(Path.Combine("Library", folder, "RuntimeProfile"));
            }
#endif
            return Path.Combine(Application.persistentDataPath, "CosmicCargo", "Player");
        }

#if UNITY_EDITOR
        internal static string ProductionQaSaveDirectory(string profile) =>
            Path.GetFullPath(Path.Combine("Library", "FirstTenPlaytest", "Production", profile));
#endif

        public static bool SelectLevel(int levelId)
        {
            if (!CanEnterLevel() || !instance.service.TryGetPlayableLevel(levelId, out _)) return false;
            instance.selectedLevel = levelId;
            return true;
        }

        public static bool CanEnterLevel()
        {
            if (!instance) return false;
            instance.service.ReconcileHearts();
            instance.RetryFailures();
            return instance.pendingFailures.Count == 0 && instance.service.CanStartLevel;
        }

        internal static void RecordFailure(string attemptId)
        {
            if (!instance) return;
            if (instance.service.RecordFailedAttempt(attemptId) == PlayerResult.SaveFailed)
                instance.pendingFailures.Add(attemptId);
        }

        private void RetryFailures()
        {
            if (pendingFailures.Count == 0) return;
            foreach (var id in new List<string>(pendingFailures))
                if (service.RecordFailedAttempt(id) != PlayerResult.SaveFailed) pendingFailures.Remove(id);
        }

        internal static TutorialProgress TutorialStatus(string id)
        {
            if (!instance) return TutorialProgress.None;
            instance.pendingTutorials.TryGetValue(id, out var pending);
            return instance.service.GetTutorialProgress(id) | pending;
        }

        internal static PlayerResult RecordTutorial(string id, TutorialProgress progress)
        {
            if (!instance) return PlayerResult.Unavailable;
            var result = instance.service.RecordTutorial(id, progress);
            if (result == PlayerResult.SaveFailed)
            {
                instance.pendingTutorials.TryGetValue(id, out var pending);
                instance.pendingTutorials[id] = pending | progress;
            }
            else if (instance.pendingTutorials.TryGetValue(id, out var pending))
            {
                pending &= ~progress;
                if (pending == TutorialProgress.None) instance.pendingTutorials.Remove(id);
                else instance.pendingTutorials[id] = pending;
            }
            return result;
        }

        private void RetryTutorials()
        {
            if (pendingTutorials.Count == 0) return;
            foreach (var id in new List<string>(pendingTutorials.Keys))
            {
                var pending = pendingTutorials[id];
                if ((pending & TutorialProgress.Introduced) != 0) RecordTutorial(id, TutorialProgress.Introduced);
                if ((pending & TutorialProgress.Completed) != 0) RecordTutorial(id, TutorialProgress.Completed);
                else if ((pending & TutorialProgress.Skipped) != 0) RecordTutorial(id, TutorialProgress.Skipped);
            }
        }

        internal static LevelData StartingLevel(out int levelId)
        {
            levelId = 0;
            if (!instance) return null;
            int candidate = instance.selectedLevel > 0 ? instance.selectedLevel : instance.service.HighestPlayableLevel;
            if (!instance.service.TryGetPlayableLevel(candidate, out var level)) return null;
            levelId = candidate;
            return level;
        }

        internal static void RecordWin(int levelId, int stars, int elapsedMs)
        {
            if (!instance || levelId <= 0) return;
            var pending = instance.pendingWins;
            if (pending.TryGetValue(levelId, out var previous))
            {
                stars = Math.Max(stars, previous.stars);
                elapsedMs = Math.Min(elapsedMs, previous.elapsedMs);
            }
            var result = instance.service.CompleteLevel(levelId, stars, elapsedMs);
            if (result == PlayerResult.SaveFailed)
            {
                pending[levelId] = (stars, elapsedMs);
                Debug.LogWarning($"Level {levelId} result awaits save retry ({instance.service.LastSaveError}).");
            }
            else
            {
                pending.Remove(levelId);
                if (result != PlayerResult.Applied && result != PlayerResult.Unchanged)
                    Debug.LogWarning($"Level {levelId} result was not saved ({result}).");
            }
        }

        internal static bool FlushWinResult(int levelId)
        {
            if (!instance || levelId <= 0) return false;
            if (instance.pendingWins.TryGetValue(levelId, out var pending))
                RecordWin(levelId, pending.stars, pending.elapsedMs);
            return !instance.pendingWins.ContainsKey(levelId) && instance.service.HasApprovedBest(levelId);
        }

        private void RetryWins()
        {
            if (pendingWins.Count == 0) return;
            foreach (var entry in new List<int>(pendingWins.Keys))
            {
                var result = pendingWins[entry];
                RecordWin(entry, result.stars, result.elapsedMs);
            }
        }

        private void BindSceneBalances(Scene scene, LoadSceneMode mode)
        {
            RetryTutorials();
            if (scene.name != "Home" && scene.name != "Shop") return;
            RetryWins();
            foreach (var root in scene.GetRootGameObjects())
                foreach (var label in root.GetComponentsInChildren<TMP_Text>(true))
                {
                    if (label.name == "CoinAmount_TMP") coins.Add(label);
                    if (label.name == "HeartCountdown") countdowns.Add(label);
                    if (label.name == "HeartAmount_TMP") hearts.Add(label);
                }
            RefreshBalances();
        }

        private void ReleaseSceneBalances(Scene scene)
        {
            coins.RemoveAll(label => !label || label.gameObject.scene == scene);
            hearts.RemoveAll(label => !label || label.gameObject.scene == scene);
            countdowns.RemoveAll(label => !label || label.gameObject.scene == scene);
        }

        private void RefreshBalances()
        {
            string coinText = service.Coins.ToString("N0", CultureInfo.InvariantCulture);
            string heartText = service.Hearts.ToString(CultureInfo.InvariantCulture);
            foreach (var label in coins) if (label) label.text = coinText;
            foreach (var label in hearts) if (label) label.text = heartText;
            RefreshCountdown();
        }

        private void RefreshCountdown()
        {
            if (countdowns.Count == 0) return;
            var seconds = service.SecondsToNextHeart;
            string value = seconds.HasValue ? $"{seconds.Value / 60:00}:{seconds.Value % 60:00}" : "";
            foreach (var label in countdowns)
                if (label && label.text != value) label.text = value;
        }

        private void Update()
        {
            double now = Time.realtimeSinceStartupAsDouble;
            if (now < nextHeartCheck) return;
            nextHeartCheck = now + 1;
            if (service.SecondsToNextHeart == 0 && service.ReconcileHearts() == PlayerResult.SaveFailed)
                nextHeartCheck = now + 5;
            RefreshCountdown();
        }

        private void OnApplicationFocus(bool focused) { if (focused) RefreshOnForeground(); }
        private void OnApplicationPause(bool paused) { if (!paused) RefreshOnForeground(); }
        private void OnApplicationQuit() { RetryWins(); RetryFailures(); RetryTutorials(); }

        private void RefreshOnForeground()
        {
            if (service == null) return;
            service.ReconcileHearts();
            RetryWins();
            RetryFailures();
            RetryTutorials();
        }

        private void OnDestroy()
        {
            if (instance != this) return;
            SceneManager.sceneLoaded -= BindSceneBalances;
            SceneManager.sceneUnloaded -= ReleaseSceneBalances;
            if (service != null) service.Changed -= RefreshBalances;
            instance = null;
        }
    }
}
