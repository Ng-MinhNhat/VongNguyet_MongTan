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
/// Công cụ Unity Editor cấu hình TextureImporter & gắn đồ họa phong cách Detention cho Mini-game Két sắt (KeypadCanvas):
/// 1) Cấu hình Sprite (Single), alphaIsTransparency=true, mipmapEnabled=false, FilterMode.Bilinear, CompressedHQ
///    (kèm viền 9-slice cho nút cơ học) cho bộ Sprite trong Assets/Art/Minigames/Keypad/.
/// 2) Gắn UI_Keypad_Panel vào KeypadWindow (preserveAspect = true), UI_Keypad_DisplayBg vào DisplayBox,
///    và UI_Keypad_Button_Normal + SpriteSwap(pressedSprite = UI_Keypad_Button_Pressed) cho toàn bộ 14 phím bấm.
/// 3) Chuẩn hóa màu chữ màn hình mã số (#D8E2C8, bật Auto Size), màu chữ phím (#EDE4CE), tắt Raycast Target
///    trên toàn bộ ảnh trang trí và chữ TMP để giảm tải EventSystem, đảm bảo vùng bấm rộng rãi cho Mobile.
/// </summary>
public static class SetupKeypadMinigameArtUtility
{
    private const string PanelAssetPath = "Assets/Art/Minigames/Keypad/UI_Keypad_Panel.png";
    private const string DisplayBgAssetPath = "Assets/Art/Minigames/Keypad/UI_Keypad_DisplayBg.png";
    private const string ButtonNormalAssetPath = "Assets/Art/Minigames/Keypad/UI_Keypad_Button_Normal.png";
    private const string ButtonPressedAssetPath = "Assets/Art/Minigames/Keypad/UI_Keypad_Button_Pressed.png";

    private const string KeypadWindowName = "KeypadWindow";
    private const string DisplayBoxName = "DisplayBox";
    private const string NumpadGridName = "NumpadGrid";
    private const string ActionRowName = "ActionRow";

    // Viền 9-slice cho phím cơ học 256x256 giúp bo góc đồng/sắt sắc nét trên cả phím số lẫn nút XÁC NHẬN / ĐÓNG
    private static readonly Vector4 KeyNineSliceBorder = new Vector4(44f, 44f, 44f, 44f);

    // Bảng màu vintage Detention cho Két sắt: chữ màn hình xanh-ngà dịu #D8E2C8, chữ phím giấy ngà #EDE4CE
    private static readonly Color DisplayPhosphorColor = new Color(0.84705883f, 0.8862745f, 0.78431374f, 1f); // #D8E2C8
    private static readonly Color ButtonLabelIvoryColor = new Color(0.92941177f, 0.89411765f, 0.80784315f, 1f); // #EDE4CE
    private static readonly Color TitleVintageColor = new Color(0.9098039f, 0.8745098f, 0.78431374f, 1f);       // #E8DFC8
    private static readonly Color SubmitSubtleTint = new Color(0.88f, 0.95f, 0.86f, 1f);
    private static readonly Color CloseSubtleTint = new Color(0.96f, 0.85f, 0.83f, 1f);
    private static readonly Color VintageBackdropColor = new Color(0.03f, 0.03f, 0.04f, 0.80f);

    // Bố cục chuẩn 4:5 (640x800) khớp tỉ lệ UI_Keypad_Panel (1024x1280), lọt gọn vùng lõm bên trong khung sắt
    private static readonly Vector2 WindowSize = new Vector2(640f, 800f);
    private static readonly Vector2 DisplayBoxSize = new Vector2(368f, 104f);
    private static readonly Vector2 NumpadGridSize = new Vector2(368f, 326f);
    private static readonly Vector2 NumpadCellSize = new Vector2(114f, 74f);
    private static readonly Vector2 NumpadSpacing = new Vector2(13f, 10f);
    private static readonly Vector2 ActionRowSize = new Vector2(368f, 64f);

