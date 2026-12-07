using System.Collections;
using CosmicCargo.Ads;
using CosmicCargo.Home;
using CosmicCargo.Motion;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CosmicCargo.Revive
{
    /// <summary>
    /// Popup "TIẾP TỤC?" hiện trước màn Thất bại khi hết giờ. Chỉ trình bày + điều phối:
    /// quyết định nằm ở <see cref="ReviveFlow"/>, thay đổi trạng thái ván chơi đi qua các hook của GameManager
    /// (<c>ResumeFromRevive</c> / <c>DeclineRevive</c>). Dữ liệu thẻ "Gần thắng rồi!" chỉ đọc.
    /// Gắn trên object luôn bật; <see cref="panel"/> là gốc popup (có PopupAnimator) được bật/tắt.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ReviveController : MonoBehaviour
    {
        private const string ReviveCopy = "Revive", WatchingCopy = "Watching ad...", NotReadyCopy = "Ad not ready, try again";

        [SerializeField] private ReviveConfig config;
        [SerializeField] private BoardManager board;
        [SerializeField] private GameObject panel;
        [SerializeField] private Button reviveButton;
        [SerializeField] private TMP_Text reviveLabel;
        [SerializeField] private Button closeButton;
        [SerializeField] private TMP_Text chipLabel;
        [Header("Thẻ gần thắng (chỉ đọc dữ liệu ván)")]
        [SerializeField] private GameObject nearWinCard;
        [SerializeField] private Image progressFill;
        [Tooltip("Mỗi ô = icon + số lượng; ô không dùng sẽ tắt.")]
        [SerializeField] private GameObject[] itemSlots = new GameObject[0];
        [SerializeField] private Image[] itemIcons = new Image[0];
        [SerializeField] private TMP_Text[] itemCounts = new TMP_Text[0];
        [SerializeField, Min(0)] private float notReadySeconds = 2f;

        private ReviveFlow flow;
        private IRewardedAdService ads;
        private GameManager game;
        private Coroutine routine, message;

        public ReviveFlow Flow => flow;
        public bool IsShowing => panel && panel.activeSelf;

        private void Awake()
        {
            flow = new ReviveFlow(config ? config.revivesPerLevel : 0, config ? config.seconds : 0);
            ads = GetComponent<IRewardedAdService>();
            if (reviveButton) reviveButton.onClick.AddListener(OnRevive);
            if (closeButton) closeButton.onClick.AddListener(OnDecline);
            if (panel) panel.SetActive(false);
        }

        /// <summary>Hook từ GameManager.LoseGame. true = giữ ván (popup sẽ hiện); false = vào màn Thất bại như cũ.</summary>
        public bool TryOffer(GameManager owner, bool timedOut)
        {
            if (!config || !panel || !owner || !isActiveAndEnabled || flow == null || !flow.TryOffer(timedOut)) return false;
            game = owner;
            Restart(ref routine, ShowAfterDelay());
            return true;
        }

        /// <summary>Màn mới / chơi lại: đặt lại số lần và ẩn popup ngay.</summary>
        public void ResetLevel()
        {
            Stop(ref routine); Stop(ref message);
            flow?.ResetLevel();
            if (panel) panel.SetActive(false);
        }

        private IEnumerator ShowAfterDelay()
        {
            yield return new WaitForSecondsRealtime(config.delayBeforePopup);
            Refresh();
            SetButtons(true);
            UiText.Write(reviveLabel, ReviveCopy);
            panel.SetActive(true);   // PopupAnimator mở trong OnEnable
            routine = null;
        }

        private void Refresh()
        {
            if (chipLabel) chipLabel.text = "+" + Mathf.RoundToInt(config.seconds) + "s";
            var director = MotionRuntime.Director;
            var sprites = director ? director.productSprites : null;
            var demand = game.GetOrderSnapshot();
            int shown = 0;
            for (int i = 0; i < demand.Length && shown < itemIcons.Length; i++)
            {
                if (demand[i].quantity <= 0 || sprites == null || (uint)demand[i].type >= sprites.Length) continue;
                if (itemIcons[shown]) itemIcons[shown].sprite = sprites[(int)demand[i].type];
                if (shown < itemCounts.Length && itemCounts[shown]) itemCounts[shown].text = "x" + demand[i].quantity;
                if (shown < itemSlots.Length && itemSlots[shown]) itemSlots[shown].SetActive(true);
                shown++;
            }
            for (int i = shown; i < itemSlots.Length; i++) if (itemSlots[i]) itemSlots[i].SetActive(false);
            if (nearWinCard) nearWinCard.SetActive(shown > 0);
            if (progressFill)
            {
                int total = board && board.CurrentLevel ? board.CurrentLevel.GetTotalItemCount() : 0;
                int left = board ? board.GetTotalItemCount() : 0;
                float progress = total > 0 ? Mathf.Clamp01(1f - (float)left / total) : 0;
                // Thanh xanh có sẵn (Win_ProgressFill, pill 3-slice neo trái): kéo bề rộng, tối thiểu = hai đầu tròn.
                var fill = progressFill.rectTransform;
                var track = fill.parent as RectTransform;
                float h = fill.rect.height, max = track ? track.rect.width - 2 * fill.anchoredPosition.x : h;
                fill.sizeDelta = new Vector2(Mathf.Lerp(h, Mathf.Max(h, max), progress), fill.sizeDelta.y);
            }
        }

        private void OnRevive()
        {
            if (!flow.BeginAd()) return;
            Stop(ref message);
            SetButtons(false);   // trong lúc xem quảng cáo không tương tác
            UiText.Write(reviveLabel, WatchingCopy);
            if (ads != null) ads.Show(OnAdResult);
            else OnAdResult(RewardedAdResult.NotReady);
        }

        private void OnAdResult(RewardedAdResult result)
        {
            float seconds = flow.OnAdResult(result);
            if (seconds > 0)
            {
                var owner = game;
                Restart(ref routine, CloseThen(() => { if (owner) owner.ResumeFromRevive(seconds); }));
                return;
            }
            SetButtons(true);    // vẫn bấm lại được; X vẫn hoạt động
            Restart(ref message, NotReadyMessage());
        }

        private void OnDecline()
        {
            if (!flow.Decline()) return;
            Stop(ref message);
            SetButtons(false);
            var owner = game;
            Restart(ref routine, CloseThen(() => { if (owner) owner.DeclineRevive(); }));
        }

        private IEnumerator NotReadyMessage()
        {
            UiText.Write(reviveLabel, NotReadyCopy);
            yield return new WaitForSecondsRealtime(notReadySeconds);
            UiText.Write(reviveLabel, ReviveCopy);
            message = null;
        }

        private IEnumerator CloseThen(System.Action then)
        {
            if (PopupAnimator.Play(panel, false, out var closing)) yield return closing;
            panel.SetActive(false);
            routine = null;
            then();
        }

        private void SetButtons(bool on)
        {
            if (reviveButton) reviveButton.interactable = on;
            if (closeButton) closeButton.interactable = on;
        }

        private void Restart(ref Coroutine handle, IEnumerator next)
        {
            if (handle != null) StopCoroutine(handle);
            handle = StartCoroutine(next);
        }

        private void Stop(ref Coroutine handle)
        {
            if (handle != null) StopCoroutine(handle);
            handle = null;
        }

        private void OnDisable()
        {
            Stop(ref routine); Stop(ref message);
        }
    }
}
