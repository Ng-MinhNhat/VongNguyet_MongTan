#if UNITY_EDITOR
using System;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Công cụ Unity Editor gắn prop sprite tông trầm hòa nền cho:
/// 1) Hộp đèn soi phim (Interact_HopDenSoiPhim) tại Room_PhongYTe + lớp Glow dịu nhẹ (TEX_SoftDustDot.png).
/// 2) Pin đại (Pickup_Ch1_PinRadio), Ăng-ten đồng (Pickup_Ch1_AngTenRadio) và Radio cũ (Interact_RadioCu):
///    - Cấu hình TextureImporter Sprite (2D and UI) + PPU chuẩn tỷ lệ nhân vật.
///    - Hiện sẵn từ đầu game (keepVisibleWhenLocked = true), khóa nhặt trước Ngày 5 kèm câu thoại mô tả ngắn.
///    - Chỉnh Color Tint tối hòa nền từng phòng + thêm bóng đổ elip (Shadow) bám sàn.
/// </summary>
public static class SetupVisualPropsEditor
{
    private const string LightboxSpritePath = "Assets/Art/Props/Prop_HopDenSoiPhim.png";
    private const string PinSpritePath = "Assets/Art/Props/Prop_PinRadio.png";
    private const string AntennaSpritePath = "Assets/Art/Props/Prop_AngTenRadio.png";
    private const string RadioSpritePath = "Assets/Art/Props/Prop_RadioCu.png";

    private const string GlowTexturePath = "Assets/Art/VFX/TEX_SoftDustDot.png";
    private const string ShadowTexturePath = "Assets/Art/Characters/MainCharacter/MainChar_Shadow.png";

    private const string PinLockedMsg = "Mấy cục pin đại cũ vứt trong góc kho, hiện tại chưa cần dùng tới.";
    private const string AntennaLockedMsg = "Một đoạn ăng-ten đồng cũ gác trên kệ, giờ chưa biết dùng làm gì.";

    // Tông màu trầm hòa nền từng phòng (không để trắng sáng #FFFFFF)
    private static readonly Color LightboxTint = new Color(0.84f, 0.89f, 0.90f, 1f);
    private static readonly Color LightboxGlowColor = new Color(0.68f, 0.90f, 0.96f, 0.30f);
    private static readonly Color PinRoomTint = new Color(0.66f, 0.63f, 0.58f, 1f);
    private static readonly Color AntennaRoomTint = new Color(0.72f, 0.66f, 0.60f, 1f);
    private static readonly Color RadioHallTint = new Color(0.74f, 0.70f, 0.65f, 1f);
    private static readonly Color ShadowColor = new Color(0f, 0f, 0f, 0.45f);

    // Chuẩn Sorting Layer của dự án (TagManager: Default < Background < Interactables < Characters):
    // Shadow / Glow (Order 4) < Prop chính (Order 5, đồng bộ FixInteractablesSortingUtility & Interact_TuThuoc) < MainCharacter (Characters, Order 10)
    private const string InteractablesSortingLayer = "Interactables";
    private const int ShadowOrGlowSortingOrder = 4;
    private const int PropSortingOrder = 5;

