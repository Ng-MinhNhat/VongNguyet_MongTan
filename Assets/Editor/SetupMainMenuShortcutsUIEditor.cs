#if UNITY_EDITOR
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Công cụ Unity Editor thêm nút 'PHÍM TẮT' và bảng ShortcutsPanel vào Scene MainMenu
/// đồng bộ 100% phong cách Detention và danh sách phím tắt từ PCInputBindings.ShortcutGuideEntries.
/// </summary>
public static class SetupMainMenuShortcutsUIEditor
{
    private const string ShortcutsButtonName = "ShortcutsButton";
    private const string ShortcutsPanelName = "ShortcutsPanel";
    private const string BackButtonName = "BackButton";

    private static readonly Color DimmerColor = new Color(0.039f, 0.035f, 0.031f, 0.80f);
    private static readonly Color PanelBgColor = new Color(0.095f, 0.084f, 0.073f, 0.96f);
    private static readonly Color PanelBorderColor = new Color(0.431f, 0.353f, 0.259f, 0.90f);
    private static readonly Color KeyGoldColor = new Color(0.9490196f, 0.72156864f, 0.29411766f, 1f); // #F2B84B
    private static readonly Color DescCreamColor = new Color(0.918f, 0.878f, 0.800f, 1f);
    private static readonly Color TitleGoldColor = new Color(0.761f, 0.576f, 0.294f, 1f);
    private static readonly Color RowDividerColor = new Color(0.431f, 0.353f, 0.259f, 0.35f);

