using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// Công cụ Debug chỉ chạy trong Unity Editor (#if UNITY_EDITOR) giúp nhảy nhanh tới bất kỳ phòng / ngày / cờ cốt truyện nào
/// để kiểm thử trực tiếp (VD: test Ngày 4 Vân Nguyệt sốt nằm giường trong Room_PhongNgu) mà không cần chơi lại từ đầu.
/// Mặc định enableDebugJump = false để hoàn toàn không ảnh hưởng luồng chơi bình thường và tuyệt đối không chạy trong bản Build.
/// </summary>
public class DebugStoryJump : MonoBehaviour
{
    [Header("Kích hoạt nhảy mốc Debug (Chỉ chạy trong Editor)")]
    [Tooltip("Bắt buộc để false mặc định khi không test. Bật true để tự động nhảy mốc sau 1 frame lúc bấm Play trong Editor.")]
    [SerializeField] private bool enableDebugJump = false;

    [Header("Phòng & Điểm xuất hiện đích")]
    [Tooltip("Mã RoomId (VD: Ch1_PhongNgu) hoặc tên GameObject phòng (VD: Room_PhongNgu) muốn dịch chuyển tức thì tới.")]
    [SerializeField] private string targetRoomId = "Room_PhongNgu";

    [Tooltip("Mã SpawnPoint trong phòng đích (VD: Default, From_HanhLang).")]
    [SerializeField] private string targetSpawnId = "Default";

    [Header("Ngày & Cờ cốt truyện cần bật")]
    [Tooltip("Ngày mục tiêu ghi vào GameStateManager.Data.currentDay (<= 0 nếu không thay đổi).")]
    [SerializeField] private int targetDay = 4;

    [Tooltip("Danh sách cờ cốt truyện sẽ được bật (true) trong GameStateManager (VD: Bat_Dau_Tim_Thuoc).")]
    [SerializeField] private string[] flagsToActivate = { "Bat_Dau_Tim_Thuoc" };

    [Header("Tùy chọn cắt cảnh mở đầu")]
    [Tooltip("Bật (true) để tự động bỏ qua hội thoại / StoryCard mở đầu nếu Chapter1Director đang phát lúc Start().")]
    [SerializeField] private bool skipIntroDialogue = true;

#if UNITY_EDITOR
    private void Start()
    {
        if (!enableDebugJump)
        {
            return;
        }

        StartCoroutine(DebugJumpAfterInitializationRoutine());
    }

    private IEnumerator DebugJumpAfterInitializationRoutine()
    {
        // Đợi 1 frame để GameStateManager, RoomTransitionManager, Chapter1Director và các NpcPoseStateController hoàn tất Awake/Start
        yield return null;

        // 1. Nạp toàn bộ cờ cốt truyện & đặt ngày mục tiêu vào GameStateManager
        int activatedFlagCount = ApplyFlagsAndDayToGameState();

        // 2. Bỏ qua hội thoại / StoryCard mở đầu nếu Chapter1Director tự chạy lúc Start()
        if (skipIntroDialogue)
        {
            SkipActiveIntroCutsceneIfAny();
        }

        // 3. Giải mã tên phòng (hỗ trợ cả "Room_PhongNgu" lẫn "Ch1_PhongNgu") và dịch chuyển tức thì
        string resolvedRoomId = ResolveTargetRoomId(targetRoomId);
        string safeSpawnId = string.IsNullOrWhiteSpace(targetSpawnId) ? "Default" : targetSpawnId.Trim();

        if (RoomTransitionManager.Instance != null && !string.IsNullOrEmpty(resolvedRoomId))
        {
            RoomTransitionManager.Instance.TeleportImmediate(resolvedRoomId, safeSpawnId);
        }
        else
        {
            Debug.LogWarning($"[DebugStoryJump] Không thể dịch chuyển tới '{targetRoomId}' (RoomTransitionManager thiếu hoặc phòng không tồn tại).");
        }

        // Bảo đảm MainCharacter hiện lại & mở khóa di chuyển FreeRoam nếu vừa ngắt cắt cảnh ngoại cảnh
        if (skipIntroDialogue)
        {
            EnsurePlayerVisibleAndFreeRoam();
        }

        // 4. Đồng bộ lại ánh sáng cúp điện / ban ngày và toàn bộ hiển thị + tư thế NPC
        SyncLightingAndNpcs();

        string flagSummary = (flagsToActivate != null && flagsToActivate.Length > 0)
            ? string.Join(", ", flagsToActivate)
            : "(không có)";
        Debug.Log(
            $"[DebugStoryJump] Đã nhảy tới phòng '{resolvedRoomId}' (spawn='{safeSpawnId}', day={targetDay}) " +
            $"và bật {activatedFlagCount} cờ: [{flagSummary}]."
        );
    }