    [MenuItem("Tools/Vọng Nguyệt/Setup Visual Props (Lightbox & Day 5)")]
    public static void SetupVisualProps()
    {
        Scene activeScene = EditorSceneManager.GetActiveScene();
        if (!activeScene.IsValid())
        {
            Debug.LogWarning("[SetupVisualPropsEditor] Không có Scene hợp lệ nào đang mở.");
            return;
        }

        // 1. Cấu hình Sprite (2D and UI) & PPU chuẩn cho 4 file prop trong Assets/Art/Props/
        AssetDatabase.Refresh();
        Sprite lightboxSprite = ConfigureAndLoadSprite(LightboxSpritePath, pixelsPerUnit: 180f);
        Sprite pinSprite = ConfigureAndLoadSprite(PinSpritePath, pixelsPerUnit: 220f);
        Sprite antennaSprite = ConfigureAndLoadSprite(AntennaSpritePath, pixelsPerUnit: 240f);
        Sprite radioSprite = ConfigureAndLoadSprite(RadioSpritePath, pixelsPerUnit: 220f);

        Sprite glowSprite = ConfigureAndLoadSprite(GlowTexturePath, pixelsPerUnit: 100f);
        Sprite shadowSprite = ConfigureAndLoadSprite(ShadowTexturePath, pixelsPerUnit: 100f) ?? glowSprite;

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Setup Visual Props (Lightbox & Day 5)");
        int undoGroup = Undo.GetCurrentGroup();

        StringBuilder report = new StringBuilder();
        report.AppendLine($"[SetupVisualPropsEditor] Hoàn tất áp dụng prop hòa nền trên Scene '{activeScene.name}':");

        // 2. Gắn hiển thị Hộp đèn soi phim tại Room_PhongYTe + lớp Glow dịu nhẹ (Interactables: Glow 4 < Prop 5 < Characters 10)
        GameObject lightboxObj = FindSceneObjectByName(activeScene, "Interact_HopDenSoiPhim");
        if (lightboxObj != null && lightboxSprite != null)
        {
            NormalizePropTransformAndLayer(lightboxObj);

            SpriteRenderer sr = GetOrAddComponentWithUndo<SpriteRenderer>(lightboxObj);
            Undo.RecordObject(sr, "Assign Lightbox Sprite");
            sr.enabled = true;
            sr.sprite = lightboxSprite;
            sr.color = new Color(LightboxTint.r, LightboxTint.g, LightboxTint.b, 1f);
            sr.sortingLayerName = InteractablesSortingLayer;
            sr.sortingOrder = PropSortingOrder;
            EditorUtility.SetDirty(sr);

            DisableHidePlaceholderFlag(lightboxObj);

            if (glowSprite != null)
            {
                EnsureChildSprite(
                    lightboxObj.transform,
                    "Glow",
                    glowSprite,
                    LightboxGlowColor,
                    localPos: new Vector3(0f, 0.04f, 0f),
                    localScale: new Vector3(2.45f, 1.85f, 1f),
                    sortingLayerName: InteractablesSortingLayer,
                    sortingOrder: ShadowOrGlowSortingOrder
                );
            }

            report.AppendLine($"- Room_PhongYTe/{lightboxObj.name}: Prop_HopDenSoiPhim (Layer='{InteractablesSortingLayer}', Order={PropSortingOrder}) + Glow (Order={ShadowOrGlowSortingOrder}, alpha=0.30).");
        }
        else
        {
            report.AppendLine("- CẢNH BÁO: Không tìm thấy Interact_HopDenSoiPhim hoặc thiếu Prop_HopDenSoiPhim.png.");
        }

        // 3. Pin đại dự phòng tại Room_PhongKho: luôn hiện từ đầu, khóa nhặt trước Ngày 5 + Shadow
        GameObject pinObj = FindSceneObjectByName(activeScene, "Pickup_Ch1_PinRadio");
        if (pinObj != null && pinSprite != null)
        {
            SetupVisibleLockedPickupVisual(
                pinObj,
                pinSprite,
                PinRoomTint,
                shadowSprite,
                shadowPos: new Vector3(0f, -0.26f, 0f),
                shadowScale: new Vector3(0.78f, 0.24f, 1f),
                lockedMessage: PinLockedMsg,
                lockedPrompt: "Kiểm tra Pin cũ"
            );
            report.AppendLine($"- Room_PhongKho/{pinObj.name}: Prop_PinRadio (Layer='{InteractablesSortingLayer}', Order={PropSortingOrder}) + Shadow (Order={ShadowOrGlowSortingOrder}) + khóa nhặt trước Ngày 5.");
        }
        else
        {
            report.AppendLine("- CẢNH BÁO: Không tìm thấy Pickup_Ch1_PinRadio (hãy chạy Tools/Vọng Nguyệt/Setup Day 5 Radio Scene trước).");
        }

        // 4. Đoạn ăng-ten đồng tại Room_PhongCoChu: luôn hiện từ đầu, khóa nhặt trước Ngày 5 + Shadow
        GameObject antennaObj = FindSceneObjectByName(activeScene, "Pickup_Ch1_AngTenRadio");
        if (antennaObj != null && antennaSprite != null)
        {
            SetupVisibleLockedPickupVisual(
                antennaObj,
                antennaSprite,
                AntennaRoomTint,
                shadowSprite,
                shadowPos: new Vector3(0f, -0.22f, 0f),
                shadowScale: new Vector3(0.95f, 0.22f, 1f),
                lockedMessage: AntennaLockedMsg,
                lockedPrompt: "Kiểm tra Đoạn ăng-ten"
            );
            report.AppendLine($"- Room_PhongCoChu/{antennaObj.name}: Prop_AngTenRadio (Layer='{InteractablesSortingLayer}', Order={PropSortingOrder}) + Shadow (Order={ShadowOrGlowSortingOrder}) + khóa nhặt trước Ngày 5.");
        }
        else
        {
            report.AppendLine("- CẢNH BÁO: Không tìm thấy Pickup_Ch1_AngTenRadio (hãy chạy Tools/Vọng Nguyệt/Setup Day 5 Radio Scene trước).");
        }

        // 5. Radio cũ tại Room_SanhChinh: gắn Prop_RadioCu + tint hòa nền + Shadow
        GameObject radioObj = FindSceneObjectByName(activeScene, "Interact_RadioCu");
        if (radioObj != null && radioSprite != null)
        {
            NormalizePropTransformAndLayer(radioObj);

            SpriteRenderer sr = GetOrAddComponentWithUndo<SpriteRenderer>(radioObj);
            Undo.RecordObject(sr, "Assign Radio Sprite");
            sr.enabled = true;
            sr.sprite = radioSprite;
            sr.color = new Color(RadioHallTint.r, RadioHallTint.g, RadioHallTint.b, 1f);
            sr.sortingLayerName = InteractablesSortingLayer;
            sr.sortingOrder = PropSortingOrder;
            EditorUtility.SetDirty(sr);

            DisableHidePlaceholderFlag(radioObj);

            if (shadowSprite != null)
            {
                EnsureChildSprite(
                    radioObj.transform,
                    "Shadow",
                    shadowSprite,
                    ShadowColor,
                    localPos: new Vector3(0f, -0.44f, 0f),
                    localScale: new Vector3(1.28f, 0.28f, 1f),
                    sortingLayerName: InteractablesSortingLayer,
                    sortingOrder: ShadowOrGlowSortingOrder
                );
            }

            report.AppendLine($"- Room_SanhChinh/{radioObj.name}: Prop_RadioCu (Layer='{InteractablesSortingLayer}', Order={PropSortingOrder}) + Shadow (Order={ShadowOrGlowSortingOrder}).");
        }
        else
        {
            report.AppendLine("- CẢNH BÁO: Không tìm thấy Interact_RadioCu (hãy chạy Tools/Vọng Nguyệt/Setup Day 5 Radio Scene trước).");
        }

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(activeScene);
        Debug.Log(report.ToString());
    }

