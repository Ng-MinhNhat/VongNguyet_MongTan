using System;
using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Công cụ Unity Editor tự động dựng trọn bộ lõi Chương 1 trong SampleScene:
/// - Chapter1Director (Root Scene, autoStartStoryOnSceneLoad = false mặc định).
/// - StoryCardCanvas (sortingOrder = 95).
/// - FuseBoxCanvas & MedicineCabinetCanvas (sortingOrder = 65, tách BackdropCloseButton & Window làm 2 Sibling chặn Event Bubbling).
/// - Asset Ch1_ThuocHaSot.asset (đăng ký vào InventoryManager.itemDatabase, nối vào MedicineCabinetUIController).
/// - 2 vật thể Greybox test thử trong Room_PhongNgu: Interact_HopCauChi & Interact_TuThuoc.
/// </summary>
public static class Chapter1CoreSetupGenerator
{
    private const string DirectorName = "Chapter1Director";
    private const string StoryCardCanvasName = "StoryCardCanvas";
    private const string FuseBoxCanvasName = "FuseBoxCanvas";
    private const string MedicineCanvasName = "MedicineCabinetCanvas";
    private const string TargetRoomName = "Room_PhongNgu";

    private const string Chapter1ItemsFolder = "Assets/Items/Chapter1";
    private const string MedicineAssetPath = "Assets/Items/Chapter1/Ch1_ThuocHaSot.asset";

    private const string BuiltinSquareSpriteV2Path = "Packages/com.unity.2d.sprite/Editor/ObjectMenuCreation/DefaultAssets/Textures/v2/Square.png";
    private const string BuiltinSquareSpriteV1Path = "Packages/com.unity.2d.sprite/Editor/ObjectMenuCreation/DefaultAssets/Textures/Square.png";

    // Bảng màu tối uGUI đồng bộ toàn dự án
    private static readonly Color BackdropDimColor = new Color(0.00f, 0.00f, 0.00f, 0.78f);
    private static readonly Color WindowBgColor = new Color(0.08f, 0.10f, 0.16f, 0.98f);
    private static readonly Color SwitchBgColor = new Color(0.15f, 0.18f, 0.26f, 1.00f);
    private static readonly Color OffLampColor = new Color(0.55f, 0.24f, 0.26f, 1.00f);
    private static readonly Color CloseButtonColor = new Color(0.56f, 0.22f, 0.24f, 1.00f);
    private static readonly Color BorderSubtleColor = new Color(0.55f, 0.65f, 0.84f, 0.45f);
    private static readonly Color PrimaryTextColor = new Color(0.96f, 0.94f, 0.89f, 1.00f);
    private static readonly Color HintTextColor = new Color(1.00f, 0.84f, 0.36f, 1.00f);
    private static readonly Color SubtitleTextColor = new Color(0.76f, 0.80f, 0.88f, 1.00f);

    // Màu phân biệt 4 lọ thuốc trong Tủ thuốc Phòng Y Tế
    private static readonly Color BottleRedColor = new Color(0.66f, 0.22f, 0.24f, 1.00f);
    private static readonly Color BottleGreenColor = new Color(0.20f, 0.52f, 0.32f, 1.00f);
    private static readonly Color BottleBlueColor = new Color(0.18f, 0.46f, 0.78f, 1.00f);
    private static readonly Color BottleYellowColor = new Color(0.74f, 0.56f, 0.18f, 1.00f);

    // Màu Greybox phân biệt 2 vật thể tương tác trong Room_PhongNgu
    private static readonly Color GreyboxFuseBoxColor = new Color(0.95f, 0.76f, 0.22f, 1.00f);
    private static readonly Color GreyboxMedicineColor = new Color(0.32f, 0.82f, 0.92f, 1.00f);

