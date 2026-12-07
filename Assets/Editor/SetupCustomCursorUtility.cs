#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Công cụ Unity Editor cấu hình trọn bộ hệ thống Custom Cursor động kiểu Detention:
/// - Tự động thiết lập TextureImporter (Texture Type = Cursor, Alpha Is Transparency, không Mipmap, NPOT None)
///   cho 5 ảnh 64x64 trong Assets/Art/UI/Cursors/ để Cursor.SetCursor chạy không báo lỗi.
/// - Tạo hoặc cập nhật duy nhất 1 GameObject CustomCursorManager trong Scene (Idempotent, hỗ trợ Undo),
///   gán đủ 5 Texture2D và tọa độ Hotspot tương ứng.
/// - Tự động gắn CursorOverride (Talk) lên Interact_VanNguyet_Sot nếu tồn tại trong Scene (kể cả phòng đang tắt).
/// </summary>
public static class SetupCustomCursorUtility
{
    private const string CursorsFolder = "Assets/Art/UI/Cursors";
    private const string ManagerObjectName = "CustomCursorManager";
    private const string VanNguyetTargetName = "Interact_VanNguyet_Sot";

    private readonly struct CursorAssetSpec
    {
        public readonly CursorType Type;
        public readonly string FileName;
        public readonly Vector2 Hotspot;

        public CursorAssetSpec(CursorType type, string fileName, Vector2 hotspot)
        {
            Type = type;
            FileName = fileName;
            Hotspot = hotspot;
        }
    }

    // Bảng cấu hình chuẩn 5 bộ con trỏ 64x64 và tọa độ Hotspot tương ứng
    private static readonly CursorAssetSpec[] CursorSpecs =
    {
        new CursorAssetSpec(CursorType.Default, "Cursor_Default.png", new Vector2(4f, 4f)),
        new CursorAssetSpec(CursorType.Examine, "Cursor_Examine.png", new Vector2(32f, 32f)),
        new CursorAssetSpec(CursorType.Pickup,  "Cursor_Pickup.png",  new Vector2(32f, 32f)),
        new CursorAssetSpec(CursorType.Door,    "Cursor_Door.png",    new Vector2(32f, 32f)),
        new CursorAssetSpec(CursorType.Talk,    "Cursor_Talk.png",    new Vector2(32f, 32f))
    };

    // Đánh lại số thứ tự 13 (priority = 13) liền mạch sau menu 12 của SetupDeoMenhKhuUtility
    [MenuItem("Vong Nguyet/Art/13. Setup Custom Cursor System", false, 13)]
    public static void SetupCustomCursorSystem()
    {
        Scene activeScene = EditorSceneManager.GetActiveScene();
        if (!activeScene.IsValid())
        {
            Debug.LogWarning("[SetupCustomCursorUtility] Không có Scene hợp lệ nào đang mở.");
            return;
        }

        // 1. Cấu hình TextureImporter (Texture Type = Cursor) cho toàn bộ 5 file .png trong Assets/Art/UI/Cursors/
        int reimportedCount = 0;
        List<string> missingTextures = new List<string>();
        Texture2D[] loadedTextures = new Texture2D[CursorSpecs.Length];

        for (int i = 0; i < CursorSpecs.Length; i++)
        {
            CursorAssetSpec spec = CursorSpecs[i];
            string assetPath = $"{CursorsFolder}/{spec.FileName}";

            TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null)
            {
                AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
                importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            }

            if (importer != null)
            {
                bool needsReimport = ConfigureCursorTextureImporter(importer);
                if (needsReimport)
                {
                    importer.SaveAndReimport();
                    reimportedCount++;
                }
            }

            Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
            if (tex == null)
            {
                missingTextures.Add(assetPath);
            }
            loadedTextures[i] = tex;
        }

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Setup Custom Cursor System");
        int undoGroup = Undo.GetCurrentGroup();

        // 2. Tạo mới hoặc cập nhật CustomCursorManager trong Scene (chạy nhiều lần không nhân đôi)
        CustomCursorManager manager = FindManagerInScene(activeScene);
        bool createdNewManager = false;

        if (manager == null)
        {
            GameObject managerGO = FindRootGameObjectByName(activeScene, ManagerObjectName);
            if (managerGO == null)
            {
                managerGO = new GameObject(ManagerObjectName);
                SceneManager.MoveGameObjectToScene(managerGO, activeScene);
                Undo.RegisterCreatedObjectUndo(managerGO, "Create CustomCursorManager");
                createdNewManager = true;
            }

            manager = managerGO.GetComponent<CustomCursorManager>();
            if (manager == null)
            {
                manager = Undo.AddComponent<CustomCursorManager>(managerGO);
            }
        }

        // 3. Gán đủ 5 Texture2D và tọa độ Hotspot qua SerializedObject
        Undo.RecordObject(manager, "Configure CustomCursorManager Entries");
        SerializedObject managerSO = new SerializedObject(manager);
        managerSO.Update();

