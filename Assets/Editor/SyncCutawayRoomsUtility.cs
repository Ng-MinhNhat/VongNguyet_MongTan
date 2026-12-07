#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Công cụ Unity Editor đồng bộ toàn diện 6 phòng nội thất biệt thự Chương 1 theo bộ tranh nền cắt ngang
/// (2D Side-Scrolling Cutaway kiểu Detention):
/// - Chuẩn hóa vạch sàn (floorLocalY = -3.9f), biên đi bộ ([-7.6f, 7.6f]) và tỉ lệ nhân vật (1.25f / 1.30f).
/// - Đảm bảo Background dùng Material URP 2D Sprite-Lit-Default và tự căn vừa khít khung hình 16:9 (17.78 x 10).
/// - Cập nhật tọa độ cục bộ (localPosition) cho cửa, vật thể tương tác và điểm Spawn theo bố cục trái-sang-phải mới,
///   giữ nguyên Z = 0 và không làm mất cờ cốt truyện hay cấu hình component.
/// - Đồng bộ mọi Spawn_* còn lại về Y = -3.9f và tự động gọi kéo dài BoxCollider2D chạm sàn.
/// </summary>
public static class SyncCutawayRoomsUtility
{
    private const string UrpSpriteLitMaterialPath = "Packages/com.unity.render-pipelines.universal/Runtime/Materials/Sprite-Lit-Default.mat";
    private const string UrpSpriteLitShaderName = "Universal Render Pipeline/2D/Sprite-Lit-Default";
    private const string BackgroundChildName = "Background";

    // Thông số mặt sàn, biên đi bộ và tỉ lệ nhân vật chuẩn cho nền cắt ngang 15% dải sàn
    private const float CutawayFloorLocalY = -3.9f;
    private const float CutawayMinLocalX = -7.6f;
    private const float CutawayMaxLocalX = 7.6f;
    private const float MainHallCharacterScale = 1.25f;
    private const float StandardRoomCharacterScale = 1.30f;

    // Khung hình 16:9 chuẩn với Camera Orthographic Size = 5 (cao 10, rộng 17.78)
    private const float TargetBackgroundHeight = 10f;
    private const float TargetBackgroundWidth = TargetBackgroundHeight * (16f / 9f);

    // Mã định danh 6 phòng nội thất Chương 1
    private const string IdSanhChinh = "Ch1_SanhChinh";
    private const string IdPhongKho = "Ch1_PhongKho";
    private const string IdPhongCoChu = "Ch1_PhongCoChu";
    private const string IdHanhLang = "Ch1_HanhLang";
    private const string IdPhongNgu = "Ch1_PhongNgu";
    private const string IdPhongYTe = "Ch1_PhongYTe";

    private readonly struct InteriorRoomSpec
    {
        public readonly string ObjectName;
        public readonly string FallbackRoomId;
        public readonly float CharacterScale;

        public InteriorRoomSpec(string objectName, string fallbackRoomId, float characterScale)
        {
            ObjectName = objectName;
            FallbackRoomId = fallbackRoomId;
            CharacterScale = characterScale;
        }
    }

    private static readonly InteriorRoomSpec[] InteriorRooms =
    {
        new InteriorRoomSpec("Room_SanhChinh",  IdSanhChinh,  MainHallCharacterScale),
        new InteriorRoomSpec("Room_PhongKho",   IdPhongKho,   StandardRoomCharacterScale),
        new InteriorRoomSpec("Room_PhongCoChu", IdPhongCoChu, StandardRoomCharacterScale),
        new InteriorRoomSpec("Room_HanhLang",   IdHanhLang,   StandardRoomCharacterScale),
        new InteriorRoomSpec("Room_PhongNgu",   IdPhongNgu,   StandardRoomCharacterScale),
        new InteriorRoomSpec("Room_PhongYTe",   IdPhongYTe,   StandardRoomCharacterScale)
    };

