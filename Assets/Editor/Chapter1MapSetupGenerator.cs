using System;
using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Công cụ Unity Editor dựng bản đồ Greybox 6 phòng Biệt thự Chương 1 trên SampleScene.unity:
/// - Tạo (nếu chưa có) vật phẩm Ch1_ChiaKhoaKho.asset và đăng ký vào InventoryManager.itemDatabase.
/// - Giữ nguyên 100% toàn bộ vật thể cũ trong Room_PhongNgu & Room_HanhLang.
/// - Dọn sạch dữ liệu lỗi (nếu có) và dựng mới trọn bộ 4 phòng còn lại:
///   Room_SanhChinh, Room_PhongKho, Room_PhongCoChu, Room_PhongYTe với RoomId riêng biệt,
///   màu nền phân biệt, tường bao, nhãn TMP an toàn trong Edit Mode và hệ thống cửa 2 chiều có điều kiện khóa.
/// - Cấu trúc RoomNode sử dụng: roomId (string), cameraBounds (Collider2D), spawnPoints (List&lt;RoomSpawnPoint&gt; gồm spawnId &amp; point).
/// </summary>
public static class Chapter1MapSetupGenerator
{
    private const string SampleScenePath = "Assets/Scenes/SampleScene.unity";
    private const string Chapter1ItemsFolder = "Assets/Items/Chapter1";
    private const string StorageKeyAssetPath = "Assets/Items/Chapter1/Ch1_ChiaKhoaKho.asset";
    private const string StorageKeyItemId = "Ch1_ChiaKhoaKho";

    // Mã roomId chuẩn cho 6 phòng Biệt thự Chương 1
    private const string IdSanhChinh = "Ch1_SanhChinh";
    private const string IdPhongNgu = "Ch1_PhongNgu";
    private const string IdHanhLang = "Ch1_HanhLang";
    private const string IdPhongKho = "Ch1_PhongKho";
    private const string IdPhongCoChu = "Ch1_PhongCoChu";
    private const string IdPhongYTe = "Ch1_PhongYTe";

    private const string BuiltinSquareV2Path = "Packages/com.unity.2d.sprite/Editor/ObjectMenuCreation/DefaultAssets/Textures/v2/Square.png";
    private const string BuiltinSquareV1Path = "Packages/com.unity.2d.sprite/Editor/ObjectMenuCreation/DefaultAssets/Textures/Square.png";

    // Màu nền phân biệt rõ 4 phòng Greybox mới
    private static readonly Color FloorSanhChinhColor = new Color(0.16f, 0.21f, 0.28f, 1.00f); // Xanh xám đậm
    private static readonly Color FloorPhongKhoColor = new Color(0.24f, 0.17f, 0.13f, 1.00f);  // Nâu tối
    private static readonly Color FloorPhongCoChuColor = new Color(0.20f, 0.15f, 0.27f, 1.00f);// Tím than
    private static readonly Color FloorPhongYTeColor = new Color(0.20f, 0.34f, 0.29f, 1.00f);  // Xanh lục nhạt
    private static readonly Color WallColor = new Color(0.08f, 0.09f, 0.12f, 1.00f);

    // Màu cửa nổi bật dễ phân biệt: cửa Sảnh chính (xanh lam ngọc), mở tự do (xanh lá), quay về (cam), khóa (đỏ)
    private static readonly Color HighlightDoorColor = new Color(0.18f, 0.78f, 0.92f, 0.96f);
    private static readonly Color FreeDoorColor = new Color(0.24f, 0.74f, 0.44f, 0.96f);
    private static readonly Color ReturnDoorColor = new Color(0.88f, 0.56f, 0.22f, 0.96f);
    private static readonly Color LockedDoorColor = new Color(0.78f, 0.24f, 0.28f, 0.96f);
    private static readonly Color KeyPickupColor = new Color(0.96f, 0.80f, 0.24f, 1.00f);
    private static readonly Color LabelTextColor = new Color(0.96f, 0.95f, 0.90f, 1.00f);

    private struct DoorConfig
    {
        public string doorName;
        public string labelText;
        public Vector3 localPosition;
        public Color tintColor;
        public string targetRoomId;
        public string targetSpawnPointId;
        public string requiredPuzzleState;
        public string requiredItemId;
        public string unlockedStateKey;
        public bool consumeRequiredItem;
        public string lockedHintMessage;
    }

    [MenuItem("Vong Nguyet/Chapter 1/Generate 6-Room Mansion Greybox Map")]
    public static void Generate6RoomMansionGreyboxMap()
    {
        Scene activeScene = SceneManager.GetActiveScene();
        if (!activeScene.IsValid() || !string.Equals(activeScene.name, "SampleScene", StringComparison.OrdinalIgnoreCase))
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(SampleScenePath) == null)
            {
                Debug.LogError($"[Chapter1MapSetupGenerator] Không tìm thấy Scene '{SampleScenePath}'.");
                return;
            }

