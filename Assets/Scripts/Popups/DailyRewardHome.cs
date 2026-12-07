using System.Collections;
using CosmicCargo.Home;
using CosmicCargo.Loading;
using CosmicCargo.Motion;
using CosmicCargo.Player;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace CosmicCargo.Popups
{
    public sealed class DailyRewardHome : MonoBehaviour
    {
        internal const string HomeScene = "Assets/Scenes/Home.unity";
        private static bool startupHandled;

        [SerializeField] internal DailyRewardConfig config;
        [SerializeField] internal PopupTheme theme;
        [SerializeField] internal CosmicHomeSettings settings;
        [SerializeField] internal GameObject panel, badge;
        [SerializeField] internal Button entry, close;
        [SerializeField] internal Image backdrop;
        [SerializeField] internal CanvasGroup cardGroup;
        [SerializeField] internal RectTransform hud, hudContent, safeRoot, designRoot, card, titleBoard;
        [SerializeField] internal RectTransform headerAnchor, rewardGridAnchor, closeButtonAnchor, titleArtwork;
        [SerializeField] internal DailyRewardCalendar calendar;

        private PlayerService player;
        private DailyRewardState visible;
        private GameObject previousSelection;
        private Coroutine transition, claimMotion;
        private bool busy, saveError;
        private int pulsingDay = -1;
        private double refreshAt;
        private Vector3 cardScale;
        private Color backdropTint;

        internal PopupState State { get; private set; }
        private bool HomeReady => gameObject.scene == SceneManager.GetActiveScene() &&
            !SceneManager.GetSceneByPath(LoadingStartup.ScenePath).isLoaded && !UiSceneTransition.Busy;
        private bool SettingsOpen => settings && settings.modal && settings.modal.activeInHierarchy;
        private bool Reduced => (MotionRuntime.Settings ? MotionRuntime.Settings : theme.motion)?.reducedMotion == true;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetSession() => startupHandled = false;

        private void Awake()
        {
            cardScale = card.localScale;
            backdropTint = backdrop.color;
            calendar.BindControls(Close);
            close.GetComponent<PopupBackHandler>().Dismiss = Close;
        }

        private void OnEnable()
        {
            Canvas.willRenderCanvases += Fit;
            SceneManager.activeSceneChanged += SceneChanged;
        }

        private void OnDisable()
        {
            Canvas.willRenderCanvases -= Fit;
            SceneManager.activeSceneChanged -= SceneChanged;
            if (player != null) player.Changed -= ProfileChanged;
            player = null;
            Hide(false);
        }

        private void SceneChanged(Scene previous, Scene next)
        {
            if (next != gameObject.scene) Hide(false);
        }

        private void Fit()
        {
            float hudWidth = hud.rect.width;
            if (hudWidth > 0)
            {
                float hudScale = Mathf.Min(1, hudWidth / hudContent.sizeDelta.x);
                if (!Mathf.Approximately(hudContent.localScale.x, hudScale))
                    hudContent.localScale = Vector3.one * hudScale;
            }
        }

        private void OnApplicationFocus(bool focused)
        {
            if (focused) Refresh();
        }

        private void OnApplicationPause(bool paused)
        {
            if (!paused) Refresh();
        }

        private void ProfileChanged()
        {
            if (!busy) Refresh();
        }

        private void Update()
        {
            if (!HomeReady)
            {
                if (State != PopupState.Closed) Hide(false);
                return;
            }
            if (player == null)
            {
                player = PlayerSession.Data;
                if (player == null) return;
                player.Changed += ProfileChanged;
                Refresh();
            }
            if (State == PopupState.Open) KeepFocus();
            if (Time.realtimeSinceStartupAsDouble < refreshAt) return;
            refreshAt = Time.realtimeSinceStartupAsDouble + 1;
            Refresh();
            if (startupHandled || SettingsOpen) return;
            var state = player.GetDailyReward(config);
            if (!state.CanClaim) startupHandled = true;
            else if (!OtherPopupOpen()) Show(state);
        }

        private static bool OtherPopupOpen()
        {
            var chest = FindFirstObjectByType<LevelChestHome>();
            if (chest && chest.IsOpen) return true;
            foreach (var other in FindObjectsByType<PopupHost>(FindObjectsSortMode.None))
                if (other.IsBlocking || other.QueuedCount != 0) return true;
            return false;
        }

        private void Refresh()
        {
            if (player == null) return;
            var state = player.GetDailyReward(config);
            badge.SetActive(state.CanClaim);
            if (State == PopupState.Closed || busy || (state.Day == visible.Day &&
                state.Collected == visible.Collected && state.Status == visible.Status)) return;
            saveError = false;
            Draw(state);
        }

        public void Open()
        {
            if (player == null || !HomeReady || SettingsOpen || State != PopupState.Closed || OtherPopupOpen()) return;
            Show(player.GetDailyReward(config));
        }

        private void Show(DailyRewardState state)
        {
            startupHandled = true;
            busy = saveError = false;
            visible = default;
            var events = EventSystem.current;
            previousSelection = events ? events.currentSelectedGameObject : null;
            if (events) events.SetSelectedGameObject(null);

            State = PopupState.Opening;
            cardGroup.interactable = false;
            panel.SetActive(true);
            CosmicCargo.Audio.GameAudio.PlayPopupOpen();
            card.localScale = cardScale;
            SetPresentation(0, .90f, 0);
            Fit();
            Draw(state);
            if (Reduced) CompleteOpening();
            else transition = StartCoroutine(Animate(true));
        }

        public void Close()
        {
            if (State != PopupState.Open && State != PopupState.Opening) return;
            if (transition != null) StopCoroutine(transition);
            StopClaimFeedback();
            State = PopupState.Closing;
            cardGroup.interactable = false;
            if (Reduced) Hide(true);
            else transition = StartCoroutine(Animate(false));
        }

        private IEnumerator Animate(bool opening)
        {
            float fromAlpha = cardGroup.alpha, fromScale = card.localScale.x / cardScale.x, fromDim = backdrop.color.a;
            float duration = opening ? Mathf.Max(theme.backdropSeconds, theme.enterSeconds + .04f) : theme.exitSeconds;
            // Có PopupAnimator: animator vẽ; controller đặt trạng thái nghỉ rồi chờ (mở: tới lúc tương tác được; đóng: tới khi xong).
            if (PopupAnimator.Play(panel, opening, out var animated)) { if (opening) SetPresentation(1, 1, backdropTint.a); yield return animated; } else
            for (float elapsed = 0; elapsed < duration && !Reduced; elapsed += Time.unscaledDeltaTime)
            {
                float t = elapsed / duration;
                if (opening)
                {
                    float ease = MotionRuntime.Ease(t, MotionEase.OutCubic);
                    float dim = backdropTint.a * MotionRuntime.Ease(elapsed / theme.backdropSeconds, MotionEase.InOutSine);
                    SetPresentation(ease, MotionRuntime.PopupScale(t), dim);
                }
                else
                {
                    float ease = MotionRuntime.Ease(t, MotionEase.InOutSine);
                    SetPresentation(Mathf.Lerp(fromAlpha, 0, ease), Mathf.Lerp(fromScale, .96f, ease), Mathf.Lerp(fromDim, 0, ease));
                }
                yield return null;
            }
            transition = null;
            if (opening) CompleteOpening();
            else Hide(true);
        }

        private void SetPresentation(float alpha, float scale, float dim)
        {
            cardGroup.alpha = alpha;
            card.localScale = cardScale * scale;
            var tint = backdropTint;
            tint.a = dim;
            backdrop.color = tint;
        }

        private void CompleteOpening()
        {
            State = PopupState.Open;
            SetPresentation(1, 1, backdropTint.a);
            cardGroup.interactable = true;
            KeepFocus();
        }

        private void KeepFocus()
        {
            var events = EventSystem.current;
            if (!events) return;
            var selection = events.currentSelectedGameObject;
            var action = visible.CanClaim && !busy ? calendar.ClaimAction(visible.Collected) : null;
            if (selection != close.gameObject && (!action || selection != action.gameObject))
                events.SetSelectedGameObject(action ? action.gameObject : close.gameObject);
        }

        private void Hide(bool restoreFocus)
        {
            if (transition != null) StopCoroutine(transition);
            transition = null;
            StopClaimFeedback();
            State = PopupState.Closed;
            if (panel && panel.activeSelf) panel.SetActive(false);
            if (restoreFocus && EventSystem.current && HomeReady)
                EventSystem.current.SetSelectedGameObject(previousSelection && previousSelection.activeInHierarchy
                    ? previousSelection : entry.gameObject);
            previousSelection = null;
        }

        private void Draw(DailyRewardState state, string feedback = null)
        {
            bool newOffer = state.CanClaim && !busy && (state.Day != visible.Day || !visible.CanClaim);
            visible = state;
            calendar.Refresh(state, feedback, busy, saveError);
            var next = state.CanClaim && !busy ? calendar.ClaimAction(state.Collected) : close;
            close.navigation = new Navigation
            {
                mode = Navigation.Mode.Explicit, selectOnDown = next, selectOnUp = next,
                selectOnLeft = next, selectOnRight = next
            };
            if (newOffer) calendar.Emphasize(state.Collected);
            if (State == PopupState.Open) KeepFocus();
        }

        public void ClaimAvailableReward() => Claim(visible.Collected);

        public void Claim(int day)
        {
            if (State != PopupState.Open || busy || !visible.CanClaim || day != visible.Collected ||
                !HomeReady || SettingsOpen) return;
            StopClaimFeedback();
            DailyRewardState offer = visible;
            busy = true;
            Draw(offer, "Securing your shipment...");
            PlayerResult result = player.ClaimDailyReward(config, offer);
            var current = player.GetDailyReward(config);
            badge.SetActive(current.CanClaim);
            if (result != PlayerResult.Applied)
            {
                busy = false;
                saveError = result == PlayerResult.SaveFailed;
                Draw(current, saveError ? "Could not save. Please try again." :
                    result == PlayerResult.Invalid ? "Reward is unavailable." : null);
                return;
            }
            CosmicCargo.Audio.GameAudio.PlayRewardClaim();
            var reward = config.schedule[offer.Collected];
            string received = $"+{reward.amount} {reward.Label} collected";
            if (current.Status == DailyRewardStatus.CycleComplete) received += "  /  Cycle complete!";
            if (Reduced)
            {
                busy = false;
                Draw(current, received);
            }
            else
            {
                pulsingDay = offer.Collected;
                claimMotion = StartCoroutine(AnimateClaim(offer.Collected, received));
            }
        }

        private IEnumerator AnimateClaim(int day, string feedback)
        {
            // The grant is already durable. This beat only stages the visual reveal.
            busy = false;
            Draw(player.GetDailyReward(config), feedback);
            const float duration = .36f;
            for (float elapsed = 0; elapsed < duration && !Reduced; elapsed += Time.unscaledDeltaTime)
            {
                calendar.Pulse(day, MotionRuntime.Ease(elapsed / duration, MotionEase.InOutSine));
                yield return null;
            }
            calendar.Pulse(day, 1);
            pulsingDay = -1;
            claimMotion = null;
        }

        private void StopClaimFeedback()
        {
            if (claimMotion != null) StopCoroutine(claimMotion);
            claimMotion = null;
            if (pulsingDay >= 0 && card) calendar.Pulse(pulsingDay, 1);
            pulsingDay = -1;
            busy = false;
        }
    }
}
