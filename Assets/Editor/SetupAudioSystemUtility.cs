#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Công cụ Unity Editor thiết lập đồng bộ hệ thống AudioManager & tự sinh clip Placeholder .wav sạch sẽ
/// cho các key còn thiếu trong Chapter 1 (mở rộng đa Chapter, chạy lặp an toàn, hỗ trợ Undo):
/// 1) Ưu tiên dùng sẵn Assets/Data/AudioLibrary_Chapter1.asset (hoặc tạo Assets/Data/Audio/AudioLibrary_Ch1.asset nếu chưa có).
/// 2) Quét clip thật trong Assets/Audio/(BGM, Ambience, SFX) để nối tự động; chỉ những key chưa có file thật mới tự tổng hợp
///    file .wav sóng âm dịu tai (16-bit PCM, mượt, không chói) vào Assets/Audio/Placeholder/ rồi tự gán vào thư viện.
/// 3) Tạo/cập nhật AudioManager trong Scene đang mở (đấu đủ BgmSourceA/B, AmbSourceA/B, UiSfxSource, SfxSource và AudioLibrary).
/// </summary>
public static class SetupAudioSystemUtility
{
    private const string BgmFolder = "Assets/Audio/BGM";
    private const string AmbienceFolder = "Assets/Audio/Ambience";
    private const string SfxFolder = "Assets/Audio/SFX";
    private const string PlaceholderFolder = "Assets/Audio/Placeholder";

    // Ưu tiên tái sử dụng AudioLibrary_Chapter1.asset đang được gắn sẵn trên SampleScene & MainMenu
    private const string ExistingChapter1LibraryPath = "Assets/Data/AudioLibrary_Chapter1.asset";
    private const string FallbackChapter1LibraryPath = "Assets/Data/Audio/AudioLibrary_Ch1.asset";

    private const int SampleRate = 44100;

    private enum AudioGroup
    {
        Bgm,
        Ambience,
        Sfx
    }

    private readonly struct AudioSpec
    {
        public readonly string Key;
        public readonly AudioGroup Group;
        public readonly float DefaultVolume;
        public readonly bool Loop;
        public readonly float PitchMin;
        public readonly float PitchMax;

        public AudioSpec(string key, AudioGroup group, float defaultVolume, bool loop, float pitchMin = 1f, float pitchMax = 1f)
        {
            Key = key;
            Group = group;
            DefaultVolume = defaultVolume;
            Loop = loop;
            PitchMin = pitchMin;
            PitchMax = pitchMax;
        }
    }

