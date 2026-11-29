using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Công cụ Unity Editor quản lý tài nguyên âm thanh chuẩn cho PC & Mobile:
/// 1) Create & Link Chapter 1 AudioLibrary: tạo cấu trúc thư mục Assets/Audio/(BGM, Ambience, SFX),
///    tạo asset Assets/Data/AudioLibrary_Chapter1.asset điền sẵn toàn bộ key chuẩn Chapter 1
///    và tự động gắn vào danh sách audioLibraries của AudioManager trong SampleScene & MainMenu.
/// 2) Optimize All Audio Import Settings (PC & Mobile):
///    - BGM / Ambience dùng Streaming + Vorbis (quality 0.65) để đọc trực tiếp từ đĩa, tiết kiệm tối đa RAM trên Mobile.
///    - SFX dùng DecompressOnLoad + ADPCM + ForceToMono để phát tức thì không trễ frame và giảm một nửa dung lượng.
/// </summary>
public static class AudioAssetSetupUtility
{
    private const string BgmFolder = "Assets/Audio/BGM";
    private const string AmbienceFolder = "Assets/Audio/Ambience";
    private const string SfxFolder = "Assets/Audio/SFX";
    private const string DataFolder = "Assets/Data";
    private const string Chapter1LibraryPath = "Assets/Data/AudioLibrary_Chapter1.asset";

    private const string MainMenuScenePath = "Assets/Scenes/MainMenu.unity";
    private const string SampleScenePath = "Assets/Scenes/SampleScene.unity";

    private static readonly string[] Chapter1BgmKeys =
    {
        "BGM_MainMenu",
        "BGM_Mansion_Calm",
        "BGM_Mansion_Tension",
        "BGM_Flood_Panic",
        "BGM_Epilogue"
    };

    private static readonly string[] Chapter1AmbienceKeys =
    {
        "AMB_Rain_Light",
        "AMB_Rain_Heavy",
        "AMB_Mansion_Silent",
        "AMB_Stream_Morning"
    };

    private static readonly string[] Chapter1SfxKeys =
    {
        "SFX_UI_Click",
        "SFX_Door_Open",
        "SFX_Door_Locked",
        "SFX_Item_Pickup",
        "SFX_Paper_Rustle",
        "SFX_Fuse_Switch",
        "SFX_Power_Out",
        "SFX_Power_On",
        "SFX_Keypad_Beep",
        "SFX_Keypad_Success",
        "SFX_Keypad_Error",
        "SFX_Medicine_Pick",
        "SFX_Thunder",
        "SFX_FlashFlood"
    };

    // ================= MENU 1: TẠO & GẮN AUDIOLIBRARY CHAPTER 1 =================

    [MenuItem("Vong Nguyet/Audio/Create & Link Chapter 1 AudioLibrary")]
    public static void CreateAndLinkChapter1AudioLibrary()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
        {
            return;
        }

        string originalScenePath = SceneManager.GetActiveScene().path;

        // 1. Tạo sẵn hệ thống thư mục Assets/Audio/(BGM, Ambience, SFX) và Assets/Data
        EnsureFolderExists("Assets/Audio");
        EnsureFolderExists(BgmFolder);
        EnsureFolderExists(AmbienceFolder);
        EnsureFolderExists(SfxFolder);
        EnsureFolderExists(DataFolder);

        // 2. Tạo hoặc cập nhật (không làm mất AudioClip đã kéo vào) Assets/Data/AudioLibrary_Chapter1.asset
        AudioLibrary chapter1Lib = AssetDatabase.LoadAssetAtPath<AudioLibrary>(Chapter1LibraryPath);
        if (chapter1Lib == null)
        {
            chapter1Lib = ScriptableObject.CreateInstance<AudioLibrary>();
            AssetDatabase.CreateAsset(chapter1Lib, Chapter1LibraryPath);
        }

