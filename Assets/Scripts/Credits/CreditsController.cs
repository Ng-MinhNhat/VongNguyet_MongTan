using System;
using System.Collections;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Điều khiển toàn bộ luồng After-Credit (2 pha: Cuộn Credit -> Màn hình Thông điệp cuối -> Quay về MainMenu).
/// - Đọc 1 tệp JSON duy nhất từ CreditsContext.JsonResourcePath và dựng chuỗi Rich Text 1 lần duy nhất bằng StringBuilder trong Start().
/// - Cuộn dọc theo trục Y bằng RectTransform.anchoredPosition đã cache sẵn (tuyệt đối không gọi GetComponent()/Find() trong Update()).
/// - Tự tính mốc kết thúc cuộn động theo chiều cao thực tế khối chữ + chiều cao Viewport cho mọi tỷ lệ màn hình PC & Mobile.
/// - Tích hợp sạch với AudioManager (fade-out nhạc cũ trước khi phát nhạc Credit, có fallbackCreditsBgm dự phòng).
/// </summary>
public class CreditsController : MonoBehaviour
{
    private enum CreditsPhase
    {
        Rolling,
        FinalMessage,
        Exiting
    }

    // Bảng mã màu chuẩn Detention Theme (UITheme_Detention.asset) dùng cho Rich Text 0-GC
    private const string AccentHex = "#C2934B";
    private const string HighlightGoldHex = "#E4B25A";
    private const string PrimaryTextHex = "#EAE0CC";
    private const string MutedGoldHex = "#D4B982";

    [Header("Pha 1: Khối Credit Cuộn (uGUI + TextMeshPro)")]
    [Tooltip("RectTransform vùng hiển thị (Viewport) chứa khối Credit cuộn để tính chiều cao động theo tỷ lệ màn hình.")]
    [SerializeField] private RectTransform creditsViewportRect;

    [Tooltip("CanvasGroup của vùng Credit cuộn để ẩn mượt khi chuyển sang Pha 2.")]
    [SerializeField] private CanvasGroup creditsViewportCanvasGroup;

    [Tooltip("RectTransform của đối tượng chứa TMP_Text cuộn dọc (anchor Y = 0.5, pivot Y = 1.0).")]
    [SerializeField] private RectTransform creditsContentRect;

    [Tooltip("TextMeshProUGUI hiển thị toàn bộ danh sách Credit dựng từ JSON.")]
    [SerializeField] private TMP_Text creditsText;

    [Header("Pha 1: Nút Bỏ qua (Skip)")]
    [Tooltip("Nút Skip ở góc dưới bên phải.")]
    [SerializeField] private UnityEngine.UI.Button skipButton;

    [Tooltip("CanvasGroup điều khiển ẩn/hiện và khóa tương tác nút Skip trong skipUnlockDelay giây đầu.")]
    [SerializeField] private CanvasGroup skipCanvasGroup;

    [Tooltip("Thanh tiến trình nhỏ bên trong nút Skip (pivot X = 0) biểu diễn thời gian nhấn giữ Space/Escape.")]
    [SerializeField] private RectTransform skipHoldProgressRect;

    [Header("Pha 2: Màn hình Thông điệp cuối")]
    [Tooltip("CanvasGroup của Panel Thông điệp cuối ở giữa màn hình (mặc định alpha = 0).")]
    [SerializeField] private CanvasGroup finalMessageCanvasGroup;

    [Tooltip("TextMeshProUGUI hiển thị badEndingMessage hoặc trueEndingMessage.")]
    [SerializeField] private TMP_Text finalMessageText;

    [Tooltip("CanvasGroup của dòng gợi ý nhỏ phía dưới ('Nhấn bất kỳ để quay về Màn hình chính').")]
    [SerializeField] private CanvasGroup continueHintCanvasGroup;

    [Tooltip("TextMeshProUGUI hiển thị dòng gợi ý chuyển cảnh ở Pha 2.")]
    [SerializeField] private TMP_Text continueHintText;

    [Header("Lớp phủ chuyển cảnh (Fade Overlay)")]
    [Tooltip("CanvasGroup lớp phủ đen toàn màn hình đặt trên cùng để Fade In khi vào Scene và Fade Out khi rời Scene.")]
    [SerializeField] private CanvasGroup fadeOverlayCanvasGroup;

    [Header("Âm thanh Credit & Dự phòng")]
    [Tooltip("Clip nhạc nền dự phòng dùng khi AudioManager không có key tương ứng hoặc khi chạy thử trực tiếp CreditsScene.")]
    [SerializeField] private AudioClip fallbackCreditsBgm;

    [Tooltip("AudioSource cục bộ dự phòng khi test trực tiếp CreditsScene không có AudioManager (tự cache trong Awake).")]
    [SerializeField] private AudioSource fallbackBgmSource;

    [Tooltip("Âm lượng mặc định khi phát fallbackCreditsBgm (0..1).")]
    [SerializeField, Range(0f, 1f)] private float fallbackBgmVolume = 0.72f;

    [Header("Thông số thời lượng & tương tác (Giây thực tế unscaled)")]
    [Tooltip("Thời gian nhấn giữ Space hoặc Escape để bỏ qua Pha 1 (mặc định 1.2 giây).")]
    [SerializeField] private float skipHoldDuration = 1.2f;