    // Danh sách 27 key âm thanh thiết yếu của Chapter 1 (gồm cả 2 Ending, Phòng Bệnh Viện và Tiếng bước chân)
    private static readonly AudioSpec[] EssentialChapter1Specs =
    {
        // BGM (7)
        new AudioSpec(AudioKeys.BGM_MainMenu,        AudioGroup.Bgm,      0.75f, true),
        new AudioSpec(AudioKeys.BGM_Mansion_Calm,    AudioGroup.Bgm,      0.75f, true),
        new AudioSpec(AudioKeys.BGM_Mansion_Tension, AudioGroup.Bgm,      0.75f, true),
        new AudioSpec(AudioKeys.BGM_Flood_Panic,     AudioGroup.Bgm,      0.78f, true),
        new AudioSpec(AudioKeys.BGM_Epilogue,        AudioGroup.Bgm,      0.75f, true),
        new AudioSpec(AudioKeys.BGM_Ending_Bad,      AudioGroup.Bgm,      0.72f, true),
        new AudioSpec(AudioKeys.BGM_Ending_Open,     AudioGroup.Bgm,      0.72f, true),

        // Ambience (5)
        new AudioSpec(AudioKeys.AMB_Rain_Light,       AudioGroup.Ambience, 0.35f, true),
        new AudioSpec(AudioKeys.AMB_Rain_Heavy,       AudioGroup.Ambience, 0.75f, true),
        new AudioSpec(AudioKeys.AMB_Mansion_Silent,   AudioGroup.Ambience, 0.70f, true),
        new AudioSpec(AudioKeys.AMB_Stream_Morning,   AudioGroup.Ambience, 0.70f, true),
        new AudioSpec(AudioKeys.AMB_Hospital_Monitor, AudioGroup.Ambience, 0.55f, true),

        // SFX (16) — gắn dải pitchMin..pitchMax tự nhiên cho từng loại tương tác
        new AudioSpec(AudioKeys.SFX_UI_Click,          AudioGroup.Sfx, 0.85f, false, 1.00f, 1.00f),
        new AudioSpec(AudioKeys.SFX_Footstep,          AudioGroup.Sfx, 0.55f, false, 0.92f, 1.08f),
        new AudioSpec(AudioKeys.SFX_Door_Open,         AudioGroup.Sfx, 0.90f, false, 0.96f, 1.04f),
        new AudioSpec(AudioKeys.SFX_Door_Locked,       AudioGroup.Sfx, 0.90f, false, 0.97f, 1.03f),
        new AudioSpec(AudioKeys.SFX_Item_Pickup,       AudioGroup.Sfx, 0.90f, false, 0.97f, 1.03f),
        new AudioSpec(AudioKeys.SFX_Paper_Rustle,      AudioGroup.Sfx, 0.88f, false, 0.95f, 1.05f),
        new AudioSpec(AudioKeys.SFX_Fuse_Switch,       AudioGroup.Sfx, 0.90f, false, 0.95f, 1.05f),
        new AudioSpec(AudioKeys.SFX_Power_Out,         AudioGroup.Sfx, 0.95f, false, 1.00f, 1.00f),
        new AudioSpec(AudioKeys.SFX_Power_On,          AudioGroup.Sfx, 0.95f, false, 1.00f, 1.00f),
        new AudioSpec(AudioKeys.SFX_Keypad_Beep,       AudioGroup.Sfx, 0.85f, false, 0.98f, 1.02f),
        new AudioSpec(AudioKeys.SFX_Keypad_Success,    AudioGroup.Sfx, 0.90f, false, 1.00f, 1.00f),
        new AudioSpec(AudioKeys.SFX_Keypad_Error,      AudioGroup.Sfx, 0.90f, false, 1.00f, 1.00f),
        new AudioSpec(AudioKeys.SFX_Medicine_Pick,     AudioGroup.Sfx, 0.88f, false, 0.95f, 1.05f),
        new AudioSpec(AudioKeys.SFX_Thunder,           AudioGroup.Sfx, 0.95f, false, 0.94f, 1.04f),
        new AudioSpec(AudioKeys.SFX_FlashFlood,        AudioGroup.Sfx, 0.95f, false, 1.00f, 1.00f),
        new AudioSpec(AudioKeys.SFX_Ending_ChairFall,  AudioGroup.Sfx, 0.95f, false, 1.00f, 1.00f),
        new AudioSpec(AudioKeys.SFX_DialogueBlip,      AudioGroup.Sfx, 0.85f, false, 0.94f, 1.06f)
    };

