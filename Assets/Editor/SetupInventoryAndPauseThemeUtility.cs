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
/// cho InventoryCanvas (gồm InventorySlot.prefab), PauseCanvas (dọn gọn chỉ giữ 4 nút chức năng, xóa cụm ÂM LƯỢNG thừa)
/// và bảng con CÀI ĐẶT ÂM THANH (SettingsCanvas / SettingsUIController), hỗ trợ Undo &amp; chạy lặp an toàn.
/// </summary>
public static class SetupInventoryAndPauseThemeUtility
{
    private const string ThemeFolderPath = "Assets/Data/UI";
    private const string ThemeAssetPath = "Assets/Data/UI/UITheme_Detention.asset";

    private const string LegacyInlineAudioSectionName = "AudioSettingsSection";

    private static readonly Vector2 SubtleBorderDistance = new Vector2(1.5f, -1.5f);
    private static readonly Vector2 HandleSizeSquare = new Vector2(22f, 22f);

    private static readonly Color InventoryDimColor = new Color(0.039215688f, 0.03529412f, 0.03137255f, 0.72f); // #0A0908 a=0.72
    private static readonly Color PauseDimColor = new Color(0.039215688f, 0.03529412f, 0.03137255f, 0.75f);     // #0A0908 a=0.75
    private static readonly Color SettingsDimColor = new Color(0.039215688f, 0.03529412f, 0.03137255f, 0.78f);  // #0A0908 a=0.78
    private static readonly Color SliderTrackColor = new Color(0.16470589f, 0.14117648f, 0.11764706f, 1f);      // #2A241E
    private static readonly Color MuteBoxBgColor = new Color(0.10980392f, 0.09803922f, 0.08627451f, 1f);        // #1C1916

    // Tông đỏ trầm kinh dị cổ điển dành riêng cho viền & hover nút ĐÓNG
    private static readonly Color CloseBorderCrimson = new Color(0.43137255f, 0.17254902f, 0.17254902f, 0.92f); // #6E2C2C
    private static readonly Color CloseHoverCrimson = new Color(0.24705882f, 0.11372549f, 0.11372549f, 0.95f);  // #3F1D1D
    private static readonly Color ClosePressedCrimson = new Color(0.32941177f, 0.13333334f, 0.13333334f, 0.98f);// #542222

    [MenuItem("Vong Nguyet/UI/32. Apply Detention Theme to InventoryCanvas & PauseCanvas", false, 32)]
    public static void ApplyDetentionThemeToInventoryAndPause()
    {
        Scene activeScene = EditorSceneManager.GetActiveScene();
        if (!activeScene.IsValid())
        {
            Debug.LogWarning("[SetupInventoryAndPauseThemeUtility] Không có Scene hợp lệ nào đang mở.");
            return;
        }

        UIThemeSO theme = LoadOrCreateDetentionTheme();

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Apply Detention Theme to InventoryCanvas, PauseCanvas & Audio Settings");
        int undoGroup = Undo.GetCurrentGroup();

        List<string> report = new List<string>();

        // 1. Chuẩn hóa InventoryCanvas & InventorySlot.prefab
        StyleInventoryCanvas(activeScene, theme, report);

        // 2. Dọn cụm ÂM LƯỢNG trùng lặp ngoài bảng TẠM DỪNG & chuẩn hóa PauseCanvas gọn 4 nút
        StylePauseCanvasClean(activeScene, theme, report);

        // 3. Chuẩn hóa toàn bộ bảng con CÀI ĐẶT ÂM THANH (SettingsCanvas / SettingsUIController) theo UITheme_Detention
        StyleAudioSettingsModal(activeScene, theme, report);

        Undo.CollapseUndoOperations(undoGroup);
        EditorUtility.SetDirty(theme);
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(activeScene);

        StringBuilder sb = new StringBuilder(1024);
        sb.AppendLine($"[SetupInventoryAndPauseThemeUtility] Hoàn tất dọn trùng lặp & chuẩn hóa UI trên Scene '{activeScene.name}':");
        sb.AppendLine($"- Sử dụng UIThemeSO: '{ThemeAssetPath}'.");
        for (int i = 0; i < report.Count; i++)
        {
            sb.AppendLine($"- {report[i]}");
        }
        sb.Append("=> Hãy bấm Ctrl + S để lưu Scene!");
        Debug.Log(sb.ToString());
    }

    // ================= 1. CHUẨN HÓA INVENTORY CANVAS & SLOT PREFAB =================

