using UnityEngine;

/// <summary>
/// Điều khiển nhân vật đồng hành đi theo MainCharacter xuyên qua các phòng (tái sử dụng cho nhiều Chapter).
/// - Di chuyển thuần trục X không dùng Rigidbody2D/Collider2D để chống kẹt góc 100%.
/// - Kẹp tọa độ X trong biên phòng [minLocalX, maxLocalX], khóa sàn Y và giữ tỉ lệ chiều cao 94% MainCharacter theo từng phòng.
/// - Tối ưu hiệu suất (0 GC trong Update): cache toàn bộ tham chiếu trong Awake(), đổi mảng Sprite[] trực tiếp không cấp phát bộ nhớ.
/// </summary>
public class EscortFollowerController : MonoBehaviour
{
    private const float TargetMoveDetectEpsilon = 0.002f;
    private const float FaceTargetDeadzoneX = 0.1f;
    private const float DefaultMainBaseHeight = 3.2f;
    private const float DefaultFollowerBaseHeight = 2.85f;
    private static readonly int IsWalkingHash = Animator.StringToHash("IsWalking");

    [Header("Mục tiêu bám theo")]
    [Tooltip("Transform của MainCharacter mà nhân vật đồng hành sẽ bám theo.")]
    [SerializeField] private Transform targetTransform;

    [Tooltip("Bật (true) nếu Sprite gốc của MainCharacter quay mặt sang phải.")]
    [SerializeField] private bool targetDefaultFacesRight = true;

    [Header("Hiển thị & Hoạt ảnh (0-GC)")]
    [Tooltip("SpriteRenderer của object con NpcVisual dùng để hiển thị Idle/Walk và lật flipX.")]
    [SerializeField] private SpriteRenderer visualRenderer;

    [Tooltip("Animator gắn trên NpcVisual (dùng AC_VanNguyet.controller với tham số Bool IsWalking). Tự cache trong Awake nếu để trống.")]
    [SerializeField] private Animator visualAnimator;

    [Tooltip("SpriteRenderer bóng chân ContactShadow đặt dưới chân nhân vật đồng hành (tùy chọn).")]
    [SerializeField] private SpriteRenderer contactShadowRenderer;

    [Tooltip("Sprite đứng yên (Idle) của nhân vật đồng hành.")]
    [SerializeField] private Sprite idleSprite;

    [Tooltip("Mảng khung hình đi bộ ngang (Walk) được cắt từ Sprite Sheet và cache sẵn.")]
    [SerializeField] private Sprite[] walkFrames;

    [Tooltip("Bật (true) nếu ảnh Idle gốc quay mặt sang phải; tắt (false) nếu ảnh Idle gốc quay sang trái (NPC_VanNguyet_Idle quay trái = false).")]
    [SerializeField] private bool idleSpriteFacesRight = false;

    [Tooltip("Bật (true) nếu bộ ảnh Walk gốc quay mặt sang phải; tắt (false) nếu quay sang trái (NPC_VanNguyet_Walk quay phải = true).")]
    [SerializeField] private bool walkSpritesFaceRight = true;

    [Header("Thông số di chuyển & Tỉ lệ phòng")]
    [Tooltip("Khoảng cách bám theo phía sau MainCharacter theo trục X (World Unit).")]
    [Min(0.2f)]
    [SerializeField] private float followDistance = 1.35f;

    [Tooltip("Ngưỡng khoảng cách dừng để chuyển mượt về trạng thái Idle.")]
    [Min(0.01f)]
    [SerializeField] private float stopThreshold = 0.08f;

    [Tooltip("Tốc độ di chuyển ngang (khớp tốc độ đi bộ của MainCharacter).")]
    [Min(0.5f)]
    [SerializeField] private float moveSpeed = 5f;

    [Tooltip("Tốc độ phát khung hình đi bộ (FPS), khớp nhịp bước 7 FPS của MainCharacter.")]
    [Min(1f)]
    [SerializeField] private float walkFrameRate = 7f;

    [Tooltip("Tỉ lệ chiều cao thực tế của nhân vật đồng hành so với MainCharacter trong từng phòng (mặc định 0.94 = 94%).")]
    [Range(0.5f, 1.2f)]
    [SerializeField] private float heightRatioToMain = 0.94f;