    [MenuItem("Vong Nguyet/Chapter 1/Generate StoryCore, FuseBox & MedicineCabinet UI")]
    public static void GenerateChapter1CoreSetup()
    {
        Scene activeScene = SceneManager.GetActiveScene();
        if (!activeScene.IsValid())
        {
            EditorUtility.DisplayDialog("Lỗi Scene", "Không tìm thấy Scene đang mở hợp lệ.", "Đóng");
            return;
        }

        TMP_FontAsset projectFont = FindProjectTMPFont(activeScene);
        Sprite squareSprite = LoadBuiltinSquareSprite();

        // 1. Tạo / cập nhật vật phẩm Ch1_ThuocHaSot.asset và đăng ký vào InventoryManager.itemDatabase
        ItemData medicineItem = CreateOrUpdateMedicineItemAsset(squareSprite);
        bool registeredInInventory = RegisterItemToInventoryManager(medicineItem);

        // 2. Tạo / cập nhật Chapter1Director ở cấp Root Scene (autoStartStoryOnSceneLoad = false mặc định)
        GameObject directorGO = EnsureChapter1Director(activeScene);

        // 3. Tạo / cập nhật StoryCardCanvas ở cấp Root (sortingOrder = 95)
        BuildOrReplaceStoryCardCanvas(activeScene, projectFont);

        // 4. Tạo / cập nhật FuseBoxCanvas & MedicineCabinetCanvas (sortingOrder = 65, cấu trúc Sibling chống Event Bubbling)
        BuildOrReplaceFuseBoxCanvas(activeScene, projectFont);
        BuildOrReplaceMedicineCabinetCanvas(activeScene, projectFont, medicineItem);

        // 5. Đặt 2 vật thể Greybox test thử trong Room_PhongNgu (nếu chưa có)
        CreateOrUpdateSampleInteractable(
            activeScene,
            objectName: "Interact_HopCauChi",
            localPos: new Vector3(-3.5f, 1.5f, 0f),
            tintColor: GreyboxFuseBoxColor,
            puzzleType: Chapter1PuzzleInteractable.PuzzleType.FuseBox,
            squareSprite: squareSprite
        );

        CreateOrUpdateSampleInteractable(
            activeScene,
            objectName: "Interact_TuThuoc",
            localPos: new Vector3(3.5f, 1.5f, 0f),
            tintColor: GreyboxMedicineColor,
            puzzleType: Chapter1PuzzleInteractable.PuzzleType.MedicineCabinet,
            squareSprite: squareSprite
        );

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        EditorSceneManager.MarkSceneDirty(activeScene);
        Selection.activeGameObject = directorGO;

        Debug.Log(
            $"[Chapter1CoreSetupGenerator] Hoàn tất dựng lõi Chương 1 trong Scene '{activeScene.name}'!\n" +
            $"- Chapter1Director (Root, autoStart = false): OK\n" +
            $"- StoryCardCanvas (sortingOrder = 95): OK\n" +
            $"- FuseBoxCanvas & MedicineCabinetCanvas (sortingOrder = 65, Sibling Backdrop): OK\n" +
            $"- Ch1_ThuocHaSot.asset & InventoryManager.itemDatabase: {(registeredInInventory ? "OK" : "KHÔNG TÌM THẤY InventoryManager")}\n" +
            $"- Greybox trong {TargetRoomName}: Interact_HopCauChi (-3.5, 1.5) & Interact_TuThuoc (3.5, 1.5)"
        );
    }

    // ================= 1. CHAPTER 1 DIRECTOR =================

    private static GameObject EnsureChapter1Director(Scene activeScene)
    {
        Chapter1Director existing = UnityEngine.Object.FindFirstObjectByType<Chapter1Director>(FindObjectsInactive.Include);
        GameObject directorGO;

        if (existing != null)
        {
            directorGO = existing.gameObject;
            if (directorGO.transform.parent != null)
            {
                directorGO.transform.SetParent(null, true);
            }
        }
        else
        {
            directorGO = new GameObject(DirectorName);
            SceneManager.MoveGameObjectToScene(directorGO, activeScene);
            Undo.RegisterCreatedObjectUndo(directorGO, "Create Chapter1Director");
            existing = directorGO.AddComponent<Chapter1Director>();
        }

        SerializedObject directorSO = new SerializedObject(existing);
        AssignBoolValue(directorSO, "autoStartStoryOnSceneLoad", false);
        AssignStringValue(directorSO, "mainMenuSceneName", "MainMenu");
        directorSO.ApplyModifiedPropertiesWithoutUndo();

        EditorUtility.SetDirty(existing);
        return directorGO;
    }

    // ================= 2. STORY CARD CANVAS (SORTING ORDER = 95) =================

