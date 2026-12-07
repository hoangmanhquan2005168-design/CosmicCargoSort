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

        public int Target => requiredFirstClears;
        public int RewardCoins => rewardCoins;
    }

    internal readonly struct LevelChestState
    {
        internal readonly int Progress, Target, Reward;
        internal readonly bool Opened;

        internal LevelChestState(int progress, int target, int reward, bool opened)
        {
            Progress = target > 0 ? Mathf.Min(progress, target) : progress;
            Target = target;
            Reward = reward;
            Opened = opened;
        }

        internal bool Full => Target > 0 && Progress >= Target;
        internal bool CanOpen => Full && Reward > 0 && !Opened;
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
            int paid = state.claims.Find(claim => claim.source == RewardSource.ApprovedGrant && claim.id == LevelChestReceipt).delta;
            return new LevelChestState(count, config ? config.Target : 0,
                paid > 0 ? paid : config ? config.RewardCoins : 0, paid > 0);
        }

        internal PlayerResult OpenLevelChest(LevelChestConfig config)
        {
            var chest = GetLevelChest(config);
            if (chest.Opened) return PlayerResult.Duplicate;
            if (!chest.CanOpen) return PlayerResult.Ineligible;
            return TransactCoins(RewardSource.ApprovedGrant, LevelChestReceipt, chest.Reward);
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
