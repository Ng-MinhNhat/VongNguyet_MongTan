#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Công cụ Unity Editor chuẩn hóa cấu hình Import Sprite 256x256 (RGBA, CompressedHQ)
/// cho toàn bộ bộ Icon vật phẩm Chapter 1 trong Assets/Art/UI/Icons/Items/
/// và đối chiếu từng Icon với danh sách ScriptableObject ItemData thực tế của dự án.
/// </summary>
public static class SetupItemIconsUtility
{
    private const string IconsFolderPath = "Assets/Art/UI/Icons/Items";
    private const string IconFilePrefix = "Icon_";
    private const int TargetMaxTextureSize = 256;
    private const float TargetPixelsPerUnit = 100f;

    // Các thư mục chứa ScriptableObject ItemData cần đối chiếu itemId
    private static readonly string[] ItemDataSearchFolders =
    {
        "Assets/Data/Items",
        "Assets/Items"
    };

    [MenuItem("Vong Nguyet/Art/18. Configure Chapter 1 Item Icons (256x256)", false, 18)]
    public static void ConfigureChapter1ItemIcons()
    {
        if (!AssetDatabase.IsValidFolder(IconsFolderPath))
        {
            Debug.LogWarning(
                $"[SetupItemIconsUtility] Không tìm thấy thư mục '{IconsFolderPath}'. " +
                "Hãy đặt các file Icon_<ItemId>.png vào thư mục này trước khi chạy."
            );
            return;
        }

        // 1. Nạp trước bảng tra cứu ItemData theo itemId (không phân biệt hoa/thường để chống lệch chữ cái)
        Dictionary<string, ItemData> itemLookup = LoadAllItemDataLookup(out List<ItemData> allItems);

        // 2. Quét toàn bộ file .png trực tiếp (và trong thư mục con nếu có) thuộc Assets/Art/UI/Icons/Items/
        string[] pngAbsolutePaths = Directory.GetFiles(IconsFolderPath, "*.png", SearchOption.AllDirectories);
        Array.Sort(pngAbsolutePaths, StringComparer.OrdinalIgnoreCase);

        if (pngAbsolutePaths.Length == 0)
        {
            Debug.LogWarning($"[SetupItemIconsUtility] Chưa có file .png nào trong '{IconsFolderPath}'.");
            return;
        }

        int configuredCount = 0;
        int matchedItemCount = 0;
        HashSet<string> coveredItemIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        StringBuilder tableLog = new StringBuilder(1024);

        tableLog.AppendLine($"[SetupItemIconsUtility] Kết quả chuẩn hóa Icon vật phẩm trong '{IconsFolderPath}':");
        tableLog.AppendLine("--------------------------------------------------------------------------------");
        tableLog.AppendLine("STT | File Icon | itemId đối chiếu | Trạng thái ItemData");
        tableLog.AppendLine("--------------------------------------------------------------------------------");

        AssetDatabase.StartAssetEditing();
        try
        {
            for (int i = 0; i < pngAbsolutePaths.Length; i++)
            {
                string assetPath = NormalizeToUnityAssetPath(pngAbsolutePaths[i]);
                TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
                if (importer == null)
                {
                    tableLog.AppendLine($"{i + 1,3} | {Path.GetFileName(assetPath)} | (N/A) | Bỏ qua (không đọc được TextureImporter)");
                    continue;
                }

                // Áp cấu hình Sprite 256x256 RGBA sắc nét cho màn hình QHD
                ConfigureIconImporter(importer);
                importer.SaveAndReimport();
                configuredCount++;

                // Tách phần <ItemId> từ quy ước tên file Icon_<ItemId>.png để đối chiếu ItemData
                string fileNameNoExt = Path.GetFileNameWithoutExtension(assetPath);
                string extractedItemId = ExtractItemIdFromFileName(fileNameNoExt);

                if (!string.IsNullOrEmpty(extractedItemId) && itemLookup.TryGetValue(extractedItemId, out ItemData matchedItem))
                {
                    matchedItemCount++;
                    coveredItemIds.Add(matchedItem.itemId);
                    tableLog.AppendLine(
                        $"{i + 1,3} | {Path.GetFileName(assetPath)} | {matchedItem.itemId} | Khớp: \"{matchedItem.displayName}\""
                    );
                }
                else
                {
                    tableLog.AppendLine(
                        $"{i + 1,3} | {Path.GetFileName(assetPath)} | {extractedItemId} | Chưa thấy ItemData trùng khớp"
                    );
                }
            }
        }
        finally
        {
            AssetDatabase.StopAssetEditing();
            AssetDatabase.Refresh();
        }

        tableLog.AppendLine("--------------------------------------------------------------------------------");
        tableLog.AppendLine(
            $"Tổng đã cấu hình & reimport: {configuredCount}/{pngAbsolutePaths.Length} Icon " +
            $"(khớp {matchedItemCount}/{allItems.Count} ItemData thực tế)."
        );

        // Liệt kê các ItemData chưa có Icon tương ứng để tiện bổ sung và kiểm tra thiếu sót
        List<string> missingIcons = new List<string>();
        for (int i = 0; i < allItems.Count; i++)
        {
            ItemData item = allItems[i];
            if (item == null || string.IsNullOrEmpty(item.itemId)) continue;

            if (!coveredItemIds.Contains(item.itemId))
            {
                missingIcons.Add($"Icon_{item.itemId}.png ({item.displayName})");
            }
        }

        if (missingIcons.Count > 0)
        {
            tableLog.AppendLine($"Còn thiếu {missingIcons.Count} Icon: {string.Join(", ", missingIcons)}");
        }
        else if (allItems.Count > 0)
        {
            tableLog.AppendLine("=> Đủ 100% Icon cho toàn bộ ItemData trong dự án!");
        }

        Debug.Log(tableLog.ToString());
    }