    [MenuItem("Vong Nguyet/Art/28. Setup Keypad Minigame UI Art", false, 28)]
    public static void SetupKeypadMinigameArt()
    {
        // Quét lại AssetDatabase để nhận diện các PNG mới trước khi cấu hình TextureImporter
        AssetDatabase.Refresh();

        Sprite panelSprite = ConfigureAndLoadSprite(PanelAssetPath, Vector4.zero);
        Sprite displayBgSprite = ConfigureAndLoadSprite(DisplayBgAssetPath, Vector4.zero);
        Sprite buttonNormalSprite = ConfigureAndLoadSprite(ButtonNormalAssetPath, KeyNineSliceBorder);
        Sprite buttonPressedSprite = ConfigureAndLoadSprite(ButtonPressedAssetPath, KeyNineSliceBorder);

        if (panelSprite == null || displayBgSprite == null || buttonNormalSprite == null || buttonPressedSprite == null)
        {
            Debug.LogError(
                "[SetupKeypadMinigameArtUtility] Thiếu Sprite nguồn trong Assets/Art/Minigames/Keypad/. " +
                $"Panel={(panelSprite != null)}, DisplayBg={(displayBgSprite != null)}, " +
                $"BtnNormal={(buttonNormalSprite != null)}, BtnPressed={(buttonPressedSprite != null)}."
            );
            return;
        }

        Scene activeScene = EditorSceneManager.GetActiveScene();
        if (!activeScene.IsValid())
        {
            Debug.LogWarning("[SetupKeypadMinigameArtUtility] Không có Scene hợp lệ nào đang mở.");
            return;
        }

        // Tìm KeypadUIController kể cả khi Panel đang tắt (FindObjectsInactive.Include)
        KeypadUIController controller = FindKeypadControllerInScene(activeScene);
        if (controller == null)
        {
            Debug.LogWarning(
                $"[SetupKeypadMinigameArtUtility] Không tìm thấy KeypadUIController trong Scene '{activeScene.name}'. " +
                "Hãy mở SampleScene rồi chạy lại menu này."
            );
            return;
        }

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Setup Keypad Minigame UI Art");
        int undoGroup = Undo.GetCurrentGroup();

        List<string> boundReport = new List<string>();
        SerializedObject ctrlSO = new SerializedObject(controller);
        ctrlSO.Update();

        GameObject panelRoot = ctrlSO.FindProperty("panelRoot")?.objectReferenceValue as GameObject;
        TMP_Text titleText = ctrlSO.FindProperty("titleText")?.objectReferenceValue as TMP_Text;
        TMP_Text displayText = ctrlSO.FindProperty("displayText")?.objectReferenceValue as TMP_Text;
        TMP_Text statusText = ctrlSO.FindProperty("statusText")?.objectReferenceValue as TMP_Text;
        Button[] digitButtons = ReadArrayProperty<Button>(ctrlSO.FindProperty("digitButtons"));
        Button backspaceButton = ctrlSO.FindProperty("backspaceButton")?.objectReferenceValue as Button;
        Button clearButton = ctrlSO.FindProperty("clearButton")?.objectReferenceValue as Button;
        Button submitButton = ctrlSO.FindProperty("submitButton")?.objectReferenceValue as Button;
        Button closeButton = ctrlSO.FindProperty("closeButton")?.objectReferenceValue as Button;

        // Làm tối dịu lớp nền mờ phía sau két sắt (giữ raycastTarget = true để chặn click xuyên ra phòng)
        if (panelRoot != null)
        {
            Image dimImg = panelRoot.GetComponent<Image>();
            if (dimImg != null)
            {
                Undo.RecordObject(dimImg, "Style Keypad Dim Overlay");
                dimImg.color = VintageBackdropColor;
                dimImg.raycastTarget = true;
                EditorUtility.SetDirty(dimImg);
            }
        }

        // 1. Gán UI_Keypad_Panel vào KeypadWindow (preserveAspect = true, tắt Raycast Target trang trí)
        Transform windowTransform = FindDescendantByName(panelRoot != null ? panelRoot.transform : controller.transform, KeypadWindowName);
        if (windowTransform != null)
        {
            ConfigureKeypadWindow(windowTransform, panelSprite);
            boundReport.Add($"Khung két sắt '{windowTransform.name}' <- UI_Keypad_Panel (640x800, preserveAspect=true, Raycast=false)");
        }

        // 2. Căn tiêu đề & dòng trạng thái trong vùng lõm của két sắt
        if (titleText != null)
        {
            ConfigureVintageHeaderText(titleText, new Vector2(0f, -110f), new Vector2(368f, 34f), 26f, TitleVintageColor, enableAutoSize: true, minSize: 18f, maxSize: 28f);
            boundReport.Add($"Tiêu đề '{titleText.name}' (#E8DFC8, Raycast=false)");
        }

        // 3. Gán UI_Keypad_DisplayBg vào DisplayBox & bật Auto Size + màu #D8E2C8 cho DisplayText
        Transform displayBoxTransform = windowTransform != null ? windowTransform.Find(DisplayBoxName) : (displayText != null ? displayText.transform.parent : null);
        if (displayBoxTransform != null)
        {
            ConfigureDisplayBox(displayBoxTransform, displayBgSprite, displayText);
            boundReport.Add($"Khung mã số '{displayBoxTransform.name}' <- UI_Keypad_DisplayBg (preserveAspect=true, Raycast=false) + DisplayText (#D8E2C8, AutoSize 26..48)");
        }

        if (statusText != null)
        {
            ConfigureVintageHeaderText(statusText, new Vector2(0f, -256f), new Vector2(368f, 28f), 20f, DisplayPhosphorColor, enableAutoSize: true, minSize: 15f, maxSize: 21f);
            boundReport.Add($"Trạng thái '{statusText.name}' (#D8E2C8, Raycast=false)");
        }

        // 4. Căn lưới NumpadGrid & ActionRow gọn trong vùng lõm, vùng chạm thoáng cho Mobile
        Transform numpadGridTransform = windowTransform != null ? windowTransform.Find(NumpadGridName) : null;
        if (numpadGridTransform != null)
        {
            ConfigureNumpadGrid(numpadGridTransform);
            boundReport.Add($"Lưới phím số '{numpadGridTransform.name}' (3 cột, phím 114x74 Mobile-friendly)");
        }

        Transform actionRowTransform = windowTransform != null ? windowTransform.Find(ActionRowName) : null;
        if (actionRowTransform != null)
        {
            ConfigureActionRow(actionRowTransform);
            boundReport.Add($"Hàng nút chức năng '{actionRowTransform.name}' (368x64)");
        }

        // 5. Gán UI_Keypad_Button_Normal + Transition.SpriteSwap(UI_Keypad_Button_Pressed) cho toàn bộ 14 phím
        int styledButtonsCount = 0;
        for (int i = 0; i < digitButtons.Length; i++)
        {
            if (ConfigureMechanicalKeyButton(digitButtons[i], buttonNormalSprite, buttonPressedSprite, Color.white, 34f))
            {
                styledButtonsCount++;
            }
        }

        if (ConfigureMechanicalKeyButton(clearButton, buttonNormalSprite, buttonPressedSprite, CloseSubtleTint, 30f)) styledButtonsCount++;
        if (ConfigureMechanicalKeyButton(backspaceButton, buttonNormalSprite, buttonPressedSprite, Color.white, 30f)) styledButtonsCount++;
        if (ConfigureMechanicalKeyButton(submitButton, buttonNormalSprite, buttonPressedSprite, SubmitSubtleTint, 23f)) styledButtonsCount++;
        if (ConfigureMechanicalKeyButton(closeButton, buttonNormalSprite, buttonPressedSprite, CloseSubtleTint, 23f)) styledButtonsCount++;

        boundReport.Add($"Toàn bộ {styledButtonsCount} nút bấm (0-9, C, <, XÁC NHẬN, ĐÓNG) <- UI_Keypad_Button_Normal + SpriteSwap(Pressed), chữ #EDE4CE, tắt Raycast trên TMP_Text");

        // 6. Đồng bộ normalDisplayColor = #D8E2C8 trên KeypadUIController để runtime luôn giữ tông màu cổ điển
        Undo.RecordObject(controller, "Update KeypadUIController Display Color");
        SerializedProperty normalDisplayColorProp = ctrlSO.FindProperty("normalDisplayColor");
        if (normalDisplayColorProp != null)
        {
            normalDisplayColorProp.colorValue = DisplayPhosphorColor;
        }
        ctrlSO.ApplyModifiedProperties();
        EditorUtility.SetDirty(controller);

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(activeScene);

        StringBuilder sb = new StringBuilder(512);
        sb.AppendLine($"[SetupKeypadMinigameArtUtility] Hoàn tất gắn đồ họa Detention cho KeypadCanvas trên Scene '{activeScene.name}':");
        sb.AppendLine("- TextureImporter (Sprite Single, alphaIsTransparency=true, mipmap=false, Bilinear, CompressedHQ): UI_Keypad_Panel, UI_Keypad_DisplayBg, UI_Keypad_Button_Normal (9-slice), UI_Keypad_Button_Pressed (9-slice).");
        for (int i = 0; i < boundReport.Count; i++)
        {
            sb.AppendLine($"- {boundReport[i]}");
        }
        sb.Append("=> Hãy bấm Ctrl + S để lưu Scene!");
        Debug.Log(sb.ToString());
    }

