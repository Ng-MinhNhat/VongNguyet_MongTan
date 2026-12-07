#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Công cụ Unity Editor dựng sẵn 2 phòng ngoại cảnh thuần hội thoại (Room_TramDungChan & Room_BoSuoi)
/// trong Scene gameplay (SampleScene) ngang hàng với Room_PhongNgu và đăng ký tự động vào RoomTransitionManager.
/// Hỗ trợ bấm chạy nhiều lần không nhân đôi object (Idempotent) và không sửa trực tiếp file .unity/.meta bằng text.
/// </summary>
public static class SetupExteriorRoomsUtility
{
    private const string TramDungChanObjectName = "Room_TramDungChan";
    private const string TramDungChanRoomId = "Ch1_TramDungChan";
    private const string TramDungChanSpritePath = "Assets/Art/Backgrounds/BG_TramDungChan.png";
    private const string TramDungChanSpriteBaseName = "BG_TramDungChan";

    private const string BoSuoiObjectName = "Room_BoSuoi";
    private const string BoSuoiRoomId = "Ch1_BoSuoi";
    private const string BoSuoiSpritePath = "Assets/Art/Backgrounds/BG_BoSuoi.png";
    private const string BoSuoiSpriteBaseName = "BG_BoSuoi";

    private const string BackgroundsFolder = "Assets/Art/Backgrounds";
    private const string BackgroundSortingLayer = "Background";
    private const string DefaultSpawnId = "Default";

    // Vị trí đặt tách biệt 2 phòng ngoại cảnh trên Scene View để không chồng đè các phòng nội thất biệt thự
    private static readonly Vector3 TramDungChanWorldPos = new Vector3(-90f, 0f, 0f);
    private static readonly Vector3 BoSuoiWorldPos = new Vector3(90f, 0f, 0f);

    // Khung biên Camera chuẩn 16:9 ở PPU 108 & Camera Orthographic Size = 5 (1920/108 = 17.78, 1080/108 = 10.0)
    private const float ExteriorBoundsHalfWidth = 8.89f;
    private const float ExteriorBoundsHalfHeight = 5.0f;

    [MenuItem("Vong Nguyet/Art/4. Setup Exterior Rooms (TramDungChan & BoSuoi)", false, 4)]
    public static void SetupExteriorRooms()
    {
        Scene activeScene = EditorSceneManager.GetActiveScene();
        if (!activeScene.IsValid())
        {
            Debug.LogWarning("[SetupExteriorRoomsUtility] Không có Scene hợp lệ nào đang mở.");
            return;
        }

        // Chỉ chạy trong Scene gameplay có RoomTransitionManager để tránh tạo nhầm vào MainMenu
        RoomTransitionManager roomManager = UnityEngine.Object.FindFirstObjectByType<RoomTransitionManager>(FindObjectsInactive.Include);
        if (roomManager == null)
        {
            Debug.LogWarning(
                $"[SetupExteriorRoomsUtility] Không tìm thấy RoomTransitionManager trong Scene '{activeScene.name}'. " +
                "Hãy mở SampleScene (Scene gameplay) rồi chạy lại menu này."
            );
            return;
        }

        // Tìm đúng Parent ngang hàng với Room_PhongNgu (thường là Root Scene)
        Transform siblingParent = FindRoomPhongNguParent(activeScene, roomManager);

        RoomNode tramDungChanNode = CreateOrUpdateExteriorRoom(
            activeScene,
            siblingParent,
            TramDungChanObjectName,
            TramDungChanRoomId,
            TramDungChanWorldPos,
            TramDungChanSpritePath,
            TramDungChanSpriteBaseName,
            out bool tramSpriteAssigned
        );

        RoomNode boSuoiNode = CreateOrUpdateExteriorRoom(
            activeScene,
            siblingParent,
            BoSuoiObjectName,
            BoSuoiRoomId,
            BoSuoiWorldPos,
            BoSuoiSpritePath,
            BoSuoiSpriteBaseName,
            out bool boSuoiSpriteAssigned
        );

        // Đăng ký thêm 2 phòng ngoại cảnh vào danh sách serialize 'rooms' của RoomTransitionManager (không trùng lặp)
        int newlyRegisteredCount = RegisterRoomsInManager(roomManager, tramDungChanNode, boSuoiNode);

        EditorSceneManager.MarkSceneDirty(activeScene);

        string spriteNote = (!tramSpriteAssigned || !boSuoiSpriteAssigned)
            ? "\n- Lưu ý: Có ảnh nền chưa nạp được dưới dạng Sprite — hãy chạy 'Vong Nguyet > Art > 3. Optimize All Art Sprite Import Settings (PC 16:9)' rồi bấm lại menu này."
            : "\n- Đã gắn đủ 2 Sprite nền BG_TramDungChan & BG_BoSuoi (Sorting Layer: Background, Order: 0).";

        Debug.Log(
            $"[SetupExteriorRoomsUtility] Hoàn tất dựng 2 phòng ngoại cảnh trong Scene '{activeScene.name}'!\n" +
            $"- {TramDungChanObjectName} (RoomId: {TramDungChanRoomId}, SetActive: false)\n" +
            $"- {BoSuoiObjectName} (RoomId: {BoSuoiRoomId}, SetActive: false)\n" +
            $"- Đã đăng ký mới vào RoomTransitionManager.rooms: {newlyRegisteredCount} phòng." +
            spriteNote +
            "\n=> Hãy bấm Ctrl + S để lưu Scene!"
        );
    }

