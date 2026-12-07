#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Công cụ Unity Editor đấu nối trọn bộ luồng dẫn Vân Nguyệt về Phòng Ngủ Đêm cúp điện &amp; khóa trình tự Hộp cầu chì:
/// 1) Dựng/cập nhật bản tĩnh Npc_VanNguyet tại Room_SanhChinh (dùng Sprite-Lit-Default, ContactShadow, BoxCollider2D Trigger,
///    Chapter1StoryInteractable(EscortVanNguyetBlackout)) và cấu hình NpcStoryVisibility tự ẩn khi có
///    Ch1_EscortingVanNguyet hoặc Ch1_EscortedVanNguyet (tránh phân thân 2 Vân Nguyệt).
/// 2) Cấu hình NpcStoryVisibility của Interact_VanNguyet_Sot tại Room_PhongNgu chỉ hiện khi đã có Ch1_EscortedVanNguyet
///    (ẩn khi đang Ch1_EscortingVanNguyet hoặc sau Ngày 4).
/// 3) Nối tham chiếu EscortFollowerController + mảng staticVanNguyetVisibilities vào Chapter1Director.
/// 4) Bật chặn Sequence Break (requireVanNguyetEscortedInBlackout = true) và nối Chapter1Director vào trigger FuseBox.
/// Hỗ trợ Undo, FindObjectsInactive.Include và chạy lặp lại nhiều lần không nhân đôi object.
/// </summary>
public static class WireVanNguyetEscortStoryUtility
{
    private const string UrpSpriteLitMaterialPath = "Packages/com.unity.render-pipelines.universal/Runtime/Materials/Sprite-Lit-Default.mat";
    private const string VanNguyetIdleSpritePath = "Assets/Art/Characters/NPCs/VanNguyet/NPC_VanNguyet_Idle.png";
    private const string ShadowSpritePath = "Assets/Art/Characters/MainCharacter/MainChar_Shadow.png";

    private const string RoomSanhChinhName = "Room_SanhChinh";
    private const string RoomSanhChinhId = "Ch1_SanhChinh";
    private const string RoomPhongNguName = "Room_PhongNgu";
    private const string RoomPhongNguId = "Ch1_PhongNgu";

    private const string HallVanNguyetName = "Npc_VanNguyet";
    private const string BedroomVanNguyetName = "Interact_VanNguyet_Sot";
    private const string VisualChildName = "NpcVisual";
    private const string ShadowChildName = "ContactShadow";
    private const string CharactersSortingLayerName = "Characters";

    private const float CutawayFloorLocalY = -3.9f;
    private const float FloorColliderMargin = 0.3f;
    private const float DefaultMainBaseHeight = 3.2f;
    private const float VanNguyetHeightRatio = 0.94f;
    private static readonly Vector3 HallVanNguyetLocalPos = new Vector3(1.8f, CutawayFloorLocalY, 0f);
    private static readonly Vector3 ContactShadowLocalOffset = new Vector3(0f, 0.02f, 0f);
    private static readonly Vector3 ContactShadowLocalScale = new Vector3(1.35f, 1.0f, 1f);

