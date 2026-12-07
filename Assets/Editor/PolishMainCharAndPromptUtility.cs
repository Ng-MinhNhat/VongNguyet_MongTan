#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Công cụ Unity Editor tinh chỉnh đồng bộ cảm giác hình ảnh 2D Side-Scrolling kiểu Detention:
/// - Chuẩn hóa TextureImporter cho MainChar_Shadow.png (PPU = 100) và gắn bóng chân ContactShadow dưới MainCharacter.
/// - Cập nhật bộ characterScale & floorLocalY cân đối trên 6 phòng nội thất (kể cả phòng đang ẩn) và đồng bộ Y cho toàn bộ Spawn_*.
/// - Áp dụng giao diện thanh mảnh, nền bán trong suốt (#12100E alpha 0.58) và đẩy cao vị trí trên đầu nhân vật cho InteractionPromptCanvas.
/// </summary>
public static class PolishMainCharAndPromptUtility
{
    private const string ShadowSpritePath = "Assets/Art/Characters/MainCharacter/MainChar_Shadow.png";
    private const string UrpSpriteLitMaterialPath = "Packages/com.unity.render-pipelines.universal/Runtime/Materials/Sprite-Lit-Default.mat";
    private const string ContactShadowChildName = "ContactShadow";
    private const string PromptPillName = "InteractionPromptPill";

    private static readonly Vector3 ContactShadowLocalPos = new Vector3(0f, 0.05f, 0f);
    private static readonly Vector3 ContactShadowLocalScale = new Vector3(1.1f, 0.45f, 1f);

    // Bảng màu khung gợi ý [E] thanh mảnh, bán trong suốt kiểu Detention (không che nhân vật)
    private static readonly Color PromptBgColor = new Color(0.07058824f, 0.06274510f, 0.05490196f, 0.58f);  // #12100E @ alpha 0.58
    private static readonly Color PromptOutlineColor = new Color(0.8470588f, 0.6941176f, 0.4235294f, 0.45f); // Vàng đồng mảnh @ alpha 0.45
    private static readonly Color PromptTextColor = new Color(0.9490196f, 0.9098039f, 0.8352941f, 1.00f);    // Trắng ngà #F2E8D5
    private const string PromptKeyHighlightHex = "E8C27A";                                                    // Phím [E] vàng nhạt
    private const float PromptFontSize = 21f;
    private const float PromptAboveHeadPadding = 0.45f;

    private readonly struct InteriorRoomPolishSpec
    {
        public readonly string RoomObjectName;
        public readonly string FallbackRoomId;
        public readonly float CharacterScale;
        public readonly float FloorLocalY;

        public InteriorRoomPolishSpec(string roomObjectName, string fallbackRoomId, float characterScale, float floorLocalY)
        {
            RoomObjectName = roomObjectName;
            FallbackRoomId = fallbackRoomId;
            CharacterScale = characterScale;
            FloorLocalY = floorLocalY;
        }
    }

    // Tỉ lệ chiều cao nhân vật (~65-70% cửa) và cao độ mặt sàn chuẩn cho 6 phòng nội thất
    private static readonly InteriorRoomPolishSpec[] InteriorRoomSpecs =
    {
        new InteriorRoomPolishSpec("Room_SanhChinh",  "Ch1_SanhChinh",  1.25f, -4.0f),
        new InteriorRoomPolishSpec("Room_HanhLang",   "Ch1_HanhLang",   1.30f, -3.7f),
        new InteriorRoomPolishSpec("Room_PhongNgu",   "Ch1_PhongNgu",   1.35f, -3.6f),
        new InteriorRoomPolishSpec("Room_PhongCoChu", "Ch1_PhongCoChu", 1.35f, -3.6f),
        new InteriorRoomPolishSpec("Room_PhongKho",   "Ch1_PhongKho",   1.40f, -3.7f),
        new InteriorRoomPolishSpec("Room_PhongYTe",   "Ch1_PhongYTe",   1.40f, -3.7f)
    };

