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
/// Công cụ Unity Editor dựng trọn bộ Mini-game Căn khớp Hộp đèn soi phim (LightboxClueCanvas) bằng thuần uGUI + TextMeshPro
/// theo chủ đề Detention (nạp màu từ Assets/Data/UI/UITheme_Detention.asset):
/// - CanvasScaler ScaleWithScreenSize (1920x1080, matchWidthOrHeight = 0.5f), sortingOrder = 65.
/// - LightboxViewport cố định 520x360 gắn RectMask2D gồm BaseSchematicLayer (4 ô lưới 2x2 + 2 dấu + đen mờ)
///   và OverlayFilmLayer (phim X-quang mờ + 2 dấu + đỏ trầm + khung khoanh đỏ "HẠ SỐT 500mg" khớp ô Dưới-Trái).
/// - 2 thanh trượt Trục ngang (X: -140..140) &amp; Trục dọc (Y: -90..90) chuẩn Detention với Handle vuông cố định 22x22,
///   dòng trạng thái và nút ĐÓNG gắn UIButtonSound.
/// Hỗ trợ Undo, FindObjectsInactive.Include và chạy lặp an toàn không nhân đôi object.
/// </summary>
public static class SetupLightboxClueMinigameUtility
{
    private const string ThemeFolderPath = "Assets/Data/UI";
    private const string ThemeAssetPath = "Assets/Data/UI/UITheme_Detention.asset";
    private const string CanvasObjectName = "LightboxClueCanvas";
    private const string PanelRootName = "LightboxPanelRoot";

    // Kích thước cố định độc lập độ phân giải (khớp 1:1 với LightboxClueUIController)
    private static readonly Vector2 WindowSize = new Vector2(680f, 740f);
    private static readonly Vector2 ViewportSize = new Vector2(520f, 360f);
    private static readonly Vector2 CellSize = new Vector2(232f, 154f);
    private static readonly Vector2 BottomLeftCellPos = new Vector2(-122f, -83f);
    private static readonly Vector2 CrosshairTopLeftPos = new Vector2(-234f, 156f);
    private static readonly Vector2 CrosshairBottomRightPos = new Vector2(234f, -156f);
    private static readonly Vector2 HandleSizeSquare = new Vector2(22f, 22f);
    private static readonly Vector2 SubtleBorderDistance = new Vector2(1.5f, -1.5f);

    // Bảng màu kính hộp đèn y tế cũ & phim X-quang theo đúng yêu cầu phong cách Detention
    private static readonly Color DimmerColor = new Color(0.039215688f, 0.03529412f, 0.03137255f, 0.78f);     // #0A0908 a=0.78
    private static readonly Color LightboxGlassColor = new Color(0.8117647f, 0.78431374f, 0.69803923f, 0.92f);// #CFC8B2 a=0.92
    private static readonly Color SchematicBorderColor = new Color(0.17254902f, 0.15686275f, 0.14117648f, 1f);// #2C2824
    private static readonly Color SchematicCellBgColor = new Color(0.17254902f, 0.15686275f, 0.14117648f, 0.07f);
    private static readonly Color SchematicTextColor = new Color(0.17254902f, 0.15686275f, 0.14117648f, 0.62f);
    private static readonly Color BaseCrosshairColor = new Color(0.10f, 0.09f, 0.08f, 0.72f);
    private static readonly Color OverlayFilmBgColor = new Color(0.101960786f, 0.14117648f, 0.12941177f, 0.28f);// #1A2421 a=0.28
    private static readonly Color FilmCrosshairRedColor = new Color(0.65882355f, 0.19607843f, 0.19607843f, 0.95f);// #A83232
    private static readonly Color TargetHighlightBorderColor = new Color(0.7882353f, 0.23137255f, 0.23137255f, 1f);// #C93B3B
    private static readonly Color TargetHighlightFillColor = new Color(0.7882353f, 0.23137255f, 0.23137255f, 0.18f);
    private static readonly Color TargetHighlightTextColor = new Color(0.58f, 0.11f, 0.11f, 1f);
    private static readonly Color SliderTrackColor = new Color(0.16470589f, 0.14117648f, 0.11764706f, 1f);     // #2A241E
    private static readonly Color CloseBorderCrimson = new Color(0.43137255f, 0.17254902f, 0.17254902f, 0.92f);// #6E2C2C
    private static readonly Color CloseHoverCrimson = new Color(0.24705882f, 0.11372549f, 0.11372549f, 0.95f);
    private static readonly Color ClosePressedCrimson = new Color(0.32941177f, 0.13333334f, 0.13333334f, 0.98f);