    [MenuItem("Vong Nguyet/Chapter 1/35. Wire VanNguyet Escort Story & FuseBox Gate", false, 35)]
    public static void WireVanNguyetEscortStoryAndFuseBoxGate()
    {
        Scene activeScene = EditorSceneManager.GetActiveScene();
        if (!activeScene.IsValid())
        {
            Debug.LogWarning("[WireVanNguyetEscortStoryUtility] Không có Scene hợp lệ nào đang mở.");
            return;
        }

        Chapter1Director director = FindInScene<Chapter1Director>(activeScene);
        EscortFollowerController escortFollower = FindInScene<EscortFollowerController>(activeScene);
        RoomNode[] allRooms = UnityEngine.Object.FindObjectsByType<RoomNode>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        RoomNode roomSanhChinh = FindRoom(allRooms, activeScene, RoomSanhChinhName, RoomSanhChinhId);
        RoomNode roomPhongNgu = FindRoom(allRooms, activeScene, RoomPhongNguName, RoomPhongNguId);

        ReadMainCharacterBaseline(activeScene, out int sortingLayerId, out int mainSortingOrder, out float mainBaseHeight);
        int npcSortingOrder = mainSortingOrder - 1;
        int shadowSortingOrder = mainSortingOrder - 2;

        Material spriteLitMat = LoadUrpSpriteLitMaterial();
        Sprite vanNguyetIdleSprite = AssetDatabase.LoadAssetAtPath<Sprite>(VanNguyetIdleSpritePath);
        Sprite shadowSprite = AssetDatabase.LoadAssetAtPath<Sprite>(ShadowSpritePath);

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Wire VanNguyet Escort Story & FuseBox Gate");
        int undoGroup = Undo.GetCurrentGroup();

        StringBuilder report = new StringBuilder(1024);
        report.AppendLine($"[WireVanNguyetEscortStoryUtility] Tổng kết đấu nối luồng dẫn Vân Nguyệt trên Scene '{activeScene.name}':");

        List<NpcStoryVisibility> staticVisibilities = new List<NpcStoryVisibility>(2);

        // 1. Dựng / cấu hình bản tĩnh Npc_VanNguyet tại Room_SanhChinh (phòng cũ) -> ẩn khi có Ch1_EscortingVanNguyet hoặc Ch1_EscortedVanNguyet
        if (roomSanhChinh != null)
        {
            NpcStoryVisibility hallVisibility = SetupOrUpdateHallVanNguyet(
                roomSanhChinh,
                sortingLayerId,
                npcSortingOrder,
                shadowSortingOrder,
                mainBaseHeight,
                spriteLitMat,
                vanNguyetIdleSprite,
                shadowSprite,
                out bool createdHallNpc
            );

            if (hallVisibility != null)
            {
                staticVisibilities.Add(hallVisibility);
                report.AppendLine(
                    $"- {roomSanhChinh.name}/{hallVisibility.name} ({(createdHallNpc ? "tạo mới" : "cập nhật")}): " +
                    $"NpcStoryVisibility ẩn khi [{Chapter1Director.FlagEscortingVanNguyet}, {Chapter1Director.FlagEscortedVanNguyet}, {Chapter1Director.FlagDaHoanThanhDem1}, Kham_Pha_Biet_Thu] | " +
                    $"Chapter1StoryInteractable=EscortVanNguyetBlackout."
                );
            }
        }
        else
        {
            report.AppendLine($"- Cảnh báo: Không tìm thấy '{RoomSanhChinhName}' trong Scene.");
        }

        // 2. Cấu hình NpcStoryVisibility của bản tĩnh Vân Nguyệt tại Room_PhongNgu -> hiện khi có Ch1_EscortedVanNguyet
        if (roomPhongNgu != null)
        {
            NpcStoryVisibility bedroomVisibility = ConfigureBedroomVanNguyetVisibility(roomPhongNgu, out string bedroomObjName);
            if (bedroomVisibility != null)
            {
                staticVisibilities.Add(bedroomVisibility);
                report.AppendLine(
                    $"- {roomPhongNgu.name}/{bedroomObjName}: NpcStoryVisibility bắt buộc [{Chapter1Director.FlagEscortedVanNguyet}], " +
                    $"ẩn khi [{Chapter1Director.FlagEscortingVanNguyet}, Vuot_Qua_Ngay4, Main_Bi_Ngat]."
                );
            }
            else
            {
                report.AppendLine($"- Cảnh báo: Không tìm thấy '{BedroomVanNguyetName}' trong '{roomPhongNgu.name}'.");
            }
        }
        else
        {
            report.AppendLine($"- Cảnh báo: Không tìm thấy '{RoomPhongNguName}' trong Scene.");
        }

        // 3. Nối EscortFollowerController + mảng staticVanNguyetVisibilities vào Chapter1Director
        if (director != null)
        {
            Undo.RecordObject(director, "Bind VanNguyet Escort Refs to Chapter1Director");
            SerializedObject dirSO = new SerializedObject(director);
            dirSO.Update();

            SerializedProperty followerProp = dirSO.FindProperty("escortFollower");
            if (followerProp != null)
            {
                followerProp.objectReferenceValue = escortFollower;
            }

            AssignObjectArray(dirSO.FindProperty("staticVanNguyetVisibilities"), staticVisibilities);
            dirSO.ApplyModifiedProperties();
            EditorUtility.SetDirty(director);

            report.AppendLine(
                $"- Chapter1Director ('{director.name}'): escortFollower={(escortFollower != null ? escortFollower.name : "THIẾU (chạy Menu 34 trước)")}, " +
                $"staticVanNguyetVisibilities={staticVisibilities.Count} đối tượng."
            );
        }
        else
        {
            report.AppendLine("- Cảnh báo: Không tìm thấy Chapter1Director trong Scene.");
        }

        // 4. Bật chặn phá trình tự (Sequence Break Gate) & nối Chapter1Director cho mọi trigger FuseBox trong Scene
        int wiredFuseTriggers = WireFuseBoxSequenceBreakGates(activeScene, director, report);
        if (wiredFuseTriggers == 0)
        {
            report.AppendLine("- Cảnh báo: Không tìm thấy Chapter1PuzzleInteractable (PuzzleType.FuseBox) trong Scene.");
        }

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(activeScene);

        report.Append("=> Hãy bấm Ctrl + S để lưu Scene!");
        Debug.Log(report.ToString());
    }

