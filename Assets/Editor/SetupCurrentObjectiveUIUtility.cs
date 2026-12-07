#if UNITY_EDITOR
using System;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Công cụ Unity Editor dựng & đấu nối hệ thống hiển thị Mục tiêu hiện tại (Current Objective) bằng uGUI + TextMeshPro:
/// - Tạo/cập nhật CurrentObjectiveBar neo trên-giữa trong HUD Canvas (giữa nút MENU và Túi đồ, Raycast Target = false).
/// - Tạo/cập nhật PauseObjectiveText gọn gàng bên trong PauseWindow của PauseCanvas (không đè lên các nút hiện có).
/// - Áp dụng bảng màu từ Assets/Data/UI/UITheme_Detention.asset và gắn CurrentObjectiveUIController.
/// Hỗ trợ Undo, FindObjectsInactive.Include và chạy lặp lại nhiều lần an toàn không nhân đôi object (Idempotent).
/// </summary>
public static class SetupCurrentObjectiveUIUtility
{
    private const string ThemeAssetPath = "Assets/Data/UI/UITheme_Detention.asset";
    private const string ObjectiveBarName = "CurrentObjectiveBar";
    private const string ObjectiveTextName = "CurrentObjectiveText";
    private const string PauseObjectiveTextName = "PauseObjectiveText";

    private static readonly Vector2 HudBarSize = new Vector2(560f, 38f);
    private const float FallbackHudBarAnchoredY = -36f;
    private const float HudFontSize = 16f;
    private const float PauseObjectiveFontSize = 17f;

