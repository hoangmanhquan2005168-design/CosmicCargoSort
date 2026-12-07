using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Gỡ các component chỉ tồn tại trong Editor (class nằm trọn trong #if UNITY_EDITOR) khỏi bản scene được build.
/// Lý do: LevelDesigner gắn trên Game/ObjectMain/Column_Shelf của SceneMain; trong player class không tồn tại nên
/// bản build báo "A scripted object (probably LevelDesigner?) has a different serialization layout when loading".
/// Chỉ chạy khi build player (không chạy khi vào Play trong Editor), chỉ sửa bản scene đang build, không sửa asset.
/// Level Designer trong Editor giữ nguyên cách làm việc (vẫn nằm trên shelf).
/// </summary>
public sealed class StripEditorOnlyComponents : IProcessSceneWithReport
{
    public int callbackOrder => 0;

    public void OnProcessScene(Scene scene, BuildReport report)
    {
        if (!BuildPipeline.isBuildingPlayer) return;
        int removed = Strip(scene);
        if (removed > 0) Debug.Log($"[Build] Gỡ {removed} component chỉ-Editor khỏi scene {scene.name}.");
    }

    /// <summary>Gỡ LevelDesigner khỏi scene cho trước. Trả về số component đã gỡ.</summary>
    public static int Strip(Scene scene)
    {
        int removed = 0;
        foreach (var root in scene.GetRootGameObjects())
            foreach (var designer in root.GetComponentsInChildren<LevelDesigner>(true))
            {
                Object.DestroyImmediate(designer);
                removed++;
            }
        return removed;
    }
}
