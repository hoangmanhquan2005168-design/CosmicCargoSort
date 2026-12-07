using UnityEngine;
using UnityEngine.UI;

namespace CosmicCargo.Layout
{
    /// <summary>
    /// Căn HUD tài nguyên Home theo cùng mép phải với cột shortcut sự kiện.
    /// Chỉ điều khiển hình học trình bày; không thay đổi Button, dữ liệu hay navigation.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class HomeResourceHeaderLayout : MonoBehaviour
    {
        [Header("Tham chiếu HUD")]
        [SerializeField] private RectTransform content;
        [SerializeField] private RectTransform coinGroup;
        [SerializeField] private RectTransform heartGroup;
        [SerializeField] private RectTransform settingsButton;
        [SerializeField] private RectTransform coinVisual;
        [SerializeField] private RectTransform settingsVisual;
        [SerializeField] private RectTransform eventColumn;
        [SerializeField] private RectTransform homeRoot;

        [Header("Khoảng cách responsive")]
        [SerializeField, Min(0f)] private float coinHeartGap = 26f;
        [SerializeField, Min(0f)] private float minimumEdgeGap = 18f;

        private HorizontalLayoutGroup parentLayout;
        private HorizontalLayoutGroup contentLayout;
        private readonly Vector3[] corners = new Vector3[4];
        private bool resolved;

        private void OnEnable()
        {
            resolved = false;
            ApplyLayout();
        }

        private void LateUpdate() => ApplyLayout();

        private void Resolve()
        {
            if (resolved) return;
            resolved = true;
            content ??= transform.Find("Top HUD Content") as RectTransform;
            parentLayout = GetComponent<HorizontalLayoutGroup>();
            contentLayout = content ? content.GetComponent<HorizontalLayoutGroup>() : null;
            if (content)
            {
                coinGroup ??= content.Find("CoinCounter") as RectTransform;
                heartGroup ??= content.Find("HeartCounter") as RectTransform;
                settingsButton ??= content.Find("SettingsButton") as RectTransform;
            }
            coinVisual ??= FindRect("CoinIcon");
            settingsVisual ??= FindRect("SettingsIcon");
            eventColumn ??= FindRect("Home Event Shortcuts");
            homeRoot ??= FindRect("HomeUI");
        }

        private RectTransform FindRect(string name)
        {
            var go = GameObject.Find(name);
            return go ? go.transform as RectTransform : null;
        }

        private void ApplyLayout()
        {
            Resolve();
            if (!content || !coinGroup || !heartGroup || !settingsButton || !coinVisual ||
                !settingsVisual || !eventColumn || !homeRoot) return;

            Canvas.ForceUpdateCanvases();

            // TopResourceBar previously used two nested HorizontalLayoutGroups to center a
            // fixed preferred width. Disable only those presentation layout drivers so this
            // controller can keep the existing child widths and move their anchors responsively.
            if (parentLayout) parentLayout.enabled = false;
            if (contentLayout) contentLayout.enabled = false;

            Rect rootRect = homeRoot.rect;
            Rect eventBounds = BoundsIn(eventColumn, homeRoot);
            Rect coinBounds = BoundsIn(coinVisual, homeRoot);
            Rect coinGroupBounds = BoundsIn(coinGroup, homeRoot);
            Rect settingsBounds = BoundsIn(settingsVisual, homeRoot);
            Rect settingsGroupBounds = BoundsIn(settingsButton, homeRoot);

            float edgeGap = Mathf.Max(minimumEdgeGap, rootRect.xMax - eventBounds.xMax);
            float targetCoinLeft = rootRect.xMin + edgeGap;
            float targetSettingsRight = eventBounds.xMax;

            // Preserve the authored artwork inset inside each group. This aligns the visible
            // coin/settings art, not the transparent RectTransform padding.
            float coinInset = coinBounds.xMin - coinGroupBounds.xMin;
            float settingsInset = settingsBounds.xMax - settingsGroupBounds.xMax;
            float coinLeft = targetCoinLeft - coinInset;
            float settingsRight = targetSettingsRight - settingsInset;

            float coinWidth = coinGroup.rect.width;
            float heartWidth = heartGroup.rect.width;
            float settingsWidth = settingsButton.rect.width;
            float heartLeft = coinLeft + coinWidth + coinHeartGap;
            float contentLeft = Mathf.Min(coinLeft, heartLeft, settingsRight - settingsWidth);
            float contentRight = Mathf.Max(coinLeft + coinWidth, heartLeft + heartWidth, settingsRight);

            // Convert the desired HomeUI-space bounds into the content parent space so the
            // same formula works with CanvasScaler and Safe Area scaling.
            RectTransform parent = content.parent as RectTransform;
            if (!parent) return;
            Vector3 leftWorld = homeRoot.TransformPoint(new Vector3(contentLeft, 0, 0));
            Vector3 rightWorld = homeRoot.TransformPoint(new Vector3(contentRight, 0, 0));
            Vector3 leftLocal = parent.InverseTransformPoint(leftWorld);
            Vector3 rightLocal = parent.InverseTransformPoint(rightWorld);
            float width = Mathf.Abs(rightLocal.x - leftLocal.x);
            float center = (leftLocal.x + rightLocal.x) * .5f;

            content.anchorMin = content.anchorMax = new Vector2(.5f, .5f);
            content.pivot = new Vector2(.5f, .5f);
            content.anchoredPosition = new Vector2(center, content.anchoredPosition.y);
            content.sizeDelta = new Vector2(width, content.sizeDelta.y);

            SetGroupPosition(coinGroup, coinLeft, homeRoot, content);
            SetGroupPosition(heartGroup, heartLeft, homeRoot, content);
            SetGroupPosition(settingsButton, settingsRight - settingsWidth, homeRoot, content);
        }

        private static void SetGroupPosition(RectTransform group, float left, RectTransform root, RectTransform content)
        {
            Vector3 world = root.TransformPoint(new Vector3(left, 0, 0));
            Vector3 local = content.InverseTransformPoint(world);
            Vector2 p = group.anchoredPosition;
            group.anchorMin = group.anchorMax = new Vector2(0, .5f);
            group.pivot = new Vector2(0, .5f);
            // With a left anchor, anchoredPosition is measured from content.rect.xMin,
            // while InverseTransformPoint returns coordinates around the content pivot.
            // Convert explicitly so the group lands at the requested HomeUI-space edge.
            group.anchoredPosition = new Vector2(local.x - content.rect.xMin, p.y);
        }

        private Rect BoundsIn(RectTransform value, RectTransform root)
        {
            value.GetWorldCorners(corners);
            Vector3 a = root.InverseTransformPoint(corners[0]);
            Vector3 b = root.InverseTransformPoint(corners[2]);
            return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
        }
    }
}