    [MenuItem("Vong Nguyet/Chapter 1/36. Setup Lightbox Clue Minigame Canvas", false, 36)]
    public static void SetupLightboxClueMinigameCanvas()
    {
        Scene activeScene = EditorSceneManager.GetActiveScene();
        if (!activeScene.IsValid())
        {
            Debug.LogWarning("[SetupLightboxClueMinigameUtility] Không có Scene hợp lệ nào đang mở.");
            return;
        }

        UIThemeSO theme = LoadOrCreateDetentionTheme();
        TMP_FontAsset fontAsset = FindProjectTMPFont(activeScene);
        int uiLayer = GetUILayer();

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Setup Lightbox Clue Minigame Canvas");
        int undoGroup = Undo.GetCurrentGroup();

        // Tìm LightboxClueCanvas hiện có (FindObjectsInactive.Include) để xây lại sạch sẽ không nhân đôi
        GameObject canvasGO = FindOrCreateCanvasRoot(activeScene, uiLayer, out bool createdNew);

        // Xóa panelRoot cũ nếu chạy lại Menu 36 để bảo đảm cấu trúc con sạch sẽ, không trùng lặp
        Transform oldPanel = canvasGO.transform.Find(PanelRootName);
        if (oldPanel != null)
        {
            Undo.DestroyObjectImmediate(oldPanel.gameObject);
        }

        // 1. Cấu hình Canvas, CanvasScaler (1920x1080, match=0.5f) & GraphicRaycaster
        Canvas canvas = GetOrAddComponentWithUndo<Canvas>(canvasGO);
        Undo.RecordObject(canvas, "Configure Lightbox Canvas");
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 65; // Cao hơn KeypadCanvas (60), dưới PauseCanvas (80) & SettingsCanvas (90)
        EditorUtility.SetDirty(canvas);

        CanvasScaler scaler = GetOrAddComponentWithUndo<CanvasScaler>(canvasGO);
        Undo.RecordObject(scaler, "Configure Lightbox CanvasScaler");
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;
        EditorUtility.SetDirty(scaler);

        GetOrAddComponentWithUndo<GraphicRaycaster>(canvasGO);
        LightboxClueUIController controller = GetOrAddComponentWithUndo<LightboxClueUIController>(canvasGO);

        // 2. Tạo LightboxPanelRoot (container bật/tắt cả bảng, mặc định ẩn khi chưa mở)
        GameObject panelRoot = CreateUIObject(PanelRootName, canvasGO.transform, uiLayer);
        Undo.RegisterCreatedObjectUndo(panelRoot, "Create LightboxPanelRoot");
        StretchFull(panelRoot.GetComponent<RectTransform>());
        CanvasGroup panelCanvasGroup = panelRoot.AddComponent<CanvasGroup>();

        // Sibling 1: Dimmer phủ tối toàn màn hình (#0A0908 alpha 0.78f), cho phép bấm ra ngoài để đóng nhanh
        GameObject backdropGO = CreateUIObject("BackdropCloseButton", panelRoot.transform, uiLayer);
        StretchFull(backdropGO.GetComponent<RectTransform>());
        Image backdropImg = backdropGO.AddComponent<Image>();
        backdropImg.color = DimmerColor;
        backdropImg.raycastTarget = true;
        Button backdropCloseButton = backdropGO.AddComponent<Button>();
        backdropCloseButton.targetGraphic = backdropImg;
        backdropCloseButton.transition = Selectable.Transition.None;

        // Sibling 2: Khung Hộp đèn chính (680x740), nền panelBgColor + viền Outline borderColor
        GameObject windowGO = CreateUIObject("LightboxWindow", panelRoot.transform, uiLayer);
        RectTransform windowRt = windowGO.GetComponent<RectTransform>();
        windowRt.anchorMin = new Vector2(0.5f, 0.5f);
        windowRt.anchorMax = new Vector2(0.5f, 0.5f);
        windowRt.pivot = new Vector2(0.5f, 0.5f);
        windowRt.anchoredPosition = Vector2.zero;
        windowRt.sizeDelta = WindowSize;

        Image windowImg = windowGO.AddComponent<Image>();
        windowImg.color = theme.panelBgColor;
        windowImg.raycastTarget = true; // Chặn click rơi xuyên xuống BackdropCloseButton
        AddOutline(windowGO, theme.borderColor, SubtleBorderDistance);

        // Tiêu đề "HỘP ĐÈN SOI PHIM" màu accentColor (#C2934B)
        GameObject titleGO = CreateUIObject("TitleText", windowGO.transform, uiLayer);
        RectTransform titleRt = titleGO.GetComponent<RectTransform>();
        titleRt.anchorMin = new Vector2(0.5f, 1f);
        titleRt.anchorMax = new Vector2(0.5f, 1f);
        titleRt.pivot = new Vector2(0.5f, 1f);
        titleRt.anchoredPosition = new Vector2(0f, -20f);
        titleRt.sizeDelta = new Vector2(600f, 44f);
        CreateTMP(titleGO, "HỘP ĐÈN SOI PHIM", 30f, FontStyles.Bold, TextAlignmentOptions.Center, theme.accentColor, fontAsset);

        // 3. LightboxViewport cố định 520x360 gắn RectMask2D + kính mờ phát sáng dịu (#CFC8B2 alpha 0.92f)
        GameObject viewportGO = CreateUIObject("LightboxViewport", windowGO.transform, uiLayer);
        RectTransform viewportRt = viewportGO.GetComponent<RectTransform>();
        viewportRt.anchorMin = new Vector2(0.5f, 1f);
        viewportRt.anchorMax = new Vector2(0.5f, 1f);
        viewportRt.pivot = new Vector2(0.5f, 1f);
        viewportRt.anchoredPosition = new Vector2(0f, -74f);
        viewportRt.sizeDelta = ViewportSize;

        Image viewportBg = viewportGO.AddComponent<Image>();
        viewportBg.color = LightboxGlassColor;
        viewportBg.raycastTarget = false; // Ảnh trang trí tắt Raycast Target để không cản thao tác Slider
        AddOutline(viewportGO, SchematicBorderColor, new Vector2(2f, -2f));
        viewportGO.AddComponent<RectMask2D>();

        // 3a. Lớp đáy cố định (BaseSchematicLayer): lưới 2x2 sơ đồ tủ thuốc + 2 dấu (+) cố định màu đen mờ
        BuildBaseSchematicLayer(viewportGO.transform, fontAsset, uiLayer);

        // 3b. Lớp phim trượt (OverlayFilmLayer): phim X-quang mờ + 2 dấu (+) đỏ trầm + khung khoanh đỏ ô Dưới-Trái
        RectTransform overlayFilmRect = BuildOverlayFilmLayer(
            viewportGO.transform,
            fontAsset,
            uiLayer,
            out Graphic[] registrationCrosshairs,
            out GameObject targetHighlightFrame
        );

        // 4. Khu vực điều khiển bên dưới LightboxViewport: 2 Slider X/Y chuẩn Detention (Handle 22x22 cố định)
        Slider sliderX = CreateDetentionSliderRow(
            "SliderRow_X",
            windowGO.transform,
            anchoredY: -456f,
            labelCaption: "Trục ngang (X)",
            minVal: -140f,
            maxVal: 140f,
            theme: theme,
            fontAsset: fontAsset,
            uiLayer: uiLayer
        );

        Slider sliderY = CreateDetentionSliderRow(
            "SliderRow_Y",
            windowGO.transform,
            anchoredY: -514f,
            labelCaption: "Trục dọc (Y)",
            minVal: -90f,
            maxVal: 90f,
            theme: theme,
            fontAsset: fontAsset,
            uiLayer: uiLayer
        );

        // Dòng trạng thái (statusText) màu textPrimaryColor (#EAE0CC), tắt Raycast Target
        GameObject statusGO = CreateUIObject("StatusText", windowGO.transform, uiLayer);
        RectTransform statusRt = statusGO.GetComponent<RectTransform>();
        statusRt.anchorMin = new Vector2(0.5f, 1f);
        statusRt.anchorMax = new Vector2(0.5f, 1f);
        statusRt.pivot = new Vector2(0.5f, 1f);
        statusRt.anchoredPosition = new Vector2(0f, -578f);
        statusRt.sizeDelta = new Vector2(580f, 54f);
        TMP_Text statusText = CreateTMP(
            statusGO,
            "Kéo 2 thanh chỉnh để căn trùng hai dấu (+) trên tấm phim.",
            19f,
            FontStyles.Bold,
            TextAlignmentOptions.Center,
            theme.textPrimaryColor,
            fontAsset
        );
        statusText.enableAutoSizing = true;
        statusText.fontSizeMin = 15f;
        statusText.fontSizeMax = 20f;

        // Nút ĐÓNG chuẩn UITheme_Detention gắn UIButtonSound
        Button closeButton = CreateDetentionCloseButton(windowGO.transform, theme, fontAsset, uiLayer);

        // Mặc định tắt panelRoot ngoài Scene khi chưa mở
        panelRoot.SetActive(false);

        // 5. Nối toàn bộ tham chiếu vào LightboxClueUIController
        Undo.RecordObject(controller, "Bind LightboxClueUIController References");
        SerializedObject ctrlSO = new SerializedObject(controller);
        ctrlSO.Update();

        AssignObjectRef(ctrlSO, "panelRoot", panelRoot);
        AssignObjectRef(ctrlSO, "panelCanvasGroup", panelCanvasGroup);
        AssignObjectRef(ctrlSO, "overlayFilmRect", overlayFilmRect);
        AssignObjectRef(ctrlSO, "statusText", statusText);
        AssignObjectRef(ctrlSO, "sliderX", sliderX);
        AssignObjectRef(ctrlSO, "sliderY", sliderY);
        AssignObjectArrayRef(ctrlSO, "registrationCrosshairs", registrationCrosshairs);
        AssignObjectRef(ctrlSO, "targetHighlightFrame", targetHighlightFrame);
        AssignObjectRef(ctrlSO, "closeButton", closeButton);
        AssignObjectRef(ctrlSO, "backdropCloseButton", backdropCloseButton);

        SerializedProperty normalColProp = ctrlSO.FindProperty("normalStatusColor");
        if (normalColProp != null) normalColProp.colorValue = theme.textPrimaryColor;
        SerializedProperty solvedColProp = ctrlSO.FindProperty("solvedStatusColor");
        if (solvedColProp != null) solvedColProp.colorValue = theme.accentColor;
        SerializedProperty alignedCrossProp = ctrlSO.FindProperty("alignedCrosshairColor");
        if (alignedCrossProp != null) alignedCrossProp.colorValue = theme.accentColor;

        ctrlSO.ApplyModifiedProperties();
        EditorUtility.SetDirty(controller);

        Undo.CollapseUndoOperations(undoGroup);
        EditorUtility.SetDirty(theme);
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(activeScene);

        StringBuilder sb = new StringBuilder(512);
        sb.AppendLine($"[SetupLightboxClueMinigameUtility] Hoàn tất dựng {CanvasObjectName} ({(createdNew ? "tạo mới" : "cập nhật")}) trên Scene '{activeScene.name}':");
        sb.AppendLine("- CanvasScaler: ScaleWithScreenSize (1920x1080, match=0.5f), sortingOrder=65, LightboxPanelRoot mặc định ẩn.");
        sb.AppendLine("- LightboxViewport (520x360, RectMask2D): BaseSchematicLayer (4 ô 2x2 + 2 dấu + đen mờ) & OverlayFilmLayer (2 dấu + đỏ trầm + khung đỏ 'HẠ SỐT 500mg' khớp ô Dưới-Trái).");
        sb.AppendLine("- 2 Slider Trục ngang (X: -140..140) & Trục dọc (Y: -90..90) với Handle vuông cố định 22x22, nút ĐÓNG gắn UIButtonSound.");
        sb.Append("=> Hãy bấm Ctrl + S để lưu Scene!");
        Debug.Log(sb.ToString());
    }