    [MenuItem("Vong Nguyet/Art/19. Sync 6 Cutaway Rooms (Floor, Scale, Doors, Spawns)", false, 19)]
    public static void SyncSixCutawayRooms()
    {
        Scene activeScene = EditorSceneManager.GetActiveScene();
        if (!activeScene.IsValid())
        {
            Debug.LogWarning("[SyncCutawayRoomsUtility] Không có Scene hợp lệ nào đang mở.");
            return;
        }

        RoomNode[] allRooms = UnityEngine.Object.FindObjectsByType<RoomNode>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        Material spriteLitMat = LoadUrpSpriteLitMaterial();

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Sync 6 Cutaway Rooms (Floor, Scale, Doors, Spawns)");
        int undoGroup = Undo.GetCurrentGroup();

        StringBuilder report = new StringBuilder(1536);
        report.AppendLine($"[SyncCutawayRoomsUtility] Tổng kết đồng bộ 6 phòng cắt ngang 2D trên Scene '{activeScene.name}':");

        int syncedRoomCount = 0;
        List<string> missingRooms = new List<string>();

        for (int i = 0; i < InteriorRooms.Length; i++)
        {
            InteriorRoomSpec spec = InteriorRooms[i];
            RoomNode room = FindMatchingRoom(allRooms, activeScene, spec.ObjectName, spec.FallbackRoomId);
            if (room == null)
            {
                missingRooms.Add(spec.ObjectName);
                continue;
            }

            // 1. Chuẩn hóa vạch sàn, biên đi bộ & tỉ lệ nhân vật trên RoomNode
            ApplyRoomBoundsAndScale(room, spec.CharacterScale);

            // 2. Đảm bảo Background nhận ánh sáng Light 2D (Sprite-Lit-Default) & vừa khít khung 16:9
            string bgStatus = SyncRoomBackground(room, spriteLitMat);

            // 3. Cập nhật vị trí cục bộ cửa, vật thể tương tác & điểm Spawn theo từng phòng
            int movedCount = SyncRoomLayoutObjects(room, spec.ObjectName);

            // 4. Đồng bộ mọi Spawn_* còn lại (hoặc gắn trong RoomNode.SpawnPoints) về đúng Y = -3.9f
            int extraSpawnsSynced = SyncRemainingSpawnsToFloor(room);

            syncedRoomCount++;
            report.AppendLine(
                $"- {room.name} ({room.RoomId}): floorY={CutawayFloorLocalY:0.0}f, X=[{CutawayMinLocalX:0.0}f, {CutawayMaxLocalX:0.0}f], " +
                $"charScale={spec.CharacterScale:0.00}f | BG: {bgStatus} | Đã căn {movedCount} đối tượng, đồng bộ sàn {extraSpawnsSynced} Spawn_*."
            );
        }

        if (syncedRoomCount == 0)
        {
            Undo.CollapseUndoOperations(undoGroup);
            Debug.LogWarning(
                $"[SyncCutawayRoomsUtility] Không tìm thấy phòng nội thất nào trong Scene '{activeScene.name}'. " +
                "Hãy mở SampleScene rồi chạy lại menu này."
            );
            return;
        }

        // 5. Tái sử dụng trực tiếp hàm public của DetentionRoomLayoutUtility để kéo dài BoxCollider2D chạm sàn mới (-3.9f)
        //    Gọi trước CollapseUndoOperations để toàn bộ thay đổi gộp chung thành 1 bước Undo (Ctrl + Z)
        DetentionRoomLayoutUtility.AutoExtendCollidersToFloor();

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(activeScene);

        if (missingRooms.Count > 0)
        {
            report.AppendLine($"- Phòng không tìm thấy ({missingRooms.Count}): {string.Join(", ", missingRooms)}");
        }

        if (spriteLitMat == null)
        {
            report.AppendLine("- Lưu ý: Không nạp được Material 'Sprite-Lit-Default' của URP 2D; vui lòng kiểm tra lại URP package.");
        }

        report.Append("=> Đã tự động kéo dài BoxCollider2D chạm sàn cho cả 6 phòng. Hãy bấm Ctrl + S để lưu Scene!");
        Debug.Log(report.ToString());
    }

    // ================= 1. CHUẨN HÓA SÀN, BIÊN ĐI BỘ, TỈ LỆ & BACKGROUND =================

    private static void ApplyRoomBoundsAndScale(RoomNode room, float characterScale)
    {
        Undo.RecordObject(room, $"Sync Cutaway Limits & Scale on {room.name}");
        room.floorLocalY = CutawayFloorLocalY;
        room.minLocalX = CutawayMinLocalX;
        room.maxLocalX = CutawayMaxLocalX;
        room.characterScale = characterScale;
        EditorUtility.SetDirty(room);
    }

