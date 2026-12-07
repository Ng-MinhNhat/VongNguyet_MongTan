using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Quản lý con trỏ chuột động kiểu Detention / Fran Bow (Default, Examine, Pickup, Door, Talk):
/// - Cache sẵn Camera.main và danh sách phân loại Collider2D để tuyệt đối không gọi Find() hay GetComponent() mỗi frame.
/// - Dùng Physics2D.OverlapPoint với ContactFilter2D và mảng Collider2D[] cấp phát sẵn 1 lần (0-GC).
/// - Chỉ phân loại lại khi đổi Collider dưới con trỏ và chỉ gọi Cursor.SetCursor khi kiểu con trỏ thực sự thay đổi.
/// - Tự động trả về Default khi con trỏ nằm trên UI hoặc khi đang mở Dialogue / Inventory / Pause / Mini-game / Cutscene.
/// - Tự bỏ qua vòng lặp trên thiết bị thuần cảm ứng (Android/iOS không có chuột) để tiết kiệm CPU.
/// </summary>
public class CustomCursorManager : MonoBehaviour
{
    /// <summary>Cấu hình 1 loại con trỏ gồm Texture2D và tọa độ điểm bấm Hotspot (tính từ góc trên-trái ảnh).</summary>
    [Serializable]
    public struct CursorVisualEntry
    {
        [Tooltip("Loại con trỏ tương ứng với enum CursorType.")]
        public CursorType type;

        [Tooltip("Ảnh con trỏ 64x64 (Texture Type = Cursor, Alpha Is Transparency = true).")]
        public Texture2D texture;

        [Tooltip("Tọa độ điểm bấm (Hotspot) theo pixel từ góc trên-trái: Default (4,4), các icon khác ở tâm (32,32).")]
        public Vector2 hotspot;
    }

    /// <summary>Singleton gọn nhẹ theo vòng đời Scene hiện tại.</summary>
    public static CustomCursorManager Instance { get; private set; }

    [Header("Cấu hình bộ con trỏ chuột (64x64 Cursor Texture)")]
    [Tooltip("Danh sách ảnh và Hotspot theo từng CursorType. Dùng menu 'Vong Nguyet > Art > 12. Setup Custom Cursor System' để tự động điền đủ 5 bộ.")]
    [SerializeField] private List<CursorVisualEntry> cursorEntries = new List<CursorVisualEntry>
    {
        new CursorVisualEntry { type = CursorType.Default, hotspot = new Vector2(4f, 4f) },
        new CursorVisualEntry { type = CursorType.Examine, hotspot = new Vector2(32f, 32f) },
        new CursorVisualEntry { type = CursorType.Pickup,  hotspot = new Vector2(32f, 32f) },
        new CursorVisualEntry { type = CursorType.Door,    hotspot = new Vector2(32f, 32f) },
        new CursorVisualEntry { type = CursorType.Talk,    hotspot = new Vector2(32f, 32f) }
    };

    [Header("Tùy chọn hệ thống")]
    [Tooltip("Chế độ vẽ con trỏ (Auto ưu tiên phần cứng mượt mà trên PC, fallback phần mềm nếu cần).")]
    [SerializeField] private CursorMode cursorMode = CursorMode.Auto;

    // Bảng tra cứu O(1) xây 1 lần trong Awake() để không duyệt List hay cấp phát GC mỗi frame
    private readonly Dictionary<CursorType, CursorVisualEntry> _visualLookup = new Dictionary<CursorType, CursorVisualEntry>(8);

    // Mảng đệm cố định dùng cho Physics2D.OverlapPoint (Unity 6) — tuyệt đối 0-GC trong Update()
    private readonly Collider2D[] _overlapBuffer = new Collider2D[8];
    private ContactFilter2D _overlapFilter;

    // Cache phân loại theo InstanceID của Collider2D để tránh gọi GetComponent() lặp lại khi rê chuột qua lại
    private readonly Dictionary<int, CursorType> _colliderTypeCache = new Dictionary<int, CursorType>(64);