    [Tooltip("Thời gian hiển thị tối thiểu của Thông điệp cuối trước khi cho phép nhấn/bấm để chuyển cảnh ngay (mặc định 1.5 giây).")]
    [SerializeField] private float finalMessageMinDisplayDuration = 1.5f;

    [Tooltip("Thời gian Fade In mở đầu khi vào CreditsScene.")]
    [SerializeField] private float sceneFadeInDuration = 0.65f;

    [Tooltip("Thời gian Fade In nút Skip sau skipUnlockDelay.")]
    [SerializeField] private float skipFadeInDuration = 0.45f;

    [Tooltip("Thời gian Fade Out khối cuộn chữ khi chuyển từ Pha 1 sang Pha 2.")]
    [SerializeField] private float phase1FadeOutDuration = 0.35f;

    [Tooltip("Thời gian Fade In màn hình Thông điệp cuối ở Pha 2.")]
    [SerializeField] private float finalMessageFadeInDuration = 0.75f;

    [Tooltip("Thời gian Fade In dòng gợi ý ở Pha 2 sau khi mở khóa bấm phím.")]
    [SerializeField] private float continueHintFadeInDuration = 0.35f;

    [Tooltip("Thời gian Fade Out nhạc cũ trước khi bắt đầu phát nhạc Credit.")]
    [SerializeField] private float bgmFadeOutBeforeCredits = 0.45f;

    [Tooltip("Thời gian Fade In nhạc nền Credit.")]
    [SerializeField] private float bgmFadeInDuration = 1.1f;

    [Tooltip("Thời gian Fade Out màn hình và âm thanh khi rời Pha 2 về MainMenu.")]
    [SerializeField] private float exitFadeDuration = 0.85f;

    [Tooltip("Khoảng đệm dưới mép màn hình trước khi dòng đầu tiên xuất hiện (canvas units).")]
    [SerializeField] private float scrollStartBottomPadding = 48f;

    [Tooltip("Khoảng đệm trên mép màn hình sau khi dòng cuối cùng rời khỏi khung hình (canvas units).")]
    [SerializeField] private float scrollEndTopPadding = 72f;

    // Dữ liệu cấu hình đã nạp 1 lần từ JSON
    private float _scrollSpeed = 85f;
    private float _skipUnlockDelay = 3f;
    private float _finalMessageDuration = 5f;

    // Cache tọa độ cuộn & kích thước động (0-GC trong Update)
    private Vector2 _scrollPosition;
    private float _cachedContentHeight;
    private float _cachedViewportHeight;
    private float _scrollEndY;

    // Trạng thái máy trạng thái 2 pha & chống spam chuyển cảnh
    private CreditsPhase _currentPhase = CreditsPhase.Rolling;
    private bool isTransitioning;
    private bool _isSkipUnlocked;
    private bool _isPhase2MessageVisible;
    private bool _isPhase2HintShown;
    private float _phase1Elapsed;
    private float _skipHoldTimer;
    private float _phase2VisibleTimer;

    // Quản lý Coroutine an toàn
    private Coroutine _sceneFadeInCoroutine;
    private Coroutine _skipFadeInCoroutine;
    private Coroutine _phase2TransitionCoroutine;
    private Coroutine _hintFadeInCoroutine;
    private Coroutine _audioStartCoroutine;
    private Coroutine _exitCoroutine;

    private bool _isSkipListenerRegistered;

    private void Awake()
    {
        Time.timeScale = 1f;

        // Cache mọi RectTransform / AudioSource 1 lần duy nhất trong Awake()
        if (creditsContentRect == null && creditsText != null)
        {
            creditsContentRect = creditsText.rectTransform;
        }

        if (creditsViewportRect == null && creditsContentRect != null)
        {
            creditsViewportRect = creditsContentRect.parent as RectTransform;
        }

        if (creditsViewportCanvasGroup == null && creditsViewportRect != null)
        {
            creditsViewportCanvasGroup = creditsViewportRect.GetComponent<CanvasGroup>();
        }

        if (skipCanvasGroup == null && skipButton != null)
        {
            skipCanvasGroup = skipButton.GetComponent<CanvasGroup>();
        }

        if (fallbackBgmSource == null)
        {
            fallbackBgmSource = GetComponent<AudioSource>();
        }

        // Khởi tạo trạng thái UI ban đầu sạch sẽ (màn phủ đen alpha = 1, nút Skip và Pha 2 đều ẩn & khóa)
        SetCanvasGroupState(fadeOverlayCanvasGroup, alpha: 1f, interactable: false, blocksRaycasts: true);
        SetCanvasGroupState(creditsViewportCanvasGroup, alpha: 1f, interactable: false, blocksRaycasts: false);
        SetCanvasGroupState(skipCanvasGroup, alpha: 0f, interactable: false, blocksRaycasts: false);
        SetCanvasGroupState(finalMessageCanvasGroup, alpha: 0f, interactable: false, blocksRaycasts: false);
        SetCanvasGroupState(continueHintCanvasGroup, alpha: 0f, interactable: false, blocksRaycasts: false);

        if (skipButton != null)
        {
            skipButton.interactable = false;
        }

        UpdateHoldProgressVisual(0f);
        RegisterSkipButtonListener();
    }

