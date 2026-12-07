#if UNITY_EDITOR
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Công cụ Unity Editor dựng tự động RadioTunerCanvas cho mini-game Dò sóng Radio cổ (Ban ngày Ngày 5):
/// - CanvasScaler ScaleWithScreenSize (1920x1080, matchWidthOrHeight = 0.5f), sortingOrder = 65 (đồng bộ FuseBox/Lightbox).
/// - Dựng trọn bộ mặt máy Radio cổ: nền tối chặn Raycast, khung máy, mảnh giấy ghi chú tần số,
///   nút AM/FM, màn hình số tần số, thanh trượt dò sóng (88 - 108 MHz), SignalMeter, LockProgressBar,
///   dòng trạng thái và nút Đóng (X).
/// - Tự gán đầy đủ tham chiếu vào RadioTunerUIController và đặt panelRoot ở trạng thái ẩn mặc định.
/// </summary>
public static class SetupRadioTunerUIEditor
{
    private const string CanvasObjectName = "RadioTunerCanvas";
    private const string PanelRootName = "RadioTunerPanelRoot";
    private const string StickyNoteContent = "Kênh cảnh báo thời tiết địa phương: FM 98.5 MHz";

    private static readonly Vector2 WindowSize = new Vector2(880f, 590f);
    private static readonly Vector2 SubtleBorderDistance = new Vector2(1.5f, -1.5f);

    // Bảng màu phong cách Detention / Radio cổ vỏ gỗ tối + đồng thau
    private static readonly Color DimmerColor = new Color(0.039f, 0.035f, 0.031f, 0.80f);
    private static readonly Color ChassisBgColor = new Color(0.115f, 0.098f, 0.084f, 0.98f);
    private static readonly Color ChassisBorderColor = new Color(0.52f, 0.40f, 0.22f, 0.92f);
    private static readonly Color DisplayBgColor = new Color(0.06f, 0.08f, 0.065f, 1f);
    private static readonly Color DisplayTextColor = new Color(0.95f, 0.78f, 0.36f, 1f);
    private static readonly Color AccentGoldColor = new Color(0.76f, 0.58f, 0.29f, 1f);
    private static readonly Color ParchmentTextColor = new Color(0.91f, 0.87f, 0.78f, 1f);
    private static readonly Color StickyNoteBgColor = new Color(0.89f, 0.84f, 0.69f, 0.97f);
    private static readonly Color StickyNoteInkColor = new Color(0.16f, 0.12f, 0.09f, 1f);
    private static readonly Color TrackBgColor = new Color(0.17f, 0.15f, 0.13f, 1f);
    private static readonly Color CloseBtnBgColor = new Color(0.32f, 0.13f, 0.13f, 0.95f);
    private static readonly Color ActiveBandColor = new Color(0.76f, 0.58f, 0.29f, 1f);
    private static readonly Color InactiveBandColor = new Color(0.20f, 0.18f, 0.16f, 1f);