    // ================= CẤU HÌNH TEXTURE IMPORTER =================

    private static Sprite ConfigureAndLoadSprite(string assetPath, Vector4 nineSliceBorder)
    {
        TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (importer == null)
        {
            Debug.LogWarning($"[SetupKeypadMinigameArtUtility] Không tìm thấy TextureImporter tại '{assetPath}'.");
            return null;
        }

        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.filterMode = FilterMode.Bilinear;
        importer.textureCompression = TextureImporterCompression.CompressedHQ;
        importer.spriteBorder = nineSliceBorder;
        importer.SaveAndReimport();

        return AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
    }

    // ================= CẤU HÌNH KHUNG, MÀN HÌNH & PHÍM CƠ HỌC =================

    private static void ConfigureKeypadWindow(Transform windowTransform, Sprite panelSprite)
    {
        RectTransform rt = windowTransform as RectTransform;
        if (rt != null)
        {
            Undo.RecordObject(rt, "Resize KeypadWindow to 4:5 Panel Aspect");
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = WindowSize;
            EditorUtility.SetDirty(rt);
        }

        Image bgImg = windowTransform.GetComponent<Image>();
        if (bgImg != null)
        {
            Undo.RecordObject(bgImg, "Assign UI_Keypad_Panel Sprite");
            bgImg.sprite = panelSprite;
            bgImg.type = Image.Type.Simple;
            bgImg.color = Color.white;
            bgImg.preserveAspect = true;
            // Tắt Raycast Target trên ảnh khung trang trí (KeypadPanelRoot phía sau đã chặn click xuyên)
            bgImg.raycastTarget = false;
            EditorUtility.SetDirty(bgImg);
        }

        DisableLegacyOutline(windowTransform.gameObject);
    }

