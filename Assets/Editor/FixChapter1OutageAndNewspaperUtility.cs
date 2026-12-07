#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// Công cụ Unity Editor kiểm tra & đồng bộ nhanh hệ thống ánh sáng cúp điện Đêm 1 và chuẩn hóa mẩu báo cháy xém
/// về 1 nguồn chân lý duy nhất trong SampleScene:
/// 1) Nối đầy đủ tham chiếu Global Light 2D, PlayerFlashlightController và PowerOutageLightingController.
/// 2) Kiểm tra & sửa Room_PhongKho/Interact_MauBao_ChayXem (gắn đúng rewardItem Ch1_MauBao_ChayXem,
///    storyAction = ReadNewspaperInStorage, kéo BoxCollider2D chạm sàn floorLocalY = -3.9f).
/// 3) Xóa sạch (qua Undo.DestroyObjectImmediate) object thừa Room_PhongNgu/Pickup_MauBao_ChayXem
///    và 2 object cũ đang inactive trùng tên trong Room_PhongNgu (Door_ToHanhLang, Spawn_FromHanhLang).
/// </summary>
public static class FixChapter1OutageAndNewspaperUtility
{
    private const string StorageRoomName = "Room_PhongKho";
    private const string StorageRoomId = "Ch1_PhongKho";
    private const string StorageNewspaperName = "Interact_MauBao_ChayXem";
    private const string NewspaperItemAssetPath = "Assets/Items/Chapter1/Ch1_MauBao_ChayXem.asset";

    private const string BedroomRoomName = "Room_PhongNgu";
    private const string BedroomRoomId = "Ch1_PhongNgu";
    private const string LegacyBedroomNewspaperName = "Pickup_MauBao_ChayXem";
    private const string LegacyInactiveDoorName = "Door_ToHanhLang";
    private const string LegacyInactiveSpawnName = "Spawn_FromHanhLang";

    private const string FlashlightRigName = "FlashlightRig";
    private const string FlashlightBeamName = "FlashlightBeam";
    private const string FlashlightHaloName = "FlashlightHalo";

    // Độ cao mặt sàn chuẩn nền cắt ngang 2D (Side-Scrolling Cutaway)
    private const float CutawayFloorLocalY = -3.9f;
    private const float FloorColliderMargin = 0.3f;
    private const float MinPreservedWidth = 0.2f;
    private const float DefaultColliderSize = 1.5f;
    private const float MinSpriteBaseHeight = 1.0f;

    [MenuItem("Vong Nguyet/Chapter 1/Fix Outage Lighting & Newspaper Pickup", false, 20)]
    public static void FixOutageLightingAndNewspaperPickup()
    {
        Scene activeScene = EditorSceneManager.GetActiveScene();
        if (!activeScene.IsValid())
        {
            Debug.LogWarning("[FixChapter1OutageAndNewspaperUtility] Không có Scene hợp lệ nào đang mở.");
            return;
        }

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Fix Outage Lighting & Newspaper Single Source of Truth");
        int undoGroup = Undo.GetCurrentGroup();

        StringBuilder report = new StringBuilder(1024);
        report.AppendLine($"[FixChapter1OutageAndNewspaperUtility] Kết quả kiểm tra & đồng bộ trên Scene '{activeScene.name}':");

        // 1. Nối đầy đủ tham chiếu Global Light 2D, PlayerFlashlightController và PowerOutageLightingController
        bool lightingFixed = FixLightingReferences(activeScene, report);

        // 2. Chuẩn hóa nguồn chân lý duy nhất tại Room_PhongKho/Interact_MauBao_ChayXem (BoxCollider2D chạm sàn -3.9f)
        bool storageNewspaperFixed = FixNewspaperInteractableInStorage(activeScene, report);

        // 3. Dọn sạch object thừa Pickup_MauBao_ChayXem & 2 object cũ đang tắt trùng tên trong Room_PhongNgu
        bool bedroomCleaned = CleanupRedundantObjectsInBedroom(activeScene, report);

        Undo.CollapseUndoOperations(undoGroup);

        if (lightingFixed || storageNewspaperFixed || bedroomCleaned)
        {
            EditorSceneManager.MarkSceneDirty(activeScene);
        }

        report.Append("=> Hãy bấm Ctrl + S để lưu Scene!");
        Debug.Log(report.ToString());
    }

