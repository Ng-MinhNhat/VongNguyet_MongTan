#if UNITY_EDITOR
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Công cụ Unity Editor tinh chỉnh Thanh mục tiêu (CurrentObjectiveBar) &amp; Gợi ý tương tác ([E]) sang phong cách tối giản không khung (Frameless):
/// - Tạo bản sao Material Preset riêng tại Assets/Data/UI/MAT_TMP_FramelessHUD.mat có đổ bóng mềm (UNDERLAY_ON)
///   để tuyệt đối không sửa trực tiếp Material gốc của LiberationSans SDF làm ảnh hưởng hộp thoại/nút khác.
/// - Tắt hoàn toàn nền hộp &amp; viền khung trên cả 2 UI, giữ nguyên CanvasGroup &amp; tắt Raycast Target = false.
/// - Chỉ tăng cỡ chữ CurrentObjectiveBar lên 24 (mở rộng chiều ngang 760px); GIỮ NGUYÊN fontSize gốc của gợi ý tương tác [E]
///   và nhấn nhẹ phím [E] bằng màu vàng hổ phách trầm #D8A858.
/// - Gắn HudEnvironmentTintController và nối đồng bộ vào RoomTransitionManager &amp; AtmospherePostProcessController.
/// Hỗ trợ Undo, FindObjectsInactive.Include và chạy lặp nhiều lần an toàn (Idempotent).
/// </summary>
public static class StyleFramelessHudPromptsUtility
{
    private const string UiDataFolder = "Assets/Data/UI";
    private const string FramelessMaterialPath = "Assets/Data/UI/MAT_TMP_FramelessHUD.mat";

    private static readonly Vector2 FramelessObjectiveBarSize = new Vector2(760f, 46f);
    private const float FramelessObjectiveFontSize = 24f;
    private const string PromptKeyHighlightHex = "D8A858";

    // Màu mặc định trong nhà có điện (kem ngà ấm #EBE2D0) và bóng chữ đen mềm (#000000C8)
    private static readonly Color DefaultIndoorLitTextColor = new Color(235f / 255f, 226f / 255f, 208f / 255f, 1f);
    private static readonly Color SoftUnderlayShadowColor = new Color(0f, 0f, 0f, 200f / 255f); // #000000C8