    private static void ConfigureDisplayBox(Transform displayBoxTransform, Sprite displayBgSprite, TMP_Text displayText)
    {
        RectTransform boxRt = displayBoxTransform as RectTransform;
        if (boxRt != null)
        {
            Undo.RecordObject(boxRt, "Resize & Position Keypad DisplayBox");
            boxRt.anchorMin = new Vector2(0.5f, 1f);
            boxRt.anchorMax = new Vector2(0.5f, 1f);
            boxRt.pivot = new Vector2(0.5f, 1f);
            boxRt.anchoredPosition = new Vector2(0f, -148f);
            boxRt.sizeDelta = DisplayBoxSize;
            EditorUtility.SetDirty(boxRt);
        }

        Image boxImg = displayBoxTransform.GetComponent<Image>();
        if (boxImg != null)
        {
            Undo.RecordObject(boxImg, "Assign UI_Keypad_DisplayBg Sprite");
            boxImg.sprite = displayBgSprite;
            boxImg.type = Image.Type.Simple;
            boxImg.color = Color.white;
            boxImg.preserveAspect = true;
            boxImg.raycastTarget = false; // Ảnh màn hình trang trí không nhận click
            EditorUtility.SetDirty(boxImg);
        }

        DisableLegacyOutline(displayBoxTransform.gameObject);

        if (displayText != null)
        {
            Undo.RecordObject(displayText, "Style Keypad DisplayText");
            displayText.color = DisplayPhosphorColor;
            displayText.fontStyle = FontStyles.Bold;
            displayText.alignment = TextAlignmentOptions.Center;
            displayText.enableAutoSizing = true; // Bật Auto Size để dãy số không bao giờ tràn viền kính
            displayText.fontSizeMin = 26f;
            displayText.fontSizeMax = 48f;
            displayText.raycastTarget = false;
            EditorUtility.SetDirty(displayText);

            RectTransform txtRt = displayText.rectTransform;
            if (txtRt != null)
            {
                Undo.RecordObject(txtRt, "Inset DisplayText Inside Glass Window");
                txtRt.anchorMin = Vector2.zero;
                txtRt.anchorMax = Vector2.one;
                txtRt.offsetMin = new Vector2(28f, 16f);
                txtRt.offsetMax = new Vector2(-28f, -16f);
                EditorUtility.SetDirty(txtRt);
            }
        }
    }

