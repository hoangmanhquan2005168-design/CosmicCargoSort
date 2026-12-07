using UnityEngine;
using UnityEngine.UI;

namespace CosmicCargo.Motion
{
    /// <summary>
    /// Kiểu carousel cho vòng nhân thưởng của Board Win. Chỉ hiển thị: đọc vị trí ô mà WinRewardReel vừa đặt
    /// (LateUpdate chạy sau Draw trong cùng khung), rồi phóng ô gần tâm, hiện lớp vàng theo khoảng cách tới tâm
    /// và đưa ô gần tâm nhất lên trên cùng để đè nhẹ lên hai ô bên. Không đọc hay ghi logic thưởng.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WinReelCarouselStyle : MonoBehaviour
    {
        [SerializeField] private Image[] tiles = new Image[0];
        [Tooltip("Lớp sprite vàng trong từng ô, cùng thứ tự với tiles.")]
        [SerializeField] private Graphic[] highlights = new Graphic[0];
        [Tooltip("Bằng WinRewardReel.tilePitch.")]
        [SerializeField, Min(1)] private float pitch = 236;
        [SerializeField, Min(1)] private float selectedScale = 1.08f;

        private float[] weights = new float[0];
        private int[] order = new int[0];
        private System.Comparison<int> byWeight;

        private void LateUpdate() => Apply();

        private void Apply()
        {
            int count = tiles.Length;
            if (weights.Length != count) { weights = new float[count]; order = new int[count]; }
            for (int i = 0; i < count; i++)
            {
                order[i] = i;
                var tile = tiles[i];
                if (!tile) { weights[i] = -1; continue; }
                float distance = Mathf.Abs(tile.rectTransform.anchoredPosition.x) / pitch;
                float w = 1 - Mathf.SmoothStep(0, 1, Mathf.Clamp01(distance));
                weights[i] = w;
                tile.rectTransform.localScale = Vector3.one * Mathf.Lerp(1, selectedScale, w);
                if (i < highlights.Length && highlights[i])
                {
                    var color = highlights[i].color;
                    color.a = w * tile.color.a;
                    highlights[i].color = color;
                }
            }
            // Ô xa tâm vẽ trước, ô gần tâm nhất vẽ sau cùng.
            if (byWeight == null) byWeight = (a, b) => weights[a].CompareTo(weights[b]);
            System.Array.Sort(order, byWeight);
            for (int i = 0; i < count; i++)
            {
                var tile = tiles[order[i]];
                if (tile && tile.transform.GetSiblingIndex() != i) tile.transform.SetSiblingIndex(i);
            }
        }
    }
}
