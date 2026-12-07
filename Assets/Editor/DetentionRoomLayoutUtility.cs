#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Công cụ Unity Editor hỗ trợ bố cục 2D Side-Scrolling kiểu Detention cho 6 phòng nội thất biệt thự:
/// - Menu 11: Tự động reset chuẩn và kéo dài cạnh dưới BoxCollider2D của các vật thể tương tác phủ xuống mặt sàn
///   (GetWorldFloorY() - 0.3f) mà vẫn giữ nguyên Transform.position và cạnh trên.
///   (Cơ chế ẩn/hiện placeholder đã thống nhất hoàn toàn bằng Alpha tại FixInteractablesSortingUtility.cs).
/// </summary>
public static class DetentionRoomLayoutUtility
{
    private const float FloorColliderMargin = 0.3f;
    private const float MinValidScaleAbs = 0.0001f;
    private const float MinPreservedWidth = 0.2f;
    private const float DefaultColliderSize = 1.5f;
    private const float MinSpriteBaseHeight = 1.0f;

    private readonly struct InteriorRoomTarget
    {
        public readonly string ObjectName;
        public readonly string FallbackRoomId;

        public InteriorRoomTarget(string objectName, string fallbackRoomId)
        {
            ObjectName = objectName;
            FallbackRoomId = fallbackRoomId;
        }
    }

    // Danh sách cố định 6 phòng nội thất biệt thự Chương 1
    private static readonly InteriorRoomTarget[] InteriorRooms =
    {
        new InteriorRoomTarget("Room_SanhChinh",  "Ch1_SanhChinh"),
        new InteriorRoomTarget("Room_PhongNgu",   "Ch1_PhongNgu"),
        new InteriorRoomTarget("Room_HanhLang",   "Ch1_HanhLang"),
        new InteriorRoomTarget("Room_PhongKho",   "Ch1_PhongKho"),
        new InteriorRoomTarget("Room_PhongCoChu", "Ch1_PhongCoChu"),
        new InteriorRoomTarget("Room_PhongYTe",   "Ch1_PhongYTe")
    };

