using UnityEngine;
using UnityEngine.UI;

namespace CosmicCargo.Shop
{
    // Draws the cell divider and optional selection glow over the shared dock.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class NavigationCellSurface : MaskableGraphic
    {
        internal const float DividerWidth = 3f;
        private float selected;
        public void SetSelected(float value)
        {
            if (Mathf.Approximately(selected, value)) return;
            selected = value;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var bounds = WithDockHeight(GetPixelAdjustedRect(), rectTransform);
            if (selected > 0) AddGlow(mesh, bounds);

            // Draw the internal edge once, from the cell on its left.
            if (rectTransform.anchorMax.x >= 1f || bounds.height <= 10f) return;
            int start = mesh.currentVertCount;
            float right = bounds.xMax;
            float left = right - Mathf.Min(DividerWidth, bounds.width);
            float bottom = bounds.yMin + 5f;
            float top = bounds.yMax - 5f;
            var divider = new Color(.43f, .73f, .97f, .60f) * color;
            mesh.AddVert(new Vector2(left, bottom), divider, Vector2.zero);
            mesh.AddVert(new Vector2(right, bottom), divider, Vector2.zero);
            mesh.AddVert(new Vector2(right, top), divider, Vector2.zero);
            mesh.AddVert(new Vector2(left, top), divider, Vector2.zero);
            mesh.AddTriangle(start, start + 1, start + 2);
            mesh.AddTriangle(start, start + 2, start + 3);
        }

        internal static Rect WithDockHeight(Rect bounds, RectTransform decoration)
        {
            // Keep the authored cell width. Vertical decoration always spans the dock.
            if (decoration.parent is RectTransform dock)
            {
                var dockRect = dock.rect;
                bounds.yMin = decoration.InverseTransformPoint(dock.TransformPoint(new Vector2(0, dockRect.yMin))).y;
                bounds.yMax = decoration.InverseTransformPoint(dock.TransformPoint(new Vector2(0, dockRect.yMax))).y;
            }
            return bounds;
        }

        private void AddGlow(VertexHelper mesh, Rect bounds)
        {
            var center = bounds.center + Vector2.up * (bounds.height * .07f);
            var radius = new Vector2(Mathf.Min(bounds.width * .45f, 112), bounds.height * .40f);
            var glow = new Color(.30f, .77f, 1f, .26f * selected) * color;
            mesh.AddVert(center, glow, Vector2.zero);
            glow.a = 0;
            const int points = 20;
            for (int i = 0; i < points; i++)
            {
                float angle = i * (2 * Mathf.PI / points);
                var offset = new Vector2(Mathf.Cos(angle) * radius.x, Mathf.Sin(angle) * radius.y);
                mesh.AddVert(center + offset, glow, Vector2.zero);
            }
            for (int i = 0; i < points; i++)
                mesh.AddTriangle(0, i + 1, (i + 1) % points + 1);
        }
    }
}