    // ================= TẠO HOẶC CẬP NHẬT PHÒNG NGOẠI CẢNH (IDEMPOTENT) =================

    private static RoomNode CreateOrUpdateExteriorRoom(
        Scene activeScene,
        Transform siblingParent,
        string roomObjectName,
        string roomId,
        Vector3 worldPosition,
        string primarySpritePath,
        string fallbackSpriteBaseName,
        out bool spriteAssigned)
    {
        GameObject roomObj = FindExistingRoomObject(activeScene, siblingParent, roomObjectName, roomId);
        if (roomObj == null)
        {
            roomObj = new GameObject(roomObjectName);
            Undo.RegisterCreatedObjectUndo(roomObj, $"Create {roomObjectName}");
            if (siblingParent != null)
            {
                roomObj.transform.SetParent(siblingParent, false);
            }
            roomObj.transform.position = worldPosition;
        }
        else
        {
            Undo.RecordObject(roomObj, $"Update {roomObjectName}");
            roomObj.name = roomObjectName;
        }

        RoomNode roomNode = roomObj.GetComponent<RoomNode>();
        if (roomNode == null)
        {
            roomNode = Undo.AddComponent<RoomNode>(roomObj);
        }

        // 1. Con Background ở (0, 0, 0) gắn SpriteRenderer + Sorting Layer "Background", Order = 0
        Transform bgTransform = EnsureDirectChild(roomObj.transform, "Background", Vector3.zero);
        SpriteRenderer bgRenderer = bgTransform.GetComponent<SpriteRenderer>();
        if (bgRenderer == null)
        {
            bgRenderer = Undo.AddComponent<SpriteRenderer>(bgTransform.gameObject);
        }

        Sprite bgSprite = LoadBackgroundSprite(primarySpritePath, fallbackSpriteBaseName);
        spriteAssigned = bgSprite != null;

        Undo.RecordObject(bgRenderer, $"Configure {roomObjectName} Background");
        if (bgSprite != null)
        {
            bgRenderer.sprite = bgSprite;
        }
        bgRenderer.sortingLayerName = BackgroundSortingLayer;
        bgRenderer.sortingOrder = 0;

        // 2. Con Spawn_Default ở (0, 0, 0) dùng làm điểm đứng/nhảy Camera mặc định
        Transform spawnDefault = EnsureDirectChild(roomObj.transform, "Spawn_Default", Vector3.zero);

        // 3. Con CameraBounds khớp khung 16:9 (17.78 x 10.0) để CinemachineConfiner2D khóa trọn bức tranh không hở viền đen
        Transform boundsTransform = EnsureDirectChild(roomObj.transform, "CameraBounds", Vector3.zero);
        PolygonCollider2D boundsCollider = boundsTransform.GetComponent<PolygonCollider2D>();
        if (boundsCollider == null)
        {
            boundsCollider = Undo.AddComponent<PolygonCollider2D>(boundsTransform.gameObject);
        }
        Undo.RecordObject(boundsCollider, $"Configure {roomObjectName} CameraBounds");
        boundsCollider.isTrigger = true;
        boundsCollider.SetPath(0, new[]
        {
            new Vector2(-ExteriorBoundsHalfWidth, -ExteriorBoundsHalfHeight),
            new Vector2(ExteriorBoundsHalfWidth, -ExteriorBoundsHalfHeight),
            new Vector2(ExteriorBoundsHalfWidth, ExteriorBoundsHalfHeight),
            new Vector2(-ExteriorBoundsHalfWidth, ExteriorBoundsHalfHeight)
        });

        // 4. Ghi dữ liệu RoomId, CameraBounds và SpawnPoints ("Default") qua SerializedObject
        Undo.RecordObject(roomNode, $"Configure {roomObjectName} RoomNode");
        SerializedObject nodeSO = new SerializedObject(roomNode);
        nodeSO.Update();

        SerializedProperty roomIdProp = nodeSO.FindProperty("roomId");
        if (roomIdProp != null)
        {
            roomIdProp.stringValue = roomId;
        }

        SerializedProperty cameraBoundsProp = nodeSO.FindProperty("cameraBounds");
        if (cameraBoundsProp != null)
        {
            cameraBoundsProp.objectReferenceValue = boundsCollider;
        }

        SerializedProperty spawnPointsProp = nodeSO.FindProperty("spawnPoints");
        if (spawnPointsProp != null && spawnPointsProp.isArray)
        {
            UpsertDefaultSpawnPoint(spawnPointsProp, spawnDefault);
        }

        nodeSO.ApplyModifiedProperties();
        EditorUtility.SetDirty(roomNode);

        // 5. Tắt mặc định SetActive(false) để đồng bộ với các phòng chưa kích hoạt trong Hierarchy
        if (roomObj.activeSelf)
        {
            roomObj.SetActive(false);
        }

        return roomNode;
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

    private static int RegisterRoomsInManager(RoomTransitionManager roomManager, params RoomNode[] nodesToRegister)
    {
        Undo.RecordObject(roomManager, "Register Exterior Rooms in RoomTransitionManager");
        SerializedObject managerSO = new SerializedObject(roomManager);
        managerSO.Update();

        SerializedProperty roomsProp = managerSO.FindProperty("rooms");
        if (roomsProp == null || !roomsProp.isArray)
        {
            Debug.LogError("[SetupExteriorRoomsUtility] Không tìm thấy danh sách 'rooms' trên RoomTransitionManager.");
            return 0;
        }

        int addedCount = 0;
        for (int n = 0; n < nodesToRegister.Length; n++)
        {
            RoomNode node = nodesToRegister[n];
            if (node == null) continue;

            bool exists = false;
            for (int i = 0; i < roomsProp.arraySize; i++)
            {
                SerializedProperty elem = roomsProp.GetArrayElementAtIndex(i);
                if (elem != null && elem.objectReferenceValue == node)
                {
                    exists = true;
                    break;
                }
            }

            if (!exists)
            {
                int insertIndex = roomsProp.arraySize;
                roomsProp.InsertArrayElementAtIndex(insertIndex);
                roomsProp.GetArrayElementAtIndex(insertIndex).objectReferenceValue = node;
                addedCount++;
            }
        }

        if (addedCount > 0)
        {
            managerSO.ApplyModifiedProperties();
            EditorUtility.SetDirty(roomManager);
        }

        return addedCount;
    }

    // ================= TÌM KIẾM & NẠP SPRITE AN TOÀN =================

    private static Transform FindRoomPhongNguParent(Scene activeScene, RoomTransitionManager roomManager)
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

    private static GameObject FindExistingRoomObject(Scene activeScene, Transform siblingParent, string objectName, string roomId)
    {
        // Ưu tiên tìm theo RoomNode đang có trong Scene (kể cả đang inactive) để tránh nhân bản
        RoomNode[] allNodes = UnityEngine.Object.FindObjectsByType<RoomNode>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < allNodes.Length; i++)
        {
            RoomNode node = allNodes[i];
            if (node == null || node.gameObject.scene != activeScene) continue;

            if (string.Equals(node.RoomId, roomId, StringComparison.OrdinalIgnoreCase)
                || string.Equals(node.gameObject.name, objectName, StringComparison.OrdinalIgnoreCase))
            {
                return node.gameObject;
            }
        }

        // Tìm dự phòng theo tên trực tiếp dưới siblingParent hoặc Root Scene
        if (siblingParent != null)
        {
            Transform foundChild = siblingParent.Find(objectName);
            if (foundChild != null) return foundChild.gameObject;
        }
        else
        {
            GameObject[] roots = activeScene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                if (roots[i] != null && string.Equals(roots[i].name, objectName, StringComparison.OrdinalIgnoreCase))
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

    private static Sprite LoadBackgroundSprite(string primaryPngPath, string fallbackBaseName)
    {
        Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(primaryPngPath);
        if (sprite != null)
        {
            return sprite;
        }

        // Fallback tìm đuôi .jpg trực tiếp
        string jpgPath = primaryPngPath.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
            ? primaryPngPath.Substring(0, primaryPngPath.Length - 4) + ".jpg"
            : primaryPngPath;
        sprite = AssetDatabase.LoadAssetAtPath<Sprite>(jpgPath);
        if (sprite != null)
        {
            return sprite;
        }

        // Fallback tìm theo tên trong thư mục Assets/Art/Backgrounds
        if (AssetDatabase.IsValidFolder(BackgroundsFolder))
        {
            string[] guids = AssetDatabase.FindAssets($"{fallbackBaseName} t:Sprite", new[] { BackgroundsFolder });
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                Sprite candidate = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                if (candidate != null)
                {
                    return candidate;
                }
            }
        }

        Debug.LogWarning($"[SetupExteriorRoomsUtility] Không nạp được Sprite '{primaryPngPath}' (hoặc '{fallbackBaseName}').");
        return null;
    }
}
#endif