    private static void ConfigureVintageHeaderText(
        TMP_Text text,
        Vector2 anchoredPos,
        Vector2 sizeDelta,
        float fontSize,
        Color color,
        bool enableAutoSize,
        float minSize,
        float maxSize)
    {
        Undo.RecordObject(text, $"Style Keypad TMP {text.name}");
        text.color = color;
        text.fontSize = fontSize;
        text.fontStyle = FontStyles.Bold;
        text.alignment = TextAlignmentOptions.Center;
        text.enableAutoSizing = enableAutoSize;
        if (enableAutoSize)
        {
            text.fontSizeMin = minSize;
            text.fontSizeMax = maxSize;
        }
        text.raycastTarget = false;
        EditorUtility.SetDirty(text);

        RectTransform rt = text.rectTransform;
        if (rt != null)
        {
            Undo.RecordObject(rt, $"Position Keypad TMP {text.name}");
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = sizeDelta;
            EditorUtility.SetDirty(rt);
        }
    }

    private static void ConfigureNumpadGrid(Transform numpadGridTransform)
    {
        RectTransform rt = numpadGridTransform as RectTransform;
        if (rt != null)
        {
            Undo.RecordObject(rt, "Align NumpadGrid Inside Safe Recess");
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(0f, -290f);
            rt.sizeDelta = NumpadGridSize;
            EditorUtility.SetDirty(rt);
        }

        GridLayoutGroup grid = numpadGridTransform.GetComponent<GridLayoutGroup>();
        if (grid != null)
        {
            Undo.RecordObject(grid, "Tune NumpadGrid Cell Size for Mobile");
            grid.cellSize = NumpadCellSize;
            grid.spacing = NumpadSpacing;
            grid.childAlignment = TextAnchor.UpperCenter;
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 3;
            EditorUtility.SetDirty(grid);
        }
    }

    private static void ConfigureActionRow(Transform actionRowTransform)
    {
        RectTransform rt = actionRowTransform as RectTransform;
        if (rt != null)
        {
            Undo.RecordObject(rt, "Align ActionRow Inside Safe Recess");
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(0f, -626f);
            rt.sizeDelta = ActionRowSize;
            EditorUtility.SetDirty(rt);
        }

        HorizontalLayoutGroup layout = actionRowTransform.GetComponent<HorizontalLayoutGroup>();
        if (layout != null)
        {
            Undo.RecordObject(layout, "Tune ActionRow Spacing");
            layout.spacing = 14f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = true;
            layout.childAlignment = TextAnchor.MiddleCenter;
            EditorUtility.SetDirty(layout);
        }
    }

