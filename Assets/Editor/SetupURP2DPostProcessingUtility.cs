#if UNITY_EDITOR
using System;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// Công cụ Unity Editor thiết lập trọn bộ Hậu kỳ URP 2D (Post-Processing) phong cách Detention:
/// - Bật renderPostProcessing = true trên UniversalAdditionalCameraData của Main Camera trong Scene đang mở.
/// - Tạo/cập nhật VolumeProfile tại Assets/Data/PostProcessing/PP_Detention_Ch1.asset gồm Vignette, FilmGrain, ColorAdjustments.
/// - Tạo/cập nhật GlobalPostProcessVolume (Volume Global + AtmospherePostProcessController) và nối vào Chapter1Director.
/// Hỗ trợ Undo, FindObjectsInactive.Include và chạy lặp lại nhiều lần an toàn không nhân đôi object hay asset (Idempotent).
/// </summary>
public static class SetupURP2DPostProcessingUtility
{
    private const string PostProcessingFolder = "Assets/Data/PostProcessing";
    private const string ProfileAssetPath = "Assets/Data/PostProcessing/PP_Detention_Ch1.asset";
    private const string GlobalVolumeObjectName = "GlobalPostProcessVolume";

    // Bảng màu Detention chuẩn xác theo thông số yêu cầu
    private static readonly Color VignetteColdBlack = new Color(8f / 255f, 11f / 255f, 16f / 255f, 1f);        // #080B10
    private static readonly Color ColorFilterColdTint = new Color(228f / 255f, 236f / 255f, 245f / 255f, 1f); // #E4ECF5

    [MenuItem("Vong Nguyet/Art/41. Setup URP 2D Post-Processing", false, 41)]
    public static void SetupUrp2DPostProcessing()
    {
        StringBuilder report = new StringBuilder(1024);
        report.AppendLine("[SetupURP2DPostProcessingUtility] Tổng kết thiết lập Hậu kỳ URP 2D (Detention):");

        // 1. Tạo hoặc cập nhật VolumeProfile PP_Detention_Ch1.asset (bảo toàn GUID khi chạy lại)
        EnsureFolderExists(PostProcessingFolder);
        VolumeProfile profile = CreateOrUpdateVolumeProfile(report);

        Scene activeScene = EditorSceneManager.GetActiveScene();
        if (!activeScene.IsValid())
        {
            report.AppendLine("- Lưu ý: Không có Scene hợp lệ đang mở, chỉ hoàn tất tạo VolumeProfile.");
            Debug.Log(report.ToString());
            return;
        }

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Setup URP 2D Post-Processing");
        int undoGroup = Undo.GetCurrentGroup();

        // 2. Bật renderPostProcessing = true trên Main Camera trong Scene đang mở
        bool cameraUpdated = EnablePostProcessingOnMainCamera(activeScene, report);

        // 3. Tạo hoặc cập nhật GlobalPostProcessVolume gắn Volume (isGlobal = true) + AtmospherePostProcessController
        AtmospherePostProcessController postController = CreateOrUpdateGlobalVolumeObject(activeScene, profile, report);

        // 4. Nối tham chiếu AtmospherePostProcessController vào Chapter1Director trong Scene
        bool directorWired = WireToChapter1Director(activeScene, postController, report);

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(activeScene);

        report.AppendLine(
            $"- Tóm tắt trên Scene '{activeScene.name}': MainCamera={(cameraUpdated ? "PostProcessing=ON" : "KHÔNG TÌM THẤY")} | " +
            $"GlobalVolume={(postController != null ? "OK" : "LỖI")} | Chapter1Director={(directorWired ? "Đã nối" : "Không tìm thấy")}."
        );
        report.Append("=> Lưu ý: Các Canvas uGUI chế độ Screen Space - Overlay sẽ không bị hậu kỳ làm tối hay mờ chữ. Hãy bấm Ctrl + S để lưu Scene!");
        Debug.Log(report.ToString());
    }

    // ================= 1. TẠO / CẬP NHẬT VOLUME PROFILE =================

    private static VolumeProfile CreateOrUpdateVolumeProfile(StringBuilder report)
    {
        VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(ProfileAssetPath);
        bool createdNew = false;

        if (profile == null)
        {
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, ProfileAssetPath);
            createdNew = true;
        }

        // Override 1: Vignette (#080B10, intensity = 0.36f, smoothness = 0.42f)
        Vignette vignette = GetOrAddOverride<Vignette>(profile);
        vignette.active = true;
        vignette.color.Override(VignetteColdBlack);
        vignette.intensity.Override(0.36f);
        vignette.smoothness.Override(0.42f);
        EditorUtility.SetDirty(vignette);

