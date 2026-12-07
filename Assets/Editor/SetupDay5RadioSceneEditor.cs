#if UNITY_EDITOR
using System;
using System.IO;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Công cụ Unity Editor thiết lập trọn bộ ải Ban ngày Ngày 5 ("Khôi phục Radio & Chuẩn bị sơ tán")
/// và đồng bộ tài nguyên Video 1 (Cutscene_01_Flood.mp4) cho Scene hiện tại:
/// 1) Kiểm tra & copy Tools/VideoGen/Output/Cutscene_01_Flood.mp4 sang Assets/StreamingAssets/Cutscenes/ nếu thiếu hoặc cũ hơn.
/// 2) Đăng ký Ch1_PinRadio và Ch1_AngTenRadio vào InventoryManager.itemDatabase.
/// 3) Đặt Pickup_Ch1_PinRadio trong Room_PhongKho và Pickup_Ch1_AngTenRadio trong Room_PhongCoChu
///    (chỉ xuất hiện từ Day5_SoTan_Gameplay trở đi qua cờ Vuot_Qua_Ngay_4, chống hồi sinh qua worldObjectId).
/// 4) Đặt điểm tương tác Interact_RadioCu (RadioInteractable) trong Room_SanhChinh với BoxCollider2D phủ tới mặt sàn.
/// 5) Kiểm tra sự hiện diện của RadioTunerCanvas và CutsceneVideoManager / VideoCutsceneCanvas trên Scene (tự tạo nếu thiếu).
/// </summary>
public static class SetupDay5RadioSceneEditor
{
    private const string PinItemAssetPath = "Assets/Items/Chapter1/Ch1_PinRadio.asset";
    private const string AntennaItemAssetPath = "Assets/Items/Chapter1/Ch1_AngTenRadio.asset";
    private const string SourceVideoRelativePath = "Tools/VideoGen/Output/Cutscene_01_Flood.mp4";
    private const string DestVideoRelativePath = "Assets/StreamingAssets/Cutscenes/Cutscene_01_Flood.mp4";

    private const string PinPickupObjectName = "Pickup_Ch1_PinRadio";
    private const string PinWorldObjectId = "ch1_world_pin_radio";

    private const string AntennaPickupObjectName = "Pickup_Ch1_AngTenRadio";
    private const string AntennaWorldObjectId = "ch1_world_angten_radio";

    private const string RadioInteractObjectName = "Interact_RadioCu";
    private const string RequiredDay5Flag = "Vuot_Qua_Ngay_4";

    private static readonly Color PinPlaceholderColor = new Color(0.84f, 0.62f, 0.24f, 0.92f);
    private static readonly Color AntennaPlaceholderColor = new Color(0.76f, 0.44f, 0.24f, 0.92f);
    private static readonly Color RadioPlaceholderColor = new Color(0.32f, 0.22f, 0.14f, 0.95f);
    private static readonly Color WorldLabelColor = new Color(0.95f, 0.90f, 0.78f, 1f);

