#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Công cụ Unity Editor tái cấu trúc logic kết nối cửa Tầng 1 - Tầng 2 (Sảnh Chính <-> Phòng Cô Chủ, Phòng Ngủ <-> Hành Lang)
/// và căn lại biên đi bộ / vùng chạm báo / ẩn placeholder sót trong Phòng Kho & Phòng Ngủ.
/// Hỗ trợ duyệt cả phòng đang tắt (FindObjectsInactive.Include), ghi nhận Undo và chạy lặp nhiều lần an toàn (Idempotent).
/// </summary>
public static class FixMapLogicAndRoomLimitsUtility
{
    private const string IdSanhChinh = "Ch1_SanhChinh";
    private const string IdHanhLang = "Ch1_HanhLang";
    private const string IdPhongNgu = "Ch1_PhongNgu";
    private const string IdPhongCoChu = "Ch1_PhongCoChu";
    private const string IdPhongKho = "Ch1_PhongKho";

    private const float StorageMinLocalX = -1.35f;
    private const float StorageNewspaperReachLocalX = -1.2f;
    private const float BedroomMinLocalX = -5.8f;
    private const float BedroomFloorLocalY = -3.9f;
    private const float FloorColliderMargin = 0.3f;

    private struct DoorLockSnapshot
    {
        public bool hasSource;
        public string requiredSolvedPuzzleId;
        public string requiredSolvedStageName;
        public string requiredPuzzleState;
        public string requiredItemId;
        public string unlockedStateKey;
        public bool consumeRequiredItem;
        public string lockedHintMessage;
    }

    [MenuItem("Vong Nguyet/Chapter 1/Fix Map Logic (Floor 1-2) & Room Limits", false, 21)]
    public static void FixMapLogicAndRoomLimits()
    {
        Scene activeScene = EditorSceneManager.GetActiveScene();
        if (!activeScene.IsValid())
        {
            Debug.LogWarning("[FixMapLogicAndRoomLimitsUtility] Không có Scene hợp lệ nào đang mở.");
            return;
        }

        RoomNode[] allRooms = UnityEngine.Object.FindObjectsByType<RoomNode>(FindObjectsInactive.Include, FindObjectsSortMode.None);

        RoomNode roomSanhChinh = FindRoom(allRooms, activeScene, "Room_SanhChinh", IdSanhChinh);
        RoomNode roomHanhLang = FindRoom(allRooms, activeScene, "Room_HanhLang", IdHanhLang);
        RoomNode roomPhongCoChu = FindRoom(allRooms, activeScene, "Room_PhongCoChu", IdPhongCoChu);
        RoomNode roomPhongNgu = FindRoom(allRooms, activeScene, "Room_PhongNgu", IdPhongNgu);
        RoomNode roomPhongKho = FindRoom(allRooms, activeScene, "Room_PhongKho", IdPhongKho);

        if (roomSanhChinh == null && roomHanhLang == null && roomPhongNgu == null && roomPhongKho == null)
        {
            Debug.LogWarning(
                $"[FixMapLogicAndRoomLimitsUtility] Không tìm thấy các RoomNode Chương 1 trong Scene '{activeScene.name}'. " +
                "Hãy mở SampleScene rồi chạy lại menu này."
            );
            return;
        }

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Fix Map Logic (Floor 1-2) & Room Limits");
        int undoGroup = Undo.GetCurrentGroup();

        StringBuilder report = new StringBuilder(1024);
        report.AppendLine($"[FixMapLogicAndRoomLimitsUtility] Tổng kết cập nhật trên Scene '{activeScene.name}':");

        // ===== PHẦN 1: TÁI CẤU TRÚC KẾT NỐI CỬA TẦNG 1 - TẦNG 2 =====

        // Bước 1a: Đọc trọn bộ cờ khóa cốt truyện từ Door_To_PhongCoChu cũ ở Room_HanhLang TRƯỚC khi tắt cửa cũ
        DoorLockSnapshot ownerDoorLocks = CaptureOwnerDoorLockSettings(roomHanhLang);

        // Bước 1b: Room_SanhChinh — chuyển cửa phải (dưới cầu thang) sang dẫn tới Room_PhongCoChu + Spawn_FromPhongCoChu
        RewireSanhChinhToPhongCoChu(roomSanhChinh, ownerDoorLocks, report);

        // Bước 1c: Room_HanhLang — tắt cửa Door_To_PhongCoChu cũ & dọn Spawn From_PhongCoChu khỏi danh sách
        CleanupOldOwnerDoorInHanhLang(roomHanhLang, report);

        // Bước 1d: Room_PhongCoChu — đổi cửa ra thành Door_To_SanhChinh (targetSpawn = From_PhongCoChu) + đăng ký From_SanhChinh
        RewirePhongCoChuToSanhChinh(roomPhongCoChu, report);

        // Bước 1e: Room_PhongNgu — chỉ giữ 1 cửa duy nhất bên trái là Door_To_HanhLang (targetSpawn = From_PhongNgu)
        RewirePhongNguToHanhLang(roomPhongNgu, report);

        // ===== PHẦN 2: BIÊN ĐI BỘ, VÙNG CHẠM BÁO & ẨN PLACEHOLDER GIƯỜNG =====

        // Bước 2a: Room_PhongKho — đặt minLocalX = -1.35f & mở rộng BoxCollider2D báo phủ tới X = -1.2f
        ApplyStorageRoomLimitsAndNewspaperReach(roomPhongKho, report);

        // Bước 2b: Room_PhongNgu — đặt minLocalX = -5.8f, floorLocalY = -3.9f, đồng bộ Spawn Y & ẩn khối Interact_GiuongNgu
        ApplyBedroomLimitsAndHideBedPlaceholder(roomPhongNgu, report);

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(activeScene);

        report.Append("=> Hãy bấm Ctrl + S để lưu Scene!");
        Debug.Log(report.ToString());
    }