        SerializedProperty entriesProp = managerSO.FindProperty("cursorEntries");
        if (entriesProp != null && entriesProp.isArray)
        {
            entriesProp.arraySize = CursorSpecs.Length;
            for (int i = 0; i < CursorSpecs.Length; i++)
            {
                SerializedProperty elem = entriesProp.GetArrayElementAtIndex(i);
                if (elem == null) continue;

                SerializedProperty typeProp = elem.FindPropertyRelative("type");
                SerializedProperty texProp = elem.FindPropertyRelative("texture");
                SerializedProperty hotspotProp = elem.FindPropertyRelative("hotspot");

                if (typeProp != null) typeProp.enumValueIndex = (int)CursorSpecs[i].Type;
                if (texProp != null) texProp.objectReferenceValue = loadedTextures[i];
                if (hotspotProp != null) hotspotProp.vector2Value = CursorSpecs[i].Hotspot;
            }
        }

        managerSO.ApplyModifiedProperties();
        EditorUtility.SetDirty(manager);

        // 4. Tìm Interact_VanNguyet_Sot trong toàn bộ Scene (bao gồm cả phòng đang tắt) và gắn CursorOverride (Talk)
        int vanNguyetConfiguredCount = ConfigureVanNguyetTalkOverride(activeScene);

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(activeScene);

        string missingNote = missingTextures.Count > 0
            ? $"\n- Thiếu ảnh con trỏ ({missingTextures.Count}): {string.Join(", ", missingTextures)}"
            : "\n- Đã gán đủ 5/5 Texture con trỏ (Default 4x4; Examine/Pickup/Door/Talk 32x32).";

        string vanNguyetNote = vanNguyetConfiguredCount > 0
            ? $"\n- Đã gắn CursorOverride (Talk) cho '{VanNguyetTargetName}' ({vanNguyetConfiguredCount} đối tượng)."
            : $"\n- Không tìm thấy '{VanNguyetTargetName}' trong Scene '{activeScene.name}' (bỏ qua bước gắn CursorOverride).";

        Debug.Log(
            $"[SetupCustomCursorUtility] Hoàn tất cài đặt hệ thống Custom Cursor trên Scene '{activeScene.name}':\n" +
            $"- TextureImporter chuẩn hóa & Reimport: {reimportedCount}/{CursorSpecs.Length} tệp.\n" +
            $"- CustomCursorManager: {(createdNewManager ? "đã tạo mới" : "đã cập nhật bản hiện có")}." +
            missingNote +
            vanNguyetNote +
            "\n=> Hãy bấm Ctrl + S để lưu Scene!"
        );
    }

    // ================= HÀM TIỆN ÍCH NỘI BỘ =================

    private static bool ConfigureCursorTextureImporter(TextureImporter importer)
    {
        bool changed = false;

        if (importer.textureType != TextureImporterType.Cursor)
        {
            importer.textureType = TextureImporterType.Cursor;
            changed = true;
        }

        if (!importer.alphaIsTransparency)
        {
            importer.alphaIsTransparency = true;
            changed = true;
        }

        if (importer.mipmapEnabled)
        {
            importer.mipmapEnabled = false;
            changed = true;
        }

        if (importer.npotScale != TextureImporterNPOTScale.None)
        {
            importer.npotScale = TextureImporterNPOTScale.None;
            changed = true;
        }

        if (!importer.isReadable)
        {
            importer.isReadable = true;
            changed = true;
        }

        if (importer.textureCompression != TextureImporterCompression.Uncompressed)
        {
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            changed = true;
        }

        if (importer.wrapMode != TextureWrapMode.Clamp)
        {
            importer.wrapMode = TextureWrapMode.Clamp;
            changed = true;
        }

        return changed;
    }

    private static int ConfigureVanNguyetTalkOverride(Scene activeScene)
    {
        // Quét cả các đối tượng nằm trong RoomNode đang SetActive(false)
        Transform[] allTransforms = UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        int updatedCount = 0;

        for (int i = 0; i < allTransforms.Length; i++)
        {
            Transform tr = allTransforms[i];
            if (tr == null || tr.gameObject.scene != activeScene) continue;

            if (!string.Equals(tr.name, VanNguyetTargetName, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            CursorOverride cursorOverride = tr.GetComponent<CursorOverride>();
            if (cursorOverride == null)
            {
                cursorOverride = Undo.AddComponent<CursorOverride>(tr.gameObject);
            }

            Undo.RecordObject(cursorOverride, $"Set CursorOverride Talk on {tr.name}");
            cursorOverride.overrideType = CursorType.Talk;
            EditorUtility.SetDirty(cursorOverride);
            updatedCount++;
        }

        return updatedCount;
    }

    private static CustomCursorManager FindManagerInScene(Scene activeScene)
    {
        CustomCursorManager[] all = UnityEngine.Object.FindObjectsByType<CustomCursorManager>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] != null && all[i].gameObject.scene == activeScene)
            {
                return all[i];
            }
        }
        return null;
    }

    private static GameObject FindRootGameObjectByName(Scene scene, string name)
    {
        GameObject[] roots = scene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            if (roots[i] != null && string.Equals(roots[i].name, name, StringComparison.Ordinal))
            {
                return roots[i];
            }
        }
        return null;
    }
}
#endif
