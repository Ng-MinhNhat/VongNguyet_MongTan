#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Công cụ Unity Editor dựng khung hiển thị NPC & cấu hình NpcStoryVisibility cho các phòng nội thất Chương 1:
/// - Room_SanhChinh/Npc_BaQuanGia: đứng sát vạch sàn (-3.9f), có ContactShadow, ẩn từ Ngày 2 (DaHoanThanhDem1 / Kham_Pha_Biet_Thu), quay mặt khi Main đứng gần.
/// - Room_PhongNgu/Interact_VanNguyet_Sot: khớp vị trí giường cổ (không bóng chân, không lật flipX), hiện khi có cờ Bat_Dau_Tim_Thuoc và ẩn khi Vuot_Qua_Ngay4 / Main_Bi_Ngat.
/// - Đồng bộ Sorting Layer giống MainCharacter (sortingOrder = MainCharacter - 1) và Material URP 2D Sprite-Lit-Default.
/// Hỗ trợ FindObjectsInactive.Include, Undo 1 bước và chạy lặp lại nhiều lần không nhân đôi object.
/// </summary>
public static class SetupRoomNpcsUtility
{
    private const string UrpSpriteLitMaterialPath = "Packages/com.unity.render-pipelines.universal/Runtime/Materials/Sprite-Lit-Default.mat";
    private const string ShadowSpriteAssetPath = "Assets/Art/Characters/MainCharacter/MainChar_Shadow.png";

    // Sprite tạm có sẵn trong dự án để kiểm thử trực quan trước Bước 2 (thay bằng sprite toàn thân Idle chuẩn)
    private const string HousekeeperTempSpritePath = "Assets/Resources/Characters/QuanGia/FullBody/QuanGia_01_BinhThuong.png";
    private const string HousekeeperFallbackPortraitPath = "Assets/Resources/Characters/QuanGia/Portraits/QuanGia_Portrait_01_BinhThuong.png";
    private const string VanNguyetSickTempSpritePath = "Assets/Resources/Characters/VanNguyet/FullBody/VanNguyet_05_Sick_Weak.png";
    private const string VanNguyetFallbackPortraitPath = "Assets/Resources/Characters/VanNguyet/Portraits/VanNguyet_Portrait_05_Sick_Weak.png";

    private const string NpcVisualChildName = "NpcVisual";
    private const string ContactShadowChildName = "ContactShadow";

    private const string RoomSanhChinhName = "Room_SanhChinh";
    private const string RoomSanhChinhId = "Ch1_SanhChinh";
    private const string RoomPhongNguName = "Room_PhongNgu";
    private const string RoomPhongNguId = "Ch1_PhongNgu";

    private const string HousekeeperObjectName = "Npc_BaQuanGia";
    private const string VanNguyetSickObjectName = "Interact_VanNguyet_Sot";

    // Vạch sàn cắt ngang chuẩn và tọa độ đặt NPC hài hòa theo nền mới
    private const float CutawayFloorLocalY = -3.9f;
    private const float FloorColliderMargin = 0.3f;
    private static readonly Vector3 HousekeeperLocalPos = new Vector3(-2.6f, CutawayFloorLocalY, 0f);
    private static readonly Vector3 VanNguyetBedRootLocalPos = new Vector3(0.25f, -2.05f, 0f);
    private static readonly Vector3 VanNguyetVisualBedOffset = new Vector3(0f, -0.15f, 0f);

    private const float DefaultMainBaseHeight = 3.2f;
    private const float HousekeeperHeightRatio = 0.94f;
    private const float BedriddenNpcVisualHeight = 2.05f;
    private static readonly Vector3 ContactShadowLocalOffset = new Vector3(0f, 0.02f, 0f);
    private static readonly Vector3 ContactShadowScale = new Vector3(1.35f, 1.0f, 1f);

