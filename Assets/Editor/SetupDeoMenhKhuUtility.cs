#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Công cụ Unity Editor dựng sẵn phòng ngoại cảnh thuần hội thoại Room_DeoMenhKhu (Ch1_DeoMenhKhu)
/// trong Scene gameplay (SampleScene), tự động gắn ảnh nền BG_DeoMenhKhu, phóng đồng đều (uniform scale)
/// phủ kín khung 16:9 ở Orthographic Size = 5, bật hideCharacterInRoom = true và đăng ký vào RoomTransitionManager.
/// Đảm bảo chạy nhiều lần không nhân đôi object (Idempotent) và hỗ trợ Undo đầy đủ.
/// </summary>
public static class SetupDeoMenhKhuUtility
{
    private const string RoomObjectName = "Room_DeoMenhKhu";
    private const string RoomId = "Ch1_DeoMenhKhu";
    private const string PrimarySpritePath = "Assets/Art/Backgrounds/BG_DeoMenhKhu.png";
    private const string SpriteBaseName = "BG_DeoMenhKhu";
    private const string BackgroundsFolder = "Assets/Art/Backgrounds";

    private const string BackgroundChildName = "Background";
    private const string BackgroundSortingLayer = "Background";
    private const int BackgroundSortingOrder = 0;
    private const string DefaultSpawnId = "Default";

    // Đặt tách biệt trên Scene View (bên trái Room_TramDungChan ở -90) để không chồng lên các phòng khác
    private static readonly Vector3 DeoMenhKhuWorldPos = new Vector3(-120f, 0f, 0f);

    // Dư nhẹ 0.05 unit ở chiều cao (10.05 thay vì 10.00) khớp FixCameraAndBackgroundFitUtility để khử khe hở sub-pixel 16:9
    private const float TargetBackgroundHeight = 10.05f;
    private const float TargetBackgroundWidth = TargetBackgroundHeight * (16f / 9f);

    // Khung biên Camera chuẩn 16:9 ở Orthographic Size = 5 (17.78 x 10.0)
    private const float ExteriorBoundsHalfWidth = 8.89f;
    private const float ExteriorBoundsHalfHeight = 5.0f;

