using UnityEngine;
using UnityEngine.UI;

namespace CosmicCargo.Shop
{
    // A small native UI mesh keeps the selection surface crisp at every aspect ratio.
    public sealed class NavigationActiveIndicator : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var bounds = NavigationCellSurface.WithDockHeight(GetPixelAdjustedRect(), rectTransform);
            if (color.a <= 0 || bounds.width <= 16f || bounds.height <= 14f) return;

            // The divider occupies the last pixels of the cell on its left.
            if (rectTransform.anchorMax.x < 1f)
                bounds.xMax -= NavigationCellSurface.DividerWidth;
            bounds.yMin += 5; bounds.yMax -= 5;
            AddRounded(mesh, bounds, 18, new Color(.48f, .88f, .98f), new Color(.13f, .54f, .78f));
            bounds.xMin += 1.5f; bounds.xMax -= 1.5f;
            bounds.yMin += 1.5f; bounds.yMax -= 1.5f;
            AddRounded(mesh, bounds, 16.5f, new Color(.29f, .72f, .92f), new Color(.075f, .43f, .68f));
        }

        private void AddRounded(VertexHelper mesh, Rect r, float radius, Color top, Color bottom)
        {
            radius = Mathf.Min(radius, Mathf.Min(r.width, r.height) * .5f);
            int start = mesh.currentVertCount;
            AddVertex(mesh, r.center, r, top, bottom);
            const int steps = 8;
            for (int corner = 0; corner < 4; corner++)
            {
                bool right = corner == 0 || corner == 3;
                bool upper = corner < 2;
                var edge = new Vector2(right ? r.xMax : r.xMin, upper ? r.yMax : r.yMin);
                bool outside = right ? rectTransform.anchorMax.x >= 1f : rectTransform.anchorMin.x <= 0f;
                if (!outside)
                {
                    AddVertex(mesh, edge, r, top, bottom);
                    continue;
                }

                var center = edge + new Vector2(right ? -radius : radius, upper ? -radius : radius);
                for (int point = 0; point <= steps; point++)
                {
                    float angle = (corner * 90f + point * 90f / steps) * Mathf.Deg2Rad;
                    AddVertex(mesh, center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius, r, top, bottom);
                }
            }
            int count = mesh.currentVertCount - start - 1;
            for (int i = 0; i < count; i++) mesh.AddTriangle(start, start + 1 + i, start + 1 + (i + 1) % count);
        }

        private void AddVertex(VertexHelper mesh, Vector2 point, Rect r, Color top, Color bottom)
        {
            var vertex = UIVertex.simpleVert;
            vertex.position = point;
            vertex.color = Color.Lerp(bottom, top, Mathf.InverseLerp(r.yMin, r.yMax, point.y)) * color;
            mesh.AddVert(vertex);
        }
    }
}
