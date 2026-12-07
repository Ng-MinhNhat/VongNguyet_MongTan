#if UNITY_EDITOR
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Công cụ Unity Editor chuẩn hóa AudioImporter và đấu nối tự động:
/// - Cấu hình AMB_RainWind_Loop.wav (Streaming / Vorbis nhẹ RAM) và SFX_Footstep_01..03.wav (DecompressOnLoad chống trễ nhịp bước).
/// - Gắn/cập nhật kênh ambientSource (loop = true, playOnAwake = false) và defaultAmbientClip trên AudioManager.
/// - Gắn/cập nhật PlayerFootstepAudio trên MainCharacter kèm đủ 3 biến thể SFX_Footstep_01..03.
/// Hỗ trợ Undo, FindObjectsInactive.Include và chạy lặp lại nhiều lần an toàn (Idempotent).
/// </summary>
public static class WireFootstepsAmbientAudioUtility
{
    private const string AmbientClipPath = "Assets/Audio/Ambient/AMB_RainWind_Loop.wav";
    private static readonly string[] FootstepClipPaths =
    {
        "Assets/Audio/SFX/SFX_Footstep_01.wav",
        "Assets/Audio/SFX/SFX_Footstep_02.wav",
        "Assets/Audio/SFX/SFX_Footstep_03.wav"
    };

    private const string AmbientChildName = "AmbientSource";
    private const float DefaultStepInterval = 0.42f;
    private const float DefaultFootstepVolume = 0.5f;

    [MenuItem("Vong Nguyet/Audio/40. Wire Footsteps & Ambient Audio", false, 40)]
    public static void WireFootstepsAndAmbientAudio()
    {
        AssetDatabase.Refresh();

        StringBuilder report = new StringBuilder(1024);
        report.AppendLine("[WireFootstepsAmbientAudioUtility] Tổng kết cấu hình & đấu nối Footsteps + Ambient Rain/Wind:");

        // 1. Cấu hình AudioImporter cho AMB_RainWind_Loop.wav (Streaming để tối ưu RAM)
        AudioClip ambientClip = ConfigureAndLoadAudioClip(
            AmbientClipPath,
            AudioClipLoadType.Streaming,
            AudioCompressionFormat.Vorbis,
            quality: 0.7f,
            report: report
        );

        // 2. Cấu hình AudioImporter cho 3 biến thể SFX_Footstep_01..03.wav (DecompressOnLoad để không bị trễ nhịp bước)
        AudioClip[] footstepClips = new AudioClip[FootstepClipPaths.Length];
        int loadedFootsteps = 0;
        for (int i = 0; i < FootstepClipPaths.Length; i++)
        {
            footstepClips[i] = ConfigureAndLoadAudioClip(
                FootstepClipPaths[i],
                AudioClipLoadType.DecompressOnLoad,
                AudioCompressionFormat.PCM,
                quality: 1f,
                report: report
            );
            if (footstepClips[i] != null)
            {
                loadedFootsteps++;
            }
        }

        Scene activeScene = EditorSceneManager.GetActiveScene();
        if (!activeScene.IsValid())
        {
            report.AppendLine("- Lưu ý: Không có Scene hợp lệ đang mở, chỉ hoàn tất bước cấu hình AudioImporter.");
            Debug.Log(report.ToString());
            return;
        }

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Wire Footsteps & Ambient Audio");
        int undoGroup = Undo.GetCurrentGroup();

        // 3. Đấu nối ambientSource + defaultAmbientClip trên AudioManager trong Scene
        bool wiredAudioManager = WireAudioManagerInScene(activeScene, ambientClip, report);

        // 4. Đấu nối PlayerFootstepAudio + 3 clip bước chân trên MainCharacter trong Scene
        bool wiredPlayerFootsteps = WirePlayerFootstepsInScene(activeScene, footstepClips, loadedFootsteps, report);

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(activeScene);

        report.AppendLine(
            $"- Trạng thái đấu nối trên Scene '{activeScene.name}': " +
            $"AudioManager={(wiredAudioManager ? "OK" : "KHÔNG TÌM THẤY")} | " +
            $"MainCharacter={(wiredPlayerFootsteps ? $"OK ({loadedFootsteps}/{FootstepClipPaths.Length} clip)" : "KHÔNG TÌM THẤY")}."
        );
        report.Append("=> Hãy bấm Ctrl + S để lưu Scene!");
        Debug.Log(report.ToString());
    }

    // ================= 1. CẤU HÌNH AUDIO IMPORTER =================

    private static AudioClip ConfigureAndLoadAudioClip(
        string assetPath,
        AudioClipLoadType loadType,
        AudioCompressionFormat compressionFormat,
        float quality,
        StringBuilder report)
    {
        if (!File.Exists(assetPath))
        {
            report.AppendLine($"- Cảnh báo: Không tìm thấy tệp âm thanh '{assetPath}'.");
            return null;
        }

        AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
        AudioImporter importer = AssetImporter.GetAtPath(assetPath) as AudioImporter;
        if (importer != null)
        {
            importer.forceToMono = true;

            AudioImporterSampleSettings settings = importer.defaultSampleSettings;
            settings.loadType = loadType;
            settings.compressionFormat = compressionFormat;
            settings.quality = quality;
            importer.defaultSampleSettings = settings;

            importer.SaveAndReimport();
        }

        AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(assetPath);
        report.AppendLine(
            $"- {Path.GetFileName(assetPath)}: LoadType={loadType}, Format={compressionFormat}, Mono=true, Clip={(clip != null ? "OK" : "LỖI")}."
        );
        return clip;
    }

