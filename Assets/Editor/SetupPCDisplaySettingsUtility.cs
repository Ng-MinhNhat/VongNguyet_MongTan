#if UNITY_EDITOR
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Công cụ Unity Editor dựng 2 hàng Cài đặt hiển thị PC (Hiển thị &amp; Độ phân giải) dùng nút chuyển &lt; / &gt;
/// bên trong bảng Cài đặt (SettingsCanvas — dùng chung cho PauseCanvas -> CÀI ĐẶT ở SampleScene và CÀI ĐẶT ở MainMenu):
/// - Nới nhẹ chiều cao SettingsWindow (960 x 860) để đặt 2 hàng gọn gàng dưới MuteToggleRow và trên ActionRow,
///   tuyệt đối không chồng lấn lên 3 thanh trượt âm lượng, nút Mute, dòng Mục tiêu hay các nút chính.
/// - Giữ đúng bảng màu, font chữ và nút bấm gắn UIButtonSound theo UITheme_Detention.asset.
/// Hỗ trợ Undo, FindObjectsInactive.Include và chạy lặp nhiều lần an toàn không nhân đôi object (Idempotent).
/// </summary>
public static class SetupPCDisplaySettingsUtility
{
    private const string ThemeAssetPath = "Assets/Data/UI/UITheme_Detention.asset";
    private const string DividerName = "DisplaySettingsDivider";
    private const string DisplayModeRowName = "DisplayModeRow";
    private const string ResolutionRowName = "ResolutionRow";

    private const float ExpandedSettingsWindowHeight = 860f;
    private const float RowWidth = 760f;
    private const float RowHeight = 54f;
    private const float DividerY = -534f;
    private const float DisplayModeRowY = -556f;
    private const float ResolutionRowY = -626f;

    [MenuItem("Vong Nguyet/UI/45. Setup PC Display Settings UI", false, 45)]
    public static void SetupPCDisplaySettingsUI()
    {
        Scene activeScene = EditorSceneManager.GetActiveScene();
        if (!activeScene.IsValid())
        {
            Debug.LogWarning("[SetupPCDisplaySettingsUtility] Không có Scene hợp lệ nào đang mở.");
            return;
        }

        UIThemeSO theme = AssetDatabase.LoadAssetAtPath<UIThemeSO>(ThemeAssetPath);
        if (theme == null)
        {
            Debug.LogWarning($"[SetupPCDisplaySettingsUtility] Không tìm thấy '{ThemeAssetPath}'. Sẽ dùng bảng màu Detention mặc định.");
        }

        SettingsUIController[] settingsControllers = Object.FindObjectsByType<SettingsUIController>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None
        );

        int updatedCount = 0;
        StringBuilder report = new StringBuilder(1024);
        report.AppendLine($"[SetupPCDisplaySettingsUtility] Tổng kết dựng Cài đặt hiển thị PC trên Scene '{activeScene.name}':");

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Setup PC Display Settings UI");
        int undoGroup = Undo.GetCurrentGroup();

        for (int i = 0; i < settingsControllers.Length; i++)
        {
            SettingsUIController ctrl = settingsControllers[i];
            if (ctrl == null || ctrl.gameObject.scene != activeScene)
            {
                continue;
            }

            if (BuildDisplaySettingsInsideSettingsModal(ctrl, theme, report))
            {
                updatedCount++;
            }
        }

        Undo.CollapseUndoOperations(undoGroup);

        if (updatedCount == 0)
        {
            Debug.LogWarning(
                $"[SetupPCDisplaySettingsUtility] Không tìm thấy SettingsUIController (SettingsCanvas) trong Scene '{activeScene.name}'. " +
                "Hãy mở SampleScene hoặc MainMenu rồi chạy lại Menu 45."
            );
            return;
        }

