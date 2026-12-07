using System;
using System.Collections;
using CosmicCargo.Motion;
using CosmicCargo.Player;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CosmicCargo.Popups
{
    /// <summary>
    /// Presentation-only "Level {n}" confirmation shown by HomePlayNavigation before entering a level.
    /// Reads booster inventory from the player profile and never writes data. Starting the level stays
    /// with the caller (HomePlayNavigation.PlayLevel). Streak rewards, free boosters, booster
    /// pre-selection and "play with ad" have no backing logic yet, so those sections stay inactive.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LevelStartPanel : MonoBehaviour
    {
        [Serializable]
        private sealed class BoosterSlot
        {
            public BoosterKind kind;
            public Image card;
            public Image icon;
            public GameObject badge;
            public TMP_Text count;
            public GameObject freePill;
        }

        [Header("Structure")]
        [SerializeField] private Image overlay;
        [SerializeField] private RectTransform card;
        [SerializeField] private CanvasGroup cardGroup;
        [SerializeField] private TMP_Text title;
        [SerializeField] private Button closeButton;
        [SerializeField] private Button playButton;

        [Header("Boosters (read-only inventory)")]
        [SerializeField] private BoosterSlot[] boosters = new BoosterSlot[0];
        [SerializeField] private Sprite cardNormal, cardSelected, cardDisabled;

        [Header("Sections without backing logic (kept inactive)")]
        [SerializeField] private GameObject streakSection;
        [SerializeField] private GameObject playWithButton;

        [Header("Motion")]
        [SerializeField, Min(0.05f)] private float openSeconds = .2f;
        [SerializeField, Min(0.05f)] private float closeSeconds = .14f;

        private Action pendingPlay;
        private Coroutine transition;
        private GameObject previousSelection;
        private float overlayAlpha = .55f;
        private bool closing;

        public bool IsOpen => gameObject.activeSelf && !closing;

        private static bool Reduced => MotionRuntime.Settings && MotionRuntime.Settings.reducedMotion;

        private void Awake()
        {
            if (overlay) overlayAlpha = overlay.color.a;
            if (closeButton) closeButton.onClick.AddListener(Close);
            if (playButton) playButton.onClick.AddListener(PlaySelected);
            foreach (var back in GetComponentsInChildren<PopupBackHandler>(true)) back.Dismiss = Close;
        }

        /// <summary>Opens the panel for a level. <paramref name="onPlay"/> runs only when CHƠI is pressed.</summary>
        public void Show(int level, Action onPlay)
        {
            pendingPlay = onPlay;
            closing = false;
            if (!gameObject.activeSelf)
                previousSelection = EventSystem.current ? EventSystem.current.currentSelectedGameObject : null;
            gameObject.SetActive(true);
            CosmicCargo.Audio.GameAudio.PlayPopupOpen();
            transform.SetAsLastSibling();
            if (title) CosmicCargo.Home.UiText.Write(title, level > 0 ? "Level " + level : "Level");
            if (streakSection) streakSection.SetActive(false);
            if (playWithButton) playWithButton.SetActive(false);
            RefreshBoosters();
            if (cardGroup) cardGroup.interactable = true;
            if (EventSystem.current && playButton) EventSystem.current.SetSelectedGameObject(playButton.gameObject);
            Restart(Animate(true));
        }

        public void Close()
        {
            if (!gameObject.activeSelf || closing) return;
            closing = true;
            pendingPlay = null;
            if (cardGroup) cardGroup.interactable = false;
            Restart(Animate(false));
        }

        private void PlaySelected()
        {
            if (closing) return;
            var play = pendingPlay;
            pendingPlay = null;
            if (!PopupAnimator.TryClose(gameObject)) HideNow(); // có PopupAnimator: đóng có animation trong lúc chuyển scene
            play?.Invoke();
        }

        private void RefreshBoosters()
        {
            var player = PlayerSession.Data;
            foreach (var slot in boosters)
            {
                if (slot == null) continue;
                int quantity = player != null ? player.BoosterQuantity(slot.kind) : 0;
                bool unlocked = player != null && player.IsBoosterUnlocked(slot.kind);
                bool usable = unlocked && quantity > 0;
                if (slot.card)
                {
                    var sprite = usable ? cardNormal : cardDisabled;
                    if (sprite) slot.card.sprite = sprite;
                    if (cardNormal && cardNormal == cardDisabled)
                        slot.card.color = usable ? Color.white : new Color(.81f, .81f, .83f);
                }
                if (slot.icon)
                {
                    var c = slot.icon.color;
                    c.a = usable ? 1f : .45f;
                    slot.icon.color = c;
                }
                if (slot.badge) slot.badge.SetActive(unlocked);
                if (slot.count) slot.count.text = quantity.ToString();
                if (slot.freePill) slot.freePill.SetActive(false);
            }
        }

        private void Restart(IEnumerator routine)
        {
            if (transition != null) StopCoroutine(transition);
            transition = StartCoroutine(routine);
        }

        private IEnumerator Animate(bool opening)
        {
            float duration = opening ? openSeconds : closeSeconds;
            float startDim = overlay ? overlay.color.a : overlayAlpha;
            float startAlpha = cardGroup ? cardGroup.alpha : 1f;
            float startScale = card ? card.localScale.x : 1f;
            if (opening) { startDim = 0f; startAlpha = 0f; startScale = .9f; }
            // Có PopupAnimator: animator vẽ (mở: controller đặt ngay trạng thái nghỉ bên dưới; đóng: chờ animator xong).
            if (PopupAnimator.Play(gameObject, opening, out var animated)) { if (!opening) yield return animated; } else
            for (float t = 0; t < duration && !Reduced; t += Time.unscaledDeltaTime)
            {
                float k = Mathf.Clamp01(t / duration);
                float e = opening ? MotionRuntime.Ease(k, MotionEase.OutCubic) : MotionRuntime.Ease(k, MotionEase.InOutSine);
                Apply(Mathf.Lerp(startDim, opening ? overlayAlpha : 0f, e),
                      Mathf.Lerp(startAlpha, opening ? 1f : 0f, e),
                      Mathf.Lerp(startScale, opening ? 1f : .96f, e));
                yield return null;
            }
            transition = null;
            if (opening) Apply(overlayAlpha, 1f, 1f);
            else HideNow();
        }

        private void Apply(float dim, float alpha, float scale)
        {
            if (overlay) { var c = overlay.color; c.a = dim; overlay.color = c; }
            if (cardGroup) cardGroup.alpha = alpha;
            if (card) card.localScale = Vector3.one * scale;
        }

        private void HideNow()
        {
            if (transition != null) StopCoroutine(transition);
            transition = null;
            closing = false;
            Apply(overlayAlpha, 1f, 1f);
            gameObject.SetActive(false);
            if (EventSystem.current && previousSelection && previousSelection.activeInHierarchy)
                EventSystem.current.SetSelectedGameObject(previousSelection);
            previousSelection = null;
        }

        private void OnDisable()
        {
            if (transition != null) StopCoroutine(transition);
            transition = null;
            closing = false;
            pendingPlay = null;
        }
    }
}