    // ================= 1. BẢN TĨNH VÂN NGUYỆT Ở SẢNH CHÍNH (PHÒNG CŨ) =================

    private static NpcStoryVisibility SetupOrUpdateHallVanNguyet(
        RoomNode roomSanhChinh,
        int sortingLayerId,
        int npcSortingOrder,
        int shadowSortingOrder,
        float mainBaseHeight,
        Material spriteLitMat,
        Sprite idleSprite,
        Sprite shadowSprite,
        out bool createdNew)
    {
        createdNew = false;

        // Tìm bản tĩnh hiện có theo nhiều tên gọi phổ biến để chống nhân đôi khi chạy lại
        Transform npcRoot = FindDescendantByAnyName(roomSanhChinh.transform, HallVanNguyetName, "NPC_VanNguyet_SanhChinh", "VanNguyet_SanhChinh");
        if (npcRoot == null)
        {
            GameObject go = new GameObject(HallVanNguyetName);
            Undo.RegisterCreatedObjectUndo(go, $"Create {RoomSanhChinhName}/{HallVanNguyetName}");
            npcRoot = go.transform;
            npcRoot.SetParent(roomSanhChinh.transform, false);
            createdNew = true;
        }

        Undo.RecordObject(npcRoot, "Position Hall VanNguyet on Floor");
        npcRoot.localPosition = HallVanNguyetLocalPos;
        npcRoot.localRotation = Quaternion.identity;
        npcRoot.localScale = Vector3.one;
        EditorUtility.SetDirty(npcRoot);

        // Tính chiều cao khớp 94% MainCharacter trong Room_SanhChinh
        float roomCharScale = roomSanhChinh.characterScale > 0.05f ? roomSanhChinh.characterScale : 0.85f;
        float targetHeight = mainBaseHeight * roomCharScale * VanNguyetHeightRatio;

        SpriteRenderer visualSR = SetupVisualChild(npcRoot, idleSprite, sortingLayerId, npcSortingOrder, spriteLitMat, targetHeight);
        SetupContactShadowChild(npcRoot, shadowSprite, sortingLayerId, shadowSortingOrder, spriteLitMat);

        // Dựng BoxCollider2D Trigger chạm sàn để bấm [E] hoặc Click chuột trực tiếp kích hoạt thoại dẫn đường
        BoxCollider2D boxCol = GetOrAddComponentWithUndo<BoxCollider2D>(npcRoot.gameObject);
        Undo.RecordObject(boxCol, "Configure Hall VanNguyet BoxCollider2D");
        boxCol.isTrigger = true;
        float colHeight = Mathf.Max(2.2f, targetHeight * 0.82f + FloorColliderMargin);
        float colCenterY = (targetHeight * 0.82f - FloorColliderMargin) * 0.5f;
        boxCol.size = new Vector2(1.5f, colHeight);
        boxCol.offset = new Vector2(0f, colCenterY);
        EditorUtility.SetDirty(boxCol);

        // Gắn Chapter1StoryInteractable(EscortVanNguyetBlackout) để tái sử dụng trọn bộ hệ thống [E] + Point-and-Click
        Chapter1StoryInteractable interactable = GetOrAddComponentWithUndo<Chapter1StoryInteractable>(npcRoot.gameObject);
        Undo.RecordObject(interactable, "Configure Hall VanNguyet Escort Interactable");
        SerializedObject interSO = new SerializedObject(interactable);
        interSO.Update();

        SerializedProperty actionProp = interSO.FindProperty("storyAction");
        if (actionProp != null) actionProp.enumValueIndex = (int)StoryInteractAction.EscortVanNguyetBlackout;

        SerializedProperty promptProp = interSO.FindProperty("customPromptLabel");
        if (promptProp != null) promptProp.stringValue = "Trò chuyện với Vân Nguyệt";

        SerializedProperty priorityProp = interSO.FindProperty("interactionPriority");
        if (priorityProp != null) priorityProp.intValue = 8;

        SerializedProperty allowClickProp = interSO.FindProperty("allowDirectClickOrTouch");
        if (allowClickProp != null) allowClickProp.boolValue = true;

        interSO.ApplyModifiedProperties();
        EditorUtility.SetDirty(interactable);

        // Cấu hình NpcStoryVisibility: hiện ở Ngày 1/Đêm cúp điện, tự ẩn ngay khi Ch1_EscortingVanNguyet hoặc Ch1_EscortedVanNguyet bật
        NpcStoryVisibility visibility = GetOrAddComponentWithUndo<NpcStoryVisibility>(npcRoot.gameObject);
        ConfigureNpcVisibility(
            visibility,
            requiredFlags: Array.Empty<string>(),
            hideWhenAnyFlagSet: new[]
            {
                Chapter1Director.FlagEscortingVanNguyet,
                Chapter1Director.FlagEscortedVanNguyet,
                Chapter1Director.FlagDaHoanThanhDem1,
                "Kham_Pha_Biet_Thu"
            },
            minDay: -1,
            maxDay: 1,
            facePlayerWhenNear: true,
            spriteDefaultFacesRight: false, // NPC_VanNguyet_Idle.png quay sang trái
            primaryVisualRenderer: visualSR
        );

        return visibility;
    }

