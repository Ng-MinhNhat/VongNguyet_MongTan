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
/// Công cụ Unity Editor cấu hình TextureImporter & gắn đồ họa phong cách Detention cho Mini-game Tủ thuốc (MedicineCabinetCanvas):
/// 1) Cấu hình Sprite (Single), alphaIsTransparency=true, mipmapEnabled=false, FilterMode.Bilinear, CompressedHQ
///    cho bộ Sprite trong Assets/Art/Minigames/MedicineCabinet/.
/// 2) Gắn UI_MedicineCabinet_Panel vào MedicineWindow (preserveAspect = true), 4 Sprite lọ thuốc vào 4 nút Bottle_0..3
///    (căn đáy lọ lên 2 kệ gỗ của tủ), tạo/cập nhật viền chọn HighlightFrame (UI_MedicineSlot_Highlight),
///    rút gọn nhãn 4 lọ chỉ còn Tên thuốc + Hàm lượng và ẩn khung gợi ý ClueNoteCard/ClueNoteText để không lộ đáp án.
/// 3) Tắt Raycast Target trên toàn bộ ảnh trang trí &amp; TMP_Text con, đổi trạng thái sang thông báo trung lập
///    ("Chọn lọ thuốc cần lấy."), hỗ trợ Undo &amp; chạy lặp an toàn.
/// </summary>
public static class SetupMedicineCabinetMinigameArtUtility
{
    private const string PanelAssetPath = "Assets/Art/Minigames/MedicineCabinet/UI_MedicineCabinet_Panel.png";
    private const string HighlightAssetPath = "Assets/Art/Minigames/MedicineCabinet/UI_MedicineSlot_Highlight.png";
    private const string InfoCardAssetPath = "Assets/Art/Minigames/MedicineCabinet/UI_MedicineInfo_Card.png";

    private const string NeutralPromptStatusText = "Chọn lọ thuốc cần lấy.";

    // Ánh xạ đúng 4 lọ thuốc theo thứ tự bottleButtons[0..3] trong MedicineCabinetCanvas
    private static readonly string[] BottleAssetPaths =
    {
        "Assets/Art/Minigames/MedicineCabinet/UI_Bottle_Amber.png",    // 0: Bottle_0 (Codein 500mg)
        "Assets/Art/Minigames/MedicineCabinet/UI_Bottle_Green.png",    // 1: Bottle_1 (Seduxen 250mg)
        "Assets/Art/Minigames/MedicineCabinet/UI_Bottle_Clear.png",    // 2: Bottle_2 (Paracetamol 500mg - Đáp án hạ sốt)
        "Assets/Art/Minigames/MedicineCabinet/UI_Bottle_WhiteJar.png"  // 3: Bottle_3 (Penicillin 1000mg)
    };

    private const string MedicineWindowName = "MedicineWindow";
    private const string BottleGridName = "BottleGrid";
    private const string ClueNoteCardName = "ClueNoteCard";
    private const string HighlightFrameChildName = "HighlightFrame";

    // Bảng màu vintage Detention: chữ kem #EDE4CE trên nền gỗ tối
    private static readonly Color CreamLightTextColor = new Color(0.92941177f, 0.89411765f, 0.80784315f, 1f); // #EDE4CE
    private static readonly Color CloseNormalColor = new Color(0.24f, 0.19f, 0.16f, 0.96f);
    private static readonly Color CloseHighlightColor = new Color(0.34f, 0.27f, 0.22f, 1f);
    private static readonly Color ClosePressedColor = new Color(0.16f, 0.13f, 0.10f, 1f);
    private static readonly Color VintageBackdropColor = new Color(0.03f, 0.03f, 0.04f, 0.82f);

    // Khung tủ 4:3 (920x690) khớp 1:1 với UI_MedicineCabinet_Panel (1280x960):
    // Kệ giữa (-436) & kệ đáy (-624) chứa lưới 2x2 lọ thuốc
    private static readonly Vector2 WindowSize = new Vector2(920f, 690f);
    private static readonly Vector2 WindowOffset = new Vector2(0f, 14f);
    private static readonly Vector2 BottleGridSize = new Vector2(572f, 340f);
    private static readonly Vector2 BottleCellSize = new Vector2(264f, 152f);
    private static readonly Vector2 BottleGridSpacing = new Vector2(44f, 36f);
    private static readonly Vector2 CloseButtonSize = new Vector2(240f, 68f);

