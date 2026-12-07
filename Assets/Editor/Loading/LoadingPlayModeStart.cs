using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CosmicCargo.Loading.Editor
{
    [InitializeOnLoad]
    internal static class LoadingPlayModeStart
    {
        private const string RequestKey = "CosmicCargo.Loading.PlayRequest";
        private enum Request { Normal, ArtworkPreview, DirectSceneTest }

        static LoadingPlayModeStart()
        {
            // SessionState carries the explicit preview request across Play Mode domain reload.
            LoadingStartup.EditorArtworkPreview = PendingRequest == Request.ArtworkPreview;
            EditorApplication.delayCall += RestoreIfIdle;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        private static Request PendingRequest => (Request)SessionState.GetInt(RequestKey, 0);

        internal static void EnterArtworkPreview() => Enter(Request.ArtworkPreview);

        // Only explicit level playtests and batch regressions use the edited scene as entry.
        internal static void EnterDirectSceneTest() => Enter(Request.DirectSceneTest);

        private static void Enter(Request request)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            SessionState.SetInt(RequestKey, (int)request);
            LoadingStartup.EditorArtworkPreview = request == Request.ArtworkPreview;
            ApplyStartScene(request);
            EditorApplication.EnterPlaymode();
            EditorApplication.delayCall += RestoreIfIdle;
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingEditMode)
                ApplyStartScene(PendingRequest);
            else if (state == PlayModeStateChange.EnteredEditMode)
                RestoreDefault();
        }

        private static void RestoreIfIdle()
        {
            if (!EditorApplication.isPlayingOrWillChangePlaymode)
                RestoreDefault();
        }

        private static void RestoreDefault()
        {
            SessionState.EraseInt(RequestKey);
            LoadingStartup.EditorArtworkPreview = false;
            ApplyStartScene(Request.Normal);
        }

        private static void ApplyStartScene(Request request)
        {
            if (request == Request.DirectSceneTest || IsTestRunnerBootstrap())
            {
                EditorSceneManager.playModeStartScene = null;
                return;
            }

            var scene = AssetDatabase.LoadAssetAtPath<SceneAsset>(LoadingStartup.ScenePath);
            if (scene)
                EditorSceneManager.playModeStartScene = scene;
            else
                Debug.LogError($"Play Mode entry scene is missing at {LoadingStartup.ScenePath}.");
        }

        private static bool IsTestRunnerBootstrap()
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (!scene.IsValid() || !scene.path.StartsWith("Assets/InitTestScene", System.StringComparison.Ordinal))
                return false;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var component in root.GetComponents<MonoBehaviour>())
                    if (component && component.GetType().FullName ==
                        "UnityEngine.TestTools.TestRunner.PlaymodeTestsController") return true;
            return false;
        }
    }
}