    private static void NormalizePropTransformAndLayer(GameObject target)
    {
        Undo.RecordObject(target, $"Normalize Layer on {target.name}");
        target.layer = 0; // Default layer (đồng bộ với Background, Interact_TuThuoc & MainCharacter)

        Undo.RecordObject(target.transform, $"Normalize Transform on {target.name}");
        Vector3 lp = target.transform.localPosition;
        target.transform.localPosition = new Vector3(lp.x, lp.y, 0f);
        target.transform.localScale = Vector3.one;
        EditorUtility.SetDirty(target);
    }

    private static void SetupVisibleLockedPickupVisual(
        GameObject pickupObj,
        Sprite propSprite,
        Color tintColor,
        Sprite shadowSprite,
        Vector3 shadowPos,
        Vector3 shadowScale,
        string lockedMessage,
        string lockedPrompt)
    {
        NormalizePropTransformAndLayer(pickupObj);

        SpriteRenderer sr = GetOrAddComponentWithUndo<SpriteRenderer>(pickupObj);
        Undo.RecordObject(sr, $"Assign {pickupObj.name} Sprite");
        sr.enabled = true;
        sr.sprite = propSprite;
        sr.color = new Color(tintColor.r, tintColor.g, tintColor.b, 1f);
        sr.sortingLayerName = InteractablesSortingLayer;
        sr.sortingOrder = PropSortingOrder;
        EditorUtility.SetDirty(sr);

        WorldItemPickup pickup = pickupObj.GetComponent<WorldItemPickup>();
        if (pickup != null)
        {
            SerializedObject so = new SerializedObject(pickup);
            SetBoolProperty(so, "hidePlaceholderVisual", false);
            SetBoolProperty(so, "keepVisibleWhenLocked", true);
            SetStringProperty(so, "lockedInteractionMessage", lockedMessage);
            SetStringProperty(so, "lockedPromptLabel", lockedPrompt);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(pickup);
        }

        if (shadowSprite != null)
        {
            EnsureChildSprite(
                pickupObj.transform,
                "Shadow",
                shadowSprite,
                ShadowColor,
                localPos: shadowPos,
                localScale: shadowScale,
                sortingLayerName: InteractablesSortingLayer,
                sortingOrder: ShadowOrGlowSortingOrder
            );
        }
    }

