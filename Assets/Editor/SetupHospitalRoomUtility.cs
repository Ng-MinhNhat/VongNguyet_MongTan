#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Công cụ Unity Editor chuẩn hóa Import ảnh nền BG_PhongBenhVien.png (Sprite Single, CompressedHQ)
/// và dựng phòng kết thúc Visual Novel Room_PhongBenhVien (RoomId = Ch1_PhongBenhVien) trong SampleScene:
/// - Ngang cấp với các phòng khác, hideCharacterInRoom = true (ẩn hoàn toàn MainCharacter &amp; bóng chân).
/// - Tạo sẵn Spawn_Default, CameraBounds 16:9 và Background gắn BG_PhongBenhVien (uniform fit 16:9, Material Sprite-Lit-Default).
/// - Đăng ký không trùng vào RoomTransitionManager.rooms và mặc định tắt SetActive(false).
/// Hỗ trợ FindObjectsInactive.Include, Undo 1 bước và chạy lặp nhiều lần an toàn (Idempotent).
/// </summary>
public static class SetupHospitalRoomUtility
{
    private const string RoomObjectName = "Room_PhongBenhVien";
    private const string RoomId = "Ch1_PhongBenhVien";
    private const string PrimarySpritePath = "Assets/Art/Backgrounds/BG_PhongBenhVien.png";
    private const string SpriteBaseName = "BG_PhongBenhVien";
    private const string BackgroundsFolder = "Assets/Art/Backgrounds";

    private const string UrpSpriteLitMaterialPath = "Packages/com.unity.render-pipelines.universal/Runtime/Materials/Sprite-Lit-Default.mat";
    private const string BackgroundChildName = "Background";
    private const string BackgroundSortingLayer = "Background";
    private const int BackgroundSortingOrder = 0;
    private const string DefaultSpawnId = "Default";

    // Đặt tách biệt trên Scene View (bên phải Room_BoSuoi) để không chồng lên các phòng khác
    private static readonly Vector3 HospitalRoomWorldPos = new Vector3(120f, 0f, 0f);

    // Khung hình 16:9 chuẩn ở Camera Orthographic Size = 5 (rộng 17.78, cao 10.0)
    private const float TargetBackgroundHeight = 10f;
    private const float TargetBackgroundWidth = TargetBackgroundHeight * (16f / 9f);
    private const float BoundsHalfWidth = 8.89f;
    private const float BoundsHalfHeight = 5.0f;

    [MenuItem("Vong Nguyet/Chapter 1/24. Setup Hospital Ending Room (Room_PhongBenhVien)", false, 24)]
    public static void SetupHospitalEndingRoom()
    {
        Scene activeScene = EditorSceneManager.GetActiveScene();
        if (!activeScene.IsValid())
        {
            Debug.LogWarning("[SetupHospitalRoomUtility] Không có Scene hợp lệ nào đang mở.");
            return;
        }

        // Chỉ chạy trong Scene gameplay có RoomTransitionManager để tránh tạo nhầm ở MainMenu
        RoomTransitionManager roomManager = UnityEngine.Object.FindFirstObjectByType<RoomTransitionManager>(FindObjectsInactive.Include);
        if (roomManager == null || roomManager.gameObject.scene != activeScene)
        {
            Debug.LogWarning(
                $"[SetupHospitalRoomUtility] Không tìm thấy RoomTransitionManager trong Scene '{activeScene.name}'. " +
                "Hãy mở SampleScene rồi chạy lại menu này."
            );
            return;
        }

        // 1. Chuẩn hóa TextureImporter cho BG_PhongBenhVien.png (Sprite Single, Bilinear, CompressedHQ, không mipmap)
        Sprite bgSprite = ConfigureAndLoadHospitalBackgroundSprite(out string importStatus);
        Material spriteLitMat = LoadUrpSpriteLitMaterial();

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Setup Hospital Ending Room (Room_PhongBenhVien)");
        int undoGroup = Undo.GetCurrentGroup();

        // 2. Tìm hoặc tạo mới Room_PhongBenhVien cùng cấp với Room_BoSuoi / Room_PhongNgu (chạy lặp không nhân đôi)
        Transform siblingParent = FindReferenceRoomParent(activeScene);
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

            roomObj.transform.position = HospitalRoomWorldPos;
            createdNewRoom = true;
        }
        else
        {
            Undo.RecordObject(roomObj, $"Update {RoomObjectName}");
            roomObj.name = RoomObjectName;
        }

        RoomNode roomNode = GetOrAddComponentWithUndo<RoomNode>(roomObj);

