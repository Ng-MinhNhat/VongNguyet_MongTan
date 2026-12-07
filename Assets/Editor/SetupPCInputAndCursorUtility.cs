#if UNITY_EDITOR
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Công cụ Unity Editor chuẩn hóa Phím tắt PC (F / T / B / Esc / Space) &amp; trọn bộ 5 Con trỏ chuột 64x64:
/// - Xóa sạch tệp thừa Assets/Art/UI/CUR_InteractHand.png (nếu còn tồn tại) bằng AssetDatabase.DeleteAsset.
/// - Cấu hình TextureImporter chuẩn Cursor (isReadable = true, alphaIsTransparency = true, mipmap = false, Uncompressed)
///   cho đủ 5 ảnh trong Assets/Art/UI/Cursors/ (Default, Door, Examine, Pickup, Talk).
/// - Gắn/cập nhật PCHoverCursorController trong SampleScene, nối đủ 5 texture và đồng bộ interactKey = KeyCode.F.
/// Hỗ trợ Undo, FindObjectsInactive.Include và chạy lặp nhiều lần an toàn không nhân đôi object (Idempotent).
/// </summary>
public static class SetupPCInputAndCursorUtility
{
    private const string ObsoleteCursorPath = "Assets/Art/UI/CUR_InteractHand.png";

    private const string DefaultCursorPath = "Assets/Art/UI/Cursors/Cursor_Default.png";
    private const string DoorCursorPath = "Assets/Art/UI/Cursors/Cursor_Door.png";
    private const string ExamineCursorPath = "Assets/Art/UI/Cursors/Cursor_Examine.png";
    private const string PickupCursorPath = "Assets/Art/UI/Cursors/Cursor_Pickup.png";
    private const string TalkCursorPath = "Assets/Art/UI/Cursors/Cursor_Talk.png";

    [MenuItem("Vong Nguyet/UI/46. Setup PC Hotkeys & Hover Cursor", false, 46)]
    public static void SetupPCHotkeysAndHoverCursor()
    {
        StringBuilder report = new StringBuilder(1024);
        report.AppendLine("[SetupPCInputAndCursorUtility] Tổng kết chuẩn hóa Phím tắt PC & Bộ 5 Con trỏ chuột 64x64:");

        // 1. Xóa sạch file CUR_InteractHand.png thừa (kèm .meta) nếu đang tồn tại
        bool deletedObsolete = false;
        if (File.Exists(ObsoleteCursorPath) || AssetDatabase.LoadAssetAtPath<Object>(ObsoleteCursorPath) != null)
        {
            deletedObsolete = AssetDatabase.DeleteAsset(ObsoleteCursorPath);
        }
        report.AppendLine($"- Dọn tệp thừa '{ObsoleteCursorPath}': {(deletedObsolete ? "ĐÃ XÓA SẠCH" : "Không tồn tại (đã sạch)")}.");

        // 2. Cấu hình TextureImporter chuẩn Cursor cho đủ 5 ảnh 64x64 trong Assets/Art/UI/Cursors/
        Texture2D defaultTex = ConfigureAndLoadCursorTexture(DefaultCursorPath, report);
        Texture2D doorTex = ConfigureAndLoadCursorTexture(DoorCursorPath, report);
        Texture2D examineTex = ConfigureAndLoadCursorTexture(ExamineCursorPath, report);
        Texture2D pickupTex = ConfigureAndLoadCursorTexture(PickupCursorPath, report);
        Texture2D talkTex = ConfigureAndLoadCursorTexture(TalkCursorPath, report);
        AssetDatabase.SaveAssets();

        Scene activeScene = EditorSceneManager.GetActiveScene();
        if (!activeScene.IsValid())
        {
            report.AppendLine("- Lưu ý: Không có Scene hợp lệ đang mở, chỉ hoàn tất cấu hình 5 Texture con trỏ.");
            Debug.Log(report.ToString());
            return;
        }

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Setup PC Hotkeys & 5 Hover Cursors");
        int undoGroup = Undo.GetCurrentGroup();

        // 3. Gắn/cập nhật PCHoverCursorController và nối đủ 5 texture con trỏ
        PCHoverCursorController hoverCtrl = AttachOrUpdateHoverCursorController(
            activeScene,
            defaultTex,
            doorTex,
            examineTex,
            pickupTex,
            talkTex
        );

        // 4. Tắt tạm CustomCursorManager cũ nếu có trong cùng Scene để tránh xung đột Cursor.SetCursor
        int disabledLegacyCursors = DisableLegacyCustomCursorManagers(activeScene);

        // 5. Đồng bộ trường serialized interactKey = KeyCode.F trên toàn bộ vật thể tương tác trong Scene
        int syncedInteractables = SyncInteractKeyInScene(activeScene);

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(activeScene);

        int loadedCount = (defaultTex != null ? 1 : 0)
                          + (doorTex != null ? 1 : 0)
                          + (examineTex != null ? 1 : 0)
                          + (pickupTex != null ? 1 : 0)
                          + (talkTex != null ? 1 : 0);

        report.AppendLine($"- PCHoverCursorController ('{(hoverCtrl != null ? hoverCtrl.name : "NULL")}'): Đã nối {loadedCount}/5 con trỏ (Default, Door, Examine, Pickup, Talk).");
        report.AppendLine($"- Bộ phím tắt PC: Tương tác = [F] | Đèn pin = [T] | Túi đồ = [B] | Tạm dừng/Đóng = [Esc] | Tiến thoại = [Space].");
        report.AppendLine($"- Đã đồng bộ interactKey = KeyCode.F trên {syncedInteractables} vật thể tương tác trong Scene '{activeScene.name}'.");
        if (disabledLegacyCursors > 0)
        {
            report.AppendLine($"- Đã tắt {disabledLegacyCursors} CustomCursorManager cũ để nhường quyền sạch cho PCHoverCursorController.");
        }
        report.Append("=> Hãy bấm Ctrl + S để lưu Scene!");
        Debug.Log(report.ToString());
    }

