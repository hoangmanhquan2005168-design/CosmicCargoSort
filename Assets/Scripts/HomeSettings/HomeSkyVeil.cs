using UnityEngine;
using UnityEngine.UI;

namespace CosmicCargo.Home
{
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class HomeSkyVeil : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect rect = GetPixelAdjustedRect();
            Color clear = new Color(color.r, color.g, color.b, 0);
            var vertex = UIVertex.simpleVert;
            vertex.color = clear;
            vertex.position = new Vector2(rect.xMin, rect.yMin);
            mesh.AddVert(vertex);
            vertex.position = new Vector2(rect.xMax, rect.yMin);
            mesh.AddVert(vertex);
            vertex.color = color;
            vertex.position = new Vector2(rect.xMax, rect.yMax);
            mesh.AddVert(vertex);
            vertex.position = new Vector2(rect.xMin, rect.yMax);
            mesh.AddVert(vertex);
            mesh.AddTriangle(0, 1, 2);
            mesh.AddTriangle(0, 2, 3);
        }
    }
}
