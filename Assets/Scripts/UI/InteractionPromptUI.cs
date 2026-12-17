using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Hệ thống gợi ý tương tác nổi kiểu Detention (uGUI + TextMeshPro):
/// - Tái sử dụng duy nhất 1 GameObject nhãn (CanvasGroup + SetActive), tuyệt đối không Instantiate/Destroy lúc chạy.
/// - Quản lý danh sách nhỏ các vùng Trigger đang chồng nhau để luôn hiển thị đối tượng gần nhân vật nhất.
/// - Tự động ẩn tức thì khi rời vùng Trigger hoặc khi mở Dialogue / Inventory / Mini-game / Pause / Chuyển phòng.
/// - Tối ưu 0-GC trong LateUpdate(): không gọi Find()/GetComponent(), dùng StringBuilder tái sử dụng và chỉ đổi text khi mục tiêu thay đổi.
/// </summary>
public class InteractionPromptUI : MonoBehaviour
{
    /// <summary>Vị trí neo của nhãn gợi ý tương tác trên màn hình.</summary>
    public enum PromptAnchorMode
    {
        AboveInteractable, // Nổi ngay phía trên vật thể tương tác
        AbovePlayer        // Nổi phía trên đầu nhân vật chính
    }

    private struct PromptEntry
    {
        public Component source;
        public Transform anchorTransform;
        public Collider2D anchorCollider;
        public string actionLabel;
        public KeyCode key;
        public int priority;
    }

    /// <summary>Singleton gọn nhẹ theo vòng đời Scene hiện tại (không dùng DontDestroyOnLoad).</summary>
    public static InteractionPromptUI Instance { get; private set; }

    [Header("Tham chiếu UI (uGUI + TextMeshPro)")]
    [Tooltip("Canvas gốc chứa nhãn gợi ý tương tác.")]
    [SerializeField] private Canvas rootCanvas;

    [Tooltip("RectTransform của Canvas gốc dùng để quy đổi tọa độ màn hình sang tọa độ UI.")]
    [SerializeField] private RectTransform canvasRectTransform;

    [Tooltip("GameObject khung nhãn duy nhất được tái sử dụng (bật/tắt thay vì Instantiate/Destroy).")]
    [SerializeField] private GameObject promptRoot;

    [Tooltip("RectTransform của khung nhãn để di chuyển bám theo vật thể hoặc đầu nhân vật.")]
    [SerializeField] private RectTransform promptRectTransform;

    [Tooltip("CanvasGroup trên khung nhãn để làm mượt hiệu ứng hiện và ẩn tức thì.")]
    [SerializeField] private CanvasGroup promptCanvasGroup;

    [Tooltip("TextMeshPro hiển thị nội dung ngắn gọn, VD: [E] Nhặt Chìa khóa kho.")]
    [SerializeField] private TMP_Text promptText;

    [Header("Vị trí & Hiệu ứng hiển thị")]
    [Tooltip("Chọn vị trí nổi của nhãn: phía trên đầu nhân vật (AbovePlayer — mặc định để không che mặt) hoặc phía trên vật thể (AboveInteractable).")]
    [SerializeField] private PromptAnchorMode anchorMode = PromptAnchorMode.AbovePlayer;

    [Tooltip("Khoảng đệm (World Unit) phía trên đỉnh đầu nhân vật (SpriteRenderer.bounds.max.y + 0.45f) để khung gợi ý không bao giờ che mặt.")]
    [SerializeField] private float aboveHeadPadding = 0.45f;

    [Tooltip("Khoảng đệm (World Unit) tính từ mép trên Collider2D của vật thể lên nhãn khi dùng chế độ AboveInteractable.")]
    [SerializeField] private float aboveColliderPadding = 0.45f;

    [Tooltip("Độ lệch Y dự phòng (World Unit) khi vật thể không truyền Collider2D.")]
    [SerializeField] private float fallbackWorldOffsetY = 1.2f;

