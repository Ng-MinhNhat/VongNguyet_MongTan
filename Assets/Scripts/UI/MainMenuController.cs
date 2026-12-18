using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Điều khiển màn hình chính (Main Menu) theo chuẩn uGUI + TextMeshPro.
/// Hỗ trợ Tiếp tục (Continue), Chơi mới (kèm Popup xác nhận khi đã có Save), Thoát game,
/// chống spam-click, Fade chuyển Scene không sinh rác GC và kiểm tra Build Settings chống Softlock.
/// </summary>
public class MainMenuController : MonoBehaviour
{
    private enum ConfirmDialogMode
    {
        None,
        NewGameOverwrite,
        ContinueAfterTrueEnding
    }

    private const string DefaultNewGameConfirmMessage = "Bắt đầu chơi mới sẽ xóa tiến độ đã lưu.\nBạn có chắc chắn muốn tiếp tục?";
    private const string TrueEndingContinueConfirmMessage = "Bạn đã hoàn thành trò chơi. Bạn có muốn quay lại ngay trước điểm rẽ nhánh để khám phá kết thúc khác không?";
    private const string DefaultNewGameYesLabel = "ĐỒNG Ý";
    private const string DefaultNewGameNoLabel = "HỦY";
    private const string TrueEndingContinueYesLabel = "Có";
    private const string TrueEndingContinueNoLabel = "Không";
    [Header("Cấu hình Scene Gameplay")]
    [Tooltip("Tên Scene gameplay sẽ nạp khi bấm Tiếp tục hoặc Chơi mới (phải được thêm vào Build Settings).")]
    [SerializeField] private string gameplaySceneName = "SampleScene";

    [Header("Các nút điều hướng chính (uGUI)")]
    [Tooltip("Nút Tiếp tục chơi từ file Save cục bộ.")]
    [SerializeField] private Button continueButton;

    [Tooltip("Nút bắt đầu Chơi mới.")]
    [SerializeField] private Button newGameButton;

    [Tooltip("Nút mở bảng Cài đặt âm thanh.")]
    [SerializeField] private Button settingsButton;

    [Tooltip("Nút mở bảng Phím tắt PC (tự ẩn trên Mobile).")]
    [SerializeField] private Button shortcutsButton;

    [Tooltip("Nút thoát trò chơi.")]
    [SerializeField] private Button quitButton;

    [Tooltip("Nếu bật (true): ẩn hẳn nút Tiếp tục khi chưa có file Save. Nếu tắt (false): giữ nút nhưng làm mờ interactable = false.")]
    [SerializeField] private bool hideContinueWhenNoSave = false;

    [Header("Màu chữ trạng thái nút Tiếp tục (Detention Theme)")]
    [Tooltip("Chữ nút Tiếp tục (để trống sẽ tự cache 1 lần từ continueButton trong Awake).")]
    [SerializeField] private TMP_Text continueButtonLabel;

    [Tooltip("Màu chữ nút Tiếp tục khi có file Save hợp lệ (#EAE0CC).")]
    [SerializeField] private Color enabledContinueTextColor = new Color(0.91764706f, 0.8784314f, 0.8f, 1f);

    [Tooltip("Màu chữ mờ cho nút Tiếp tục khi chưa có file Save (#A89F8F).")]
    [SerializeField] private Color disabledContinueTextColor = new Color(0.65882355f, 0.62352943f, 0.56078434f, 1f);

    [Header("Bảng Cài đặt trực tiếp (Dự phòng nếu không dùng SettingsUIController)")]
    [Tooltip("Panel Cài đặt âm thanh gắn AudioSettingsSliderBinder (tùy chọn).")]
    [SerializeField] private GameObject settingsPanel;

    [Tooltip("Nút Đóng cho settingsPanel trực tiếp (tùy chọn).")]
    [SerializeField] private Button settingsCloseButton;

    [Header("Bảng Phím tắt PC (ShortcutsPanel)")]
    [Tooltip("Panel hiển thị danh sách phím tắt PC (ẩn mặc định khi mở MainMenu).")]
    [SerializeField] private GameObject shortcutsPanel;

    [Tooltip("Nút QUAY LẠI bên dưới ShortcutsPanel để đóng bảng và quay về MainMenu.")]
    [SerializeField] private Button shortcutsBackButton;

    [Header("Popup xác nhận dùng chung (Chơi mới & Chơi tiếp sau True Ending)")]
    [Tooltip("Panel xác nhận (mặc định ẩn khi khởi động, có nền mờ chặn click phía sau).")]
    [SerializeField] private GameObject confirmNewGamePanel;

