using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Điều khiển Mini-game Căn khớp Hộp đèn soi phim (LightboxClueCanvas) theo chuẩn uGUI + TextMeshPro.
/// - Hoàn toàn hướng sự kiện (onValueChanged) không dùng Update() để kéo phim, tối ưu 0-GC.
/// - Tọa độ Slider X [-140..140] &amp; Y [-90..90] ánh xạ trực tiếp sang anchoredPosition của overlayFilmRect
///   bên trong LightboxViewport (520x360 có RectMask2D), đảm bảo độc lập độ phân giải trên PC &amp; Mobile.
/// - Phát sự kiện OnClueSolved để Bước 2 nối thẳng vào GameStateManager / Chapter1Director.
/// </summary>
public class LightboxClueUIController : MonoBehaviour
{
    private const string PromptStatusMessage = "Kéo 2 thanh chỉnh để căn trùng hai dấu (+) trên tấm phim.";
    private const string SolvedStatusMessage = "Đã khớp phim: Thuốc hạ sốt nằm ở ngăn DƯỚI - TRÁI (500mg).";
    private const float MinInitialOffsetDistance = 70f;

    // Singleton gọn nhẹ theo vòng đời Scene hiện tại (KHÔNG dùng DontDestroyOnLoad)
    public static LightboxClueUIController Instance { get; private set; }

    /// <summary>Trạng thái bảng Hộp đèn soi phim hiện đang mở hay đóng.</summary>
    public bool IsOpen { get; private set; }

    /// <summary>Trạng thái người chơi đã căn khớp tấm phim thành công hay chưa.</summary>
    public bool IsSolved { get; private set; }

    /// <summary>Frame gần nhất bảng vừa đóng (giúp PauseMenuController chống mở Pause cùng frame bấm ESC).</summary>
    public int LastClosedFrame { get; private set; } = -1;

    /// <summary>Sự kiện phát ngay khi người chơi căn khớp thành công 2 dấu (+) trên tấm phim.</summary>
    public event Action OnClueSolved;

    [Header("Thành phần hiển thị uGUI & TextMeshPro")]
    [Tooltip("Container gốc của bảng Hộp đèn soi phim (ẩn mặc định khi chưa mở).")]
    [SerializeField] private GameObject panelRoot;

    [Tooltip("CanvasGroup tùy chọn trên panelRoot (hỗ trợ kiểm soát alpha/raycast sạch).")]
    [SerializeField] private CanvasGroup panelCanvasGroup;

    [Tooltip("RectTransform của tấm phim trượt (OverlayFilmLayer) bên trong LightboxViewport 520x360.")]
    [SerializeField] private RectTransform overlayFilmRect;

    [Tooltip("Dòng thông báo hướng dẫn & kết quả soi phim.")]
    [SerializeField] private TMP_Text statusText;

    [Header("Thanh chỉnh tọa độ & Điểm căn khớp")]
    [Tooltip("Thanh trượt chỉnh trục ngang X (phạm vi chuẩn -140..140).")]
    [SerializeField] private Slider sliderX;

    [Tooltip("Thanh trượt chỉnh trục dọc Y (phạm vi chuẩn -90..90).")]
    [SerializeField] private Slider sliderY;

    [Tooltip("Mảng các nét Graphic của 2 dấu (+) trên tấm phim để đổi màu khi căn khớp.")]
    [SerializeField] private Graphic[] registrationCrosshairs;

    [Tooltip("Khung khoanh đỏ 'HẠ SỐT 500mg' đặt khớp lên ô Dưới-Trái khi tấm phim về (0, 0).")]
    [SerializeField] private GameObject targetHighlightFrame;

    [Header("Nút điều khiển")]
    [Tooltip("Nút Đóng bảng Hộp đèn soi phim.")]
    [SerializeField] private Button closeButton;

    [Tooltip("Tùy chọn: nút nền tối phía sau để bấm ra ngoài là đóng nhanh.")]
    [SerializeField] private Button backdropCloseButton;

    [Header("Thông số căn khớp & Bảng màu Detention")]
    [Tooltip("Ngưỡng sai số (pixel UI) để tự hút tấm phim về tâm (0, 0) khi đủ gần (mặc định 14f).")]
    [Min(2f)]
    [SerializeField] private float snapTolerance = 14f;

    [Tooltip("Độ lệch ban đầu của tấm phim khi chưa giải (cách tâm tối thiểu 70f, mặc định (-95, 65)).")]
    [SerializeField] private Vector2 initialOffset = new Vector2(-95f, 65f);