    [MenuItem("Tools/Vọng Nguyệt/Setup Day 5 Radio Scene")]
    public static void SetupDay5RadioScene()
    {
        Scene activeScene = EditorSceneManager.GetActiveScene();
        if (!activeScene.IsValid())
        {
            Debug.LogWarning("[SetupDay5RadioSceneEditor] Không có Scene hợp lệ nào đang mở.");
            return;
        }

        StringBuilder report = new StringBuilder();
        report.AppendLine($"[SetupDay5RadioSceneEditor] Kết quả thiết lập Ban ngày Ngày 5 trên Scene '{activeScene.name}':");

        // 1. Đảm bảo file Cutscene_01_Flood.mp4 mới nhất nằm trong Assets/StreamingAssets/Cutscenes/
        string videoSyncStatus = SyncFloodCutsceneVideo();
        report.AppendLine($"- Video Cutscene_01_Flood.mp4: {videoSyncStatus}");

        // 2. Nạp 2 ItemData mới & đăng ký vào InventoryManager.itemDatabase
        ItemData pinItem = AssetDatabase.LoadAssetAtPath<ItemData>(PinItemAssetPath);
        ItemData antennaItem = AssetDatabase.LoadAssetAtPath<ItemData>(AntennaItemAssetPath);
        if (pinItem == null || antennaItem == null)
        {
            Debug.LogError(
                $"[SetupDay5RadioSceneEditor] Thiếu ItemData ({PinItemAssetPath} hoặc {AntennaItemAssetPath}). " +
                "Hãy đảm bảo Bước 1 đã hoàn tất trước khi chạy menu này.");
            return;
        }

        int registeredCount = RegisterItemsInInventoryManager(activeScene, pinItem, antennaItem);
        report.AppendLine($"- InventoryManager.itemDatabase: đã kiểm tra/bổ sung {registeredCount} vật phẩm mới (Ch1_PinRadio, Ch1_AngTenRadio).");

        // 3. Tìm 3 phòng: Room_PhongKho, Room_PhongCoChu, Room_SanhChinh
        GameObject roomPhongKho = FindRoomObject(activeScene, "Room_PhongKho", "Ch1_PhongKho");
        GameObject roomPhongCoChu = FindRoomObject(activeScene, "Room_PhongCoChu", "Ch1_PhongCoChu");
        GameObject roomSanhChinh = FindRoomObject(activeScene, "Room_SanhChinh", "Ch1_SanhChinh");

        Sprite placeholderSprite = CreateOrLoadPlaceholderSprite();
        TMP_FontAsset fontAsset = FindProjectTMPFont(activeScene);

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Setup Day 5 Radio Scene");
        int undoGroup = Undo.GetCurrentGroup();

        // 4. Pickup Ch1_PinRadio bên trong Room_PhongKho
        if (roomPhongKho != null)
        {
            CreateOrUpdateDay5Pickup(
                roomPhongKho,
                PinPickupObjectName,
                PinWorldObjectId,
                pinItem,
                "Nhặt Pin đại dự phòng",
                "Pin đại dự phòng",
                localX: 2.8f,
                offsetAboveFloor: 0.75f,
                tintColor: PinPlaceholderColor,
                sprite: placeholderSprite,
                fontAsset: fontAsset
            );
            report.AppendLine($"- {roomPhongKho.name}/{PinPickupObjectName}: đã tạo/cập nhật (hiện khi {RequiredDay5Flag} = true, worldObjectId = {PinWorldObjectId}).");
        }
        else
        {
            report.AppendLine("- CẢNH BÁO: Không tìm thấy Room_PhongKho trên Scene.");
        }

        // 5. Pickup Ch1_AngTenRadio bên trong Room_PhongCoChu
        if (roomPhongCoChu != null)
        {
            CreateOrUpdateDay5Pickup(
                roomPhongCoChu,
                AntennaPickupObjectName,
                AntennaWorldObjectId,
                antennaItem,
                "Nhặt Đoạn ăng-ten đồng",
                "Đoạn ăng-ten đồng",
                localX: 0.0f,
                offsetAboveFloor: 0.75f,
                tintColor: AntennaPlaceholderColor,
                sprite: placeholderSprite,
                fontAsset: fontAsset
            );
            report.AppendLine($"- {roomPhongCoChu.name}/{AntennaPickupObjectName}: đã tạo/cập nhật (hiện khi {RequiredDay5Flag} = true, worldObjectId = {AntennaWorldObjectId}).");
        }
        else
        {
            report.AppendLine("- CẢNH BÁO: Không tìm thấy Room_PhongCoChu trên Scene.");
        }

        // 6. RadioInteractable bên trong Room_SanhChinh
        if (roomSanhChinh != null)
        {
            CreateOrUpdateRadioInteractable(
                roomSanhChinh,
                RadioInteractObjectName,
                localX: -2.2f,
                offsetAboveFloor: 0.95f,
                sprite: placeholderSprite,
                fontAsset: fontAsset
            );
            report.AppendLine($"- {roomSanhChinh.name}/{RadioInteractObjectName}: đã tạo/cập nhật RadioInteractable (BoxCollider2D chạm sàn).");
        }
        else
        {
            report.AppendLine("- CẢNH BÁO: Không tìm thấy Room_SanhChinh trên Scene.");
        }

        // 7. Kiểm tra RadioTunerCanvas & CutsceneVideoManager / VideoCutsceneCanvas trên Scene
        RadioTunerUIController radioTuner = FindComponentInScene<RadioTunerUIController>(activeScene);
        if (radioTuner == null)
        {
            SetupRadioTunerUIEditor.SetupRadioTunerUI();
            report.AppendLine("- RadioTunerCanvas: chưa có trên Scene -> đã tự động dựng mới bằng SetupRadioTunerUIEditor.");
        }
        else
        {
            report.AppendLine($"- RadioTunerCanvas: đã tồn tại sẵn ('{radioTuner.gameObject.name}').");
        }

        CutsceneVideoManager cutsceneVideoMgr = FindComponentInScene<CutsceneVideoManager>(activeScene);
        if (cutsceneVideoMgr == null)
        {
            SetupCutsceneVideoManagerEditor.SetupCutsceneVideoManager();
            report.AppendLine("- CutsceneVideoManager (CutsceneVideoCanvas): chưa có trên Scene -> đã tự động dựng mới bằng SetupCutsceneVideoManagerEditor.");
        }
        else
        {
            report.AppendLine($"- CutsceneVideoManager: đã tồn tại sẵn ('{cutsceneVideoMgr.gameObject.name}').");
        }

        GameObject legacyVideoCanvas = FindSceneObjectByName(activeScene, "VideoCutsceneCanvas");
        if (legacyVideoCanvas != null)
        {
            report.AppendLine($"- VideoCutsceneCanvas (cũ): hiện diện ('{legacyVideoCanvas.name}').");
        }

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(activeScene);

        Debug.Log(report.ToString());
    }

