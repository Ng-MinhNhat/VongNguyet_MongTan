#if UNITY_EDITOR
using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Công cụ Unity Editor chuẩn hóa Import (Sprite Single, Bottom Center Pivot, CompressedHQ, PPU khớp 92% MainCharacter)
/// cho NPC_BaQuanGia_Idle.png và tự động gắn vào NPC Bà quản gia trong Room_SanhChinh:
/// - Giữ nguyên toàn bộ NpcStoryVisibility, DialogueTrigger và dữ liệu hội thoại hiện có.
/// - Đảm bảo đủ cấu trúc con NpcVisual (Sprite-Lit-Default, Sorting Layer = Characters, Order = MainCharacter - 1, tint #CFC8BC)
///   và ContactShadow (MainChar_Shadow.png).
/// - Đo chiều cao thực tế MainCharacter trong Room_SanhChinh để chuẩn hóa chiều cao Bà quản gia bằng đúng 92% MainCharacter.
/// - Căn chân khớp sàn Room_SanhChinh và ôm gọn BoxCollider2D (nếu có) tránh đè vùng tương tác của cửa bên cạnh.
/// Hỗ trợ FindObjectsInactive.Include, Undo 1 bước và chạy lặp nhiều lần an toàn (Idempotent).
/// </summary>
public static class SetupBaQuanGiaSpriteUtility
{
    private const string IdleSpritePath = "Assets/Art/Characters/NPCs/BaQuanGia/NPC_BaQuanGia_Idle.png";
    private const string ShadowSpritePath = "Assets/Art/Characters/MainCharacter/MainChar_Shadow.png";
    private const string UrpSpriteLitMaterialPath = "Packages/com.unity.render-pipelines.universal/Runtime/Materials/Sprite-Lit-Default.mat";

    private const string RoomSanhChinhName = "Room_SanhChinh";
    private const string RoomSanhChinhId = "Ch1_SanhChinh";
    private const string DefaultNpcObjectName = "Npc_BaQuanGia";
    private const string NpcVisualChildName = "NpcVisual";
    private const string ContactShadowChildName = "ContactShadow";
    private const string PreferredSortingLayerName = "Characters";

    private const float DefaultMainBaseHeight = 3.2f;
    private const float DefaultMainHallCharScale = 1.25f;
    private const float HousekeeperToMainHeightRatio = 0.92f;
    private const float DefaultFloorLocalY = -3.9f;
    private const float DefaultHousekeeperLocalX = -2.6f;

    // Màu nhuộm nhẹ #CFC8BC giúp Bà quản gia tiệp ánh sáng trầm ấm của Sảnh Chính
    private static readonly Color MainHallHousekeeperTint = new Color(0.812f, 0.784f, 0.737f, 1f);
    private static readonly Vector3 ContactShadowLocalOffset = new Vector3(0f, 0.02f, 0f);
    private static readonly Vector3 ContactShadowScale = new Vector3(1.30f, 0.98f, 1f);