    [MenuItem("Vong Nguyet/Art/17. Polish MainChar Scale, Floor, Shadow & Prompt UI", false, 17)]
    public static void PolishMainCharScaleFloorShadowAndPromptUI()
    {
        Scene activeScene = EditorSceneManager.GetActiveScene();
        if (!activeScene.IsValid())
        {
            Debug.LogWarning("[PolishMainCharAndPromptUtility] Không có Scene hợp lệ nào đang mở.");
            return;
        }

        // 1. Cấu hình TextureImporter cho MainChar_Shadow.png (Sprite Single, Alpha Is Transparency, PPU = 100)
        Sprite shadowSprite = ConfigureAndLoadShadowSprite();

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Polish MainChar Scale, Floor, Shadow & Prompt UI");
        int undoGroup = Undo.GetCurrentGroup();

        // 2. Gắn hoặc cập nhật ContactShadow dưới MainCharacter (không nhân đôi, nằm dưới chân trên nền)
        bool shadowApplied = EnsureContactShadowOnMainCharacter(activeScene, shadowSprite, out string shadowNote);

        // 3. Cập nhật characterScale, floorLocalY và đồng bộ Y cho toàn bộ Spawn_* trong 6 phòng nội thất
        int roomsUpdated = UpdateInteriorRoomsAndSpawns(activeScene, out int spawnsSynced, out List<string> missingRooms);

        // 4. Áp dụng giao diện thanh mảnh bán trong suốt & đẩy vị trí lên trên đỉnh đầu cho InteractionPromptCanvas
        bool promptPolished = PolishInteractionPromptUIInScene(activeScene, out string promptNote);

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(activeScene);

        string missingNote = missingRooms.Count > 0
            ? $"\n- Phòng không tìm thấy ({missingRooms.Count}): {string.Join(", ", missingRooms)}"
            : string.Empty;

        Debug.Log(
            $"[PolishMainCharAndPromptUtility] Hoàn tất tinh chỉnh trên Scene '{activeScene.name}':\n" +
            $"- ContactShadow dưới MainCharacter: {(shadowApplied ? shadowNote : $"CHƯA GẮN ({shadowNote})")}\n" +
            $"- 6 phòng nội thất (characterScale & floorLocalY): đã cập nhật {roomsUpdated}/{InteriorRoomSpecs.Length} phòng.\n" +
            $"- Spawn_* đồng bộ theo floorLocalY mới (giữ nguyên X): {spawnsSynced} điểm spawn.\n" +
            $"- InteractionPromptCanvas: {(promptPolished ? promptNote : $"KHÔNG TÌM THẤY ({promptNote})")}" +
            missingNote +
            "\n=> Hãy bấm Ctrl + S để lưu Scene!"
        );
    }

    // ================= 1. CẤU HÌNH MAINCHAR_SHADOW.PNG & GẮN CONTACTSHADOW =================

    private static Sprite ConfigureAndLoadShadowSprite()
    {
        AssetDatabase.Refresh();
        TextureImporter importer = AssetImporter.GetAtPath(ShadowSpritePath) as TextureImporter;
        if (importer == null)
        {
            Debug.LogWarning($"[PolishMainCharAndPromptUtility] Không tìm thấy '{ShadowSpritePath}'.");
            return null;
        }

        bool needsReimport = false;
        if (importer.textureType != TextureImporterType.Sprite) { importer.textureType = TextureImporterType.Sprite; needsReimport = true; }
        if (importer.spriteImportMode != SpriteImportMode.Single) { importer.spriteImportMode = SpriteImportMode.Single; needsReimport = true; }
        if (!importer.alphaIsTransparency) { importer.alphaIsTransparency = true; needsReimport = true; }
        if (importer.mipmapEnabled) { importer.mipmapEnabled = false; needsReimport = true; }
        if (importer.filterMode != FilterMode.Bilinear) { importer.filterMode = FilterMode.Bilinear; needsReimport = true; }
        if (!Mathf.Approximately(importer.spritePixelsPerUnit, 100f)) { importer.spritePixelsPerUnit = 100f; needsReimport = true; }

        if (needsReimport)
        {
            importer.SaveAndReimport();
        }

        return AssetDatabase.LoadAssetAtPath<Sprite>(ShadowSpritePath);
    }

