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
        MedicineCabinet
    }

    [Header("Loại Mini-game Chương 1")]
    [Tooltip("Chọn mini-game sẽ mở khi người chơi tương tác với vật thể này.")]
    [SerializeField] private PuzzleType puzzleType = PuzzleType.FuseBox;

    [Header("Cài đặt tương tác (PC & Mobile)")]
    [Tooltip("Phím tương tác khi nhân vật đứng trong vùng BoxCollider2D Trigger trên PC.")]
    [SerializeField] private KeyCode interactKey = KeyCode.E;

    [Tooltip("Cho phép người chơi click chuột (PC) hoặc chạm trực tiếp (Mobile) lên Collider2D của vật thể.")]
    [SerializeField] private bool allowDirectClickOrTouch = true;

    private Collider2D _collider2D;
    private Camera _cachedMainCamera;
    private bool _isPlayerInRange;

    private void Awake()
    {
        _collider2D = GetComponent<Collider2D>();
        _cachedMainCamera = Camera.main;
    }

    private void OnDisable()
    {
        // Chống Phantom Trigger khi tắt RoomNode lúc nhân vật đang đứng trong vùng Trigger
        _isPlayerInRange = false;
    }

    private void Update()
    {
        // 1. Tương tác bằng phím PC khi nhân vật đang đứng trong vùng Trigger
#if ENABLE_LEGACY_INPUT_MANAGER
        if (_isPlayerInRange && Input.GetKeyDown(interactKey))
        {
            TryInteract();
            return;
        }
#endif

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
            TryInteract();
        }
    }

    private void OnTriggerEnter2D(Collider2D collision)
    {
        if (collision.CompareTag("Player"))
        {
            _isPlayerInRange = true;
        }
    }

    private void OnTriggerExit2D(Collider2D collision)
    {
        if (collision.CompareTag("Player"))
        {
            _isPlayerInRange = false;
        }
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
                return FuseBoxUIController.Instance != null && FuseBoxUIController.Instance.Open();

            case PuzzleType.MedicineCabinet:
                return MedicineCabinetUIController.Instance != null && MedicineCabinetUIController.Instance.Open();

            default:
                return false;
        }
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
