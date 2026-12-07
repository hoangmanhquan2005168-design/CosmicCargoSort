using System;
using UnityEngine;
using CosmicCargo.Audio;

namespace CosmicCargo.Home
{
    /// <summary>Persists player settings and forwards audio preferences to the shared audio system.</summary>
    public sealed class CosmicPreferences : MonoBehaviour
    {
        public const string Prefix = "CosmicCargo.Settings.";
        private static CosmicPreferences instance;
        public static CosmicPreferences Instance
        {
            get
            {
                if (instance == null)
                {
                    instance = FindFirstObjectByType<CosmicPreferences>();
                    if (instance == null)
                        instance = new GameObject("CosmicPreferences").AddComponent<CosmicPreferences>();
                }
                return instance;
            }
        }

        public bool Sound { get; private set; }
        public bool Music { get; private set; }
        public bool Vibration { get; private set; }
        public string Language { get; private set; }
        public event Action Changed;

        private void Awake()
        {
            if (instance != null && instance != this) { Destroy(gameObject); return; }
            instance = this;
            DontDestroyOnLoad(gameObject);
            Reload();
        }

        public void Reload()
        {
            Sound = PlayerPrefs.GetInt(Prefix + "Sound", 1) != 0;
            Music = PlayerPrefs.GetInt(Prefix + "Music", 1) != 0;
            Vibration = PlayerPrefs.GetInt(Prefix + "Vibration", 1) != 0;
            Language = PlayerPrefs.GetString(Prefix + "Language", "vi") == "en" ? "en" : "vi";
            ApplyAudio();
            Changed?.Invoke();
        }

        private void Save()
        {
            PlayerPrefs.SetInt(Prefix + "Sound", Sound ? 1 : 0);
            PlayerPrefs.SetInt(Prefix + "Music", Music ? 1 : 0);
            PlayerPrefs.SetInt(Prefix + "Vibration", Vibration ? 1 : 0);
            PlayerPrefs.SetString(Prefix + "Language", Language);
            PlayerPrefs.Save();
            ApplyAudio();
            Changed?.Invoke();
        }

        private void ApplyAudio()
        {
            GameAudio.SetPreferences(Sound, Music);
        }

        public void SetSound(bool value) { Sound = value; Save(); }
        public void SetMusic(bool value) { Music = value; Save(); }
        public void SetVibration(bool value) { Vibration = value; Save(); }
        public void SetLanguage(string value) { Language = value == "vi" ? "vi" : "en"; Save(); }
        public bool PulseImportant()
        {
            if (!Vibration) return false;
#if !UNITY_EDITOR && (UNITY_ANDROID || UNITY_IOS)
            try { Handheld.Vibrate(); return true; }
            catch (Exception) { return false; }
#else
            return false;
#endif
        }

        private void OnDestroy() { if (instance == this) instance = null; }
        private void OnApplicationPause(bool paused) { if (paused) PlayerPrefs.Save(); }
    }
}