    [MenuItem("Vong Nguyet/UI/42. Setup Current Objective UI", false, 42)]
    public static void SetupCurrentObjectiveUI()
    {
        Scene activeScene = EditorSceneManager.GetActiveScene();
        if (!activeScene.IsValid())
        {
            Debug.LogWarning("[SetupCurrentObjectiveUIUtility] Không có Scene hợp lệ nào đang mở.");
            return;
        }

        UIThemeSO theme = AssetDatabase.LoadAssetAtPath<UIThemeSO>(ThemeAssetPath);
        if (theme == null)
        {
            Debug.LogWarning($"[SetupCurrentObjectiveUIUtility] Không tìm thấy '{ThemeAssetPath}'. Sẽ dùng bảng màu Detention mặc định.");
        }

        PauseMenuController pauseController = FindComponentInScene<PauseMenuController>(activeScene);
        if (pauseController == null)
        {
            Debug.LogError(
                $"[SetupCurrentObjectiveUIUtility] Không tìm thấy PauseMenuController (PauseCanvas) trong Scene '{activeScene.name}'. " +
                "Hãy mở SampleScene rồi chạy lại Menu 42."
            );
            return;
        }

        SerializedObject pauseSO = new SerializedObject(pauseController);
        GameObject pausePanelRoot = pauseSO.FindProperty("pausePanelRoot")?.objectReferenceValue as GameObject;
        Button hudPauseButton = pauseSO.FindProperty("hudPauseButton")?.objectReferenceValue as Button;

        // Xác định HUD Canvas gốc chứa nút MENU (ưu tiên Canvas của hudPauseButton -> fallback Canvas của PauseMenuController)
        Canvas hudCanvas = hudPauseButton != null
            ? hudPauseButton.GetComponentInParent<Canvas>(true)
            : pauseController.GetComponentInParent<Canvas>(true);
        if (hudCanvas == null)
        {
            hudCanvas = pauseController.GetComponent<Canvas>();
        }

        if (hudCanvas == null)
        {
            Debug.LogError("[SetupCurrentObjectiveUIUtility] Không xác định được HUD Canvas hợp lệ để đặt CurrentObjectiveBar.");
            return;
        }

        TMP_FontAsset sharedFont = ResolveProjectFont(pauseController.transform);

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Setup Current Objective UI");
        int undoGroup = Undo.GetCurrentGroup();

        // 1. Tính tọa độ Y sao cho tâm dọc CurrentObjectiveBar ngang hàng với tâm dọc nút MENU & Túi đồ
        float alignedBarY = ComputeAlignedTopBarY(hudPauseButton != null ? hudPauseButton.transform as RectTransform : null, HudBarSize.y);
        Vector2 alignedBarPos = new Vector2(0f, alignedBarY);

        // 2. Tạo/cập nhật CurrentObjectiveBar neo trên-giữa trong HUD Canvas (đặt phía dưới PausePanelRoot để Pause che phủ tự nhiên)
        GameObject barGO = BuildOrUpdateHudObjectiveBar(
            hudCanvas.transform,
            pausePanelRoot != null ? pausePanelRoot.transform : null,
            alignedBarPos,
            theme,
            sharedFont,
            out CanvasGroup barCanvasGroup,
            out TMP_Text hudText
        );

        // 2. Tạo/cập nhật PauseObjectiveText gọn gàng bên trong PauseWindow của PauseCanvas
        TMP_Text pauseObjectiveText = BuildOrUpdatePauseObjectiveText(pausePanelRoot, theme, sharedFont);

        // 3. Gắn/cập nhật CurrentObjectiveUIController trên HUD Canvas & nối đủ tham chiếu
        CurrentObjectiveUIController controller = hudCanvas.GetComponent<CurrentObjectiveUIController>();
        if (controller == null)
        {
            controller = Undo.AddComponent<CurrentObjectiveUIController>(hudCanvas.gameObject);
        }

        Undo.RecordObject(controller, "Wire CurrentObjectiveUIController References");
        SerializedObject ctrlSO = new SerializedObject(controller);
        ctrlSO.Update();

        AssignRef(ctrlSO, "hudObjectiveRoot", barGO);
        AssignRef(ctrlSO, "hudObjectiveCanvasGroup", barCanvasGroup);
        AssignRef(ctrlSO, "hudObjectiveText", hudText);
        AssignRef(ctrlSO, "pauseObjectiveText", pauseObjectiveText);

        ctrlSO.ApplyModifiedProperties();
        EditorUtility.SetDirty(controller);
        EditorUtility.SetDirty(hudCanvas.gameObject);

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(activeScene);

        StringBuilder report = new StringBuilder(1024);
        report.AppendLine($"[SetupCurrentObjectiveUIUtility] Hoàn tất dựng Current Objective UI trên Scene '{activeScene.name}':");
        report.AppendLine($"- HUD Bar: '{hudCanvas.name}/{ObjectiveBarName}' (Top-Center, anchoredPosition={alignedBarPos}, size={HudBarSize}, RaycastTarget=false).");
        report.AppendLine($"- Pause Objective: {(pauseObjectiveText != null ? $"Đã đặt '{PauseObjectiveTextName}' bên trong PauseWindow (không đè nút)" : "Không tìm thấy PauseWindow")}.");
        report.AppendLine("- Bảng ánh xạ cờ Chương 1 (Chapter1ObjectiveResolver, kiểm tra từ xa -> đầu game):");
        report.AppendLine("  1. Kich_Hoat_Credit / Hoan_Thanh_Game / Thuc_Tinh_Benh_Vien / Ch1_Branch_* / Main_Bi_Ngat / Vuot_Qua_Ngay_4 -> Ẩn (\"\")");
        report.AppendLine("  2. Bat_Dau_Tim_Thuoc + (Da_Lay_Thuoc_Ha_Sot | Item Ch1_ThuocHaSot) -> \"Mang thuốc hạ sốt về cho Vân Nguyệt\"");
        report.AppendLine("  3. Bat_Dau_Tim_Thuoc + Ch1_FoundMedicineClue -> \"Lấy đúng lọ thuốc hạ sốt trong Tủ thuốc\"");
        report.AppendLine("  4. Bat_Dau_Tim_Thuoc -> \"Tìm manh mối thuốc hạ sốt trong Phòng Y Tế\"");
        report.AppendLine("  5. DaHoanThanhDem1 / Kham_Pha_Biet_Thu -> Khám phá biệt thự (hoặc về phòng nếu đã có đủ Da_Doc_Nhat_Ky_Co_Chu & Da_Xem_Anh_Be_Gai)");
        report.AppendLine("  6. DaSuaCauChi / Da_Noi_Cau_Chi -> \"Quay về phòng ngủ kiểm tra Vân Nguyệt và nghỉ ngơi\"");
        report.AppendLine("  7. Ch1_EscortedVanNguyet -> \"Kiểm tra và sửa hộp cầu chì để khôi phục điện\"");
        report.AppendLine("  8. Ch1_EscortingVanNguyet / Nhan_Chia_Khoa_Kho / Da_Den_Homestay -> \"Đưa Vân Nguyệt về phòng nghỉ\"");
        report.AppendLine("  9. Mặc định đầu game -> \"Trò chuyện cùng Vân Nguyệt và tìm chỗ trú mưa\"");
        report.Append("=> Hãy bấm Ctrl + S để lưu Scene!");
        Debug.Log(report.ToString());
    }

    // ================= 1. DỰNG THANH HUD CURRENTOBJECTIVEBAR =================

