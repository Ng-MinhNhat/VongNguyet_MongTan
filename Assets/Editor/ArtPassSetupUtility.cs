#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Công cụ Unity Editor chuẩn hóa quy trình đổ tài nguyên 2D Art (PC 16:9 - 1920x1080):
/// 1) Create Art Folder Structure: tạo cấu trúc thư mục phẳng chuẩn dưới Assets/Art/.
/// 2) Setup Sorting Layers: bổ sung đủ 5 Sorting Layer chuẩn qua TagManager.asset API (không xóa Default).
/// 3) Optimize All Art Sprite Import Settings: cấu hình đồng bộ Sprite, PPU 108/100, tắt Mip Maps, CompressedHQ
///    và chỉ reimport các tệp có thay đổi thông số.
/// </summary>
public static class ArtPassSetupUtility
{
    private const string ArtRootFolder = "Assets/Art";
    private const string BackgroundsFolder = "Assets/Art/Backgrounds";
    private const string CharactersFolder = "Assets/Art/Characters";
    private const string PropsFolder = "Assets/Art/Props";
    private const string MinigamesFolder = "Assets/Art/Minigames";
    private const string UiFolder = "Assets/Art/UI";
    private const string VfxFolder = "Assets/Art/VFX";

    private const string TagManagerAssetPath = "ProjectSettings/TagManager.asset";

    // PPU = 108 khớp chính xác với Camera Orthographic Size = 5 ở độ phân giải chuẩn 1920x1080:
    // chiều cao khung hình = 2 * 5 = 10 Unity units => 1080 px / 10 units = 108 pixels per unit (1:1 sắc nét, không méo tỷ lệ)
    private const float WorldArtPixelsPerUnit = 108f;
    private const float UiArtPixelsPerUnit = 100f;

    private const int DefaultMaxTextureSize = 2048;
    private const int LargeBackgroundMaxTextureSize = 4096;

    private static readonly string[] RequiredArtFolders =
    {
        BackgroundsFolder,
        CharactersFolder,
        PropsFolder,
        MinigamesFolder,
        UiFolder,
        VfxFolder
    };

    private static readonly string[] RequiredSortingLayers =
    {
        "Background",
        "Interactables",
        "Characters",
        "Foreground",
        "Atmosphere_FX"
    };

    // ================= MENU 1: TẠO CẤU TRÚC THƯ MỤC ART =================

    [MenuItem("Vong Nguyet/Art/1. Create Art Folder Structure", false, 1)]
    public static void CreateArtFolderStructure()
    {
        List<string> createdFolders = new List<string>();
        List<string> existingFolders = new List<string>();

        EnsureFolderExists(ArtRootFolder);

        for (int i = 0; i < RequiredArtFolders.Length; i++)
        {
            string folderPath = RequiredArtFolders[i];
            if (AssetDatabase.IsValidFolder(folderPath))
            {
                existingFolders.Add(folderPath);
            }
            else
            {
                EnsureFolderExists(folderPath);
                createdFolders.Add(folderPath);
            }
        }

        if (createdFolders.Count > 0)
        {
            AssetDatabase.Refresh();
        }

        Debug.Log(
            $"[ArtPassSetupUtility] Hoàn tất kiểm tra cấu trúc thư mục Art!\n" +
            $"- Đã tạo mới ({createdFolders.Count}): {(createdFolders.Count > 0 ? string.Join(", ", createdFolders) : "Không có")}\n" +
            $"- Đã có sẵn ({existingFolders.Count}): {(existingFolders.Count > 0 ? string.Join(", ", existingFolders) : "Không có")}"
        );
    }

    // ================= MENU 2: CẤU HÌNH SORTING LAYERS =================

