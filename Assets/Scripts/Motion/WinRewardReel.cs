using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CosmicCargo.Motion
{
    public sealed class WinRewardReel : MonoBehaviour
    {
        [SerializeField] private WinRewardArcFrame arc;
        [SerializeField] private RectTransform pointerCenter;
        [SerializeField] private Image[] tiles;
        [SerializeField] private TMP_Text[] tileLabels;
        [SerializeField] private string[] multiplierLabels = { "x2", "x3", "x4", "x5" };
        [SerializeField] private Sprite normalTile;
        [SerializeField] private Sprite selectedTile;
        [SerializeField, Min(1)] private float tilePitch = 179;
        [SerializeField] private RectTransform coins;
        [SerializeField] private TMP_Text amount;
        [SerializeField] private CanvasGroup amountFade;
        [SerializeField] private WinMultiplierPointer pointer;
        [SerializeField] private CanvasGroup selectionGlow;
        [Tooltip("Vị trí dải ô khi chưa quay (đơn vị ô). 1.5 = cũ.")]
        [SerializeField] private float idlePosition = 1.5f;
        [Tooltip("Biên độ con trỏ quét khi chưa quay (đơn vị ô). 1.5 = cũ, 0 = đứng yên ở ô giữa.")]
        [SerializeField, Min(0)] private float idlePointerSweep = 1.5f;
        private int award;
        private float rewardAge;
        private bool suspended;
        internal const float SpinSeconds = 3f;
        internal int CenterMultiplier { get; private set; }
        internal RectTransform PointerCenter => pointerCenter;

        internal void ResetDisplay(int multiplier, int bonus, bool animate, int baseReward = 0)
        {
            award = bonus;
            rewardAge = animate && !MotionRuntime.Reduced ? 0 : .48f;
            amountFade.gameObject.SetActive(bonus > 0 || baseReward > 0);
            if (bonus == 0)
            {
                CosmicCargo.Home.UiText.Write(amount, $"{baseReward} coins base");
                amountFade.alpha = 1;
            }
            if (multiplier >= 2)
            {
                int index = multiplier - 2;
                FreezePointer();
                Draw(index, selectedIndex: index);
            }
            else
            {
                Draw(idlePosition, packed: true);
                if (pointer) pointer.SetReelTip(pointerCenter, tilePitch * idlePointerSweep);
            }
            if (selectionGlow) selectionGlow.alpha = multiplier >= 2 && !animate ? .58f : 0;
            DrawAward();
        }

        internal IEnumerator Spin(int multiplier)
        {
            FreezePointer();
            int resultIndex = 16 + multiplier - 2;
            int lastTick = Mathf.RoundToInt(idlePosition);
            if (!MotionRuntime.Reduced)
            {
                for (float age = 0; age < SpinSeconds; age += MotionDelta)
                {
                    float remaining = 1 - age / SpinSeconds;
                    float position = Mathf.Lerp(idlePosition, resultIndex, 1 - remaining * remaining);
                    Draw(position);
                    int tick = Mathf.RoundToInt(position);
                    if (tick != lastTick)
                    {
                        CosmicCargo.Audio.GameAudio.PlayReelTick();
                        lastTick = tick;
                    }
                    yield return null;
                }
            }
            // At center, the mask shows the two wrap halves on the edges of the continuous strip.
            Draw(resultIndex, selectedIndex: resultIndex);
            CosmicCargo.Audio.GameAudio.PlayReelStop();
        }

        private float MotionDelta => suspended ? 0 : Mathf.Min(.12f, Time.unscaledDeltaTime);

        internal void FreezePointer()
        {
            if (pointer) pointer.SetReelTip(pointerCenter);
        }

        internal void ShowStatus(string message)
        {
            award = 0;
            coins.localScale = Vector3.one;
            amountFade.gameObject.SetActive(true);
            amountFade.alpha = 1;
            CosmicCargo.Home.UiText.Write(amount, message);
        }

        private void Draw(float position, bool packed = false, int selectedIndex = -1)
        {
            CenterMultiplier = (selectedIndex >= 0 ? selectedIndex : Mathf.RoundToInt(position)) % 4 + 2;
            int first = Mathf.FloorToInt(position) - 2;
            var viewport = (RectTransform)tiles[0].transform.parent;
            float halfWidth = viewport.rect.width * .5f;
            for (int i = 0; i < tiles.Length; i++)
            {
                int index = first + i;
                var tile = tiles[i];
                var label = tileLabels[i];
                int tileIndex = (index % multiplierLabels.Length + multiplierLabels.Length) % multiplierLabels.Length;
                label.text = multiplierLabels[tileIndex];
                float offset = index - position;
                float x = offset * tilePitch;
                var rect = tile.rectTransform;
                rect.anchoredPosition = new Vector2(x, arc ? arc.HeightAt(x) : 0);
                rect.localRotation = Quaternion.Euler(0, 0, arc ? arc.TiltAt(x) : 0);
                rect.localScale = Vector3.one;
                tile.sprite = index == selectedIndex && selectedIndex >= 0 ? selectedTile : normalTile;
                if (index == selectedIndex && selectedIndex >= 0 && selectionGlow)
                    ((RectTransform)selectionGlow.transform).anchoredPosition = new Vector2(x, 0);
                bool visible = !packed || Mathf.Abs(offset) <= 1.5f;
                tile.color = visible ? Color.white : Color.clear;
                // Keep the tiles visible through the mask, and fade only lettering near the clipped edges.
                var ink = label.color;
                ink.a = visible ? 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(halfWidth - 53, halfWidth - 23, Mathf.Abs(x))) : 0;
                label.color = ink;
            }
        }

        private void Update()
        {
            if (suspended || award <= 0 || rewardAge >= .48f) return;
            rewardAge += Time.unscaledDeltaTime;
            DrawAward();
        }

        private void OnApplicationPause(bool paused) => suspended = paused;

        private void DrawAward()
        {
            float t = Mathf.Clamp01(rewardAge / .48f);
            coins.localScale = Vector3.one * (1 + .16f * Mathf.Sin(t * Mathf.PI) * (1 - t));
            if (award <= 0) return;
            if (selectionGlow) selectionGlow.alpha = Mathf.Lerp(.84f, .54f, t);
            float count = MotionRuntime.Ease(t, MotionEase.OutCubic);
            CosmicCargo.Home.UiText.Write(amount, $"+{Mathf.RoundToInt(award * count)} coins");
            amountFade.alpha = Mathf.Clamp01(t * 5);
        }

#if UNITY_EDITOR
        [ContextMenu("Preview Idle Layout")]
        private void PreviewIdle() => Preview(0);

        [ContextMenu("Preview x4 Layout")]
        private void PreviewResult() => Preview(4);

        private void Preview(int multiplier)
        {
            if (Application.isPlaying) return;
            UnityEditor.Undo.RecordObjects(GetComponentsInChildren<Component>(true), "Preview reward reel");
            int index = multiplier >= 2 ? multiplier - 2 : -1;
            float position = index >= 0 ? index : idlePosition;
            Draw(position, packed: index < 0, selectedIndex: index);
            if (selectionGlow) selectionGlow.alpha = multiplier == 0 ? 0 : .54f;
            if (pointer)
            {
                UnityEditor.Undo.RecordObject(pointer.transform, "Preview multiplier pointer");
                pointer.SetReelTip(pointerCenter, index < 0 ? tilePitch * idlePointerSweep : 0);
            }
        }
#endif
    }
}