    private void Start()
    {
        Time.timeScale = 1f;
        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;

        // 1. Nạp dữ liệu JSON 1 lần duy nhất và áp thông số an toàn
        CreditsData data = LoadCreditsData();
        _scrollSpeed = data.scrollSpeed > 1f ? data.scrollSpeed : 85f;
        _skipUnlockDelay = Mathf.Max(0f, data.skipUnlockDelay);
        _finalMessageDuration = Mathf.Max(finalMessageMinDisplayDuration, data.finalMessageDuration > 0f ? data.finalMessageDuration : 5f);

        // 2. Dựng sẵn toàn bộ Rich Text cho Pha 1 & Pha 2 đúng 1 lần duy nhất bằng StringBuilder (0-GC khi chạy)
        if (creditsText != null)
        {
            creditsText.richText = true;
            creditsText.text = BuildCreditsRichText(data);
        }

        if (finalMessageText != null)
        {
            finalMessageText.richText = true;
            finalMessageText.text = BuildFinalMessageRichText(data, CreditsContext.IsTrueEnding);
        }

        if (continueHintText != null && string.IsNullOrWhiteSpace(continueHintText.text))
        {
            continueHintText.text = "Nhấn bất kỳ để quay về Màn hình chính";
        }

        // 3. Tính mốc bắt đầu và kết thúc cuộn động theo chiều cao thực tế khối text + Viewport
        InitializeDynamicScrollBounds();

        // 4. Mở khóa Skip ngay nếu skipUnlockDelay == 0, ngược lại chờ đúng skipUnlockDelay giây
        if (_skipUnlockDelay <= 0f)
        {
            UnlockSkipInteraction();
        }

        // 5. Fade-out nhạc nền cũ trước khi phát nhạc nền Credit (tích hợp AudioManager + fallbackCreditsBgm)
        _audioStartCoroutine = StartCoroutine(StartCreditsAudioRoutine());

        // 6. Làm sáng màn hình đen mượt khi bắt đầu cuộn Credit
        _sceneFadeInCoroutine = StartCoroutine(FadeInSceneRoutine());
    }

    private void Update()
    {
        if (isTransitioning || _currentPhase == CreditsPhase.Exiting)
        {
            return;
        }

        // Giới hạn dt tối đa 0.1s để tránh bước nhảy lớn ở frame đầu ngay sau khi nạp Scene
        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
        if (dt <= 0f)
        {
            return;
        }

        if (_currentPhase == CreditsPhase.Rolling)
        {
            UpdatePhase1Rolling(dt);
        }
        else if (_currentPhase == CreditsPhase.FinalMessage)
        {
            UpdatePhase2FinalMessage(dt);
        }
    }

    private void OnDisable()
    {
        StopAllManagedCoroutines();
    }

    private void OnDestroy()
    {
        StopAllManagedCoroutines();
        UnregisterSkipButtonListener();
    }

    // ================= PHA 1: CUỘN DANH SÁCH CREDIT & MỞ KHÓA SKIP =================

    private void UpdatePhase1Rolling(float dt)
    {
        _phase1Elapsed += dt;

        // Mở khóa nút Skip và fade-in sau skipUnlockDelay giây đầu
        if (!_isSkipUnlocked && _phase1Elapsed >= _skipUnlockDelay)
        {
            UnlockSkipInteraction();
        }

        // Tự cập nhật mốc kết thúc cuộn nếu người chơi kéo giãn cửa sổ PC giữa chừng (0-GC)
        if (creditsViewportRect != null)
        {
            float liveViewportHeight = creditsViewportRect.rect.height;
            if (liveViewportHeight > 1f && !Mathf.Approximately(liveViewportHeight, _cachedViewportHeight))
            {
                _cachedViewportHeight = liveViewportHeight;
                _scrollEndY = (_cachedViewportHeight * 0.5f) + _cachedContentHeight + scrollEndTopPadding;
            }
        }

        // Cuộn khối chữ dọc trục Y bằng RectTransform.anchoredPosition đã cache sẵn (0-GC)
        if (creditsContentRect != null)
        {
            _scrollPosition.y += _scrollSpeed * dt;
            creditsContentRect.anchoredPosition = _scrollPosition;

            if (_scrollPosition.y >= _scrollEndY)
            {
                EnterFinalMessagePhase();
                return;
            }
        }
        else
        {
            // Fallback an toàn nếu thiếu tham chiếu UI -> chuyển thẳng Pha 2 tránh treo Scene
            EnterFinalMessagePhase();
            return;
        }

        // Hỗ trợ nhấn giữ phím Space hoặc Escape 1.2 giây để bỏ qua Pha 1 (sau khi đã hết skipUnlockDelay)
        if (_isSkipUnlocked)
        {
            float requiredHold = Mathf.Max(0.1f, skipHoldDuration);
            if (IsSkipKeyHeld())
            {
                _skipHoldTimer += dt;
                float normalized = Mathf.Clamp01(_skipHoldTimer / requiredHold);
                UpdateHoldProgressVisual(normalized);

                if (_skipHoldTimer >= requiredHold)
                {
                    EnterFinalMessagePhase();
                }
            }
            else if (_skipHoldTimer > 0f)
            {
                _skipHoldTimer = 0f;
                UpdateHoldProgressVisual(0f);
            }
        }
    }