    [MenuItem("Vong Nguyet/UI/44. Style Frameless Objective & Interaction Prompts", false, 44)]
    public static void StyleFramelessHudPrompts()
    {
        Scene activeScene = EditorSceneManager.GetActiveScene();
        if (!activeScene.IsValid())
        {
            Debug.LogWarning("[StyleFramelessHudPromptsUtility] Không có Scene hợp lệ nào đang mở.");
            return;
        }

        CurrentObjectiveUIController objectiveCtrl = FindComponentInScene<CurrentObjectiveUIController>(activeScene);
        InteractionPromptUI promptCtrl = FindComponentInScene<InteractionPromptUI>(activeScene);

        if (objectiveCtrl == null && promptCtrl == null)
        {
            Debug.LogError(
                $"[StyleFramelessHudPromptsUtility] Không tìm thấy cả CurrentObjectiveUIController lẫn InteractionPromptUI trong Scene '{activeScene.name}'. " +
                "Hãy chạy Menu 42 trước rồi chạy lại Menu 44."
            );
            return;
        }

        TMP_Text hudObjectiveText = objectiveCtrl != null
            ? new SerializedObject(objectiveCtrl).FindProperty("hudObjectiveText")?.objectReferenceValue as TMP_Text
            : null;
        GameObject hudObjectiveRoot = objectiveCtrl != null
            ? new SerializedObject(objectiveCtrl).FindProperty("hudObjectiveRoot")?.objectReferenceValue as GameObject
            : null;

        TMP_Text interactionPromptText = promptCtrl != null
            ? new SerializedObject(promptCtrl).FindProperty("promptText")?.objectReferenceValue as TMP_Text
            : null;
        GameObject interactionPromptRoot = promptCtrl != null
            ? new SerializedObject(promptCtrl).FindProperty("promptRoot")?.objectReferenceValue as GameObject
            : null;

        // 1. Tạo hoặc cập nhật Material Preset đổ bóng mềm riêng (MAT_TMP_FramelessHUD.mat) từ Material font hiện tại
        EnsureFolderExists(UiDataFolder);
        Material baseFontMaterial = ResolveBaseFontMaterial(hudObjectiveText, interactionPromptText);
        if (baseFontMaterial == null)
        {
            Debug.LogError("[StyleFramelessHudPromptsUtility] Không tìm thấy Font Material gốc của TextMeshPro để nhân bản.");
            return;
        }

        StringBuilder report = new StringBuilder(1024);
        report.AppendLine("[StyleFramelessHudPromptsUtility] Tổng kết tối giản không khung (Frameless) & tự đổi màu chữ HUD:");

        Material framelessMat = CreateOrUpdateFramelessMaterial(baseFontMaterial, report);

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Style Frameless Objective & Interaction Prompts");
        int undoGroup = Undo.GetCurrentGroup();

        List<TMP_Text> tintTargets = new List<TMP_Text>(2);

        // 2. Bỏ khung nền, mở rộng 760px, căn ngang hàng tâm dọc nút MENU và tăng cỡ chữ lên 24 cho CurrentObjectiveBar
        if (hudObjectiveRoot != null && hudObjectiveText != null)
        {
            StripFrameVisuals(hudObjectiveRoot, "Strip Frame on CurrentObjectiveBar");

            PauseMenuController pauseCtrl = FindComponentInScene<PauseMenuController>(activeScene);
            Button hudMenuBtn = pauseCtrl != null
                ? new SerializedObject(pauseCtrl).FindProperty("hudPauseButton")?.objectReferenceValue as Button
                : null;
            float alignedY = SetupCurrentObjectiveUIUtility.ComputeAlignedTopBarY(
                hudMenuBtn != null ? hudMenuBtn.transform as RectTransform : null,
                FramelessObjectiveBarSize.y
            );
            Vector2 newAnchoredPos = new Vector2(0f, alignedY);

            RectTransform barRt = hudObjectiveRoot.transform as RectTransform;
            if (barRt != null)
            {
                Undo.RecordObject(barRt, "Align & Resize Frameless CurrentObjectiveBar");
                barRt.anchorMin = new Vector2(0.5f, 1f);
                barRt.anchorMax = new Vector2(0.5f, 1f);
                barRt.pivot = new Vector2(0.5f, 1f);
                barRt.sizeDelta = FramelessObjectiveBarSize;
                barRt.anchoredPosition = newAnchoredPos;
                EditorUtility.SetDirty(barRt);
            }

            Undo.RecordObject(hudObjectiveText, "Style Frameless hudObjectiveText");
            hudObjectiveText.fontSize = FramelessObjectiveFontSize;
            hudObjectiveText.fontSharedMaterial = framelessMat;
            hudObjectiveText.color = DefaultIndoorLitTextColor;
            hudObjectiveText.raycastTarget = false;
            EditorUtility.SetDirty(hudObjectiveText);

            tintTargets.Add(hudObjectiveText);
            report.AppendLine(
                $"- CurrentObjectiveBar ('{hudObjectiveRoot.name}'): Đã tắt Image nền & Outline, anchoredPosition={newAnchoredPos}, " +
                $"size={FramelessObjectiveBarSize}, fontSize={FramelessObjectiveFontSize:0}, Material=MAT_TMP_FramelessHUD, RaycastTarget=false."
            );
        }
        else
        {
            report.AppendLine("- Lưu ý: Chưa tìm thấy CurrentObjectiveBar / hudObjectiveText (hãy chạy Menu 42 trước nếu chưa dựng).");
        }

        // 3. Bỏ khung nền cho Gợi ý tương tác [E] nhưng GIỮ NGUYÊN fontSize gốc + nhấn phím [E] màu #D8A858
        if (interactionPromptRoot != null && interactionPromptText != null)
        {
            StripFrameVisuals(interactionPromptRoot, "Strip Frame on InteractionPrompt");

            float preservedFontSize = interactionPromptText.fontSize;
            Undo.RecordObject(interactionPromptText, "Style Frameless InteractionPrompt Text");
            interactionPromptText.fontSharedMaterial = framelessMat;
            interactionPromptText.color = DefaultIndoorLitTextColor;
            interactionPromptText.raycastTarget = false;
            EditorUtility.SetDirty(interactionPromptText);

            if (promptCtrl != null)
            {
                Undo.RecordObject(promptCtrl, "Set Prompt Key Highlight Hex #D8A858");
                SerializedObject promptSO = new SerializedObject(promptCtrl);
                promptSO.Update();
                SerializedProperty hexProp = promptSO.FindProperty("keyHighlightHex");
                if (hexProp != null)
                {
                    hexProp.stringValue = PromptKeyHighlightHex;
                }
                promptSO.ApplyModifiedProperties();
                EditorUtility.SetDirty(promptCtrl);
            }

            tintTargets.Add(interactionPromptText);
            report.AppendLine(
                $"- InteractionPrompt ('{interactionPromptRoot.name}'): Đã tắt Image nền & Outline, GIỮ NGUYÊN fontSize={preservedFontSize:0.##}, " +
                $"keyHighlightHex=#{PromptKeyHighlightHex}, Material=MAT_TMP_FramelessHUD, RaycastTarget=false."
            );
        }
        else
        {
            report.AppendLine("- Lưu ý: Không tìm thấy InteractionPromptUI / promptText trong Scene.");
        }

        // 4. Gắn/cập nhật HudEnvironmentTintController và nối tham chiếu vào RoomTransitionManager & AtmospherePostProcessController
        GameObject tintHost = objectiveCtrl != null ? objectiveCtrl.gameObject : promptCtrl.gameObject;
        HudEnvironmentTintController tintCtrl = FindComponentInScene<HudEnvironmentTintController>(activeScene);
        if (tintCtrl == null)
        {
            tintCtrl = Undo.AddComponent<HudEnvironmentTintController>(tintHost);
        }

        Undo.RecordObject(tintCtrl, "Wire Frameless HUD Texts to HudEnvironmentTintController");
        SerializedObject tintSO = new SerializedObject(tintCtrl);
        tintSO.Update();

        SerializedProperty targetsProp = tintSO.FindProperty("targetTexts");
        if (targetsProp != null && targetsProp.isArray)
        {
            targetsProp.arraySize = tintTargets.Count;
            for (int i = 0; i < tintTargets.Count; i++)
            {
                targetsProp.GetArrayElementAtIndex(i).objectReferenceValue = tintTargets[i];
            }
        }

        tintSO.ApplyModifiedProperties();
        EditorUtility.SetDirty(tintCtrl);

        bool wiredRtm = WireTintController<RoomTransitionManager>(activeScene, "hudEnvironmentTint", tintCtrl);
        bool wiredPost = WireTintController<AtmospherePostProcessController>(activeScene, "hudEnvironmentTint", tintCtrl);

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(activeScene);

        report.AppendLine(
            $"- HudEnvironmentTintController ('{tintCtrl.name}'): Nối {tintTargets.Count} TMP_Text | " +
            $"RoomTransitionManager={(wiredRtm ? "OK" : "Không tìm thấy")} | " +
            $"AtmospherePostProcessController={(wiredPost ? "OK" : "Không tìm thấy")}."
        );
        report.Append("=> Hãy bấm Ctrl + S để lưu Scene!");
        Debug.Log(report.ToString());
    }

