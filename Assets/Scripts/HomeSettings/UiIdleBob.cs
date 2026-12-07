using CosmicCargo.Motion;
using UnityEngine;

namespace CosmicCargo.Home
{
    /// <summary>Nhấp nhô nhẹ theo trục Y cho hình trang trí trong popup. Dùng unscaled time để chạy cả khi game pause.</summary>
    [RequireComponent(typeof(RectTransform))]
    public sealed class UiIdleBob : MonoBehaviour
    {
        [SerializeField] private float amplitude = 4f;
        [SerializeField] private float period = 2.4f;
        private RectTransform rect;
        private Vector2 rest;

        private void Awake()
        {
            rect = (RectTransform)transform;
            rest = rect.anchoredPosition;
        }

        private void OnDisable() { if (rect) rect.anchoredPosition = rest; }

        private void Update()
        {
            float offset = MotionRuntime.Reduced ? 0 : Mathf.Sin(Time.unscaledTime * Mathf.PI * 2 / period) * amplitude;
            rect.anchoredPosition = rest + new Vector2(0, offset);
        }
    }
}
