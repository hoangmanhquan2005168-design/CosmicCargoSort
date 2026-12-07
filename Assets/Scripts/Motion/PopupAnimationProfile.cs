using UnityEngine;

namespace CosmicCargo.Motion
{
    public enum PopupEase { Linear, OutCubic, InCubic, InOutSine, OutBack, InBack, InQuad }

    /// <summary>
    /// Toàn bộ thời lượng / độ trễ / độ lệch / easing cho animation mở-đóng popup (chỉ trình bày).
    /// Một profile mặc định dùng chung; popup nào cần khác thì gán profile riêng vào PopupAnimator.overrideProfile.
    /// Đơn vị: giây, px canvas (1080x1920), độ.
    /// </summary>
    [CreateAssetMenu(menuName = "Cosmic Cargo/Popup Animation Profile")]
    public sealed class PopupAnimationProfile : ScriptableObject
    {
        [Header("Mở — nền tối")]
        [Min(0)] public float dimFadeIn = .20f;

        [Header("Mở — thân popup: thùng hàng thả xuống")]
        [Min(0)] public float bodyFadeIn = .10f;
        [Min(.01f)] public float bodyFall = .18f;               // rơi từ trên xuống (tăng tốc)
        public float bodyFallHeight = 160f;                     // px phía trên vị trí cuối
        public Vector2 bodyFallStretch = new Vector2(.98f, 1.03f); // scale X/Y khi đang rơi
        [Min(0)] public float bodyLandSquash = .07f;            // nén khi chạm đất
        public Vector2 bodyLandScale = new Vector2(1.03f, .96f);
        [Min(0)] public float bodyRecover = .10f;               // hồi về scale 1 (OutBack)
        [Min(0)] public float bodyRecoverOvershoot = .015f;
        [Tooltip("Lắc như con lắc quanh tâm mép trên sau khi chạm đất.")]
        public float swingStartAngle = -2.5f;
        [Min(0)] public float swingOscillations = 2f;
        [Min(.01f)] public float swingDuration = .52f;

        [Header("Mở — lấp lánh khi chạm đất (sprite sao có sẵn)")]
        public Sprite sparkleSprite;
        [Min(0)] public float sparkleDuration = .40f;
        public float sparkleSize = 46f;                         // px
        public float sparkleDrift = 22f;                        // px trôi ra ngoài

        [Header("Mở — hàng nội dung")]
        [Min(0)] public float rowsDelay = .14f;
        [Min(0)] public float rowStagger = .03f;
        [Min(.01f)] public float rowDuration = .22f;
        public float rowOffset = 16f;                           // px trượt lên
        public float rowStartScale = .92f;
        [Min(0)] public float rowOvershoot = .03f;
        [Range(1, 6)] public int maxRows = 6;

        [Header("Mở — tấm ribbon")]
        [Min(0)] public float plateDelay = .08f;
        [Min(.01f)] public float plateDuration = .30f;
        public float plateStartScaleX = .55f;
        [Min(0)] public float plateOvershoot = .06f;            // tỉ lệ vượt của scaleX

        [Header("Mở — tiêu đề")]
        [Min(0)] public float titleDelay = .20f;
        [Min(.01f)] public float titleDuration = .20f;
        public float titleStartScale = .90f;

        [Header("Mở — phụ họa (trái rồi phải)")]
        [Min(0)] public float accentDelay = .22f;
        [Min(0)] public float accentSideOffset = .04f;
        [Min(.01f)] public float accentDuration = .30f;
        public float accentStartScale = .40f;
        [Min(0)] public float accentOvershoot = .10f;
        public float gearSpin = 90f, leafSway = 8f, rocketTilt = 12f, coinBounce = .22f, sparklePulse = .18f;

        [Header("Mở — ô icon")]
        [Min(0)] public float tileDelay = .28f;
        [Min(.01f)] public float tileDuration = .30f;
        public float tileDrop = 12f;                            // px rơi xuống chỗ
        [Min(0)] public float tileOvershoot = .10f;

        [Header("Mở — hình trong ô (glyph)")]
        [Min(0)] public float glyphDelay = .42f;
        [Min(.01f)] public float glyphDuration = .22f;
        public float glyphPeak = 1.18f;
        [Tooltip("Khi glyph vẽ sẵn trong sprite ô icon: pop áp lên ô icon với đỉnh này (từ 1).")]
        public float tileGlyphPeak = 1.10f;
        public float glyphWobble = 6f;

        [Header("Tương tác / idle")]
        [Min(0)] public float interactiveAt = .35f;
        [Min(0)] public float idleStart = .80f;
        public float idleGearSpeed = 10f;                       // độ/giây
        public float idleLeafSway = 3f, idleLeafPeriod = 3.2f;
        public float idleCloudDrift = 6f, idleCloudPeriod = 4f;
        public float idleRocketBob = 4f, idleRocketPeriod = 2.4f;
        public float idleBreath = .02f, idleBreathPeriod = 2.2f;
        public float idleHeartbeat = .08f, idleHeartbeatPeriod = .9f;   // tim: scale 1 ↔ 1.08, chu kỳ 0.9 s (từ idleStart = 0.8 s)
        public float twinkleScale = .22f, twinkleAngle = 12f, twinklePeriod = 1.4f; // sao lấp lánh

