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
/// Điều khiển Mini-game Hộp cầu chì (Đêm 1) theo chuẩn uGUI + TextMeshPro.
/// Gồm 4 cần gạt Bật/Tắt thân thiện PC & Mobile; khi khớp tổ hợp targetPattern sẽ lưu cờ "Da_Noi_Cau_Chi"
/// vào GameStateManager và tự đóng bảng sau 1.0s bằng Time.unscaledDeltaTime (không sinh rác GC).
/// </summary>
public class FuseBoxUIController : MonoBehaviour
{
    public const string SolvedFlagId = "Da_Noi_Cau_Chi";

    // Bảng nhãn tĩnh tránh nối chuỗi rác GC mỗi lần người chơi gạt công tắc
    private static readonly string[] SwitchOnLabels = { "I\nBẬT", "II\nBẬT", "III\nBẬT", "IV\nBẬT" };
    private static readonly string[] SwitchOffLabels = { "I\nTẮT", "II\nTẮT", "III\nTẮT", "IV\nTẮT" };

    private const string DefaultHintMessage = "Mạch chính yêu cầu: I [BẬT] - II [TẮT] - III [BẬT] - IV [BẬT]";
    private const string PromptStatusWithHintMessage = "Gạt các cần cầu chì cho khớp sơ đồ mạch.";
    private const string PromptStatusNoHintMessage = "Thử gạt các cần cầu chì để khôi phục nguồn điện.";
    private const string SolvedStatusMessage = "Đã khôi phục nguồn điện biệt thự!";

    // Singleton gọn nhẹ theo vòng đời Scene hiện tại (KHÔNG dùng DontDestroyOnLoad)
    public static FuseBoxUIController Instance { get; private set; }

    /// <summary>Trạng thái bảng Hộp cầu chì hiện đang mở hay đóng.</summary>
    public bool IsOpen { get; private set; }

    /// <summary>Trạng thái Hộp cầu chì đã giải xong hay chưa.</summary>
    public bool IsSolved { get; private set; }

    /// <summary>Frame gần nhất bảng vừa đóng (dùng để PauseMenuController chống mở Pause cùng frame bấm Escape).</summary>
    public int LastClosedFrame { get; private set; } = -1;

    /// <summary>Sự kiện phát sau khi nối cầu chì thành công và bảng đã đóng xong.</summary>
    public event Action OnFuseBoxSolved;

    [Header("Thành phần hiển thị uGUI & TextMeshPro")]
    [Tooltip("Container gốc của bảng Hộp cầu chì (ẩn mặc định; chứa 2 Sibling là BackdropCloseButton và FuseBoxWindow).")]
    [SerializeField] private GameObject panelRoot;

    [Tooltip("Tiêu đề bảng mini-game.")]
    [SerializeField] private TMP_Text titleText;

    [Tooltip("Dòng gợi ý tổ hợp mạch cầu chì.")]
    [SerializeField] private TMP_Text hintText;

    [Tooltip("Dòng thông báo trạng thái / hoàn thành.")]
    [SerializeField] private TMP_Text statusText;

    [Header("4 Cần gạt cầu chì (PC & Mobile)")]
    [Tooltip("Mảng 4 nút gạt cầu chì theo thứ tự I, II, III, IV.")]
    [SerializeField] private Button[] switchButtons = new Button[4];

    [Tooltip("Mảng 4 đèn báo trạng thái Bật (Xanh) / Tắt (Đỏ-Xám).")]
    [SerializeField] private Image[] switchIndicators = new Image[4];

    [Tooltip("Mảng 4 nhãn chữ hiển thị trên từng cần gạt.")]
    [SerializeField] private TMP_Text[] switchLabels = new TMP_Text[4];

    [Header("Đồ họa công tắc cầu dao (Sprite - có fallback đổi màu)")]
    [Tooltip("Sprite công tắc cầu dao trạng thái BẬT (cần gạt lên, đèn báo sáng mờ). Để trống sẽ tự fallback về đổi màu đèn báo.")]
    [SerializeField] private Sprite breakerOnSprite;

    [Tooltip("Sprite công tắc cầu dao trạng thái TẮT (cần gạt xuống, đèn tối). Để trống sẽ tự fallback về đổi màu đèn báo.")]
    [SerializeField] private Sprite breakerOffSprite;

    [Tooltip("Mảng 4 Image thân nút gạt cầu dao. Để trống sẽ tự cache 1 lần duy nhất từ switchButtons trong Awake().")]
    [SerializeField] private Image[] switchBodyImages = new Image[4];