    // ================= 1. TẠO / CẬP NHẬT MATERIAL PRESET ĐỔ BÓNG MỀM =================

    private static Material CreateOrUpdateFramelessMaterial(Material baseFontMaterial, StringBuilder report)
    {
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(FramelessMaterialPath);
        bool createdNew = false;

        if (mat == null)
        {
            mat = new Material(baseFontMaterial);
            AssetDatabase.CreateAsset(mat, FramelessMaterialPath);
            createdNew = true;
        }
        else
        {
            // Đồng bộ lại shader & texture atlas của font gốc nhưng giữ nguyên GUID của Preset
            mat.CopyPropertiesFromMaterial(baseFontMaterial);
        }

        mat.EnableKeyword("UNDERLAY_ON");
        if (mat.HasProperty(ShaderUtilities.ID_UnderlayColor)) mat.SetColor(ShaderUtilities.ID_UnderlayColor, SoftUnderlayShadowColor);
        if (mat.HasProperty(ShaderUtilities.ID_UnderlayDilate)) mat.SetFloat(ShaderUtilities.ID_UnderlayDilate, 0.25f);
        if (mat.HasProperty(ShaderUtilities.ID_UnderlaySoftness)) mat.SetFloat(ShaderUtilities.ID_UnderlaySoftness, 0.35f);
        if (mat.HasProperty(ShaderUtilities.ID_UnderlayOffsetX)) mat.SetFloat(ShaderUtilities.ID_UnderlayOffsetX, 0.4f);
        if (mat.HasProperty(ShaderUtilities.ID_UnderlayOffsetY)) mat.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, -0.4f);

