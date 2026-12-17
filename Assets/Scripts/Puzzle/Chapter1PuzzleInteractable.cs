using UnityEngine;
using UnityEngine.EventSystems;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Vật thể tương tác 2D dùng chung cho các mini-game cốt lõi Chương 1 (Hộp cầu chì & Tủ thuốc Phòng Y Tế).
/// Hỗ trợ cả đứng trong vùng Trigger + phím E (PC) lẫn bấm chuột / chạm trực tiếp (Mobile),
/// tự chặn mở khi đang mở bất kỳ UI hoặc hội thoại nào khác.
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class Chapter1PuzzleInteractable : MonoBehaviour
{
    public enum PuzzleType
    {
        FuseBox,
        MedicineCabinet,
        LightboxClue
    }

    [Header("Loại Mini-game Chương 1")]
    [Tooltip("Chọn mini-game sẽ mở khi người chơi tương tác với vật thể này.")]
    [SerializeField] private PuzzleType puzzleType = PuzzleType.FuseBox;

    [Header("Cài đặt tương tác (PC & Mobile)")]
    [Tooltip("Phím tương tác khi nhân vật đứng trong vùng BoxCollider2D Trigger trên PC.")]
    [SerializeField] private KeyCode interactKey = PCInputBindings.InteractKey;

    [Tooltip("Cho phép người chơi click chuột (PC) hoặc chạm trực tiếp (Mobile) lên Collider2D của vật thể.")]
    [SerializeField] private bool allowDirectClickOrTouch = true;

    [Tooltip("Tầm tương tác tối đa (World Units) tính từ MainCharacter tới điểm gần nhất trên Collider2D (dùng ClosestPoint cho vật treo cao như Hộp đèn).")]
    [SerializeField] private float maxInteractDistance = InteractionRangeUtility.DefaultMaxInteractDistance;

    [Header("Nhãn gợi ý nổi & Ẩn Placeholder")]
    [Tooltip("Nội dung hiển thị trên nhãn [E] nổi. Để trống sẽ tự lấy theo loại Mini-game.")]
    [SerializeField] private string customPromptLabel = string.Empty;

    [Tooltip("Bật (true) sau khi đã căn xong vị trí trên tranh để ẩn ô vuông placeholder (alpha = 0) mà vẫn giữ BoxCollider2D và nhãn [E].")]
    [SerializeField] private bool hidePlaceholderVisual = false;

    [Header("Chặn phá trình tự Đêm cúp điện (Chỉ áp dụng cho FuseBox)")]
    [Tooltip("Bật để bắt buộc hoàn tất dẫn Vân Nguyệt về Phòng Ngủ (Ch1_EscortedVanNguyet) trước khi mở Hộp cầu chì lúc đang cúp điện.")]
    [SerializeField] private bool requireVanNguyetEscortedInBlackout = true;

    [Tooltip("Tham chiếu Chapter1Director để hiện thoại nhắc khi chưa đưa Vân Nguyệt về phòng. Để trống sẽ dùng Chapter1Director.Instance.")]
    [SerializeField] private Chapter1Director chapter1Director;

    [Header("Tham chiếu Hộp đèn soi phim (Chỉ áp dụng cho LightboxClue)")]
    [Tooltip("Tham chiếu LightboxClueUIController để mở bảng soi phim. Để trống sẽ tự dùng LightboxClueUIController.Instance.")]
    [SerializeField] private LightboxClueUIController lightboxClueController;

    private Collider2D _collider2D;
    private SpriteRenderer _spriteRenderer;
    private Camera _cachedMainCamera;
    private string _cachedPromptLabel;
    private bool _isPlayerInRange;

    private void Awake()
    {
        _collider2D = GetComponent<Collider2D>();
        _spriteRenderer = GetComponent<SpriteRenderer>();
        _cachedMainCamera = Camera.main;
        _cachedPromptLabel = ResolvePromptLabel();

        if (hidePlaceholderVisual)
        {
            InteractionPromptUI.ApplyPlaceholderVisualAlpha(_spriteRenderer, true);
        }
        else if (_spriteRenderer != null && _spriteRenderer.sprite != null && _spriteRenderer.color.a <= 0.001f)
        {
            Color c = _spriteRenderer.color;
            c.a = 1f;
            _spriteRenderer.color = c;
        }
    }

    private void OnValidate()
    {
        if (hidePlaceholderVisual)
        {
            InteractionPromptUI.ApplyPlaceholderVisualAlpha(GetComponent<SpriteRenderer>(), true);
        }
    }

    private void OnDisable()
    {
        // Chống Phantom Trigger khi tắt RoomNode lúc nhân vật đang đứng trong vùng Trigger
        _isPlayerInRange = false;
        InteractionPromptUI.HidePrompt(this);
    }

    private void Update()
    {
        // 1. Tương tác bằng phím PC khi nhân vật đang đứng trong vùng Trigger (hỗ trợ cả Input System mới & Legacy)
        if (_isPlayerInRange && WasInteractKeyPressed())
        {
            TryInteract();
            return;
        }

        // 2. Tương tác bằng click chuột (PC) hoặc chạm trực tiếp (Mobile) lên Collider2D
        if (!allowDirectClickOrTouch || _collider2D == null || !_collider2D.enabled)
        {
            return;
        }

        if (!TryGetPointerDownScreenPosition(out Vector2 screenPosition, out int pointerId))
        {
            return;
        }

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

        if (_collider2D.OverlapPoint(worldPoint))
        {
            if (InteractionRangeUtility.CheckRangeOrNotifyTooFar(this, maxInteractDistance, _isPlayerInRange))
            {
                TryInteract();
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

    private string ResolvePromptLabel()
    {
        if (!string.IsNullOrWhiteSpace(customPromptLabel))
        {
            return customPromptLabel.Trim();
        }

        switch (puzzleType)
        {
            case PuzzleType.FuseBox:         return "Kiểm tra Hộp cầu chì";
            case PuzzleType.MedicineCabinet: return "Kiểm tra Tủ thuốc";
            case PuzzleType.LightboxClue:    return "Hộp đèn soi phim";
            default:                         return $"Kiểm tra {gameObject.name}";
        }
    }

    private bool WasInteractKeyPressed()
    {
        return PCInputBindings.WasInteractKeyPressed();
    }

    /// <summary>Hàm bọc void tiện gắn trực tiếp vào UnityEvent trên Inspector.</summary>
    public void Interact()
    {
        TryInteract();
    }

    /// <summary>Kiểm tra không có UI/Hội thoại nào đang chiếm màn hình rồi mở mini-game tương ứng.</summary>
    public bool TryInteract()
    {
        if (IsAnyBlockingUIOrDialogueActive())
        {
            return false;
        }

        switch (puzzleType)
        {
            case PuzzleType.FuseBox:
                if (IsFuseBoxBlockedByUnescortedVanNguyet())
                {
                    if (AudioManager.Instance != null)
                    {
                        AudioManager.Instance.PlaySFX(AudioKeys.SFX_Keypad_Error);
                    }

                    Chapter1Director director = chapter1Director != null ? chapter1Director : Chapter1Director.Instance;
                    if (director != null)
                    {
                        director.ShowNight1NeedEscortBeforeFuseBoxDialogue();
                    }
                    return false;
                }
                return FuseBoxUIController.Instance != null && FuseBoxUIController.Instance.Open();

            case PuzzleType.MedicineCabinet:
                return MedicineCabinetUIController.Instance != null && MedicineCabinetUIController.Instance.Open();

            case PuzzleType.LightboxClue:
            {
                LightboxClueUIController targetLightbox = lightboxClueController != null
                    ? lightboxClueController
                    : LightboxClueUIController.Instance;
                if (targetLightbox == null)
                {
                    return false;
                }

                // Tự truyền alreadySolved = true nếu người chơi đã tìm thấy manh mối Ch1_FoundMedicineClue để xem lại phim đã khớp
                bool hasFoundClue = GameStateManager.Instance != null
                                    && GameStateManager.Instance.GetPuzzleState(Chapter1Director.FlagFoundMedicineClue);
                return targetLightbox.Open(hasFoundClue);
            }

            default:
                return false;
        }
    }

    private bool IsFuseBoxBlockedByUnescortedVanNguyet()
    {
        if (!requireVanNguyetEscortedInBlackout || GameStateManager.Instance == null)
        {
            return false;
        }

        // Nếu đã đưa Vân Nguyệt vào Phòng Ngủ (Ch1_EscortedVanNguyet == true) -> cho mở Hộp cầu chì bình thường
        if (GameStateManager.Instance.GetPuzzleState(Chapter1Director.FlagEscortedVanNguyet))
        {
            return false;
        }

        // Chỉ chặn khi thực sự đang trong sự cố cúp điện (Global Light 2D = 0f, chưa sửa xong cầu chì)
        if (PowerOutageLightingController.Instance != null)
        {
            return PowerOutageLightingController.Instance.IsCurrentlyInPowerOutage();
        }

        Chapter1Director director = chapter1Director != null ? chapter1Director : Chapter1Director.Instance;
        return director != null && director.IsBlackoutBeforePowerRestored();
    }

    private static bool IsAnyBlockingUIOrDialogueActive()
    {
        if (RoomTransitionManager.Instance != null && RoomTransitionManager.Instance.IsTransitioning) return true;
        if (DialogueManager.Instance != null && DialogueManager.Instance.IsDialogueActive) return true;
        if (KeypadUIController.Instance != null && KeypadUIController.Instance.IsOpen) return true;
        if (InventoryUIController.Instance != null && InventoryUIController.Instance.IsPopupOpen) return true;
        if (ItemInspectUIController.Instance != null && ItemInspectUIController.Instance.IsOpen) return true;
        if (PauseMenuController.Instance != null && PauseMenuController.Instance.IsPaused) return true;
        if (SettingsUIController.Instance != null && SettingsUIController.Instance.IsOpen) return true;
        if (StoryCardUIController.Instance != null && StoryCardUIController.Instance.IsShowing) return true;
        if (FuseBoxUIController.Instance != null && FuseBoxUIController.Instance.IsOpen) return true;
        if (MedicineCabinetUIController.Instance != null && MedicineCabinetUIController.Instance.IsOpen) return true;
        if (LightboxClueUIController.Instance != null && LightboxClueUIController.Instance.IsOpen) return true;

        return false;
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
