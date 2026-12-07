using System;
using System.Collections.Generic;
using CosmicCargo.Motion;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace CosmicCargo.Popups
{
    [DisallowMultipleComponent]
    public sealed class PopupHost : MonoBehaviour
    {
        internal const float ReferenceWidth = 720f;
        private const int QueueLimit = 12;
        private static PopupHost owner;
        public PopupTheme theme;
        private readonly List<PopupRequest> pending = new();
        private PopupRequest active;
        private PopupView view;
        private Canvas overlay;
        private RectTransform safeRoot;
        private Image backdrop;
        private GameObject previousSelection;
        private Action afterClose;
        private float elapsed;
        private float closeAlpha, closeScale, closeDim;
        private Rect viewport, safe;
#if UNITY_EDITOR
        private Rect? previewViewport, previewSafe;
#endif

        public PopupState State { get; private set; }
        public bool IsBlocking => State != PopupState.Closed;
        public string ActiveId => active?.Id;
        public int QueuedCount => pending.Count;
        private bool Reduced => (MotionRuntime.Settings ? MotionRuntime.Settings : theme.motion)?.reducedMotion == true;
        private bool CanPresent => isActiveAndEnabled && theme && gameObject.scene == SceneManager.GetActiveScene() &&
                                   !UiSceneTransition.Busy && (!owner || owner == this);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ClearOwner() => owner = null;

        private void OnEnable() => SceneManager.activeSceneChanged += OnSceneChanged;

        private void OnDisable()
        {
            SceneManager.activeSceneChanged -= OnSceneChanged;
            CancelAll();
        }

        private void OnDestroy()
        {
            if (overlay) Destroy(overlay.gameObject);
        }

        public bool Show(PopupRequest request)
        {
            if (request == null || !CanPresent || pending.Count >= QueueLimit || active?.Id == request.Id ||
                pending.Exists(item => item.Id == request.Id)) return false;

            int before = pending.FindIndex(item => item.Priority < request.Priority);
            if (before < 0) pending.Add(request);
            else pending.Insert(before, request);
            if (!IsBlocking) OpenNext();
            return true;
        }

        public bool Close() => BeginClose(null);

        public bool TryBack() => State == PopupState.Open && active.AllowBack && BeginClose(null);

        public void CancelAll()
        {
            pending.Clear();
            afterClose = null;
            ClearActive();
        }

        private void OpenNext()
        {
            if (pending.Count == 0 || !CanPresent) return;
            EnsureOverlay();
            owner = this;
            active = pending[0];
            pending.RemoveAt(0);
            var events = EventSystem.current;
            previousSelection = events ? events.currentSelectedGameObject : null;
            if (events) events.SetSelectedGameObject(null);
            overlay.gameObject.SetActive(true);
            view = new PopupView(safeRoot, theme, active, RunAction, () => Close(), () => TryBack());
            CosmicCargo.Audio.GameAudio.BindButtons(overlay.gameObject);
            CosmicCargo.Audio.GameAudio.PlayPopupOpen();
            viewport = default;
            Fit();
            elapsed = 0;
            State = PopupState.Opening;
            ApplyEntrance(0);
            if (Reduced) CompleteOpening();
        }

        private void RunAction(PopupAction action)
        {
            if (State != PopupState.Open || (action == active.Primary && !view.Primary.IsInteractable())) return;
            if (action.CloseOnInvoke) BeginClose(action.Invoke);
            else
                try { action.Invoke?.Invoke(); }
                catch (Exception exception) { Debug.LogException(exception, this); }
        }

        internal void SetPrimary(string requestId, string label, bool enabled)
        {
            if (active?.Id != requestId || view == null) return;
            view.SetPrimary(label, enabled);
            if (State == PopupState.Open) KeepFocus();
        }

        private bool BeginClose(Action callback)
        {
            if (State != PopupState.Open && State != PopupState.Opening) return false;
            afterClose = callback;
            closeAlpha = view.Group.alpha;
            closeScale = view.Card.localScale.x;
            closeDim = backdrop.color.a;
            view.Group.interactable = false;
            State = PopupState.Closing;
            elapsed = 0;
            if (Reduced) FinishClosing();
            return true;
        }

        private void Update()
        {
            if (!IsBlocking) return;
            if (!CanPresent)
            {
                CancelAll();
                return;
            }
            Fit();
            elapsed += Time.unscaledDeltaTime;
            switch (State)
            {
                case PopupState.Opening:
                    ApplyEntrance(elapsed);
                    if (Reduced || elapsed >= EntranceSeconds) CompleteOpening();
                    break;
                case PopupState.Open:
                    KeepFocus();
                    break;
                case PopupState.Closing:
                    float t = MotionRuntime.Ease(elapsed / theme.exitSeconds, MotionEase.InOutSine);
                    view.Group.alpha = Mathf.Lerp(closeAlpha, 0, t);
                    view.Card.localScale = Vector3.one * Mathf.Lerp(closeScale, .96f, t);
                    SetDim(Mathf.Lerp(closeDim, 0, t));
                    if (Reduced || elapsed >= theme.exitSeconds) FinishClosing();
                    break;
            }
        }

        private float EntranceSeconds => Mathf.Max(theme.backdropSeconds,
            theme.enterSeconds + (active.Family == PopupFamily.Reward ? .04f : 0));

        private void ApplyEntrance(float seconds)
        {
            float t = Mathf.Clamp01(seconds / EntranceSeconds);
            float ease = MotionRuntime.Ease(t, MotionEase.OutCubic);
            view.Group.alpha = ease;
            view.Card.localScale = Vector3.one * MotionRuntime.PopupScale(t);
            SetDim(theme.dim.a * MotionRuntime.Ease(seconds / theme.backdropSeconds, MotionEase.InOutSine));
        }

        private void CompleteOpening()
        {
            State = PopupState.Open;
            view.Group.alpha = 1;
            view.Group.interactable = true;
            view.Card.localScale = Vector3.one;
            SetDim(theme.dim.a);
            KeepFocus();
        }

        private void KeepFocus()
        {
            var events = EventSystem.current;
            if (!events) return;
            var selected = events.currentSelectedGameObject;
            if (!selected || !selected.transform.IsChildOf(view.Card) ||
                (selected == view.Primary.gameObject && !view.Primary.IsInteractable()))
                events.SetSelectedGameObject(view.FocusTarget.gameObject);
        }

        private void FinishClosing()
        {
            var callback = afterClose;
            afterClose = null;
            ClearActive();
            try { callback?.Invoke(); }
            catch (Exception exception) { Debug.LogException(exception, this); }
            if (this && !IsBlocking) OpenNext();
        }

        private void ClearActive()
        {
            State = PopupState.Closed;
            active = null;
            if (view != null)
            {
                if (view.Card)
                {
                    view.Card.gameObject.SetActive(false);
                    Destroy(view.Card.gameObject);
                }
                view = null;
            }
            if (overlay) overlay.gameObject.SetActive(false);
            if (owner == this) owner = null;
            var events = EventSystem.current;
            if (previousSelection && previousSelection.activeInHierarchy && events &&
                gameObject.scene == SceneManager.GetActiveScene() && !UiSceneTransition.Busy)
                events.SetSelectedGameObject(previousSelection);
            previousSelection = null;
        }

        private void OnSceneChanged(Scene previous, Scene next)
        {
            if (next != gameObject.scene) CancelAll();
        }

        private void EnsureOverlay()
        {
            if (overlay) return;
            var root = new GameObject("Popup Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            SceneManager.MoveGameObjectToScene(root, gameObject.scene);
            overlay = root.GetComponent<Canvas>();
            overlay.renderMode = RenderMode.ScreenSpaceOverlay;
            overlay.sortingOrder = 30000;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(ReferenceWidth, 1280);
            scaler.matchWidthOrHeight = 0;

            backdrop = PopupView.Image("Modal Backdrop", root.transform, null, theme.dim, true);
            PopupView.Stretch(backdrop.rectTransform);
            var outside = backdrop.gameObject.AddComponent<Button>();
            outside.transition = Selectable.Transition.None;
            outside.navigation = new Navigation { mode = Navigation.Mode.None };
            outside.onClick.AddListener(() =>
            {
                if (State == PopupState.Open && active.DismissOnBackdrop) Close();
            });
            safeRoot = PopupView.Rect("Popup Safe Area", root.transform);
            PopupView.Stretch(safeRoot);
        }

        private void SetDim(float alpha)
        {
            var tint = theme.dim;
            tint.a = alpha;
            backdrop.color = tint;
        }

        private void Fit()
        {
            Rect nextViewport = overlay.pixelRect;
            Rect nextSafe = Screen.safeArea;
#if UNITY_EDITOR
            if (previewViewport.HasValue)
            {
                nextViewport = previewViewport.Value;
                nextSafe = previewSafe.Value;
            }
#endif
            if (nextViewport.width <= 0 || nextViewport.height <= 0 || (nextViewport == viewport && nextSafe == safe)) return;
            viewport = nextViewport;
            safe = nextSafe;
            Vector2 min = (safe.min - viewport.min) / viewport.size;
            Vector2 max = (safe.max - viewport.min) / viewport.size;
            min = new Vector2(Mathf.Clamp01(min.x), Mathf.Clamp01(min.y));
            max = new Vector2(Mathf.Clamp01(max.x), Mathf.Clamp01(max.y));
            if (max.x <= min.x || max.y <= min.y) { min = Vector2.zero; max = Vector2.one; }
            safeRoot.anchorMin = min;
            safeRoot.anchorMax = max;
            view.Fit((max - min) * viewport.size * (720f / viewport.width));
        }

#if UNITY_EDITOR
        public void SetEditorViewport(Rect pixels, Rect safePixels)
        {
            previewViewport = pixels;
            previewSafe = safePixels;
            if (view != null) Fit();
        }
#endif
    }
}