    [Tooltip("Độ lệch Y dự phòng (World Unit) phía trên chân nhân vật nếu chưa tìm thấy SpriteRenderer của MainCharacter.")]
    [SerializeField] private float playerHeadOffsetY = 4.2f;

    [Tooltip("Tốc độ hiện mờ dần của nhãn (dùng unscaledDeltaTime). Khi ẩn sẽ tắt ngay lập tức.")]
    [SerializeField] private float fadeInSpeed = 14f;

    [Tooltip("Khoảng đệm an toàn (pixel UI) giữ nhãn không bị cắt khỏi 4 mép màn hình 16:9.")]
    [SerializeField] private float screenEdgePadding = 28f;

    [Tooltip("Mã màu Hex làm nổi bật phím bấm [E] (mặc định vàng nhạt #E8C27A kiểu Detention).")]
    [SerializeField] private string keyHighlightHex = "E8C27A";

    // Bộ đệm tái sử dụng cố định để đảm bảo 0-GC trong LateUpdate()
    private readonly List<PromptEntry> _activeEntries = new List<PromptEntry>(8);
    private readonly StringBuilder _textBuilder = new StringBuilder(64);

    // Cache sẵn Camera, Transform/SpriteRenderer nhân vật và sự kiện chuyển phòng ở Awake/Start
    private Camera _cachedMainCamera;
    private Transform _cachedPlayerTransform;
    private SpriteRenderer _cachedPlayerSpriteRenderer;
    private RoomTransitionManager _subscribedRoomManager;