    [Tooltip("Chiều cao gốc (scale = 1) của MainCharacter dùng làm mốc quy đổi tỉ lệ (mặc định 3.2 unit).")]
    [Min(0.5f)]
    [SerializeField] private float fallbackMainBaseHeight = DefaultMainBaseHeight;

    // Tham chiếu cache sẵn 1 lần duy nhất trong Awake() — không bao giờ gọi Find()/GetComponent() trong Update()
    private SpriteRenderer _targetSpriteRenderer;
    private RoomNode _currentRoom;
    private float _roomMinX = -7.5f;
    private float _roomMaxX = 7.5f;
    private float _roomFloorY = -3.9f;
    private bool _hasRoomBounds;

    // Trạng thái dẫn đường & hoạt ảnh 0-GC
    private bool _isEscorting;
    private bool _isHiddenInCurrentRoom;
    private bool _targetFacingRight = true;
    private bool _isFacingRight = true;
    private bool _isWalking;
    private bool _hasSyncedAnimatorState;
    private bool _lastAnimatorWalkingState;
    private float _lastTargetX;
    private bool _hasLastTargetX;
    private float _walkFrameTimer;
    private int _currentWalkFrameIndex;

    /// <summary>True khi nhân vật đồng hành đang trong chế độ đi theo MainCharacter qua các phòng.</summary>
    public bool IsEscorting => _isEscorting;

    /// <summary>Phòng hiện tại mà nhân vật đồng hành đang đồng bộ.</summary>
    public RoomNode CurrentRoom => _currentRoom;

    private void Awake()
    {
        CacheReferences();
    }

    private void OnEnable()
    {
        _hasSyncedAnimatorState = false;
        // Giữ trạng thái Idle sạch khi vừa kích hoạt lại
        ResetWalkAnimationToIdle();
        if (targetTransform != null)
        {
            _lastTargetX = targetTransform.position.x;
            _hasLastTargetX = true;
        }
    }

    private void OnDisable()
    {
        _isWalking = false;
        _hasSyncedAnimatorState = false;
        _lastAnimatorWalkingState = false;
    }

    private void Update()
    {
        if (!_isEscorting || _isHiddenInCurrentRoom || targetTransform == null)
        {
            return;
        }

        // Tạm dừng chuyển động khi màn hình chuyển phòng hoặc đang tạm dừng thời gian
        if (Time.timeScale <= 0.0001f
            || (RoomTransitionManager.Instance != null && RoomTransitionManager.Instance.IsTransitioning))
        {
            SetIdleState();
            return;
        }

        float targetX = targetTransform.position.x;
        UpdateTargetFacingDirection(targetX);

        // Tính điểm mục tiêu nằm phía sau hướng di chuyển / hướng nhìn của MainCharacter và kẹp trong tường phòng
        float desiredX = targetX + (_targetFacingRight ? -followDistance : followDistance);
        if (_hasRoomBounds)
        {
            desiredX = Mathf.Clamp(desiredX, _roomMinX, _roomMaxX);
        }

        Vector3 currentPos = transform.position;
        float deltaToDesiredX = desiredX - currentPos.x;

        if (Mathf.Abs(deltaToDesiredX) <= stopThreshold)
        {
            // Đã tới gần vị trí bám theo -> đứng yên Idle và xoay mặt nhẹ về phía MainCharacter
            float deltaToPlayerX = targetX - currentPos.x;
            if (Mathf.Abs(deltaToPlayerX) > FaceTargetDeadzoneX)
            {
                _isFacingRight = deltaToPlayerX > 0f;
            }
            else
            {
                _isFacingRight = _targetFacingRight;
            }

            SetIdleState();
            return;
        }

        // Di chuyển thuần trục X mượt mà theo tốc độ khớp MainCharacter, khóa cứng Y theo mặt sàn phòng
        float nextX = Mathf.MoveTowards(currentPos.x, desiredX, moveSpeed * Time.deltaTime);
        if (_hasRoomBounds)
        {
            nextX = Mathf.Clamp(nextX, _roomMinX, _roomMaxX);
        }

        float actualDeltaX = nextX - currentPos.x;
        transform.position = new Vector3(nextX, _hasRoomBounds ? _roomFloorY : currentPos.y, currentPos.z);

        // Nếu chạm biên phòng và không còn dịch chuyển thực sự -> chuyển ngay về Idle để tránh chạy tại chỗ
        if (Mathf.Abs(actualDeltaX) <= 0.0001f)
        {
            SetIdleState();
            return;
        }

        _isFacingRight = actualDeltaX > 0f;
        UpdateWalkingAnimation(Time.deltaTime);
    }

