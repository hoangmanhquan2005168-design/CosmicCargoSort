using System.Collections;
using CosmicCargo.Home;
using CosmicCargo.Motion;
using CosmicCargo.Player;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CosmicCargo.Popups
{
    public sealed class LevelChestHome : MonoBehaviour
    {
        [SerializeField] private LevelChestConfig config;
        [SerializeField] private GameObject panel, dailyPanel, readyBadge, closedChest, openedChest;
        [SerializeField] private Button shortcut, close, open;
        [Tooltip("Tùy chọn: thanh tiến độ nhỏ trên nút rương ở Home. Để trống nếu nút không có thanh.")]
        [SerializeField] private LevelChestProgressView shortcutProgress;
        [SerializeField] private LevelChestProgressView panelProgress;
        [SerializeField] private RectTransform lid;
        [SerializeField] private CanvasGroup rewardReveal;
        private const float DimDuration = .16f, LidDelay = .34f, LidDuration = .42f;
        private PlayerService player;
        private Coroutine opening;
        private Image backdrop;
        private CanvasGroup content;
        private TMP_Text claimLabel;
        private float backdropAlpha;
        private bool claiming;
        private Vector2 lidRest;
        private GameObject previousSelection;

        internal bool IsOpen => panel && panel.activeSelf;

        private void Awake()
        {
            lidRest = lid.anchoredPosition;
            backdrop = panel.GetComponent<Image>();
            backdropAlpha = backdrop.color.a;
            content = open.transform.parent.GetComponent<CanvasGroup>();
            claimLabel = open.GetComponentInChildren<TMP_Text>(true);
            var back = open.GetComponent<PopupBackHandler>();
            if (back) back.Dismiss = Close;
        }

        private void OnDisable()
        {
            if (player != null) player.Changed -= Refresh;
            player = null;
            if (opening != null) StopCoroutine(opening);
            opening = null;
            claiming = false;
            if (panel) panel.SetActive(false);
        }

        private void Start() => BindProfile();

        private void BindProfile()
        {
            if (player == PlayerSession.Data) return;
            if (player != null) player.Changed -= Refresh;
            player = PlayerSession.Data;
            if (player != null) player.Changed += Refresh;
            Refresh();
        }

        public void Show()
        {
            if (IsOpen || (dailyPanel && dailyPanel.activeSelf) || UiSceneTransition.Busy) return;
            foreach (var host in FindObjectsByType<PopupHost>(FindObjectsSortMode.None))
                if (host.IsBlocking) return;
            BindProfile();
            if (player == null || !player.GetLevelChest(config).CanOpen) return;
            var events = EventSystem.current;
            if (events)
            {
                previousSelection = events.currentSelectedGameObject;
                events.SetSelectedGameObject(null);
            }
            closedChest.SetActive(true);
            openedChest.SetActive(false);
            open.interactable = false;
            open.gameObject.SetActive(false);
            DrawOpening(0);
            ApplyEntrance(0);
            panel.SetActive(true);
            CosmicCargo.Audio.GameAudio.PlayPopupOpen();
            if (MotionRuntime.Reduced) FinishReveal();
            else opening = StartCoroutine(AnimateOpen());
        }

        public void Close()
        {
            if (IsOpen && opening == null && !claiming) CompleteClose();
        }

        private void CompleteClose()
        {
            panel.SetActive(false);
            var events = EventSystem.current;
            if (events) events.SetSelectedGameObject(previousSelection ? previousSelection : shortcut.gameObject);
            previousSelection = null;
        }

        public void Open()
        {
            if (!IsOpen || opening != null || claiming || !open.IsActive() || !open.IsInteractable() ||
                player == null || !player.GetLevelChest(config).CanOpen) return;
            claiming = true;
            open.interactable = false;
            var result = player.OpenLevelChest(config);
            claiming = false;
            if (result == PlayerResult.Applied)
            {
                Refresh();
                CosmicCargo.Audio.GameAudio.PlayRewardClaim();
                CompleteClose();
            }
            else if (player.GetLevelChest(config).CanOpen)
            {
                UiText.Write(claimLabel, "Retry");
                open.interactable = true;
            }
            else CompleteClose();
        }

        private IEnumerator AnimateOpen()
        {
            for (float age = 0; age < LidDelay + LidDuration && !MotionRuntime.Reduced; age += Time.unscaledDeltaTime)
            {
                ApplyEntrance(age);
                if (age >= LidDelay)
                {
                    closedChest.SetActive(false);
                    openedChest.SetActive(true);
                    DrawOpening(MotionRuntime.Ease((age - LidDelay) / LidDuration, MotionEase.OutCubic));
                }
                yield return null;
            }
            opening = null;
            FinishReveal();
        }

        private void ApplyEntrance(float age)
        {
            var color = backdrop.color;
            color.a = backdropAlpha * Mathf.Clamp01(age / DimDuration);
            backdrop.color = color;
            content.alpha = Mathf.InverseLerp(DimDuration, LidDelay, age);
        }

        private void FinishReveal()
        {
            ApplyEntrance(LidDelay);
            closedChest.SetActive(false);
            openedChest.SetActive(true);
            DrawOpening(1);
            UiText.Write(claimLabel, "Claim");
            open.gameObject.SetActive(true);
            open.interactable = true;
            if (EventSystem.current) EventSystem.current.SetSelectedGameObject(open.gameObject);
        }

        private void DrawOpening(float t)
        {
            lid.anchoredPosition = lidRest + new Vector2(-10, 42) * t;
            lid.localRotation = Quaternion.Euler(0, 0, 9 * t);
            rewardReveal.alpha = t;
            rewardReveal.transform.localScale = Vector3.one * Mathf.Lerp(.66f, 1, t);
        }

        private void Refresh()
        {
            if (claiming) return;
            var state = player?.GetLevelChest(config) ?? default;
            if (shortcutProgress) shortcutProgress.Show(player); // Nút rương ở Home không có thanh tiến độ: field tùy chọn.
            if (panelProgress) panelProgress.Show(player);
            readyBadge.SetActive(state.CanOpen);
        }
    }
}