    private static void BuildOrReplaceStoryCardCanvas(Scene activeScene, TMP_FontAsset fontAsset)
    {
        DestroyExistingByName(activeScene, StoryCardCanvasName);

        int uiLayer = GetUILayer();
        GameObject canvasGO = CreateUIObject(StoryCardCanvasName, null, uiLayer);
        SceneManager.MoveGameObjectToScene(canvasGO, activeScene);
        Undo.RegisterCreatedObjectUndo(canvasGO, "Create StoryCardCanvas");

        Canvas canvas = canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        // Nằm trên SettingsCanvas (90) và dưới TransitionCanvas (100)
        canvas.sortingOrder = 95;

        CanvasScaler scaler = canvasGO.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        canvasGO.AddComponent<GraphicRaycaster>();
        StoryCardUIController controller = canvasGO.AddComponent<StoryCardUIController>();

        GameObject panelRoot = CreateUIObject("StoryCardPanelRoot", canvasGO.transform, uiLayer);
        StretchFull(panelRoot.GetComponent<RectTransform>());
        Image bgImg = panelRoot.AddComponent<Image>();
        bgImg.color = Color.black;
        bgImg.raycastTarget = true;

        CanvasGroup canvasGroup = panelRoot.AddComponent<CanvasGroup>();
        canvasGroup.alpha = 0f;
        canvasGroup.blocksRaycasts = false;
        canvasGroup.interactable = false;

        GameObject titleGO = CreateUIObject("TitleText", panelRoot.transform, uiLayer);
        RectTransform titleRect = titleGO.GetComponent<RectTransform>();
        titleRect.anchorMin = new Vector2(0.5f, 0.5f);
        titleRect.anchorMax = new Vector2(0.5f, 0.5f);
        titleRect.pivot = new Vector2(0.5f, 0.5f);
        titleRect.anchoredPosition = new Vector2(0f, 28f);
        titleRect.sizeDelta = new Vector2(1400f, 80f);
        TextMeshProUGUI titleText = CreateTMPText(titleGO, "ĐÊM ĐẦU TIÊN", 52f, FontStyles.Bold, TextAlignmentOptions.Center, PrimaryTextColor, fontAsset);

        GameObject subtitleGO = CreateUIObject("SubtitleText", panelRoot.transform, uiLayer);
        RectTransform subtitleRect = subtitleGO.GetComponent<RectTransform>();
        subtitleRect.anchorMin = new Vector2(0.5f, 0.5f);
        subtitleRect.anchorMax = new Vector2(0.5f, 0.5f);
        subtitleRect.pivot = new Vector2(0.5f, 0.5f);
        subtitleRect.anchoredPosition = new Vector2(0f, -38f);
        subtitleRect.sizeDelta = new Vector2(1300f, 54f);
        TextMeshProUGUI subtitleText = CreateTMPText(subtitleGO, "Cơn bão trên đồi Mộng Mơ", 28f, FontStyles.Italic, TextAlignmentOptions.Center, SubtitleTextColor, fontAsset);

        panelRoot.SetActive(false);

        SerializedObject controllerSO = new SerializedObject(controller);
        AssignObjectReference(controllerSO, "panelRoot", panelRoot);
        AssignObjectReference(controllerSO, "canvasGroup", canvasGroup);
        AssignObjectReference(controllerSO, "titleText", titleText);
        AssignObjectReference(controllerSO, "subtitleText", subtitleText);
        controllerSO.ApplyModifiedPropertiesWithoutUndo();
    }

    // ================= 3. FUSE BOX CANVAS (SORTING ORDER = 65, SIBLING BACKDROP) =================