    private void UnlockSkipInteraction()
    {
        if (_isSkipUnlocked || _currentPhase != CreditsPhase.Rolling)
        {
            return;
        }

        _isSkipUnlocked = true;

        if (skipButton != null)
        {
            skipButton.interactable = true;
        }

        if (skipCanvasGroup != null)
        {
            skipCanvasGroup.interactable = true;
            skipCanvasGroup.blocksRaycasts = true;
            StopCoroutineSafe(ref _skipFadeInCoroutine);
            _skipFadeInCoroutine = StartCoroutine(FadeCanvasGroupRoutine(skipCanvasGroup, skipCanvasGroup.alpha, 1f, skipFadeInDuration));
        }
    }

    private void HandleSkipButtonClicked()
    {
        if (!_isSkipUnlocked || _currentPhase != CreditsPhase.Rolling || isTransitioning)
        {
            return;
        }

        // Bấm Skip ở Pha 1 tuyệt đối KHÔNG thoát ngay về MainMenu -> chuyển sang Pha 2 (Thông điệp cuối)
        EnterFinalMessagePhase();
    }

    // ================= CHUYỂN PHA 1 -> PHA 2 (THÔNG ĐIỆP CUỐI) =================

    private void EnterFinalMessagePhase()
    {
        if (_currentPhase != CreditsPhase.Rolling || isTransitioning)
        {
            return;
        }

        _currentPhase = CreditsPhase.FinalMessage;
        _isPhase2MessageVisible = false;
        _isPhase2HintShown = false;
        _phase2VisibleTimer = 0f;
        _skipHoldTimer = 0f;
        UpdateHoldProgressVisual(0f);

        // Khóa tương tác nút Skip ngay lập tức và xóa trạng thái đang chọn trên EventSystem để chống bấm đúp bằng Space
        if (skipButton != null)
        {
            skipButton.interactable = false;
        }

        if (skipCanvasGroup != null)
        {
            skipCanvasGroup.interactable = false;
            skipCanvasGroup.blocksRaycasts = false;
        }

        if (EventSystem.current != null)
        {
            EventSystem.current.SetSelectedGameObject(null);
        }

        StopCoroutineSafe(ref _skipFadeInCoroutine);
        StopCoroutineSafe(ref _phase2TransitionCoroutine);
        _phase2TransitionCoroutine = StartCoroutine(TransitionToFinalMessageRoutine());
    }

    private IEnumerator TransitionToFinalMessageRoutine()
    {
        // 1. Ẩn mượt khối Credit cuộn và nút Skip cùng lúc (0-GC bằng Time.unscaledDeltaTime)
        float fadeOutDuration = Mathf.Max(0f, phase1FadeOutDuration);
        float startScrollAlpha = creditsViewportCanvasGroup != null ? creditsViewportCanvasGroup.alpha : 0f;
        float startSkipAlpha = skipCanvasGroup != null ? skipCanvasGroup.alpha : 0f;

        if (fadeOutDuration > 0f && (startScrollAlpha > 0f || startSkipAlpha > 0f))
        {
            float elapsed = 0f;
            while (elapsed < fadeOutDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / fadeOutDuration);
                if (creditsViewportCanvasGroup != null)
                {
                    creditsViewportCanvasGroup.alpha = Mathf.Lerp(startScrollAlpha, 0f, t);
                }

                if (skipCanvasGroup != null)
                {
                    skipCanvasGroup.alpha = Mathf.Lerp(startSkipAlpha, 0f, t);
                }

                yield return null;
            }
        }

        SetCanvasGroupState(creditsViewportCanvasGroup, alpha: 0f, interactable: false, blocksRaycasts: false);
        SetCanvasGroupState(skipCanvasGroup, alpha: 0f, interactable: false, blocksRaycasts: false);

        if (creditsContentRect != null)
        {
            creditsContentRect.gameObject.SetActive(false);
        }

        // 2. Fade-in màn hình Thông điệp cuối ở chính giữa màn hình
        if (finalMessageCanvasGroup != null)
        {
            if (!finalMessageCanvasGroup.gameObject.activeSelf)
            {
                finalMessageCanvasGroup.gameObject.SetActive(true);
            }

            finalMessageCanvasGroup.interactable = false;
            finalMessageCanvasGroup.blocksRaycasts = false;
            yield return FadeCanvasGroupRoutine(finalMessageCanvasGroup, 0f, 1f, finalMessageFadeInDuration);
        }