    // ================= 1. ĐỒNG BỘ THAM CHIẾU ÁNH SÁNG & ĐÈN PIN =================

    private static bool FixLightingReferences(Scene activeScene, StringBuilder report)
    {
        Light2D globalLight = FindGlobalLightInScene(activeScene);
        PlayerController player = FindPlayerInScene(activeScene);

        PlayerFlashlightController flashlight = null;
        if (player != null)
        {
            flashlight = player.GetComponent<PlayerFlashlightController>();
            if (flashlight == null)
            {
                flashlight = Undo.AddComponent<PlayerFlashlightController>(player.gameObject);
            }

            // Nối lại đủ flashlightRig, beamLight, haloLight và characterSpriteRenderer trên MainCharacter
            Transform rigTr = player.transform.Find(FlashlightRigName);
            Light2D beamLight = rigTr != null ? rigTr.Find(FlashlightBeamName)?.GetComponent<Light2D>() : null;
            Light2D haloLight = rigTr != null ? rigTr.Find(FlashlightHaloName)?.GetComponent<Light2D>() : null;
            SpriteRenderer playerSR = player.GetComponent<SpriteRenderer>();
            if (playerSR == null)
            {
                playerSR = player.GetComponentInChildren<SpriteRenderer>(true);
            }

            Undo.RecordObject(flashlight, "Sync PlayerFlashlightController References");
            SerializedObject flashSO = new SerializedObject(flashlight);
            flashSO.Update();
            if (rigTr != null) AssignObjectRef(flashSO, "flashlightRig", rigTr.gameObject);
            if (beamLight != null) AssignObjectRef(flashSO, "beamLight", beamLight);
            if (haloLight != null) AssignObjectRef(flashSO, "haloLight", haloLight);
            if (playerSR != null) AssignObjectRef(flashSO, "characterSpriteRenderer", playerSR);
            flashSO.ApplyModifiedProperties();
            EditorUtility.SetDirty(flashlight);
        }

        // Tìm hoặc gắn PowerOutageLightingController (ưu tiên gắn cùng Chapter1Director)
        PowerOutageLightingController outageCtrl = FindOrCreateOutageLightingController(activeScene);
        if (outageCtrl != null)
        {
            Undo.RecordObject(outageCtrl, "Sync PowerOutageLightingController References");
            SerializedObject outageSO = new SerializedObject(outageCtrl);
            outageSO.Update();
            AssignObjectRef(outageSO, "globalLight2D", globalLight);
            AssignObjectRef(outageSO, "playerFlashlight", flashlight);
            outageSO.ApplyModifiedProperties();
            EditorUtility.SetDirty(outageCtrl);
        }

        report.AppendLine(
            $"- Ánh sáng & Đèn pin: GlobalLight2D={(globalLight != null ? globalLight.name : "THIẾU")}, " +
            $"PlayerFlashlight={(flashlight != null ? flashlight.name : "THIẾU")}, " +
            $"PowerOutageLightingController={(outageCtrl != null ? outageCtrl.gameObject.name : "THIẾU")}."
        );

        return outageCtrl != null || flashlight != null;
    }

    // ================= 2. CHUẨN HÓA MẨU BÁO DUY NHẤT TẠI ROOM_PHONGKHO =================