    [MenuItem("Vong Nguyet/Art/29. Setup MedicineCabinet Minigame UI Art", false, 29)]
    public static void SetupMedicineCabinetMinigameArt()
    {
        // Quét lại AssetDatabase để nhận diện các PNG mới trước khi cấu hình TextureImporter
        AssetDatabase.Refresh();

        List<string> missingAssets = new List<string>();
        Sprite panelSprite = ConfigureAndLoadSprite(PanelAssetPath, missingAssets);
        Sprite highlightSprite = ConfigureAndLoadSprite(HighlightAssetPath, missingAssets);
        // Vẫn giữ cấu hình TextureImporter nếu UI_MedicineInfo_Card.png tồn tại (không bắt buộc vì khung gợi ý đã ẩn)
        ConfigureAndLoadSprite(InfoCardAssetPath, new List<string>());

        Sprite[] bottleSprites = new Sprite[BottleAssetPaths.Length];
        for (int i = 0; i < BottleAssetPaths.Length; i++)
        {
            bottleSprites[i] = ConfigureAndLoadSprite(BottleAssetPaths[i], missingAssets);
        }

        if (missingAssets.Count > 0)
        {
            Debug.LogWarning(
                "[SetupMedicineCabinetMinigameArtUtility] Chưa đủ bộ Sprite trong Assets/Art/Minigames/MedicineCabinet/. " +
                $"Đang thiếu ({missingAssets.Count}):\n- {string.Join("\n- ", missingAssets)}\n" +
                "=> Hãy sinh hoặc chép đủ ảnh PNG vào thư mục trên rồi chạy lại Menu 29!"
            );
            return;
        }

        Scene activeScene = EditorSceneManager.GetActiveScene();
        if (!activeScene.IsValid())
        {
            Debug.LogWarning("[SetupMedicineCabinetMinigameArtUtility] Không có Scene hợp lệ nào đang mở.");
            return;
        }

        // Tìm MedicineCabinetUIController kể cả khi Panel đang tắt (FindObjectsInactive.Include)
        MedicineCabinetUIController controller = FindMedicineControllerInScene(activeScene);
        if (controller == null)
        {
            Debug.LogWarning(
                $"[SetupMedicineCabinetMinigameArtUtility] Không tìm thấy MedicineCabinetUIController trong Scene '{activeScene.name}'. " +
                "Hãy mở SampleScene rồi chạy lại menu này."
            );
            return;
        }

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Setup MedicineCabinet Minigame UI Art");
        int undoGroup = Undo.GetCurrentGroup();

        List<string> boundReport = new List<string>();
        SerializedObject ctrlSO = new SerializedObject(controller);
        ctrlSO.Update();

        GameObject panelRoot = ctrlSO.FindProperty("panelRoot")?.objectReferenceValue as GameObject;
        TMP_Text titleText = ctrlSO.FindProperty("titleText")?.objectReferenceValue as TMP_Text;
        TMP_Text clueNoteText = ctrlSO.FindProperty("clueNoteText")?.objectReferenceValue as TMP_Text;
        TMP_Text statusText = ctrlSO.FindProperty("statusText")?.objectReferenceValue as TMP_Text;
        Button[] bottleButtons = ReadArrayProperty<Button>(ctrlSO.FindProperty("bottleButtons"));
        Button closeButton = ctrlSO.FindProperty("closeButton")?.objectReferenceValue as Button;
        Button backdropButton = ctrlSO.FindProperty("backdropCloseButton")?.objectReferenceValue as Button;

        // Làm tối dịu nền Backdrop phía sau tủ thuốc
        if (backdropButton != null && backdropButton.image != null)
        {
            Undo.RecordObject(backdropButton.image, "Style MedicineCabinet Backdrop");
            backdropButton.image.color = VintageBackdropColor;
            backdropButton.image.raycastTarget = true;
            EditorUtility.SetDirty(backdropButton.image);
        }

        // 1. Gán UI_MedicineCabinet_Panel vào MedicineWindow (preserveAspect = true, tắt Raycast Target trang trí)
        Transform windowTransform = FindDescendantByName(panelRoot != null ? panelRoot.transform : controller.transform, MedicineWindowName);
        if (windowTransform != null)
        {
            ConfigureMedicineWindow(windowTransform, panelSprite);
            boundReport.Add($"Khung tủ thuốc '{windowTransform.name}' <- UI_MedicineCabinet_Panel (920x690, preserveAspect=true, Raycast=false)");
        }

        // 2. Chuẩn hóa tiêu đề trên đầu tủ (#EDE4CE)
        if (titleText != null)
        {
            ConfigureCreamHeaderText(titleText, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, 44f), new Vector2(780f, 50f), 36f);
            boundReport.Add($"Tiêu đề '{titleText.name}' (#EDE4CE, Raycast=false)");
        }