    [MenuItem("Vong Nguyet/Art/2. Setup Sorting Layers", false, 2)]
    public static void SetupSortingLayers()
    {
        UnityEngine.Object[] tagManagerAssets = AssetDatabase.LoadAllAssetsAtPath(TagManagerAssetPath);
        if (tagManagerAssets == null || tagManagerAssets.Length == 0 || tagManagerAssets[0] == null)
        {
            Debug.LogError($"[ArtPassSetupUtility] Không thể nạp '{TagManagerAssetPath}' qua AssetDatabase.");
            return;
        }

        UnityEngine.Object tagManager = tagManagerAssets[0];
        SerializedObject tagManagerSO = new SerializedObject(tagManager);
        tagManagerSO.Update();

        SerializedProperty sortingLayersProp = tagManagerSO.FindProperty("m_SortingLayers");
        if (sortingLayersProp == null || !sortingLayersProp.isArray)
        {
            Debug.LogError("[ArtPassSetupUtility] Không tìm thấy thuộc tính 'm_SortingLayers' trong TagManager.asset.");
            return;
        }

        // Thu thập toàn bộ tên & uniqueID hiện có (giữ nguyên 100% các layer cũ như Default)
        HashSet<string> existingNames = new HashSet<string>(StringComparer.Ordinal);
        HashSet<int> usedUniqueIds = new HashSet<int>();

        for (int i = 0; i < sortingLayersProp.arraySize; i++)
        {
            SerializedProperty layerElem = sortingLayersProp.GetArrayElementAtIndex(i);
            if (layerElem == null) continue;

            SerializedProperty nameProp = layerElem.FindPropertyRelative("name");
            SerializedProperty idProp = layerElem.FindPropertyRelative("uniqueID");

            if (nameProp != null && !string.IsNullOrEmpty(nameProp.stringValue))
            {
                existingNames.Add(nameProp.stringValue);
            }

            if (idProp != null)
            {
                usedUniqueIds.Add(idProp.intValue);
            }
        }

        List<string> addedLayers = new List<string>();
        List<string> skippedLayers = new List<string>();

        for (int i = 0; i < RequiredSortingLayers.Length; i++)
        {
            string layerName = RequiredSortingLayers[i];
            if (existingNames.Contains(layerName))
            {
                skippedLayers.Add(layerName);
                continue;
            }

            int insertIndex = sortingLayersProp.arraySize;
            sortingLayersProp.InsertArrayElementAtIndex(insertIndex);

            SerializedProperty newElem = sortingLayersProp.GetArrayElementAtIndex(insertIndex);
            if (newElem != null)
            {
                SerializedProperty nameProp = newElem.FindPropertyRelative("name");
                SerializedProperty idProp = newElem.FindPropertyRelative("uniqueID");
                SerializedProperty lockedProp = newElem.FindPropertyRelative("locked");

                int uniqueId = GenerateValidUniqueId(layerName, usedUniqueIds);
                usedUniqueIds.Add(uniqueId);
                existingNames.Add(layerName);

                if (nameProp != null) nameProp.stringValue = layerName;
                if (idProp != null) idProp.intValue = uniqueId;
                if (lockedProp != null) lockedProp.boolValue = false;

                addedLayers.Add(layerName);
            }
        }

        if (addedLayers.Count > 0)
        {
            tagManagerSO.ApplyModifiedProperties();
            EditorUtility.SetDirty(tagManager);
            AssetDatabase.SaveAssets();
        }

        Debug.Log(
            $"[ArtPassSetupUtility] Hoàn tất cấu hình Sorting Layers!\n" +
            $"- Đã thêm mới ({addedLayers.Count}): {(addedLayers.Count > 0 ? string.Join(" -> ", addedLayers) : "Không có")}\n" +
            $"- Đã tồn tại sẵn ({skippedLayers.Count}): {(skippedLayers.Count > 0 ? string.Join(" -> ", skippedLayers) : "Không có")}"
        );
    }

    // ================= MENU 3: TỐI ƯU SPRITE IMPORT SETTINGS (PC 16:9) =================

    [MenuItem("Vong Nguyet/Art/3. Optimize All Art Sprite Import Settings (PC 16:9)", false, 3)]
    public static void OptimizeAllArtSpriteImportSettings()
    {
        if (!AssetDatabase.IsValidFolder(ArtRootFolder))
        {
            Debug.LogWarning($"[ArtPassSetupUtility] Thư mục '{ArtRootFolder}' chưa tồn tại. Hãy chạy '1. Create Art Folder Structure' trước.");
            return;
        }

        string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { ArtRootFolder });
        int optimizedCount = 0;
        int alreadyOptimalCount = 0;
        int skippedOutsideSubfoldersCount = 0;

        AssetDatabase.StartAssetEditing();
        try
        {
            for (int i = 0; i < guids.Length; i++)
            {
                string assetPath = AssetDatabase.GUIDToAssetPath(guids[i]);
                if (string.IsNullOrEmpty(assetPath)) continue;

                TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
                if (importer == null) continue;

                if (!TryResolveArtImportRule(assetPath, importer, out float targetPpu, out int targetMaxSize, out bool targetAlphaIsTransparency))
                {
                    skippedOutsideSubfoldersCount++;
                    continue;
                }

                bool hasChanges = false;

                if (importer.textureType != TextureImporterType.Sprite)
                {
                    importer.textureType = TextureImporterType.Sprite;
                    hasChanges = true;
                }

                // Chỉ chuyển sang Single nếu đang là None; giữ nguyên nếu họa sĩ đã cắt Sprite Sheet dạng Multiple
                if (importer.spriteImportMode == SpriteImportMode.None)
                {
                    importer.spriteImportMode = SpriteImportMode.Single;
                    hasChanges = true;
                }

                // Tắt Mip Maps cho toàn bộ ảnh 2D để hình ảnh luôn sắc nét không bị nhòe và tiết kiệm ~33% RAM/VRAM
                if (importer.mipmapEnabled)
                {
                    importer.mipmapEnabled = false;
                    hasChanges = true;
                }

                if (importer.filterMode != FilterMode.Bilinear)
                {
                    importer.filterMode = FilterMode.Bilinear;
                    hasChanges = true;
                }

                if (importer.textureCompression != TextureImporterCompression.CompressedHQ)
                {
                    importer.textureCompression = TextureImporterCompression.CompressedHQ;
                    hasChanges = true;
                }

                // Chuẩn PPU 108 cho cảnh/nhân vật/đồ vật (Camera Ortho Size = 5 @ 1920x1080) và PPU 100 cho UI/Minigames/VFX
                if (!Mathf.Approximately(importer.spritePixelsPerUnit, targetPpu))
                {
                    importer.spritePixelsPerUnit = targetPpu;
                    hasChanges = true;
                }

                if (importer.maxTextureSize != targetMaxSize)
                {
                    importer.maxTextureSize = targetMaxSize;
                    hasChanges = true;
                }

                // Chỉ ép bật alphaIsTransparency khi ảnh nguồn thực sự có kênh Alpha để tránh reimport thừa ở các lần bấm sau
                bool effectiveAlphaIsTransparency = targetAlphaIsTransparency && importer.DoesSourceTextureHaveAlpha();
                if (importer.alphaIsTransparency != effectiveAlphaIsTransparency)
                {
                    importer.alphaIsTransparency = effectiveAlphaIsTransparency;
                    hasChanges = true;
                }

                if (hasChanges)
                {
                    importer.SaveAndReimport();
                    optimizedCount++;
                }
                else
                {
                    alreadyOptimalCount++;
                }
            }
        }
        finally
        {
            AssetDatabase.StopAssetEditing();
        }