    private static string SyncRoomBackground(RoomNode room, Material spriteLitMat)
    {
        Transform bgTransform = room.transform.Find(BackgroundChildName);
        SpriteRenderer sr = bgTransform != null ? bgTransform.GetComponent<SpriteRenderer>() : null;
        if (sr == null)
        {
            return "thiếu Background/SpriteRenderer";
        }

        // Đảm bảo dùng shader URP 2D Sprite-Lit-Default để nền nhận ánh sáng đèn pin & Global Light 2D
        bool materialChanged = false;
        bool isAlreadySpriteLit = sr.sharedMaterial != null
                                  && sr.sharedMaterial.shader != null
                                  && string.Equals(sr.sharedMaterial.shader.name, UrpSpriteLitShaderName, StringComparison.Ordinal);

        if (!isAlreadySpriteLit && spriteLitMat != null)
        {
            Undo.RecordObject(sr, $"Assign Sprite-Lit-Default to {room.name}/Background");
            sr.sharedMaterial = spriteLitMat;
            EditorUtility.SetDirty(sr);
            materialChanged = true;
        }

        // Tự tính hệ số phóng đồng đều từ sr.sprite.bounds (chưa nhân localScale) để chạy lặp lại luôn chuẩn xác 16:9 (17.78 x 10)
        string scaleNote = "thiếu Sprite";
        if (sr.sprite != null)
        {
            Bounds spriteBounds = sr.sprite.bounds;
            if (spriteBounds.size.x > 0.0001f && spriteBounds.size.y > 0.0001f)
            {
                float scaleFactor = Mathf.Max(
                    TargetBackgroundWidth / spriteBounds.size.x,
                    TargetBackgroundHeight / spriteBounds.size.y
                );

                Undo.RecordObject(bgTransform, $"Fit {room.name}/Background to 16:9");
                bgTransform.localPosition = Vector3.zero;
                bgTransform.localScale = new Vector3(scaleFactor, scaleFactor, 1f);
                EditorUtility.SetDirty(bgTransform);
                scaleNote = $"fit 16:9 (scale={scaleFactor:0.###})";
            }
        }

        string matNote = isAlreadySpriteLit
            ? "Sprite-Lit OK"
            : (materialChanged ? "đã chuyển Sprite-Lit" : "chưa gán Sprite-Lit");

        return $"{matNote}, {scaleNote}";
    }

    // ================= 2. BỐ CỤC TỌA ĐỘ CỬA, VẬT THỂ TƯƠNG TÁC & SPAWN 6 PHÒNG =================

