using System;
using UnityEngine;
using UnityEngine.Audio;

namespace CosmicCargo.Audio
{
    // Giữ nguyên thứ tự: AudioCatalog.asset lưu cue theo số. Star không còn dùng (game đã bỏ sao).
    public enum AudioCue
    {
        Click, Popup, Pickup, Place, Reject, Match, Delivery, OrderComplete,
        Booster, Alert, Star, Win, Fail, Crack, ReelTick, Reward,
        Undo, ExtraSlot, StorageWarning, FailChestLand, FailHeartBreak, ReelStop, BoosterUnavailable, SettingsToggle,
        Slide, VictoryFirework
    }

    public enum AudioBus { UI, Gameplay, Rewards }
    public enum AudioFamily { None, Booster, Warning, GameplayAction, Interface, RewardSequence, ResultSequence }

    [CreateAssetMenu(menuName = "Cosmic Cargo/Audio Catalog")]
    public sealed class AudioCatalog : ScriptableObject
    {
        [Serializable]
        public sealed class Cue
        {
            public AudioCue id;
            public AudioBus bus;
            public AudioFamily exclusiveFamily;
            public bool enabled = true;
            public AudioClip[] variants;
            [Tooltip("FMOD events tương ứng 1:1 với các clip nguồn (chỉ dùng clip nguồn để đối chiếu/rollback).")]
            public FMODUnity.EventReference[] fmodVariants;
            [Range(0, 1)] public float gain = .4f;
            [Range(.65f, 1.65f)] public float basePitch = 1;
            [Range(0, .2f)] public float pitchVariation = .035f;
            [Min(0)] public float minimumInterval = .08f;
            [Range(0, 10)] public int priority = 3;
            [Range(1, 3)] public int maxSimultaneous = 1;
            public bool reduceDuringOrder;
            public bool skipDuringOrder;
            public bool suppressClick;
            public bool duckMusic;
        }

        public AudioMixer mixer;
        public AudioMixerGroup musicGroup;
        public AudioMixerGroup uiGroup;
        public AudioMixerGroup gameplayGroup;
        public AudioMixerGroup rewardsGroup;
        public AudioClip homeMusic;
        public FMODUnity.EventReference homeEvent;
        public AudioClip gameplayMusic;
        public FMODUnity.EventReference gameplayEvent;
        [Range(0, 1)] public float musicGain = .26f;
        [Range(0, 1)] public float homeMusicGain = 1;
        [Range(0, 1)] public float gameplayMusicGain = .45f;
        [HideInInspector, Range(0, 1)] public float pauseMusicGain = .45f;
        [HideInInspector, Range(0, 1)] public float resultMusicGain = .36f;
        [Range(0, 1)] public float rewardMusicGain = .52f;
        [Min(.01f)] public float musicDuckFadeSeconds = .42f;
        [Range(0, 1)] public float orderFeedbackGain = .45f;
        [Min(.01f)] public float orderFeedbackFadeSeconds = .125f;
        [Range(0, 1)] public float timerFeedbackGain = .28f;
        [Range(0, 1)] public float timerMatchGain = .56f;
        [Range(0, 1)] public float timerMusicGain = .34f;
        [Min(.01f)] public float timerAttackSeconds = .06f;
        [Min(.01f)] public float timerReleaseSeconds = .26f;
        [HideInInspector, Min(.1f)] public float crossfadeSeconds = .8f;
        [Min(.01f)] public float musicVolumeFadeSeconds = 1.1f;
        [Min(0)] public float suppressClickSeconds = .065f;
        [Min(0)] public float cancelRecentClickSeconds = .035f;
        [Min(0)] public float matchChainWindow = 1.4f;
        [Range(0, 5)] public int matchChainMaxStep = 2;
        [Range(0, 3)] public float matchChainSemitones = 1;
        public int[] timerWarningSeconds = { 10, 3 };
        public Cue[] cues;

        public AudioMixerGroup Group(AudioBus bus) =>
            bus == AudioBus.UI ? uiGroup : bus == AudioBus.Rewards ? rewardsGroup : gameplayGroup;

        public Cue FindCue(AudioCue id)
        {
            if (cues == null) return null;
            foreach (var cue in cues)
                if (cue != null && cue.id == id) return cue;
            return null;
        }

        public float TimerOverlapGain(AudioCue cue) =>
            cue == AudioCue.Alert ? 1f : cue == AudioCue.Match ? timerMatchGain : timerFeedbackGain;

        public bool ShouldWarnTimer(int previousSecond, int currentSecond)
        {
            if (currentSecond <= 0 || currentSecond >= previousSecond || timerWarningSeconds == null) return false;
            foreach (int warning in timerWarningSeconds)
                if (warning > 0 && previousSecond > warning && currentSecond <= warning) return true;
            return false;
        }
    }
}
