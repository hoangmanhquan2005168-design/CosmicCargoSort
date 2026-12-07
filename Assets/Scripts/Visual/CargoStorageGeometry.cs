using UnityEngine;

// Positions slot containers when capacity changes. Their tray art and item targets are authored children.
[ExecuteAlways, RequireComponent(typeof(RectTransform))]
public sealed class CargoStorageGeometry : MonoBehaviour
{
    public RectTransform[] slots;
    public RectTransform[] targets;
    [Tooltip("Distribute the active slot containers across this panel. Turn off to place each slot manually.")]
    public bool distributeSlots = true;
    public float padding = 18, gutter = 10, verticalPadding = 20;
    public RectTransform rectTransform => (RectTransform)transform;

    public Rect BayRect(int index)
    {
        if (!distributeSlots && slots != null && index >= 0 && index < slots.Length && slots[index])
        {
            var slot = slots[index];
            // Return the actual slot rectangle without any overhanging artwork or item targets.
            var scale = slot.localScale;
            var size = Vector2.Scale(slot.rect.size, new Vector2(Mathf.Abs(scale.x), Mathf.Abs(scale.y)));
            return new Rect((Vector2)slot.localPosition + Vector2.Scale(slot.rect.center, scale) - size * .5f, size);
        }
        var area = rectTransform.rect;
        int count = Mathf.Max(1, slots?.Length ?? GameManager.StorageCapacity);
        float width = (area.width - padding * 2 - gutter * (count - 1)) / count;
        return new Rect(area.xMin + padding + index * (width + gutter), area.yMin + verticalPadding,
            width, area.height - verticalPadding * 2);
    }

    private void OnEnable() => Fit();
    private void OnRectTransformDimensionsChange() => Fit();

    public void Fit()
    {
        if (!distributeSlots || slots == null) return;
        for (int i = 0; i < slots.Length; i++)
        {
            var slot = slots[i];
            if (!slot) continue;
            var bay = BayRect(i);
            slot.anchorMin = slot.anchorMax = new Vector2(.5f, .5f);
            slot.pivot = new Vector2(.5f, .5f);
            slot.anchoredPosition = bay.center - rectTransform.rect.center;
            slot.sizeDelta = bay.size;
        }
    }
}
