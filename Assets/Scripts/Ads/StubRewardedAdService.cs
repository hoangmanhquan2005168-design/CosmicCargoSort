using System;
using System.Collections;
using UnityEngine;

namespace CosmicCargo.Ads
{
    /// <summary>
    /// Quảng cáo giả lập (không SDK): chờ <see cref="watchSeconds"/> giây (unscaled, chạy được khi timeScale = 0)
    /// rồi trả <see cref="forceResult"/>. Chỉ hoạt động trong Editor / bản development; bản release luôn NotReady.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StubRewardedAdService : MonoBehaviour, IRewardedAdService
    {
        [Tooltip("Công tắc dev: ép kết quả để thử Failed / NotReady.")]
        [SerializeField] private RewardedAdResult forceResult = RewardedAdResult.Rewarded;
        [SerializeField, Min(0)] private float watchSeconds = 1.5f;

        private Coroutine watching;

        private static bool Enabled => Application.isEditor || Debug.isDebugBuild;

        public bool IsReady => Enabled && forceResult != RewardedAdResult.NotReady && watching == null && isActiveAndEnabled;

        public void Show(Action<RewardedAdResult> onResult)
        {
            if (!IsReady) { onResult?.Invoke(RewardedAdResult.NotReady); return; }
            watching = StartCoroutine(Watch(onResult));
        }

        private IEnumerator Watch(Action<RewardedAdResult> onResult)
        {
            yield return new WaitForSecondsRealtime(watchSeconds);
            watching = null;
            onResult?.Invoke(forceResult);
        }

        private void OnDisable()
        {
            if (watching != null) StopCoroutine(watching);
            watching = null;
        }
    }
}
