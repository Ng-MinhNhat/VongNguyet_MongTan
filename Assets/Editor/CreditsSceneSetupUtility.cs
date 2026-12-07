#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem.UI;
#endif

/// <summary>
/// Công cụ Unity Editor tự động tạo mới Scene Assets/Scenes/CreditsScene.unity hoàn chỉnh
/// (nền đen, CanvasScaler 1920x1080 Match 0.5, khối cuộn TMP gắn sẵn font tiếng Việt,
/// Panel Thông điệp cuối + dòng gợi ý, nút Skip có CanvasGroup & thanh tiến trình nhấn giữ,
/// lớp phủ đen FadeOverlay, nối toàn bộ tham chiếu vào CreditsController và tự đăng ký vào EditorBuildSettings).
/// </summary>
public static class CreditsSceneSetupUtility
{
    private const string ScenesFolderPath = "Assets/Scenes";
    private const string CreditsScenePath = "Assets/Scenes/CreditsScene.unity";
    private const string DetentionThemeAssetPath = "Assets/Data/UI/UITheme_Detention.asset";
    private const string DefaultFallbackBgmPath = "Assets/Audio/BGM/BGM_Epilogue.wav";

    // Bảng màu dự phòng khớp UITheme_Detention.asset nếu asset chưa tồn tại
    private static readonly Color FallbackPanelSoftColor = new Color(0.10980392f, 0.09803922f, 0.08627451f, 0.84f);
    private static readonly Color FallbackBorderColor = new Color(0.43137255f, 0.3529412f, 0.25882354f, 0.85f);
    private static readonly Color FallbackAccentColor = new Color(0.7607843f, 0.5764706f, 0.29411766f, 1f);
    private static readonly Color FallbackPrimaryTextColor = new Color(0.91764706f, 0.8784314f, 0.8f, 1f);
    private static readonly Color FallbackMutedTextColor = new Color(0.65882355f, 0.62352943f, 0.56078434f, 1f);
    private static readonly Color FallbackHoverColor = new Color(0.18039216f, 0.15294118f, 0.1254902f, 0.95f);
    private static readonly Color FallbackPressedColor = new Color(0.25882354f, 0.20784314f, 0.14901961f, 0.98f);

    [MenuItem("Vong Nguyet/Setup Credits Scene")]
    public static void SetupCreditsScene()
    {
        // Bảo vệ thay đổi chưa lưu của Scene đang mở trước khi tạo mới CreditsScene.unity
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
        {
            return;
        }

        // Quét sẵn font tiếng Việt từ Scene đang mở / Assets trước khi chuyển sang Scene trống
        TMP_FontAsset projectFont = FindProjectVietnameseTMPFont(SceneManager.GetActiveScene());
        UIThemeSO theme = AssetDatabase.LoadAssetAtPath<UIThemeSO>(DetentionThemeAssetPath);
        AudioClip fallbackBgmClip = FindCreditsFallbackBgmClip();

        // 1. Tạo Scene mới sạch sẽ
        Scene newScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // 2. Tạo Main Camera nền đen chuẩn URP 2D
        GameObject cameraGO = new GameObject("Main Camera");
        cameraGO.tag = "MainCamera";
        cameraGO.transform.position = new Vector3(0f, 0f, -10f);

        Camera cam = cameraGO.AddComponent<Camera>();
        cam.orthographic = true;
        cam.orthographicSize = 5.4f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = Color.black;

        cameraGO.AddComponent<UniversalAdditionalCameraData>();
        cameraGO.AddComponent<AudioListener>();

        // 3. Tạo EventSystem đúng chuẩn Input Module của dự án Unity 6
        GameObject eventSystemGO = new GameObject("EventSystem");
        eventSystemGO.AddComponent<EventSystem>();
#if ENABLE_INPUT_SYSTEM
        InputSystemUIInputModule inputModule = eventSystemGO.AddComponent<InputSystemUIInputModule>();
        inputModule.AssignDefaultActions();
#else
        eventSystemGO.AddComponent<StandaloneInputModule>();
#endif

        // 4. Dựng toàn bộ CreditsCanvas + UI + nối tham chiếu vào CreditsController
        GameObject creditsCanvas = BuildCreditsCanvas(projectFont, theme, fallbackBgmClip);

        // 5. Lưu Scene vào Assets/Scenes/CreditsScene.unity
        EnsureFolderExists(ScenesFolderPath);
        bool saved = EditorSceneManager.SaveScene(newScene, CreditsScenePath);
        if (!saved)
        {
            Debug.LogError($"[CreditsSceneSetupUtility] Không thể lưu Scene tại '{CreditsScenePath}'.");
            return;
        }

        AssetDatabase.Refresh();

        // 6. Tự động đăng ký CreditsScene vào EditorBuildSettings.scenes nếu chưa có
        bool addedToBuild = RegisterCreditsSceneInBuildSettings();

        Selection.activeGameObject = creditsCanvas;
        LogSetupSummary(projectFont, fallbackBgmClip, addedToBuild);
    }

