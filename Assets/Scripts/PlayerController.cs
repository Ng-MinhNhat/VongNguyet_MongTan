using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Điều khiển di chuyển 2D Side-Scrolling 1 trục ngang (kiểu Detention) cho MainCharacter:
/// - Khóa cứng trục Y theo RoomNode.GetWorldFloorY() và kẹp trục X trong RoomNode.ClampWorldX().
/// - Hỗ trợ song song phím A/D (hoặc mũi tên Trái/Phải) và Click chuột trái / Chạm (Point-and-Click tự đi tới & tương tác).
/// - Tự động lật hướng mặt bằng SpriteRenderer.flipX và khóa hoàn toàn input khi mở Dialogue / Mini-game / Inventory / Pause / Transition.
/// - Tối ưu hiệu suất: cache toàn bộ Component & danh sách Interactable của phòng 1 lần khi đổi phòng (0 Find / 0 GetComponent trong Update).
/// </summary>
[RequireComponent(typeof(Rigidbody2D))]
public class PlayerController : MonoBehaviour
{
    private enum InteractableKind
    {
        None,
        RoomDoor,
        StoryInteractable,
        PuzzleInteractable,
        KeypadInteractable,
        ItemLockPuzzle,
        RadioInteractable,
        DialogueTrigger
    }

    private struct CachedInteractable
    {
        public Collider2D collider;
        public Transform targetTransform;
        public InteractableKind kind;
        public MonoBehaviour component;
    }

    [Header("Thông số di chuyển 2D Side-Scrolling")]
    [Tooltip("Tốc độ đi bộ ngang (trục X) của nhân vật chính.")]
    [SerializeField] private float moveSpeed = 5f;

    [Tooltip("Ngưỡng khoảng cách dừng khi đi tới điểm click trên sàn.")]
    [SerializeField] private float arrivalThreshold = 0.08f;

    [Tooltip("Khoảng cách ngang tối đa để tự động kích hoạt đối tượng tương tác sau khi click.")]
    [SerializeField] private float interactDistance = 1.25f;

    [Header("Âm thanh bước chân (0-GC)")]
    [Tooltip("Chu kỳ (giây) giữa 2 tiếng bước chân khi nhân vật đang thực sự di chuyển trên sàn.")]
    [SerializeField] private float footstepInterval = 0.42f;

    [Tooltip("Độ dịch chuyển ngang tối thiểu mỗi bước FixedUpdate để xác nhận không bị đứng tì sát tường.")]
    [SerializeField] private float minStepDisplacementX = 0.002f;

    [Header("Hướng mặt Sprite")]
    [Tooltip("Bật (true) nếu ảnh gốc của nhân vật quay mặt sang phải; tắt (false) nếu ảnh gốc quay mặt sang trái.")]
    [SerializeField] private bool spriteDefaultFacesRight = true;

    [Tooltip("SpriteRenderer của nhân vật chính dùng để lật flipX theo chiều di chuyển. Để trống sẽ tự cache 1 lần trong Awake().")]
    [SerializeField] private SpriteRenderer spriteRenderer;

    // Hash Animator tĩnh tính 1 lần duy nhất (0-GC, tránh truyền string mỗi frame)
    private static readonly int IsWalkingHash = Animator.StringToHash("IsWalking");

    private Rigidbody2D rb;
    private Animator animator;
    private PlayerFootstepAudio _footstepAudio;
    private Camera _cachedMainCamera;
    private RoomNode _activeRoom;

    // Cache sẵn danh sách đối tượng tương tác của phòng hiện tại mỗi khi đổi phòng để Point-and-Click 0-GC trong Update()
    private readonly List<CachedInteractable> _roomInteractables = new List<CachedInteractable>(16);

    // Trạng thái điều khiển & mục tiêu Point-and-Click
    private bool canMove = true;
    private bool isSubscribed = false;
    private bool _isRoomTransitionSubscribed = false;
    private bool _wasWalking = false; // Chỉ gọi Animator.SetBool khi trạng thái đi/đứng thực sự thay đổi
    private Vector2 moveInput;
    private float _activeVelocityX;
    private bool _hasClickMoveTarget;
    private float _clickTargetWorldX;
    private bool _hasPendingInteractable;
    private CachedInteractable _pendingInteractable;
    private float _footstepTimer = 0.08f; // Bộ đếm thời gian phát tiếng bước chân (0-GC)