    // ================= 1. DỰNG SƠ ĐỒ TỦ THUỐC (BASE) & LỚP PHIM TRƯỢT (OVERLAY) =================

    private static void BuildBaseSchematicLayer(Transform viewportParent, TMP_FontAsset fontAsset, int uiLayer)
    {
        GameObject baseLayer = CreateUIObject("BaseSchematicLayer", viewportParent, uiLayer);
        StretchFull(baseLayer.GetComponent<RectTransform>());

        // 4 ô lưới 2x2 mô phỏng 4 vị trí lọ trong MedicineCabinetCanvas (đáp án Paracetamol 500mg nằm ở KỆ DƯỚI - TRÁI)
        (string objName, string caption, Vector2 pos)[] cells =
        {
            ("Cell_TopLeft",     "KỆ TRÊN - TRÁI",  new Vector2(-122f,  83f)),
            ("Cell_TopRight",    "KỆ TRÊN - PHẢI",  new Vector2( 122f,  83f)),
            ("Cell_BottomLeft",  "KỆ DƯỚI - TRÁI",  BottomLeftCellPos),
            ("Cell_BottomRight", "KỆ DƯỚI - PHẢI",  new Vector2( 122f, -83f))
        };

        for (int i = 0; i < cells.Length; i++)
        {
            GameObject cellGO = CreateUIObject(cells[i].objName, baseLayer.transform, uiLayer);
            RectTransform cellRt = cellGO.GetComponent<RectTransform>();
            cellRt.anchorMin = new Vector2(0.5f, 0.5f);
            cellRt.anchorMax = new Vector2(0.5f, 0.5f);
            cellRt.pivot = new Vector2(0.5f, 0.5f);
            cellRt.anchoredPosition = cells[i].pos;
            cellRt.sizeDelta = CellSize;

            Image cellBg = cellGO.AddComponent<Image>();
            cellBg.color = SchematicCellBgColor;
            cellBg.raycastTarget = false;
            AddOutline(cellGO, SchematicBorderColor, SubtleBorderDistance);

            GameObject lblGO = CreateUIObject("Label", cellGO.transform, uiLayer);
            StretchFull(lblGO.GetComponent<RectTransform>());
            CreateTMP(lblGO, cells[i].caption, 16f, FontStyles.Bold, TextAlignmentOptions.Center, SchematicTextColor, fontAsset);
        }

        // 2 dấu mốc (+) cố định màu đen mờ ở góc Trên-Trái và Dưới-Phải của khung Viewport
        CreateCrosshairMark("BaseCrosshair_TopLeft", baseLayer.transform, CrosshairTopLeftPos, 22f, 2f, BaseCrosshairColor, uiLayer);
        CreateCrosshairMark("BaseCrosshair_BottomRight", baseLayer.transform, CrosshairBottomRightPos, 22f, 2f, BaseCrosshairColor, uiLayer);
    }

