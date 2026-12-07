using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Điều khiển Mini-game Tủ thuốc Phòng Y Tế (Ngày 4) theo chuẩn uGUI + TextMeshPro.
/// Cho người chơi đọc nhãn hướng dẫn và chọn đúng lọ thuốc hạ sốt; bảo đảm chống nhân bản vật phẩm
/// Ch1_ThuocHaSot khi mở lại tủ thuốc hoặc sau khi tải file Save.
/// </summary>
public class MedicineCabinetUIController : MonoBehaviour
{
    public const string CollectedFlagId = "Da_Lay_Thuoc_Ha_Sot";

    /// <summary>Nhãn rút gọn chuẩn (Tên thuốc + Hàm lượng) cho 4 lọ thuốc (dùng chung cho Runtime &amp; Editor Utility).</summary>
    public static readonly string[] DefaultBottleLabels =
    {
        "Codein\n500mg",       // 0: Bottle_0 (lọ thủy tinh hổ phách)
        "Seduxen\n250mg",      // 1: Bottle_1 (lọ thủy tinh xanh rêu)
        "Paracetamol\n500mg",  // 2: Bottle_2 (lọ thủy tinh xanh dương — đáp án hạ sốt)
        "Penicillin\n1000mg"   // 3: Bottle_3 (hũ sứ trắng)
    };

    private const string DefaultClueMessage = "Hạ sốt khẩn cấp: Nhãn XANH DƯƠNG, hàm lượng 500mg (Tránh lọ nhãn Đỏ gây kích ứng)";
    private const string PromptStatusMessage = "Chọn lọ thuốc cần lấy.";
    private const string NeedClueWarningMessage = "Mình không chắc lọ nào hạ sốt, uống nhầm sẽ rất nguy hiểm. Phải tìm manh mối quanh Phòng Y Tế trước đã.";
    private const string WrongBottleMessage = "Không phải loại thuốc hạ sốt cần tìm!";
    private const string CollectedSuccessMessage = "Đã lấy Thuốc hạ sốt!";
    private const string AlreadyCollectedMessage = "Bạn đã lấy Thuốc hạ sốt từ tủ thuốc này rồi.";

    // Singleton gọn nhẹ theo vòng đời Scene hiện tại (KHÔNG dùng DontDestroyOnLoad)
    public static MedicineCabinetUIController Instance { get; private set; }

    /// <summary>Trạng thái bảng Tủ thuốc hiện đang mở hay đóng.</summary>
    public bool IsOpen { get; private set; }

    /// <summary>Frame gần nhất bảng vừa đóng (dùng để PauseMenuController chống mở Pause cùng frame bấm Escape).</summary>
    public int LastClosedFrame { get; private set; } = -1;

    /// <summary>Sự kiện phát sau khi lấy đúng Thuốc hạ sốt và đóng bảng.</summary>
    public event Action OnMedicineCollected;

    [Header("Thành phần hiển thị uGUI & TextMeshPro")]
    [Tooltip("Container gốc của bảng Tủ thuốc (ẩn mặc định; chứa 2 Sibling là BackdropCloseButton và MedicineWindow).")]
    [SerializeField] private GameObject panelRoot;

    [Tooltip("Tiêu đề bảng Tủ thuốc.")]
    [SerializeField] private TMP_Text titleText;

    [Tooltip("Tờ nhãn hướng dẫn (mặc định ẩn khi showClueNote = false để không lộ đáp án trực tiếp trong tủ).")]
    [SerializeField] private TMP_Text clueNoteText;

    [Tooltip("Khung giấy nền ClueNoteCard phía sau ClueNoteText (tự ẩn khi showClueNote = false).")]
    [SerializeField] private GameObject clueNoteCard;

    [Tooltip("Bật (true) để hiện khung gợi ý trong tủ thuốc; mặc định tắt (false) để không lộ đáp án trực tiếp.")]
    [SerializeField] private bool showClueNote = false;