    private static int SyncRoomLayoutObjects(RoomNode room, string roomKey)
    {
        int moved = 0;

        if (string.Equals(roomKey, "Room_SanhChinh", StringComparison.OrdinalIgnoreCase))
        {
            // Sảnh Chính: Cửa Phòng Kho (trái) -> Chìa khóa trên quầy -> Cầu thang lên Hành Lang (giữa) -> Cửa Phòng Cô Chủ (phải)
            moved += MoveDoor(room, new Vector3(-7.0f, -1.2f, 0f), IdPhongKho, "Door_To_PhongKho");
            moved += MoveSpawns(room, new Vector3(-6.0f, CutawayFloorLocalY, 0f), "From_PhongKho", "Spawn_FromPhongKho");

            moved += MoveFirstMatchingObject(room, new Vector3(-3.8f, -1.8f, 0f), "Pickup_Ch1_ChiaKhoaKho");

            moved += MoveDoor(room, new Vector3(0.0f, -1.0f, 0f), IdHanhLang, "Door_To_HanhLang");
            moved += MoveSpawns(room, new Vector3(0.0f, CutawayFloorLocalY, 0f), "From_HanhLang", "Spawn_FromHanhLang");
            moved += MoveSpawns(room, new Vector3(-1.8f, CutawayFloorLocalY, 0f), "Default", "Spawn_Default");

            moved += MoveDoor(room, new Vector3(6.8f, -1.2f, 0f), IdPhongCoChu, "Door_To_PhongCoChu", "Door_To_PhongNgu");
            moved += MoveSpawns(room, new Vector3(5.8f, CutawayFloorLocalY, 0f), "From_PhongCoChu", "Spawn_FromPhongCoChu");
        }
        else if (string.Equals(roomKey, "Room_PhongKho", StringComparison.OrdinalIgnoreCase))
        {
            // Phòng Kho: Mẩu báo cháy xém trên bàn trái -> Hộp cầu chì giữa tường -> Cửa ra Sảnh Chính bên phải
            moved += MoveFirstMatchingObject(room, new Vector3(-4.2f, -2.0f, 0f), "Pickup_MauBao_ChayXem", "Interact_MauBao_ChayXem");
            moved += MoveFuseBoxObject(room, new Vector3(0.0f, -0.8f, 0f));

            moved += MoveDoor(room, new Vector3(6.8f, -1.2f, 0f), IdSanhChinh, "Door_To_SanhChinh");
            moved += MoveSpawns(room, new Vector3(5.8f, CutawayFloorLocalY, 0f), "From_SanhChinh", "Spawn_FromSanhChinh");
            moved += MoveSpawns(room, new Vector3(5.8f, CutawayFloorLocalY, 0f), "Default", "Spawn_Default");
        }
        else if (string.Equals(roomKey, "Room_PhongCoChu", StringComparison.OrdinalIgnoreCase))
        {
            // Phòng Cô Chủ: Cửa ra mép trái -> Nhật ký trên bàn viết giữa-phải -> Két sắt / tủ hồ sơ keypad bên phải
            moved += MoveDoor(room, new Vector3(-6.8f, -1.2f, 0f), IdSanhChinh, "Door_To_SanhChinh", "Door_To_HanhLang");
            moved += MoveSpawns(room, new Vector3(-5.8f, CutawayFloorLocalY, 0f), "From_SanhChinh", "Spawn_FromSanhChinh", "Spawn_FromHanhLang");
            moved += MoveSpawns(room, new Vector3(-5.8f, CutawayFloorLocalY, 0f), "Default", "Spawn_Default");

            moved += MoveFirstMatchingObject(room, new Vector3(2.2f, -1.8f, 0f), "Interact_NhatKy_CoChu");
            moved += MoveFirstMatchingObject(room, new Vector3(6.4f, -2.2f, 0f), "TuHoSo_Keypad");
        }
        else if (string.Equals(roomKey, "Room_HanhLang", StringComparison.OrdinalIgnoreCase))
        {
            // Hành Lang Tầng 2: Cửa Phòng Ngủ (trái) -> Cầu thang xuống Sảnh Chính (giữa) -> Cửa Phòng Y Tế (phải)
            moved += MoveDoor(room, new Vector3(-6.0f, -1.2f, 0f), IdPhongNgu, "Door_To_PhongNgu", "Door_ToPhongNgu");
            moved += MoveSpawns(room, new Vector3(-5.2f, CutawayFloorLocalY, 0f), "From_PhongNgu", "Spawn_FromPhongNgu");

            moved += MoveDoor(room, new Vector3(0.0f, -1.2f, 0f), IdSanhChinh, "Door_To_SanhChinh");
            moved += MoveSpawns(room, new Vector3(0.0f, CutawayFloorLocalY, 0f), "From_SanhChinh", "Spawn_FromSanhChinh");
            moved += MoveSpawns(room, new Vector3(0.0f, CutawayFloorLocalY, 0f), "Default", "Spawn_Default");

            moved += MoveDoor(room, new Vector3(6.0f, -1.2f, 0f), IdPhongYTe, "Door_To_PhongYTe");
            moved += MoveSpawns(room, new Vector3(5.2f, CutawayFloorLocalY, 0f), "From_PhongYTe", "Spawn_FromPhongYTe");
        }
        else if (string.Equals(roomKey, "Room_PhongNgu", StringComparison.OrdinalIgnoreCase))
        {
            // Phòng Ngủ: Cửa ra Hành Lang bên trái -> Giường cổ sát tường ở chính giữa
            moved += MoveDoor(room, new Vector3(-6.8f, -1.2f, 0f), IdHanhLang, "Door_To_HanhLang", "Door_To_SanhChinh", "Door_ToHanhLang");
            moved += MoveSpawns(room, new Vector3(-5.8f, CutawayFloorLocalY, 0f), "From_HanhLang", "Spawn_FromHanhLang");
            moved += MoveSpawns(room, new Vector3(-5.8f, CutawayFloorLocalY, 0f), "Default", "Spawn_Default");

            moved += MoveFirstMatchingObject(room, new Vector3(0.0f, -2.0f, 0f), "Interact_GiuongNgu");
        }
        else if (string.Equals(roomKey, "Room_PhongYTe", StringComparison.OrdinalIgnoreCase))
        {
            // Phòng Y Tế: Tủ thuốc kính gỗ bên phải-giữa -> Cửa ra Hành Lang mép phải
            moved += MoveMedicineCabinetObject(room, new Vector3(2.2f, -0.8f, 0f));

            moved += MoveDoor(room, new Vector3(6.8f, -1.2f, 0f), IdHanhLang, "Door_To_HanhLang");
            moved += MoveSpawns(room, new Vector3(5.8f, CutawayFloorLocalY, 0f), "From_HanhLang", "Spawn_FromHanhLang");
            moved += MoveSpawns(room, new Vector3(5.8f, CutawayFloorLocalY, 0f), "Default", "Spawn_Default");
        }

        return moved;
    }

