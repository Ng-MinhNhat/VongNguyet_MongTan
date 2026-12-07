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
/// Công cụ Unity Editor cấu hình TextureImporter & gắn đồ họa phong cách Detention cho Mini-game Hộp cầu chì (FuseBoxCanvas):
/// 1) Cấu hình Sprite (Single), alphaIsTransparency=true, mipmapEnabled=false, FilterMode.Bilinear, CompressedHQ
///    cho bộ Sprite trong Assets/Art/Minigames/FuseBox/ (UI_FuseBox_Panel, UI_Breaker_On, UI_Breaker_Off).
/// 2) Gắn UI_FuseBox_Panel vào nền chính FuseBoxWindow (preserveAspect = true) không méo trên PC 16:9 & Mobile.
/// 3) Gắn UI_Breaker_On / UI_Breaker_Off và switchBodyImages vào FuseBoxUIController (giữ nguyên toàn bộ Button & logic giải đố).
/// 4) Chuẩn hóa chữ TMP tông giấy cũ #E8DFC8, tắt Raycast Target trên chữ/ảnh trang trí và đảm bảo vùng chạm Mobile rộng rãi.
/// </summary>
public static class SetupFuseBoxMinigameArtUtility
{
    private const string PanelAssetPath = "Assets/Art/Minigames/FuseBox/UI_FuseBox_Panel.png";
    private const string BreakerOnAssetPath = "Assets/Art/Minigames/FuseBox/UI_Breaker_On.png";
    private const string BreakerOffAssetPath = "Assets/Art/Minigames/FuseBox/UI_Breaker_Off.png";

    private const string FuseBoxWindowName = "FuseBoxWindow";
    private const string SwitchRowName = "SwitchRow";

    // Bảng màu vintage Detention: chữ tông giấy cũ #E8DFC8, nút Đóng sắt tối #2A2520
    private static readonly Color VintagePaperTextColor = new Color(0.9098039f, 0.8745098f, 0.78431374f, 1f); // #E8DFC8
    private static readonly Color VintageHintTextColor = new Color(0.84f, 0.79f, 0.67f, 0.95f);
    private static readonly Color VintageCloseNormalColor = new Color(0.22f, 0.19f, 0.16f, 0.96f);
    private static readonly Color VintageCloseHighlightColor = new Color(0.32f, 0.27f, 0.22f, 1f);
    private static readonly Color VintageClosePressedColor = new Color(0.15f, 0.13f, 0.11f, 1f);
    private static readonly Color VintageBackdropColor = new Color(0.03f, 0.03f, 0.04f, 0.82f);

    // Kích thước khung 4:3 khớp 1:1 với UI_FuseBox_Panel (1280x960) và khay lõm giữa chứa 4 cầu dao
    private static readonly Vector2 WindowSize = new Vector2(920f, 690f);
    private static readonly Vector2 WindowOffset = new Vector2(0f, 12f);
    private static readonly Vector2 SwitchRowSize = new Vector2(416f, 214f);
    private static readonly Vector2 SwitchRowOffset = new Vector2(0f, 2f);
    private static readonly Vector2 CloseButtonSize = new Vector2(240f, 68f);