    [MenuItem("Tools/Vọng Nguyệt/Setup RadioTuner UI")]
    public static void SetupRadioTunerUI()
    {
        Scene activeScene = EditorSceneManager.GetActiveScene();
        if (!activeScene.IsValid())
        {
            Debug.LogWarning("[SetupRadioTunerUIEditor] Không có Scene hợp lệ nào đang mở.");
            return;
        }

        TMP_FontAsset fontAsset = FindProjectTMPFont(activeScene);
        int uiLayer = GetUILayer();

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Setup RadioTuner UI");
        int undoGroup = Undo.GetCurrentGroup();

        GameObject canvasGO = FindOrCreateCanvasRoot(activeScene, uiLayer);

        // Xóa panelRoot cũ nếu chạy lại menu để tránh nhân đôi object
        Transform oldPanel = canvasGO.transform.Find(PanelRootName);
        if (oldPanel != null)
        {
            Undo.DestroyObjectImmediate(oldPanel.gameObject);
        }

        // 1. Cấu hình Canvas, CanvasScaler (1920x1080) & GraphicRaycaster
        Canvas canvas = GetOrAddComponentWithUndo<Canvas>(canvasGO);
        Undo.RecordObject(canvas, "Configure RadioTuner Canvas");
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 65; // Đồng bộ với FuseBoxCanvas / LightboxClueCanvas, dưới PauseMenu (80)
        EditorUtility.SetDirty(canvas);

        CanvasScaler scaler = GetOrAddComponentWithUndo<CanvasScaler>(canvasGO);
        Undo.RecordObject(scaler, "Configure RadioTuner CanvasScaler");
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;
        EditorUtility.SetDirty(scaler);

        GetOrAddComponentWithUndo<GraphicRaycaster>(canvasGO);

        AudioSource staticAudioSource = GetOrAddComponentWithUndo<AudioSource>(canvasGO);
        Undo.RecordObject(staticAudioSource, "Configure Radio Static AudioSource");
        staticAudioSource.playOnAwake = false;
        staticAudioSource.loop = true;
        staticAudioSource.spatialBlend = 0f;
        EditorUtility.SetDirty(staticAudioSource);

        RadioTunerUIController controller = GetOrAddComponentWithUndo<RadioTunerUIController>(canvasGO);

        // 2. Tạo RadioTunerPanelRoot (ẩn mặc định khi chưa mở)
        GameObject panelRoot = CreateUIObject(PanelRootName, canvasGO.transform, uiLayer);
        Undo.RegisterCreatedObjectUndo(panelRoot, "Create RadioTunerPanelRoot");
        StretchFull(panelRoot.GetComponent<RectTransform>());

        // Sibling 1: Nền tối chặn Raycast + bấm ra ngoài để đóng tạm
        GameObject backdropGO = CreateUIObject("BackdropCloseButton", panelRoot.transform, uiLayer);
        StretchFull(backdropGO.GetComponent<RectTransform>());
        Image backdropImg = backdropGO.AddComponent<Image>();
        backdropImg.color = DimmerColor;
        backdropImg.raycastTarget = true;
        Button backdropCloseButton = backdropGO.AddComponent<Button>();
        backdropCloseButton.targetGraphic = backdropImg;
        backdropCloseButton.transition = Selectable.Transition.None;

        // Sibling 2: Khung mặt máy Radio cổ
        GameObject windowGO = CreateUIObject("RadioChassisWindow", panelRoot.transform, uiLayer);
        RectTransform windowRt = windowGO.GetComponent<RectTransform>();
        windowRt.anchorMin = new Vector2(0.5f, 0.5f);
        windowRt.anchorMax = new Vector2(0.5f, 0.5f);
        windowRt.pivot = new Vector2(0.5f, 0.5f);
        windowRt.anchoredPosition = Vector2.zero;
        windowRt.sizeDelta = WindowSize;

        Image windowImg = windowGO.AddComponent<Image>();
        windowImg.color = ChassisBgColor;
        windowImg.raycastTarget = true;
        AddOutline(windowGO, ChassisBorderColor, SubtleBorderDistance);

        // Tiêu đề mặt máy
        GameObject titleGO = CreateUIObject("TitleText", windowGO.transform, uiLayer);
        SetTopCenterRect(titleGO.GetComponent<RectTransform>(), new Vector2(0f, -22f), new Vector2(680f, 40f));
        CreateTMP(titleGO, "RADIO CỔ — DÒ SÓNG CỨU HỘ", 28f, FontStyles.Bold, TextAlignmentOptions.Center, AccentGoldColor, fontAsset);

        // Nút Đóng (X) góc trên phải
        GameObject closeBtnGO = CreateUIObject("CloseButton", windowGO.transform, uiLayer);
        RectTransform closeRt = closeBtnGO.GetComponent<RectTransform>();
        closeRt.anchorMin = new Vector2(1f, 1f);
        closeRt.anchorMax = new Vector2(1f, 1f);
        closeRt.pivot = new Vector2(1f, 1f);
        closeRt.anchoredPosition = new Vector2(-18f, -18f);
        closeRt.sizeDelta = new Vector2(44f, 44f);
        Image closeImg = closeBtnGO.AddComponent<Image>();
        closeImg.color = CloseBtnBgColor;
        AddOutline(closeBtnGO, ChassisBorderColor, new Vector2(1f, -1f));
        Button closeButton = closeBtnGO.AddComponent<Button>();
        closeButton.targetGraphic = closeImg;
        GameObject closeLabelGO = CreateUIObject("Label", closeBtnGO.transform, uiLayer);
        StretchFull(closeLabelGO.GetComponent<RectTransform>());
        CreateTMP(closeLabelGO, "X", 24f, FontStyles.Bold, TextAlignmentOptions.Center, ParchmentTextColor, fontAsset);

        // Mảnh giấy ghi chú gợi ý tần số dán trên mặt máy
        GameObject stickyNoteGO = CreateUIObject("StickyNotePanel", windowGO.transform, uiLayer);
        RectTransform stickyRt = stickyNoteGO.GetComponent<RectTransform>();
        SetTopCenterRect(stickyRt, new Vector2(0f, -72f), new Vector2(740f, 46f));
        stickyRt.localRotation = Quaternion.Euler(0f, 0f, -0.7f);
        Image stickyImg = stickyNoteGO.AddComponent<Image>();
        stickyImg.color = StickyNoteBgColor;
        stickyImg.raycastTarget = false;
        AddOutline(stickyNoteGO, new Color(0.45f, 0.38f, 0.25f, 0.7f), new Vector2(1f, -1f));
        GameObject stickyTextGO = CreateUIObject("StickyNoteText", stickyNoteGO.transform, uiLayer);
        StretchFull(stickyTextGO.GetComponent<RectTransform>());
        TMP_Text stickyNoteText = CreateTMP(stickyTextGO, StickyNoteContent, 20f, FontStyles.Italic | FontStyles.Bold, TextAlignmentOptions.Center, StickyNoteInkColor, fontAsset);

        // Khung màn hình hiển thị số tần số + băng tần
        GameObject displayPanelGO = CreateUIObject("FrequencyDisplayPanel", windowGO.transform, uiLayer);
        SetTopCenterRect(displayPanelGO.GetComponent<RectTransform>(), new Vector2(-115f, -138f), new Vector2(510f, 96f));
        Image displayBg = displayPanelGO.AddComponent<Image>();
        displayBg.color = DisplayBgColor;
        displayBg.raycastTarget = false;
        AddOutline(displayPanelGO, ChassisBorderColor, SubtleBorderDistance);

        GameObject bandTextGO = CreateUIObject("BandDisplayText", displayPanelGO.transform, uiLayer);
        RectTransform bandTextRt = bandTextGO.GetComponent<RectTransform>();
        bandTextRt.anchorMin = new Vector2(0f, 0.5f);
        bandTextRt.anchorMax = new Vector2(0f, 0.5f);
        bandTextRt.pivot = new Vector2(0f, 0.5f);
        bandTextRt.anchoredPosition = new Vector2(24f, 0f);
        bandTextRt.sizeDelta = new Vector2(96f, 64f);
        TMP_Text bandDisplayText = CreateTMP(bandTextGO, "AM", 32f, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, AccentGoldColor, fontAsset);

        GameObject freqTextGO = CreateUIObject("FrequencyText", displayPanelGO.transform, uiLayer);
        RectTransform freqTextRt = freqTextGO.GetComponent<RectTransform>();
        freqTextRt.anchorMin = new Vector2(1f, 0.5f);
        freqTextRt.anchorMax = new Vector2(1f, 0.5f);
        freqTextRt.pivot = new Vector2(1f, 0.5f);
        freqTextRt.anchoredPosition = new Vector2(-26f, 0f);
        freqTextRt.sizeDelta = new Vector2(360f, 70f);
        TMP_Text frequencyText = CreateTMP(freqTextGO, "91.2 MHz", 44f, FontStyles.Bold, TextAlignmentOptions.MidlineRight, DisplayTextColor, fontAsset);

        // Cụm nút công tắc chuyển băng tần AM / FM
        Button amButton = CreateBandButton("AMButton", "AM", windowGO.transform, uiLayer, new Vector2(215f, -138f), new Vector2(106f, 96f), fontAsset, out Image amButtonImage);
        Button fmButton = CreateBandButton("FMButton", "FM", windowGO.transform, uiLayer, new Vector2(333f, -138f), new Vector2(106f, 96f), fontAsset, out Image fmButtonImage);

        // Nhãn thang chia tần số 88 - 108 MHz phía trên Slider
        GameObject scaleRowGO = CreateUIObject("FrequencyScaleLabels", windowGO.transform, uiLayer);
        SetTopCenterRect(scaleRowGO.GetComponent<RectTransform>(), new Vector2(0f, -252f), new Vector2(740f, 26f));
        CreateTMP(scaleRowGO, "88        92        96        100        104        108 MHz", 18f, FontStyles.Normal, TextAlignmentOptions.Center, new Color(0.75f, 0.70f, 0.60f, 0.85f), fontAsset);

        // Thanh trượt dò sóng (Slider 88.0 - 108.0)
        Slider frequencySlider = CreateFrequencySlider("FrequencySlider", windowGO.transform, uiLayer, new Vector2(0f, -286f), new Vector2(740f, 44f));

        // Thanh đo cường độ tín hiệu (SignalMeter)
        Image signalMeterFill = CreateMeterRow(
            "SignalMeter",
            "CƯỜNG ĐỘ TÍN HIỆU",
            windowGO.transform,
            uiLayer,
            new Vector2(0f, -356f),
            new Vector2(740f, 54f),
            new Color(0.78f, 0.22f, 0.22f, 1f),
            fontAsset
        );

        // Thanh tiến độ chốt sóng 1.5s (LockProgressBar)
        Image lockProgressFill = CreateMeterRow(
            "LockProgressBar",
            "CHỐT SÓNG (GIỮ ĐÚNG TẦN SỐ 1.5s)",
            windowGO.transform,
            uiLayer,
            new Vector2(0f, -426f),
            new Vector2(740f, 54f),
            new Color(0.35f, 0.88f, 0.50f, 1f),
            fontAsset
        );

        // Dòng thông báo trạng thái dưới cùng
        GameObject statusGO = CreateUIObject("StatusText", windowGO.transform, uiLayer);
        SetTopCenterRect(statusGO.GetComponent<RectTransform>(), new Vector2(0f, -504f), new Vector2(760f, 56f));
        TMP_Text statusText = CreateTMP(statusGO, "Chuyển sang băng tần FM và kéo thanh dò sóng tới tần số cảnh báo.", 21f, FontStyles.Normal, TextAlignmentOptions.Center, ParchmentTextColor, fontAsset);

        // 3. Gán toàn bộ tham chiếu Serialized vào RadioTunerUIController
        SerializedObject so = new SerializedObject(controller);
        AssignObjectRef(so, "panelRoot", panelRoot);
        AssignObjectRef(so, "frequencyText", frequencyText);
        AssignObjectRef(so, "bandDisplayText", bandDisplayText);
        AssignObjectRef(so, "statusText", statusText);
        AssignObjectRef(so, "stickyNoteText", stickyNoteText);
        AssignObjectRef(so, "amButton", amButton);
        AssignObjectRef(so, "fmButton", fmButton);
        AssignObjectRef(so, "amButtonImage", amButtonImage);
        AssignObjectRef(so, "fmButtonImage", fmButtonImage);
        AssignObjectRef(so, "frequencySlider", frequencySlider);
        AssignObjectRef(so, "signalMeterFill", signalMeterFill);
        AssignObjectRef(so, "lockProgressFill", lockProgressFill);
        AssignObjectRef(so, "closeButton", closeButton);
        AssignObjectRef(so, "backdropCloseButton", backdropCloseButton);
        AssignObjectRef(so, "staticAudioSource", staticAudioSource);
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(controller);

        // Để trạng thái ban đầu là ẩn (inactive)
        panelRoot.SetActive(false);

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(activeScene);
        Selection.activeGameObject = canvasGO;

        Debug.Log($"[SetupRadioTunerUIEditor] Đã tạo và đấu nối hoàn chỉnh '{CanvasObjectName}' trên Scene '{activeScene.name}' (trạng thái ban đầu: ẩn).");
    }