    [MenuItem("Vong Nguyet/Chapter 1/21. Setup Room NPCs & Story Visibility", false, 21)]
    public static void SetupRoomNpcsAndStoryVisibility()
    {
        Scene activeScene = EditorSceneManager.GetActiveScene();
        if (!activeScene.IsValid())
        {
            Debug.LogWarning("[SetupRoomNpcsUtility] Không có Scene hợp lệ nào đang mở.");
            return;
        }

        // Lấy thông số Sorting Layer, Sorting Order & chiều cao chuẩn từ MainCharacter
        ReadMainCharacterRenderBaseline(activeScene, out int mainSortingLayerId, out int mainSortingOrder, out float mainBaseHeight);

        int npcSortingOrder = mainSortingOrder - 1;
        int shadowSortingOrder = mainSortingOrder - 2;
        Material spriteLitMat = LoadUrpSpriteLitMaterial();
        Sprite shadowSprite = LoadSpriteAtPath(ShadowSpriteAssetPath);

        RoomNode[] allRooms = UnityEngine.Object.FindObjectsByType<RoomNode>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        RoomNode roomSanhChinh = FindRoom(allRooms, activeScene, RoomSanhChinhName, RoomSanhChinhId);
        RoomNode roomPhongNgu = FindRoom(allRooms, activeScene, RoomPhongNguName, RoomPhongNguId);

        if (roomSanhChinh == null && roomPhongNgu == null)
        {
            Debug.LogWarning(
                $"[SetupRoomNpcsUtility] Không tìm thấy Room_SanhChinh hoặc Room_PhongNgu trong Scene '{activeScene.name}'. " +
                "Hãy mở SampleScene rồi chạy lại menu này."
            );
            return;
        }

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Setup Room NPCs & Story Visibility");
        int undoGroup = Undo.GetCurrentGroup();

        StringBuilder report = new StringBuilder(1024);
        report.AppendLine($"[SetupRoomNpcsUtility] Tổng kết cấu hình NPC trên Scene '{activeScene.name}':");
        report.AppendLine($"(Chuẩn MainCharacter: sortingLayerID={mainSortingLayerId}, sortingOrder={mainSortingOrder} -> NPC order={npcSortingOrder}, Shadow order={shadowSortingOrder})");
        report.AppendLine("--------------------------------------------------------------------------------");

        int configuredNpcCount = 0;

        // 1. Bà quản gia tại Room_SanhChinh (đứng trên vạch sàn -3.9f, có bóng chân, ẩn từ Ngày 2)
        if (roomSanhChinh != null)
        {
            SetupHousekeeperInMainHall(
                roomSanhChinh,
                mainSortingLayerId,
                npcSortingOrder,
                shadowSortingOrder,
                mainBaseHeight,
                spriteLitMat,
                shadowSprite,
                report
            );
            configuredNpcCount++;
        }
        else
        {
            report.AppendLine("- Room_SanhChinh: Không tìm thấy trong Scene.");
        }

        // 2. Vân Nguyệt bị sốt tại Room_PhongNgu (nằm/nghỉ tại giường, không bóng chân, không lật flipX)
        if (roomPhongNgu != null)
        {
            bool ok = SetupSickVanNguyetInBedroom(
                roomPhongNgu,
                mainSortingLayerId,
                npcSortingOrder,
                spriteLitMat,
                report
            );
            if (ok) configuredNpcCount++;
        }
        else
        {
            report.AppendLine("- Room_PhongNgu: Không tìm thấy trong Scene.");
        }

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(activeScene);

        report.AppendLine("--------------------------------------------------------------------------------");
        report.Append($"Tổng đã cấu hình {configuredNpcCount} NPC. Hãy bấm Ctrl + S để lưu Scene!");
        Debug.Log(report.ToString());
    }

    // ================= 1. BÀ QUẢN GIA (ROOM_SANHCHINH) =================