    private static bool FixNewspaperInteractableInStorage(Scene activeScene, StringBuilder report)
    {
        RoomNode storageRoom = FindRoom(activeScene, StorageRoomName, StorageRoomId);
        if (storageRoom == null)
        {
            report.AppendLine($"- {StorageRoomName}/{StorageNewspaperName}: Không tìm thấy '{StorageRoomName}' trong Scene.");
            return false;
        }

        Transform newspaperTr = FindDescendantByName(storageRoom.transform, StorageNewspaperName);
        if (newspaperTr == null)
        {
            report.AppendLine($"- {StorageRoomName}/{StorageNewspaperName}: Không tìm thấy '{StorageNewspaperName}' trong '{storageRoom.name}'.");
            return false;
        }

        GameObject newspaperGO = newspaperTr.gameObject;
        StringBuilder details = new StringBuilder();

        // 2a. Đảm bảo object bật sẵn trong Edit Mode để Chapter1StoryInteractable lắng nghe tương tác khi vào Phòng Kho
        if (!newspaperGO.activeSelf)
        {
            Undo.RecordObject(newspaperGO, "Activate Interact_MauBao_ChayXem");
            newspaperGO.SetActive(true);
            EditorUtility.SetDirty(newspaperGO);
            details.Append("đã bật lại activeSelf; ");
        }

        // 2b. Đảm bảo gắn đúng Chapter1StoryInteractable + storyAction = ReadNewspaperInStorage + rewardItem = Ch1_MauBao_ChayXem
        Chapter1StoryInteractable storyInteractable = newspaperGO.GetComponent<Chapter1StoryInteractable>();
        if (storyInteractable == null)
        {
            storyInteractable = Undo.AddComponent<Chapter1StoryInteractable>(newspaperGO);
            details.Append("đã gắn mới Chapter1StoryInteractable; ");
        }

        ItemData newspaperItem = AssetDatabase.LoadAssetAtPath<ItemData>(NewspaperItemAssetPath);
        Undo.RecordObject(storyInteractable, "Configure Interact_MauBao_ChayXem");
        SerializedObject storySO = new SerializedObject(storyInteractable);
        storySO.Update();

        SerializedProperty actionProp = storySO.FindProperty("storyAction");
        if (actionProp != null)
        {
            actionProp.enumValueIndex = (int)StoryInteractAction.ReadNewspaperInStorage;
        }

        SerializedProperty rewardProp = storySO.FindProperty("rewardItem");
        if (rewardProp != null && newspaperItem != null)
        {
            rewardProp.objectReferenceValue = newspaperItem;
        }

        storySO.ApplyModifiedProperties();
        EditorUtility.SetDirty(storyInteractable);
        details.Append($"storyAction=ReadNewspaperInStorage, rewardItem={(newspaperItem != null ? newspaperItem.itemId : "fallback ID")}; ");

        // 2c. Reset gọn và kéo mép dưới BoxCollider2D chạm tới sàn floorLocalY = -3.9f (thêm lề 0.3f)
        BoxCollider2D col = newspaperGO.GetComponent<BoxCollider2D>();
        if (col == null)
        {
            col = Undo.AddComponent<BoxCollider2D>(newspaperGO);
        }

        SpriteRenderer sr = newspaperGO.GetComponent<SpriteRenderer>();
        float signedScaleY = newspaperTr.lossyScale.y;
        float absScaleY = Mathf.Abs(signedScaleY);
        if (absScaleY >= 0.0001f)
        {
            Undo.RecordObject(col, "Extend Interact_MauBao_ChayXem BoxCollider2D to Cutaway Floor");
            col.enabled = true;
            col.isTrigger = true;

            float preservedWidth = col.size.x < MinPreservedWidth ? DefaultColliderSize : col.size.x;
            float baseHeight = (sr != null && sr.sprite != null)
                ? Mathf.Max(MinSpriteBaseHeight, sr.sprite.bounds.size.y)
                : DefaultColliderSize;

            col.offset = Vector2.zero;
            col.size = new Vector2(preservedWidth, baseHeight);

            // Lấy sàn thấp hơn giữa room.floorLocalY và chuẩn cắt ngang -3.9f để chắc chắn chạm chân nhân vật
            float effectiveFloorLocalY = Mathf.Min(storageRoom.floorLocalY, CutawayFloorLocalY);
            float targetBottomWorldY = storageRoom.transform.position.y + effectiveFloorLocalY - FloorColliderMargin;
            float topWorldY = newspaperTr.position.y + (baseHeight * 0.5f) * absScaleY;
            float currentBottomWorldY = newspaperTr.position.y - (baseHeight * 0.5f) * absScaleY;

            if (currentBottomWorldY > targetBottomWorldY)
            {
                float newWorldHeight = topWorldY - targetBottomWorldY;
                float newCenterWorldY = (topWorldY + targetBottomWorldY) * 0.5f;
                col.size = new Vector2(preservedWidth, newWorldHeight / absScaleY);
                col.offset = new Vector2(0f, (newCenterWorldY - newspaperTr.position.y) / signedScaleY);
            }

            EditorUtility.SetDirty(col);
            details.Append($"BoxCollider2D đã kéo chạm sàn floorLocalY={effectiveFloorLocalY:0.0}f (isTrigger=true).");
        }

        report.AppendLine($"- {storageRoom.name}/{StorageNewspaperName}: {details}");
        return true;
    }