    // Cache trạng thái frame trước để chỉ gọi phân loại & Cursor.SetCursor khi thực sự có thay đổi
    private Camera _cachedMainCamera;
    private Collider2D _lastHoveredCollider;
    private CursorType _lastHoveredCursorType = CursorType.Default;
    private CursorType _currentCursorType = (CursorType)(-1);

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("[CustomCursorManager] Phát hiện bản sao trùng lặp trong Scene, tự động hủy bản thừa.");
            Destroy(gameObject);
            return;
        }

        Instance = this;

        BuildVisualLookup();
        InitializeOverlapFilter();
        _cachedMainCamera = Camera.main;
    }

    private void OnEnable()
    {
        // Áp dụng ngay con trỏ mặc định khi bật trên PC/Editor
        if (IsMouseSupportedAndPresent())
        {
            ApplyCursor(CursorType.Default);
        }
    }

    private void Start()
    {
        if (_cachedMainCamera == null)
        {
            _cachedMainCamera = Camera.main;
        }
    }

    private void OnDisable()
    {
        ResetToSystemCursor();
    }

    private void OnDestroy()
    {
        ResetToSystemCursor();
        _colliderTypeCache.Clear();

        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void OnApplicationQuit()
    {
        // Đảm bảo khôi phục sạch con trỏ hệ thống khi thoát game hoặc dừng Play Mode
        ResetToSystemCursor();
    }

    private void Update()
    {
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
        // Bỏ qua hoàn toàn trên thiết bị cảm ứng di động không có chuột để tiết kiệm CPU
        if (!IsMouseSupportedAndPresent())
        {
            return;
        }
#else
        if (!IsMouseSupportedAndPresent())
        {
            return;
        }
#endif

        // 1. Nếu chuột nằm trên UI hoặc đang mở Dialogue / Inventory / Pause / Mini-game / Cutscene -> lập tức trả về Default
        if (IsPointerOverUI() || IsAnyBlockingUIOrCutsceneActive())
        {
            _lastHoveredCollider = null;
            _lastHoveredCursorType = CursorType.Default;
            ApplyCursor(CursorType.Default);
            return;
        }

        // 2. Lấy tọa độ chuột màn hình hiện tại (tương thích cả Input System mới & Legacy Input)
        if (!TryGetMouseScreenPosition(out Vector2 screenPos))
        {
            return;
        }

        // 3. Chiếu sang tọa độ thế giới 2D bằng Camera đã cache sẵn (không gọi Camera.main lặp lại khi hợp lệ)
        if (_cachedMainCamera == null)
        {
            _cachedMainCamera = Camera.main;
            if (_cachedMainCamera == null)
            {
                return;
            }
        }

        float cameraDepth = Mathf.Abs(_cachedMainCamera.transform.position.z);
        Vector3 worldPos = _cachedMainCamera.ScreenToWorldPoint(new Vector3(screenPos.x, screenPos.y, cameraDepth));

        // 4. Dò toàn bộ Collider2D dưới con trỏ không cấp phát rác GC (bỏ qua CameraBounds để không bị che vật thể bên dưới)
        int hitCount = Physics2D.OverlapPoint(new Vector2(worldPos.x, worldPos.y), _overlapFilter, _overlapBuffer);
        Collider2D bestCollider = null;
        CursorType resolvedType = CursorType.Default;

        if (hitCount > 0)
        {
            bestCollider = FindBestInteractableCollider(hitCount, out resolvedType);
        }

        // 5. Cập nhật cache _lastHoveredCollider và chỉ gọi Cursor.SetCursor khi kiểu con trỏ thực sự đổi
        _lastHoveredCollider = bestCollider;
        _lastHoveredCursorType = resolvedType;
        ApplyCursor(resolvedType);
    }

    /// <summary>Xóa cache phân loại Collider2D (gọi nếu có đối tượng đổi CursorOverride lúc chạy).</summary>
    public void InvalidateColliderCache()
    {
        _colliderTypeCache.Clear();
        _lastHoveredCollider = null;
        _lastHoveredCursorType = CursorType.Default;
    }

    // ================= PHÂN LOẠI COLLIDER 0-GC & ƯU TIÊN =================

    private Collider2D FindBestInteractableCollider(int hitCount, out CursorType bestCursorType)
    {
        // Fast-path: nếu đúng 1 collider và trùng _lastHoveredCollider -> dùng ngay kết quả đã cache, không kiểm tra lại
        if (hitCount == 1)
        {
            Collider2D single = _overlapBuffer[0];
            if (single == _lastHoveredCollider)
            {
                bestCursorType = _lastHoveredCursorType;
                return single;
            }
        }

        Collider2D chosenCollider = null;
        CursorType chosenType = CursorType.Default;
        int bestPriority = 0;

        for (int i = 0; i < hitCount; i++)
        {
            Collider2D col = _overlapBuffer[i];
            if (col == null || !col.enabled)
            {
                continue;
            }

            // Nếu trùng _lastHoveredCollider -> lấy luôn _lastHoveredCursorType, tránh tra cứu lại
            CursorType candidateType = (col == _lastHoveredCollider)
                ? _lastHoveredCursorType
                : GetOrClassifyCollider(col);

            if (candidateType == CursorType.Default)
            {
                continue;
            }

            int priority = GetCursorPriority(candidateType);
            if (priority > bestPriority)
            {
                bestPriority = priority;
                chosenType = candidateType;
                chosenCollider = col;
            }
        }

        bestCursorType = chosenType;
        return chosenCollider;
    }

    /// <summary>
    /// Phân loại Collider2D theo thứ tự ưu tiên chuẩn:
    /// CursorOverride -> WorldItemPickup -> RoomDoor -> Mini-game/Story/ItemLock -> DialogueTrigger.
    /// Chỉ chạy TryGetComponent đúng 1 lần cho mỗi Collider rồi lưu vào _colliderTypeCache.
    /// </summary>
    private CursorType GetOrClassifyCollider(Collider2D col)
    {
        int instanceId = col.GetInstanceID();
        if (_colliderTypeCache.TryGetValue(instanceId, out CursorType cached))
        {
            return cached;
        }

        CursorType classified = ClassifyColliderComponents(col);
        _colliderTypeCache[instanceId] = classified;
        return classified;
    }

    private static CursorType ClassifyColliderComponents(Collider2D col)
    {
        // 1. Ưu tiên cao nhất: CursorOverride gắn trực tiếp trên đối tượng (VD: NPC Interact_VanNguyet_Sot -> Talk)
        if (col.TryGetComponent(out CursorOverride cursorOverride))
        {
            return cursorOverride.overrideType;
        }

        // 2. Vật phẩm nhặt được ngoài bản đồ
        if (col.TryGetComponent(out WorldItemPickup _))
        {
            return CursorType.Pickup;
        }

        // 3. Cửa chuyển phòng & lối ra mép màn hình (Edge Exit)
        if (col.TryGetComponent(out RoomDoor _))
        {
            return CursorType.Door;
        }

        // 4. Mini-game, két sắt, ổ khóa vật phẩm và điểm tương tác cốt truyện (giường, báo, nhật ký...)
        if (col.TryGetComponent(out Chapter1PuzzleInteractable _)
            || col.TryGetComponent(out KeypadInteractable _)
            || col.TryGetComponent(out ItemLockPuzzle _)
            || col.TryGetComponent(out Chapter1StoryInteractable _))
        {
            return CursorType.Examine;
        }

        // 5. Điểm kích hoạt hội thoại / soi xét chung
        if (col.TryGetComponent(out DialogueTrigger _))
        {
            return CursorType.Examine;
        }

        return CursorType.Default;
    }

    private static int GetCursorPriority(CursorType type)
    {
        // Khi vật phẩm nằm chồng trên bàn/két hoặc NPC đứng gần cửa, ưu tiên nhặt/nói chuyện trước soi xét chung
        switch (type)
        {
            case CursorType.Pickup:  return 4;
            case CursorType.Talk:    return 3;
            case CursorType.Door:    return 2;
            case CursorType.Examine: return 1;
            default:                 return 0;
        }
    }

    // ================= ÁP DỤNG & KHÔI PHỤC CON TRỎ =================

    private void ApplyCursor(CursorType targetType)
    {
        // Chỉ gọi Cursor.SetCursor khi kiểu con trỏ thực sự đổi để tiết kiệm tối đa hiệu năng
        if (targetType == _currentCursorType)
        {
            return;
        }

        _currentCursorType = targetType;

        if (_visualLookup.TryGetValue(targetType, out CursorVisualEntry entry) && entry.texture != null)
        {
            Cursor.SetCursor(entry.texture, entry.hotspot, cursorMode);
            return;
        }

        // Fallback về Default texture nếu loại yêu cầu chưa được gán ảnh, hoặc về con trỏ hệ thống
        if (targetType != CursorType.Default
            && _visualLookup.TryGetValue(CursorType.Default, out CursorVisualEntry defaultEntry)
            && defaultEntry.texture != null)
        {
            Cursor.SetCursor(defaultEntry.texture, defaultEntry.hotspot, cursorMode);
            return;
        }

        Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
    }

    private void ResetToSystemCursor()
    {
        _lastHoveredCollider = null;
        _lastHoveredCursorType = CursorType.Default;
        _currentCursorType = (CursorType)(-1);
        Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
    }

    private void BuildVisualLookup()
    {
        _visualLookup.Clear();
        if (cursorEntries == null)
        {
            return;
        }

        for (int i = 0; i < cursorEntries.Count; i++)
        {
            CursorVisualEntry entry = cursorEntries[i];
            _visualLookup[entry.type] = entry;
        }
    }

    private void InitializeOverlapFilter()
    {
        _overlapFilter = ContactFilter2D.noFilter;
        _overlapFilter.useTriggers = true;
    }

    // ================= KIỂM TRA UI / TRẠNG THÁI & ĐA NỀN TẢNG =================

    private static bool IsPointerOverUI()
    {
        return EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
    }

    /// <summary>Trả về true nếu bất kỳ UI, hội thoại, mini-game, cắt cảnh hay chuyển phòng nào đang hoạt động.</summary>
    private static bool IsAnyBlockingUIOrCutsceneActive()
    {
        if (DialogueManager.Instance != null && DialogueManager.Instance.IsDialogueActive) return true;
        if (InventoryUIController.Instance != null && InventoryUIController.Instance.IsPopupOpen) return true;
        if (ItemInspectUIController.Instance != null && ItemInspectUIController.Instance.IsOpen) return true;
        if (PauseMenuController.Instance != null && PauseMenuController.Instance.IsPaused) return true;
        if (SettingsUIController.Instance != null && SettingsUIController.Instance.IsOpen) return true;
        if (StoryCardUIController.Instance != null && StoryCardUIController.Instance.IsShowing) return true;
        if (VideoCutsceneController.Instance != null && VideoCutsceneController.Instance.IsPlaying) return true;
        if (CutsceneVideoManager.Instance != null && CutsceneVideoManager.Instance.IsPlaying) return true;
        if (FuseBoxUIController.Instance != null && FuseBoxUIController.Instance.IsOpen) return true;
        if (MedicineCabinetUIController.Instance != null && MedicineCabinetUIController.Instance.IsOpen) return true;
        if (KeypadUIController.Instance != null && KeypadUIController.Instance.IsOpen) return true;
        if (RoomTransitionManager.Instance != null && RoomTransitionManager.Instance.IsTransitioning) return true;
        return false;
    }

    private static bool IsMouseSupportedAndPresent()
    {
#if ENABLE_INPUT_SYSTEM
        if (Mouse.current != null)
        {
            return true;
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.mousePresent)
        {
            return true;
        }
#endif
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
        if (Input.mousePresent)
        {
            Vector3 pos = Input.mousePosition;
            screenPosition = new Vector2(pos.x, pos.y);
            return true;
        }
#endif
        screenPosition = Vector2.zero;
        return false;
    }
}
