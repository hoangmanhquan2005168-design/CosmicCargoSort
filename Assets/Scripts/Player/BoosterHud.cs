using TMPro;
using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CosmicCargo.Player
{
    internal sealed class BoosterHud : MonoBehaviour, IPointerDownHandler, IPointerClickHandler
    {
        private GameManager manager;
        [SerializeField] private BoosterKind kind;
        [SerializeField] private TMP_Text count, status;
        [SerializeField] private Image lockBadge;
        private Button button;
        private BoosterCardView card;
        private float nextRefresh;
        private bool pressedWhileUnavailable;
        private int displayedQuantity = -1;
        private PlayerService observedProfile;
        private Coroutine unlockRoutine;
        private string transientStatus;
        private float transientStatusUntil;
        internal Vector3 AuthoredLayoutScale { get; private set; }

        private void Awake() => AuthoredLayoutScale = transform.localScale;

        internal static void Attach(GameManager owner, Canvas canvas)
        {
            if (!canvas) return;
            foreach (var hud in canvas.GetComponentsInChildren<BoosterHud>(true)) hud.Bind(owner);
        }

        private void Bind(GameManager owner)
        {
            if (button) button.onClick.RemoveListener(Use);
            button = GetComponent<Button>();
            // The status label is optional feedback (SceneMain's shared BoosterStatus text was removed in the layout pass);
            // a missing label must never leave the booster unbound and permanently disabled.
            if (!button || !count) return;
            if (button.targetGraphic) button.targetGraphic.raycastTarget = true;
            manager = owner;
            card = GetComponent<BoosterCardView>();
            if (!lockBadge)
            {
                var child = transform.Find("LockBadge");
                lockBadge = child ? child.GetComponent<Image>() : null;
            }
            displayedQuantity = -1;
            button.onClick.AddListener(Use);
            SyncProfileSubscription();
            Refresh();
        }

        private void OnDestroy()
        {
            if (button) button.onClick.RemoveListener(Use);
            if (observedProfile != null) observedProfile.BoosterUnlocked -= HandleBoosterUnlocked;
            if (unlockRoutine != null) StopCoroutine(unlockRoutine);
        }

        private void Use()
        {
            if (manager.TryUseBooster(kind))
            {
                var motion = GetComponent<CosmicCargo.Motion.UiMotion>();
                if (!motion) motion = gameObject.AddComponent<CosmicCargo.Motion.UiMotion>();
                motion.Pulse(.07f, .34f);
            }
            else
            {
                CosmicCargo.Audio.GameAudio.PlayBoosterUnavailable();
                transientStatus = manager.BoosterUnavailableReason(kind) ?? "Booster unavailable";
                transientStatusUntil = Time.unscaledTime + 1.2f;
            }
            Refresh();
        }

        internal bool IsLocked => manager && PlayerSession.Data != null && !PlayerSession.Data.IsBoosterUnlocked(kind);
        internal bool IsTutorialTarget => manager && manager.IsTutorialBoosterTarget(kind);

        public void OnPointerDown(PointerEventData eventData) => pressedWhileUnavailable = button && !button.interactable;

        public void OnPointerClick(PointerEventData eventData)
        {
            if (pressedWhileUnavailable && !button.interactable && eventData.button == PointerEventData.InputButton.Left) Use();
            pressedWhileUnavailable = false;
        }

        private void Update()
        {
            SyncProfileSubscription();
            if (Time.unscaledTime < nextRefresh) return;
            nextRefresh = Time.unscaledTime + .12f;
            Refresh();
        }

        private void SyncProfileSubscription()
        {
            var profile = PlayerSession.Data;
            if (profile == observedProfile) return;
            if (observedProfile != null) observedProfile.BoosterUnlocked -= HandleBoosterUnlocked;
            observedProfile = profile;
            if (observedProfile != null) observedProfile.BoosterUnlocked += HandleBoosterUnlocked;
        }

        private void HandleBoosterUnlocked(BoosterKind unlocked)
        {
            if (unlocked != kind || !isActiveAndEnabled) return;
            if (unlockRoutine != null) StopCoroutine(unlockRoutine);
            unlockRoutine = StartCoroutine(PlayUnlockReveal());
        }

        private IEnumerator PlayUnlockReveal()
        {
            Vector3 authored = transform.localScale;
            if (lockBadge) lockBadge.gameObject.SetActive(true);
            button.interactable = false;
            CosmicCargo.Audio.GameAudio.PlayBoosterUnlock();
            const float duration = .5f;
            float elapsed = 0;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float bounce = 1f + Mathf.Sin(t * Mathf.PI) * .10f;
                transform.localScale = authored * bounce;
                yield return null;
            }
            transform.localScale = authored;
            unlockRoutine = null;
            Refresh();
        }

        private void Refresh()
        {
            if (!manager || !button) return;
            bool locked = IsLocked;
            button.interactable = !locked && manager.BoosterUnavailableReason(kind) == null;
            if (lockBadge) lockBadge.gameObject.SetActive(locked);
            int quantity = PlayerSession.Data?.BoosterQuantity(kind) ?? 0;
            count.gameObject.SetActive(!locked);
            if (quantity != displayedQuantity)
            {
                displayedQuantity = quantity;
                CosmicCargo.Home.UiText.Write(count, "x" + quantity);
            }
            string feedback = Time.unscaledTime < transientStatusUntil ? transientStatus : manager.BoosterFeedback ?? "";
            if (status && status.text != feedback) CosmicCargo.Home.UiText.Write(status, feedback);
        }
    }
}