        [Header("Đóng — đảo ngược chuỗi mở")]
        [Min(0)] public float closeTileDelay = 0f;
        [Min(.01f)] public float closeTile = .12f;              // nén rồi lật scaleX 1 → 0 (InBack)
        [Min(0)] public float closeTileBack = 1.4f;
        [Min(0)] public float closeAccentDelay = .04f;
        [Min(0)] public float closeAccentSideOffset = .04f;
        [Min(.01f)] public float closeAccents = .16f;           // nấp lại sau tấm ribbon
        public float closeAccentScale = .40f;
        [Min(0)] public float closeTitleDelay = .08f;
        [Min(.01f)] public float closeTitle = .10f;
        [Min(0)] public float closeRowsDelay = .10f;
        [Min(0)] public float closeRowStagger = .025f;          // ngược thứ tự lúc mở
        [Min(.01f)] public float closeRow = .10f;
        [Min(0)] public float closePlateDelay = .16f;
        [Min(.01f)] public float closePlate = .18f;             // gập lại scaleX 1 → 0.55 (InBack)
        [Min(0)] public float closePlateBack = 1.2f;
        [Min(0)] public float closeBodyDelay = .20f;
        [Min(0)] public float closeBodyDip = .06f;              // chùng xuống trước khi kéo lên
        public float closeBodyDipOffset = 10f;                  // px
        [Min(.01f)] public float closeBody = .22f;
        public float closeBodyOffset = 120f;                    // px kéo lên
        public float closeBodyScale = .95f;
        [Min(0)] public float closeDimDelay = .25f;
        [Min(.01f)] public float closeDim = .20f;

        /// <summary>Thời điểm mọi phần mở xong (trước idle).</summary>
        public float OpenDuration => Mathf.Max(
            Mathf.Max(dimFadeIn, bodyFadeIn, bodyFall + bodyLandSquash + bodyRecover, bodyFall + swingDuration),
            Mathf.Max(rowsDelay + rowStagger * (maxRows - 1) + rowDuration, plateDelay + plateDuration, titleDelay + titleDuration),
            Mathf.Max(accentDelay + accentSideOffset + accentDuration, tileDelay + tileDuration, glyphDelay + glyphDuration),
            bodyFall + sparkleDuration);

        public float CloseDuration => Mathf.Max(
            Mathf.Max(closeTileDelay + closeTile, closeAccentDelay + closeAccentSideOffset + closeAccents, closeTitleDelay + closeTitle),
            Mathf.Max(closeRowsDelay + closeRowStagger * (maxRows - 1) + closeRow, closePlateDelay + closePlate),
            Mathf.Max(closeBodyDelay + closeBodyDip + closeBody, closeDimDelay + closeDim));

        [System.NonSerialized] private float plateBack = -1, accentBack = -1, tileBack = -1, rowBack = -1, recoverBack = -1;
        private void OnValidate() { plateBack = accentBack = tileBack = rowBack = recoverBack = -1; }

        public float PlateBack => plateBack >= 0 ? plateBack : plateBack = PopupTween.BackForOvershoot(plateOvershoot / Mathf.Max(.01f, 1 - plateStartScaleX));
        public float AccentBack => accentBack >= 0 ? accentBack : accentBack = PopupTween.BackForOvershoot(accentOvershoot / Mathf.Max(.01f, 1 - accentStartScale));
        public float TileBack => tileBack >= 0 ? tileBack : tileBack = PopupTween.BackForOvershoot(tileOvershoot);
        public float RowBack => rowBack >= 0 ? rowBack : rowBack = PopupTween.BackForOvershoot(rowOvershoot / Mathf.Max(.01f, 1 - rowStartScale));
        public float RecoverBack => recoverBack >= 0 ? recoverBack : recoverBack = PopupTween.BackForOvershoot(bodyRecoverOvershoot / .04f);
    }

    /// <summary>Easing không cấp phát bộ nhớ.</summary>
    public static class PopupTween
    {
        public static float Progress(float t, float delay, float duration) => Mathf.Clamp01((t - delay) / Mathf.Max(.0001f, duration));

        public static float Ease(PopupEase ease, float t, float back = 1.70158f)
        {
            t = Mathf.Clamp01(t);
            switch (ease)
            {
                case PopupEase.OutCubic: { float u = 1 - t; return 1 - u * u * u; }
                case PopupEase.InCubic: return t * t * t;
                case PopupEase.InQuad: return t * t;
                case PopupEase.InOutSine: return (1 - Mathf.Cos(t * Mathf.PI)) * .5f;
                case PopupEase.OutBack: return OutBack(t, back);
                case PopupEase.InBack: return InBack(t, back);
                default: return t;
            }
        }

        public static float OutBack(float t, float s)
        {
            float u = Mathf.Clamp01(t) - 1;
            return 1 + (s + 1) * u * u * u + s * u * u;
        }

        /// <summary>Lùi nhẹ (chuẩn bị) rồi tăng tốc: giá trị đi xuống dưới 0 lúc đầu.</summary>
        public static float InBack(float t, float s)
        {
            t = Mathf.Clamp01(t);
            return (s + 1) * t * t * t - s * t * t;
        }

        /// <summary>Tìm hệ số s của OutBack để đỉnh vượt đúng tỉ lệ <paramref name="overshoot"/> (0 = không vượt).</summary>
        public static float BackForOvershoot(float overshoot)
        {
            if (overshoot <= 0) return 0;
            float lo = 0, hi = 10;
            for (int i = 0; i < 40; i++)
            {
                float mid = (lo + hi) * .5f;
                if (Peak(mid) - 1 < overshoot) lo = mid; else hi = mid;
            }
            return (lo + hi) * .5f;
        }

        private static float Peak(float s)
        {
            // Đỉnh của OutBack: đạo hàm = 0 tại u = -2s / (3(s+1)).
            float u = -2 * s / (3 * (s + 1));
            return 1 + (s + 1) * u * u * u + s * u * u;
        }
    }
}