    // ================= PHẦN 1: TÁI CẤU TRÚC CỬA & SPAWN TẦNG 1 - TẦNG 2 =================

    private static DoorLockSnapshot CaptureOwnerDoorLockSettings(RoomNode roomHanhLang)
    {
        // Giá trị dự phòng chuẩn theo Chapter1MapSetupGenerator nếu cửa cũ ở Hành Lang đã bị tắt ở lần chạy trước
        DoorLockSnapshot snapshot = new DoorLockSnapshot
        {
            hasSource = false,
            requiredSolvedPuzzleId = string.Empty,
            requiredSolvedStageName = "Solved",
            requiredPuzzleState = "Kham_Pha_Biet_Thu",
            requiredItemId = string.Empty,
            unlockedStateKey = string.Empty,
            consumeRequiredItem = false,
            lockedHintMessage = "Phòng cô chủ hiện chưa thể vào."
        };

        if (roomHanhLang == null)
        {
            return snapshot;
        }

        RoomDoor oldDoor = FindDoorInRoom(roomHanhLang, "Door_To_PhongCoChu", IdPhongCoChu);
        if (oldDoor == null)
        {
            return snapshot;
        }

        SerializedObject doorSO = new SerializedObject(oldDoor);
        snapshot.hasSource = true;
        snapshot.requiredSolvedPuzzleId = ReadStringProp(doorSO, "requiredSolvedPuzzleId", snapshot.requiredSolvedPuzzleId);
        snapshot.requiredSolvedStageName = ReadStringProp(doorSO, "requiredSolvedStageName", snapshot.requiredSolvedStageName);
        snapshot.requiredPuzzleState = ReadStringProp(doorSO, "requiredPuzzleState", snapshot.requiredPuzzleState);
        snapshot.requiredItemId = ReadStringProp(doorSO, "requiredItemId", snapshot.requiredItemId);
        snapshot.unlockedStateKey = ReadStringProp(doorSO, "unlockedStateKey", snapshot.unlockedStateKey);
        snapshot.consumeRequiredItem = ReadBoolProp(doorSO, "consumeRequiredItem", snapshot.consumeRequiredItem);
        snapshot.lockedHintMessage = ReadStringProp(doorSO, "lockedHintMessage", snapshot.lockedHintMessage);
        return snapshot;
    }