    [Tooltip("Nút Đồng ý / Có trên Popup xác nhận.")]
    [SerializeField] private Button confirmYesButton;

    [Tooltip("Nút Hủy / Không trên Popup xác nhận.")]
    [SerializeField] private Button confirmNoButton;

    [Tooltip("Nội dung thông báo của Popup xác nhận (để trống sẽ tự cache từ ConfirmNewGamePanel trong Awake).")]
    [SerializeField] private TMP_Text confirmMessageText;

    [Tooltip("Nhãn nút Đồng ý / Có (để trống sẽ tự cache từ confirmYesButton trong Awake).")]
    [SerializeField] private TMP_Text confirmYesButtonLabel;

    [Tooltip("Nhãn nút Hủy / Không (để trống sẽ tự cache từ confirmNoButton trong Awake).")]
    [SerializeField] private TMP_Text confirmNoButtonLabel;

    [Header("Hiệu ứng Fade chuyển Scene (Tùy chọn)")]
    [Tooltip("CanvasGroup tấm màn đen phủ toàn màn hình để Fade trước khi nạp Scene gameplay.")]
    [SerializeField] private CanvasGroup fadeCanvasGroup;

    [Tooltip("Thời gian (giây thực tế unscaled) màn hình tối dần từ 0 lên 1 trước khi nạp Scene.")]
    [SerializeField] private float fadeOutDuration = 0.35f;

    [Header("Thông tin phiên bản (Tùy chọn)")]
    [Tooltip("Văn bản TextMeshPro hiển thị phiên bản ứng dụng (VD: v1.0). Nên tắt Raycast Target.")]
    [SerializeField] private TMP_Text versionText;

    // Cờ khóa chống spam-click bấm đúp nhiều nút trong lúc đang Fade / nạp Scene
    private bool _isTransitioning;
    private Coroutine _transitionCoroutine;
    private bool _areListenersRegistered;
    private ConfirmDialogMode _activeConfirmMode = ConfirmDialogMode.None;
    private string _cachedNewGameConfirmMessage = DefaultNewGameConfirmMessage;
    private string _cachedNewGameYesLabel = DefaultNewGameYesLabel;
    private string _cachedNewGameNoLabel = DefaultNewGameNoLabel;

    private void Awake()
    {
        // Chốt chặn dự phòng: luôn khôi phục Time.timeScale = 1 khi quay về MainMenu từ Gameplay
        Time.timeScale = 1f;

        // Cache nhãn nút Tiếp tục và các chữ Popup xác nhận 1 lần duy nhất trong Awake()
        if (continueButtonLabel == null && continueButton != null)
        {
            continueButtonLabel = continueButton.GetComponentInChildren<TMP_Text>(true);
        }

        CacheConfirmDialogTextsOnce();

        RegisterButtonListeners();
        CloseConfirmDialog();
        SetGameObjectActiveSafe(settingsPanel, false);
        SetGameObjectActiveSafe(shortcutsPanel, false);
        ApplyShortcutsPlatformVisibility();
        UpdateVersionText();
        ResetFadeImmediate();
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        UpdateVersionText();
    }
#endif

    private void Start()
    {
        // Đảm bảo Time.timeScale luôn = 1f khi vào MainMenu (chống đóng băng nếu thoát từ PauseCanvas)
        Time.timeScale = 1f;

        RefreshContinueButtonState();
        UpdateVersionText();

        if (AudioManager.Instance != null)
        {
            // Màn hình chính chỉ phát BGM_MainMenu, tắt sạch mọi Ambience còn sót (mưa, máy đo nhịp tim bệnh viện...)
            AudioManager.Instance.StopAmbience(0.4f);
            AudioManager.Instance.StopAmbient(0.4f);
            AudioManager.Instance.SetAmbienceSceneScale(1f, 0f);
            AudioManager.Instance.PlayBGM(AudioKeys.BGM_MainMenu);
        }
    }

    private void OnDisable()
    {
        if (_transitionCoroutine != null)
        {
            StopCoroutine(_transitionCoroutine);
            _transitionCoroutine = null;
        }

        _isTransitioning = false;
    }

    private void OnDestroy()
    {
        UnregisterButtonListeners();
    }