    private static void StyleInventoryCanvas(Scene activeScene, UIThemeSO theme, List<string> report)
    {
        InventoryUIController invCtrl = FindComponentInScene<InventoryUIController>(activeScene);
        if (invCtrl == null)
        {
            report.Add("InventoryCanvas: Không tìm thấy InventoryUIController trong Scene.");
            return;
        }

        SerializedObject invSO = new SerializedObject(invCtrl);
        GameObject popupRoot = invSO.FindProperty("popupRoot")?.objectReferenceValue as GameObject;
        InventorySlotUI slotPrefab = invSO.FindProperty("slotPrefab")?.objectReferenceValue as InventorySlotUI;
        Image detailIconImage = invSO.FindProperty("detailIconImage")?.objectReferenceValue as Image;
        TMP_Text detailNameText = invSO.FindProperty("detailNameText")?.objectReferenceValue as TMP_Text;
        TMP_Text detailDescText = invSO.FindProperty("detailDescriptionText")?.objectReferenceValue as TMP_Text;
        TMP_Text detailSourceText = invSO.FindProperty("detailSourceText")?.objectReferenceValue as TMP_Text;
        TMP_Text combineStatusText = invSO.FindProperty("combineStatusText")?.objectReferenceValue as TMP_Text;
        Button closeBagBtn = invSO.FindProperty("closeBagButton")?.objectReferenceValue as Button;
        Button useOrEquipBtn = invSO.FindProperty("useOrEquipButton")?.objectReferenceValue as Button;
        Button inspectBtn = invSO.FindProperty("inspectButton")?.objectReferenceValue as Button;
        Button combineBtn = invSO.FindProperty("combineButton")?.objectReferenceValue as Button;
        Button cancelCombineBtn = invSO.FindProperty("cancelCombineButton")?.objectReferenceValue as Button;

        if (popupRoot != null)
        {
            Transform dimTr = popupRoot.transform.Find("DimBackground");
            Image dimImg = dimTr != null ? dimTr.GetComponent<Image>() : popupRoot.GetComponent<Image>();
            if (dimImg != null)
            {
                Undo.RecordObject(dimImg, "Style Inventory DimBackground");
                dimImg.color = InventoryDimColor;
                dimImg.raycastTarget = true;
                EditorUtility.SetDirty(dimImg);
            }

            Transform mainPanelTr = popupRoot.transform.Find("MainPanel");
            if (mainPanelTr != null)
            {
                StyleDecorativePanel(mainPanelTr.gameObject, theme.panelBgColor, theme.borderColor, raycastTarget: false);

                Transform dividerTr = mainPanelTr.Find("HeaderDivider");
                Image dividerImg = dividerTr != null ? dividerTr.GetComponent<Image>() : null;
                if (dividerImg != null)
                {
                    Undo.RecordObject(dividerImg, "Style Inventory HeaderDivider");
                    dividerImg.color = theme.borderColor;
                    dividerImg.raycastTarget = false;
                    EditorUtility.SetDirty(dividerImg);
                }

                Transform titleTr = mainPanelTr.Find("PopupTitleText");
                TMP_Text popupTitle = titleTr != null ? titleTr.GetComponent<TMP_Text>() : null;
                if (popupTitle != null) StyleTmpText(popupTitle, theme.accentColor, FontStyles.Bold);

                Transform gridAreaTr = mainPanelTr.Find("GridArea");
                if (gridAreaTr != null) StyleDecorativePanel(gridAreaTr.gameObject, theme.panelBgSoftColor, theme.borderColor, raycastTarget: false);

                Transform detailPlaceholderTr = mainPanelTr.Find("DetailAreaPlaceholder");
                if (detailPlaceholderTr != null)
                {
                    StyleDecorativePanel(detailPlaceholderTr.gameObject, theme.panelBgSoftColor, theme.borderColor, raycastTarget: false);
                    TMP_Text emptyHint = detailPlaceholderTr.GetComponentInChildren<TMP_Text>(true);
                    if (emptyHint != null) StyleTmpText(emptyHint, theme.textMutedColor, FontStyles.Italic);
                }

                Transform detailPanelTr = mainPanelTr.Find("DetailPanel");
                if (detailPanelTr != null)
                {
                    StyleDecorativePanel(detailPanelTr.gameObject, theme.panelBgColor, theme.borderColor, raycastTarget: false);
                    Transform iconFrameTr = detailPanelTr.Find("DetailIconFrame");
                    if (iconFrameTr != null) StyleDecorativePanel(iconFrameTr.gameObject, theme.panelBgSoftColor, theme.borderColor, raycastTarget: false);
                }
            }
        }

        if (detailIconImage != null)
        {
            Undo.RecordObject(detailIconImage, "Configure DetailIconImage");
            detailIconImage.preserveAspect = true;
            detailIconImage.raycastTarget = false;
            EditorUtility.SetDirty(detailIconImage);
        }

        if (detailNameText != null) StyleTmpText(detailNameText, theme.accentColor, FontStyles.Bold);
        if (detailDescText != null) StyleTmpText(detailDescText, theme.textPrimaryColor, FontStyles.Normal);
        if (detailSourceText != null) StyleTmpText(detailSourceText, theme.accentColor, FontStyles.Italic);
        if (combineStatusText != null) StyleTmpText(combineStatusText, theme.textMutedColor, FontStyles.Normal);

        StyleThemedButton(closeBagBtn, theme, theme.borderColor, minHeight: 56f, attachButtonSound: false);
        StyleThemedButton(useOrEquipBtn, theme, theme.accentColor, minHeight: 58f, attachButtonSound: false);
        StyleThemedButton(inspectBtn, theme, theme.borderColor, minHeight: 56f, attachButtonSound: false);
        StyleThemedButton(combineBtn, theme, theme.borderColor, minHeight: 56f, attachButtonSound: false);
        StyleThemedButton(cancelCombineBtn, theme, theme.borderColor, minHeight: 56f, attachButtonSound: false);

        report.Add("InventoryCanvas: Đã đồng bộ nền #141210, viền #6E5A42, chữ & ColorBlock theo UITheme_Detention.");

        if (slotPrefab != null)
        {
            StyleInventorySlotPrefab(slotPrefab, theme, report);
        }
    }