    [MenuItem("Tools/Vọng Nguyệt/Setup MainMenu Shortcuts UI")]
    public static void SetupMainMenuShortcutsUI()
    {
        Scene activeScene = EditorSceneManager.GetActiveScene();
        if (!activeScene.IsValid())
        {
            Debug.LogWarning("[SetupMainMenuShortcutsUIEditor] Không có Scene hợp lệ nào đang mở.");
            return;
        }

        MainMenuController menuController = FindMainMenuControllerInScene(activeScene);
        if (menuController == null)
        {
            Debug.LogError("[SetupMainMenuShortcutsUIEditor] Không tìm thấy MainMenuController trên Scene hiện tại. Hãy mở Assets/Scenes/MainMenu.unity trước.");
            return;
        }

        SerializedObject controllerSO = new SerializedObject(menuController);
        Button settingsBtn = controllerSO.FindProperty("settingsButton")?.objectReferenceValue as Button;
        Button quitBtn = controllerSO.FindProperty("quitButton")?.objectReferenceValue as Button;

        if (settingsBtn == null || quitBtn == null)
        {
            Debug.LogError("[SetupMainMenuShortcutsUIEditor] MainMenuController chưa gán đủ settingsButton / quitButton.");
            return;
        }

        Transform buttonGroupTr = settingsBtn.transform.parent;
        Canvas mainCanvas = menuController.GetComponentInParent<Canvas>() ?? settingsBtn.GetComponentInParent<Canvas>();
        if (buttonGroupTr == null || mainCanvas == null)
        {
            Debug.LogError("[SetupMainMenuShortcutsUIEditor] Không tìm thấy ButtonGroup hoặc MainMenuCanvas.");
            return;
        }

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Setup MainMenu Shortcuts UI");
        int undoGroup = Undo.GetCurrentGroup();

        // 1. Nhân bản style SettingsButton để tạo ShortcutsButton nằm ngay dưới CÀI ĐẶT và trên THOÁT
        Transform oldBtn = buttonGroupTr.Find(ShortcutsButtonName);
        if (oldBtn != null)
        {
            Undo.DestroyObjectImmediate(oldBtn.gameObject);
        }

        GameObject shortcutsBtnGO = Object.Instantiate(settingsBtn.gameObject, buttonGroupTr, false);
        shortcutsBtnGO.name = ShortcutsButtonName;
        Undo.RegisterCreatedObjectUndo(shortcutsBtnGO, "Create MainMenu ShortcutsButton");

        int settingsIdx = settingsBtn.transform.GetSiblingIndex();
        shortcutsBtnGO.transform.SetSiblingIndex(settingsIdx + 1);

        Button shortcutsButton = shortcutsBtnGO.GetComponent<Button>();
        if (shortcutsButton != null)
        {
            shortcutsButton.onClick = new Button.ButtonClickedEvent();
        }

        TMP_Text shortcutsBtnLabel = shortcutsBtnGO.GetComponentInChildren<TMP_Text>(true);
        if (shortcutsBtnLabel != null)
        {
            shortcutsBtnLabel.text = "PHÍM TẮT";
            EditorUtility.SetDirty(shortcutsBtnLabel);
        }

        // Mở rộng chiều cao ButtonGroup đủ chứa 5 nút cân đối theo VerticalLayoutGroup
        RectTransform groupRt = buttonGroupTr.GetComponent<RectTransform>();
        if (groupRt != null && groupRt.sizeDelta.y < 460f)
        {
            Undo.RecordObject(groupRt, "Expand ButtonGroup Height for 5 Buttons");
            groupRt.sizeDelta = new Vector2(groupRt.sizeDelta.x, 470f);
            EditorUtility.SetDirty(groupRt);
        }

        // 2. Tạo bảng ShortcutsPanel phủ nền mờ + khung 720x560 đồng bộ 100% với PauseCanvas
        Transform oldPanel = mainCanvas.transform.Find(ShortcutsPanelName);
        if (oldPanel != null)
        {
            Undo.DestroyObjectImmediate(oldPanel.gameObject);
        }

        int uiLayer = mainCanvas.gameObject.layer;
        TMP_FontAsset sharedFont = ResolveSharedFont(mainCanvas.transform, shortcutsBtnLabel);

        GameObject panelRootGO = CreateUIObject(ShortcutsPanelName, mainCanvas.transform, uiLayer);
        Undo.RegisterCreatedObjectUndo(panelRootGO, "Create MainMenu ShortcutsPanel");
        StretchFull(panelRootGO.GetComponent<RectTransform>());

        // Đặt ngay dưới FadePanel (nếu có) để Fade chuyển Scene vẫn nằm trên cùng
        Transform fadePanel = mainCanvas.transform.Find("FadePanel");
        if (fadePanel != null)
        {
            panelRootGO.transform.SetSiblingIndex(fadePanel.GetSiblingIndex());
        }

        // Lớp nền tối chặn click xuyên xuống nút MainMenu phía sau
        Image dimmerImg = panelRootGO.AddComponent<Image>();
        dimmerImg.color = DimmerColor;
        dimmerImg.raycastTarget = true;

        // Khung bảng chính 720x560 giữa màn hình
        GameObject windowGO = CreateUIObject("ShortcutsWindow", panelRootGO.transform, uiLayer);
        RectTransform winRt = windowGO.GetComponent<RectTransform>();
        winRt.anchorMin = new Vector2(0.5f, 0.5f);
        winRt.anchorMax = new Vector2(0.5f, 0.5f);
        winRt.pivot = new Vector2(0.5f, 0.5f);
        winRt.anchoredPosition = Vector2.zero;
        winRt.sizeDelta = new Vector2(720f, 560f);

        Image winImg = windowGO.AddComponent<Image>();
        winImg.color = PanelBgColor;
        winImg.raycastTarget = true;

        Outline winOutline = windowGO.AddComponent<Outline>();
        winOutline.effectColor = PanelBorderColor;
        winOutline.effectDistance = new Vector2(1.5f, -1.5f);

        // Tiêu đề vàng PHÍM TẮT
        GameObject titleGO = CreateUIObject("TitleText", windowGO.transform, uiLayer);
        RectTransform titleRt = titleGO.GetComponent<RectTransform>();
        titleRt.anchorMin = new Vector2(0f, 1f);
        titleRt.anchorMax = new Vector2(1f, 1f);
        titleRt.pivot = new Vector2(0.5f, 1f);
        titleRt.anchoredPosition = new Vector2(0f, -24f);
        titleRt.sizeDelta = new Vector2(-60f, 44f);
        CreateTMP(titleGO, "PHÍM TẮT", 32f, FontStyles.Bold, TextAlignmentOptions.Center, TitleGoldColor, sharedFont);

        // Khối 2 cột đọc trực tiếp từ PCInputBindings.ShortcutGuideEntries (DRY)
        GameObject rowsRootGO = CreateUIObject("ShortcutsRows", windowGO.transform, uiLayer);
        RectTransform rowsRt = rowsRootGO.GetComponent<RectTransform>();
        rowsRt.anchorMin = Vector2.zero;
        rowsRt.anchorMax = Vector2.one;
        rowsRt.offsetMin = new Vector2(40f, 102f);
        rowsRt.offsetMax = new Vector2(-40f, -86f);

        VerticalLayoutGroup vlg = rowsRootGO.AddComponent<VerticalLayoutGroup>();
        vlg.spacing = 6f;
        vlg.childAlignment = TextAnchor.MiddleCenter;
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = true;

        var entries = PCInputBindings.ShortcutGuideEntries;
        for (int i = 0; i < entries.Length; i++)
        {
            GameObject rowGO = CreateUIObject($"ShortcutRow_{i + 1}", rowsRootGO.transform, uiLayer);

            GameObject leftGO = CreateUIObject("KeyText", rowGO.transform, uiLayer);
            RectTransform leftRt = leftGO.GetComponent<RectTransform>();
            leftRt.anchorMin = new Vector2(0f, 0f);
            leftRt.anchorMax = new Vector2(0.42f, 1f);
            leftRt.offsetMin = Vector2.zero;
            leftRt.offsetMax = new Vector2(-10f, 0f);
            CreateTMP(leftGO, entries[i].KeyLabel, 21f, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, KeyGoldColor, sharedFont);

            GameObject rightGO = CreateUIObject("DescText", rowGO.transform, uiLayer);
            RectTransform rightRt = rightGO.GetComponent<RectTransform>();
            rightRt.anchorMin = new Vector2(0.42f, 0f);
            rightRt.anchorMax = new Vector2(1f, 1f);
            rightRt.offsetMin = new Vector2(10f, 0f);
            rightRt.offsetMax = Vector2.zero;
            CreateTMP(rightGO, entries[i].Description, 20f, FontStyles.Normal, TextAlignmentOptions.MidlineLeft, DescCreamColor, sharedFont);

            if (i < entries.Length - 1)
            {
                GameObject divGO = CreateUIObject("Divider", rowGO.transform, uiLayer);
                RectTransform divRt = divGO.GetComponent<RectTransform>();
                divRt.anchorMin = new Vector2(0f, 0f);
                divRt.anchorMax = new Vector2(1f, 0f);
                divRt.pivot = new Vector2(0.5f, 0f);
                divRt.anchoredPosition = Vector2.zero;
                divRt.sizeDelta = new Vector2(0f, 1f);
                Image divImg = divGO.AddComponent<Image>();
                divImg.color = RowDividerColor;
                divImg.raycastTarget = false;
            }
        }

        // Nút QUAY LẠI ở dưới cùng (nhân bản đúng style SettingsButton)
        GameObject backBtnGO = Object.Instantiate(settingsBtn.gameObject, windowGO.transform, false);
        backBtnGO.name = BackButtonName;
        Undo.RegisterCreatedObjectUndo(backBtnGO, "Create MainMenu Shortcuts BackButton");

        LayoutElement backLe = backBtnGO.GetComponent<LayoutElement>();
        if (backLe != null)
        {
            Object.DestroyImmediate(backLe);
        }

        RectTransform backRt = backBtnGO.GetComponent<RectTransform>();
        backRt.anchorMin = new Vector2(0.5f, 0f);
        backRt.anchorMax = new Vector2(0.5f, 0f);
        backRt.pivot = new Vector2(0.5f, 0f);
        backRt.anchoredPosition = new Vector2(0f, 24f);
        backRt.sizeDelta = new Vector2(260f, 54f);

        Button backButton = backBtnGO.GetComponent<Button>();
        if (backButton != null)
        {
            backButton.onClick = new Button.ButtonClickedEvent();
        }

        TMP_Text backLabel = backBtnGO.GetComponentInChildren<TMP_Text>(true);
        if (backLabel != null)
        {
            backLabel.text = "QUAY LẠI";
            EditorUtility.SetDirty(backLabel);
        }

        // Ẩn mặc định ShortcutsPanel khi mở MainMenu
        panelRootGO.SetActive(false);

        // 3. Gán đủ 3 tham chiếu vào MainMenuController
        controllerSO.Update();
        SetObjectRef(controllerSO, "shortcutsButton", shortcutsButton);
        SetObjectRef(controllerSO, "shortcutsPanel", panelRootGO);
        SetObjectRef(controllerSO, "shortcutsBackButton", backButton);
        controllerSO.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(menuController);

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(activeScene);
        Selection.activeGameObject = shortcutsBtnGO;

        Debug.Log($"[SetupMainMenuShortcutsUIEditor] Đã thêm nút 'PHÍM TẮT' và bảng 'ShortcutsPanel' vào Scene '{activeScene.name}'.");
    }