    // ================= DỰNG CÂY UI CREDITS CANVAS =================

    private static GameObject BuildCreditsCanvas(TMP_FontAsset fontAsset, UIThemeSO theme, AudioClip fallbackBgmClip)
    {
        int uiLayer = GetUILayer();

        Color accentColor = theme != null ? theme.accentColor : FallbackAccentColor;
        Color borderColor = theme != null ? theme.borderColor : FallbackBorderColor;
        Color primaryTextColor = theme != null ? theme.textPrimaryColor : FallbackPrimaryTextColor;
        Color mutedTextColor = theme != null ? theme.textMutedColor : FallbackMutedTextColor;

        GameObject canvasGO = CreateUIObject("CreditsCanvas", null, uiLayer);
        Canvas canvas = canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 0;

        UnityEngine.UI.CanvasScaler scaler = canvasGO.AddComponent<UnityEngine.UI.CanvasScaler>();
        scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = UnityEngine.UI.CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        canvasGO.AddComponent<UnityEngine.UI.GraphicRaycaster>();
        CreditsController controller = canvasGO.AddComponent<CreditsController>();

        // AudioSource dự phòng trên child riêng để test trực tiếp CreditsScene độc lập
        GameObject audioChildGO = new GameObject("FallbackBgmSource");
        audioChildGO.transform.SetParent(canvasGO.transform, false);
        AudioSource fallbackSource = audioChildGO.AddComponent<AudioSource>();
        fallbackSource.playOnAwake = false;
        fallbackSource.loop = true;
        fallbackSource.spatialBlend = 0f;

        // 1. Nền đen toàn màn hình (Raycast = false)
        GameObject bgPanel = CreateUIObject("BackgroundPanel", canvasGO.transform, uiLayer);
        StretchFull(bgPanel.GetComponent<RectTransform>());
        UnityEngine.UI.Image bgImage = bgPanel.AddComponent<UnityEngine.UI.Image>();
        bgImage.color = Color.black;
        bgImage.raycastTarget = false;

        // 2. Pha 1 — Viewport + Khối TextMeshPro cuộn danh sách tên
        GameObject viewportGO = CreateUIObject("CreditsViewport", canvasGO.transform, uiLayer);
        RectTransform viewportRect = viewportGO.GetComponent<RectTransform>();
        StretchFull(viewportRect);
        viewportGO.AddComponent<UnityEngine.UI.RectMask2D>();

        CanvasGroup viewportCanvasGroup = viewportGO.AddComponent<CanvasGroup>();
        viewportCanvasGroup.alpha = 1f;
        viewportCanvasGroup.interactable = false;
        viewportCanvasGroup.blocksRaycasts = false;

        GameObject scrollTextGO = CreateUIObject("CreditsScrollText", viewportGO.transform, uiLayer);
        RectTransform scrollTextRect = scrollTextGO.GetComponent<RectTransform>();
        scrollTextRect.anchorMin = new Vector2(0.08f, 0.5f);
        scrollTextRect.anchorMax = new Vector2(0.92f, 0.5f);
        scrollTextRect.pivot = new Vector2(0.5f, 1f);
        scrollTextRect.anchoredPosition = new Vector2(0f, -588f);
        scrollTextRect.sizeDelta = new Vector2(0f, 1200f);

        TextMeshProUGUI creditsText = CreateTMPText(
            scrollTextGO,
            "VỌNG NGUYỆT: MỘNG TÀN\n\n(Danh sách Credit sẽ được nạp từ Resources/Data/Credits/credits_ending.json khi chạy)",
            36f,
            FontStyles.Normal,
            TextAlignmentOptions.Top,
            primaryTextColor,
            fontAsset
        );
        creditsText.lineSpacing = 14f;
        creditsText.textWrappingMode = TextWrappingModes.Normal;
        creditsText.richText = true;

        // 3. Pha 2 — Panel Thông điệp cuối ở chính giữa màn hình (CanvasGroup mặc định alpha = 0)
        GameObject finalPanelGO = CreateUIObject("FinalMessagePanel", canvasGO.transform, uiLayer);
        StretchFull(finalPanelGO.GetComponent<RectTransform>());
        CanvasGroup finalMessageCanvasGroup = finalPanelGO.AddComponent<CanvasGroup>();
        finalMessageCanvasGroup.alpha = 0f;
        finalMessageCanvasGroup.interactable = false;
        finalMessageCanvasGroup.blocksRaycasts = false;

        Color dividerColor = new Color(accentColor.r, accentColor.g, accentColor.b, 0.42f);
        CreateHorizontalDivider("TopDivider", finalPanelGO.transform, 0.72f, dividerColor, uiLayer);
        CreateHorizontalDivider("BottomDivider", finalPanelGO.transform, 0.24f, dividerColor, uiLayer);

        GameObject finalMsgTextGO = CreateUIObject("FinalMessageText", finalPanelGO.transform, uiLayer);
        RectTransform finalMsgRect = finalMsgTextGO.GetComponent<RectTransform>();
        finalMsgRect.anchorMin = new Vector2(0.10f, 0.26f);
        finalMsgRect.anchorMax = new Vector2(0.90f, 0.70f);
        finalMsgRect.offsetMin = Vector2.zero;
        finalMsgRect.offsetMax = Vector2.zero;
        finalMsgRect.pivot = new Vector2(0.5f, 0.5f);

        TextMeshProUGUI finalMessageText = CreateTMPText(
            finalMsgTextGO,
            "Giấc mộng đã tàn, nhưng cơn ác mộng thực sự chỉ mới bắt đầu...",
            40f,
            FontStyles.Normal,
            TextAlignmentOptions.Center,
            primaryTextColor,
            fontAsset
        );
        finalMessageText.enableAutoSizing = true;
        finalMessageText.fontSizeMin = 24f;
        finalMessageText.fontSizeMax = 44f;
        finalMessageText.lineSpacing = 18f;
        finalMessageText.textWrappingMode = TextWrappingModes.Normal;
        finalMessageText.richText = true;

        // Dòng gợi ý nhỏ phía dưới màn hình thông điệp cuối
        GameObject continueHintGO = CreateUIObject("ContinueHintText", finalPanelGO.transform, uiLayer);
        RectTransform hintRect = continueHintGO.GetComponent<RectTransform>();
        hintRect.anchorMin = new Vector2(0.08f, 0.07f);
        hintRect.anchorMax = new Vector2(0.92f, 0.14f);
        hintRect.offsetMin = Vector2.zero;
        hintRect.offsetMax = Vector2.zero;
        hintRect.pivot = new Vector2(0.5f, 0.5f);

        CanvasGroup continueHintCanvasGroup = continueHintGO.AddComponent<CanvasGroup>();
        continueHintCanvasGroup.alpha = 0f;
        continueHintCanvasGroup.interactable = false;
        continueHintCanvasGroup.blocksRaycasts = false;

        TextMeshProUGUI continueHintText = CreateTMPText(
            continueHintGO,
            "Nhấn bất kỳ để quay về Màn hình chính",
            22f,
            FontStyles.Italic,
            TextAlignmentOptions.Center,
            mutedTextColor,
            fontAsset
        );
        continueHintText.textWrappingMode = TextWrappingModes.Normal;

        // 4. Nút Skip ở góc dưới phải (có CanvasGroup, ẩn & khóa mặc định)
        GameObject skipBtnGO = CreateUIObject("SkipButton", canvasGO.transform, uiLayer);
        RectTransform skipRect = skipBtnGO.GetComponent<RectTransform>();
        skipRect.anchorMin = new Vector2(1f, 0f);
        skipRect.anchorMax = new Vector2(1f, 0f);
        skipRect.pivot = new Vector2(1f, 0f);
        skipRect.anchoredPosition = new Vector2(-44f, 36f);
        skipRect.sizeDelta = new Vector2(288f, 58f);

        UnityEngine.UI.Image skipBg = skipBtnGO.AddComponent<UnityEngine.UI.Image>();
        skipBg.color = Color.white;
        skipBg.raycastTarget = true;

        UnityEngine.UI.Outline skipOutline = skipBtnGO.AddComponent<UnityEngine.UI.Outline>();
        skipOutline.effectColor = borderColor;
        skipOutline.effectDistance = new Vector2(1.5f, -1.5f);

        UnityEngine.UI.Button skipButton = skipBtnGO.AddComponent<UnityEngine.UI.Button>();
        skipButton.targetGraphic = skipBg;
        skipButton.transition = UnityEngine.UI.Selectable.Transition.ColorTint;
        skipButton.colors = theme != null ? theme.CreateButtonColorBlock() : CreateFallbackButtonColorBlock();
        skipButton.interactable = false;

        skipBtnGO.AddComponent<UIButtonSound>();

        CanvasGroup skipCanvasGroup = skipBtnGO.AddComponent<CanvasGroup>();
        skipCanvasGroup.alpha = 0f;
        skipCanvasGroup.interactable = false;
        skipCanvasGroup.blocksRaycasts = false;

        // Thanh tiến trình nhấn giữ Space / Escape 1.2s (không cần Sprite, scale theo trục X 0-GC)
        GameObject progressBarGO = CreateUIObject("HoldProgressFill", skipBtnGO.transform, uiLayer);
        RectTransform progressRect = progressBarGO.GetComponent<RectTransform>();
        progressRect.anchorMin = new Vector2(0f, 0f);
        progressRect.anchorMax = new Vector2(1f, 0f);
        progressRect.pivot = new Vector2(0f, 0f);
        progressRect.anchoredPosition = Vector2.zero;
        progressRect.sizeDelta = new Vector2(0f, 5f);
        progressRect.localScale = new Vector3(0f, 1f, 1f);

        UnityEngine.UI.Image progressImage = progressBarGO.AddComponent<UnityEngine.UI.Image>();
        progressImage.color = accentColor;
        progressImage.raycastTarget = false;

        GameObject skipLabelGO = CreateUIObject("Label", skipBtnGO.transform, uiLayer);
        RectTransform skipLabelRect = skipLabelGO.GetComponent<RectTransform>();
        StretchFull(skipLabelRect);
        skipLabelRect.offsetMin = new Vector2(12f, 6f);
        skipLabelRect.offsetMax = new Vector2(-12f, -4f);

        TextMeshProUGUI skipLabel = CreateTMPText(
            skipLabelGO,
            "BỎ QUA  [Giữ Space / Esc]",
            19f,
            FontStyles.Bold,
            TextAlignmentOptions.Center,
            primaryTextColor,
            fontAsset
        );
        skipLabel.enableAutoSizing = true;
        skipLabel.fontSizeMin = 14f;
        skipLabel.fontSizeMax = 20f;

        // 5. Lớp phủ đen FadeOverlay đặt cuối cùng trong Hierarchy để phủ trên toàn bộ giao diện
        GameObject fadeOverlayGO = CreateUIObject("FadeOverlay", canvasGO.transform, uiLayer);
        StretchFull(fadeOverlayGO.GetComponent<RectTransform>());
        UnityEngine.UI.Image fadeImage = fadeOverlayGO.AddComponent<UnityEngine.UI.Image>();
        fadeImage.color = Color.black;
        fadeImage.raycastTarget = true;

        CanvasGroup fadeOverlayCanvasGroup = fadeOverlayGO.AddComponent<CanvasGroup>();
        fadeOverlayCanvasGroup.alpha = 1f;
        fadeOverlayCanvasGroup.interactable = false;
        fadeOverlayCanvasGroup.blocksRaycasts = true;

        // 6. Gắn & nối toàn bộ tham chiếu [SerializeField] vào CreditsController
        SerializedObject controllerSO = new SerializedObject(controller);
        AssignObjectReference(controllerSO, "creditsViewportRect", viewportRect);
        AssignObjectReference(controllerSO, "creditsViewportCanvasGroup", viewportCanvasGroup);
        AssignObjectReference(controllerSO, "creditsContentRect", scrollTextRect);
        AssignObjectReference(controllerSO, "creditsText", creditsText);
        AssignObjectReference(controllerSO, "skipButton", skipButton);
        AssignObjectReference(controllerSO, "skipCanvasGroup", skipCanvasGroup);
        AssignObjectReference(controllerSO, "skipHoldProgressRect", progressRect);
        AssignObjectReference(controllerSO, "finalMessageCanvasGroup", finalMessageCanvasGroup);
        AssignObjectReference(controllerSO, "finalMessageText", finalMessageText);
        AssignObjectReference(controllerSO, "continueHintCanvasGroup", continueHintCanvasGroup);
        AssignObjectReference(controllerSO, "continueHintText", continueHintText);
        AssignObjectReference(controllerSO, "fadeOverlayCanvasGroup", fadeOverlayCanvasGroup);
        AssignObjectReference(controllerSO, "fallbackCreditsBgm", fallbackBgmClip);
        AssignObjectReference(controllerSO, "fallbackBgmSource", fallbackSource);
        controllerSO.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(controller);

        return canvasGO;
    }