        SerializedObject libSO = new SerializedObject(chapter1Lib);
        UpsertAudioEntries(libSO, "bgmEntries", Chapter1BgmKeys, defaultVolume: 0.75f, loop: true);
        UpsertAudioEntries(libSO, "ambienceEntries", Chapter1AmbienceKeys, defaultVolume: 0.80f, loop: true);
        UpsertAudioEntries(libSO, "sfxEntries", Chapter1SfxKeys, defaultVolume: 0.90f, loop: false);
        libSO.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(chapter1Lib);

        // 3. Gắn tự động AudioLibrary_Chapter1.asset vào AudioManager trong SampleScene & MainMenu (nếu có)
        List<string> linkedScenes = new List<string>();
        string[] targetScenes = { SampleScenePath, MainMenuScenePath };
        for (int i = 0; i < targetScenes.Length; i++)
        {
            string scenePath = targetScenes[i];
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(scenePath) == null) continue;

            if (LinkLibraryInScene(scenePath, chapter1Lib))
            {
                linkedScenes.Add(scenePath);
            }
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        // Mở lại đúng Scene người dùng đang làm việc
        if (!string.IsNullOrEmpty(originalScenePath) && File.Exists(GetFullProjectPath(originalScenePath)))
        {
            EditorSceneManager.OpenScene(originalScenePath, OpenSceneMode.Single);
        }

        Selection.activeObject = chapter1Lib;

