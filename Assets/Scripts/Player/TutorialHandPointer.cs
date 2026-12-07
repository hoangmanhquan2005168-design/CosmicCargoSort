using CosmicCargo.Motion;
using UnityEngine;
using UnityEngine.UI;

namespace CosmicCargo.Player
{
    // Sprite pivot marks the fingertip. Target selection and game input stay outside this view.
    internal sealed class TutorialHandPointer
    {
        private const float TravelStart = .34f, TravelEnd = 1.04f, FadeStart = 1.26f, FadeEnd = 1.49f, Loop = 2.03f;
        private readonly Image image;
        private readonly RectTransform rect;
        private readonly float aspect;
        private double startedAt;
        private bool playing;

        internal TutorialHandPointer(Image image)
        {
            this.image = image;
            rect = image.rectTransform;
            var sprite = image.sprite;
            aspect = sprite ? sprite.rect.width / sprite.rect.height : 1;
            Stop();
        }

        internal void Stop()
        {
            playing = false;
            if (image.gameObject.activeSelf) image.gameObject.SetActive(false);
        }

        /// <summary>Area the hand can cover while it travels between the two tips (either mirror side).</summary>
        internal Rect Envelope(Vector2 source, Vector2 destination, Rect safe)
        {
            float height = Mathf.Clamp(safe.width * .13f, 98, 145);
            float width = height * aspect;
            float side = width * Mathf.Max(rect.pivot.x, 1 - rect.pivot.x);
            return Rect.MinMaxRect(Mathf.Min(source.x, destination.x) - side, Mathf.Min(source.y, destination.y) - height * rect.pivot.y,
                Mathf.Max(source.x, destination.x) + side, Mathf.Max(source.y, destination.y) + height * (1 - rect.pivot.y));
        }

        internal void Present(Vector2 source, Vector2 destination, bool travels, Rect safe, double now)
        {
            if (!image.sprite) return;
            if (!playing)
            {
                playing = true;
                startedAt = now;
            }
            float time = (float)((now - startedAt) % Loop);
            bool reduced = MotionRuntime.Reduced;
            if (!reduced && time >= FadeEnd)
            {
                if (image.gameObject.activeSelf) image.gameObject.SetActive(false);
                return;
            }

            if (!image.gameObject.activeSelf) image.gameObject.SetActive(true);
            float progress = travels && !reduced
                ? MotionRuntime.Ease(Mathf.InverseLerp(TravelStart, TravelEnd, time), MotionEase.InOutSine) : 0;
            float alpha = reduced ? 1 : Mathf.Min(Mathf.InverseLerp(0, .16f, time), 1 - Mathf.InverseLerp(FadeStart, FadeEnd, time));
            float press = reduced ? 0 : Mathf.InverseLerp(.14f, .30f, time) * (1 - Mathf.InverseLerp(1.04f, 1.20f, time));
            float height = Mathf.Clamp(safe.width * .13f, 98, 145);
            float width = height * aspect;
            var tip = Vector2.Lerp(source, destination, progress);
            bool mirror = Mathf.Max(source.x, destination.x) + width * (1 - rect.pivot.x) > safe.xMax;
            rect.anchoredPosition = tip;
            rect.sizeDelta = new Vector2(width, height);
            float scale = 1 - press * .10f;
            rect.localScale = new Vector3(mirror ? -scale : scale, scale, 1);
            image.color = new Color(1, 1, 1, alpha);
        }
    }
}