    [Tooltip("Màu dấu (+) trên phim khi chưa căn khớp (đỏ trầm #A83232).")]
    [SerializeField] private Color unalignedCrosshairColor = new Color(0.65882355f, 0.19607843f, 0.19607843f, 0.95f);

    [Tooltip("Màu dấu (+) trên phim khi đã căn khớp (hổ phách sáng #C2934B).")]
    [SerializeField] private Color alignedCrosshairColor = new Color(0.7607843f, 0.5764706f, 0.29411766f, 1f);

    [Tooltip("Màu chữ trạng thái mặc định (#EAE0CC).")]
    [SerializeField] private Color normalStatusColor = new Color(0.91764706f, 0.8784314f, 0.8f, 1f);

    [Tooltip("Màu chữ trạng thái khi đã khớp phim (#C2934B).")]
    [SerializeField] private Color solvedStatusColor = new Color(0.7607843f, 0.5764706f, 0.29411766f, 1f);

    private bool _areListenersRegistered;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("[LightboxClueUIController] Phát hiện LightboxClueUIController trùng lặp trong Scene, tự động hủy bản thừa.");
            Destroy(gameObject);
            return;
        }

        Instance = this;
        RegisterUIListeners();

        IsOpen = false;
        ApplyPanelVisibility(false);
    }

    private void OnDisable()
    {
        IsOpen = false;
        ApplyPanelVisibility(false);
    }

    private void OnDestroy()
    {
        UnregisterUIListeners();
        OnClueSolved = null;

        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void Update()
    {
        // Không xử lý kéo phim trong Update(); chỉ kiểm tra phím ESC để đóng bảng an toàn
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

    // ================= API CÔNG KHAI (OPEN / CLOSE) =================

    /// <summary>
    /// Mở bảng Hộp đèn soi phim. Nếu alreadySolved == true sẽ khóa 2 thanh trượt ở tâm (0, 0)
    /// và hiển thị ngay kết quả vị trí thuốc hạ sốt để người chơi xem lại.
    /// </summary>
    public bool Open(bool alreadySolved = false)
    {
        if (IsOpen)
        {
            return false;
        }

        if (RoomTransitionManager.Instance != null && RoomTransitionManager.Instance.IsTransitioning) return false;
        if (PauseMenuController.Instance != null && PauseMenuController.Instance.IsPaused) return false;
        if (StoryCardUIController.Instance != null && StoryCardUIController.Instance.IsShowing) return false;
        if (DialogueManager.Instance != null && DialogueManager.Instance.IsDialogueActive) return false;

        IsSolved = alreadySolved;

        if (alreadySolved)
        {
            ApplyAlignedSolvedVisuals();
        }
        else
        {
            ApplyUnalignedStartVisuals();
        }

        ApplyPanelVisibility(true);
        IsOpen = true;
        return true;
    }

    /// <summary>Đóng bảng Hộp đèn soi phim, ghi nhận LastClosedFrame và mở khóa di chuyển MainCharacter.</summary>
    public void Close()
    {
        if (!IsOpen)
        {
            return;
        }

        IsOpen = false;
        LastClosedFrame = Time.frameCount;
        ApplyPanelVisibility(false);
    }

    // ================= XỬ LÝ SỰ KIỆN KÉO SLIDER (0-GC, EVENT-DRIVEN) =================

    private void HandleSliderValueChanged(float _)
    {
        if (!IsOpen || IsSolved || overlayFilmRect == null || sliderX == null || sliderY == null)
        {
            return;
        }

        Vector2 currentPos = new Vector2(sliderX.value, sliderY.value);
        overlayFilmRect.anchoredPosition = currentPos;

        // So sánh bình phương độ dài (SqrMagnitude) để tránh phép căn bậc hai mỗi lần kéo
        float sqrThreshold = snapTolerance * snapTolerance;
        if (Vector2.SqrMagnitude(currentPos) <= sqrThreshold)
        {
            CompleteAlignmentSnap();
        }
    }

    private void CompleteAlignmentSnap()
    {
        IsSolved = true;

        ApplyAlignedSolvedVisuals();

        // Lưu dự phòng cờ Ch1_FoundMedicineClue nếu Scene không có Chapter1Director lắng nghe OnClueSolved
        if (Chapter1Director.Instance == null && GameStateManager.Instance != null)
        {
            GameStateManager.Instance.SetPuzzleState(Chapter1Director.FlagFoundMedicineClue, true);
            GameStateManager.Instance.SaveGameProgress();
        }

        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.PlaySFX(AudioKeys.SFX_Keypad_Success);
        }

        OnClueSolved?.Invoke();
    }

    private void ApplyUnalignedStartVisuals()
    {
        Vector2 startOffset = ResolveSafeInitialOffset();

        if (overlayFilmRect != null)
        {
            overlayFilmRect.anchoredPosition = startOffset;
        }

        if (sliderX != null) sliderX.SetValueWithoutNotify(startOffset.x);
        if (sliderY != null) sliderY.SetValueWithoutNotify(startOffset.y);
        SetSlidersInteractable(true);

        SetCrosshairsColor(unalignedCrosshairColor);
        SetGameObjectActiveSafe(targetHighlightFrame, false);

        if (statusText != null)
        {
            statusText.text = PromptStatusMessage;
            statusText.color = normalStatusColor;
        }
    }

    private void ApplyAlignedSolvedVisuals()
    {
        if (overlayFilmRect != null)
        {
            overlayFilmRect.anchoredPosition = Vector2.zero;
        }

        if (sliderX != null) sliderX.SetValueWithoutNotify(0f);
        if (sliderY != null) sliderY.SetValueWithoutNotify(0f);
        SetSlidersInteractable(false);

        SetCrosshairsColor(alignedCrosshairColor);
        SetGameObjectActiveSafe(targetHighlightFrame, true);

        if (statusText != null)
        {
            statusText.text = SolvedStatusMessage;
            statusText.color = solvedStatusColor;
        }
    }

    private Vector2 ResolveSafeInitialOffset()
    {
        float minSqr = MinInitialOffsetDistance * MinInitialOffsetDistance;
        Vector2 candidate = initialOffset.sqrMagnitude >= minSqr ? initialOffset : new Vector2(-95f, 65f);

        // Kẹp gọn trong biên thực tế của sliderX và sliderY
        if (sliderX != null) candidate.x = Mathf.Clamp(candidate.x, sliderX.minValue, sliderX.maxValue);
        if (sliderY != null) candidate.y = Mathf.Clamp(candidate.y, sliderY.minValue, sliderY.maxValue);
        return candidate;
    }

    private void SetSlidersInteractable(bool interactable)
    {
        if (sliderX != null) sliderX.interactable = interactable;
        if (sliderY != null) sliderY.interactable = interactable;
    }

    private void SetCrosshairsColor(Color targetColor)
    {
        if (registrationCrosshairs == null) return;

        for (int i = 0; i < registrationCrosshairs.Length; i++)
        {
            if (registrationCrosshairs[i] != null)
            {
                registrationCrosshairs[i].color = targetColor;
            }
        }
    }

    private void ApplyPanelVisibility(bool visible)
    {
        SetGameObjectActiveSafe(panelRoot, visible);

        if (panelCanvasGroup != null)
        {
            panelCanvasGroup.alpha = visible ? 1f : 0f;
            panelCanvasGroup.interactable = visible;
            panelCanvasGroup.blocksRaycasts = visible;
        }
    }

    // ================= ĐĂNG KÝ / HỦY LISTENER CHỐNG MEMORY LEAK =================

    private void RegisterUIListeners()
    {
        if (_areListenersRegistered) return;

        if (sliderX != null) sliderX.onValueChanged.AddListener(HandleSliderValueChanged);
        if (sliderY != null) sliderY.onValueChanged.AddListener(HandleSliderValueChanged);
        if (closeButton != null) closeButton.onClick.AddListener(HandleCloseClicked);
        if (backdropCloseButton != null) backdropCloseButton.onClick.AddListener(HandleCloseClicked);

        _areListenersRegistered = true;
    }

    private void UnregisterUIListeners()
    {
        if (!_areListenersRegistered) return;

        if (sliderX != null) sliderX.onValueChanged.RemoveListener(HandleSliderValueChanged);
        if (sliderY != null) sliderY.onValueChanged.RemoveListener(HandleSliderValueChanged);
        if (closeButton != null) closeButton.onClick.RemoveListener(HandleCloseClicked);
        if (backdropCloseButton != null) backdropCloseButton.onClick.RemoveListener(HandleCloseClicked);

        _areListenersRegistered = false;
    }

    private void HandleCloseClicked()
    {
        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.PlayUISfx(AudioKeys.SFX_UI_Click);
        }

        Close();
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
