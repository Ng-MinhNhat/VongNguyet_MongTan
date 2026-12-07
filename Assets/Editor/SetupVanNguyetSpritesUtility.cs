#if UNITY_EDITOR
using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Công cụ Unity Editor chuẩn hóa Import (Sprite Single, Bottom Center Pivot, CompressedHQ)
/// cho 2 Sprite của Vân Nguyệt (NPC_VanNguyet_Idle.png &amp; NPC_VanNguyet_SickBed.png)
/// và tự động gắn vào NpcPoseStateController trong Room_PhongNgu với tỉ lệ chuẩn xác theo MainCharacter:
/// - normalPose: tự tính localScale để chiều cao thực tế = đúng 90% chiều cao MainCharacter (đã nhân characterScale của Room_PhongNgu).
/// - sickPose: PPU theo chiều dài thân người nằm ~3.1 unit khớp lòng giường BG_PhongNgu, vị trí sát mặt nệm (-0.35, -2.75, 0), tint #B8B0A0.
/// Hỗ trợ FindObjectsInactive.Include, Undo 1 bước và chạy lặp nhiều lần an toàn (Idempotent).
/// </summary>
public static class SetupVanNguyetSpritesUtility
{
    private const string IdleSpritePath = "Assets/Art/Characters/NPCs/VanNguyet/NPC_VanNguyet_Idle.png";
    private const string SickBedSpritePath = "Assets/Art/Characters/NPCs/VanNguyet/NPC_VanNguyet_SickBed.png";

    private const string RoomPhongNguName = "Room_PhongNgu";
    private const string RoomPhongNguId = "Ch1_PhongNgu";

    // PPU cơ sở của Idle (cao 2.85 unit ở scale 1) và chiều ngang chuẩn lòng giường của SickBed (~3.10 unit)
    private const float BaseIdleWorldHeight = 2.85f;
    private const float TargetSickBedWorldWidth = 3.10f;

    // Tỉ lệ chiều cao thực tế của Vân Nguyệt so với MainCharacter trong Room_PhongNgu (đúng 90% ~ 3.75 unit)
    private const float DefaultMainBaseHeight = 3.2f;
    private const float VanNguyetToMainHeightRatio = 0.90f;

    // Tọa độ & tỉ lệ đã căn khớp trực tiếp trên mặt nệm giường Room_PhongNgu với Pivot Bottom Center (0.5f, 0f)
    private const float CutawayFloorLocalY = -3.9f;
    private const float FloorColliderMargin = 0.3f;
    private static readonly Vector3 NormalStandingLocalPos = new Vector3(3.2f, CutawayFloorLocalY, 0f);
    private static readonly Vector3 SickBedMattressLocalPos = new Vector3(-0.33f, -2.57f, 0f);
    private static readonly Vector3 SickBedMattressLocalScale = new Vector3(1.291f, 1.032f, 1f);
    private static readonly Color NormalBedroomTint = new Color(0.812f, 0.773f, 0.706f, 1f); // #CFC5B4
    private static readonly Color SickBedDarkTint = new Color(0.722f, 0.690f, 0.627f, 1f);   // #B8B0A0