    private static RectTransform BuildOverlayFilmLayer(
        Transform viewportParent,
        TMP_FontAsset fontAsset,
        int uiLayer,
        out Graphic[] filmCrosshairs,
        out GameObject targetHighlightFrame)
    {
        GameObject filmGO = CreateUIObject("OverlayFilmLayer", viewportParent, uiLayer);
        RectTransform filmRt = filmGO.GetComponent<RectTransform>();
        filmRt.anchorMin = new Vector2(0.5f, 0.5f);
        filmRt.anchorMax = new Vector2(0.5f, 0.5f);
        filmRt.pivot = new Vector2(0.5f, 0.5f);
        filmRt.anchoredPosition = Vector2.zero;
        filmRt.sizeDelta = ViewportSize;

        // Nền phim X-quang mờ (#1A2421 alpha 0.28f), tắt Raycast Target hoàn toàn để không cản thao tác kéo Slider
        Image filmBg = filmGO.AddComponent<Image>();
        filmBg.color = OverlayFilmBgColor;
        filmBg.raycastTarget = false;

        // 2 dấu mốc (+) màu đỏ trầm (#A83232) đặt trùng tuyệt đối tọa độ dấu (+) lớp đáy khi anchoredPosition == (0, 0)
        List<Graphic> crosshairBars = new List<Graphic>(4);
        CreateCrosshairMark("FilmCrosshair_TopLeft", filmGO.transform, CrosshairTopLeftPos, 22f, 3f, FilmCrosshairRedColor, uiLayer, crosshairBars);
        CreateCrosshairMark("FilmCrosshair_BottomRight", filmGO.transform, CrosshairBottomRightPos, 22f, 3f, FilmCrosshairRedColor, uiLayer, crosshairBars);
        filmCrosshairs = crosshairBars.ToArray();

        // Khung khoanh nét đỏ nổi ("HẠ SỐT\n500mg") đặt trùng khít tọa độ ô KỆ DƯỚI - TRÁI khi phim về (0, 0)
        targetHighlightFrame = CreateUIObject("TargetHighlightFrame", filmGO.transform, uiLayer);
        RectTransform hlRt = targetHighlightFrame.GetComponent<RectTransform>();
        hlRt.anchorMin = new Vector2(0.5f, 0.5f);
        hlRt.anchorMax = new Vector2(0.5f, 0.5f);
        hlRt.pivot = new Vector2(0.5f, 0.5f);
        hlRt.anchoredPosition = BottomLeftCellPos;
        hlRt.sizeDelta = CellSize;

        Image hlImg = targetHighlightFrame.AddComponent<Image>();
        hlImg.color = TargetHighlightFillColor;
        hlImg.raycastTarget = false;
        AddOutline(targetHighlightFrame, TargetHighlightBorderColor, new Vector2(2.5f, -2.5f));

        GameObject hlTextGO = CreateUIObject("HighlightLabel", targetHighlightFrame.transform, uiLayer);
        StretchFull(hlTextGO.GetComponent<RectTransform>());
        CreateTMP(hlTextGO, "HẠ SỐT\n500mg", 22f, FontStyles.Bold, TextAlignmentOptions.Center, TargetHighlightTextColor, fontAsset);

        // Ẩn khung khoanh đỏ mặc định cho tới khi người chơi căn khớp 2 dấu (+)
        targetHighlightFrame.SetActive(false);

        return filmRt;
    }

