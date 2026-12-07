#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Công cụ Unity Editor dạng công tắc (Toggle) lưu trong EditorPrefs:
/// - Khi bật (có dấu tick): bấm Play từ bất kỳ Scene nào cũng tự chạy từ Assets/Scenes/MainMenu.unity
///   (hoặc Scene đầu tiên trong Build Settings nếu không thấy MainMenu.unity).
/// - Khi tắt (bỏ tick): Unity chạy trực tiếp từ Scene đang mở như bình thường.
/// </summary>
[InitializeOnLoad]
public static class PlayFromMainMenuUtility
{
    private const string MenuPath = "Vong Nguyet/Tools/Always Play From MainMenu";
    private const string EditorPrefKey = "VongNguyet_AlwaysPlayFromMainMenu";
    private const string DefaultMainMenuScenePath = "Assets/Scenes/MainMenu.unity";

    private static bool IsEnabled
    {
        get => EditorPrefs.GetBool(EditorPrefKey, false);
        set => EditorPrefs.SetBool(EditorPrefKey, value);
    }

    static PlayFromMainMenuUtility()
    {
        // Đợi xong domain reload rồi mới nạp SceneAsset và đồng bộ trạng thái tick menu
        EditorApplication.delayCall += () => ApplyPlayModeStartScene(logStatus: false);
    }

    [MenuItem(MenuPath, false, 1)]
    public static void ToggleAlwaysPlayFromMainMenu()
    {
        IsEnabled = !IsEnabled;
        ApplyPlayModeStartScene(logStatus: true);
    }

    [MenuItem(MenuPath, true, 1)]
    public static bool ValidateToggleAlwaysPlayFromMainMenu()
    {
        // Đồng bộ dấu tick trên menu mỗi lần mở Vong Nguyet/Tools
        Menu.SetChecked(MenuPath, IsEnabled);
        return true;
    }

    private static void ApplyPlayModeStartScene(bool logStatus)
    {
        bool enabled = IsEnabled;
        Menu.SetChecked(MenuPath, enabled);

        if (!enabled)
        {
            EditorSceneManager.playModeStartScene = null;
            if (logStatus)
            {
                Debug.Log("[PlayFromMainMenuUtility] Đã TẮT — Unity sẽ Play từ Scene đang mở hiện tại.");
            }
            return;
        }

        SceneAsset startScene = ResolveMainMenuSceneAsset(out string resolvedPath);
        if (startScene == null)
        {
            EditorSceneManager.playModeStartScene = null;
            Debug.LogWarning(
                $"[PlayFromMainMenuUtility] Không tìm thấy '{DefaultMainMenuScenePath}' " +
                "cũng như Scene index 0 hợp lệ trong Build Settings."
            );
            return;
        }

        EditorSceneManager.playModeStartScene = startScene;
        if (logStatus)
        {
            Debug.Log($"[PlayFromMainMenuUtility] Đã BẬT — Bấm Play sẽ luôn khởi chạy từ '{resolvedPath}'.");
        }
    }

    private static SceneAsset ResolveMainMenuSceneAsset(out string resolvedPath)
    {
        // Ưu tiên nạp trực tiếp Assets/Scenes/MainMenu.unity
        SceneAsset mainMenu = AssetDatabase.LoadAssetAtPath<SceneAsset>(DefaultMainMenuScenePath);
        if (mainMenu != null)
        {
            resolvedPath = DefaultMainMenuScenePath;
            return mainMenu;
        }

        // Fallback: lấy Scene index 0 (hoặc Scene hợp lệ đầu tiên) trong EditorBuildSettings.scenes
        EditorBuildSettingsScene[] buildScenes = EditorBuildSettings.scenes;
        if (buildScenes != null && buildScenes.Length > 0)
        {
            for (int i = 0; i < buildScenes.Length; i++)
            {
                string path = buildScenes[i]?.path;
                if (string.IsNullOrEmpty(path)) continue;

                SceneAsset candidate = AssetDatabase.LoadAssetAtPath<SceneAsset>(path);
                if (candidate != null)
                {
                    resolvedPath = path;
                    return candidate;
                }
            }
        }

        resolvedPath = string.Empty;
        return null;
    }
}
#endif