    [MenuItem("Vong Nguyet/Art/23. Configure & Bind VanNguyet Sprites (Idle & SickBed)", false, 23)]
    public static void ConfigureAndBindVanNguyetSprites()
    {
        StringBuilder report = new StringBuilder(1024);
        report.AppendLine("[SetupVanNguyetSpritesUtility] Tổng kết cấu hình & gắn 2 Sprite Vân Nguyệt:");

        // 1. Cấu hình TextureImporter (Pivot Bottom Center, CompressedHQ, PPU chuẩn) và Reimport 2 file PNG
        Sprite idleSprite = ConfigureAndLoadSprite(
            IdleSpritePath,
            useHeightForPpu: true,
            targetWorldExtent: BaseIdleWorldHeight,
            report: report
        );

        Sprite sickBedSprite = ConfigureAndLoadSprite(
            SickBedSpritePath,
            useHeightForPpu: false,
            targetWorldExtent: TargetSickBedWorldWidth,
            report: report
        );

        // 2. Tìm object Vân Nguyệt có NpcPoseStateController trong Room_PhongNgu của Scene đang mở
        Scene activeScene = EditorSceneManager.GetActiveScene();
        if (!activeScene.IsValid())
        {
            report.AppendLine("- Lưu ý: Không có Scene hợp lệ đang mở nên chỉ hoàn tất bước Import Sprite.");
            Debug.Log(report.ToString());
            return;
        }

        NpcPoseStateController poseController = FindVanNguyetPoseController(activeScene, out RoomNode roomPhongNgu);
        if (poseController == null)
        {
            report.AppendLine(
                $"- Cảnh báo: Không tìm thấy NpcPoseStateController trong '{RoomPhongNguName}' của Scene '{activeScene.name}'. " +
                "Hãy chạy Menu 22 (Setup VanNguyet Dual-State) trước rồi chạy lại Menu 23."
            );
            Debug.LogWarning(report.ToString());
            return;
        }

        // 3. Đo chiều cao thực tế (world height) của MainCharacter khi đứng trong Room_PhongNgu (đã nhân characterScale)
        float mainBaseHeight = ReadMainCharacterSpriteHeight(activeScene);
        float roomCharScale = (roomPhongNgu != null && roomPhongNgu.characterScale > 0.05f) ? roomPhongNgu.characterScale : 1.30f;
        float mainWorldHeightInBedroom = mainBaseHeight * roomCharScale;
        float targetVanNguyetWorldHeight = mainWorldHeightInBedroom * VanNguyetToMainHeightRatio;

        // Tính normalScale từ idleSprite.bounds.size.y để chiều cao thực tế = đúng 90% MainCharacter (~3.74 unit)
        float normalScale = 1f;
        float actualVanNguyetNormalHeight = targetVanNguyetWorldHeight;
        if (idleSprite != null && idleSprite.bounds.size.y > 0.0001f)
        {
            normalScale = targetVanNguyetWorldHeight / idleSprite.bounds.size.y;
            actualVanNguyetNormalHeight = idleSprite.bounds.size.y * normalScale;
        }

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Configure & Bind VanNguyet Sprites (90% Main & SickBed)");
        int undoGroup = Undo.GetCurrentGroup();

        // 4. Gắn vào NpcPoseStateController: cập nhật normalPose (scale 90% Main) và sickPose (sát mặt nệm, tint #B8B0A0)
        Undo.RecordObject(poseController, "Bind VanNguyet Sprites to NpcPoseStateController");
        SerializedObject poseSO = new SerializedObject(poseController);
        poseSO.Update();

        if (idleSprite != null)
        {
            // Đồng bộ luôn chiều cao BoxCollider2D theo thân cao 90% MainCharacter & phủ chạm sàn -3.9f
            float colBottomY = CutawayFloorLocalY - FloorColliderMargin;
            float colTopY = CutawayFloorLocalY + actualVanNguyetNormalHeight * 0.78f;
            float colHeight = Mathf.Max(2.0f, colTopY - colBottomY);
            float colCenterY = (colTopY + colBottomY) * 0.5f;

            UpdatePoseProperty(
                poseSO.FindProperty("normalPose"),
                sprite: idleSprite,
                localPosition: NormalStandingLocalPos,
                localScale: new Vector3(normalScale, normalScale, 1f),
                tint: NormalBedroomTint,
                showContactShadow: true,
                updateCollider: true,
                colliderOffset: new Vector2(NormalStandingLocalPos.x, colCenterY),
                colliderSize: new Vector2(1.5f, colHeight)
            );
        }

        if (sickBedSprite != null)
        {
            // Collider nằm giường bao phủ mặt giường & kéo xuống dưới vạch sàn (-4.2f) để Main bấm [E] ngay trước giường
            float colBottomY = CutawayFloorLocalY - FloorColliderMargin;
            float colTopY = SickBedMattressLocalPos.y + 1.35f;
            float colHeight = Mathf.Max(2.5f, colTopY - colBottomY);
            float colCenterY = (colTopY + colBottomY) * 0.5f;

            UpdatePoseProperty(
                poseSO.FindProperty("sickPose"),
                sprite: sickBedSprite,
                localPosition: SickBedMattressLocalPos, // Khóa cứng vị trí đã căn khớp nệm giường (-0.33, -2.57, 0)
                localScale: SickBedMattressLocalScale,  // Khóa cứng tỉ lệ đã căn khớp lòng giường (1.291, 1.032, 1)
                tint: SickBedDarkTint,
                showContactShadow: false,
                updateCollider: true,
                colliderOffset: new Vector2(SickBedMattressLocalPos.x, colCenterY),
                colliderSize: new Vector2(2.6f, colHeight)
            );
        }

        poseSO.ApplyModifiedProperties();
        EditorUtility.SetDirty(poseController);

        // Áp ngay tư thế normalPose trong Edit Mode để hiển thị tỉ lệ 90% MainCharacter ngay trong Scene View
        SpriteRenderer visualSR = poseSO.FindProperty("visualRenderer")?.objectReferenceValue as SpriteRenderer;
        SpriteRenderer shadowSR = poseSO.FindProperty("contactShadowRenderer")?.objectReferenceValue as SpriteRenderer;
        BoxCollider2D boxCol = poseSO.FindProperty("targetCollider")?.objectReferenceValue as BoxCollider2D;

        if (visualSR != null)
        {
            Undo.RecordObject(visualSR, "Update VanNguyet NpcVisual Preview");
            Undo.RecordObject(visualSR.transform, "Update VanNguyet NpcVisual Transform");
        }
        if (shadowSR != null)
        {
            Undo.RecordObject(shadowSR, "Update VanNguyet ContactShadow Preview");
            Undo.RecordObject(shadowSR.transform, "Update VanNguyet ContactShadow Transform");
        }
        if (boxCol != null)
        {
            Undo.RecordObject(boxCol, "Update VanNguyet Collider Preview");
        }

        poseController.ApplyPoseInEditor(useSickPose: false);

        if (visualSR != null) { EditorUtility.SetDirty(visualSR); EditorUtility.SetDirty(visualSR.transform); }
        if (shadowSR != null) { EditorUtility.SetDirty(shadowSR); EditorUtility.SetDirty(shadowSR.transform); }
        if (boxCol != null) EditorUtility.SetDirty(boxCol);

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(activeScene);

        float sickActualWidth = (sickBedSprite != null ? sickBedSprite.bounds.size.x : TargetSickBedWorldWidth) * SickBedMattressLocalScale.x;
        report.AppendLine(
            $"- Đối chiếu chiều cao thực tế trong {RoomPhongNguName} (characterScale={roomCharScale:0.00}f): " +
            $"MainCharacter = {mainWorldHeightInBedroom:0.00} unit ({mainBaseHeight:0.00} x {roomCharScale:0.00}) | " +
            $"Vân Nguyệt (normalPose) = {actualVanNguyetNormalHeight:0.00} unit (= {VanNguyetToMainHeightRatio * 100f:0}% Main, localScale={normalScale:0.###})."
        );
        report.AppendLine(
            $"- Dáng nằm (sickPose): pos={SickBedMattressLocalPos}, scale={SickBedMattressLocalScale} (dài {sickActualWidth:0.00} unit), Tint=#B8B0A0, Shadow=false."
        );
        report.Append("=> Hãy bấm Ctrl + S để lưu Scene!");
        Debug.Log(report.ToString());
    }