    [MenuItem("Vong Nguyet/Audio/30. Setup AudioManager & Placeholder Clips", false, 30)]
    public static void SetupAudioManagerAndPlaceholderClips()
    {
        Scene activeScene = EditorSceneManager.GetActiveScene();
        if (!activeScene.IsValid())
        {
            Debug.LogWarning("[SetupAudioSystemUtility] Không có Scene hợp lệ nào đang mở.");
            return;
        }

        // Quét lại AssetDatabase trước để nhận diện ngay các file .wav vừa thêm (VD: SFX_Ending_ChairFall.wav)
        AssetDatabase.Refresh();

        // 1. Đảm bảo hệ thống thư mục Assets/Audio/(BGM, Ambience, SFX, Placeholder) tồn tại
        EnsureFolderExists("Assets/Audio");
        EnsureFolderExists(BgmFolder);
        EnsureFolderExists(AmbienceFolder);
        EnsureFolderExists(SfxFolder);
        EnsureFolderExists(PlaceholderFolder);

        // 2. Tái sử dụng AudioLibrary_Chapter1.asset hiện có hoặc tạo mới tại Assets/Data/Audio/AudioLibrary_Ch1.asset
        AudioLibrary chapter1Library = LoadOrCreateChapter1Library(out string libraryPath);

        // 3. Quét trước toàn bộ clip thật trong Assets/Audio/(BGM, Ambience, SFX)
        Dictionary<string, AudioClip> realBgmClips = ScanClipsInFolder(BgmFolder);
        Dictionary<string, AudioClip> realAmbClips = ScanClipsInFolder(AmbienceFolder);
        Dictionary<string, AudioClip> realSfxClips = ScanClipsInFolder(SfxFolder);
        Dictionary<string, AudioClip> allRealClips = new Dictionary<string, AudioClip>(StringComparer.OrdinalIgnoreCase);
        MergeDictionary(allRealClips, realBgmClips);
        MergeDictionary(allRealClips, realAmbClips);
        MergeDictionary(allRealClips, realSfxClips);

        // 4. Với các key còn thiếu file thật -> tự tổng hợp .wav dịu tai lưu vào Assets/Audio/Placeholder/
        List<string> generatedPlaceholders = new List<string>();
        bool anyWavCreated = false;
        for (int i = 0; i < EssentialChapter1Specs.Length; i++)
        {
            AudioSpec spec = EssentialChapter1Specs[i];
            if (allRealClips.ContainsKey(spec.Key))
            {
                continue;
            }

            string placeholderAssetPath = $"{PlaceholderFolder}/{spec.Key}.wav";
            string fullDiskPath = GetFullDiskPath(placeholderAssetPath);
            if (!File.Exists(fullDiskPath))
            {
                GenerateCleanPlaceholderWav(spec, fullDiskPath);
                generatedPlaceholders.Add(placeholderAssetPath);
                anyWavCreated = true;
            }
        }

        if (anyWavCreated)
        {
            AssetDatabase.Refresh();
        }

        Dictionary<string, AudioClip> placeholderClips = ScanClipsInFolder(PlaceholderFolder);

        // 5. Đồng bộ 27 mục vào AudioLibrary (ưu tiên clip thật, giữ nguyên defaultVolume đã tinh chỉnh, điền pitchMin/Max)
        List<string> realBoundLog = new List<string>();
        List<string> placeholderBoundLog = new List<string>();

        SerializedObject libSO = new SerializedObject(chapter1Library);
        libSO.Update();

        for (int i = 0; i < EssentialChapter1Specs.Length; i++)
        {
            AudioSpec spec = EssentialChapter1Specs[i];
            string listPropName = GetListPropertyName(spec.Group);

            AudioClip resolvedClip = null;
            bool isFromRealFolder = false;

            Dictionary<string, AudioClip> primaryRealPool = spec.Group == AudioGroup.Bgm
                ? realBgmClips
                : (spec.Group == AudioGroup.Ambience ? realAmbClips : realSfxClips);

            if (primaryRealPool.TryGetValue(spec.Key, out AudioClip directReal) && directReal != null)
            {
                resolvedClip = directReal;
                isFromRealFolder = true;
            }
            else if (allRealClips.TryGetValue(spec.Key, out AudioClip crossReal) && crossReal != null)
            {
                resolvedClip = crossReal;
                isFromRealFolder = true;
            }
            else if (placeholderClips.TryGetValue(spec.Key, out AudioClip placeholderClip) && placeholderClip != null)
            {
                resolvedClip = placeholderClip;
            }

            UpsertLibraryEntry(libSO, listPropName, spec, resolvedClip);

            if (resolvedClip != null)
            {
                string clipAssetPath = AssetDatabase.GetAssetPath(resolvedClip);
                if (isFromRealFolder)
                {
                    realBoundLog.Add($"{spec.Key} <- {clipAssetPath}");
                }
                else
                {
                    placeholderBoundLog.Add($"{spec.Key} <- {clipAssetPath}");
                }
            }
        }

        libSO.ApplyModifiedProperties();
        EditorUtility.SetDirty(chapter1Library);

        // 6. Tạo hoặc cập nhật AudioManager trong Scene hiện tại (Undo + FindObjectsInactive.Include, không nhân đôi)
        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Setup AudioManager & Placeholder Clips");
        int undoGroup = Undo.GetCurrentGroup();

        AudioManager manager = EnsureAudioManagerInScene(activeScene, out bool createdManager);
        EnsureManagerAudioSourcesAndLibrary(manager, chapter1Library);

        Undo.CollapseUndoOperations(undoGroup);
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(activeScene);

        // 7. In báo cáo chi tiết trên Console
        StringBuilder sb = new StringBuilder(1024);
        sb.AppendLine($"[SetupAudioSystemUtility] Hoàn tất thiết lập AudioManager & AudioLibrary trên Scene '{activeScene.name}':");
        sb.AppendLine($"- AudioLibrary sử dụng: '{libraryPath}' (tổng {EssentialChapter1Specs.Length} key Chapter 1).");
        sb.AppendLine($"- AudioManager: {(createdManager ? "đã tạo mới" : "đã đồng bộ bản hiện có")} trên '{manager.gameObject.name}' (đủ BgmSourceA/B, AmbSourceA/B, UiSfxSource, SfxSource).");
        sb.AppendLine($"- Đã liên kết clip thật từ Assets/Audio/ ({realBoundLog.Count}):");
        for (int i = 0; i < realBoundLog.Count; i++)
        {
            sb.AppendLine($"   + {realBoundLog[i]}");
        }

        if (placeholderBoundLog.Count > 0)
        {
            sb.AppendLine($"- Đã liên kết clip Placeholder ({placeholderBoundLog.Count}, mới sinh {generatedPlaceholders.Count} file .wav):");
            for (int i = 0; i < placeholderBoundLog.Count; i++)
            {
                sb.AppendLine($"   + {placeholderBoundLog[i]}");
            }
        }

        sb.Append("=> Hãy bấm Ctrl + S để lưu Scene!");
        Debug.Log(sb.ToString());
    }