    // ================= 2. BẢN TĨNH VÂN NGUYỆT Ở PHÒNG NGỦ =================

    private static NpcStoryVisibility ConfigureBedroomVanNguyetVisibility(RoomNode roomPhongNgu, out string objectName)
    {
        objectName = string.Empty;

        Transform bedroomNpc = FindDescendantByAnyName(roomPhongNgu.transform, BedroomVanNguyetName, HallVanNguyetName);
        if (bedroomNpc == null)
        {
            NpcPoseStateController poseCtrl = roomPhongNgu.GetComponentInChildren<NpcPoseStateController>(true);
            if (poseCtrl != null)
            {
                bedroomNpc = poseCtrl.transform;
            }
        }

        if (bedroomNpc == null)
        {
            return null;
        }

        objectName = bedroomNpc.name;
        NpcStoryVisibility visibility = GetOrAddComponentWithUndo<NpcStoryVisibility>(bedroomNpc.gameObject);

        SpriteRenderer visualSR = null;
        Transform visualTr = bedroomNpc.Find(VisualChildName);
        if (visualTr != null)
        {
            visualSR = visualTr.GetComponent<SpriteRenderer>();
        }

        // Chỉ hiện bản tĩnh trong Room_PhongNgu khi đã đưa Vân Nguyệt vào phòng (Ch1_EscortedVanNguyet)
        // và đảm bảo ẩn nếu cờ Ch1_EscortingVanNguyet còn bật hoặc đã qua Ngày 4 / lũ quét
        ConfigureNpcVisibility(
            visibility,
            requiredFlags: new[] { Chapter1Director.FlagEscortedVanNguyet },
            hideWhenAnyFlagSet: new[]
            {
                Chapter1Director.FlagEscortingVanNguyet,
                "Vuot_Qua_Ngay4",
                "Main_Bi_Ngat"
            },
            minDay: -1,
            maxDay: -1,
            facePlayerWhenNear: false,
            spriteDefaultFacesRight: false,
            primaryVisualRenderer: visualSR
        );

        return visibility;
    }

    // ================= 3. CHẶN SEQUENCE BREAK TẠI HỘP CẦU CHÌ =================

    private static int WireFuseBoxSequenceBreakGates(Scene activeScene, Chapter1Director director, StringBuilder report)
    {
        Chapter1PuzzleInteractable[] puzzles = UnityEngine.Object.FindObjectsByType<Chapter1PuzzleInteractable>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None
        );