    [Header("Nút đóng")]
    [Tooltip("Nút Đóng bảng mini-game.")]
    [SerializeField] private Button closeButton;

    [Tooltip("Nút nền tối đặt làm Sibling phía dưới Window để chạm ra ngoài là đóng nhanh.")]
    [SerializeField] private Button backdropCloseButton;

    [Header("Cấu hình đáp án & Phản hồi")]
    [Tooltip("Bật (true) để hiện dòng gợi ý đáp án sơ đồ mạch; tắt (false - mặc định) để người chơi tự mò cần gạt.")]
    [SerializeField] private bool showSolutionHint = false;

    [Tooltip("Tổ hợp Bật/Tắt chính xác của 4 cầu chì (mặc định: I BẬT, II TẮT, III BẬT, IV BẬT).")]
    [SerializeField] private bool[] targetPattern = { true, false, true, true };

    [Tooltip("Màu đèn báo khi cầu chì đang BẬT.")]
    [SerializeField] private Color onIndicatorColor = new Color(0.24f, 0.84f, 0.44f, 1f);

    [Tooltip("Màu đèn báo khi cầu chì đang TẮT.")]
    [SerializeField] private Color offIndicatorColor = new Color(0.55f, 0.24f, 0.26f, 1f);

    [Tooltip("Màu chữ trạng thái bình thường (tông giấy cũ #E8DFC8).")]
    [SerializeField] private Color normalStatusColor = new Color(0.9098039f, 0.8745098f, 0.78431374f, 1f);

    [Tooltip("Màu chữ trạng thái khi giải thành công.")]
    [SerializeField] private Color successStatusColor = new Color(0.35f, 0.92f, 0.52f, 1f);

    [Tooltip("Thời gian (giây thực tế unscaled) giữ thông báo hoàn thành trước khi tự đóng bảng.")]
    [SerializeField] private float autoCloseDelay = 1.0f;