    [MenuItem("Vong Nguyet/Art/25. Configure & Bind BaQuanGia Sprite (Idle)", false, 25)]
    public static void ConfigureAndBindBaQuanGiaSprite()
    {
        Scene activeScene = EditorSceneManager.GetActiveScene();
        if (!activeScene.IsValid())
        {
            Debug.LogWarning("[SetupBaQuanGiaSpriteUtility] Không có Scene hợp lệ nào đang mở.");
            return;
        }

        RoomNode roomSanhChinh = FindMainHallRoom(activeScene);
        if (roomSanhChinh == null)
        {
            Debug.LogWarning(
                $"[SetupBaQuanGiaSpriteUtility] Không tìm thấy '{RoomSanhChinhName}' trong Scene '{activeScene.name}'. " +
                "Hãy mở SampleScene rồi chạy lại menu này."
            );
            return;
        }

        // 1. Đo chiều cao thực tế & thông số Sorting của MainCharacter trong Room_SanhChinh
        ReadMainCharacterBaseline(activeScene, out int mainSortingLayerId, out int mainSortingOrder, out float mainBaseHeight);
        float roomCharScale = roomSanhChinh.characterScale > 0.05f ? roomSanhChinh.characterScale : DefaultMainHallCharScale;
        float mainWorldHeight = mainBaseHeight * roomCharScale;
        float targetHousekeeperHeight = mainWorldHeight * HousekeeperToMainHeightRatio;

        int resolvedSortingLayerId = ResolveCharactersSortingLayerId(mainSortingLayerId);
        int npcSortingOrder = mainSortingOrder - 1;
        int shadowSortingOrder = mainSortingOrder - 2;

        StringBuilder report = new StringBuilder(1024);
        report.AppendLine($"[SetupBaQuanGiaSpriteUtility] Tổng kết cấu hình & gắn Sprite Bà quản gia trên '{activeScene.name}':");

        // 2. Cấu hình TextureImporter (Sprite Single, Bottom Center Pivot, CompressedHQ, PPU khớp đúng 92% chiều cao Main)
        Sprite housekeeperSprite = ConfigureAndLoadHousekeeperSprite(targetHousekeeperHeight, report);
        if (housekeeperSprite == null)
        {
            Debug.LogWarning(report.ToString());
            return;
        }

        Material spriteLitMat = LoadUrpSpriteLitMaterial();
        Sprite shadowSprite = LoadSpriteAtPath(ShadowSpritePath);

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Configure & Bind BaQuanGia Sprite (Idle)");
        int undoGroup = Undo.GetCurrentGroup();

        // 3. Tìm object Bà quản gia hiện có trong Room_SanhChinh (giữ nguyên NpcStoryVisibility / DialogueTrigger)
        Transform npcRoot = FindHousekeeperInRoom(roomSanhChinh);
        bool createdNewNpc = false;
        if (npcRoot == null)
        {
            GameObject go = new GameObject(DefaultNpcObjectName);
            Undo.RegisterCreatedObjectUndo(go, $"Create {DefaultNpcObjectName}");
            npcRoot = go.transform;
            npcRoot.SetParent(roomSanhChinh.transform, false);
            npcRoot.localPosition = new Vector3(DefaultHousekeeperLocalX, ResolveMainHallFloorY(roomSanhChinh), 0f);
            createdNewNpc = true;
        }

        // Căn vị trí chân bám đúng vạch sàn Room_SanhChinh (ưu tiên Spawn_Default.y, fallback floorLocalY)
        float floorLocalY = ResolveMainHallFloorY(roomSanhChinh);
        Undo.RecordObject(npcRoot, $"Align {npcRoot.name} Feet to Main Hall Floor");
        Vector3 rootPos = npcRoot.localPosition;
        npcRoot.localPosition = new Vector3(rootPos.x, floorLocalY, 0f);
        npcRoot.localRotation = Quaternion.identity;
        npcRoot.localScale = Vector3.one;
        EditorUtility.SetDirty(npcRoot);

        // 4. Dựng / cập nhật object con NpcVisual (Material Sprite-Lit-Default, Layer Characters, Order = Main - 1, Tint #CFC8BC)
        Transform visualTr = EnsureDirectChild(npcRoot, NpcVisualChildName);
        SpriteRenderer visualSR = GetOrAddComponentWithUndo<SpriteRenderer>(visualTr.gameObject);
        Undo.RecordObject(visualSR, $"Configure {npcRoot.name}/{NpcVisualChildName}");
        visualSR.sprite = housekeeperSprite;
        visualSR.color = MainHallHousekeeperTint;
        visualSR.enabled = true;
        visualSR.sortingLayerID = resolvedSortingLayerId;
        visualSR.sortingOrder = npcSortingOrder;
        if (spriteLitMat != null)
        {
            visualSR.sharedMaterial = spriteLitMat;
        }
        EditorUtility.SetDirty(visualSR);

        // Tính localScale chính xác theo bounds thực tế sau reimport (≈ 1.0 vì PPU đã khớp 92% chiều cao Main)
        float scale = housekeeperSprite.bounds.size.y > 0.0001f
            ? targetHousekeeperHeight / housekeeperSprite.bounds.size.y
            : 1f;
        float actualHousekeeperHeight = housekeeperSprite.bounds.size.y * scale;

        Undo.RecordObject(visualTr, $"Transform {npcRoot.name}/{NpcVisualChildName}");
        visualTr.localPosition = Vector3.zero; // Pivot Bottom Center (0.5, 0) bám khít mặt sàn tại y = 0
        visualTr.localRotation = Quaternion.identity;
        visualTr.localScale = new Vector3(scale, scale, 1f);
        EditorUtility.SetDirty(visualTr);

        // 5. Dựng / cập nhật bóng chân ContactShadow dùng MainChar_Shadow.png
        Transform shadowTr = EnsureDirectChild(npcRoot, ContactShadowChildName);
        Undo.RecordObject(shadowTr, $"Transform {npcRoot.name}/{ContactShadowChildName}");
        shadowTr.localPosition = ContactShadowLocalOffset;
        shadowTr.localRotation = Quaternion.identity;
        shadowTr.localScale = ContactShadowScale;
        EditorUtility.SetDirty(shadowTr);

        SpriteRenderer shadowSR = GetOrAddComponentWithUndo<SpriteRenderer>(shadowTr.gameObject);
        Undo.RecordObject(shadowSR, $"Configure {npcRoot.name}/{ContactShadowChildName}");
        if (shadowSprite != null) shadowSR.sprite = shadowSprite;
        shadowSR.color = Color.white;
        shadowSR.enabled = true;
        shadowSR.sortingLayerID = resolvedSortingLayerId;
        shadowSR.sortingOrder = shadowSortingOrder;
        if (spriteLitMat != null) shadowSR.sharedMaterial = spriteLitMat;
        EditorUtility.SetDirty(shadowSR);

        // 6. Đồng bộ spriteDefaultFacesRight = false (vì NPC_BaQuanGia_Idle nhìn trái) & nối primaryVisualRenderer trên NpcStoryVisibility
        NpcStoryVisibility visibility = npcRoot.GetComponent<NpcStoryVisibility>();
        if (visibility != null)
        {
            Undo.RecordObject(visibility, $"Sync NpcStoryVisibility on {npcRoot.name}");
            SerializedObject visSO = new SerializedObject(visibility);
            visSO.Update();
            SerializedProperty faceRightProp = visSO.FindProperty("spriteDefaultFacesRight");
            if (faceRightProp != null) faceRightProp.boolValue = false;
            SerializedProperty primarySRProp = visSO.FindProperty("primaryVisualRenderer");
            if (primarySRProp != null) primarySRProp.objectReferenceValue = visualSR;
            visSO.ApplyModifiedProperties();
            EditorUtility.SetDirty(visibility);
        }

        // 7. Ôm gọn BoxCollider2D quanh thân Bà quản gia (nếu có) để tránh đè vùng Trigger các cửa kế bên
        BoxCollider2D boxCol = npcRoot.GetComponent<BoxCollider2D>();
        string colliderNote = "không gắn BoxCollider2D";
        if (boxCol != null)
        {
            float colWidth = 1.25f;
            float colBottom = -0.20f;
            float colTop = actualHousekeeperHeight * 0.85f;
            float colHeight = Mathf.Max(2.0f, colTop - colBottom);
            float colCenterY = (colTop + colBottom) * 0.5f;

            Undo.RecordObject(boxCol, $"Fit Compact BoxCollider2D on {npcRoot.name}");
            boxCol.isTrigger = true;
            boxCol.size = new Vector2(colWidth, colHeight);
            boxCol.offset = new Vector2(0f, colCenterY);
            EditorUtility.SetDirty(boxCol);
            colliderNote = $"gọn size=({colWidth:0.00}, {colHeight:0.00}), offset=(0, {colCenterY:0.00})";
        }

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(activeScene);

        report.AppendLine(
            $"- Đối tượng: {roomSanhChinh.name}/{npcRoot.name} ({(createdNewNpc ? "tạo mới" : "cập nhật — giữ nguyên NpcStoryVisibility/DialogueTrigger")}) " +
            $"tại pos=({npcRoot.localPosition.x:0.00}, {npcRoot.localPosition.y:0.00})."
        );
        report.AppendLine(
            $"- Đối chiếu chiều cao thực tế trong {roomSanhChinh.name} (characterScale={roomCharScale:0.00}f): " +
            $"MainCharacter = {mainWorldHeight:0.00} unit ({mainBaseHeight:0.00} x {roomCharScale:0.00}) | " +
            $"Bà quản gia = {actualHousekeeperHeight:0.00} unit (= {HousekeeperToMainHeightRatio * 100f:0}% Main, localScale={scale:0.###})."
        );
        report.AppendLine(
            $"- Render: Layer='{SortingLayer.IDToName(resolvedSortingLayerId)}', Order={npcSortingOrder} (Main={mainSortingOrder}), " +
            $"ShadowOrder={shadowSortingOrder}, Material=Sprite-Lit-Default, Tint=#CFC8BC | BoxCollider2D: {colliderNote}."
        );
        report.Append("=> Hãy bấm Ctrl + S để lưu Scene!");
        Debug.Log(report.ToString());
    }