    private static void SetupHousekeeperInMainHall(
        RoomNode roomSanhChinh,
        int sortingLayerId,
        int npcSortingOrder,
        int shadowSortingOrder,
        float mainBaseHeight,
        Material spriteLitMat,
        Sprite shadowSprite,
        StringBuilder report)
    {
        // Tìm Npc_BaQuanGia hiện có hoặc tạo mới 1 lần duy nhất (idempotent)
        Transform npcRoot = FindDescendantByName(roomSanhChinh.transform, HousekeeperObjectName);
        bool createdNew = false;
        if (npcRoot == null)
        {
            GameObject go = new GameObject(HousekeeperObjectName);
            Undo.RegisterCreatedObjectUndo(go, $"Create {HousekeeperObjectName}");
            npcRoot = go.transform;
            npcRoot.SetParent(roomSanhChinh.transform, false);
            createdNew = true;
        }

        Undo.RecordObject(npcRoot, $"Position {HousekeeperObjectName} on Floor");
        npcRoot.localPosition = new Vector3(HousekeeperLocalPos.x, CutawayFloorLocalY, 0f);
        npcRoot.localRotation = Quaternion.identity;
        npcRoot.localScale = Vector3.one;
        EditorUtility.SetDirty(npcRoot);

        // Nạp Sprite tạm của Bà quản gia (ưu tiên FullBody để khớp dáng đứng)
        Sprite tempSprite = LoadFirstAvailableSprite(HousekeeperTempSpritePath, HousekeeperFallbackPortraitPath);
        float roomCharScale = roomSanhChinh.characterScale > 0.05f ? roomSanhChinh.characterScale : 1.25f;
        float targetWorldHeight = mainBaseHeight * roomCharScale * HousekeeperHeightRatio;

        SpriteRenderer visualSR = SetupNpcVisualChild(
            npcRoot,
            tempSprite,
            sortingLayerId,
            npcSortingOrder,
            spriteLitMat,
            targetWorldHeight,
            alignBottomToRootOrigin: true,
            customLocalOffset: Vector3.zero
        );

        // Gắn bóng chân ContactShadow ngay dưới chân Bà quản gia
        bool hasShadow = SetupContactShadowChild(
            npcRoot,
            shadowSprite,
            sortingLayerId,
            shadowSortingOrder,
            spriteLitMat
        );

        // Cấu hình NpcStoryVisibility: hiện từ Đêm 1 / Ngày 1, tự ẩn khi qua Ngày 2 (bà quản gia rời biệt thự)
        NpcStoryVisibility visibility = GetOrAddComponentWithUndo<NpcStoryVisibility>(npcRoot.gameObject);
        ConfigureNpcVisibility(
            visibility,
            requiredFlags: Array.Empty<string>(),
            hideWhenAnyFlagSet: new[] { Chapter1Director.FlagDaHoanThanhDem1, "Kham_Pha_Biet_Thu" },
            minDay: -1,
            maxDay: 1,
            facePlayerWhenNear: true,
            spriteDefaultFacesRight: true,
            primaryVisualRenderer: visualSR
        );

        report.AppendLine(
            $"- {roomSanhChinh.name}/{HousekeeperObjectName} ({(createdNew ? "tạo mới" : "cập nhật")}): " +
            $"pos=({npcRoot.localPosition.x:0.0}, {npcRoot.localPosition.y:0.0}), Sprite={(tempSprite != null ? tempSprite.name : "THIẾU")}, " +
            $"Shadow={(hasShadow ? "Có" : "Thiếu")}, facePlayer=true | " +
            $"Hiện: mặc định (maxDay=1) | Ẩn khi: [DaHoanThanhDem1, Kham_Pha_Biet_Thu]"
        );
    }

    // ================= 2. VÂN NGUYỆT BỊ SỐT (ROOM_PHONGNGU) =================