        // 3. Tạo/cập nhật Background con ở (0,0,0), gắn BG_PhongBenhVien, Sprite-Lit-Default & auto-fit 16:9
        Transform bgTransform = EnsureDirectChild(roomObj.transform, BackgroundChildName, Vector3.zero);
        bgTransform.SetAsFirstSibling();

        SpriteRenderer bgRenderer = GetOrAddComponentWithUndo<SpriteRenderer>(bgTransform.gameObject);
        Undo.RecordObject(bgRenderer, $"Configure {RoomObjectName}/Background");
        if (bgSprite != null)
        {
            bgRenderer.sprite = bgSprite;
        }
        bgRenderer.sortingLayerName = BackgroundSortingLayer;
        bgRenderer.sortingOrder = BackgroundSortingOrder;
        bgRenderer.color = Color.white;
        if (spriteLitMat != null)
        {
            // Bắt buộc dùng Sprite-Lit-Default để nền phòng bệnh nhận tông màu Global Light 2D theo 2 nhánh Ending
            bgRenderer.sharedMaterial = spriteLitMat;
        }
        EditorUtility.SetDirty(bgRenderer);

        bool didAutoFitScale = false;
        if (bgRenderer.sprite != null)
        {
            Bounds spriteBounds = bgRenderer.sprite.bounds;
            if (spriteBounds.size.x > 0.0001f && spriteBounds.size.y > 0.0001f)
            {
                float scaleFactor = Mathf.Max(
                    TargetBackgroundWidth / spriteBounds.size.x,
                    TargetBackgroundHeight / spriteBounds.size.y
                );
                Undo.RecordObject(bgTransform, $"Auto-Fit {RoomObjectName}/Background (16:9)");
                bgTransform.localPosition = Vector3.zero;
                bgTransform.localScale = new Vector3(scaleFactor, scaleFactor, 1f);
                EditorUtility.SetDirty(bgTransform);
                didAutoFitScale = true;
            }
        }

        // 4. Tạo/cập nhật Spawn_Default ở (0,0,0) để RoomTransitionManager chuyển cảnh không báo thiếu SpawnPoint
        Transform spawnDefault = EnsureDirectChild(roomObj.transform, "Spawn_Default", Vector3.zero);

        // 5. Tạo/cập nhật CameraBounds 16:9 khớp các phòng ngoại cảnh khác
        Transform boundsTransform = EnsureDirectChild(roomObj.transform, "CameraBounds", Vector3.zero);
        PolygonCollider2D boundsCollider = GetOrAddComponentWithUndo<PolygonCollider2D>(boundsTransform.gameObject);
        Undo.RecordObject(boundsCollider, $"Configure {RoomObjectName}/CameraBounds");
        boundsCollider.isTrigger = true;
        boundsCollider.SetPath(0, new[]
        {
            new Vector2(-BoundsHalfWidth, -BoundsHalfHeight),
            new Vector2(BoundsHalfWidth, -BoundsHalfHeight),
            new Vector2(BoundsHalfWidth, BoundsHalfHeight),
            new Vector2(-BoundsHalfWidth, BoundsHalfHeight)
        });
        EditorUtility.SetDirty(boundsCollider);

        // 6. Cấu hình RoomNode: roomId = Ch1_PhongBenhVien, hideCharacterInRoom = true, Spawn_Default, CameraBounds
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

        // 7. Tự động đăng ký Room_PhongBenhVien vào RoomTransitionManager.rooms (kiểm tra tránh trùng)
        bool newlyRegistered = RegisterRoomInManager(roomManager, roomNode);

        // 8. Mặc định tắt Room_PhongBenhVien ngoài Scene để không che phòng đang mở
        if (roomObj.activeSelf)
        {
            Undo.RecordObject(roomObj, $"Deactivate {RoomObjectName}");
            roomObj.SetActive(false);
            EditorUtility.SetDirty(roomObj);
        }

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(activeScene);