    // Đánh lại số thứ tự 11 (priority = 11) liền mạch sau 2 menu Hide/Show Alpha của FixInteractablesSortingUtility
    [MenuItem("Vong Nguyet/Art/11. Auto-Extend Colliders to Floor (6 Interior Rooms)", false, 11)]
    public static void AutoExtendCollidersToFloor()
    {
        Scene activeScene = EditorSceneManager.GetActiveScene();
        if (!activeScene.IsValid())
        {
            Debug.LogWarning("[DetentionRoomLayoutUtility] Không có Scene hợp lệ nào đang mở.");
            return;
        }

        List<RoomNode> interiorRoomNodes = FindSixInteriorRooms(activeScene, out List<string> missingRooms);
        if (interiorRoomNodes.Count == 0)
        {
            Debug.LogWarning(
                $"[DetentionRoomLayoutUtility] Không tìm thấy phòng nội thất nào trong Scene '{activeScene.name}'. " +
                "Hãy mở SampleScene rồi chạy lại menu này."
            );
            return;
        }

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Reset and Auto-Extend Colliders to Floor (6 Interior Rooms)");
        int undoGroup = Undo.GetCurrentGroup();

        int resetTotalCount = 0;
        int extendedCount = 0;
        int resetNearFloorCount = 0;
        int skippedCount = 0;

        for (int r = 0; r < interiorRoomNodes.Count; r++)
        {
            RoomNode room = interiorRoomNodes[r];
            float targetBottomWorldY = room.GetWorldFloorY() - FloorColliderMargin;

            BoxCollider2D[] colliders = room.GetComponentsInChildren<BoxCollider2D>(true);
            for (int i = 0; i < colliders.Length; i++)
            {
                BoxCollider2D col = colliders[i];
                if (col == null || col.transform == room.transform)
                {
                    continue;
                }

                // Loại trừ Background, Floor_*, Wall_*, Spawn_* và chỉ lấy BoxCollider2D tương tác
                if (!IsQualifyingInteractableTransform(col.transform, room.transform))
                {
                    continue;
                }

                // Kiểm tra lossyScale.y trước khi tính toán để tránh lỗi chia cho 0
                Transform tr = col.transform;
                float signedScaleY = tr.lossyScale.y;
                float absScaleY = Mathf.Abs(signedScaleY);
                if (absScaleY < MinValidScaleAbs)
                {
                    skippedCount++;
                    continue;
                }

                // Bước 1: Ghi nhận Undo và tự động Reset BoxCollider2D về chuẩn gọn trước khi kéo sàn (Idempotent)
                Undo.RecordObject(col, "Reset and Auto-Extend Collider");

                // Luôn ép isTrigger = true để vật thể tương tác không biến thành tường cứng chặn nhân vật
                col.isTrigger = true;

                // Giữ nguyên chiều rộng đã căn tay trước đó; chỉ dùng mặc định 1.5f nếu quá hẹp (< 0.2f)
                float preservedWidth = col.size.x < MinPreservedWidth ? DefaultColliderSize : col.size.x;

                // Xác định chiều cao gốc từ SpriteRenderer (nếu có sprite), ngược lại dùng 1.5f
                SpriteRenderer sr = col.GetComponent<SpriteRenderer>();
                float baseHeight = (sr != null && sr.sprite != null)
                    ? Mathf.Max(MinSpriteBaseHeight, sr.sprite.bounds.size.y)
                    : DefaultColliderSize;

                // Reset về trạng thái gọn chuẩn quanh tâm vật thể để tránh lỗi thòng quá đáy khi dời vị trí
                col.offset = Vector2.zero;
                col.size = new Vector2(preservedWidth, baseHeight);

                // Bước 2: Tính mép trên & mép dưới hiện tại theo World Space rồi quyết định có cần kéo chạm sàn không
                float topWorldY = tr.position.y + (baseHeight * 0.5f) * absScaleY;
                float currentBottomWorldY = tr.position.y - (baseHeight * 0.5f) * absScaleY;

                if (currentBottomWorldY > targetBottomWorldY)
                {
                    // Vật thể nằm trên cao (VD: hộp cầu chì trên tường, chìa khóa trên bàn) -> kéo mép dưới chạm mặt sàn
                    float newWorldHeight = topWorldY - targetBottomWorldY;
                    float newCenterWorldY = (topWorldY + targetBottomWorldY) * 0.5f;

                    col.size = new Vector2(preservedWidth, newWorldHeight / absScaleY);
                    col.offset = new Vector2(0f, (newCenterWorldY - tr.position.y) / signedScaleY);
                    extendedCount++;
                }
                else
                {
                    // Vật thể đã nằm sát sàn -> giữ nguyên trạng thái gọn vừa reset (offset = 0, size.y = baseHeight)
                    resetNearFloorCount++;
                }

                EditorUtility.SetDirty(col);
                resetTotalCount++;
            }
        }

        Undo.CollapseUndoOperations(undoGroup);

        if (resetTotalCount > 0)
        {
            EditorSceneManager.MarkSceneDirty(activeScene);
        }

        string missingNote = missingRooms.Count > 0
            ? $"\n- Phòng không tìm thấy ({missingRooms.Count}): {string.Join(", ", missingRooms)}"
            : string.Empty;

        Debug.Log(
            $"[DetentionRoomLayoutUtility] Reset & Auto-Extend Colliders hoàn tất trên {interiorRoomNodes.Count}/{InteriorRooms.Length} phòng nội thất:\n" +
            $"- Tổng BoxCollider2D đã reset chuẩn & đồng bộ (isTrigger = true): {resetTotalCount}\n" +
            $"- Vật thể trên cao đã kéo mép dưới chạm sàn (GetWorldFloorY() - {FloorColliderMargin:0.0}f): {extendedCount}\n" +
            $"- Vật thể sát sàn giữ gọn theo kích thước gốc (offset = 0): {resetNearFloorCount}\n" +
            $"- Bỏ qua (lossyScale.y = 0): {skippedCount}" +
            missingNote +
            "\n=> Hãy bấm Ctrl + S để lưu Scene!"
        );
    }