    // ================= HÀM TIỆN ÍCH CẤU HÌNH & TRA CỨU =================

    private static void ConfigureIconImporter(TextureImporter importer)
    {
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.filterMode = FilterMode.Bilinear;
        importer.maxTextureSize = TargetMaxTextureSize;
        importer.spritePixelsPerUnit = TargetPixelsPerUnit;
        importer.textureCompression = TextureImporterCompression.CompressedHQ;
    }

    private static Dictionary<string, ItemData> LoadAllItemDataLookup(out List<ItemData> orderedItems)
    {
        Dictionary<string, ItemData> lookup = new Dictionary<string, ItemData>(StringComparer.OrdinalIgnoreCase);
        orderedItems = new List<ItemData>();

        List<string> validFolders = new List<string>(ItemDataSearchFolders.Length);
        for (int i = 0; i < ItemDataSearchFolders.Length; i++)
        {
            if (AssetDatabase.IsValidFolder(ItemDataSearchFolders[i]))
            {
                validFolders.Add(ItemDataSearchFolders[i]);
            }
        }

        if (validFolders.Count == 0)
        {
            return lookup;
        }

        string[] guids = AssetDatabase.FindAssets("t:ItemData", validFolders.ToArray());
        for (int i = 0; i < guids.Length; i++)
        {
            string assetPath = AssetDatabase.GUIDToAssetPath(guids[i]);
            ItemData data = AssetDatabase.LoadAssetAtPath<ItemData>(assetPath);
            if (data == null || string.IsNullOrEmpty(data.itemId))
            {
                continue;
            }

            if (!lookup.ContainsKey(data.itemId))
            {
                lookup.Add(data.itemId, data);
                orderedItems.Add(data);
            }
        }

        orderedItems.Sort((a, b) => string.Compare(a.itemId, b.itemId, StringComparison.OrdinalIgnoreCase));
        return lookup;
    }

    private static string ExtractItemIdFromFileName(string fileNameWithoutExtension)
    {
        if (string.IsNullOrEmpty(fileNameWithoutExtension))
        {
            return string.Empty;
        }

        if (fileNameWithoutExtension.StartsWith(IconFilePrefix, StringComparison.OrdinalIgnoreCase))
        {
            return fileNameWithoutExtension.Substring(IconFilePrefix.Length);
        }

        return fileNameWithoutExtension;
    }

    private static string NormalizeToUnityAssetPath(string path)
    {
        return path.Replace('\\', '/');
    }
}
#endif