    private static string SyncFloodCutsceneVideo()
    {
        string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        string sourceFullPath = Path.Combine(projectRoot, SourceVideoRelativePath);
        string destFullPath = Path.Combine(projectRoot, DestVideoRelativePath);

        if (!File.Exists(sourceFullPath))
        {
            return File.Exists(destFullPath)
                ? "đã có sẵn trong StreamingAssets/Cutscenes/ (không tìm thấy file nguồn trong Tools/VideoGen/Output)."
                : "CẢNH BÁO — chưa tìm thấy file Cutscene_01_Flood.mp4 ở cả Tools/VideoGen/Output lẫn StreamingAssets/Cutscenes/.";
        }

        string destDir = Path.GetDirectoryName(destFullPath);
        if (!string.IsNullOrEmpty(destDir) && !Directory.Exists(destDir))
        {
            Directory.CreateDirectory(destDir);
        }

        bool needsCopy = !File.Exists(destFullPath)
                         || File.GetLastWriteTimeUtc(sourceFullPath) > File.GetLastWriteTimeUtc(destFullPath)
                         || new FileInfo(sourceFullPath).Length != new FileInfo(destFullPath).Length;

        if (needsCopy)
        {
            File.Copy(sourceFullPath, destFullPath, overwrite: true);
            AssetDatabase.Refresh();
            return "đã copy bản mới nhất vào Assets/StreamingAssets/Cutscenes/Cutscene_01_Flood.mp4.";
        }

        return "đã đồng bộ sẵn bản mới nhất tại Assets/StreamingAssets/Cutscenes/Cutscene_01_Flood.mp4.";
    }

    private static int RegisterItemsInInventoryManager(Scene activeScene, params ItemData[] items)
    {
        InventoryManager inv = FindComponentInScene<InventoryManager>(activeScene);
        if (inv == null)
        {
            Debug.LogWarning("[SetupDay5RadioSceneEditor] Không tìm thấy InventoryManager trong Scene để đăng ký itemDatabase.");
            return 0;
        }

        SerializedObject so = new SerializedObject(inv);
        SerializedProperty dbProp = so.FindProperty("itemDatabase");
        if (dbProp == null || !dbProp.isArray)
        {
            return 0;
        }

        int added = 0;
        for (int i = 0; i < items.Length; i++)
        {
            ItemData target = items[i];
            if (target == null) continue;

            bool exists = false;
            for (int j = 0; j < dbProp.arraySize; j++)
            {
                if (dbProp.GetArrayElementAtIndex(j).objectReferenceValue == target)
                {
                    exists = true;
                    break;
                }
            }

            if (!exists)
            {
                int idx = dbProp.arraySize;
                dbProp.InsertArrayElementAtIndex(idx);
                dbProp.GetArrayElementAtIndex(idx).objectReferenceValue = target;
                added++;
            }
        }

        if (added > 0)
        {
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(inv);
        }

        return added;
    }