    private static bool SetupSickVanNguyetInBedroom(
        RoomNode roomPhongNgu,
        int sortingLayerId,
        int npcSortingOrder,
        Material spriteLitMat,
        StringBuilder report)
    {
        Transform npcRoot = FindDescendantByName(roomPhongNgu.transform, VanNguyetSickObjectName);
        if (npcRoot == null)
        {
            report.AppendLine($"- {roomPhongNgu.name}/{VanNguyetSickObjectName}: Không tìm thấy trong Scene.");
            return false;
        }

        // Đặt khớp vị trí giường cổ trên nền cắt ngang BG_PhongNgu
        Undo.RecordObject(npcRoot, $"Align {VanNguyetSickObjectName} to Bed");
        npcRoot.localPosition = VanNguyetBedRootLocalPos;
        npcRoot.localRotation = Quaternion.identity;
        npcRoot.localScale = Vector3.one;
        EditorUtility.SetDirty(npcRoot);

        // Giữ nguyên khối vuông placeholder trên root ở Alpha = 0 để chỉ hiển thị NpcVisual con
        SpriteRenderer rootSR = npcRoot.GetComponent<SpriteRenderer>();
        if (rootSR != null)
        {
            Undo.RecordObject(rootSR, $"Keep {VanNguyetSickObjectName} Root Placeholder Transparent");
            Color c = rootSR.color;
            c.a = 0f;
            rootSR.color = c;
            EditorUtility.SetDirty(rootSR);
        }

        // Bảo đảm BoxCollider2D trên Interact_VanNguyet_Sot kéo chạm sàn -3.9f để phím [E] hoạt động mượt
        ExtendColliderToFloor(npcRoot, roomPhongNgu);

        // Nạp Sprite tạm của Vân Nguyệt ốm yếu và đặt khớp thân giường
        Sprite tempSprite = LoadFirstAvailableSprite(VanNguyetSickTempSpritePath, VanNguyetFallbackPortraitPath);
        SpriteRenderer visualSR = SetupNpcVisualChild(
            npcRoot,
            tempSprite,
            sortingLayerId,
            npcSortingOrder,
            spriteLitMat,
            BedriddenNpcVisualHeight,
            alignBottomToRootOrigin: false,
            customLocalOffset: VanNguyetVisualBedOffset
        );

        // NPC đang nằm trên giường KHÔNG gắn ContactShadow (xóa nếu từng lỡ tạo)
        Transform existingShadow = npcRoot.Find(ContactShadowChildName);
        if (existingShadow != null)
        {
            Undo.DestroyObjectImmediate(existingShadow.gameObject);
        }

        // Cấu hình NpcStoryVisibility: hiện ở Ngày 4 khi bắt đầu tìm thuốc (Bat_Dau_Tim_Thuoc), ẩn sau khi vượt qua Ngày 4 / lũ quét
        NpcStoryVisibility visibility = GetOrAddComponentWithUndo<NpcStoryVisibility>(npcRoot.gameObject);
        ConfigureNpcVisibility(
            visibility,
            requiredFlags: new[] { "Bat_Dau_Tim_Thuoc" },
            hideWhenAnyFlagSet: new[] { "Vuot_Qua_Ngay4", "Main_Bi_Ngat" },
            minDay: -1,
            maxDay: -1,
            facePlayerWhenNear: false,
            spriteDefaultFacesRight: true,
            primaryVisualRenderer: visualSR
        );

        report.AppendLine(
            $"- {roomPhongNgu.name}/{VanNguyetSickObjectName} (cập nhật): " +
            $"pos=({npcRoot.localPosition.x:0.00}, {npcRoot.localPosition.y:0.00}), Sprite={(tempSprite != null ? tempSprite.name : "THIẾU")}, " +
            $"Shadow=Không (nằm giường), facePlayer=false | " +
            $"Hiện khi: [Bat_Dau_Tim_Thuoc] | Ẩn khi: [Vuot_Qua_Ngay4, Main_Bi_Ngat]"
        );

        return true;
    }

    // ================= HELPER DỰNG VISUAL, SHADOW & VISIBILITY (DRY) =================

