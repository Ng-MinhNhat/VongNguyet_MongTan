#if UNITY_EDITOR
using System;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Công cụ Unity Editor thiết lập 2 trạng thái hiển thị cho Vân Nguyệt trong Room_PhongNgu:
/// - normalPose (Ngày bình thường): đứng trên vạch sàn (-3.9f) lệch phải giường (X = 3.2f), cao ~88% MainCharacter,
///   màu hòa đèn ngủ #CFC5B4, bật ContactShadow, BoxCollider2D chạm sàn -3.9f.
/// - sickPose (Ngày 4 bị sốt — Bat_Dau_Tim_Thuoc &amp;&amp; !Vuot_Qua_Ngay4): nằm trên mặt nệm giường (X = 0.0f, Y = -2.2f),
///   màu #CFC5B4, tắt ContactShadow, BoxCollider2D phủ xuống vạch sàn -3.9f.
/// Đồng thời đặt interactionPriority = 10 cho Vân Nguyệt &gt; 0 cho Interact_GiuongNgu để chống xung đột phím [E] không gây Softlock.
/// </summary>
public static class SetupVanNguyetDualStateUtility
{
    private const string UrpSpriteLitMaterialPath = "Packages/com.unity.render-pipelines.universal/Runtime/Materials/Sprite-Lit-Default.mat";
    private const string ShadowSpriteAssetPath = "Assets/Art/Characters/MainCharacter/MainChar_Shadow.png";

    private const string NormalSpritePath = "Assets/Resources/Characters/VanNguyet/FullBody/VanNguyet_01_Neutral_Smile.png";
    private const string NormalFallbackSpritePath = "Assets/Resources/Characters/VanNguyet/FullBody/VanNguyet_03_Uneasy.png";
    private const string SickSpritePath = "Assets/Resources/Characters/VanNguyet/FullBody/VanNguyet_05_Sick_Weak.png";
    private const string SickFallbackSpritePath = "Assets/Resources/Characters/VanNguyet/Portraits/VanNguyet_Portrait_05_Sick_Weak.png";

    private const string RoomPhongNguName = "Room_PhongNgu";
    private const string RoomPhongNguId = "Ch1_PhongNgu";
    private const string VanNguyetObjectName = "Interact_VanNguyet_Sot";
    private const string BedObjectName = "Interact_GiuongNgu";
    private const string NpcVisualChildName = "NpcVisual";
    private const string ContactShadowChildName = "ContactShadow";

    // Thông số bố cục chuẩn nền cắt ngang BG_PhongNgu
    private const float CutawayFloorLocalY = -3.9f;
    private const float FloorColliderMargin = 0.3f;
    private const float ContactShadowFloorLocalY = CutawayFloorLocalY + 0.02f;
    private const float NormalStandingLocalX = 3.2f;
    private const float SickBedLocalX = 0.0f;
    private const float SickBedLocalY = -2.2f;

    private const float DefaultMainBaseHeight = 3.2f;
    private const float NormalHeightRatioToMain = 0.88f;
    private const float SickBedVisualTargetHeight = 2.15f;

    private const int VanNguyetInteractionPriority = 10;
    private const int BedInteractionPriority = 0;

    // Màu nhuộm #CFC5B4 giúp nhân vật hòa tự nhiên vào ánh đèn ngủ ấm tối của Phòng Ngủ
    private static readonly Color WarmBedroomTint = new Color(0.812f, 0.773f, 0.706f, 1f);
    private static readonly Vector3 ContactShadowScale = new Vector3(1.25f, 0.95f, 1f);

