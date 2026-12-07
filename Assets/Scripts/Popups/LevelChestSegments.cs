using UnityEngine;
using UnityEngine.UI;

namespace CosmicCargo.Popups
{
    [AddComponentMenu("UI/Level Chest Segments")]
    public sealed class LevelChestSegments : MaskableGraphic
    {
        [SerializeField] private Color emptyTop = new Color32(83, 111, 153, 255);
        [SerializeField] private Color emptyBottom = new Color32(41, 60, 96, 255);
        [SerializeField] private Color filledTop = new Color32(139, 234, 91, 255);
        [SerializeField] private Color filledBottom = new Color32(30, 144, 67, 255);
        [SerializeField, Min(0)] private float gap = 3;

        internal int Target { get; private set; }
        internal float Progress { get; private set; }

        internal void SetDisplay(int target, float progress)
        {
            progress = Mathf.Clamp(progress, 0, target);
            if (Target == target && Progress == progress) return;
            Target = target;
            Progress = progress;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = GetPixelAdjustedRect();
            if (Target <= 0 || rect.width <= 0 || rect.height <= 0) return;

            // At less than one UI unit per milestone, combine adjacent milestones in the mesh.
            int cells = Mathf.Min(Target, Mathf.Max(1, Mathf.FloorToInt(rect.width)));
            float step = rect.width / cells;
            float divider = Mathf.Min(gap, step * .35f);
            float completed = cells == Target ? Progress : (Progress / Target) * cells;
            for (int i = 0; i < cells; i++)
            {
                float left = rect.xMin + i * step + (i == 0 ? 0 : divider * .5f);
                float right = rect.xMin + (i + 1) * step - (i == cells - 1 ? 0 : divider * .5f);
                float fill = Mathf.Clamp01(completed - i);
                Color32 bottom = Color.Lerp(emptyBottom, filledBottom, fill) * color;
                Color32 top = Color.Lerp(emptyTop, filledTop, fill) * color;
                int first = mesh.currentVertCount;
                mesh.AddVert(new Vector3(left, rect.yMin), bottom, Vector2.zero);
                mesh.AddVert(new Vector3(left, rect.yMax), top, Vector2.up);
                mesh.AddVert(new Vector3(right, rect.yMax), top, Vector2.one);
                mesh.AddVert(new Vector3(right, rect.yMin), bottom, Vector2.right);
                mesh.AddTriangle(first, first + 1, first + 2);
                mesh.AddTriangle(first + 2, first + 3, first);
            }
        }
    }
}
