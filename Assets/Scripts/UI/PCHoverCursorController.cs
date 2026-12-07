using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>Phân loại 5 trạng thái con trỏ chuột theo ngữ cảnh tương tác trên PC.</summary>
public enum CursorHintType
{
    Default,
    Door,
    Examine,
    Pickup,
    Talk
}

/// <summary>
/// Interface mở rộng theo Open-Closed Principle cho phép các object đặc biệt chủ động khai báo loại con trỏ.
/// </summary>
public interface ICursorHintProvider
{
    CursorHintType CursorHint { get; }
}

/// <summary>
/// Quản lý trọn bộ 5 con trỏ chuột 64x64 kiểu Detention (Default, Door, Examine, Pickup, Talk) trên PC (0-GC):
/// - Dùng Physics2D.OverlapPoint với mảng đệm cố định 8 phần tử và cache phân loại theo InstanceID.
/// - Tự trả về Default (Cursor_Default.png) khi rê trên UI, MainMenu, Pause, Túi đồ, Hội thoại hoặc Mini-game.
/// - Chỉ gọi Cursor.SetCursor khi loại con trỏ thực sự đổi; khôi phục con trỏ hệ thống khi OnDisable / thoát Play Mode.
/// </summary>
public class PCHoverCursorController : MonoBehaviour
{
    private const string MainMenuSceneName = "MainMenu";

    /// <summary>Singleton gọn nhẹ theo vòng đời Scene hiện tại.</summary>
    public static PCHoverCursorController Instance { get; private set; }

    [Header("Bộ 5 ảnh con trỏ 64x64 (Assets/Art/UI/Cursors/)")]
    [Tooltip("Con trỏ mặc định (Cursor_Default.png — mũi tên góc trên-trái).")]
    [SerializeField] private Texture2D defaultCursor;

    [Tooltip("Con trỏ cửa chuyển phòng (Cursor_Door.png — căn tâm).")]
    [SerializeField] private Texture2D doorCursor;

    [Tooltip("Con trỏ soi xét / kiểm tra / mini-game (Cursor_Examine.png — căn tâm).")]
    [SerializeField] private Texture2D examineCursor;

    [Tooltip("Con trỏ nhặt vật phẩm (Cursor_Pickup.png — căn tâm).")]
    [SerializeField] private Texture2D pickupCursor;

    [Tooltip("Con trỏ trò chuyện NPC (Cursor_Talk.png — căn tâm).")]
    [SerializeField] private Texture2D talkCursor;

    [Header("Điểm bấm (Hotspot) & Layer quét 2D")]
    [Tooltip("Hotspot của Cursor_Default tính từ góc trên-trái mũi tên (mặc định 4, 4 cho ảnh 64x64).")]
    [SerializeField] private Vector2 defaultHotspot = new Vector2(4f, 4f);

    [Tooltip("Layer mask quét Collider2D tương tác (mặc định Everything).")]
    [SerializeField] private LayerMask interactableLayers = ~0;