        EditorSceneManager.MarkSceneDirty(activeScene);
        report.AppendLine($"- Tổng số bảng Cài đặt đã cập nhật: {updatedCount} (hỗ trợ cả PauseCanvas -> CÀI ĐẶT và MainMenu -> CÀI ĐẶT).");
        report.Append("=> Hãy bấm Ctrl + S để lưu Scene!");
        Debug.Log(report.ToString());
    }

    // ================= DỰNG 2 HÀNG HIỂN THỊ & ĐỘ PHÂN GIẢI TRONG SETTINGSWINDOW =================

    private static bool BuildDisplaySettingsInsideSettingsModal(
        SettingsUIController settingsCtrl,
        UIThemeSO theme,
        StringBuilder report)
    {
        SerializedObject settingsSO = new SerializedObject(settingsCtrl);
        GameObject panelRoot = settingsSO.FindProperty("panelRoot")?.objectReferenceValue as GameObject;
        if (panelRoot == null)
        {
            report.AppendLine($"- Bỏ qua '{settingsCtrl.name}': chưa gán panelRoot.");
            return false;
        }

        Transform windowTr = panelRoot.transform.Find("SettingsWindow");
        if (windowTr == null)
        {
            report.AppendLine($"- Bỏ qua '{settingsCtrl.name}': không tìm thấy SettingsWindow trong panelRoot.");
            return false;
        }

        TMP_FontAsset sharedFont = ResolveFont(windowTr);

        // 1. Nới chiều cao SettingsWindow lên 860px (ActionRow neo đáy nên tự đẩy xuống, không đè Slider hay Mute)
        RectTransform winRt = windowTr as RectTransform;
        if (winRt != null)
        {
            Undo.RecordObject(winRt, "Expand SettingsWindow For PC Display Settings");
            winRt.sizeDelta = new Vector2(winRt.sizeDelta.x, Mathf.Max(winRt.sizeDelta.y, ExpandedSettingsWindowHeight));
            EditorUtility.SetDirty(winRt);
        }

        // Cập nhật tiêu đề gọn thành "CÀI ĐẶT" vì bảng nay gồm cả Âm thanh lẫn Hiển thị PC
        TMP_Text titleText = windowTr.Find("TitleText")?.GetComponent<TMP_Text>();
        if (titleText != null)
        {
            Undo.RecordObject(titleText, "Update Settings Title");
            titleText.text = "CÀI ĐẶT";
            EditorUtility.SetDirty(titleText);
        }

        // 2. Đường kẻ mảnh phân cách nhóm Âm thanh và nhóm Hiển thị PC
        BuildOrUpdateDivider(windowTr, theme);

        // 3. Hàng 1 — Hiển thị: < Toàn màn hình > / < Cửa sổ >
        BuildOrUpdateSelectorRow(
            windowTr,
            DisplayModeRowName,
            DisplayModeRowY,
            "Hiển thị",
            "Toàn màn hình",
            theme,
            sharedFont,
            out Button modePrevBtn,
            out Button modeNextBtn,
            out TMP_Text modeValueTmp
        );

        // 4. Hàng 2 — Độ phân giải: < 1920 x 1080 >
        BuildOrUpdateSelectorRow(
            windowTr,
            ResolutionRowName,
            ResolutionRowY,
            "Độ phân giải",
            "1920 x 1080",
            theme,
            sharedFont,
            out Button resPrevBtn,
            out Button resNextBtn,
            out TMP_Text resValueTmp
        );

        // 5. Gắn/cập nhật PCDisplaySettingsUIBinder trên SettingsWindow và nối vào SettingsUIController
        PCDisplaySettingsUIBinder binder = GetOrAddComponentWithUndo<PCDisplaySettingsUIBinder>(windowTr.gameObject);
        Undo.RecordObject(binder, "Wire PCDisplaySettingsUIBinder");
        SerializedObject binderSO = new SerializedObject(binder);
        binderSO.Update();

        AssignRef(binderSO, "displayModePrevButton", modePrevBtn);
        AssignRef(binderSO, "displayModeNextButton", modeNextBtn);
        AssignRef(binderSO, "displayModeValueText", modeValueTmp);
        AssignRef(binderSO, "resolutionPrevButton", resPrevBtn);
        AssignRef(binderSO, "resolutionNextButton", resNextBtn);
        AssignRef(binderSO, "resolutionValueText", resValueTmp);

        binderSO.ApplyModifiedProperties();
        EditorUtility.SetDirty(binder);

        Undo.RecordObject(settingsCtrl, "Bind PCDisplaySettingsUIBinder to SettingsUIController");
        settingsSO.Update();
        AssignRef(settingsSO, "displaySettingsBinder", binder);
        settingsSO.ApplyModifiedProperties();
        EditorUtility.SetDirty(settingsCtrl);

        report.AppendLine(
            $"- '{settingsCtrl.name}/SettingsWindow' (size={winRt.sizeDelta}): Đã dựng '{DisplayModeRowName}' (y={DisplayModeRowY}) " +
            $"& '{ResolutionRowName}' (y={ResolutionRowY}) kèm nút < / > và nối PCDisplaySettingsUIBinder."
        );
        return true;
    }

    private static void BuildOrUpdateDivider(Transform windowTr, UIThemeSO theme)
    {
        Transform divTr = windowTr.Find(DividerName);
        if (divTr == null)
        {
            GameObject divGO = new GameObject(DividerName, typeof(RectTransform));
            Undo.RegisterCreatedObjectUndo(divGO, $"Create {DividerName}");
            divTr = divGO.transform;
            divTr.SetParent(windowTr, false);
        }

        RectTransform rt = divTr as RectTransform;
        Undo.RecordObject(rt, $"Configure {DividerName}");
        rt.anchorMin = new Vector2(0.5f, 1f);
        rt.anchorMax = new Vector2(0.5f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = new Vector2(0f, DividerY);
        rt.sizeDelta = new Vector2(RowWidth, 2f);
        rt.localScale = Vector3.one;
        EditorUtility.SetDirty(rt);

        Image img = GetOrAddComponentWithUndo<Image>(divTr.gameObject);
        Undo.RecordObject(img, $"Style {DividerName}");
        Color border = theme != null ? theme.borderColor : new Color(0.431f, 0.353f, 0.259f, 0.85f);
        img.color = new Color(border.r, border.g, border.b, 0.45f);
        img.raycastTarget = false;
        EditorUtility.SetDirty(img);
    }

    private static void BuildOrUpdateSelectorRow(
        Transform parent,
        string rowName,
        float anchoredY,
        string labelCaption,
        string initialValue,
        UIThemeSO theme,
        TMP_FontAsset font,
        out Button prevButton,
        out Button nextButton,
        out TMP_Text valueText)
    {
        Transform rowTr = parent.Find(rowName);
        if (rowTr == null)
        {
            GameObject rowGO = new GameObject(rowName, typeof(RectTransform));
            Undo.RegisterCreatedObjectUndo(rowGO, $"Create {rowName}");
            rowTr = rowGO.transform;
            rowTr.SetParent(parent, false);
        }

        RectTransform rowRt = rowTr as RectTransform;
        Undo.RecordObject(rowRt, $"Configure {rowName}");
        rowRt.anchorMin = new Vector2(0.5f, 1f);
        rowRt.anchorMax = new Vector2(0.5f, 1f);
        rowRt.pivot = new Vector2(0.5f, 1f);
        rowRt.anchoredPosition = new Vector2(0f, anchoredY);
        rowRt.sizeDelta = new Vector2(RowWidth, RowHeight);
        rowRt.localScale = Vector3.one;
        EditorUtility.SetDirty(rowRt);

        Color primaryText = theme != null ? theme.textPrimaryColor : new Color(0.918f, 0.878f, 0.800f, 1f);
        Color accentColor = theme != null ? theme.accentColor : new Color(0.761f, 0.576f, 0.294f, 1f);

        // Nhãn trái (VD: "Hiển thị" / "Độ phân giải")
        TMP_Text labelTmp = EnsureTextChild(rowTr, "LabelText", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(360f, RowHeight), font);
        Undo.RecordObject(labelTmp, $"Style {rowName} Label");
        labelTmp.text = labelCaption;
        labelTmp.fontSize = 24f;
        labelTmp.fontStyle = FontStyles.Normal;
        labelTmp.alignment = TextAlignmentOptions.MidlineLeft;
        labelTmp.color = primaryText;
        labelTmp.raycastTarget = false;
        EditorUtility.SetDirty(labelTmp);

        // Cụm chọn bên phải: [<]  [Giá trị]  [>]
        prevButton = EnsureArrowButton(rowTr, "PrevButton", "<", new Vector2(-328f, 0f), theme, font);
        nextButton = EnsureArrowButton(rowTr, "NextButton", ">", new Vector2(0f, 0f), theme, font);

        valueText = EnsureTextChild(rowTr, "ValueText", new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-58f, 0f), new Vector2(260f, RowHeight), font);
        Undo.RecordObject(valueText, $"Style {rowName} ValueText");
        valueText.text = initialValue;
        valueText.fontSize = 22f;
        valueText.fontStyle = FontStyles.Bold;
        valueText.alignment = TextAlignmentOptions.Center;
        valueText.color = accentColor;
        valueText.raycastTarget = false;
        EditorUtility.SetDirty(valueText);
    }

    private static Button EnsureArrowButton(
        Transform rowTr,
        string buttonName,
        string symbol,
        Vector2 rightAnchoredPos,
        UIThemeSO theme,
        TMP_FontAsset font)
    {
        Transform btnTr = rowTr.Find(buttonName);
        if (btnTr == null)
        {
            GameObject btnGO = new GameObject(buttonName, typeof(RectTransform));
            Undo.RegisterCreatedObjectUndo(btnGO, $"Create {rowTr.name}/{buttonName}");
            btnTr = btnGO.transform;
            btnTr.SetParent(rowTr, false);
        }

        RectTransform rt = btnTr as RectTransform;
        Undo.RecordObject(rt, $"Configure {buttonName}");
        rt.anchorMin = new Vector2(1f, 0.5f);
        rt.anchorMax = new Vector2(1f, 0.5f);
        rt.pivot = new Vector2(1f, 0.5f);
        rt.anchoredPosition = rightAnchoredPos;
        rt.sizeDelta = new Vector2(48f, 44f);
        rt.localScale = Vector3.one;
        EditorUtility.SetDirty(rt);

        Image bg = GetOrAddComponentWithUndo<Image>(btnTr.gameObject);
        Undo.RecordObject(bg, $"Style {buttonName} Image");
        bg.color = Color.white;
        bg.raycastTarget = true;
        EditorUtility.SetDirty(bg);

        Outline outline = GetOrAddComponentWithUndo<Outline>(btnTr.gameObject);
        Undo.RecordObject(outline, $"Style {buttonName} Outline");
        outline.effectColor = theme != null ? theme.borderColor : new Color(0.431f, 0.353f, 0.259f, 0.85f);
        outline.effectDistance = new Vector2(1.5f, -1.5f);
        EditorUtility.SetDirty(outline);

        Button btn = GetOrAddComponentWithUndo<Button>(btnTr.gameObject);
        Undo.RecordObject(btn, $"Style {buttonName} Button");
        btn.targetGraphic = bg;
        btn.transition = Selectable.Transition.ColorTint;
        if (theme != null)
        {
            btn.colors = theme.CreateButtonColorBlock();
        }
        EditorUtility.SetDirty(btn);

        GetOrAddComponentWithUndo<UIButtonSound>(btnTr.gameObject);

        TMP_Text symbolTmp = EnsureTextChild(btnTr, "Text", Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, font);
        Undo.RecordObject(symbolTmp, $"Style {buttonName} Text");
        symbolTmp.text = symbol;
        symbolTmp.fontSize = 24f;
        symbolTmp.fontStyle = FontStyles.Bold;
        symbolTmp.alignment = TextAlignmentOptions.Center;
        symbolTmp.color = theme != null ? theme.textPrimaryColor : new Color(0.918f, 0.878f, 0.800f, 1f);
        symbolTmp.raycastTarget = false;
        EditorUtility.SetDirty(symbolTmp);

        return btn;
    }

    private static TMP_Text EnsureTextChild(
        Transform parent,
        string childName,
        Vector2 anchorMin,
        Vector2 anchorMax,
        Vector2 pivot,
        Vector2 anchoredPos,
        Vector2 sizeDelta,
        TMP_FontAsset font)
    {
        Transform childTr = parent.Find(childName);
        if (childTr == null)
        {
            GameObject childGO = new GameObject(childName, typeof(RectTransform));
            Undo.RegisterCreatedObjectUndo(childGO, $"Create {parent.name}/{childName}");
            childTr = childGO.transform;
            childTr.SetParent(parent, false);
        }

        RectTransform rt = childTr as RectTransform;
        Undo.RecordObject(rt, $"Configure {childName}");
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = pivot;
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = sizeDelta;
        rt.localScale = Vector3.one;
        EditorUtility.SetDirty(rt);

        TextMeshProUGUI tmp = GetOrAddComponentWithUndo<TextMeshProUGUI>(childTr.gameObject);
        if (font != null) tmp.font = font;
        return tmp;
    }

    private static TMP_FontAsset ResolveFont(Transform root)
    {
        if (root != null)
        {
            TMP_Text existing = root.GetComponentInChildren<TMP_Text>(true);
            if (existing != null && existing.font != null)
            {
                return existing.font;
            }
        }
        return TMP_Settings.defaultFontAsset;
    }

    private static T GetOrAddComponentWithUndo<T>(GameObject target) where T : Component
    {
        T existing = target.GetComponent<T>();
        return existing != null ? existing : Undo.AddComponent<T>(target);
    }

    private static void AssignRef(SerializedObject so, string propName, Object value)
    {
        SerializedProperty prop = so.FindProperty(propName);
        if (prop != null)
        {
            prop.objectReferenceValue = value;
        }
    }
}
#endif
