using System.Globalization;

namespace CosmicCargo.Player
{
    public enum DailyRewardStatus { Unavailable, Available, ClaimedToday, CycleComplete, ClockBehind }

    public readonly struct DailyRewardState
    {
        public readonly DailyRewardStatus Status;
        public readonly long Day;
        public readonly int Collected;

        internal DailyRewardState(DailyRewardStatus status, long day, int collected)
        {
            Status = status;
            Day = day;
            Collected = collected;
        }

        public bool CanClaim => Status == DailyRewardStatus.Available;
    }

    public sealed partial class PlayerService
    {
        public DailyRewardState GetDailyReward(DailyRewardConfig config)
        {
            int collected = state.dailyClaims;
            if (!config || !config.available || !config.IsValid || !CanWrite ||
                (config.minimumClearedLevel > 0 && !state.levels.Exists(level => level.levelId >= config.minimumClearedLevel)))
                return new DailyRewardState(DailyRewardStatus.Unavailable, -1, collected);

            long now = utcSeconds();
            long offset = config.utcRolloverHour * 3600L;
            if (now < offset || now > MaxUnixSeconds)
                return new DailyRewardState(DailyRewardStatus.Unavailable, -1, collected);
            long day = (now - offset) / DailyRewardConfig.SecondsPerDay;
            long last = state.dailyLastDay;
            bool complete = collected == DailyRewardConfig.Days;
            if (day < last) return new DailyRewardState(DailyRewardStatus.ClockBehind, day, collected);
            if (complete && (day == last || !config.repeatCycle))
                return new DailyRewardState(DailyRewardStatus.CycleComplete, day, collected);
            if (day == last) return new DailyRewardState(DailyRewardStatus.ClaimedToday, day, collected);
            if (complete || (last >= 0 && config.maximumMissedDays >= 0 && day - last - 1 > config.maximumMissedDays))
                collected = 0;
            return new DailyRewardState(DailyRewardStatus.Available, day, collected);
        }

        // Use the offer shown in the popup so a tap across rollover cannot claim a different card.
        public PlayerResult ClaimDailyReward(DailyRewardConfig config, DailyRewardState offer)
        {
            if (!CanWrite) return PlayerResult.Unavailable;
            var current = GetDailyReward(config);
            if (offer.CanClaim && offer.Day == state.dailyLastDay) return PlayerResult.Duplicate;
            if (!offer.CanClaim || !current.CanClaim) return PlayerResult.Ineligible;
            if (offer.Day != current.Day || offer.Collected != current.Collected) return PlayerResult.Conflict;

            var reward = config.schedule[current.Collected];
            var next = state.Copy();
            if (reward.kind == DailyRewardKind.Coins)
            {
                if ((long)next.coins + reward.amount > int.MaxValue) return PlayerResult.Invalid;
                string receipt = "calendar:" + current.Day.ToString(CultureInfo.InvariantCulture);
                if (next.claims.Exists(claim => claim.source == RewardSource.DailyReward && claim.id == receipt))
                    return PlayerResult.Duplicate;
                ApplyCoins(next, RewardSource.DailyReward, receipt, reward.amount);
            }
            else
            {
                int index = (int)reward.booster;
                if ((long)next.boosters[index] + reward.amount > int.MaxValue) return PlayerResult.Invalid;
                next.boosters[index] += reward.amount;
            }
            next.dailyLastDay = current.Day;
            next.dailyClaims = current.Collected + 1;
            return Commit(next);
        }
    }
}
