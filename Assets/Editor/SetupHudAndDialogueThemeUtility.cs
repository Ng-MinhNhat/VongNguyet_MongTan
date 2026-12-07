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
/// Công cụ Unity Editor tạo/nạp UITheme_Detention.asset và đồng bộ toàn bộ HUD (MENU, Túi đồ + badge,
/// khung nhắc tương tác [E]) cùng DialogueCanvas (hộp thoại, khung tên người nói, ChoiceButton.prefab)
/// theo phong cách Detention (chạy lặp an toàn không nhân đôi Outline hay object con, hỗ trợ Undo).
/// </summary>
public static class SetupHudAndDialogueThemeUtility
{
    private const string ThemeFolderPath = "Assets/Data/UI";
    private const string ThemeAssetPath = "Assets/Data/UI/UITheme_Detention.asset";

    private const string SpeakerNamePlateName = "SpeakerNamePlate";
    private const string DialoguePanelChildName = "DialoguePanel";
    private const string DialogueBackdropName = "DialogueBackdropDim";
    private const string HudTopRightName = "HudTopRight";

    private static readonly Vector2 SubtleBorderDistance = new Vector2(1.5f, -1.5f);

    [MenuItem("Vong Nguyet/UI/31. Apply Detention Theme to HUD & DialogueCanvas", false, 31)]
    public static void ApplyDetentionThemeToHudAndDialogue()
    {
        Scene activeScene = EditorSceneManager.GetActiveScene();
        if (!activeScene.IsValid())
        {
            Debug.LogWarning("[SetupHudAndDialogueThemeUtility] Không có Scene hợp lệ nào đang mở.");
            return;
        }

        // 1. Tạo hoặc nạp UITheme_Detention.asset dùng chung cho toàn bộ các Canvas & Chapter sau
        UIThemeSO theme = LoadOrCreateDetentionTheme(out bool createdTheme);

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Apply Detention Theme to HUD & DialogueCanvas");
        int undoGroup = Undo.GetCurrentGroup();

        List<string> reportItems = new List<string>();

        // 2. Đồng bộ HUD góc trên-trái: nút MENU (PauseCanvas)
        StylePauseHudButton(activeScene, theme, reportItems);

        // 3. Đồng bộ HUD góc trên-phải: nút Túi đồ + badge số lượng + HUD vật phẩm đang cầm (InventoryCanvas)
        StyleInventoryHud(activeScene, theme, reportItems);

        // 4. Đồng bộ khung nhắc tương tác [E] (InteractionPromptCanvas)
        StyleInteractionPrompt(activeScene, theme, reportItems);

        // 5. Đồng bộ DialogueCanvas (hộp thoại chính, khung tên SpeakerNamePlate, chữ thoại & ChoiceButton.prefab)
        StyleDialogueCanvas(activeScene, theme, reportItems);

        Undo.CollapseUndoOperations(undoGroup);
        EditorUtility.SetDirty(theme);
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(activeScene);

        StringBuilder sb = new StringBuilder(1024);
        sb.AppendLine($"[SetupHudAndDialogueThemeUtility] Hoàn tất áp dụng chủ đề Detention trên Scene '{activeScene.name}':");
        sb.AppendLine($"- UIThemeSO: '{ThemeAssetPath}' ({(createdTheme ? "đã tạo mới" : "đã nạp bản hiện có")}).");
        for (int i = 0; i < reportItems.Count; i++)
        {
            sb.AppendLine($"- {reportItems[i]}");
        }
        sb.Append("=> Hãy bấm Ctrl + S để lưu Scene!");
        Debug.Log(sb.ToString());
    }

    // ================= 1. TẠO / NẠP UITHEME_DETENTION.ASSET =================

    private static UIThemeSO LoadOrCreateDetentionTheme(out bool createdNew)
    {
        createdNew = false;
        UIThemeSO existing = AssetDatabase.LoadAssetAtPath<UIThemeSO>(ThemeAssetPath);
        if (existing != null)
        {
            return existing;
        }

        EnsureFolderExists("Assets/Data");
        EnsureFolderExists(ThemeFolderPath);

        UIThemeSO created = ScriptableObject.CreateInstance<UIThemeSO>();
        AssetDatabase.CreateAsset(created, ThemeAssetPath);
        EditorUtility.SetDirty(created);
        createdNew = true;
        return created;
    }

    // ================= 2. HUD NÚT MENU (GÓC TRÊN-TRÁI) =================