    private void Update()
    {
        // Chống xung đột Escape cùng frame: nếu bảng nhập tên hoặc bảng Settings đang mở / vừa đóng -> không đóng nhầm Popup xác nhận
        if (NameInputPopupController.Instance != null
            && (NameInputPopupController.Instance.IsOpen || NameInputPopupController.Instance.LastClosedFrame == Time.frameCount))
        {
            return;
        }

        if (SettingsUIController.Instance != null
            && (SettingsUIController.Instance.IsOpen || SettingsUIController.Instance.LastClosedFrame == Time.frameCount))
        {
            return;
        }

        // Cho phép bấm Escape để đóng ShortcutsPanel nếu đang mở
        if (!_isTransitioning && shortcutsPanel != null && shortcutsPanel.activeSelf)
        {
            if (WasEscapeKeyPressed())
            {
                OnShortcutsCloseClicked();
            }
            return;
        }

        // Cho phép bấm Escape để đóng settingsPanel trực tiếp nếu đang mở
        if (!_isTransitioning && settingsPanel != null && settingsPanel.activeSelf)
        {
            if (WasEscapeKeyPressed())
            {
                SetGameObjectActiveSafe(settingsPanel, false);
            }
            return;
        }

        // Chỉ lắng nghe phím Escape để đóng Popup xác nhận khi Popup đang mở và chưa bắt đầu chuyển Scene
        if (_isTransitioning || confirmNewGamePanel == null || !confirmNewGamePanel.activeSelf)
        {
            return;
        }

        if (WasEscapeKeyPressed())
        {
            CloseConfirmDialog();
        }
    }

    // ================= CẬP NHẬT TRẠNG THÁI NÚT & XỬ LÝ SỰ KIỆN =================

    /// <summary>Cập nhật hiển thị / khả năng bấm của nút Tiếp tục dựa theo sự tồn tại của file Save cục bộ.</summary>
    public void RefreshContinueButtonState()
    {
        if (continueButton == null)
        {
            return;
        }

        bool hasSave = GameStateManager.HasSaveFile();
        if (hideContinueWhenNoSave)
        {
            SetGameObjectActiveSafe(continueButton.gameObject, hasSave);
            continueButton.interactable = hasSave;
        }
        else
        {
            SetGameObjectActiveSafe(continueButton.gameObject, true);
            continueButton.interactable = hasSave;
        }

        // Làm mờ chữ nút Tiếp tục theo textMutedColor khi chưa có file lưu
        if (continueButtonLabel != null)
        {
            continueButtonLabel.color = hasSave ? enabledContinueTextColor : disabledContinueTextColor;
        }
    }

    private void OnContinueClicked()
    {
        // Chống spam-click và chặn tiếp tục nếu file Save không còn tồn tại
        if (_isTransitioning || !GameStateManager.HasSaveFile())
        {
            RefreshContinueButtonState();
            return;
        }

        PlayUiClickSfx();

        // Nếu người chơi đã hoàn thành True Ending -> hiện hộp thoại xác nhận quay lại ngay trước điểm rẽ nhánh
        if (GameStateManager.HasCompletedTrueEndingInSaveFile() && confirmNewGamePanel != null)
        {
            OpenConfirmDialog(ConfirmDialogMode.ContinueAfterTrueEnding);
            return;
        }

        StartContinueFromSave();
    }

    private void StartContinueFromSave()
    {
        if (!ValidateGameplaySceneInBuildSettings())
        {
            return;
        }

        GameSessionLaunchContext.SetPendingLaunchMode(SessionLaunchMode.ContinueSave);
        BeginSceneTransition();
    }

    private void OnNewGameClicked()
    {
        if (_isTransitioning)
        {
            return;
        }

        PlayUiClickSfx();

        // Nếu đã có file Save và có gán Popup xác nhận -> hỏi xác nhận trước, CHƯA xóa file Save ở bước này
        if (GameStateManager.HasSaveFile() && confirmNewGamePanel != null)
        {
            OpenConfirmDialog(ConfirmDialogMode.NewGameOverwrite);
            return;
        }

        OpenNameInputOrStartNewGame();
    }

    private void OnSettingsClicked()
    {
        if (_isTransitioning)
        {
            return;
        }

        PlayUiClickSfx();

        if (SettingsUIController.Instance != null)
        {
            SettingsUIController.Instance.Open();
            return;
        }

        // Fallback dùng settingsPanel gắn trực tiếp AudioSettingsSliderBinder nếu Scene không có SettingsUIController
        if (settingsPanel != null)
        {
            SetGameObjectActiveSafe(settingsPanel, !settingsPanel.activeSelf);
        }
    }