    private static void CreateCrosshairMark(
        string name,
        Transform parent,
        Vector2 anchoredPos,
        float armLength,
        float thickness,
        Color color,
        int uiLayer,
        List<Graphic> collectBars = null)
    {
        GameObject markGO = CreateUIObject(name, parent, uiLayer);
        RectTransform markRt = markGO.GetComponent<RectTransform>();
        markRt.anchorMin = new Vector2(0.5f, 0.5f);
        markRt.anchorMax = new Vector2(0.5f, 0.5f);
        markRt.pivot = new Vector2(0.5f, 0.5f);
        markRt.anchoredPosition = anchoredPos;
        markRt.sizeDelta = new Vector2(armLength, armLength);

        Image hBar = CreateThinBar("BarH", markGO.transform, new Vector2(armLength, thickness), color, uiLayer);
        Image vBar = CreateThinBar("BarV", markGO.transform, new Vector2(thickness, armLength), color, uiLayer);

        if (collectBars != null)
        {
            collectBars.Add(hBar);
            collectBars.Add(vBar);
        }
    }

    private static Image CreateThinBar(string name, Transform parent, Vector2 size, Color color, int uiLayer)
    {
        GameObject barGO = CreateUIObject(name, parent, uiLayer);
        RectTransform rt = barGO.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = size;

        Image img = barGO.AddComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    // ================= 2. THANH TRƯỢT DETENTION (HANDLE VUÔNG 22x22) & NÚT ĐÓNG =================

    private static Slider CreateDetentionSliderRow(
        string rowName,
        Transform parent,
        float anchoredY,
        string labelCaption,
        float minVal,
        float maxVal,
        UIThemeSO theme,
        TMP_FontAsset fontAsset,
        int uiLayer)
    {
        GameObject rowGO = CreateUIObject(rowName, parent, uiLayer);
        RectTransform rowRt = rowGO.GetComponent<RectTransform>();
        rowRt.anchorMin = new Vector2(0.5f, 1f);
        rowRt.anchorMax = new Vector2(0.5f, 1f);
        rowRt.pivot = new Vector2(0.5f, 1f);
        rowRt.anchoredPosition = new Vector2(0f, anchoredY);
        rowRt.sizeDelta = new Vector2(520f, 44f);

        // Nhãn trái ("Trục ngang (X)" / "Trục dọc (Y)"), tắt Raycast Target
        GameObject lblGO = CreateUIObject("Label", rowGO.transform, uiLayer);
        RectTransform lblRt = lblGO.GetComponent<RectTransform>();
        lblRt.anchorMin = new Vector2(0f, 0f);
        lblRt.anchorMax = new Vector2(0f, 1f);
        lblRt.pivot = new Vector2(0f, 0.5f);
        lblRt.anchoredPosition = Vector2.zero;
        lblRt.sizeDelta = new Vector2(158f, 0f);
        CreateTMP(lblGO, labelCaption, 18f, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, theme.textPrimaryColor, fontAsset);

        // Thanh trượt uGUI bên phải
        GameObject sliderGO = CreateUIObject("Slider", rowGO.transform, uiLayer);
        RectTransform sliderRt = sliderGO.GetComponent<RectTransform>();
        sliderRt.anchorMin = new Vector2(0f, 0.5f);
        sliderRt.anchorMax = new Vector2(1f, 0.5f);
        sliderRt.pivot = new Vector2(0.5f, 0.5f);
        sliderRt.offsetMin = new Vector2(168f, -18f);
        sliderRt.offsetMax = new Vector2(0f, 18f);

        // Hitbox trong suốt rộng 36px để bấm/kéo thoải mái trên PC & Mobile
        Image hitbox = sliderGO.AddComponent<Image>();
        hitbox.color = new Color(0f, 0f, 0f, 0f);
        hitbox.raycastTarget = true;

        Slider slider = sliderGO.AddComponent<Slider>();
        slider.minValue = minVal;
        slider.maxValue = maxVal;
        slider.wholeNumbers = false;
        slider.direction = Slider.Direction.LeftToRight;

        // Track nền (#2A241E)
        GameObject bgGO = CreateUIObject("Background", sliderGO.transform, uiLayer);
        RectTransform bgRt = bgGO.GetComponent<RectTransform>();
        bgRt.anchorMin = new Vector2(0f, 0.5f);
        bgRt.anchorMax = new Vector2(1f, 0.5f);
        bgRt.pivot = new Vector2(0.5f, 0.5f);
        bgRt.anchoredPosition = Vector2.zero;
        bgRt.sizeDelta = new Vector2(0f, 10f);
        Image bgImg = bgGO.AddComponent<Image>();
        bgImg.color = SliderTrackColor;
        bgImg.raycastTarget = true;

        // Fill Area & Fill (accentColor #C2934B)
        GameObject fillAreaGO = CreateUIObject("Fill Area", sliderGO.transform, uiLayer);
        RectTransform fillAreaRt = fillAreaGO.GetComponent<RectTransform>();
        fillAreaRt.anchorMin = new Vector2(0f, 0.5f);
        fillAreaRt.anchorMax = new Vector2(1f, 0.5f);
        fillAreaRt.pivot = new Vector2(0.5f, 0.5f);
        fillAreaRt.offsetMin = new Vector2(0f, -5f);
        fillAreaRt.offsetMax = new Vector2(0f, 5f);

        GameObject fillGO = CreateUIObject("Fill", fillAreaGO.transform, uiLayer);
        RectTransform fillRt = fillGO.GetComponent<RectTransform>();
        StretchFull(fillRt);
        Image fillImg = fillGO.AddComponent<Image>();
        fillImg.color = theme.accentColor;
        fillImg.raycastTarget = false;

        // Handle Slide Area giữ chiều cao = 0 ở trục giữa dọc để Unity Slider không bao giờ kéo giãn Handle 22x22
        GameObject handleAreaGO = CreateUIObject("Handle Slide Area", sliderGO.transform, uiLayer);
        RectTransform handleAreaRt = handleAreaGO.GetComponent<RectTransform>();
        handleAreaRt.anchorMin = new Vector2(0f, 0.5f);
        handleAreaRt.anchorMax = new Vector2(1f, 0.5f);
        handleAreaRt.pivot = new Vector2(0.5f, 0.5f);
        handleAreaRt.offsetMin = new Vector2(HandleSizeSquare.x * 0.5f, 0f);
        handleAreaRt.offsetMax = new Vector2(-HandleSizeSquare.x * 0.5f, 0f);

        GameObject handleGO = CreateUIObject("Handle", handleAreaGO.transform, uiLayer);
        RectTransform handleRt = handleGO.GetComponent<RectTransform>();
        handleRt.anchorMin = new Vector2(0.5f, 0.5f);
        handleRt.anchorMax = new Vector2(0.5f, 0.5f);
        handleRt.pivot = new Vector2(0.5f, 0.5f);
        handleRt.anchoredPosition = Vector2.zero;
        handleRt.sizeDelta = HandleSizeSquare;

        Image handleImg = handleGO.AddComponent<Image>();
        handleImg.color = theme.textPrimaryColor;
        handleImg.raycastTarget = true;
        AddOutline(handleGO, theme.borderColor, new Vector2(1f, -1f));

        slider.fillRect = fillRt;
        slider.handleRect = handleRt;
        slider.targetGraphic = handleImg;
        slider.transition = Selectable.Transition.ColorTint;
        ColorBlock cb = ColorBlock.defaultColorBlock;
        cb.normalColor = Color.white;
        cb.highlightedColor = new Color(1f, 0.98f, 0.92f, 1f);
        cb.pressedColor = theme.accentColor;
        cb.selectedColor = Color.white;
        cb.disabledColor = new Color(0.55f, 0.52f, 0.48f, 0.55f);
        cb.fadeDuration = 0.08f;
        slider.colors = cb;
        slider.SetValueWithoutNotify(0f);

        return slider;
    }

    private static Button CreateDetentionCloseButton(Transform parent, UIThemeSO theme, TMP_FontAsset fontAsset, int uiLayer)
    {
        GameObject btnGO = CreateUIObject("CloseButton", parent, uiLayer);
        RectTransform rt = btnGO.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0f);
        rt.anchorMax = new Vector2(0.5f, 0f);
        rt.pivot = new Vector2(0.5f, 0f);
        rt.anchoredPosition = new Vector2(0f, 24f);
        rt.sizeDelta = new Vector2(220f, 58f);

        Image img = btnGO.AddComponent<Image>();
        img.color = Color.white;
        img.raycastTarget = true;
        AddOutline(btnGO, CloseBorderCrimson, SubtleBorderDistance);

        Button btn = btnGO.AddComponent<Button>();
        btn.targetGraphic = img;
        btn.transition = Selectable.Transition.ColorTint;
        ColorBlock cb = theme.CreateButtonColorBlock();
        cb.normalColor = theme.panelBgSoftColor;
        cb.highlightedColor = CloseHoverCrimson;
        cb.pressedColor = ClosePressedCrimson;
        cb.selectedColor = CloseHoverCrimson;
        btn.colors = cb;

        GameObject lblGO = CreateUIObject("Label", btnGO.transform, uiLayer);
        StretchFull(lblGO.GetComponent<RectTransform>());
        CreateTMP(lblGO, "ĐÓNG", 22f, FontStyles.Bold, TextAlignmentOptions.Center, theme.textPrimaryColor, fontAsset);

        // Gắn UIButtonSound dùng kênh UI cố định pitch = 1.0
        UIButtonSound sound = btnGO.AddComponent<UIButtonSound>();
        SerializedObject soundSO = new SerializedObject(sound);
        SerializedProperty keyProp = soundSO.FindProperty("sfxKey");
        if (keyProp != null) keyProp.stringValue = AudioKeys.SFX_UI_Click;
        SerializedProperty uiChanProp = soundSO.FindProperty("useDedicatedUiChannel");
        if (uiChanProp != null) uiChanProp.boolValue = true;
        soundSO.ApplyModifiedPropertiesWithoutUndo();

        return btn;
    }