    private static void BuildOrReplaceFuseBoxCanvas(Scene activeScene, TMP_FontAsset fontAsset)
    {
        DestroyExistingByName(activeScene, FuseBoxCanvasName);

        int uiLayer = GetUILayer();
        GameObject canvasGO = CreateUIObject(FuseBoxCanvasName, null, uiLayer);
        SceneManager.MoveGameObjectToScene(canvasGO, activeScene);
        Undo.RegisterCreatedObjectUndo(canvasGO, "Create FuseBoxCanvas");

        Canvas canvas = canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 65;

        CanvasScaler scaler = canvasGO.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        canvasGO.AddComponent<GraphicRaycaster>();
        FuseBoxUIController controller = canvasGO.AddComponent<FuseBoxUIController>();

        // PanelRoot sạch (không gắn Image/Button) chứa 2 Sibling: BackdropCloseButton (dưới) & FuseBoxWindow (trên)
        // Tách Sibling để chặn tuyệt đối lỗi uGUI Event Bubbling đóng nhầm bảng khi bấm bên trong Window
        GameObject panelRoot = CreateUIObject("FuseBoxPanelRoot", canvasGO.transform, uiLayer);
        StretchFull(panelRoot.GetComponent<RectTransform>());

        Button backdropCloseButton = CreateSiblingBackdrop("BackdropCloseButton", panelRoot.transform, uiLayer);

        GameObject windowGO = CreateUIObject("FuseBoxWindow", panelRoot.transform, uiLayer);
        RectTransform windowRect = windowGO.GetComponent<RectTransform>();
        windowRect.anchorMin = new Vector2(0.5f, 0.5f);
        windowRect.anchorMax = new Vector2(0.5f, 0.5f);
        windowRect.pivot = new Vector2(0.5f, 0.5f);
        windowRect.anchoredPosition = Vector2.zero;
        windowRect.sizeDelta = new Vector2(840f, 620f);

        Image windowBg = windowGO.AddComponent<Image>();
        windowBg.color = WindowBgColor;
        windowBg.raycastTarget = true; // Chặn mọi tia Raycast không xuyên xuống Sibling BackdropCloseButton

        Outline windowOutline = windowGO.AddComponent<Outline>();
        windowOutline.effectColor = BorderSubtleColor;
        windowOutline.effectDistance = new Vector2(2f, -2f);

        // Tiêu đề
        GameObject titleGO = CreateUIObject("TitleText", windowGO.transform, uiLayer);
        SetTopCenteredRect(titleGO.GetComponent<RectTransform>(), -26f, 760f, 46f);
        TextMeshProUGUI titleText = CreateTMPText(titleGO, "HỘP CẦU CHÌ", 36f, FontStyles.Bold, TextAlignmentOptions.Center, PrimaryTextColor, fontAsset);

        // Dòng gợi ý sơ đồ mạch
        GameObject hintGO = CreateUIObject("HintText", windowGO.transform, uiLayer);
        SetTopCenteredRect(hintGO.GetComponent<RectTransform>(), -84f, 760f, 44f);
        TextMeshProUGUI hintText = CreateTMPText(
            hintGO,
            "Mạch chính yêu cầu: I [BẬT] - II [TẮT] - III [BẬT] - IV [BẬT]",
            22f,
            FontStyles.Bold,
            TextAlignmentOptions.Center,
            HintTextColor,
            fontAsset
        );

        // Hàng 4 cần gạt cầu chì (chiều cao 210px >= 72px dễ chạm trên Mobile)
        GameObject switchRowGO = CreateUIObject("SwitchRow", windowGO.transform, uiLayer);
        SetTopCenteredRect(switchRowGO.GetComponent<RectTransform>(), -154f, 720f, 220f);
        HorizontalLayoutGroup switchLayout = switchRowGO.AddComponent<HorizontalLayoutGroup>();
        switchLayout.spacing = 24f;
        switchLayout.childAlignment = TextAnchor.MiddleCenter;
        switchLayout.childControlWidth = true;
        switchLayout.childControlHeight = true;
        switchLayout.childForceExpandWidth = true;
        switchLayout.childForceExpandHeight = true;

        Button[] switchButtons = new Button[4];
        Image[] switchIndicators = new Image[4];
        TMP_Text[] switchLabels = new TMP_Text[4];
        string[] romanLabels = { "I\nTẮT", "II\nTẮT", "III\nTẮT", "IV\nTẮT" };

        for (int i = 0; i < 4; i++)
        {
            GameObject btnGO = CreateUIObject($"Switch_{i + 1}", switchRowGO.transform, uiLayer);
            Image btnImg = btnGO.AddComponent<Image>();
            btnImg.color = SwitchBgColor;
            btnImg.raycastTarget = true;

            Outline btnOutline = btnGO.AddComponent<Outline>();
            btnOutline.effectColor = BorderSubtleColor;
            btnOutline.effectDistance = new Vector2(1.5f, -1.5f);

            Button btn = btnGO.AddComponent<Button>();
            btn.targetGraphic = btnImg;
            switchButtons[i] = btn;

            // Đèn báo BẬT/TẮT phía trên nút gạt
            GameObject lampGO = CreateUIObject("Indicator", btnGO.transform, uiLayer);
            RectTransform lampRect = lampGO.GetComponent<RectTransform>();
            lampRect.anchorMin = new Vector2(0.5f, 1f);
            lampRect.anchorMax = new Vector2(0.5f, 1f);
            lampRect.pivot = new Vector2(0.5f, 1f);
            lampRect.anchoredPosition = new Vector2(0f, -22f);
            lampRect.sizeDelta = new Vector2(54f, 24f);
            Image lampImg = lampGO.AddComponent<Image>();
            lampImg.color = OffLampColor;
            lampImg.raycastTarget = false;
            switchIndicators[i] = lampImg;

            // Nhãn cần gạt ở giữa
            GameObject labelGO = CreateUIObject("Label", btnGO.transform, uiLayer);
            RectTransform labelRect = labelGO.GetComponent<RectTransform>();
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = new Vector2(8f, 16f);
            labelRect.offsetMax = new Vector2(-8f, -56f);
            switchLabels[i] = CreateTMPText(labelGO, romanLabels[i], 28f, FontStyles.Bold, TextAlignmentOptions.Center, PrimaryTextColor, fontAsset);
        }

        // Dòng thông báo trạng thái
        GameObject statusGO = CreateUIObject("StatusText", windowGO.transform, uiLayer);
        SetTopCenteredRect(statusGO.GetComponent<RectTransform>(), -410f, 760f, 44f);
        TextMeshProUGUI statusText = CreateTMPText(statusGO, string.Empty, 24f, FontStyles.Bold, TextAlignmentOptions.Center, PrimaryTextColor, fontAsset);

        // Nút Đóng (220 x 72 thân thiện Mobile)
        Button closeButton = CreateStyledButton("CloseButton", windowGO.transform, "ĐÓNG", 26f, CloseButtonColor, fontAsset, uiLayer);
        RectTransform closeRect = closeButton.GetComponent<RectTransform>();
        closeRect.anchorMin = new Vector2(0.5f, 0f);
        closeRect.anchorMax = new Vector2(0.5f, 0f);
        closeRect.pivot = new Vector2(0.5f, 0f);
        closeRect.anchoredPosition = new Vector2(0f, 30f);
        closeRect.sizeDelta = new Vector2(220f, 72f);

        panelRoot.SetActive(false);

        // Ánh xạ chính xác 100% các [SerializeField] của FuseBoxUIController.cs
        SerializedObject controllerSO = new SerializedObject(controller);
        AssignObjectReference(controllerSO, "panelRoot", panelRoot);
        AssignObjectReference(controllerSO, "titleText", titleText);
        AssignObjectReference(controllerSO, "hintText", hintText);
        AssignObjectReference(controllerSO, "statusText", statusText);
        AssignObjectReference(controllerSO, "closeButton", closeButton);
        AssignObjectReference(controllerSO, "backdropCloseButton", backdropCloseButton);
        AssignObjectArray(controllerSO, "switchButtons", switchButtons);
        AssignObjectArray(controllerSO, "switchIndicators", switchIndicators);
        AssignObjectArray(controllerSO, "switchLabels", switchLabels);
        controllerSO.ApplyModifiedPropertiesWithoutUndo();
    }