    private static void CreateOrUpdateDay5Pickup(
        GameObject roomGO,
        string objectName,
        string worldObjectId,
        ItemData itemData,
        string promptLabel,
        string worldLabelText,
        float localX,
        float offsetAboveFloor,
        Color tintColor,
        Sprite sprite,
        TMP_FontAsset fontAsset)
    {
        GameObject go = FindOrCreateChildObject(roomGO.transform, objectName);
        float localFloorY = ResolveLocalFloorY(roomGO);
        go.transform.localPosition = new Vector3(localX, localFloorY + offsetAboveFloor, 0f);
        go.transform.localScale = new Vector3(0.75f, 0.75f, 1f);

        SpriteRenderer sr = GetOrAddComponentWithUndo<SpriteRenderer>(go);
        sr.sprite = itemData.icon != null ? itemData.icon : sprite;
        sr.color = itemData.icon != null ? Color.white : tintColor;
        sr.sortingOrder = 4;
        EditorUtility.SetDirty(sr);

        BoxCollider2D col = GetOrAddComponentWithUndo<BoxCollider2D>(go);
        col.isTrigger = true;
        ConfigureColliderToFloor(go.transform, col, localFloorY, widthWorld: 1.35f, topHeightAboveCenter: 0.7f);
        EditorUtility.SetDirty(col);

        WorldItemPickup pickup = GetOrAddComponentWithUndo<WorldItemPickup>(go);
        SerializedObject so = new SerializedObject(pickup);
        SetStringProperty(so, "worldObjectId", worldObjectId);
        SetObjectProperty(so, "itemData", itemData);
        SetStringProperty(so, "requiredPuzzleId", RequiredDay5Flag);
        SetStringProperty(so, "requiredPuzzleState", string.Empty);
        SetStringProperty(so, "customPromptLabel", promptLabel);
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(pickup);

        EnsureWorldLabel(go.transform, "ObjectLabel", worldLabelText, new Vector3(0f, 1.05f, 0f), fontAsset);
    }

    private static void CreateOrUpdateRadioInteractable(
        GameObject roomGO,
        string objectName,
        float localX,
        float offsetAboveFloor,
        Sprite sprite,
        TMP_FontAsset fontAsset)
    {
        GameObject go = FindOrCreateChildObject(roomGO.transform, objectName);
        float localFloorY = ResolveLocalFloorY(roomGO);
        go.transform.localPosition = new Vector3(localX, localFloorY + offsetAboveFloor, 0f);
        go.transform.localScale = new Vector3(1.1f, 0.85f, 1f);

        SpriteRenderer sr = GetOrAddComponentWithUndo<SpriteRenderer>(go);
        if (sr.sprite == null)
        {
            sr.sprite = sprite;
            sr.color = RadioPlaceholderColor;
        }
        sr.sortingOrder = 4;
        EditorUtility.SetDirty(sr);

        BoxCollider2D col = GetOrAddComponentWithUndo<BoxCollider2D>(go);
        col.isTrigger = true;
        ConfigureColliderToFloor(go.transform, col, localFloorY, widthWorld: 1.65f, topHeightAboveCenter: 0.85f);
        EditorUtility.SetDirty(col);

        RadioInteractable radio = GetOrAddComponentWithUndo<RadioInteractable>(go);
        SerializedObject so = new SerializedObject(radio);
        SetStringProperty(so, "promptLabel", "Kiểm tra Radio cũ");
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(radio);

        EnsureWorldLabel(go.transform, "ObjectLabel", "Radio cũ", new Vector3(0f, 1.15f, 0f), fontAsset);
    }

    private static void ConfigureColliderToFloor(
        Transform target,
        BoxCollider2D col,
        float localFloorY,
        float widthWorld,
        float topHeightAboveCenter)
    {
        float scaleX = Mathf.Max(0.05f, Mathf.Abs(target.localScale.x));
        float scaleY = Mathf.Max(0.05f, Mathf.Abs(target.localScale.y));

        float centerY = target.localPosition.y;
        float topY = centerY + topHeightAboveCenter;
        float bottomY = localFloorY - 0.3f;
        float totalHeight = Mathf.Max(1.0f, topY - bottomY);
        float midY = (topY + bottomY) * 0.5f;

        col.size = new Vector2(widthWorld / scaleX, totalHeight / scaleY);
        col.offset = new Vector2(0f, (midY - centerY) / scaleY);
    }