    private static void StylePauseHudButton(Scene activeScene, UIThemeSO theme, List<string> report)
    {
        PauseMenuController pauseCtrl = FindComponentInScene<PauseMenuController>(activeScene);
        if (pauseCtrl == null)
        {
            report.Add("HUD MENU: Không tìm thấy PauseMenuController trong Scene.");
            return;
        }

        SerializedObject pauseSO = new SerializedObject(pauseCtrl);
        Button hudPauseBtn = pauseSO.FindProperty("hudPauseButton")?.objectReferenceValue as Button;
        if (hudPauseBtn == null)
        {
            report.Add("HUD MENU: Chưa gắn hudPauseButton trên PauseMenuController.");
            return;
        }

        // Đặt Anchor góc trên-trái kèm padding an toàn cho PC 16:9 và màn hình điện thoại
        RectTransform rt = hudPauseBtn.GetComponent<RectTransform>();
        if (rt != null)
        {
            Undo.RecordObject(rt, "Anchor HUD MENU Top-Left");
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(32f, -28f);
            rt.sizeDelta = new Vector2(136f, 60f);
            EditorUtility.SetDirty(rt);
        }

        StyleThemedButton(hudPauseBtn, theme, theme.borderColor, enableAutoSizeLabel: true, minFont: 18f, maxFont: 24f);
        report.Add($"HUD MENU ('{hudPauseBtn.name}'): nền #1C1916 (ColorBlock Hover/Pressed), viền đồng #6E5A42, chữ #EAE0CC, Anchor trên-trái (32, -28).");
    }

    // ================= 3. HUD TÚI ĐỒ + BADGE + VẬT PHẨM ĐANG CẦM (GÓC TRÊN-PHẢI) =================

    private static void StyleInventoryHud(Scene activeScene, UIThemeSO theme, List<string> report)
    {
        InventoryUIController invCtrl = FindComponentInScene<InventoryUIController>(activeScene);
        if (invCtrl == null)
        {
            report.Add("HUD Túi đồ: Không tìm thấy InventoryUIController trong Scene.");
            return;
        }

        SerializedObject invSO = new SerializedObject(invCtrl);
        Button openBagBtn = invSO.FindProperty("openBagButton")?.objectReferenceValue as Button;
        TMP_Text badgeText = invSO.FindProperty("bagCountBadgeText")?.objectReferenceValue as TMP_Text;
        GameObject equippedHudRoot = invSO.FindProperty("equippedHudRoot")?.objectReferenceValue as GameObject;
        Button unequipBtn = invSO.FindProperty("unequipHudButton")?.objectReferenceValue as Button;
        Image equippedIcon = invSO.FindProperty("equippedHudIcon")?.objectReferenceValue as Image;

        // Đảm bảo nhóm HudTopRight neo góc trên-phải với padding an toàn PC & Mobile
        Transform hudTopRight = invCtrl.transform.Find(HudTopRightName);
        if (hudTopRight is RectTransform hudRt)
        {
            Undo.RecordObject(hudRt, "Anchor HUD Top-Right Safe Padding");
            hudRt.anchorMin = new Vector2(1f, 1f);
            hudRt.anchorMax = new Vector2(1f, 1f);
            hudRt.pivot = new Vector2(1f, 1f);
            hudRt.anchoredPosition = new Vector2(-32f, -28f);
            EditorUtility.SetDirty(hudRt);
        }

        if (openBagBtn != null)
        {
            StyleThemedButton(openBagBtn, theme, theme.borderColor, enableAutoSizeLabel: true, minFont: 18f, maxFont: 24f);
            report.Add($"HUD Túi đồ ('{openBagBtn.name}'): nền #1C1916 (ColorBlock Hover/Pressed), viền đồng #6E5A42, chữ #EAE0CC, Anchor trên-phải (-32, -28).");
        }

        // Badge số lượng túi đồ: nền điểm nhấn hổ phách #C2934B, chữ đậm tối #141210, tắt Raycast Target
        if (badgeText != null)
        {
            Transform badgeBgTr = badgeText.transform.parent;
            if (badgeBgTr != null && (openBagBtn == null || badgeBgTr != openBagBtn.transform))
            {
                Image badgeBgImg = badgeBgTr.GetComponent<Image>();
                if (badgeBgImg != null)
                {
                    Undo.RecordObject(badgeBgImg, "Style BagCountBadgeBg");
                    badgeBgImg.color = theme.accentColor;
                    badgeBgImg.raycastTarget = false;
                    EditorUtility.SetDirty(badgeBgImg);
                }
            }

            Undo.RecordObject(badgeText, "Style BagCountBadgeText");
            badgeText.color = theme.GetDarkTextOnAccentColor();
            badgeText.fontStyle = FontStyles.Bold;
            badgeText.raycastTarget = false;
            EditorUtility.SetDirty(badgeText);
            report.Add("Badge đếm số Túi đồ: nền hổ phách #C2934B, chữ đậm #141210, Raycast=false.");
        }

        // Đồng bộ luôn khung vật phẩm đang cầm trên HUD để toàn bộ góc trên-phải nhất quán tông Detention
        if (equippedHudRoot != null)
        {
            Image eqBg = equippedHudRoot.GetComponent<Image>();
            if (eqBg != null)
            {
                Undo.RecordObject(eqBg, "Style EquippedHudRoot");
                eqBg.color = theme.panelBgColor;
                eqBg.raycastTarget = false;
                EditorUtility.SetDirty(eqBg);
            }

            EnsureOutline(equippedHudRoot, theme.accentColor, SubtleBorderDistance);

            if (equippedIcon != null)
            {
                Undo.RecordObject(equippedIcon, "Disable Raycast on EquippedHudIcon");
                equippedIcon.raycastTarget = false;
                EditorUtility.SetDirty(equippedIcon);
            }

            if (unequipBtn != null)
            {
                StyleThemedButton(unequipBtn, theme, theme.borderColor, enableAutoSizeLabel: false, minFont: 16f, maxFont: 22f);
            }
        }
    }