        _isPhase2MessageVisible = true;
        _phase2VisibleTimer = 0f;
        _phase2TransitionCoroutine = null;
    }

    // ================= PHA 2: HIỂN THỊ THÔNG ĐIỆP CUỐI & CHUYỂN CẢNH =================

    private void UpdatePhase2FinalMessage(float dt)
    {
        if (!_isPhase2MessageVisible)
        {
            return;
        }

        _phase2VisibleTimer += dt;

        // Sau khi thông điệp cuối hiện ra ít nhất 1.5 giây -> hiện gợi ý & cho phép bấm chuột / nhấn phím để chuyển cảnh ngay
        float minDelay = Mathf.Max(0f, finalMessageMinDisplayDuration);
        if (_phase2VisibleTimer >= minDelay)
        {
            if (!_isPhase2HintShown)
            {
                _isPhase2HintShown = true;
                if (continueHintCanvasGroup != null)
                {
                    StopCoroutineSafe(ref _hintFadeInCoroutine);
                    _hintFadeInCoroutine = StartCoroutine(FadeCanvasGroupRoutine(continueHintCanvasGroup, 0f, 1f, continueHintFadeInDuration));
                }
            }

            if (WasFinalContinueInputPressed())
            {
                BeginExitToReturnScene();
                return;
            }
        }

        // Tự động chuyển về MainMenu sau finalMessageDuration (mặc định 5 giây)
        if (_phase2VisibleTimer >= _finalMessageDuration)
        {
            BeginExitToReturnScene();
        }
    }

    private void BeginExitToReturnScene()
    {
        // Chặn spam chuyển cảnh bằng cờ isTransitioning
        if (isTransitioning)
        {
            return;
        }

        isTransitioning = true;
        _currentPhase = CreditsPhase.Exiting;

        StopCoroutineSafe(ref _audioStartCoroutine);
        StopCoroutineSafe(ref _sceneFadeInCoroutine);
        StopCoroutineSafe(ref _skipFadeInCoroutine);
        StopCoroutineSafe(ref _phase2TransitionCoroutine);
        StopCoroutineSafe(ref _hintFadeInCoroutine);

        _exitCoroutine = StartCoroutine(ExitCreditsRoutine());
    }

    private IEnumerator ExitCreditsRoutine()
    {
        float duration = Mathf.Max(0f, exitFadeDuration);

        // 1. Bắt đầu fade-out âm thanh qua AudioManager (nếu có)
        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.StopBGM(duration);
            AudioManager.Instance.StopAmbience(duration);
            AudioManager.Instance.StopAmbient(duration);
        }

        float fallbackStartVolume = (fallbackBgmSource != null && fallbackBgmSource.isPlaying)
            ? fallbackBgmSource.volume
            : 0f;

        // 2. Fade-out màn hình sang đen hoàn toàn đồng bộ cùng fade-out AudioSource dự phòng (0-GC)
        if (fadeOverlayCanvasGroup != null)
        {
            fadeOverlayCanvasGroup.blocksRaycasts = true;
            fadeOverlayCanvasGroup.interactable = false;
        }

        float startOverlayAlpha = fadeOverlayCanvasGroup != null ? fadeOverlayCanvasGroup.alpha : 0f;
        if (duration > 0f)
        {
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);

                if (fadeOverlayCanvasGroup != null)
                {
                    fadeOverlayCanvasGroup.alpha = Mathf.Lerp(startOverlayAlpha, 1f, t);
                }

                if (fallbackBgmSource != null && fallbackStartVolume > 0f)
                {
                    fallbackBgmSource.volume = Mathf.Lerp(fallbackStartVolume, 0f, t);
                }

                yield return null;
            }
        }

        if (fadeOverlayCanvasGroup != null)
        {
            fadeOverlayCanvasGroup.alpha = 1f;
        }

        if (fallbackBgmSource != null && fallbackBgmSource.isPlaying)
        {
            fallbackBgmSource.volume = 0f;
            fallbackBgmSource.Stop();
        }

        // 3. Xác định Scene đích từ CreditsContext (có fallback về MainMenu chống Softlock)
        string targetScene = ResolveValidReturnSceneName();
        CreditsContext.ResetToDefaults();
        Time.timeScale = 1f;

        if (string.IsNullOrEmpty(targetScene))
        {
            Debug.LogError(
                "[CreditsController] Không tìm thấy Scene đích hợp lệ trong Build Settings! " +
                "Hãy kiểm tra MainMenu.unity đã được đăng ký trong File -> Build Profiles / Build Settings.");
            yield break;
        }

        AsyncOperation loadOp = SceneManager.LoadSceneAsync(targetScene);
        if (loadOp == null)
        {
            Debug.LogError($"[CreditsController] LoadSceneAsync trả về null khi tải '{targetScene}'.");
            yield break;
        }

        while (!loadOp.isDone)
        {
            yield return null;
        }
    }

    // ================= TÍNH KÍCH THƯỚC CUỘN ĐỘNG & DỰNG RICH TEXT (1 LẦN TRONG START) =================

    private void InitializeDynamicScrollBounds()
    {
        if (creditsContentRect == null)
        {
            return;
        }

        // Ép cập nhật mesh TMP & Canvas để lấy chiều cao văn bản thực tế chính xác trên mọi tỷ lệ màn hình PC/Mobile
        if (creditsText != null)
        {
            creditsText.ForceMeshUpdate(true, true);
        }

        Canvas.ForceUpdateCanvases();

        float contentHeight = creditsContentRect.rect.height;
        if (creditsText != null)
        {
            Vector2 renderedSize = creditsText.GetRenderedValues(false);
            contentHeight = Mathf.Max(creditsText.preferredHeight, renderedSize.y);
            if (contentHeight < 1f)
            {
                contentHeight = 800f;
            }

            creditsContentRect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, contentHeight);
        }

        Canvas.ForceUpdateCanvases();

        float viewportHeight = (creditsViewportRect != null && creditsViewportRect.rect.height > 1f)
            ? creditsViewportRect.rect.height
            : 1080f;

        _cachedContentHeight = contentHeight;
        _cachedViewportHeight = viewportHeight;

        // Neo dọc ở giữa (anchor Y = 0.5) và pivot ở đỉnh trên (pivot Y = 1.0):
        // - Bắt đầu: đỉnh khối chữ nằm ngay dưới cạnh đáy Viewport (-viewportHeight * 0.5f - padding)
        // - Kết thúc: đáy khối chữ vượt hoàn toàn lên trên cạnh đỉnh Viewport (+viewportHeight * 0.5f + contentHeight + padding)
        float startY = -(viewportHeight * 0.5f) - scrollStartBottomPadding;
        _scrollEndY = (viewportHeight * 0.5f) + contentHeight + scrollEndTopPadding;

        _scrollPosition = new Vector2(0f, startY);
        creditsContentRect.anchoredPosition = _scrollPosition;
    }

    private CreditsData LoadCreditsData()
    {
        string resourcePath = string.IsNullOrWhiteSpace(CreditsContext.JsonResourcePath)
            ? CreditsContext.DefaultJsonResourcePath
            : CreditsContext.JsonResourcePath.Trim();

        TextAsset jsonAsset = Resources.Load<TextAsset>(resourcePath);
        if (jsonAsset == null && !string.Equals(resourcePath, CreditsContext.DefaultJsonResourcePath, StringComparison.Ordinal))
        {
            Debug.LogWarning($"[CreditsController] Không tìm thấy JSON tại Resources/{resourcePath}. Thử nạp mặc định '{CreditsContext.DefaultJsonResourcePath}'.");
            jsonAsset = Resources.Load<TextAsset>(CreditsContext.DefaultJsonResourcePath);
        }

        if (jsonAsset != null && !string.IsNullOrWhiteSpace(jsonAsset.text))
        {
            try
            {
                CreditsData parsed = JsonUtility.FromJson<CreditsData>(jsonAsset.text);
                if (parsed != null)
                {
                    return parsed;
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[CreditsController] Lỗi parse JSON Credit '{resourcePath}': {e.Message}");
            }
        }
        else
        {
            Debug.LogWarning($"[CreditsController] Không tìm thấy tệp Assets/Resources/{resourcePath}.json. Dùng dữ liệu dự phòng an toàn.");
        }

        return CreateFallbackCreditsData();
    }

    private static string BuildCreditsRichText(CreditsData data)
    {
        StringBuilder sb = new StringBuilder(1024);

        if (!string.IsNullOrWhiteSpace(data.gameTitle))
        {
            sb.Append("<size=150%><b><color=").Append(AccentHex).Append('>')
              .Append(data.gameTitle.Trim())
              .Append("</color></b></size>\n\n\n\n");
        }

        if (data.sections != null)
        {
            for (int i = 0; i < data.sections.Length; i++)
            {
                CreditsSection section = data.sections[i];
                if (section == null)
                {
                    continue;
                }

                if (!string.IsNullOrWhiteSpace(section.role))
                {
                    sb.Append("<size=76%><b><color=").Append(AccentHex).Append('>')
                      .Append(section.role.Trim())
                      .Append("</color></b></size>\n");
                }

                if (section.names != null)
                {
                    for (int j = 0; j < section.names.Length; j++)
                    {
                        string memberName = section.names[j];
                        if (string.IsNullOrWhiteSpace(memberName))
                        {
                            continue;
                        }

                        sb.Append("<color=").Append(PrimaryTextHex).Append('>')
                          .Append(memberName.Trim())
                          .Append("</color>\n");
                    }
                }

                if (i < data.sections.Length - 1)
                {
                    sb.Append("\n\n");
                }
            }
        }

        return sb.ToString();
    }

    private static string BuildFinalMessageRichText(CreditsData data, bool isTrueEnding)
    {
        string rawMessage = isTrueEnding ? data.trueEndingMessage : data.badEndingMessage;
        if (string.IsNullOrWhiteSpace(rawMessage))
        {
            rawMessage = isTrueEnding
                ? "Giấc mộng đã tàn, nhưng cơn ác mộng thực sự chỉ mới bắt đầu...\n\nHẸN GẶP LẠI Ở PHẦN TIẾP THEO:\nCHAPTER 2 — CÁI ÁC CỦA SỰ ĐỐ KỴ"
                : "Mọi chuyện dường như chưa thực sự khép lại...\nVẫn còn một sự thật khác đang bị che giấu trong bóng tối.\nHãy quay lại điểm rẽ nhánh để tìm ra Kết Thúc Thật Sự (True Ending).";
        }

        StringBuilder sb = new StringBuilder(rawMessage.Length + 160);

        if (!isTrueEnding)
        {
            sb.Append("<color=").Append(PrimaryTextHex).Append('>')
              .Append(rawMessage)
              .Append("</color>");
            return sb.ToString();
        }

        // True Ending: làm nổi bật phần tiêu đề Chapter 2 bằng màu hổ phách sáng & cỡ chữ lớn hơn
        string[] lines = rawMessage.Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i];
            if (line.IndexOf("CHAPTER 2", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                sb.Append("<size=132%><b><color=").Append(HighlightGoldHex).Append('>')
                  .Append(line)
                  .Append("</color></b></size>");
            }
            else if (line.IndexOf("HẸN GẶP LẠI", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                sb.Append("<size=88%><b><color=").Append(MutedGoldHex).Append('>')
                  .Append(line)
                  .Append("</color></b></size>");
            }
            else if (string.IsNullOrWhiteSpace(line))
            {
                // Giữ nguyên dòng trống phân tách bố cục
            }
            else
            {
                sb.Append("<i><color=").Append(PrimaryTextHex).Append('>')
                  .Append(line)
                  .Append("</color></i>");
            }

            if (i < lines.Length - 1)
            {
                sb.Append('\n');
            }
        }

        return sb.ToString();
    }

    private static CreditsData CreateFallbackCreditsData()
    {
        return new CreditsData
        {
            gameTitle = "VỌNG NGUYỆT: MỘNG TÀN",
            scrollSpeed = 85.0f,
            skipUnlockDelay = 3.0f,
            finalMessageDuration = 5.0f,
            sections = new[]
            {
                new CreditsSection
                {
                    role = "CẢM ƠN ĐẶC BIỆT",
                    names = new[] { "Cảm ơn bạn đã đi đến cuối giấc mộng." }
                }
            },
            badEndingMessage = "Mọi chuyện dường như chưa thực sự khép lại...\nVẫn còn một sự thật khác đang bị che giấu trong bóng tối.\nHãy quay lại điểm rẽ nhánh để tìm ra Kết Thúc Thật Sự (True Ending).",
            trueEndingMessage = "Giấc mộng đã tàn, nhưng cơn ác mộng thực sự chỉ mới bắt đầu...\n\nHẸN GẶP LẠI Ở PHẦN TIẾP THEO:\nCHAPTER 2 — CÁI ÁC CỦA SỰ ĐỐ KỴ"
        };
    }

    // ================= ÂM THANH & HIỆU ỨNG FADE ZERO-GC =================

    private IEnumerator StartCreditsAudioRoutine()
    {
        if (AudioManager.Instance != null)
        {
            // Đảm bảo không bị kẹt trạng thái tạm dừng từ cutscene trước, tắt sạch Ambience và fade-out BGM cũ trước
            AudioManager.Instance.ResumeBackgroundAudio();
            AudioManager.Instance.StopAmbience(bgmFadeOutBeforeCredits);
            AudioManager.Instance.StopAmbient(bgmFadeOutBeforeCredits);
            AudioManager.Instance.SetAmbienceSceneScale(1f, 0f);

            bool hadActiveBgm = !string.IsNullOrEmpty(AudioManager.Instance.CurrentBgmId);
            if (hadActiveBgm)
            {
                AudioManager.Instance.StopBGM(bgmFadeOutBeforeCredits);

                float waitElapsed = 0f;
                while (waitElapsed < bgmFadeOutBeforeCredits)
                {
                    waitElapsed += Time.unscaledDeltaTime;
                    yield return null;
                }
            }

            if (isTransitioning || AudioManager.Instance == null)
            {
                _audioStartCoroutine = null;
                yield break;
            }

            string targetBgmKey = CreditsContext.BgmClipName;
            if (!string.IsNullOrWhiteSpace(targetBgmKey) && AudioManager.Instance.HasBgm(targetBgmKey))
            {
                AudioManager.Instance.PlayBGM(targetBgmKey, bgmFadeInDuration);
            }
            else if (fallbackCreditsBgm != null)
            {
                AudioManager.Instance.PlayBgmClip(fallbackCreditsBgm, fallbackBgmVolume, loop: true, fadeDuration: bgmFadeInDuration);
            }
            else if (AudioManager.Instance.HasBgm(AudioKeys.BGM_Epilogue))
            {
                AudioManager.Instance.PlayBGM(AudioKeys.BGM_Epilogue, bgmFadeInDuration);
            }

            _audioStartCoroutine = null;
            yield break;
        }

        // Trường hợp chạy test trực tiếp CreditsScene (không có AudioManager từ MainMenu/SampleScene):
        // vẫn tuân thủ cài đặt âm lượng Master/BGM/Mute đã lưu trong PlayerPrefs của Settings
        if (fallbackCreditsBgm != null && fallbackBgmSource != null)
        {
            bool isMuted = PlayerPrefs.GetInt("VN_Audio_Muted", 0) != 0;
            float masterVol = Mathf.Clamp01(PlayerPrefs.GetFloat("VN_Audio_Master", 1f));
            float bgmVol = Mathf.Clamp01(PlayerPrefs.GetFloat("VN_Audio_BGM", 1f));
            float targetVolume = isMuted ? 0f : Mathf.Clamp01(fallbackBgmVolume * masterVol * bgmVol);

            fallbackBgmSource.clip = fallbackCreditsBgm;
            fallbackBgmSource.loop = true;
            fallbackBgmSource.playOnAwake = false;
            fallbackBgmSource.spatialBlend = 0f;
            fallbackBgmSource.mute = isMuted;
            fallbackBgmSource.volume = 0f;
            fallbackBgmSource.Play();

            float duration = Mathf.Max(0f, bgmFadeInDuration);
            if (duration > 0f && targetVolume > 0f)
            {
                float elapsed = 0f;
                while (elapsed < duration && !isTransitioning)
                {
                    elapsed += Time.unscaledDeltaTime;
                    fallbackBgmSource.volume = Mathf.Lerp(0f, targetVolume, Mathf.Clamp01(elapsed / duration));
                    yield return null;
                }
            }

            if (!isTransitioning && fallbackBgmSource != null)
            {
                fallbackBgmSource.volume = targetVolume;
            }
        }

        _audioStartCoroutine = null;
    }

    private IEnumerator FadeInSceneRoutine()
    {
        if (fadeOverlayCanvasGroup == null)
        {
            _sceneFadeInCoroutine = null;
            yield break;
        }

        yield return FadeCanvasGroupRoutine(fadeOverlayCanvasGroup, fadeOverlayCanvasGroup.alpha, 0f, sceneFadeInDuration);

        if (fadeOverlayCanvasGroup != null)
        {
            fadeOverlayCanvasGroup.blocksRaycasts = false;
            fadeOverlayCanvasGroup.interactable = false;
        }

        _sceneFadeInCoroutine = null;
    }

    private static IEnumerator FadeCanvasGroupRoutine(CanvasGroup group, float fromAlpha, float toAlpha, float duration)
    {
        if (group == null)
        {
            yield break;
        }

        if (duration <= 0f)
        {
            group.alpha = toAlpha;
            yield break;
        }

        group.alpha = fromAlpha;
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            group.alpha = Mathf.Lerp(fromAlpha, toAlpha, Mathf.Clamp01(elapsed / duration));
            yield return null;
        }

        group.alpha = toAlpha;
    }

    // ================= INPUT ĐA NỀN TẢNG (NEW INPUT SYSTEM + LEGACY + MOBILE) =================

    private static bool IsSkipKeyHeld()
    {
#if ENABLE_INPUT_SYSTEM
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && (keyboard.spaceKey.isPressed || keyboard.escapeKey.isPressed))
        {
            return true;
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKey(KeyCode.Space) || Input.GetKey(KeyCode.Escape))
        {
            return true;
        }