    private static bool EnsureContactShadowOnMainCharacter(Scene activeScene, Sprite shadowSprite, out string note)
    {
        PlayerController player = FindPlayerInScene(activeScene);
        if (player == null)
        {
            note = "không tìm thấy PlayerController trong Scene";
            return false;
        }

        if (shadowSprite == null)
        {
            note = $"chưa nạp được Sprite '{ShadowSpritePath}'";
            return false;
        }

        SpriteRenderer playerSR = player.GetComponent<SpriteRenderer>();
        if (playerSR == null)
        {
            playerSR = player.GetComponentInChildren<SpriteRenderer>(true);
        }

        Transform shadowTransform = player.transform.Find(ContactShadowChildName);
        if (shadowTransform == null)
        {
            GameObject shadowGO = new GameObject(ContactShadowChildName);
            Undo.RegisterCreatedObjectUndo(shadowGO, "Create ContactShadow");
            shadowTransform = shadowGO.transform;
            shadowTransform.SetParent(player.transform, false);
        }
        else
        {
            Undo.RecordObject(shadowTransform, "Update ContactShadow Transform");
        }

        shadowTransform.localPosition = ContactShadowLocalPos;
        shadowTransform.localRotation = Quaternion.identity;
        shadowTransform.localScale = ContactShadowLocalScale;

        SpriteRenderer shadowSR = shadowTransform.GetComponent<SpriteRenderer>();
        if (shadowSR == null)
        {
            shadowSR = Undo.AddComponent<SpriteRenderer>(shadowTransform.gameObject);
        }

        Undo.RecordObject(shadowSR, "Configure ContactShadow SpriteRenderer");
        shadowSR.sprite = shadowSprite;
        shadowSR.color = Color.white;

        // Đặt cùng Sorting Layer với MainCharacter nhưng sortingOrder nhỏ hơn 1 để nằm ngay dưới lòng bàn chân và trên tranh nền
        if (playerSR != null)
        {
            shadowSR.sortingLayerID = playerSR.sortingLayerID;
            shadowSR.sortingOrder = playerSR.sortingOrder - 1;
        }
        else
        {
            shadowSR.sortingLayerName = "Characters";
            shadowSR.sortingOrder = -1;
        }

        Material spriteLitMat = LoadUrpSpriteLitMaterial();
        if (spriteLitMat != null)
        {
            shadowSR.sharedMaterial = spriteLitMat;
        }

        EditorUtility.SetDirty(shadowTransform);
        EditorUtility.SetDirty(shadowSR);

        note = $"pos={ContactShadowLocalPos}, scale={ContactShadowLocalScale}, Layer='{shadowSR.sortingLayerName}', Order={shadowSR.sortingOrder} (Sprite-Lit-Default)";
        return true;
    }

    // ================= 2. CẬP NHẬT 6 PHÒNG NỘI THẤT & ĐỒNG BỘ SPAWN_* =================

    private static int UpdateInteriorRoomsAndSpawns(Scene activeScene, out int totalSpawnsSynced, out List<string> missingRooms)
    {
        RoomNode[] allRooms = UnityEngine.Object.FindObjectsByType<RoomNode>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        int updatedRooms = 0;
        totalSpawnsSynced = 0;
        missingRooms = new List<string>();

        for (int i = 0; i < InteriorRoomSpecs.Length; i++)
        {
            InteriorRoomPolishSpec spec = InteriorRoomSpecs[i];
            RoomNode room = FindMatchingRoom(allRooms, activeScene, spec);
            if (room == null)
            {
                missingRooms.Add(spec.RoomObjectName);
                continue;
            }

            Undo.RecordObject(room, $"Polish RoomNode {room.name}");
            room.characterScale = spec.CharacterScale;
            room.floorLocalY = spec.FloorLocalY;
            EditorUtility.SetDirty(room);
            updatedRooms++;

            // Đồng bộ tọa độ localPosition.y của toàn bộ Spawn_* trong phòng theo floorLocalY mới (giữ nguyên X và Z)
            HashSet<Transform> syncedSpawns = new HashSet<Transform>();
            Transform[] descendants = room.GetComponentsInChildren<Transform>(true);
            for (int d = 0; d < descendants.Length; d++)
            {
                Transform tr = descendants[d];
                if (tr == null || tr == room.transform) continue;
                if (!tr.name.StartsWith("Spawn_", StringComparison.OrdinalIgnoreCase)) continue;

                SyncSpawnTransformY(tr, room.transform, spec.FloorLocalY, syncedSpawns);
            }

            // Quét thêm danh sách SpawnPoints đã đăng ký trên RoomNode phòng trường hợp có điểm spawn đặt tên khác
            if (room.SpawnPoints != null)
            {
                for (int s = 0; s < room.SpawnPoints.Count; s++)
                {
                    RoomSpawnPoint sp = room.SpawnPoints[s];
                    if (sp != null && sp.point != null && sp.point != room.transform)
                    {
                        SyncSpawnTransformY(sp.point, room.transform, spec.FloorLocalY, syncedSpawns);
                    }
                }
            }

            totalSpawnsSynced += syncedSpawns.Count;
        }

        return updatedRooms;
    }