    private readonly bool[] _currentStates = new bool[4];
    private UnityAction[] _switchCallbacks;
    private Coroutine _autoCloseCoroutine;
    private bool _areListenersRegistered;
    private bool _isClosingAfterSolve;
    private bool _hasDispatchedSolvedEvent; // Đảm bảo OnFuseBoxSolved luôn được gọi đúng 1 lần kể cả khi người chơi bấm Đóng sớm

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("[FuseBoxUIController] Phát hiện FuseBoxUIController trùng lặp trong Scene, tự động hủy bản thừa.");
            Destroy(gameObject);
            return;
        }

        Instance = this;
        CacheSwitchBodyImagesOnce();
        RegisterButtonListeners();

        // Ẩn/hiện dòng gợi ý đáp án theo showSolutionHint ngay từ Awake (giữ nguyên tham chiếu tránh NullReferenceException)
        if (hintText != null)
        {
            hintText.gameObject.SetActive(showSolutionHint);
        }

        IsOpen = false;
        SetGameObjectActiveSafe(panelRoot, false);
    }

    private void OnDisable()
    {
        StopAutoCloseCoroutine();
        _isClosingAfterSolve = false;
        _hasDispatchedSolvedEvent = false;
        IsOpen = false;
        SetGameObjectActiveSafe(panelRoot, false);
    }

    private void OnDestroy()
    {
        StopAutoCloseCoroutine();
        UnregisterButtonListeners();
        OnFuseBoxSolved = null;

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

    /// <summary>Mở bảng mini-game Hộp cầu chì và đồng bộ trạng thái đã giải từ GameStateManager.</summary>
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
        _isClosingAfterSolve = false;
        _hasDispatchedSolvedEvent = false;

        // Kiểm tra cả cờ mới DaSuaCauChi lẫn cờ cũ Da_Noi_Cau_Chi để tương thích 100% file Save cũ và không bắt sửa lại cầu chì
        IsSolved = GameStateManager.Instance != null
                   && (GameStateManager.Instance.GetPuzzleState(SolvedFlagId)
                       || GameStateManager.Instance.GetPuzzleState(Chapter1Director.FlagDaSuaCauChi));

        // Đồng bộ hiển thị dòng gợi ý đáp án theo showSolutionHint mỗi lần mở bảng
        if (hintText != null)
        {
            if (showSolutionHint && string.IsNullOrEmpty(hintText.text))
            {
                hintText.text = DefaultHintMessage;
            }

            hintText.gameObject.SetActive(showSolutionHint);
        }

        for (int i = 0; i < _currentStates.Length; i++)
        {
            bool targetBit = targetPattern != null && i < targetPattern.Length && targetPattern[i];
            _currentStates[i] = IsSolved && targetBit;
            UpdateSwitchVisual(i);
        }

        SetSwitchesInteractable(!IsSolved);

        if (statusText != null)
        {
            // Khi ẩn đáp án (showSolutionHint == false), dùng câu hướng dẫn trung tính khuyến khích người chơi tự thử gạt
            string promptMessage = showSolutionHint ? PromptStatusWithHintMessage : PromptStatusNoHintMessage;
            statusText.text = IsSolved ? SolvedStatusMessage : promptMessage;
            statusText.color = IsSolved ? successStatusColor : normalStatusColor;
        }

        SetGameObjectActiveSafe(panelRoot, true);
        IsOpen = true;
        return true;
    }

    /// <summary>Đóng bảng Hộp cầu chì và ghi nhận LastClosedFrame để tránh mở Pause cùng frame.</summary>
    public void Close()
    {
        if (!IsOpen)
        {
            return;
        }

        bool shouldDispatchSolvedOnClose = _isClosingAfterSolve && !_hasDispatchedSolvedEvent;

        StopAutoCloseCoroutine();
        _isClosingAfterSolve = false;
        IsOpen = false;
        LastClosedFrame = Time.frameCount;
        SetGameObjectActiveSafe(panelRoot, false);

        // Chống mất callback: nếu người chơi bấm Đóng/Esc trong 1 giây chờ sau khi giải đúng, vẫn phát OnFuseBoxSolved đúng 1 lần
        if (shouldDispatchSolvedOnClose)
        {
            DispatchSolvedEventOnce();
        }
    }

    // ================= LOGIC GIẢI ĐỐ CẦU CHÌ =================

    private void HandleSwitchClicked(int index)
    {
        if (!IsOpen || IsSolved || _isClosingAfterSolve || index < 0 || index >= _currentStates.Length)
        {
            return;
        }

        _currentStates[index] = !_currentStates[index];
        UpdateSwitchVisual(index);

        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.PlaySFX(AudioKeys.SFX_Fuse_Switch);
        }

        if (IsPatternMatched())
        {
            HandleSolvedSuccess();
        }
    }

    private bool IsPatternMatched()
    {
        if (targetPattern == null || targetPattern.Length < _currentStates.Length)
        {
            return false;
        }

        for (int i = 0; i < _currentStates.Length; i++)
        {
            if (_currentStates[i] != targetPattern[i])
            {
                return false;
            }
        }

        return true;
    }

    private void HandleSolvedSuccess()
    {
        IsSolved = true;
        _isClosingAfterSolve = true;
        SetSwitchesInteractable(false);

        if (GameStateManager.Instance != null)
        {
            GameStateManager.Instance.SetPuzzleState(SolvedFlagId, true);
            GameStateManager.Instance.SetPuzzleState(Chapter1Director.FlagDaSuaCauChi, true);
            GameStateManager.Instance.SaveGameProgress();
        }

        // Lập tức bật sáng lại Global Light 2D & tắt đèn pin ngay thời điểm nối xong cầu chì (không phụ thuộc chờ đóng bảng)
        if (PowerOutageLightingController.Instance != null)
        {
            PowerOutageLightingController.Instance.RefreshLightingState(instant: false);
        }

        // Nếu Scene không có Chapter1Director (test độc lập) mới phát SFX_Power_On tại đây;
        // còn trong mạch Chương 1, Chapter1Director.HandleFuseBoxSolved() sẽ phát đồng bộ SFX_Power_On + đổi BGM tránh kêu đúp 2 lần
        if (Chapter1Director.Instance == null && AudioManager.Instance != null)
        {
            AudioManager.Instance.PlaySFX(AudioKeys.SFX_Power_On);
        }

        if (statusText != null)
        {
            statusText.text = SolvedStatusMessage;
            statusText.color = successStatusColor;
        }

        StopAutoCloseCoroutine();
        _autoCloseCoroutine = StartCoroutine(AutoCloseAfterSolveRoutine());
    }

    private IEnumerator AutoCloseAfterSolveRoutine()
    {
        bool completedNormally = false;
        try
        {
            // Dùng Time.unscaledDeltaTime thay vì new WaitForSeconds để không tạo rác GC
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
            DispatchSolvedEventOnce();
        }
    }

    private void DispatchSolvedEventOnce()
    {
        if (_hasDispatchedSolvedEvent)
        {
            return;
        }

        _hasDispatchedSolvedEvent = true;
        OnFuseBoxSolved?.Invoke();
    }

    private void UpdateSwitchVisual(int index)
    {
        bool isOn = _currentStates[index];
        bool hasBreakerSprites = breakerOnSprite != null && breakerOffSprite != null;

        // Ưu tiên đổi Sprite cầu dao BẬT/TẮT đã cache sẵn (0-GC); nếu thiếu Sprite sẽ fallback về đèn báo đổi màu cũ
        if (hasBreakerSprites)
        {
            if (switchBodyImages != null && index < switchBodyImages.Length && switchBodyImages[index] != null)
            {
                Image bodyImg = switchBodyImages[index];
                bodyImg.sprite = isOn ? breakerOnSprite : breakerOffSprite;
                bodyImg.color = Color.white;
                bodyImg.preserveAspect = true;
            }

            // Ẩn ô đèn hình chữ nhật phẳng cũ vì Sprite cầu dao đã vẽ sẵn đèn báo vintage
            if (switchIndicators != null && index < switchIndicators.Length && switchIndicators[index] != null)
            {
                switchIndicators[index].enabled = false;
            }
        }
        else if (switchIndicators != null && index < switchIndicators.Length && switchIndicators[index] != null)
        {
            switchIndicators[index].enabled = true;
            switchIndicators[index].color = isOn ? onIndicatorColor : offIndicatorColor;
        }

        if (switchLabels != null && index < switchLabels.Length && switchLabels[index] != null)
        {
            switchLabels[index].text = isOn ? SwitchOnLabels[index] : SwitchOffLabels[index];
        }
    }

    /// <summary>Cache sẵn Image thân của 4 nút gạt 1 lần trong Awake() để không gọi GetComponent() khi chạy game.</summary>
    private void CacheSwitchBodyImagesOnce()
    {
        if (switchButtons == null || switchButtons.Length == 0)
        {
            return;
        }

        if (switchBodyImages == null || switchBodyImages.Length < switchButtons.Length)
        {
            Image[] resized = new Image[switchButtons.Length];
            if (switchBodyImages != null)
            {
                Array.Copy(switchBodyImages, resized, switchBodyImages.Length);
            }
            switchBodyImages = resized;
        }

        for (int i = 0; i < switchButtons.Length; i++)
        {
            if (switchBodyImages[i] == null && switchButtons[i] != null)
            {
                switchBodyImages[i] = switchButtons[i].image;
            }
        }
    }

    private void SetSwitchesInteractable(bool interactable)
    {
        if (switchButtons == null) return;

        for (int i = 0; i < switchButtons.Length; i++)
        {
            if (switchButtons[i] != null)
            {
                switchButtons[i].interactable = interactable;
            }
        }
    }

    // ================= ĐĂNG KÝ LISTENER & TIỆN ÍCH =================

    private void RegisterButtonListeners()
    {
        if (_areListenersRegistered) return;

        if (switchButtons != null && switchButtons.Length > 0)
        {
            int count = Mathf.Min(switchButtons.Length, _currentStates.Length);
            _switchCallbacks = new UnityAction[count];

            for (int i = 0; i < count; i++)
            {
                if (switchButtons[i] == null) continue;

                int switchIndex = i; // Tránh lỗi closure biến vòng lặp
                UnityAction callback = () => HandleSwitchClicked(switchIndex);
                _switchCallbacks[i] = callback;
                switchButtons[i].onClick.AddListener(callback);
            }
        }

        if (closeButton != null) closeButton.onClick.AddListener(HandleCloseClicked);
        if (backdropCloseButton != null) backdropCloseButton.onClick.AddListener(HandleCloseClicked);

        _areListenersRegistered = true;
    }

    private void UnregisterButtonListeners()
    {
        if (!_areListenersRegistered) return;

        if (switchButtons != null && _switchCallbacks != null)
        {
            int count = Mathf.Min(switchButtons.Length, _switchCallbacks.Length);
            for (int i = 0; i < count; i++)
            {
                if (switchButtons[i] != null && _switchCallbacks[i] != null)
                {
                    switchButtons[i].onClick.RemoveListener(_switchCallbacks[i]);
                }
            }
        }

        if (closeButton != null) closeButton.onClick.RemoveListener(HandleCloseClicked);
        if (backdropCloseButton != null) backdropCloseButton.onClick.RemoveListener(HandleCloseClicked);

        _switchCallbacks = null;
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