    // ================= 3. DỌN OBJECT THỪA & OBJECT CŨ INACTIVE TRONG ROOM_PHONGNGU =================

    private static bool CleanupRedundantObjectsInBedroom(Scene activeScene, StringBuilder report)
    {
        RoomNode bedroom = FindRoom(activeScene, BedroomRoomName, BedroomRoomId);
        if (bedroom == null)
        {
            report.AppendLine($"- Dọn dẹp {BedroomRoomName}: Không tìm thấy '{BedroomRoomName}' trong Scene.");
            return false;
        }

        // Thu thập các Transform đang được đăng ký hợp lệ trong RoomNode.SpawnPoints để tuyệt đối không xóa nhầm
        HashSet<Transform> referencedSpawns = new HashSet<Transform>();
        if (bedroom.SpawnPoints != null)
        {
            for (int i = 0; i < bedroom.SpawnPoints.Count; i++)
            {
                if (bedroom.SpawnPoints[i] != null && bedroom.SpawnPoints[i].point != null)
                {
                    referencedSpawns.Add(bedroom.SpawnPoints[i].point);
                }
            }
        }

        // Duyệt danh sách con trước rồi mới xóa để tránh thay đổi tập hợp khi đang lặp
        List<GameObject> toDestroy = new List<GameObject>();
        List<string> destroyedLabels = new List<string>();
        Transform[] descendants = bedroom.GetComponentsInChildren<Transform>(true);

        for (int i = 0; i < descendants.Length; i++)
        {
            Transform tr = descendants[i];
            if (tr == null || tr == bedroom.transform) continue;

            GameObject go = tr.gameObject;

            // 3a. Xóa object thừa Pickup_MauBao_ChayXem trong Phòng Ngủ (đã gộp về Room_PhongKho/Interact_MauBao_ChayXem)
            if (string.Equals(go.name, LegacyBedroomNewspaperName, StringComparison.OrdinalIgnoreCase))
            {
                toDestroy.Add(go);
                destroyedLabels.Add(go.name);
                continue;
            }

            // 3b. Xóa cửa cũ Door_ToHanhLang đang bị tắt (inactive)
            if (string.Equals(go.name, LegacyInactiveDoorName, StringComparison.OrdinalIgnoreCase) && !go.activeSelf)
            {
                toDestroy.Add(go);
                destroyedLabels.Add($"{go.name} (inactive)");
                continue;
            }

            // 3c. Xóa điểm spawn cũ Spawn_FromHanhLang đang bị tắt (inactive) và không được RoomNode tham chiếu
            if (string.Equals(go.name, LegacyInactiveSpawnName, StringComparison.OrdinalIgnoreCase)
                && !go.activeSelf
                && !referencedSpawns.Contains(tr))
            {
                toDestroy.Add(go);
                destroyedLabels.Add($"{go.name} (inactive)");
            }
        }

        for (int i = 0; i < toDestroy.Count; i++)
        {
            if (toDestroy[i] != null)
            {
                Undo.DestroyObjectImmediate(toDestroy[i]);
            }
        }

        if (destroyedLabels.Count > 0)
        {
            report.AppendLine($"- Dọn dẹp {bedroom.name}: Đã xóa {destroyedLabels.Count} object thừa ({string.Join(", ", destroyedLabels)}).");
            return true;
        }

        report.AppendLine($"- Dọn dẹp {bedroom.name}: Đã sạch sẽ (không còn Pickup_MauBao_ChayXem hay Door_ToHanhLang / Spawn_FromHanhLang inactive).");
        return false;
    }