    private static void RewireSanhChinhToPhongCoChu(RoomNode roomSanhChinh, DoorLockSnapshot lockSnapshot, StringBuilder report)
    {
        if (roomSanhChinh == null)
        {
            report.AppendLine("- Room_SanhChinh: Không tìm thấy trong Scene.");
            return;
        }

        // Tìm cửa đang trỏ tới Phòng Ngủ (bên phải dưới cầu thang), hoặc cửa đã đổi tên sang Door_To_PhongCoChu nếu chạy lại
        RoomDoor rightDoor = FindDoorInRoom(roomSanhChinh, "Door_To_PhongNgu", IdPhongNgu);
        if (rightDoor == null)
        {
            rightDoor = FindDoorInRoom(roomSanhChinh, "Door_To_PhongCoChu", IdPhongCoChu);
        }

        if (rightDoor != null)
        {
            Undo.RecordObject(rightDoor.gameObject, "Rename SanhChinh Door to Door_To_PhongCoChu");
            rightDoor.gameObject.name = "Door_To_PhongCoChu";
            if (!rightDoor.gameObject.activeSelf)
            {
                rightDoor.gameObject.SetActive(true);
            }

            Undo.RecordObject(rightDoor, "Rewire SanhChinh Door to Room_PhongCoChu");
            SerializedObject doorSO = new SerializedObject(rightDoor);
            doorSO.Update();

            AssignStringProp(doorSO, "targetRoomId", IdPhongCoChu);
            AssignStringProp(doorSO, "targetSpawnPointId", "From_SanhChinh");
            AssignStringProp(doorSO, "customPromptLabel", "Sang Phòng Cô Chủ");

            // Sao chép nguyên vẹn toàn bộ cờ khóa/mở cửa từ cửa Phòng Cô Chủ cũ ở Hành Lang
            AssignStringProp(doorSO, "requiredSolvedPuzzleId", lockSnapshot.requiredSolvedPuzzleId);
            AssignStringProp(doorSO, "requiredSolvedStageName", lockSnapshot.requiredSolvedStageName);
            AssignStringProp(doorSO, "requiredPuzzleState", lockSnapshot.requiredPuzzleState);
            AssignStringProp(doorSO, "requiredItemId", lockSnapshot.requiredItemId);
            AssignStringProp(doorSO, "unlockedStateKey", lockSnapshot.unlockedStateKey);
            AssignBoolProp(doorSO, "consumeRequiredItem", lockSnapshot.consumeRequiredItem);
            AssignStringProp(doorSO, "lockedHintMessage", lockSnapshot.lockedHintMessage);

            doorSO.ApplyModifiedProperties();
            EditorUtility.SetDirty(rightDoor);

            UpdateDoorChildLabelText(rightDoor.transform, "→ Phòng Cô Chủ");
        }

        // Đổi tên Spawn_FromPhongNgu thành Spawn_FromPhongCoChu (hoặc tạo mới trước cửa phải) và đăng ký vào RoomNode
        Transform spawnPoint = FindSpawnTransformByName(roomSanhChinh.transform, "Spawn_FromPhongCoChu");
        if (spawnPoint == null)
        {
            spawnPoint = FindSpawnTransformByName(roomSanhChinh.transform, "Spawn_FromPhongNgu");
        }

        if (spawnPoint == null)
        {
            GameObject spawnGO = new GameObject("Spawn_FromPhongCoChu");
            Undo.RegisterCreatedObjectUndo(spawnGO, "Create Spawn_FromPhongCoChu");
            spawnPoint = spawnGO.transform;
            spawnPoint.SetParent(roomSanhChinh.transform, false);
            float spawnX = rightDoor != null ? rightDoor.transform.localPosition.x - 1.8f : 3.8f;
            spawnPoint.localPosition = new Vector3(spawnX, roomSanhChinh.floorLocalY, 0f);
        }
        else
        {
            Undo.RecordObject(spawnPoint.gameObject, "Rename Spawn to Spawn_FromPhongCoChu");
            spawnPoint.gameObject.name = "Spawn_FromPhongCoChu";
            Undo.RecordObject(spawnPoint, "Sync Spawn_FromPhongCoChu Y");
            Vector3 lp = spawnPoint.localPosition;
            spawnPoint.localPosition = new Vector3(lp.x, roomSanhChinh.floorLocalY, lp.z);
        }
        EditorUtility.SetDirty(spawnPoint.gameObject);

        UpsertRoomSpawnPoint(roomSanhChinh, "From_PhongCoChu", spawnPoint);
        RemoveRoomSpawnPoint(roomSanhChinh, "From_PhongNgu");

        report.AppendLine(
            $"- Room_SanhChinh: {(rightDoor != null ? "Door_To_PhongCoChu -> Ch1_PhongCoChu (From_SanhChinh)" : "KHÔNG THẤY cửa phải")} " +
            $"| Cờ khóa: requiredPuzzleState='{lockSnapshot.requiredPuzzleState}' | Spawn: Spawn_FromPhongCoChu (From_PhongCoChu)."
        );
    }

    private static void CleanupOldOwnerDoorInHanhLang(RoomNode roomHanhLang, StringBuilder report)
    {
        if (roomHanhLang == null)
        {
            report.AppendLine("- Room_HanhLang: Không tìm thấy trong Scene.");
            return;
        }

        int disabledDoorCount = 0;
        RoomDoor[] doors = roomHanhLang.GetComponentsInChildren<RoomDoor>(true);
        for (int i = 0; i < doors.Length; i++)
        {
            RoomDoor door = doors[i];
            if (door == null) continue;

            string targetId = ReadDoorTargetRoomId(door);
            bool isOldOwnerDoor = string.Equals(door.gameObject.name, "Door_To_PhongCoChu", StringComparison.OrdinalIgnoreCase)
                                  || string.Equals(targetId, IdPhongCoChu, StringComparison.OrdinalIgnoreCase);
            if (!isOldOwnerDoor) continue;

            if (door.gameObject.activeSelf)
            {
                Undo.RecordObject(door.gameObject, "Disable Old Door_To_PhongCoChu in Room_HanhLang");
                door.gameObject.SetActive(false);
                EditorUtility.SetDirty(door.gameObject);
            }
            disabledDoorCount++;
        }

        // Gỡ Spawn From_PhongCoChu khỏi danh sách SpawnPoints của Hành Lang (giữ nguyên Sảnh Chính, Phòng Ngủ, Phòng Y Tế)
        bool removedSpawn = RemoveRoomSpawnPoint(roomHanhLang, "From_PhongCoChu");
        Transform oldSpawn = FindSpawnTransformByName(roomHanhLang.transform, "Spawn_FromPhongCoChu");
        if (oldSpawn != null && oldSpawn.gameObject.activeSelf)
        {
            Undo.RecordObject(oldSpawn.gameObject, "Disable Old Spawn_FromPhongCoChu in Room_HanhLang");
            oldSpawn.gameObject.SetActive(false);
            EditorUtility.SetDirty(oldSpawn.gameObject);
        }

        report.AppendLine(
            $"- Room_HanhLang: Đã tắt {disabledDoorCount} cửa Door_To_PhongCoChu cũ " +
            $"| Dọn spawn From_PhongCoChu: {(removedSpawn ? "đã gỡ" : "không có sẵn")} (giữ nguyên cửa Sảnh Chính, Phòng Ngủ, Phòng Y Tế)."
        );
    }