    private void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        animator = GetComponent<Animator>();
        _footstepAudio = GetComponent<PlayerFootstepAudio>();
        _cachedMainCamera = Camera.main;

        if (spriteRenderer == null)
        {
            spriteRenderer = GetComponent<SpriteRenderer>();
            if (spriteRenderer == null)
            {
                spriteRenderer = GetComponentInChildren<SpriteRenderer>(true);
            }
        }
    }

    // ================= LẮNG NGHE SỰ KIỆN =================

    private void OnEnable()
    {
        TrySubscribeGameState();
        TrySubscribeRoomTransition();
        // Đảm bảo nhân vật luôn bắt đầu ở dáng Idle khi bật lại (VD: sau cảnh ngoại cảnh thuần hội thoại)
        ResetMovement();
    }

    private void Start()
    {
        // Đảm bảo đăng ký được cả khi PlayerController.OnEnable chạy trước GameStateManager/RoomTransitionManager.Awake
        TrySubscribeGameState();
        TrySubscribeRoomTransition();
    }

    private void TrySubscribeGameState()
    {
        if (isSubscribed || GameStateManager.Instance == null) return;

        GameStateManager.Instance.OnGameStateChanged += HandleGameStateChanged;
        isSubscribed = true;
        HandleGameStateChanged(GameStateManager.Instance.CurrentState);
    }

    private void TrySubscribeRoomTransition()
    {
        if (_isRoomTransitionSubscribed || RoomTransitionManager.Instance == null) return;

        RoomTransitionManager.Instance.OnRoomChanged += HandleRoomChanged;
        _isRoomTransitionSubscribed = true;
    }

    private void OnDisable()
    {
        if (isSubscribed && GameStateManager.Instance != null)
        {
            // Hủy nghe lệnh khi tắt/chuyển scene để chống tràn bộ nhớ (Memory Leak)
            GameStateManager.Instance.OnGameStateChanged -= HandleGameStateChanged;
        }
        isSubscribed = false;

        if (_isRoomTransitionSubscribed && RoomTransitionManager.Instance != null)
        {
            RoomTransitionManager.Instance.OnRoomChanged -= HandleRoomChanged;
        }
        _isRoomTransitionSubscribed = false;

        ResetMovement();
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (!hasFocus)
        {
            ResetMovement();
        }
    }

    private void HandleRoomChanged(string roomId, string spawnPointId)
    {
        ResetMovement();
    }

    // ================= ĐỒNG BỘ PHÒNG HIỆN TẠI (GỌI TỪ ROOMTRANSITIONMANAGER) =================

    /// <summary>
    /// Cập nhật RoomNode đang hoạt động cho nhân vật: hủy mục tiêu click phòng cũ,
    /// cache danh sách Interactable trong phòng mới và khóa vị trí đúng trên mặt sàn ngang.
    /// </summary>
    public void SetActiveRoom(RoomNode room)
    {
        _activeRoom = room;
        ResetMovement();
        CacheInteractablesInActiveRoom();

        if (_activeRoom != null)
        {
            SnapToActiveRoomFloor();
        }
    }

    /// <summary>Hủy mục tiêu Point-and-Click đang chạy dở (VD: khi bật hội thoại, mở UI hoặc chuyển phòng).</summary>
    public void ClearClickNavigation()
    {
        _hasClickMoveTarget = false;
        _hasPendingInteractable = false;
        _pendingInteractable = default;
    }

    // ================= XỬ LÝ KHÓA CHÂN =================

    private void HandleGameStateChanged(GameState newState)
    {
        // Đèn xanh (FreeRoam) thì true, Đèn đỏ (Cutscene) thì false
        canMove = (newState == GameState.FreeRoam);

        if (!canMove)
        {
            ResetMovement();
        }
    }

    // ================= NHẬN INPUT (BÀN PHÍM A/D + POINT-AND-CLICK) =================

    private void Update()
    {
        // Khóa hoàn toàn di chuyển khi mất focus, không ở trạng thái FreeRoam, đang hội thoại, mở Mini-game, Inventory, Pause, chuyển phòng hoặc phòng ẩn nhân vật
        if (!Application.isFocused || IsMovementBlocked())
        {
            ResetMovement();
            return;
        }

        // 1. Đọc trực tiếp (polling) phím đi ngang A / D hoặc Mũi tên Trái / Phải mỗi khung hình
        moveInput = new Vector2(ReadHorizontalAxis(), 0f);
        if (Mathf.Abs(moveInput.x) > 0.01f)
        {
            // Nhấn phím trực tiếp sẽ lập tức hủy mục tiêu click chuột cũ
            ClearClickNavigation();
            _activeVelocityX = Mathf.Sign(moveInput.x) * moveSpeed;
            UpdateFacingAndAnimator(_activeVelocityX);
            return;
        }

        // 2. Xử lý Click chuột trái / Chạm màn hình (Point-and-Click) nếu không bấm đè lên UI
        if (TryGetPointerDownScreenPosition(out Vector2 screenPosition, out int pointerId) && !IsPointerOverUI(pointerId))
        {
            HandleWorldPointClick(screenPosition);
        }

        // 3. Tự động đi ngang tới mục tiêu click (và kích hoạt Interactable khi tới gần)
        if (_hasClickMoveTarget)
        {
            UpdateClickToMoveState();
        }
        else
        {
            _activeVelocityX = 0f;
            UpdateFacingAndAnimator(0f);
        }
    }

    // ================= DI CHUYỂN NGANG 1 TRỤC & KHÓA SÀN Y =================

    private void FixedUpdate()
    {
        if (IsMovementBlocked())
        {
            rb.linearVelocity = Vector2.zero;
            _footstepAudio?.ResetStepTimer();
            return;
        }

        float currentX = rb.position.x;
        float lockedY = _activeRoom != null ? _activeRoom.GetWorldFloorY() : rb.position.y;
        float nextX = currentX + _activeVelocityX * Time.fixedDeltaTime;

        // Tránh đi lố qua điểm đích khi tự chạy Point-and-Click
        if (_hasClickMoveTarget && Mathf.Abs(_activeVelocityX) > 0.01f)
        {
            if ((_activeVelocityX > 0f && nextX > _clickTargetWorldX)
                || (_activeVelocityX < 0f && nextX < _clickTargetWorldX))
            {
                nextX = _clickTargetWorldX;
            }
        }

        // Luôn kẹp trục X trong biên [minLocalX, maxLocalX] của phòng hiện tại (chống đi xuyên tường)
        if (_activeRoom != null)
        {
            nextX = _activeRoom.ClampWorldX(nextX);
        }

        // Khóa cứng vận tốc trục Y = 0 và dịch chuyển chuẩn theo mặt sàn 1 trục
        rb.linearVelocity = Vector2.zero;
        rb.MovePosition(new Vector2(nextX, lockedY));

        // Chỉ phát SFX_Footstep khi nhân vật thực sự dịch chuyển (không đứng tì tường) và không bị ẩn trong phòng
        UpdateFootstepAudio(Mathf.Abs(nextX - currentX));
    }

    private void UpdateFootstepAudio(float actualDisplacementX)
    {
        bool isHiddenRoom = _activeRoom != null && _activeRoom.hideCharacterInRoom;

        // Ưu tiên ủy quyền cho component chuyên trách PlayerFootstepAudio (3 biến thể clip + pitch 0.93–1.07)
        if (_footstepAudio != null && _footstepAudio.HasValidClips)
        {
            _footstepAudio.TickMovement(actualDisplacementX, !isHiddenRoom, Time.fixedDeltaTime);
            return;
        }

        bool isActuallyMoving = !isHiddenRoom && Time.timeScale > 0.0001f && actualDisplacementX > minStepDisplacementX;

        if (!isActuallyMoving)
        {
            // Giữ độ trễ khởi động ngắn để vừa bước đi sẽ nghe nhịp chân đầu tiên tự nhiên, không kêu khi tì tường
            _footstepTimer = 0.08f;
            return;
        }

        _footstepTimer -= Time.fixedDeltaTime;
        if (_footstepTimer <= 0f)
        {
            AudioManager.Instance?.PlaySFX(AudioKeys.SFX_Footstep);
            _footstepTimer = Mathf.Max(0.15f, footstepInterval);
        }
    }

    // ================= LOGIC POINT-AND-CLICK & TỰ ĐỘNG TƯƠNG TÁC =================

    private void HandleWorldPointClick(Vector2 screenPosition)
    {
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
        Vector2 worldPoint2D = new Vector2(worldPoint.x, worldPoint.y);

        // Kiểm tra xem điểm click có trúng đối tượng tương tác nào đã cache trong phòng hiện tại không (0 GC)
        if (TryFindClickedInteractable(worldPoint2D, out CachedInteractable clickedInteractable))
        {
            _hasPendingInteractable = true;
            _pendingInteractable = clickedInteractable;

            float interactableX = clickedInteractable.targetTransform != null
                ? clickedInteractable.targetTransform.position.x
                : worldPoint2D.x;
            _clickTargetWorldX = ClampToActiveRoomX(interactableX);
            _hasClickMoveTarget = true;
            return;
        }

        // Click vào vùng sàn/nền trống -> đi ngang tới đúng vị trí X đã kẹp trong biên phòng
        _hasPendingInteractable = false;
        _pendingInteractable = default;
        _clickTargetWorldX = ClampToActiveRoomX(worldPoint2D.x);
        _hasClickMoveTarget = true;
    }

    private void UpdateClickToMoveState()
    {
        float currentX = rb != null ? rb.position.x : transform.position.x;
        float deltaToTarget = _clickTargetWorldX - currentX;

        if (_hasPendingInteractable)
        {
            // Kiểm tra vật thể mục tiêu còn tồn tại và đang bật trong Scene không
            if (_pendingInteractable.component == null || !_pendingInteractable.component.gameObject.activeInHierarchy)
            {
                ClearClickNavigation();
                _activeVelocityX = 0f;
                UpdateFacingAndAnimator(0f);
                return;
            }

            float objX = _pendingInteractable.targetTransform != null
                ? _pendingInteractable.targetTransform.position.x
                : _clickTargetWorldX;
            float distanceToObjectX = Mathf.Abs(objX - currentX);

            // Kích hoạt tương tác ngay khi đã đi vào bán kính interactDistance HOẶC đã chạm biên phòng gần nhất với vật thể
            if (distanceToObjectX <= interactDistance || Mathf.Abs(deltaToTarget) <= arrivalThreshold)
            {
                CachedInteractable targetToTrigger = _pendingInteractable;
                ClearClickNavigation();
                _activeVelocityX = 0f;
                UpdateFacingAndAnimator(0f);
                TriggerCachedInteractable(targetToTrigger);
                return;
            }
        }
        else if (Mathf.Abs(deltaToTarget) <= arrivalThreshold)
        {
            ClearClickNavigation();
            _activeVelocityX = 0f;
            UpdateFacingAndAnimator(0f);
            return;
        }

        _activeVelocityX = Mathf.Sign(deltaToTarget) * moveSpeed;
        UpdateFacingAndAnimator(_activeVelocityX);
    }

    private bool TryFindClickedInteractable(Vector2 worldPoint2D, out CachedInteractable matched)
    {
        for (int i = 0; i < _roomInteractables.Count; i++)
        {
            CachedInteractable entry = _roomInteractables[i];
            if (entry.collider == null || entry.component == null) continue;
            if (!entry.collider.enabled || !entry.collider.gameObject.activeInHierarchy) continue;

            if (entry.collider.OverlapPoint(worldPoint2D))
            {
                matched = entry;
                return true;
            }
        }

        matched = default;
        return false;
    }

    private static void TriggerCachedInteractable(CachedInteractable target)
    {
        if (target.component == null)
        {
            return;
        }

        switch (target.kind)
        {
            case InteractableKind.RoomDoor:
                ((RoomDoor)target.component).TryEnterDoor();
                break;

            case InteractableKind.StoryInteractable:
                ((Chapter1StoryInteractable)target.component).TryInteract();
                break;

            case InteractableKind.PuzzleInteractable:
                ((Chapter1PuzzleInteractable)target.component).TryInteract();
                break;

            case InteractableKind.KeypadInteractable:
                ((KeypadInteractable)target.component).TryInteract();
                break;

            case InteractableKind.ItemLockPuzzle:
                ((ItemLockPuzzle)target.component).TryInteract();
                break;

            case InteractableKind.RadioInteractable:
                ((RadioInteractable)target.component).TryInteract();
                break;

            case InteractableKind.DialogueTrigger:
                ((DialogueTrigger)target.component).PlayDialogue();
                break;
        }
    }

    private void CacheInteractablesInActiveRoom()
    {
        _roomInteractables.Clear();
        if (_activeRoom == null)
        {
            return;
        }

        // Quét 1 lần duy nhất khi vừa đổi phòng (tuyệt đối không chạy trong Update)
        Collider2D[] colliders = _activeRoom.GetComponentsInChildren<Collider2D>(true);
        for (int i = 0; i < colliders.Length; i++)
        {
            Collider2D col = colliders[i];
            if (col == null) continue;

            if (TryBuildCachedInteractable(col, out CachedInteractable cached))
            {
                _roomInteractables.Add(cached);
            }
        }
    }

    private static bool TryBuildCachedInteractable(Collider2D col, out CachedInteractable entry)
    {
        if (col.TryGetComponent(out RoomDoor door))
        {
            entry = new CachedInteractable { collider = col, targetTransform = col.transform, kind = InteractableKind.RoomDoor, component = door };
            return true;
        }

        if (col.TryGetComponent(out Chapter1StoryInteractable storyInteractable))
        {
            entry = new CachedInteractable { collider = col, targetTransform = col.transform, kind = InteractableKind.StoryInteractable, component = storyInteractable };
            return true;
        }

        if (col.TryGetComponent(out Chapter1PuzzleInteractable puzzleInteractable))
        {
            entry = new CachedInteractable { collider = col, targetTransform = col.transform, kind = InteractableKind.PuzzleInteractable, component = puzzleInteractable };
            return true;
        }

        if (col.TryGetComponent(out KeypadInteractable keypadInteractable))
        {
            entry = new CachedInteractable { collider = col, targetTransform = col.transform, kind = InteractableKind.KeypadInteractable, component = keypadInteractable };
            return true;
        }

        if (col.TryGetComponent(out ItemLockPuzzle itemLockPuzzle))
        {
            entry = new CachedInteractable { collider = col, targetTransform = col.transform, kind = InteractableKind.ItemLockPuzzle, component = itemLockPuzzle };
            return true;
        }

        if (col.TryGetComponent(out RadioInteractable radioInteractable))
        {
            entry = new CachedInteractable { collider = col, targetTransform = col.transform, kind = InteractableKind.RadioInteractable, component = radioInteractable };
            return true;
        }

        if (col.TryGetComponent(out DialogueTrigger dialogueTrigger))
        {
            entry = new CachedInteractable { collider = col, targetTransform = col.transform, kind = InteractableKind.DialogueTrigger, component = dialogueTrigger };
            return true;
        }

        entry = default;
        return false;
    }

    // ================= HƯỚNG MẶT, ANIMATOR & KHÓA INPUT =================

    private void UpdateFacingAndAnimator(float velocityX)
    {
        // Lật hướng mặt nhân vật bằng SpriteRenderer.flipX (ảnh gốc quay phải: sang phải flipX = false, sang trái flipX = true)
        if (spriteRenderer != null)
        {
            if (velocityX > 0.05f)
            {
                spriteRenderer.flipX = !spriteDefaultFacesRight;
            }
            else if (velocityX < -0.05f)
            {
                spriteRenderer.flipX = spriteDefaultFacesRight;
            }
        }

        // Chỉ cập nhật Animator Bool 'IsWalking' khi trạng thái đi/đứng thực sự thay đổi
        SetWalkingState(Mathf.Abs(velocityX) > 0.05f);
    }

    private void SetWalkingState(bool isWalking)
    {
        if (_wasWalking == isWalking)
        {
            return;
        }

        _wasWalking = isWalking;
        if (animator != null && animator.runtimeAnimatorController != null)
        {
            animator.SetBool(IsWalkingHash, isWalking);
        }
    }

    private void ForceAnimatorIdle()
    {
        _wasWalking = false;
        if (animator != null && animator.runtimeAnimatorController != null)
        {
            animator.SetBool(IsWalkingHash, false);
        }
    }

    private void SnapToActiveRoomFloor()
    {
        if (_activeRoom == null)
        {
            return;
        }

        float clampedX = _activeRoom.ClampWorldX(transform.position.x);
        float floorY = _activeRoom.GetWorldFloorY();
        Vector3 snappedPos = new Vector3(clampedX, floorY, transform.position.z);

        transform.position = snappedPos;
        if (rb != null)
        {
            rb.position = new Vector2(clampedX, floorY);
            rb.linearVelocity = Vector2.zero;
        }
    }

    private float ClampToActiveRoomX(float worldX)
    {
        return _activeRoom != null ? _activeRoom.ClampWorldX(worldX) : worldX;
    }

    private bool IsMovementBlocked()
    {
        if (!canMove)
            return true;

        if (GameStateManager.Instance != null && GameStateManager.Instance.CurrentState != GameState.FreeRoam)
            return true;

        if (_activeRoom != null && _activeRoom.hideCharacterInRoom)
            return true;

        if (DialogueManager.Instance != null && DialogueManager.Instance.IsDialogueActive)
            return true;

        if (RoomTransitionManager.Instance != null && RoomTransitionManager.Instance.IsTransitioning)
            return true;

        if (InventoryUIController.Instance != null && InventoryUIController.Instance.IsPopupOpen)
            return true;

        if (KeypadUIController.Instance != null && KeypadUIController.Instance.IsOpen)
            return true;

        if (PauseMenuController.Instance != null && PauseMenuController.Instance.IsPaused)
            return true;

        if (SettingsUIController.Instance != null && SettingsUIController.Instance.IsOpen)
            return true;

        if (ItemInspectUIController.Instance != null && ItemInspectUIController.Instance.IsOpen)
            return true;

        if (StoryCardUIController.Instance != null && StoryCardUIController.Instance.IsShowing)
            return true;

        if (VideoCutsceneController.Instance != null && VideoCutsceneController.Instance.IsPlaying)
            return true;

        if (CutsceneVideoManager.Instance != null && CutsceneVideoManager.Instance.IsPlaying)
            return true;

        if (RadioTunerUIController.Instance != null && RadioTunerUIController.Instance.IsOpen)
            return true;

        if (FuseBoxUIController.Instance != null && FuseBoxUIController.Instance.IsOpen)
            return true;

        if (MedicineCabinetUIController.Instance != null && MedicineCabinetUIController.Instance.IsOpen)
            return true;

        if (LightboxClueUIController.Instance != null && LightboxClueUIController.Instance.IsOpen)
            return true;

        return false;
    }

    /// <summary>
    /// Hàm dùng chung xóa sạch trạng thái input, vận tốc vật lý, mục tiêu Point-and-Click và đưa Animator về Idle
    /// để chống tuyệt đối lỗi kẹt nút di chuyển khi đổi trạng thái, chuyển phòng, tắt object hoặc mất focus.
    /// </summary>
    public void ResetMovement()
    {
        ClearClickNavigation();
        moveInput = Vector2.zero;
        _activeVelocityX = 0f;
        _footstepTimer = 0.08f;
        _footstepAudio?.ResetStepTimer();

        if (rb != null)
        {
            rb.linearVelocity = Vector2.zero;
        }

        // Ép ngay về Idle (IsWalking = false) để tránh lỗi chạy tại chỗ
        ForceAnimatorIdle();
    }

    // ================= ĐỌC INPUT (INPUT SYSTEM + LEGACY) & CHẶN XUYÊN UI =================

    private static float ReadHorizontalAxis()
    {
        if (!Application.isFocused)
        {
            return 0f;
        }

        float axis = 0f;

#if ENABLE_INPUT_SYSTEM
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null)
        {
            bool left = keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed;
            bool right = keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed;
            if (left) axis -= 1f;
            if (right) axis += 1f;
            // Trả về trực tiếp kết quả polling từ Keyboard.current (kể cả khi == 0f) để không rơi xuống Legacy Input dễ kẹt phím
            return axis;
        }
#endif

#if ENABLE_LEGACY_INPUT_MANAGER
        axis = Input.GetAxisRaw("Horizontal");
#endif
        return axis;
    }

    private static bool TryGetPointerDownScreenPosition(out Vector2 screenPosition, out int pointerId)
    {
        screenPosition = Vector2.zero;
        pointerId = -1;

#if ENABLE_INPUT_SYSTEM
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

        if (activeTouchPointerId >= 0 && EventSystem.current.IsPointerOverGameObject(activeTouchPointerId))
        {
            return true;
        }

        return EventSystem.current.IsPointerOverGameObject();
    }
}
