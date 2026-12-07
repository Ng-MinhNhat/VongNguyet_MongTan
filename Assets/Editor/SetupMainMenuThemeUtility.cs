#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Công cụ Unity Editor áp dụng chủ đề Detention (từ Assets/Data/UI/UITheme_Detention.asset)
/// cho toàn bộ Scene MainMenu (MainMenuCanvas, ConfirmNewGamePanel, SettingsCanvas/SettingsPanel gắn
/// AudioSettingsSliderBinder, NameInputCanvas và gắn UIButtonSound cho toàn bộ nút).
/// Có chốt chặn an toàn: từ chối chạy nếu Scene đang mở không phải MainMenu để tránh sửa nhầm SampleScene.
/// </summary>
public static class SetupMainMenuThemeUtility
{
    private const string ThemeFolderPath = "Assets/Data/UI";
    private const string ThemeAssetPath = "Assets/Data/UI/UITheme_Detention.asset";

    private const string BackgroundOverlayName = "BackgroundOverlay";
    private const string FallbackSettingsPanelName = "SettingsPanel";

    private static readonly Vector2 SubtleBorderDistance = new Vector2(1.5f, -1.5f);
    private static readonly Color DeepVintageBgColor = new Color(0.047058824f, 0.043137256f, 0.039215688f, 1f);     // #0C0B0A
    private static readonly Color BgOverlayColor = new Color(0.047058824f, 0.043137256f, 0.039215688f, 0.65f);       // #0C0B0A a=0.65
    private static readonly Color ModalDimColor = new Color(0.039215688f, 0.03529412f, 0.03137255f, 0.75f);          // #0A0908 a=0.75
    private static readonly Color TitleShadowColor = new Color(0.02f, 0.015f, 0.01f, 0.85f);
    private static readonly Color SliderTrackColor = new Color(0.16470589f, 0.14117648f, 0.11764706f, 1f);           // #2A241E

    [MenuItem("Vong Nguyet/UI/33. Apply Detention Theme to MainMenu", false, 33)]
    public static void ApplyDetentionThemeToMainMenu()
    {
        Scene activeScene = EditorSceneManager.GetActiveScene();
        if (!activeScene.IsValid())
        {
            Debug.LogWarning("[SetupMainMenuThemeUtility] Không có Scene hợp lệ nào đang mở.");
            return;
        }

        // Chốt chặn an toàn: chỉ chạy trên Scene có MainMenuController (không sửa nhầm SampleScene)
        MainMenuController menuCtrl = FindComponentInScene<MainMenuController>(activeScene);
        if (menuCtrl == null)
        {
            Debug.LogWarning(
                $"[SetupMainMenuThemeUtility] Scene đang mở ('{activeScene.name}') không chứa MainMenuController / MainMenuCanvas!\n" +
                "=> Hãy mở đúng Scene 'Assets/Scenes/MainMenu.unity' rồi chạy lại Menu 33 (không chạm vào SampleScene)."
            );
            return;
        }

        UIThemeSO theme = LoadOrCreateDetentionTheme();

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Apply Detention Theme to MainMenu");
        int undoGroup = Undo.GetCurrentGroup();

        List<string> report = new List<string>();
        SerializedObject menuSO = new SerializedObject(menuCtrl);
        menuSO.Update();

        // 1. Chuẩn hóa MainMenuCanvas (nền, tiêu đề có Shadow, 4 nút chính + UIButtonSound, ConfirmNewGamePanel)
        TMP_FontAsset projectFont = StyleMainMenuCanvas(menuCtrl, menuSO, theme, report);

        // 2. Chuẩn hóa SettingsCanvas sẵn có (hoặc tạo SettingsPanel dự phòng) + gắn AudioSettingsSliderBinder
        StyleOrCreateSettingsPanel(activeScene, menuCtrl, menuSO, theme, projectFont, report);

        // 3. Đồng bộ luôn NameInputCanvas (nếu có trong Scene MainMenu) để bấm Chơi mới nhất quán chủ đề Detention
        StyleNameInputCanvasIfPresent(activeScene, theme, report);

        menuSO.ApplyModifiedProperties();
        EditorUtility.SetDirty(menuCtrl);

        Undo.CollapseUndoOperations(undoGroup);
        EditorUtility.SetDirty(theme);
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(activeScene);

        StringBuilder sb = new StringBuilder(1024);
        sb.AppendLine($"[SetupMainMenuThemeUtility] Hoàn tất chuẩn hóa MainMenu theo phong cách Detention trên Scene '{activeScene.name}':");
        sb.AppendLine($"- Sử dụng UIThemeSO: '{ThemeAssetPath}'.");
        for (int i = 0; i < report.Count; i++)
        {
            sb.AppendLine($"- {report[i]}");
        }
        sb.Append("=> Hãy bấm Ctrl + S để lưu Scene MainMenu!");
        Debug.Log(sb.ToString());
    }

