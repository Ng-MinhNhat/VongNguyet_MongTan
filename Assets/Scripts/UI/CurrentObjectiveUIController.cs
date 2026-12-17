using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Hiển thị Mục tiêu hiện tại (Current Objective) hoàn toàn hướng sự kiện (Event-Driven, 0 polling trong Update, 0-GC):
/// - Lắng nghe GameStateManager (cờ cốt truyện, Save/Load, đổi trạng thái FreeRoam/Cutscene), InventoryManager và RoomTransitionManager.
/// - Cập nhật đồng thời thanh HUD trên-giữa (CurrentObjectiveBar) và dòng mục tiêu trong PauseCanvas (PauseObjectiveText).
/// - Tự ẩn mượt thanh HUD khi mở hội thoại, cutscene, phòng ngoại cảnh hoặc khi mục tiêu rỗng; chạy fade-in nhẹ ~0.35s khi đổi mục tiêu mới.
/// </summary>
public class CurrentObjectiveUIController : MonoBehaviour
{
    private const string MainMenuSceneName = "MainMenu";
    private const string PauseObjectivePrefix = "Mục tiêu: ";

    /// <summary>Singleton gọn nhẹ theo vòng đời Scene hiện tại.</summary>
    public static CurrentObjectiveUIController Instance { get; private set; }

    [Header("Thanh HUD trên-giữa (CurrentObjectiveBar)")]
    [Tooltip("GameObject gốc của thanh mục tiêu nằm trên-giữa HUD Canvas.")]
    [SerializeField] private GameObject hudObjectiveRoot;

    [Tooltip("CanvasGroup trên CurrentObjectiveBar dùng để fade mượt và ẩn khi mở thoại/cutscene.")]
    [SerializeField] private CanvasGroup hudObjectiveCanvasGroup;

    [Tooltip("TextMeshProUGUI hiển thị nội dung mục tiêu ngắn gọn trên thanh HUD.")]
    [SerializeField] private TMP_Text hudObjectiveText;

    [Header("Dòng mục tiêu trong bảng TẠM DỪNG (PauseCanvas)")]
    [Tooltip("TextMeshProUGUI hiển thị 'Mục tiêu: ...' bên trong PauseWindow.")]
    [SerializeField] private TMP_Text pauseObjectiveText;

    [Header("Hiệu ứng chuyển đổi (Zero GC)")]
    [Tooltip("Thời gian fade-in nhẹ (giây thực tế unscaled) khi mục tiêu vừa chuyển sang bước mới.")]
    [Min(0.05f)]
    [SerializeField] private float objectiveChangeFadeDuration = 0.35f;

    [Tooltip("Thời gian fade mượt khi ẩn/hiện thanh HUD giữa FreeRoam và Cutscene.")]
    [Min(0.05f)]
    [SerializeField] private float visibilityFadeDuration = 0.2f;

    /// <summary>Chuỗi mục tiêu hiện tại đang hiển thị (rỗng nếu đã hoàn thành).</summary>
    public string CurrentObjective => _currentObjective;

    private string _currentObjective = string.Empty;
    private bool _isHudVisible;
    private Coroutine _fadeCoroutine;