    private static GameObject BuildOrUpdateHudObjectiveBar(
        Transform hudCanvasTransform,
        Transform pausePanelRootTransform,
        Vector2 anchoredPos,
        UIThemeSO theme,
        TMP_FontAsset font,
        out CanvasGroup canvasGroup,
        out TMP_Text objectiveText)
    {
        Transform barTr = hudCanvasTransform.Find(ObjectiveBarName);
        if (barTr == null)
        {
            GameObject created = new GameObject(ObjectiveBarName, typeof(RectTransform));
            Undo.RegisterCreatedObjectUndo(created, $"Create {ObjectiveBarName}");
            barTr = created.transform;
            barTr.SetParent(hudCanvasTransform, false);
        }

        // Đặt sibling trước PausePanelRoot để khi mở bảng TẠM DỪNG, lớp dimmer tự che phủ sạch thanh HUD
        if (pausePanelRootTransform != null && pausePanelRootTransform.parent == hudCanvasTransform)
        {
            int pauseIdx = pausePanelRootTransform.GetSiblingIndex();
            if (barTr.GetSiblingIndex() > pauseIdx)
            {
                barTr.SetSiblingIndex(pauseIdx);
            }
        }

        RectTransform barRt = barTr as RectTransform;
        Undo.RecordObject(barRt, $"Configure {ObjectiveBarName} RectTransform");
        barRt.anchorMin = new Vector2(0.5f, 1f);
        barRt.anchorMax = new Vector2(0.5f, 1f);
        barRt.pivot = new Vector2(0.5f, 1f);
        barRt.anchoredPosition = anchoredPos;
        barRt.sizeDelta = HudBarSize;
        barRt.localScale = Vector3.one;
        EditorUtility.SetDirty(barRt);

        Color bgColor = theme != null
            ? new Color(theme.panelBgColor.r, theme.panelBgColor.g, theme.panelBgColor.b, 0.80f)
            : new Color(0.0784f, 0.0706f, 0.0627f, 0.80f);
        Color borderColor = theme != null ? theme.borderColor : new Color(0.431f, 0.353f, 0.259f, 0.85f);
        Color textColor = theme != null ? theme.textPrimaryColor : new Color(0.918f, 0.878f, 0.800f, 1f);

        Image bgImg = GetOrAddComponentWithUndo<Image>(barTr.gameObject);
        Undo.RecordObject(bgImg, $"Style {ObjectiveBarName} Background");
        bgImg.color = bgColor;
        bgImg.raycastTarget = false; // Tắt Raycast Target để tuyệt đối không cản click chuột vào màn chơi
        EditorUtility.SetDirty(bgImg);

        Outline outline = GetOrAddComponentWithUndo<Outline>(barTr.gameObject);
        Undo.RecordObject(outline, $"Style {ObjectiveBarName} Outline");
        outline.effectColor = new Color(borderColor.r, borderColor.g, borderColor.b, 0.65f);
        outline.effectDistance = new Vector2(1f, -1f);
        EditorUtility.SetDirty(outline);

        canvasGroup = GetOrAddComponentWithUndo<CanvasGroup>(barTr.gameObject);
        Undo.RecordObject(canvasGroup, $"Configure {ObjectiveBarName} CanvasGroup");
        canvasGroup.alpha = 1f;
        canvasGroup.interactable = false;
        canvasGroup.blocksRaycasts = false;
        EditorUtility.SetDirty(canvasGroup);

        // Chữ mục tiêu căn giữa bên trong thanh HUD
        Transform textTr = barTr.Find(ObjectiveTextName);
        if (textTr == null)
        {
            GameObject textGO = new GameObject(ObjectiveTextName, typeof(RectTransform));
            Undo.RegisterCreatedObjectUndo(textGO, $"Create {ObjectiveTextName}");
            textTr = textGO.transform;
            textTr.SetParent(barTr, false);
        }

        RectTransform textRt = textTr as RectTransform;
        Undo.RecordObject(textRt, $"Configure {ObjectiveTextName} RectTransform");
        textRt.anchorMin = Vector2.zero;
        textRt.anchorMax = Vector2.one;
        textRt.offsetMin = new Vector2(14f, 2f);
        textRt.offsetMax = new Vector2(-14f, -2f);
        textRt.localScale = Vector3.one;
        EditorUtility.SetDirty(textRt);

        TextMeshProUGUI tmp = GetOrAddComponentWithUndo<TextMeshProUGUI>(textTr.gameObject);
        Undo.RecordObject(tmp, $"Style {ObjectiveTextName} TMP");
        if (font != null) tmp.font = font;
        tmp.text = "Trò chuyện cùng Vân Nguyệt và tìm chỗ trú mưa";
        tmp.fontSize = HudFontSize;
        tmp.fontStyle = FontStyles.Normal;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = textColor;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.overflowMode = TextOverflowModes.Ellipsis;
        tmp.raycastTarget = false;
        EditorUtility.SetDirty(tmp);

        objectiveText = tmp;
        return barTr.gameObject;
    }

    // ================= 2. DỰNG DÒNG MỤC TIÊU TRONG PAUSECANVAS =================

