using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Công cụ Unity Editor lắp ráp hoàn chỉnh toàn bộ Greybox Chương 1 trên SampleScene.unity:
/// - Tạo 2 vật phẩm còn thiếu (Ch1_AnhBeGai, Ch1_NhatKyCoChu) và đăng ký vào InventoryManager.itemDatabase.
/// - Phân bổ đầy đủ các vật thể tương tác, puzzle, manh mối & nhân vật vào đúng 6 phòng biệt thự
///   với tọa độ gọn gàng không chồng lên cửa/SpawnPoint và gắn nhãn TMP an toàn Edit Mode.
/// - Bật autoStartStoryOnSceneLoad = true trên Chapter1Director và giữ chỉ 1 phòng Active lúc mở Scene.
/// </summary>
public static class Chapter1AssemblyGenerator
{
    private const string SampleScenePath = "Assets/Scenes/SampleScene.unity";
    private const string Chapter1ItemsFolder = "Assets/Items/Chapter1";

    private const string GirlPhotoAssetPath = "Assets/Items/Chapter1/Ch1_AnhBeGai.asset";
    private const string OwnerDiaryAssetPath = "Assets/Items/Chapter1/Ch1_NhatKyCoChu.asset";
    private const string NewspaperAssetPath = "Assets/Items/Chapter1/Ch1_MauBao_ChayXem.asset";

    private const string BuiltinSquareV2Path = "Packages/com.unity.2d.sprite/Editor/ObjectMenuCreation/DefaultAssets/Textures/v2/Square.png";
    private const string BuiltinSquareV1Path = "Packages/com.unity.2d.sprite/Editor/ObjectMenuCreation/DefaultAssets/Textures/Square.png";

    // Bảng màu Greybox phân biệt từng loại vật thể tương tác
    private static readonly Color NewspaperColor = new Color(0.88f, 0.80f, 0.56f, 0.96f);
    private static readonly Color DiaryColor = new Color(0.68f, 0.44f, 0.86f, 0.96f);
    private static readonly Color SafeKeypadColor = new Color(0.28f, 0.58f, 0.92f, 0.96f);
    private static readonly Color VanNguyetColor = new Color(0.92f, 0.56f, 0.68f, 0.96f);
    private static readonly Color BedColor = new Color(0.56f, 0.58f, 0.92f, 0.96f); // Xanh tím nhạt cho Giường ngủ
    private static readonly Color LabelColor = new Color(0.97f, 0.95f, 0.90f, 1.00f);

