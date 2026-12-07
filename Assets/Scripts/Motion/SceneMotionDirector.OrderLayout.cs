using UnityEngine;
using UnityEngine.UI;

namespace CosmicCargo.Motion
{
    public sealed partial class SceneMotionDirector
    {
        [Header("Order target presentation")]
        public Sprite orderStatusSkin;
        [SerializeField] private bool centerVisibleOrderTargets = true;
        private Image[] quantityBadges;
        private Color[] badgeColors;
        private Vector2[] authoredOrderPositions;
        [SerializeField] private RectTransform fitOrderPanel;
        private float fullOrderPanelWidth;
        private Vector2 orderTicketOffset;

        public void ArrangeOrderTargets(int visibleCount)
        {
            int slots = orderIcons?.Length ?? 0;
            if (slots == 0 || !centerVisibleOrderTargets) return;
            var grid = fitOrderPanel ? fitOrderPanel.GetComponent<OrderTicketView>() : null;
            if (grid && grid.CompactGrid)
            {
                grid.ArrangeGrid(visibleCount);
                for (int i = 0; i < slots; i++)
                    if (orderIcons[i] && iconPositions != null) iconPositions[i] = orderIcons[i].transform.localPosition;
                return;
            }
            if (authoredOrderPositions == null || authoredOrderPositions.Length != slots)
            {
                authoredOrderPositions = new Vector2[slots];
                for (int i = 0; i < slots; i++)
                    if (orderIcons[i]) authoredOrderPositions[i] = orderIcons[i].rectTransform.anchoredPosition;
                if (fitOrderPanel)
                {
                    fullOrderPanelWidth = fitOrderPanel.rect.width;
                    var tickets = fitOrderPanel.GetComponent<OrderTicketView>();
                    if (tickets) orderTicketOffset = tickets.TicketOffset;
                }
            }
            int lastVisible = Mathf.Clamp(visibleCount, 1, slots) - 1;
            float removedWidth = authoredOrderPositions[slots - 1].x - authoredOrderPositions[lastVisible].x;
            float shift = -(authoredOrderPositions[0].x + authoredOrderPositions[lastVisible].x) * .5f - orderTicketOffset.x;
            var geometry = fitOrderPanel ? fitOrderPanel.GetComponentInParent<PremiumUiLayout>() : null;
            if (fitOrderPanel && (!geometry || !geometry.PreservesAuthoredGeometry))
                fitOrderPanel.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, fullOrderPanelWidth - removedWidth);
            for (int i = 0; i < slots; i++)
            {
                if (!orderIcons[i]) continue;
                var rect = orderIcons[i].rectTransform;
                rect.anchoredPosition = new Vector2(authoredOrderPositions[i].x + shift,
                    -orderTicketOffset.y);
                if (iconPositions != null) iconPositions[i] = rect.localPosition;
            }
        }
    }
}