    // ================= HÀM TIỆN ÍCH CHUNG =================

    private static GameObject FindOrCreateCanvasRoot(Scene activeScene, int uiLayer, out bool createdNew)
    {
        createdNew = false;

        LightboxClueUIController[] controllers = UnityEngine.Object.FindObjectsByType<LightboxClueUIController>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None
        );
        for (int i = 0; i < controllers.Length; i++)
        {
            if (controllers[i] != null && controllers[i].gameObject.scene == activeScene)
            {
                return controllers[i].gameObject;
            }
        }

        GameObject[] roots = activeScene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            if (roots[i] != null && string.Equals(roots[i].name, CanvasObjectName, StringComparison.OrdinalIgnoreCase))
            {
                return roots[i];
            }
        }

        GameObject created = new GameObject(CanvasObjectName, typeof(RectTransform));
        created.layer = uiLayer;
        SceneManager.MoveGameObjectToScene(created, activeScene);
        Undo.RegisterCreatedObjectUndo(created, $"Create {CanvasObjectName}");
        createdNew = true;
        return created;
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

    private static TMP_FontAsset FindProjectTMPFont(Scene activeScene)
    {
        GameObject[] roots = activeScene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            TMP_Text[] texts = roots[i].GetComponentsInChildren<TMP_Text>(true);
            for (int j = 0; j < texts.Length; j++)
            {
                if (texts[j] != null && texts[j].font != null)
                {
                    return texts[j].font;
                }
            }
        }
        return TMP_Settings.defaultFontAsset;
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
        tmp.raycastTarget = false; // Tắt Raycast Target trên toàn bộ TMP_Text
        return tmp;
    }

    private static void AddOutline(GameObject target, Color color, Vector2 distance)
    {
        Outline outline = target.AddComponent<Outline>();
        outline.effectColor = color;
        outline.effectDistance = distance;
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

    private static T GetOrAddComponentWithUndo<T>(GameObject target) where T : Component
    {
        T comp = target.GetComponent<T>();
        return comp != null ? comp : Undo.AddComponent<T>(target);
    }

    private static void AssignObjectRef(SerializedObject so, string propName, UnityEngine.Object value)
    {
        SerializedProperty prop = so.FindProperty(propName);
        if (prop != null) prop.objectReferenceValue = value;
    }

    private static void AssignObjectArrayRef<T>(SerializedObject so, string propName, T[] values) where T : UnityEngine.Object
    {
        SerializedProperty prop = so.FindProperty(propName);
        if (prop == null || !prop.isArray) return;

        int count = values != null ? values.Length : 0;
        prop.arraySize = count;
        for (int i = 0; i < count; i++)
        {
            prop.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        }
    }

    private static int GetUILayer()
    {
        int layer = LayerMask.NameToLayer("UI");
        return layer >= 0 ? layer : 5;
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
