using System;
using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Công cụ Unity Editor dựng (hoặc cập nhật) Popup nhập tên nhân vật (NameInputCanvas)
/// trong Assets/Scenes/MainMenu.unity bằng uGUI + TextMeshPro (tuyệt đối không dùng UI Toolkit).
/// Áp dụng cấu trúc Sibling (BackdropCloseButton và NameInputWindow là anh em) để chặn triệt để Event Bubbling.
/// </summary>
public static class NameInputSetupGenerator
{
    private const string MainMenuScenePath = "Assets/Scenes/MainMenu.unity";
    private const string NameInputCanvasName = "NameInputCanvas";

    private const string BuiltinSquareV2Path = "Packages/com.unity.2d.sprite/Editor/ObjectMenuCreation/DefaultAssets/Textures/v2/Square.png";
    private const string BuiltinSquareV1Path = "Packages/com.unity.2d.sprite/Editor/ObjectMenuCreation/DefaultAssets/Textures/Square.png";

    // Bảng màu tối ánh trăng đồng bộ với SettingsCanvas và MainMenuCanvas
    private static readonly Color BackdropDimColor = new Color(0.00f, 0.00f, 0.00f, 0.76f);
    private static readonly Color WindowBgColor = new Color(0.08f, 0.10f, 0.16f, 0.98f);
    private static readonly Color InputBgColor = new Color(0.13f, 0.16f, 0.24f, 1.00f);
    private static readonly Color BorderSubtleColor = new Color(0.55f, 0.65f, 0.84f, 0.50f);
    private static readonly Color InputBorderColor = new Color(0.45f, 0.64f, 0.90f, 0.75f);
    private static readonly Color PrimaryTextColor = new Color(0.96f, 0.94f, 0.89f, 1.00f);
    private static readonly Color SecondaryTextColor = new Color(0.78f, 0.82f, 0.90f, 1.00f);
    private static readonly Color PlaceholderTextColor = new Color(0.60f, 0.65f, 0.75f, 0.75f);
    private static readonly Color ErrorTextColor = new Color(1.00f, 0.48f, 0.48f, 1.00f);
    private static readonly Color SelectionHighlightColor = new Color(0.24f, 0.58f, 0.88f, 0.45f);
    private static readonly Color CancelButtonColor = new Color(0.32f, 0.35f, 0.44f, 1.00f);
    private static readonly Color ConfirmButtonColor = new Color(0.20f, 0.52f, 0.76f, 1.00f);