    private int ApplyFlagsAndDayToGameState()
    {
        GameStateManager gsm = GameStateManager.Instance;
        if (gsm == null)
        {
            Debug.LogWarning("[DebugStoryJump] Không tìm thấy GameStateManager.Instance trong Scene.");
            return 0;
        }

        if (targetDay > 0 && gsm.Data != null)
        {
            gsm.Data.currentDay = targetDay;
        }

        int count = 0;
        if (flagsToActivate != null)
        {
            for (int i = 0; i < flagsToActivate.Length; i++)
            {
                string flag = flagsToActivate[i];
                if (string.IsNullOrWhiteSpace(flag)) continue;

                gsm.SetPuzzleState(flag.Trim(), true);
                count++;
            }
        }

        return count;
    }

    private static void SkipActiveIntroCutsceneIfAny()
    {
        // Ngắt StoryCard mở đầu (nếu đang hiện) bằng cách bật/tắt ngắn để OnDisable dọn Coroutine & CanvasGroup
        if (StoryCardUIController.Instance != null && StoryCardUIController.Instance.IsShowing)
        {
            StoryCardUIController.Instance.gameObject.SetActive(false);
            StoryCardUIController.Instance.gameObject.SetActive(true);
        }

        // Ngắt hộp thoại mở đầu nếu DialogueManager đang hoạt động
        if (DialogueManager.Instance != null && DialogueManager.Instance.IsDialogueActive)
        {
            DialogueManager.Instance.EndDialogue();
        }
    }

    private static void EnsurePlayerVisibleAndFreeRoam()
    {
        PlayerController player = FindFirstObjectByType<PlayerController>(FindObjectsInactive.Include);
        if (player != null)
        {
            SpriteRenderer[] renderers = player.GetComponentsInChildren<SpriteRenderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] != null)
                {
                    renderers[i].enabled = true;
                }
            }
        }

        if (GameStateManager.Instance != null)
        {
            GameStateManager.Instance.ChangeState(GameState.FreeRoam);
        }
    }

    private static string ResolveTargetRoomId(string rawRoomId)
    {
        if (string.IsNullOrWhiteSpace(rawRoomId))
        {
            return string.Empty;
        }

        string trimmed = rawRoomId.Trim();
        if (RoomTransitionManager.Instance != null && RoomTransitionManager.Instance.HasRoom(trimmed))
        {
            return trimmed;
        }

        // Cho phép nhập trực tiếp tên GameObject phòng (VD: "Room_PhongNgu") -> tự ánh xạ sang RoomNode.RoomId ("Ch1_PhongNgu")
        RoomNode[] rooms = FindObjectsByType<RoomNode>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < rooms.Length; i++)
        {
            RoomNode room = rooms[i];
            if (room == null) continue;

            if (string.Equals(room.gameObject.name, trimmed, StringComparison.OrdinalIgnoreCase)
                || string.Equals(room.RoomId, trimmed, StringComparison.OrdinalIgnoreCase))
            {
                return room.RoomId;
            }
        }

        return trimmed;
    }

    private static void SyncLightingAndNpcs()
    {
        if (PowerOutageLightingController.Instance != null)
        {
            PowerOutageLightingController.Instance.SyncFromGameState(instant: true);
        }

        // Khôi phục đúng trạng thái EscortFollower & ẩn/hiện Vân Nguyệt bản tĩnh theo Ch1_EscortingVanNguyet / Ch1_EscortedVanNguyet
        if (Chapter1Director.Instance != null)
        {
            Chapter1Director.Instance.SyncEscortFollowerStateFromGameState();
        }

        NpcStoryVisibility[] visibilities = FindObjectsByType<NpcStoryVisibility>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < visibilities.Length; i++)
        {
            if (visibilities[i] != null)
            {
                visibilities[i].RefreshVisibility();
            }
        }

        NpcPoseStateController[] poseControllers = FindObjectsByType<NpcPoseStateController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < poseControllers.Length; i++)
        {
            if (poseControllers[i] != null)
            {
                poseControllers[i].RefreshPose();
            }
        }
    }
#endif
}