    // ================= HELPER CẤU HÌNH TEXTURE IMPORTER & ĐO MAINCHARACTER =================

    private static Sprite ConfigureAndLoadSprite(
        string assetPath,
        bool useHeightForPpu,
        float targetWorldExtent,
        StringBuilder report)
    {
        if (!File.Exists(assetPath))
        {
            report.AppendLine($"- {Path.GetFileName(assetPath)}: Chưa tồn tại tại '{assetPath}' (bỏ qua an toàn).");
            return null;
        }

        AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
        TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (importer == null)
        {
            report.AppendLine($"- {Path.GetFileName(assetPath)}: Không đọc được TextureImporter.");
            return null;
        }

        // Lấy kích thước pixel gốc để tính PPU chuẩn xác theo kích thước thế giới mục tiêu
        importer.GetSourceTextureWidthAndHeight(out int srcWidth, out int srcHeight);
        int basisPixels = useHeightForPpu ? srcHeight : srcWidth;
        float computedPpu = basisPixels > 0 && targetWorldExtent > 0.01f
            ? basisPixels / targetWorldExtent
            : 100f;

        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.filterMode = FilterMode.Bilinear;
        importer.textureCompression = TextureImporterCompression.CompressedHQ;
        importer.maxTextureSize = Mathf.Max(1024, Mathf.Max(srcWidth, srcHeight));
        importer.spritePixelsPerUnit = computedPpu;

        // Đặt Pivot Bottom Center (0.5f, 0f) để chân đứng khớp sàn & đáy chăn bám mặt nệm giường
        TextureImporterSettings settings = new TextureImporterSettings();
        importer.ReadTextureSettings(settings);
        settings.spriteAlignment = (int)SpriteAlignment.BottomCenter;
        settings.spritePivot = new Vector2(0.5f, 0f);
        importer.SetTextureSettings(settings);

        importer.SaveAndReimport();

        Sprite loaded = AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
        string extentLabel = useHeightForPpu ? $"cao gốc {targetWorldExtent:0.00} unit" : $"dài {targetWorldExtent:0.00} unit";
        report.AppendLine(
            $"- {Path.GetFileName(assetPath)}: {srcWidth}x{srcHeight} | PPU={computedPpu:0.##} ({extentLabel}) | " +
            $"Pivot=(0.5, 0) | CompressedHQ | Sprite={(loaded != null ? "OK" : "LỖI")}."
        );

        return loaded;
    }

