using System;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Cửa chuyển phòng giữa các RoomNode trong cùng Scene.
/// Hỗ trợ cả phím tương tác PC (E) khi đứng trong vùng Trigger lẫn bấm chuột / chạm cảm ứng trực tiếp (Mobile).
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class RoomDoor : MonoBehaviour
{
    [Header("Phòng đích & Điểm xuất hiện")]
    [Tooltip("Mã roomId của phòng đích đã đăng ký trong RoomTransitionManager (VD: Ch1_HanhLang).")]
    [SerializeField] private string targetRoomId = "Ch1_HanhLang";

    [Tooltip("Mã spawnId nơi nhân vật sẽ đứng sau khi bước sang phòng đích (VD: From_PhongNgu hoặc Default).")]
    [SerializeField] private string targetSpawnPointId = "Default";

    [Header("Cài đặt tương tác (PC & Mobile)")]
    [Tooltip("Phím tương tác khi nhân vật đứng trong vùng Trigger của cửa trên PC.")]
    [SerializeField] private KeyCode interactKey = PCInputBindings.InteractKey;

    [Tooltip("Cho phép người chơi click chuột (PC) hoặc chạm trực tiếp (Mobile) lên Collider2D của cửa.")]
    [SerializeField] private bool allowDirectClickOrTouch = true;

    [Tooltip("Tầm tương tác tối đa (World Units) tính từ MainCharacter tới điểm gần nhất trên Collider2D của cửa.")]
    [SerializeField] private float maxInteractDistance = InteractionRangeUtility.DefaultMaxInteractDistance;

    [Header("Điều kiện mở khóa (Tùy chọn)")]
    [Tooltip("Mã puzzleId trong GameStateManager phải được giải trước mới cho đi qua. Để trống nếu cửa mở tự do.")]
    [SerializeField] private string requiredSolvedPuzzleId = string.Empty;

    [Tooltip("Tên trạng thái chuỗi xem là đã giải trong puzzleStages (mặc định: Solved).")]
    [SerializeField] private string requiredSolvedStageName = "Solved";

    [Tooltip("Cờ cốt truyện (bool PuzzleState) bắt buộc có trong GameStateManager mới cho qua (VD: Kham_Pha_Biet_Thu, Bat_Dau_Tim_Thuoc).")]
    [SerializeField] private string requiredPuzzleState = "";

    [Tooltip("Mã vật phẩm bắt buộc có trong InventoryManager để mở cửa (VD: Ch1_ChiaKhoaKho).")]
    [SerializeField] private string requiredItemId = "";

    [Tooltip("Cờ lưu trạng thái đã mở khóa vĩnh viễn trong GameStateManager (VD: Da_Mo_Phong_Kho). Nếu đã có cờ này sẽ bỏ qua mọi kiểm tra khóa.")]
    [SerializeField] private string unlockedStateKey = "";

    [Tooltip("Nếu bật (true), trừ 1 vật phẩm requiredItemId ngay lần đầu mở khóa thành công (chỉ áp dụng khi có unlockedStateKey chống Softlock).")]
    [SerializeField] private bool consumeRequiredItem = false;

    [Tooltip("Thông báo gợi ý hiển thị / ghi log khi cửa đang bị khóa.")]
    [SerializeField] private string lockedHintMessage = "Cửa đang bị khóa.";

    [Header("Sự kiện phản hồi (SFX / Hội thoại)")]
    [Tooltip("Phát khi cửa đang khóa vì câu đố điều kiện chưa được giải (gắn thoại báo khóa hoặc SFX lắc tay nắm).")]
    [SerializeField] private UnityEvent onDoorLocked;

    [Tooltip("Phát ngay trước khi bắt đầu Fade chuyển phòng (gắn SFX mở cửa / bước chân).")]
    [SerializeField] private UnityEvent onDoorEntered;

    [Header("Nhãn gợi ý nổi & Ẩn Placeholder")]
    [Tooltip("Nội dung hiển thị trên nhãn [E] nổi (VD: Sang Hành Lang). Để trống sẽ tự suy ra từ targetRoomId.")]
    [SerializeField] private string customPromptLabel = string.Empty;

    [Tooltip("Bật (true) sau khi đã căn xong vị trí trên tranh để ẩn ô vuông placeholder (alpha = 0) mà vẫn giữ BoxCollider2D và nhãn [E].")]
    [SerializeField] private bool hidePlaceholderVisual = false;

    [Header("Lối ra mép màn hình (Edge Exit)")]
    [Tooltip("Đánh dấu lối ra nằm ở mép màn hình không có khung cửa trên tranh (VD: Room_PhongKho) để giữ nhãn chữ nhấp nháy nhẹ khi ẩn placeholder.")]
    public bool isEdgeExit = false;

    [Tooltip("Tùy chọn: nhãn chữ TMP_Text ('→ ...') con của cửa. Để trống sẽ tự cache 1 lần trong Awake().")]
    public TMP_Text edgeExitLabel;

    // Thông số nhấp nháy độ mờ cho nhãn lối ra mép màn hình (tối ưu 0-GC)
    private const float EdgeExitMinAlpha = 0.45f;
    private const float EdgeExitMaxAlpha = 0.95f;
    private const float EdgeExitPulseSpeed = 0.75f;

    // Cache sẵn Component và nhãn hiển thị trong Awake() — tuyệt đối không gọi Find() hay GetComponent() trong Update()
    private Collider2D _collider2D;
    private SpriteRenderer _spriteRenderer;
    private Camera _cachedMainCamera;
    private string _cachedPromptLabel;

    private bool _isPlayerInRange;
    private bool _isProcessingDoor; // Chống gọi lồng / spam-click trong cùng một frame

    private void Awake()
    {
        _collider2D = GetComponent<Collider2D>();
        _spriteRenderer = GetComponent<SpriteRenderer>();
        _cachedMainCamera = Camera.main;
        _cachedPromptLabel = ResolvePromptLabel();

        // Tự cache sẵn nhãn chữ TMP_Text con 1 lần duy nhất trong Awake() nếu chưa gán thủ công trên Inspector
        if (edgeExitLabel == null)
        {
            edgeExitLabel = GetComponentInChildren<TMP_Text>(true);
        }

        // Làm mờ ô vuông placeholder (alpha = 0) nếu đã bật tùy chọn ẩn trên Inspector
        InteractionPromptUI.ApplyPlaceholderVisualAlpha(_spriteRenderer, hidePlaceholderVisual);
    }

    private void OnValidate()
    {
        // Cập nhật xem trước ngay trong Edit Mode khi bật hidePlaceholderVisual trên Inspector
        if (hidePlaceholderVisual)
        {
            InteractionPromptUI.ApplyPlaceholderVisualAlpha(GetComponent<SpriteRenderer>(), true);
        }
    }

    private void OnDisable()
    {
        // Edge Case chuyển phòng: khi RoomNode tắt GameObject phòng lúc nhân vật còn trong Trigger,
        // Unity không gọi OnTriggerExit2D -> bắt buộc reset cờ và ẩn nhãn gợi ý để tránh kẹt trạng thái
        _isPlayerInRange = false;
        _isProcessingDoor = false;
        InteractionPromptUI.HidePrompt(this);
    }

    private void Update()
    {
        // Nhấp nháy nhẹ độ mờ (0.45f -> 0.95f) cho nhãn lối ra mép màn hình (chỉ chạy khi isEdgeExit bật, 0-GC)
        if (isEdgeExit && edgeExitLabel != null)
        {
            float pulse = Mathf.PingPong(Time.time * EdgeExitPulseSpeed, 1f);
            Color labelColor = edgeExitLabel.color;
            labelColor.a = Mathf.Lerp(EdgeExitMinAlpha, EdgeExitMaxAlpha, pulse);
            edgeExitLabel.color = labelColor;
        }

        // 1. Tương tác bằng phím PC khi nhân vật đang đứng trong vùng Trigger của cửa
        if (_isPlayerInRange && WasInteractKeyPressed())
        {
            TryEnterDoor();
            return;
        }

        // 2. Tương tác bằng bấm chuột (PC) hoặc chạm cảm ứng trực tiếp (Mobile) lên Collider2D
        if (!allowDirectClickOrTouch || _collider2D == null || !_collider2D.enabled)
        {
            return;
        }

        if (!TryGetPointerDownScreenPosition(out Vector2 screenPosition, out int pointerId))
        {
            return;
        }

        // Chặn bấm/chạm xuyên qua UI (HUD, Popup Kho đồ, khung thoại)
        if (IsPointerOverUI(pointerId))
        {
            return;
        }

        if (_cachedMainCamera == null)
        {
            _cachedMainCamera = Camera.main;
            if (_cachedMainCamera == null)
            {
                return;
            }
        }

        float cameraDepth = Mathf.Abs(_cachedMainCamera.transform.position.z - transform.position.z);
        Vector3 worldPoint = _cachedMainCamera.ScreenToWorldPoint(new Vector3(screenPosition.x, screenPosition.y, cameraDepth));

        // Dùng Collider2D.OverlapPoint để tránh bị CinemachineConfiner2D che mất raycast
        if (_collider2D.OverlapPoint(worldPoint))
        {
            if (InteractionRangeUtility.CheckRangeOrNotifyTooFar(this, maxInteractDistance, _isPlayerInRange))
            {
                TryEnterDoor();
            }
        }
    }

    private void OnTriggerEnter2D(Collider2D collision)
    {
        if (IsPlayerCollider(collision))
        {
            _isPlayerInRange = true;
            InteractionPromptUI.ShowPrompt(this, transform, _collider2D, _cachedPromptLabel, interactKey);
        }
    }

    private void OnTriggerStay2D(Collider2D collision)
    {
        // Phòng trường hợp phòng vừa bật SetActive(true) khi nhân vật đang đứng sẵn trong vùng cửa
        if (!_isPlayerInRange && IsPlayerCollider(collision))
        {
            _isPlayerInRange = true;
            InteractionPromptUI.ShowPrompt(this, transform, _collider2D, _cachedPromptLabel, interactKey);
        }
    }

    private void OnTriggerExit2D(Collider2D collision)
    {
        if (IsPlayerCollider(collision))
        {
            _isPlayerInRange = false;
            InteractionPromptUI.HidePrompt(this);
        }
    }

    private static bool IsPlayerCollider(Collider2D collision)
    {
        if (collision == null) return false;
        return collision.CompareTag("Player") || collision.GetComponent<PlayerController>() != null;
    }

    /// <summary>Suy ra nhãn hiển thị tiếng Việt gọn gàng cho cửa dựa trên customPromptLabel hoặc targetRoomId.</summary>
    private string ResolvePromptLabel()
    {
        if (!string.IsNullOrWhiteSpace(customPromptLabel))
        {
            return customPromptLabel.Trim();
        }

        if (string.IsNullOrWhiteSpace(targetRoomId))
        {
            return "Mở cửa";
        }

        switch (targetRoomId)
        {
            case "Ch1_SanhChinh":   return "Sang Sảnh Chính";
            case "Ch1_PhongNgu":    return "Sang Phòng Ngủ";
            case "Ch1_HanhLang":    return "Sang Hành Lang";
            case "Ch1_PhongKho":    return "Sang Phòng Kho";
            case "Ch1_PhongCoChu":  return "Sang Phòng Cô Chủ";
            case "Ch1_PhongYTe":    return "Sang Phòng Y Tế";
            case "Ch1_TramDungChan": return "Ra Trạm Dừng Chân";
            case "Ch1_BoSuoi":      return "Ra Bờ Suối";
            default:                return $"Sang {targetRoomId}";
        }
    }

    /// <summary>Hàm bọc void tiện gán trực tiếp vào UnityEvent trên Inspector nếu cần.</summary>
    public void EnterDoor()
    {
        TryEnterDoor();
    }

    /// <summary>
    /// Kiểm tra điều kiện hợp lệ và kích hoạt chuyển sang phòng đích qua RoomTransitionManager.
    /// </summary>
    public bool TryEnterDoor()
    {
        if (_isProcessingDoor)
        {
            return false;
        }

        // Chặn khi thiếu RoomTransitionManager hoặc đang trong quá trình Fade chuyển phòng
        if (RoomTransitionManager.Instance == null || RoomTransitionManager.Instance.IsTransitioning)
        {
            return false;
        }

        // Chặn xung đột khi đang hội thoại hoặc đang mở Popup Kho đồ
        if (DialogueManager.Instance != null && DialogueManager.Instance.IsDialogueActive)
        {
            return false;
        }

        if (InventoryUIController.Instance != null && InventoryUIController.Instance.IsPopupOpen)
        {
            return false;
        }

        // Chặn bước qua cửa khi game đang tạm dừng Pause Menu hoặc đang nhập mật mã trên bảng Keypad
        if (PauseMenuController.Instance != null && PauseMenuController.Instance.IsPaused)
        {
            return false;
        }

        if (KeypadUIController.Instance != null && KeypadUIController.Instance.IsOpen)
        {
            return false;
        }

        // Chặn bước qua cửa khi đang mở bảng Soi manh mối, bảng Cài đặt, StoryCard hoặc 2 mini-game Chương 1
        if (ItemInspectUIController.Instance != null && ItemInspectUIController.Instance.IsOpen)
        {
            return false;
        }

        if (SettingsUIController.Instance != null && SettingsUIController.Instance.IsOpen)
        {
            return false;
        }

        if (StoryCardUIController.Instance != null && StoryCardUIController.Instance.IsShowing)
        {
            return false;
        }

        if (FuseBoxUIController.Instance != null && FuseBoxUIController.Instance.IsOpen)
        {
            return false;
        }

        if (MedicineCabinetUIController.Instance != null && MedicineCabinetUIController.Instance.IsOpen)
        {
            return false;
        }

        if (LightboxClueUIController.Instance != null && LightboxClueUIController.Instance.IsOpen)
        {
            return false;
        }

        _isProcessingDoor = true;
        try
        {
            // Kiểm tra điều kiện mở khóa cửa (cờ đã mở khóa vĩnh viễn / cờ cốt truyện / chìa khóa trong kho đồ)
            if (!CanPassOrUnlock())
            {
                return false;
            }

            // Kiểm tra phòng đích tồn tại trước khi phát SFX mở cửa để tránh phát âm thanh giả khi sai ID
            if (!RoomTransitionManager.Instance.HasRoom(targetRoomId))
            {
                Debug.LogWarning($"[RoomDoor] Phòng đích '{targetRoomId}' trên '{gameObject.name}' chưa được đăng ký trong RoomTransitionManager.");
                return false;
            }

            if (AudioManager.Instance != null)
            {
                AudioManager.Instance.PlaySFX(AudioKeys.SFX_Door_Open);
            }

            onDoorEntered?.Invoke();
            return RoomTransitionManager.Instance.TransitionToRoom(targetRoomId, targetSpawnPointId);
        }
        finally
        {
            _isProcessingDoor = false;
        }
    }

    /// <summary>
    /// Kiểm tra điều kiện đi qua / mở khóa cửa theo 4 bước an toàn.
    /// Lưu ngay cờ unlockedStateKey vào GameStateManager ngay lần mở đầu tiên để chống Reverse Door Softlock
    /// (không bao giờ bị khóa kẹt ngược lại hoặc yêu cầu lại chìa khóa đã tiêu thụ khi tải Save / quay lại phòng).
    /// </summary>
    private bool CanPassOrUnlock()
    {
        // Khóa mềm Đêm 1 (Whitelist Soft-Gating): chỉ mở trục Phòng Kho <-> Sảnh Chính <-> Hành Lang <-> Phòng Ngủ,
        // giữ khóa toàn bộ các phòng Ngày 2-4 (Phòng Cô Chủ, Phòng Y Tế...) kèm SFX_Door_Locked và thoại nhắc về nghỉ
        if (Chapter1Director.Instance != null && Chapter1Director.Instance.IsDoorBlockedByNight1SoftGate(targetRoomId))
        {
            NotifyDoorLocked();
            Chapter1Director.Instance.ShowNight1LockedDoorDialogue();
            return false;
        }

        // Bước 1: Nếu cửa đã từng được mở khóa và lưu cờ unlockedStateKey -> cho đi qua tự do ngay lập tức
        if (!string.IsNullOrEmpty(unlockedStateKey)
            && GameStateManager.Instance != null
            && GameStateManager.Instance.GetPuzzleState(unlockedStateKey))
        {
            return true;
        }

        // Bước 2: Kiểm tra điều kiện câu đố cũ (requiredSolvedPuzzleId) và cờ cốt truyện mới (requiredPuzzleState)
        if (!IsRequiredPuzzleSatisfied())
        {
            NotifyDoorLocked();
            return false;
        }

        if (!string.IsNullOrEmpty(requiredPuzzleState))
        {
            bool hasRequiredFlag = GameStateManager.Instance != null
                                   && GameStateManager.Instance.GetPuzzleState(requiredPuzzleState);
            if (!hasRequiredFlag)
            {
                NotifyDoorLocked();
                return false;
            }
        }

        // Bước 3: Kiểm tra vật phẩm chìa khóa trong InventoryManager (nếu cửa yêu cầu)
        if (!string.IsNullOrEmpty(requiredItemId))
        {
            bool hasRequiredItem = InventoryManager.Instance != null
                                   && InventoryManager.Instance.HasItem(requiredItemId);
            if (!hasRequiredItem)
            {
                NotifyDoorLocked();
                return false;
            }
        }

        // Bước 4: Vượt qua đủ điều kiện và cửa có cấu hình khóa lưu trạng thái (unlockedStateKey)
        if (!string.IsNullOrEmpty(unlockedStateKey))
        {
            // Chống Softlock: chỉ lưu cờ mở khóa & trừ vật phẩm khi phòng đích thực sự tồn tại trong RoomTransitionManager
            if (!RoomTransitionManager.Instance.HasRoom(targetRoomId))
            {
                Debug.LogWarning($"[RoomDoor] Hủy mở khóa '{gameObject.name}' vì phòng đích '{targetRoomId}' chưa được đăng ký.");
                return false;
            }

            // Lưu cờ unlockedStateKey ngay vào GameStateManager để lần sau mở tự do và giữ nguyên qua Save/Load
            if (GameStateManager.Instance != null)
            {
                GameStateManager.Instance.SetPuzzleState(unlockedStateKey, true);
                GameStateManager.Instance.SaveGameProgress();
            }

            if (consumeRequiredItem && !string.IsNullOrEmpty(requiredItemId) && InventoryManager.Instance != null)
            {
                InventoryManager.Instance.RemoveItem(requiredItemId, 1);
            }

            if (AudioManager.Instance != null)
            {
                AudioManager.Instance.PlaySFX(AudioKeys.SFX_Keypad_Success);
            }

            Debug.Log($"[RoomDoor] Đã mở khóa cửa '{gameObject.name}' (lưu cờ '{unlockedStateKey}').");
        }

        return true;
    }

    private void NotifyDoorLocked()
    {
        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.PlaySFX(AudioKeys.SFX_Door_Locked);
        }

        string hint = string.IsNullOrWhiteSpace(lockedHintMessage) ? "Cửa đang bị khóa." : lockedHintMessage;
        Debug.Log($"[RoomDoor] {hint}");
        onDoorLocked?.Invoke();
    }

    private bool WasInteractKeyPressed()
    {
        return PCInputBindings.WasInteractKeyPressed();
    }

    private bool IsRequiredPuzzleSatisfied()
    {
        // Cửa mở tự do nếu không yêu cầu câu đố nào
        if (string.IsNullOrEmpty(requiredSolvedPuzzleId))
        {
            return true;
        }

        if (GameStateManager.Instance == null)
        {
            return false;
        }

        if (GameStateManager.Instance.GetPuzzleState(requiredSolvedPuzzleId))
        {
            return true;
        }

        if (!string.IsNullOrEmpty(requiredSolvedStageName))
        {
            string currentStage = GameStateManager.Instance.GetPuzzleStateString(requiredSolvedPuzzleId);
            if (string.Equals(currentStage, requiredSolvedStageName, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    // ================= INPUT SYSTEM & CHẶN BẤM XUYÊN UI =================

    private static bool TryGetPointerDownScreenPosition(out Vector2 screenPosition, out int pointerId)
    {
        screenPosition = Vector2.zero;
        pointerId = -1;

#if ENABLE_INPUT_SYSTEM
        // Ưu tiên kiểm tra cảm ứng Mobile (Android)
        Touchscreen touchscreen = Touchscreen.current;
        if (touchscreen != null)
        {
            var touches = touchscreen.touches;
            for (int i = 0; i < touches.Count; i++)
            {
                if (touches[i].press.wasPressedThisFrame)
                {
                    screenPosition = touches[i].position.ReadValue();
                    pointerId = touches[i].touchId.ReadValue();
                    return true;
                }
            }
        }

        // Kiểm tra chuột trái trên PC
        Mouse mouse = Mouse.current;
        if (mouse != null && mouse.leftButton.wasPressedThisFrame)
        {
            screenPosition = mouse.position.ReadValue();
            pointerId = -1;
            return true;
        }

        return false;
#elif ENABLE_LEGACY_INPUT_MANAGER
        if (Input.touchCount > 0)
        {
            for (int i = 0; i < Input.touchCount; i++)
            {
                Touch touch = Input.GetTouch(i);
                if (touch.phase == TouchPhase.Began)
                {
                    screenPosition = touch.position;
                    pointerId = touch.fingerId;
                    return true;
                }
            }
        }

        if (Input.GetMouseButtonDown(0))
        {
            screenPosition = Input.mousePosition;
            pointerId = -1;
            return true;
        }

        return false;
#else
        return false;
#endif
    }

    private static bool IsPointerOverUI(int activeTouchPointerId)
    {
        if (EventSystem.current == null)
        {
            return false;
        }

        // Android: kiểm tra chính xác ngón tay vừa chạm
        if (activeTouchPointerId >= 0 && EventSystem.current.IsPointerOverGameObject(activeTouchPointerId))
        {
            return true;
        }

        // PC / Editor: kiểm tra con trỏ chuột
        return EventSystem.current.IsPointerOverGameObject();
    }
}