        // 3. Ẩn khung gợi ý ClueNoteCard & ClueNoteText trong tủ để không lộ đáp án trực tiếp
        GameObject hiddenClueCard = HideClueNoteCardAndText(windowTransform, clueNoteText);
        boundReport.Add("Khung gợi ý ClueNoteCard & ClueNoteText: Đã ẩn (showClueNote = false) để không lộ đáp án.");

        // 4. Căn lưới 2x2 BottleGrid đặt 4 lọ khớp lên 2 tầng kệ gỗ
        Transform bottleGridTransform = windowTransform != null ? windowTransform.Find(BottleGridName) : null;
        if (bottleGridTransform != null)
        {
            ConfigureBottleGrid(bottleGridTransform);
            boundReport.Add($"Lưới kệ thuốc '{bottleGridTransform.name}' (2 cột x 2 kệ, ô 264x152 khớp mép kệ gỗ)");
        }

        // 5. Gán 4 Sprite lọ thuốc, rút gọn nhãn (Tên thuốc + Hàm lượng) & tạo/cập nhật HighlightFrame (giữ nguyên Button & onClick)
        Image[] highlightFrames = new Image[bottleButtons.Length];
        TMP_Text[] bottleLabels = new TMP_Text[bottleButtons.Length];
        for (int i = 0; i < bottleButtons.Length; i++)
        {
            Button btn = bottleButtons[i];
            if (btn == null) continue;

            Sprite bottleSprite = i < bottleSprites.Length ? bottleSprites[i] : bottleSprites[0];
            string shortLabel = i < MedicineCabinetUIController.DefaultBottleLabels.Length
                ? MedicineCabinetUIController.DefaultBottleLabels[i]
                : string.Empty;
            Image highlightImg = ConfigureBottleButton(btn, bottleSprite, highlightSprite, shortLabel, out TMP_Text primaryLabel);
            highlightFrames[i] = highlightImg;
            bottleLabels[i] = primaryLabel;
            boundReport.Add($"Lọ '{btn.name}' <- {bottleSprite.name} | nhãn '{shortLabel.Replace("\n", " ")}' + HighlightFrame");
        }

        // 6. Lưu mảng bottleHighlightFrames, bottleLabels, ẩn ClueNote & màu trạng thái kem #EDE4CE vào MedicineCabinetUIController
        Undo.RecordObject(controller, "Bind MedicineCabinet Highlights, Labels & Clue State");
        AssignObjectArrayRef(ctrlSO, "bottleHighlightFrames", highlightFrames);
        AssignObjectArrayRef(ctrlSO, "bottleLabels", bottleLabels);
        SerializedProperty clueCardProp = ctrlSO.FindProperty("clueNoteCard");
        if (clueCardProp != null) clueCardProp.objectReferenceValue = hiddenClueCard;
        SerializedProperty showClueProp = ctrlSO.FindProperty("showClueNote");
        if (showClueProp != null) showClueProp.boolValue = false;
        SerializedProperty normalStatusProp = ctrlSO.FindProperty("normalStatusColor");
        if (normalStatusProp != null)
        {
            normalStatusProp.colorValue = CreamLightTextColor;
        }
        ctrlSO.ApplyModifiedProperties();
        EditorUtility.SetDirty(controller);