    // ================= 4. MEDICINE CABINET CANVAS (SORTING ORDER = 65, SIBLING BACKDROP) =================

    private static void BuildOrReplaceMedicineCabinetCanvas(Scene activeScene, TMP_FontAsset fontAsset, ItemData medicineItem)
    {
        DestroyExistingByName(activeScene, MedicineCanvasName);

        int uiLayer = GetUILayer();
        GameObject canvasGO = CreateUIObject(MedicineCanvasName, null, uiLayer);
        SceneManager.MoveGameObjectToScene(canvasGO, activeScene);
        Undo.RegisterCreatedObjectUndo(canvasGO, "Create MedicineCabinetCanvas");

        Canvas canvas = canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 65;

        CanvasScaler scaler = canvasGO.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        canvasGO.AddComponent<GraphicRaycaster>();
        MedicineCabinetUIController controller = canvasGO.AddComponent<MedicineCabinetUIController>();

        // PanelRoot sạch chứa 2 Sibling: BackdropCloseButton (dưới) và MedicineWindow (trên) để chặn Event Bubbling
        GameObject panelRoot = CreateUIObject("MedicinePanelRoot", canvasGO.transform, uiLayer);
        StretchFull(panelRoot.GetComponent<RectTransform>());

        Button backdropCloseButton = CreateSiblingBackdrop("BackdropCloseButton", panelRoot.transform, uiLayer);

        GameObject windowGO = CreateUIObject("MedicineWindow", panelRoot.transform, uiLayer);
        RectTransform windowRect = windowGO.GetComponent<RectTransform>();
        windowRect.anchorMin = new Vector2(0.5f, 0.5f);
        windowRect.anchorMax = new Vector2(0.5f, 0.5f);
        windowRect.pivot = new Vector2(0.5f, 0.5f);
        windowRect.anchoredPosition = Vector2.zero;
        windowRect.sizeDelta = new Vector2(880f, 660f);

        Image windowBg = windowGO.AddComponent<Image>();
        windowBg.color = WindowBgColor;
        windowBg.raycastTarget = true;

        Outline windowOutline = windowGO.AddComponent<Outline>();
        windowOutline.effectColor = BorderSubtleColor;
        windowOutline.effectDistance = new Vector2(2f, -2f);

        // Tiêu đề
        GameObject titleGO = CreateUIObject("TitleText", windowGO.transform, uiLayer);
        SetTopCenteredRect(titleGO.GetComponent<RectTransform>(), -26f, 800f, 46f);
        TextMeshProUGUI titleText = CreateTMPText(titleGO, "TỦ THUỐC PHÒNG Y TẾ", 36f, FontStyles.Bold, TextAlignmentOptions.Center, PrimaryTextColor, fontAsset);

        // Tờ nhãn hướng dẫn bị mờ một phần
        GameObject clueGO = CreateUIObject("ClueNoteText", windowGO.transform, uiLayer);
        SetTopCenteredRect(clueGO.GetComponent<RectTransform>(), -82f, 780f, 68f);
        TextMeshProUGUI clueNoteText = CreateTMPText(
            clueGO,
            "Hạ sốt khẩn cấp: Nhãn XANH DƯƠNG, hàm lượng 500mg (Tránh lọ nhãn Đỏ gây kích ứng)",
            22f,
            FontStyles.Bold,
            TextAlignmentOptions.Center,
            HintTextColor,
            fontAsset
        );
        clueNoteText.textWrappingMode = TextWrappingModes.Normal;

        // Lưới 2x2 gồm 4 lọ thuốc (mỗi nút 360 x 104 >= 72px dễ chạm trên Mobile)
        GameObject bottleGridGO = CreateUIObject("BottleGrid", windowGO.transform, uiLayer);
        SetTopCenteredRect(bottleGridGO.GetComponent<RectTransform>(), -174f, 750f, 236f);
        GridLayoutGroup grid = bottleGridGO.AddComponent<GridLayoutGroup>();
        grid.cellSize = new Vector2(360f, 104f);
        grid.spacing = new Vector2(24f, 20f);
        grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        grid.constraintCount = 2;
        grid.childAlignment = TextAnchor.MiddleCenter;

        (string name, string label, Color color)[] bottles =
        {
            ("Bottle_0_Red", "LỌ A — NHÃN ĐỎ\n500mg (Giảm đau mạnh)", BottleRedColor),
            ("Bottle_1_Green", "LỌ B — NHÃN XANH LÁ\n250mg (An thần nhẹ)", BottleGreenColor),
            ("Bottle_2_Blue", "LỌ C — NHÃN XANH DƯƠNG\n500mg (Hạ sốt khẩn cấp)", BottleBlueColor),
            ("Bottle_3_Yellow", "LỌ D — NHÃN VÀNG\n1000mg (Kháng sinh)", BottleYellowColor)
        };

        Button[] bottleButtons = new Button[bottles.Length];
        for (int i = 0; i < bottles.Length; i++)
        {
            bottleButtons[i] = CreateStyledButton(bottles[i].name, bottleGridGO.transform, bottles[i].label, 21f, bottles[i].color, fontAsset, uiLayer);
        }

        // Dòng thông báo trạng thái
        GameObject statusGO = CreateUIObject("StatusText", windowGO.transform, uiLayer);
        SetTopCenteredRect(statusGO.GetComponent<RectTransform>(), -442f, 780f, 46f);
        TextMeshProUGUI statusText = CreateTMPText(statusGO, string.Empty, 24f, FontStyles.Bold, TextAlignmentOptions.Center, PrimaryTextColor, fontAsset);

        // Nút Đóng (220 x 72 thân thiện Mobile)
        Button closeButton = CreateStyledButton("CloseButton", windowGO.transform, "ĐÓNG", 26f, CloseButtonColor, fontAsset, uiLayer);
        RectTransform closeRect = closeButton.GetComponent<RectTransform>();
        closeRect.anchorMin = new Vector2(0.5f, 0f);
        closeRect.anchorMax = new Vector2(0.5f, 0f);
        closeRect.pivot = new Vector2(0.5f, 0f);
        closeRect.anchoredPosition = new Vector2(0f, 30f);
        closeRect.sizeDelta = new Vector2(220f, 72f);

        panelRoot.SetActive(false);

        // Ánh xạ chính xác 100% các [SerializeField] của MedicineCabinetUIController.cs
        SerializedObject controllerSO = new SerializedObject(controller);
        AssignObjectReference(controllerSO, "panelRoot", panelRoot);
        AssignObjectReference(controllerSO, "titleText", titleText);
        AssignObjectReference(controllerSO, "clueNoteText", clueNoteText);
        AssignObjectReference(controllerSO, "statusText", statusText);
        AssignObjectReference(controllerSO, "closeButton", closeButton);
        AssignObjectReference(controllerSO, "backdropCloseButton", backdropCloseButton);
        AssignObjectArray(controllerSO, "bottleButtons", bottleButtons);
        AssignIntValue(controllerSO, "correctBottleIndex", 2);
        AssignObjectReference(controllerSO, "rewardMedicineItem", medicineItem);
        controllerSO.ApplyModifiedPropertiesWithoutUndo();
    }

