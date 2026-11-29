using UnityEngine;
using UnityEngine.EventSystems;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Vật phẩm có thể nhặt ngoài bản đồ 2D (hỗ trợ phím E khi đứng trong vùng Trigger và click/chạm trực tiếp PC & Mobile).
/// Nguyên nhân gốc từng gây lỗi không nhặt được:
/// 1) TryPickup() gọi IsPointerOverUI() ngay cả khi nhấn phím E khiến con trỏ chuột đặt trên HUD chặn luôn phím E.
/// 2) OnMouseDown() bị CinemachineConfiner2D / Collider Trigger che mất raycast -> thay bằng Collider2D.OverlapPoint.
/// 3) Gọi AddItem(itemData.itemId) thay vì AddItem(itemData) khiến vật phẩm chưa đăng ký trong Database bị trả về false.
/// 4) Thiếu OnEnable/OnDisable/OnTriggerStay2D khi phòng bật tắt SetActive khiến trạng thái trong vùng bị bỏ lỡ.
/// </summary>
[RequireComponent(typeof(SpriteRenderer), typeof(Collider2D))]
public class WorldItemPickup : MonoBehaviour
{
    [Header("Định danh chống hồi sinh (Anti-Respawn)")]
    [Tooltip("ID duy nhất của vật thể này trên bản đồ (VD: ch1_world_key_ketsat). Nếu để trống sẽ tự lấy tên GameObject làm ID dự phòng.")]
    [SerializeField] private string worldObjectId;

    [Header("Dữ liệu vật phẩm nhận được")]
    [Tooltip("Kéo tệp ScriptableObject ItemData (VD: Ch1_Key_KetSat) vào đây.")]
    [SerializeField] private ItemData itemData;

    [Header("Điều kiện xuất hiện (Để trống nếu luôn hiện sẵn từ đầu)")]
    [Tooltip("Mã câu đố cần theo dõi trong GameStateManager (để trống nếu vật phẩm luôn hiện sẵn).")]
    [SerializeField] private string requiredPuzzleId = "Ch1_KetSat_MoKhoa";

    [Tooltip("Trạng thái câu đố cần đạt để vật phẩm xuất hiện (VD: KeyDropped).")]
    [SerializeField] private string requiredPuzzleState = "KeyDropped";

    [Header("Tương tác PC")]
    [Tooltip("Phím tương tác để nhặt vật phẩm khi nhân vật đứng trong vùng Trigger trên PC.")]
    [SerializeField] private KeyCode interactKey = KeyCode.E;

    // Cache sẵn component ở Awake để tuyệt đối không gọi Find() hay GetComponent() trong Update()
    private SpriteRenderer _spriteRenderer;
    private Collider2D _collider;
    private Camera _cachedMainCamera;

    private bool _hasStarted;
    private bool _isVisible;
    private bool _isPlayerInRange;
    private bool _isPickedUp; // Khóa trạng thái chống spam-click / nhặt đúp trên PC & Mobile
    private bool _isSubscribed;

    private void Awake()
    {
        _spriteRenderer = GetComponent<SpriteRenderer>();
        _collider = GetComponent<Collider2D>();
        _collider.isTrigger = true;
        _cachedMainCamera = Camera.main;

        // Edge Case: nếu quên đặt worldObjectId trên Inspector thì dùng tên GameObject làm ID dự phòng
        if (string.IsNullOrWhiteSpace(worldObjectId))
        {
            worldObjectId = gameObject.name;
        }
    }

    private void OnEnable()
    {
        // Khi phòng bật lại SetActive(true) sau lúc Start() đã từng chạy, đồng bộ lại hiển thị & đăng ký sự kiện
        if (_hasStarted && !_isPickedUp)
        {
            EnsurePuzzleEventSubscribed();
            RefreshVisibility();
        }
    }

    private void Start()
    {
        _hasStarted = true;

        // Chống hồi sinh vật phẩm (Anti-Respawn): ẩn ngay nếu vật thể đã bị nhặt trước đó
        if (GameStateManager.Instance != null && GameStateManager.Instance.IsObjectConsumed(worldObjectId))
        {
            _isPickedUp = true;
            gameObject.SetActive(false);
            return;
        }

        EnsurePuzzleEventSubscribed();
        RefreshVisibility();
    }

    private void OnDisable()
    {
        // Edge Case chuyển phòng: khi RoomNode tắt GameObject lúc người chơi còn đứng trong Trigger,
        // Unity không gọi OnTriggerExit2D -> bắt buộc reset cờ để tránh kẹt trạng thái
        _isPlayerInRange = false;
    }

    private void OnDestroy()
    {
        // Hủy đăng ký sự kiện khi đổi Scene để chống rò rỉ bộ nhớ (Memory Leak)
        UnsubscribePuzzleEvent();
    }