    private void OnConfirmNewGameYesClicked()
    {
        if (_isTransitioning)
        {
            return;
        }

        PlayUiClickSfx();

        ConfirmDialogMode mode = _activeConfirmMode;
        CloseConfirmDialog();

        if (mode == ConfirmDialogMode.ContinueAfterTrueEnding)
        {
            StartContinueFromSave();
            return;
        }

        // CHƯA xóa file Save cũ ở đây: nếu người chơi đổi ý bấm Hủy / Escape tại Popup nhập tên,
        // tiến độ Save cũ của họ vẫn được bảo toàn nguyên vẹn
        OpenNameInputOrStartNewGame();
    }

    private void OnConfirmNewGameNoClicked()
    {
        if (_isTransitioning)
        {
            return;
        }

        PlayUiClickSfx();
        CloseConfirmDialog();
    }

    private void OpenConfirmDialog(ConfirmDialogMode mode)
    {
        _activeConfirmMode = mode;

        if (mode == ConfirmDialogMode.ContinueAfterTrueEnding)
        {
            ApplyConfirmDialogTexts(
                TrueEndingContinueConfirmMessage,
                TrueEndingContinueYesLabel,
                TrueEndingContinueNoLabel
            );
        }
        else
        {
            ApplyConfirmDialogTexts(
                _cachedNewGameConfirmMessage,
                _cachedNewGameYesLabel,
                _cachedNewGameNoLabel
            );
        }

        SetGameObjectActiveSafe(confirmNewGamePanel, true);
    }

    private void CloseConfirmDialog()
    {
        _activeConfirmMode = ConfirmDialogMode.None;
        SetGameObjectActiveSafe(confirmNewGamePanel, false);
    }

    private void CacheConfirmDialogTextsOnce()
    {
        if (confirmYesButtonLabel == null && confirmYesButton != null)
        {
            confirmYesButtonLabel = confirmYesButton.GetComponentInChildren<TMP_Text>(true);
        }

        if (confirmNoButtonLabel == null && confirmNoButton != null)
        {
            confirmNoButtonLabel = confirmNoButton.GetComponentInChildren<TMP_Text>(true);
        }

        if (confirmMessageText == null && confirmNewGamePanel != null)
        {
            Transform msgTransform = confirmNewGamePanel.transform.Find("ConfirmDialog/ConfirmMessageText");
            if (msgTransform != null)
            {
                confirmMessageText = msgTransform.GetComponent<TMP_Text>();
            }

            if (confirmMessageText == null)
            {
                TMP_Text[] texts = confirmNewGamePanel.GetComponentsInChildren<TMP_Text>(true);
                for (int i = 0; i < texts.Length; i++)
                {
                    if (texts[i] != null && texts[i] != confirmYesButtonLabel && texts[i] != confirmNoButtonLabel)
                    {
                        confirmMessageText = texts[i];
                        break;
                    }
                }
            }
        }

        if (confirmMessageText != null && !string.IsNullOrWhiteSpace(confirmMessageText.text))
        {
            _cachedNewGameConfirmMessage = confirmMessageText.text;
        }

        if (confirmYesButtonLabel != null && !string.IsNullOrWhiteSpace(confirmYesButtonLabel.text))
        {
            _cachedNewGameYesLabel = confirmYesButtonLabel.text;
        }

        if (confirmNoButtonLabel != null && !string.IsNullOrWhiteSpace(confirmNoButtonLabel.text))
        {
            _cachedNewGameNoLabel = confirmNoButtonLabel.text;
        }
    }

    private void ApplyConfirmDialogTexts(string message, string yesLabel, string noLabel)
    {
        if (confirmMessageText != null)
        {
            confirmMessageText.enableAutoSizing = true;
            confirmMessageText.fontSizeMin = 18f;
            confirmMessageText.fontSizeMax = 26f;
            confirmMessageText.textWrappingMode = TextWrappingModes.Normal;
            confirmMessageText.text = message;
        }

        if (confirmYesButtonLabel != null)
        {
            confirmYesButtonLabel.text = yesLabel;
        }

        if (confirmNoButtonLabel != null)
        {
            confirmNoButtonLabel.text = noLabel;
        }
    }

    private void OpenNameInputOrStartNewGame()
    {
        if (NameInputPopupController.Instance != null)
        {
            NameInputPopupController.Instance.Open(StartNewGameWithPlayerName);
            return;
        }

        // Fallback an toàn nếu MainMenu chưa chạy Generator sinh NameInputCanvas -> tránh Softlock nút Chơi mới
        StartNewGameWithPlayerName(PlayerProfile.GetDisplayName());
    }