    [MenuItem("Vong Nguyet/UI/Generate Name Input Popup (MainMenu)")]
    public static void GenerateNameInputPopupInMainMenu()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
        {
            return;
        }

        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(MainMenuScenePath) == null)
        {
            Debug.LogError($"[NameInputSetupGenerator] Không tìm thấy Scene '{MainMenuScenePath}'.");
            return;
        }

        string originalScenePath = SceneManager.GetActiveScene().path;
        TMP_FontAsset fallbackFont = FindProjectTMPFont(SceneManager.GetActiveScene());
        Sprite squareSprite = LoadSquareSprite();

        Scene mainMenuScene = EditorSceneManager.OpenScene(MainMenuScenePath, OpenSceneMode.Single);
        if (!mainMenuScene.IsValid())
        {
            Debug.LogError($"[NameInputSetupGenerator] Không thể mở Scene '{MainMenuScenePath}'.");
            return;
        }

        TMP_FontAsset fontAsset = FindProjectTMPFont(mainMenuScene) ?? fallbackFont;
        BuildOrReplaceNameInputCanvas(mainMenuScene, fontAsset, squareSprite);

        EditorSceneManager.MarkSceneDirty(mainMenuScene);
        EditorSceneManager.SaveScene(mainMenuScene);
        AssetDatabase.SaveAssets();

        // Mở lại đúng Scene ban đầu của người dùng sau khi hoàn tất cập nhật MainMenu.unity
        if (!string.IsNullOrEmpty(originalScenePath)
            && !string.Equals(originalScenePath, MainMenuScenePath, StringComparison.OrdinalIgnoreCase)
            && File.Exists(GetFullProjectPath(originalScenePath)))
        {
            EditorSceneManager.OpenScene(originalScenePath, OpenSceneMode.Single);
        }

        Debug.Log(
            $"[NameInputSetupGenerator] Đã dựng & lưu thành công '{NameInputCanvasName}' (sortingOrder = 92) trong '{MainMenuScenePath}'!" +
            $"\n- Font tiếng Việt: {(fontAsset != null ? fontAsset.name : "Mặc định TMP")}" +
            $"\n- Cấu trúc Sibling: BackdropCloseButton (dưới) + NameInputWindow (trên) chống Event Bubbling."
        );
    }

    // ================= DỰNG NAMEINPUTCANVAS (uGUI + TEXTMESHPRO) =================

    private static void BuildOrReplaceNameInputCanvas(Scene scene, TMP_FontAsset fontAsset, Sprite squareSprite)
    {
        List<GameObject> existing = FindSceneObjectsByName(scene, NameInputCanvasName);
        for (int i = 0; i < existing.Count; i++)
        {
            if (existing[i] != null)
            {
                UnityEngine.Object.DestroyImmediate(existing[i]);
            }
        }

        int uiLayer = GetUILayer();

        // Root NameInputCanvas luôn Active ở cấp Root Scene để Awake() khởi tạo Singleton NameInputPopupController.Instance
        GameObject canvasGO = CreateUIObject(NameInputCanvasName, null, uiLayer);
        SceneManager.MoveGameObjectToScene(canvasGO, scene);

        Canvas canvas = canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        // Nằm trên MainMenuCanvas & SettingsCanvas (90), dưới TransitionCanvas (100)
        canvas.sortingOrder = 92;

        CanvasScaler scaler = canvasGO.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        canvasGO.AddComponent<GraphicRaycaster>();
        NameInputPopupController controller = canvasGO.AddComponent<NameInputPopupController>();

        // NameInputPanelRoot CHỈ làm container bật/tắt cả bảng (KHÔNG gắn Image hay Button để tránh uGUI Event Bubbling)
        GameObject panelRoot = CreateUIObject("NameInputPanelRoot", canvasGO.transform, uiLayer);
        StretchFull(panelRoot.GetComponent<RectTransform>());

        // Sibling 1 (đứng trước — lớp dưới): BackdropCloseButton phủ toàn màn hình nhận click đóng nhanh
        // Đặt thành anh em (Sibling) với NameInputWindow để click/chạm bên trong cửa sổ không nổi bọt (Event Bubbling) lên nút nền tối
        GameObject backdropGO = CreateUIObject("BackdropCloseButton", panelRoot.transform, uiLayer);
        StretchFull(backdropGO.GetComponent<RectTransform>());
        Image backdropImg = backdropGO.AddComponent<Image>();
        if (squareSprite != null) backdropImg.sprite = squareSprite;
        backdropImg.color = BackdropDimColor;
        backdropImg.raycastTarget = true;

        Button backdropCloseButton = backdropGO.AddComponent<Button>();
        backdropCloseButton.targetGraphic = backdropImg;
        backdropCloseButton.transition = Selectable.Transition.None;

        // Sibling 2 (đứng sau — lớp trên, KHÔNG phải con của BackdropCloseButton): NameInputWindow căn giữa 860 x 480
        GameObject windowGO = CreateUIObject("NameInputWindow", panelRoot.transform, uiLayer);
        RectTransform windowRect = windowGO.GetComponent<RectTransform>();
        windowRect.anchorMin = new Vector2(0.5f, 0.5f);
        windowRect.anchorMax = new Vector2(0.5f, 0.5f);
        windowRect.pivot = new Vector2(0.5f, 0.5f);
        windowRect.anchoredPosition = Vector2.zero;
        windowRect.sizeDelta = new Vector2(860f, 480f);

        Image windowBg = windowGO.AddComponent<Image>();
        if (squareSprite != null) windowBg.sprite = squareSprite;
        windowBg.color = WindowBgColor;
        windowBg.raycastTarget = true; // Chặn mọi tia Raycast xuyên xuống BackdropCloseButton

        Outline windowOutline = windowGO.AddComponent<Outline>();
        windowOutline.effectColor = BorderSubtleColor;
        windowOutline.effectDistance = new Vector2(2f, -2f);

        // 1. Tiêu đề: "NHẬP TÊN NHÂN VẬT" (cỡ 36)
        GameObject titleGO = CreateUIObject("TitleText", windowGO.transform, uiLayer);
        RectTransform titleRect = titleGO.GetComponent<RectTransform>();
        titleRect.anchorMin = new Vector2(0.5f, 1f);
        titleRect.anchorMax = new Vector2(0.5f, 1f);
        titleRect.pivot = new Vector2(0.5f, 1f);
        titleRect.anchoredPosition = new Vector2(0f, -38f);
        titleRect.sizeDelta = new Vector2(760f, 52f);
        CreateTMPText(titleGO, "NHẬP TÊN NHÂN VẬT", 36f, FontStyles.Bold, TextAlignmentOptions.Center, PrimaryTextColor, fontAsset);

        // 2. Dòng mô tả nhỏ (cỡ 22)
        GameObject descGO = CreateUIObject("DescriptionText", windowGO.transform, uiLayer);
        RectTransform descRect = descGO.GetComponent<RectTransform>();
        descRect.anchorMin = new Vector2(0.5f, 1f);
        descRect.anchorMax = new Vector2(0.5f, 1f);
        descRect.pivot = new Vector2(0.5f, 1f);
        descRect.anchoredPosition = new Vector2(0f, -104f);
        descRect.sizeDelta = new Vector2(760f, 44f);
        TMP_Text descTmp = CreateTMPText(
            descGO,
            "Tên này sẽ xuất hiện trong các đoạn hội thoại (2–16 ký tự).",
            22f,
            FontStyles.Normal,
            TextAlignmentOptions.Center,
            SecondaryTextColor,
            fontAsset
        );
        descTmp.textWrappingMode = TextWrappingModes.Normal;

        // 3. Ô nhập TMP_InputField chuẩn uGUI (cao 76px, Text Area + RectMask2D + Placeholder + Text)
        TMP_InputField nameInputField = CreateNameInputField(
            "NameInputField",
            windowGO.transform,
            anchoredY: -182f,
            width: 740f,
            height: 76f,
            fontAsset: fontAsset,
            squareSprite: squareSprite,
            uiLayer: uiLayer
        );

        // 4. Dòng ErrorText (màu đỏ nhạt, cỡ 20)
        GameObject errorGO = CreateUIObject("ErrorText", windowGO.transform, uiLayer);
        RectTransform errorRect = errorGO.GetComponent<RectTransform>();
        errorRect.anchorMin = new Vector2(0.5f, 1f);
        errorRect.anchorMax = new Vector2(0.5f, 1f);
        errorRect.pivot = new Vector2(0.5f, 1f);
        errorRect.anchoredPosition = new Vector2(0f, -276f);
        errorRect.sizeDelta = new Vector2(740f, 48f);
        TMP_Text errorText = CreateTMPText(errorGO, string.Empty, 20f, FontStyles.Normal, TextAlignmentOptions.Center, ErrorTextColor, fontAsset);
        errorText.textWrappingMode = TextWrappingModes.Normal;
        errorGO.SetActive(false);

        // 5. Hàng 2 nút đáy (HorizontalLayoutGroup, cao 72px): "HỦY" và "BẮT ĐẦU"
        GameObject actionRow = CreateUIObject("ActionRow", windowGO.transform, uiLayer);
        RectTransform actionRect = actionRow.GetComponent<RectTransform>();
        actionRect.anchorMin = new Vector2(0.5f, 0f);
        actionRect.anchorMax = new Vector2(0.5f, 0f);
        actionRect.pivot = new Vector2(0.5f, 0f);
        actionRect.anchoredPosition = new Vector2(0f, 42f);
        actionRect.sizeDelta = new Vector2(740f, 72f);

        HorizontalLayoutGroup actionLayout = actionRow.AddComponent<HorizontalLayoutGroup>();
        actionLayout.spacing = 28f;
        actionLayout.childAlignment = TextAnchor.MiddleCenter;
        actionLayout.childControlWidth = true;
        actionLayout.childControlHeight = true;
        actionLayout.childForceExpandWidth = true;
        actionLayout.childForceExpandHeight = true;

        Button cancelButton = CreateStyledButton("CancelButton", actionRow.transform, "HỦY", 25f, CancelButtonColor, fontAsset, squareSprite, uiLayer);
        AddPreferredHeight(cancelButton.gameObject, 72f);

        Button confirmButton = CreateStyledButton("ConfirmButton", actionRow.transform, "BẮT ĐẦU", 25f, ConfirmButtonColor, fontAsset, squareSprite, uiLayer);
        AddPreferredHeight(confirmButton.gameObject, 72f);

        // Ẩn panelRoot mặc định khi chưa mở
        panelRoot.SetActive(false);

        // Nối chính xác toàn bộ [SerializeField] của NameInputPopupController.cs
        SerializedObject controllerSO = new SerializedObject(controller);
        AssignObjectReference(controllerSO, "panelRoot", panelRoot);
        AssignObjectReference(controllerSO, "nameInputField", nameInputField);
        AssignObjectReference(controllerSO, "errorText", errorText);
        AssignObjectReference(controllerSO, "confirmButton", confirmButton);
        AssignObjectReference(controllerSO, "cancelButton", cancelButton);
        AssignObjectReference(controllerSO, "backdropCloseButton", backdropCloseButton);
        controllerSO.ApplyModifiedPropertiesWithoutUndo();

        EditorUtility.SetDirty(controller);
    }

    private static TMP_InputField CreateNameInputField(
        string fieldName,
        Transform parent,
        float anchoredY,
        float width,
        float height,
        TMP_FontAsset fontAsset,
        Sprite squareSprite,
        int uiLayer)
    {
        GameObject inputGO = CreateUIObject(fieldName, parent, uiLayer);
        RectTransform inputRect = inputGO.GetComponent<RectTransform>();
        inputRect.anchorMin = new Vector2(0.5f, 1f);
        inputRect.anchorMax = new Vector2(0.5f, 1f);
        inputRect.pivot = new Vector2(0.5f, 1f);
        inputRect.anchoredPosition = new Vector2(0f, anchoredY);
        inputRect.sizeDelta = new Vector2(width, height);

        Image inputBg = inputGO.AddComponent<Image>();
        if (squareSprite != null) inputBg.sprite = squareSprite;
        inputBg.color = InputBgColor;
        inputBg.raycastTarget = true;

        Outline inputOutline = inputGO.AddComponent<Outline>();
        inputOutline.effectColor = InputBorderColor;
        inputOutline.effectDistance = new Vector2(1.5f, -1.5f);

        TMP_InputField inputField = inputGO.AddComponent<TMP_InputField>();
        inputField.targetGraphic = inputBg;

        // Text Area gắn RectMask2D chuẩn TMP_InputField
        GameObject textAreaGO = CreateUIObject("Text Area", inputGO.transform, uiLayer);
        RectTransform textAreaRect = textAreaGO.GetComponent<RectTransform>();
        textAreaRect.anchorMin = Vector2.zero;
        textAreaRect.anchorMax = Vector2.one;
        textAreaRect.offsetMin = new Vector2(22f, 10f);
        textAreaRect.offsetMax = new Vector2(-22f, -10f);

        RectMask2D rectMask = textAreaGO.AddComponent<RectMask2D>();
        rectMask.padding = new Vector4(-8f, -5f, -8f, -5f);

        // Placeholder
        GameObject placeholderGO = CreateUIObject("Placeholder", textAreaGO.transform, uiLayer);
        StretchFull(placeholderGO.GetComponent<RectTransform>());
        TextMeshProUGUI placeholderTmp = CreateTMPText(
            placeholderGO,
            "Nhập tên của bạn...",
            28f,
            FontStyles.Italic,
            TextAlignmentOptions.MidlineLeft,
            PlaceholderTextColor,
            fontAsset
        );
        placeholderTmp.textWrappingMode = TextWrappingModes.NoWrap;

        // Text nhập thực tế
        GameObject textGO = CreateUIObject("Text", textAreaGO.transform, uiLayer);
        StretchFull(textGO.GetComponent<RectTransform>());
        TextMeshProUGUI textTmp = CreateTMPText(
            textGO,
            string.Empty,
            28f,
            FontStyles.Normal,
            TextAlignmentOptions.MidlineLeft,
            PrimaryTextColor,
            fontAsset
        );
        textTmp.textWrappingMode = TextWrappingModes.NoWrap;
        textTmp.extraPadding = true;

        inputField.textViewport = textAreaRect;
        inputField.textComponent = textTmp;
        inputField.placeholder = placeholderTmp;
        if (fontAsset != null)
        {
            inputField.fontAsset = fontAsset;
        }

        inputField.pointSize = 28f;
        inputField.characterLimit = PlayerProfile.MaxNameLength;
        inputField.lineType = TMP_InputField.LineType.SingleLine;
        inputField.contentType = TMP_InputField.ContentType.Standard;
        inputField.caretWidth = 3;
        inputField.customCaretColor = true;
        inputField.caretColor = PrimaryTextColor;
        inputField.selectionColor = SelectionHighlightColor;

        return inputField;
    }

    // ================= HÀM TIỆN ÍCH CHUNG =================

    private static Button CreateStyledButton(
        string buttonName,
        Transform parent,
        string labelText,
        float fontSize,
        Color bgColor,
        TMP_FontAsset fontAsset,
        Sprite squareSprite,
        int uiLayer)
    {
        GameObject btnGO = CreateUIObject(buttonName, parent, uiLayer);

        Image btnImg = btnGO.AddComponent<Image>();
        if (squareSprite != null) btnImg.sprite = squareSprite;
        btnImg.color = bgColor;
        btnImg.raycastTarget = true;

        Outline outline = btnGO.AddComponent<Outline>();
        outline.effectColor = BorderSubtleColor;
        outline.effectDistance = new Vector2(1.5f, -1.5f);

        Button button = btnGO.AddComponent<Button>();
        button.targetGraphic = btnImg;
        ColorBlock colors = button.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1.12f, 1.14f, 1.18f, 1f);
        colors.pressedColor = new Color(0.84f, 0.86f, 0.90f, 1f);
        colors.disabledColor = new Color(0.55f, 0.58f, 0.64f, 0.42f);
        button.colors = colors;

        GameObject labelGO = CreateUIObject("Label", btnGO.transform, uiLayer);
        StretchFull(labelGO.GetComponent<RectTransform>());
        CreateTMPText(labelGO, labelText, fontSize, FontStyles.Bold, TextAlignmentOptions.Center, Color.white, fontAsset);

        return button;
    }

    private static void AddPreferredHeight(GameObject target, float height)
    {
        LayoutElement layoutElement = target.AddComponent<LayoutElement>();
        layoutElement.minHeight = height;
        layoutElement.preferredHeight = height;
    }

    private static Sprite LoadSquareSprite()
    {
        Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(BuiltinSquareV2Path);
        if (sprite != null) return sprite;

        sprite = AssetDatabase.LoadAssetAtPath<Sprite>(BuiltinSquareV1Path);
        if (sprite != null) return sprite;

        return AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Background.psd");
    }

    private static TMP_FontAsset FindProjectTMPFont(Scene activeScene)
    {
        if (activeScene.IsValid())
        {
            string[] priorityCanvases = { "MainMenuCanvas", "SettingsCanvas", "DialogueCanvas", "InventoryCanvas", "PauseCanvas" };
            for (int i = 0; i < priorityCanvases.Length; i++)
            {
                List<GameObject> canvases = FindSceneObjectsByName(activeScene, priorityCanvases[i]);
                for (int j = 0; j < canvases.Count; j++)
                {
                    TMP_FontAsset font = ExtractFirstFont(canvases[j]);
                    if (font != null) return font;
                }
            }

            GameObject[] roots = activeScene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                TMP_FontAsset font = ExtractFirstFont(roots[i]);
                if (font != null) return font;
            }
        }

        string[] guids = AssetDatabase.FindAssets("t:TMP_FontAsset", new[] { "Assets" });
        TMP_FontAsset fallbackAsset = null;
        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            TMP_FontAsset loaded = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
            if (loaded == null) continue;

            if (fallbackAsset == null) fallbackAsset = loaded;
            if (path.IndexOf("LiberationSans", StringComparison.OrdinalIgnoreCase) < 0)
            {
                return loaded;
            }
        }

        return fallbackAsset != null ? fallbackAsset : TMP_Settings.defaultFontAsset;
    }

    private static TMP_FontAsset ExtractFirstFont(GameObject root)
    {
        if (root == null) return null;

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

    private static string GetFullProjectPath(string assetPath)
    {
        string projectRoot = Path.GetDirectoryName(Application.dataPath);
        return Path.Combine(projectRoot ?? string.Empty, assetPath);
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
            Debug.LogError($"[NameInputSetupGenerator] Không tìm thấy SerializedProperty '{propertyName}' trên '{serializedObject.targetObject.GetType().Name}'.");
            return;
        }

        prop.objectReferenceValue = value;
    }

    private static int GetUILayer()
    {
        int layer = LayerMask.NameToLayer("UI");
        return layer >= 0 ? layer : 5;
    }
}
