using System;
using System.Collections;
using TMPro;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Điều khiển bảng đen chuyển mốc thời gian / Title Card (VD: "ĐÊM ĐẦU TIÊN", "NGÀY 2 – 3", "HẾT CHƯƠNG 1")
/// theo chuẩn uGUI + TextMeshPro.
/// Toàn bộ Coroutine dùng Time.unscaledDeltaTime (không tạo new WaitForSeconds, không bị đơ khi timeScale == 0).
/// </summary>
public class StoryCardUIController : MonoBehaviour
{
    // Singleton gọn nhẹ theo vòng đời Scene hiện tại (KHÔNG dùng DontDestroyOnLoad)
    public static StoryCardUIController Instance { get; private set; }

    /// <summary>True khi bảng Title Card đang trong quá trình hiện (Fade In / Hold / Fade Out).</summary>
    public bool IsShowing { get; private set; }

    [Header("Thành phần hiển thị uGUI & TextMeshPro")]
    [Tooltip("Panel gốc phủ toàn màn hình màu đen của Story Card (ẩn mặc định khi khởi động; đặt tách khỏi GameObject gắn script này).")]
    [SerializeField] private GameObject panelRoot;

    [Tooltip("CanvasGroup điều khiển độ mờ mượt mà và bật blocksRaycasts = true khi đang chiếu để chặn bấm xuyên xuống Scene.")]
    [SerializeField] private CanvasGroup canvasGroup;

    [Tooltip("Tiêu đề mốc thời gian / chương (VD: ĐÊM ĐẦU TIÊN). Nên tắt Raycast Target.")]
    [SerializeField] private TMP_Text titleText;

    [Tooltip("Phụ đề mô tả ngắn bên dưới tiêu đề (VD: Cơn bão trên đồi Mộng Mơ). Nên tắt Raycast Target.")]
    [SerializeField] private TMP_Text subtitleText;

    [Header("Thời lượng hiệu ứng (Giây thực tế unscaled)")]
    [Tooltip("Thời gian Fade In (0 -> 1) và Fade Out (1 -> 0) mặc định.")]
    [SerializeField] private float defaultFadeDuration = 0.6f;

    [Tooltip("Thời gian giữ màn hình đen hiển thị chữ trước khi mờ dần (khi không truyền holdDuration riêng).")]
    [SerializeField] private float defaultHoldDuration = 1.8f;

    [Header("Cấu hình dẫn chuyện mở màn (Prologue trên cùng StoryCardCanvas)")]
    [Tooltip("Thời gian Fade In mỗi nhịp dẫn chuyện Prologue.")]
    [SerializeField] private float prologueTextFadeInDuration = 0.65f;

    [Tooltip("Thời gian Fade Out mỗi nhịp dẫn chuyện Prologue.")]
    [SerializeField] private float prologueTextFadeOutDuration = 0.45f;

    [Tooltip("Thời gian tối thiểu mỗi nhịp trước khi cho phép nhấn chuột trái / Space chuyển tiếp (chống bấm nhầm).")]
    [SerializeField] private float prologueMinInputDelay = 0.5f;

    [Tooltip("Dòng gợi ý nhỏ ở góc dưới bên phải trong lúc chiếu Prologue.")]
    [SerializeField] private string prologueContinueHintText = "Nhấn để tiếp tục";

    private static readonly Color PrologueBodyColor = new Color(0.91764706f, 0.8784314f, 0.8f, 1f);     // #EAE0CC
    private static readonly Color PrologueHintColor = new Color(0.65882355f, 0.62352943f, 0.56078434f, 1f); // #A89F8F

    private Coroutine _cardCoroutine;
    private TMP_Text _prologueNarrativeText;
    private CanvasGroup _prologueNarrativeGroup;
    private TMP_Text _prologueHintText;
    private CanvasGroup _prologueHintGroup;

    private void Awake()
    {
        // Chặn trùng lặp Singleton trong cùng một Scene
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("[StoryCardUIController] Phát hiện StoryCardUIController trùng lặp trong Scene, tự động hủy bản thừa.");
            Destroy(gameObject);
            return;
        }

