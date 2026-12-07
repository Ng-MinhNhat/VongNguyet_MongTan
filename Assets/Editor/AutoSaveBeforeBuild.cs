#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tự động lưu toàn bộ Scene đang mở và các Asset dự án (Prefab, ScriptableObject, Project Settings)
/// ngay trước khi Unity bắt đầu quá trình Build để tránh xuất ra bản cũ.
/// </summary>
public class AutoSaveBeforeBuild : IPreprocessBuildWithReport
{
    public int callbackOrder => 0;

    public void OnPreprocessBuild(BuildReport report)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            return;
        }

        if (!EditorSceneManager.SaveOpenScenes())
        {
            throw new BuildFailedException(
                "[AutoSaveBeforeBuild] Lưu các Scene đang mở thất bại hoặc đã bị hủy. Dừng Build để tránh đóng gói bản cũ.");
        }

        AssetDatabase.SaveAssets();
        Debug.Log("[AutoSaveBeforeBuild] Đã tự động lưu toàn bộ Scene đang mở và Project Assets trước khi Build.");
    }
}
#endif