    // ================= 4. KHUNG NHẮC TƯƠNG TÁC [E] =================

    private static void StyleInteractionPrompt(Scene activeScene, UIThemeSO theme, List<string> report)
    {
        InteractionPromptUI promptUI = FindComponentInScene<InteractionPromptUI>(activeScene);
        if (promptUI == null)
        {
            report.Add("Khung nhắc [E]: Không tìm thấy InteractionPromptUI trong Scene.");
            return;
        }

        SerializedObject promptSO = new SerializedObject(promptUI);
        promptSO.Update();

        GameObject promptRoot = promptSO.FindProperty("promptRoot")?.objectReferenceValue as GameObject;
        TMP_Text promptText = promptSO.FindProperty("promptText")?.objectReferenceValue as TMP_Text;

        // Hạ màu phím [E] từ vàng sáng sang hổ phách dịu #C2934B để ăn khớp cảnh tối Global Light 2D = 0f
        SerializedProperty keyHexProp = promptSO.FindProperty("keyHighlightHex");
        if (keyHexProp != null)
        {
            Undo.RecordObject(promptUI, "Set InteractionPromptUI Key Highlight Hex");
            keyHexProp.stringValue = theme.GetAccentHexRgb();
            promptSO.ApplyModifiedProperties();
            EditorUtility.SetDirty(promptUI);
        }

        if (promptRoot != null)
        {
            Image pillBg = promptRoot.GetComponent<Image>();
            if (pillBg != null)
            {
                Undo.RecordObject(pillBg, "Style InteractionPromptPill");
                pillBg.color = theme.panelBgColor;
                pillBg.raycastTarget = false;
                EditorUtility.SetDirty(pillBg);
            }

            EnsureOutline(promptRoot, theme.borderColor, SubtleBorderDistance);
        }

        if (promptText != null)
        {
            Undo.RecordObject(promptText, "Style PromptText");
            promptText.color = theme.textPrimaryColor;
            promptText.raycastTarget = false;
            EditorUtility.SetDirty(promptText);
        }

        report.Add($"Khung nhắc [E] ('{(promptRoot != null ? promptRoot.name : "Prompt")}'): nền #141210 (a=0.90), viền đồng #6E5A42, phím [E] #{theme.GetAccentHexRgb()}, chữ #EAE0CC, Raycast=false.");
    }

    // ================= 5. DIALOGUE CANVAS & CHOICEBUTTON PREFAB =================