    [MenuItem("Vong Nguyet/Chapter 1/22. Setup VanNguyet Dual-State (Floor & Sick Bed)", false, 22)]
    public static void SetupVanNguyetDualState()
    {
        Scene activeScene = EditorSceneManager.GetActiveScene();
        if (!activeScene.IsValid())
        {
            Debug.LogWarning("[SetupVanNguyetDualStateUtility] Không có Scene hợp lệ nào đang mở.");
            return;
        }

        RoomNode roomPhongNgu = FindBedroomRoom(activeScene);
        if (roomPhongNgu == null)
        {
            Debug.LogWarning(
                $"[SetupVanNguyetDualStateUtility] Không tìm thấy '{RoomPhongNguName}' trong Scene '{activeScene.name}'. " +
                "Hãy mở SampleScene rồi chạy lại menu này."
            );
            return;
        }

        Transform vanNguyetRoot = FindDescendantByName(roomPhongNgu.transform, VanNguyetObjectName);
        if (vanNguyetRoot == null)
        {
            Debug.LogWarning($"[SetupVanNguyetDualStateUtility] Không tìm thấy '{VanNguyetObjectName}' bên trong '{roomPhongNgu.name}'.");
            return;
        }

        // 1. Lấy chuẩn Sorting Layer, Sorting Order & chiều cao cơ sở của MainCharacter
        ReadMainCharacterBaseline(activeScene, out int mainSortingLayerId, out int mainSortingOrder, out float mainBaseHeight);
        int npcSortingOrder = mainSortingOrder - 1;
        int shadowSortingOrder = mainSortingOrder - 2;

        Material spriteLitMat = LoadUrpSpriteLitMaterial();
        Sprite shadowSprite = LoadSpriteAtPath(ShadowSpriteAssetPath);
        Sprite normalSprite = LoadFirstAvailableSprite(NormalSpritePath, NormalFallbackSpritePath);
        Sprite sickSprite = LoadFirstAvailableSprite(SickSpritePath, SickFallbackSpritePath);

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Setup VanNguyet Dual-State (Floor & Sick Bed)");
        int undoGroup = Undo.GetCurrentGroup();

        // 2. Đặt gốc Interact_VanNguyet_Sot tại (0, 0, 0) trong Room_PhongNgu để tọa độ 2 pose khớp trực tiếp không gian phòng
        Undo.RecordObject(vanNguyetRoot, "Reset VanNguyet Root Transform to Room Origin");
        vanNguyetRoot.localPosition = Vector3.zero;
        vanNguyetRoot.localRotation = Quaternion.identity;
        vanNguyetRoot.localScale = Vector3.one;
        EditorUtility.SetDirty(vanNguyetRoot);

        // Giữ nguyên khối vuông placeholder trên root ở Alpha = 0 để không hiện đè sau NpcVisual
        SpriteRenderer rootSR = vanNguyetRoot.GetComponent<SpriteRenderer>();
        if (rootSR != null)
        {
            Undo.RecordObject(rootSR, "Keep VanNguyet Root Placeholder Transparent");
            Color c = rootSR.color;
            c.a = 0f;
            rootSR.color = c;
            EditorUtility.SetDirty(rootSR);
        }

        // Đảm bảo BoxCollider2D tồn tại và bật isTrigger = true
        BoxCollider2D boxCol = GetOrAddComponentWithUndo<BoxCollider2D>(vanNguyetRoot.gameObject);
        Undo.RecordObject(boxCol, "Configure VanNguyet BoxCollider2D");
        boxCol.isTrigger = true;
        boxCol.enabled = true;
        EditorUtility.SetDirty(boxCol);

        // 3. Dựng / chuẩn hóa NpcVisual (Sprite-Lit-Default, nằm sau MainCharacter 1 bậc sortingOrder)
        SpriteRenderer visualSR = EnsureChildSpriteRenderer(
            vanNguyetRoot,
            NpcVisualChildName,
            normalSprite,
            mainSortingLayerId,
            npcSortingOrder,
            spriteLitMat,
            WarmBedroomTint
        );

        // 4. Dựng / chuẩn hóa bóng chân ContactShadow (dùng cho normalPose khi đứng trên sàn)
        SpriteRenderer shadowSR = EnsureChildSpriteRenderer(
            vanNguyetRoot,
            ContactShadowChildName,
            shadowSprite,
            mainSortingLayerId,
            shadowSortingOrder,
            spriteLitMat,
            Color.white
        );
        Undo.RecordObject(shadowSR.transform, "Configure VanNguyet ContactShadow Scale");
        shadowSR.transform.localScale = ContactShadowScale;
        shadowSR.transform.localPosition = new Vector3(NormalStandingLocalX, ContactShadowFloorLocalY, 0f);
        EditorUtility.SetDirty(shadowSR.transform);

        // 5. Tính toán 2 cấu hình tư thế: normalPose (đứng sàn ~88% Main) và sickPose (nằm trên giường)
        float roomCharScale = roomPhongNgu.characterScale > 0.05f ? roomPhongNgu.characterScale : 1.30f;
        float mainWorldHeight = mainBaseHeight * roomCharScale;
        float targetNormalHeight = mainWorldHeight * NormalHeightRatioToMain;

        NpcPoseConfig normalPose = BuildNormalStandingPose(normalSprite, targetNormalHeight);
        NpcPoseConfig sickPose = BuildSickBedPose(sickSprite);

        // 6. Gắn & cấu hình NpcPoseStateController
        NpcPoseStateController poseController = GetOrAddComponentWithUndo<NpcPoseStateController>(vanNguyetRoot.gameObject);
        ConfigurePoseStateController(poseController, visualSR, shadowSR, boxCol, normalPose, sickPose);

        // Áp ngay normalPose trong Edit Mode để kiểm tra trực quan ngay trong Scene View
        Undo.RecordObject(visualSR, "Preview VanNguyet Normal Pose Sprite");
        Undo.RecordObject(visualSR.transform, "Preview VanNguyet Normal Pose Transform");
        Undo.RecordObject(shadowSR, "Preview VanNguyet ContactShadow");
        Undo.RecordObject(shadowSR.transform, "Preview VanNguyet ContactShadow Transform");
        Undo.RecordObject(boxCol, "Preview VanNguyet Normal Collider");
        poseController.ApplyPoseInEditor(useSickPose: false);
        EditorUtility.SetDirty(visualSR);
        EditorUtility.SetDirty(visualSR.transform);
        EditorUtility.SetDirty(shadowSR);
        EditorUtility.SetDirty(shadowSR.transform);
        EditorUtility.SetDirty(boxCol);

        // 7. Đồng bộ NpcStoryVisibility: hiện từ Ngày 1 (normalPose) qua Ngày 4 (sickPose), ẩn sau khi qua Ngày 4 / lũ quét
        NpcStoryVisibility visibility = GetOrAddComponentWithUndo<NpcStoryVisibility>(vanNguyetRoot.gameObject);
        ConfigureStoryVisibilityForDualState(visibility, visualSR);

        // 8. Đồng bộ độ ưu tiên phím [E]: Vân Nguyệt (10) > Giường ngủ (0) để không xung đột khi nằm trên giường
        SetStoryInteractPriority(vanNguyetRoot, VanNguyetInteractionPriority);
        Transform bedTr = FindDescendantByName(roomPhongNgu.transform, BedObjectName);
        bool bedPriorityUpdated = bedTr != null && SetStoryInteractPriority(bedTr, BedInteractionPriority);

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(activeScene);

        StringBuilder report = new StringBuilder(1024);
        report.AppendLine($"[SetupVanNguyetDualStateUtility] Hoàn tất cấu hình 2 trạng thái cho Vân Nguyệt ({roomPhongNgu.name}/{vanNguyetRoot.name}):");
        report.AppendLine($"- Chuẩn render: SortingLayerID={mainSortingLayerId}, NpcOrder={npcSortingOrder} (Main={mainSortingOrder}), ShadowOrder={shadowSortingOrder}, Material=Sprite-Lit-Default, Tint=#CFC5B4.");
        report.AppendLine(
            $"- normalPose (Ngày thường): Sprite={(normalSprite != null ? normalSprite.name : "giữ nguyên")}, " +
            $"pos=({normalPose.visualLocalPosition.x:0.00}, {normalPose.visualLocalPosition.y:0.00}), " +
            $"scale={normalPose.visualLocalScale.y:0.###} (cao {targetNormalHeight:0.00} unit = 88% Main {mainWorldHeight:0.00} unit), " +
            $"Shadow=Bật, Collider=offset({normalPose.colliderOffset.x:0.00},{normalPose.colliderOffset.y:0.00}) size({normalPose.colliderSize.x:0.00},{normalPose.colliderSize.y:0.00})."
        );
        report.AppendLine(
            $"- sickPose (Ngày 4 sốt — Bat_Dau_Tim_Thuoc && !Vuot_Qua_Ngay4): Sprite={(sickSprite != null ? sickSprite.name : "giữ nguyên")}, " +
            $"pos=({sickPose.visualLocalPosition.x:0.00}, {sickPose.visualLocalPosition.y:0.00}), " +
            $"scale={sickPose.visualLocalScale.y:0.###}, Shadow=Tắt, " +
            $"Collider=offset({sickPose.colliderOffset.x:0.00},{sickPose.colliderOffset.y:0.00}) size({sickPose.colliderSize.x:0.00},{sickPose.colliderSize.y:0.00}) phủ chạm sàn {CutawayFloorLocalY:0.0}f."
        );
        report.AppendLine(
            $"- Ưu tiên phím [E]: {vanNguyetRoot.name} priority={VanNguyetInteractionPriority} > {BedObjectName} priority={(bedPriorityUpdated ? BedInteractionPriority.ToString() : "không tìm thấy")} " +
            "(chỉ ưu tiên NPC khi đang sốt Ngày 4, các ngày khác Giường ngủ vẫn hoạt động bình thường không Softlock)."
        );
        report.Append("=> Hãy bấm Ctrl + S để lưu Scene!");
        Debug.Log(report.ToString());
    }

