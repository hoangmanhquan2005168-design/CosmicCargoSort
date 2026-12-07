using UnityEngine;

[ExecuteAlways]
public class ShelfLayout : MonoBehaviour
{
    public float spacing = ShelfVisualStandard.RowPitch;

    private void OnValidate()
    {
        Arrange();
    }

    public void Arrange()
    {
        spacing=ShelfVisualStandard.RowPitch;
        int count = transform.childCount;

        float startZ = (count - 1) * spacing / 2f;

        for (int i = 0; i < count; i++)
        {
            Transform row = transform.GetChild(i);

            row.localPosition = new Vector3(
                0,
                0,
                startZ - i * spacing
            );
        }
    }
}