    // Mảng đệm cố định và bảng cache InstanceID -> 0-GC tuyệt đối trong Update()
    private readonly Collider2D[] _overlapBuffer = new Collider2D[8];
    private readonly Dictionary<int, CursorHintType> _colliderHintCache = new Dictionary<int, CursorHintType>(64);
    private ContactFilter2D _contactFilter;
    private Camera _cachedMainCamera;
    private CursorHintType _currentCursorType = (CursorHintType)(-1);

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("[PCHoverCursorController] Phát hiện bản sao trùng lặp trong Scene, tự động hủy bản thừa.");
            Destroy(gameObject);
            return;
        }

        Instance = this;
        _cachedMainCamera = Camera.main;

        _contactFilter = new ContactFilter2D
        {
            useTriggers = true,
            useLayerMask = true,
            layerMask = interactableLayers
        };
    }

    private void Start()
    {
        // Áp dụng ngay Cursor_Default.png xuyên suốt game từ lúc khởi chạy
        ApplyCursor(CursorHintType.Default);
    }

    private void OnDisable()
    {
        ResetToSystemCursor();
    }

    private void OnDestroy()
    {
        ResetToSystemCursor();
        _colliderHintCache.Clear();
        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void OnApplicationQuit()
    {
        ResetToSystemCursor();
    }

    private void Update()
    {
        if (ShouldUseDefaultCursorForUIOrState())
        {
            ApplyCursor(CursorHintType.Default);
            return;
        }

        if (!TryGetMouseScreenPosition(out Vector2 screenPos))
        {
            ApplyCursor(CursorHintType.Default);
            return;
        }

        if (_cachedMainCamera == null)
        {
            _cachedMainCamera = Camera.main;
            if (_cachedMainCamera == null)
            {
                ApplyCursor(CursorHintType.Default);
                return;
            }
        }

        float camDepth = Mathf.Abs(_cachedMainCamera.transform.position.z);
        Vector3 worldPoint = _cachedMainCamera.ScreenToWorldPoint(new Vector3(screenPos.x, screenPos.y, camDepth));
        Vector2 worldPoint2D = new Vector2(worldPoint.x, worldPoint.y);

        int hitCount = Physics2D.OverlapPoint(worldPoint2D, _contactFilter, _overlapBuffer);
        CursorHintType bestHint = CursorHintType.Default;
        int bestPriority = 0;

        for (int i = 0; i < hitCount; i++)
        {
            Collider2D col = _overlapBuffer[i];
            if (col == null || !col.enabled || !col.gameObject.activeInHierarchy)
            {
                continue;
            }

            CursorHintType hint = GetCachedColliderHint(col);
            int priority = GetHintPriority(hint);
            if (priority > bestPriority)
            {
                bestPriority = priority;
                bestHint = hint;
            }
        }

        ApplyCursor(bestHint);
    }

    // ================= ÁP DỤNG CON TRỎ & PHÂN LOẠI (0-GC) =================

    public void ApplyCursor(CursorHintType targetType)
    {
        if (_currentCursorType == targetType)
        {
            return;
        }

        _currentCursorType = targetType;
        Texture2D tex = ResolveTexture(targetType);

        if (tex != null)
        {
            Vector2 hotspot = targetType == CursorHintType.Default
                ? defaultHotspot
                : new Vector2(tex.width * 0.5f, tex.height * 0.5f);
            Cursor.SetCursor(tex, hotspot, CursorMode.Auto);
            return;
        }

        // Fallback về defaultCursor hoặc con trỏ hệ thống nếu chưa gán texture tương ứng
        if (targetType != CursorHintType.Default && defaultCursor != null)
        {
            Cursor.SetCursor(defaultCursor, defaultHotspot, CursorMode.Auto);
            return;
        }

        Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
    }

    private void ResetToSystemCursor()
    {
        _currentCursorType = (CursorHintType)(-1);
        Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
    }

    private Texture2D ResolveTexture(CursorHintType type)
    {
        switch (type)
        {
            case CursorHintType.Door:    return doorCursor;
            case CursorHintType.Examine: return examineCursor;
            case CursorHintType.Pickup:  return pickupCursor;
            case CursorHintType.Talk:    return talkCursor;
            default:                     return defaultCursor;
        }
    }

    private CursorHintType GetCachedColliderHint(Collider2D col)
    {
        int id = col.GetInstanceID();
        if (_colliderHintCache.TryGetValue(id, out CursorHintType cached))
        {
            return cached;
        }

        CursorHintType resolved = ClassifyCollider(col);
        _colliderHintCache[id] = resolved;
        return resolved;
    }

    private static CursorHintType ClassifyCollider(Collider2D col)
    {
        // 1. Ưu tiên cao nhất: component cài đặt ICursorHintProvider
        if (col.TryGetComponent(out ICursorHintProvider provider))
        {
            return provider.CursorHint;
        }

        // 2. Tương thích ngược với CursorOverride đã gắn sẵn trên NPC trong Scene
        if (col.TryGetComponent(out CursorOverride cursorOverride))
        {
            return MapLegacyCursorType(cursorOverride.overrideType);
        }

        // 3. Vật phẩm nhặt
        if (col.TryGetComponent(out WorldItemPickup _))
        {
            return CursorHintType.Pickup;
        }

        // 4. Cửa / điểm chuyển phòng
        if (col.TryGetComponent(out RoomDoor _))
        {
            return CursorHintType.Door;
        }

        // 5. NPC / điểm trò chuyện
        if (col.TryGetComponent(out NpcStoryVisibility _)
            || col.TryGetComponent(out NpcPoseStateController _))
        {
            return CursorHintType.Talk;
        }

        // 6. Điểm kiểm tra, Hộp cầu chì, Tủ thuốc, Hộp đèn soi phim & các vật thể tương tác còn lại
        if (col.TryGetComponent(out Chapter1PuzzleInteractable _)
            || col.TryGetComponent(out KeypadInteractable _)
            || col.TryGetComponent(out ItemLockPuzzle _)
            || col.TryGetComponent(out Chapter1StoryInteractable _)
            || col.TryGetComponent(out DialogueTrigger _))
        {
            return CursorHintType.Examine;
        }

        return CursorHintType.Default;
    }

    private static CursorHintType MapLegacyCursorType(CursorType legacyType)
    {
        switch (legacyType)
        {
            case CursorType.Door:    return CursorHintType.Door;
            case CursorType.Examine: return CursorHintType.Examine;
            case CursorType.Pickup:  return CursorHintType.Pickup;
            case CursorType.Talk:    return CursorHintType.Talk;
            default:                 return CursorHintType.Default;
        }
    }

    private static int GetHintPriority(CursorHintType hint)
    {
        switch (hint)
        {
            case CursorHintType.Pickup:  return 4;
            case CursorHintType.Talk:    return 3;
            case CursorHintType.Door:    return 2;
            case CursorHintType.Examine: return 1;
            default:                     return 0;
        }
    }

    private static bool ShouldUseDefaultCursorForUIOrState()
    {
        if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
        {
            return true;
        }

        if (string.Equals(SceneManager.GetActiveScene().name, MainMenuSceneName, System.StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (GameStateManager.Instance != null && GameStateManager.Instance.CurrentState != GameState.FreeRoam)
        {
            return true;
        }

        if ((PauseMenuController.Instance != null && PauseMenuController.Instance.IsPaused)
            || (SettingsUIController.Instance != null && SettingsUIController.Instance.IsOpen)
            || (DialogueManager.Instance != null && DialogueManager.Instance.IsDialogueActive)
            || (InventoryUIController.Instance != null && InventoryUIController.Instance.IsPopupOpen)
            || (ItemInspectUIController.Instance != null && ItemInspectUIController.Instance.IsOpen)
            || (FuseBoxUIController.Instance != null && FuseBoxUIController.Instance.IsOpen)
            || (MedicineCabinetUIController.Instance != null && MedicineCabinetUIController.Instance.IsOpen)
            || (LightboxClueUIController.Instance != null && LightboxClueUIController.Instance.IsOpen)
            || (KeypadUIController.Instance != null && KeypadUIController.Instance.IsOpen)
            || (StoryCardUIController.Instance != null && StoryCardUIController.Instance.IsShowing)
            || (VideoCutsceneController.Instance != null && VideoCutsceneController.Instance.IsPlaying)
            || (CutsceneVideoManager.Instance != null && CutsceneVideoManager.Instance.IsPlaying)
            || (RoomTransitionManager.Instance != null && RoomTransitionManager.Instance.IsTransitioning))
        {
            return true;
        }

        return false;
    }

    private static bool TryGetMouseScreenPosition(out Vector2 screenPosition)
    {
#if ENABLE_INPUT_SYSTEM
        Mouse mouse = Mouse.current;
        if (mouse != null)
        {
            screenPosition = mouse.position.ReadValue();
            return true;
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        screenPosition = Input.mousePosition;
        return true;
#else
        screenPosition = Vector2.zero;
        return false;
#endif
    }
}
