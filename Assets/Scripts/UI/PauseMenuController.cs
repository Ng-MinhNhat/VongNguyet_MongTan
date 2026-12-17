using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Quản lý giao diện Tạm dừng (Pause Menu) theo chuẩn uGUI + TextMeshPro.
/// Chống kẹt đóng băng Time.timeScale, chống xung đột phím Escape cùng frame với Keypad/Inventory,
/// và hỗ trợ nút Pause riêng trên HUD cho màn hình cảm ứng Mobile.
/// </summary>
public class PauseMenuController : MonoBehaviour
{
    private const string SavedFeedbackMessage = "Đã lưu tiến độ!";

    // Singleton gọn nhẹ theo vòng đời Scene hiện tại (KHÔNG dùng DontDestroyOnLoad)
    public static PauseMenuController Instance { get; private set; }

    /// <summary>Trạng thái game hiện đang bị tạm dừng bởi Pause Menu hay không.</summary>
    public bool IsPaused { get; private set; }

    /// <summary>Trạng thái bảng Phím tắt (ShortcutsPanel) bên trong Pause Menu có đang mở hay không.</summary>
    public bool IsShortcutsOpen { get; private set; }

    [Header("Thành phần giao diện Pause (uGUI & TextMeshPro)")]
    [Tooltip("Panel gốc chứa toàn bộ menu Tạm dừng (ẩn mặc định khi khởi động; đặt tách khỏi GameObject gắn script này).")]
    [SerializeField] private GameObject pausePanelRoot;

    [Tooltip("Nút Pause nhỏ luôn hiện trên góc màn hình cho Mobile; tự ẩn khi đang Pause hoặc đang chuyển phòng.")]
    [SerializeField] private Button hudPauseButton;

    [Tooltip("Nút tiếp tục chơi (Resume).")]
    [SerializeField] private Button resumeButton;

    [Tooltip("Nút lưu tiến độ thủ công ngay trong menu Tạm dừng.")]
    [SerializeField] private Button saveButton;

    [Tooltip("Nút mở bảng Cài đặt âm thanh ngay trong menu Tạm dừng.")]
    [SerializeField] private Button settingsButton;

    [Tooltip("Nút mở bảng Phím tắt PC (tự ẩn trên Mobile).")]
    [SerializeField] private Button shortcutsButton;

    [Tooltip("Nút quay về màn hình Main Menu.")]
    [SerializeField] private Button mainMenuButton;

    [Header("Bảng con Phím tắt (ShortcutsPanel)")]
    [Tooltip("Khung nút chính của menu Tạm dừng (PauseWindow) — ẩn tạm khi mở ShortcutsPanel.")]
    [SerializeField] private GameObject pauseMainWindow;

    [Tooltip("Bảng con hiển thị danh sách phím tắt PC (ẩn mặc định).")]
    [SerializeField] private GameObject shortcutsPanel;

    [Tooltip("Nút QUAY LẠI bên dưới ShortcutsPanel để đóng bảng Phím tắt và hiện lại bảng Tạm dừng.")]
    [SerializeField] private Button shortcutsBackButton;

    [Tooltip("Văn bản TextMeshPro hiển thị thông báo ngắn (VD: Đã lưu tiến độ!) khi người chơi bấm Lưu game.")]
    [SerializeField] private TMP_Text feedbackText;

    [Header("Cấu hình chuyển Scene & Phản hồi")]
    [Tooltip("Tên Scene màn hình chính trong Build Settings để quay về khi bấm Main Menu.")]
    [SerializeField] private string mainMenuSceneName = "MainMenu";

    [Tooltip("Thời gian (giây thực tế unscaled) hiển thị dòng thông báo đã lưu trước khi tự ẩn.")]
    [SerializeField] private float feedbackDuration = 1.5f;

    private Coroutine _feedbackCoroutine;
    private bool _areListenersRegistered;

    private void Awake()
    {
        // Chặn trùng lặp Singleton trong cùng một Scene
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("[PauseMenuController] Phát hiện PauseMenuController trùng lặp trong Scene, tự động hủy bản thừa.");
            Destroy(gameObject);
            return;
        }

