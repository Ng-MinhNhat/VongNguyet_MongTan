using System;
using System.Collections;
using TMPro;
using UnityEngine;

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

    private Coroutine _cardCoroutine;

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

        if (titleText != null)
        {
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
        if (canvasGroup == null)
        {
            yield break;
        }

        if (duration <= 0f)
        {
            canvasGroup.alpha = toAlpha;
            yield break;
        }

        canvasGroup.alpha = fromAlpha;
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            canvasGroup.alpha = Mathf.Lerp(fromAlpha, toAlpha, t);
            yield return null;
        }

        canvasGroup.alpha = toAlpha;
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