    [MenuItem("Vong Nguyet/Art/27. Setup FuseBox Minigame UI Art", false, 27)]
    public static void SetupFuseBoxMinigameArt()
    {
        // Đảm bảo AssetDatabase nhận diện các PNG mới tạo trước khi cấu hình TextureImporter
        AssetDatabase.Refresh();

        Sprite panelSprite = ConfigureAndLoadSprite(PanelAssetPath);
        Sprite breakerOnSprite = ConfigureAndLoadSprite(BreakerOnAssetPath);
        Sprite breakerOffSprite = ConfigureAndLoadSprite(BreakerOffAssetPath);

        if (panelSprite == null || breakerOnSprite == null || breakerOffSprite == null)
        {
            Debug.LogError(
                "[SetupFuseBoxMinigameArtUtility] Thiếu Sprite nguồn trong Assets/Art/Minigames/FuseBox/. " +
                $"Panel={(panelSprite != null)}, BreakerOn={(breakerOnSprite != null)}, BreakerOff={(breakerOffSprite != null)}."
            );
            return;
        }

        Scene activeScene = EditorSceneManager.GetActiveScene();
        if (!activeScene.IsValid())
        {
            Debug.LogWarning("[SetupFuseBoxMinigameArtUtility] Không có Scene hợp lệ nào đang mở.");
            return;
        }

        // Tìm FuseBoxUIController kể cả khi panel đang tắt (FindObjectsInactive.Include)
        FuseBoxUIController controller = FindFuseBoxControllerInScene(activeScene);
        if (controller == null)
        {
            Debug.LogWarning(
                $"[SetupFuseBoxMinigameArtUtility] Không tìm thấy FuseBoxUIController trong Scene '{activeScene.name}'. " +
                "Hãy mở SampleScene rồi chạy lại menu này."
            );
            return;
        }

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Setup FuseBox Minigame UI Art");
        int undoGroup = Undo.GetCurrentGroup();

        List<string> boundReport = new List<string>();
        SerializedObject ctrlSO = new SerializedObject(controller);
        ctrlSO.Update();

        GameObject panelRoot = ctrlSO.FindProperty("panelRoot")?.objectReferenceValue as GameObject;
        TMP_Text titleText = ctrlSO.FindProperty("titleText")?.objectReferenceValue as TMP_Text;
        TMP_Text hintText = ctrlSO.FindProperty("hintText")?.objectReferenceValue as TMP_Text;
        TMP_Text statusText = ctrlSO.FindProperty("statusText")?.objectReferenceValue as TMP_Text;
        Button closeButton = ctrlSO.FindProperty("closeButton")?.objectReferenceValue as Button;
        Button backdropButton = ctrlSO.FindProperty("backdropCloseButton")?.objectReferenceValue as Button;

        // 1. Gắn Sprite nền hộp cầu chì vào FuseBoxWindow (preserveAspect = true, căn chuẩn 4:3)
        Transform windowTransform = FindFuseBoxWindow(controller, panelRoot);
        if (windowTransform != null)
        {
            ConfigureWindowBackground(windowTransform, panelSprite);
            boundReport.Add($"Nền chính '{windowTransform.name}' <- UI_FuseBox_Panel (920x690, preserveAspect=true)");
        }

        // Chỉnh nền mờ phía sau tối dịu hơn để làm nổi bật hộp cầu chì vintage
        if (backdropButton != null && backdropButton.image != null)
        {
            Undo.RecordObject(backdropButton.image, "Style FuseBox Backdrop");
            backdropButton.image.color = VintageBackdropColor;
            backdropButton.image.raycastTarget = true;
            EditorUtility.SetDirty(backdropButton.image);
        }

        // 2. Căn khay SwitchRow lọt gọn vào ô lõm trung tâm của UI_FuseBox_Panel
        Transform switchRowTransform = windowTransform != null ? windowTransform.Find(SwitchRowName) : null;
        if (switchRowTransform != null)
        {
            ConfigureSwitchRowLayout(switchRowTransform);
            boundReport.Add($"Khay cần gạt '{switchRowTransform.name}' (416x214, đặt gọn trong ô lõm trung tâm)");
        }

        // 3. Gán UI_Breaker_On / UI_Breaker_Off vào FuseBoxUIController và cập nhật 4 nút cầu dao (giữ nguyên onClick)
        Button[] switchButtons = ReadArrayProperty<Button>(ctrlSO.FindProperty("switchButtons"));
        Image[] switchIndicators = ReadArrayProperty<Image>(ctrlSO.FindProperty("switchIndicators"));
        TMP_Text[] switchLabels = ReadArrayProperty<TMP_Text>(ctrlSO.FindProperty("switchLabels"));
        Image[] switchBodyImages = new Image[switchButtons.Length];

        for (int i = 0; i < switchButtons.Length; i++)
        {
            Button btn = switchButtons[i];
            if (btn == null) continue;

            Image bodyImg = btn.image;
            switchBodyImages[i] = bodyImg;

            if (bodyImg != null)
            {
                Undo.RecordObject(bodyImg, $"Assign Breaker Sprite to {btn.name}");
                bodyImg.sprite = breakerOffSprite;
                bodyImg.type = Image.Type.Simple;
                bodyImg.color = Color.white;
                bodyImg.preserveAspect = true;
                bodyImg.raycastTarget = true; // Giữ vùng chạm rộng trên thân cầu dao cho PC & Mobile
                EditorUtility.SetDirty(bodyImg);
            }

            // Dùng ColorTint nhẹ nhàng khi di chuột / nhấn để không làm tối ảnh cầu dao vẽ tay
            Undo.RecordObject(btn, $"Configure Breaker Button Transition {btn.name}");
            ColorBlock cb = btn.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(1f, 0.97f, 0.90f, 1f);
            cb.pressedColor = new Color(0.84f, 0.80f, 0.74f, 1f);
            cb.selectedColor = Color.white;
            cb.disabledColor = new Color(0.75f, 0.75f, 0.75f, 0.92f);
            btn.colors = cb;
            EditorUtility.SetDirty(btn);

            // Ẩn ô đèn hình chữ nhật phẳng cũ & tắt Raycast Target (Sprite cầu dao đã vẽ sẵn đèn báo)
            if (i < switchIndicators.Length && switchIndicators[i] != null)
            {
                Image ind = switchIndicators[i];
                Undo.RecordObject(ind, $"Disable Legacy Flat Indicator {btn.name}");
                ind.enabled = false;
                ind.raycastTarget = false;
                EditorUtility.SetDirty(ind);
            }

            // Đặt nhãn "I / BẬT" gọn ngay dưới chân mỗi cầu dao trên dải bakelite tối, màu giấy cũ #E8DFC8
            if (i < switchLabels.Length && switchLabels[i] != null)
            {
                ConfigureSwitchLabel(switchLabels[i]);
            }

            boundReport.Add($"Cầu dao '{btn.name}' <- UI_Breaker_On / UI_Breaker_Off (preserveAspect=true, Raycast=true)");
        }

        // Ghi tham chiếu Sprite & switchBodyImages & màu giấy cũ vào FuseBoxUIController qua SerializedObject
        Undo.RecordObject(controller, "Bind FuseBox Sprites to FuseBoxUIController");
        AssignObjectRef(ctrlSO, "breakerOnSprite", breakerOnSprite);
        AssignObjectRef(ctrlSO, "breakerOffSprite", breakerOffSprite);
        AssignObjectArrayRef(ctrlSO, "switchBodyImages", switchBodyImages);

        SerializedProperty normalStatusColorProp = ctrlSO.FindProperty("normalStatusColor");
        if (normalStatusColorProp != null)
        {
            normalStatusColorProp.colorValue = VintagePaperTextColor;
        }

        ctrlSO.ApplyModifiedProperties();
        EditorUtility.SetDirty(controller);

        // 4. Chuẩn hóa tiêu đề, gợi ý, dòng trạng thái và nút Đóng tông giấy cũ #E8DFC8
        if (titleText != null)
        {
            ConfigureVintageText(titleText, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, 44f), new Vector2(760f, 52f), 38f, VintagePaperTextColor);
            boundReport.Add($"Tiêu đề '{titleText.name}' (#E8DFC8, Raycast=false)");
        }