        Instance = this;

        RegisterButtonListeners();
        ResetInitialState();
    }

    private void OnDisable()
    {
        StopFeedbackCoroutine();

        // Chống kẹt đóng băng game nếu object bị tắt đột ngột khi đang Pause
        if (IsPaused)
        {
            Time.timeScale = 1f;
            IsPaused = false;
        }
    }

    private void OnDestroy()
    {
        StopFeedbackCoroutine();
        UnregisterButtonListeners();

        // Chống kẹt Time.timeScale = 0 khi chuyển Scene hoặc hủy Canvas trong lúc đang Pause
        if (IsPaused)
        {
            Time.timeScale = 1f;
            IsPaused = false;
        }

        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void Update()
    {
        // Đồng bộ bật/tắt nút Pause trên HUD (ẩn khi đang Pause hoặc đang chuyển phòng Fade)
        UpdateHudPauseButtonVisibility();

        if (!WasEscapeKeyPressed())
        {
            return;
        }

        // BẮT BUỘC ưu tiên bảng CÀI ĐẶT ÂM THANH trước: nếu đang mở thì chỉ đóng bảng Cài đặt quay về TẠM DỪNG (không đóng thẳng PauseCanvas)
        if (SettingsUIController.Instance != null)
        {
            if (SettingsUIController.Instance.IsOpen)
            {
                SettingsUIController.Instance.Close();
                return;
            }

            if (SettingsUIController.Instance.LastClosedFrame == Time.frameCount)
            {
                return;
            }
        }

        // Ưu tiên đóng bảng con PHÍM TẮT (ShortcutsPanel) quay về bảng TẠM DỪNG — tuyệt đối không thoát Pause cùng frame
        if (IsPaused && IsShortcutsOpen)
        {
            CloseShortcuts();
            return;
        }

        // Nếu đang Pause -> bấm Escape lần nữa để tiếp tục chơi
        if (IsPaused)
        {
            Resume();
            return;
        }

        // Ưu tiên đóng InventoryCanvas trước khi nhấn ESC (bất kể thứ tự Execution Order), tuyệt đối không mở đè PauseCanvas
        if (InventoryUIController.Instance != null && InventoryUIController.Instance.IsPopupOpen)
        {
            bool inspectOpen = ItemInspectUIController.Instance != null && ItemInspectUIController.Instance.IsOpen;
            if (!inspectOpen && !InventoryUIController.Instance.IsInCombineMode)
            {
                InventoryUIController.Instance.ClosePopup();
            }
            return;
        }

        // Chống mở đè & chống xung đột phím Escape cùng frame với KeypadUIController / InventoryUIController
        if (IsBlockedFromOpeningPause())
        {
            return;
        }

        Pause();
    }

    // ================= API CÔNG KHAI (PAUSE / RESUME / SAVE / MAIN MENU) =================

    /// <summary>Tạm dừng game, bật Pause Panel và đặt Time.timeScale = 0.</summary>
    public void Pause()
    {
        if (IsPaused || IsBlockedFromOpeningPause())
        {
            return;
        }

        StopFeedbackCoroutine();
        HideFeedbackText();
        ResetShortcutsPanelState();

        IsPaused = true;
        SetGameObjectActiveSafe(pausePanelRoot, true);
        Time.timeScale = 0f;

        UpdateHudPauseButtonVisibility();
    }

    /// <summary>Khôi phục Time.timeScale = 1, tắt Pause Panel và trả lại quyền điều khiển cho người chơi.</summary>
    public void Resume()
    {
        // Đóng bảng Settings trước nếu đang mở để đảm bảo lưu cấu hình âm lượng xuống PlayerPrefs sạch sẽ
        if (SettingsUIController.Instance != null && SettingsUIController.Instance.IsOpen)
        {
            SettingsUIController.Instance.Close();
        }

        // Luôn reset bảng con Phím tắt về trạng thái đóng để lần mở Pause kế tiếp hiện đúng bảng TẠM DỪNG
        ResetShortcutsPanelState();

        // Lưu cấu hình âm lượng nếu người chơi vừa chỉnh trực tiếp Slider ngay trong bảng Pause
        AudioManager.Instance?.SaveSettings();

        StopFeedbackCoroutine();
        HideFeedbackText();

        // Luôn khôi phục Time.timeScale trước khi tắt Panel; không tự ý mở khóa di chuyển nhân vật
        // vì PlayerController / GameStateManager vẫn giữ khóa nếu DialogueCanvas hoặc Mini-game đang mở bên dưới
        Time.timeScale = 1f;
        SetGameObjectActiveSafe(pausePanelRoot, false);
        IsPaused = false;

        if (IsAnyGameplayOverlayStillActive()
            && GameStateManager.Instance != null
            && GameStateManager.Instance.CurrentState == GameState.FreeRoam)
        {
            // Chống Softlock ngược: giữ nguyên trạng thái Cutscene nếu hội thoại đang còn mở bên dưới
            if (DialogueManager.Instance != null && DialogueManager.Instance.IsDialogueActive)
            {
                GameStateManager.Instance.ChangeState(GameState.Cutscene);
            }
        }

        UpdateHudPauseButtonVisibility();
    }

    private static bool IsAnyGameplayOverlayStillActive()
    {
        if (DialogueManager.Instance != null && DialogueManager.Instance.IsDialogueActive) return true;
        if (FuseBoxUIController.Instance != null && FuseBoxUIController.Instance.IsOpen) return true;
        if (KeypadUIController.Instance != null && KeypadUIController.Instance.IsOpen) return true;
        if (MedicineCabinetUIController.Instance != null && MedicineCabinetUIController.Instance.IsOpen) return true;
        if (LightboxClueUIController.Instance != null && LightboxClueUIController.Instance.IsOpen) return true;
        if (RadioTunerUIController.Instance != null && RadioTunerUIController.Instance.IsOpen) return true;
        if (InventoryUIController.Instance != null && InventoryUIController.Instance.IsPopupOpen) return true;
        return false;
    }

    /// <summary>Mở bảng Cài đặt âm thanh từ Pause Menu.</summary>
    public void OpenSettings()
    {
        PlayUiClickSfx();

        if (SettingsUIController.Instance != null)
        {
            SettingsUIController.Instance.Open();
        }
    }

    /// <summary>Mở bảng con Phím tắt (ShortcutsPanel) và ẩn tạm khung nút chính TẠM DỪNG.</summary>
    public void OpenShortcuts()
    {
        if (!IsPaused || shortcutsPanel == null)
        {
            return;
        }

        PlayUiClickSfx();
        IsShortcutsOpen = true;
        SetGameObjectActiveSafe(ResolvePauseMainWindow(), false);
        SetGameObjectActiveSafe(shortcutsPanel, true);
    }

    /// <summary>Đóng bảng con Phím tắt (ShortcutsPanel) và hiện lại khung nút chính TẠM DỪNG.</summary>
    public void CloseShortcuts()
    {
        if (!IsShortcutsOpen)
        {
            return;
        }

        PlayUiClickSfx();
        ResetShortcutsPanelState();
    }

    private void ResetShortcutsPanelState()
    {
        IsShortcutsOpen = false;
        SetGameObjectActiveSafe(shortcutsPanel, false);
        SetGameObjectActiveSafe(ResolvePauseMainWindow(), true);
    }

    private GameObject ResolvePauseMainWindow()
    {
        if (pauseMainWindow != null)
        {
            return pauseMainWindow;
        }

        if (pausePanelRoot != null)
        {
            Transform win = pausePanelRoot.transform.Find("PauseWindow");
            if (win != null)
            {
                pauseMainWindow = win.gameObject;
                return pauseMainWindow;
            }
        }

        return null;
    }

    /// <summary>Lưu tiến độ thủ công và hiện thông báo phản hồi bằng Time.unscaledDeltaTime (hoạt động khi timeScale = 0).</summary>
    public void SaveGameManual()
    {
        PlayUiClickSfx();

        if (GameStateManager.Instance == null)
        {
            Debug.LogWarning("[PauseMenuController] Không tìm thấy GameStateManager.Instance để lưu tiến độ.");
            return;
        }

        GameStateManager.Instance.SaveGameProgress();

        if (feedbackText != null)
        {
            StopFeedbackCoroutine();
            _feedbackCoroutine = StartCoroutine(ShowFeedbackRoutine(SavedFeedbackMessage));
        }
    }

    /// <summary>Khôi phục Time.timeScale = 1 bắt buộc rồi quay về Scene Main Menu.</summary>
    public void ReturnToMainMenu()
    {
        // Đóng bảng Settings trước nếu đang mở để đảm bảo lưu cấu hình PlayerPrefs trước khi rời Scene
        if (SettingsUIController.Instance != null && SettingsUIController.Instance.IsOpen)
        {
            SettingsUIController.Instance.Close();
        }

        StopFeedbackCoroutine();

        // BẮT BUỘC khôi phục Time.timeScale = 1f và IsPaused = false trước khi LoadScene để chống đóng băng ở MainMenu
        Time.timeScale = 1f;
        IsPaused = false;
        SetGameObjectActiveSafe(pausePanelRoot, false);

        if (string.IsNullOrWhiteSpace(mainMenuSceneName))
        {
            Debug.LogError("[PauseMenuController] Chưa cấu hình mainMenuSceneName trên Inspector.");
            return;
        }

        SceneManager.LoadScene(mainMenuSceneName);
    }

    // ================= KIỂM TRA XUNG ĐỘT & PHẢN HỒI ZERO-GC =================

    private bool IsBlockedFromOpeningPause()
    {
        // Chặn mở Pause khi đang ở MainMenu hoặc đang vào đoạn kết Bad Ending / Epilogue
        if (string.Equals(SceneManager.GetActiveScene().name, mainMenuSceneName, System.StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // Chỉ chặn mở Pause trong chuỗi Ending khi hội thoại / cắt cảnh Ending THỰC SỰ đang chạy;
        // không bao giờ để cờ Ending cũ tồn đọng khóa chết phím ESC ở chế độ chơi thường
        bool isDialogueCurrentlyActive = DialogueManager.Instance != null && DialogueManager.Instance.IsDialogueActive;
        if (isDialogueCurrentlyActive
            && GameStateManager.Instance != null
            && (GameStateManager.Instance.GetPuzzleState(Chapter1Director.FlagBranchReality)
                || GameStateManager.Instance.GetPuzzleState(Chapter1ObjectiveResolver.FlagHoanThanhGame)
                || GameStateManager.Instance.GetPuzzleState(Chapter1ObjectiveResolver.FlagKichHoatCredit)))
        {
            return true;
        }

        // Chặn mở Pause khi đang Fade chuyển phòng hoặc đang chiếu bảng Title Card chuyển mốc thời gian
        if (RoomTransitionManager.Instance != null && RoomTransitionManager.Instance.IsTransitioning)
        {
            return true;
        }

        if (StoryCardUIController.Instance != null && StoryCardUIController.Instance.IsShowing)
        {
            return true;
        }

        if (NewGameControlsOverlay.IsAnyOpen)
        {
            return true;
        }

        // Chống xung đột Escape cùng frame: nếu Video Cutscene đang phát HOẶC vừa bấm Esc bỏ qua ở đúng frame hiện tại -> không mở nhầm Pause Menu
        if (VideoCutsceneController.Instance != null
            && (VideoCutsceneController.Instance.IsPlaying || VideoCutsceneController.Instance.LastClosedFrame == Time.frameCount))
        {
            return true;
        }

        if (CutsceneVideoManager.Instance != null
            && (CutsceneVideoManager.Instance.IsPlaying || CutsceneVideoManager.Instance.LastClosedFrame == Time.frameCount))
        {
            return true;
        }

        // Ưu tiên tầng 1 (Inspect): chặn mở Pause khi bảng Soi đang mở hoặc vừa đóng ở đúng frame hiện tại
        if (ItemInspectUIController.Instance != null
            && (ItemInspectUIController.Instance.IsOpen || ItemInspectUIController.Instance.LastClosedFrame == Time.frameCount))
        {
            return true;
        }

        // Chống xung đột Escape cùng frame: nếu Hộp cầu chì hoặc Tủ thuốc đang mở / vừa đóng ở đúng frame hiện tại -> bỏ qua
        if (FuseBoxUIController.Instance != null
            && (FuseBoxUIController.Instance.IsOpen || FuseBoxUIController.Instance.LastClosedFrame == Time.frameCount))
        {
            return true;
        }

        if (MedicineCabinetUIController.Instance != null
            && (MedicineCabinetUIController.Instance.IsOpen || MedicineCabinetUIController.Instance.LastClosedFrame == Time.frameCount))
        {
            return true;
        }

        if (LightboxClueUIController.Instance != null
            && (LightboxClueUIController.Instance.IsOpen || LightboxClueUIController.Instance.LastClosedFrame == Time.frameCount))
        {
            return true;
        }

        if (RadioTunerUIController.Instance != null
            && (RadioTunerUIController.Instance.IsOpen || RadioTunerUIController.Instance.LastClosedFrame == Time.frameCount))
        {
            return true;
        }

        // Chống xung đột Escape cùng frame: nếu Keypad đang mở HOẶC vừa mới đóng ở đúng frame hiện tại -> bỏ qua
        if (KeypadUIController.Instance != null
            && (KeypadUIController.Instance.IsOpen || KeypadUIController.Instance.LastClosedFrame == Time.frameCount))
        {
            return true;
        }

        // Chống xung đột Escape cùng frame: nếu Popup Kho đồ đang mở HOẶC vừa mới đóng ở đúng frame hiện tại -> bỏ qua
        if (InventoryUIController.Instance != null
            && (InventoryUIController.Instance.IsPopupOpen || InventoryUIController.Instance.LastClosedFrame == Time.frameCount))
        {
            return true;
        }

        return false;
    }

    private IEnumerator ShowFeedbackRoutine(string message)
    {
        if (feedbackText == null)
        {
            yield break;
        }

        feedbackText.text = message;
        SetGameObjectActiveSafe(feedbackText.gameObject, true);
        feedbackText.enabled = true;

        try
        {
            // BẮT BUỘC dùng Time.unscaledDeltaTime vì Time.timeScale đang = 0 khi Pause (đồng thời tránh cấp phát WaitForSeconds)
            float duration = Mathf.Max(0f, feedbackDuration);
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }
        }
        finally
        {
            HideFeedbackText();
            _feedbackCoroutine = null;
        }
    }

    private void UpdateHudPauseButtonVisibility()
    {
        if (hudPauseButton == null)
        {
            return;
        }

        bool isTransitioning = RoomTransitionManager.Instance != null
                               && (RoomTransitionManager.Instance.IsTransitioning || RoomTransitionManager.Instance.IsScreenBlack);
        bool isStoryCardShowing = StoryCardUIController.Instance != null && StoryCardUIController.Instance.IsShowing;
        bool isVideoPlaying = (CutsceneVideoManager.Instance != null && CutsceneVideoManager.Instance.IsPlaying)
                              || (VideoCutsceneController.Instance != null && VideoCutsceneController.Instance.IsPlaying);
        bool isCutsceneLocked = GameStateManager.Instance != null && GameStateManager.Instance.CurrentState != GameState.FreeRoam;
        bool isOverlayOpen = NewGameControlsOverlay.IsAnyOpen;
        bool shouldShow = !IsPaused && !isTransitioning && !isStoryCardShowing && !isVideoPlaying && !isCutsceneLocked && !isOverlayOpen;
        SetGameObjectActiveSafe(hudPauseButton.gameObject, shouldShow);
    }

    // ================= ĐĂNG KÝ LISTENER & INPUT =================

    private void RegisterButtonListeners()
    {
        if (_areListenersRegistered)
        {
            return;
        }

        if (hudPauseButton != null) hudPauseButton.onClick.AddListener(HandleHudPauseButtonClicked);
        if (resumeButton != null) resumeButton.onClick.AddListener(HandleResumeButtonClicked);
        if (saveButton != null) saveButton.onClick.AddListener(SaveGameManual);
        if (settingsButton != null) settingsButton.onClick.AddListener(OpenSettings);
        if (shortcutsButton != null) shortcutsButton.onClick.AddListener(OpenShortcuts);
        if (shortcutsBackButton != null) shortcutsBackButton.onClick.AddListener(CloseShortcuts);
        if (mainMenuButton != null) mainMenuButton.onClick.AddListener(HandleMainMenuButtonClicked);

        _areListenersRegistered = true;
    }

    private void UnregisterButtonListeners()
    {
        if (!_areListenersRegistered)
        {
            return;
        }

        if (hudPauseButton != null) hudPauseButton.onClick.RemoveListener(HandleHudPauseButtonClicked);
        if (resumeButton != null) resumeButton.onClick.RemoveListener(HandleResumeButtonClicked);
        if (saveButton != null) saveButton.onClick.RemoveListener(SaveGameManual);
        if (settingsButton != null) settingsButton.onClick.RemoveListener(OpenSettings);
        if (shortcutsButton != null) shortcutsButton.onClick.RemoveListener(OpenShortcuts);
        if (shortcutsBackButton != null) shortcutsBackButton.onClick.RemoveListener(CloseShortcuts);
        if (mainMenuButton != null) mainMenuButton.onClick.RemoveListener(HandleMainMenuButtonClicked);

        _areListenersRegistered = false;
    }

    private void HandleHudPauseButtonClicked()
    {
        PlayUiClickSfx();
        Pause();
    }

    private void HandleResumeButtonClicked()
    {
        PlayUiClickSfx();
        Resume();
    }

    private void HandleMainMenuButtonClicked()
    {
        PlayUiClickSfx();
        ReturnToMainMenu();
    }

    private static void PlayUiClickSfx()
    {
        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.PlaySFX(AudioKeys.SFX_UI_Click);
        }
    }

    private void ResetInitialState()
    {
        // Chốt bảo hiểm khi khởi tạo SampleScene: luôn mở khóa Time.timeScale = 1f và đưa Pause về trạng thái sẵn sàng
        Time.timeScale = 1f;
        IsPaused = false;
        ResetShortcutsPanelState();
        ApplyShortcutsPlatformVisibility();
        SetGameObjectActiveSafe(pausePanelRoot, false);
        HideFeedbackText();
        UpdateHudPauseButtonVisibility();
    }

    private void ApplyShortcutsPlatformVisibility()
    {
        if (shortcutsButton == null)
        {
            return;
        }

#if UNITY_ANDROID || UNITY_IOS
        SetGameObjectActiveSafe(shortcutsButton.gameObject, false);
#else
        if (Application.isMobilePlatform)
        {
            SetGameObjectActiveSafe(shortcutsButton.gameObject, false);
        }
#endif
    }

    private void HideFeedbackText()
    {
        if (feedbackText == null)
        {
            return;
        }

        feedbackText.enabled = false;
        SetGameObjectActiveSafe(feedbackText.gameObject, false);
    }

    private void StopFeedbackCoroutine()
    {
        if (_feedbackCoroutine != null)
        {
            StopCoroutine(_feedbackCoroutine);
            _feedbackCoroutine = null;
        }
    }

    private static bool WasEscapeKeyPressed()
    {
        return PCInputBindings.WasCancelPauseKeyPressed();
    }

    private static void SetGameObjectActiveSafe(GameObject target, bool active)
    {
        if (target != null && target.activeSelf != active)
        {
            target.SetActive(active);
        }
    }
}