        int count = 0;
        for (int i = 0; i < puzzles.Length; i++)
        {
            Chapter1PuzzleInteractable puzzle = puzzles[i];
            if (puzzle == null || puzzle.gameObject.scene != activeScene) continue;

            SerializedObject so = new SerializedObject(puzzle);
            so.Update();

            SerializedProperty typeProp = so.FindProperty("puzzleType");
            if (typeProp == null || typeProp.enumValueIndex != (int)Chapter1PuzzleInteractable.PuzzleType.FuseBox)
            {
                continue;
            }

            Undo.RecordObject(puzzle, $"Wire FuseBox Escort Gate on {puzzle.name}");

            SerializedProperty reqProp = so.FindProperty("requireVanNguyetEscortedInBlackout");
            if (reqProp != null) reqProp.boolValue = true;

            SerializedProperty dirProp = so.FindProperty("chapter1Director");
            if (dirProp != null) dirProp.objectReferenceValue = director;

            so.ApplyModifiedProperties();
            EditorUtility.SetDirty(puzzle);

            report.AppendLine(
                $"- FuseBox Trigger '{puzzle.name}': requireVanNguyetEscortedInBlackout=true, " +
                $"chapter1Director={(director != null ? director.name : "fallback Instance")}."
            );
            count++;
        }