    private static TMP_Text BuildOrUpdatePauseObjectiveText(GameObject pausePanelRoot, UIThemeSO theme, TMP_FontAsset font)
    {
        if (pausePanelRoot == null)
        {
            return null;
        }

        Transform pauseWindowTr = pausePanelRoot.transform.Find("PauseWindow");
        if (pauseWindowTr == null)
        {
            return null;
        }

        // Mở nhẹ chiều cao PauseWindow (nếu < 612px) để chứa thêm dòng Mục tiêu mà không ép chật 4 nút bấm
        RectTransform winRt = pauseWindowTr as RectTransform;
        if (winRt != null && winRt.sizeDelta.y < 612f)
        {
            Undo.RecordObject(winRt, "Expand PauseWindow Height For Objective Line");
            winRt.sizeDelta = new Vector2(winRt.sizeDelta.x, 616f);
            EditorUtility.SetDirty(winRt);
        }

        Transform objTr = pauseWindowTr.Find(PauseObjectiveTextName);
        if (objTr == null)
        {
            GameObject created = new GameObject(PauseObjectiveTextName, typeof(RectTransform));
            Undo.RegisterCreatedObjectUndo(created, $"Create {PauseObjectiveTextName}");
            objTr = created.transform;
            objTr.SetParent(pauseWindowTr, false);
        }

        // Đặt ngay dưới TitleText trong VerticalLayoutGroup của PauseWindow
        Transform titleTr = pauseWindowTr.Find("TitleText");
        int desiredSiblingIndex = titleTr != null ? titleTr.GetSiblingIndex() + 1 : 0;
        if (objTr.GetSiblingIndex() != desiredSiblingIndex)
        {
            objTr.SetSiblingIndex(desiredSiblingIndex);
        }

        LayoutElement layoutElem = GetOrAddComponentWithUndo<LayoutElement>(objTr.gameObject);
        Undo.RecordObject(layoutElem, $"Configure {PauseObjectiveTextName} LayoutElement");
        layoutElem.minHeight = 36f;
        layoutElem.preferredHeight = 42f;
        layoutElem.flexibleHeight = 0f;
        EditorUtility.SetDirty(layoutElem);

        Color pauseTextColor = theme != null ? theme.textMutedColor : new Color(0.659f, 0.624f, 0.561f, 1f);

        TextMeshProUGUI tmp = GetOrAddComponentWithUndo<TextMeshProUGUI>(objTr.gameObject);
        Undo.RecordObject(tmp, $"Style {PauseObjectiveTextName} TMP");
        if (font != null) tmp.font = font;
        tmp.text = "Mục tiêu: Trò chuyện cùng Vân Nguyệt và tìm chỗ trú mưa";
        tmp.fontSize = PauseObjectiveFontSize;
        tmp.fontStyle = FontStyles.Italic;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = pauseTextColor;
        tmp.textWrappingMode = TextWrappingModes.Normal;
        tmp.overflowMode = TextOverflowModes.Ellipsis;
        tmp.raycastTarget = false;
        EditorUtility.SetDirty(tmp);

        return tmp;
    }

    // ================= TIỆN ÍCH NỘI BỘ =================

    /// <summary>
    /// Tính anchoredPosition.y (với pivot top-center) để tâm dọc CurrentObjectiveBar ngang hàng với tâm dọc nút MENU.
    /// </summary>
    internal static float ComputeAlignedTopBarY(RectTransform menuButtonRt, float barHeight)
    {
        if (menuButtonRt == null || menuButtonRt.anchorMin.y < 0.99f || menuButtonRt.anchorMax.y < 0.99f)
        {
            return FallbackHudBarAnchoredY;
        }

        float menuHeight = menuButtonRt.sizeDelta.y > 1f ? menuButtonRt.sizeDelta.y : menuButtonRt.rect.height;
        float menuCenterYFromTop = menuButtonRt.anchoredPosition.y - (menuButtonRt.pivot.y - 0.5f) * menuHeight;
        float alignedY = menuCenterYFromTop + 0.5f * barHeight;
        return Mathf.Clamp(alignedY, -72f, -20f);
    }

    private static TMP_FontAsset ResolveProjectFont(Transform referenceRoot)
    {
        if (referenceRoot != null)
        {
            TMP_Text existing = referenceRoot.GetComponentInChildren<TMP_Text>(true);
            if (existing != null && existing.font != null)
            {
                return existing.font;
            }
        }

        return TMP_Settings.defaultFontAsset;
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

    private static T GetOrAddComponentWithUndo<T>(GameObject target) where T : Component
    {
        T existing = target.GetComponent<T>();
        return existing != null ? existing : Undo.AddComponent<T>(target);
    }

    private static void AssignRef(SerializedObject so, string propName, UnityEngine.Object value)
    {
        SerializedProperty prop = so.FindProperty(propName);
        if (prop != null)
        {
            prop.objectReferenceValue = value;
        }
    }
}
#endif