    // ================= API CÔNG KHAI (DÙNG CHO CHAPTER DIRECTOR & ROOM TRANSITION) =================

    /// <summary>
    /// Bật hoặc tắt chế độ dẫn đường cho nhân vật đồng hành.
    /// Khi bật sẽ tự kích hoạt GameObject và đồng bộ vị trí/tỉ lệ vào phòng hiện tại.
    /// </summary>
    public void SetEscortActive(bool active, RoomNode currentRoom = null)
    {
        _isEscorting = active;

        if (active)
        {
            if (!gameObject.activeSelf)
            {
                gameObject.SetActive(true);
            }

            CacheReferences();

            RoomNode resolvedRoom = currentRoom;
            if (resolvedRoom == null && RoomTransitionManager.Instance != null)
            {
                resolvedRoom = RoomTransitionManager.Instance.CurrentRoom;
            }

            if (resolvedRoom != null)
            {
                SnapToTargetInRoom(resolvedRoom);
            }
            else
            {
                SetVisualVisible(true);
                ResetWalkAnimationToIdle();
            }
        }
        else
        {
            ResetWalkAnimationToIdle();
            SetVisualVisible(false);

            if (gameObject.activeSelf)
            {
                gameObject.SetActive(false);
            }
        }
    }

    /// <summary>
    /// Đồng bộ nhân vật đồng hành ngay khi MainCharacter chuyển sang phòng mới:
    /// cập nhật biên trái/phải, cao độ sàn Y, tỉ lệ 94% MainCharacter, đặt X ngay sau Main và tự ẩn nếu phòng ẩn nhân vật.
    /// </summary>
    public void SnapToTargetInRoom(RoomNode newRoom)
    {
        CacheReferences();
        _currentRoom = newRoom;

        if (newRoom == null)
        {
            _hasRoomBounds = false;
            _isHiddenInCurrentRoom = true;
            SetVisualVisible(false);
            ResetWalkAnimationToIdle();
            return;
        }

        // Cập nhật biên trái/phải và cao độ sàn chuẩn theo RoomNode
        float roomOriginX = newRoom.transform.position.x;
        _roomMinX = roomOriginX + Mathf.Min(newRoom.minLocalX, newRoom.maxLocalX);
        _roomMaxX = roomOriginX + Mathf.Max(newRoom.minLocalX, newRoom.maxLocalX);
        _roomFloorY = newRoom.GetWorldFloorY();
        _hasRoomBounds = true;

        // Tự động ẩn visual trong các phòng ngoại cảnh / bệnh viện thuần Visual Novel
        _isHiddenInCurrentRoom = newRoom.hideCharacterInRoom;
        SetVisualVisible(!_isHiddenInCurrentRoom);

        // Đồng bộ tỉ lệ chiều cao đạt chuẩn 94% chiều cao MainCharacter trong phòng này
        ApplyScaleForRoom(newRoom);

        // Xác định hướng nhìn hiện tại của MainCharacter để đặt follower ngay phía sau lưng (đã kẹp biên phòng)
        ReadTargetFacingFromRenderer();

        float targetX = targetTransform != null ? targetTransform.position.x : roomOriginX;
        float snappedX = Mathf.Clamp(
            targetX + (_targetFacingRight ? -followDistance : followDistance),
            _roomMinX,
            _roomMaxX
        );

        Vector3 currentPos = transform.position;
        transform.position = new Vector3(snappedX, _roomFloorY, currentPos.z);

        _lastTargetX = targetX;
        _hasLastTargetX = true;

        // Xoay mặt về phía MainCharacter (hoặc cùng hướng nếu đang đứng sát biên) và đưa về dáng Idle
        float deltaToPlayer = targetX - snappedX;
        _isFacingRight = Mathf.Abs(deltaToPlayer) > FaceTargetDeadzoneX ? (deltaToPlayer > 0f) : _targetFacingRight;
        ResetWalkAnimationToIdle();
    }