    private static bool ConfigureMechanicalKeyButton(
        Button button,
        Sprite normalSprite,
        Sprite pressedSprite,
        Color subtleImageTint,
        float labelFontSize)
    {
        if (button == null)
        {
            return false;
        }

        Image btnImg = button.image;
        if (btnImg != null)
        {
            Undo.RecordObject(btnImg, $"Assign Keypad Key Sprite to {button.name}");
            btnImg.sprite = normalSprite;
            btnImg.type = Image.Type.Sliced; // 9-slice giữ góc bo đồng cổ sắc nét trên mọi kích thước phím
            btnImg.color = subtleImageTint;
            btnImg.raycastTarget = true; // Chỉ Image của Button nhận tia chạm EventSystem
            EditorUtility.SetDirty(btnImg);
        }

        // Dùng SpriteSwap mặc định của uGUI để tạo cảm giác bấm lún cơ học không tốn code Update()
        Undo.RecordObject(button, $"Configure SpriteSwap on {button.name}");
        button.transition = Selectable.Transition.SpriteSwap;
        SpriteState spriteState = button.spriteState;
        spriteState.highlightedSprite = null;
        spriteState.pressedSprite = pressedSprite;
        spriteState.selectedSprite = null;
        spriteState.disabledSprite = pressedSprite;
        button.spriteState = spriteState;
        EditorUtility.SetDirty(button);

        DisableLegacyOutline(button.gameObject);

        // Chuẩn hóa toàn bộ TMP_Text con trong phím: chữ sáng ngà #EDE4CE, tắt Raycast Target tránh chặn chạm
        TMP_Text[] labels = button.GetComponentsInChildren<TMP_Text>(true);
        for (int i = 0; i < labels.Length; i++)
        {
            TMP_Text lbl = labels[i];
            if (lbl == null) continue;

            Undo.RecordObject(lbl, $"Style Keypad Key Label {button.name}");
            lbl.color = ButtonLabelIvoryColor;
            lbl.fontSize = labelFontSize;
            lbl.fontStyle = FontStyles.Bold;
            lbl.alignment = TextAlignmentOptions.Center;
            lbl.enableAutoSizing = true;
            lbl.fontSizeMin = 16f;
            lbl.fontSizeMax = labelFontSize;
            lbl.raycastTarget = false;
            EditorUtility.SetDirty(lbl);
        }

        return true;
    }

    private static void DisableLegacyOutline(GameObject target)
    {
        Outline outline = target.GetComponent<Outline>();
        if (outline != null && outline.enabled)
        {
            Undo.RecordObject(outline, $"Disable Legacy Outline on {target.name}");
            outline.enabled = false;
            EditorUtility.SetDirty(outline);
        }
    }

    // ================= HÀM TÌM KIẾM & TIỆN ÍCH SERIALIZED =================

    private static KeypadUIController FindKeypadControllerInScene(Scene activeScene)
    {
        KeypadUIController[] controllers = UnityEngine.Object.FindObjectsByType<KeypadUIController>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None
        );

        for (int i = 0; i < controllers.Length; i++)
        {
            if (controllers[i] != null && controllers[i].gameObject.scene == activeScene)
            {
                return controllers[i];
            }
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

    private static T[] ReadArrayProperty<T>(SerializedProperty arrayProp) where T : UnityEngine.Object
    {
        if (arrayProp == null || !arrayProp.isArray)
        {
            return Array.Empty<T>();
        }

        T[] result = new T[arrayProp.arraySize];
        for (int i = 0; i < arrayProp.arraySize; i++)
        {
            result[i] = arrayProp.GetArrayElementAtIndex(i).objectReferenceValue as T;
        }
        return result;
    }
}
#endif