        // Override 2: Film Grain (Thin1, intensity = 0.22f, response = 0.8f)
        FilmGrain filmGrain = GetOrAddOverride<FilmGrain>(profile);
        filmGrain.active = true;
        filmGrain.type.Override(FilmGrainLookup.Thin1);
        filmGrain.intensity.Override(0.22f);
        filmGrain.response.Override(0.8f);
        EditorUtility.SetDirty(filmGrain);

        // Override 3: Color Adjustments (postExposure = -0.15f, contrast = 10f, saturation = -20f, colorFilter = #E4ECF5)
        ColorAdjustments colorAdjustments = GetOrAddOverride<ColorAdjustments>(profile);
        colorAdjustments.active = true;
        colorAdjustments.postExposure.Override(-0.15f);
        colorAdjustments.contrast.Override(10f);
        colorAdjustments.saturation.Override(-20f);
        colorAdjustments.colorFilter.Override(ColorFilterColdTint);
        EditorUtility.SetDirty(colorAdjustments);

        EditorUtility.SetDirty(profile);
        AssetDatabase.SaveAssets();

        report.AppendLine($"- VolumeProfile '{ProfileAssetPath}' ({(createdNew ? "tạo mới" : "cập nhật")}):");
        report.AppendLine("  + Vignette: ON | intensity=0.36 | smoothness=0.42 | color=#080B10");
        report.AppendLine("  + FilmGrain: ON | type=Thin1 | intensity=0.22 | response=0.80");
        report.AppendLine("  + ColorAdjustments: ON | postExposure=-0.15 | contrast=10 | saturation=-20 | colorFilter=#E4ECF5");
        return profile;
    }

    private static T GetOrAddOverride<T>(VolumeProfile profile) where T : VolumeComponent
    {
        if (profile.TryGet(out T existing) && existing != null)
        {
            return existing;
        }

        T added = profile.Add<T>(overrides: true);
        // Gắn sub-asset VolumeComponent trực tiếp vào VolumeProfile để Unity lưu bền vững xuống tệp .asset
        if (added != null && !AssetDatabase.Contains(added))
        {
            added.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
            AssetDatabase.AddObjectToAsset(added, profile);
        }

        return added;
    }

    // ================= 2. BẬT POST-PROCESSING TRÊN MAIN CAMERA =================

    private static bool EnablePostProcessingOnMainCamera(Scene activeScene, StringBuilder report)
    {
        Camera mainCam = FindMainCameraInScene(activeScene);
        if (mainCam == null)
        {
            report.AppendLine("- Cảnh báo: Không tìm thấy Main Camera trong Scene đang mở.");
            return false;
        }

        UniversalAdditionalCameraData urpCamData = mainCam.GetComponent<UniversalAdditionalCameraData>();
        if (urpCamData == null)
        {
            urpCamData = Undo.AddComponent<UniversalAdditionalCameraData>(mainCam.gameObject);
        }

        Undo.RecordObject(urpCamData, "Enable Render Post-Processing on Main Camera");
        urpCamData.renderPostProcessing = true;
        EditorUtility.SetDirty(urpCamData);
        EditorUtility.SetDirty(mainCam.gameObject);

        report.AppendLine($"- Main Camera ('{mainCam.name}'): Đã bật UniversalAdditionalCameraData.renderPostProcessing = true.");
        return true;
    }

    // ================= 3. TẠO / CẬP NHẬT GLOBALPOSTPROCESSVOLUME =================

    private static AtmospherePostProcessController CreateOrUpdateGlobalVolumeObject(
        Scene activeScene,
        VolumeProfile profile,
        StringBuilder report)
    {
        GameObject volumeGO = FindExistingGlobalVolumeObject(activeScene, out bool createdNew);
        if (volumeGO == null)
        {
            volumeGO = new GameObject(GlobalVolumeObjectName);
            Undo.RegisterCreatedObjectUndo(volumeGO, $"Create {GlobalVolumeObjectName}");
            createdNew = true;
        }
        else if (volumeGO.name != GlobalVolumeObjectName)
        {
            Undo.RecordObject(volumeGO, $"Rename {GlobalVolumeObjectName}");
            volumeGO.name = GlobalVolumeObjectName;
        }

        Volume volume = volumeGO.GetComponent<Volume>();
        if (volume == null)
        {
            volume = Undo.AddComponent<Volume>(volumeGO);
        }

        Undo.RecordObject(volume, "Configure Global URP Volume");
        volume.isGlobal = true;
        volume.priority = 0f;
        volume.weight = 1f;
        volume.sharedProfile = profile;
        EditorUtility.SetDirty(volume);

        AtmospherePostProcessController controller = volumeGO.GetComponent<AtmospherePostProcessController>();
        if (controller == null)
        {
            controller = Undo.AddComponent<AtmospherePostProcessController>(volumeGO);
        }

        Undo.RecordObject(controller, "Wire Global Volume to AtmospherePostProcessController");
        SerializedObject ctrlSO = new SerializedObject(controller);
        ctrlSO.Update();

        SerializedProperty volumeProp = ctrlSO.FindProperty("globalVolume");
        if (volumeProp != null)
        {
            volumeProp.objectReferenceValue = volume;
        }

        ctrlSO.ApplyModifiedProperties();
        EditorUtility.SetDirty(controller);
        EditorUtility.SetDirty(volumeGO);

        report.AppendLine(
            $"- Đối tượng '{GlobalVolumeObjectName}' ({(createdNew ? "tạo mới" : "cập nhật")}): " +
            "Volume (isGlobal=true, priority=0) + AtmospherePostProcessController."
        );
        return controller;
    }

    // ================= 4. NỐI VÀO CHAPTER1DIRECTOR =================

    private static bool WireToChapter1Director(
        Scene activeScene,
        AtmospherePostProcessController postController,
        StringBuilder report)
    {
        Chapter1Director[] directors = UnityEngine.Object.FindObjectsByType<Chapter1Director>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None
        );

        for (int i = 0; i < directors.Length; i++)
        {
            Chapter1Director director = directors[i];
            if (director == null || director.gameObject.scene != activeScene)
            {
                continue;
            }

            Undo.RecordObject(director, "Bind AtmospherePostProcessController to Chapter1Director");
            SerializedObject dirSO = new SerializedObject(director);
            dirSO.Update();

            SerializedProperty prop = dirSO.FindProperty("atmospherePostProcess");
            if (prop != null)
            {
                prop.objectReferenceValue = postController;
                dirSO.ApplyModifiedProperties();
                EditorUtility.SetDirty(director);
                report.AppendLine($"- Chapter1Director ('{director.name}'): Đã nối atmospherePostProcess = '{postController.name}'.");
                return true;
            }
        }

        report.AppendLine("- Lưu ý: Không tìm thấy Chapter1Director trong Scene đang mở.");
        return false;
    }

    // ================= TIỆN ÍCH TRA CỨU SCENE & THƯ MỤC =================

    private static Camera FindMainCameraInScene(Scene activeScene)
    {
        Camera[] cameras = UnityEngine.Object.FindObjectsByType<Camera>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None
        );

        Camera fallback = null;
        for (int i = 0; i < cameras.Length; i++)
        {
            Camera cam = cameras[i];
            if (cam == null || cam.gameObject.scene != activeScene) continue;

            if (cam.CompareTag("MainCamera") || string.Equals(cam.name, "Main Camera", StringComparison.OrdinalIgnoreCase))
            {
                return cam;
            }

            if (fallback == null)
            {
                fallback = cam;
            }
        }

        return fallback;
    }

    private static GameObject FindExistingGlobalVolumeObject(Scene activeScene, out bool createdNew)
    {
        createdNew = false;

        AtmospherePostProcessController[] existingControllers = UnityEngine.Object.FindObjectsByType<AtmospherePostProcessController>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None
        );
        for (int i = 0; i < existingControllers.Length; i++)
        {
            if (existingControllers[i] != null && existingControllers[i].gameObject.scene == activeScene)
            {
                return existingControllers[i].gameObject;
            }
        }

        GameObject[] roots = activeScene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            Transform[] descendants = roots[i].GetComponentsInChildren<Transform>(true);
            for (int j = 0; j < descendants.Length; j++)
            {
                if (descendants[j] != null && string.Equals(descendants[j].name, GlobalVolumeObjectName, StringComparison.OrdinalIgnoreCase))
                {
                    return descendants[j].gameObject;
                }
            }
        }

        return null;
    }

    private static void EnsureFolderExists(string folderPath)
    {
        if (AssetDatabase.IsValidFolder(folderPath)) return;

        string[] parts = folderPath.Split('/');
        string current = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = $"{current}/{parts[i]}";
            if (!AssetDatabase.IsValidFolder(next))
            {
                AssetDatabase.CreateFolder(current, parts[i]);
            }
            current = next;
        }
    }
}
#endif