    // ================= XÂY DỰNG 2 CẤU HÌNH TƯ THẾ =================

    private static NpcPoseConfig BuildNormalStandingPose(Sprite sprite, float targetWorldHeight)
    {
        float scale = 1f;
        float bottomAlignY = 0f;
        if (sprite != null && sprite.bounds.size.y > 0.0001f)
        {
            scale = targetWorldHeight / sprite.bounds.size.y;
            bottomAlignY = -sprite.bounds.min.y * scale;
        }

        // Collider đứng sàn: mép dưới phủ quá sàn (-3.9f - 0.3f = -4.2f), mép trên ngang vai (~75% chiều cao)
        float colBottomY = CutawayFloorLocalY - FloorColliderMargin;
        float colTopY = CutawayFloorLocalY + targetWorldHeight * 0.75f;
        float colHeight = Mathf.Max(1.8f, colTopY - colBottomY);
        float colCenterY = (colTopY + colBottomY) * 0.5f;

        return new NpcPoseConfig
        {
            sprite = sprite,
            visualLocalPosition = new Vector3(NormalStandingLocalX, CutawayFloorLocalY + bottomAlignY, 0f),
            visualLocalScale = new Vector3(scale, scale, 1f),
            spriteTint = WarmBedroomTint,
            showContactShadow = true,
            colliderOffset = new Vector2(NormalStandingLocalX, colCenterY),
            colliderSize = new Vector2(1.5f, colHeight)
        };
    }