    private static void SyncSpawnTransformY(Transform spawnTransform, Transform roomTransform, float targetFloorLocalY, HashSet<Transform> syncedSet)
    {
        if (spawnTransform == null || syncedSet.Contains(spawnTransform))
        {
            return;
        }

        Undo.RecordObject(spawnTransform, $"Sync Spawn Y on {spawnTransform.name}");
        if (spawnTransform.parent == roomTransform)
        {
            Vector3 localPos = spawnTransform.localPosition;
            spawnTransform.localPosition = new Vector3(localPos.x, targetFloorLocalY, localPos.z);
        }
        else
        {
            // Trường hợp điểm spawn lồng sâu thêm 1 cấp con -> đồng bộ theo World Y của mặt sàn
            Vector3 worldPos = spawnTransform.position;
            spawnTransform.position = new Vector3(worldPos.x, roomTransform.position.y + targetFloorLocalY, worldPos.z);
        }

        EditorUtility.SetDirty(spawnTransform);
        syncedSet.Add(spawnTransform);
    }

    // ================= 3. TINH CHỈNH GIAO DIỆN INTERACTION PROMPT CANVAS =================

    private static bool PolishInteractionPromptUIInScene(Scene activeScene, out string note)
    {
        InteractionPromptUI promptUI = FindPromptUIInScene(activeScene);
        if (promptUI == null)
        {
            note = "hãy chạy Menu 8 (Fix Interactables Sorting & Highlight) trước để tạo InteractionPromptCanvas";
            return false;
        }

        Undo.RecordObject(promptUI, "Polish InteractionPromptUI Settings");
        SerializedObject promptSO = new SerializedObject(promptUI);
        promptSO.Update();

        // Ép chế độ neo phía trên đỉnh đầu nhân vật (AbovePlayer) với khoảng đệm 0.45f và màu phím [E] #E8C27A
        SerializedProperty anchorModeProp = promptSO.FindProperty("anchorMode");
        if (anchorModeProp != null) anchorModeProp.enumValueIndex = (int)InteractionPromptUI.PromptAnchorMode.AbovePlayer;

        SerializedProperty aboveHeadProp = promptSO.FindProperty("aboveHeadPadding");
        if (aboveHeadProp != null) aboveHeadProp.floatValue = PromptAboveHeadPadding;

        SerializedProperty aboveColliderProp = promptSO.FindProperty("aboveColliderPadding");
        if (aboveColliderProp != null) aboveColliderProp.floatValue = PromptAboveHeadPadding;

        SerializedProperty keyHexProp = promptSO.FindProperty("keyHighlightHex");
        if (keyHexProp != null) keyHexProp.stringValue = PromptKeyHighlightHex;

        SerializedProperty edgePaddingProp = promptSO.FindProperty("screenEdgePadding");
        if (edgePaddingProp != null) edgePaddingProp.floatValue = 28f;

        GameObject pillGO = promptSO.FindProperty("promptRoot")?.objectReferenceValue as GameObject;
        TMP_Text promptText = promptSO.FindProperty("promptText")?.objectReferenceValue as TMP_Text;
        promptSO.ApplyModifiedProperties();
        EditorUtility.SetDirty(promptUI);

        if (pillGO == null)
        {
            Transform pillTr = promptUI.transform.Find(PromptPillName);
            if (pillTr != null) pillGO = pillTr.gameObject;
        }

        if (pillGO != null)
        {
            // Nền đen nâu tối #12100E bán trong suốt Alpha 0.58f
            Image pillBg = pillGO.GetComponent<Image>();
            if (pillBg != null)
            {
                Undo.RecordObject(pillBg, "Polish Prompt Pill Background");
                pillBg.color = PromptBgColor;
                pillBg.raycastTarget = false;
                EditorUtility.SetDirty(pillBg);
            }

            // Viền vàng đồng mảnh Alpha 0.45f
            Outline pillOutline = pillGO.GetComponent<Outline>();
            if (pillOutline == null)
            {
                pillOutline = Undo.AddComponent<Outline>(pillGO);
            }
            Undo.RecordObject(pillOutline, "Polish Prompt Pill Outline");
            pillOutline.effectColor = PromptOutlineColor;
            pillOutline.effectDistance = new Vector2(1.2f, -1.2f);
            EditorUtility.SetDirty(pillOutline);

            // Padding thanh mảnh gọn gàng (trên/dưới 8px, trái/phải 18px)
            HorizontalLayoutGroup layout = pillGO.GetComponent<HorizontalLayoutGroup>();
            if (layout != null)
            {
                Undo.RecordObject(layout, "Polish Prompt Pill Padding");
                layout.padding = new RectOffset(18, 18, 8, 8);
                layout.childAlignment = TextAnchor.MiddleCenter;
                EditorUtility.SetDirty(layout);
            }

            if (promptText == null)
            {
                promptText = pillGO.GetComponentInChildren<TMP_Text>(true);
            }
        }

        if (promptText != null)
        {
            Undo.RecordObject(promptText, "Polish Prompt Text Style");
            promptText.fontSize = PromptFontSize;
            promptText.color = PromptTextColor;
            promptText.text = $"<color=#{PromptKeyHighlightHex}>[E]</color> Tương tác";
            promptText.raycastTarget = false;
            EditorUtility.SetDirty(promptText);
        }

        note = $"nền #12100E (Alpha 0.58), viền vàng đồng (Alpha 0.45), padding 18x8px, font {PromptFontSize:0}px #F2E8D5, [E] #{PromptKeyHighlightHex}, neo AbovePlayer (+{PromptAboveHeadPadding:0.00}f trên đỉnh đầu)";
        return true;
    }