        // 7. Chuẩn hóa dòng trạng thái trung lập ("Chọn lọ thuốc cần lấy.", #EDE4CE) và nút ĐÓNG bên dưới tủ
        if (statusText != null)
        {
            ConfigureCreamHeaderText(statusText, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, -34f), new Vector2(820f, 44f), 24f);
            statusText.text = NeutralPromptStatusText;
            EditorUtility.SetDirty(statusText);
            boundReport.Add($"Trạng thái '{statusText.name}': \"{NeutralPromptStatusText}\" (#EDE4CE, Raycast=false)");
        }

        if (closeButton != null)
        {
            ConfigureCloseButton(closeButton);
            boundReport.Add($"Nút Đóng '{closeButton.name}' (240x68 Mobile-friendly, chữ #EDE4CE)");
        }

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(activeScene);

        StringBuilder sb = new StringBuilder(512);
        sb.AppendLine($"[SetupMedicineCabinetMinigameArtUtility] Hoàn tất gắn đồ họa Detention cho MedicineCabinetCanvas trên Scene '{activeScene.name}':");
        sb.AppendLine("- TextureImporter (Sprite Single, alphaIsTransparency=true, mipmap=false, Bilinear, CompressedHQ): 7 Sprite trong Assets/Art/Minigames/MedicineCabinet/.");
        for (int i = 0; i < boundReport.Count; i++)
        {
            sb.AppendLine($"- {boundReport[i]}");
        }
        sb.Append("=> Hãy bấm Ctrl + S để lưu Scene!");
        Debug.Log(sb.ToString());
    }

    // ================= CẤU HÌNH TEXTURE IMPORTER =================

    private static Sprite ConfigureAndLoadSprite(string assetPath, List<string> missingAssets)
    {
        TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (importer == null)
        {
            missingAssets.Add(assetPath);
            return null;
        }

        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.filterMode = FilterMode.Bilinear;
        importer.textureCompression = TextureImporterCompression.CompressedHQ;
        importer.SaveAndReimport();

        Sprite loaded = AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
        if (loaded == null)
        {
            missingAssets.Add(assetPath);
        }
        return loaded;
    }

    // ================= CẤU HÌNH KHUNG TỦ, THẺ GHI CHÚ & 4 LỌ THUỐC =================

    private static void ConfigureMedicineWindow(Transform windowTransform, Sprite panelSprite)
    {
        RectTransform rt = windowTransform as RectTransform;
        if (rt != null)
        {
            Undo.RecordObject(rt, "Resize MedicineWindow to 4:3 Cabinet Aspect");
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = WindowSize;
            rt.anchoredPosition = WindowOffset;
            EditorUtility.SetDirty(rt);
        }

        Image bgImg = windowTransform.GetComponent<Image>();
        if (bgImg != null)
        {
            Undo.RecordObject(bgImg, "Assign UI_MedicineCabinet_Panel Sprite");
            bgImg.sprite = panelSprite;
            bgImg.type = Image.Type.Simple;
            bgImg.color = Color.white;
            bgImg.preserveAspect = true;
            // Tắt Raycast Target trên ảnh khung tủ trang trí để giảm tải EventSystem
            bgImg.raycastTarget = false;
            EditorUtility.SetDirty(bgImg);
        }

        DisableLegacyOutline(windowTransform.gameObject);
    }

    private static GameObject HideClueNoteCardAndText(Transform windowTransform, TMP_Text clueNoteText)
    {
        GameObject cardGO = null;

        // Ẩn ClueNoteCard nếu đã tồn tại trong MedicineWindow (tắt SetActive thay vì xóa nóng để không lỗi tham chiếu nếu còn giữ)
        Transform cardTransform = windowTransform != null ? windowTransform.Find(ClueNoteCardName) : null;
        if (cardTransform != null)
        {
            cardGO = cardTransform.gameObject;
            Undo.RecordObject(cardGO, "Hide ClueNoteCard");
            cardGO.SetActive(false);
            EditorUtility.SetDirty(cardGO);
        }

        // Ẩn ClueNoteText và xóa nội dung gợi ý lộ đáp án
        if (clueNoteText != null)
        {
            Undo.RecordObject(clueNoteText, "Clear ClueNoteText Spoiler");
            clueNoteText.text = string.Empty;
            clueNoteText.raycastTarget = false;
            EditorUtility.SetDirty(clueNoteText);

            Undo.RecordObject(clueNoteText.gameObject, "Hide ClueNoteText");
            clueNoteText.gameObject.SetActive(false);
            EditorUtility.SetDirty(clueNoteText.gameObject);
        }

        return cardGO;
    }

    private static void ConfigureBottleGrid(Transform bottleGridTransform)
    {
        RectTransform rt = bottleGridTransform as RectTransform;
        if (rt != null)
        {
            Undo.RecordObject(rt, "Align BottleGrid Onto Two Wooden Shelves");
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(0f, -284f);
            rt.sizeDelta = BottleGridSize;
            EditorUtility.SetDirty(rt);
        }

        GridLayoutGroup grid = bottleGridTransform.GetComponent<GridLayoutGroup>();
        if (grid != null)
        {
            Undo.RecordObject(grid, "Tune BottleGrid 2x2 Shelf Layout");
            grid.cellSize = BottleCellSize;
            grid.spacing = BottleGridSpacing;
            grid.childAlignment = TextAnchor.LowerCenter; // Neo đáy lọ tựa khớp lên mép kệ gỗ
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 2;
            EditorUtility.SetDirty(grid);
        }
    }

    private static Image ConfigureBottleButton(
        Button button,
        Sprite bottleSprite,
        Sprite highlightSprite,
        string shortBottleLabel,
        out TMP_Text primaryLabel)
    {
        primaryLabel = null;
        Image btnImg = button.image;
        if (btnImg != null)
        {
            Undo.RecordObject(btnImg, $"Assign Bottle Sprite to {button.name}");
            btnImg.sprite = bottleSprite;
            btnImg.type = Image.Type.Simple;
            btnImg.color = Color.white; // Giữ nguyên màu vẽ tay thay vì tô đè màu cứng
            btnImg.preserveAspect = true;
            btnImg.raycastTarget = true; // Chỉ nút tương tác nhận tia chạm
            EditorUtility.SetDirty(btnImg);
        }

        Undo.RecordObject(button, $"Tune Bottle Button Colors {button.name}");
        button.transition = Selectable.Transition.ColorTint;
        ColorBlock cb = button.colors;
        cb.normalColor = Color.white;
        cb.highlightedColor = new Color(1f, 0.97f, 0.90f, 1f);
        cb.pressedColor = new Color(0.86f, 0.82f, 0.76f, 1f);
        cb.selectedColor = Color.white;
        cb.disabledColor = new Color(0.75f, 0.75f, 0.75f, 0.85f);
        button.colors = cb;
        EditorUtility.SetDirty(button);

        DisableLegacyOutline(button.gameObject);

        // Tạo hoặc cập nhật HighlightFrame (UI_MedicineSlot_Highlight) làm con trang trí (tắt mặc định, Raycast=false)
        Transform hlTransform = button.transform.Find(HighlightFrameChildName);
        if (hlTransform == null)
        {
            GameObject hlGO = new GameObject(HighlightFrameChildName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            hlGO.layer = button.gameObject.layer;
            Undo.RegisterCreatedObjectUndo(hlGO, $"Create {HighlightFrameChildName}");
            hlTransform = hlGO.transform;
            hlTransform.SetParent(button.transform, false);
        }

        RectTransform hlRt = hlTransform as RectTransform;
        if (hlRt != null)
        {
            Undo.RecordObject(hlRt, $"Stretch {HighlightFrameChildName}");
            hlRt.anchorMin = Vector2.zero;
            hlRt.anchorMax = Vector2.one;
            hlRt.offsetMin = new Vector2(-6f, -6f);
            hlRt.offsetMax = new Vector2(6f, 6f);
            EditorUtility.SetDirty(hlRt);
        }

        Image hlImg = hlTransform.GetComponent<Image>();
        if (hlImg != null)
        {
            Undo.RecordObject(hlImg, $"Configure {HighlightFrameChildName}");
            hlImg.sprite = highlightSprite;
            hlImg.type = Image.Type.Simple;
            hlImg.color = Color.white;
            hlImg.preserveAspect = true;
            hlImg.raycastTarget = false; // Viền highlight trang trí luôn tắt Raycast Target
            hlImg.enabled = false;
            EditorUtility.SetDirty(hlImg);
        }

        // Rút gọn nhãn lọ chỉ còn Tên thuốc + Hàm lượng (2 dòng gọn trên mép kệ gỗ, màu kem #EDE4CE, tắt Raycast Target)
        TMP_Text[] labels = button.GetComponentsInChildren<TMP_Text>(true);
        for (int i = 0; i < labels.Length; i++)
        {
            TMP_Text lbl = labels[i];
            if (lbl == null) continue;

            if (primaryLabel == null)
            {
                primaryLabel = lbl;
            }

            Undo.RecordObject(lbl, $"Style & Shorten Bottle Label {button.name}");
            if (!string.IsNullOrEmpty(shortBottleLabel))
            {
                lbl.text = shortBottleLabel;
            }
            lbl.color = CreamLightTextColor;
            lbl.fontStyle = FontStyles.Bold;
            lbl.alignment = TextAlignmentOptions.Center;
            lbl.enableAutoSizing = true;
            lbl.fontSizeMin = 12f;
            lbl.fontSizeMax = 15f;
            lbl.lineSpacing = -8f;
            lbl.raycastTarget = false;
            EditorUtility.SetDirty(lbl);

            RectTransform lblRt = lbl.rectTransform;
            if (lblRt != null)
            {
                Undo.RecordObject(lblRt, $"Position Bottle Label {button.name}");
                lblRt.anchorMin = new Vector2(0f, 0f);
                lblRt.anchorMax = new Vector2(1f, 0f);
                lblRt.pivot = new Vector2(0.5f, 1f);
                lblRt.anchoredPosition = new Vector2(0f, 2f);
                lblRt.sizeDelta = new Vector2(0f, 34f);
                EditorUtility.SetDirty(lblRt);
            }
        }

        return hlImg;
    }

    private static void ConfigureCreamHeaderText(
        TMP_Text text,
        Vector2 anchorMin,
        Vector2 anchorMax,
        Vector2 anchoredPos,
        Vector2 sizeDelta,
        float fontSize)
    {
        Undo.RecordObject(text, $"Style Medicine TMP {text.name}");
        text.color = CreamLightTextColor;
        text.fontSize = fontSize;
        text.fontStyle = FontStyles.Bold;
        text.alignment = TextAlignmentOptions.Center;
        text.enableAutoSizing = true;
        text.fontSizeMin = Mathf.Max(16f, fontSize - 10f);
        text.fontSizeMax = fontSize;
        text.raycastTarget = false;
        EditorUtility.SetDirty(text);

        RectTransform rt = text.rectTransform;
        if (rt != null)
        {
            Undo.RecordObject(rt, $"Position Medicine TMP {text.name}");
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = sizeDelta;
            EditorUtility.SetDirty(rt);
        }
    }

    private static void ConfigureCloseButton(Button closeButton)
    {
        RectTransform rt = closeButton.GetComponent<RectTransform>();
        if (rt != null)
        {
            Undo.RecordObject(rt, "Position Medicine CloseButton");
            rt.anchorMin = new Vector2(0.5f, 0f);
            rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(0f, -98f);
            rt.sizeDelta = CloseButtonSize;
            EditorUtility.SetDirty(rt);
        }

        if (closeButton.image != null)
        {
            Undo.RecordObject(closeButton.image, "Style Medicine CloseButton Image");
            closeButton.image.color = Color.white;
            closeButton.image.raycastTarget = true;
            EditorUtility.SetDirty(closeButton.image);
        }

        Undo.RecordObject(closeButton, "Style Medicine CloseButton Colors");
        ColorBlock cb = closeButton.colors;
        cb.normalColor = CloseNormalColor;
        cb.highlightedColor = CloseHighlightColor;
        cb.pressedColor = ClosePressedColor;
        cb.selectedColor = CloseNormalColor;
        closeButton.colors = cb;
        EditorUtility.SetDirty(closeButton);

        DisableLegacyOutline(closeButton.gameObject);

        TMP_Text closeLabel = closeButton.GetComponentInChildren<TMP_Text>(true);
        if (closeLabel != null)
        {
            Undo.RecordObject(closeLabel, "Style Medicine CloseButton Label");
            closeLabel.color = CreamLightTextColor;
            closeLabel.fontSize = 26f;
            closeLabel.fontStyle = FontStyles.Bold;
            closeLabel.raycastTarget = false;
            EditorUtility.SetDirty(closeLabel);
        }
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

    private static MedicineCabinetUIController FindMedicineControllerInScene(Scene activeScene)
    {
        MedicineCabinetUIController[] controllers = UnityEngine.Object.FindObjectsByType<MedicineCabinetUIController>(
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

    private static void AssignObjectArrayRef<T>(SerializedObject so, string propName, T[] values) where T : UnityEngine.Object
    {
        SerializedProperty arrayProp = so.FindProperty(propName);
        if (arrayProp == null || !arrayProp.isArray)
        {
            return;
        }

        arrayProp.ClearArray();
        arrayProp.arraySize = values != null ? values.Length : 0;
        for (int i = 0; i < arrayProp.arraySize; i++)
        {
            arrayProp.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        }
    }
}
#endif