        if (optimizedCount > 0)
        {
            AssetDatabase.SaveAssets();
        }

        string skippedNote = skippedOutsideSubfoldersCount > 0
            ? $"\n- Bỏ qua (nằm ngoài 6 thư mục chuẩn): {skippedOutsideSubfoldersCount} tệp"
            : string.Empty;

        Debug.Log(
            $"[ArtPassSetupUtility] Hoàn tất tối ưu Sprite Import Settings (PC 16:9) dưới '{ArtRootFolder}'!\n" +
            $"- Đã tối ưu & reimport: {optimizedCount} tệp\n" +
            $"- Đã đạt chuẩn sẵn (không reimport lại): {alreadyOptimalCount} tệp" +
            skippedNote
        );
    }

    // ================= HÀM TIỆN ÍCH NỘI BỘ =================

    private static bool TryResolveArtImportRule(
        string assetPath,
        TextureImporter importer,
        out float targetPpu,
        out int targetMaxSize,
        out bool targetAlphaIsTransparency)
    {
        if (IsInFolder(assetPath, BackgroundsFolder))
        {
            targetPpu = WorldArtPixelsPerUnit;
            // Đọc kích thước ảnh gốc chưa bị giới hạn bởi maxTextureSize hiện tại:
            // nếu nền độ phân giải cao (VD: 2560x1440) có chiều ngang > 2048 thì tự nâng lên 4096
            importer.GetSourceTextureWidthAndHeight(out int sourceWidth, out int _);
            targetMaxSize = sourceWidth > DefaultMaxTextureSize ? LargeBackgroundMaxTextureSize : DefaultMaxTextureSize;
            targetAlphaIsTransparency = false;
            return true;
        }

        if (IsInFolder(assetPath, CharactersFolder) || IsInFolder(assetPath, PropsFolder))
        {
            targetPpu = WorldArtPixelsPerUnit;
            targetMaxSize = DefaultMaxTextureSize;
            targetAlphaIsTransparency = true;
            return true;
        }

        if (IsInFolder(assetPath, MinigamesFolder)
            || IsInFolder(assetPath, UiFolder)
            || IsInFolder(assetPath, VfxFolder))
        {
            targetPpu = UiArtPixelsPerUnit;
            targetMaxSize = DefaultMaxTextureSize;
            targetAlphaIsTransparency = true;
            return true;
        }

        targetPpu = UiArtPixelsPerUnit;
        targetMaxSize = DefaultMaxTextureSize;
        targetAlphaIsTransparency = true;
        return false;
    }

    private static bool IsInFolder(string assetPath, string folderPath)
    {
        return assetPath.StartsWith(folderPath + "/", StringComparison.OrdinalIgnoreCase);
    }

    private static int GenerateValidUniqueId(string layerName, HashSet<int> usedUniqueIds)
    {
        // Sinh uniqueID ổn định bằng hàm băm FNV-1a 32-bit, bảo đảm khác 0 và không trùng với các layer đã tồn tại
        unchecked
        {
            uint hash = 2166136261u;
            for (int i = 0; i < layerName.Length; i++)
            {
                hash ^= layerName[i];
                hash *= 16777619u;
            }

            int candidate = (int)(hash & 0x7FFFFFFFu);
            if (candidate == 0)
            {
                candidate = 1;
            }

            while (usedUniqueIds.Contains(candidate))
            {
                candidate = candidate == int.MaxValue ? 1 : candidate + 1;
            }

            return candidate;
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
}
#endif