    // ================= 5. TẠO ASSET CH1_THUOCHASOT & ĐĂNG KÝ INVENTORY MANAGER =================

    private static ItemData CreateOrUpdateMedicineItemAsset(Sprite fallbackIcon)
    {
        EnsureFolderExists(Chapter1ItemsFolder);

        ItemData asset = AssetDatabase.LoadAssetAtPath<ItemData>(MedicineAssetPath);
        if (asset == null)
        {
            asset = ScriptableObject.CreateInstance<ItemData>();
            AssetDatabase.CreateAsset(asset, MedicineAssetPath);
        }

        // Khớp chính xác các trường trong ItemData.cs (trường tên hiển thị là displayName)
        SerializedObject itemSO = new SerializedObject(asset);
        AssignStringValue(itemSO, "itemId", "Ch1_ThuocHaSot");
        AssignStringValue(itemSO, "displayName", "Thuốc hạ sốt 500mg");
        AssignStringValue(itemSO, "description", "Thuốc hạ sốt nhãn xanh dương 500mg dùng cho Vân Nguyệt ở Ngày 4.");
        AssignBoolValue(itemSO, "isStackable", false);
        AssignBoolValue(itemSO, "isInspectable", true);
        AssignStringValue(itemSO, "inspectDescription", "Vỉ thuốc hạ sốt nhãn xanh dương 500mg tìm thấy trong tủ Phòng Y Tế.");

        SerializedProperty categoryProp = itemSO.FindProperty("category");
        if (categoryProp != null)
        {
            categoryProp.enumValueIndex = (int)ItemCategory.KeyItem;
        }

        SerializedProperty iconProp = itemSO.FindProperty("icon");
        if (iconProp != null && iconProp.objectReferenceValue == null && fallbackIcon != null)
        {
            iconProp.objectReferenceValue = fallbackIcon;
        }

        itemSO.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(asset);
        return asset;
    }

