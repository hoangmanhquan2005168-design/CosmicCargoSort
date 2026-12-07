using System;
using System.Collections.Generic;
using FMODUnity;
using UnityEngine;

namespace CosmicCargo.Audio
{
    /// <summary>FMOD transport for the existing GameAudio policy owner; owns every event handle it starts.</summary>
    internal sealed class FmodAudioBackend
    {
        internal const string HomePath = "event:/BGM-Home";
        internal const string GameplayPath = "event:/BGM-Gameplay";
        private static readonly string[] Banks = { "Master", "Music", "UI", "Gameplay", "Rewards" };
        private readonly Dictionary<string, FMOD.Studio.EventDescription> descriptions = new();
        private readonly HashSet<string> warned = new();
        private readonly List<FMOD.Studio.Bank> preloadedSfx = new();
        private FMOD.Studio.VCA musicVca, sfxVca;
        private float nextPrepare;
        private bool ready;

        internal static string PathFor(AudioCue cue, AudioBus bus, int variant) =>
            $"event:/{bus}/{cue}_{variant + 1}";

        internal bool Prepare(bool sound, bool music)
        {
            if (ready && RuntimeManager.IsInitialized) return true;
            if (Time.unscaledTime < nextPrepare) return false;
            nextPrepare = Time.unscaledTime + .5f;
            try
            {
                if (!RuntimeManager.HaveAllBanksLoaded) return false;
                foreach (var bank in Banks)
                    if (!RuntimeManager.HasBankLoaded(bank)) { WarnOnce("Bank chưa tải: " + bank); return false; }
                var system = RuntimeManager.StudioSystem;
                if (!Check(system.getVCA("vca:/Music", out musicVca), "Music VCA") ||
                    !Check(system.getVCA("vca:/SFX", out sfxVca), "SFX VCA")) return false;
                if (!SetPreferences(sound, music)) return false;
                // Short cues are kept ready to avoid first-tap latency. Never preload the music bank.
                foreach (var bankName in new[] { "UI", "Gameplay", "Rewards" })
                    if (Check(system.getBank("bank:/" + bankName, out var bank), "Resolve bank " + bankName) &&
                        Check(bank.loadSampleData(), "Preload " + bankName)) preloadedSfx.Add(bank);
                ready = true;
                return true;
            }
            catch (Exception e) { WarnOnce("FMOD initialization: " + e.GetType().Name + ": " + e.Message); return false; }
        }

        internal void Dispose()
        {
            if (RuntimeManager.IsInitialized)
                foreach (var bank in preloadedSfx)
                    if (bank.isValid()) Check(bank.unloadSampleData(), "Release sample preload");
            preloadedSfx.Clear();
            descriptions.Clear();
            ready = false;
        }

        internal bool SetPreferences(bool sound, bool music)
        {
            if (!musicVca.isValid() || !sfxVca.isValid()) return false;
            bool a = Check(musicVca.setVolume(music ? 1f : 0f), "Music preference");
            bool b = Check(sfxVca.setVolume(sound ? 1f : 0f), "SFX preference");
            return a && b;
        }

        internal bool Start(Voice voice, string path, EventReference reference, float gain, float pitch)
        {
            if (!ready) return false;
            try
            {
                string key = reference.Guid.IsNull ? path : reference.Guid.ToString();
                if (!descriptions.TryGetValue(key, out var description) || !description.isValid())
                {
                    var system = RuntimeManager.StudioSystem;
                    var result = reference.Guid.IsNull ? system.getEvent(path, out description) : system.getEventByID(reference.Guid, out description);
                    if (!Check(result, "Resolve " + path) || !description.isValid()) return false;
                    descriptions[key] = description;
                }
                return voice.Start(description, gain, pitch);
            }
            catch (Exception e) { WarnOnce("Play " + path + ": " + e.Message); return false; }
        }

        private void WarnOnce(string message)
        {
            if (warned.Add(message)) Debug.LogWarning("[GameAudio/FMOD] " + message);
        }

        private bool Check(FMOD.RESULT result, string operation)
        {
            if (result == FMOD.RESULT.OK) return true;
            WarnOnce(operation + " failed: " + result);
            return false;
        }

        internal sealed class Voice
        {
            private readonly FmodAudioBackend owner;
            private FMOD.Studio.EventInstance instance;
            internal float Volume { get; private set; }
            internal float Pitch { get; private set; } = 1;
            internal bool HasInstance => instance.isValid();

            internal Voice(FmodAudioBackend owner) => this.owner = owner;

            internal bool IsPlaying
            {
                get
                {
                    if (!HasInstance) return false;
                    if (instance.getPlaybackState(out var state) == FMOD.RESULT.OK && state != FMOD.Studio.PLAYBACK_STATE.STOPPED) return true;
                    Release();
                    return false;
                }
            }

            internal bool Start(FMOD.Studio.EventDescription description, float gain, float pitch)
            {
                Stop();
                if (!owner.Check(description.createInstance(out instance), "Create instance") || !HasInstance) return false;
                Volume = gain;
                Pitch = pitch;
                if (!owner.Check(instance.setVolume(gain), "Set volume") ||
                    !owner.Check(instance.setPitch(pitch), "Set pitch") ||
                    !owner.Check(instance.start(), "Start event")) { Stop(); return false; }
                return true;
            }

            internal void SetVolume(float volume)
            {
                if (!HasInstance || Mathf.Approximately(Volume, volume)) return;
                if (owner.Check(instance.setVolume(volume), "Update gain")) Volume = volume;
            }

            internal void Pause(bool paused)
            {
                if (HasInstance) owner.Check(instance.setPaused(paused), "Pause event");
            }

            internal void Stop()
            {
                if (HasInstance) owner.Check(instance.stop(FMOD.Studio.STOP_MODE.IMMEDIATE), "Stop event");
                Release();
            }

            private void Release()
            {
                if (HasInstance) owner.Check(instance.release(), "Release event");
                instance.clearHandle();
                Volume = 0;
            }
        }
    }
}
