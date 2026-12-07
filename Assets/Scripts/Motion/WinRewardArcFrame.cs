using UnityEngine;

namespace CosmicCargo.Motion
{
    [RequireComponent(typeof(RectTransform))]
    public sealed class WinRewardArcFrame : MonoBehaviour
    {
        [SerializeField, Min(0)] private float endDrop = 58;

        private float HalfWidth => Mathf.Max(1, ((RectTransform)transform).rect.width * .5f);

        internal float HeightAt(float x)
        {
            float u = x / HalfWidth;
            return -endDrop * u * u;
        }

        internal float TiltAt(float x)
        {
            float half = HalfWidth;
            return Mathf.Atan(-2 * endDrop * x / (half * half)) * Mathf.Rad2Deg;
        }
    }
}