    // ================= XỬ LÝ TỈ LỆ, HƯỚNG MẶT & HOẠT ẢNH (0-GC) =================

    private void ApplyScaleForRoom(RoomNode room)
    {
        float safeRoomScale = (room != null && room.characterScale > 0.01f) ? room.characterScale : 1f;
        float mainBaseHeight = ResolveMainBaseHeight();
        float targetWorldHeight = mainBaseHeight * safeRoomScale * heightRatioToMain;

        float followerBaseHeight = ResolveFollowerBaseHeight();
        float computedScale = followerBaseHeight > 0.001f
            ? (targetWorldHeight / followerBaseHeight)
            : (safeRoomScale * heightRatioToMain);

        transform.localScale = new Vector3(computedScale, computedScale, 1f);
    }

    private float ResolveMainBaseHeight()
    {
        if (_targetSpriteRenderer != null
            && _targetSpriteRenderer.sprite != null
            && _targetSpriteRenderer.sprite.bounds.size.y > 0.1f)
        {
            return _targetSpriteRenderer.sprite.bounds.size.y;
        }

        return fallbackMainBaseHeight > 0.1f ? fallbackMainBaseHeight : DefaultMainBaseHeight;
    }

    private float ResolveFollowerBaseHeight()
    {
        if (idleSprite != null && idleSprite.bounds.size.y > 0.1f)
        {
            return idleSprite.bounds.size.y;
        }

        if (walkFrames != null && walkFrames.Length > 0 && walkFrames[0] != null && walkFrames[0].bounds.size.y > 0.1f)
        {
            return walkFrames[0].bounds.size.y;
        }

        if (visualRenderer != null && visualRenderer.sprite != null && visualRenderer.sprite.bounds.size.y > 0.1f)
        {
            return visualRenderer.sprite.bounds.size.y;
        }

        return DefaultFollowerBaseHeight;
    }

    private void UpdateTargetFacingDirection(float currentTargetX)
    {
        if (_hasLastTargetX)
        {
            float deltaX = currentTargetX - _lastTargetX;
            if (Mathf.Abs(deltaX) > TargetMoveDetectEpsilon)
            {
                _targetFacingRight = deltaX > 0f;
            }
            else
            {
                ReadTargetFacingFromRenderer();
            }
        }
        else
        {
            ReadTargetFacingFromRenderer();
            _hasLastTargetX = true;
        }

        _lastTargetX = currentTargetX;
    }

    private void ReadTargetFacingFromRenderer()
    {
        if (_targetSpriteRenderer == null)
        {
            return;
        }

        _targetFacingRight = targetDefaultFacesRight
            ? !_targetSpriteRenderer.flipX
            : _targetSpriteRenderer.flipX;
    }

    private void UpdateWalkingAnimation(float deltaTime)
    {
        if (visualRenderer == null)
        {
            return;
        }

        // Ưu tiên phát hoạt ảnh qua Animator (AC_VanNguyet.controller, Bool IsWalkingHash — 0 GC)
        if (HasValidAnimator())
        {
            _isWalking = true;
            SetAnimatorWalking(true);
            ApplyFacing(walkSpritesFaceRight);
            return;
        }

        // Fallback dùng mảng Sprite[] trực tiếp khi chưa gắn AnimatorController
        bool hasWalkFrames = walkFrames != null && walkFrames.Length > 0;
        if (!hasWalkFrames)
        {
            SetIdleState();
            return;
        }

        if (!_isWalking)
        {
            _isWalking = true;
            _walkFrameTimer = 0f;
            _currentWalkFrameIndex = 0;
            ApplySpriteAndFacing(walkFrames[0], walkSpritesFaceRight);
            return;
        }

        float frameDuration = 1f / Mathf.Max(1f, walkFrameRate);
        _walkFrameTimer += deltaTime;
        if (_walkFrameTimer >= frameDuration)
        {
            _walkFrameTimer -= frameDuration;
            _currentWalkFrameIndex = (_currentWalkFrameIndex + 1) % walkFrames.Length;
        }

        Sprite frameSprite = walkFrames[_currentWalkFrameIndex];
        ApplySpriteAndFacing(frameSprite != null ? frameSprite : idleSprite, frameSprite != null ? walkSpritesFaceRight : idleSpriteFacesRight);
    }