    private static SpriteRenderer SetupNpcVisualChild(
        Transform npcRoot,
        Sprite sprite,
        int sortingLayerId,
        int sortingOrder,
        Material spriteLitMat,
        float targetHeight,
        bool alignBottomToRootOrigin,
        Vector3 customLocalOffset)
    {
        Transform visualTr = npcRoot.Find(NpcVisualChildName);
        if (visualTr == null)
        {
            GameObject visualGO = new GameObject(NpcVisualChildName);
            Undo.RegisterCreatedObjectUndo(visualGO, $"Create {npcRoot.name}/{NpcVisualChildName}");
            visualTr = visualGO.transform;
            visualTr.SetParent(npcRoot, false);
        }

        SpriteRenderer sr = GetOrAddComponentWithUndo<SpriteRenderer>(visualTr.gameObject);
        Undo.RecordObject(sr, $"Configure {npcRoot.name}/{NpcVisualChildName} SpriteRenderer");
        if (sprite != null)
        {
            sr.sprite = sprite;
        }
        sr.color = Color.white;
        sr.enabled = true;
        sr.sortingLayerID = sortingLayerId;
        sr.sortingOrder = sortingOrder;
        if (spriteLitMat != null)
        {
            sr.sharedMaterial = spriteLitMat;
        }
        EditorUtility.SetDirty(sr);

        // Tính tỉ lệ đồng đều khớp chiều cao mục tiêu và căn mép chân chuẩn xác về vạch sàn (không phụ thuộc Pivot sprite)
        float scale = 1f;
        float bottomAlignOffsetY = 0f;
        if (sr.sprite != null && sr.sprite.bounds.size.y > 0.0001f)
        {
            scale = targetHeight / sr.sprite.bounds.size.y;
            if (alignBottomToRootOrigin)
            {
                bottomAlignOffsetY = -sr.sprite.bounds.min.y * scale;
            }
        }

        Undo.RecordObject(visualTr, $"Transform {npcRoot.name}/{NpcVisualChildName}");
        visualTr.localRotation = Quaternion.identity;
        visualTr.localScale = new Vector3(scale, scale, 1f);
        visualTr.localPosition = new Vector3(customLocalOffset.x, customLocalOffset.y + bottomAlignOffsetY, 0f);
        EditorUtility.SetDirty(visualTr);

        return sr;
    }

    private static bool SetupContactShadowChild(
        Transform npcRoot,
        Sprite shadowSprite,
        int sortingLayerId,
        int shadowSortingOrder,
        Material spriteLitMat)
    {
        Transform shadowTr = npcRoot.Find(ContactShadowChildName);
        if (shadowTr == null)
        {
            GameObject shadowGO = new GameObject(ContactShadowChildName);
            Undo.RegisterCreatedObjectUndo(shadowGO, $"Create {npcRoot.name}/{ContactShadowChildName}");
            shadowTr = shadowGO.transform;
            shadowTr.SetParent(npcRoot, false);
        }

        Undo.RecordObject(shadowTr, $"Transform {npcRoot.name}/{ContactShadowChildName}");
        shadowTr.localPosition = ContactShadowLocalOffset;
        shadowTr.localRotation = Quaternion.identity;
        shadowTr.localScale = ContactShadowScale;
        EditorUtility.SetDirty(shadowTr);

        SpriteRenderer sr = GetOrAddComponentWithUndo<SpriteRenderer>(shadowTr.gameObject);
        Undo.RecordObject(sr, $"Configure {npcRoot.name}/{ContactShadowChildName} SpriteRenderer");
        if (shadowSprite != null)
        {
            sr.sprite = shadowSprite;
        }
        sr.color = Color.white;
        sr.enabled = true;
        sr.sortingLayerID = sortingLayerId;
        sr.sortingOrder = shadowSortingOrder;
        if (spriteLitMat != null)
        {
            sr.sharedMaterial = spriteLitMat;
        }
        EditorUtility.SetDirty(sr);

        return sr.sprite != null;
    }