        Debug.Log(
            $"[SetupHospitalRoomUtility] {(createdNewRoom ? "Đã tạo mới" : "Đã cập nhật")} '{RoomObjectName}' trong Scene '{activeScene.name}':\n" +
            $"- RoomId: {RoomId} | hideCharacterInRoom: true | Spawn_Default: sẵn sàng | SetActive: false\n" +
            $"- Background: {importStatus} | Material: {(spriteLitMat != null ? "Sprite-Lit-Default" : "THIẾU")} | Fit 16:9: {(didAutoFitScale ? "OK (17.78 x 10)" : "chưa có sprite")}\n" +
            $"- RoomTransitionManager.rooms: {(newlyRegistered ? "đã đăng ký mới" : "đã tồn tại sẵn")}\n" +
            "=> Hãy bấm Ctrl + S để lưu Scene!"
        );
    }

    // ================= HELPER CẤU HÌNH SPRITE & TRA CỨU =================

    private static Sprite ConfigureAndLoadHospitalBackgroundSprite(out string status)
    {
        if (File.Exists(PrimarySpritePath))
        {
            AssetDatabase.ImportAsset(PrimarySpritePath, ImportAssetOptions.ForceSynchronousImport);
            TextureImporter importer = AssetImporter.GetAtPath(PrimarySpritePath) as TextureImporter;
            if (importer != null)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.mipmapEnabled = false;
                importer.filterMode = FilterMode.Bilinear;
                importer.textureCompression = TextureImporterCompression.CompressedHQ;
                importer.maxTextureSize = 2048;
                importer.SaveAndReimport();
            }

            Sprite loaded = AssetDatabase.LoadAssetAtPath<Sprite>(PrimarySpritePath);
            status = loaded != null
                ? $"Đã import chuẩn Sprite (Single, Bilinear, CompressedHQ): '{SpriteBaseName}'"
                : $"Không nạp được Sprite từ '{PrimarySpritePath}'";
            return loaded;
        }

        // Fallback tìm trong Assets/Art/Backgrounds nếu file lưu khác đuôi
        if (AssetDatabase.IsValidFolder(BackgroundsFolder))
        {
            string[] guids = AssetDatabase.FindAssets($"{SpriteBaseName} t:Sprite", new[] { BackgroundsFolder });
            for (int i = 0; i < guids.Length; i++)
            {
                Sprite candidate = AssetDatabase.LoadAssetAtPath<Sprite>(AssetDatabase.GUIDToAssetPath(guids[i]));
                if (candidate != null)
                {
                    status = $"Đã nạp Sprite sẵn có '{candidate.name}'";
                    return candidate;
                }
            }
        }

        status = $"Chưa thấy file '{PrimarySpritePath}'";
        return null;
    }

    private static Transform FindReferenceRoomParent(Scene activeScene)
    {
        RoomNode[] allNodes = UnityEngine.Object.FindObjectsByType<RoomNode>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < allNodes.Length; i++)
        {
            RoomNode node = allNodes[i];
            if (node == null || node.gameObject.scene != activeScene) continue;

            if (string.Equals(node.gameObject.name, "Room_BoSuoi", StringComparison.OrdinalIgnoreCase)
                || string.Equals(node.RoomId, "Ch1_BoSuoi", StringComparison.OrdinalIgnoreCase)
                || string.Equals(node.gameObject.name, "Room_PhongNgu", StringComparison.OrdinalIgnoreCase))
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
            Transform found = siblingParent.Find(RoomObjectName);
            if (found != null) return found.gameObject;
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
            Undo.RegisterCreatedObjectUndo(obj, $"Create {parent.name}/{childName}");
            child = obj.transform;
            child.SetParent(parent, false);
        }
        else
        {
            Undo.RecordObject(child, $"Update {parent.name}/{childName}");
        }

        child.localPosition = localPosition;
        child.localRotation = Quaternion.identity;
        child.localScale = Vector3.one;
        EditorUtility.SetDirty(child);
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
            newElem.FindPropertyRelative("spawnId").stringValue = DefaultSpawnId;
            newElem.FindPropertyRelative("point").objectReferenceValue = spawnDefault;
        }
    }

    private static bool RegisterRoomInManager(RoomTransitionManager roomManager, RoomNode node)
    {
        Undo.RecordObject(roomManager, $"Register {RoomObjectName} in RoomTransitionManager");
        SerializedObject managerSO = new SerializedObject(roomManager);
        managerSO.Update();

        SerializedProperty roomsProp = managerSO.FindProperty("rooms");
        if (roomsProp == null || !roomsProp.isArray) return false;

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

    private static T GetOrAddComponentWithUndo<T>(GameObject target) where T : Component
    {
        T existing = target.GetComponent<T>();
        return existing != null ? existing : Undo.AddComponent<T>(target);
    }

    private static Material LoadUrpSpriteLitMaterial()
    {
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(UrpSpriteLitMaterialPath);
        if (mat != null) return mat;

        string[] guids = AssetDatabase.FindAssets("Sprite-Lit-Default t:Material");
        for (int i = 0; i < guids.Length; i++)
        {
            Material candidate = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guids[i]));
            if (candidate != null) return candidate;
        }

        return null;
    }
}
#endif