    // ================= HELPER CẤU HÌNH IMPORT & TRA CỨU =================

    private static Sprite ConfigureAndLoadHousekeeperSprite(float targetWorldHeight, StringBuilder report)
    {
        if (!File.Exists(IdleSpritePath))
        {
            report.AppendLine($"- Lỗi: Không tìm thấy file '{IdleSpritePath}'.");
            return null;
        }

        AssetDatabase.ImportAsset(IdleSpritePath, ImportAssetOptions.ForceSynchronousImport);
        TextureImporter importer = AssetImporter.GetAtPath(IdleSpritePath) as TextureImporter;
        if (importer == null)
        {
            report.AppendLine($"- Lỗi: Không đọc được TextureImporter tại '{IdleSpritePath}'.");
            return null;
        }

        importer.GetSourceTextureWidthAndHeight(out int srcWidth, out int srcHeight);
        float computedPpu = srcHeight > 0 && targetWorldHeight > 0.01f
            ? srcHeight / targetWorldHeight
            : 100f;

        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.filterMode = FilterMode.Bilinear;
        importer.textureCompression = TextureImporterCompression.CompressedHQ;
        importer.maxTextureSize = Mathf.Max(1024, Mathf.Max(srcWidth, srcHeight));
        importer.spritePixelsPerUnit = computedPpu;

        // Đặt Pivot Bottom Center (0.5f, 0f) để chân Bà quản gia bám chặt mặt sàn Sảnh Chính
        TextureImporterSettings settings = new TextureImporterSettings();
        importer.ReadTextureSettings(settings);
        settings.spriteAlignment = (int)SpriteAlignment.BottomCenter;
        settings.spritePivot = new Vector2(0.5f, 0f);
        importer.SetTextureSettings(settings);

        importer.SaveAndReimport();

        Sprite loaded = AssetDatabase.LoadAssetAtPath<Sprite>(IdleSpritePath);
        report.AppendLine(
            $"- {Path.GetFileName(IdleSpritePath)}: {srcWidth}x{srcHeight} | PPU={computedPpu:0.##} (cao {targetWorldHeight:0.00} unit) | " +
            $"Pivot=(0.5, 0) | CompressedHQ | Sprite={(loaded != null ? "OK" : "LỖI")}."
        );

        return loaded;
    }

