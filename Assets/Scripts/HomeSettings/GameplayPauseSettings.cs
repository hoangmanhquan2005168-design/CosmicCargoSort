using System;
using System.Collections;
using CosmicCargo.Motion;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CosmicCargo.Home
{
    public sealed class GameplayPauseSettings : MonoBehaviour
    {
        [Serializable]
        private sealed class PreferenceSwitch
        {
            [SerializeField] private Toggle toggle;
            [SerializeField] private GameObject onVisual;
            [SerializeField] private GameObject offVisual;

            public void SetValue(bool value)
            {
                if (!toggle) return;
                toggle.SetIsOnWithoutNotify(value);
                onVisual.SetActive(value);
                offVisual.SetActive(!value);
            }
        }

        private const string EffectsPreference = CosmicPreferences.Prefix + "GameplayEffects";

        public GameManager gameManager;
        public GameObject modal;
        public CanvasGroup modalFade;
        [SerializeField] private RectTransform panelMotion;
        [SerializeField] private PreferenceSwitch sound, music, vibration, effects;
        public Button resumeButton, restartButton, homeButton, closeButton;
        private CosmicPreferences prefs;
        private Coroutine transition;
        private bool ownsPause, closing, leaving;
        private GameObject previousSelection;
        private Vector3 restingMotionScale;
        private float restingOpacity;
        public bool IsOpen => modal && modal.activeSelf;
        public bool IsClosing => closing;

        private void Awake()
        {
            restingMotionScale = panelMotion.localScale;
            restingOpacity = modalFade.alpha;
            prefs = CosmicPreferences.Instance;
            prefs.Changed += Refresh;
            var director = MotionRuntime.Director;
            if (director && PlayerPrefs.HasKey(EffectsPreference))
            {
                bool reduced = PlayerPrefs.GetInt(EffectsPreference) == 0;
                if (reduced != MotionRuntime.Reduced) director.SetReducedMotion(reduced);
            }
            HideImmediate(false);
            Refresh();
        }

        public void Open()
        {
            if (leaving || closing || IsOpen || !gameManager ||
                !gameManager.CanPauseRun || gameManager.IsPaused || (!gameManager.CanInteract && !(gameManager.HasWon && gameManager.IsPresentationLocked))) return;
            gameManager.SetPaused(true);
            ownsPause = gameManager.IsPaused;
            if (!ownsPause) return;
            modal.SetActive(true);
            CosmicCargo.Audio.GameAudio.PlayPopupOpen();
            modalFade.blocksRaycasts = modalFade.interactable = true;
            if (EventSystem.current && resumeButton)
            {
                previousSelection = EventSystem.current.currentSelectedGameObject;
                EventSystem.current.SetSelectedGameObject(resumeButton.gameObject);
            }
            StopTransition();
            transition = StartCoroutine(ShowAnimation());
        }

        public void Resume()
        {
            if (!IsOpen || closing || leaving) return;
            StopTransition(); closing = true;
            modalFade.interactable = false;
            transition = StartCoroutine(HideAnimation());
        }

        public void Restart()
        {
            if (!IsOpen || closing || leaving || !gameManager || !gameManager.CanPauseRun || UiSceneTransition.Busy) return;
            leaving = true;
            // Existing RestartLevel resets Time.timeScale and cancels cargo before reloading.
            HideImmediate(false);
            gameManager.RestartLevel();
        }

        public void GoHome()
        {
            if (!IsOpen || closing || leaving || !gameManager || !gameManager.IsPaused ||
                !gameManager.CanPauseRun || !UiSceneTransition.Navigate("Home")) return;
            leaving = true;
            ownsPause = false;
            modalFade.interactable = false;
        }

        public void SoundChanged(bool value) { prefs.SetSound(value); if (value) ToggleSound(); }
        public void MusicChanged(bool value) { prefs.SetMusic(value); ToggleSound(); }
        public void VibrationChanged(bool value)
        {
            prefs.SetVibration(value);
            if (value) prefs.PulseImportant();
            ToggleSound();
        }

        public void EffectsChanged(bool value)
        {
            var director = MotionRuntime.Director;
            if (!director) return;
            director.SetReducedMotion(!value);
            PlayerPrefs.SetInt(EffectsPreference, value ? 1 : 0);
            PlayerPrefs.Save();
            Refresh();
            ToggleSound();
        }

        private void Refresh()
        {
            if (!prefs) return;
            sound.SetValue(prefs.Sound);
            music.SetValue(prefs.Music);
            vibration.SetValue(prefs.Vibration);
            effects?.SetValue(!MotionRuntime.Reduced);
        }

        private void Update()
        {
            if (!IsOpen || leaving) return;
            if (!gameManager || !gameManager.CanPauseRun || !gameManager.IsPaused)
            {
                HideImmediate(false); return;
            }
            if (Input.GetKeyDown(KeyCode.Escape) && !closing)
            {
                CosmicCargo.Audio.GameAudio.PlayClick();
                Resume();
            }
        }

        private IEnumerator ShowAnimation()
        {
            float t = 0;
            if (!PopupAnimator.Play(modal, true, out _)) // có PopupAnimator: animator vẽ, controller đặt ngay trạng thái nghỉ
            while (t < .28f && !MotionRuntime.Reduced)
            {
                float k = MotionRuntime.Ease(t / .28f, MotionEase.OutCubic);
                modalFade.alpha = restingOpacity * k;
                panelMotion.localScale = restingMotionScale * MotionRuntime.PopupScale(t / .28f);
                t += Time.unscaledDeltaTime; yield return null;
            }
            modalFade.alpha = restingOpacity;
            panelMotion.localScale = restingMotionScale;
            transition = null;
        }

        private IEnumerator HideAnimation()
        {
            float t = 0, startAlpha = modalFade.alpha;
            Vector3 startScale = panelMotion.localScale;
            if (PopupAnimator.Play(modal, false, out var animatedHide)) yield return animatedHide; else
            while (t < .14f && !MotionRuntime.Reduced)
            {
                float k = Mathf.Clamp01(t / .14f);
                modalFade.alpha = Mathf.Lerp(startAlpha, 0, k);
                panelMotion.localScale = Vector3.Lerp(startScale, restingMotionScale * .97f, k);
                t += Time.unscaledDeltaTime; yield return null;
            }
            transition = null;
            HideImmediate(true);
        }

        private void StopTransition()
        {
            if (transition != null) StopCoroutine(transition);
            transition = null;
        }

        private void HideImmediate(bool resume)
        {
            StopTransition(); closing = false;
            if (modal) modal.SetActive(false);
            if (modalFade) { modalFade.alpha = 0; modalFade.blocksRaycasts = modalFade.interactable = false; }
            if (panelMotion) panelMotion.localScale = restingMotionScale;
            if (resume && ownsPause)
            {
                if (gameManager && gameManager.CanPauseRun) gameManager.SetPaused(false);
                if (previousSelection && previousSelection.activeInHierarchy && EventSystem.current)
                    EventSystem.current.SetSelectedGameObject(previousSelection);
            }
            previousSelection = null;
            ownsPause = false;
        }

        private void ToggleSound() { CosmicCargo.Audio.GameAudio.PlaySettingsToggle(); }
        private void OnDisable() { HideImmediate(Application.isPlaying); }
        private void OnDestroy() { if (prefs) prefs.Changed -= Refresh; }
    }
}