        EditorUtility.SetDirty(mat);
        AssetDatabase.SaveAssets();

        report.AppendLine(
            $"- Material Preset '{FramelessMaterialPath}' ({(createdNew ? "tạo mới" : "cập nhật")} từ '{baseFontMaterial.name}'): " +
            "UNDERLAY_ON, Color=#000000C8, Dilate=0.25, Softness=0.35, Offset=(0.4, -0.4)."
        );
        return mat;
    }

    private static Material ResolveBaseFontMaterial(TMP_Text primaryText, TMP_Text secondaryText)
    {
        if (primaryText != null && primaryText.font != null && primaryText.font.material != null)
        {
            return primaryText.font.material;
        }

        if (secondaryText != null && secondaryText.font != null && secondaryText.font.material != null)
        {
            return secondaryText.font.material;
        }

        return TMP_Settings.defaultFontAsset != null ? TMP_Settings.defaultFontAsset.material : null;
    }

    // ================= 2. GỠ KHUNG NỀN & VIỀN AN TOÀN (GIỮ CANVASGROUP) =================

    private static void StripFrameVisuals(GameObject rootObject, string undoLabel)
    {
        if (rootObject == null) return;

        // Tắt Image nền trên root và các object nền con (nếu có), giữ nguyên CanvasGroup & Layout
        Image[] images = rootObject.GetComponentsInChildren<Image>(true);
        for (int i = 0; i < images.Length; i++)
        {
            Image img = images[i];
            if (img == null) continue;

            Undo.RecordObject(img, undoLabel);
            img.enabled = false;
            img.raycastTarget = false;
            EditorUtility.SetDirty(img);
        }

        Outline[] outlines = rootObject.GetComponentsInChildren<Outline>(true);
        for (int i = 0; i < outlines.Length; i++)
        {
            Outline outline = outlines[i];
            if (outline == null) continue;

            Undo.RecordObject(outline, undoLabel);
            outline.enabled = false;
            EditorUtility.SetDirty(outline);
        }
    }

    // ================= 3. TIỆN ÍCH TRA CỨU SCENE & SERIALIZED =================

    private static bool WireTintController<T>(Scene activeScene, string propertyName, HudEnvironmentTintController tintCtrl) where T : Component
    {
        T[] all = Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] == null || all[i].gameObject.scene != activeScene) continue;

            Undo.RecordObject(all[i], $"Bind HudEnvironmentTintController to {typeof(T).Name}");
            SerializedObject so = new SerializedObject(all[i]);
            so.Update();

            SerializedProperty prop = so.FindProperty(propertyName);
            if (prop != null)
            {
                prop.objectReferenceValue = tintCtrl;
                so.ApplyModifiedProperties();
                EditorUtility.SetDirty(all[i]);
                return true;
            }
        }

        return false;
    }

    private static T FindComponentInScene<T>(Scene activeScene) where T : Component
    {
        T[] all = Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None);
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