    // ================= ĐĂNG KÝ CREDITSSCENE VÀO BUILD SETTINGS =================

    private static bool RegisterCreditsSceneInBuildSettings()
    {
        EditorBuildSettingsScene[] existingScenes = EditorBuildSettings.scenes;
        List<EditorBuildSettingsScene> updatedList = new List<EditorBuildSettingsScene>(
            existingScenes != null ? existingScenes.Length + 1 : 1
        );

        bool alreadyRegistered = false;
        if (existingScenes != null)
        {
            for (int i = 0; i < existingScenes.Length; i++)
            {
                EditorBuildSettingsScene entry = existingScenes[i];
                if (entry == null || string.IsNullOrEmpty(entry.path))
                {
                    continue;
                }

                string normalized = entry.path.Replace('\\', '/');
                if (string.Equals(normalized, CreditsScenePath, StringComparison.OrdinalIgnoreCase))
                {
                    if (!alreadyRegistered)
                    {
                        updatedList.Add(new EditorBuildSettingsScene(CreditsScenePath, true));
                        alreadyRegistered = true;
                    }
                    continue;
                }

                updatedList.Add(entry);
            }
        }

        if (!alreadyRegistered)
        {
            updatedList.Add(new EditorBuildSettingsScene(CreditsScenePath, true));
        }

        EditorBuildSettings.scenes = updatedList.ToArray();
        return !alreadyRegistered;
    }

