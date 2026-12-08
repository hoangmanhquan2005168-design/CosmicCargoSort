using System.Collections.Generic;
using CosmicCargo.Loading;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace CosmicCargo.Audio
{
    /// <summary>Single persistent audio owner; audio never changes puzzle or economy state.</summary>
    public sealed class GameAudio : MonoBehaviour
    {
        [SerializeField, Tooltip("Catalog chứa toàn bộ clip và thông số phát âm thanh.")] private AudioCatalog catalog;
        [SerializeField, Min(2), Tooltip("Số hiệu ứng tối đa có thể phát đồng thời.")] private int voiceCount = 6;
        private const string ResourcePath = "Audio/GameAudio";
        private const string PreferencePrefix = "CosmicCargo.Settings.";
        private static GameAudio instance;
        private readonly Dictionary<AudioCue, float> lastPlayed = new();
        private readonly Dictionary<AudioCue, int> lastVariant = new();
        private readonly System.Random random = new();
        private FmodAudioBackend backend;
        private FmodAudioBackend.Voice music;
        private Voice[] voices;
        private FMODUnity.StudioListener fallbackListener;
        private enum AudioContext { Normal, Paused, Result }
        private AudioContext context;
        internal enum MusicLocation { None, Menu, Gameplay }
        private MusicLocation musicLocation, playingMusicLocation;
        private float duck = 1;
        private float timerMix;
        private float suppressClickUntil;
        private int matchChain;
        private bool victoryFireworksEnabled;
        private float nextVictoryFireworkAt;
        private bool soundEnabled, musicEnabled, suspended;
        private bool pendingMusicSelection;
        private bool resultHandled;
        private bool victoryPresentationActive;

        private sealed class Voice
        {
            public FmodAudioBackend.Voice source;
            public AudioCue cue;
            public AudioBus bus;
            public AudioFamily family;
            public int priority;
            public float started;
            public float gain;
            public bool reduceDuringOrder;
            public bool duckMusic;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => instance = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Bootstrap() => Ensure();

        private static GameAudio Ensure()
        {
            if (!Application.isPlaying) return null;
            if (instance) return instance;
            var prefab = Resources.Load<GameObject>(ResourcePath);
            if (prefab) Instantiate(prefab);
            return instance;
        }

        public static bool Play(AudioCue cue, float pitch = 1) =>
            Ensure() is GameAudio audio && audio.PlayCue(cue, pitch);

        // Event-named entry points. Gameplay/UI code calls these; only this class knows the cue ids.
        public static void PlayItemPickup() => Play(AudioCue.Pickup); // cue is disabled in the catalog
        public static void PlayItemSlide() => Play(AudioCue.Slide);
        public static void PlayItemDrop() => Play(AudioCue.Place);
        public static void PlayItemReject() => Play(AudioCue.Reject);
        public static void PlayMatch() => Play(AudioCue.Match);
        public static void PlayRewardClaim() => Play(AudioCue.Reward);
        public static void PlayStorageWarning() => Play(AudioCue.StorageWarning);
        public static void PlayDelivery() => Play(AudioCue.Delivery); // cue is disabled in the catalog
        public static void PlayOrderComplete() => Play(AudioCue.OrderComplete);
        public static void PlayPopupOpen() => Play(AudioCue.Popup);
        public static void PlayClick() => Play(AudioCue.Click);
        public static void PlaySettingsToggle() => Play(AudioCue.SettingsToggle);
        public static void PlayBoosterUnavailable() => Play(AudioCue.BoosterUnavailable);
        public static void PlayBoosterUnlock() => Play(AudioCue.Booster);
        public static void PlayReelTick() => Play(AudioCue.ReelTick);
        public static void PlayReelStop() => Play(AudioCue.ReelStop);

        public static void PlayBoosterUsed(CosmicCargo.Player.BoosterKind kind)
        {
            if (kind == CosmicCargo.Player.BoosterKind.Undo) Play(AudioCue.Undo);
            else if (kind == CosmicCargo.Player.BoosterKind.ExtraSlot) Play(AudioCue.ExtraSlot);
            else Play(AudioCue.Booster);
        }

        /// <summary>
        /// Phát theo lần nổ sau khoảng nghỉ, cho phép chồng đuôi nhưng không xếp hàng.
        /// </summary>
        public static void PlayVictoryFirework()
        {
            if (Ensure() is GameAudio audio) audio.QueueVictoryFirework();
        }

        public static void StopVictoryFireworks()
        {
            if (!instance) return;
            instance.victoryFireworksEnabled = false;
            if (instance.voices == null) return;
            foreach (var voice in instance.voices)
                if (voice.cue == AudioCue.VictoryFirework) voice.source.Stop();
        }

        public static void BeginVictoryFireworks()
        {
            if (!Ensure()) return;
            // Victory presentation keeps the current BGM alive.  Enter Result
            // context only so the firework cue is allowed; the actual music
            // stop happens when the Win panel is enabled and BeginResult runs.
            instance.context = AudioContext.Result;
            instance.victoryPresentationActive = true;
            instance.timerMix = 0;
            StopVictoryFireworks();
            instance.victoryFireworksEnabled = true;
            instance.nextVictoryFireworkAt = Time.unscaledTime;
            PlayVictoryFirework();
        }

        public static void TimerChanged(int previousSecond, int currentSecond)
        {
            if (previousSecond == currentSecond || !Ensure()) return;
            if (instance.catalog.ShouldWarnTimer(previousSecond, currentSecond))
                instance.PlayCue(AudioCue.Alert, 1);
        }

        public static void SetPreferences(bool sound, bool music)
        {
            if (instance) instance.ApplyPreferences(sound, music);
        }

        public static void NewRun()
        {
            if (Ensure()) instance.ResetRunAudio();
        }

        public static void SetPaused(bool paused)
        {
            if (!instance || instance.context == AudioContext.Result) return;
            instance.context = paused ? AudioContext.Paused : AudioContext.Normal;
            if (paused) instance.StopVoices(true);
            if (instance.musicLocation == MusicLocation.Gameplay)
            {
                instance.music?.Pause(paused || instance.suspended);
                if (!paused) instance.RefreshMusicSelection();
            }
        }

        public static void BeginResult()
        {
            if (!Application.isPlaying || !Ensure() || instance.resultHandled) return;
            instance.resultHandled = true;
            instance.victoryPresentationActive = false;
            instance.context = AudioContext.Result;
            instance.StopVoices(false);
            instance.timerMix = 0;
            instance.RefreshMusicSelection();
        }

        internal static MusicLocation MusicLocationForScene(string sceneName, bool loadingOverlay)
        {
            if (loadingOverlay) return MusicLocation.None;
            if (sceneName == "SceneMain") return MusicLocation.Gameplay;
            return sceneName == "Home" || sceneName == "Shop" || sceneName == "Achievements"
                ? MusicLocation.Menu : MusicLocation.None;
        }

        public static void BindButtons(GameObject root)
        {
            if (!root || !Application.isPlaying) return;
            foreach (var button in root.GetComponentsInChildren<Button>(true))
                if (!button.GetComponent<AudioButtonFeedback>())
                    button.gameObject.AddComponent<AudioButtonFeedback>();
        }

        private void OnEnable()
        {
            if (!Application.isPlaying) return;
            if (instance && instance != this) { Destroy(gameObject); return; }
            if (!catalog) { Destroy(gameObject); return; }
            if (backend != null) return;
            instance = this;
            DontDestroyOnLoad(gameObject);
            backend = new FmodAudioBackend();
            music = new FmodAudioBackend.Voice(backend);
            voices = new Voice[voiceCount];
            for (int i = 0; i < voices.Length; i++)
                voices[i] = new Voice { source = new FmodAudioBackend.Voice(backend) };
            ApplyPreferences(PlayerPrefs.GetInt(PreferencePrefix + "Sound", 1) != 0,
                PlayerPrefs.GetInt(PreferencePrefix + "Music", 1) != 0);
            SceneManager.sceneLoaded += SceneLoaded;
            SceneManager.activeSceneChanged += ActiveSceneChanged;
            SceneManager.sceneUnloaded += SceneUnloaded;
            // Start is not called again after an Editor script/domain reload. Re-evaluate
            // music on the next frame, once all scene components have re-enabled.
            pendingMusicSelection = true;
        }

        private void Start()
        {
            var scene = SceneManager.GetActiveScene();
            foreach (var root in scene.GetRootGameObjects()) BindButtons(root);
            EnsureListener();
            SelectMusic(scene);
        }

        private void SceneLoaded(Scene scene, LoadSceneMode mode)
        {
            foreach (var root in scene.GetRootGameObjects()) BindButtons(root);
            EnsureListener();
            if (mode == LoadSceneMode.Single)
            {
                ResetRunAudio();
                SelectMusic(scene);
            }
            else if (scene.path == LoadingStartup.ScenePath)
                SelectMusic(SceneManager.GetActiveScene());
        }

        private void SceneUnloaded(Scene scene)
        {
            EnsureListener();
            if (scene.path == LoadingStartup.ScenePath) SelectMusic(SceneManager.GetActiveScene());
        }

        private void ResetRunAudio()
        {
            StopVoices(false);
            lastPlayed.Clear();
            matchChain = 0;
            victoryFireworksEnabled = false;
            context = AudioContext.Normal;
            duck = 1;
            timerMix = 0;
            suppressClickUntil = 0;
            resultHandled = false;
            victoryPresentationActive = false;
        }

        private void ActiveSceneChanged(Scene before, Scene after) => SelectMusic(after);

        private void EnsureListener()
        {
            if (!fallbackListener) fallbackListener = GetComponent<FMODUnity.StudioListener>();
            if (fallbackListener) fallbackListener.enabled = false;
            foreach (var listener in FindObjectsByType<FMODUnity.StudioListener>(FindObjectsSortMode.None))
                if (listener != fallbackListener && listener.isActiveAndEnabled) return;
            if (!fallbackListener) fallbackListener = gameObject.AddComponent<FMODUnity.StudioListener>();
            fallbackListener.enabled = true;
        }

        private void SelectMusic(Scene scene)
        {
            // Startup activates Home before retiring the visible Loading overlay.
            musicLocation = MusicLocationForScene(scene.name, SceneManager.GetSceneByPath(LoadingStartup.ScenePath).isLoaded);
            RefreshMusicSelection();
        }

        private bool IsGameplayMusic => musicLocation == MusicLocation.Gameplay;
        private float BaseMusicGain => catalog.musicGain * (IsGameplayMusic ? catalog.gameplayMusicGain : catalog.homeMusicGain);

        private void RefreshMusicSelection()
        {
            if (backend == null || music == null) return;
            bool shouldPlay = musicEnabled && musicLocation != MusicLocation.None &&
                (!(IsGameplayMusic && context == AudioContext.Result) || victoryPresentationActive);
            if (!shouldPlay || playingMusicLocation != musicLocation)
            {
                music.Stop();
                playingMusicLocation = MusicLocation.None;
            }
            if (!shouldPlay || suspended || IsGameplayMusic && context == AudioContext.Paused ||
                music.IsPlaying || !backend.Prepare(soundEnabled, musicEnabled)) return;
            var path = IsGameplayMusic ? FmodAudioBackend.GameplayPath : FmodAudioBackend.HomePath;
            var reference = IsGameplayMusic ? catalog.gameplayEvent : catalog.homeEvent;
            float startGain = IsGameplayMusic ? BaseMusicGain : 0f;
            if (backend.Start(music, path, reference, startGain, 1f)) playingMusicLocation = musicLocation;
        }

        private void ApplyPreferences(bool sound, bool musicOn)
        {
            soundEnabled = sound;
            if (!sound) { StopVoices(false); timerMix = 0; }
            musicEnabled = musicOn;
            if (backend.Prepare(soundEnabled, musicEnabled)) backend.SetPreferences(soundEnabled, musicEnabled);
            RefreshMusicSelection();
        }

        private void StopVoices(bool gameplayOnly)
        {
            if (voices == null) return;
            foreach (var voice in voices)
                if (!gameplayOnly || voice.bus == AudioBus.Gameplay) voice.source.Stop();
        }

        private bool PlayCue(AudioCue id, float pitch)
        {
            var cue = catalog.FindCue(id);
            if (!soundEnabled || suspended || cue == null || !cue.enabled || cue.gain <= 0 ||
                cue.fmodVariants == null || cue.fmodVariants.Length == 0 ||
                context != AudioContext.Normal && cue.bus == AudioBus.Gameplay) return false;
            if (!backend.Prepare(soundEnabled, musicEnabled)) return false;
            float now = Time.unscaledTime;
            if (id == AudioCue.Click && (now < suppressClickUntil || IsPlayingFamily(AudioFamily.ResultSequence))) return false;
            if (context == AudioContext.Result && cue.exclusiveFamily == AudioFamily.RewardSequence &&
                IsPlayingFamily(AudioFamily.ResultSequence)) return false;
            if (cue.skipDuringOrder && IsPlaying(AudioCue.OrderComplete)) return false;
            if (lastPlayed.TryGetValue(id, out float last) && now - last < cue.minimumInterval) return false;
            int sameCueCount = 0;
            Voice familyVoice = null;
            foreach (var voice in voices)
            {
                if (!voice.source.IsPlaying) continue;
                if (voice.cue == id) sameCueCount++;
                if (cue.exclusiveFamily == AudioFamily.None || voice.family != cue.exclusiveFamily) continue;
                // Keep a single, meaningful sound in each family. A match can replace
                // the pickup/drop that caused it, while a later pickup cannot cover a match.
                if (cue.priority <= voice.priority) return false;
                familyVoice = voice;
            }
            int maximum = Mathf.Clamp(cue.maxSimultaneous, 1, 3);
            if (sameCueCount >= maximum) return false;
            Voice selected = familyVoice ?? FindAvailableVoice(cue.priority);
            if (selected == null) return false;
            int variant = ChooseVariant(cue);
            if (variant < 0) return false;
            if (id == AudioCue.Match)
            {
                matchChain = lastPlayed.TryGetValue(id, out float previousMatch) && now - previousMatch < catalog.matchChainWindow
                    ? Mathf.Min(matchChain + 1, catalog.matchChainMaxStep) : 0;
                pitch *= Mathf.Pow(2, matchChain * catalog.matchChainSemitones / 12f);
            }
            float gain = FeedbackVolume(id, cue.gain, cue.reduceDuringOrder,
                IsPlaying(AudioCue.OrderComplete),
                cue.bus != AudioBus.Gameplay ? 0f : IsPlaying(AudioCue.Alert) ? 1f : timerMix);
            float finalPitch = Mathf.Clamp(cue.basePitch * pitch * (1 + ((float)random.NextDouble() * 2 - 1) *
                cue.pitchVariation), .65f, 1.65f);
            var reference = cue.fmodVariants[variant];
            if (!backend.Start(selected.source, FmodAudioBackend.PathFor(id, cue.bus, variant), reference, gain, finalPitch)) return false;
            lastVariant[id] = variant;
            lastPlayed[id] = now;
            selected.gain = cue.gain;
            selected.cue = id;
            selected.reduceDuringOrder = cue.reduceDuringOrder;
            selected.duckMusic = cue.duckMusic;
            selected.bus = cue.bus;
            selected.family = cue.exclusiveFamily;
            selected.priority = cue.priority;
            selected.started = now;
            if (cue.suppressClick)
            {
                suppressClickUntil = now + catalog.suppressClickSeconds;
                foreach (var voice in voices)
                    if (voice.cue == AudioCue.Click && voice.source.IsPlaying && now - voice.started < catalog.cancelRecentClickSeconds)
                        voice.source.Stop();
            }
            return true;
        }

        private void QueueVictoryFirework()
        {
            if (!victoryFireworksEnabled || !soundEnabled || suspended || context != AudioContext.Result) return;
            if (Time.unscaledTime < nextVictoryFireworkAt) return;
            if (!PlayCue(AudioCue.VictoryFirework, 1)) return;
            nextVictoryFireworkAt = Time.unscaledTime + .4f + (float)random.NextDouble() * .3f;
        }

        private Voice FindAvailableVoice(int priority)
        {
            Voice selected = null;
            foreach (var voice in voices)
            {
                if (!voice.source.IsPlaying) return voice;
                if (voice.priority < priority &&
                    (selected == null || voice.priority < selected.priority ||
                     voice.priority == selected.priority && voice.started < selected.started))
                    selected = voice;
            }
            return selected;
        }

        private int ChooseVariant(AudioCatalog.Cue cue)
        {
            int start = random.Next(cue.fmodVariants.Length);
            bool hadPrevious = lastVariant.TryGetValue(cue.id, out int previous);
            int index = -1;
            for (int offset = 0; offset < cue.fmodVariants.Length; offset++)
            {
                int candidate = (start + offset) % cue.fmodVariants.Length;
                if (cue.fmodVariants[candidate].IsNull) continue;
                index = candidate;
                if (!hadPrevious || candidate != previous) break;
            }
            return index;
        }

        private bool IsPlaying(AudioCue id)
        {
            foreach (var voice in voices)
                if (voice.cue == id && voice.source.IsPlaying) return true;
            return false;
        }

        private bool IsPlayingFamily(AudioFamily family)
        {
            foreach (var voice in voices)
                if (voice.family == family && voice.source.IsPlaying) return true;
            return false;
        }

        private float FeedbackVolume(AudioCue id, float gain, bool reduceDuringOrder, bool orderChime, float alertBlend)
        {
            float order = reduceDuringOrder && orderChime ? catalog.orderFeedbackGain : 1f;
            // Use the stronger attenuation when these events coincide, preserving match feedback.
            return gain * Mathf.Min(order, Mathf.Lerp(1, catalog.TimerOverlapGain(id), alertBlend));
        }

        private void Update()
        {
            if (backend == null || voices == null) return;
            if (pendingMusicSelection)
            {
                pendingMusicSelection = false;
                EnsureListener();
                SelectMusic(SceneManager.GetActiveScene());
            }
            if (suspended) return;
            RefreshMusicSelection();
            float dt = Time.unscaledDeltaTime;
            bool timerWarning = IsPlaying(AudioCue.Alert);
            float timerFade = timerWarning ? catalog.timerAttackSeconds : catalog.timerReleaseSeconds;
            timerMix = Mathf.MoveTowards(timerMix, timerWarning ? 1 : 0, dt / Mathf.Max(.01f, timerFade));
            bool orderChime = IsPlaying(AudioCue.OrderComplete);
            bool duckMusic = false;
            foreach (var voice in voices)
            {
                // Poll all voices, even UI/reward, to release completed FMOD handles.
                if (!voice.source.IsPlaying) continue;
                duckMusic |= voice.duckMusic;
                if (voice.bus != AudioBus.Gameplay) continue;
                float targetGain = FeedbackVolume(voice.cue, voice.gain, voice.reduceDuringOrder, orderChime, timerMix);
                 float voiceFade = timerWarning ? catalog.timerAttackSeconds : catalog.orderFeedbackFadeSeconds;
                 voice.source.SetVolume(Mathf.MoveTowards(voice.source.Volume, targetGain, dt / Mathf.Max(.01f, voiceFade)));
            }
            duck = Mathf.MoveTowards(duck, duckMusic ? catalog.rewardMusicGain : 1,
                dt / Mathf.Max(.01f, catalog.musicDuckFadeSeconds));
            if (!music.HasInstance) return;
            float gain = BaseMusicGain;
            float fade = IsGameplayMusic ? timerFade : catalog.musicVolumeFadeSeconds;
            float timerDuck = IsGameplayMusic ? Mathf.Lerp(1, catalog.timerMusicGain, timerMix) : 1f;
            float fadeStep = Mathf.Max(gain, .01f) * dt / Mathf.Max(.01f, fade);
            music.SetVolume(Mathf.MoveTowards(music.Volume, gain * Mathf.Min(timerDuck, duck), fadeStep));
        }

        private void OnApplicationPause(bool paused)
        {
            if (backend == null || music == null) return;
            suspended = paused;
            if (paused)
            {
                StopVoices(false);
                timerMix = 0;
                music.Pause(true);
            }
            else
            {
                music.Pause(IsGameplayMusic && context == AudioContext.Paused);
                RefreshMusicSelection();
            }
        }

        private void OnDisable() => Shutdown();

        private void OnDestroy() => Shutdown();

        private void Shutdown()
        {
            if (instance != this) return;
            StopVoices(false);
            music?.Stop();
            backend?.Dispose();
            if (fallbackListener) fallbackListener.enabled = false;
            SceneManager.sceneLoaded -= SceneLoaded;
            SceneManager.activeSceneChanged -= ActiveSceneChanged;
            SceneManager.sceneUnloaded -= SceneUnloaded;
            music = null;
            backend = null;
            voices = null;
            instance = null;
        }
    }
}
