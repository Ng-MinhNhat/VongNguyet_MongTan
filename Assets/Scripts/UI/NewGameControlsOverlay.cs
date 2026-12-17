using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Bảng giới thiệu Phím tắt PC hiển thị đúng 1 lần duy nhất cho người chơi mới (New Game),
/// ngay sau thẻ dẫn truyện mở đầu và trước khi mở khóa di chuyển.
/// Đọc toàn bộ danh sách phím trực tiếp từ <see cref="PCInputBindings.ShortcutGuideEntries"/> (DRY).
/// Tự dựng Canvas runtime gọn nhẹ (không cần kéo thả thủ công trên Scene).
/// </summary>
public class NewGameControlsOverlay : MonoBehaviour
{
    private const int OverlayCanvasSortingOrder = 160;
    private const float FadeInDuration = 0.2f;
    private const float FadeOutDuration = 0.15f;
    private const float InputGuardSeconds = 0.25f;

    private const string HeaderTitleText = "HƯỚNG DẪN ĐIỀU KHIỂN";
    private const string HeaderSubtitleText = "Bạn có thể xem lại bảng phím tắt này bất cứ lúc nào trong menu Tạm dừng (Esc).";
    private const string ConfirmButtonText = "[Space] Đã hiểu — Bắt đầu";

    private static readonly Color BackdropColor = new Color(0.03f, 0.03f, 0.05f, 0.80f);
    private static readonly Color PanelBgColor = new Color(0.08f, 0.09f, 0.12f, 0.96f);
    private static readonly Color PanelBorderColor = new Color(0.78f, 0.63f, 0.32f, 0.88f);
    private static readonly Color KeyBadgeBgColor = new Color(0.17f, 0.15f, 0.11f, 0.95f);
    private static readonly Color KeyTextColor = new Color(0.95f, 0.72f, 0.29f, 1f);
    private static readonly Color DescTextColor = new Color(0.94f, 0.91f, 0.85f, 1f);
    private static readonly Color SubtitleTextColor = new Color(0.74f, 0.72f, 0.68f, 0.92f);
    private static readonly Color DividerColor = new Color(0.78f, 0.63f, 0.32f, 0.22f);
    private static readonly Color ButtonBgColor = new Color(0.24f, 0.19f, 0.11f, 0.98f);
    private static readonly Color ButtonHighlightColor = new Color(0.36f, 0.28f, 0.15f, 1f);

    private static NewGameControlsOverlay _activeInstance;

    /// <summary>True khi bảng giới thiệu phím tắt New Game đang mở (dùng để khóa Pause/Inventory/tương tác).</summary>
    public static bool IsAnyOpen => _activeInstance != null && _activeInstance._isOpen;