#endif
        return false;
    }

    private static bool WasFinalContinueInputPressed()
    {
#if ENABLE_INPUT_SYSTEM
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && (keyboard.spaceKey.wasPressedThisFrame || keyboard.anyKey.wasPressedThisFrame))
        {
            return true;
        }

        Mouse mouse = Mouse.current;
        if (mouse != null && mouse.leftButton.wasPressedThisFrame)
        {
            return true;
        }

        Touchscreen touchscreen = Touchscreen.current;
        if (touchscreen != null && touchscreen.primaryTouch.press.wasPressedThisFrame)
        {
            return true;
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(KeyCode.Space) || Input.GetMouseButtonDown(0) || Input.anyKeyDown)
        {
            return true;
        }

        if (Input.touchCount > 0 && Input.GetTouch(0).phase == UnityEngine.TouchPhase.Began)
        {
            return true;
        }
#endif
        return false;
    }

    // ================= TIỆN ÍCH NỘI BỘ =================

    private static string ResolveValidReturnSceneName()
    {
        string requested = CreditsContext.ReturnSceneName;
        if (!string.IsNullOrWhiteSpace(requested) && Application.CanStreamedLevelBeLoaded(requested))
        {
            return requested.Trim();
        }

        if (Application.CanStreamedLevelBeLoaded(CreditsContext.DefaultReturnSceneName))
        {
            return CreditsContext.DefaultReturnSceneName;
        }

        return string.Empty;
    }

    private void UpdateHoldProgressVisual(float normalizedProgress)
    {
        if (skipHoldProgressRect == null)
        {
            return;
        }

        float clamped = Mathf.Clamp01(normalizedProgress);
        Vector3 scale = skipHoldProgressRect.localScale;
        scale.x = clamped;
        skipHoldProgressRect.localScale = scale;
    }

    private static void SetCanvasGroupState(CanvasGroup group, float alpha, bool interactable, bool blocksRaycasts)
    {
        if (group == null)
        {
            return;
        }

        group.alpha = alpha;
        group.interactable = interactable;
        group.blocksRaycasts = blocksRaycasts;
    }

    private void RegisterSkipButtonListener()
    {
        if (_isSkipListenerRegistered || skipButton == null)
        {
            return;
        }

        skipButton.onClick.AddListener(HandleSkipButtonClicked);
        _isSkipListenerRegistered = true;
    }

    private void UnregisterSkipButtonListener()
    {
        if (!_isSkipListenerRegistered || skipButton == null)
        {
            return;
        }

        skipButton.onClick.RemoveListener(HandleSkipButtonClicked);
        _isSkipListenerRegistered = false;
    }

    private void StopAllManagedCoroutines()
    {
        StopCoroutineSafe(ref _sceneFadeInCoroutine);
        StopCoroutineSafe(ref _skipFadeInCoroutine);
        StopCoroutineSafe(ref _phase2TransitionCoroutine);
        StopCoroutineSafe(ref _hintFadeInCoroutine);
        StopCoroutineSafe(ref _audioStartCoroutine);
        StopCoroutineSafe(ref _exitCoroutine);
    }

    private void StopCoroutineSafe(ref Coroutine routine)
    {
        if (routine != null)
        {
            StopCoroutine(routine);
            routine = null;
        }
    }
}