    private static void RewirePhongCoChuToSanhChinh(RoomNode roomPhongCoChu, StringBuilder report)
    {
        if (roomPhongCoChu == null)
        {
            report.AppendLine("- Room_PhongCoChu: Không tìm thấy trong Scene.");
            return;
        }

        RoomDoor exitDoor = FindDoorInRoom(roomPhongCoChu, "Door_To_HanhLang", IdHanhLang);
        if (exitDoor == null)
        {
            exitDoor = FindDoorInRoom(roomPhongCoChu, "Door_To_SanhChinh", IdSanhChinh);
        }

        if (exitDoor != null)
        {
            Undo.RecordObject(exitDoor.gameObject, "Rename PhongCoChu Exit Door to Door_To_SanhChinh");
            exitDoor.gameObject.name = "Door_To_SanhChinh";
            if (!exitDoor.gameObject.activeSelf)
            {
                exitDoor.gameObject.SetActive(true);
            }

            Undo.RecordObject(exitDoor, "Rewire PhongCoChu Exit Door to Room_SanhChinh");
            SerializedObject doorSO = new SerializedObject(exitDoor);
            doorSO.Update();
            AssignStringProp(doorSO, "targetRoomId", IdSanhChinh);
            AssignStringProp(doorSO, "targetSpawnPointId", "From_PhongCoChu");
            AssignStringProp(doorSO, "customPromptLabel", "Sang Sảnh Chính");
            doorSO.ApplyModifiedProperties();
            EditorUtility.SetDirty(exitDoor);

            UpdateDoorChildLabelText(exitDoor.transform, "→ Sảnh Chính");
        }

        // Đăng ký spawnId = "From_SanhChinh" trỏ tới vị trí đứng trước cửa ra của Phòng Cô Chủ
        Transform spawnFromSanh = FindSpawnTransformByName(roomPhongCoChu.transform, "Spawn_FromSanhChinh");
        if (spawnFromSanh == null)
        {
            spawnFromSanh = FindSpawnTransformByName(roomPhongCoChu.transform, "Spawn_FromHanhLang");
        }

        if (spawnFromSanh == null)
        {
            GameObject spawnGO = new GameObject("Spawn_FromSanhChinh");
            Undo.RegisterCreatedObjectUndo(spawnGO, "Create Spawn_FromSanhChinh in Room_PhongCoChu");
            spawnFromSanh = spawnGO.transform;
            spawnFromSanh.SetParent(roomPhongCoChu.transform, false);
            float spawnX = exitDoor != null ? Mathf.Clamp(exitDoor.transform.localPosition.x + 1.6f, roomPhongCoChu.minLocalX, roomPhongCoChu.maxLocalX) : 0f;
            spawnFromSanh.localPosition = new Vector3(spawnX, roomPhongCoChu.floorLocalY, 0f);
        }
        else
        {
            Undo.RecordObject(spawnFromSanh.gameObject, "Rename Spawn to Spawn_FromSanhChinh in Room_PhongCoChu");
            spawnFromSanh.gameObject.name = "Spawn_FromSanhChinh";
            Undo.RecordObject(spawnFromSanh, "Sync Spawn_FromSanhChinh Y in Room_PhongCoChu");
            Vector3 lp = spawnFromSanh.localPosition;
            spawnFromSanh.localPosition = new Vector3(lp.x, roomPhongCoChu.floorLocalY, lp.z);
        }
        EditorUtility.SetDirty(spawnFromSanh.gameObject);

        UpsertRoomSpawnPoint(roomPhongCoChu, "From_SanhChinh", spawnFromSanh);
        RemoveRoomSpawnPoint(roomPhongCoChu, "From_HanhLang");

        report.AppendLine(
            $"- Room_PhongCoChu: {(exitDoor != null ? "Door_To_SanhChinh -> Ch1_SanhChinh (From_PhongCoChu)" : "KHÔNG THẤY cửa ra")} " +
            $"| Spawn: Spawn_FromSanhChinh (From_SanhChinh)."
        );
    }