    private static void DisableHidePlaceholderFlag(GameObject target)
    {
        MonoBehaviour[] behaviours = target.GetComponents<MonoBehaviour>();
        for (int i = 0; i < behaviours.Length; i++)
        {
            if (behaviours[i] == null) continue;
            SerializedObject so = new SerializedObject(behaviours[i]);
            SerializedProperty prop = so.FindProperty("hidePlaceholderVisual");
            if (prop != null && prop.propertyType == SerializedPropertyType.Boolean && prop.boolValue)
            {
                prop.boolValue = false;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(behaviours[i]);
            }
        }
    }

    private static void EnsureChildSprite(
        Transform parent,
        string childName,
        Sprite sprite,
        Color color,
        Vector3 localPos,
        Vector3 localScale,
        string sortingLayerName,
        int sortingOrder)
    {
        Transform existing = parent.Find(childName);
        GameObject childGO;
        if (existing != null)
        {
            childGO = existing.gameObject;
        }
        else
        {
            childGO = new GameObject(childName);
            childGO.transform.SetParent(parent, false);
            Undo.RegisterCreatedObjectUndo(childGO, $"Create {childName}");
        }

        Undo.RecordObject(childGO, $"Configure {childName} Layer");
        childGO.layer = 0;

        Undo.RecordObject(childGO.transform, $"Configure {childName}");
        childGO.transform.localPosition = new Vector3(localPos.x, localPos.y, 0f);
        childGO.transform.localRotation = Quaternion.identity;
        childGO.transform.localScale = localScale;

        SpriteRenderer sr = GetOrAddComponentWithUndo<SpriteRenderer>(childGO);
        Undo.RecordObject(sr, $"Configure {childName} SpriteRenderer");
        sr.enabled = true;
        sr.sprite = sprite;
        sr.color = color;
        sr.sortingLayerName = sortingLayerName;
        sr.sortingOrder = sortingOrder;
        EditorUtility.SetDirty(sr);
    }

    private static Sprite ConfigureAndLoadSprite(string assetPath, float pixelsPerUnit)
    {
        TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (importer != null)
        {
            bool changed = false;
            if (importer.textureType != TextureImporterType.Sprite)
            {
                importer.textureType = TextureImporterType.Sprite;
                changed = true;
            }
            if (importer.spriteImportMode != SpriteImportMode.Single)
            {
                importer.spriteImportMode = SpriteImportMode.Single;
                changed = true;
            }
            if (!Mathf.Approximately(importer.spritePixelsPerUnit, pixelsPerUnit))
            {
                importer.spritePixelsPerUnit = pixelsPerUnit;
                changed = true;
            }
            if (!importer.alphaIsTransparency)
            {
                importer.alphaIsTransparency = true;
                changed = true;
            }

            if (changed)
            {
                importer.SaveAndReimport();
            }
        }

        return AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
    }

    private static GameObject FindSceneObjectByName(Scene activeScene, string objectName)
    {
        GameObject[] roots = activeScene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            Transform found = FindTransformRecursive(roots[i].transform, objectName);
            if (found != null) return found.gameObject;
        }
        return null;
    }

    private static Transform FindTransformRecursive(Transform current, string targetName)
    {
        if (string.Equals(current.name, targetName, StringComparison.OrdinalIgnoreCase))
        {
            return current;
        }
        for (int i = 0; i < current.childCount; i++)
        {
            Transform child = FindTransformRecursive(current.GetChild(i), targetName);
            if (child != null) return child;
        }
        return null;
    }

    private static T GetOrAddComponentWithUndo<T>(GameObject target) where T : Component
    {
        T comp = target.GetComponent<T>();
        return comp != null ? comp : Undo.AddComponent<T>(target);
    }

    private static void SetBoolProperty(SerializedObject so, string propName, bool value)
    {
        SerializedProperty prop = so.FindProperty(propName);
        if (prop != null) prop.boolValue = value;
    }

    private static void SetStringProperty(SerializedObject so, string propName, string value)
    {
        SerializedProperty prop = so.FindProperty(propName);
        if (prop != null) prop.stringValue = value;
    }
}
#endif