    // Cache tham chiếu các Manager đã đăng ký sự kiện để hủy sạch trong OnDisable/OnDestroy
    private GameStateManager _subscribedGameState;
    private InventoryManager _subscribedInventory;
    private RoomTransitionManager _subscribedRoomTransition;
    private DialogueManager _subscribedDialogue;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("[CurrentObjectiveUIController] Phát hiện bản sao trùng lặp trong Scene, tự động hủy bản thừa.");
            Destroy(gameObject);
            return;
        }

        Instance = this;

        if (hudObjectiveRoot != null && hudObjectiveCanvasGroup == null)
        {
            hudObjectiveCanvasGroup = hudObjectiveRoot.GetComponent<CanvasGroup>();
        }
    }

    private void OnEnable()
    {
        SubscribeAllEvents();
        RefreshObjective(animateOnChange: false);
    }

    private void Start()
    {
        // Đăng ký dự phòng đề phòng Script Execution Order và đồng bộ ngay trạng thái ban đầu / Load Save
        SubscribeAllEvents();
        RefreshObjective(animateOnChange: false);
    }

    private void OnDisable()
    {
        StopFadeCoroutine();
        UnsubscribeAllEvents();
    }

    private void OnDestroy()
    {
        StopFadeCoroutine();
        UnsubscribeAllEvents();
        if (Instance == this)
        {
            Instance = null;
        }
    }

    // ================= CẬP NHẬT MỤC TIÊU HƯỚNG SỰ KIỆN =================

    /// <summary>
    /// Phân giải lại mục tiêu hiện tại từ GameStateManager và cập nhật đồng thời thanh HUD lẫn PauseCanvas.
    /// </summary>
    public void RefreshObjective(bool animateOnChange = true)
    {
        string resolved = Chapter1ObjectiveResolver.ResolveCurrentObjective(GameStateManager.Instance);
        bool objectiveChanged = !string.Equals(_currentObjective, resolved, System.StringComparison.Ordinal);
        _currentObjective = resolved;

        bool hasObjective = !string.IsNullOrEmpty(_currentObjective);

        // 1. Cập nhật chữ trên thanh HUD
        if (hudObjectiveText != null)
        {
            hudObjectiveText.text = hasObjective ? _currentObjective : string.Empty;
        }

        // 2. Cập nhật dòng mục tiêu trong PauseCanvas (luôn rõ ràng khi mở TẠM DỪNG, tự ẩn khi rỗng)
        if (pauseObjectiveText != null)
        {
            pauseObjectiveText.gameObject.SetActive(hasObjective);
            if (hasObjective)
            {
                pauseObjectiveText.text = PauseObjectivePrefix + _currentObjective;
            }
        }

        // 3. Cập nhật trạng thái hiển thị & hiệu ứng fade-in nhẹ khi chuyển sang mục tiêu mới
        UpdateHudVisibility(forceFadeIn: animateOnChange && objectiveChanged && hasObjective);
    }

    /// <summary>Đánh giá điều kiện ẩn/hiện thanh HUD (ẩn khi mở thoại, mini-game, cutscene, MainMenu hoặc mục tiêu rỗng).</summary>
    public void UpdateHudVisibility(bool forceFadeIn = false)
    {
        if (hudObjectiveRoot == null)
        {
            return;
        }

        bool shouldShow = ShouldShowHudObjective();

        if (hudObjectiveCanvasGroup == null)
        {
            if (hudObjectiveRoot.activeSelf != shouldShow)
            {
                hudObjectiveRoot.SetActive(shouldShow);
            }
            _isHudVisible = shouldShow;
            return;
        }

        if (!shouldShow)
        {
            if (_isHudVisible || hudObjectiveCanvasGroup.alpha > 0.001f)
            {
                _isHudVisible = false;
                StartAlphaFade(hudObjectiveCanvasGroup.alpha, 0f, visibilityFadeDuration, deactivateOnZero: true);
            }
            else if (hudObjectiveRoot.activeSelf)
            {
                hudObjectiveRoot.SetActive(false);
            }
            return;
        }

        if (!hudObjectiveRoot.activeSelf)
        {
            hudObjectiveRoot.SetActive(true);
        }

        if (forceFadeIn)
        {
            // Chạy fade-in nhẹ từ 0 -> 1 trong ~0.35s để người chơi chú ý bước mục tiêu mới
            _isHudVisible = true;
            hudObjectiveCanvasGroup.alpha = 0f;
            StartAlphaFade(0f, 1f, objectiveChangeFadeDuration, deactivateOnZero: false);
            return;
        }

        if (!_isHudVisible || hudObjectiveCanvasGroup.alpha < 0.999f)
        {
            _isHudVisible = true;
            StartAlphaFade(hudObjectiveCanvasGroup.alpha, 1f, visibilityFadeDuration, deactivateOnZero: false);
        }
    }

    private bool ShouldShowHudObjective()
    {
        if (string.IsNullOrEmpty(_currentObjective))
        {
            return false;
        }

        // Không hiển thị ở Scene MainMenu
        if (string.Equals(SceneManager.GetActiveScene().name, MainMenuSceneName, System.StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        // Ẩn khi đang trong Cutscene / Hội thoại
        if (GameStateManager.Instance != null && GameStateManager.Instance.CurrentState != GameState.FreeRoam)
        {
            return false;
        }

        if (DialogueManager.Instance != null && DialogueManager.Instance.IsDialogueActive)
        {
            return false;
        }

        if (StoryCardUIController.Instance != null && StoryCardUIController.Instance.IsShowing)
        {
            return false;
        }

        if (VideoCutsceneController.Instance != null && VideoCutsceneController.Instance.IsPlaying)
        {
            return false;
        }

        if (CutsceneVideoManager.Instance != null && CutsceneVideoManager.Instance.IsPlaying)
        {
            return false;
        }

        if (NewGameControlsOverlay.IsAnyOpen)
        {
            return false;
        }

        if (RoomTransitionManager.Instance != null
            && (RoomTransitionManager.Instance.IsTransitioning || RoomTransitionManager.Instance.IsScreenBlack))
        {
            return false;
        }

        // Ẩn khi đang ở các phòng ngoại cảnh thuần Visual Novel (hideCharacterInRoom == true)
        if (RoomTransitionManager.Instance != null
            && RoomTransitionManager.Instance.CurrentRoom != null
            && RoomTransitionManager.Instance.CurrentRoom.hideCharacterInRoom)
        {
            return false;
        }

        // Ẩn khi bất kỳ Mini-game / Popup nào đang mở
        if ((FuseBoxUIController.Instance != null && FuseBoxUIController.Instance.IsOpen)
            || (MedicineCabinetUIController.Instance != null && MedicineCabinetUIController.Instance.IsOpen)
            || (LightboxClueUIController.Instance != null && LightboxClueUIController.Instance.IsOpen)
            || (KeypadUIController.Instance != null && KeypadUIController.Instance.IsOpen)
            || (InventoryUIController.Instance != null && InventoryUIController.Instance.IsPopupOpen))
        {
            return false;
        }

        return true;
    }

    // ================= FADE ZERO-GC (TIME.UNSCALEDDELTATIME) =================

    private void StartAlphaFade(float fromAlpha, float toAlpha, float duration, bool deactivateOnZero)
    {
        StopFadeCoroutine();

        if (!isActiveAndEnabled || duration <= 0.001f)
        {
            if (hudObjectiveCanvasGroup != null)
            {
                hudObjectiveCanvasGroup.alpha = toAlpha;
            }
            if (deactivateOnZero && toAlpha <= 0.001f && hudObjectiveRoot != null)
            {
                hudObjectiveRoot.SetActive(false);
            }
            return;
        }

        _fadeCoroutine = StartCoroutine(FadeCanvasGroupRoutine(fromAlpha, toAlpha, duration, deactivateOnZero));
    }

    private IEnumerator FadeCanvasGroupRoutine(float fromAlpha, float toAlpha, float duration, bool deactivateOnZero)
    {
        float elapsed = 0f;
        try
        {
            if (hudObjectiveCanvasGroup != null)
            {
                hudObjectiveCanvasGroup.alpha = fromAlpha;
            }

            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                if (hudObjectiveCanvasGroup != null)
                {
                    hudObjectiveCanvasGroup.alpha = Mathf.Lerp(fromAlpha, toAlpha, t);
                }
                yield return null;
            }

            if (hudObjectiveCanvasGroup != null)
            {
                hudObjectiveCanvasGroup.alpha = toAlpha;
            }

            if (deactivateOnZero && toAlpha <= 0.001f && hudObjectiveRoot != null)
            {
                hudObjectiveRoot.SetActive(false);
            }
        }
        finally
        {
            _fadeCoroutine = null;
        }
    }

    private void StopFadeCoroutine()
    {
        if (_fadeCoroutine != null)
        {
            StopCoroutine(_fadeCoroutine);
            _fadeCoroutine = null;
        }
    }

    // ================= ĐĂNG KÝ & HỦY ĐĂNG KÝ SỰ KIỆN SẠCH =================

    private void SubscribeAllEvents()
    {
        GameStateManager gsm = GameStateManager.Instance;
        if (gsm != null && _subscribedGameState != gsm)
        {
            UnsubscribeGameState();
            _subscribedGameState = gsm;
            _subscribedGameState.OnBoolPuzzleStateChanged += HandleBoolFlagChanged;
            _subscribedGameState.OnPuzzleStateTriggered += HandleFlagTriggered;
            _subscribedGameState.OnPuzzleStateChanged += HandleStageChanged;
            _subscribedGameState.OnSaveLoaded += HandleSaveLoaded;
            _subscribedGameState.OnGameStateChanged += HandleGameStateChanged;
        }

        InventoryManager inv = InventoryManager.Instance;
        if (inv != null && _subscribedInventory != inv)
        {
            UnsubscribeInventory();
            _subscribedInventory = inv;
            _subscribedInventory.OnInventoryChanged += HandleInventoryChanged;
        }

        RoomTransitionManager rtm = RoomTransitionManager.Instance;
        if (rtm != null && _subscribedRoomTransition != rtm)
        {
            UnsubscribeRoomTransition();
            _subscribedRoomTransition = rtm;
            _subscribedRoomTransition.OnRoomChanged += HandleRoomChanged;
        }

        DialogueManager dm = DialogueManager.Instance;
        if (dm != null && _subscribedDialogue != dm)
        {
            UnsubscribeDialogue();
            _subscribedDialogue = dm;
            _subscribedDialogue.OnDialogueSequenceEnded += HandleDialogueEnded;
        }
    }

    private void UnsubscribeAllEvents()
    {
        UnsubscribeGameState();
        UnsubscribeInventory();
        UnsubscribeRoomTransition();
        UnsubscribeDialogue();
    }

    private void UnsubscribeGameState()
    {
        if (_subscribedGameState != null)
        {
            _subscribedGameState.OnBoolPuzzleStateChanged -= HandleBoolFlagChanged;
            _subscribedGameState.OnPuzzleStateTriggered -= HandleFlagTriggered;
            _subscribedGameState.OnPuzzleStateChanged -= HandleStageChanged;
            _subscribedGameState.OnSaveLoaded -= HandleSaveLoaded;
            _subscribedGameState.OnGameStateChanged -= HandleGameStateChanged;
            _subscribedGameState = null;
        }
    }

    private void UnsubscribeInventory()
    {
        if (_subscribedInventory != null)
        {
            _subscribedInventory.OnInventoryChanged -= HandleInventoryChanged;
            _subscribedInventory = null;
        }
    }

    private void UnsubscribeRoomTransition()
    {
        if (_subscribedRoomTransition != null)
        {
            _subscribedRoomTransition.OnRoomChanged -= HandleRoomChanged;
            _subscribedRoomTransition = null;
        }
    }

    private void UnsubscribeDialogue()
    {
        if (_subscribedDialogue != null)
        {
            _subscribedDialogue.OnDialogueSequenceEnded -= HandleDialogueEnded;
            _subscribedDialogue = null;
        }
    }

    private void HandleBoolFlagChanged(string puzzleId, bool state) => RefreshObjective(animateOnChange: true);
    private void HandleFlagTriggered(string flagName) => RefreshObjective(animateOnChange: true);
    private void HandleStageChanged(string puzzleId, string newStage) => RefreshObjective(animateOnChange: true);
    private void HandleSaveLoaded() => RefreshObjective(animateOnChange: false);
    private void HandleInventoryChanged() => RefreshObjective(animateOnChange: true);
    private void HandleGameStateChanged(GameState newState) => UpdateHudVisibility(forceFadeIn: false);
    private void HandleRoomChanged(string roomId, string spawnId) => RefreshObjective(animateOnChange: false);
    private void HandleDialogueEnded(string finishedDialogueId) => RefreshObjective(animateOnChange: true);
}
