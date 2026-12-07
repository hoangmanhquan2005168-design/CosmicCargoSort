using UnityEngine;
using UnityEngine.UI;

namespace CosmicCargo.Motion
{
    /// <summary>Vignette tròn vẽ bằng mesh (không cần sprite): giữa trong suốt, tối dần ra mép. Alpha tổng = color.a.</summary>
    [AddComponentMenu("UI/Radial Vignette")]
    public sealed class UiRadialVignette : MaskableGraphic
    {
        [Tooltip("Bán kính (theo nửa đường chéo) mà từ đó bắt đầu tối dần (0..1).")]
        [SerializeField, Range(0, 1)] private float innerRadius = .45f;
        [Tooltip("Độ tối ở mép ngoài cùng (nhân với color.a).")]
        [SerializeField, Range(0, 1)] private float edgeDarkness = .35f;
        [Tooltip("Số đoạn quanh vòng.")]
        [SerializeField, Range(12, 96)] private int segments = 48;
        [Tooltip("Số vòng gradient giữa bán kính trong và mép.")]
        [SerializeField, Range(1, 8)] private int rings = 4;

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = GetPixelAdjustedRect();
            if (rect.width <= 0 || rect.height <= 0) return;
            Vector2 center = rect.center;
            // Bán kính ngoài phủ tới góc (nửa đường chéo), elip theo tỉ lệ khung.
            float halfDiagonal = Mathf.Sqrt(2f);
            var radii = new float[rings + 2];
            radii[0] = innerRadius * halfDiagonal;
            for (int r = 1; r <= rings + 1; r++) radii[r] = Mathf.Lerp(radii[0], halfDiagonal, r / (float)(rings + 1));
            for (int s = 0; s < segments; s++)
            {
                float a0 = s * Mathf.PI * 2 / segments, a1 = (s + 1) * Mathf.PI * 2 / segments;
                var d0 = new Vector2(Mathf.Cos(a0) * rect.width * .5f, Mathf.Sin(a0) * rect.height * .5f);
                var d1 = new Vector2(Mathf.Cos(a1) * rect.width * .5f, Mathf.Sin(a1) * rect.height * .5f);
                for (int r = 0; r <= rings; r++)
                {
                    float inner = radii[r], outer = radii[r + 1];
                    Color32 ci = Tint(r / (float)(rings + 1)), co = Tint((r + 1) / (float)(rings + 1));
                    int first = mesh.currentVertCount;
                    mesh.AddVert(center + d0 * inner, ci, Vector2.zero);
                    mesh.AddVert(center + d0 * outer, co, Vector2.zero);
                    mesh.AddVert(center + d1 * outer, co, Vector2.zero);
                    mesh.AddVert(center + d1 * inner, ci, Vector2.zero);
                    mesh.AddTriangle(first, first + 1, first + 2);
                    mesh.AddTriangle(first + 2, first + 3, first);
                }
            }
        }

        private Color32 Tint(float t)
        {
            var c = color;
            c.a *= edgeDarkness * t * t;
            return c;
        }
    }
}