    private static NpcPoseConfig BuildSickBedPose(Sprite sprite)
    {
        float scale = 1f;
        if (sprite != null && sprite.bounds.size.y > 0.0001f)
        {
            scale = SickBedVisualTargetHeight / sprite.bounds.size.y;
        }

        // Collider nằm giường: tâm X = 0.0f, phủ từ đỉnh thân trên giường (-1.2f) xuống hẳn dưới vạch sàn (-4.2f)
        float colBottomY = CutawayFloorLocalY - FloorColliderMargin;
        float colTopY = SickBedLocalY + 1.0f;
        float colHeight = Mathf.Max(2.5f, colTopY - colBottomY);
        float colCenterY = (colTopY + colBottomY) * 0.5f;

        return new NpcPoseConfig
        {
            sprite = sprite,
            visualLocalPosition = new Vector3(SickBedLocalX, SickBedLocalY, 0f),
            visualLocalScale = new Vector3(scale, scale, 1f),
            spriteTint = WarmBedroomTint,
            showContactShadow = false,
            colliderOffset = new Vector2(SickBedLocalX, colCenterY),
            colliderSize = new Vector2(2.2f, colHeight)
        };
    }

    // ================= GHI SERIALIZEDOBJECT AN TOÀN =================

    private static void ConfigurePoseStateController(
        NpcPoseStateController controller,
        SpriteRenderer visualSR,
        SpriteRenderer shadowSR,
        BoxCollider2D boxCol,
        NpcPoseConfig normalPose,
        NpcPoseConfig sickPose)
    {
        Undo.RecordObject(controller, "Configure NpcPoseStateController on VanNguyet");
        SerializedObject so = new SerializedObject(controller);
        so.Update();

        AssignObjectProp(so, "visualRenderer", visualSR);
        AssignObjectProp(so, "contactShadowRenderer", shadowSR);
        AssignObjectProp(so, "targetCollider", boxCol);

        SerializedProperty floorYProp = so.FindProperty("contactShadowFloorLocalY");
        if (floorYProp != null) floorYProp.floatValue = ContactShadowFloorLocalY;

        WritePoseConfigProperty(so.FindProperty("normalPose"), normalPose);
        WritePoseConfigProperty(so.FindProperty("sickPose"), sickPose);

        SerializedProperty sickReqProp = so.FindProperty("sickRequiredFlag");
        if (sickReqProp != null) sickReqProp.stringValue = "Bat_Dau_Tim_Thuoc";

        WriteStringListProperty(so.FindProperty("sickEndFlags"), new[] { "Vuot_Qua_Ngay4", "Main_Bi_Ngat" });

        SerializedProperty sickDayProp = so.FindProperty("sickDay");
        if (sickDayProp != null) sickDayProp.intValue = -1;

        so.ApplyModifiedProperties();
        EditorUtility.SetDirty(controller);
    }

