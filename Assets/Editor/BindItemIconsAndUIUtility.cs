#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Công cụ Unity Editor tự động đồng bộ bộ Icon 256x256 vào toàn bộ chuỗi hiển thị Chapter 1:
/// - Bước A: Quét toàn bộ Sprite Icon_&lt;ItemId&gt;.png trong Assets/Art/UI/Icons/Items/.
/// - Bước B: Gắn tự động vào trường icon của các ScriptableObject ItemData (giữ nguyên icon cũ nếu thiếu ảnh).
/// - Bước C: Thay khối vuông placeholder trên WorldItemPickup trong Scene sang Sprite thật, chuẩn hóa scale ~0.60 unit,
///           bật nhận ánh sáng URP 2D Sprite-Lit-Default và giữ nguyên vùng BoxCollider2D chạm sàn theo World Space.
/// - Bước D: Bật preserveAspect = true cho toàn bộ Image hiển thị icon trong InventoryCanvas (kể cả Slot Prefab) &amp; ItemInspectCanvas.
/// Hỗ trợ Undo và chạy lặp nhiều lần an toàn (Idempotent).
/// </summary>
public static class BindItemIconsAndUIUtility
{
    private const string IconsFolderPath = "Assets/Art/UI/Icons/Items";
    private const string IconFilePrefix = "Icon_";
    private const string UrpSpriteLitMaterialPath = "Packages/com.unity.render-pipelines.universal/Runtime/Materials/Sprite-Lit-Default.mat";
    private const string UrpSpriteLitShaderName = "Universal Render Pipeline/2D/Sprite-Lit-Default";

    // Kích thước hiển thị mục tiêu ngoài cảnh cho vật phẩm trên sàn (nằm gọn giữa khoảng 0.55 - 0.65 đơn vị Unity)
    private const float TargetWorldPickupExtent = 0.60f;
    private const float MinValidExtent = 0.0001f;

    private static readonly string[] ItemDataSearchFolders =
    {
        "Assets/Data/Items",
        "Assets/Items"
    };

    [MenuItem("Vong Nguyet/Art/20. Bind Item Icons to Data, World Pickups & UI Aspect", false, 20)]
    public static void BindItemIconsToDataPickupsAndUI()
    {
        Scene activeScene = EditorSceneManager.GetActiveScene();
        if (!activeScene.IsValid())
        {
            Debug.LogWarning("[BindItemIconsAndUIUtility] Không có Scene hợp lệ nào đang mở.");
            return;
        }

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Bind Item Icons to Data, World Pickups & UI Aspect");
        int undoGroup = Undo.GetCurrentGroup();

        // Bước A: Nạp toàn bộ Sprite Icon hiện có trong Assets/Art/UI/Icons/Items/
        Dictionary<string, Sprite> iconLookup = LoadIconSpriteLookup(out int nonSpritePngCount);

        // Bước B: Gắn Icon vào các ScriptableObject ItemData
        int boundItemDataCount = BindIconsToItemDataAssets(iconLookup, out int totalItemDataCount, out List<string> missingIconItemIds);

        // Bước C: Thay thế khối vuông placeholder trên các WorldItemPickup trong Scene đang mở
        Material spriteLitMat = LoadUrpSpriteLitMaterial();
        int updatedPickupsCount = UpdateWorldItemPickupsInScene(activeScene, spriteLitMat, out int totalPickupsCount);

        // Bước D: Khóa tỉ lệ hiển thị (preserveAspect = true) cho toàn bộ Image icon trong InventoryCanvas & ItemInspectCanvas
        int preservedImagesCount = LockItemIconAspectOnUI(activeScene);

        Undo.CollapseUndoOperations(undoGroup);
        AssetDatabase.SaveAssets();

        if (updatedPickupsCount > 0 || preservedImagesCount > 0)
        {
            EditorSceneManager.MarkSceneDirty(activeScene);
        }

        // In báo cáo tổng kết chi tiết
        StringBuilder report = new StringBuilder(1024);
        report.AppendLine($"[BindItemIconsAndUIUtility] Hoàn tất đồng bộ Icon trên Scene '{activeScene.name}':");
        report.AppendLine($"- Bước A (Sprite nạp được): {iconLookup.Count} Sprite trong '{IconsFolderPath}'" +
                          (nonSpritePngCount > 0 ? $" (Lưu ý: có {nonSpritePngCount} file .png chưa chuyển Sprite — hãy chạy Menu 18 trước!)" : "."));
        report.AppendLine($"- Bước B (ItemData): Đã gắn Icon cho {boundItemDataCount}/{totalItemDataCount} ScriptableObject.");
        report.AppendLine($"- Bước C (WorldItemPickup): Đã thay Sprite thật & chuẩn hóa scale ({TargetWorldPickupExtent:0.00} unit, Sprite-Lit) cho {updatedPickupsCount}/{totalPickupsCount} vật phẩm trên sàn.");
        report.AppendLine($"- Bước D (UI Aspect): Đã bật preserveAspect = true trên {preservedImagesCount} component Image (InventoryCanvas, Slot Prefab & ItemInspectCanvas).");

        if (missingIconItemIds.Count > 0)
        {
            report.AppendLine($"- Các itemId vẫn đang chờ ảnh ({missingIconItemIds.Count}): {string.Join(", ", missingIconItemIds)}");
        }
        else if (totalItemDataCount > 0)
        {
            report.AppendLine("- Trạng thái thiếu ảnh: Không thiếu — đủ 100% Icon cho toàn bộ ItemData!");
        }

        report.Append("=> Đã lưu AssetDatabase. Hãy bấm Ctrl + S để lưu Scene!");
        Debug.Log(report.ToString());
    }