    // ================= 1. QUẢN LÝ AUDIOLIBRARY & AUDIOMANAGER =================

    private static AudioLibrary LoadOrCreateChapter1Library(out string libraryPath)
    {
        AudioLibrary existing = AssetDatabase.LoadAssetAtPath<AudioLibrary>(ExistingChapter1LibraryPath);
        if (existing != null)
        {
            libraryPath = ExistingChapter1LibraryPath;
            return existing;
        }

        AudioLibrary fallbackExisting = AssetDatabase.LoadAssetAtPath<AudioLibrary>(FallbackChapter1LibraryPath);
        if (fallbackExisting != null)
        {
            libraryPath = FallbackChapter1LibraryPath;
            return fallbackExisting;
        }

        EnsureFolderExists("Assets/Data");
        EnsureFolderExists("Assets/Data/Audio");

        AudioLibrary created = ScriptableObject.CreateInstance<AudioLibrary>();
        AssetDatabase.CreateAsset(created, FallbackChapter1LibraryPath);
        libraryPath = FallbackChapter1LibraryPath;
        return created;
    }

    private static AudioManager EnsureAudioManagerInScene(Scene activeScene, out bool createdNew)
    {
        createdNew = false;
        AudioManager[] existing = UnityEngine.Object.FindObjectsByType<AudioManager>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < existing.Length; i++)
        {
            if (existing[i] != null && existing[i].gameObject.scene == activeScene)
            {
                return existing[i];
            }
        }