    // ================= TÌM FONT TIẾNG VIỆT & NHẠC NỀN CREDIT =================

    private static AudioClip FindCreditsFallbackBgmClip()
    {
        // Ưu tiên BGM_Epilogue.wav (nhạc kết trầm mặc dùng chung cho Epilogue / Ending trong AudioLibrary_Chapter1)
        AudioClip preferred = AssetDatabase.LoadAssetAtPath<AudioClip>(DefaultFallbackBgmPath);
        if (preferred != null)
        {
            return preferred;
        }

        string[] fallbackPaths =
        {
            "Assets/Audio/BGM/BGM_MainMenu.wav",
            "Assets/Audio/BGM/BGM_Mansion_Calm.wav"
        };

        for (int i = 0; i < fallbackPaths.Length; i++)
        {
            AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(fallbackPaths[i]);
            if (clip != null)
            {
                return clip;
            }
        }

        return null;
    }

    private static TMP_FontAsset FindProjectVietnameseTMPFont(Scene activeScene)
    {
        // Ưu tiên 1: Lấy đúng font tiếng Việt đang dùng trong Scene đang mở (DialogueCanvas, MainMenuCanvas, ...)
        if (activeScene.IsValid())
        {
            string[] priorityCanvases = { "DialogueCanvas", "MainMenuCanvas", "InventoryCanvas", "KeypadCanvas", "PauseCanvas" };
            for (int i = 0; i < priorityCanvases.Length; i++)
            {
                List<GameObject> matches = FindSceneObjectsByName(activeScene, priorityCanvases[i]);
                for (int j = 0; j < matches.Count; j++)
                {
                    TMP_FontAsset font = ExtractFirstFont(matches[j]);
                    if (font != null)
                    {
                        return font;
                    }
                }
            }

            GameObject[] roots = activeScene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                TMP_FontAsset font = ExtractFirstFont(roots[i]);
                if (font != null)
                {
                    return font;
                }
            }
        }