        if (hintText != null)
        {
            ConfigureVintageText(hintText, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -183f), new Vector2(460f, 40f), 19f, VintageHintTextColor);
            boundReport.Add($"Dòng gợi ý '{hintText.name}' (#E8DFC8 dịu, Raycast=false)");
        }

        if (statusText != null)
        {
            ConfigureVintageText(statusText, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, -34f), new Vector2(820f, 44f), 24f, VintagePaperTextColor);
            boundReport.Add($"Trạng thái '{statusText.name}' (#E8DFC8, Raycast=false)");
        }

        if (closeButton != null)
        {
            ConfigureCloseButton(closeButton);
            boundReport.Add($"Nút Đóng '{closeButton.name}' (240x68 Mobile-friendly, chữ #E8DFC8)");
        }

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(activeScene);

        StringBuilder sb = new StringBuilder(512);
        sb.AppendLine($"[SetupFuseBoxMinigameArtUtility] Hoàn tất gắn đồ họa Detention cho FuseBoxCanvas trên Scene '{activeScene.name}':");
        sb.AppendLine("- TextureImporter (Sprite Single, alphaIsTransparency=true, mipmap=false, Bilinear, CompressedHQ): UI_FuseBox_Panel, UI_Breaker_On, UI_Breaker_Off.");
        for (int i = 0; i < boundReport.Count; i++)
        {
            sb.AppendLine($"- {boundReport[i]}");
        }
        sb.Append("=> Hãy bấm Ctrl + S để lưu Scene!");
        Debug.Log(sb.ToString());
    }

    // ================= CẤU HÌNH TEXTURE IMPORTER =================

    private static Sprite ConfigureAndLoadSprite(string assetPath)
    {
        TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (importer == null)
        {
            Debug.LogWarning($"[SetupFuseBoxMinigameArtUtility] Không tìm thấy TextureImporter tại '{assetPath}'.");
            return null;
        }

        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.filterMode = FilterMode.Bilinear;
        importer.textureCompression = TextureImporterCompression.CompressedHQ;
        importer.SaveAndReimport();

        return AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
    }

    // ================= CẤU HÌNH BỐ CỤC & THẨM MỸ uGUI + TMP =================

    private static void ConfigureWindowBackground(Transform windowTransform, Sprite panelSprite)
    {
        RectTransform rt = windowTransform as RectTransform;
        if (rt != null)
        {
            Undo.RecordObject(rt, "Resize FuseBoxWindow to 4:3 Panel Aspect");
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
            Undo.RecordObject(bgImg, "Assign UI_FuseBox_Panel Sprite");
            bgImg.sprite = panelSprite;
            bgImg.type = Image.Type.Simple;
            bgImg.color = Color.white;
            bgImg.preserveAspect = true;
            // Giữ raycastTarget = true trên khung vỏ chính để bấm vào khoảng trống trong hộp không xuyên xuống BackdropCloseButton
            bgImg.raycastTarget = true;
            EditorUtility.SetDirty(bgImg);
        }
    }

    private static void ConfigureSwitchRowLayout(Transform switchRowTransform)
    {
        RectTransform rt = switchRowTransform as RectTransform;
        if (rt != null)
        {
            Undo.RecordObject(rt, "Align SwitchRow Inside FuseBox Recessed Cavity");
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = SwitchRowSize;
            rt.anchoredPosition = SwitchRowOffset;
            EditorUtility.SetDirty(rt);
        }

        HorizontalLayoutGroup layout = switchRowTransform.GetComponent<HorizontalLayoutGroup>();
        if (layout != null)
        {
            Undo.RecordObject(layout, "Tune SwitchRow HorizontalLayoutGroup");
            layout.spacing = 10f;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = true;
            EditorUtility.SetDirty(layout);
        }
    }

    private static void ConfigureSwitchLabel(TMP_Text label)
    {
        Undo.RecordObject(label, $"Style Switch Label {label.name}");
        label.color = VintagePaperTextColor;
        label.fontSize = 19f;
        label.fontStyle = FontStyles.Bold;
        label.alignment = TextAlignmentOptions.Center;
        label.raycastTarget = false; // Tắt Raycast Target trên chữ để tối ưu EventSystem
        EditorUtility.SetDirty(label);

        RectTransform rt = label.rectTransform;
        if (rt != null)
        {
            Undo.RecordObject(rt, $"Position Switch Label Below Breaker {label.name}");
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(0f, -30f);
            rt.sizeDelta = new Vector2(8f, 52f);
            EditorUtility.SetDirty(rt);
        }
    }

    private static void ConfigureVintageText(
        TMP_Text text,
        Vector2 anchorMin,
        Vector2 anchorMax,
        Vector2 anchoredPos,
        Vector2 sizeDelta,
        float fontSize,
        Color color)
    {
        Undo.RecordObject(text, $"Style Vintage TMP {text.name}");
        text.color = color;
        text.fontSize = fontSize;
        text.alignment = TextAlignmentOptions.Center;
        text.raycastTarget = false; // Chữ không tương tác -> luôn tắt Raycast Target
        EditorUtility.SetDirty(text);

        RectTransform rt = text.rectTransform;
        if (rt != null)
        {
            Undo.RecordObject(rt, $"Position Vintage TMP {text.name}");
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
            Undo.RecordObject(rt, "Position FuseBox CloseButton");
            rt.anchorMin = new Vector2(0.5f, 0f);
            rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(0f, -98f);
            rt.sizeDelta = CloseButtonSize;
            EditorUtility.SetDirty(rt);
        }

        if (closeButton.image != null)
        {
            Undo.RecordObject(closeButton.image, "Style FuseBox CloseButton Image");
            // Đặt Image.color = Color.white để ColorBlock của Button điều khiển trọn vẹn màu thường / hover / nhấn
            closeButton.image.color = Color.white;
            closeButton.image.raycastTarget = true;
            EditorUtility.SetDirty(closeButton.image);
        }

        Undo.RecordObject(closeButton, "Style FuseBox CloseButton Colors");
        ColorBlock cb = closeButton.colors;
        cb.normalColor = VintageCloseNormalColor;
        cb.highlightedColor = VintageCloseHighlightColor;
        cb.pressedColor = VintageClosePressedColor;
        cb.selectedColor = VintageCloseNormalColor;
        closeButton.colors = cb;
        EditorUtility.SetDirty(closeButton);

        TMP_Text closeLabel = closeButton.GetComponentInChildren<TMP_Text>(true);
        if (closeLabel != null)
        {
            Undo.RecordObject(closeLabel, "Style FuseBox CloseButton Label");
            closeLabel.color = VintagePaperTextColor;
            closeLabel.fontSize = 26f;
            closeLabel.fontStyle = FontStyles.Bold;
            closeLabel.raycastTarget = false;
            EditorUtility.SetDirty(closeLabel);
        }
    }

    // ================= HÀM TÌM KIẾM & TIỆN ÍCH SERIALIZED =================

    private static FuseBoxUIController FindFuseBoxControllerInScene(Scene activeScene)
    {
        FuseBoxUIController[] controllers = UnityEngine.Object.FindObjectsByType<FuseBoxUIController>(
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

    private static Transform FindFuseBoxWindow(FuseBoxUIController controller, GameObject panelRoot)
    {
        if (panelRoot != null)
        {
            Transform direct = panelRoot.transform.Find(FuseBoxWindowName);
            if (direct != null) return direct;
        }

        Transform[] all = controller.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] != null && string.Equals(all[i].name, FuseBoxWindowName, StringComparison.OrdinalIgnoreCase))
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

    private static void AssignObjectRef(SerializedObject so, string propName, UnityEngine.Object value)
    {
        SerializedProperty prop = so.FindProperty(propName);
        if (prop != null)
        {
            prop.objectReferenceValue = value;
        }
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