    // Đánh lại số thứ tự 12 (priority = 12) liền mạch sau menu 11 của DetentionRoomLayoutUtility
    [MenuItem("Vong Nguyet/Art/12. Setup Deo Menh Khu Room", false, 12)]
    public static void SetupDeoMenhKhuRoom()
    {
        Scene activeScene = EditorSceneManager.GetActiveScene();
        if (!activeScene.IsValid())
        {
            Debug.LogWarning("[SetupDeoMenhKhuUtility] Không có Scene hợp lệ nào đang mở.");
            return;
        }

        // Chỉ chạy trong Scene gameplay có RoomTransitionManager để tránh tạo nhầm vào MainMenu
        RoomTransitionManager roomManager = UnityEngine.Object.FindFirstObjectByType<RoomTransitionManager>(FindObjectsInactive.Include);
        if (roomManager == null || roomManager.gameObject.scene != activeScene)
        {
            Debug.LogWarning(
                $"[SetupDeoMenhKhuUtility] Không tìm thấy RoomTransitionManager trong Scene '{activeScene.name}'. " +
                "Hãy mở SampleScene rồi chạy lại menu này."
            );
            return;
        }

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Setup Deo Menh Khu Room");
        int undoGroup = Undo.GetCurrentGroup();

        // 1. Tìm hoặc tạo mới Room_DeoMenhKhu ngang hàng với Room_PhongNgu (chạy nhiều lần không nhân đôi)
        Transform siblingParent = FindRoomPhongNguParent(activeScene);
        GameObject roomObj = FindExistingRoomObject(activeScene, siblingParent);
        bool createdNewRoom = false;

        if (roomObj == null)
        {
            roomObj = new GameObject(RoomObjectName);
            Undo.RegisterCreatedObjectUndo(roomObj, $"Create {RoomObjectName}");
            if (siblingParent != null)
            {
                roomObj.transform.SetParent(siblingParent, false);
            }
            else
            {
                SceneManager.MoveGameObjectToScene(roomObj, activeScene);
            }

            roomObj.transform.position = DeoMenhKhuWorldPos;
            createdNewRoom = true;
        }
        else
        {
            Undo.RecordObject(roomObj, $"Update {RoomObjectName}");
            roomObj.name = RoomObjectName;
        }

        RoomNode roomNode = roomObj.GetComponent<RoomNode>();
        if (roomNode == null)
        {
            roomNode = Undo.AddComponent<RoomNode>(roomObj);
        }

        // 2. Tạo/cập nhật con Background ở (0,0,0), gắn Sprite BG_DeoMenhKhu và phóng uniform scale phủ kín 16:9
        Transform bgTransform = EnsureDirectChild(roomObj.transform, BackgroundChildName, Vector3.zero);
        bgTransform.SetAsFirstSibling();

        SpriteRenderer bgRenderer = bgTransform.GetComponent<SpriteRenderer>();
        if (bgRenderer == null)
        {
            bgRenderer = Undo.AddComponent<SpriteRenderer>(bgTransform.gameObject);
        }

        Sprite bgSprite = LoadOrEnsureBackgroundSprite();
        bool spriteAssigned = bgSprite != null;
        bool didAutoFitScale = false;

        Undo.RecordObject(bgRenderer, $"Configure {RoomObjectName} Background");
        if (bgSprite != null)
        {
            bgRenderer.sprite = bgSprite;
        }
        bgRenderer.sortingLayerName = BackgroundSortingLayer;
        bgRenderer.sortingOrder = BackgroundSortingOrder;
        bgRenderer.color = Color.white;
        EditorUtility.SetDirty(bgRenderer);

        if (bgRenderer.sprite != null)
        {
            Bounds spriteBounds = bgRenderer.sprite.bounds;
            if (spriteBounds.size.x > 0.0001f && spriteBounds.size.y > 0.0001f)
            {
                // Tính uniform scale dựa trên sprite.bounds gốc để chạy lặp lại luôn ra kết quả y hệt
                float scaleFactor = Mathf.Max(
                    TargetBackgroundWidth / spriteBounds.size.x,
                    TargetBackgroundHeight / spriteBounds.size.y
                );
                Undo.RecordObject(bgTransform, $"Auto-Fit {RoomObjectName} Background (16:9)");
                bgTransform.localPosition = Vector3.zero;
                bgTransform.localScale = new Vector3(scaleFactor, scaleFactor, 1f);
                EditorUtility.SetDirty(bgTransform);
                didAutoFitScale = true;
            }
        }

        // 3. Tạo/cập nhật Spawn_Default ở (0,0,0)
        Transform spawnDefault = EnsureDirectChild(roomObj.transform, "Spawn_Default", Vector3.zero);

        // 4. Tạo/cập nhật CameraBounds 16:9 (17.78 x 10.0) khớp CinemachineConfiner2D
        Transform boundsTransform = EnsureDirectChild(roomObj.transform, "CameraBounds", Vector3.zero);
        PolygonCollider2D boundsCollider = boundsTransform.GetComponent<PolygonCollider2D>();
        if (boundsCollider == null)
        {
            boundsCollider = Undo.AddComponent<PolygonCollider2D>(boundsTransform.gameObject);
        }
        Undo.RecordObject(boundsCollider, $"Configure {RoomObjectName} CameraBounds");
        boundsCollider.isTrigger = true;
        boundsCollider.SetPath(0, new[]
        {
            new Vector2(-ExteriorBoundsHalfWidth, -ExteriorBoundsHalfHeight),
            new Vector2(ExteriorBoundsHalfWidth, -ExteriorBoundsHalfHeight),
            new Vector2(ExteriorBoundsHalfWidth, ExteriorBoundsHalfHeight),
            new Vector2(-ExteriorBoundsHalfWidth, ExteriorBoundsHalfHeight)
        });
        EditorUtility.SetDirty(boundsCollider);

        // 5. Ghi dữ liệu RoomNode (RoomId = Ch1_DeoMenhKhu, hideCharacterInRoom = true, Spawn_Default, CameraBounds)
        Undo.RecordObject(roomNode, $"Configure {RoomObjectName} RoomNode");
        SerializedObject nodeSO = new SerializedObject(roomNode);
        nodeSO.Update();

        SerializedProperty roomIdProp = nodeSO.FindProperty("roomId");
        if (roomIdProp != null) roomIdProp.stringValue = RoomId;

        SerializedProperty hideCharProp = nodeSO.FindProperty("hideCharacterInRoom");
        if (hideCharProp != null) hideCharProp.boolValue = true;

        SerializedProperty cameraBoundsProp = nodeSO.FindProperty("cameraBounds");
        if (cameraBoundsProp != null) cameraBoundsProp.objectReferenceValue = boundsCollider;

        SerializedProperty spawnPointsProp = nodeSO.FindProperty("spawnPoints");
        if (spawnPointsProp != null && spawnPointsProp.isArray)
        {
            UpsertDefaultSpawnPoint(spawnPointsProp, spawnDefault);
        }

        nodeSO.ApplyModifiedProperties();
        EditorUtility.SetDirty(roomNode);

        // 6. Đăng ký Room_DeoMenhKhu vào RoomTransitionManager.rooms (không trùng lặp)
        bool newlyRegistered = RegisterRoomInManager(roomManager, roomNode);

        // 7. Mặc định tắt SetActive(false) để giữ gọn Hierarchy cùng các phòng chưa kích hoạt
        if (roomObj.activeSelf)
        {
            Undo.RecordObject(roomObj, $"Deactivate {RoomObjectName}");
            roomObj.SetActive(false);
        }

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(activeScene);

        string actionText = createdNewRoom ? "Đã tạo mới" : "Đã cập nhật";
        string spriteNote = spriteAssigned
            ? (didAutoFitScale
                ? $"Đã gắn Sprite '{SpriteBaseName}' (Layer: Background, Order: 0) & auto-fit 16:9 thành công."
                : $"Đã gắn Sprite '{SpriteBaseName}' (Layer: Background, Order: 0).")
            : $"Cảnh báo: Chưa nạp được Sprite '{PrimarySpritePath}'. Hãy chạy 'Vong Nguyet > Art > 3. Optimize All Art Sprite Import Settings (PC 16:9)' rồi bấm lại menu này.";

        Debug.Log(
            $"[SetupDeoMenhKhuUtility] {actionText} '{RoomObjectName}' trong Scene '{activeScene.name}':\n" +
            $"- RoomId: {RoomId} | hideCharacterInRoom: true | Spawn_Default: sẵn sàng | SetActive: false\n" +
            $"- RoomTransitionManager.rooms: {(newlyRegistered ? "đã đăng ký mới" : "đã tồn tại sẵn")}\n" +
            $"- {spriteNote}\n" +
            "=> Hãy bấm Ctrl + S để lưu Scene!"
        );
    }