    private static Button CreateBandButton(
        string objectName,
        string label,
        Transform parent,
        int uiLayer,
        Vector2 anchoredPos,
        Vector2 size,
        TMP_FontAsset fontAsset,
        out Image bgImage)
    {
        GameObject btnGO = CreateUIObject(objectName, parent, uiLayer);
        SetTopCenterRect(btnGO.GetComponent<RectTransform>(), anchoredPos, size);
        bgImage = btnGO.AddComponent<Image>();
        bgImage.color = string.Equals(label, "AM") ? ActiveBandColor : InactiveBandColor;
        AddOutline(btnGO, ChassisBorderColor, SubtleBorderDistance);

        Button btn = btnGO.AddComponent<Button>();
        btn.targetGraphic = bgImage;

        GameObject labelGO = CreateUIObject("Label", btnGO.transform, uiLayer);
        StretchFull(labelGO.GetComponent<RectTransform>());
        CreateTMP(labelGO, label, 28f, FontStyles.Bold, TextAlignmentOptions.Center, ParchmentTextColor, fontAsset);

        return btn;
    }

    private static Slider CreateFrequencySlider(string objectName, Transform parent, int uiLayer, Vector2 anchoredPos, Vector2 size)
    {
        GameObject sliderGO = CreateUIObject(objectName, parent, uiLayer);
        SetTopCenterRect(sliderGO.GetComponent<RectTransform>(), anchoredPos, size);

        // Background track
        GameObject bgGO = CreateUIObject("Background", sliderGO.transform, uiLayer);
        RectTransform bgRt = bgGO.GetComponent<RectTransform>();
        bgRt.anchorMin = new Vector2(0f, 0.32f);
        bgRt.anchorMax = new Vector2(1f, 0.68f);
        bgRt.offsetMin = Vector2.zero;
        bgRt.offsetMax = Vector2.zero;
        Image bgImg = bgGO.AddComponent<Image>();
        bgImg.color = TrackBgColor;
        AddOutline(bgGO, ChassisBorderColor, new Vector2(1f, -1f));

        // Fill Area
        GameObject fillAreaGO = CreateUIObject("Fill Area", sliderGO.transform, uiLayer);
        RectTransform fillAreaRt = fillAreaGO.GetComponent<RectTransform>();
        fillAreaRt.anchorMin = new Vector2(0f, 0.32f);
        fillAreaRt.anchorMax = new Vector2(1f, 0.68f);
        fillAreaRt.offsetMin = new Vector2(10f, 0f);
        fillAreaRt.offsetMax = new Vector2(-10f, 0f);

        GameObject fillGO = CreateUIObject("Fill", fillAreaGO.transform, uiLayer);
        StretchFull(fillGO.GetComponent<RectTransform>());
        Image fillImg = fillGO.AddComponent<Image>();
        fillImg.color = new Color(0.76f, 0.58f, 0.29f, 0.45f);

        // Handle Slide Area
        GameObject handleAreaGO = CreateUIObject("Handle Slide Area", sliderGO.transform, uiLayer);
        RectTransform handleAreaRt = handleAreaGO.GetComponent<RectTransform>();
        handleAreaRt.anchorMin = Vector2.zero;
        handleAreaRt.anchorMax = Vector2.one;
        handleAreaRt.offsetMin = new Vector2(14f, 0f);
        handleAreaRt.offsetMax = new Vector2(-14f, 0f);

        GameObject handleGO = CreateUIObject("Handle", handleAreaGO.transform, uiLayer);
        RectTransform handleRt = handleGO.GetComponent<RectTransform>();
        handleRt.sizeDelta = new Vector2(22f, 44f);
        Image handleImg = handleGO.AddComponent<Image>();
        handleImg.color = AccentGoldColor;
        AddOutline(handleGO, new Color(0.10f, 0.08f, 0.06f, 1f), new Vector2(1.5f, -1.5f));

        Slider slider = sliderGO.AddComponent<Slider>();
        slider.fillRect = fillGO.GetComponent<RectTransform>();
        slider.handleRect = handleRt;
        slider.targetGraphic = handleImg;
        slider.direction = Slider.Direction.LeftToRight;
        slider.minValue = 88.0f;
        slider.maxValue = 108.0f;
        slider.wholeNumbers = false;
        slider.value = 91.2f;

        return slider;
    }