        return count;
    }

    // ================= HELPER DỰNG VISUAL, SHADOW & SERIALIZED =================

    private static SpriteRenderer SetupVisualChild(
        Transform npcRoot,
        Sprite sprite,
        int sortingLayerId,
        int sortingOrder,
        Material spriteLitMat,
        float targetHeight)
    {
        Transform visualTr = npcRoot.Find(VisualChildName);
        if (visualTr == null)
        {
            GameObject visualGO = new GameObject(VisualChildName);
            Undo.RegisterCreatedObjectUndo(visualGO, $"Create {npcRoot.name}/{VisualChildName}");
            visualTr = visualGO.transform;
            visualTr.SetParent(npcRoot, false);
        }

        SpriteRenderer sr = GetOrAddComponentWithUndo<SpriteRenderer>(visualTr.gameObject);
        Undo.RecordObject(sr, $"Configure {npcRoot.name}/{VisualChildName} SpriteRenderer");
        if (sprite != null) sr.sprite = sprite;
        sr.color = Color.white;
        sr.enabled = true;
        sr.sortingLayerID = sortingLayerId;
        sr.sortingOrder = sortingOrder;
        if (spriteLitMat != null) sr.sharedMaterial = spriteLitMat;
        EditorUtility.SetDirty(sr);

        float scale = 1f;
        float bottomAlignOffsetY = 0f;
        if (sr.sprite != null && sr.sprite.bounds.size.y > 0.0001f)
        {
            scale = targetHeight / sr.sprite.bounds.size.y;
            bottomAlignOffsetY = -sr.sprite.bounds.min.y * scale;
        }

        Undo.RecordObject(visualTr, $"Transform {npcRoot.name}/{VisualChildName}");
        visualTr.localPosition = new Vector3(0f, bottomAlignOffsetY, 0f);
        visualTr.localRotation = Quaternion.identity;
        visualTr.localScale = new Vector3(scale, scale, 1f);
        EditorUtility.SetDirty(visualTr);

        return sr;
    }

    private static void SetupContactShadowChild(
        Transform npcRoot,
        Sprite shadowSprite,
        int sortingLayerId,
        int shadowSortingOrder,
        Material spriteLitMat)
    {
        Transform shadowTr = npcRoot.Find(ShadowChildName);
        if (shadowTr == null)
        {
            GameObject shadowGO = new GameObject(ShadowChildName);
            Undo.RegisterCreatedObjectUndo(shadowGO, $"Create {npcRoot.name}/{ShadowChildName}");
            shadowTr = shadowGO.transform;
            shadowTr.SetParent(npcRoot, false);
        }

        Undo.RecordObject(shadowTr, $"Transform {npcRoot.name}/{ShadowChildName}");
        shadowTr.localPosition = ContactShadowLocalOffset;
        shadowTr.localRotation = Quaternion.identity;
        shadowTr.localScale = ContactShadowLocalScale;
        EditorUtility.SetDirty(shadowTr);

        SpriteRenderer sr = GetOrAddComponentWithUndo<SpriteRenderer>(shadowTr.gameObject);
        Undo.RecordObject(sr, $"Configure {npcRoot.name}/{ShadowChildName} SpriteRenderer");
        if (shadowSprite != null) sr.sprite = shadowSprite;
        sr.color = Color.white;
        sr.enabled = true;
        sr.sortingLayerID = sortingLayerId;
        sr.sortingOrder = shadowSortingOrder;
        if (spriteLitMat != null) sr.sharedMaterial = spriteLitMat;
        EditorUtility.SetDirty(sr);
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

        WriteStringList(so.FindProperty("requiredFlags"), requiredFlags);
        WriteStringList(so.FindProperty("hideWhenAnyFlagSet"), hideWhenAnyFlagSet);

        SerializedProperty minDayProp = so.FindProperty("minDay");
        if (minDayProp != null) minDayProp.intValue = minDay;

        SerializedProperty maxDayProp = so.FindProperty("maxDay");
        if (maxDayProp != null) maxDayProp.intValue = maxDay;

        SerializedProperty faceProp = so.FindProperty("facePlayerWhenNear");
        if (faceProp != null) faceProp.boolValue = facePlayerWhenNear;

        SerializedProperty defaultRightProp = so.FindProperty("spriteDefaultFacesRight");
        if (defaultRightProp != null) defaultRightProp.boolValue = spriteDefaultFacesRight;

        if (primaryVisualRenderer != null)
        {
            SerializedProperty primaryProp = so.FindProperty("primaryVisualRenderer");
            if (primaryProp != null) primaryProp.objectReferenceValue = primaryVisualRenderer;
        }

        so.ApplyModifiedProperties();
        EditorUtility.SetDirty(visibility);
    }

    private static void ReadMainCharacterBaseline(Scene activeScene, out int sortingLayerId, out int mainSortingOrder, out float mainBaseHeight)
    {
        int charactersLayerId = SortingLayer.NameToID(CharactersSortingLayerName);
        sortingLayerId = charactersLayerId;
        mainSortingOrder = 10;
        mainBaseHeight = DefaultMainBaseHeight;

        PlayerController player = FindInScene<PlayerController>(activeScene);
        if (player == null) return;

        SpriteRenderer sr = player.GetComponent<SpriteRenderer>();
        if (sr == null) sr = player.GetComponentInChildren<SpriteRenderer>(true);
        if (sr == null) return;

        mainSortingOrder = sr.sortingOrder;
        if (!SortingLayer.IsValid(charactersLayerId))
        {
            sortingLayerId = sr.sortingLayerID;
        }

        if (sr.sprite != null && sr.sprite.bounds.size.y > 0.1f)
        {
            mainBaseHeight = sr.sprite.bounds.size.y;
        }
    }

    private static T FindInScene<T>(Scene activeScene) where T : Component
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

    private static Transform FindDescendantByAnyName(Transform root, params string[] names)
    {
        if (root == null || names == null) return null;

        Transform[] all = root.GetComponentsInChildren<Transform>(true);
        for (int n = 0; n < names.Length; n++)
        {
            string target = names[n];
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && string.Equals(all[i].name, target, StringComparison.OrdinalIgnoreCase))
                {
                    return all[i];
                }
            }
        }
        return null;
    }

    private static T GetOrAddComponentWithUndo<T>(GameObject target) where T : Component
    {
        T existing = target.GetComponent<T>();
        return existing != null ? existing : Undo.AddComponent<T>(target);
    }

    private static void WriteStringList(SerializedProperty listProp, string[] values)
    {
        if (listProp == null || !listProp.isArray) return;

        int count = values != null ? values.Length : 0;
        listProp.arraySize = count;
        for (int i = 0; i < count; i++)
        {
            listProp.GetArrayElementAtIndex(i).stringValue = values[i] ?? string.Empty;
        }
    }

    private static void AssignObjectArray<T>(SerializedProperty arrayProp, List<T> values) where T : UnityEngine.Object
    {
        if (arrayProp == null || !arrayProp.isArray) return;

        int count = values != null ? values.Count : 0;
        arrayProp.arraySize = count;
        for (int i = 0; i < count; i++)
        {
            arrayProp.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        }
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
