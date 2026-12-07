using UnityEngine;

[ExecuteAlways]
public class RowLayout : MonoBehaviour
{
    public float spacing = ShelfVisualStandard.ColumnPitch;

    private void OnValidate()
    {
        // Imported prefab assets can validate before their parent components are resolved.
        if (gameObject.scene.IsValid())
            Arrange();
    }
    private void OnEnable()
    {
        if (gameObject.scene.IsValid())
            Arrange();
    }

    public void Arrange()
    {
        // This utility is shared by cabinet rows AND the three Points inside one Cell.
        bool containsPoints = GetComponentInParent<Cell>(true) != null ||
            (transform.childCount > 0 && transform.GetChild(0).GetComponent<SpawnPoint>() != null);
        spacing = containsPoints ? ShelfVisualStandard.PointSpacing : ShelfVisualStandard.ColumnPitch;
        int count = transform.childCount;

        float startX = -(count - 1) * spacing / 2f;

        for (int i = 0; i < count; i++)
        {
            Transform cell = transform.GetChild(i);

            cell.localPosition = new Vector3(
                startX + i * spacing,
                0,
                0
            );
        }
    }
}