    private static MainMenuController FindMainMenuControllerInScene(Scene activeScene)
    {
        MainMenuController[] list = Object.FindObjectsByType<MainMenuController>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None
        );
        for (int i = 0; i < list.Length; i++)
        {
            if (list[i] != null && list[i].gameObject.scene == activeScene)
            {
                return list[i];
            }
        }
        return null;
    }

    private static TMP_FontAsset ResolveSharedFont(Transform root, TMP_Text fallbackLabel)
    {
        if (fallbackLabel != null && fallbackLabel.font != null)
        {
            return fallbackLabel.font;
        }

        TMP_Text[] texts = root.GetComponentsInChildren<TMP_Text>(true);
        for (int i = 0; i < texts.Length; i++)
        {
            if (texts[i] != null && texts[i].font != null)
            {
                return texts[i].font;
            }
        }

        return TMP_Settings.defaultFontAsset;
    }

    private static GameObject CreateUIObject(string name, Transform parent, int uiLayer)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.layer = uiLayer;
        if (parent != null) go.transform.SetParent(parent, false);
        return go;
    }

    private static void StretchFull(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        rt.pivot = new Vector2(0.5f, 0.5f);
    }

    private static TextMeshProUGUI CreateTMP(
        GameObject target,
        string content,
        float fontSize,
        FontStyles style,
        TextAlignmentOptions alignment,
        Color color,
        TMP_FontAsset fontAsset)
    {
        TextMeshProUGUI tmp = target.AddComponent<TextMeshProUGUI>();
        if (fontAsset != null) tmp.font = fontAsset;
        tmp.text = content;
        tmp.fontSize = fontSize;
        tmp.fontStyle = style;
        tmp.alignment = alignment;
        tmp.color = color;
        tmp.richText = true;
        tmp.raycastTarget = false;
        return tmp;
    }

    private static void SetObjectRef(SerializedObject so, string propName, Object value)
    {
        SerializedProperty prop = so.FindProperty(propName);
        if (prop != null) prop.objectReferenceValue = value;
    }
}
#endif
