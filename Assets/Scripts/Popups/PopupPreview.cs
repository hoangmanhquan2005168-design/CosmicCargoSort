#if UNITY_EDITOR
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CosmicCargo.Popups
{
    public sealed class PopupPreview : MonoBehaviour
    {
        public const string ScenePath = "Assets/Scenes/PopupFrameworkPreview.unity";
        public PopupHost host;
        public PopupTheme theme;
        public Camera previewCamera;
        public Sprite background, booster, coins, reward;
        public int ActionCount { get; private set; }
        public int UnderlyingCount { get; private set; }
        private TMP_Text feedback;

        private void Awake()
        {
            var root = PopupView.Rect("Preview Stage", transform);
            var canvas = root.gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = previewCamera;
            canvas.planeDistance = 2;
            root.gameObject.AddComponent<GraphicRaycaster>();
            var scaler = root.gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(720, 1280);
            scaler.matchWidthOrHeight = 0;
            var back = PopupView.Image("Orbital Backdrop", root, background, Color.white);
            PopupView.Stretch(back.rectTransform);
            var cover = back.gameObject.AddComponent<AspectRatioFitter>();
            cover.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            cover.aspectRatio = background.rect.width / background.rect.height;

            Label(root, "Preview Heading", "ORBITAL UI LAB", 44, .84f, 62, theme.cyan);
            Label(root, "Preview Subtitle", "Popup design preview", 30, .79f, 48, Color.white);
            feedback = Label(root, "Preview Feedback", "Demo data only", 27, .14f, 54, Color.white);
            PreviewButton(root, "System", .44f, PopupFamily.System);
            PreviewButton(root, "Action", .37f, PopupFamily.Action);
            PreviewButton(root, "Reward", .30f, PopupFamily.Reward);
        }

        public PopupRequest Example(PopupFamily family)
        {
            return family switch
            {
                PopupFamily.Action => new PopupRequest("preview.action", family, "Gravity Shuffle",
                    "Rearrange the cargo on your shelves.",
                    new PopupAction("Get booster", () => Result("Booster confirmed in preview")),
                    new PopupAction("Cancel", () => Result("Booster declined")),
                    hero: booster, value: "50 coins", detail: "1 booster charge", valueIcon: coins),
                PopupFamily.Reward => new PopupRequest("preview.reward", family, "Cargo secured!",
                    "Your crew delivered the cargo.",
                    new PopupAction("Claim reward", () => Result("Reward claimed in preview")),
                    priority: PopupPriority.Passive, hero: reward, value: "250 coins", valueIcon: coins),
                _ => new PopupRequest("preview.system", family, "Leave this run?",
                    "Unfinished cargo will be lost.",
                    new PopupAction("Stay", () => Result("Stay selected")),
                    new PopupAction("Leave run", () => Result("Leave confirmed in preview")),
                    detail: "Your saved progress is safe.", dismissOnBackdrop: true)
            };
        }

        private void Result(string message)
        {
            ActionCount++;
            CosmicCargo.Home.UiText.Write(feedback, message);
        }

        private void PreviewButton(Transform root, string title, float y, PopupFamily family)
        {
            var button = PopupView.MakeButton($"Preview {title}", root, theme.secondary);
            var rect = (RectTransform)button.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(.5f, y);
            rect.sizeDelta = new Vector2(340, 70);
            var label = PopupView.Text("Label", rect, theme, title, 33, theme.ink);
            PopupView.Stretch(label.rectTransform);
            button.onClick.AddListener(() =>
            {
                UnderlyingCount++;
                host.Show(Example(family));
            });
        }

        private TMP_Text Label(Transform root, string name, string value, int size, float y, float height, Color color)
        {
            var label = PopupView.Text(name, root, theme, value, size, color);
            label.rectTransform.anchorMin = label.rectTransform.anchorMax = new Vector2(.5f, y);
            label.rectTransform.sizeDelta = new Vector2(580, height);
            return label;
        }
    }
}
#endif