        Debug.Log(
            $"[AudioAssetSetupUtility] Hoàn tất tạo & gắn '{Chapter1LibraryPath}'!\n" +
            $"- Thư mục đã sẵn sàng: {BgmFolder}, {AmbienceFolder}, {SfxFolder}\n" +
            $"- Đã điền sẵn {Chapter1BgmKeys.Length} BGM + {Chapter1AmbienceKeys.Length} Ambience + {Chapter1SfxKeys.Length} SFX key chuẩn Chapter 1.\n" +
            $"- Đã gắn vào AudioManager tại Scene: {(linkedScenes.Count > 0 ? string.Join(", ", linkedScenes) : "Chưa tìm thấy AudioManager")}"
        );
    }

    // ================= MENU 2: TỐI ƯU CẤU HÌNH IMPORT AUDIO (PC & MOBILE) =================

    [MenuItem("Vong Nguyet/Audio/Optimize All Audio Import Settings (PC & Mobile)")]
    public static void OptimizeAllAudioImportSettings()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Audio"))
        {
            Debug.LogWarning("[AudioAssetSetupUtility] Thư mục 'Assets/Audio' chưa tồn tại.");
            return;
        }

        string[] guids = AssetDatabase.FindAssets("t:AudioClip", new[] { "Assets/Audio" });
        int optimizedBgmAmbCount = 0;
        int optimizedSfxCount = 0;

        AssetDatabase.StartAssetEditing();
        try
        {
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                if (string.IsNullOrEmpty(path)) continue;

                AudioImporter importer = AssetImporter.GetAtPath(path) as AudioImporter;
                if (importer == null) continue;

                bool isBgmOrAmbience = path.StartsWith(BgmFolder + "/", StringComparison.OrdinalIgnoreCase)
                                       || path.StartsWith(AmbienceFolder + "/", StringComparison.OrdinalIgnoreCase);
                bool isSfx = path.StartsWith(SfxFolder + "/", StringComparison.OrdinalIgnoreCase);

                if (!isBgmOrAmbience && !isSfx)
                {
                    continue;
                }

                AudioImporterSampleSettings settings = importer.defaultSampleSettings;
                if (isBgmOrAmbience)
                {
                    // BGM & Ambience có thời lượng dài: dùng Streaming + Vorbis (quality 0.65)
                    // để đọc luồng trực tiếp từ bộ nhớ lưu trữ, tiết kiệm tối đa RAM trên điện thoại Android
                    settings.loadType = AudioClipLoadType.Streaming;
                    settings.compressionFormat = AudioCompressionFormat.Vorbis;
                    settings.quality = 0.65f;
                    importer.defaultSampleSettings = settings;
                    importer.SaveAndReimport();
                    optimizedBgmAmbCount++;
                }
                else
                {
                    // SFX có thời lượng ngắn (< 1s): dùng DecompressOnLoad + ADPCM + ForceToMono
                    // để giải nén sẵn trong RAM giúp phát tức thì không trễ frame và giảm một nửa dung lượng
                    settings.loadType = AudioClipLoadType.DecompressOnLoad;
                    settings.compressionFormat = AudioCompressionFormat.ADPCM;
                    importer.forceToMono = true;
                    importer.defaultSampleSettings = settings;
                    importer.SaveAndReimport();
                    optimizedSfxCount++;
                }
            }
        }
        finally
        {
            AssetDatabase.StopAssetEditing();
            AssetDatabase.SaveAssets();
        }

        Debug.Log(
            $"[AudioAssetSetupUtility] Đã tối ưu Audio Import Settings cho {optimizedBgmAmbCount + optimizedSfxCount} tệp!\n" +
            $"- BGM & Ambience (Streaming / Vorbis 0.65): {optimizedBgmAmbCount} tệp\n" +
            $"- SFX (DecompressOnLoad / ADPCM / Mono): {optimizedSfxCount} tệp"
        );
    }

    // ================= MENU 3: TỰ ĐỘNG NỐI AUDIOCLIP THEO TÊN TỆP =================

    [MenuItem("Vong Nguyet/Audio/Auto-Bind Audio Clips by Filename")]
    public static void AutoBindAudioClipsByFilename()
    {
        // 1. Ưu tiên lấy AudioLibrary đang chọn trên cửa sổ Project; nếu chưa chọn thì nạp mặc định Chapter 1
        AudioLibrary targetLibrary = Selection.activeObject as AudioLibrary;
        if (targetLibrary == null)
        {
            AudioLibrary[] selectedLibs = Selection.GetFiltered<AudioLibrary>(SelectionMode.Assets);
            if (selectedLibs != null && selectedLibs.Length > 0)
            {
                targetLibrary = selectedLibs[0];
            }
        }

        if (targetLibrary == null)
        {
            targetLibrary = AssetDatabase.LoadAssetAtPath<AudioLibrary>(Chapter1LibraryPath);
        }

        if (targetLibrary == null)
        {
            Debug.LogWarning(
                $"[AudioAssetSetupUtility] Không tìm thấy AudioLibrary nào được chọn và chưa có tệp mặc định '{Chapter1LibraryPath}'. " +
                "Hãy chạy 'Vong Nguyet/Audio/Create & Link Chapter 1 AudioLibrary' trước."
            );
            return;
        }

        // 2. Quét toàn bộ AudioClip trong 3 thư mục BGM, Ambience, SFX (khớp không phân biệt hoa/thường, bỏ khoảng trắng thừa)
        Dictionary<string, AudioClip> bgmClips = ScanClipsInFolder(BgmFolder);
        Dictionary<string, AudioClip> ambienceClips = ScanClipsInFolder(AmbienceFolder);
        Dictionary<string, AudioClip> sfxClips = ScanClipsInFolder(SfxFolder);

        Dictionary<string, AudioClip> allClips = new Dictionary<string, AudioClip>(StringComparer.OrdinalIgnoreCase);
        MergeClips(allClips, bgmClips);
        MergeClips(allClips, ambienceClips);
        MergeClips(allClips, sfxClips);

        // 3. Dùng SerializedObject để CHỈ gán trường 'clip', giữ nguyên 100% defaultVolume và các cấu hình cũ
        SerializedObject libSO = new SerializedObject(targetLibrary);
        libSO.Update();

        int boundCount = 0;
        int totalEntries = 0;
        List<string> missingKeys = new List<string>();

        BindEntriesInList(libSO, "bgmEntries", bgmClips, allClips, ref boundCount, ref totalEntries, missingKeys);
        BindEntriesInList(libSO, "ambienceEntries", ambienceClips, allClips, ref boundCount, ref totalEntries, missingKeys);
        BindEntriesInList(libSO, "sfxEntries", sfxClips, allClips, ref boundCount, ref totalEntries, missingKeys);

        libSO.ApplyModifiedProperties();
        EditorUtility.SetDirty(targetLibrary);
        AssetDatabase.SaveAssets();

        string libraryPath = AssetDatabase.GetAssetPath(targetLibrary);
        string missingSummary = missingKeys.Count > 0
            ? $"\n- Còn thiếu tệp cho {missingKeys.Count} key: {string.Join(", ", missingKeys)}"
            : "\n- Đã khớp đủ 100% key, không thiếu tệp âm thanh nào!";

        Debug.Log(
            $"[AudioAssetSetupUtility] Hoàn tất Auto-Bind cho '{libraryPath}': " +
            $"đã nối thành công {boundCount}/{totalEntries} AudioClip (giữ nguyên defaultVolume)." +
            missingSummary
        );
    }

    // ================= HÀM TIỆN ÍCH NỘI BỘ =================

    private static void UpsertAudioEntries(SerializedObject libSO, string listPropertyName, string[] requiredKeys, float defaultVolume, bool loop)
    {
        SerializedProperty listProp = libSO.FindProperty(listPropertyName);
        if (listProp == null || !listProp.isArray)
        {
            Debug.LogError($"[AudioAssetSetupUtility] Không tìm thấy SerializedProperty '{listPropertyName}' trên AudioLibrary.");
            return;
        }

        for (int k = 0; k < requiredKeys.Length; k++)
        {
            string key = requiredKeys[k];
            bool exists = false;

            for (int i = 0; i < listProp.arraySize; i++)
            {
                SerializedProperty elem = listProp.GetArrayElementAtIndex(i);
                SerializedProperty keyProp = elem != null ? elem.FindPropertyRelative("key") : null;
                if (keyProp != null && string.Equals(keyProp.stringValue, key, StringComparison.OrdinalIgnoreCase))
                {
                    exists = true;
                    break;
                }
            }

            if (!exists)
            {
                int index = listProp.arraySize;
                listProp.InsertArrayElementAtIndex(index);
                SerializedProperty elem = listProp.GetArrayElementAtIndex(index);
                if (elem != null)
                {
                    SerializedProperty keyProp = elem.FindPropertyRelative("key");
                    SerializedProperty clipProp = elem.FindPropertyRelative("clip");
                    SerializedProperty volProp = elem.FindPropertyRelative("defaultVolume");
                    SerializedProperty loopProp = elem.FindPropertyRelative("loop");
                    SerializedProperty pitchProp = elem.FindPropertyRelative("pitchVariance");

                    if (keyProp != null) keyProp.stringValue = key;
                    if (clipProp != null) clipProp.objectReferenceValue = null;
                    if (volProp != null) volProp.floatValue = defaultVolume;
                    if (loopProp != null) loopProp.boolValue = loop;
                    if (pitchProp != null) pitchProp.floatValue = 0f;
                }
            }
        }
    }

    private static bool LinkLibraryInScene(string scenePath, AudioLibrary chapter1Lib)
    {
        Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        if (!scene.IsValid()) return false;

        AudioManager audioManager = UnityEngine.Object.FindFirstObjectByType<AudioManager>(FindObjectsInactive.Include);
        if (audioManager == null)
        {
            return false;
        }

        SerializedObject managerSO = new SerializedObject(audioManager);
        SerializedProperty libsProp = managerSO.FindProperty("audioLibraries");
        if (libsProp == null || !libsProp.isArray)
        {
            Debug.LogError("[AudioAssetSetupUtility] Không tìm thấy SerializedProperty 'audioLibraries' trên AudioManager.");
            return false;
        }

        bool alreadyLinked = false;
        for (int i = 0; i < libsProp.arraySize; i++)
        {
            SerializedProperty elem = libsProp.GetArrayElementAtIndex(i);
            if (elem != null && elem.objectReferenceValue == chapter1Lib)
            {
                alreadyLinked = true;
                break;
            }
        }

        if (!alreadyLinked)
        {
            // Chèn lên vị trí 0 để Chapter 1 AudioLibrary luôn được ưu tiên tra cứu trước
            libsProp.InsertArrayElementAtIndex(0);
            libsProp.GetArrayElementAtIndex(0).objectReferenceValue = chapter1Lib;
            managerSO.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(audioManager);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        return true;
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

    private static string GetFullProjectPath(string assetPath)
    {
        string projectRoot = Path.GetDirectoryName(Application.dataPath);
        return Path.Combine(projectRoot ?? string.Empty, assetPath);
    }

    private static Dictionary<string, AudioClip> ScanClipsInFolder(string folderPath)
    {
        Dictionary<string, AudioClip> result = new Dictionary<string, AudioClip>(StringComparer.OrdinalIgnoreCase);
        if (!AssetDatabase.IsValidFolder(folderPath))
        {
            return result;
        }

        string[] guids = AssetDatabase.FindAssets("t:AudioClip", new[] { folderPath });
        for (int i = 0; i < guids.Length; i++)
        {
            string assetPath = AssetDatabase.GUIDToAssetPath(guids[i]);
            if (string.IsNullOrEmpty(assetPath)) continue;

            AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(assetPath);
            if (clip == null) continue;

            string normalizedName = Path.GetFileNameWithoutExtension(assetPath)?.Trim();
            if (string.IsNullOrEmpty(normalizedName)) continue;

            // Ưu tiên tệp đầu tiên nếu có trùng tên khác phần mở rộng
            if (!result.ContainsKey(normalizedName))
            {
                result[normalizedName] = clip;
            }
        }

        return result;
    }

    private static void MergeClips(Dictionary<string, AudioClip> target, Dictionary<string, AudioClip> source)
    {
        foreach (KeyValuePair<string, AudioClip> pair in source)
        {
            if (!target.ContainsKey(pair.Key))
            {
                target[pair.Key] = pair.Value;
            }
        }
    }

    private static void BindEntriesInList(
        SerializedObject libSO,
        string listPropertyName,
        Dictionary<string, AudioClip> primaryPool,
        Dictionary<string, AudioClip> fallbackPool,
        ref int boundCount,
        ref int totalEntries,
        List<string> missingKeys)
    {
        SerializedProperty listProp = libSO.FindProperty(listPropertyName);
        if (listProp == null || !listProp.isArray)
        {
            Debug.LogError($"[AudioAssetSetupUtility] Không tìm thấy SerializedProperty '{listPropertyName}' trên AudioLibrary.");
            return;
        }

        for (int i = 0; i < listProp.arraySize; i++)
        {
            SerializedProperty elem = listProp.GetArrayElementAtIndex(i);
            if (elem == null) continue;

            SerializedProperty keyProp = elem.FindPropertyRelative("key");
            SerializedProperty clipProp = elem.FindPropertyRelative("clip");
            if (keyProp == null || clipProp == null) continue;

            string rawKey = keyProp.stringValue;
            string normalizedKey = string.IsNullOrWhiteSpace(rawKey) ? string.Empty : rawKey.Trim();
            if (string.IsNullOrEmpty(normalizedKey)) continue;

            totalEntries++;

            // Ưu tiên tìm đúng thư mục theo loại (BGM/Ambience/SFX), nếu không thấy mới tra chéo trong cả 3 thư mục
            if ((primaryPool.TryGetValue(normalizedKey, out AudioClip matchedClip) ||
                 fallbackPool.TryGetValue(normalizedKey, out matchedClip)) && matchedClip != null)
            {
                // Chỉ gán đúng trường clip, tuyệt đối không động vào defaultVolume/loop/pitchVariance
                clipProp.objectReferenceValue = matchedClip;
                boundCount++;
            }
            else
            {
                missingKeys.Add(normalizedKey);
            }
        }
    }
}
