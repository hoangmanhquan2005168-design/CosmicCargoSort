using System;
using CosmicCargo.Popups;
using UnityEngine;

namespace CosmicCargo.Player
{
    public enum DailyRewardKind { Coins, Booster }

    [Serializable]
    public struct DailyRewardItem
    {
        public DailyRewardKind kind;
        public BoosterKind booster;
        [Min(1)] public int amount;
        public Sprite icon;

        public string Label => kind == DailyRewardKind.Coins ? "Coins" : BoosterEconomy.Name(booster);
        internal bool IsValid => amount > 0 && (kind == DailyRewardKind.Coins ||
            (kind == DailyRewardKind.Booster && BoosterEconomy.IsValid(booster)));
    }

    [CreateAssetMenu(menuName = "Cosmic Cargo/Daily Reward Configuration")]
    public sealed class DailyRewardConfig : ScriptableObject
    {
        public const int Days = 7;
        internal const long SecondsPerDay = 86400;
        internal const long MaxUtcDay = 253402300799L / SecondsPerDay;

        public bool available = true;
        [Min(0)] public int minimumClearedLevel;
        [Range(0, 23)] public int utcRolloverHour;
        [Tooltip("-1 preserves progress across any gap. Otherwise restart after more than this many missed days.")]
        [Min(-1)] public int maximumMissedDays = -1;
        public bool repeatCycle = true;
        public DailyRewardItem[] schedule = new DailyRewardItem[Days];
        public PopupHost popupHost;
        public Sprite entryIcon, lockIcon, checkIcon, titleArtwork;

        internal bool IsValid => minimumClearedLevel >= 0 && utcRolloverHour >= 0 && utcRolloverHour < 24 &&
            maximumMissedDays >= -1 && schedule?.Length == Days && Array.TrueForAll(schedule, item => item.IsValid);
    }
}