    [MenuItem("Vong Nguyet/Chapter 1/Assemble Full Chapter 1 Greybox (Rooms, Items & Triggers)")]
    public static void AssembleFullChapter1Greybox()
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
                Debug.LogError($"[Chapter1AssemblyGenerator] Không tìm thấy Scene '{SampleScenePath}'.");
                return;
            }

            activeScene = EditorSceneManager.OpenScene(SampleScenePath, OpenSceneMode.Single);
        }

        Sprite squareSprite = LoadSquareSprite();
        TMP_FontAsset fontAsset = FindProjectTMPFont(activeScene);

        // 1. Tạo 2 vật phẩm còn thiếu và đăng ký vào InventoryManager.itemDatabase (chống trùng lặp)
        ItemData girlPhotoItem = EnsureItemAsset(
            GirlPhotoAssetPath,
            itemId: "Ch1_AnhBeGai",
            displayName: "Ảnh bé gái kẹp tóc đỏ",
            description: "Bức ảnh cũ cất kỹ bên trong két sắt Phòng Cô Chủ.",
            inspectDescription: "Bức ảnh cũ chụp một bé gái đeo chiếc kẹp tóc màu đỏ đứng trước biệt thự.",
            fallbackIcon: squareSprite
        );

        ItemData ownerDiaryItem = EnsureItemAsset(
            OwnerDiaryAssetPath,
            itemId: "Ch1_NhatKyCoChu",
            displayName: "Nhật ký cô chủ",
            description: "Cuốn nhật ký bìa da sờn cũ tìm thấy trong Phòng Cô Chủ.",
            inspectDescription: "Cuốn nhật ký ghi lại biến cố thảm khốc từng xảy ra tại đồi Mộng Mơ.",
            fallbackIcon: squareSprite
        );

        ItemData newspaperItem = AssetDatabase.LoadAssetAtPath<ItemData>(NewspaperAssetPath);
        RegisterItemInInventoryManager(girlPhotoItem);
        RegisterItemInInventoryManager(ownerDiaryItem);
        if (newspaperItem != null) RegisterItemInInventoryManager(newspaperItem);

        // 2. Lấy tham chiếu 6 phòng đã dựng từ Chapter1MapSetupGenerator
        GameObject roomSanhChinh = FindRootObjectByName(activeScene, "Room_SanhChinh");
        GameObject roomPhongNgu = FindRootObjectByName(activeScene, "Room_PhongNgu");
        GameObject roomHanhLang = FindRootObjectByName(activeScene, "Room_HanhLang");
        GameObject roomPhongKho = FindRootObjectByName(activeScene, "Room_PhongKho");
        GameObject roomPhongCoChu = FindRootObjectByName(activeScene, "Room_PhongCoChu");
        GameObject roomPhongYTe = FindRootObjectByName(activeScene, "Room_PhongYTe");

        if (roomSanhChinh == null || roomPhongNgu == null || roomHanhLang == null
            || roomPhongKho == null || roomPhongCoChu == null || roomPhongYTe == null)
        {
            Debug.LogError(
                "[Chapter1AssemblyGenerator] Chưa đủ 6 phòng trong SampleScene! " +
                "Hãy chạy menu 'Vong Nguyet/Chapter 1/Generate 6-Room Mansion Greybox Map' trước rồi chạy lại lệnh này.");
            return;
        }

        StringBuilder report = new StringBuilder();
        report.AppendLine("[Chapter1AssemblyGenerator] Hoàn tất lắp ráp Greybox Chương 1 trên 6 phòng:");

        // ---------------- ROOM 1: Room_SanhChinh ----------------
        // Giữ nguyên Pickup_Ch1_ChiaKhoaKho; chuyển Pickup_ManhThu_Trai sang đây + gán Required Puzzle State = "Kham_Pha_Biet_Thu"
        GameObject manhThuTrai = FindSceneObjectByName(activeScene, "Pickup_ManhThu_Trai");
        if (manhThuTrai != null)
        {
            MoveAndConfigurePickup(
                manhThuTrai,
                roomSanhChinh.transform,
                localPosition: new Vector3(2.4f, -2.2f, 0f),
                requiredPuzzleState: "Kham_Pha_Biet_Thu",
                labelText: "Mảnh thư (Trái)",
                fontAsset: fontAsset
            );
        }
        report.AppendLine($"- Room_SanhChinh: Pickup_Ch1_ChiaKhoaKho + {(manhThuTrai != null ? "Pickup_ManhThu_Trai (đã chuyển, Kham_Pha_Biet_Thu)" : "chưa có Pickup_ManhThu_Trai")}");

        // ---------------- ROOM 2: Room_PhongKho ----------------
        // Chuyển Interact_HopCauChi sang Phòng Kho + tạo Interact_MauBao_ChayXem (ReadNewspaperInStorage)
        // Ẩn Pickup_MauBao_ChayXem cũ ở Room_PhongNgu để tránh trùng lặp manh mối
        GameObject hopCauChi = FindSceneObjectByName(activeScene, "Interact_HopCauChi");
        if (hopCauChi != null)
        {
            MoveObjectToRoom(hopCauChi, roomPhongKho.transform, new Vector3(-3.8f, 1.8f, 0f));
            EnsureWorldTmpLabel(hopCauChi.transform, "ObjectLabel", "Hộp cầu chì", new Vector3(0f, 1.25f, 0f), new Vector2(4.2f, 0.9f), 2.9f, LabelColor, fontAsset, 5);
        }

        EnsureStoryInteractableObject(
            roomPhongKho.transform,
            objectName: "Interact_MauBao_ChayXem",
            localPosition: new Vector3(-3.8f, -2.0f, 0f),
            tintColor: NewspaperColor,
            action: StoryInteractAction.ReadNewspaperInStorage,
            rewardItem: newspaperItem,
            labelText: "Mẩu báo cũ",
            squareSprite: squareSprite,
            fontAsset: fontAsset
        );

        GameObject oldNewspaperPickup = FindSceneObjectByName(activeScene, "Pickup_MauBao_ChayXem");
        if (oldNewspaperPickup != null)
        {
            oldNewspaperPickup.SetActive(false);
            EditorUtility.SetDirty(oldNewspaperPickup);
        }
        report.AppendLine($"- Room_PhongKho: {(hopCauChi != null ? "Interact_HopCauChi (đã chuyển)" : "chưa có Interact_HopCauChi")} + Interact_MauBao_ChayXem (ReadNewspaperInStorage){(oldNewspaperPickup != null ? " [đã ẩn Pickup_MauBao_ChayXem cũ]" : string.Empty)}");

        // ---------------- ROOM 3: Room_HanhLang ----------------
        // Chuyển Pickup_ManhThu_Phai sang đây + gán Required Puzzle State = "Kham_Pha_Biet_Thu"
        GameObject manhThuPhai = FindSceneObjectByName(activeScene, "Pickup_ManhThu_Phai");
        if (manhThuPhai != null)
        {
            MoveAndConfigurePickup(
                manhThuPhai,
                roomHanhLang.transform,
                localPosition: new Vector3(-3.2f, 2.2f, 0f),
                requiredPuzzleState: "Kham_Pha_Biet_Thu",
                labelText: "Mảnh thư (Phải)",
                fontAsset: fontAsset
            );
        }
        report.AppendLine($"- Room_HanhLang: {(manhThuPhai != null ? "Pickup_ManhThu_Phai (đã chuyển, Kham_Pha_Biet_Thu)" : "chưa có Pickup_ManhThu_Phai")}");

        // ---------------- ROOM 4: Room_PhongCoChu ----------------
        // Chuyển TuHoSo_Keypad (hoặc tạo mới Interact_KetSat_CoChu) + tạo Interact_NhatKy_CoChu (ReadOwnerDiary)
        GameObject keypadObj = FindSceneObjectByName(activeScene, "TuHoSo_Keypad")
                               ?? FindSceneObjectByName(activeScene, "Interact_KetSat_CoChu");
        if (keypadObj == null)
        {
            keypadObj = new GameObject("Interact_KetSat_CoChu");
            keypadObj.transform.SetParent(roomPhongCoChu.transform, false);
            SpriteRenderer sr = GetOrAddComponent<SpriteRenderer>(keypadObj);
            sr.sprite = squareSprite;
            sr.color = SafeKeypadColor;
            sr.sortingOrder = 1;
        }
        else
        {
            MoveObjectToRoom(keypadObj, roomPhongCoChu.transform, new Vector3(-3.6f, 1.8f, 0f));
        }

        keypadObj.transform.localPosition = new Vector3(-3.6f, 1.8f, 0f);
        BoxCollider2D keypadCol = GetOrAddComponent<BoxCollider2D>(keypadObj);
        keypadCol.isTrigger = true;
        keypadCol.size = new Vector2(1.5f, 1.5f);

        KeypadInteractable keypad = GetOrAddComponent<KeypadInteractable>(keypadObj);
        SerializedObject keypadSO = new SerializedObject(keypad);
        AssignString(keypadSO, "keypadTitle", "KÉT SẮT CÔ CHỦ");
        AssignObjectReference(keypadSO, "rewardItemOnSolved", girlPhotoItem);
        AssignBool(keypadSO, "notifyChapter1GirlPhotoOnSolved", true);
        keypadSO.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(keypad);

        EnsureWorldTmpLabel(keypadObj.transform, "ObjectLabel", "Két sắt cô chủ", new Vector3(0f, 1.25f, 0f), new Vector2(4.4f, 0.9f), 2.9f, LabelColor, fontAsset, 5);

        EnsureStoryInteractableObject(
            roomPhongCoChu.transform,
            objectName: "Interact_NhatKy_CoChu",
            localPosition: new Vector3(3.6f, 1.8f, 0f),
            tintColor: DiaryColor,
            action: StoryInteractAction.ReadOwnerDiary,
            rewardItem: ownerDiaryItem,
            labelText: "Nhật ký cô chủ",
            squareSprite: squareSprite,
            fontAsset: fontAsset
        );
        report.AppendLine($"- Room_PhongCoChu: {keypadObj.name} (reward = Ch1_AnhBeGai, notifyGirlPhoto = true) + Interact_NhatKy_CoChu (ReadOwnerDiary)");

        // ---------------- ROOM 5: Room_PhongYTe ----------------
        // Chuyển Interact_TuThuoc sang Phòng Y Tế
        GameObject tuThuoc = FindSceneObjectByName(activeScene, "Interact_TuThuoc");
        if (tuThuoc != null)
        {
            MoveObjectToRoom(tuThuoc, roomPhongYTe.transform, new Vector3(3.2f, 1.6f, 0f));
            EnsureWorldTmpLabel(tuThuoc.transform, "ObjectLabel", "Tủ thuốc", new Vector3(0f, 1.25f, 0f), new Vector2(4.0f, 0.9f), 2.9f, LabelColor, fontAsset, 5);
        }
        report.AppendLine($"- Room_PhongYTe: {(tuThuoc != null ? "Interact_TuThuoc (đã chuyển)" : "chưa có Interact_TuThuoc")}");

        // ---------------- ROOM 6: Room_PhongNgu ----------------
        // Tạo Interact_VanNguyet_Sot (DeliverFeverMedicine) và Interact_GiuongNgu (SleepInBedroomNight1) không đè cửa/puzzle
        EnsureStoryInteractableObject(
            roomPhongNgu.transform,
            objectName: "Interact_VanNguyet_Sot",
            localPosition: new Vector3(0f, 2.2f, 0f),
            tintColor: VanNguyetColor,
            action: StoryInteractAction.DeliverFeverMedicine,
            rewardItem: null,
            labelText: "Vân Nguyệt",
            squareSprite: squareSprite,
            fontAsset: fontAsset
        );

        EnsureStoryInteractableObject(
            roomPhongNgu.transform,
            objectName: "Interact_GiuongNgu",
            localPosition: new Vector3(-2.5f, 1.8f, 0f),
            tintColor: BedColor,
            action: StoryInteractAction.SleepInBedroomNight1,
            rewardItem: null,
            labelText: "Giường ngủ",
            squareSprite: squareSprite,
            fontAsset: fontAsset
        );
        report.AppendLine("- Room_PhongNgu: Interact_VanNguyet_Sot (DeliverFeverMedicine, 'Vân Nguyệt') + Interact_GiuongNgu (SleepInBedroomNight1, 'Giường ngủ')");

        // 3. Bật autoStartStoryOnSceneLoad = true trên Chapter1Director
        Chapter1Director director = UnityEngine.Object.FindFirstObjectByType<Chapter1Director>(FindObjectsInactive.Include);
        if (director != null)
        {
            SerializedObject directorSO = new SerializedObject(director);
            AssignBool(directorSO, "autoStartStoryOnSceneLoad", true);
            directorSO.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(director);
            report.AppendLine("- Chapter1Director: đã bật autoStartStoryOnSceneLoad = true.");
        }
        else
        {
            Debug.LogWarning("[Chapter1AssemblyGenerator] Không tìm thấy Chapter1Director trong SampleScene.");
        }

        // 4. Đảm bảo lúc khởi động chỉ có đúng 1 phòng Active (giữ Room_PhongNgu khớp initialRoomId của RoomTransitionManager)
        roomPhongNgu.SetActive(true);
        roomSanhChinh.SetActive(false);
        roomHanhLang.SetActive(false);
        roomPhongKho.SetActive(false);
        roomPhongCoChu.SetActive(false);
        roomPhongYTe.SetActive(false);

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());

        report.Append("- Hãy bấm Ctrl+S để lưu SampleScene.unity.");
        Debug.Log(report.ToString());
    }

    // ================= TẠO VẬT PHẨM & ĐĂNG KÝ INVENTORY =================

    private static ItemData EnsureItemAsset(
        string assetPath,
        string itemId,
        string displayName,
        string description,
        string inspectDescription,
        Sprite fallbackIcon)
    {
        EnsureFolderExists("Assets/Items");
        EnsureFolderExists(Chapter1ItemsFolder);

        ItemData item = AssetDatabase.LoadAssetAtPath<ItemData>(assetPath);
        if (item == null)
        {
            item = ScriptableObject.CreateInstance<ItemData>();
            AssetDatabase.CreateAsset(item, assetPath);
        }

        SerializedObject itemSO = new SerializedObject(item);
        AssignString(itemSO, "itemId", itemId);
        // Trường tên hiển thị chính xác trong ItemData.cs là displayName
        AssignString(itemSO, "displayName", displayName);
        AssignString(itemSO, "description", description);
        AssignBool(itemSO, "isStackable", false);
        AssignBool(itemSO, "isInspectable", true);
        AssignString(itemSO, "inspectDescription", inspectDescription);

        SerializedProperty categoryProp = itemSO.FindProperty("category");
        if (categoryProp != null) categoryProp.enumValueIndex = (int)ItemCategory.KeyItem;

        SerializedProperty iconProp = itemSO.FindProperty("icon");
        if (iconProp != null && iconProp.objectReferenceValue == null && fallbackIcon != null)
        {
            iconProp.objectReferenceValue = fallbackIcon;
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
            Debug.LogWarning($"[Chapter1AssemblyGenerator] Không tìm thấy InventoryManager để đăng ký '{item.itemId}'.");
            return;
        }

        SerializedObject managerSO = new SerializedObject(manager);
        SerializedProperty dbProp = managerSO.FindProperty("itemDatabase");
        if (dbProp == null || !dbProp.isArray)
        {
            Debug.LogError("[Chapter1AssemblyGenerator] Không tìm thấy SerializedProperty 'itemDatabase' trên InventoryManager.");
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

        int index = dbProp.arraySize;
        dbProp.InsertArrayElementAtIndex(index);
        SerializedProperty newElem = dbProp.GetArrayElementAtIndex(index);
        if (newElem != null) newElem.objectReferenceValue = item;

        managerSO.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(manager);
    }

    // ================= TẠO / DI CHUYỂN VẬT THỂ TƯƠNG TÁC =================

    private static void MoveObjectToRoom(GameObject obj, Transform targetRoom, Vector3 localPos)
    {
        obj.transform.SetParent(targetRoom, false);
        obj.transform.localPosition = localPos;
        obj.transform.localRotation = Quaternion.identity;
        obj.SetActive(true);
        EditorUtility.SetDirty(obj);
    }

    private static void MoveAndConfigurePickup(
        GameObject pickupObj,
        Transform targetRoom,
        Vector3 localPosition,
        string requiredPuzzleState,
        string labelText,
        TMP_FontAsset fontAsset)
    {
        MoveObjectToRoom(pickupObj, targetRoom, localPosition);

        BoxCollider2D col = GetOrAddComponent<BoxCollider2D>(pickupObj);
        col.isTrigger = true;
        col.size = new Vector2(1.5f, 1.5f);

        WorldItemPickup pickup = pickupObj.GetComponent<WorldItemPickup>();
        if (pickup != null)
        {
            SerializedObject pickupSO = new SerializedObject(pickup);
            AssignString(pickupSO, "requiredPuzzleId", string.Empty);
            AssignString(pickupSO, "requiredPuzzleState", requiredPuzzleState);
            pickupSO.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(pickup);
        }

        EnsureWorldTmpLabel(pickupObj.transform, "ObjectLabel", labelText, new Vector3(0f, 1.25f, 0f), new Vector2(4.4f, 0.9f), 2.9f, LabelColor, fontAsset, 5);
    }

    private static void EnsureStoryInteractableObject(
        Transform roomParent,
        string objectName,
        Vector3 localPosition,
        Color tintColor,
        StoryInteractAction action,
        ItemData rewardItem,
        string labelText,
        Sprite squareSprite,
        TMP_FontAsset fontAsset)
    {
        Transform existing = roomParent.Find(objectName);
        GameObject obj = existing != null ? existing.gameObject : new GameObject(objectName);
        if (existing == null)
        {
            obj.transform.SetParent(roomParent, false);
        }

        obj.transform.localPosition = localPosition;
        obj.transform.localRotation = Quaternion.identity;
        obj.transform.localScale = Vector3.one;
        obj.SetActive(true);

        SpriteRenderer sr = GetOrAddComponent<SpriteRenderer>(obj);
        sr.sprite = squareSprite;
        sr.color = tintColor;
        sr.sortingOrder = 1;

        BoxCollider2D col = GetOrAddComponent<BoxCollider2D>(obj);
        col.isTrigger = true;
        col.size = new Vector2(1.5f, 1.5f);

        Chapter1StoryInteractable interactable = GetOrAddComponent<Chapter1StoryInteractable>(obj);
        SerializedObject so = new SerializedObject(interactable);

        SerializedProperty actionProp = so.FindProperty("storyAction");
        if (actionProp != null) actionProp.enumValueIndex = (int)action;
        else Debug.LogError("[Chapter1AssemblyGenerator] Không tìm thấy SerializedProperty 'storyAction' trên Chapter1StoryInteractable.");

        AssignObjectReference(so, "rewardItem", rewardItem);
        AssignBool(so, "allowDirectClickOrTouch", true);
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(interactable);

        EnsureWorldTmpLabel(obj.transform, "ObjectLabel", labelText, new Vector3(0f, 1.25f, 0f), new Vector2(4.4f, 0.9f), 2.9f, LabelColor, fontAsset, 5);
    }

    // ================= HÀM TIỆN ÍCH CHUNG (AN TOÀN EDIT MODE) =================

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
            if (fontAsset != null) tmp.font = fontAsset;
            tmp.text = textContent;
            tmp.fontSize = fontSize;
            tmp.fontStyle = FontStyles.Bold;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = color;
            tmp.textWrappingMode = TextWrappingModes.Normal;
        }

        // Gán sortingOrder trực tiếp trên MeshRenderer để tránh NullReferenceException trong Edit Mode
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

    private static T GetOrAddComponent<T>(GameObject target) where T : Component
    {
        T comp = target.GetComponent<T>();
        if (comp == null) comp = target.AddComponent<T>();
        return comp;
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

    private static GameObject FindSceneObjectByName(Scene scene, string objectName)
    {
        GameObject[] roots = scene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            Transform[] all = roots[i].GetComponentsInChildren<Transform>(true);
            for (int j = 0; j < all.Length; j++)
            {
                if (string.Equals(all[j].name, objectName, StringComparison.Ordinal))
                {
                    return all[j].gameObject;
                }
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
        else Debug.LogError($"[Chapter1AssemblyGenerator] Không tìm thấy SerializedProperty '{propName}' trên '{so.targetObject.GetType().Name}'.");
    }

    private static void AssignBool(SerializedObject so, string propName, bool value)
    {
        SerializedProperty prop = so.FindProperty(propName);
        if (prop != null) prop.boolValue = value;
        else Debug.LogError($"[Chapter1AssemblyGenerator] Không tìm thấy SerializedProperty '{propName}' trên '{so.targetObject.GetType().Name}'.");
    }

    private static void AssignObjectReference(SerializedObject so, string propName, UnityEngine.Object value)
    {
        SerializedProperty prop = so.FindProperty(propName);
        if (prop != null) prop.objectReferenceValue = value;
        else Debug.LogError($"[Chapter1AssemblyGenerator] Không tìm thấy SerializedProperty '{propName}' trên '{so.targetObject.GetType().Name}'.");
    }
}