    [Tooltip("Dòng thông báo kết quả đúng/sai.")]
    [SerializeField] private TMP_Text statusText;

    [Header("4 Lọ thuốc & Nút đóng (PC & Mobile)")]
    [Tooltip("Mảng 4 nút đại diện cho 4 lọ thuốc trong tủ.")]
    [SerializeField] private Button[] bottleButtons = new Button[4];

    [Tooltip("Mảng 4 nhãn TMP_Text hiển thị Tên thuốc + Hàm lượng trên 4 lọ. Để trống sẽ tự cache 1 lần trong Awake().")]
    [SerializeField] private TMP_Text[] bottleLabels = new TMP_Text[4];

    [Tooltip("Mảng 4 ảnh viền khung sáng hổ phách (UI_MedicineSlot_Highlight) báo lọ đang chọn. Để trống sẽ tự fallback không cần viền.")]
    [SerializeField] private Image[] bottleHighlightFrames = new Image[4];

    [Tooltip("Nút Đóng bảng Tủ thuốc.")]
    [SerializeField] private Button closeButton;

    [Tooltip("Nút nền tối đặt làm Sibling phía dưới Window để chạm ra ngoài là đóng nhanh.")]
    [SerializeField] private Button backdropCloseButton;

    [Header("Đáp án & Phần thưởng")]
    [Tooltip("Bật (true) để yêu cầu cờ Ch1_FoundMedicineClue (đã soi Hộp đèn soi phim) trước khi cho phép lấy thuốc trong tủ.")]
    [SerializeField] private bool requireMedicineClueFlag = true;

    [Tooltip("Chỉ số (0..3) của lọ thuốc hạ sốt chính xác (mặc định: 2).")]
    [SerializeField] private int correctBottleIndex = 2;

    [Tooltip("ScriptableObject ItemData phần thưởng Thuốc hạ sốt (Ch1_ThuocHaSot).")]
    [SerializeField] private ItemData rewardMedicineItem;

    [Header("Màu phản hồi & Thời gian đóng")]
    [Tooltip("Màu thông báo bình thường (tông kem giấy cũ #EDE4CE).")]
    [SerializeField] private Color normalStatusColor = new Color(0.92941177f, 0.89411765f, 0.80784315f, 1f);

    [Tooltip("Màu thông báo khi bấm nhầm lọ thuốc.")]
    [SerializeField] private Color errorStatusColor = new Color(0.92f, 0.30f, 0.30f, 1f);

    [Tooltip("Màu thông báo khi lấy đúng Thuốc hạ sốt.")]
    [SerializeField] private Color successStatusColor = new Color(0.35f, 0.92f, 0.52f, 1f);

    [Tooltip("Thời gian (giây thực tế unscaled) giữ thông báo đã lấy thuốc trước khi tự đóng bảng.")]
    [SerializeField] private float autoCloseDelay = 1.0f;