    private void StartNewGameWithPlayerName(string playerName)
    {
        if (_isTransitioning)
        {
            return;
        }

        // Chống Softlock Build Settings: xác nhận Scene nạp được TRƯỚC khi xóa file Save cũ của người chơi
        if (!ValidateGameplaySceneInBuildSettings())
        {
            return;
        }

        // Chỉ lưu tên nhân vật mới và dọn sạch toàn bộ cờ cốt truyện + túi đồ cũ trong bộ nhớ lẫn ổ đĩa khi bấm Chơi mới
        PlayerProfile.SetDisplayName(playerName, true);
        if (GameStateManager.Instance != null)
        {
            GameStateManager.Instance.ResetSaveData(deleteLocalFile: true);
        }
        else
        {
            GameStateManager.DeleteSaveFileStatic();
        }

        if (InventoryManager.Instance != null)
        {
            InventoryManager.Instance.ClearInventory();
        }

        GameSessionLaunchContext.SetPendingLaunchMode(SessionLaunchMode.NewGame);
        BeginSceneTransition();
    }

    private void OnQuitClicked()
    {
        if (_isTransitioning)
        {
            return;
        }

        PlayUiClickSfx();

#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    // ================= FADE & NẠP SCENE AN TOÀN =================

    private void BeginSceneTransition()
    {
        if (_isTransitioning)
        {
            return;
        }

        _transitionCoroutine = StartCoroutine(FadeAndLoadGameplayScene());
    }

    private IEnumerator FadeAndLoadGameplayScene()
    {
        // Chống Softlock kẹt màn hình đen: kiểm tra lại Scene có trong Build Settings trước khi Fade
        if (!ValidateGameplaySceneInBuildSettings())
        {
            yield break;
        }

        _isTransitioning = true;
        SetMainButtonsInteractable(false);

        if (fadeCanvasGroup != null)
        {
            SetGameObjectActiveSafe(fadeCanvasGroup.gameObject, true);
            fadeCanvasGroup.blocksRaycasts = true;
            fadeCanvasGroup.interactable = true;
            fadeCanvasGroup.alpha = 0f;

            // Tối ưu GC: tăng alpha bằng Time.unscaledDeltaTime thay vì tạo new WaitForSeconds()
            float duration = Mathf.Max(0f, fadeOutDuration);
            if (duration > 0f)
            {
                float elapsed = 0f;
                while (elapsed < duration)
                {
                    elapsed += Time.unscaledDeltaTime;
                    fadeCanvasGroup.alpha = Mathf.Clamp01(elapsed / duration);
                    yield return null;
                }
            }

            fadeCanvasGroup.alpha = 1f;
        }

        AsyncOperation op = SceneManager.LoadSceneAsync(gameplaySceneName);
        if (op == null)
        {
            // Khôi phục giao diện nếu thao tác nạp Scene trả về null bất thường để tránh kẹt màn hình đen
            Debug.LogError($"[MainMenuController] Không thể khởi tạo LoadSceneAsync cho '{gameplaySceneName}'.");
            ResetFadeImmediate();
            _isTransitioning = false;
            _transitionCoroutine = null;
            SetMainButtonsInteractable(true);
            RefreshContinueButtonState();
            yield break;
        }

        while (!op.isDone)
        {
            yield return null;
        }
    }

    private bool ValidateGameplaySceneInBuildSettings()
    {
        if (string.IsNullOrWhiteSpace(gameplaySceneName) || !Application.CanStreamedLevelBeLoaded(gameplaySceneName))
        {
            Debug.LogError(
                $"[MainMenuController] Không thể nạp Scene '{gameplaySceneName}'! " +
                "Hãy vào File -> Build Profiles / Build Settings và thêm Scene này vào danh sách Scene List.");
            return false;
        }

        return true;
    }

    // ================= ĐĂNG KÝ LISTENER & TIỆN ÍCH =================

    private void RegisterButtonListeners()
    {
        if (_areListenersRegistered)
        {
            return;
        }

        if (continueButton != null) continueButton.onClick.AddListener(OnContinueClicked);
        if (newGameButton != null) newGameButton.onClick.AddListener(OnNewGameClicked);
        if (settingsButton != null) settingsButton.onClick.AddListener(OnSettingsClicked);
        if (shortcutsButton != null) shortcutsButton.onClick.AddListener(OnShortcutsClicked);
        if (shortcutsBackButton != null) shortcutsBackButton.onClick.AddListener(OnShortcutsCloseClicked);
        if (quitButton != null) quitButton.onClick.AddListener(OnQuitClicked);
        if (confirmYesButton != null) confirmYesButton.onClick.AddListener(OnConfirmNewGameYesClicked);
        if (confirmNoButton != null) confirmNoButton.onClick.AddListener(OnConfirmNewGameNoClicked);
        if (settingsCloseButton != null) settingsCloseButton.onClick.AddListener(OnSettingsCloseClicked);

        _areListenersRegistered = true;
    }

    private void UnregisterButtonListeners()
    {
        if (!_areListenersRegistered)
        {
            return;
        }

        if (continueButton != null) continueButton.onClick.RemoveListener(OnContinueClicked);
        if (newGameButton != null) newGameButton.onClick.RemoveListener(OnNewGameClicked);
        if (settingsButton != null) settingsButton.onClick.RemoveListener(OnSettingsClicked);
        if (shortcutsButton != null) shortcutsButton.onClick.RemoveListener(OnShortcutsClicked);
        if (shortcutsBackButton != null) shortcutsBackButton.onClick.RemoveListener(OnShortcutsCloseClicked);
        if (quitButton != null) quitButton.onClick.RemoveListener(OnQuitClicked);
        if (confirmYesButton != null) confirmYesButton.onClick.RemoveListener(OnConfirmNewGameYesClicked);
        if (confirmNoButton != null) confirmNoButton.onClick.RemoveListener(OnConfirmNewGameNoClicked);
        if (settingsCloseButton != null) settingsCloseButton.onClick.RemoveListener(OnSettingsCloseClicked);

        _areListenersRegistered = false;
    }

    private void SetMainButtonsInteractable(bool interactable)
    {
        if (continueButton != null) continueButton.interactable = interactable;
        if (newGameButton != null) newGameButton.interactable = interactable;
        if (settingsButton != null) settingsButton.interactable = interactable;
        if (shortcutsButton != null) shortcutsButton.interactable = interactable;
        if (quitButton != null) quitButton.interactable = interactable;
        if (confirmYesButton != null) confirmYesButton.interactable = interactable;
        if (confirmNoButton != null) confirmNoButton.interactable = interactable;
    }

    private void OnSettingsCloseClicked()
    {
        PlayUiClickSfx();
        SetGameObjectActiveSafe(settingsPanel, false);
    }

    private void OnShortcutsClicked()
    {
        if (_isTransitioning || shortcutsPanel == null)
        {
            return;
        }

        PlayUiClickSfx();

        // Đảm bảo đóng các bảng phụ khác nếu đang mở để tránh đè UI
        if (SettingsUIController.Instance != null && SettingsUIController.Instance.IsOpen)
        {
            SettingsUIController.Instance.Close();
        }
        SetGameObjectActiveSafe(settingsPanel, false);
        CloseConfirmDialog();

        SetGameObjectActiveSafe(shortcutsPanel, true);
    }

    private void OnShortcutsCloseClicked()
    {
        PlayUiClickSfx();
        SetGameObjectActiveSafe(shortcutsPanel, false);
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

    private static void PlayUiClickSfx()
    {
        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.PlaySFX(AudioKeys.SFX_UI_Click);
        }
    }

    private void ResetFadeImmediate()
    {
        if (fadeCanvasGroup == null)
        {
            return;
        }

        fadeCanvasGroup.alpha = 0f;
        fadeCanvasGroup.blocksRaycasts = false;
        fadeCanvasGroup.interactable = false;
    }

    private static bool WasEscapeKeyPressed()
    {
        return PCInputBindings.WasCancelPauseKeyPressed();
    }

    private void UpdateVersionText()
    {
        if (versionText != null)
        {
            versionText.textWrappingMode = TextWrappingModes.NoWrap;
            versionText.overflowMode = TextOverflowModes.Overflow;
            versionText.alignment = TextAlignmentOptions.BottomRight;
            versionText.text = FormatVersionLabel(Application.version);
        }
    }

    private static string FormatVersionLabel(string rawVersion)
    {
        if (string.IsNullOrWhiteSpace(rawVersion))
        {
            return "v1.0";
        }

        string trimmed = rawVersion.Trim();
        return (trimmed[0] == 'v' || trimmed[0] == 'V') ? trimmed : $"v{trimmed}";
    }

    private static void SetGameObjectActiveSafe(GameObject target, bool active)
    {
        if (target != null && target.activeSelf != active)
        {
            target.SetActive(active);
        }
    }
}
