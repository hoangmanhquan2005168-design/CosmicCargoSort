using UnityEngine;

namespace CosmicCargo.Player
{
    [CreateAssetMenu(menuName = "Cosmic Cargo/Level Chest")]
    public sealed class LevelChestConfig : ScriptableObject
    {
        [SerializeField, Min(0), Tooltip("Zero leaves the unlock target unconfigured.")]
        private int requiredFirstClears;
        [SerializeField, Min(0), Tooltip("Zero disables claiming until the coin reward is approved.")]
        private int rewardCoins;
        public Sprite coinIcon, undoIcon, shuffleIcon, extraSlotIcon;

        public ChestMilestone[] milestones = {
            new ChestMilestone(5, 0, 1, 0, 0), new ChestMilestone(10, 50, 0, 0, 0),
            new ChestMilestone(15, 0, 0, 0, 1), new ChestMilestone(20, 50, 0, 0, 0),
            new ChestMilestone(25, 0, 0, 1, 0), new ChestMilestone(30, 50, 0, 0, 0),
            new ChestMilestone(35, 0, 1, 0, 0), new ChestMilestone(40, 50, 0, 0, 0),
            new ChestMilestone(45, 0, 0, 0, 1), new ChestMilestone(50, 100, 0, 1, 0)
        };

        public int Target => milestones?.Length > 0 ? milestones[0].clears : requiredFirstClears;
        public int RewardCoins => rewardCoins;
    }

    [System.Serializable]
    public struct ChestMilestone
    {
        public int clears, coins, undo, shuffle, extraSlot;
        public ChestMilestone(int clears, int coins, int undo, int shuffle, int extraSlot)
        { this.clears = clears; this.coins = coins; this.undo = undo; this.shuffle = shuffle; this.extraSlot = extraSlot; }
        internal bool IsValid => clears >= 5 && clears <= 50 && clears % 5 == 0 && coins >= 0 &&
            undo >= 0 && shuffle >= 0 && extraSlot >= 0 && ((long)coins + undo + shuffle + extraSlot > 0);
        internal string Label => coins > 0 ? $"{coins} Coin" + (shuffle > 0 ? " + 1 Shuffle" : "") :
            undo > 0 ? $"{undo} Undo" : extraSlot > 0 ? $"{extraSlot} Extra Slot" : $"{shuffle} Shuffle";
    }

    internal readonly struct LevelChestState
    {
        internal readonly int Progress, Target, Reward;
        internal readonly bool Opened;
        internal readonly string RewardLabel;
        internal readonly Sprite RewardIcon;
        private readonly bool hasReward;

        internal LevelChestState(int progress, int target, int reward, bool opened, string label = null, bool hasReward = false, Sprite icon = null)
        {
            Progress = target > 0 ? Mathf.Min(progress, target) : progress;
            Target = target;
            Reward = reward;
            Opened = opened;
            RewardLabel = label;
            RewardIcon = icon;
            this.hasReward = hasReward || reward > 0;
        }

        internal bool Full => Target > 0 && Progress >= Target;
        internal bool CanOpen => Full && hasReward && !Opened;
        internal float Fraction => Target > 0 ? (float)Progress / Target : 0;
        internal string Caption => Opened ? "Opened" : Target > 0 ? $"{Progress} / {Target}" :
            Progress == 1 ? "1 win" : $"{Progress} wins";
    }

    public sealed partial class PlayerService
    {
        private const string LevelChestReceipt = "level-chest:v1";

        internal LevelChestState GetLevelChest(LevelChestConfig config)
        {
            int count = 0;
            foreach (var level in state.levels)
                if (catalog.HasContent(level.levelId)) count++;
            if (!config || config.milestones == null) return default;
            foreach (var reward in config.milestones)
            {
                if (!reward.IsValid) return default;
                if (state.chestMilestones.Contains(reward.clears)) continue;
                // No future reward is claimable until its milestone has production content.
                return new LevelChestState(count, reward.clears, reward.coins, false, reward.Label,
                    catalog.HasContent(reward.clears), reward.coins > 0 ? config.coinIcon :
                    reward.undo > 0 ? config.undoIcon : reward.extraSlot > 0 ? config.extraSlotIcon : config.shuffleIcon);
            }
            return new LevelChestState(count, config.milestones.Length > 0 ? config.milestones[config.milestones.Length - 1].clears : 0,
                0, true);
        }

        internal PlayerResult OpenLevelChest(LevelChestConfig config, int expectedMilestone = 0)
        {
            var chest = GetLevelChest(config);
            if (expectedMilestone > 0 && state.chestMilestones.Contains(expectedMilestone)) return PlayerResult.Duplicate;
            if (expectedMilestone > 0 && chest.Target != expectedMilestone) return PlayerResult.Conflict;
            if (chest.Opened) return PlayerResult.Duplicate;
            if (!chest.CanOpen) return PlayerResult.Ineligible;
            var reward = System.Array.Find(config.milestones, x => x.clears == chest.Target);
            var next = state.Copy();
            int[] amounts = { reward.undo, reward.shuffle, reward.extraSlot };
            if ((long)next.coins + reward.coins > int.MaxValue) return PlayerResult.Invalid;
            for (int i = 0; i < amounts.Length; i++)
            {
                if ((long)next.boosters[i] + amounts[i] > int.MaxValue) return PlayerResult.Invalid;
                next.boosters[i] += amounts[i];
            }
            if (reward.coins > 0) ApplyCoins(next, RewardSource.ApprovedGrant, "level-chest:v3:" + reward.clears, reward.coins);
            next.chestMilestones.Add(reward.clears);
            return Commit(next);
        }

        internal int GetLevelCoinAwards(int levelId)
        {
            string id = levelId.ToString(System.Globalization.CultureInfo.InvariantCulture);
            int total = 0;
            foreach (var claim in state.claims)
                if ((claim.source == RewardSource.LevelCompletion || claim.source == RewardSource.LevelWinBonus) && claim.id == id)
                    total += claim.delta;
            return total;
        }
    }
}