    private static float ResolveLocalFloorY(GameObject roomGO)
    {
        RoomNode node = roomGO.GetComponent<RoomNode>();
        if (node != null)
        {
            return node.GetWorldFloorY() - roomGO.transform.position.y;
        }

        return -3.6f;
    }

    private static void EnsureWorldLabel(Transform parent, string labelName, string text, Vector3 localPos, TMP_FontAsset fontAsset)
    {
        Transform existing = parent.Find(labelName);
        GameObject labelGO;
        if (existing != null)
        {
            labelGO = existing.gameObject;
        }
        else
        {
            labelGO = new GameObject(labelName);
            labelGO.transform.SetParent(parent, false);
            Undo.RegisterCreatedObjectUndo(labelGO, $"Create {labelName}");
        }

        labelGO.transform.localPosition = localPos;
        labelGO.transform.localScale = Vector3.one;

        TextMeshPro tmp = GetOrAddComponentWithUndo<TextMeshPro>(labelGO);
        if (fontAsset != null) tmp.font = fontAsset;
        tmp.text = text;
        tmp.fontSize = 2.8f;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = WorldLabelColor;
        tmp.sortingOrder = 6;
        RectTransform rt = labelGO.GetComponent<RectTransform>();
        if (rt != null)
        {
            rt.sizeDelta = new Vector2(4.4f, 0.9f);
        }
        EditorUtility.SetDirty(tmp);
    }

    private static GameObject FindOrCreateChildObject(Transform parent, string childName)
    {
        Transform existing = parent.Find(childName);
        if (existing != null)
        {
            return existing.gameObject;
        }

        GameObject created = new GameObject(childName);
        created.transform.SetParent(parent, false);
        Undo.RegisterCreatedObjectUndo(created, $"Create {childName}");
        return created;
    }

    private static GameObject FindRoomObject(Scene activeScene, string roomObjectName, string fallbackRoomId)
    {
        GameObject byName = FindSceneObjectByName(activeScene, roomObjectName);
        if (byName != null)
        {
            return byName;
        }

        RoomNode[] nodes = UnityEngine.Object.FindObjectsByType<RoomNode>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < nodes.Length; i++)
        {
            if (nodes[i] != null
                && nodes[i].gameObject.scene == activeScene
                && string.Equals(nodes[i].RoomId, fallbackRoomId, StringComparison.OrdinalIgnoreCase))
            {
                return nodes[i].gameObject;
            }
        }

        return null;
    }

    private static GameObject FindSceneObjectByName(Scene activeScene, string objectName)
    {
        GameObject[] roots = activeScene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            Transform found = FindTransformRecursive(roots[i].transform, objectName);
            if (found != null)
            {
                return found.gameObject;
            }
        }

        return null;
    }

    private static Transform FindTransformRecursive(Transform current, string targetName)
    {
        if (string.Equals(current.name, targetName, StringComparison.OrdinalIgnoreCase))
        {
            return current;
        }

        for (int i = 0; i < current.childCount; i++)
        {
            Transform childResult = FindTransformRecursive(current.GetChild(i), targetName);
            if (childResult != null)
            {
                return childResult;
            }
        }

        return null;
    }

    private static T FindComponentInScene<T>(Scene activeScene) where T : Component
    {
        T[] found = UnityEngine.Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < found.Length; i++)
        {
            if (found[i] != null && found[i].gameObject.scene == activeScene)
            {
                return found[i];
            }
        }

        return null;
    }

    private static TMP_FontAsset FindProjectTMPFont(Scene activeScene)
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

        return TMP_Settings.defaultFontAsset;
    }

    private static Sprite CreateOrLoadPlaceholderSprite()
    {
        Sprite builtin = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Background.psd");
        if (builtin != null)
        {
            return builtin;
        }

        return AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
    }

    private static T GetOrAddComponentWithUndo<T>(GameObject target) where T : Component
    {
        T comp = target.GetComponent<T>();
        return comp != null ? comp : Undo.AddComponent<T>(target);
    }

    private static void SetStringProperty(SerializedObject so, string propName, string value)
    {
        SerializedProperty prop = so.FindProperty(propName);
        if (prop != null) prop.stringValue = value;
    }

    private static void SetObjectProperty(SerializedObject so, string propName, UnityEngine.Object value)
    {
        SerializedProperty prop = so.FindProperty(propName);
        if (prop != null) prop.objectReferenceValue = value;
    }
}
#endif