    private static bool RegisterItemToInventoryManager(ItemData item)
    {
        InventoryManager manager = UnityEngine.Object.FindFirstObjectByType<InventoryManager>(FindObjectsInactive.Include);
        if (manager == null || item == null)
        {
            return false;
        }

        SerializedObject managerSO = new SerializedObject(manager);
        SerializedProperty dbProp = managerSO.FindProperty("itemDatabase");
        if (dbProp != null && dbProp.isArray)
        {
            for (int i = 0; i < dbProp.arraySize; i++)
            {
                if (dbProp.GetArrayElementAtIndex(i).objectReferenceValue == item)
                {
                    return true;
                }
            }

            int idx = dbProp.arraySize;
            dbProp.InsertArrayElementAtIndex(idx);
            dbProp.GetArrayElementAtIndex(idx).objectReferenceValue = item;
            managerSO.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(manager);
            return true;
        }

        return false;
    }

    // ================= 6. ĐẶT 2 VẬT THỂ GREYBOX TRONG ROOM_PHONGNGU =================

    private static void CreateOrUpdateSampleInteractable(
        Scene activeScene,
        string objectName,
        Vector3 localPos,
        Color tintColor,
        Chapter1PuzzleInteractable.PuzzleType puzzleType,
        Sprite squareSprite)
    {
        List<GameObject> roomMatches = FindSceneObjectsByName(activeScene, TargetRoomName);
        Transform parentRoom = roomMatches.Count > 0 && roomMatches[0] != null ? roomMatches[0].transform : null;

        List<GameObject> existing = FindSceneObjectsByName(activeScene, objectName);
        GameObject go;

        if (existing.Count > 0 && existing[0] != null)
        {
            go = existing[0];
        }
        else
        {
            go = new GameObject(objectName);
            if (parentRoom != null)
            {
                go.transform.SetParent(parentRoom, false);
                go.transform.localPosition = localPos;
            }
            else
            {
                SceneManager.MoveGameObjectToScene(go, activeScene);
                go.transform.position = localPos;
            }

            go.transform.localScale = Vector3.one;
            Undo.RegisterCreatedObjectUndo(go, $"Create {objectName}");
        }

        SpriteRenderer sr = go.GetComponent<SpriteRenderer>();
        if (sr == null) sr = go.AddComponent<SpriteRenderer>();
        if (sr.sprite == null) sr.sprite = squareSprite;
        sr.color = tintColor;
        sr.sortingOrder = 1;

        BoxCollider2D col = go.GetComponent<BoxCollider2D>();
        if (col == null) col = go.AddComponent<BoxCollider2D>();
        col.isTrigger = true;
        col.size = new Vector2(1.5f, 1.5f);

        Chapter1PuzzleInteractable interactable = go.GetComponent<Chapter1PuzzleInteractable>();
        if (interactable == null) interactable = go.AddComponent<Chapter1PuzzleInteractable>();

        SerializedObject so = new SerializedObject(interactable);
        SerializedProperty typeProp = so.FindProperty("puzzleType");
        if (typeProp != null) typeProp.enumValueIndex = (int)puzzleType;
        AssignBoolValue(so, "allowDirectClickOrTouch", true);
        so.ApplyModifiedPropertiesWithoutUndo();

        EditorUtility.SetDirty(go);
    }

    // ================= HÀM TIỆN ÍCH UI, FONT & SERIALIZED OBJECT =================