    // ================= 1. CẤU HÌNH TEXTURE IMPORTER CHUẨN CURSOR =================

    private static Texture2D ConfigureAndLoadCursorTexture(string assetPath, StringBuilder report)
    {
        if (!File.Exists(assetPath))
        {
            report.AppendLine($"- Cảnh báo: Không tìm thấy ảnh con trỏ '{assetPath}'.");
            return null;
        }

        AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
        TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (importer != null)
        {
            importer.textureType = TextureImporterType.Cursor;
            importer.isReadable = true;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.filterMode = FilterMode.Bilinear;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
        }

        Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        report.AppendLine($"- {Path.GetFileName(assetPath)}: TextureType=Cursor, isReadable=true, Uncompressed, Loaded={(tex != null ? "OK" : "LỖI")}.");
        return tex;
    }

    // ================= 2. GẮN PCHOVERCURSORCONTROLLER & ĐỒNG BỘ SCENE =================

    private static PCHoverCursorController AttachOrUpdateHoverCursorController(
        Scene activeScene,
        Texture2D defaultTex,
        Texture2D doorTex,
        Texture2D examineTex,
        Texture2D pickupTex,
        Texture2D talkTex)
    {
        PCHoverCursorController existing = FindComponentInScene<PCHoverCursorController>(activeScene);
        if (existing == null)
        {
            InteractionPromptUI promptUI = FindComponentInScene<InteractionPromptUI>(activeScene);
            GameObject hostGO = promptUI != null ? promptUI.gameObject : null;
            if (hostGO == null)
            {
                PauseMenuController pauseCtrl = FindComponentInScene<PauseMenuController>(activeScene);
                hostGO = pauseCtrl != null ? pauseCtrl.gameObject : null;
            }
            if (hostGO == null)
            {
                hostGO = new GameObject("PCHoverCursorSystem");
                Undo.RegisterCreatedObjectUndo(hostGO, "Create PCHoverCursorSystem");
            }

            existing = Undo.AddComponent<PCHoverCursorController>(hostGO);
        }

        Undo.RecordObject(existing, "Wire 5 Cursor Textures to PCHoverCursorController");
        SerializedObject so = new SerializedObject(existing);
        so.Update();

        AssignRef(so, "defaultCursor", defaultTex);
        AssignRef(so, "doorCursor", doorTex);
        AssignRef(so, "examineCursor", examineTex);
        AssignRef(so, "pickupCursor", pickupTex);
        AssignRef(so, "talkCursor", talkTex);

        SerializedProperty hotspotProp = so.FindProperty("defaultHotspot");
        if (hotspotProp != null) hotspotProp.vector2Value = new Vector2(4f, 4f);

        so.ApplyModifiedProperties();
        EditorUtility.SetDirty(existing);

        return existing;
    }

    private static int DisableLegacyCustomCursorManagers(Scene activeScene)
    {
        CustomCursorManager[] legacy = Object.FindObjectsByType<CustomCursorManager>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        int count = 0;
        for (int i = 0; i < legacy.Length; i++)
        {
            if (legacy[i] != null && legacy[i].gameObject.scene == activeScene && legacy[i].enabled)
            {
                Undo.RecordObject(legacy[i], "Disable Legacy CustomCursorManager");
                legacy[i].enabled = false;
                EditorUtility.SetDirty(legacy[i]);
                count++;
            }
        }
        return count;
    }

    private static int SyncInteractKeyInScene(Scene activeScene)
    {
        int updated = 0;
        updated += SyncInteractKeyForType<WorldItemPickup>(activeScene);
        updated += SyncInteractKeyForType<RoomDoor>(activeScene);
        updated += SyncInteractKeyForType<Chapter1StoryInteractable>(activeScene);
        updated += SyncInteractKeyForType<Chapter1PuzzleInteractable>(activeScene);
        updated += SyncInteractKeyForType<KeypadInteractable>(activeScene);
        updated += SyncInteractKeyForType<DialogueTrigger>(activeScene);
        return updated;
    }

    private static int SyncInteractKeyForType<T>(Scene activeScene) where T : Component
    {
        T[] components = Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        int updated = 0;
        for (int i = 0; i < components.Length; i++)
        {
            T comp = components[i];
            if (comp == null || comp.gameObject.scene != activeScene) continue;

            SerializedObject so = new SerializedObject(comp);
            SerializedProperty keyProp = so.FindProperty("interactKey");
            if (keyProp != null && keyProp.intValue != (int)PCInputBindings.InteractKey)
            {
                Undo.RecordObject(comp, $"Set Interact Key F on {comp.name}");
                keyProp.intValue = (int)PCInputBindings.InteractKey;
                so.ApplyModifiedProperties();
                EditorUtility.SetDirty(comp);
                updated++;
            }
        }
        return updated;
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

    private static void AssignRef(SerializedObject so, string propName, Object value)
    {
        SerializedProperty prop = so.FindProperty(propName);
        if (prop != null)
        {
            prop.objectReferenceValue = value;
        }
    }
}
#endif