    // ================= BƯỚC A: NẠP ICON SPRITE HIỆN CÓ =================

    private static Dictionary<string, Sprite> LoadIconSpriteLookup(out int nonSpritePngCount)
    {
        Dictionary<string, Sprite> lookup = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);
        nonSpritePngCount = 0;

        if (!AssetDatabase.IsValidFolder(IconsFolderPath))
        {
            return lookup;
        }

        string[] pngFiles = Directory.GetFiles(IconsFolderPath, "*.png", SearchOption.AllDirectories);
        Array.Sort(pngFiles, StringComparer.OrdinalIgnoreCase);

        for (int i = 0; i < pngFiles.Length; i++)
        {
            string assetPath = pngFiles[i].Replace('\\', '/');
            Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
            if (sprite == null)
            {
                nonSpritePngCount++;
                continue;
            }

            string fileName = Path.GetFileNameWithoutExtension(assetPath);
            string itemIdKey = ExtractItemIdFromFileName(fileName);
            if (!string.IsNullOrEmpty(itemIdKey) && !lookup.ContainsKey(itemIdKey))
            {
                lookup.Add(itemIdKey, sprite);
            }
        }

        return lookup;
    }

    // ================= BƯỚC B: GẮN ICON VÀO SCRIPTABLEOBJECT ITEMDATA =================

    private static int BindIconsToItemDataAssets(
        Dictionary<string, Sprite> iconLookup,
        out int totalItemDataCount,
        out List<string> missingIconItemIds)
    {
        totalItemDataCount = 0;
        missingIconItemIds = new List<string>();
        int boundCount = 0;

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
            return 0;
        }

        string[] guids = AssetDatabase.FindAssets("t:ItemData", validFolders.ToArray());
        for (int i = 0; i < guids.Length; i++)
        {
            string assetPath = AssetDatabase.GUIDToAssetPath(guids[i]);
            ItemData itemData = AssetDatabase.LoadAssetAtPath<ItemData>(assetPath);
            if (itemData == null || string.IsNullOrEmpty(itemData.itemId))
            {
                continue;
            }

            totalItemDataCount++;

            if (iconLookup.TryGetValue(itemData.itemId, out Sprite matchedSprite) && matchedSprite != null)
            {
                Undo.RecordObject(itemData, $"Bind Icon to ItemData {itemData.itemId}");
                itemData.icon = matchedSprite;
                EditorUtility.SetDirty(itemData);
                boundCount++;
            }
            else
            {
                // Giữ nguyên icon cũ (nếu có) và ghi nhận itemId chưa có ảnh mới
                missingIconItemIds.Add(itemData.itemId);
            }
        }

        missingIconItemIds.Sort(StringComparer.OrdinalIgnoreCase);
        return boundCount;
    }

    // ================= BƯỚC C: THAY SPRITE & CHUẨN HÓA SCALE TRÊN WORLDITEMPICKUP =================

    private static int UpdateWorldItemPickupsInScene(Scene activeScene, Material spriteLitMat, out int totalPickupsCount)
    {
        WorldItemPickup[] pickups = UnityEngine.Object.FindObjectsByType<WorldItemPickup>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        totalPickupsCount = 0;
        int updatedCount = 0;

        for (int i = 0; i < pickups.Length; i++)
        {
            WorldItemPickup pickup = pickups[i];
            if (pickup == null || pickup.gameObject.scene != activeScene)
            {
                continue;
            }

            totalPickupsCount++;

            SerializedObject pickupSO = new SerializedObject(pickup);
            SerializedProperty itemDataProp = pickupSO.FindProperty("itemData");
            ItemData itemData = itemDataProp != null ? itemDataProp.objectReferenceValue as ItemData : null;
            if (itemData == null || itemData.icon == null)
            {
                continue;
            }

            SpriteRenderer sr = pickup.GetComponent<SpriteRenderer>();
            if (sr == null)
            {
                continue;
            }

            // 1. Thay Sprite thật, bật hiển thị Alpha = 1 và gắn Sprite-Lit-Default để nhận ánh sáng Light 2D
            Undo.RecordObject(sr, $"Apply Real Icon Sprite on {pickup.name}");
            sr.sprite = itemData.icon;
            sr.enabled = true;
            sr.color = Color.white;

            bool isAlreadyLit = sr.sharedMaterial != null
                                && sr.sharedMaterial.shader != null
                                && string.Equals(sr.sharedMaterial.shader.name, UrpSpriteLitShaderName, StringComparison.Ordinal);
            if (!isAlreadyLit && spriteLitMat != null)
            {
                sr.sharedMaterial = spriteLitMat;
            }
            EditorUtility.SetDirty(sr);

            // 2. Tắt hidePlaceholderVisual trên WorldItemPickup để Awake() lúc Play không hạ Alpha về 0 làm tàng hình Sprite thật
            SerializedProperty hideVisualProp = pickupSO.FindProperty("hidePlaceholderVisual");
            if (hideVisualProp != null && hideVisualProp.boolValue)
            {
                Undo.RecordObject(pickup, $"Disable hidePlaceholderVisual on {pickup.name}");
                pickupSO.Update();
                pickupSO.FindProperty("hidePlaceholderVisual").boolValue = false;
                pickupSO.ApplyModifiedProperties();
                EditorUtility.SetDirty(pickup);
            }

            // 3. Chuẩn hóa localScale đạt ~0.60 đơn vị Unity nhưng bảo toàn nguyên vẹn hình chữ nhật BoxCollider2D theo World Space
            ApplyNormalizedPickupScalePreservingCollider(pickup.transform, itemData.icon, pickup.GetComponent<BoxCollider2D>());

            updatedCount++;
        }

        return updatedCount;
    }

    private static void ApplyNormalizedPickupScalePreservingCollider(Transform target, Sprite sprite, BoxCollider2D boxCol)
    {
        if (target == null || sprite == null)
        {
            return;
        }

        Bounds spriteBounds = sprite.bounds;
        float maxExtent = Mathf.Max(spriteBounds.size.x, spriteBounds.size.y);
        if (maxExtent <= MinValidExtent)
        {
            return;
        }

        // Lưu kích thước & tâm BoxCollider2D theo World Space trước khi đổi scale để không làm co vùng Trigger chạm sàn
        bool hasValidCollider = boxCol != null
                                && Mathf.Abs(target.lossyScale.x) > MinValidExtent
                                && Mathf.Abs(target.lossyScale.y) > MinValidExtent;
        Vector2 savedWorldSize = Vector2.zero;
        Vector2 savedWorldOffset = Vector2.zero;
        if (hasValidCollider)
        {
            Vector3 oldLossy = target.lossyScale;
            savedWorldSize = new Vector2(boxCol.size.x * Mathf.Abs(oldLossy.x), boxCol.size.y * Mathf.Abs(oldLossy.y));
            savedWorldOffset = new Vector2(boxCol.offset.x * oldLossy.x, boxCol.offset.y * oldLossy.y);
        }

        // Tính localScale sao cho kích thước hiển thị ngoài cảnh luôn đạt ~0.60 đơn vị Unity (idempotent)
        float desiredWorldScale = TargetWorldPickupExtent / maxExtent;
        Vector3 parentLossy = target.parent != null ? target.parent.lossyScale : Vector3.one;
        float localScaleX = Mathf.Abs(parentLossy.x) > MinValidExtent ? desiredWorldScale / Mathf.Abs(parentLossy.x) : desiredWorldScale;
        float localScaleY = Mathf.Abs(parentLossy.y) > MinValidExtent ? desiredWorldScale / Mathf.Abs(parentLossy.y) : desiredWorldScale;

        Undo.RecordObject(target, $"Normalize WorldItemPickup Scale on {target.name}");
        target.localScale = new Vector3(localScaleX, localScaleY, 1f);
        EditorUtility.SetDirty(target);

        // Khôi phục đúng vùng BoxCollider2D chạm sàn theo World Space sau khi đổi localScale
        if (hasValidCollider)
        {
            Vector3 newLossy = target.lossyScale;
            if (Mathf.Abs(newLossy.x) > MinValidExtent && Mathf.Abs(newLossy.y) > MinValidExtent)
            {
                Undo.RecordObject(boxCol, $"Preserve Floor BoxCollider2D on {target.name}");
                boxCol.size = new Vector2(savedWorldSize.x / Mathf.Abs(newLossy.x), savedWorldSize.y / Mathf.Abs(newLossy.y));
                boxCol.offset = new Vector2(savedWorldOffset.x / newLossy.x, savedWorldOffset.y / newLossy.y);
                EditorUtility.SetDirty(boxCol);
            }
        }
    }

    // ================= BƯỚC D: KHÓA TỈ LỆ (PRESERVE ASPECT) TRÊN UI =================

    private static int LockItemIconAspectOnUI(Scene activeScene)
    {
        HashSet<Image> processedImages = new HashSet<Image>();

        // 1. Quét InventoryUIController: detailIconImage, equippedHudIcon, slotPrefab và mọi InventorySlotUI con
        InventoryUIController[] invControllers = UnityEngine.Object.FindObjectsByType<InventoryUIController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < invControllers.Length; i++)
        {
            InventoryUIController ctrl = invControllers[i];
            if (ctrl == null || ctrl.gameObject.scene != activeScene) continue;

            SerializedObject ctrlSO = new SerializedObject(ctrl);
            EnablePreserveAspectFromProperty(ctrlSO, "detailIconImage", processedImages);
            EnablePreserveAspectFromProperty(ctrlSO, "equippedHudIcon", processedImages);

            // Bật preserveAspect ngay trên Prefab ô slot (nếu được kéo thả vào slotPrefab)
            SerializedProperty slotPrefabProp = ctrlSO.FindProperty("slotPrefab");
            InventorySlotUI slotPrefab = slotPrefabProp != null ? slotPrefabProp.objectReferenceValue as InventorySlotUI : null;
            if (slotPrefab != null)
            {
                EnablePreserveAspectOnSlotUI(slotPrefab, processedImages);
            }
        }

        // 2. Quét toàn bộ InventorySlotUI hiện có trong Scene (kể cả ô đang tắt trong Pool / Canvas)
        InventorySlotUI[] sceneSlots = UnityEngine.Object.FindObjectsByType<InventorySlotUI>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < sceneSlots.Length; i++)
        {
            InventorySlotUI slot = sceneSlots[i];
            if (slot == null || slot.gameObject.scene != activeScene) continue;

            EnablePreserveAspectOnSlotUI(slot, processedImages);
        }

        // 3. Quét ItemInspectUIController: inspectImage trong ItemInspectCanvas
        ItemInspectUIController[] inspectControllers = UnityEngine.Object.FindObjectsByType<ItemInspectUIController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < inspectControllers.Length; i++)
        {
            ItemInspectUIController ctrl = inspectControllers[i];
            if (ctrl == null || ctrl.gameObject.scene != activeScene) continue;

            SerializedObject ctrlSO = new SerializedObject(ctrl);
            EnablePreserveAspectFromProperty(ctrlSO, "inspectImage", processedImages);
        }

        return processedImages.Count;
    }

    private static void EnablePreserveAspectOnSlotUI(InventorySlotUI slot, HashSet<Image> processedImages)
    {
        if (slot == null) return;

        SerializedObject slotSO = new SerializedObject(slot);
        EnablePreserveAspectFromProperty(slotSO, "iconImage", processedImages);
    }

    private static void EnablePreserveAspectFromProperty(SerializedObject ownerSO, string propName, HashSet<Image> processedImages)
    {
        SerializedProperty prop = ownerSO.FindProperty(propName);
        Image img = prop != null ? prop.objectReferenceValue as Image : null;
        if (img == null || !processedImages.Add(img))
        {
            return;
        }

        Undo.RecordObject(img, $"Enable preserveAspect on {img.name}");
        img.preserveAspect = true;
        EditorUtility.SetDirty(img);

        if (PrefabUtility.IsPartOfPrefabInstance(img))
        {
            PrefabUtility.RecordPrefabInstancePropertyModifications(img);
        }
    }

    // ================= HÀM TIỆN ÍCH CHUNG =================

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

    private static Material LoadUrpSpriteLitMaterial()
    {
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(UrpSpriteLitMaterialPath);
        if (mat != null)
        {
            return mat;
        }

        string[] guids = AssetDatabase.FindAssets("Sprite-Lit-Default t:Material");
        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            Material candidate = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (candidate != null)
            {
                return candidate;
            }
        }

        return null;
    }
}
#endif
