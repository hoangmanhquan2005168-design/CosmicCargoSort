using System;

namespace CosmicCargo.Ads
{
    public enum RewardedAdResult { Rewarded, Failed, NotReady }

    /// <summary>Quảng cáo có thưởng. Chưa có SDK: bản giả lập <see cref="StubRewardedAdService"/> dùng trong Editor / bản development.</summary>
    public interface IRewardedAdService
    {
        bool IsReady { get; }
        /// <summary>Hiện quảng cáo; <paramref name="onResult"/> được gọi đúng một lần.</summary>
        void Show(Action<RewardedAdResult> onResult);
    }
}