            activeScene = EditorSceneManager.OpenScene(SampleScenePath, OpenSceneMode.Single);
        }

        Sprite squareSprite = LoadSquareSprite();
        TMP_FontAsset fontAsset = FindProjectTMPFont(activeScene);

        // 1. Tạo (nếu chưa có) vật phẩm Ch1_ChiaKhoaKho.asset và đăng ký vào InventoryManager.itemDatabase
        ItemData storageKeyItem = EnsureStorageKeyItemAsset(squareSprite);
        RegisterItemInInventoryManager(storageKeyItem);

        // 2. Lấy 2 phòng cũ (Room_PhongNgu & Room_HanhLang):
        //    TUYỆT ĐỐI KHÔNG xóa đồ vật cũ bên trong 2 phòng này (KetSat, Key_KetSat_World, Interact_HopCauChi, Interact_TuThuoc, cửa cũ...)
        RoomNode roomPhongNgu = EnsurePreservedRoomNode(activeScene, "Room_PhongNgu", IdPhongNgu, Vector3.zero);
        RoomNode roomHanhLang = EnsurePreservedRoomNode(activeScene, "Room_HanhLang", IdHanhLang, new Vector3(30f, 0f, 0f));

        // Giữ nguyên RoomId hiện có trên Room_PhongNgu & Room_HanhLang để không làm hỏng dữ liệu Save / cửa cũ
        string phongNguId = ReadRoomIdOrDefault(roomPhongNgu, IdPhongNgu);
        string hanhLangId = ReadRoomIdOrDefault(roomHanhLang, IdHanhLang);

        // 3. Dọn sạch object con sinh lỗi (nếu tồn tại dở dang từ lần chạy trước) và dựng mới trọn bộ 4 phòng còn lại
        //    Gán ngay đúng RoomId riêng cho từng phòng (KHÔNG để mặc định Ch1_PhongNgu)
        RoomNode roomSanhChinh = RebuildNewGreyboxRoom(
            activeScene, "Room_SanhChinh", IdSanhChinh, "SẢNH CHÍNH",
            new Vector3(-30f, 0f, 0f), FloorSanhChinhColor, squareSprite, fontAsset
        );
        RoomNode roomPhongKho = RebuildNewGreyboxRoom(
            activeScene, "Room_PhongKho", IdPhongKho, "PHÒNG KHO",
            new Vector3(-60f, 0f, 0f), FloorPhongKhoColor, squareSprite, fontAsset
        );
        RoomNode roomPhongCoChu = RebuildNewGreyboxRoom(
            activeScene, "Room_PhongCoChu", IdPhongCoChu, "PHÒNG CÔ CHỦ",
            new Vector3(30f, 25f, 0f), FloorPhongCoChuColor, squareSprite, fontAsset
        );
        RoomNode roomPhongYTe = RebuildNewGreyboxRoom(
            activeScene, "Room_PhongYTe", IdPhongYTe, "PHÒNG Y TẾ",
            new Vector3(60f, 0f, 0f), FloorPhongYTeColor, squareSprite, fontAsset
        );

        // 4. Dựng đủ SpawnPoints (lùi vào trong phòng cách cửa >= 1.8f, dùng 2.0f để tránh chồng Trigger)
        //    và đủ toàn bộ cặp cửa RoomDoor 2 chiều giữa 6 phòng.

        // --- 4a. Room_PhongNgu (giữ nguyên toàn bộ đồ cũ, thêm cửa Door_To_SanhChinh ở mép trái dễ nhìn) ---
        // Xóa riêng tên cũ "Door_ToSanhChinh" nếu từng sinh dư để tránh trùng 2 cửa đi Sảnh Chính
        DestroyNamedDirectChildIfExists(roomPhongNgu.transform, "Door_ToSanhChinh");

        // Cửa đặt tại (-6.5, -1.5, 0) tránh hoàn toàn Interact_HopCauChi (-3.5, 1.5), Interact_TuThuoc (3.5, 1.5) và Door_ToHanhLang (5.5, 0)
        // Spawn_FromSanhChinh đặt lùi vào trong tại (-4.5, -1.5, 0) — cách cửa đúng 2.0f (>= 1.8f)
        Transform pnSpawnFromSanh = EnsureSpawnPoint(roomPhongNgu.transform, "Spawn_FromSanhChinh", new Vector3(-4.5f, -1.5f, 0f));
        UpsertRoomNodeSpawnPoints(roomPhongNgu, phongNguId, new[] { ("From_SanhChinh", pnSpawnFromSanh) });

        EnsureDoor(roomPhongNgu.transform, new DoorConfig
        {
            doorName = "Door_To_SanhChinh",
            labelText = "→ Sảnh Chính",
            localPosition = new Vector3(-6.5f, -1.5f, 0f),
            tintColor = HighlightDoorColor,
            targetRoomId = IdSanhChinh,
            targetSpawnPointId = "From_PhongNgu"
        }, squareSprite, fontAsset);

        EnsureDoorLabelIfExists(roomPhongNgu.transform, "Door_ToHanhLang", "→ Hành Lang", fontAsset);

        // --- 4b. Room_SanhChinh (trung tâm: nối Phòng Ngủ, Hành Lang, Phòng Kho [khóa chìa khóa] + đặt chìa khóa test) ---
        Transform scSpawnDefault = EnsureSpawnPoint(roomSanhChinh.transform, "Spawn_Default", new Vector3(0f, -1.0f, 0f));
        Transform scSpawnFromPhongNgu = EnsureSpawnPoint(roomSanhChinh.transform, "Spawn_FromPhongNgu", new Vector3(3.8f, 0f, 0f));
        Transform scSpawnFromHanhLang = EnsureSpawnPoint(roomSanhChinh.transform, "Spawn_FromHanhLang", new Vector3(0f, 1.6f, 0f));
        Transform scSpawnFromPhongKho = EnsureSpawnPoint(roomSanhChinh.transform, "Spawn_FromPhongKho", new Vector3(-3.8f, 0f, 0f));

        ReplaceRoomNodeSpawnPoints(roomSanhChinh, IdSanhChinh, new[]
        {
            ("Default", scSpawnDefault),
            ("From_PhongNgu", scSpawnFromPhongNgu),
            ("From_HanhLang", scSpawnFromHanhLang),
            ("From_PhongKho", scSpawnFromPhongKho)
        });

        EnsureDoor(roomSanhChinh.transform, new DoorConfig
        {
            doorName = "Door_To_PhongNgu",
            labelText = "→ Phòng Ngủ",
            localPosition = new Vector3(5.8f, 0f, 0f), // Cách Spawn_FromPhongNgu 2.0f (>= 1.8f)
            tintColor = FreeDoorColor,
            targetRoomId = phongNguId,
            targetSpawnPointId = "From_SanhChinh"
        }, squareSprite, fontAsset);

        EnsureDoor(roomSanhChinh.transform, new DoorConfig
        {
            doorName = "Door_To_HanhLang",
            labelText = "→ Hành Lang",
            localPosition = new Vector3(0f, 3.6f, 0f), // Cách Spawn_FromHanhLang 2.0f (>= 1.8f)
            tintColor = FreeDoorColor,
            targetRoomId = hanhLangId,
            targetSpawnPointId = "From_SanhChinh"
        }, squareSprite, fontAsset);

        EnsureDoor(roomSanhChinh.transform, new DoorConfig
        {
            doorName = "Door_To_PhongKho",
            labelText = "→ Phòng Kho (Khóa)",
            localPosition = new Vector3(-5.8f, 0f, 0f), // Cách Spawn_FromPhongKho 2.0f (>= 1.8f)
            tintColor = LockedDoorColor,
            targetRoomId = IdPhongKho,
            targetSpawnPointId = "From_SanhChinh",
            requiredItemId = StorageKeyItemId,
            unlockedStateKey = "Da_Mo_Phong_Kho",
            consumeRequiredItem = false,
            lockedHintMessage = "Cửa phòng kho đang khóa. Cần tìm chìa khóa kho."
        }, squareSprite, fontAsset);

        EnsureTestStorageKeyPickup(roomSanhChinh.transform, storageKeyItem, squareSprite, fontAsset);

        // --- 4c. Room_HanhLang (giữ nguyên toàn bộ đồ cũ, thêm cửa về Sảnh Chính, sang Phòng Cô Chủ & Phòng Y Tế) ---
        DestroyNamedDirectChildIfExists(roomHanhLang.transform, "Door_ToSanhChinh");
        DestroyNamedDirectChildIfExists(roomHanhLang.transform, "Door_ToPhongCoChu");
        DestroyNamedDirectChildIfExists(roomHanhLang.transform, "Door_ToPhongYTe");

        Transform hlSpawnFromSanh = EnsureSpawnPoint(roomHanhLang.transform, "Spawn_FromSanhChinh", new Vector3(0f, -1.5f, 0f));
        Transform hlSpawnFromCoChu = EnsureSpawnPoint(roomHanhLang.transform, "Spawn_FromPhongCoChu", new Vector3(0f, 1.5f, 0f));
        Transform hlSpawnFromYTe = EnsureSpawnPoint(roomHanhLang.transform, "Spawn_FromPhongYTe", new Vector3(3.5f, 0f, 0f));

        UpsertRoomNodeSpawnPoints(roomHanhLang, hanhLangId, new[]
        {
            ("From_SanhChinh", hlSpawnFromSanh),
            ("From_PhongCoChu", hlSpawnFromCoChu),
            ("From_PhongYTe", hlSpawnFromYTe)
        });

        EnsureDoor(roomHanhLang.transform, new DoorConfig
        {
            doorName = "Door_To_SanhChinh",
            labelText = "→ Sảnh Chính",
            localPosition = new Vector3(0f, -3.5f, 0f), // Cách Spawn_FromSanhChinh 2.0f (>= 1.8f)
            tintColor = ReturnDoorColor,
            targetRoomId = IdSanhChinh,
            targetSpawnPointId = "From_HanhLang"
        }, squareSprite, fontAsset);

        EnsureDoor(roomHanhLang.transform, new DoorConfig
        {
            doorName = "Door_To_PhongCoChu",
            labelText = "→ Phòng Cô Chủ (Khóa)",
            localPosition = new Vector3(0f, 3.5f, 0f), // Cách Spawn_FromPhongCoChu 2.0f (>= 1.8f)
            tintColor = LockedDoorColor,
            targetRoomId = IdPhongCoChu,
            targetSpawnPointId = "From_HanhLang",
            requiredPuzzleState = "Kham_Pha_Biet_Thu",
            lockedHintMessage = "Phòng cô chủ hiện chưa thể vào."
        }, squareSprite, fontAsset);

        EnsureDoor(roomHanhLang.transform, new DoorConfig
        {
            doorName = "Door_To_PhongYTe",
            labelText = "→ Phòng Y Tế (Khóa)",
            localPosition = new Vector3(5.5f, 0f, 0f), // Cách Spawn_FromPhongYTe 2.0f (>= 1.8f)
            tintColor = LockedDoorColor,
            targetRoomId = IdPhongYTe,
            targetSpawnPointId = "From_HanhLang",
            requiredPuzzleState = "Bat_Dau_Tim_Thuoc",
            lockedHintMessage = "Phòng Y Tế đang khóa kín."
        }, squareSprite, fontAsset);

        EnsureDoorLabelIfExists(roomHanhLang.transform, "Door_ToPhongNgu", "→ Phòng Ngủ", fontAsset);

        // --- 4d. Room_PhongKho (chiều đi ra Sảnh Chính luôn mở tự do) ---
        Transform pkSpawnDefault = EnsureSpawnPoint(roomPhongKho.transform, "Spawn_Default", new Vector3(0f, 0f, 0f));
        Transform pkSpawnFromSanh = EnsureSpawnPoint(roomPhongKho.transform, "Spawn_FromSanhChinh", new Vector3(3.8f, 0f, 0f));

        ReplaceRoomNodeSpawnPoints(roomPhongKho, IdPhongKho, new[]
        {
            ("Default", pkSpawnDefault),
            ("From_SanhChinh", pkSpawnFromSanh)
        });

        EnsureDoor(roomPhongKho.transform, new DoorConfig
        {
            doorName = "Door_To_SanhChinh",
            labelText = "→ Sảnh Chính",
            localPosition = new Vector3(5.8f, 0f, 0f), // Cách Spawn_FromSanhChinh 2.0f (>= 1.8f)
            tintColor = ReturnDoorColor,
            targetRoomId = IdSanhChinh,
            targetSpawnPointId = "From_PhongKho"
        }, squareSprite, fontAsset);

        // --- 4e. Room_PhongCoChu (chiều đi ra Hành Lang luôn mở tự do) ---
        Transform pccSpawnDefault = EnsureSpawnPoint(roomPhongCoChu.transform, "Spawn_Default", new Vector3(0f, 0f, 0f));
        Transform pccSpawnFromHanhLang = EnsureSpawnPoint(roomPhongCoChu.transform, "Spawn_FromHanhLang", new Vector3(0f, -1.6f, 0f));

        ReplaceRoomNodeSpawnPoints(roomPhongCoChu, IdPhongCoChu, new[]
        {
            ("Default", pccSpawnDefault),
            ("From_HanhLang", pccSpawnFromHanhLang)
        });

        EnsureDoor(roomPhongCoChu.transform, new DoorConfig
        {
            doorName = "Door_To_HanhLang",
            labelText = "→ Hành Lang",
            localPosition = new Vector3(0f, -3.6f, 0f), // Cách Spawn_FromHanhLang 2.0f (>= 1.8f)
            tintColor = ReturnDoorColor,
            targetRoomId = hanhLangId,
            targetSpawnPointId = "From_PhongCoChu"
        }, squareSprite, fontAsset);

        // --- 4f. Room_PhongYTe (chiều đi ra Hành Lang luôn mở tự do) ---
        Transform pytSpawnDefault = EnsureSpawnPoint(roomPhongYTe.transform, "Spawn_Default", new Vector3(0f, 0f, 0f));
        Transform pytSpawnFromHanhLang = EnsureSpawnPoint(roomPhongYTe.transform, "Spawn_FromHanhLang", new Vector3(-3.8f, 0f, 0f));

        ReplaceRoomNodeSpawnPoints(roomPhongYTe, IdPhongYTe, new[]
        {
            ("Default", pytSpawnDefault),
            ("From_HanhLang", pytSpawnFromHanhLang)
        });

        EnsureDoor(roomPhongYTe.transform, new DoorConfig
        {
            doorName = "Door_To_HanhLang",
            labelText = "→ Hành Lang",
            localPosition = new Vector3(-5.8f, 0f, 0f), // Cách Spawn_FromHanhLang 2.0f (>= 1.8f)
            tintColor = ReturnDoorColor,
            targetRoomId = hanhLangId,
            targetSpawnPointId = "From_PhongYTe"
        }, squareSprite, fontAsset);

        // 5. Đăng ký đủ cả 6 phòng vào RoomTransitionManager.rooms (không trùng lặp, không chứa null)
        RoomNode[] all6Rooms =
        {
            roomSanhChinh,
            roomPhongNgu,
            roomHanhLang,
            roomPhongKho,
            roomPhongCoChu,
            roomPhongYTe
        };
        RegisterRoomsInTransitionManager(all6Rooms);

        // 6. Chỉ giữ Room_PhongNgu Active lúc khởi động; tắt 5 phòng còn lại để tối ưu Draw Calls
        roomPhongNgu.gameObject.SetActive(true);
        roomSanhChinh.gameObject.SetActive(false);
        roomHanhLang.gameObject.SetActive(false);
        roomPhongKho.gameObject.SetActive(false);
        roomPhongCoChu.gameObject.SetActive(false);
        roomPhongYTe.gameObject.SetActive(false);

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());

        Debug.Log(
            "[Chapter1MapSetupGenerator] Hoàn tất dựng bản đồ Greybox 6 phòng Biệt thự Chương 1!\n" +
            $"- Vật phẩm: {StorageKeyAssetPath} (đã đăng ký vào InventoryManager.itemDatabase + đặt pickup tại Room_SanhChinh)\n" +
            $"- Phòng 1: Room_PhongNgu ({phongNguId}, Active) — đã thêm cửa nổi bật Door_To_SanhChinh tại (-6.5, -1.5, 0)\n" +
            $"- Phòng 2: Room_SanhChinh ({IdSanhChinh}) | Phòng 3: Room_HanhLang ({hanhLangId})\n" +
            $"- Phòng 4: Room_PhongKho ({IdPhongKho}) | Phòng 5: Room_PhongCoChu ({IdPhongCoChu}) | Phòng 6: Room_PhongYTe ({IdPhongYTe})\n" +
            "- Hãy bấm Ctrl+S để lưu SampleScene.unity."
        );
    }

    // ================= 1. VẬT PHẨM CHÌA KHÓA KHO & INVENTORY MANAGER =================

    private static ItemData EnsureStorageKeyItemAsset(Sprite fallbackIcon)
    {
        EnsureFolderExists("Assets/Items");
        EnsureFolderExists(Chapter1ItemsFolder);

        ItemData item = AssetDatabase.LoadAssetAtPath<ItemData>(StorageKeyAssetPath);
        if (item == null)
        {
            item = ScriptableObject.CreateInstance<ItemData>();
            AssetDatabase.CreateAsset(item, StorageKeyAssetPath);
        }

        SerializedObject itemSO = new SerializedObject(item);
        AssignString(itemSO, "itemId", StorageKeyItemId);
        // Trường tên hiển thị chính xác trong ItemData.cs là displayName
        AssignString(itemSO, "displayName", "Chìa khóa phòng kho");
        AssignString(itemSO, "description", "Chìa khóa sắt mở cửa phòng kho trong biệt thự.");
        AssignBool(itemSO, "isStackable", false);
        AssignBool(itemSO, "isInspectable", true);
        AssignString(itemSO, "inspectDescription", "Chiếc chìa khóa sắt lạnh ngắt mà bà quản gia đưa trước khi cúp điện.");

        SerializedProperty categoryProp = itemSO.FindProperty("category");
        if (categoryProp != null)
        {
            categoryProp.enumValueIndex = (int)ItemCategory.KeyItem;
        }
        else
        {
            Debug.LogError("[Chapter1MapSetupGenerator] Không tìm thấy SerializedProperty 'category' trên ItemData.");
        }

        SerializedProperty iconProp = itemSO.FindProperty("icon");
        if (iconProp != null)
        {
            if (iconProp.objectReferenceValue == null && fallbackIcon != null)
            {
                iconProp.objectReferenceValue = fallbackIcon;
            }
        }
        else
        {
            Debug.LogError("[Chapter1MapSetupGenerator] Không tìm thấy SerializedProperty 'icon' trên ItemData.");
        }

        itemSO.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(item);
        return item;
    }

    private static void RegisterItemInInventoryManager(ItemData item)
    {
        if (item == null) return;

        InventoryManager manager = UnityEngine.Object.FindFirstObjectByType<InventoryManager>(FindObjectsInactive.Include);
        if (manager == null)
        {
            Debug.LogWarning("[Chapter1MapSetupGenerator] Không tìm thấy InventoryManager trong Scene để đăng ký Ch1_ChiaKhoaKho.");
            return;
        }

        SerializedObject managerSO = new SerializedObject(manager);
        SerializedProperty dbProp = managerSO.FindProperty("itemDatabase");
        if (dbProp == null || !dbProp.isArray)
        {
            Debug.LogError("[Chapter1MapSetupGenerator] Không tìm thấy SerializedProperty 'itemDatabase' trên InventoryManager.");
            return;
        }

        for (int i = 0; i < dbProp.arraySize; i++)
        {
            SerializedProperty elem = dbProp.GetArrayElementAtIndex(i);
            ItemData existing = elem != null ? elem.objectReferenceValue as ItemData : null;
            if (existing == item || (existing != null && string.Equals(existing.itemId, item.itemId, StringComparison.Ordinal)))
            {
                return;
            }
        }

        int insertIndex = dbProp.arraySize;
        dbProp.InsertArrayElementAtIndex(insertIndex);
        SerializedProperty newElem = dbProp.GetArrayElementAtIndex(insertIndex);
        if (newElem != null)
        {
            newElem.objectReferenceValue = item;
        }

        managerSO.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(manager);
    }

    // ================= 2. DỰNG / BẢO TOÀN 6 PHÒNG GREYBOX =================

    /// <summary>
    /// Lấy RoomNode của Room_PhongNgu hoặc Room_HanhLang mà KHÔNG xóa bất kỳ object con nào bên trong,
    /// bảo toàn 100% đồ đạc cũ (KetSat, Key_KetSat_World, các khối puzzle, cửa cũ và SpawnPoint cũ).
    /// </summary>
    private static RoomNode EnsurePreservedRoomNode(Scene scene, string roomObjectName, string fallbackRoomId, Vector3 fallbackWorldPos)
    {
        GameObject roomGO = FindRootObjectByName(scene, roomObjectName);
        if (roomGO == null)
        {
            roomGO = new GameObject(roomObjectName);
            roomGO.transform.position = fallbackWorldPos;
            SceneManager.MoveGameObjectToScene(roomGO, scene);
            Undo.RegisterCreatedObjectUndo(roomGO, $"Create {roomObjectName}");
        }

        RoomNode node = GetOrAddComponent<RoomNode>(roomGO);
        if (string.IsNullOrWhiteSpace(ReadRoomIdOrDefault(node, string.Empty)))
        {
            SerializedObject nodeSO = new SerializedObject(node);
            AssignString(nodeSO, "roomId", fallbackRoomId);
            nodeSO.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(node);
        }

        return node;
    }

    /// <summary>
    /// Dọn sạch mọi object con sinh lỗi (nếu phòng đã tồn tại dở dang từ lần chạy lỗi trước)
    /// rồi dựng lại hoàn chỉnh Floor, 4 tường bao, nhãn phòng TMP và gán đúng roomId cho 4 phòng mới.
    /// </summary>
    private static RoomNode RebuildNewGreyboxRoom(
        Scene scene,
        string roomObjectName,
        string roomId,
        string displayTitle,
        Vector3 worldPosition,
        Color floorColor,
        Sprite squareSprite,
        TMP_FontAsset fontAsset)
    {
        GameObject roomGO = FindRootObjectByName(scene, roomObjectName);
        if (roomGO == null)
        {
            roomGO = new GameObject(roomObjectName);
            SceneManager.MoveGameObjectToScene(roomGO, scene);
            Undo.RegisterCreatedObjectUndo(roomGO, $"Create {roomObjectName}");
        }
        else
        {
            // Dọn sạch object con sinh dở dang bên trong 4 phòng mới trước khi dựng lại sạch sẽ
            ClearAllChildrenImmediate(roomGO.transform);
        }

        roomGO.transform.position = worldPosition;
        roomGO.transform.rotation = Quaternion.identity;
        roomGO.transform.localScale = Vector3.one;

        RoomNode node = GetOrAddComponent<RoomNode>(roomGO);

        // Gán ngay đúng roomId riêng của phòng (KHÔNG để mặc định "Ch1_PhongNgu")
        SerializedObject nodeSO = new SerializedObject(node);
        AssignString(nodeSO, "roomId", roomId);
        nodeSO.ApplyModifiedPropertiesWithoutUndo();

        // Nền phòng 16 x 10 (sortingOrder = -5 đồng bộ với Floor_HanhLang)
        string floorName = $"Floor_{roomObjectName.Replace("Room_", string.Empty)}";
        GameObject floorGO = new GameObject(floorName);
        floorGO.transform.SetParent(roomGO.transform, false);
        floorGO.transform.localPosition = Vector3.zero;
        floorGO.transform.localScale = new Vector3(16f, 10f, 1f);

        SpriteRenderer floorSR = GetOrAddComponent<SpriteRenderer>(floorGO);
        floorSR.sprite = squareSprite;
        floorSR.color = floorColor;
        floorSR.sortingOrder = -5;

        // 4 bức tường khung phòng có BoxCollider2D (isTrigger = false)
        CreateRoomWall(roomGO.transform, "Wall_Top", new Vector3(0f, 5.3f, 0f), new Vector3(17.2f, 0.6f, 1f), squareSprite);
        CreateRoomWall(roomGO.transform, "Wall_Bottom", new Vector3(0f, -5.3f, 0f), new Vector3(17.2f, 0.6f, 1f), squareSprite);
        CreateRoomWall(roomGO.transform, "Wall_Left", new Vector3(-8.3f, 0f, 0f), new Vector3(0.6f, 10f, 1f), squareSprite);
        CreateRoomWall(roomGO.transform, "Wall_Right", new Vector3(8.3f, 0f, 0f), new Vector3(0.6f, 10f, 1f), squareSprite);

        // Biển tên phòng mờ phía trên để dễ phân biệt khi đi test 6 phòng
        EnsureWorldTmpLabel(
            roomGO.transform,
            "RoomTitleLabel",
            displayTitle,
            new Vector3(0f, 4.45f, 0f),
            new Vector2(9f, 1.1f),
            fontSize: 4.5f,
            color: new Color(0.92f, 0.94f, 0.98f, 0.65f),
            fontAsset: fontAsset,
            sortingOrder: -2
        );

        EditorUtility.SetDirty(node);
        return node;
    }

    private static void CreateRoomWall(Transform roomParent, string wallName, Vector3 localPos, Vector3 localScale, Sprite squareSprite)
    {
        GameObject wallGO = new GameObject(wallName);
        wallGO.transform.SetParent(roomParent, false);
        wallGO.transform.localPosition = localPos;
        wallGO.transform.localScale = localScale;

        SpriteRenderer sr = GetOrAddComponent<SpriteRenderer>(wallGO);
        sr.sprite = squareSprite;
        sr.color = WallColor;
        sr.sortingOrder = -3;

        BoxCollider2D col = GetOrAddComponent<BoxCollider2D>(wallGO);
        col.isTrigger = false;
        col.size = Vector2.one;
    }

    // ================= 3. DỰNG CỬA, SPAWN POINT & VẬT PHẨM TEST =================

    private static Transform EnsureSpawnPoint(Transform roomParent, string spawnObjectName, Vector3 localPos)
    {
        // Đặt SpawnPoint lùi vào trong phòng cách cửa >= 1.8f (dùng 2.0f) để khi nhân vật bước vào phòng mới
        // không nằm đè lên BoxCollider2D Trigger của cửa quay ngược
        Transform existing = roomParent.Find(spawnObjectName);
        GameObject spawnGO = existing != null ? existing.gameObject : new GameObject(spawnObjectName);
        if (existing == null)
        {
            spawnGO.transform.SetParent(roomParent, false);
        }

        spawnGO.transform.localPosition = localPos;
        spawnGO.transform.localRotation = Quaternion.identity;
        spawnGO.transform.localScale = Vector3.one;
        return spawnGO.transform;
    }

    private static void EnsureDoor(Transform roomParent, DoorConfig cfg, Sprite squareSprite, TMP_FontAsset fontAsset)
    {
        Transform existing = roomParent.Find(cfg.doorName);
        GameObject doorGO = existing != null ? existing.gameObject : new GameObject(cfg.doorName);
        if (existing == null)
        {
            doorGO.transform.SetParent(roomParent, false);
        }

        doorGO.transform.localPosition = cfg.localPosition;
        doorGO.transform.localRotation = Quaternion.identity;
        doorGO.transform.localScale = Vector3.one;

        SpriteRenderer sr = GetOrAddComponent<SpriteRenderer>(doorGO);
        sr.sprite = squareSprite;
        sr.color = cfg.tintColor;
        sr.sortingOrder = 1;

        BoxCollider2D col = GetOrAddComponent<BoxCollider2D>(doorGO);
        col.isTrigger = true;
        col.size = new Vector2(1.5f, 2.0f);

        RoomDoor door = GetOrAddComponent<RoomDoor>(doorGO);
        SerializedObject doorSO = new SerializedObject(door);

        // Khớp 100% tên trường [SerializeField] trong RoomDoor.cs
        AssignString(doorSO, "targetRoomId", cfg.targetRoomId ?? string.Empty);
        AssignString(doorSO, "targetSpawnPointId", cfg.targetSpawnPointId ?? "Default");
        AssignBool(doorSO, "allowDirectClickOrTouch", true);
        AssignString(doorSO, "requiredSolvedPuzzleId", string.Empty);
        AssignString(doorSO, "requiredPuzzleState", cfg.requiredPuzzleState ?? string.Empty);
        AssignString(doorSO, "requiredItemId", cfg.requiredItemId ?? string.Empty);
        AssignString(doorSO, "unlockedStateKey", cfg.unlockedStateKey ?? string.Empty);
        AssignBool(doorSO, "consumeRequiredItem", cfg.consumeRequiredItem);
        AssignString(doorSO, "lockedHintMessage", string.IsNullOrEmpty(cfg.lockedHintMessage) ? "Cửa đang bị khóa." : cfg.lockedHintMessage);

        doorSO.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(door);

        // Biển tên TMP nhỏ phía trên cửa
        EnsureWorldTmpLabel(
            doorGO.transform,
            "DoorLabel",
            cfg.labelText,
            new Vector3(0f, 1.38f, 0f),
            new Vector2(4.6f, 1.0f),
            fontSize: 2.9f,
            color: LabelTextColor,
            fontAsset: fontAsset,
            sortingOrder: 5
        );
    }

    private static void EnsureDoorLabelIfExists(Transform roomParent, string doorName, string labelText, TMP_FontAsset fontAsset)
    {
        Transform existingDoor = roomParent.Find(doorName);
        if (existingDoor == null) return;

        EnsureWorldTmpLabel(
            existingDoor,
            "DoorLabel",
            labelText,
            new Vector3(0f, 1.38f, 0f),
            new Vector2(4.6f, 1.0f),
            fontSize: 2.9f,
            color: LabelTextColor,
            fontAsset: fontAsset,
            sortingOrder: 5
        );
    }

    private static void EnsureTestStorageKeyPickup(Transform sanhChinhTransform, ItemData storageKeyItem, Sprite squareSprite, TMP_FontAsset fontAsset)
    {
        const string pickupName = "Pickup_Ch1_ChiaKhoaKho";
        Transform existing = sanhChinhTransform.Find(pickupName);
        GameObject pickupGO = existing != null ? existing.gameObject : new GameObject(pickupName);
        if (existing == null)
        {
            pickupGO.transform.SetParent(sanhChinhTransform, false);
        }

        pickupGO.transform.localPosition = new Vector3(-2.0f, -2.2f, 0f);
        pickupGO.transform.localRotation = Quaternion.identity;
        pickupGO.transform.localScale = new Vector3(0.75f, 0.75f, 1f);

        SpriteRenderer sr = GetOrAddComponent<SpriteRenderer>(pickupGO);
        sr.sprite = squareSprite;
        sr.color = KeyPickupColor;
        sr.sortingOrder = 2;

        BoxCollider2D col = GetOrAddComponent<BoxCollider2D>(pickupGO);
        col.isTrigger = true;
        col.size = new Vector2(1.5f, 1.5f);

        WorldItemPickup pickup = GetOrAddComponent<WorldItemPickup>(pickupGO);
        SerializedObject pickupSO = new SerializedObject(pickup);
        AssignString(pickupSO, "worldObjectId", "ch1_world_chia_khoa_kho");
        AssignObjectReference(pickupSO, "itemData", storageKeyItem);
        AssignString(pickupSO, "requiredPuzzleId", string.Empty);
        AssignString(pickupSO, "requiredPuzzleState", string.Empty);
        pickupSO.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(pickup);

        EnsureWorldTmpLabel(
            pickupGO.transform,
            "PickupLabel",
            "Chìa khóa kho",
            new Vector3(0f, 1.25f, 0f),
            new Vector2(4.4f, 0.9f),
            fontSize: 3.1f,
            color: KeyPickupColor,
            fontAsset: fontAsset,
            sortingOrder: 5
        );
    }

    // ================= 4. ĐĂNG KÝ ROOMNODE.SPAWNPOINTS & ROOMTRANSITIONMANAGER =================

    /// <summary>
    /// Ghi mới hoàn toàn danh sách spawnPoints (List&lt;RoomSpawnPoint&gt;: spawnId + point) cho 4 phòng mới dựng lại.
    /// </summary>
    private static void ReplaceRoomNodeSpawnPoints(RoomNode roomNode, string roomId, (string spawnId, Transform point)[] entries)
    {
        SerializedObject nodeSO = new SerializedObject(roomNode);
        AssignString(nodeSO, "roomId", roomId);

        SerializedProperty spawnPointsProp = nodeSO.FindProperty("spawnPoints");
        if (spawnPointsProp == null || !spawnPointsProp.isArray)
        {
            Debug.LogError($"[Chapter1MapSetupGenerator] Không tìm thấy SerializedProperty 'spawnPoints' trên RoomNode '{roomNode.name}'.");
            nodeSO.ApplyModifiedPropertiesWithoutUndo();
            return;
        }

        spawnPointsProp.ClearArray();
        spawnPointsProp.arraySize = entries.Length;

        for (int i = 0; i < entries.Length; i++)
        {
            SerializedProperty elem = spawnPointsProp.GetArrayElementAtIndex(i);
            AssignRoomSpawnPointElement(elem, entries[i].spawnId, entries[i].point, roomNode.name);
        }

        nodeSO.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(roomNode);
    }

    /// <summary>
    /// Chỉ cập nhật hoặc bổ sung thêm RoomSpawnPoint mới cho Room_PhongNgu & Room_HanhLang,
    /// giữ nguyên 100% các SpawnPoint cũ (Default, From_HanhLang, From_PhongNgu...) để không hỏng luồng test cũ.
    /// </summary>
    private static void UpsertRoomNodeSpawnPoints(RoomNode roomNode, string roomId, (string spawnId, Transform point)[] entriesToUpsert)
    {
        SerializedObject nodeSO = new SerializedObject(roomNode);
        AssignString(nodeSO, "roomId", roomId);

        SerializedProperty spawnPointsProp = nodeSO.FindProperty("spawnPoints");
        if (spawnPointsProp == null || !spawnPointsProp.isArray)
        {
            Debug.LogError($"[Chapter1MapSetupGenerator] Không tìm thấy SerializedProperty 'spawnPoints' trên RoomNode '{roomNode.name}'.");
            nodeSO.ApplyModifiedPropertiesWithoutUndo();
            return;
        }

        for (int e = 0; e < entriesToUpsert.Length; e++)
        {
            string targetId = entriesToUpsert[e].spawnId;
            Transform targetPoint = entriesToUpsert[e].point;
            bool updated = false;

            for (int i = 0; i < spawnPointsProp.arraySize; i++)
            {
                SerializedProperty elem = spawnPointsProp.GetArrayElementAtIndex(i);
                SerializedProperty idProp = elem != null ? elem.FindPropertyRelative("spawnId") : null;
                if (idProp != null && string.Equals(idProp.stringValue, targetId, StringComparison.OrdinalIgnoreCase))
                {
                    AssignRoomSpawnPointElement(elem, targetId, targetPoint, roomNode.name);
                    updated = true;
                    break;
                }
            }

            if (!updated)
            {
                int index = spawnPointsProp.arraySize;
                spawnPointsProp.InsertArrayElementAtIndex(index);
                SerializedProperty elem = spawnPointsProp.GetArrayElementAtIndex(index);
                AssignRoomSpawnPointElement(elem, targetId, targetPoint, roomNode.name);
            }
        }

        nodeSO.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(roomNode);
    }

    private static void AssignRoomSpawnPointElement(SerializedProperty elementProp, string spawnId, Transform point, string roomName)
    {
        if (elementProp == null)
        {
            Debug.LogError($"[Chapter1MapSetupGenerator] Phần tử RoomSpawnPoint bị null trên '{roomName}'.");
            return;
        }

        // Khớp 100% tên trường public của class RoomSpawnPoint trong RoomNode.cs: spawnId & point
        SerializedProperty idProp = elementProp.FindPropertyRelative("spawnId");
        SerializedProperty pointProp = elementProp.FindPropertyRelative("point");

        if (idProp != null) idProp.stringValue = spawnId;
        else Debug.LogError($"[Chapter1MapSetupGenerator] Không tìm thấy trường 'spawnId' trong RoomSpawnPoint trên '{roomName}'.");

        if (pointProp != null) pointProp.objectReferenceValue = point;
        else Debug.LogError($"[Chapter1MapSetupGenerator] Không tìm thấy trường 'point' trong RoomSpawnPoint trên '{roomName}'.");
    }

    private static void RegisterRoomsInTransitionManager(RoomNode[] requiredRooms)
    {
        RoomTransitionManager manager = UnityEngine.Object.FindFirstObjectByType<RoomTransitionManager>(FindObjectsInactive.Include);
        if (manager == null)
        {
            Debug.LogError("[Chapter1MapSetupGenerator] Không tìm thấy RoomTransitionManager trong SampleScene. Hãy chạy generator RoomTransition trước.");
            return;
        }

        SerializedObject managerSO = new SerializedObject(manager);
        SerializedProperty roomsProp = managerSO.FindProperty("rooms");
        if (roomsProp == null || !roomsProp.isArray)
        {
            Debug.LogError("[Chapter1MapSetupGenerator] Không tìm thấy SerializedProperty 'rooms' trên RoomTransitionManager.");
            return;
        }

        List<RoomNode> merged = new List<RoomNode>();
        for (int i = 0; i < roomsProp.arraySize; i++)
        {
            SerializedProperty elem = roomsProp.GetArrayElementAtIndex(i);
            RoomNode existing = elem != null ? elem.objectReferenceValue as RoomNode : null;
            if (existing != null && !merged.Contains(existing))
            {
                merged.Add(existing);
            }
        }

        for (int i = 0; i < requiredRooms.Length; i++)
        {
            if (requiredRooms[i] != null && !merged.Contains(requiredRooms[i]))
            {
                merged.Add(requiredRooms[i]);
            }
        }

        roomsProp.arraySize = merged.Count;
        for (int i = 0; i < merged.Count; i++)
        {
            SerializedProperty elem = roomsProp.GetArrayElementAtIndex(i);
            if (elem != null)
            {
                elem.objectReferenceValue = merged[i];
            }
        }

        managerSO.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(manager);
    }

    // ================= HÀM TIỆN ÍCH CHUNG (CHỐNG LỖI EDIT MODE & UNITY NULL) =================

    /// <summary>
    /// Tạo nhãn TextMeshPro trong không gian 2D an toàn tuyệt đối trong Edit Mode:
    /// Khởi tạo sẵn RectTransform + MeshRenderer + TextMeshPro và chỉnh sortingOrder trực tiếp trên MeshRenderer
    /// (tránh lỗi NullReferenceException khi gọi tmp.sortingOrder trước lúc TextMeshPro.Awake() kịp cache m_renderer).
    /// </summary>
    private static void EnsureWorldTmpLabel(
        Transform parent,
        string labelObjectName,
        string textContent,
        Vector3 localPosition,
        Vector2 rectSize,
        float fontSize,
        Color color,
        TMP_FontAsset fontAsset,
        int sortingOrder)
    {
        Transform existing = parent.Find(labelObjectName);
        GameObject labelGO;
        if (existing != null)
        {
            labelGO = existing.gameObject;
        }
        else
        {
            labelGO = new GameObject(labelObjectName, typeof(RectTransform), typeof(MeshRenderer), typeof(TextMeshPro));
            labelGO.transform.SetParent(parent, false);
        }

        labelGO.transform.localPosition = localPosition;
        labelGO.transform.localRotation = Quaternion.identity;
        labelGO.transform.localScale = Vector3.one;

        TextMeshPro tmp = GetOrAddComponent<TextMeshPro>(labelGO);
        if (tmp != null)
        {
            if (fontAsset != null)
            {
                tmp.font = fontAsset;
            }

            tmp.text = textContent;
            tmp.fontSize = fontSize;
            tmp.fontStyle = FontStyles.Bold;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = color;
            tmp.textWrappingMode = TextWrappingModes.Normal;
        }

        // Gán sortingOrder trực tiếp lên MeshRenderer để tránh NullReferenceException trong Edit Mode
        MeshRenderer meshRenderer = labelGO.GetComponent<MeshRenderer>();
        if (meshRenderer != null)
        {
            meshRenderer.sortingOrder = sortingOrder;
        }

        RectTransform rect = labelGO.GetComponent<RectTransform>();
        if (rect != null)
        {
            rect.sizeDelta = rectSize;
        }
    }

    /// <summary>Helper GetComponent an toàn với UnityEngine.Object (không dùng toán tử ?? của C# trên Object Unity).</summary>
    private static T GetOrAddComponent<T>(GameObject target) where T : Component
    {
        T comp = target.GetComponent<T>();
        if (comp == null)
        {
            comp = target.AddComponent<T>();
        }

        return comp;
    }

    private static string ReadRoomIdOrDefault(RoomNode node, string fallbackId)
    {
        if (node == null) return fallbackId;

        SerializedObject so = new SerializedObject(node);
        SerializedProperty idProp = so.FindProperty("roomId");
        if (idProp != null && !string.IsNullOrWhiteSpace(idProp.stringValue))
        {
            return idProp.stringValue;
        }

        return fallbackId;
    }

    private static void ClearAllChildrenImmediate(Transform parent)
    {
        for (int i = parent.childCount - 1; i >= 0; i--)
        {
            Transform child = parent.GetChild(i);
            if (child != null)
            {
                UnityEngine.Object.DestroyImmediate(child.gameObject);
            }
        }
    }

    private static void DestroyNamedDirectChildIfExists(Transform parent, string childName)
    {
        Transform child = parent.Find(childName);
        if (child != null)
        {
            UnityEngine.Object.DestroyImmediate(child.gameObject);
        }
    }

    private static GameObject FindRootObjectByName(Scene scene, string objectName)
    {
        GameObject[] roots = scene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            if (roots[i] != null && string.Equals(roots[i].name, objectName, StringComparison.Ordinal))
            {
                return roots[i];
            }
        }

        return null;
    }

    private static Sprite LoadSquareSprite()
    {
        Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(BuiltinSquareV2Path);
        if (sprite != null) return sprite;

        sprite = AssetDatabase.LoadAssetAtPath<Sprite>(BuiltinSquareV1Path);
        if (sprite != null) return sprite;

        return AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Background.psd");
    }

    private static TMP_FontAsset FindProjectTMPFont(Scene activeScene)
    {
        if (activeScene.IsValid())
        {
            GameObject[] roots = activeScene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                TMP_Text[] texts = roots[i].GetComponentsInChildren<TMP_Text>(true);
                for (int j = 0; j < texts.Length; j++)
                {
                    if (texts[j] != null && texts[j].font != null)
                    {
                        return texts[j].font;
                    }
                }
            }
        }

        string[] guids = AssetDatabase.FindAssets("t:TMP_FontAsset", new[] { "Assets" });
        TMP_FontAsset fallbackAsset = null;
        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            TMP_FontAsset loaded = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
            if (loaded == null) continue;

            if (fallbackAsset == null) fallbackAsset = loaded;
            if (path.IndexOf("LiberationSans", StringComparison.OrdinalIgnoreCase) < 0)
            {
                return loaded;
            }
        }

        return fallbackAsset != null ? fallbackAsset : TMP_Settings.defaultFontAsset;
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

    private static void AssignString(SerializedObject so, string propName, string value)
    {
        SerializedProperty prop = so.FindProperty(propName);
        if (prop != null) prop.stringValue = value;
        else Debug.LogError($"[Chapter1MapSetupGenerator] Không tìm thấy SerializedProperty '{propName}' trên '{so.targetObject.GetType().Name}'.");
    }

    private static void AssignBool(SerializedObject so, string propName, bool value)
    {
        SerializedProperty prop = so.FindProperty(propName);
        if (prop != null) prop.boolValue = value;
        else Debug.LogError($"[Chapter1MapSetupGenerator] Không tìm thấy SerializedProperty '{propName}' trên '{so.targetObject.GetType().Name}'.");
    }

    private static void AssignObjectReference(SerializedObject so, string propName, UnityEngine.Object value)
    {
        SerializedProperty prop = so.FindProperty(propName);
        if (prop != null) prop.objectReferenceValue = value;
        else Debug.LogError($"[Chapter1MapSetupGenerator] Không tìm thấy SerializedProperty '{propName}' trên '{so.targetObject.GetType().Name}'.");
    }
}
