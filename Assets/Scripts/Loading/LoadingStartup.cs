using System;
using System.Collections;
using CosmicCargo.Player;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace CosmicCargo.Loading
{
    [DisallowMultipleComponent]
    public sealed class LoadingStartup : MonoBehaviour
    {
        public const string ScenePath = "Assets/Scenes/Loading.unity";
        private const string HomePath = "Assets/Scenes/Home.unity";
        private const float SaveReady = .2f;
        private const float HomePrepared = .95f;
#if UNITY_EDITOR
        public static bool EditorArtworkPreview { get; set; }
#endif
        private LoadingPresentation presentation;
        private Button retry;
        private EventSystem retryInput;
        private bool running;
        private bool paused;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AttachToFirstScene()
        {
#if UNITY_EDITOR
            if (EditorArtworkPreview)
            {
                EditorArtworkPreview = false;
                return;
            }
#endif
            if (SceneManager.GetActiveScene().path != ScenePath) return;
            var screen = FindFirstObjectByType<LoadingPresentation>();
            if (!screen)
            {
                Debug.LogError("Loading scene is missing its presentation controller.");
                return;
            }

            var startup = screen.gameObject.AddComponent<LoadingStartup>();
            startup.presentation = screen;
            startup.Begin();
        }

        private void Begin()
        {
            if (running) return;
            running = true;
            if (retry) retry.gameObject.SetActive(false);
            if (retryInput) retryInput.gameObject.SetActive(false);
            presentation.ShowIndeterminate();
            StartCoroutine(Run());
        }

        private IEnumerator Run()
        {
            // Give the first Loading frame a chance to render before starting work.
            yield return null;
            if (!Application.CanStreamedLevelBeLoaded(HomePath))
            {
                Fail("Home is missing from this build.", false);
                yield break;
            }

            while (paused) yield return null;
            if (PlayerSession.Data == null)
            {
                var read = PlayerSession.ReadStartupSave();
                while (!read.IsCompleted || paused) yield return null;

                string error;
                try
                {
                    var result = read.GetAwaiter().GetResult();
                    error = PlayerSession.FinishStartupSave(result.store, result.loaded);
                }
                catch (Exception exception)
                {
                    Debug.LogWarning($"Startup initialization failed ({exception.GetType().Name}).");
                    error = "Could not initialize the game.";
                }
                if (error != null)
                {
                    Fail(error, true);
                    yield break;
                }
            }
            presentation.ReportProgress(SaveReady);

            var loading = gameObject.scene;
            var home = SceneManager.GetSceneByPath(HomePath);
            presentation.HoldAboveHome();
            if (!home.isLoaded)
            {
                // Additive loading keeps the presentation visible until Home has run its setup.
                // Activation stays enabled so this operation never holds Unity's scene queue.
                AsyncOperation load = null;
                try { load = SceneManager.LoadSceneAsync(HomePath, LoadSceneMode.Additive); }
                catch (Exception exception)
                {
                    Debug.LogWarning($"Home load could not start ({exception.GetType().Name}).");
                }
                if (load == null)
                {
                    Fail("Could not open Home.", true);
                    yield break;
                }
                while (!load.isDone)
                {
                    presentation.ReportProgress(Mathf.Lerp(SaveReady, HomePrepared,
                        Mathf.Clamp01(load.progress / .9f)));
                    yield return null;
                }
                home = SceneManager.GetSceneByPath(HomePath);
            }

            while (paused) yield return null;
            if (!home.isLoaded || !SceneManager.SetActiveScene(home))
            {
                Fail("Could not activate Home.", !home.isLoaded);
                yield break;
            }

            presentation.ReportProgress(HomePrepared);
            yield return null;
            while (paused) yield return null;
            presentation.Complete();
            // Home is already active. Only the loading overlay waits for its visual handoff.
            while (paused || !presentation.IsReadyToRetire) yield return null;
            SceneManager.UnloadSceneAsync(loading);
        }

        private void Fail(string message, bool canRetry)
        {
            Debug.LogWarning(message);
            running = false;
            presentation.ShowFailure(message);
            if (!canRetry) return;
            if (!retry)
            {
                retry = presentation.RetryButton;
                retry.onClick.AddListener(Begin);
                retryInput = retry.GetComponentInParent<Canvas>().GetComponentInChildren<EventSystem>(true);
            }
            retry.gameObject.SetActive(true);
            retryInput.gameObject.SetActive(true);
            retryInput.SetSelectedGameObject(retry.gameObject);
        }

        private void OnApplicationPause(bool value) => paused = value;
    }
}