    private static void StyleInventorySlotPrefab(InventorySlotUI slotPrefab, UIThemeSO theme, List<string> report)
    {
        string prefabPath = AssetDatabase.GetAssetPath(slotPrefab);
        if (string.IsNullOrEmpty(prefabPath) || !PrefabUtility.IsPartOfPrefabAsset(slotPrefab))
        {
            return;
        }

        GameObject prefabRoot = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            InventorySlotUI slotUI = prefabRoot.GetComponent<InventorySlotUI>();
            SerializedObject slotSO = slotUI != null ? new SerializedObject(slotUI) : null;

            Button slotBtn = slotSO != null
                ? slotSO.FindProperty("slotButton")?.objectReferenceValue as Button
                : prefabRoot.GetComponent<Button>();
            Image iconImg = slotSO != null ? slotSO.FindProperty("iconImage")?.objectReferenceValue as Image : null;
            TMP_Text qtyTxt = slotSO != null ? slotSO.FindProperty("quantityText")?.objectReferenceValue as TMP_Text : null;
            GameObject selectionHl = slotSO != null ? slotSO.FindProperty("selectionHighlight")?.objectReferenceValue as GameObject : null;

            if (slotBtn != null)
            {
                Image bgImg = slotBtn.image;
                if (bgImg != null)
                {
                    bgImg.color = Color.white;
                    bgImg.raycastTarget = true;
                }

                slotBtn.transition = Selectable.Transition.ColorTint;
                slotBtn.colors = theme.CreateButtonColorBlock();

                Outline outline = slotBtn.GetComponent<Outline>();
                if (outline == null) outline = slotBtn.gameObject.AddComponent<Outline>();
                outline.enabled = true;
                outline.effectColor = theme.borderColor;
                outline.effectDistance = SubtleBorderDistance;
            }

            if (iconImg != null)
            {
                iconImg.preserveAspect = true;
                iconImg.raycastTarget = false;
            }

            if (qtyTxt != null)
            {
                qtyTxt.color = theme.textPrimaryColor;
                qtyTxt.raycastTarget = false;
            }

            if (selectionHl != null)
            {
                Image hlImg = selectionHl.GetComponent<Image>();
                if (hlImg != null)
                {
                    hlImg.color = new Color(theme.accentColor.r, theme.accentColor.g, theme.accentColor.b, 0.28f);
                    hlImg.raycastTarget = false;
                }

                Outline hlOutline = selectionHl.GetComponent<Outline>();
                if (hlOutline == null) hlOutline = selectionHl.AddComponent<Outline>();
                hlOutline.enabled = true;
                hlOutline.effectColor = theme.accentColor;
                hlOutline.effectDistance = new Vector2(2f, -2f);
            }

            PrefabUtility.SaveAsPrefabAsset(prefabRoot, prefabPath);
            report.Add($"InventorySlot Prefab ('{prefabPath}'): Đã đồng bộ viền chọn #C2934B và tắt Raycast trên icon/số lượng.");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(prefabRoot);
        }
    }

    // ================= 2. DỌN CỤM ÂM LƯỢNG TRÙNG LẶP & CHUẨN HÓA PAUSE CANVAS =================

    private static void StylePauseCanvasClean(Scene activeScene, UIThemeSO theme, List<string> report)
    {
        PauseMenuController pauseCtrl = FindComponentInScene<PauseMenuController>(activeScene);
        if (pauseCtrl == null)
        {
            report.Add("PauseCanvas: Không tìm thấy PauseMenuController trong Scene.");
            return;
        }

        SerializedObject pauseSO = new SerializedObject(pauseCtrl);
        GameObject pausePanelRoot = pauseSO.FindProperty("pausePanelRoot")?.objectReferenceValue as GameObject;
        Button resumeBtn = pauseSO.FindProperty("resumeButton")?.objectReferenceValue as Button;
        Button saveBtn = pauseSO.FindProperty("saveButton")?.objectReferenceValue as Button;
        Button settingsBtn = pauseSO.FindProperty("settingsButton")?.objectReferenceValue as Button;
        Button mainMenuBtn = pauseSO.FindProperty("mainMenuButton")?.objectReferenceValue as Button;
        TMP_Text feedbackText = pauseSO.FindProperty("feedbackText")?.objectReferenceValue as TMP_Text;

        if (pausePanelRoot == null)
        {
            report.Add("PauseCanvas: Chưa gán pausePanelRoot trên PauseMenuController.");
            return;
        }

        Image dimmerImg = pausePanelRoot.GetComponent<Image>();
        if (dimmerImg != null)
        {
            Undo.RecordObject(dimmerImg, "Style Pause Dimmer");
            dimmerImg.color = PauseDimColor;
            dimmerImg.raycastTarget = true;
            EditorUtility.SetDirty(dimmerImg);
        }

        Transform pauseWindowTr = pausePanelRoot.transform.Find("PauseWindow");
        if (pauseWindowTr == null)
        {
            report.Add("PauseCanvas: Không tìm thấy PauseWindow bên trong PausePanelRoot.");
            return;
        }

        // Xóa sạch cụm ÂM LƯỢNG inline thừa ngoài bảng TẠM DỪNG qua Undo.DestroyObjectImmediate
        int removedDuplicates = RemoveRedundantInlineAudioSections(pauseWindowTr);

        // Thu gọn lại PauseWindow cân đối cho đúng 4 nút: TIẾP TỤC, LƯU GAME, CÀI ĐẶT, VỀ MENU CHÍNH
        RectTransform winRt = pauseWindowTr as RectTransform;
        if (winRt != null)
        {
            Undo.RecordObject(winRt, "Resize PauseWindow Clean 4-Button Layout");
            winRt.sizeDelta = new Vector2(520f, 560f);
            EditorUtility.SetDirty(winRt);
        }

        VerticalLayoutGroup winLayout = pauseWindowTr.GetComponent<VerticalLayoutGroup>();
        if (winLayout != null)
        {
            Undo.RecordObject(winLayout, "Tune PauseWindow VerticalLayoutGroup");
            winLayout.spacing = 16f;
            winLayout.padding = new RectOffset(40, 40, 32, 30);
            winLayout.childControlWidth = true;
            winLayout.childControlHeight = true;
            winLayout.childForceExpandWidth = true;
            winLayout.childForceExpandHeight = false;
            EditorUtility.SetDirty(winLayout);
        }

        StyleDecorativePanel(pauseWindowTr.gameObject, theme.panelBgColor, theme.borderColor, raycastTarget: true);

        TMP_Text titleText = pauseWindowTr.Find("TitleText")?.GetComponent<TMP_Text>();
        if (titleText != null) StyleTmpText(titleText, theme.accentColor, FontStyles.Bold);
        if (feedbackText != null) StyleTmpText(feedbackText, theme.accentColor, FontStyles.Normal);

        // Chuẩn hóa gọn 4 nút của bảng TẠM DỪNG
        StyleThemedButton(resumeBtn, theme, theme.accentColor, minHeight: 62f, attachButtonSound: false);
        StyleThemedButton(saveBtn, theme, theme.borderColor, minHeight: 60f, attachButtonSound: false);
        StyleThemedButton(settingsBtn, theme, theme.borderColor, minHeight: 60f, attachButtonSound: false);
        StyleThemedButton(mainMenuBtn, theme, theme.borderColor, minHeight: 60f, attachButtonSound: false);

        string cleanupNote = removedDuplicates > 0
            ? $"Đã XÓA {removedDuplicates} cụm 'ÂM LƯỢNG' thừa bên ngoài"
            : "Đã gọn sạch (không có cụm 'ÂM LƯỢNG' thừa)";
        report.Add(
            $"PauseCanvas (TẠM DỪNG): {cleanupNote}; thu gọn PauseWindow (520x560) còn đúng 4 nút [TIẾP TỤC, LƯU GAME, CÀI ĐẶT, VỀ MENU CHÍNH]."
        );
    }

    private static int RemoveRedundantInlineAudioSections(Transform pauseWindowTr)
    {
        int removedCount = 0;

        // 1. Xóa theo đúng tên cụm inline cũ AudioSettingsSection
        Transform inlineSection = pauseWindowTr.Find(LegacyInlineAudioSectionName);
        if (inlineSection != null)
        {
            Undo.DestroyObjectImmediate(inlineSection.gameObject);
            removedCount++;
        }

        // 2. Quét thêm bất kỳ object con nào bên trong PauseWindow có gắn AudioSettingsSliderBinder
        AudioSettingsSliderBinder[] leftoverBinders = pauseWindowTr.GetComponentsInChildren<AudioSettingsSliderBinder>(true);
        for (int i = leftoverBinders.Length - 1; i >= 0; i--)
        {
            if (leftoverBinders[i] == null) continue;
            if (leftoverBinders[i].transform == pauseWindowTr)
            {
                Undo.DestroyObjectImmediate(leftoverBinders[i]);
            }
            else
            {
                Undo.DestroyObjectImmediate(leftoverBinders[i].gameObject);
            }
            removedCount++;
        }

        return removedCount;
    }

    // ================= 3. CHUẨN HÓA BẢNG CON CÀI ĐẶT ÂM THANH (SETTINGSCANVAS) =================

    private static void StyleAudioSettingsModal(Scene activeScene, UIThemeSO theme, List<string> report)
    {
        SettingsUIController settingsCtrl = FindComponentInScene<SettingsUIController>(activeScene);
        if (settingsCtrl == null)
        {
            report.Add("SettingsCanvas (CÀI ĐẶT ÂM THANH): Không tìm thấy SettingsUIController trong Scene.");
            return;
        }

        SerializedObject settingsSO = new SerializedObject(settingsCtrl);
        settingsSO.Update();

        GameObject panelRoot = settingsSO.FindProperty("panelRoot")?.objectReferenceValue as GameObject;
        Slider masterSlider = settingsSO.FindProperty("masterSlider")?.objectReferenceValue as Slider;
        Slider bgmSlider = settingsSO.FindProperty("bgmSlider")?.objectReferenceValue as Slider;
        Slider sfxSlider = settingsSO.FindProperty("sfxSlider")?.objectReferenceValue as Slider;
        TMP_Text masterValText = settingsSO.FindProperty("masterValueText")?.objectReferenceValue as TMP_Text;
        TMP_Text bgmValText = settingsSO.FindProperty("bgmValueText")?.objectReferenceValue as TMP_Text;
        TMP_Text sfxValText = settingsSO.FindProperty("sfxValueText")?.objectReferenceValue as TMP_Text;
        Toggle muteToggle = settingsSO.FindProperty("muteToggle")?.objectReferenceValue as Toggle;
        Button testSfxBtn = settingsSO.FindProperty("testSfxButton")?.objectReferenceValue as Button;
        Button closeBtn = settingsSO.FindProperty("closeButton")?.objectReferenceValue as Button;
        Button backdropCloseBtn = settingsSO.FindProperty("backdropCloseButton")?.objectReferenceValue as Button;

        if (panelRoot == null)
        {
            report.Add("SettingsCanvas (CÀI ĐẶT ÂM THANH): Chưa gán panelRoot trên SettingsUIController.");
            return;
        }

        // Loại bỏ AudioSettingsSliderBinder trùng lặp nếu từng gắn nhầm lên SettingsCanvas (tránh 2 listener cùng sửa 1 Slider)
        AudioSettingsSliderBinder[] dupBinders = settingsCtrl.GetComponentsInChildren<AudioSettingsSliderBinder>(true);
        for (int i = dupBinders.Length - 1; i >= 0; i--)
        {
            if (dupBinders[i] != null)
            {
                Undo.DestroyObjectImmediate(dupBinders[i]);
            }
        }

        // Nền tối Dimmer phía sau (BackdropCloseButton vẫn giữ Raycast = true để bấm ra ngoài là đóng)
        if (backdropCloseBtn != null && backdropCloseBtn.image != null)
        {
            Undo.RecordObject(backdropCloseBtn.image, "Style Settings Backdrop");
            backdropCloseBtn.image.color = SettingsDimColor;
            backdropCloseBtn.image.raycastTarget = true;
            EditorUtility.SetDirty(backdropCloseBtn.image);
        }

        // Khung bảng chính SettingsWindow: panelBgColor + viền Outline mảnh borderColor (giữ Raycast = true chặn xuyên xuống Backdrop)
        Transform windowTr = panelRoot.transform.Find("SettingsWindow");
        if (windowTr != null)
        {
            StyleDecorativePanel(windowTr.gameObject, theme.panelBgColor, theme.borderColor, raycastTarget: true);
        }

        // Tắt Raycast Target & chuẩn hóa màu chữ textPrimaryColor (#EAE0CC) trên toàn bộ TMP_Text con trước
        TMP_Text[] allTexts = panelRoot.GetComponentsInChildren<TMP_Text>(true);
        for (int i = 0; i < allTexts.Length; i++)
        {
            if (allTexts[i] != null)
            {
                StyleTmpText(allTexts[i], theme.textPrimaryColor, allTexts[i].fontStyle);
            }
        }

        // Tiêu đề CÀI ĐẶT ÂM THANH màu điểm nhấn hổ phách accentColor (#C2934B)
        Transform titleTr = windowTr != null ? windowTr.Find("TitleText") : FindDescendantByName(panelRoot.transform, "TitleText");
        TMP_Text titleTmp = titleTr != null ? titleTr.GetComponent<TMP_Text>() : null;
        if (titleTmp != null)
        {
            StyleTmpText(titleTmp, theme.accentColor, FontStyles.Bold);
        }

        // 3 thanh trượt Slider: track #2A241E, fill accentColor (#C2934B), handle textPrimaryColor (#EAE0CC) vuông cố định 22x22
        StyleDetentionSlider(masterSlider, masterValText, theme);
        StyleDetentionSlider(bgmSlider, bgmValText, theme);
        StyleDetentionSlider(sfxSlider, sfxValText, theme);

        // Checkbox Mute: nền ô #1C1916, viền borderColor, dấu tick accentColor (#C2934B)
        StyleDetentionMuteToggle(muteToggle, theme);

        // Nút NGHE THỬ SFX: panelBgSoftColor + viền borderColor + ColorBlock chuẩn + UIButtonSound
        StyleThemedButton(testSfxBtn, theme, theme.borderColor, minHeight: 68f, attachButtonSound: true);

        // Nút ĐÓNG: panelBgSoftColor + viền & hover đỏ trầm #6E2C2C kinh dị cổ điển + UIButtonSound
        StyleCrimsonCloseButton(closeBtn, theme, minHeight: 68f);

        // Đánh dấu bẩn Controller để giữ chắc toàn bộ liên kết serialized
        EditorUtility.SetDirty(settingsCtrl);

        report.Add(
            "SettingsCanvas (CÀI ĐẶT ÂM THANH): Đã chuẩn hóa theo UITheme_Detention — nền #141210 + viền #6E5A42, " +
            "tiêu đề #C2934B, nhãn & % màu #EAE0CC (Raycast=false), 3 Slider (track #2A241E, fill #C2934B, handle 22x22 cố định), " +
            "Mute (#1C1916 + tick #C2934B), nút NGHE THỬ SFX & ĐÓNG (đỏ trầm #6E2C2C) gắn UIButtonSound."
        );
    }

    private static void StyleDetentionSlider(Slider slider, TMP_Text percentText, UIThemeSO theme)
    {
        if (slider == null) return;

        // Track nền (#2A241E)
        Transform bgTr = slider.transform.Find("Background");
        Image bgImg = bgTr != null ? bgTr.GetComponent<Image>() : null;
        if (bgImg != null)
        {
            Undo.RecordObject(bgImg, $"Style Slider Background {slider.name}");
            bgImg.color = SliderTrackColor;
            bgImg.raycastTarget = true;
            EditorUtility.SetDirty(bgImg);
        }

        // Thanh kéo Fill (accentColor #C2934B, tắt Raycast Target)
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

        // Tay cầm Handle: cố định vuông 22x22 và giữ Handle Slide Area height = 0 để Unity Slider không bao giờ kéo giãn Handle theo chiều cao hàng
        if (slider.handleRect != null)
        {
            RectTransform handleRt = slider.handleRect;
            RectTransform handleAreaRt = handleRt.parent as RectTransform;
            if (handleAreaRt != null)
            {
                Undo.RecordObject(handleAreaRt, $"Fix Handle Slide Area Height {slider.name}");
                handleAreaRt.anchorMin = new Vector2(0f, 0.5f);
                handleAreaRt.anchorMax = new Vector2(1f, 0.5f);
                handleAreaRt.pivot = new Vector2(0.5f, 0.5f);
                handleAreaRt.offsetMin = new Vector2(HandleSizeSquare.x * 0.5f, 0f);
                handleAreaRt.offsetMax = new Vector2(-HandleSizeSquare.x * 0.5f, 0f);
                EditorUtility.SetDirty(handleAreaRt);
            }

            Undo.RecordObject(handleRt, $"Fix Handle Square 22x22 {slider.name}");
            handleRt.anchorMin = new Vector2(0.5f, 0.5f);
            handleRt.anchorMax = new Vector2(0.5f, 0.5f);
            handleRt.pivot = new Vector2(0.5f, 0.5f);
            handleRt.anchoredPosition = Vector2.zero;
            handleRt.sizeDelta = HandleSizeSquare;
            EditorUtility.SetDirty(handleRt);

            Image handleImg = handleRt.GetComponent<Image>();
            if (handleImg != null)
            {
                Undo.RecordObject(handleImg, $"Style Slider Handle {slider.name}");
                handleImg.color = theme.textPrimaryColor;
                handleImg.raycastTarget = true;
                EditorUtility.SetDirty(handleImg);
                slider.targetGraphic = handleImg;
            }

            EnsureOutline(handleRt.gameObject, theme.borderColor, new Vector2(1f, -1f));
        }

        Undo.RecordObject(slider, $"Style Slider ColorBlock {slider.name}");
        slider.transition = Selectable.Transition.ColorTint;
        ColorBlock cb = ColorBlock.defaultColorBlock;
        cb.normalColor = Color.white;
        cb.highlightedColor = new Color(1f, 0.98f, 0.92f, 1f);
        cb.pressedColor = theme.accentColor;
        cb.selectedColor = Color.white;
        cb.disabledColor = new Color(0.55f, 0.52f, 0.48f, 0.55f);
        cb.colorMultiplier = 1f;
        cb.fadeDuration = 0.08f;
        slider.colors = cb;
        EditorUtility.SetDirty(slider);

        // Đồng bộ chữ % trong Edit Mode khớp ngay giá trị Slider hiện tại để không bị lệch hiển thị
        if (percentText != null)
        {
            StyleTmpText(percentText, theme.textPrimaryColor, FontStyles.Bold);
            int pct = Mathf.RoundToInt(Mathf.Clamp01(slider.value) * 100f);
            percentText.text = $"{pct}%";
            EditorUtility.SetDirty(percentText);
        }
    }

    private static void StyleDetentionMuteToggle(Toggle muteToggle, UIThemeSO theme)
    {
        if (muteToggle == null) return;

        // Nền ô checkbox #1C1916 + viền borderColor
        Graphic boxGraphic = muteToggle.targetGraphic;
        if (boxGraphic == null)
        {
            Transform bgTr = muteToggle.transform.Find("Background");
            if (bgTr != null) boxGraphic = bgTr.GetComponent<Image>();
        }

        if (boxGraphic != null)
        {
            Undo.RecordObject(boxGraphic, "Style Mute Toggle Box");
            boxGraphic.color = MuteBoxBgColor;
            boxGraphic.raycastTarget = true;
            EditorUtility.SetDirty(boxGraphic);
            EnsureOutline(boxGraphic.gameObject, theme.borderColor, SubtleBorderDistance);
        }

        // Dấu tick màu accentColor (#C2934B), tắt Raycast Target
        if (muteToggle.graphic != null)
        {
            Undo.RecordObject(muteToggle.graphic, "Style Mute Toggle Checkmark");
            muteToggle.graphic.color = theme.accentColor;
            muteToggle.graphic.raycastTarget = false;
            EditorUtility.SetDirty(muteToggle.graphic);
        }

        Undo.RecordObject(muteToggle, "Style Mute Toggle ColorBlock");
        muteToggle.transition = Selectable.Transition.ColorTint;
        ColorBlock cb = ColorBlock.defaultColorBlock;
        cb.normalColor = Color.white;
        cb.highlightedColor = new Color(1.20f, 1.16f, 1.10f, 1f);
        cb.pressedColor = new Color(0.86f, 0.82f, 0.76f, 1f);
        cb.selectedColor = Color.white;
        cb.disabledColor = new Color(0.6f, 0.6f, 0.6f, 0.5f);
        cb.colorMultiplier = 1f;
        cb.fadeDuration = 0.08f;
        muteToggle.colors = cb;
        EditorUtility.SetDirty(muteToggle);

        TMP_Text label = muteToggle.GetComponentInChildren<TMP_Text>(true);
        if (label != null)
        {
            StyleTmpText(label, theme.textPrimaryColor, FontStyles.Bold);
        }
    }

    // ================= HÀM TIỆN ÍCH CHUNG =================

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

    private static void StyleDecorativePanel(GameObject panelGO, Color bgColor, Color borderColor, bool raycastTarget)
    {
        if (panelGO == null) return;

        Image img = panelGO.GetComponent<Image>();
        if (img != null)
        {
            Undo.RecordObject(img, $"Style Panel {panelGO.name}");
            img.color = bgColor;
            img.raycastTarget = raycastTarget;
            EditorUtility.SetDirty(img);
        }

        EnsureOutline(panelGO, borderColor, SubtleBorderDistance);
    }

    private static void StyleThemedButton(Button button, UIThemeSO theme, Color outlineColor, float minHeight, bool attachButtonSound)
    {
        if (button == null) return;

        Image img = button.image;
        if (img != null)
        {
            Undo.RecordObject(img, $"Style Button Image {button.name}");
            img.color = Color.white; // ColorBlock điều khiển màu chuẩn từ panelBgSoftColor
            img.raycastTarget = true;
            EditorUtility.SetDirty(img);
        }

        Undo.RecordObject(button, $"Apply ColorBlock {button.name}");
        button.transition = Selectable.Transition.ColorTint;
        button.colors = theme.CreateButtonColorBlock();
        EditorUtility.SetDirty(button);

        EnsureOutline(button.gameObject, outlineColor, SubtleBorderDistance);
        TuneButtonLayoutMinHeight(button, minHeight);
        StyleButtonLabels(button, theme.textPrimaryColor);

        if (attachButtonSound)
        {
            EnsureUIButtonSound(button.gameObject, AudioKeys.SFX_UI_Click);
        }
    }

    private static void StyleCrimsonCloseButton(Button closeButton, UIThemeSO theme, float minHeight)
    {
        if (closeButton == null) return;

        Image img = closeButton.image;
        if (img != null)
        {
            Undo.RecordObject(img, $"Style Close Button Image {closeButton.name}");
            img.color = Color.white;
            img.raycastTarget = true;
            EditorUtility.SetDirty(img);
        }

        ColorBlock cb = theme.CreateButtonColorBlock();
        cb.normalColor = theme.panelBgSoftColor;
        cb.highlightedColor = CloseHoverCrimson;
        cb.pressedColor = ClosePressedCrimson;
        cb.selectedColor = CloseHoverCrimson;

        Undo.RecordObject(closeButton, $"Apply Crimson Detention ColorBlock {closeButton.name}");
        closeButton.transition = Selectable.Transition.ColorTint;
        closeButton.colors = cb;
        EditorUtility.SetDirty(closeButton);

        EnsureOutline(closeButton.gameObject, CloseBorderCrimson, SubtleBorderDistance);
        TuneButtonLayoutMinHeight(closeButton, minHeight);
        StyleButtonLabels(closeButton, theme.textPrimaryColor);
        EnsureUIButtonSound(closeButton.gameObject, AudioKeys.SFX_UI_Click);
    }

    private static void TuneButtonLayoutMinHeight(Button button, float minHeight)
    {
        LayoutElement le = button.GetComponent<LayoutElement>();
        if (le != null)
        {
            Undo.RecordObject(le, $"Tune Mobile Touch Height {button.name}");
            le.minHeight = minHeight;
            le.preferredHeight = minHeight;
            EditorUtility.SetDirty(le);
        }
    }

    private static void StyleButtonLabels(Button button, Color textColor)
    {
        TMP_Text[] labels = button.GetComponentsInChildren<TMP_Text>(true);
        for (int i = 0; i < labels.Length; i++)
        {
            if (labels[i] != null)
            {
                StyleTmpText(labels[i], textColor, FontStyles.Bold);
            }
        }
    }

    private static void EnsureUIButtonSound(GameObject buttonGO, string sfxKey)
    {
        if (buttonGO == null) return;

        UIButtonSound sound = buttonGO.GetComponent<UIButtonSound>();
        if (sound == null)
        {
            sound = Undo.AddComponent<UIButtonSound>(buttonGO);
        }

        Undo.RecordObject(sound, $"Configure UIButtonSound on {buttonGO.name}");
        SerializedObject so = new SerializedObject(sound);
        so.Update();
        SerializedProperty keyProp = so.FindProperty("sfxKey");
        if (keyProp != null) keyProp.stringValue = sfxKey;
        SerializedProperty uiChanProp = so.FindProperty("useDedicatedUiChannel");
        if (uiChanProp != null) uiChanProp.boolValue = true;
        so.ApplyModifiedProperties();
        EditorUtility.SetDirty(sound);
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
        if (outline == null)
        {
            outline = Undo.AddComponent<Outline>(target);
        }

        Undo.RecordObject(outline, $"Configure Outline on {target.name}");
        outline.enabled = true;
        outline.effectColor = color;
        outline.effectDistance = distance;
        EditorUtility.SetDirty(outline);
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

    private static Transform FindDescendantByName(Transform root, string targetName)
    {
        if (root == null) return null;

        Transform[] all = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] != null && string.Equals(all[i].name, targetName, StringComparison.OrdinalIgnoreCase))
            {
                return all[i];
            }
        }
        return null;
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