    private static void StyleDialogueCanvas(Scene activeScene, UIThemeSO theme, List<string> report)
    {
        DialogueManager dialogueMgr = FindComponentInScene<DialogueManager>(activeScene);
        if (dialogueMgr == null)
        {
            report.Add("DialogueCanvas: Không tìm thấy DialogueManager trong Scene.");
            return;
        }

        SerializedObject dlgSO = new SerializedObject(dialogueMgr);
        dlgSO.Update();

        TMP_Text nameText = dlgSO.FindProperty("nameText")?.objectReferenceValue as TMP_Text;
        TMP_Text dialogueText = dlgSO.FindProperty("dialogueText")?.objectReferenceValue as TMP_Text;
        GameObject dialoguePanelRoot = dlgSO.FindProperty("dialoguePanel")?.objectReferenceValue as GameObject;
        Button choicePrefab = dlgSO.FindProperty("choiceButtonPrefab")?.objectReferenceValue as Button;

        // Tìm đúng khung hộp thoại DialoguePanel bên trong DialoguePanelRoot
        Transform dialogueBoxTransform = FindDialogueBoxTransform(dialoguePanelRoot, dialogueText);
        if (dialogueBoxTransform != null)
        {
            Image boxBg = dialogueBoxTransform.GetComponent<Image>();
            if (boxBg != null)
            {
                Undo.RecordObject(boxBg, "Style DialoguePanel Background");
                boxBg.color = theme.panelBgColor;
                // Giữ nguyên Raycast Target = true trên hộp thoại chính để bấm chuyển câu thoại mượt mà
                boxBg.raycastTarget = true;
                EditorUtility.SetDirty(boxBg);
            }

            // Nếu DialoguePanel có Button bấm chuyển câu, giữ ColorBlock trắng để không nháy màu nền khi bấm tiếp
            Button boxButton = dialogueBoxTransform.GetComponent<Button>();
            if (boxButton != null)
            {
                Undo.RecordObject(boxButton, "Keep DialoguePanel Button Neutral");
                ColorBlock cb = ColorBlock.defaultColorBlock;
                cb.normalColor = Color.white;
                cb.highlightedColor = Color.white;
                cb.pressedColor = Color.white;
                cb.selectedColor = Color.white;
                boxButton.colors = cb;
                EditorUtility.SetDirty(boxButton);
            }

            EnsureOutline(dialogueBoxTransform.gameObject, theme.borderColor, SubtleBorderDistance);
            report.Add($"Hộp thoại chính ('{dialogueBoxTransform.name}'): nền #141210 (a=0.90), viền đồng #6E5A42, giữ Raycast=true để bấm chuyển thoại.");
        }

        // Làm ấm nhẹ nền tối Backdrop phía sau hộp thoại (giữ nguyên Raycast Target = true chặn bấm xuyên ra phòng)
        if (dialoguePanelRoot != null)
        {
            Transform backdropTr = dialoguePanelRoot.transform.Find(DialogueBackdropName);
            Image backdropImg = backdropTr != null ? backdropTr.GetComponent<Image>() : null;
            if (backdropImg != null)
            {
                Undo.RecordObject(backdropImg, "Tint DialogueBackdropDim");
                backdropImg.color = new Color(0.03f, 0.025f, 0.02f, 0.44f);
                backdropImg.raycastTarget = true;
                EditorUtility.SetDirty(backdropImg);
            }
        }

        // Chuẩn hóa chữ nội dung hội thoại: tông giấy cũ #EAE0CC, lineSpacing thoáng, lề gọn, Raycast=false
        if (dialogueText != null)
        {
            Undo.RecordObject(dialogueText, "Style DialogueText");
            dialogueText.color = theme.textPrimaryColor;
            dialogueText.lineSpacing = 12f;
            dialogueText.raycastTarget = false;
            EditorUtility.SetDirty(dialogueText);

            RectTransform txtRt = dialogueText.rectTransform;
            if (txtRt != null && dialogueBoxTransform != null && txtRt.parent == dialogueBoxTransform)
            {
                Undo.RecordObject(txtRt, "Adjust DialogueText Margins");
                txtRt.anchorMin = Vector2.zero;
                txtRt.anchorMax = Vector2.one;
                txtRt.offsetMin = new Vector2(44f, 22f);
                txtRt.offsetMax = new Vector2(-44f, -44f);
                EditorUtility.SetDirty(txtRt);
            }

            report.Add("Chữ thoại DialogueText: màu giấy cũ #EAE0CC, lineSpacing=12, lề gọn, Raycast=false.");
        }

        // Dựng / cập nhật khung tên người nói SpeakerNamePlate (nền #1C1916, viền #C2934B, chữ in đậm #C2934B)
        if (dialogueBoxTransform != null && nameText != null)
        {
            GameObject namePlateGO = EnsureSpeakerNamePlate(dialogueBoxTransform, nameText, theme);
            SerializedProperty namePlateProp = dlgSO.FindProperty("speakerNamePlate");
            if (namePlateProp != null)
            {
                Undo.RecordObject(dialogueMgr, "Bind SpeakerNamePlate to DialogueManager");
                namePlateProp.objectReferenceValue = namePlateGO;
                dlgSO.ApplyModifiedProperties();
                EditorUtility.SetDirty(dialogueMgr);
            }

            report.Add($"Khung tên người nói ('{SpeakerNamePlateName}'): nền #1C1916, viền & chữ in đậm #C2934B, tự ẩn khi lời dẫn chuyện không có tên, Raycast=false.");
        }

        // Chuẩn hóa ChoiceButton (ưu tiên cập nhật trực tiếp Prefab gốc Assets/Prefabs/ChoiceButton.prefab chuẩn GUID)
        if (choicePrefab != null)
        {
            StyleChoiceButtonPrefabOrTemplate(choicePrefab, theme, report);
        }
    }