        // Ưu tiên 2: Quét toàn bộ TMP_FontAsset trong Assets (bỏ qua Examples & Extras), ưu tiên font tùy chỉnh tiếng Việt trước LiberationSans
        string[] guids = AssetDatabase.FindAssets("t:TMP_FontAsset", new[] { "Assets" });
        TMP_FontAsset liberationPrimary = null;
        TMP_FontAsset firstValidAsset = null;

        for (int i = 0; i < guids.Length; i++)
        {
            string assetPath = AssetDatabase.GUIDToAssetPath(guids[i]).Replace('\\', '/');
            if (assetPath.IndexOf("Examples & Extras", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                continue;
            }

            if (assetPath.IndexOf("Fallback", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                continue;
            }

            TMP_FontAsset loaded = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(assetPath);
            if (loaded == null)
            {
                continue;
            }

            if (firstValidAsset == null)
            {
                firstValidAsset = loaded;
            }

            if (assetPath.IndexOf("LiberationSans", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                if (liberationPrimary == null)
                {
                    liberationPrimary = loaded;
                }
                continue;
            }

            return loaded;
        }

        if (liberationPrimary != null)
        {
            return liberationPrimary;
        }

        if (firstValidAsset != null)
        {
            return firstValidAsset;
        }

        return TMP_Settings.defaultFontAsset;
    }

    private static TMP_FontAsset ExtractFirstFont(GameObject root)
    {
        if (root == null)
        {
            return null;
        }

        TMP_Text[] texts = root.GetComponentsInChildren<TMP_Text>(true);
        for (int i = 0; i < texts.Length; i++)
        {
            if (texts[i] != null && texts[i].font != null)
            {
                return texts[i].font;
            }
        }

        return null;
    }

    private static void CreateHorizontalDivider(string name, Transform parent, float anchorY, Color color, int uiLayer)
    {
        GameObject divGO = CreateUIObject(name, parent, uiLayer);
        RectTransform rect = divGO.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.34f, anchorY);
        rect.anchorMax = new Vector2(0.66f, anchorY);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = new Vector2(0f, 2f);

        UnityEngine.UI.Image img = divGO.AddComponent<UnityEngine.UI.Image>();
        img.color = color;
        img.raycastTarget = false;
    }

    private static UnityEngine.UI.ColorBlock CreateFallbackButtonColorBlock()
    {
        UnityEngine.UI.ColorBlock cb = UnityEngine.UI.ColorBlock.defaultColorBlock;
        cb.normalColor = FallbackPanelSoftColor;
        cb.highlightedColor = FallbackHoverColor;
        cb.pressedColor = FallbackPressedColor;
        cb.selectedColor = FallbackHoverColor;
        cb.disabledColor = new Color(0.078f, 0.071f, 0.063f, 0.55f);
        cb.colorMultiplier = 1f;
        cb.fadeDuration = 0.08f;
        return cb;
    }

    private static GameObject CreateUIObject(string name, Transform parent, int uiLayer)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.layer = uiLayer;
        if (parent != null)
        {
            go.transform.SetParent(parent, false);
        }

        return go;
    }