        GameObject go = new GameObject("AudioManager");
        SceneManager.MoveGameObjectToScene(go, activeScene);
        Undo.RegisterCreatedObjectUndo(go, "Create AudioManager");
        createdNew = true;
        return Undo.AddComponent<AudioManager>(go);
    }

    private static void EnsureManagerAudioSourcesAndLibrary(AudioManager manager, AudioLibrary chapter1Library)
    {
        Undo.RecordObject(manager, "Configure AudioManager Sources & Library");
        SerializedObject managerSO = new SerializedObject(manager);
        managerSO.Update();

        // Đảm bảo đủ 6 AudioSource con (2 BGM Crossfade, 2 Ambience Crossfade, 1 UI SFX cố định pitch, 1 Gameplay SFX)
        EnsureAssignedAudioSource(manager, managerSO, "bgmSourceA", "BgmSourceA", loop: true);
        EnsureAssignedAudioSource(manager, managerSO, "bgmSourceB", "BgmSourceB", loop: true);
        EnsureAssignedAudioSource(manager, managerSO, "ambSourceA", "AmbSourceA", loop: true);
        EnsureAssignedAudioSource(manager, managerSO, "ambSourceB", "AmbSourceB", loop: true);
        EnsureAssignedAudioSource(manager, managerSO, "uiSfxSource", "UiSfxSource", loop: false);
        EnsureAssignedAudioSource(manager, managerSO, "sfxSource", "SfxSource", loop: false);

        // Đảm bảo chapter1Library có mặt ở đầu danh sách audioLibraries (ưu tiên tra cứu trước)
        SerializedProperty libsProp = managerSO.FindProperty("audioLibraries");
        if (libsProp != null && libsProp.isArray)
        {
            bool alreadyLinked = false;
            for (int i = 0; i < libsProp.arraySize; i++)
            {
                if (libsProp.GetArrayElementAtIndex(i).objectReferenceValue == chapter1Library)
                {
                    alreadyLinked = true;
                    break;
                }
            }

            if (!alreadyLinked)
            {
                libsProp.InsertArrayElementAtIndex(0);
                libsProp.GetArrayElementAtIndex(0).objectReferenceValue = chapter1Library;
            }
        }

        // Nếu trường audioLibrary dự phòng đang trống thì gán luôn chapter1Library
        SerializedProperty fallbackLibProp = managerSO.FindProperty("audioLibrary");
        if (fallbackLibProp != null && fallbackLibProp.objectReferenceValue == null)
        {
            fallbackLibProp.objectReferenceValue = chapter1Library;
        }

        managerSO.ApplyModifiedProperties();
        EditorUtility.SetDirty(manager);
    }

    private static void EnsureAssignedAudioSource(
        AudioManager manager,
        SerializedObject managerSO,
        string propName,
        string childName,
        bool loop)
    {
        SerializedProperty prop = managerSO.FindProperty(propName);
        if (prop == null) return;

        AudioSource src = prop.objectReferenceValue as AudioSource;
        if (src == null)
        {
            Transform child = manager.transform.Find(childName);
            if (child == null)
            {
                GameObject childGO = new GameObject(childName);
                Undo.RegisterCreatedObjectUndo(childGO, $"Create {childName}");
                child = childGO.transform;
                child.SetParent(manager.transform, false);
            }

            src = child.GetComponent<AudioSource>();
            if (src == null)
            {
                src = Undo.AddComponent<AudioSource>(child.gameObject);
            }

            prop.objectReferenceValue = src;
        }

        Undo.RecordObject(src, $"Configure {childName}");
        src.playOnAwake = false;
        src.loop = loop;
        src.spatialBlend = 0f; // Âm thanh 2D toàn màn hình
        EditorUtility.SetDirty(src);
    }

    private static void UpsertLibraryEntry(SerializedObject libSO, string listPropName, AudioSpec spec, AudioClip resolvedClip)
    {
        SerializedProperty listProp = libSO.FindProperty(listPropName);
        if (listProp == null || !listProp.isArray) return;

        SerializedProperty existingElem = null;
        for (int i = 0; i < listProp.arraySize; i++)
        {
            SerializedProperty elem = listProp.GetArrayElementAtIndex(i);
            SerializedProperty keyProp = elem != null ? elem.FindPropertyRelative("key") : null;
            if (keyProp != null && string.Equals(keyProp.stringValue, spec.Key, StringComparison.OrdinalIgnoreCase))
            {
                existingElem = elem;
                break;
            }
        }

        if (existingElem == null)
        {
            int idx = listProp.arraySize;
            listProp.InsertArrayElementAtIndex(idx);
            existingElem = listProp.GetArrayElementAtIndex(idx);
            if (existingElem != null)
            {
                SetStringProp(existingElem, "key", spec.Key);
                SetFloatProp(existingElem, "defaultVolume", spec.DefaultVolume);
                SetBoolProp(existingElem, "loop", spec.Loop);
                SetFloatProp(existingElem, "pitchVariance", 0f);
                SetFloatProp(existingElem, "pitchMin", spec.PitchMin);
                SetFloatProp(existingElem, "pitchMax", spec.PitchMax);
            }
        }
        else
        {
            // Khởi tạo pitchMin/pitchMax nếu bản asset cũ chưa có giá trị (serialized mặc định 0)
            SerializedProperty pMinProp = existingElem.FindPropertyRelative("pitchMin");
            SerializedProperty pMaxProp = existingElem.FindPropertyRelative("pitchMax");
            if (pMinProp != null && pMinProp.floatValue <= 0.01f) pMinProp.floatValue = spec.PitchMin;
            if (pMaxProp != null && pMaxProp.floatValue <= 0.01f) pMaxProp.floatValue = spec.PitchMax;
        }

        if (existingElem != null && resolvedClip != null)
        {
            SerializedProperty clipProp = existingElem.FindPropertyRelative("clip");
            if (clipProp != null)
            {
                // Không ghi đè nếu đã có clip thật gán sẵn và resolvedClip chỉ là placeholder
                AudioClip currentClip = clipProp.objectReferenceValue as AudioClip;
                string currentPath = currentClip != null ? AssetDatabase.GetAssetPath(currentClip) : string.Empty;
                bool currentIsReal = currentClip != null && !currentPath.StartsWith(PlaceholderFolder, StringComparison.OrdinalIgnoreCase);
                string resolvedPath = AssetDatabase.GetAssetPath(resolvedClip);
                bool resolvedIsPlaceholder = resolvedPath.StartsWith(PlaceholderFolder, StringComparison.OrdinalIgnoreCase);

                if (!(currentIsReal && resolvedIsPlaceholder))
                {
                    clipProp.objectReferenceValue = resolvedClip;
                }
            }
        }
    }

    // ================= 2. BỘ TỔNG HỢP FILE .WAV PLACEHOLDER DỊU TAI =================

    private static void GenerateCleanPlaceholderWav(AudioSpec spec, string fullDiskPath)
    {
        float[] samples;

        if (string.Equals(spec.Key, AudioKeys.BGM_Ending_Bad, StringComparison.OrdinalIgnoreCase))
        {
            // Hợp âm thứ trầm buồn (D2-A2-F3-D4), sóng sin êm dịu, lặp mượt 6 giây
            samples = SynthesizeAmbientPad(6.0f, new[] { 146.83f, 220.00f, 349.23f, 293.66f }, 0.14f, lfoHz: 0.1667f);
        }
        else if (string.Equals(spec.Key, AudioKeys.BGM_Ending_Open, StringComparison.OrdinalIgnoreCase))
        {
            // Hợp âm trưởng ấm man mác (C3-G3-B3-E4), sóng sin trong trẻo, lặp mượt 6 giây
            samples = SynthesizeAmbientPad(6.0f, new[] { 130.81f, 196.00f, 246.94f, 329.63f }, 0.14f, lfoHz: 0.1667f);
        }
        else if (string.Equals(spec.Key, AudioKeys.AMB_Hospital_Monitor, StringComparison.OrdinalIgnoreCase))
        {
            // Tiếng phòng bệnh viện tĩnh lặng + nhịp máy đo tim bíp dịu mỗi 1.0 giây (880Hz, không chói)
            samples = SynthesizeHospitalMonitor(4.0f);
        }
        else if (string.Equals(spec.Key, AudioKeys.SFX_Footstep, StringComparison.OrdinalIgnoreCase))
        {
            // Tiếng bước chân gỗ êm dịu (thump tần số thấp 115Hz -> 55Hz + tiếng ma sát rất nhẹ)
            samples = SynthesizeSoftFootstep(0.14f);
        }
        else if (spec.Group == AudioGroup.Bgm)
        {
            samples = SynthesizeAmbientPad(4.0f, new[] { 164.81f, 246.94f, 329.63f }, 0.13f, lfoHz: 0.25f);
        }
        else if (spec.Group == AudioGroup.Ambience)
        {
            samples = SynthesizeAmbientPad(4.0f, new[] { 110.0f, 165.0f }, 0.08f, lfoHz: 0.25f);
        }
        else
        {
            // SFX tổng hợp mặc định: tiếng click/chime sóng sin mềm ngắn 0.12s
            samples = SynthesizeSoftClick(0.12f, 520f);
        }

        WritePcm16MonoWav(fullDiskPath, samples, SampleRate);
    }

    private static float[] SynthesizeAmbientPad(float durationSec, float[] freqs, float peakGain, float lfoHz)
    {
        int count = Mathf.RoundToInt(durationSec * SampleRate);
        float[] data = new float[count];
        float invCount = 1f / count;
        float invFreqCount = 1f / Mathf.Max(1, freqs.Length);

        for (int i = 0; i < count; i++)
        {
            float t = i / (float)SampleRate;
            // Đồng bộ chu kỳ nguyên theo durationSec để đầu và cuối khớp mượt không nổ tiếng tách khi loop
            float lfo = 0.75f + 0.25f * Mathf.Sin(2f * Mathf.PI * lfoHz * t);
            float sum = 0f;
            for (int f = 0; f < freqs.Length; f++)
            {
                float quantizedCycles = Mathf.Round(freqs[f] * durationSec);
                float phase = 2f * Mathf.PI * quantizedCycles * (i * invCount);
                sum += Mathf.Sin(phase);
            }

            data[i] = Mathf.Clamp(sum * invFreqCount * lfo * peakGain, -0.85f, 0.85f);
        }

        return data;
    }

    private static float[] SynthesizeHospitalMonitor(float durationSec)
    {
        int count = Mathf.RoundToInt(durationSec * SampleRate);
        float[] data = new float[count];

        for (int i = 0; i < count; i++)
        {
            float t = i / (float)SampleRate;
            float beatLocal = t % 1.0f;

            // Tiếng nền phòng bệnh rất nhẹ (sóng trầm 90Hz dịu tai)
            float roomTone = Mathf.Sin(2f * Mathf.PI * 90f * t) * 0.015f;

            // Tiếng bíp máy đo nhịp tim nhẹ trong 70ms đầu mỗi giây (mượt attack/release)
            float beep = 0f;
            if (beatLocal < 0.075f)
            {
                float env = Mathf.Sin(Mathf.PI * (beatLocal / 0.075f));
                env *= env;
                beep = Mathf.Sin(2f * Mathf.PI * 860f * beatLocal) * env * 0.16f;
            }

            data[i] = Mathf.Clamp(roomTone + beep, -0.85f, 0.85f);
        }

        return data;
    }

    private static float[] SynthesizeSoftFootstep(float durationSec)
    {
        int count = Mathf.RoundToInt(durationSec * SampleRate);
        float[] data = new float[count];
        System.Random rng = new System.Random(1408);
        float lowPassState = 0f;

        for (int i = 0; i < count; i++)
        {
            float norm = i / (float)count;
            float t = i / (float)SampleRate;
            float attack = Mathf.Clamp01(t / 0.008f);
            float decay = Mathf.Exp(-norm * 6.5f);
            float env = attack * decay;

            // Thump trầm sàn gỗ (quét nhẹ 115Hz xuống 52Hz) + nhiễu lọc thông thấp rất mịn
            float freq = Mathf.Lerp(115f, 52f, norm);
            float thump = Mathf.Sin(2f * Mathf.PI * freq * t) * 0.42f;

            float white = (float)(rng.NextDouble() * 2.0 - 1.0);
            lowPassState = lowPassState * 0.88f + white * 0.12f;
            float brush = lowPassState * 0.28f;

            data[i] = Mathf.Clamp((thump + brush) * env, -0.85f, 0.85f);
        }

        return data;
    }

    private static float[] SynthesizeSoftClick(float durationSec, float freqHz)
    {
        int count = Mathf.RoundToInt(durationSec * SampleRate);
        float[] data = new float[count];
        for (int i = 0; i < count; i++)
        {
            float t = i / (float)SampleRate;
            float attack = Mathf.Clamp01(t / 0.005f);
            float decay = Mathf.Exp(-t * 32f);
            data[i] = Mathf.Sin(2f * Mathf.PI * freqHz * t) * attack * decay * 0.25f;
        }
        return data;
    }

    private static void WritePcm16MonoWav(string fullPath, float[] samples, int sampleRate)
    {
        string dir = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
        {
            Directory.CreateDirectory(dir);
        }

        int dataSize = samples.Length * 2;
        using (FileStream fs = new FileStream(fullPath, FileMode.Create, FileAccess.Write))
        using (BinaryWriter bw = new BinaryWriter(fs))
        {
            // Header chuẩn RIFF/WAVE PCM 16-bit Mono
            bw.Write(Encoding.ASCII.GetBytes("RIFF"));
            bw.Write(36 + dataSize);
            bw.Write(Encoding.ASCII.GetBytes("WAVE"));
            bw.Write(Encoding.ASCII.GetBytes("fmt "));
            bw.Write(16);
            bw.Write((short)1); // PCM
            bw.Write((short)1); // Mono
            bw.Write(sampleRate);
            bw.Write(sampleRate * 2);
            bw.Write((short)2);
            bw.Write((short)16);
            bw.Write(Encoding.ASCII.GetBytes("data"));
            bw.Write(dataSize);

            for (int i = 0; i < samples.Length; i++)
            {
                short pcm = (short)Mathf.RoundToInt(Mathf.Clamp(samples[i], -1f, 1f) * short.MaxValue);
                bw.Write(pcm);
            }
        }
    }

    // ================= HÀM TIỆN ÍCH NỘI BỘ =================

    private static string GetListPropertyName(AudioGroup group)
    {
        switch (group)
        {
            case AudioGroup.Bgm: return "bgmEntries";
            case AudioGroup.Ambience: return "ambienceEntries";
            default: return "sfxEntries";
        }
    }

    private static Dictionary<string, AudioClip> ScanClipsInFolder(string folderPath)
    {
        Dictionary<string, AudioClip> result = new Dictionary<string, AudioClip>(StringComparer.OrdinalIgnoreCase);
        if (!AssetDatabase.IsValidFolder(folderPath)) return result;

        string[] guids = AssetDatabase.FindAssets("t:AudioClip", new[] { folderPath });
        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            if (string.IsNullOrEmpty(path)) continue;

            AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            if (clip == null) continue;

            string keyName = Path.GetFileNameWithoutExtension(path)?.Trim();
            if (!string.IsNullOrEmpty(keyName) && !result.ContainsKey(keyName))
            {
                result[keyName] = clip;
            }
        }
        return result;
    }

    private static void MergeDictionary(Dictionary<string, AudioClip> target, Dictionary<string, AudioClip> source)
    {
        foreach (KeyValuePair<string, AudioClip> kv in source)
        {
            if (!target.ContainsKey(kv.Key))
            {
                target[kv.Key] = kv.Value;
            }
        }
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

    private static string GetFullDiskPath(string assetPath)
    {
        string projectRoot = Path.GetDirectoryName(Application.dataPath);
        return Path.Combine(projectRoot ?? string.Empty, assetPath);
    }

    private static void SetStringProp(SerializedProperty parent, string relName, string value)
    {
        SerializedProperty p = parent.FindPropertyRelative(relName);
        if (p != null) p.stringValue = value;
    }

    private static void SetFloatProp(SerializedProperty parent, string relName, float value)
    {
        SerializedProperty p = parent.FindPropertyRelative(relName);
        if (p != null) p.floatValue = value;
    }

    private static void SetBoolProp(SerializedProperty parent, string relName, bool value)
    {
        SerializedProperty p = parent.FindPropertyRelative(relName);
        if (p != null) p.boolValue = value;
    }
}
#endif
