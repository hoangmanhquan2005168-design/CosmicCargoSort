using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Presentation-only: draws a ticket card behind each order target. Order logic keeps owning the
/// icons (sprite, visibility, position, motion); this only mirrors their position/visibility/alpha
/// onto the tickets and shows the "done" ticket when the existing completion mark is active.
/// </summary>
[DisallowMultipleComponent]
public sealed class OrderTicketView : MonoBehaviour
{
    [SerializeField] private Image[] icons = new Image[0];
    [SerializeField] private Image[] tickets = new Image[0];
    [SerializeField] private GameObject[] completionMarks = new GameObject[0];
    [SerializeField] private Sprite ticketNormal, ticketDone;
    [Tooltip("Ticket centre relative to its icon, in the icon's parent space.")]
    [SerializeField] private Vector2 offset = new Vector2(48f, 0f);
    public Vector2 TicketOffset => offset;
    [Tooltip("Xếp 1–4 thẻ trên một hàng, căn giữa theo OrderPanel; luôn dự phòng một hàng đầy đủ.")]
    [SerializeField] private bool compactGrid;
    [SerializeField] private Vector2 gridGap = new Vector2(12f, 12f);
    public bool CompactGrid => compactGrid;
    private int gridCount = -1;
    private Rect lastGridBounds;
    public Rect ReservedGridBounds
    {
        get
        {
            var panel = (RectTransform)transform;
            var safe = panel.parent as RectTransform;
            var card = tickets.Length > 0 && tickets[0] ? tickets[0].rectTransform.rect.size : new Vector2(208,120);
            float width = card.x * 4 + gridGap.x * 3;
            Vector3 min = safe.InverseTransformPoint(panel.TransformPoint(new Vector3(-width * .5f, -card.y * .5f)));
            Vector3 max = safe.InverseTransformPoint(panel.TransformPoint(new Vector3(width * .5f, card.y * .5f)));
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }
    }
    public void ArrangeGrid(int count)
    {
        if (!compactGrid || !transform.parent) return;
        Rect reserve = ReservedGridBounds;
        gridCount = count;
        lastGridBounds = reserve;
        var card = tickets.Length > 0 && tickets[0] ? tickets[0].rectTransform.rect.size : new Vector2(208,120);
        for (int i = 0; i < icons.Length; i++)
        {
            if (!icons[i]) continue;
            float x = (i - (Mathf.Clamp(count, 1, 4) - 1) * .5f) * (card.x + gridGap.x);
            icons[i].rectTransform.anchoredPosition = new Vector2(x, 0f) - offset;
        }
    }

    private void LateUpdate()
    {
        if (compactGrid && (gridCount < 0 || lastGridBounds != ReservedGridBounds))
        {
            int visible = gridCount;
            if (visible < 0)
            {
                visible = 0;
                foreach (var icon in icons) if (icon && icon.enabled) visible++;
            }
            ArrangeGrid(visible);
        }
        int count = Mathf.Min(icons.Length, tickets.Length);
        for (int i = 0; i < count; i++)
        {
            var icon = icons[i];
            var ticket = tickets[i];
            if (!icon || !ticket) continue;

            bool visible = icon.enabled && icon.gameObject.activeInHierarchy;
            if (ticket.enabled != visible) ticket.enabled = visible;
            if (!visible) continue;

            ticket.rectTransform.anchoredPosition = icon.rectTransform.anchoredPosition + offset;

            bool done = i < completionMarks.Length && completionMarks[i] && completionMarks[i].activeInHierarchy;
            var sprite = done && ticketDone ? ticketDone : ticketNormal;
            if (sprite && ticket.sprite != sprite) ticket.sprite = sprite;
            Color color = done && !ticketDone ? new Color(.83f, 1f, .82f) : Color.white;
            color.a = icon.color.a;
            if (ticket.color != color) ticket.color = color;
        }
    }
}
