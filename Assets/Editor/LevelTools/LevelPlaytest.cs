using CosmicCargo.Loading.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Plays the level being edited, with the shown layout, in the game scene. The level travels as
/// JSON in SessionState across the Play Mode domain reload and is put on the BoardManager after the
/// scene loads but before its Start spawns the board (its direct Inspector playtest path). Only the
/// Play Mode copy of the scene changes, so the scene and the level assets are never touched.
/// </summary>
internal static class LevelPlaytest
{
    private const string LevelKey = "LevelEditor.Playtest.Level";
    private const string GameScenePath = "Assets/Scenes/SceneMain.unity";
    private const string LevelField = "levelData";

    /// <summary>False with a reason when Play Mode cannot start now.</summary>
    internal static bool Start(LevelData level, out string problem)
    {
        problem = null;
        if (EditorApplication.isPlayingOrWillChangePlaymode) { problem = LevelEditorText.AlreadyPlaying; return false; }
        if (EditorSceneManager.GetActiveScene().path != GameScenePath)
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) { problem = LevelEditorText.PlaytestCancelled; return false; }
            EditorSceneManager.OpenScene(GameScenePath);
        }
        var copy = Object.Instantiate(level);
        copy.name = level.name;
        // Play exactly the layout shown in the editor.
        copy.randomizePlacement = false;
        SessionState.SetString(LevelKey, EditorJsonUtility.ToJson(copy));
        Object.DestroyImmediate(copy);
        LoadingPlayModeStart.EnterDirectSceneTest();
        return true;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void HandOver()
    {
        string json = SessionState.GetString(LevelKey, null);
        if (string.IsNullOrEmpty(json)) return;
        SessionState.EraseString(LevelKey);
        var board = Object.FindFirstObjectByType<BoardManager>();
        if (!board)
        {
            Debug.LogError(LevelEditorText.PlaytestNeedsBoard(GameScenePath));
            return;
        }
        // A runtime instance: it is released with the Play Mode scene.
        var level = ScriptableObject.CreateInstance<LevelData>();
        EditorJsonUtility.FromJsonOverwrite(json, level);
        var serialized = new SerializedObject(board);
        serialized.FindProperty(LevelField).objectReferenceValue = level;
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }
}