    private static void ConfigureStoryVisibilityForDualState(NpcStoryVisibility visibility, SpriteRenderer visualSR)
    {
        Undo.RecordObject(visibility, "Configure NpcStoryVisibility for Dual-State VanNguyet");
        SerializedObject so = new SerializedObject(visibility);
        so.Update();

        // Hiện từ Ngày 1 (normalPose đứng sàn) tới hết Ngày 4 (sickPose nằm giường), tự ẩn sau khi qua Ngày 4 / lũ quét
        WriteStringListProperty(so.FindProperty("requiredFlags"), Array.Empty<string>());
        WriteStringListProperty(so.FindProperty("hideWhenAnyFlagSet"), new[] { "Vuot_Qua_Ngay4", "Main_Bi_Ngat" });

        SerializedProperty minDayProp = so.FindProperty("minDay");
        if (minDayProp != null) minDayProp.intValue = -1;

        SerializedProperty maxDayProp = so.FindProperty("maxDay");
        if (maxDayProp != null) maxDayProp.intValue = -1;

        SerializedProperty faceProp = so.FindProperty("facePlayerWhenNear");
        if (faceProp != null) faceProp.boolValue = false;

        AssignObjectProp(so, "primaryVisualRenderer", visualSR);

        so.ApplyModifiedProperties();
        EditorUtility.SetDirty(visibility);
    }

    private static bool SetStoryInteractPriority(Transform target, int priority)
    {
        Chapter1StoryInteractable interactable = target.GetComponent<Chapter1StoryInteractable>();
        if (interactable == null) return false;

        Undo.RecordObject(interactable, $"Set interactionPriority={priority} on {target.name}");
        SerializedObject so = new SerializedObject(interactable);
        so.Update();
        SerializedProperty prop = so.FindProperty("interactionPriority");
        if (prop != null) prop.intValue = priority;
        so.ApplyModifiedProperties();
        EditorUtility.SetDirty(interactable);
        return true;
    }

    private static void WritePoseConfigProperty(SerializedProperty prop, NpcPoseConfig cfg)
    {
        if (prop == null) return;

        SerializedProperty sp = prop.FindPropertyRelative("sprite");
        if (sp != null) sp.objectReferenceValue = cfg.sprite;

        SerializedProperty pos = prop.FindPropertyRelative("visualLocalPosition");
        if (pos != null) pos.vector3Value = cfg.visualLocalPosition;

        SerializedProperty sc = prop.FindPropertyRelative("visualLocalScale");
        if (sc != null) sc.vector3Value = cfg.visualLocalScale;

        SerializedProperty tint = prop.FindPropertyRelative("spriteTint");
        if (tint != null) tint.colorValue = cfg.spriteTint;

        SerializedProperty shadow = prop.FindPropertyRelative("showContactShadow");
        if (shadow != null) shadow.boolValue = cfg.showContactShadow;

        SerializedProperty colOff = prop.FindPropertyRelative("colliderOffset");
        if (colOff != null) colOff.vector2Value = cfg.colliderOffset;

        SerializedProperty colSize = prop.FindPropertyRelative("colliderSize");
        if (colSize != null) colSize.vector2Value = cfg.colliderSize;
    }

    // ================= HÀM TIỆN ÍCH CHUNG =================