    private static void ConfigureNpcVisibility(
        NpcStoryVisibility visibility,
        string[] requiredFlags,
        string[] hideWhenAnyFlagSet,
        int minDay,
        int maxDay,
        bool facePlayerWhenNear,
        bool spriteDefaultFacesRight,
        SpriteRenderer primaryVisualRenderer)
    {
        Undo.RecordObject(visibility, $"Configure NpcStoryVisibility on {visibility.name}");
        SerializedObject so = new SerializedObject(visibility);
        so.Update();

        WriteStringListProperty(so.FindProperty("requiredFlags"), requiredFlags);
        WriteStringListProperty(so.FindProperty("hideWhenAnyFlagSet"), hideWhenAnyFlagSet);

        SerializedProperty minDayProp = so.FindProperty("minDay");
        if (minDayProp != null) minDayProp.intValue = minDay;

        SerializedProperty maxDayProp = so.FindProperty("maxDay");
        if (maxDayProp != null) maxDayProp.intValue = maxDay;

        SerializedProperty faceProp = so.FindProperty("facePlayerWhenNear");
        if (faceProp != null) faceProp.boolValue = facePlayerWhenNear;

        SerializedProperty defaultRightProp = so.FindProperty("spriteDefaultFacesRight");
        if (defaultRightProp != null) defaultRightProp.boolValue = spriteDefaultFacesRight;

        SerializedProperty primarySRProp = so.FindProperty("primaryVisualRenderer");
        if (primarySRProp != null) primarySRProp.objectReferenceValue = primaryVisualRenderer;

        so.ApplyModifiedProperties();
        EditorUtility.SetDirty(visibility);
    }

    private static void ExtendColliderToFloor(Transform target, RoomNode room)
    {
        BoxCollider2D col = target.GetComponent<BoxCollider2D>();
        if (col == null) return;

        float signedScaleY = target.lossyScale.y;
        float absScaleY = Mathf.Abs(signedScaleY);
        if (absScaleY < 0.0001f) return;

        Undo.RecordObject(col, $"Extend {target.name} BoxCollider2D to Floor");
        col.isTrigger = true;

        float width = col.size.x < 0.2f ? 1.5f : col.size.x;
        const float baseHeight = 1.5f;
        float effectiveFloorLocalY = Mathf.Min(room.floorLocalY, CutawayFloorLocalY);
        float targetBottomWorldY = room.transform.position.y + effectiveFloorLocalY - FloorColliderMargin;
        float topWorldY = target.position.y + (baseHeight * 0.5f) * absScaleY;
        float currentBottomWorldY = target.position.y - (baseHeight * 0.5f) * absScaleY;

        if (currentBottomWorldY > targetBottomWorldY)
        {
            float newWorldHeight = topWorldY - targetBottomWorldY;
            float newCenterWorldY = (topWorldY + targetBottomWorldY) * 0.5f;
            col.size = new Vector2(width, newWorldHeight / absScaleY);
            col.offset = new Vector2(0f, (newCenterWorldY - target.position.y) / signedScaleY);
        }
        else
        {
            col.size = new Vector2(width, baseHeight);
            col.offset = Vector2.zero;
        }

        EditorUtility.SetDirty(col);
    }

    // ================= HÀM TIỆN ÍCH TRA CỨU & NẠP ASSET =================

    private static void ReadMainCharacterRenderBaseline(Scene activeScene, out int sortingLayerId, out int sortingOrder, out float baseHeight)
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

    private static RoomNode FindRoom(RoomNode[] allRooms, Scene activeScene, string objectName, string fallbackRoomId)
    {
        for (int i = 0; i < allRooms.Length; i++)
        {
            RoomNode room = allRooms[i];
            if (room == null || room.gameObject.scene != activeScene) continue;

            if (string.Equals(room.gameObject.name, objectName, StringComparison.OrdinalIgnoreCase)
                || string.Equals(room.RoomId, fallbackRoomId, StringComparison.OrdinalIgnoreCase))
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

        // Fallback cho file Texture2D nhập theo chế độ Multiple
        UnityEngine.Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(assetPath);
        for (int i = 0; i < subAssets.Length; i++)
        {
            if (subAssets[i] is Sprite subSprite)
            {
                return subSprite;
            }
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