    private static Button CreateSiblingBackdrop(string name, Transform parent, int uiLayer)
    {
        GameObject backdropGO = CreateUIObject(name, parent, uiLayer);
        StretchFull(backdropGO.GetComponent<RectTransform>());
        Image img = backdropGO.AddComponent<Image>();
        img.color = BackdropDimColor;
        img.raycastTarget = true;

        Button btn = backdropGO.AddComponent<Button>();
        btn.targetGraphic = img;
        btn.transition = Selectable.Transition.None;
        return btn;
    }

    private static Button CreateStyledButton(
        string buttonName,
        Transform parent,
        string labelText,
        float fontSize,
        Color bgColor,
        TMP_FontAsset fontAsset,
        int uiLayer)
    {
        GameObject btnGO = CreateUIObject(buttonName, parent, uiLayer);

        Image btnImg = btnGO.AddComponent<Image>();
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
        TextMeshProUGUI tmp = CreateTMPText(labelGO, labelText, fontSize, FontStyles.Bold, TextAlignmentOptions.Center, Color.white, fontAsset);
        tmp.textWrappingMode = TextWrappingModes.Normal;

        return button;
    }

    private static void SetTopCenteredRect(RectTransform rect, float anchoredY, float width, float height)
    {
        rect.anchorMin = new Vector2(0.5f, 1f);
        rect.anchorMax = new Vector2(0.5f, 1f);
        rect.pivot = new Vector2(0.5f, 1f);
        rect.anchoredPosition = new Vector2(0f, anchoredY);
        rect.sizeDelta = new Vector2(width, height);
    }

    private static TMP_FontAsset FindProjectTMPFont(Scene activeScene)
    {
        string[] priorityCanvases = { "DialogueCanvas", "InventoryCanvas", "PauseCanvas", "SettingsCanvas", "KeypadCanvas" };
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

    private static Sprite LoadBuiltinSquareSprite()
    {
        Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(BuiltinSquareSpriteV2Path);
        if (sprite != null) return sprite;

        sprite = AssetDatabase.LoadAssetAtPath<Sprite>(BuiltinSquareSpriteV1Path);
        if (sprite != null) return sprite;

        return AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Background.psd");
    }

    private static void DestroyExistingByName(Scene scene, string objectName)
    {
        List<GameObject> matches = FindSceneObjectsByName(scene, objectName);
        for (int i = 0; i < matches.Count; i++)
        {
            if (matches[i] != null)
            {
                Undo.DestroyObjectImmediate(matches[i]);
            }
        }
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
        if (fontAsset != null) tmp.font = fontAsset;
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

    private static void EnsureFolderExists(string folderPath)
    {
        if (AssetDatabase.IsValidFolder(folderPath)) return;

        string[] parts = folderPath.Split('/');
        string currentPath = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string nextPath = $"{currentPath}/{parts[i]}";
            if (!AssetDatabase.IsValidFolder(nextPath))
            {
                AssetDatabase.CreateFolder(currentPath, parts[i]);
            }

            currentPath = nextPath;
        }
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

    private static void AssignObjectReference(SerializedObject so, string propName, UnityEngine.Object value)
    {
        SerializedProperty prop = so.FindProperty(propName);
        if (prop == null)
        {
            Debug.LogError($"[Chapter1CoreSetupGenerator] Không tìm thấy SerializedProperty '{propName}' trên '{so.targetObject.GetType().Name}'.");
            return;
        }

        prop.objectReferenceValue = value;
    }

    private static void AssignObjectArray<T>(SerializedObject so, string propName, T[] values) where T : UnityEngine.Object
    {
        SerializedProperty prop = so.FindProperty(propName);
        if (prop == null || !prop.isArray)
        {
            Debug.LogError($"[Chapter1CoreSetupGenerator] Không tìm thấy mảng SerializedProperty '{propName}' trên '{so.targetObject.GetType().Name}'.");
            return;
        }

        prop.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++)
        {
            prop.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        }
    }

    private static void AssignStringValue(SerializedObject so, string propName, string value)
    {
        SerializedProperty prop = so.FindProperty(propName);
        if (prop != null) prop.stringValue = value;
    }

    private static void AssignIntValue(SerializedObject so, string propName, int value)
    {
        SerializedProperty prop = so.FindProperty(propName);
        if (prop != null) prop.intValue = value;
    }

    private static void AssignBoolValue(SerializedObject so, string propName, bool value)
    {
        SerializedProperty prop = so.FindProperty(propName);
        if (prop != null) prop.boolValue = value;
    }

    private static int GetUILayer()
    {
        int layer = LayerMask.NameToLayer("UI");
        return layer >= 0 ? layer : 5;
    }
}