    // ================= 1. CHUẨN HÓA MAINMENU CANVAS =================

    private static TMP_FontAsset StyleMainMenuCanvas(
        MainMenuController menuCtrl,
        SerializedObject menuSO,
        UIThemeSO theme,
        List<string> report)
    {
        Transform rootTr = menuCtrl.transform;
        Button continueBtn = menuSO.FindProperty("continueButton")?.objectReferenceValue as Button;
        Button newGameBtn = menuSO.FindProperty("newGameButton")?.objectReferenceValue as Button;
        Button settingsBtn = menuSO.FindProperty("settingsButton")?.objectReferenceValue as Button;
        Button quitBtn = menuSO.FindProperty("quitButton")?.objectReferenceValue as Button;
        GameObject confirmPanel = menuSO.FindProperty("confirmNewGamePanel")?.objectReferenceValue as GameObject;
        Button confirmYesBtn = menuSO.FindProperty("confirmYesButton")?.objectReferenceValue as Button;
        Button confirmNoBtn = menuSO.FindProperty("confirmNoButton")?.objectReferenceValue as Button;
        TMP_Text versionText = menuSO.FindProperty("versionText")?.objectReferenceValue as TMP_Text;

        // Nền tối vintage sâu (hoặc lớp phủ #0C0B0A alpha 0.65 lên ảnh nền nếu có Sprite)
        Transform bgTr = rootTr.Find("BackgroundPanel");
        if (bgTr != null)
        {
            Image bgImg = bgTr.GetComponent<Image>();
            if (bgImg != null)
            {
                Undo.RecordObject(bgImg, "Style MainMenu BackgroundPanel");
                bgImg.raycastTarget = false;
                if (bgImg.sprite == null)
                {
                    bgImg.color = DeepVintageBgColor;
                }
                else
                {
                    bgImg.color = Color.white;
                    EnsureBackgroundOverlay(bgTr, BgOverlayColor);
                }
                EditorUtility.SetDirty(bgImg);
                report.Add($"Nền MainMenu ('{bgTr.name}'): {(bgImg.sprite == null ? "nền than tối #0C0B0A" : "lớp phủ #0C0B0A (a=0.65) trên ảnh nền")}, Raycast=false.");
            }
        }

        // Tiêu đề game VỌNG NGUYỆT: MỘNG TÀN — màu hổ phách #C2934B + Shadow tối nhẹ tạo chiều sâu cổ điển
        TMP_FontAsset projectFont = TMP_Settings.defaultFontAsset;
        Transform titleTr = rootTr.Find("GameTitleText");
        TMP_Text titleTmp = titleTr != null ? titleTr.GetComponent<TMP_Text>() : null;
        if (titleTmp != null)
        {
            if (titleTmp.font != null) projectFont = titleTmp.font;

            Undo.RecordObject(titleTmp, "Style MainMenu GameTitleText");
            titleTmp.color = theme.accentColor;
            titleTmp.fontStyle = FontStyles.Bold;
            titleTmp.alignment = TextAlignmentOptions.Center;
            titleTmp.enableAutoSizing = true;
            titleTmp.fontSizeMin = 36f;
            titleTmp.fontSizeMax = 76f;
            titleTmp.raycastTarget = false;
            EditorUtility.SetDirty(titleTmp);

            // Căn lề an toàn hai bên để không bị cắt trên màn hình Mobile hẹp
            RectTransform titleRt = titleTmp.rectTransform;
            if (titleRt != null)
            {
                Undo.RecordObject(titleRt, "Safe Margins MainMenu GameTitleText");
                titleRt.anchorMin = new Vector2(0.06f, 1f);
                titleRt.anchorMax = new Vector2(0.94f, 1f);
                titleRt.pivot = new Vector2(0.5f, 1f);
                titleRt.anchoredPosition = new Vector2(0f, -150f);
                titleRt.sizeDelta = new Vector2(0f, 116f);
                EditorUtility.SetDirty(titleRt);
            }

            Shadow titleShadow = GetOrAddComponentWithUndo<Shadow>(titleTmp.gameObject);
            Undo.RecordObject(titleShadow, "Configure GameTitleText Shadow");
            titleShadow.enabled = true;
            titleShadow.effectColor = TitleShadowColor;
            titleShadow.effectDistance = new Vector2(3f, -4f);
            EditorUtility.SetDirty(titleShadow);

            report.Add("Tiêu đề GameTitleText: màu hổ phách #C2934B, Shadow tối (3, -4), AutoSize 36..76, Raycast=false.");
        }

        if (versionText != null)
        {
            StyleTmpText(versionText, theme.textMutedColor, FontStyles.Normal);
        }

        // Nhóm nút chính (Chơi mới, Tiếp tục, Cài đặt, Thoát): đồng bộ chiều cao rộng cho Mobile + UIButtonSound
        Transform buttonGroupTr = rootTr.Find("ButtonGroup");
        if (buttonGroupTr is RectTransform bgGroupRt)
        {
            Undo.RecordObject(bgGroupRt, "Tune MainMenu ButtonGroup Size");
            bgGroupRt.sizeDelta = new Vector2(400f, 380f);
            EditorUtility.SetDirty(bgGroupRt);
        }

        VerticalLayoutGroup groupLayout = buttonGroupTr != null ? buttonGroupTr.GetComponent<VerticalLayoutGroup>() : null;
        if (groupLayout != null)
        {
            Undo.RecordObject(groupLayout, "Tune MainMenu ButtonGroup Spacing");
            groupLayout.spacing = 18f;
            groupLayout.childControlWidth = true;
            groupLayout.childControlHeight = true;
            groupLayout.childForceExpandWidth = true;
            groupLayout.childForceExpandHeight = false;
            EditorUtility.SetDirty(groupLayout);
        }

        StyleMainMenuButton(continueBtn, theme, theme.borderColor, minHeight: 74f);
        StyleMainMenuButton(newGameBtn, theme, theme.accentColor, minHeight: 74f);
        StyleMainMenuButton(settingsBtn, theme, theme.borderColor, minHeight: 72f);
        StyleMainMenuButton(quitBtn, theme, theme.borderColor, minHeight: 72f);

        // Đồng bộ màu chữ bật/mờ của nút Tiếp tục vào MainMenuController
        TMP_Text continueLabel = continueBtn != null ? continueBtn.GetComponentInChildren<TMP_Text>(true) : null;
        if (continueLabel != null) AssignObjectRef(menuSO, "continueButtonLabel", continueLabel);
        AssignColorProp(menuSO, "enabledContinueTextColor", theme.textPrimaryColor);
        AssignColorProp(menuSO, "disabledContinueTextColor", theme.textMutedColor);

        report.Add("Nhóm 4 nút chính (Tiếp tục, Chơi mới, Cài đặt, Thoát): nền #1C1916 (ColorBlock Hover/Pressed), viền #6E5A42, cao 72-74px Mobile-friendly, gắn sẵn UIButtonSound.");

        // Chuẩn hóa Popup xác nhận Chơi mới (ConfirmNewGamePanel)
        if (confirmPanel != null)
        {
            Image dimImg = confirmPanel.GetComponent<Image>();
            if (dimImg != null)
            {
                Undo.RecordObject(dimImg, "Style ConfirmNewGamePanel Dimmer");
                dimImg.color = ModalDimColor;
                dimImg.raycastTarget = true;
                EditorUtility.SetDirty(dimImg);
            }

            Transform dialogTr = confirmPanel.transform.Find("ConfirmDialog");
            if (dialogTr != null)
            {
                StyleDecorativePanel(dialogTr.gameObject, theme.panelBgColor, theme.borderColor);
                TMP_Text msgText = dialogTr.Find("ConfirmMessageText")?.GetComponent<TMP_Text>();
                if (msgText != null) StyleTmpText(msgText, theme.textPrimaryColor, FontStyles.Normal);
            }

            StyleMainMenuButton(confirmYesBtn, theme, theme.accentColor, minHeight: 62f);
            StyleMainMenuButton(confirmNoBtn, theme, theme.borderColor, minHeight: 62f);
            report.Add("Popup xác nhận Chơi mới (ConfirmNewGamePanel): đồng bộ nền #141210, viền #6E5A42 và gắn UIButtonSound.");
        }

        return projectFont;
    }

    // ================= 2. CHUẨN HÓA SETTINGS CANVAS HOẶC TẠO SETTINGSPANEL =================

    private static void StyleOrCreateSettingsPanel(
        Scene activeScene,
        MainMenuController menuCtrl,
        SerializedObject menuSO,
        UIThemeSO theme,
        TMP_FontAsset projectFont,
        List<string> report)
    {
        SettingsUIController settingsCtrl = FindComponentInScene<SettingsUIController>(activeScene);
        if (settingsCtrl != null)
        {
            StyleExistingSettingsCanvas(settingsCtrl, theme, report);
            return;
        }

        // Dự phòng: nếu Scene MainMenu chưa có SettingsCanvas, tạo SettingsPanel ngay trong MainMenuCanvas (mặc định tắt)
        CreateFallbackSettingsPanel(menuCtrl, menuSO, theme, projectFont, report);
    }

    private static void StyleExistingSettingsCanvas(SettingsUIController settingsCtrl, UIThemeSO theme, List<string> report)
    {
        SerializedObject setSO = new SerializedObject(settingsCtrl);
        GameObject panelRoot = setSO.FindProperty("panelRoot")?.objectReferenceValue as GameObject;
        Slider masterSlider = setSO.FindProperty("masterSlider")?.objectReferenceValue as Slider;
        Slider bgmSlider = setSO.FindProperty("bgmSlider")?.objectReferenceValue as Slider;
        Slider sfxSlider = setSO.FindProperty("sfxSlider")?.objectReferenceValue as Slider;
        TMP_Text masterVal = setSO.FindProperty("masterValueText")?.objectReferenceValue as TMP_Text;
        TMP_Text bgmVal = setSO.FindProperty("bgmValueText")?.objectReferenceValue as TMP_Text;
        TMP_Text sfxVal = setSO.FindProperty("sfxValueText")?.objectReferenceValue as TMP_Text;
        Toggle muteToggle = setSO.FindProperty("muteToggle")?.objectReferenceValue as Toggle;
        Button testSfxBtn = setSO.FindProperty("testSfxButton")?.objectReferenceValue as Button;
        Button closeBtn = setSO.FindProperty("closeButton")?.objectReferenceValue as Button;
        Button backdropBtn = setSO.FindProperty("backdropCloseButton")?.objectReferenceValue as Button;

        if (backdropBtn != null && backdropBtn.image != null)
        {
            Undo.RecordObject(backdropBtn.image, "Style Settings Backdrop");
            backdropBtn.image.color = ModalDimColor;
            backdropBtn.image.raycastTarget = true;
            EditorUtility.SetDirty(backdropBtn.image);
        }

        Transform settingsWinTr = panelRoot != null ? panelRoot.transform.Find("SettingsWindow") : null;
        if (settingsWinTr != null)
        {
            StyleDecorativePanel(settingsWinTr.gameObject, theme.panelBgColor, theme.borderColor);

            TMP_Text titleTxt = settingsWinTr.Find("TitleText")?.GetComponent<TMP_Text>();
            if (titleTxt != null) StyleTmpText(titleTxt, theme.accentColor, FontStyles.Bold);

            // Chuẩn hóa chữ nhãn ở các hàng Slider
            TMP_Text[] allTexts = settingsWinTr.GetComponentsInChildren<TMP_Text>(true);
            for (int i = 0; i < allTexts.Length; i++)
            {
                TMP_Text t = allTexts[i];
                if (t == null || t == titleTxt) continue;
                bool isValueText = (t == masterVal || t == bgmVal || t == sfxVal);
                StyleTmpText(t, isValueText ? theme.textMutedColor : theme.textPrimaryColor, FontStyles.Normal);
            }

            // Gắn AudioSettingsSliderBinder lên SettingsWindow (DRY dùng chung với PauseCanvas)
            AudioSettingsSliderBinder binder = GetOrAddComponentWithUndo<AudioSettingsSliderBinder>(settingsWinTr.gameObject);
            Undo.RecordObject(binder, "Bind Sliders to MainMenu AudioSettingsSliderBinder");
            SerializedObject binderSO = new SerializedObject(binder);
            binderSO.Update();
            AssignObjectRef(binderSO, "masterSlider", masterSlider);
            AssignObjectRef(binderSO, "bgmSlider", bgmSlider);
            AssignObjectRef(binderSO, "sfxSlider", sfxSlider);
            AssignObjectRef(binderSO, "masterValueText", masterVal);
            AssignObjectRef(binderSO, "bgmValueText", bgmVal);
            AssignObjectRef(binderSO, "sfxValueText", sfxVal);
            binderSO.ApplyModifiedProperties();
            EditorUtility.SetDirty(binder);
        }

        StyleSliderDetention(masterSlider, theme);
        StyleSliderDetention(bgmSlider, theme);
        StyleSliderDetention(sfxSlider, theme);

        if (muteToggle != null)
        {
            Image toggleBg = muteToggle.targetGraphic as Image;
            if (toggleBg != null)
            {
                Undo.RecordObject(toggleBg, "Style MuteToggle Bg");
                toggleBg.color = SliderTrackColor;
                EditorUtility.SetDirty(toggleBg);
                EnsureOutline(toggleBg.gameObject, theme.borderColor, new Vector2(1.2f, -1.2f));
            }
            if (muteToggle.graphic is Image checkImg)
            {
                Undo.RecordObject(checkImg, "Style MuteToggle Checkmark");
                checkImg.color = theme.accentColor;
                checkImg.raycastTarget = false;
                EditorUtility.SetDirty(checkImg);
            }
        }

        StyleMainMenuButton(testSfxBtn, theme, theme.borderColor, minHeight: 64f);
        StyleMainMenuButton(closeBtn, theme, theme.accentColor, minHeight: 64f);

        report.Add("SettingsCanvas (SettingsWindow): đồng bộ Detention Theme (#141210 + viền #6E5A42), 3 Slider (#2A241E / #C2934B / #EAE0CC) gắn AudioSettingsSliderBinder, gắn UIButtonSound.");
    }

    private static void CreateFallbackSettingsPanel(
        MainMenuController menuCtrl,
        SerializedObject menuSO,
        UIThemeSO theme,
        TMP_FontAsset fontAsset,
        List<string> report)
    {
        int uiLayer = menuCtrl.gameObject.layer;
        Transform panelTr = menuCtrl.transform.Find(FallbackSettingsPanelName);
        if (panelTr == null)
        {
            GameObject panelGO = CreateUIObject(FallbackSettingsPanelName, menuCtrl.transform, uiLayer);
            Undo.RegisterCreatedObjectUndo(panelGO, "Create MainMenu SettingsPanel");
            panelTr = panelGO.transform;
        }

        StretchFull(panelTr as RectTransform);
        Image dimmer = GetOrAddComponentWithUndo<Image>(panelTr.gameObject);
        dimmer.color = ModalDimColor;
        dimmer.raycastTarget = true;

        Transform winTr = EnsureChildUI(panelTr, "SettingsWindow", uiLayer);
        RectTransform winRt = winTr as RectTransform;
        winRt.anchorMin = new Vector2(0.5f, 0.5f);
        winRt.anchorMax = new Vector2(0.5f, 0.5f);
        winRt.pivot = new Vector2(0.5f, 0.5f);
        winRt.anchoredPosition = Vector2.zero;
        winRt.sizeDelta = new Vector2(560f, 440f);

        Image winBg = GetOrAddComponentWithUndo<Image>(winTr.gameObject);
        winBg.color = theme.panelBgColor;
        winBg.raycastTarget = false;
        EnsureOutline(winTr.gameObject, theme.borderColor, SubtleBorderDistance);

        VerticalLayoutGroup vlg = GetOrAddComponentWithUndo<VerticalLayoutGroup>(winTr.gameObject);
        vlg.padding = new RectOffset(36, 36, 28, 28);
        vlg.spacing = 18f;
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;

        Transform titleTr = EnsureChildUI(winTr, "TitleText", uiLayer);
        TextMeshProUGUI titleTmp = GetOrAddComponentWithUndo<TextMeshProUGUI>(titleTr.gameObject);
        if (fontAsset != null) titleTmp.font = fontAsset;
        titleTmp.text = "CÀI ĐẶT ÂM LƯỢNG";
        titleTmp.fontSize = 32f;
        titleTmp.fontStyle = FontStyles.Bold;
        titleTmp.alignment = TextAlignmentOptions.Center;
        titleTmp.color = theme.accentColor;
        titleTmp.raycastTarget = false;
        GetOrAddComponentWithUndo<LayoutElement>(titleTr.gameObject).minHeight = 46f;

        Slider masterSlider = EnsureFallbackSliderRow(winTr, "MasterSliderRow", "Âm lượng tổng", theme, fontAsset, uiLayer, out TMP_Text masterVal);
        Slider bgmSlider = EnsureFallbackSliderRow(winTr, "BgmSliderRow", "Nhạc nền", theme, fontAsset, uiLayer, out TMP_Text bgmVal);
        Slider sfxSlider = EnsureFallbackSliderRow(winTr, "SfxSliderRow", "Hiệu ứng", theme, fontAsset, uiLayer, out TMP_Text sfxVal);

        Transform closeTr = EnsureChildUI(winTr, "CloseButton", uiLayer);
        GetOrAddComponentWithUndo<Image>(closeTr.gameObject);
        Button closeBtn = GetOrAddComponentWithUndo<Button>(closeTr.gameObject);
        Transform closeLblTr = EnsureChildUI(closeTr, "Label", uiLayer);
        StretchFull(closeLblTr as RectTransform);
        TextMeshProUGUI closeTmp = GetOrAddComponentWithUndo<TextMeshProUGUI>(closeLblTr.gameObject);
        if (fontAsset != null) closeTmp.font = fontAsset;
        closeTmp.text = "ĐÓNG";
        closeTmp.fontSize = 24f;
        closeTmp.alignment = TextAlignmentOptions.Center;
        StyleMainMenuButton(closeBtn, theme, theme.accentColor, minHeight: 62f);

        AudioSettingsSliderBinder binder = GetOrAddComponentWithUndo<AudioSettingsSliderBinder>(panelTr.gameObject);
        SerializedObject binderSO = new SerializedObject(binder);
        binderSO.Update();
        AssignObjectRef(binderSO, "masterSlider", masterSlider);
        AssignObjectRef(binderSO, "bgmSlider", bgmSlider);
        AssignObjectRef(binderSO, "sfxSlider", sfxSlider);
        AssignObjectRef(binderSO, "masterValueText", masterVal);
        AssignObjectRef(binderSO, "bgmValueText", bgmVal);
        AssignObjectRef(binderSO, "sfxValueText", sfxVal);
        binderSO.ApplyModifiedProperties();

        panelTr.gameObject.SetActive(false);
        AssignObjectRef(menuSO, "settingsPanel", panelTr.gameObject);
        AssignObjectRef(menuSO, "settingsCloseButton", closeBtn);

        report.Add("SettingsPanel (tạo mới mặc định tắt): gồm 3 Slider âm lượng, gắn AudioSettingsSliderBinder + nút Đóng + UIButtonSound.");
    }

    // ================= 3. ĐỒNG BỘ NAMEINPUT CANVAS (NẾU CÓ) =================

    private static void StyleNameInputCanvasIfPresent(Scene activeScene, UIThemeSO theme, List<string> report)
    {
        NameInputPopupController nameCtrl = FindComponentInScene<NameInputPopupController>(activeScene);
        if (nameCtrl == null) return;

        Transform panelRoot = nameCtrl.transform.Find("NameInputPanelRoot");
        if (panelRoot == null) return;

        Transform backdropTr = panelRoot.Find("BackdropCloseButton");
        Image backdropImg = backdropTr != null ? backdropTr.GetComponent<Image>() : null;
        if (backdropImg != null)
        {
            Undo.RecordObject(backdropImg, "Style NameInput Backdrop");
            backdropImg.color = ModalDimColor;
            EditorUtility.SetDirty(backdropImg);
        }

        Transform winTr = panelRoot.Find("NameInputWindow");
        if (winTr != null)
        {
            StyleDecorativePanel(winTr.gameObject, theme.panelBgColor, theme.borderColor);

            TMP_Text titleTxt = winTr.Find("TitleText")?.GetComponent<TMP_Text>();
            if (titleTxt != null) StyleTmpText(titleTxt, theme.accentColor, FontStyles.Bold);

            TMP_Text descTxt = winTr.Find("DescriptionText")?.GetComponent<TMP_Text>();
            if (descTxt != null) StyleTmpText(descTxt, theme.textMutedColor, FontStyles.Normal);

            Transform inputTr = winTr.Find("NameInputField");
            if (inputTr != null)
            {
                Image inputBg = inputTr.GetComponent<Image>();
                if (inputBg != null)
                {
                    Undo.RecordObject(inputBg, "Style NameInputField BG");
                    inputBg.color = theme.panelBgSoftColor;
                    EditorUtility.SetDirty(inputBg);
                }
                EnsureOutline(inputTr.gameObject, theme.borderColor, SubtleBorderDistance);
            }

            Button[] buttons = winTr.GetComponentsInChildren<Button>(true);
            for (int i = 0; i < buttons.Length; i++)
            {
                bool isConfirm = buttons[i].name.IndexOf("Confirm", StringComparison.OrdinalIgnoreCase) >= 0;
                StyleMainMenuButton(buttons[i], theme, isConfirm ? theme.accentColor : theme.borderColor, minHeight: 64f);
            }
        }

        report.Add("NameInputCanvas: đã đồng bộ chủ đề Detention (#141210 + viền #6E5A42) và gắn UIButtonSound.");
    }

    // ================= HÀM TIỆN ÍCH NỘI BỘ =================

    private static void StyleMainMenuButton(Button button, UIThemeSO theme, Color outlineColor, float minHeight)
    {
        if (button == null) return;

        Image img = button.image;
        if (img != null)
        {
            Undo.RecordObject(img, $"Style MainMenu Button {button.name}");
            img.color = Color.white;
            img.raycastTarget = true;
            EditorUtility.SetDirty(img);
        }

        Undo.RecordObject(button, $"Apply ColorBlock {button.name}");
        button.transition = Selectable.Transition.ColorTint;
        button.colors = theme.CreateButtonColorBlock();
        EditorUtility.SetDirty(button);

        EnsureOutline(button.gameObject, outlineColor, SubtleBorderDistance);

        // Tự gắn UIButtonSound 1 lần duy nhất cho mọi nút trên MainMenu
        GetOrAddComponentWithUndo<UIButtonSound>(button.gameObject);

        LayoutElement le = GetOrAddComponentWithUndo<LayoutElement>(button.gameObject);
        Undo.RecordObject(le, $"Tune MainMenu Button Height {button.name}");
        le.minHeight = minHeight;
        le.preferredHeight = minHeight;
        EditorUtility.SetDirty(le);

        TMP_Text[] labels = button.GetComponentsInChildren<TMP_Text>(true);
        for (int i = 0; i < labels.Length; i++)
        {
            if (labels[i] != null)
            {
                StyleTmpText(labels[i], theme.textPrimaryColor, FontStyles.Bold);
            }
        }
    }

    private static void StyleSliderDetention(Slider slider, UIThemeSO theme)
    {
        if (slider == null) return;

        Transform bgTr = slider.transform.Find("Background");
        Image bgImg = bgTr != null ? bgTr.GetComponent<Image>() : null;
        if (bgImg != null)
        {
            Undo.RecordObject(bgImg, $"Style Slider Track {slider.name}");
            bgImg.color = SliderTrackColor;
            bgImg.raycastTarget = true; // Cho phép chạm/kéo trực tiếp trên thanh trượt cho Mobile
            EditorUtility.SetDirty(bgImg);
        }

        if (slider.fillRect != null)
        {
            Image fillImg = slider.fillRect.GetComponent<Image>();
            if (fillImg != null)
            {
                Undo.RecordObject(fillImg, $"Style Slider Fill {slider.name}");
                fillImg.color = theme.accentColor;
                fillImg.raycastTarget = false;
                EditorUtility.SetDirty(fillImg);
            }
        }

        if (slider.handleRect != null)
        {
            Undo.RecordObject(slider.handleRect, $"Resize Slider Handle for Mobile {slider.name}");
            slider.handleRect.sizeDelta = new Vector2(32f, 36f);
            EditorUtility.SetDirty(slider.handleRect);

            Image handleImg = slider.handleRect.GetComponent<Image>();
            if (handleImg != null)
            {
                Undo.RecordObject(handleImg, $"Style Slider Handle {slider.name}");
                handleImg.color = theme.textPrimaryColor;
                handleImg.raycastTarget = true;
                EditorUtility.SetDirty(handleImg);
                EnsureOutline(handleImg.gameObject, theme.borderColor, new Vector2(1f, -1f));
            }
        }
    }

    private static Slider EnsureFallbackSliderRow(
        Transform parent,
        string rowName,
        string labelTitle,
        UIThemeSO theme,
        TMP_FontAsset fontAsset,
        int uiLayer,
        out TMP_Text valueText)
    {
        Transform rowTr = EnsureChildUI(parent, rowName, uiLayer);
        GetOrAddComponentWithUndo<LayoutElement>(rowTr.gameObject).minHeight = 46f;

        HorizontalLayoutGroup hlg = GetOrAddComponentWithUndo<HorizontalLayoutGroup>(rowTr.gameObject);
        hlg.spacing = 12f;
        hlg.childAlignment = TextAnchor.MiddleLeft;
        hlg.childControlWidth = true;
        hlg.childControlHeight = true;
        hlg.childForceExpandWidth = false;

        Transform lblTr = EnsureChildUI(rowTr, "Label", uiLayer);
        TextMeshProUGUI lblTmp = GetOrAddComponentWithUndo<TextMeshProUGUI>(lblTr.gameObject);
        if (fontAsset != null) lblTmp.font = fontAsset;
        lblTmp.text = labelTitle;
        lblTmp.color = theme.textPrimaryColor;
        lblTmp.fontSize = 20f;
        lblTmp.alignment = TextAlignmentOptions.MidlineLeft;
        lblTmp.raycastTarget = false;
        LayoutElement lblLe = GetOrAddComponentWithUndo<LayoutElement>(lblTr.gameObject);
        lblLe.minWidth = 156f;
        lblLe.preferredWidth = 156f;

        Transform sliderTr = EnsureChildUI(rowTr, "Slider", uiLayer);
        LayoutElement sliderLe = GetOrAddComponentWithUndo<LayoutElement>(sliderTr.gameObject);
        sliderLe.flexibleWidth = 1f;
        sliderLe.minHeight = 42f;
        Slider slider = GetOrAddComponentWithUndo<Slider>(sliderTr.gameObject);
        slider.minValue = 0f;
        slider.maxValue = 1f;

        Transform bgTr = EnsureChildUI(sliderTr, "Background", uiLayer);
        RectTransform bgRt = bgTr as RectTransform;
        bgRt.anchorMin = new Vector2(0f, 0.5f);
        bgRt.anchorMax = new Vector2(1f, 0.5f);
        bgRt.sizeDelta = new Vector2(0f, 12f);
        GetOrAddComponentWithUndo<Image>(bgTr.gameObject);

        Transform fillAreaTr = EnsureChildUI(sliderTr, "Fill Area", uiLayer);
        RectTransform faRt = fillAreaTr as RectTransform;
        faRt.anchorMin = new Vector2(0f, 0.5f);
        faRt.anchorMax = new Vector2(1f, 0.5f);
        faRt.sizeDelta = new Vector2(-12f, 12f);

        Transform fillTr = EnsureChildUI(fillAreaTr, "Fill", uiLayer);
        StretchFull(fillTr as RectTransform);
        GetOrAddComponentWithUndo<Image>(fillTr.gameObject);

        Transform handleAreaTr = EnsureChildUI(sliderTr, "Handle Slide Area", uiLayer);
        StretchFull(handleAreaTr as RectTransform);
        Transform handleTr = EnsureChildUI(handleAreaTr, "Handle", uiLayer);
        Image handleImg = GetOrAddComponentWithUndo<Image>(handleTr.gameObject);

        slider.fillRect = fillTr as RectTransform;
        slider.handleRect = handleTr as RectTransform;
        slider.targetGraphic = handleImg;
        StyleSliderDetention(slider, theme);

        Transform valTr = EnsureChildUI(rowTr, "ValueText", uiLayer);
        TextMeshProUGUI valTmp = GetOrAddComponentWithUndo<TextMeshProUGUI>(valTr.gameObject);
        if (fontAsset != null) valTmp.font = fontAsset;
        valTmp.text = "100%";
        valTmp.color = theme.textMutedColor;
        valTmp.fontSize = 18f;
        valTmp.alignment = TextAlignmentOptions.MidlineRight;
        valTmp.raycastTarget = false;
        LayoutElement valLe = GetOrAddComponentWithUndo<LayoutElement>(valTr.gameObject);
        valLe.minWidth = 56f;
        valLe.preferredWidth = 56f;

        valueText = valTmp;
        return slider;
    }

    private static void EnsureBackgroundOverlay(Transform bgTr, Color overlayColor)
    {
        Transform overlayTr = bgTr.Find(BackgroundOverlayName);
        if (overlayTr == null)
        {
            GameObject go = CreateUIObject(BackgroundOverlayName, bgTr, bgTr.gameObject.layer);
            Undo.RegisterCreatedObjectUndo(go, "Create MainMenu BackgroundOverlay");
            overlayTr = go.transform;
        }

        StretchFull(overlayTr as RectTransform);
        Image img = GetOrAddComponentWithUndo<Image>(overlayTr.gameObject);
        Undo.RecordObject(img, "Style MainMenu BackgroundOverlay");
        img.color = overlayColor;
        img.raycastTarget = false;
        EditorUtility.SetDirty(img);
    }

    private static void StyleDecorativePanel(GameObject panelGO, Color bgColor, Color borderColor)
    {
        if (panelGO == null) return;

        Image img = panelGO.GetComponent<Image>();
        if (img != null)
        {
            Undo.RecordObject(img, $"Style Decorative Panel {panelGO.name}");
            img.color = bgColor;
            img.raycastTarget = false;
            EditorUtility.SetDirty(img);
        }

        EnsureOutline(panelGO, borderColor, SubtleBorderDistance);
    }

    private static void StyleTmpText(TMP_Text text, Color color, FontStyles style)
    {
        if (text == null) return;

        Undo.RecordObject(text, $"Style TMP {text.name}");
        text.color = color;
        text.fontStyle = style;
        text.raycastTarget = false;
        EditorUtility.SetDirty(text);
    }

    private static void EnsureOutline(GameObject target, Color color, Vector2 distance)
    {
        if (target == null) return;

        Outline outline = target.GetComponent<Outline>();
        if (outline == null) outline = Undo.AddComponent<Outline>(target);

        Undo.RecordObject(outline, $"Configure Outline {target.name}");
        outline.enabled = true;
        outline.effectColor = color;
        outline.effectDistance = distance;
        EditorUtility.SetDirty(outline);
    }

    private static UIThemeSO LoadOrCreateDetentionTheme()
    {
        UIThemeSO existing = AssetDatabase.LoadAssetAtPath<UIThemeSO>(ThemeAssetPath);
        if (existing != null) return existing;

        EnsureFolderExists("Assets/Data");
        EnsureFolderExists(ThemeFolderPath);

        UIThemeSO created = ScriptableObject.CreateInstance<UIThemeSO>();
        AssetDatabase.CreateAsset(created, ThemeAssetPath);
        EditorUtility.SetDirty(created);
        return created;
    }

    private static void StretchFull(RectTransform rt)
    {
        if (rt == null) return;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        rt.pivot = new Vector2(0.5f, 0.5f);
    }

    private static Transform EnsureChildUI(Transform parent, string name, int uiLayer)
    {
        Transform child = parent.Find(name);
        if (child == null)
        {
            GameObject go = CreateUIObject(name, parent, uiLayer);
            Undo.RegisterCreatedObjectUndo(go, $"Create {name}");
            child = go.transform;
        }
        return child;
    }

    private static GameObject CreateUIObject(string name, Transform parent, int uiLayer)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.layer = uiLayer;
        if (parent != null) go.transform.SetParent(parent, false);
        return go;
    }

    private static T GetOrAddComponentWithUndo<T>(GameObject target) where T : Component
    {
        T comp = target.GetComponent<T>();
        if (comp == null) comp = Undo.AddComponent<T>(target);
        return comp;
    }

    private static T FindComponentInScene<T>(Scene activeScene) where T : Component
    {
        T[] all = UnityEngine.Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] != null && all[i].gameObject.scene == activeScene) return all[i];
        }
        return null;
    }

    private static void AssignObjectRef(SerializedObject so, string propName, UnityEngine.Object value)
    {
        SerializedProperty prop = so.FindProperty(propName);
        if (prop != null) prop.objectReferenceValue = value;
    }

    private static void AssignColorProp(SerializedObject so, string propName, Color value)
    {
        SerializedProperty prop = so.FindProperty(propName);
        if (prop != null) prop.colorValue = value;
    }

    private static void EnsureFolderExists(string folderPath)
    {
        if (AssetDatabase.IsValidFolder(folderPath)) return;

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
}
#endif