    // Cache trạng thái hiển thị gần nhất để tránh cấp phát chuỗi mỗi frame
    private Component _displayedSource;
    private string _displayedLabel;
    private KeyCode _displayedKey = KeyCode.None;
    private bool _isPromptVisible;
    private string _tempFeedbackMessage = string.Empty;
    private float _tempFeedbackEndTime = -1f;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("[InteractionPromptUI] Phát hiện bản sao trùng lặp trong Scene, tự động hủy bản thừa.");
            Destroy(gameObject);
            return;
        }

        Instance = this;
        CacheReferencesOnce();
        HideImmediate();
    }

    private void OnEnable()
    {
        TrySubscribeRoomChanged();
    }

    private void Start()
    {
        // Đảm bảo đăng ký được sự kiện chuyển phòng ngay cả khi Execution Order khác nhau
        TrySubscribeRoomChanged();
        CachePlayerTransformIfNeeded();
    }

    private void OnDisable()
    {
        UnsubscribeRoomChanged();
        ClearAllPrompts();
    }

    private void OnDestroy()
    {
        UnsubscribeRoomChanged();
        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void LateUpdate()
    {
        if (promptRoot == null || promptRectTransform == null)
        {
            return;
        }

        // 1. Dọn các đối tượng đã bị tắt hoặc hủy (duyệt ngược, 0 GC)
        PruneInactiveEntries();

        // 2. Tự động ẩn nhãn ngay lập tức khi đang mở Dialogue / Inventory / Mini-game / Pause
        if (IsAnyBlockingStateActive())
        {
            HideImmediate();
            return;
        }

        // 2b. Nếu không có vật thể trong tầm nhưng đang hiện thông báo tạm thời (VD: "Lại gần hơn để tương tác.")
        if (_activeEntries.Count == 0)
        {
            if (Time.unscaledTime < _tempFeedbackEndTime && !string.IsNullOrEmpty(_tempFeedbackMessage))
            {
                ShowTemporaryFeedbackVisual();
            }
            else
            {
                HideImmediate();
            }
            return;
        }

        // 3. Chọn đối tượng ưu tiên (gần nhân vật nhất theo trục X nếu có nhiều vùng Trigger chồng lên nhau)
        int bestIndex = SelectBestEntryIndex();
        if (bestIndex < 0)
        {
            HideImmediate();
            return;
        }

        PromptEntry activeEntry = _activeEntries[bestIndex];
        UpdatePromptVisual(activeEntry);
        UpdatePromptScreenPosition(activeEntry);
    }

    // ================= API TĨNH GỌN CHO MỌI INTERACTABLE (DRY) =================

    /// <summary>Đăng ký hoặc cập nhật nhãn gợi ý khi nhân vật bước vào vùng Trigger của vật thể (có hỗ trợ mức ưu tiên).</summary>
    public static void ShowPrompt(
        Component source,
        Transform anchorTransform,
        Collider2D anchorCollider,
        string actionLabel,
        KeyCode key = PCInputBindings.InteractKey,
        int priority = 0)
    {
        if (Instance == null || source == null)
        {
            return;
        }

        // Chuẩn hóa toàn bộ nhãn tương tác PC về phím chuẩn PCInputBindings.InteractKey ([F])
        Instance.RegisterPrompt(source, anchorTransform, anchorCollider, actionLabel, PCInputBindings.InteractKey, priority);
    }

    /// <summary>
    /// Kiểm tra nhanh (0 GC) xem source có đang là mục tiêu tương tác ưu tiên cao nhất trong vùng Trigger chồng nhau hay không.
    /// Giúp tránh xung đột phím [E] giữa NPC nằm giường (priority cao hơn) và Giường ngủ.
    /// </summary>
    public static bool IsBestInteractTarget(Component source)
    {
        if (Instance == null || source == null)
        {
            return true;
        }

        return Instance.IsSourceBestTarget(source);
    }

    /// <summary>Gỡ nhãn gợi ý khi nhân vật rời vùng Trigger, đã nhặt xong hoặc vật thể bị tắt phòng.</summary>
    public static void HidePrompt(Component source)
    {
        if (Instance == null || source == null)
        {
            return;
        }

        Instance.UnregisterPrompt(source);
    }

    /// <summary>Hiển thị thông báo phản hồi ngắn trên đầu nhân vật (VD: "Lại gần hơn để tương tác.") rồi tự ẩn.</summary>
    public static void ShowTemporaryFeedback(string message, float duration = 1.2f)
    {
        if (Instance == null || string.IsNullOrWhiteSpace(message))
        {
            return;
        }

        Instance._tempFeedbackMessage = message.Trim();
        Instance._tempFeedbackEndTime = Time.unscaledTime + Mathf.Max(0.2f, duration);
    }

    /// <summary>
    /// Tiện ích dùng chung để làm mờ hẳn ô vuông placeholder (alpha = 0) khi đã căn xong vị trí trên tranh,
    /// mà vẫn giữ nguyên BoxCollider2D và nhãn gợi ý [E].
    /// </summary>
    public static void ApplyPlaceholderVisualAlpha(SpriteRenderer spriteRenderer, bool hidePlaceholder)
    {
        if (spriteRenderer == null || !hidePlaceholder)
        {
            return;
        }

        Color color = spriteRenderer.color;
        if (color.a > 0.001f)
        {
            color.a = 0f;
            spriteRenderer.color = color;
        }
    }

    /// <summary>Ẩn tức thì nhãn gợi ý tương tác (dùng khi bắt đầu chuyển ngày / phát video cắt cảnh để không chớp hình).</summary>
    public static void HideAllImmediate()
    {
        if (Instance != null)
        {
            Instance.HideImmediate();
        }
    }

    // ================= QUẢN LÝ DANH SÁCH GỢI Ý =================

    /// <summary>Thêm hoặc cập nhật mục gợi ý đang trong tầm tương tác (tuyệt đối không tạo GameObject mới).</summary>
    public void RegisterPrompt(
        Component source,
        Transform anchorTransform,
        Collider2D anchorCollider,
        string actionLabel,
        KeyCode key = PCInputBindings.InteractKey,
        int priority = 0)
    {
        if (source == null || string.IsNullOrWhiteSpace(actionLabel))
        {
            return;
        }

        Transform resolvedAnchor = anchorTransform != null ? anchorTransform : source.transform;

        for (int i = 0; i < _activeEntries.Count; i++)
        {
            if (_activeEntries[i].source == source)
            {
                _activeEntries[i] = new PromptEntry
                {
                    source = source,
                    anchorTransform = resolvedAnchor,
                    anchorCollider = anchorCollider,
                    actionLabel = actionLabel,
                    key = key,
                    priority = priority
                };
                return;
            }
        }

        _activeEntries.Add(new PromptEntry
        {
            source = source,
            anchorTransform = resolvedAnchor,
            anchorCollider = anchorCollider,
            actionLabel = actionLabel,
            key = key,
            priority = priority
        });
    }

    /// <summary>Xóa mục gợi ý tương ứng với nguồn đã rời vùng Trigger hoặc bị vô hiệu hóa.</summary>
    public void UnregisterPrompt(Component source)
    {
        if (source == null)
        {
            return;
        }

        for (int i = _activeEntries.Count - 1; i >= 0; i--)
        {
            if (_activeEntries[i].source == source)
            {
                _activeEntries.RemoveAt(i);
            }
        }

        if (_activeEntries.Count == 0)
        {
            HideImmediate();
        }
    }

    /// <summary>Xóa sạch mọi gợi ý đang chờ và ẩn nhãn tức thì (VD: khi vừa đổi phòng).</summary>
    public void ClearAllPrompts()
    {
        _activeEntries.Clear();
        HideImmediate();
    }

    // ================= CẬP NHẬT HIỂN THỊ & TỌA ĐỘ 0-GC =================

    private void UpdatePromptVisual(PromptEntry entry)
    {
        if (!_isPromptVisible)
        {
            _isPromptVisible = true;
            if (!promptRoot.activeSelf)
            {
                promptRoot.SetActive(true);
            }

            if (promptCanvasGroup != null)
            {
                promptCanvasGroup.alpha = 0f;
            }
        }

        // Chỉ ghép chuỗi lại khi mục tiêu, nhãn hoặc phím bấm thực sự thay đổi -> 0-GC ở các frame đứng yên
        if (_displayedSource != entry.source
            || _displayedKey != entry.key
            || !string.Equals(_displayedLabel, entry.actionLabel, StringComparison.Ordinal))
        {
            _displayedSource = entry.source;
            _displayedLabel = entry.actionLabel;
            _displayedKey = entry.key;

            if (promptText != null)
            {
                _textBuilder.Clear();
                if (!string.IsNullOrEmpty(keyHighlightHex))
                {
                    _textBuilder.Append("<color=#");
                    _textBuilder.Append(keyHighlightHex);
                    _textBuilder.Append(">[");
                    AppendKeyName(_textBuilder, entry.key);
                    _textBuilder.Append("]</color> ");
                }
                else
                {
                    _textBuilder.Append('[');
                    AppendKeyName(_textBuilder, entry.key);
                    _textBuilder.Append("] ");
                }

                _textBuilder.Append(entry.actionLabel);
                promptText.SetText(_textBuilder);

                // Cập nhật ngay kích thước ContentSizeFitter 1 lần khi nội dung đổi để kẹp mép màn hình chính xác ngay frame đầu
                if (promptRectTransform != null)
                {
                    LayoutRebuilder.ForceRebuildLayoutImmediate(promptRectTransform);
                }
            }
        }

        if (promptCanvasGroup != null && promptCanvasGroup.alpha < 1f)
        {
            float step = Mathf.Max(1f, fadeInSpeed) * Time.unscaledDeltaTime;
            promptCanvasGroup.alpha = Mathf.MoveTowards(promptCanvasGroup.alpha, 1f, step);
        }
    }

    private void UpdatePromptScreenPosition(PromptEntry entry)
    {
        if (_cachedMainCamera == null)
        {
            _cachedMainCamera = Camera.main;
            if (_cachedMainCamera == null)
            {
                return;
            }
        }

        if (canvasRectTransform == null)
        {
            return;
        }

        Vector3 worldAnchor = ResolveWorldAnchorPosition(entry);
        Vector3 screenPoint = _cachedMainCamera.WorldToScreenPoint(worldAnchor);

        // Nếu vật thể nằm sau lưng Camera -> ẩn tạm thời
        if (screenPoint.z < 0f)
        {
            HideImmediate();
            return;
        }

        Camera uiCamera = (rootCanvas != null && rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
            ? rootCanvas.worldCamera
            : null;

        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                canvasRectTransform,
                new Vector2(screenPoint.x, screenPoint.y),
                uiCamera,
                out Vector2 localPoint))
        {
            // Kẹp nhãn gọn bên trong mép màn hình để không bị tràn góc trên 16:9
            Rect canvasRect = canvasRectTransform.rect;
            Vector2 promptSize = promptRectTransform.rect.size;
            float halfW = promptSize.x * 0.5f;
            float halfH = promptSize.y * 0.5f;

            float minX = canvasRect.xMin + halfW + screenEdgePadding;
            float maxX = canvasRect.xMax - halfW - screenEdgePadding;
            float minY = canvasRect.yMin + halfH + screenEdgePadding;
            float maxY = canvasRect.yMax - halfH - screenEdgePadding;

            if (minX <= maxX)
            {
                localPoint.x = Mathf.Clamp(localPoint.x, minX, maxX);
            }

            if (minY <= maxY)
            {
                localPoint.y = Mathf.Clamp(localPoint.y, minY, maxY);
            }

            promptRectTransform.anchoredPosition = localPoint;
        }
    }

    private Vector3 ResolveWorldAnchorPosition(PromptEntry entry)
    {
        // Tính cao độ an toàn trên đỉnh đầu MainCharacter (SpriteRenderer.bounds.max.y + aboveHeadPadding) để không bao giờ che mặt
        bool hasPlayer = _cachedPlayerTransform != null;
        float playerClearTopY = hasPlayer ? ComputePlayerHeadClearY() : float.MinValue;

        if (anchorMode == PromptAnchorMode.AbovePlayer && hasPlayer)
        {
            return new Vector3(_cachedPlayerTransform.position.x, playerClearTopY, 0f);
        }

        // Chế độ AboveInteractable: ưu tiên trên mép trên Collider2D nhưng vẫn nâng tối thiểu bằng đỉnh đầu nhân vật để tránh che mặt
        if (entry.anchorCollider != null && entry.anchorCollider.enabled)
        {
            Bounds bounds = entry.anchorCollider.bounds;
            float topY = bounds.max.y + aboveColliderPadding;
            if (hasPlayer && topY < playerClearTopY)
            {
                topY = playerClearTopY;
            }
            return new Vector3(bounds.center.x, topY, 0f);
        }

        Vector3 fallbackPos = entry.anchorTransform != null ? entry.anchorTransform.position : Vector3.zero;
        float fallbackY = fallbackPos.y + fallbackWorldOffsetY;
        if (hasPlayer && fallbackY < playerClearTopY)
        {
            fallbackY = playerClearTopY;
        }
        return new Vector3(fallbackPos.x, fallbackY, 0f);
    }

    /// <summary>Tính tọa độ Y phía trên đỉnh đầu MainCharacter tự động co giãn theo characterScale từng phòng (0-GC).</summary>
    private float ComputePlayerHeadClearY()
    {
        if (_cachedPlayerSpriteRenderer != null && _cachedPlayerSpriteRenderer.sprite != null)
        {
            return _cachedPlayerSpriteRenderer.bounds.max.y + aboveHeadPadding;
        }

        return _cachedPlayerTransform.position.y + playerHeadOffsetY;
    }

    private void ShowTemporaryFeedbackVisual()
    {
        if (promptRoot == null)
        {
            return;
        }

        if (!promptRoot.activeSelf)
        {
            promptRoot.SetActive(true);
        }

        if (promptText != null && (!string.Equals(_displayedLabel, _tempFeedbackMessage, StringComparison.Ordinal) || _displayedSource != null))
        {
            promptText.text = _tempFeedbackMessage;
            _displayedSource = null;
            _displayedLabel = _tempFeedbackMessage;
            _displayedKey = KeyCode.None;
        }

        _isPromptVisible = true;
        CachePlayerTransformIfNeeded();
        if (_cachedPlayerTransform != null)
        {
            PromptEntry tempEntry = new PromptEntry
            {
                anchorTransform = _cachedPlayerTransform,
                anchorCollider = null
            };
            UpdatePromptScreenPosition(tempEntry);
        }
    }

    private void HideImmediate()
    {
        if (!_isPromptVisible && promptRoot != null && !promptRoot.activeSelf)
        {
            return;
        }

        _isPromptVisible = false;
        _displayedSource = null;
        _displayedLabel = null;
        _displayedKey = KeyCode.None;

        if (promptCanvasGroup != null)
        {
            promptCanvasGroup.alpha = 0f;
            promptCanvasGroup.blocksRaycasts = false;
            promptCanvasGroup.interactable = false;
        }

        if (promptRoot != null && promptRoot.activeSelf)
        {
            promptRoot.SetActive(false);
        }
    }

    private void PruneInactiveEntries()
    {
        for (int i = _activeEntries.Count - 1; i >= 0; i--)
        {
            PromptEntry entry = _activeEntries[i];
            bool isInvalid = entry.source == null
                             || !entry.source.gameObject.activeInHierarchy
                             || (entry.anchorCollider != null && !entry.anchorCollider.enabled);
            if (isInvalid)
            {
                _activeEntries.RemoveAt(i);
            }
        }
    }

    private bool IsSourceBestTarget(Component source)
    {
        PruneInactiveEntries();
        if (_activeEntries.Count == 0)
        {
            return true;
        }

        int bestIndex = SelectBestEntryIndex();
        return bestIndex >= 0 && _activeEntries[bestIndex].source == source;
    }

    private int SelectBestEntryIndex()
    {
        if (_activeEntries.Count == 1)
        {
            return 0;
        }

        bool hasPlayer = _cachedPlayerTransform != null;
        float playerX = hasPlayer ? _cachedPlayerTransform.position.x : 0f;

        int bestIndex = 0;
        int bestPriority = int.MinValue;
        float bestDistance = float.MaxValue;

        // Ưu tiên đối tượng có priority cao hơn trước (VD: NPC đang sốt = 10 > Giường ngủ = 0),
        // nếu cùng mức priority mới so khoảng cách ngang tới MainCharacter (ưu tiên tâm Collider để đúng với Collider có offset)
        for (int i = 0; i < _activeEntries.Count; i++)
        {
            PromptEntry entry = _activeEntries[i];
            int entryPriority = entry.priority;

            float entryX = entry.anchorCollider != null && entry.anchorCollider.enabled
                ? entry.anchorCollider.bounds.center.x
                : (entry.anchorTransform != null ? entry.anchorTransform.position.x : playerX);
            float dist = hasPlayer ? Mathf.Abs(entryX - playerX) : 0f;

            if (entryPriority > bestPriority || (entryPriority == bestPriority && dist < bestDistance))
            {
                bestPriority = entryPriority;
                bestDistance = dist;
                bestIndex = i;
            }
        }

        return bestIndex;
    }

    /// <summary>Kiểm tra mọi trạng thái giao diện/hội thoại/tạm dừng cần ẩn nhãn gợi ý ngay lập tức.</summary>
    private static bool IsAnyBlockingStateActive()
    {
        if (GameStateManager.Instance != null && GameStateManager.Instance.CurrentState != GameState.FreeRoam) return true;
        if (DialogueManager.Instance != null && DialogueManager.Instance.IsDialogueActive) return true;
        if (InventoryUIController.Instance != null && InventoryUIController.Instance.IsPopupOpen) return true;
        if (ItemInspectUIController.Instance != null && ItemInspectUIController.Instance.IsOpen) return true;
        if (PauseMenuController.Instance != null && PauseMenuController.Instance.IsPaused) return true;
        if (SettingsUIController.Instance != null && SettingsUIController.Instance.IsOpen) return true;
        if (StoryCardUIController.Instance != null && StoryCardUIController.Instance.IsShowing) return true;
        if (NewGameControlsOverlay.IsAnyOpen) return true;
        if (VideoCutsceneController.Instance != null && VideoCutsceneController.Instance.IsPlaying) return true;
        if (CutsceneVideoManager.Instance != null && CutsceneVideoManager.Instance.IsPlaying) return true;
        if (FuseBoxUIController.Instance != null && FuseBoxUIController.Instance.IsOpen) return true;
        if (MedicineCabinetUIController.Instance != null && MedicineCabinetUIController.Instance.IsOpen) return true;
        if (LightboxClueUIController.Instance != null && LightboxClueUIController.Instance.IsOpen) return true;
        if (RadioTunerUIController.Instance != null && RadioTunerUIController.Instance.IsOpen) return true;
        if (KeypadUIController.Instance != null && KeypadUIController.Instance.IsOpen) return true;
        if (RoomTransitionManager.Instance != null
            && (RoomTransitionManager.Instance.IsTransitioning || RoomTransitionManager.Instance.IsScreenBlack))
        {
            return true;
        }
        return false;
    }

    private void CacheReferencesOnce()
    {
        _cachedMainCamera = Camera.main;

        if (rootCanvas == null)
        {
            rootCanvas = GetComponentInParent<Canvas>();
        }

        if (canvasRectTransform == null && rootCanvas != null)
        {
            canvasRectTransform = rootCanvas.transform as RectTransform;
        }

        if (promptRoot == null && promptRectTransform != null)
        {
            promptRoot = promptRectTransform.gameObject;
        }

        if (promptRectTransform == null && promptRoot != null)
        {
            promptRectTransform = promptRoot.transform as RectTransform;
        }

        if (promptCanvasGroup == null && promptRoot != null)
        {
            promptCanvasGroup = promptRoot.GetComponent<CanvasGroup>();
        }

        if (promptText == null && promptRoot != null)
        {
            promptText = promptRoot.GetComponentInChildren<TMP_Text>(true);
        }

        CachePlayerTransformIfNeeded();
    }

    private void CachePlayerTransformIfNeeded()
    {
        if (_cachedPlayerTransform != null)
        {
            return;
        }

        PlayerController player = FindFirstObjectByType<PlayerController>(FindObjectsInactive.Include);
        if (player != null)
        {
            _cachedPlayerTransform = player.transform;
            // Cache sẵn SpriteRenderer của MainCharacter 1 lần để đo bounds.max.y theo đúng characterScale từng phòng
            _cachedPlayerSpriteRenderer = player.GetComponent<SpriteRenderer>();
            if (_cachedPlayerSpriteRenderer == null)
            {
                _cachedPlayerSpriteRenderer = player.GetComponentInChildren<SpriteRenderer>(true);
            }
        }
    }

    private void TrySubscribeRoomChanged()
    {
        if (_subscribedRoomManager == null && RoomTransitionManager.Instance != null)
        {
            _subscribedRoomManager = RoomTransitionManager.Instance;
            _subscribedRoomManager.OnRoomChanged += HandleRoomChanged;
        }
    }

    private void UnsubscribeRoomChanged()
    {
        if (_subscribedRoomManager != null)
        {
            _subscribedRoomManager.OnRoomChanged -= HandleRoomChanged;
            _subscribedRoomManager = null;
        }
    }

    private void HandleRoomChanged(string newRoomId, string spawnId)
    {
        // Chuyển phòng xong lập tức dọn sạch các nhãn phòng cũ để tránh kẹt nhãn
        ClearAllPrompts();
    }

    private static void AppendKeyName(StringBuilder builder, KeyCode key)
    {
        switch (key)
        {
            case KeyCode.E:
                builder.Append('E');
                break;
            case KeyCode.F:
                builder.Append('F');
                break;
            case KeyCode.Space:
                builder.Append("Space");
                break;
            case KeyCode.Return:
                builder.Append("Enter");
                break;
            default:
                builder.Append(key.ToString());
                break;
        }
    }
}
