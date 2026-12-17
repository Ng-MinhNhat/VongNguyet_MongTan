#if UNITY_EDITOR
using System;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Công cụ Unity Editor thêm nút 'PHÍM TẮT' vào PauseCanvas (nằm giữa CÀI ĐẶT và VỀ MENU CHÍNH)
/// và dựng bảng con ShortcutsPanel 2 cột đồng bộ 100% phong cách Detention với PauseWindow.
/// </summary>
public static class SetupPauseShortcutsUIEditor
{
    private const string ShortcutsButtonName = "ShortcutsButton";
    private const string ShortcutsPanelName = "ShortcutsPanel";
    private const string BackButtonName = "BackButton";

    private static readonly Color KeyGoldColor = new Color(0.9490196f, 0.72156864f, 0.29411766f, 1f); // #F2B84B
    private static readonly Color DescCreamColor = new Color(0.918f, 0.878f, 0.800f, 1f);
    private static readonly Color TitleGoldColor = new Color(0.761f, 0.576f, 0.294f, 1f);
    private static readonly Color RowDividerColor = new Color(0.431f, 0.353f, 0.259f, 0.35f);

    [MenuItem("Tools/Vọng Nguyệt/Setup Pause Shortcuts UI")]
    public static void SetupPauseShortcutsUI()
    {
        Scene activeScene = EditorSceneManager.GetActiveScene();
        if (!activeScene.IsValid())
        {
            Debug.LogWarning("[SetupPauseShortcutsUIEditor] Không có Scene hợp lệ nào đang mở.");
            return;
        }

        PauseMenuController pauseController = FindPauseControllerInScene(activeScene);
        if (pauseController == null)
        {
            Debug.LogError("[SetupPauseShortcutsUIEditor] Không tìm thấy PauseMenuController trên Scene hiện tại.");
            return;
        }

        SerializedObject controllerSO = new SerializedObject(pauseController);
        GameObject pausePanelRoot = controllerSO.FindProperty("pausePanelRoot")?.objectReferenceValue as GameObject;
        Button settingsBtn = controllerSO.FindProperty("settingsButton")?.objectReferenceValue as Button;
        Button mainMenuBtn = controllerSO.FindProperty("mainMenuButton")?.objectReferenceValue as Button;

        if (pausePanelRoot == null || settingsBtn == null || mainMenuBtn == null)
        {
            Debug.LogError("[SetupPauseShortcutsUIEditor] PauseMenuController chưa gán đủ pausePanelRoot / settingsButton / mainMenuButton.");
            return;
        }

        Transform pauseWindowTr = settingsBtn.transform.parent;
        if (pauseWindowTr == null)
        {
            Debug.LogError("[SetupPauseShortcutsUIEditor] Không tìm thấy khung cha PauseWindow chứa các nút Tạm dừng.");
            return;
        }

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Setup Pause Shortcuts UI");
        int undoGroup = Undo.GetCurrentGroup();

        // 1. Tạo / cập nhật nút PHÍM TẮT nhân bản đúng style của SettingsButton, đặt giữa CÀI ĐẶT và VỀ MENU CHÍNH
        Transform oldShortcutsBtn = pauseWindowTr.Find(ShortcutsButtonName);
        if (oldShortcutsBtn != null)
        {
            Undo.DestroyObjectImmediate(oldShortcutsBtn.gameObject);
        }

        GameObject shortcutsBtnGO = UnityEngine.Object.Instantiate(settingsBtn.gameObject, pauseWindowTr, false);
        shortcutsBtnGO.name = ShortcutsButtonName;
        Undo.RegisterCreatedObjectUndo(shortcutsBtnGO, "Create ShortcutsButton");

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

        // Điều chỉnh chiều cao PauseWindow vừa gọn 5 nút (chỉ tăng nếu chưa đủ cao)
        RectTransform pauseWinRt = pauseWindowTr.GetComponent<RectTransform>();
        if (pauseWinRt != null && pauseWinRt.sizeDelta.y < 680f)
        {
            Undo.RecordObject(pauseWinRt, "Expand PauseWindow Height for 5 Buttons");
            pauseWinRt.sizeDelta = new Vector2(pauseWinRt.sizeDelta.x, 684f);
            EditorUtility.SetDirty(pauseWinRt);
        }

        // 2. Tạo / cập nhật bảng con ShortcutsPanel đồng bộ 100% style với PauseWindow
        Transform oldShortcutsPanel = pausePanelRoot.transform.Find(ShortcutsPanelName);
        if (oldShortcutsPanel != null)
        {
            Undo.DestroyObjectImmediate(oldShortcutsPanel.gameObject);
        }

        int uiLayer = pausePanelRoot.layer;
        TMP_FontAsset sharedFont = ResolveSharedFont(pauseWindowTr, shortcutsBtnLabel);

        GameObject panelGO = CreateUIObject(ShortcutsPanelName, pausePanelRoot.transform, uiLayer);
        Undo.RegisterCreatedObjectUndo(panelGO, "Create ShortcutsPanel");

        RectTransform panelRt = panelGO.GetComponent<RectTransform>();
        panelRt.anchorMin = new Vector2(0.5f, 0.5f);
        panelRt.anchorMax = new Vector2(0.5f, 0.5f);
        panelRt.pivot = new Vector2(0.5f, 0.5f);
        panelRt.anchoredPosition = Vector2.zero;
        panelRt.sizeDelta = new Vector2(720f, 560f);

        // Sao chép đúng màu nền & viền từ PauseWindow
        Image panelImg = panelGO.AddComponent<Image>();
        Image srcWinImg = pauseWindowTr.GetComponent<Image>();
        panelImg.sprite = srcWinImg != null ? srcWinImg.sprite : null;
        panelImg.type = srcWinImg != null ? srcWinImg.type : Image.Type.Simple;
        panelImg.color = srcWinImg != null ? srcWinImg.color : new Color(0.095f, 0.084f, 0.073f, 0.96f);
        panelImg.raycastTarget = true;

        Outline srcOutline = pauseWindowTr.GetComponent<Outline>();
        Outline panelOutline = panelGO.AddComponent<Outline>();
        panelOutline.effectColor = srcOutline != null ? srcOutline.effectColor : new Color(0.431f, 0.353f, 0.259f, 0.9f);
        panelOutline.effectDistance = srcOutline != null ? srcOutline.effectDistance : new Vector2(1.5f, -1.5f);

        // Tiêu đề vàng PHÍM TẮT
        GameObject titleGO = CreateUIObject("TitleText", panelGO.transform, uiLayer);
        RectTransform titleRt = titleGO.GetComponent<RectTransform>();
        titleRt.anchorMin = new Vector2(0f, 1f);
        titleRt.anchorMax = new Vector2(1f, 1f);
        titleRt.pivot = new Vector2(0.5f, 1f);
        titleRt.anchoredPosition = new Vector2(0f, -24f);
        titleRt.sizeDelta = new Vector2(-60f, 44f);
        CreateTMP(titleGO, "PHÍM TẮT", 32f, FontStyles.Bold, TextAlignmentOptions.Center, TitleGoldColor, sharedFont);

        // Khối danh sách 2 cột (7 dòng từ PCInputBindings.cs)
        GameObject rowsRootGO = CreateUIObject("ShortcutsRows", panelGO.transform, uiLayer);
        RectTransform rowsRt = rowsRootGO.GetComponent<RectTransform>();
        rowsRt.anchorMin = new Vector2(0f, 0f);
        rowsRt.anchorMax = new Vector2(1f, 1f);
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

            // Cột trái: tên phím màu vàng ấm #F2B84B in đậm
            GameObject leftGO = CreateUIObject("KeyText", rowGO.transform, uiLayer);
            RectTransform leftRt = leftGO.GetComponent<RectTransform>();
            leftRt.anchorMin = new Vector2(0f, 0f);
            leftRt.anchorMax = new Vector2(0.42f, 1f);
            leftRt.offsetMin = Vector2.zero;
            leftRt.offsetMax = new Vector2(-10f, 0f);
            CreateTMP(leftGO, entries[i].KeyLabel, 21f, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, KeyGoldColor, sharedFont);

            // Cột phải: mô tả chức năng màu trắng kem
            GameObject rightGO = CreateUIObject("DescText", rowGO.transform, uiLayer);
            RectTransform rightRt = rightGO.GetComponent<RectTransform>();
            rightRt.anchorMin = new Vector2(0.42f, 0f);
            rightRt.anchorMax = new Vector2(1f, 1f);
            rightRt.offsetMin = new Vector2(10f, 0f);
            rightRt.offsetMax = Vector2.zero;
            CreateTMP(rightGO, entries[i].Description, 20f, FontStyles.Normal, TextAlignmentOptions.MidlineLeft, DescCreamColor, sharedFont);

            // Kẻ ngang mảnh phân cách giữa các dòng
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

        // Nút QUAY LẠI ở dưới cùng (nhân bản style từ SettingsButton)
        GameObject backBtnGO = UnityEngine.Object.Instantiate(settingsBtn.gameObject, panelGO.transform, false);
        backBtnGO.name = BackButtonName;
        Undo.RegisterCreatedObjectUndo(backBtnGO, "Create Shortcuts BackButton");

        LayoutElement backLe = backBtnGO.GetComponent<LayoutElement>();
        if (backLe != null)
        {
            UnityEngine.Object.DestroyImmediate(backLe);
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

        // Ẩn mặc định ShortcutsPanel
        panelGO.SetActive(false);

        // 3. Gán toàn bộ tham chiếu vào PauseMenuController
        controllerSO.Update();
        SetObjectRef(controllerSO, "shortcutsButton", shortcutsButton);
        SetObjectRef(controllerSO, "pauseMainWindow", pauseWindowTr.gameObject);
        SetObjectRef(controllerSO, "shortcutsPanel", panelGO);
        SetObjectRef(controllerSO, "shortcutsBackButton", backButton);
        controllerSO.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(pauseController);

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(activeScene);
        Selection.activeGameObject = shortcutsBtnGO;

        Debug.Log($"[SetupPauseShortcutsUIEditor] Đã thêm nút 'PHÍM TẮT' và bảng 'ShortcutsPanel' (2 cột, nút QUAY LẠI) vào PauseCanvas trên Scene '{activeScene.name}'.");
    }

    private static PauseMenuController FindPauseControllerInScene(Scene activeScene)
    {
        PauseMenuController[] list = UnityEngine.Object.FindObjectsByType<PauseMenuController>(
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

    private static TMP_FontAsset ResolveSharedFont(Transform pauseWindowTr, TMP_Text fallbackLabel)
    {
        if (fallbackLabel != null && fallbackLabel.font != null)
        {
            return fallbackLabel.font;
        }

        TMP_Text[] texts = pauseWindowTr.GetComponentsInChildren<TMP_Text>(true);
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

    private static void SetObjectRef(SerializedObject so, string propName, UnityEngine.Object value)
    {
        SerializedProperty prop = so.FindProperty(propName);
        if (prop != null) prop.objectReferenceValue = value;
    }
}
#endif