    private static Image CreateMeterRow(
        string objectPrefix,
        string labelText,
        Transform parent,
        int uiLayer,
        Vector2 anchoredPos,
        Vector2 size,
        Color initialFillColor,
        TMP_FontAsset fontAsset)
    {
        GameObject rowGO = CreateUIObject(objectPrefix + "Row", parent, uiLayer);
        SetTopCenterRect(rowGO.GetComponent<RectTransform>(), anchoredPos, size);

        GameObject labelGO = CreateUIObject("Label", rowGO.transform, uiLayer);
        RectTransform labelRt = labelGO.GetComponent<RectTransform>();
        labelRt.anchorMin = new Vector2(0f, 1f);
        labelRt.anchorMax = new Vector2(1f, 1f);
        labelRt.pivot = new Vector2(0.5f, 1f);
        labelRt.anchoredPosition = Vector2.zero;
        labelRt.sizeDelta = new Vector2(0f, 24f);
        CreateTMP(labelGO, labelText, 17f, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, ParchmentTextColor, fontAsset);

        GameObject barBgGO = CreateUIObject(objectPrefix + "Bg", rowGO.transform, uiLayer);
        RectTransform barBgRt = barBgGO.GetComponent<RectTransform>();
        barBgRt.anchorMin = new Vector2(0f, 0f);
        barBgRt.anchorMax = new Vector2(1f, 0f);
        barBgRt.pivot = new Vector2(0.5f, 0f);
        barBgRt.anchoredPosition = Vector2.zero;
        barBgRt.sizeDelta = new Vector2(0f, 22f);
        Image barBgImg = barBgGO.AddComponent<Image>();
        barBgImg.color = TrackBgColor;
        barBgImg.raycastTarget = false;
        AddOutline(barBgGO, ChassisBorderColor, new Vector2(1f, -1f));

        GameObject barFillGO = CreateUIObject(objectPrefix + "Fill", barBgGO.transform, uiLayer);
        StretchFull(barFillGO.GetComponent<RectTransform>());
        Image barFillImg = barFillGO.AddComponent<Image>();
        barFillImg.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
        barFillImg.type = Image.Type.Filled;
        barFillImg.fillMethod = Image.FillMethod.Horizontal;
        barFillImg.fillOrigin = (int)Image.OriginHorizontal.Left;
        barFillImg.fillAmount = 0f;
        barFillImg.color = initialFillColor;
        barFillImg.raycastTarget = false;

        return barFillImg;
    }

