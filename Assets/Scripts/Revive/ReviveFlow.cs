using CosmicCargo.Ads;

namespace CosmicCargo.Revive
{
    /// <summary>
    /// Trạng thái hồi sinh thuần (không Unity, kiểm thử được):
    /// thua → (đủ điều kiện) Offering → WatchingAd → Rewarded: cộng giờ, chơi tiếp | Failed/NotReady: quay lại Offering;
    /// X → Declined (màn Thất bại). Đếm số lần dùng theo màn.
    /// </summary>
    public sealed class ReviveFlow
    {
        public enum State { Idle, Offering, WatchingAd }

        private readonly int perLevel;
        private readonly float seconds;

        public ReviveFlow(int revivesPerLevel, float secondsPerRevive)
        {
            perLevel = revivesPerLevel < 0 ? 0 : revivesPerLevel;
            seconds = secondsPerRevive;
        }

        public State Current { get; private set; }
        public int Used { get; private set; }
        public int Remaining => perLevel - Used;

        /// <summary>GameManager xác định điều kiện: hết giờ hoặc tràn khay có snapshot phục hồi.</summary>
        public bool TryOffer(bool timedOut)
        {
            if (Current != State.Idle || !timedOut || Remaining <= 0) return false;
            Current = State.Offering;
            return true;
        }

        public bool BeginAd()
        {
            if (Current != State.Offering) return false;
            Current = State.WatchingAd;
            return true;
        }

        /// <summary>Kết quả quảng cáo. Trả số giây cộng thêm (&gt; 0) khi được thưởng; 0 = vẫn mời hồi sinh.</summary>
        public float OnAdResult(RewardedAdResult result)
        {
            if (Current != State.WatchingAd) return 0;
            if (result != RewardedAdResult.Rewarded) { Current = State.Offering; return 0; }
            Used++;
            Current = State.Idle;
            return seconds;
        }

        /// <summary>Bấm X: bỏ hồi sinh → màn Thất bại như cũ.</summary>
        public bool Decline()
        {
            if (Current != State.Offering) return false;
            Current = State.Idle;
            return true;
        }

        public void ResetLevel()
        {
            Used = 0;
            Current = State.Idle;
        }
    }
}
