using UnityEngine;
using UnityEngine.UI;

namespace CosmicCargo.Motion
{
    // No subscriptions or completion callbacks into gameplay. Missing presentation is a no-op.
    public static class MotionRuntime
    {
        public static SceneMotionDirector Director { get; internal set; }
        public static MotionSettings UiSettings { get; internal set; }
        public static MotionSettings Settings => Director ? Director.settings : UiSettings;
        public static bool Reduced => !Settings || Settings.reducedMotion;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() { Director=null;UiSettings=null; }
        public static float Ease(float t,MotionEase ease)
        {
            t=Mathf.Clamp01(t);
            return ease==MotionEase.Linear?t:ease==MotionEase.InOutSine?(1-Mathf.Cos(t*Mathf.PI))*.5f:1-Mathf.Pow(1-t,3);
        }
        // Sets only the alpha of a UI graphic. Skips the write when the alpha is already (nearly) the same.
        public static void SetAlphaIfChanged(Graphic graphic, float alpha)
        {
            var color = graphic.color;
            if (Mathf.Approximately(color.a, alpha)) return;
            color.a = alpha;
            graphic.color = color;
        }
        // Returns the same color with a new alpha.
        public static Color WithAlpha(Color color, float alpha)
        {
            color.a = alpha;
            return color;
        }
        public static float PopupScale(float progress)
        {
            float t = Mathf.Clamp01(progress) - 1;
            const float overshoot = 1.6f;
            float backOut = 1 + (overshoot + 1) * t * t * t + overshoot * t * t;
            return .90f + .10f * backOut;
        }
        public static void Pickup(Item item) { if(item && Settings) { var p=item.GetComponent<ProductMotion>();if(p)p.Pickup(); } }
        public static void Placed(Item item,Vector3 previous) { if(item && Settings) { var p=item.GetComponent<ProductMotion>();if(p)p.Place(previous); } }
        public static void Match(Item[] items,Item survivor) { if(Director)Director.MatchConfirmed(items,survivor); }
        public static void Delivered(Item item) { if(Director && item)Director.Delivered(item); }
    }
}