    private static float ResolveMainHallFloorY(RoomNode roomSanhChinh)
    {
        // Ưu tiên lấy Y của Spawn_Default trong Room_SanhChinh; fallback về room.floorLocalY (-3.9f)
        Transform spawnDefault = roomSanhChinh.transform.Find("Spawn_Default");
        if (spawnDefault != null)
        {
            return spawnDefault.localPosition.y;
        }

        return Mathf.Abs(roomSanhChinh.floorLocalY) > 0.01f ? roomSanhChinh.floorLocalY : DefaultFloorLocalY;
    }

    private static Transform FindHousekeeperInRoom(RoomNode roomSanhChinh)
    {
        Transform[] descendants = roomSanhChinh.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < descendants.Length; i++)
        {
            Transform tr = descendants[i];
            if (tr == null || tr == roomSanhChinh.transform) continue;

            if (tr.name.IndexOf("QuanGia", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return tr;
            }
        }

        NpcStoryVisibility vis = roomSanhChinh.GetComponentInChildren<NpcStoryVisibility>(true);
        return vis != null ? vis.transform : null;
    }

    private static RoomNode FindMainHallRoom(Scene activeScene)
    {
        RoomNode[] rooms = UnityEngine.Object.FindObjectsByType<RoomNode>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < rooms.Length; i++)
        {
            RoomNode room = rooms[i];
            if (room == null || room.gameObject.scene != activeScene) continue;

            if (string.Equals(room.gameObject.name, RoomSanhChinhName, StringComparison.OrdinalIgnoreCase)
                || string.Equals(room.RoomId, RoomSanhChinhId, StringComparison.OrdinalIgnoreCase))
            {
                return room;
            }
        }
        return null;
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

    private static int ResolveCharactersSortingLayerId(int mainSortingLayerId)
    {
        int charsLayerId = SortingLayer.NameToID(PreferredSortingLayerName);
        return charsLayerId != 0 ? charsLayerId : mainSortingLayerId;
    }

    private static Transform EnsureDirectChild(Transform parent, string childName)
    {
        Transform child = parent.Find(childName);
        if (child == null)
        {
            GameObject go = new GameObject(childName);
            Undo.RegisterCreatedObjectUndo(go, $"Create {parent.name}/{childName}");
            child = go.transform;
            child.SetParent(parent, false);
        }
        return child;
    }

    private static T GetOrAddComponentWithUndo<T>(GameObject target) where T : Component
    {
        T existing = target.GetComponent<T>();
        return existing != null ? existing : Undo.AddComponent<T>(target);
    }

    private static Sprite LoadSpriteAtPath(string assetPath)
    {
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