    // ================= 3. ĐỒNG BỘ MỌI SPAWN_* CÒN LẠI VỀ SÀN Y = -3.9f =================

    private static int SyncRemainingSpawnsToFloor(RoomNode room)
    {
        int synced = 0;
        HashSet<Transform> processed = new HashSet<Transform>();
        Transform[] descendants = room.GetComponentsInChildren<Transform>(true);

        for (int i = 0; i < descendants.Length; i++)
        {
            Transform tr = descendants[i];
            if (tr == null || tr == room.transform) continue;
            if (!tr.name.StartsWith("Spawn_", StringComparison.OrdinalIgnoreCase)) continue;

            if (SyncSpawnYToFloor(tr, room, processed))
            {
                synced++;
            }
        }

        // Bổ sung quét danh sách SpawnPoints đăng ký trên RoomNode phòng trường hợp đặt tên không có tiền tố Spawn_
        if (room.SpawnPoints != null)
        {
            for (int i = 0; i < room.SpawnPoints.Count; i++)
            {
                RoomSpawnPoint entry = room.SpawnPoints[i];
                if (entry == null || entry.point == null || entry.point == room.transform) continue;

                if (SyncSpawnYToFloor(entry.point, room, processed))
                {
                    synced++;
                }
            }
        }

        return synced;
    }

    private static bool SyncSpawnYToFloor(Transform spawnTr, RoomNode room, HashSet<Transform> processed)
    {
        if (spawnTr == null || !processed.Add(spawnTr))
        {
            return false;
        }

        Undo.RecordObject(spawnTr, $"Sync Spawn Y on {room.name}/{spawnTr.name}");
        if (spawnTr.parent == room.transform)
        {
            Vector3 lp = spawnTr.localPosition;
            spawnTr.localPosition = new Vector3(lp.x, CutawayFloorLocalY, 0f);
        }
        else
        {
            Vector3 wp = spawnTr.position;
            spawnTr.position = new Vector3(wp.x, room.GetWorldFloorY(), 0f);
        }

        EditorUtility.SetDirty(spawnTr);
        return true;
    }

    // ================= HÀM TIỆN ÍCH TÌM KIẾM & DỊCH CHUYỂN AN TOÀN (DRY) =================

    private static int MoveDoor(RoomNode room, Vector3 targetLocalPos, string preferredTargetRoomId, params string[] candidateNames)
    {
        RoomDoor[] doors = room.GetComponentsInChildren<RoomDoor>(true);
        RoomDoor matched = null;

        // Ưu tiên cửa đang bật (activeSelf) khớp đúng tên ứng viên (tránh chọn nhầm cửa cũ đã tắt)
        matched = FindDoorByNames(doors, candidateNames, requireActive: true);

        // Fallback theo targetRoomId trên RoomDoor đang bật
        if (matched == null && !string.IsNullOrEmpty(preferredTargetRoomId))
        {
            matched = FindDoorByTargetRoomId(doors, preferredTargetRoomId, requireActive: true);
        }

        // Fallback cuối cùng: kể cả cửa đang tắt nếu không có bản active nào khớp
        if (matched == null)
        {
            matched = FindDoorByNames(doors, candidateNames, requireActive: false);
        }

        if (matched == null && !string.IsNullOrEmpty(preferredTargetRoomId))
        {
            matched = FindDoorByTargetRoomId(doors, preferredTargetRoomId, requireActive: false);
        }

        if (matched == null)
        {
            return 0;
        }

        SetTransformLocalPosition(matched.transform, room, targetLocalPos);
        return 1;
    }