    // ================= 2. ĐẤU NỐI AMBIENT SOURCE VÀO AUDIOMANAGER =================

    private static bool WireAudioManagerInScene(Scene activeScene, AudioClip ambientClip, StringBuilder report)
    {
        AudioManager audioManager = FindComponentInScene<AudioManager>(activeScene);
        if (audioManager == null)
        {
            report.AppendLine("- Cảnh báo: Không tìm thấy AudioManager trong Scene đang mở.");
            return false;
        }

        // Tìm hoặc tạo đúng 1 GameObject con AmbientSource (idempotent, không nhân đôi AudioSource)
        Transform ambientChild = audioManager.transform.Find(AmbientChildName);
        if (ambientChild == null)
        {
            GameObject childGO = new GameObject(AmbientChildName);
            Undo.RegisterCreatedObjectUndo(childGO, $"Create {AmbientChildName}");
            ambientChild = childGO.transform;
            ambientChild.SetParent(audioManager.transform, false);
        }

        AudioSource ambientSrc = ambientChild.GetComponent<AudioSource>();
        if (ambientSrc == null)
        {
            ambientSrc = Undo.AddComponent<AudioSource>(ambientChild.gameObject);
        }

        Undo.RecordObject(ambientSrc, "Configure Ambient AudioSource");
        ambientSrc.playOnAwake = false;
        ambientSrc.loop = true;
        ambientSrc.spatialBlend = 0f;
        ambientSrc.clip = ambientClip;
        EditorUtility.SetDirty(ambientSrc);

        Undo.RecordObject(audioManager, "Bind AmbientSource & DefaultAmbientClip to AudioManager");
        SerializedObject amSO = new SerializedObject(audioManager);
        amSO.Update();

        SerializedProperty ambientSourceProp = amSO.FindProperty("ambientSource");
        if (ambientSourceProp != null)
        {
            ambientSourceProp.objectReferenceValue = ambientSrc;
        }

        SerializedProperty defaultAmbientProp = amSO.FindProperty("defaultAmbientClip");
        if (defaultAmbientProp != null)
        {
            defaultAmbientProp.objectReferenceValue = ambientClip;
        }

        amSO.ApplyModifiedProperties();
        EditorUtility.SetDirty(audioManager);

        report.AppendLine(
            $"- AudioManager ('{audioManager.name}'): Đã nối ambientSource='{AmbientChildName}' (loop=true, playOnAwake=false) " +
            $"& defaultAmbientClip='{(ambientClip != null ? ambientClip.name : "NULL")}'."
        );
        return true;
    }

    // ================= 3. ĐẤU NỐI PLAYERFOOTSTEPAUDIO VÀO MAINCHARACTER =================

    private static bool WirePlayerFootstepsInScene(
        Scene activeScene,
        AudioClip[] footstepClips,
        int loadedCount,
        StringBuilder report)
    {
        PlayerController player = FindComponentInScene<PlayerController>(activeScene);
        if (player == null)
        {
            report.AppendLine("- Cảnh báo: Không tìm thấy PlayerController (MainCharacter) trong Scene đang mở.");
            return false;
        }

        PlayerFootstepAudio footstepAudio = player.GetComponent<PlayerFootstepAudio>();
        if (footstepAudio == null)
        {
            footstepAudio = Undo.AddComponent<PlayerFootstepAudio>(player.gameObject);
        }

        Undo.RecordObject(footstepAudio, "Wire Footstep Clips to PlayerFootstepAudio");
        SerializedObject fsSO = new SerializedObject(footstepAudio);
        fsSO.Update();

        SerializedProperty clipsProp = fsSO.FindProperty("footstepClips");
        if (clipsProp != null && clipsProp.isArray)
        {
            clipsProp.arraySize = footstepClips.Length;
            for (int i = 0; i < footstepClips.Length; i++)
            {
                clipsProp.GetArrayElementAtIndex(i).objectReferenceValue = footstepClips[i];
            }
        }

        SerializedProperty intervalProp = fsSO.FindProperty("stepInterval");
        if (intervalProp != null) intervalProp.floatValue = DefaultStepInterval;

        SerializedProperty volumeProp = fsSO.FindProperty("footstepVolume");
        if (volumeProp != null) volumeProp.floatValue = DefaultFootstepVolume;

        fsSO.ApplyModifiedProperties();
        EditorUtility.SetDirty(footstepAudio);
        EditorUtility.SetDirty(player.gameObject);

        report.AppendLine(
            $"- MainCharacter ('{player.name}'): Đã gắn PlayerFootstepAudio ({loadedCount}/{footstepClips.Length} clip, " +
            $"stepInterval={DefaultStepInterval:0.00}s, volume={DefaultFootstepVolume:0.00}, pitch=0.93–1.07)."
        );
        return true;
    }

    private static T FindComponentInScene<T>(Scene activeScene) where T : Component
    {
        T[] all = Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] != null && all[i].gameObject.scene == activeScene)
            {
                return all[i];
            }
        }
        return null;
    }
}
#endif