    private static GameObject FindOrCreateCanvasRoot(Scene activeScene, int uiLayer)
    {
        RadioTunerUIController[] controllers = Object.FindObjectsByType<RadioTunerUIController>(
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
            if (roots[i] != null && string.Equals(roots[i].name, CanvasObjectName, System.StringComparison.OrdinalIgnoreCase))
            {
                return roots[i];
            }
        }

        GameObject created = new GameObject(CanvasObjectName, typeof(RectTransform));
        created.layer = uiLayer;
        SceneManager.MoveGameObjectToScene(created, activeScene);
        Undo.RegisterCreatedObjectUndo(created, $"Create {CanvasObjectName}");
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
        tmp.raycastTarget = false;
        return tmp;
    }

    private static void SetTopCenterRect(RectTransform rt, Vector2 anchoredPos, Vector2 size)
    {
        rt.anchorMin = new Vector2(0.5f, 1f);
        rt.anchorMax = new Vector2(0.5f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = size;
    }

    private static void StretchFull(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        rt.pivot = new Vector2(0.5f, 0.5f);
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

    private static T GetOrAddComponentWithUndo<T>(GameObject target) where T : Component
    {
        T comp = target.GetComponent<T>();
        return comp != null ? comp : Undo.AddComponent<T>(target);
    }

    private static void AssignObjectRef(SerializedObject so, string propName, Object value)
    {
        SerializedProperty prop = so.FindProperty(propName);
        if (prop != null) prop.objectReferenceValue = value;
    }

    private static int GetUILayer()
    {
        int layer = LayerMask.NameToLayer("UI");
        return layer >= 0 ? layer : 5;
    }
}
#endif