    private static GameObject EnsureSpeakerNamePlate(Transform dialogueBoxTransform, TMP_Text nameText, UIThemeSO theme)
    {
        Transform plateTr = dialogueBoxTransform.Find(SpeakerNamePlateName);
        if (plateTr == null)
        {
            GameObject plateGO = new GameObject(SpeakerNamePlateName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            plateGO.layer = dialogueBoxTransform.gameObject.layer;
            Undo.RegisterCreatedObjectUndo(plateGO, "Create SpeakerNamePlate");
            plateTr = plateGO.transform;
            plateTr.SetParent(dialogueBoxTransform, false);
        }

        // Đặt khung tên vắt gọn ở mép trên-trái hộp thoại (giống Detention / Visual Novel cổ điển)
        RectTransform plateRt = plateTr as RectTransform;
        if (plateRt != null)
        {
            Undo.RecordObject(plateRt, "Position SpeakerNamePlate");
            plateRt.anchorMin = new Vector2(0f, 1f);
            plateRt.anchorMax = new Vector2(0f, 1f);
            plateRt.pivot = new Vector2(0f, 0.5f);
            plateRt.anchoredPosition = new Vector2(36f, 2f);
            plateRt.sizeDelta = new Vector2(340f, 48f);
            EditorUtility.SetDirty(plateRt);
        }

        Image plateImg = plateTr.GetComponent<Image>();
        if (plateImg != null)
        {
            Undo.RecordObject(plateImg, "Style SpeakerNamePlate Image");
            plateImg.color = theme.panelBgSoftColor;
            plateImg.raycastTarget = false; // Khung tên chỉ trang trí, không chặn click chuyển thoại
            EditorUtility.SetDirty(plateImg);
        }

        EnsureOutline(plateTr.gameObject, theme.accentColor, SubtleBorderDistance);

        // Chuyển NameText vào trong SpeakerNamePlate để tự ẩn/hiện đồng bộ khi là câu dẫn chuyện
        if (nameText.transform.parent != plateTr)
        {
            Undo.SetTransformParent(nameText.transform, plateTr, "Parent NameText to SpeakerNamePlate");
        }

        RectTransform nameRt = nameText.rectTransform;
        if (nameRt != null)
        {
            Undo.RecordObject(nameRt, "Stretch NameText Inside SpeakerNamePlate");
            nameRt.anchorMin = Vector2.zero;
            nameRt.anchorMax = Vector2.one;
            nameRt.offsetMin = new Vector2(18f, 4f);
            nameRt.offsetMax = new Vector2(-18f, -4f);
            EditorUtility.SetDirty(nameRt);
        }

        Undo.RecordObject(nameText, "Style Speaker NameText");
        nameText.color = theme.accentColor;
        nameText.fontStyle = FontStyles.Bold;
        nameText.alignment = TextAlignmentOptions.MidlineLeft;
        nameText.enableAutoSizing = true;
        nameText.fontSizeMin = 20f;
        nameText.fontSizeMax = 30f;
        nameText.raycastTarget = false;
        EditorUtility.SetDirty(nameText);

        return plateTr.gameObject;
    }

    private static void StyleChoiceButtonPrefabOrTemplate(Button choicePrefab, UIThemeSO theme, List<string> report)
    {
        string prefabPath = AssetDatabase.GetAssetPath(choicePrefab);
        if (!string.IsNullOrEmpty(prefabPath) && PrefabUtility.IsPartOfPrefabAsset(choicePrefab))
        {
            // Sửa Prefab asset chuẩn Unity API (không chạm YAML text)
            GameObject prefabRoot = PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                Button btn = prefabRoot.GetComponent<Button>();
                if (btn != null)
                {
                    ApplyChoiceButtonStyleDirect(btn, theme);
                }

                PrefabUtility.SaveAsPrefabAsset(prefabRoot, prefabPath);
                report.Add($"Nút lựa chọn Prefab ('{prefabPath}'): nền #1C1916 (Hover #2E2720 / Pressed #423526), viền #6E5A42, chữ #EAE0CC AutoSize 18..28, Raycast chữ=false.");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(prefabRoot);
            }
            return;
        }

        // Trường hợp choiceButtonPrefab là template đặt trực tiếp trong Scene
        StyleThemedButton(choicePrefab, theme, theme.borderColor, enableAutoSizeLabel: true, minFont: 18f, maxFont: 28f);
        report.Add($"Nút lựa chọn Template ('{choicePrefab.name}'): đã áp dụng Detention ColorBlock, Outline #6E5A42 và AutoSize 18..28.");
    }