    private void Update()
    {
        if (_isPickedUp)
        {
            return;
        }

        // 1. Tương tác bằng phím PC (E) khi nhân vật đứng trong vùng Trigger (KHÔNG bị chặn bởi vị trí con trỏ chuột trên UI)
        if (_isPlayerInRange && WasInteractKeyPressed())
        {
            TryPickup();
            return;
        }

        // 2. Tương tác Point-and-Click (Click chuột PC / Chạm cảm ứng Mobile) dùng Collider2D.OverlapPoint
        //    (tránh lỗi OnMouseDown bị CinemachineConfiner2D hoặc Trigger 2D che mất raycast)
        if (!_isVisible || _collider == null || !_collider.enabled)
        {
            return;
        }

        if (!TryGetPointerDownScreenPosition(out Vector2 screenPosition, out int pointerId))
        {
            return;
        }

        // Chỉ kiểm tra bấm xuyên UI cho tương tác chuột / cảm ứng (không ảnh hưởng phím E)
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

        if (_collider.OverlapPoint(worldPoint))
        {
            TryPickup();
        }
    }

    private void OnTriggerEnter2D(Collider2D collision)
    {
        if (IsPlayerCollider(collision))
        {
            if (!_isPlayerInRange)
            {
                _isPlayerInRange = true;
                Debug.Log($"[WorldItemPickup] Đã vào vùng nhặt: {gameObject.name} (nhấn '{interactKey}' hoặc click/chạm để nhặt).");
            }
        }
    }

    private void OnTriggerStay2D(Collider2D collision)
    {
        // Phòng trường hợp phòng vừa bật SetActive(true) hoặc Collider vừa bật khi nhân vật đang đứng sẵn bên trong vùng Trigger
        if (!_isPlayerInRange && IsPlayerCollider(collision))
        {
            _isPlayerInRange = true;
            Debug.Log($"[WorldItemPickup] Đã vào vùng nhặt (đứng sẵn trong Trigger): {gameObject.name}.");
        }
    }

    private void OnTriggerExit2D(Collider2D collision)
    {
        if (IsPlayerCollider(collision))
        {
            if (_isPlayerInRange)
            {
                _isPlayerInRange = false;
                Debug.Log($"[WorldItemPickup] Đã rời vùng nhặt: {gameObject.name}.");
            }
        }
    }

    private void HandlePuzzleStateChanged(string puzzleId, string newState)
    {
        if (puzzleId == requiredPuzzleId)
        {
            RefreshVisibility();
        }
    }

    private void RefreshVisibility()
    {
        // 1. Nếu vật thể đã bị tiêu thụ (kể cả khi LoadLocalGame chạy sau Start) -> tắt hẳn GameObject
        if (GameStateManager.Instance != null && GameStateManager.Instance.IsObjectConsumed(worldObjectId))
        {
            _isPickedUp = true;
            UnsubscribePuzzleEvent();
            SetVisible(false);
            gameObject.SetActive(false);
            return;
        }

        // 2. Nếu không yêu cầu điều kiện câu đố -> hiện luôn
        if (string.IsNullOrEmpty(requiredPuzzleId))
        {
            SetVisible(true);
            return;
        }

        // 3. So khớp trạng thái hiện tại trong GameStateManager
        string currentState = GameStateManager.Instance != null
            ? GameStateManager.Instance.GetPuzzleStateString(requiredPuzzleId)
            : string.Empty;

        SetVisible(currentState == requiredPuzzleState);
    }

    private void SetVisible(bool visible)
    {
        _isVisible = visible;
        if (_spriteRenderer != null) _spriteRenderer.enabled = visible;
        if (_collider != null) _collider.enabled = visible;
    }