    private static void RewirePhongNguToHanhLang(RoomNode roomPhongNgu, StringBuilder report)
    {
        if (roomPhongNgu == null)
        {
            report.AppendLine("- Room_PhongNgu: Không tìm thấy trong Scene.");
            return;
        }

        // Ưu tiên lấy cửa bên trái đang trỏ Sảnh Chính (Door_To_SanhChinh); nếu đã chuyển ở lần chạy trước thì lấy Door_To_HanhLang nằm bên trái
        RoomDoor[] allDoors = roomPhongNgu.GetComponentsInChildren<RoomDoor>(true);
        RoomDoor chosenLeftDoor = null;

        for (int i = 0; i < allDoors.Length; i++)
        {
            RoomDoor d = allDoors[i];
            if (d == null) continue;
            string targetId = ReadDoorTargetRoomId(d);
            if (string.Equals(d.gameObject.name, "Door_To_SanhChinh", StringComparison.OrdinalIgnoreCase)
                || string.Equals(targetId, IdSanhChinh, StringComparison.OrdinalIgnoreCase))
            {
                chosenLeftDoor = d;
                break;
            }
        }

        if (chosenLeftDoor == null)
        {
            // Fallback khi chạy lặp lại: chọn cửa có localPosition.x nhỏ nhất (nằm bên trái phòng)
            float minX = float.MaxValue;
            for (int i = 0; i < allDoors.Length; i++)
            {
                RoomDoor d = allDoors[i];
                if (d == null) continue;
                if (d.transform.localPosition.x < minX)
                {
                    minX = d.transform.localPosition.x;
                    chosenLeftDoor = d;
                }
            }
        }

        int disabledExtraDoors = 0;
        if (chosenLeftDoor != null)
        {
            Undo.RecordObject(chosenLeftDoor.gameObject, "Rename Bedroom Left Door to Door_To_HanhLang");
            chosenLeftDoor.gameObject.name = "Door_To_HanhLang";
            if (!chosenLeftDoor.gameObject.activeSelf)
            {
                chosenLeftDoor.gameObject.SetActive(true);
            }

            Undo.RecordObject(chosenLeftDoor, "Rewire Bedroom Door to Room_HanhLang");
            SerializedObject doorSO = new SerializedObject(chosenLeftDoor);
            doorSO.Update();
            AssignStringProp(doorSO, "targetRoomId", IdHanhLang);
            AssignStringProp(doorSO, "targetSpawnPointId", "From_PhongNgu");
            AssignStringProp(doorSO, "customPromptLabel", "Sang Hành Lang");
            doorSO.ApplyModifiedProperties();
            EditorUtility.SetDirty(chosenLeftDoor);

            UpdateDoorChildLabelText(chosenLeftDoor.transform, "→ Hành Lang");

            // Đảm bảo Room_PhongNgu chỉ giữ đúng 1 cửa duy nhất dẫn về Hành Lang (tắt mọi cửa thừa còn lại)
            for (int i = 0; i < allDoors.Length; i++)
            {
                RoomDoor other = allDoors[i];
                if (other == null || other == chosenLeftDoor) continue;

                if (other.gameObject.activeSelf)
                {
                    Undo.RecordObject(other.gameObject, "Disable Extra Door in Room_PhongNgu");
                    other.gameObject.SetActive(false);
                    EditorUtility.SetDirty(other.gameObject);
                }
                disabledExtraDoors++;
            }
        }

        // Gắn spawn From_HanhLang vào điểm spawn bên trái ngay trước cửa (tránh spawn tận góc phải cũ)
        Transform leftSpawn = FindSpawnTransformByName(roomPhongNgu.transform, "Spawn_FromSanhChinh");
        Transform existingFromHanhLang = FindSpawnTransformByName(roomPhongNgu.transform, "Spawn_FromHanhLang");

        if (leftSpawn != null)
        {
            if (existingFromHanhLang != null && existingFromHanhLang != leftSpawn && existingFromHanhLang.gameObject.activeSelf)
            {
                Undo.RecordObject(existingFromHanhLang.gameObject, "Disable Old Right Spawn_FromHanhLang");
                existingFromHanhLang.gameObject.SetActive(false);
                EditorUtility.SetDirty(existingFromHanhLang.gameObject);
            }

            Undo.RecordObject(leftSpawn.gameObject, "Rename Left Spawn to Spawn_FromHanhLang");
            leftSpawn.gameObject.name = "Spawn_FromHanhLang";
            EditorUtility.SetDirty(leftSpawn.gameObject);
            UpsertRoomSpawnPoint(roomPhongNgu, "From_HanhLang", leftSpawn);
        }
        else if (existingFromHanhLang != null)
        {
            UpsertRoomSpawnPoint(roomPhongNgu, "From_HanhLang", existingFromHanhLang);
        }

        RemoveRoomSpawnPoint(roomPhongNgu, "From_SanhChinh");

        report.AppendLine(
            $"- Room_PhongNgu: {(chosenLeftDoor != null ? "Door_To_HanhLang (cửa trái) -> Ch1_HanhLang (From_PhongNgu)" : "KHÔNG THẤY cửa")} " +
            $"| Đã tắt cửa thừa: {disabledExtraDoors}."
        );
    }

    // ================= PHẦN 2: BIÊN ĐI BỘ, VÙNG CHẠM BÁO & ẨN PLACEHOLDER GIƯỜNG =================