    // ================= HÀM TIỆN ÍCH NỘI BỘ =================

    private static PlayerController FindPlayerInScene(Scene activeScene)
    {
        PlayerController[] players = UnityEngine.Object.FindObjectsByType<PlayerController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < players.Length; i++)
        {
            if (players[i] != null && players[i].gameObject.scene == activeScene)
            {
                return players[i];
            }
        }
        return null;
    }

    private static InteractionPromptUI FindPromptUIInScene(Scene activeScene)
    {
        InteractionPromptUI[] prompts = UnityEngine.Object.FindObjectsByType<InteractionPromptUI>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < prompts.Length; i++)
        {
            if (prompts[i] != null && prompts[i].gameObject.scene == activeScene)
            {
                return prompts[i];
            }
        }
        return null;
    }

    private static RoomNode FindMatchingRoom(RoomNode[] allRooms, Scene activeScene, InteriorRoomPolishSpec spec)
    {
        for (int i = 0; i < allRooms.Length; i++)
        {
            RoomNode room = allRooms[i];
            if (room == null || room.gameObject.scene != activeScene) continue;

            if (string.Equals(room.gameObject.name, spec.RoomObjectName, StringComparison.OrdinalIgnoreCase))
            {
                return room;
            }
        }

        for (int i = 0; i < allRooms.Length; i++)
        {
            RoomNode room = allRooms[i];
            if (room == null || room.gameObject.scene != activeScene) continue;

            if (string.Equals(room.RoomId, spec.FallbackRoomId, StringComparison.OrdinalIgnoreCase))
            {
                return room;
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
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            Material candidate = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (candidate != null) return candidate;
        }

        return null;
    }
}
#endif
