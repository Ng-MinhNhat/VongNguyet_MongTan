#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Công cụ Unity Editor cấu hình Build Settings, Player Settings và kiểm tra tiền xuất bản (Pre-Build Audit)
/// cho bản Windows 64-bit (.exe) trên Unity 6 (dùng NamedBuildTarget.Standalone, không dùng API lỗi thời).
/// Chạy lặp lại nhiều lần an toàn (Idempotent).
/// </summary>
public static class ConfigureWindowsBuildUtility
{
    private const string MainMenuScenePath = "Assets/Scenes/MainMenu.unity";
    private const string SampleScenePath = "Assets/Scenes/SampleScene.unity";
    private const string CreditsScenePath = "Assets/Scenes/CreditsScene.unity";

    private const string CompanyName = "VongNguyetTeam";
    private const string ProductName = "Vong Nguyet Mong Tan";
    private const string DefaultVersion = "0.1.0-alpha";

    private const string PostProcessProfilePath = "Assets/Data/PostProcessing/PP_Detention_Ch1.asset";
    private const string DustMaterialPath = "Assets/Art/VFX/MAT_DustParticle.mat";
    private const string FramelessHudMaterialPath = "Assets/Data/UI/MAT_TMP_FramelessHUD.mat";
    private const string ExpectedDustShaderName = "Universal Render Pipeline/Particles/Unlit";

    private static readonly string[] RequiredCursorPaths =
    {
        "Assets/Art/UI/Cursors/Cursor_Default.png",
        "Assets/Art/UI/Cursors/Cursor_Door.png",
        "Assets/Art/UI/Cursors/Cursor_Examine.png",
        "Assets/Art/UI/Cursors/Cursor_Pickup.png",
        "Assets/Art/UI/Cursors/Cursor_Talk.png"
    };

    [MenuItem("Vong Nguyet/Build/47. Configure Windows Build & Player Settings", false, 47)]
    public static void ConfigureWindowsBuildAndAudit()
    {
        StringBuilder report = new StringBuilder(2048);
        report.AppendLine("================ PRE-BUILD AUDIT REPORT (WINDOWS x64 — UNITY 6) ================");

        // 1. Cấu hình danh sách Scene trong EditorBuildSettings (không nhân đôi)
        ConfigureBuildScenes(report);

        // 2. Cấu hình PlayerSettings chuẩn PC Windows 64-bit
        ConfigureWindowsPlayerSettings(report);

        // 3. Kiểm tra chống mất Shader URP 2D, Material & bộ 5 Con trỏ chuột
        RunPreBuildAssetAndShaderAudit(report);

        // 4. Đảm bảo thư mục Builds/ đã có trong .gitignore
        EnsureBuildsIgnoredInGitIgnore(report);

        AssetDatabase.SaveAssets();

        report.AppendLine($"- Đường dẫn thư mục Save thực tế (persistentDataPath): {Application.persistentDataPath}");
        report.AppendLine("================================================================================");
        report.Append("=> Hoàn tất cấu hình Build Windows x64! Hãy bấm Ctrl + S để lưu dự án trước khi Build.");
        Debug.Log(report.ToString());
    }

    // ================= 1. CẤU HÌNH EDITORBUILDSETTINGS.SCENES =================

    private static void ConfigureBuildScenes(StringBuilder report)
    {
        List<EditorBuildSettingsScene> orderedScenes = new List<EditorBuildSettingsScene>(4);
        HashSet<string> addedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Ưu tiên MainMenu làm Scene index 0 (nếu tồn tại), tiếp theo là SampleScene và CreditsScene
        TryAddSceneIfExists(MainMenuScenePath, orderedScenes, addedPaths);
        TryAddSceneIfExists(SampleScenePath, orderedScenes, addedPaths);
        TryAddSceneIfExists(CreditsScenePath, orderedScenes, addedPaths);

        // Giữ nguyên các Scene hợp lệ khác đã có trong Build Settings (không nhân đôi)
        EditorBuildSettingsScene[] existing = EditorBuildSettings.scenes;
        if (existing != null)
        {
            for (int i = 0; i < existing.Length; i++)
            {
                EditorBuildSettingsScene scene = existing[i];
                if (scene == null || string.IsNullOrEmpty(scene.path)) continue;
                if (!File.Exists(scene.path)) continue;

                if (addedPaths.Add(scene.path))
                {
                    orderedScenes.Add(scene);
                }
            }
        }

        EditorBuildSettings.scenes = orderedScenes.ToArray();

        report.AppendLine($"[1. Build Scenes ({orderedScenes.Count} Scene)]");
        for (int i = 0; i < orderedScenes.Count; i++)
        {
            report.AppendLine($"  [{i}] {orderedScenes[i].path} (enabled={orderedScenes[i].enabled})");
        }
    }

    private static void TryAddSceneIfExists(
        string scenePath,
        List<EditorBuildSettingsScene> list,
        HashSet<string> addedPaths)
    {
        if (File.Exists(scenePath) && addedPaths.Add(scenePath))
        {
            list.Add(new EditorBuildSettingsScene(scenePath, true));
        }
    }

    // ================= 2. CẤU HÌNH PLAYER SETTINGS WINDOWS =================