    private static void ApplyChoiceButtonStyleDirect(Button btn, UIThemeSO theme)
    {
        Image img = btn.image;
        if (img != null)
        {
            img.color = Color.white;
            img.raycastTarget = true;
        }

        btn.transition = Selectable.Transition.ColorTint;
        btn.colors = theme.CreateButtonColorBlock();

        Outline outline = btn.GetComponent<Outline>();
        if (outline == null) outline = btn.gameObject.AddComponent<Outline>();
        outline.enabled = true;
        outline.effectColor = theme.borderColor;
        outline.effectDistance = SubtleBorderDistance;

        TMP_Text[] labels = btn.GetComponentsInChildren<TMP_Text>(true);
        for (int i = 0; i < labels.Length; i++)
        {
            TMP_Text lbl = labels[i];
            if (lbl == null) continue;
            lbl.color = theme.textPrimaryColor;
            lbl.enableAutoSizing = true;
            lbl.fontSizeMin = 18f;
            lbl.fontSizeMax = 28f;
            lbl.raycastTarget = false;
        }
    }

    // ================= HÀM TIỆN ÍCH NỘI BỘ =================

    private static void StyleThemedButton(
        Button button,
        UIThemeSO theme,
        Color outlineColor,
        bool enableAutoSizeLabel,
        float minFont,
        float maxFont)
    {
        if (button == null) return;

        Image img = button.image;
        if (img != null)
        {
            Undo.RecordObject(img, $"Style Themed Button Image {button.name}");
            // Đặt Image.color = Color.white để ColorBlock thể hiện đúng 100% bảng màu Detention ở Normal/Hover/Pressed
            img.color = Color.white;
            img.raycastTarget = true;
            EditorUtility.SetDirty(img);
        }

        Undo.RecordObject(button, $"Apply ColorBlock to {button.name}");
        button.transition = Selectable.Transition.ColorTint;
        button.colors = theme.CreateButtonColorBlock();
        EditorUtility.SetDirty(button);

        EnsureOutline(button.gameObject, outlineColor, SubtleBorderDistance);

        TMP_Text[] labels = button.GetComponentsInChildren<TMP_Text>(true);
        for (int i = 0; i < labels.Length; i++)
        {
            TMP_Text lbl = labels[i];
            if (lbl == null) continue;

            // Bỏ qua chữ nằm bên trong badge số lượng túi đồ (đã có màu tối riêng trên nền hổ phách)
            if (lbl.name.IndexOf("Badge", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                continue;
            }

            Undo.RecordObject(lbl, $"Style Button Label {button.name}");
            lbl.color = theme.textPrimaryColor;
            if (enableAutoSizeLabel)
            {
                lbl.enableAutoSizing = true;
                lbl.fontSizeMin = minFont;
                lbl.fontSizeMax = maxFont;
            }
            lbl.raycastTarget = false; // Tắt Raycast Target trên chữ con để tối ưu EventSystem
            EditorUtility.SetDirty(lbl);
        }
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

    private static Transform FindDialogueBoxTransform(GameObject dialoguePanelRoot, TMP_Text dialogueText)
    {
        if (dialoguePanelRoot != null)
        {
            Transform direct = dialoguePanelRoot.transform.Find(DialoguePanelChildName);
            if (direct != null) return direct;
        }

        return dialogueText != null ? dialogueText.transform.parent : null;
    }

    private static T FindComponentInScene<T>(Scene activeScene) where T : Component
    {
        T[] all = UnityEngine.Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] != null && all[i].gameObject.scene == activeScene)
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