    private UnityAction[] _bottleCallbacks;
    private Coroutine _autoCloseCoroutine;
    private bool _areListenersRegistered;
    private bool _isCollectedLocal;
    private bool _isClosingAfterCollect;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("[MedicineCabinetUIController] Phát hiện MedicineCabinetUIController trùng lặp trong Scene, tự động hủy bản thừa.");
            Destroy(gameObject);
            return;
        }

        Instance = this;
        CacheBottleLabelsOnce();
        ApplyBottleLabels();
        SyncClueNoteVisibility();
        RegisterButtonListeners();

        IsOpen = false;
        SetGameObjectActiveSafe(panelRoot, false);
    }

    private void OnDisable()
    {
        StopAutoCloseCoroutine();
        _isClosingAfterCollect = false;
        IsOpen = false;
        SetGameObjectActiveSafe(panelRoot, false);
    }

    private void OnDestroy()
    {
        StopAutoCloseCoroutine();
        UnregisterButtonListeners();
        OnMedicineCollected = null;

        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void Update()
    {
        if (!IsOpen)
        {
            return;
        }

        if (PauseMenuController.Instance != null && PauseMenuController.Instance.IsPaused)
        {
            return;
        }

        if (WasEscapeKeyPressed())
        {
            Close();
        }
    }

    // ================= API CÔNG KHAI =================

    /// <summary>Mở bảng mini-game Tủ thuốc Phòng Y Tế.</summary>
    public bool Open()
    {
        if (IsOpen)
        {
            return false;
        }

        if (RoomTransitionManager.Instance != null && RoomTransitionManager.Instance.IsTransitioning) return false;
        if (PauseMenuController.Instance != null && PauseMenuController.Instance.IsPaused) return false;
        if (StoryCardUIController.Instance != null && StoryCardUIController.Instance.IsShowing) return false;
        if (DialogueManager.Instance != null && DialogueManager.Instance.IsDialogueActive) return false;

        StopAutoCloseCoroutine();
        _isClosingAfterCollect = false;

        bool alreadyCollected = IsAlreadyCollected();

        SyncClueNoteVisibility();
        ApplyBottleLabels();

        // Khóa toàn bộ lọ nếu đã lấy thuốc trước đó để chống nhân bản vật phẩm Ch1_ThuocHaSot
        SetBottlesInteractable(!alreadyCollected);
        // Nếu đã lấy thuốc thì đánh dấu nhẹ lọ đúng, ngược lại tắt toàn bộ viền highlight khi mới mở tủ
        SetSelectedBottleHighlight(alreadyCollected ? correctBottleIndex : -1);

        if (statusText != null)
        {
            statusText.text = alreadyCollected ? AlreadyCollectedMessage : PromptStatusMessage;
            statusText.color = alreadyCollected ? successStatusColor : normalStatusColor;
        }

        SetGameObjectActiveSafe(panelRoot, true);
        IsOpen = true;
        return true;
    }

    /// <summary>Đóng bảng Tủ thuốc và ghi nhận LastClosedFrame để tránh mở Pause cùng frame.</summary>
    public void Close()
    {
        if (!IsOpen)
        {
            return;
        }

        StopAutoCloseCoroutine();
        _isClosingAfterCollect = false;
        IsOpen = false;
        LastClosedFrame = Time.frameCount;
        SetGameObjectActiveSafe(panelRoot, false);
    }

    // ================= LOGIC CHỌN LỌ THUỐC & CHỐNG NHÂN BẢN =================

    private void HandleBottleClicked(int bottleIndex)
    {
        if (!IsOpen || _isClosingAfterCollect)
        {
            return;
        }

        // Chống nhân bản Ch1_ThuocHaSot: kiểm tra cả cờ cục bộ lẫn cờ lưu trong GameStateManager
        if (IsAlreadyCollected())
        {
            SetBottlesInteractable(false);
            if (statusText != null)
            {
                statusText.text = AlreadyCollectedMessage;
                statusText.color = successStatusColor;
            }
            return;
        }

        // Đánh dấu viền sáng hổ phách vào lọ vừa bấm (0-GC, tự bỏ qua nếu chưa gắn UI_MedicineSlot_Highlight)
        SetSelectedBottleHighlight(bottleIndex);

        // Cổng khóa nhẹ (Soft Gate): cho xem tủ nhưng chặn lấy thuốc khi chưa soi Hộp đèn tìm manh mối Ch1_FoundMedicineClue
        if (requireMedicineClueFlag && !HasFoundMedicineClue())
        {
            if (AudioManager.Instance != null)
            {
                AudioManager.Instance.PlaySFX(AudioKeys.SFX_Keypad_Error);
            }

            if (statusText != null)
            {
                statusText.text = NeedClueWarningMessage;
                statusText.color = errorStatusColor;
            }
            return;
        }

        // Phát SFX chọn lọ thuốc ngay khi người chơi bấm vào bất kỳ lọ nào
        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.PlaySFX(AudioKeys.SFX_Medicine_Pick);
        }

        if (bottleIndex != correctBottleIndex)
        {
            if (AudioManager.Instance != null)
            {
                AudioManager.Instance.PlaySFX(AudioKeys.SFX_Keypad_Error);
            }

            if (statusText != null)
            {
                statusText.text = WrongBottleMessage;
                statusText.color = errorStatusColor;
            }
            return;
        }

        // Đúng lọ thuốc hạ sốt -> khóa ngay cờ chống bấm đúp / nhân bản trước khi cộng vật phẩm
        _isCollectedLocal = true;
        _isClosingAfterCollect = true;
        SetBottlesInteractable(false);

        if (GameStateManager.Instance != null)
        {
            GameStateManager.Instance.SetPuzzleState(CollectedFlagId, true);
        }

        if (rewardMedicineItem != null && InventoryManager.Instance != null)
        {
            InventoryManager.Instance.AddItem(rewardMedicineItem, 1);
        }

        if (GameStateManager.Instance != null)
        {
            GameStateManager.Instance.SaveGameProgress();
        }

        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.PlaySFX(AudioKeys.SFX_Keypad_Success);
        }

        if (statusText != null)
        {
            statusText.text = CollectedSuccessMessage;
            statusText.color = successStatusColor;
        }

        StopAutoCloseCoroutine();
        _autoCloseCoroutine = StartCoroutine(AutoCloseAfterCollectRoutine());
    }

    private bool IsAlreadyCollected()
    {
        if (_isCollectedLocal)
        {
            return true;
        }

        if (GameStateManager.Instance != null && GameStateManager.Instance.GetPuzzleState(CollectedFlagId))
        {
            _isCollectedLocal = true;
            return true;
        }

        return false;
    }

    private static bool HasFoundMedicineClue()
    {
        // Fallback an toàn nếu mở test độc lập không có GameStateManager trong Scene
        if (GameStateManager.Instance == null)
        {
            return true;
        }

        return GameStateManager.Instance.GetPuzzleState(Chapter1Director.FlagFoundMedicineClue);
    }

    private IEnumerator AutoCloseAfterCollectRoutine()
    {
        bool completedNormally = false;
        try
        {
            // Đếm bằng Time.unscaledDeltaTime thay vì new WaitForSeconds để không cấp phát GC
            float duration = Mathf.Max(0f, autoCloseDelay);
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }

            completedNormally = true;
        }
        finally
        {
            _autoCloseCoroutine = null;
        }

        if (completedNormally)
        {
            Close();
            OnMedicineCollected?.Invoke();
        }
    }

    private void SetBottlesInteractable(bool interactable)
    {
        if (bottleButtons == null) return;

        for (int i = 0; i < bottleButtons.Length; i++)
        {
            if (bottleButtons[i] != null)
            {
                bottleButtons[i].interactable = interactable;
            }
        }
    }

    /// <summary>
    /// Bật viền sáng chọn cho đúng lọ đang tương tác và tắt các viền còn lại (0-GC, fallback an toàn khi thiếu Sprite).
    /// </summary>
    private void SetSelectedBottleHighlight(int selectedIndex)
    {
        if (bottleHighlightFrames == null || bottleHighlightFrames.Length == 0)
        {
            return;
        }

        for (int i = 0; i < bottleHighlightFrames.Length; i++)
        {
            Image frame = bottleHighlightFrames[i];
            if (frame == null)
            {
                continue;
            }

            // Chỉ bật khi có Sprite hợp lệ để không hiện ô vuông trắng nếu chưa gán UI_MedicineSlot_Highlight
            bool shouldShow = i == selectedIndex && frame.sprite != null;
            if (frame.enabled != shouldShow)
            {
                frame.enabled = shouldShow;
            }
        }
    }

    private void CacheBottleLabelsOnce()
    {
        if (bottleButtons == null || bottleButtons.Length == 0)
        {
            return;
        }

        if (bottleLabels == null || bottleLabels.Length < bottleButtons.Length)
        {
            TMP_Text[] resized = new TMP_Text[bottleButtons.Length];
            if (bottleLabels != null)
            {
                Array.Copy(bottleLabels, resized, bottleLabels.Length);
            }
            bottleLabels = resized;
        }

        for (int i = 0; i < bottleButtons.Length; i++)
        {
            if (bottleLabels[i] == null && bottleButtons[i] != null)
            {
                bottleLabels[i] = bottleButtons[i].GetComponentInChildren<TMP_Text>(true);
            }
        }
    }

    private void ApplyBottleLabels()
    {
        if (bottleLabels == null)
        {
            return;
        }

        int count = Mathf.Min(bottleLabels.Length, DefaultBottleLabels.Length);
        for (int i = 0; i < count; i++)
        {
            TMP_Text lbl = bottleLabels[i];
            if (lbl != null && !string.Equals(lbl.text, DefaultBottleLabels[i], StringComparison.Ordinal))
            {
                lbl.text = DefaultBottleLabels[i];
            }
        }
    }

    private void SyncClueNoteVisibility()
    {
        if (clueNoteCard != null)
        {
            SetGameObjectActiveSafe(clueNoteCard, showClueNote);
        }

        if (clueNoteText != null)
        {
            if (showClueNote && string.IsNullOrEmpty(clueNoteText.text))
            {
                clueNoteText.text = DefaultClueMessage;
            }

            SetGameObjectActiveSafe(clueNoteText.gameObject, showClueNote);
        }
    }

    // ================= ĐĂNG KÝ LISTENER & TIỆN ÍCH =================

    private void RegisterButtonListeners()
    {
        if (_areListenersRegistered) return;

        if (bottleButtons != null && bottleButtons.Length > 0)
        {
            _bottleCallbacks = new UnityAction[bottleButtons.Length];
            for (int i = 0; i < bottleButtons.Length; i++)
            {
                if (bottleButtons[i] == null) continue;

                int bottleIndex = i; // Tránh lỗi closure biến vòng lặp
                UnityAction callback = () => HandleBottleClicked(bottleIndex);
                _bottleCallbacks[i] = callback;
                bottleButtons[i].onClick.AddListener(callback);
            }
        }

        if (closeButton != null) closeButton.onClick.AddListener(HandleCloseClicked);
        if (backdropCloseButton != null) backdropCloseButton.onClick.AddListener(HandleCloseClicked);

        _areListenersRegistered = true;
    }

    private void UnregisterButtonListeners()
    {
        if (!_areListenersRegistered) return;

        if (bottleButtons != null && _bottleCallbacks != null)
        {
            int count = Mathf.Min(bottleButtons.Length, _bottleCallbacks.Length);
            for (int i = 0; i < count; i++)
            {
                if (bottleButtons[i] != null && _bottleCallbacks[i] != null)
                {
                    bottleButtons[i].onClick.RemoveListener(_bottleCallbacks[i]);
                }
            }
        }

        if (closeButton != null) closeButton.onClick.RemoveListener(HandleCloseClicked);
        if (backdropCloseButton != null) backdropCloseButton.onClick.RemoveListener(HandleCloseClicked);

        _bottleCallbacks = null;
        _areListenersRegistered = false;
    }

    private void HandleCloseClicked()
    {
        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.PlaySFX(AudioKeys.SFX_UI_Click);
        }

        Close();
    }

    private void StopAutoCloseCoroutine()
    {
        if (_autoCloseCoroutine != null)
        {
            StopCoroutine(_autoCloseCoroutine);
            _autoCloseCoroutine = null;
        }
    }

    private static bool WasEscapeKeyPressed()
    {
#if ENABLE_INPUT_SYSTEM
        Keyboard keyboard = Keyboard.current;
        return keyboard != null && keyboard.escapeKey.wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetKeyDown(KeyCode.Escape);
#else
        return false;
#endif
    }

    private static void SetGameObjectActiveSafe(GameObject target, bool active)
    {
        if (target != null && target.activeSelf != active)
        {
            target.SetActive(active);
        }
    }
}