    // ================= HÀM TIỆN ÍCH NỘI BỘ =================

    private static Sprite LoadOrEnsureBackgroundSprite()
    {
        Sprite sprite = LoadBackgroundSprite();
        if (sprite != null)
        {
            return sprite;
        }

        // Nếu file BG_DeoMenhKhu.png mới được tạo và chưa import sang TextureImporterType.Sprite -> chuẩn hóa qua TextureImporter
        if (File.Exists(PrimarySpritePath))
        {
            AssetDatabase.ImportAsset(PrimarySpritePath, ImportAssetOptions.ForceUpdate);
            TextureImporter importer = AssetImporter.GetAtPath(PrimarySpritePath) as TextureImporter;
            if (importer != null && importer.textureType != TextureImporterType.Sprite)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.spritePixelsPerUnit = 108f;
                importer.mipmapEnabled = false;
                importer.SaveAndReimport();
            }

            sprite = AssetDatabase.LoadAssetAtPath<Sprite>(PrimarySpritePath);
        }

        return sprite;
    }

    private static Sprite LoadBackgroundSprite()
    {
        Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(PrimarySpritePath);
        if (sprite != null) return sprite;

        if (AssetDatabase.IsValidFolder(BackgroundsFolder))
        {
            string[] guids = AssetDatabase.FindAssets($"{SpriteBaseName} t:Sprite", new[] { BackgroundsFolder });
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                Sprite candidate = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                if (candidate != null) return candidate;
            }
        }

        return null;
    }

    private static Transform FindRoomPhongNguParent(Scene activeScene)
    {
        RoomNode[] allNodes = UnityEngine.Object.FindObjectsByType<RoomNode>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < allNodes.Length; i++)
        {
            RoomNode node = allNodes[i];
            if (node == null || node.gameObject.scene != activeScene) continue;

            if (string.Equals(node.gameObject.name, "Room_PhongNgu", StringComparison.OrdinalIgnoreCase)
                || string.Equals(node.RoomId, "Ch1_PhongNgu", StringComparison.OrdinalIgnoreCase))
            {
                return node.transform.parent;
            }
        }

        return null;
    }

    private static GameObject FindExistingRoomObject(Scene activeScene, Transform siblingParent)
    {
        RoomNode[] allNodes = UnityEngine.Object.FindObjectsByType<RoomNode>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < allNodes.Length; i++)
        {
            RoomNode node = allNodes[i];
            if (node == null || node.gameObject.scene != activeScene) continue;

            if (string.Equals(node.RoomId, RoomId, StringComparison.OrdinalIgnoreCase)
                || string.Equals(node.gameObject.name, RoomObjectName, StringComparison.OrdinalIgnoreCase))
            {
                return node.gameObject;
            }
        }

        if (siblingParent != null)
        {
            Transform foundChild = siblingParent.Find(RoomObjectName);
            if (foundChild != null) return foundChild.gameObject;
        }
        else
        {
            GameObject[] roots = activeScene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                if (roots[i] != null && string.Equals(roots[i].name, RoomObjectName, StringComparison.OrdinalIgnoreCase))
                {
                    return roots[i];
                }
            }
        }

        return null;
    }

    private static Transform EnsureDirectChild(Transform parent, string childName, Vector3 localPosition)
    {
        Transform child = parent.Find(childName);
        if (child == null)
        {
            GameObject obj = new GameObject(childName);
            Undo.RegisterCreatedObjectUndo(obj, $"Create {childName}");
            child = obj.transform;
            child.SetParent(parent, false);
        }
        else
        {
            Undo.RecordObject(child, $"Update {childName}");
        }

        child.localPosition = localPosition;
        child.localRotation = Quaternion.identity;
        child.localScale = Vector3.one;
        return child;
    }

    private static void UpsertDefaultSpawnPoint(SerializedProperty spawnPointsProp, Transform spawnDefault)
    {
        for (int i = 0; i < spawnPointsProp.arraySize; i++)
        {
            SerializedProperty elem = spawnPointsProp.GetArrayElementAtIndex(i);
            if (elem == null) continue;

            SerializedProperty idProp = elem.FindPropertyRelative("spawnId");
            SerializedProperty pointProp = elem.FindPropertyRelative("point");
            if (idProp != null && string.Equals(idProp.stringValue, DefaultSpawnId, StringComparison.OrdinalIgnoreCase))
            {
                if (pointProp != null) pointProp.objectReferenceValue = spawnDefault;
                return;
            }
        }

        int index = spawnPointsProp.arraySize;
        spawnPointsProp.InsertArrayElementAtIndex(index);
        SerializedProperty newElem = spawnPointsProp.GetArrayElementAtIndex(index);
        if (newElem != null)
        {
            SerializedProperty idProp = newElem.FindPropertyRelative("spawnId");
            SerializedProperty pointProp = newElem.FindPropertyRelative("point");
            if (idProp != null) idProp.stringValue = DefaultSpawnId;
            if (pointProp != null) pointProp.objectReferenceValue = spawnDefault;
        }
    }

    private static bool RegisterRoomInManager(RoomTransitionManager roomManager, RoomNode node)
    {
        Undo.RecordObject(roomManager, "Register Room_DeoMenhKhu in RoomTransitionManager");
        SerializedObject managerSO = new SerializedObject(roomManager);
        managerSO.Update();

        SerializedProperty roomsProp = managerSO.FindProperty("rooms");
        if (roomsProp == null || !roomsProp.isArray)
        {
            Debug.LogError("[SetupDeoMenhKhuUtility] Không tìm thấy danh sách 'rooms' trên RoomTransitionManager.");
            return false;
        }

        for (int i = 0; i < roomsProp.arraySize; i++)
        {
            SerializedProperty elem = roomsProp.GetArrayElementAtIndex(i);
            if (elem != null && elem.objectReferenceValue == node)
            {
                return false;
            }
        }

        int insertIndex = roomsProp.arraySize;
        roomsProp.InsertArrayElementAtIndex(insertIndex);
        roomsProp.GetArrayElementAtIndex(insertIndex).objectReferenceValue = node;
        managerSO.ApplyModifiedProperties();
        EditorUtility.SetDirty(roomManager);
        return true;
    }
}
#endif