    // ================= HÀM TÌM KIẾM NỘI BỘ =================

    private static Light2D FindGlobalLightInScene(Scene activeScene)
    {
        Light2D[] lights = UnityEngine.Object.FindObjectsByType<Light2D>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < lights.Length; i++)
        {
            if (lights[i] != null && lights[i].gameObject.scene == activeScene && lights[i].lightType == Light2D.LightType.Global)
            {
                return lights[i];
            }
        }
        return null;
    }

    private static PlayerController FindPlayerInScene(Scene activeScene)
    {
        PlayerController[] players = UnityEngine.Object.FindObjectsByType<PlayerController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < players.Length; i++)
        {
            if (players[i] != null && players[i].gameObject.scene == activeScene)
            {
                return players[i];
            }
        }
        return null;
    }

    private static PowerOutageLightingController FindOrCreateOutageLightingController(Scene activeScene)
    {
        PowerOutageLightingController[] existing = UnityEngine.Object.FindObjectsByType<PowerOutageLightingController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < existing.Length; i++)
        {
            if (existing[i] != null && existing[i].gameObject.scene == activeScene)
            {
                return existing[i];
            }
        }

        Chapter1Director[] directors = UnityEngine.Object.FindObjectsByType<Chapter1Director>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < directors.Length; i++)
        {
            if (directors[i] != null && directors[i].gameObject.scene == activeScene)
            {
                return Undo.AddComponent<PowerOutageLightingController>(directors[i].gameObject);
            }
        }

        GameObject go = new GameObject("PowerOutageLightingController");
        SceneManager.MoveGameObjectToScene(go, activeScene);
        Undo.RegisterCreatedObjectUndo(go, "Create PowerOutageLightingController");
        return Undo.AddComponent<PowerOutageLightingController>(go);
    }

    private static RoomNode FindRoom(Scene activeScene, string roomObjectName, string fallbackRoomId)
    {
        RoomNode[] rooms = UnityEngine.Object.FindObjectsByType<RoomNode>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < rooms.Length; i++)
        {
            RoomNode room = rooms[i];
            if (room == null || room.gameObject.scene != activeScene) continue;

            if (string.Equals(room.gameObject.name, roomObjectName, StringComparison.OrdinalIgnoreCase)
                || string.Equals(room.RoomId, fallbackRoomId, StringComparison.OrdinalIgnoreCase))
            {
                return room;
            }
        }
        return null;
    }

    private static Transform FindDescendantByName(Transform root, string targetName)
    {
        Transform[] descendants = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < descendants.Length; i++)
        {
            if (descendants[i] != null && string.Equals(descendants[i].name, targetName, StringComparison.OrdinalIgnoreCase))
            {
                return descendants[i];
            }
        }
        return null;
    }

    private static void AssignObjectRef(SerializedObject so, string propName, UnityEngine.Object value)
    {
        SerializedProperty prop = so.FindProperty(propName);
        if (prop != null)
        {
            prop.objectReferenceValue = value;
        }
    }
}
#endif