    // ================= HÀM TIỆN ÍCH NỘI BỘ =================

    private static List<RoomNode> FindSixInteriorRooms(Scene activeScene, out List<string> missingRooms)
    {
        RoomNode[] allRooms = UnityEngine.Object.FindObjectsByType<RoomNode>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        List<RoomNode> foundRooms = new List<RoomNode>(InteriorRooms.Length);
        missingRooms = new List<string>();

        for (int i = 0; i < InteriorRooms.Length; i++)
        {
            InteriorRoomTarget target = InteriorRooms[i];
            RoomNode matched = FindMatchingRoom(allRooms, activeScene, target);
            if (matched != null)
            {
                foundRooms.Add(matched);
            }
            else
            {
                missingRooms.Add(target.ObjectName);
            }
        }

        return foundRooms;
    }

    private static RoomNode FindMatchingRoom(RoomNode[] allRooms, Scene activeScene, InteriorRoomTarget target)
    {
        // Ưu tiên khớp chính xác tên GameObject phòng (kể cả khi đang SetActive(false))
        for (int i = 0; i < allRooms.Length; i++)
        {
            RoomNode room = allRooms[i];
            if (room == null || room.gameObject.scene != activeScene) continue;

            if (string.Equals(room.gameObject.name, target.ObjectName, StringComparison.OrdinalIgnoreCase))
            {
                return room;
            }
        }

        // Fallback khớp theo RoomNode.RoomId
        for (int i = 0; i < allRooms.Length; i++)
        {
            RoomNode room = allRooms[i];
            if (room == null || room.gameObject.scene != activeScene) continue;

            if (string.Equals(room.RoomId, target.FallbackRoomId, StringComparison.OrdinalIgnoreCase))
            {
                return room;
            }
        }

        return null;
    }

    /// <summary>
    /// Lọc đối tượng tương tác / placeholder hợp lệ trong phòng:
    /// luôn giữ các object gắn script tương tác, đồng thời loại trừ Background, Spawn_* và khung sàn/tường greybox cũ.
    /// </summary>
    private static bool IsQualifyingInteractableTransform(Transform candidate, Transform roomRoot)
    {
        if (HasAnyInteractableComponent(candidate))
        {
            return true;
        }

        Transform cursor = candidate;
        while (cursor != null && cursor != roomRoot)
        {
            if (IsExcludedStructuralName(cursor.name))
            {
                return false;
            }
            cursor = cursor.parent;
        }

        return true;
    }

    private static bool HasAnyInteractableComponent(Transform target)
    {
        return target.GetComponent<RoomDoor>() != null
               || target.GetComponent<WorldItemPickup>() != null
               || target.GetComponent<Chapter1StoryInteractable>() != null
               || target.GetComponent<Chapter1PuzzleInteractable>() != null
               || target.GetComponent<KeypadInteractable>() != null
               || target.GetComponent<ItemLockPuzzle>() != null
               || target.GetComponent<DialogueTrigger>() != null;
    }

    private static bool IsExcludedStructuralName(string objectName)
    {
        if (string.IsNullOrEmpty(objectName)) return false;

        return string.Equals(objectName, "Background", StringComparison.OrdinalIgnoreCase)
               || objectName.StartsWith("Spawn_", StringComparison.OrdinalIgnoreCase)
               || string.Equals(objectName, "CameraBounds", StringComparison.OrdinalIgnoreCase)
               || string.Equals(objectName, "Floor", StringComparison.OrdinalIgnoreCase)
               || objectName.StartsWith("Floor_", StringComparison.OrdinalIgnoreCase)
               || objectName.StartsWith("Wall_", StringComparison.OrdinalIgnoreCase)
               || string.Equals(objectName, "RoomTitleLabel", StringComparison.OrdinalIgnoreCase);
    }
}
#endif