        Instance = this;
        ResetVisualStateImmediate();
    }

    private void OnDisable()
    {
        // Chống Softlock kẹt màn hình đen nếu object bị tắt đột ngột giữa chừng Coroutine
        StopActiveCardCoroutine();
        ResetVisualStateImmediate();
    }

    private void OnDestroy()
    {
        StopActiveCardCoroutine();
        ResetVisualStateImmediate();

        if (Instance == this)
        {
            Instance = null;
        }
    }

    // ================= API CÔNG KHAI =================

    /// <summary>
    /// Chiếu bảng chuyển mốc thời gian: Fade In (0->1) -> Giữ (holdDuration) -> Gọi onScreenFullyDark -> Fade Out (1->0) -> Gọi onComplete.
    /// </summary>
    public void ShowCard(
        string title,
        string subtitle,
        float holdDuration = -1f,
        Action onScreenFullyDark = null,
        Action onComplete = null)
    {
        // Dừng hiệu ứng cũ nếu đang chạy dở trước khi bắt đầu thẻ mới
        StopActiveCardCoroutine();
        SetPrologueElementsActive(false);

        if (titleText != null)
        {
            SetGameObjectActiveSafe(titleText.gameObject, true);
            titleText.text = title ?? string.Empty;
        }

        if (subtitleText != null)
        {
            bool hasSubtitle = !string.IsNullOrWhiteSpace(subtitle);
            subtitleText.text = hasSubtitle ? subtitle : string.Empty;
            SetGameObjectActiveSafe(subtitleText.gameObject, hasSubtitle);
        }

        float resolvedHold = holdDuration < 0f ? Mathf.Max(0f, defaultHoldDuration) : Mathf.Max(0f, holdDuration);
        _cardCoroutine = StartCoroutine(ShowCardRoutine(resolvedHold, onScreenFullyDark, onComplete));
    }

    /// <summary>
    /// Chiếu chuỗi các nhịp chữ dẫn chuyện mở màn (Prologue) ngay trên StoryCardCanvas hiện có (không tạo Canvas mới):
    /// nền đen liền mạch, fade-in/fade-out mượt từng nhịp, cho phép nhấn chuột trái / Space chuyển sau tối thiểu minInputDelay giây.
    /// </summary>
    public void ShowPrologueSequence(
        string[] beats,
        float minInputDelay = -1f,
        Action onBeforeFadeOut = null,
        Action onComplete = null)
    {
        StopActiveCardCoroutine();

        if (beats == null || beats.Length == 0)
        {
            onBeforeFadeOut?.Invoke();
            onComplete?.Invoke();
            return;
        }

        EnsurePrologueUIElements();
        float resolvedMinDelay = minInputDelay < 0f ? Mathf.Max(0f, prologueMinInputDelay) : Mathf.Max(0f, minInputDelay);
        _cardCoroutine = StartCoroutine(ShowPrologueSequenceRoutine(beats, resolvedMinDelay, onBeforeFadeOut, onComplete));
    }

    private IEnumerator ShowPrologueSequenceRoutine(
        string[] beats,
        float minInputDelay,
        Action onBeforeFadeOut,
        Action onComplete)
    {
        IsShowing = true;
        SetGameObjectActiveSafe(panelRoot, true);

        if (titleText != null) SetGameObjectActiveSafe(titleText.gameObject, false);
        if (subtitleText != null) SetGameObjectActiveSafe(subtitleText.gameObject, false);
        SetPrologueElementsActive(true);

        if (_prologueNarrativeGroup != null) _prologueNarrativeGroup.alpha = 0f;
        if (_prologueHintGroup != null) _prologueHintGroup.alpha = 0f;

        if (canvasGroup != null)
        {
            canvasGroup.alpha = 1f;
            canvasGroup.blocksRaycasts = true;
            canvasGroup.interactable = true;
        }

        bool completedNormally = false;

        try
        {
            float textFadeIn = Mathf.Max(0f, prologueTextFadeInDuration);
            float textFadeOut = Mathf.Max(0f, prologueTextFadeOutDuration);

            for (int i = 0; i < beats.Length; i++)
            {
                string beatText = beats[i];
                if (string.IsNullOrWhiteSpace(beatText))
                {
                    continue;
                }

                if (_prologueNarrativeText != null)
                {
                    _prologueNarrativeText.text = beatText;
                }

                if (_prologueHintGroup != null)
                {
                    _prologueHintGroup.alpha = 0f;
                }

                // 1. Fade-in mượt đoạn chữ hiện tại trên nền đen
                yield return FadeGroupAlpha(_prologueNarrativeGroup, 0f, 1f, textFadeIn);

                // 2. Chờ tối thiểu minInputDelay giây (mặc định 0.5s) chống bấm nhầm
                if (minInputDelay > 0f)
                {
                    float holdElapsed = 0f;
                    while (holdElapsed < minInputDelay)
                    {
                        holdElapsed += Time.unscaledDeltaTime;
                        yield return null;
                    }
                }

                // 3. Hiện dần dòng gợi ý nhỏ ở góc dưới phải và chờ người chơi bấm chuột trái / chạm / nhấn Space
                float hintElapsed = 0f;
                const float hintFadeDuration = 0.3f;
                while (true)
                {
                    if (_prologueHintGroup != null && _prologueHintGroup.alpha < 1f)
                    {
                        hintElapsed += Time.unscaledDeltaTime;
                        _prologueHintGroup.alpha = Mathf.Clamp01(hintElapsed / hintFadeDuration);
                    }

                    if (WasPrologueContinuePressed())
                    {
                        break;
                    }

                    yield return null;
                }

                // 4. Fade-out đồng thời chữ và gợi ý trước khi sang nhịp kế tiếp
                float startHintAlpha = _prologueHintGroup != null ? _prologueHintGroup.alpha : 0f;
                if (textFadeOut > 0f)
                {
                    float outElapsed = 0f;
                    while (outElapsed < textFadeOut)
                    {
                        outElapsed += Time.unscaledDeltaTime;
                        float t = Mathf.Clamp01(outElapsed / textFadeOut);
                        if (_prologueNarrativeGroup != null) _prologueNarrativeGroup.alpha = Mathf.Lerp(1f, 0f, t);
                        if (_prologueHintGroup != null) _prologueHintGroup.alpha = Mathf.Lerp(startHintAlpha, 0f, t);
                        yield return null;
                    }
                }

                if (_prologueNarrativeGroup != null) _prologueNarrativeGroup.alpha = 0f;
                if (_prologueHintGroup != null) _prologueHintGroup.alpha = 0f;
            }

            // Chuẩn bị cảnh Room_TramDungChan & âm thanh ngay lúc màn hình vẫn đang đen 100%
            onBeforeFadeOut?.Invoke();

            // Tan nền đen mượt để lộ cảnh Room_TramDungChan
            yield return FadeCanvasAlpha(1f, 0f, Mathf.Max(0f, defaultFadeDuration));
            completedNormally = true;
        }
        finally
        {
            _cardCoroutine = null;
            ResetVisualStateImmediate();
        }

        if (completedNormally)
        {
            onComplete?.Invoke();
        }
    }

    private IEnumerator ShowCardRoutine(float holdDuration, Action onScreenFullyDark, Action onComplete)
    {
        IsShowing = true;
        SetGameObjectActiveSafe(panelRoot, true);

        if (canvasGroup != null)
        {
            canvasGroup.alpha = 0f;
            canvasGroup.blocksRaycasts = true;
            canvasGroup.interactable = true;
        }

        bool completedNormally = false;

        // Khối try/finally bảo đảm luôn tắt panelRoot, mở khóa blocksRaycasts và IsShowing = false chống Softlock
        try
        {
            float fadeDuration = Mathf.Max(0f, defaultFadeDuration);

            // 1. Fade In: alpha 0 -> 1 dùng Time.unscaledDeltaTime (không cấp phát new WaitForSeconds)
            yield return FadeCanvasAlpha(0f, 1f, fadeDuration);

            // 2. Giữ màn hình đen hoàn toàn trong holdDuration
            if (holdDuration > 0f)
            {
                float elapsed = 0f;
                while (elapsed < holdDuration)
                {
                    elapsed += Time.unscaledDeltaTime;
                    yield return null;
                }
            }

            // 3. Kích hoạt callback lúc màn hình đang đen 100% (đổi phòng, đổi BGM hoặc chuẩn bị cảnh ẩn bên dưới)
            onScreenFullyDark?.Invoke();

            // 4. Fade Out: alpha 1 -> 0
            yield return FadeCanvasAlpha(1f, 0f, fadeDuration);

            completedNormally = true;
        }
        finally
        {
            _cardCoroutine = null;
            ResetVisualStateImmediate();
        }

        // Gọi onComplete SAU KHI IsShowing đã về false để callback có thể mở thoại hoặc nạp Scene mà không bị xung đột
        if (completedNormally)
        {
            onComplete?.Invoke();
        }
    }

    private IEnumerator FadeCanvasAlpha(float fromAlpha, float toAlpha, float duration)
    {
        yield return FadeGroupAlpha(canvasGroup, fromAlpha, toAlpha, duration);
    }

    private static IEnumerator FadeGroupAlpha(CanvasGroup targetGroup, float fromAlpha, float toAlpha, float duration)
    {
        if (targetGroup == null)
        {
            yield break;
        }

        if (duration <= 0f)
        {
            targetGroup.alpha = toAlpha;
            yield break;
        }

        targetGroup.alpha = fromAlpha;
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            targetGroup.alpha = Mathf.Lerp(fromAlpha, toAlpha, t);
            yield return null;
        }

        targetGroup.alpha = toAlpha;
    }

    private void EnsurePrologueUIElements()
    {
        if (panelRoot == null)
        {
            return;
        }

        TMP_FontAsset sharedFont = titleText != null && titleText.font != null
            ? titleText.font
            : (subtitleText != null && subtitleText.font != null ? subtitleText.font : TMP_Settings.defaultFontAsset);

        int uiLayer = panelRoot.layer;

        if (_prologueNarrativeText == null)
        {
            GameObject narrativeGO = new GameObject("PrologueNarrativeText", typeof(RectTransform));
            narrativeGO.layer = uiLayer;
            narrativeGO.transform.SetParent(panelRoot.transform, false);

            RectTransform rect = narrativeGO.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.12f, 0.22f);
            rect.anchorMax = new Vector2(0.88f, 0.78f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            rect.pivot = new Vector2(0.5f, 0.5f);

            TextMeshProUGUI tmp = narrativeGO.AddComponent<TextMeshProUGUI>();
            if (sharedFont != null) tmp.font = sharedFont;
            tmp.fontSize = 34f;
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = 22f;
            tmp.fontSizeMax = 36f;
            tmp.lineSpacing = 18f;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.textWrappingMode = TextWrappingModes.Normal;
            tmp.color = PrologueBodyColor;
            tmp.raycastTarget = false;

            _prologueNarrativeGroup = narrativeGO.AddComponent<CanvasGroup>();
            _prologueNarrativeGroup.alpha = 0f;
            _prologueNarrativeGroup.interactable = false;
            _prologueNarrativeGroup.blocksRaycasts = false;

            _prologueNarrativeText = tmp;
        }

        if (_prologueHintText == null)
        {
            GameObject hintGO = new GameObject("PrologueContinueHintText", typeof(RectTransform));
            hintGO.layer = uiLayer;
            hintGO.transform.SetParent(panelRoot.transform, false);

            RectTransform rect = hintGO.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(1f, 0f);
            rect.anchorMax = new Vector2(1f, 0f);
            rect.pivot = new Vector2(1f, 0f);
            rect.anchoredPosition = new Vector2(-48f, 34f);
            rect.sizeDelta = new Vector2(380f, 42f);

            TextMeshProUGUI tmp = hintGO.AddComponent<TextMeshProUGUI>();
            if (sharedFont != null) tmp.font = sharedFont;
            tmp.text = string.IsNullOrWhiteSpace(prologueContinueHintText) ? "Nhấn để tiếp tục" : prologueContinueHintText;
            tmp.fontSize = 21f;
            tmp.fontStyle = FontStyles.Italic;
            tmp.alignment = TextAlignmentOptions.BottomRight;
            tmp.color = PrologueHintColor;
            tmp.raycastTarget = false;

            _prologueHintGroup = hintGO.AddComponent<CanvasGroup>();
            _prologueHintGroup.alpha = 0f;
            _prologueHintGroup.interactable = false;
            _prologueHintGroup.blocksRaycasts = false;

            _prologueHintText = tmp;
        }
        else if (!string.IsNullOrWhiteSpace(prologueContinueHintText))
        {
            _prologueHintText.text = prologueContinueHintText;
        }
    }

    private void SetPrologueElementsActive(bool active)
    {
        if (_prologueNarrativeText != null)
        {
            SetGameObjectActiveSafe(_prologueNarrativeText.gameObject, active);
        }

        if (_prologueHintText != null)
        {
            SetGameObjectActiveSafe(_prologueHintText.gameObject, active);
        }
    }

    private static bool WasPrologueContinuePressed()
    {
#if ENABLE_INPUT_SYSTEM
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && keyboard.spaceKey.wasPressedThisFrame)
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
        if (Input.GetKeyDown(KeyCode.Space) || Input.GetMouseButtonDown(0))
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

    private void StopActiveCardCoroutine()
    {
        if (_cardCoroutine != null)
        {
            StopCoroutine(_cardCoroutine);
            _cardCoroutine = null;
        }
    }

    private void ResetVisualStateImmediate()
    {
        IsShowing = false;

        if (canvasGroup != null)
        {
            canvasGroup.alpha = 0f;
            canvasGroup.blocksRaycasts = false;
            canvasGroup.interactable = false;
        }

        if (_prologueNarrativeGroup != null) _prologueNarrativeGroup.alpha = 0f;
        if (_prologueHintGroup != null) _prologueHintGroup.alpha = 0f;
        SetPrologueElementsActive(false);

        if (titleText != null) SetGameObjectActiveSafe(titleText.gameObject, true);
        SetGameObjectActiveSafe(panelRoot, false);
    }

    private static void SetGameObjectActiveSafe(GameObject target, bool active)
    {
        if (target != null && target.activeSelf != active)
        {
            target.SetActive(active);
        }
    }
}