    private CanvasGroup _canvasGroup;
    private Action _onDismissed;
    private bool _isOpen;
    private bool _isClosing;
    private float _openedUnscaledTime;
    private int _openedFrame;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        _activeInstance = null;
    }

    /// <summary>
    /// Hiển thị bảng giới thiệu phím tắt 1 lần cho phiên chơi mới.
    /// Trên thiết bị Mobile hoặc nếu bảng đã mở sẽ tự động bỏ qua an toàn và gọi ngay <paramref name="onDismissed"/>.
    /// </summary>
    public static void ShowOnce(Action onDismissed)
    {
#if UNITY_ANDROID || UNITY_IOS
        onDismissed?.Invoke();
        return;
#else
        if (Application.isMobilePlatform)
        {
            onDismissed?.Invoke();
            return;
        }

        if (_activeInstance != null && _activeInstance._isOpen)
        {
            return;
        }

        GameObject host = new GameObject("NewGameControlsOverlayCanvas");
        NewGameControlsOverlay overlay = host.AddComponent<NewGameControlsOverlay>();
        _activeInstance = overlay;
        overlay.OpenInternal(onDismissed);
#endif
    }

    private void OpenInternal(Action onDismissed)
    {
        _onDismissed = onDismissed;
        _isOpen = true;
        _isClosing = false;
        _openedUnscaledTime = Time.unscaledTime;
        _openedFrame = Time.frameCount;

        if (GameStateManager.Instance != null)
        {
            GameStateManager.Instance.ChangeState(GameState.Cutscene);
        }

        if (EventSystem.current != null)
        {
            EventSystem.current.SetSelectedGameObject(null);
        }

        BuildOverlayUI();
        StartCoroutine(FadeRoutine(0f, 1f, FadeInDuration, null));
    }

    private void Update()
    {
        if (!_isOpen || _isClosing)
        {
            return;
        }

        // Tránh ăn nhầm phím Space vừa dùng để kết thúc thẻ dẫn truyện ở cùng frame
        if (Time.frameCount == _openedFrame || Time.unscaledTime - _openedUnscaledTime < InputGuardSeconds)
        {
            return;
        }

        if (WasDismissKeyPressed())
        {
            Dismiss();
        }
    }

    private void OnDestroy()
    {
        if (_activeInstance == this)
        {
            _activeInstance = null;
        }

        _isOpen = false;
    }

    private void Dismiss()
    {
        if (_isClosing)
        {
            return;
        }

        _isClosing = true;
        AudioManager.Instance?.PlaySFX(AudioKeys.SFX_UI_Click);

        StartCoroutine(FadeRoutine(
            _canvasGroup != null ? _canvasGroup.alpha : 1f,
            0f,
            FadeOutDuration,
            () =>
            {
                _isOpen = false;
                if (_activeInstance == this)
                {
                    _activeInstance = null;
                }

                Action callback = _onDismissed;
                _onDismissed = null;
                Destroy(gameObject);
                callback?.Invoke();
            }
        ));
    }

    private IEnumerator FadeRoutine(float from, float to, float duration, Action onFinished)
    {
        if (_canvasGroup == null || duration <= 0.001f)
        {
            if (_canvasGroup != null) _canvasGroup.alpha = to;
            onFinished?.Invoke();
            yield break;
        }

        float elapsed = 0f;
        _canvasGroup.alpha = from;

        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            _canvasGroup.alpha = Mathf.Lerp(from, to, t);
            yield return null;
        }

        _canvasGroup.alpha = to;
        onFinished?.Invoke();
    }

    private static bool WasDismissKeyPressed()
    {
        if (PCInputBindings.WasAdvanceDialogueKeyPressed() || PCInputBindings.WasInteractKeyPressed())
        {
            return true;
        }

#if ENABLE_INPUT_SYSTEM
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame))
        {
            return true;
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
        {
            return true;
        }
#endif
        return false;
    }

    private void BuildOverlayUI()
    {
        Canvas canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = OverlayCanvasSortingOrder;

        CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        gameObject.AddComponent<GraphicRaycaster>();
        _canvasGroup = gameObject.AddComponent<CanvasGroup>();
        _canvasGroup.alpha = 0f;
        _canvasGroup.blocksRaycasts = true;
        _canvasGroup.interactable = true;

        TMP_FontAsset sharedFont = ResolveVietnameseFont();

        // 1. Nền tối bán trong suốt khóa bấm xuyên xuống Scene
        GameObject backdropGO = new GameObject("Backdrop", typeof(RectTransform), typeof(Image));
        backdropGO.transform.SetParent(transform, false);
        RectTransform backdropRt = backdropGO.GetComponent<RectTransform>();
        backdropRt.anchorMin = Vector2.zero;
        backdropRt.anchorMax = Vector2.one;
        backdropRt.offsetMin = Vector2.zero;
        backdropRt.offsetMax = Vector2.zero;
        Image backdropImg = backdropGO.GetComponent<Image>();
        backdropImg.color = BackdropColor;

        // 2. Khung chính giữa màn hình
        GameObject cardGO = new GameObject("ControlsCard", typeof(RectTransform), typeof(Image), typeof(Outline), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        cardGO.transform.SetParent(backdropGO.transform, false);
        RectTransform cardRt = cardGO.GetComponent<RectTransform>();
        cardRt.anchorMin = new Vector2(0.5f, 0.5f);
        cardRt.anchorMax = new Vector2(0.5f, 0.5f);
        cardRt.pivot = new Vector2(0.5f, 0.5f);
        cardRt.sizeDelta = new Vector2(860f, 0f);

        Image cardImg = cardGO.GetComponent<Image>();
        cardImg.color = PanelBgColor;

        Outline cardOutline = cardGO.GetComponent<Outline>();
        cardOutline.effectColor = PanelBorderColor;
        cardOutline.effectDistance = new Vector2(2f, -2f);

        VerticalLayoutGroup cardLayout = cardGO.GetComponent<VerticalLayoutGroup>();
        cardLayout.padding = new RectOffset(42, 42, 34, 34);
        cardLayout.spacing = 16f;
        cardLayout.childAlignment = TextAnchor.UpperCenter;
        cardLayout.childControlWidth = true;
        cardLayout.childControlHeight = true;
        cardLayout.childForceExpandWidth = true;
        cardLayout.childForceExpandHeight = false;

        ContentSizeFitter cardFitter = cardGO.GetComponent<ContentSizeFitter>();
        cardFitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        cardFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        // 3. Tiêu đề & phụ đề
        CreateTextElement("TitleText", cardGO.transform, sharedFont, HeaderTitleText, 32f, FontStyles.Bold, KeyTextColor, TextAlignmentOptions.Center);
        CreateTextElement("SubtitleText", cardGO.transform, sharedFont, HeaderSubtitleText, 19f, FontStyles.Normal, SubtitleTextColor, TextAlignmentOptions.Center);
        CreateDivider(cardGO.transform);

        // 4. Bảng 2 cột đọc trực tiếp từ PCInputBindings.ShortcutGuideEntries (DRY)
        GameObject listGO = new GameObject("ShortcutsList", typeof(RectTransform), typeof(VerticalLayoutGroup));
        listGO.transform.SetParent(cardGO.transform, false);
        VerticalLayoutGroup listLayout = listGO.GetComponent<VerticalLayoutGroup>();
        listLayout.spacing = 10f;
        listLayout.childControlWidth = true;
        listLayout.childControlHeight = true;
        listLayout.childForceExpandWidth = true;
        listLayout.childForceExpandHeight = false;

        PCInputBindings.ShortcutGuideEntry[] entries = PCInputBindings.ShortcutGuideEntries;
        for (int i = 0; i < entries.Length; i++)
        {
            CreateShortcutRow(listGO.transform, sharedFont, entries[i]);
        }

        CreateDivider(cardGO.transform);

        // 5. Nút xác nhận [Space] Đã hiểu — Bắt đầu
        CreateConfirmButton(cardGO.transform, sharedFont);
    }

    private static void CreateShortcutRow(Transform parent, TMP_FontAsset font, PCInputBindings.ShortcutGuideEntry entry)
    {
        GameObject rowGO = new GameObject("Row", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
        rowGO.transform.SetParent(parent, false);

        HorizontalLayoutGroup rowLayout = rowGO.GetComponent<HorizontalLayoutGroup>();
        rowLayout.spacing = 24f;
        rowLayout.childAlignment = TextAnchor.MiddleLeft;
        rowLayout.childControlWidth = true;
        rowLayout.childControlHeight = true;
        rowLayout.childForceExpandWidth = false;
        rowLayout.childForceExpandHeight = false;

        LayoutElement rowLe = rowGO.GetComponent<LayoutElement>();
        rowLe.minHeight = 42f;
        rowLe.preferredHeight = 44f;

        // Cột trái: Ô phím tắt nổi bật
        GameObject keyBoxGO = new GameObject("KeyBadge", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
        keyBoxGO.transform.SetParent(rowGO.transform, false);
        Image keyBg = keyBoxGO.GetComponent<Image>();
        keyBg.color = KeyBadgeBgColor;
        keyBg.raycastTarget = false;

        LayoutElement keyLe = keyBoxGO.GetComponent<LayoutElement>();
        keyLe.minWidth = 270f;
        keyLe.preferredWidth = 280f;
        keyLe.minHeight = 38f;

        GameObject keyTxtGO = new GameObject("KeyText", typeof(RectTransform), typeof(TextMeshProUGUI));
        keyTxtGO.transform.SetParent(keyBoxGO.transform, false);
        RectTransform keyTxtRt = keyTxtGO.GetComponent<RectTransform>();
        keyTxtRt.anchorMin = Vector2.zero;
        keyTxtRt.anchorMax = Vector2.one;
        keyTxtRt.offsetMin = new Vector2(12f, 2f);
        keyTxtRt.offsetMax = new Vector2(-12f, -2f);

        TextMeshProUGUI keyTmp = keyTxtGO.GetComponent<TextMeshProUGUI>();
        if (font != null) keyTmp.font = font;
        keyTmp.text = entry.KeyLabel;
        keyTmp.fontSize = 21f;
        keyTmp.fontStyle = FontStyles.Bold;
        keyTmp.color = KeyTextColor;
        keyTmp.alignment = TextAlignmentOptions.Center;
        keyTmp.raycastTarget = false;

        // Cột phải: Mô tả chức năng
        GameObject descGO = new GameObject("DescText", typeof(RectTransform), typeof(TextMeshProUGUI), typeof(LayoutElement));
        descGO.transform.SetParent(rowGO.transform, false);
        LayoutElement descLe = descGO.GetComponent<LayoutElement>();
        descLe.flexibleWidth = 1f;
        descLe.minHeight = 38f;

        TextMeshProUGUI descTmp = descGO.GetComponent<TextMeshProUGUI>();
        if (font != null) descTmp.font = font;
        descTmp.text = entry.Description;
        descTmp.fontSize = 22f;
        descTmp.color = DescTextColor;
        descTmp.alignment = TextAlignmentOptions.MidlineLeft;
        descTmp.raycastTarget = false;
    }

    private void CreateConfirmButton(Transform parent, TMP_FontAsset font)
    {
        GameObject btnHolder = new GameObject("ButtonHolder", typeof(RectTransform), typeof(HorizontalLayoutGroup));
        btnHolder.transform.SetParent(parent, false);
        HorizontalLayoutGroup holderLayout = btnHolder.GetComponent<HorizontalLayoutGroup>();
        holderLayout.childAlignment = TextAnchor.MiddleCenter;
        holderLayout.childControlWidth = false;
        holderLayout.childControlHeight = false;

        GameObject btnGO = new GameObject("ConfirmButton", typeof(RectTransform), typeof(Image), typeof(Outline), typeof(Button));
        btnGO.transform.SetParent(btnHolder.transform, false);
        RectTransform btnRt = btnGO.GetComponent<RectTransform>();
        btnRt.sizeDelta = new Vector2(400f, 54f);

        Image btnImg = btnGO.GetComponent<Image>();
        btnImg.color = ButtonBgColor;

        Outline btnOutline = btnGO.GetComponent<Outline>();
        btnOutline.effectColor = PanelBorderColor;
        btnOutline.effectDistance = new Vector2(1.5f, -1.5f);

        Button btn = btnGO.GetComponent<Button>();
        ColorBlock colors = btn.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = ButtonHighlightColor;
        colors.pressedColor = KeyBadgeBgColor;
        colors.selectedColor = ButtonHighlightColor;
        btn.colors = colors;
        btn.onClick.AddListener(Dismiss);

        GameObject lblGO = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
        lblGO.transform.SetParent(btnGO.transform, false);
        RectTransform lblRt = lblGO.GetComponent<RectTransform>();
        lblRt.anchorMin = Vector2.zero;
        lblRt.anchorMax = Vector2.one;
        lblRt.offsetMin = new Vector2(16f, 4f);
        lblRt.offsetMax = new Vector2(-16f, -4f);

        TextMeshProUGUI lblTmp = lblGO.GetComponent<TextMeshProUGUI>();
        if (font != null) lblTmp.font = font;
        lblTmp.text = ConfirmButtonText;
        lblTmp.fontSize = 22f;
        lblTmp.fontStyle = FontStyles.Bold;
        lblTmp.color = KeyTextColor;
        lblTmp.alignment = TextAlignmentOptions.Center;
        lblTmp.raycastTarget = false;
    }

    private static void CreateDivider(Transform parent)
    {
        GameObject divGO = new GameObject("Divider", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
        divGO.transform.SetParent(parent, false);
        Image img = divGO.GetComponent<Image>();
        img.color = DividerColor;
        img.raycastTarget = false;

        LayoutElement le = divGO.GetComponent<LayoutElement>();
        le.minHeight = 1.5f;
        le.preferredHeight = 1.5f;
    }

    private static void CreateTextElement(
        string name,
        Transform parent,
        TMP_FontAsset font,
        string content,
        float fontSize,
        FontStyles style,
        Color color,
        TextAlignmentOptions alignment)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
        if (font != null) tmp.font = font;
        tmp.text = content;
        tmp.fontSize = fontSize;
        tmp.fontStyle = style;
        tmp.color = color;
        tmp.alignment = alignment;
        tmp.raycastTarget = false;
    }

    private static TMP_FontAsset ResolveVietnameseFont()
    {
        if (TMP_Settings.defaultFontAsset != null)
        {
            return TMP_Settings.defaultFontAsset;
        }

        TMP_Text anyText = FindFirstObjectByType<TMP_Text>(FindObjectsInactive.Include);
        return anyText != null ? anyText.font : null;
    }
}
