using UnityEngine;
using TMPro;

[ExecuteAlways]
public class CurvedText : MonoBehaviour
{
    public float curve = 0.05f;

    TMP_Text text;

    void OnEnable()
    {
        text = GetComponent<TMP_Text>();
    }

    void LateUpdate()
    {
        text.ForceMeshUpdate();

        var info = text.textInfo;

        for (int i = 0; i < info.characterCount; i++)
        {
            if (!info.characterInfo[i].isVisible) continue;

            int mat = info.characterInfo[i].materialReferenceIndex;
            int v = info.characterInfo[i].vertexIndex;

            var vertices = info.meshInfo[mat].vertices;

            float x = (vertices[v].x + vertices[v + 2].x) * 0.5f;

            // Cung tròn nông: tâm cao, hai bên thấp
            float y = -curve * x * x;

            for (int j = 0; j < 4; j++)
                vertices[v + j].y += y;
        }

        for (int i = 0; i < info.meshInfo.Length; i++)
        {
            info.meshInfo[i].mesh.vertices = info.meshInfo[i].vertices;
            text.UpdateGeometry(info.meshInfo[i].mesh, i);
        }
    }
}