    private static RoomDoor FindDoorByNames(RoomDoor[] doors, string[] names, bool requireActive)
    {
        if (names == null || names.Length == 0) return null;

        for (int n = 0; n < names.Length; n++)
        {
            string targetName = names[n];
            if (string.IsNullOrEmpty(targetName)) continue;

            for (int i = 0; i < doors.Length; i++)
            {
                RoomDoor door = doors[i];
                if (door == null) continue;
                if (requireActive && !door.gameObject.activeSelf) continue;

                if (string.Equals(door.gameObject.name, targetName, StringComparison.OrdinalIgnoreCase))
                {
                    return door;
                }
            }
        }

        return null;
    }

    private static RoomDoor FindDoorByTargetRoomId(RoomDoor[] doors, string targetRoomId, bool requireActive)
    {
        for (int i = 0; i < doors.Length; i++)
        {
            RoomDoor door = doors[i];
            if (door == null) continue;
            if (requireActive && !door.gameObject.activeSelf) continue;

            SerializedObject doorSO = new SerializedObject(door);
            SerializedProperty targetProp = doorSO.FindProperty("targetRoomId");
            if (targetProp != null && string.Equals(targetProp.stringValue, targetRoomId, StringComparison.OrdinalIgnoreCase))
            {
                return door;
            }
        }

        return null;
    }

    private static int MoveSpawns(RoomNode room, Vector3 targetLocalPos, string spawnId, params string[] candidateNames)
    {
        HashSet<Transform> movedTargets = new HashSet<Transform>();

        // 1. Dịch chuyển đúng Transform đang được đăng ký theo spawnId trong RoomNode.SpawnPoints
        if (!string.IsNullOrEmpty(spawnId) && room.SpawnPoints != null)
        {
            for (int i = 0; i < room.SpawnPoints.Count; i++)
            {
                RoomSpawnPoint entry = room.SpawnPoints[i];
                if (entry == null || entry.point == null || entry.point == room.transform) continue;

                if (string.Equals(entry.spawnId, spawnId, StringComparison.OrdinalIgnoreCase) && movedTargets.Add(entry.point))
                {
                    SetTransformLocalPosition(entry.point, room, targetLocalPos);
                }
            }
        }

        // 2. Đồng thời dịch chuyển các object con khớp tên ứng viên đang bật (tránh bỏ sót nếu chưa nối trong danh sách)
        if (candidateNames != null && candidateNames.Length > 0)
        {
            Transform[] descendants = room.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < descendants.Length; i++)
            {
                Transform tr = descendants[i];
                if (tr == null || tr == room.transform || !tr.gameObject.activeSelf) continue;

                for (int n = 0; n < candidateNames.Length; n++)
                {
                    if (string.Equals(tr.name, candidateNames[n], StringComparison.OrdinalIgnoreCase) && movedTargets.Add(tr))
                    {
                        SetTransformLocalPosition(tr, room, targetLocalPos);
                        break;
                    }
                }
            }
        }