    private static float ReadMainCharacterSpriteHeight(Scene activeScene)
    {
        PlayerController[] players = UnityEngine.Object.FindObjectsByType<PlayerController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < players.Length; i++)
        {
            PlayerController p = players[i];
            if (p == null || p.gameObject.scene != activeScene) continue;

            SpriteRenderer sr = p.GetComponent<SpriteRenderer>();
            if (sr == null) sr = p.GetComponentInChildren<SpriteRenderer>(true);
            if (sr != null && sr.sprite != null && sr.sprite.bounds.size.y > 0.1f)
            {
                return sr.sprite.bounds.size.y;
            }
        }

        return DefaultMainBaseHeight;
    }

    private static void UpdatePoseProperty(
        SerializedProperty poseProp,
        Sprite sprite,
        Vector3 localPosition,
        Vector3 localScale,
        Color tint,
        bool showContactShadow,
        bool updateCollider,
        Vector2 colliderOffset,
        Vector2 colliderSize)
    {
        if (poseProp == null) return;

        SerializedProperty sp = poseProp.FindPropertyRelative("sprite");
        if (sp != null) sp.objectReferenceValue = sprite;

        SerializedProperty pos = poseProp.FindPropertyRelative("visualLocalPosition");
        if (pos != null) pos.vector3Value = localPosition;

        SerializedProperty sc = poseProp.FindPropertyRelative("visualLocalScale");
        if (sc != null) sc.vector3Value = localScale;

        SerializedProperty tintProp = poseProp.FindPropertyRelative("spriteTint");
        if (tintProp != null) tintProp.colorValue = tint;

        SerializedProperty shadowProp = poseProp.FindPropertyRelative("showContactShadow");
        if (shadowProp != null) shadowProp.boolValue = showContactShadow;

        if (updateCollider)
        {
            SerializedProperty colOff = poseProp.FindPropertyRelative("colliderOffset");
            if (colOff != null) colOff.vector2Value = colliderOffset;

            SerializedProperty colSize = poseProp.FindPropertyRelative("colliderSize");
            if (colSize != null) colSize.vector2Value = colliderSize;
        }
    }

    private static NpcPoseStateController FindVanNguyetPoseController(Scene activeScene, out RoomNode roomPhongNgu)
    {
        roomPhongNgu = null;
        RoomNode[] rooms = UnityEngine.Object.FindObjectsByType<RoomNode>(FindObjectsInactive.Include, FindObjectsSortMode.None);

        for (int i = 0; i < rooms.Length; i++)
        {
            RoomNode room = rooms[i];
            if (room == null || room.gameObject.scene != activeScene) continue;

            if (string.Equals(room.gameObject.name, RoomPhongNguName, StringComparison.OrdinalIgnoreCase)
                || string.Equals(room.RoomId, RoomPhongNguId, StringComparison.OrdinalIgnoreCase))
            {
                roomPhongNgu = room;
                NpcPoseStateController ctrl = room.GetComponentInChildren<NpcPoseStateController>(true);
                if (ctrl != null) return ctrl;
            }
        }

        NpcPoseStateController[] allControllers = UnityEngine.Object.FindObjectsByType<NpcPoseStateController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < allControllers.Length; i++)
        {
            if (allControllers[i] != null && allControllers[i].gameObject.scene == activeScene)
            {
                return allControllers[i];
            }
        }

        return null;
    }
}
#endif