    private void TryPickup()
    {
        // Chặn nhặt đúp / spam-click trên màn hình cảm ứng ngay dòng đầu tiên
        if (_isPickedUp)
        {
            return;
        }

        if (!_isVisible)
        {
            Debug.LogWarning($"[WorldItemPickup] Bị chặn nhặt '{gameObject.name}': vật phẩm đang ẩn vì chưa đạt điều kiện câu đố '{requiredPuzzleId}' == '{requiredPuzzleState}'.");
            return;
        }

        // Kiểm tra các UI / trạng thái chặn tương tác và in rõ lý do chẩn đoán nếu bị chặn
        string blockingReason = GetBlockingUIReason();
        if (!string.IsNullOrEmpty(blockingReason))
        {
            Debug.LogWarning($"[WorldItemPickup] Bị chặn nhặt '{gameObject.name}' do: {blockingReason}.");
            return;
        }

        if (itemData == null)
        {
            Debug.LogError($"[WorldItemPickup] Chưa gán ItemData trên '{gameObject.name}'.");
            return;
        }

        if (InventoryManager.Instance == null)
        {
            Debug.LogError($"[WorldItemPickup] Không tìm thấy InventoryManager.Instance khi nhặt '{gameObject.name}'.");
            return;
        }

        // Khóa cờ ngay trước khi thêm vào kho đồ để chặn gọi lồng / spam chạm trong cùng frame
        _isPickedUp = true;

        // Gọi AddItem(itemData) để InventoryManager tự đăng ký ItemData vào bảng tra cứu nếu chưa có trong itemDatabase
        bool added = InventoryManager.Instance.AddItem(itemData);
        if (!added)
        {
            // Chống Softlock: nếu thêm vào kho thất bại thì mở khóa lại, không ẩn hay đánh dấu đã nhặt
            _isPickedUp = false;
            bool alreadyOwned = InventoryManager.Instance.HasItem(itemData.itemId);
            string failReason = alreadyOwned && !itemData.isStackable
                ? "đã sở hữu vật phẩm không cộng dồn này trong túi đồ"
                : $"AddItem trả về false (itemId = '{itemData.itemId}')";
            Debug.LogWarning($"[WorldItemPickup] Nhặt '{gameObject.name}' thất bại: {failReason}. Giữ nguyên vật thể ngoài bản đồ.");
            return;
        }

        // Đánh dấu đã nhặt vĩnh viễn trong GameStateManager trước khi tắt GameObject
        if (GameStateManager.Instance != null)
        {
            GameStateManager.Instance.MarkObjectConsumed(worldObjectId);
        }

        // Đặt SFX_Item_Pickup tại WorldItemPickup thay vì InventoryManager.AddItem để tránh nổ loạt tiếng khi Load Save
        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.PlaySfx("SFX_Item_Pickup");
        }

        Debug.Log($"[WorldItemPickup] Đã nhặt thành công: {itemData.displayName} ({itemData.itemId}).");

        UnsubscribePuzzleEvent();
        SetVisible(false);
        gameObject.SetActive(false);
    }

    private static string GetBlockingUIReason()
    {
        if (RoomTransitionManager.Instance != null && RoomTransitionManager.Instance.IsTransitioning) return "đang chuyển phòng (RoomTransitionManager.IsTransitioning)";
        if (PauseMenuController.Instance != null && PauseMenuController.Instance.IsPaused) return "đang mở PauseMenu (PauseMenuController.IsPaused)";
        if (DialogueManager.Instance != null && DialogueManager.Instance.IsDialogueActive) return "đang chạy hội thoại (DialogueManager.IsDialogueActive)";
        if (InventoryUIController.Instance != null && InventoryUIController.Instance.IsPopupOpen) return "đang mở Túi đồ (InventoryUIController.IsPopupOpen)";
        if (KeypadUIController.Instance != null && KeypadUIController.Instance.IsOpen) return "đang mở Keypad (KeypadUIController.IsOpen)";
        if (ItemInspectUIController.Instance != null && ItemInspectUIController.Instance.IsOpen) return "đang mở Soi vật phẩm (ItemInspectUIController.IsOpen)";
        if (SettingsUIController.Instance != null && SettingsUIController.Instance.IsOpen) return "đang mở Cài đặt (SettingsUIController.IsOpen)";
        if (StoryCardUIController.Instance != null && StoryCardUIController.Instance.IsShowing) return "đang hiện StoryCard (StoryCardUIController.IsShowing)";
        if (FuseBoxUIController.Instance != null && FuseBoxUIController.Instance.IsOpen) return "đang mở Hộp cầu chì (FuseBoxUIController.IsOpen)";
        if (MedicineCabinetUIController.Instance != null && MedicineCabinetUIController.Instance.IsOpen) return "đang mở Tủ thuốc (MedicineCabinetUIController.IsOpen)";
        return null;
    }

    private void EnsurePuzzleEventSubscribed()
    {
        if (!_isSubscribed && GameStateManager.Instance != null)
        {
            GameStateManager.Instance.OnPuzzleStateChanged += HandlePuzzleStateChanged;
            _isSubscribed = true;
        }
    }

    private void UnsubscribePuzzleEvent()
    {
        if (_isSubscribed && GameStateManager.Instance != null)
        {
            GameStateManager.Instance.OnPuzzleStateChanged -= HandlePuzzleStateChanged;
        }

        _isSubscribed = false;
    }

    private static bool IsPlayerCollider(Collider2D collision)
    {
        if (collision == null) return false;
        return collision.CompareTag("Player") || collision.GetComponent<PlayerController>() != null;
    }

    private bool WasInteractKeyPressed()
    {
#if ENABLE_INPUT_SYSTEM
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && interactKey == KeyCode.E && keyboard.eKey.wasPressedThisFrame)
        {
            return true;
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(interactKey))
        {
            return true;
        }
#endif
        return false;
    }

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