        return movedTargets.Count;
    }

    private static int MoveFuseBoxObject(RoomNode room, Vector3 targetLocalPos)
    {
        Transform matched = FindBestTransformByNames(room.transform, "Interact_FuseBox", "Interact_HopCauChi");
        if (matched == null)
        {
            // Fallback tìm theo component Chapter1PuzzleInteractable có puzzleType == FuseBox
            matched = FindPuzzleInteractableByType(room, Chapter1PuzzleInteractable.PuzzleType.FuseBox);
        }

        if (matched == null)
        {
            return 0;
        }

        SetTransformLocalPosition(matched, room, targetLocalPos);
        return 1;
    }

    private static int MoveMedicineCabinetObject(RoomNode room, Vector3 targetLocalPos)
    {
        Transform matched = FindBestTransformByNames(room.transform, "Interact_TuThuoc");
        if (matched == null)
        {
            // Fallback tìm theo component Chapter1PuzzleInteractable có puzzleType == MedicineCabinet
            matched = FindPuzzleInteractableByType(room, Chapter1PuzzleInteractable.PuzzleType.MedicineCabinet);
        }

        if (matched == null)
        {
            return 0;
        }

        SetTransformLocalPosition(matched, room, targetLocalPos);
        return 1;
    }

    private static Transform FindPuzzleInteractableByType(RoomNode room, Chapter1PuzzleInteractable.PuzzleType expectedType)
    {
        Chapter1PuzzleInteractable[] puzzles = room.GetComponentsInChildren<Chapter1PuzzleInteractable>(true);
        Transform inactiveFallback = null;

        for (int i = 0; i < puzzles.Length; i++)
        {
            Chapter1PuzzleInteractable puzzle = puzzles[i];
            if (puzzle == null) continue;

            SerializedObject puzzleSO = new SerializedObject(puzzle);
            SerializedProperty typeProp = puzzleSO.FindProperty("puzzleType");
            if (typeProp == null || typeProp.enumValueIndex != (int)expectedType) continue;

            if (puzzle.gameObject.activeSelf)
            {
                return puzzle.transform;
            }

            if (inactiveFallback == null)
            {
                inactiveFallback = puzzle.transform;
            }
        }

        return inactiveFallback;
    }

    private static int MoveFirstMatchingObject(RoomNode room, Vector3 targetLocalPos, params string[] candidateNames)
    {
        Transform matched = FindBestTransformByNames(room.transform, candidateNames);
        if (matched == null)
        {
            return 0;
        }

        SetTransformLocalPosition(matched, room, targetLocalPos);
        return 1;
    }

    private static Transform FindBestTransformByNames(Transform roomRoot, params string[] candidateNames)
    {
        if (roomRoot == null || candidateNames == null || candidateNames.Length == 0)
        {
            return null;
        }

        Transform[] descendants = roomRoot.GetComponentsInChildren<Transform>(true);
        Transform inactiveFallback = null;

        for (int n = 0; n < candidateNames.Length; n++)
        {
            string targetName = candidateNames[n];
            if (string.IsNullOrEmpty(targetName)) continue;

            for (int i = 0; i < descendants.Length; i++)
            {
                Transform tr = descendants[i];
                if (tr == null || tr == roomRoot) continue;
                if (!string.Equals(tr.name, targetName, StringComparison.OrdinalIgnoreCase)) continue;

                if (tr.gameObject.activeSelf)
                {
                    return tr;
                }

                if (inactiveFallback == null)
                {
                    inactiveFallback = tr;
                }
            }
        }

        return inactiveFallback;
    }

    private static void SetTransformLocalPosition(Transform target, RoomNode room, Vector3 roomLocalPos)
    {
        // Luôn giữ Z = 0 theo chuẩn 2D và hỗ trợ đúng kể cả khi object nằm trong container con của phòng
        Vector3 cleanRoomLocal = new Vector3(roomLocalPos.x, roomLocalPos.y, 0f);
        Undo.RecordObject(target, $"Move {room.name}/{target.name} to Cutaway Layout");

        if (target.parent == room.transform)
        {
            target.localPosition = cleanRoomLocal;
        }
        else
        {
            Vector3 worldPos = room.transform.TransformPoint(cleanRoomLocal);
            target.position = new Vector3(worldPos.x, worldPos.y, 0f);
        }

        EditorUtility.SetDirty(target);
    }

    private static RoomNode FindMatchingRoom(RoomNode[] allRooms, Scene activeScene, string objectName, string fallbackRoomId)
    {
        for (int i = 0; i < allRooms.Length; i++)
        {
            RoomNode room = allRooms[i];
            if (room == null || room.gameObject.scene != activeScene) continue;

            if (string.Equals(room.gameObject.name, objectName, StringComparison.OrdinalIgnoreCase))
            {
                return room;
            }
        }

        for (int i = 0; i < allRooms.Length; i++)
        {
            RoomNode room = allRooms[i];
            if (room == null || room.gameObject.scene != activeScene) continue;

            if (string.Equals(room.RoomId, fallbackRoomId, StringComparison.OrdinalIgnoreCase))
            {
                return room;
            }
        }

        return null;
    }

    private static Material LoadUrpSpriteLitMaterial()
    {
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(UrpSpriteLitMaterialPath);
        if (mat != null)
        {
            return mat;
        }

        // Fallback quét toàn bộ project/packages theo tên Material Sprite-Lit-Default
        string[] guids = AssetDatabase.FindAssets("Sprite-Lit-Default t:Material");
        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            Material candidate = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (candidate != null)
            {
                return candidate;
            }
        }

        return null;
    }
}
#endif