    private static void ApplyStorageRoomLimitsAndNewspaperReach(RoomNode roomPhongKho, StringBuilder report)
    {
        if (roomPhongKho == null)
        {
            report.AppendLine("- Room_PhongKho: Không tìm thấy trong Scene.");
            return;
        }

        // Đặt minLocalX = -1.35f để MainCharacter dừng ngay mép phải bàn gỗ, không giẫm đè lên bàn
        Undo.RecordObject(roomPhongKho, "Set Room_PhongKho minLocalX = -1.35f");
        roomPhongKho.minLocalX = StorageMinLocalX;
        EditorUtility.SetDirty(roomPhongKho);

        // Mở rộng BoxCollider2D của vật thể báo (cả Pickup_MauBao_ChayXem lẫn Interact_MauBao_ChayXem nếu có) phủ tới X = -1.2f
        int extendedNewspaperCount = 0;
        float targetRightWorldX = roomPhongKho.transform.position.x + StorageNewspaperReachLocalX;
        float targetBottomWorldY = roomPhongKho.GetWorldFloorY() - FloorColliderMargin;

        Transform[] descendants = roomPhongKho.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < descendants.Length; i++)
        {
            Transform tr = descendants[i];
            if (tr == null || tr == roomPhongKho.transform) continue;
            if (tr.name.IndexOf("MauBao", StringComparison.OrdinalIgnoreCase) < 0) continue;

            BoxCollider2D col = tr.GetComponent<BoxCollider2D>();
            if (col == null) continue;

            float signedScaleX = tr.lossyScale.x;
            float absScaleX = Mathf.Abs(signedScaleX);
            float signedScaleY = tr.lossyScale.y;
            float absScaleY = Mathf.Abs(signedScaleY);
            if (absScaleX < 0.0001f || absScaleY < 0.0001f) continue;

            Undo.RecordObject(col, $"Extend Newspaper BoxCollider2D on {tr.name}");
            col.isTrigger = true;

            // Mở rộng cạnh phải phủ qua X = -1.2f (để nhân vật đứng ở minLocalX = -1.35f vẫn chạm Trigger [E] mượt mà)
            float curWorldCenterX = tr.position.x + col.offset.x * signedScaleX;
            float curHalfW = Mathf.Abs(col.size.x) * 0.5f * absScaleX;
            float worldLeftX = curWorldCenterX - curHalfW;
            float worldRightX = curWorldCenterX + curHalfW;

            float newSizeX = col.size.x;
            float newOffsetX = col.offset.x;
            if (worldRightX < targetRightWorldX)
            {
                float newWorldW = targetRightWorldX - worldLeftX;
                float newWorldCenterX = (worldLeftX + targetRightWorldX) * 0.5f;
                newSizeX = newWorldW / absScaleX;
                newOffsetX = (newWorldCenterX - tr.position.x) / signedScaleX;
            }

            // Đồng thời đảm bảo mép dưới phủ chạm xuống sàn Room_PhongKho
            float curWorldCenterY = tr.position.y + col.offset.y * signedScaleY;
            float curHalfH = Mathf.Abs(col.size.y) * 0.5f * absScaleY;
            float worldTopY = curWorldCenterY + curHalfH;
            float worldBottomY = curWorldCenterY - curHalfH;

            float newSizeY = col.size.y;
            float newOffsetY = col.offset.y;
            if (worldBottomY > targetBottomWorldY)
            {
                float newWorldH = worldTopY - targetBottomWorldY;
                float newWorldCenterY = (worldTopY + targetBottomWorldY) * 0.5f;
                newSizeY = newWorldH / absScaleY;
                newOffsetY = (newWorldCenterY - tr.position.y) / signedScaleY;
            }

            col.size = new Vector2(newSizeX, newSizeY);
            col.offset = new Vector2(newOffsetX, newOffsetY);
            EditorUtility.SetDirty(col);
            extendedNewspaperCount++;
        }

