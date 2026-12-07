using UnityEngine;

namespace CosmicCargo.Motion
{
    [System.Serializable]
    public sealed class OrderDeliveryProfile
    {
        public float match=.16f, flightMin=.38f, flightMax=.52f;
        public float anticipation=.12f, impact=.12f, count=.24f, partial=.14f;
        public float complete=.28f, transition=.36f, recognition=.28f;
        public float iconPulse=.10f, numberOffset=20f;
    }
    public enum MotionEase { OutCubic, InOutSine, Linear }
    [System.Serializable]
    public sealed class MotionCue
    {
        [Min(.01f)] public float duration=.2f;
        [Min(0)] public float delay;
        public MotionEase easing=MotionEase.OutCubic;
        public float scale=.04f, offset=.025f, rotation=1.2f, alpha=.4f, intensity=1f;
        public MotionCue(float seconds,float amplitude) { duration=seconds;scale=amplitude; }
    }
    /// <summary>Hai nút sự kiện ở Home (rương, Hằng ngày): gốc icon ĐỨNG YÊN; các lớp chi tiết chạy theo đợt
    /// có anticipation → overshoot → lắng, rồi nghỉ. Hai nút không bao giờ chạy cùng lúc. Khoảng cách tính theo tỉ lệ chiều cao icon (H).</summary>
    [System.Serializable]
    public sealed class HomeEventIdle
    {
        [Header("Nhịp theo đợt (giây, unscaled)")]
        public Vector2 restInterval=new Vector2(2.5f,3.5f);      // nghỉ ngẫu nhiên khi bình thường
        public Vector2 restIntervalHot=new Vector2(1.8f,2.5f);   // rương CanOpen / Hằng ngày CanClaim
        [Min(0)] public float minGapBetweenButtons=.4f;          // hai nút cách nhau tối thiểu, không chạy chồng
        [Range(.5f,1.6f)] public float chestBurstDuration=1.3f, dailyBurstDuration=1.25f;
        [Header("Lớp phụ: vệt sáng + glow nền")]
        public bool shineEnabled=true;
        [Range(.05f,.6f)] public float shineWidth=.22f;
        [Range(-45,45)] public float shineAngle=20f;
        [Range(0,1.5f)] public float shineIntensity=.35f;
        [Min(1)] public int shineEveryNth=2, shineEveryNthClaimed=3; // vệt sáng chỉ ở 1/N số đợt
        public bool glowEnabled=true;
        [Range(0,1)] public float glowPeak=.22f;
        [Header("Rương đang khoá (không có lớp nắp tách: chùm sáng ló ra + xu bay + chấm sáng)")]
        public Vector2 chestBeamWindow=new Vector2(.3f,1f);      // giây trong đợt
        [Range(0,1)] public float chestBeamPeak=.85f;
        [Range(0,1)] public float chestGlowPeak=.7f;
        public float coinStart=.35f, coinStagger=.12f, coinLife=.6f;
        [Range(0,1)] public float coinRise=.35f;                 // × H
        [Range(0,.5f)] public float coinSize=.2f;                // × H
        [Range(0,.3f)] public float coinDrift=.08f;              // × H, lệch ngang
        public Vector2 sparkleWindow=new Vector2(.45f,.85f);
        public float sparkleScale=.9f, sparkleSpin=90f;
        [Header("Rương mở được")]
        [Range(0,.15f)] public float readyCoinHop=.055f;         // × H
        [Range(0,.4f)] public float readyCoinFlash=.15f;
        public float readyCoinStart=.1f, readyCoinLife=.5f;
        [Range(0,.4f)] public float readyGlowPulse=.12f;         // quầng trong phồng thêm
        [Range(0,2)] public float readyGlowBoost=1.5f;           // glow nền × khi mở được
        public float readySparkleStart=.2f, readySparkleStep=.2f, readySparkleLife=.35f;
        [Header("Hằng ngày còn quà: hộp quà nhảy 2 nhịp")]
        public float squashTime=.1f;
        [Range(.7f,1)] public float squashY=.9f;
        [Range(0,.3f)] public float hopHeight=.13f;              // × H
        [Range(1,1.3f)] public float stretchY=1.08f;
        public float riseTime=.28f, fallTime=.24f, landTime=.1f;
        [Range(.7f,1)] public float landSquashY=.92f;
        [Range(0,1)] public float secondHop=.6f;
        public float secondHopTime=.22f, settleTime=.14f;
        [Header("Hằng ngày: trang lịch lật góc, dấu tích bật ra")]
        public Vector2 pageFlipWindow=new Vector2(.55f,.9f);
        [Range(0,3)] public float pageFlipAngle=3f;              // ≤ 3°
        [Range(1,1.5f)] public float checkPopPeak=1.25f;
        public float checkPopTime=.4f;
        [Header("Trạng thái / nhấn / giảm chuyển động")]
        [Range(0,1)] public float beamAlpha=.85f;                // chùm sáng tĩnh khi rương mở được
        public float pressScale=.92f;
        [Min(.05f)] public float releaseDuration=.28f;
        [Min(.05f)] public float stateChangeDuration=.3f;        // hộp quà → dấu tích khi vừa nhận
        [Range(0,1)] public float reducedScale=.35f;             // Reduced Motion: nhân biên độ
    }
    /// <summary>Thanh điều hướng dưới (BottomNavigation + NavTabVisual): chiều cao thanh, icon, chữ, inset, máy dài, nút "Màn 1".</summary>
    [System.Serializable]
    public sealed class BottomNavMotion
    {
        [Header("Thanh: B = clamp(min(rộng canvas × widthRatio, cao canvas × screenRatio), min, max), chưa tính inset đáy")]
        [Range(.1f,.3f)] public float barWidthRatio=.20f;      // 9:16 → ≈ 216
        [Range(.05f,.2f)] public float barScreenRatio=.115f;   // chặn máy tính bảng / iPad
        public float barMin=150f, barMax=240f;
        [Header("Icon (tỉ lệ B, đo theo bbox alpha của sprite; mỗi tab có thêm normalHeightScale riêng trong prefab)")]
        [Range(.3f,1f)] public float normalHeightRatio=.66f;   // chiều cao bbox icon thường
        [Range(.4f,1.2f)] public float selectedHeightRatio=.82f; // chiều cao bbox icon chọn
        [Range(.2f,.8f)] public float selectedBottomRatio=.41f;  // đáy bbox icon chọn → đỉnh ≈ 1.23 B (nhô ≈ 23% B)
        [Range(.5f,1.5f)] public float glowRatio=.9f;           // cỡ quầng sáng tĩnh sau icon chọn
        [Range(0,1)] public float glowOpacity=.32f;
        [Header("Chữ tên tab (chỉ tab chọn, trọn trong thanh)")]
        [Range(.1f,.4f)] public float labelCenterRatio=.218f;
        [Range(.08f,.25f)] public float labelFontRatio=.139f;
        [Range(.1f,.3f)] public float labelHeightRatio=.176f;
        [Header("Nền tràn, vạch chia")]
        [Min(0)] public float panelBleedExtra=1f;               // thêm vào độ dày viền 9-slice khi tràn ra ngoài màn hình
        [Range(0,.1f)] public float dividerWidthRatio=.03f;      // × B
        [Min(1)] public float dividerMinWidth=4f;
        [Range(0,.15f), Tooltip("Khoảng cách từ đỉnh sprite nền Simple tới mép sáng, theo tỉ lệ chiều cao nền.")]
        public float dividerTopInsetRatio=.095f;
        [Header("Inset đáy và máy dài")]
        [Range(0,1)] public float insetUse=.45f;                // ô tab bắt đầu từ insetUse × inset (nền vẫn phủ hết inset)
        public float tallFrom=19f/9f, tallTo=2.25f;             // tall = smoothstep(tallFrom, tallTo, cao/rộng màn)
        [Range(0,.3f)] public float tallBarShrink=.06f;          // thanh × (1 − shrink × tall)
        [Range(0,.3f)] public float tallIconBoost=.08f;          // icon/chữ × (1 + boost × tall)
        [Header("Nút \"Màn 1\" ở Home (theo bề rộng canvas W)")]
        [Range(.3f,.9f)] public float playWidthRatio=.574f;
        [Range(.1f,.3f)] public float playHeightRatio=.187f;     // scene asset derives this from playWidthRatio / 2.8 (responsive)
        [Range(0,.1f)] public float playGapHeightRatio=.034f;   // khoảng nút → đỉnh icon chọn = tỉ lệ chiều cao canvas (máy dài rộng hơn chút)
        public float playGapMin=44f, playGapMax=96f;             // kẹp: không sát quá, không thừa quá
        public float playFontMinAt1080=58f, playFontMaxAt1080=105f;
        [Header("Chuyển trạng thái: chỉ crossfade ngắn (0 = đặt ngay)")]
        [Range(0,.1f)] public float duration=.1f;
        public float pressScale=.92f;
        [Min(0)] public float handoffMaxAge=2f;                 // quá hạn (giây unscaled) thì scene mới đặt thẳng