    private static void ConfigureWindowsPlayerSettings(StringBuilder report)
    {
        PlayerSettings.companyName = CompanyName;
        PlayerSettings.productName = ProductName;

        if (string.IsNullOrWhiteSpace(PlayerSettings.bundleVersion))
        {
            PlayerSettings.bundleVersion = DefaultVersion;
        }

        PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
        PlayerSettings.defaultIsNativeResolution = true;
        PlayerSettings.defaultScreenWidth = 1920;
        PlayerSettings.defaultScreenHeight = 1080;
        PlayerSettings.resizableWindow = true;
        PlayerSettings.runInBackground = false;

        // Đọc Scripting Backend hiện tại bằng API chuẩn Unity 6 (giữ nguyên Mono để build test nhanh)
        ScriptingImplementation backend = PlayerSettings.GetScriptingBackend(NamedBuildTarget.Standalone);

        report.AppendLine("[2. Player Settings (Windows Standalone x64)]");
        report.AppendLine($"  + CompanyName: '{PlayerSettings.companyName}' | ProductName: '{PlayerSettings.productName}' | Version: '{PlayerSettings.bundleVersion}'");
        report.AppendLine($"  + FullScreenMode: {PlayerSettings.fullScreenMode} | NativeRes: {PlayerSettings.defaultIsNativeResolution} ({PlayerSettings.defaultScreenWidth}x{PlayerSettings.defaultScreenHeight})");
        report.AppendLine($"  + ResizableWindow: {PlayerSettings.resizableWindow} | RunInBackground: {PlayerSettings.runInBackground} | Backend: {backend}");
    }

    // ================= 3. KIỂM TRA URP / SHADER / CURSORS =================

    private static void RunPreBuildAssetAndShaderAudit(StringBuilder report)
    {
        report.AppendLine("[3. Pre-Build URP / Shader / Asset Audit]");

        // 3a. Kiểm tra URP Render Pipeline Asset
        RenderPipelineAsset activePipeline = QualitySettings.renderPipeline != null
            ? QualitySettings.renderPipeline
            : GraphicsSettings.defaultRenderPipeline;
        bool isUrpValid = activePipeline is UniversalRenderPipelineAsset;
        report.AppendLine(
            $"  + URP Pipeline Asset: {(isUrpValid ? $"OK ('{activePipeline.name}')" : "CẢNH BÁO — Chưa gán UniversalRenderPipelineAsset trong Graphics/Quality Settings!")}"
        );

        // 3b. Kiểm tra VolumeProfile Post-Processing
        VolumeProfile ppProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(PostProcessProfilePath);
        report.AppendLine($"  + Post-Processing Profile: {(ppProfile != null ? "OK" : "THIẾU")} ({PostProcessProfilePath})");

        // 3c. Kiểm tra Material hạt bụi 2D & Shader URP Particles/Unlit
        Material dustMat = AssetDatabase.LoadAssetAtPath<Material>(DustMaterialPath);
        bool dustShaderOk = dustMat != null && dustMat.shader != null && string.Equals(dustMat.shader.name, ExpectedDustShaderName, StringComparison.Ordinal);
        report.AppendLine(
            $"  + Dust Particle Material: {(dustShaderOk ? $"OK (Shader='{dustMat.shader.name}')" : $"CẢNH BÁO — {(dustMat == null ? "Thiếu Material" : $"Shader hiện tại='{(dustMat.shader != null ? dustMat.shader.name : "NULL")}'")}")}"
        );

        // 3d. Kiểm tra Material Preset TextMeshPro Underlay
        Material hudMat = AssetDatabase.LoadAssetAtPath<Material>(FramelessHudMaterialPath);
        bool hudUnderlayOk = hudMat != null && hudMat.IsKeywordEnabled("UNDERLAY_ON");
        report.AppendLine(
            $"  + Frameless HUD TMP Material: {(hudUnderlayOk ? "OK (UNDERLAY_ON)" : $"CẢNH BÁO — {(hudMat == null ? "Thiếu Material" : "Chưa bật UNDERLAY_ON")}")}"
        );

        // 3e. Kiểm tra đủ 5 ảnh con trỏ 64x64 trong Assets/Art/UI/Cursors/
        int validCursors = 0;
        for (int i = 0; i < RequiredCursorPaths.Length; i++)
        {
            string path = RequiredCursorPaths[i];
            Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            TextureImporter imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (tex != null && imp != null && imp.textureType == TextureImporterType.Cursor && imp.isReadable)
            {
                validCursors++;
            }
        }
        report.AppendLine($"  + Cursor Textures (64x64 Cursor + Readable): {validCursors}/{RequiredCursorPaths.Length} OK.");
    }

    // ================= 4. KIỂM TRA & BỔ SUNG BUILDS/ VÀO .GITIGNORE =================

    private static void EnsureBuildsIgnoredInGitIgnore(StringBuilder report)
    {
        string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        string gitIgnorePath = Path.Combine(projectRoot, ".gitignore");

        if (!File.Exists(gitIgnorePath))
        {
            report.AppendLine("[4. Git Ignore] Cảnh báo: Không tìm thấy .gitignore ở thư mục gốc dự án (nên thêm 'Builds/' để tránh đẩy file .exe lên Git).");
            return;
        }

        string content = File.ReadAllText(gitIgnorePath);
        string[] lines = content.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < lines.Length; i++)
        {
            string trimmed = lines[i].Trim();
            if (string.Equals(trimmed, "Builds/", StringComparison.OrdinalIgnoreCase)
                || string.Equals(trimmed, "/Builds/", StringComparison.OrdinalIgnoreCase)
                || string.Equals(trimmed, "Builds", StringComparison.OrdinalIgnoreCase))
            {
                report.AppendLine("[4. Git Ignore] OK — 'Builds/' đã có trong .gitignore.");
                return;
            }
        }

        string suffix = content.EndsWith("\n") ? string.Empty : "\n";
        File.AppendAllText(gitIgnorePath, $"{suffix}\n# Unity Build outputs\nBuilds/\n");
        report.AppendLine("[4. Git Ignore] Đã tự động bổ sung 'Builds/' vào .gitignore ở thư mục gốc.");
    }
}
#endif
