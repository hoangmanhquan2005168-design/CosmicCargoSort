using UnityEngine;

namespace CosmicCargo.Revive
{
    /// <summary>Cấu hình hồi sinh khi hết giờ (chỉ dữ liệu).</summary>
    [CreateAssetMenu(menuName = "Cosmic Cargo/Revive Config", fileName = "ReviveConfig")]
    public sealed class ReviveConfig : ScriptableObject
    {
        [Tooltip("Số giây cộng vào đồng hồ màn chơi khi hồi sinh thành công.")]
        [Min(1)] public float seconds = 60f;
        [Tooltip("Số lần hồi sinh mỗi màn (màn mới / chơi lại sẽ đặt lại).")]
        [Min(0)] public int revivesPerLevel = 1;
        [Tooltip("Nhịp ngắn sau khi thua trước khi hiện popup (giây, unscaled).")]
        [Min(0)] public float delayBeforePopup = .4f;

        public bool IsValid => seconds >= 1 && revivesPerLevel >= 0 && delayBeforePopup >= 0;
    }
}