        /// <summary>Chiều cao phần nội dung thanh (đơn vị canvas) cho một kích thước canvas.</summary>
        public float BarHeight(Vector2 canvasSize) =>
            Mathf.Clamp(Mathf.Min(canvasSize.x * barWidthRatio, canvasSize.y * barScreenRatio), barMin, barMax);
        /// <summary>0 ở 9:16…19:9, tăng mềm tới 1 ở tallTo (cao/rộng màn).</summary>
        public float Tall(float screenAspect) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(tallFrom, tallTo, screenAspect));
    }
    [System.Serializable]
    public sealed class ShelfDepthPresentation
    {
        internal static readonly ShelfDepthPresentation Defaults = new ShelfDepthPresentation();
        internal static ShelfDepthPresentation Current => MotionRuntime.Settings && MotionRuntime.Settings.shelfDepth != null
            ? MotionRuntime.Settings.shelfDepth : Defaults;

        [Range(1, 2)] public int maxRenderedLayers = 2;
        [Range(.85f, 1.15f)] public float frontScale = 1f;
        [Range(.9f, 1f)] public float previewScale = 1f;
        [Range(0f, .03f), Tooltip("Lệch ngang theo bề rộng một lane.")]
        public float previewOffsetX = .025f;
        [Range(0f, .5f), InspectorName("Rear Ground Travel"), Tooltip("Khoảng lùi theo tỉ lệ chiều sâu mặt ván, tính từ chỗ đứng lớp trước.")]
        public float previewOffsetY = .40f;
        [Range(.35f, 1f)] public float previewBrightness = .60f;
        [Range(.4f, 1f)] public float previewOpacity = 1f;
        [Range(.15f, .25f)] public float promotionDuration = .20f;
        public MotionEase promotionEase = MotionEase.OutCubic;

        [Header("Input hit area")]
        [Range(0f, .08f)] public float inputPadding = .035f;
        [Range(.05f, .30f)] public float inputDepth = .16f;
        [Range(.80f, 1f)] public float inputWidthLimit = .96f;
        [Range(.65f, 1f)] public float inputHeightLimit = .90f;

        internal bool Renders(int depth) => depth >= 0 && depth < Mathf.Clamp(maxRenderedLayers, 1, 2);
        internal float PromotionSeconds => Mathf.Clamp(promotionDuration, .15f, .25f);
        // Existing MotionSettings assets predate the input fields and may deserialize them as zero.
        internal float InputPadding => inputPadding > 0f ? inputPadding : .035f;
        internal float InputDepth => inputDepth > 0f ? inputDepth : .16f;
        internal float InputWidthLimit => inputWidthLimit >= .80f ? inputWidthLimit : .96f;
        internal float InputHeightLimit => inputHeightLimit >= .65f ? inputHeightLimit : .90f;
    }

    [CreateAssetMenu(menuName="Cosmic Cargo/Motion Settings")]
    public sealed class MotionSettings : ScriptableObject
    {
        public bool reducedMotion;
        public OrderDeliveryProfile NORMAL_DELIVERY=new OrderDeliveryProfile();
        public OrderDeliveryProfile CHAIN_DELIVERY=new OrderDeliveryProfile {
            flightMax=.46f, anticipation=.08f, impact=.10f, count=.22f, complete=.25f };
        public MotionCue button=new MotionCue(.11f,.035f);
        public MotionCue entrance=new MotionCue(.24f,.015f);
        public MotionCue pickup=new MotionCue(.12f,.045f);
        public MotionCue placement=new MotionCue(.22f,.035f);
        [Header("Booster presentation")]
        [Range(.25f, .40f)] public float undoTravelSeconds = .32f;
        [Range(.45f, .70f)] public float extraSlotRevealSeconds = .55f;
        [Range(.45f, .75f)] public float shuffleTravelSeconds = .57f;

        internal float BoosterSeconds(CosmicCargo.Player.BoosterKind kind) => kind switch
        {
            CosmicCargo.Player.BoosterKind.Undo => undoTravelSeconds,
            CosmicCargo.Player.BoosterKind.ExtraSlot => extraSlotRevealSeconds,
            _ => shuffleTravelSeconds
        };
        public MotionCue reveal=new MotionCue(.16f,.035f);
        public ShelfDepthPresentation shelfDepth = new ShelfDepthPresentation();
        public MotionCue match=new MotionCue(.34f,.075f){offset=.14f};
        public MotionCue delivery=new MotionCue(.38f,.04f){offset=24};
        public MotionCue star=new MotionCue(.36f,.075f){offset=26};
        public MotionCue popup=new MotionCue(.26f,.05f);
        public MotionCue timer=new MotionCue(.28f,.025f);
        public MotionCue ambient=new MotionCue(8f,.03f);
        public HomeEventIdle homeEventIdle=new HomeEventIdle();
        public BottomNavMotion bottomNav=new BottomNavMotion();
        public Sprite sparkle;
        public Color rewardColor=new Color(1f,.87f,.5f,1);
        public float warningSeconds=10, criticalSeconds=5;
        public float uiSparkleSize=14, worldSparkleScale=.025f, ambientStagger=1.7f;
        [Range(0,12)] public int worldEffectBudget=12;
        [Range(0,8)] public int uiEffectBudget=8;
    }
}