    private void SetIdleState()
    {
        if (_isWalking)
        {
            _isWalking = false;
            _walkFrameTimer = 0f;
            _currentWalkFrameIndex = 0;
        }

        if (HasValidAnimator())
        {
            SetAnimatorWalking(false);
            ApplyFacing(idleSpriteFacesRight);
            return;
        }

        if (idleSprite != null)
        {
            ApplySpriteAndFacing(idleSprite, idleSpriteFacesRight);
        }
        else if (walkFrames != null && walkFrames.Length > 0 && walkFrames[0] != null)
        {
            ApplySpriteAndFacing(walkFrames[0], walkSpritesFaceRight);
        }
    }

    private void ResetWalkAnimationToIdle()
    {
        _isWalking = false;
        _walkFrameTimer = 0f;
        _currentWalkFrameIndex = 0;
        SetIdleState();
    }

    private bool HasValidAnimator()
    {
        return visualAnimator != null && visualAnimator.runtimeAnimatorController != null;
    }

    private void SetAnimatorWalking(bool walking)
    {
        if (visualAnimator == null || !visualAnimator.isActiveAndEnabled)
        {
            return;
        }

        if (_hasSyncedAnimatorState && _lastAnimatorWalkingState == walking)
        {
            return;
        }

        visualAnimator.SetBool(IsWalkingHash, walking);
        _lastAnimatorWalkingState = walking;
        _hasSyncedAnimatorState = true;
    }

    private void ApplySpriteAndFacing(Sprite targetSprite, bool spriteDefaultFacesRight)
    {
        if (visualRenderer == null)
        {
            return;
        }

        if (targetSprite != null && visualRenderer.sprite != targetSprite)
        {
            visualRenderer.sprite = targetSprite;
        }

        ApplyFacing(spriteDefaultFacesRight);
    }

    private void ApplyFacing(bool spriteDefaultFacesRight)
    {
        if (visualRenderer == null)
        {
            return;
        }

        // Lật hướng mặt chuẩn xác theo hướng mặc định riêng của từng bộ Sprite (Idle quay trái / Walk quay phải)
        bool desiredFlipX = spriteDefaultFacesRight ? !_isFacingRight : _isFacingRight;
        if (visualRenderer.flipX != desiredFlipX)
        {
            visualRenderer.flipX = desiredFlipX;
        }
    }

    private void SetVisualVisible(bool visible)
    {
        if (visualRenderer != null && visualRenderer.enabled != visible)
        {
            visualRenderer.enabled = visible;
        }

        if (contactShadowRenderer != null && contactShadowRenderer.enabled != visible)
        {
            contactShadowRenderer.enabled = visible;
        }
    }

    private void CacheReferences()
    {
        if (visualRenderer == null)
        {
            Transform visualTr = transform.Find("NpcVisual");
            if (visualTr != null)
            {
                visualRenderer = visualTr.GetComponent<SpriteRenderer>();
            }
            if (visualRenderer == null)
            {
                visualRenderer = GetComponentInChildren<SpriteRenderer>(true);
            }
        }

        if (visualAnimator == null)
        {
            if (visualRenderer != null)
            {
                visualAnimator = visualRenderer.GetComponent<Animator>();
            }
            if (visualAnimator == null)
            {
                visualAnimator = GetComponent<Animator>();
            }
            if (visualAnimator == null)
            {
                visualAnimator = GetComponentInChildren<Animator>(true);
            }
        }

        if (contactShadowRenderer == null)
        {
            Transform shadowTr = transform.Find("ContactShadow");
            if (shadowTr != null)
            {
                contactShadowRenderer = shadowTr.GetComponent<SpriteRenderer>();
            }
        }

        if (targetTransform != null && _targetSpriteRenderer == null)
        {
            _targetSpriteRenderer = targetTransform.GetComponent<SpriteRenderer>();
            if (_targetSpriteRenderer == null)
            {
                _targetSpriteRenderer = targetTransform.GetComponentInChildren<SpriteRenderer>(true);
            }
        }
    }
}
