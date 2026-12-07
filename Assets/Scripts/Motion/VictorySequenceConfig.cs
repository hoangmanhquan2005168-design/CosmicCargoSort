using UnityEngine;

namespace CosmicCargo.Motion
{
    /// <summary>
    /// Mọi thông số của đoạn trình diễn "CHIẾN THẮNG" chạy trước màn Hoàn thành (chỉ trình bày).
    /// Đơn vị: giây (unscaled), tỉ lệ theo chiều rộng/chiều cao vùng hiển thị, độ.
    /// </summary>
    [CreateAssetMenu(menuName = "Cosmic Cargo/Victory Sequence Config")]
    public sealed class VictorySequenceConfig : ScriptableObject
    {
        [Header("Nền tối")]
        public Color dimColor = new Color32(0x4B, 0x2E, 0xB3, 0xFF);
        [Range(0, 1)] public float dimAlpha = .32f;
        [Min(0)] public float dimFade = .35f;

        [Header("Pháo hoa — lịch nổ")]
        [Range(5, 7)] public int shells = 7;
        [Min(0)] public float firstShell = .15f;       // quả đầu tiên rời mép màn hình
        [Min(0)] public float shellSpread = 2.8f;      // thời điểm phóng các quả rải trong khoảng này
        [Min(0)] public float shellJitter = .08f;
        public Vector2 shellSize = new Vector2(.18f, .28f);   // × chiều rộng màn hình

        [Header("Pháo hoa — quỹ đạo chéo từ ngoài vào trong")]
        public Vector2 launchX = new Vector2(-.02f, .02f);    // điểm phóng cách mép trái/phải (× chiều rộng; âm = ngoài màn hình)
        public Vector2 launchY = new Vector2(.25f, .40f);     // điểm phóng tính từ đáy (× chiều cao)
        public Vector2 shellX = new Vector2(.14f, .32f);      // điểm nổ cách mép trái/phải (× chiều rộng), phía trong
        public Vector2 shellY = new Vector2(.74f, .86f);      // điểm nổ tính từ đáy (× chiều cao), nửa trên, trên dải băng
        [Range(.5f, 1)] public float burstTopLimit = .875f;   // cạnh trên quả nổ không vượt quá mức này tính từ đáy (chừa thanh sao, ô thời gian, nút Pause)
        public Vector2 trailTime = new Vector2(.5f, .7f);     // thời gian bay (ease-out) mỗi quả, giây
        public float trailLength = .5f;                       // chiều dài vệt × cỡ quả
        public Color[] shellColors =
        {
            new Color32(255, 196, 64, 255), new Color32(255, 92, 186, 255), new Color32(72, 210, 255, 255),
            new Color32(132, 230, 72, 255), new Color32(255, 236, 170, 255)
        };

        [Header("Pháo hoa — từng quả (giây)")]
        [Min(.01f)] public float glowTime = .2f;
        [Min(.01f)] public float burstGrow = .35f;     // scale 0.2 → 1 (ease-out)
        [Min(.01f)] public float burstFade = .45f;
        public float burstStartScale = .2f;
        [Min(0)] public float ringDelay = .1f;
        [Min(.01f)] public float ringTime = .5f;
        public Vector2Int sparks = new Vector2Int(20, 30);
        public float sparkSpeed = 1.1f;                // × cỡ quả / giây
        public float sparkGravity = 1.6f;              // × cỡ quả / giây²
        [Min(.01f)] public float sparkLife = .9f;
        public float sparkSize = .1f;                  // × cỡ quả
        public Vector2Int confetti = new Vector2Int(3, 5);
        public float confettiSpeed = .7f;
        public float confettiGravity = .7f;
        [Min(.01f)] public float confettiLife = 1.3f;
        public float confettiSize = .12f;
        public float confettiSpin = 300f;              // độ / giây
        [Range(1, 150)] public int maxActive = 150;

        [Header("Dải băng")]
        [Min(0)] public float ribbonIn = .6f;
        [Min(.01f)] public float ribbonPop = .35f;
        public float ribbonStartScale = .6f;
        public float ribbonOvershoot = 1.08f;
        [Range(.1f, 1)] public float ribbonWidth = .94f;      // bề rộng phần có hình của dải băng (chóp đuôi tới chóp đuôi) × chiều rộng màn hình
        [Range(0, .2f)] public float ribbonEdgeGap = .03f;    // khoảng hở tối thiểu giữa chóp đuôi và mép màn hình, mỗi bên (× chiều rộng)
        public float ribbonY = .08f;                   // lệch khỏi tâm (× chiều cao, dương = lên); 0.08 → tâm ở 42% từ trên
        [Min(0)] public float ribbonOutAt = 4.15f;
        [Min(.01f)] public float ribbonOut = .25f;
        [Range(0, 1)] public float raysAlpha = .6f;
        public float raysSpeed = 18f;                  // độ / giây
        public float raysScale = 1f;                   // × bề rộng dải băng trên màn hình
        [Range(.5f, 1)] public float raysTopLimit = .733f;    // chóp tia sáng không vượt quá mức này tính từ đáy (HUD kết thúc ~0.764 + hở 60 px)
        [Range(.1f, 1)] public float raysVisibleRadius = .85f; // phần bán kính sprite tia sáng còn nhìn thấy (alpha > ~40)

        [Header("Luồng")]
        [Min(0)] public float showWinAt = 4.5f;
        [Min(0)] public float skipAfter = .5f;
        public int seed = 7;

        public float TotalDuration => showWinAt;

        /// <summary>Bề rộng dải băng (chóp đuôi tới chóp đuôi) × chiều rộng màn hình, đã chừa khoảng hở mép.</summary>
        public float RibbonScreenWidth => Mathf.Min(ribbonWidth, 1 - 2 * ribbonEdgeGap);

        /// <summary>Thời điểm quả cuối cùng nổ (muộn nhất) — phải trước khi dải băng thu lại.</summary>
        public float LastBurstAt => firstShell + shellSpread * (shells - 1) / Mathf.Max(1, shells) + shellJitter + trailTime.y;

        public bool IsValid =>
            shells >= 5 && shells <= 7 && maxActive > 0 && maxActive <= 150 && shellColors != null && shellColors.Length > 0 &&
            shellSize.x > 0 && shellSize.y >= shellSize.x && sparks.x > 0 && sparks.y >= sparks.x && confetti.y >= confetti.x &&
            trailTime.x > 0 && trailTime.y >= trailTime.x && shellY.x > .5f && launchY.y < shellY.x && shellX.x > launchX.y &&
            burstTopLimit > shellY.x && raysTopLimit > .5f &&
            RibbonScreenWidth > 0 && ribbonOutAt >= ribbonIn + ribbonPop && showWinAt >= ribbonOutAt + ribbonOut && skipAfter < showWinAt &&
            LastBurstAt <= ribbonOutAt;
    }
}