    private static SpriteRenderer EnsureChildSpriteRenderer(
        Transform parent,
        string childName,
        Sprite sprite,
        int sortingLayerId,
        int sortingOrder,
        Material spriteLitMat,
        Color tintColor)
    {
        Transform child = parent.Find(childName);
        if (child == null)
        {
            GameObject go = new GameObject(childName);
            Undo.RegisterCreatedObjectUndo(go, $"Create {parent.name}/{childName}");
            child = go.transform;
            child.SetParent(parent, false);
        }

        SpriteRenderer sr = GetOrAddComponentWithUndo<SpriteRenderer>(child.gameObject);
        Undo.RecordObject(sr, $"Configure {parent.name}/{childName} SpriteRenderer");
        if (sprite != null) sr.sprite = sprite;
        sr.color = tintColor;
        sr.enabled = true;
        sr.sortingLayerID = sortingLayerId;
        sr.sortingOrder = sortingOrder;
        if (spriteLitMat != null) sr.sharedMaterial = spriteLitMat;
        EditorUtility.SetDirty(sr);

        return sr;
    }

    private static void ReadMainCharacterBaseline(Scene activeScene, out int sortingLayerId, out int sortingOrder, out float baseHeight)
    {
        sortingLayerId = 0;
        sortingOrder = 10;
        baseHeight = DefaultMainBaseHeight;

        PlayerController[] players = UnityEngine.Object.FindObjectsByType<PlayerController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < players.Length; i++)
        {
            PlayerController p = players[i];
            if (p == null || p.gameObject.scene != activeScene) continue;

            SpriteRenderer sr = p.GetComponent<SpriteRenderer>();
            if (sr == null) sr = p.GetComponentInChildren<SpriteRenderer>(true);
            if (sr != null)
            {
                sortingLayerId = sr.sortingLayerID;
                sortingOrder = sr.sortingOrder;
                if (sr.sprite != null && sr.sprite.bounds.size.y > 0.1f)
                {
                    baseHeight = sr.sprite.bounds.size.y;
                }
            }
            return;
        }
    }

    private static RoomNode FindBedroomRoom(Scene activeScene)
    {
        RoomNode[] rooms = UnityEngine.Object.FindObjectsByType<RoomNode>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < rooms.Length; i++)
        {
            RoomNode room = rooms[i];
            if (room == null || room.gameObject.scene != activeScene) continue;

            if (string.Equals(room.gameObject.name, RoomPhongNguName, StringComparison.OrdinalIgnoreCase)
                || string.Equals(room.RoomId, RoomPhongNguId, StringComparison.OrdinalIgnoreCase))
            {
                return room;
            }
        }
        return null;
    }

    private static Transform FindDescendantByName(Transform root, string targetName)
    {
        Transform[] descendants = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < descendants.Length; i++)
        {
            if (descendants[i] != null && string.Equals(descendants[i].name, targetName, StringComparison.OrdinalIgnoreCase))
            {
                return descendants[i];
            }
        }
        return null;
    }

    private static T GetOrAddComponentWithUndo<T>(GameObject target) where T : Component
    {
        T existing = target.GetComponent<T>();
        return existing != null ? existing : Undo.AddComponent<T>(target);
    }

    private static void AssignObjectProp(SerializedObject so, string propName, UnityEngine.Object value)
    {
        SerializedProperty prop = so.FindProperty(propName);
        if (prop != null) prop.objectReferenceValue = value;
    }

    private static void WriteStringListProperty(SerializedProperty listProp, string[] values)
    {
        if (listProp == null || !listProp.isArray) return;

        int count = values != null ? values.Length : 0;
        listProp.arraySize = count;
        for (int i = 0; i < count; i++)
        {
            listProp.GetArrayElementAtIndex(i).stringValue = values[i] ?? string.Empty;
        }
    }

    private static Sprite LoadFirstAvailableSprite(params string[] paths)
    {
        for (int i = 0; i < paths.Length; i++)
        {
            Sprite sp = LoadSpriteAtPath(paths[i]);
            if (sp != null) return sp;
        }
        return null;
    }

    private static Sprite LoadSpriteAtPath(string assetPath)
    {
        if (string.IsNullOrEmpty(assetPath)) return null;

        Sprite sp = AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
        if (sp != null) return sp;

        UnityEngine.Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(assetPath);
        for (int i = 0; i < subAssets.Length; i++)
        {
            if (subAssets[i] is Sprite subSprite) return subSprite;
        }

        return null;
    }

    private static Material LoadUrpSpriteLitMaterial()
    {
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(UrpSpriteLitMaterialPath);
        if (mat != null) return mat;

        string[] guids = AssetDatabase.FindAssets("Sprite-Lit-Default t:Material");
        for (int i = 0; i < guids.Length; i++)
        {
            Material candidate = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guids[i]));
            if (candidate != null) return candidate;
        }

        return null;
    }
}
#endif