        report.AppendLine(
            $"- Room_PhongKho: minLocalX = {StorageMinLocalX:0.00}f | " +
            $"Đã mở rộng BoxCollider2D báo phủ tới local X = {StorageNewspaperReachLocalX:0.00}f ({extendedNewspaperCount} vật thể)."
        );
    }

    private static void ApplyBedroomLimitsAndHideBedPlaceholder(RoomNode roomPhongNgu, StringBuilder report)
    {
        if (roomPhongNgu == null)
        {
            return;
        }

        // Chỉnh biên trái -5.8f & mặt sàn -3.9f để chân nhân vật bám sàn và không dính vào khung cửa trái
        Undo.RecordObject(roomPhongNgu, "Set Room_PhongNgu minLocalX = -5.8f & floorLocalY = -3.9f");
        roomPhongNgu.minLocalX = BedroomMinLocalX;
        roomPhongNgu.floorLocalY = BedroomFloorLocalY;
        EditorUtility.SetDirty(roomPhongNgu);

        // Đồng bộ tọa độ Y của toàn bộ Spawn_* trong Room_PhongNgu theo -3.9f (và kẹp X không nhỏ hơn minLocalX)
        int syncedSpawns = 0;
        HashSet<Transform> processedSpawns = new HashSet<Transform>();
        Transform[] descendants = roomPhongNgu.GetComponentsInChildren<Transform>(true);

        for (int i = 0; i < descendants.Length; i++)
        {
            Transform tr = descendants[i];
            if (tr == null || tr == roomPhongNgu.transform) continue;
            if (!tr.name.StartsWith("Spawn_", StringComparison.OrdinalIgnoreCase)) continue;

            SyncBedroomSpawnTransform(tr, roomPhongNgu, processedSpawns);
            syncedSpawns++;
        }

        if (roomPhongNgu.SpawnPoints != null)
        {
            for (int i = 0; i < roomPhongNgu.SpawnPoints.Count; i++)
            {
                RoomSpawnPoint sp = roomPhongNgu.SpawnPoints[i];
                if (sp != null && sp.point != null && sp.point != roomPhongNgu.transform && !processedSpawns.Contains(sp.point))
                {
                    SyncBedroomSpawnTransform(sp.point, roomPhongNgu, processedSpawns);
                    syncedSpawns++;
                }
            }
        }

        // Đặt SpriteRenderer Alpha = 0 cho Interact_GiuongNgu để không còn lộ khối vuông màu kem trên giường
        bool hidBedPlaceholder = false;
        Transform bedTransform = FindSpawnTransformByName(roomPhongNgu.transform, "Interact_GiuongNgu");
        if (bedTransform != null)
        {
            SpriteRenderer bedSR = bedTransform.GetComponent<SpriteRenderer>();
            if (bedSR != null)
            {
                Undo.RecordObject(bedSR, "Hide Interact_GiuongNgu Placeholder Alpha 0");
                Color c = bedSR.color;
                c.a = 0f;
                bedSR.color = c;
                EditorUtility.SetDirty(bedSR);
                hidBedPlaceholder = true;
            }

            // Đồng bộ cờ hidePlaceholderVisual = true để giữ trong suốt khi bấm Play
            Chapter1StoryInteractable bedStory = bedTransform.GetComponent<Chapter1StoryInteractable>();
            if (bedStory != null)
            {
                Undo.RecordObject(bedStory, "Sync hidePlaceholderVisual on Interact_GiuongNgu");
                SerializedObject bedSO = new SerializedObject(bedStory);
                AssignBoolProp(bedSO, "hidePlaceholderVisual", true);
                bedSO.ApplyModifiedProperties();
                EditorUtility.SetDirty(bedStory);
            }
        }

        report.AppendLine(
            $"- Room_PhongNgu (Giới hạn & Giường): minLocalX = {BedroomMinLocalX:0.0}f, floorLocalY = {BedroomFloorLocalY:0.0}f " +
            $"| Đồng bộ Y cho {syncedSpawns} Spawn_* | Interact_GiuongNgu Alpha=0: {(hidBedPlaceholder ? "đã ẩn" : "không tìm thấy")}."
        );
    }

    private static void SyncBedroomSpawnTransform(Transform spawnTr, RoomNode bedroom, HashSet<Transform> processed)
    {
        if (spawnTr == null || processed.Contains(spawnTr)) return;
        processed.Add(spawnTr);

        Undo.RecordObject(spawnTr, $"Sync Bedroom Spawn {spawnTr.name}");
        if (spawnTr.parent == bedroom.transform)
        {
            Vector3 lp = spawnTr.localPosition;
            float safeX = Mathf.Clamp(lp.x, bedroom.minLocalX, bedroom.maxLocalX);
            spawnTr.localPosition = new Vector3(safeX, bedroom.floorLocalY, lp.z);
        }
        else
        {
            Vector3 wp = spawnTr.position;
            spawnTr.position = new Vector3(bedroom.ClampWorldX(wp.x), bedroom.GetWorldFloorY(), wp.z);
        }
        EditorUtility.SetDirty(spawnTr);
    }

    // ================= HÀM TIỆN ÍCH SERIALIZEDOBJECT & TÌM KIẾM =================

    private static RoomNode FindRoom(RoomNode[] allRooms, Scene activeScene, string objectName, string roomId)
    {
        for (int i = 0; i < allRooms.Length; i++)
        {
            RoomNode r = allRooms[i];
            if (r == null || r.gameObject.scene != activeScene) continue;
            if (string.Equals(r.gameObject.name, objectName, StringComparison.OrdinalIgnoreCase)) return r;
        }

        for (int i = 0; i < allRooms.Length; i++)
        {
            RoomNode r = allRooms[i];
            if (r == null || r.gameObject.scene != activeScene) continue;
            if (string.Equals(r.RoomId, roomId, StringComparison.OrdinalIgnoreCase)) return r;
        }

        return null;
    }

    private static RoomDoor FindDoorInRoom(RoomNode room, string preferredName, string targetRoomId)
    {
        RoomDoor[] doors = room.GetComponentsInChildren<RoomDoor>(true);

        // Ưu tiên khớp theo targetRoomId đang trỏ tới
        for (int i = 0; i < doors.Length; i++)
        {
            if (doors[i] != null && string.Equals(ReadDoorTargetRoomId(doors[i]), targetRoomId, StringComparison.OrdinalIgnoreCase))
            {
                return doors[i];
            }
        }

        // Fallback theo tên GameObject
        for (int i = 0; i < doors.Length; i++)
        {
            if (doors[i] != null && string.Equals(doors[i].gameObject.name, preferredName, StringComparison.OrdinalIgnoreCase))
            {
                return doors[i];
            }
        }

        return null;
    }

    private static string ReadDoorTargetRoomId(RoomDoor door)
    {
        SerializedObject so = new SerializedObject(door);
        return ReadStringProp(so, "targetRoomId", string.Empty);
    }

    private static Transform FindSpawnTransformByName(Transform root, string targetName)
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

    private static void UpsertRoomSpawnPoint(RoomNode room, string spawnId, Transform pointTransform)
    {
        if (room == null || pointTransform == null || string.IsNullOrEmpty(spawnId)) return;

        Undo.RecordObject(room, $"Upsert SpawnPoint '{spawnId}' on {room.name}");
        SerializedObject roomSO = new SerializedObject(room);
        roomSO.Update();

        SerializedProperty listProp = roomSO.FindProperty("spawnPoints");
        if (listProp != null && listProp.isArray)
        {
            for (int i = 0; i < listProp.arraySize; i++)
            {
                SerializedProperty elem = listProp.GetArrayElementAtIndex(i);
                SerializedProperty idProp = elem.FindPropertyRelative("spawnId");
                SerializedProperty ptProp = elem.FindPropertyRelative("point");
                if (idProp != null && string.Equals(idProp.stringValue, spawnId, StringComparison.OrdinalIgnoreCase))
                {
                    if (ptProp != null) ptProp.objectReferenceValue = pointTransform;
                    roomSO.ApplyModifiedProperties();
                    EditorUtility.SetDirty(room);
                    return;
                }
            }

            int idx = listProp.arraySize;
            listProp.InsertArrayElementAtIndex(idx);
            SerializedProperty newElem = listProp.GetArrayElementAtIndex(idx);
            newElem.FindPropertyRelative("spawnId").stringValue = spawnId;
            newElem.FindPropertyRelative("point").objectReferenceValue = pointTransform;
            roomSO.ApplyModifiedProperties();
            EditorUtility.SetDirty(room);
        }
    }

    private static bool RemoveRoomSpawnPoint(RoomNode room, string spawnId)
    {
        if (room == null || string.IsNullOrEmpty(spawnId)) return false;

        SerializedObject roomSO = new SerializedObject(room);
        roomSO.Update();
        SerializedProperty listProp = roomSO.FindProperty("spawnPoints");
        if (listProp == null || !listProp.isArray) return false;

        bool removedAny = false;
        for (int i = listProp.arraySize - 1; i >= 0; i--)
        {
            SerializedProperty elem = listProp.GetArrayElementAtIndex(i);
            SerializedProperty idProp = elem != null ? elem.FindPropertyRelative("spawnId") : null;
            if (idProp != null && string.Equals(idProp.stringValue, spawnId, StringComparison.OrdinalIgnoreCase))
            {
                if (!removedAny)
                {
                    Undo.RecordObject(room, $"Remove SpawnPoint '{spawnId}' from {room.name}");
                }
                listProp.DeleteArrayElementAtIndex(i);
                removedAny = true;
            }
        }

        if (removedAny)
        {
            roomSO.ApplyModifiedProperties();
            EditorUtility.SetDirty(room);
        }

        return removedAny;
    }

    private static void UpdateDoorChildLabelText(Transform doorTransform, string newText)
    {
        TMP_Text[] labels = doorTransform.GetComponentsInChildren<TMP_Text>(true);
        for (int i = 0; i < labels.Length; i++)
        {
            if (labels[i] == null) continue;
            Undo.RecordObject(labels[i], $"Update Door Label on {doorTransform.name}");
            labels[i].text = newText;
            EditorUtility.SetDirty(labels[i]);
        }
    }

    private static string ReadStringProp(SerializedObject so, string propName, string fallback)
    {
        SerializedProperty prop = so.FindProperty(propName);
        return prop != null ? prop.stringValue : fallback;
    }

    private static bool ReadBoolProp(SerializedObject so, string propName, bool fallback)
    {
        SerializedProperty prop = so.FindProperty(propName);
        return prop != null ? prop.boolValue : fallback;
    }

    private static void AssignStringProp(SerializedObject so, string propName, string value)
    {
        SerializedProperty prop = so.FindProperty(propName);
        if (prop != null) prop.stringValue = value ?? string.Empty;
    }

    private static void AssignBoolProp(SerializedObject so, string propName, bool value)
    {
        SerializedProperty prop = so.FindProperty(propName);
        if (prop != null) prop.boolValue = value;
    }
}
#endif