    private static TextMeshProUGUI CreateTMPText(
        GameObject target,
        string content,
        float fontSize,
        FontStyles fontStyle,
        TextAlignmentOptions alignment,
        Color color,
        TMP_FontAsset fontAsset)
    {
        TextMeshProUGUI tmp = target.AddComponent<TextMeshProUGUI>();
        if (fontAsset != null)
        {
            tmp.font = fontAsset;
        }

        tmp.text = content;
        tmp.fontSize = fontSize;
        tmp.fontStyle = fontStyle;
        tmp.alignment = alignment;
        tmp.color = color;
        tmp.raycastTarget = false;
        return tmp;
    }

    private static void StretchFull(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        rect.pivot = new Vector2(0.5f, 0.5f);
    }

    private static void EnsureFolderExists(string folderPath)
    {
        if (AssetDatabase.IsValidFolder(folderPath))
        {
            return;
        }

        string[] parts = folderPath.Split('/');
        string current = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = $"{current}/{parts[i]}";
            if (!AssetDatabase.IsValidFolder(next))
            {
                AssetDatabase.CreateFolder(current, parts[i]);
            }

            current = next;
        }
    }

    private static List<GameObject> FindSceneObjectsByName(Scene scene, string targetName)
    {
        List<GameObject> matches = new List<GameObject>();
        GameObject[] roots = scene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            Transform[] children = roots[i].GetComponentsInChildren<Transform>(true);
            for (int j = 0; j < children.Length; j++)
            {
                if (string.Equals(children[j].name, targetName, StringComparison.Ordinal))
                {
                    matches.Add(children[j].gameObject);
                }
            }
        }

        return matches;
    }

    private static void AssignObjectReference(SerializedObject serializedObject, string propertyName, UnityEngine.Object value)
    {
        SerializedProperty prop = serializedObject.FindProperty(propertyName);
        if (prop == null)
        {
            Debug.LogError($"[CreditsSceneSetupUtility] Không tìm thấy SerializedProperty '{propertyName}' trên '{serializedObject.targetObject.GetType().Name}'.");
            return;
        }

        prop.objectReferenceValue = value;
    }

    private static int GetUILayer()
    {
        int layer = LayerMask.NameToLayer("UI");
        return layer >= 0 ? layer : 5;
    }

    private static void LogSetupSummary(TMP_FontAsset fontAsset, AudioClip fallbackBgmClip, bool addedToBuild)
    {
        StringBuilder sb = new StringBuilder(512);
        sb.AppendLine($"[CreditsSceneSetupUtility] Đã tạo thành công Scene '{CreditsScenePath}'.");
        sb.AppendLine($"- Font tiếng Việt TMP gắn sẵn: {(fontAsset != null ? fontAsset.name : "TMP Default")}");
        sb.AppendLine($"- Nhạc dự phòng (fallbackCreditsBgm): {(fallbackBgmClip != null ? fallbackBgmClip.name : "(chưa có — có thể kéo tay vào CreditsController)")}");
        sb.AppendLine($"- EditorBuildSettings: {(addedToBuild ? "Đã đăng ký mới CreditsScene.unity" : "CreditsScene.unity đã tồn tại & được bật Enabled")}");
        sb.AppendLine("Danh sách Scene hiện tại trong Build Settings:");

        EditorBuildSettingsScene[] scenes = EditorBuildSettings.scenes;
        for (int i = 0; i < scenes.Length; i++)
        {
            sb.AppendLine($"  [{i}] {scenes[i].path} (Enabled: {scenes[i].enabled})");
        }

        Debug.Log(sb.ToString());
    }
}
#endif
