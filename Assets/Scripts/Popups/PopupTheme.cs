using CosmicCargo.Motion;
using TMPro;
using UnityEngine;

namespace CosmicCargo.Popups
{
    public enum PopupFamily { System, Action, Reward }
    public enum PopupPriority { Passive, Normal, Critical }
    public enum PopupState { Closed, Opening, Open, Closing }

    [CreateAssetMenu(menuName = "Cosmic Cargo/Popup Theme")]
    public sealed class PopupTheme : ScriptableObject
    {
        public TMP_FontAsset font;
        public MotionSettings motion;
        public Sprite systemPanel, actionPanel, rewardPanel, inset, primary, secondary, closePlate, closeIcon, star;
        public Color ink = new Color32(20, 46, 82, 255);
        public Color mutedInk = new Color32(57, 77, 101, 255);
        public Color badge = new Color32(17, 56, 104, 255);
        public Color cyan = new Color32(156, 232, 255, 255);
        public Color gold = new Color32(255, 213, 114, 255);
        public Color dim = new Color32(5, 14, 35, 192);
        [Min(1)] public float margin = 24;
        [Min(1)] public float actionHeight = 74;
        [Min(.01f)] public float enterSeconds = .26f;
        [Min(.01f)] public float exitSeconds = .18f;
        [Min(.01f)] public float backdropSeconds = .21f;
    }
}
