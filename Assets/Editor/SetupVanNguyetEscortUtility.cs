#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.U2D.Sprites;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Công cụ Unity Editor cấu hình Sprite đi bộ (Multiple 4 khung ngang, Pivot Bottom Center, CompressedHQ)
/// cho Vân Nguyệt và dựng sẵn đối tượng VanNguyet_EscortFollower dùng chung xuyên phòng:
/// - Cắt đều NPC_VanNguyet_Walk.png thành 4 khung NPC_VanNguyet_Walk_0..3 đồng bộ PPU với NPC_VanNguyet_Idle.png.
/// - Tạo/cập nhật VanNguyet_EscortFollower cùng cấp MainCharacter (không Rigidbody2D/Collider2D chống kẹt góc),
///   gắn NpcVisual (Sprite-Lit-Default, Sorting Layer = Characters, Order = Main - 1) &amp; ContactShadow.
/// - Mặc định tắt VanNguyet_EscortFollower.SetActive(false) ngoài Scene và tự nối tham chiếu vào RoomTransitionManager.
/// Hỗ trợ Undo, FindObjectsInactive.Include và chạy lặp lại nhiều lần không nhân đôi object.
/// </summary>
public static class SetupVanNguyetEscortUtility
{
    private const string IdleSpritePath = "Assets/Art/Characters/NPCs/VanNguyet/NPC_VanNguyet_Idle.png";
    private const string WalkSheetPath = "Assets/Art/Characters/NPCs/VanNguyet/NPC_VanNguyet_Walk.png";
    private const string ShadowSpritePath = "Assets/Art/Characters/MainCharacter/MainChar_Shadow.png";
    private const string UrpSpriteLitMaterialPath = "Packages/com.unity.render-pipelines.universal/Runtime/Materials/Sprite-Lit-Default.mat";

    private const string FollowerObjectName = "VanNguyet_EscortFollower";
    private const string VisualChildName = "NpcVisual";
    private const string ShadowChildName = "ContactShadow";
    private const string CharactersSortingLayerName = "Characters";

    private const int WalkFrameCount = 4;
    private const float BaseVanNguyetWorldHeight = 2.85f; // Khớp chuẩn PPU của SetupVanNguyetSpritesUtility (Menu 23)
    private const float DefaultMainBaseHeight = 3.2f;
    private const float EscortHeightRatioToMain = 0.94f;
    private static readonly Vector2 BottomCenterPivot = new Vector2(0.5f, 0f);
    private static readonly Vector3 ContactShadowLocalOffset = new Vector3(0f, 0.02f, 0f);
    private static readonly Vector3 ContactShadowLocalScale = new Vector3(1.35f, 1.0f, 1f);

    [MenuItem("Vong Nguyet/Chapter 1/34. Setup VanNguyet Walk Sprite & Escort Follower", false, 34)]
    public static void SetupVanNguyetWalkAndEscortFollower()
    {
        AssetDatabase.Refresh();

        StringBuilder report = new StringBuilder(1024);
        report.AppendLine("[SetupVanNguyetEscortUtility] Tổng kết thiết lập Walk Sprite & Escort Follower cho Vân Nguyệt:");

        // 1. Nạp NPC_VanNguyet_Idle và lấy PPU làm chuẩn đồng bộ chiều cao với bảng Walk
        Sprite idleSprite = LoadIdleSpriteAndEnsureSettings(out float referencePpu, report);

        // 2. Cắt & cấu hình NPC_VanNguyet_Walk.png (Sprite Multiple 4 khung ngang, Pivot Bottom Center, CompressedHQ)
        Sprite[] walkSprites = ConfigureAndLoadWalkSprites(referencePpu, report);
        bool hasWalkSheet = walkSprites != null && walkSprites.Length > 0;
        if (!hasWalkSheet)
        {
            if (idleSprite == null)
            {
                report.AppendLine(
                    $"- LỖI: Không tìm thấy cả '{IdleSpritePath}' lẫn '{WalkSheetPath}'. " +
                    "Hãy bổ sung Sprite rồi chạy lại Menu 34."
                );
                Debug.LogWarning(report.ToString());
                return;
            }

            // Vẫn dựng sẵn VanNguyet_EscortFollower với NPC_VanNguyet_Idle làm fallback tạm để Bước 2 chạy ngay không bị chặn
            walkSprites = Array.Empty<Sprite>();
            report.AppendLine(
                $"- Lưu ý: Chưa có tệp '{WalkSheetPath}'. Tạm dựng VanNguyet_EscortFollower dùng NPC_VanNguyet_Idle; " +
                "khi có NPC_VanNguyet_Walk.png (2048x1024, 4 khung ngang) chỉ cần chạy lại Menu 34 để cắt & tự gắn 4 khung Walk."
            );
        }

        // 3. Kiểm tra Scene đang mở & tìm MainCharacter + RoomTransitionManager (FindObjectsInactive.Include)
        Scene activeScene = EditorSceneManager.GetActiveScene();
        if (!activeScene.IsValid())
        {
            report.AppendLine("- Lưu ý: Không có Scene hợp lệ nào đang mở, chỉ hoàn tất bước Import Sprite.");
            Debug.Log(report.ToString());
            return;
        }

        PlayerController player = FindPlayerInScene(activeScene);
        if (player == null)
        {
            report.AppendLine(
                $"- Cảnh báo: Không tìm thấy PlayerController (MainCharacter) trong Scene '{activeScene.name}'. " +
                "Hãy mở SampleScene rồi chạy lại Menu 34."
            );
            Debug.LogWarning(report.ToString());
            return;
        }

        ReadMainCharacterBaseline(player, out int sortingLayerId, out string sortingLayerName, out int mainSortingOrder, out float mainBaseHeight);
        int followerSortingOrder = mainSortingOrder - 1; // Thấp hơn MainCharacter 1 bậc (VD: 9) để không đè che Main sát tường
        int shadowSortingOrder = mainSortingOrder - 2;

        Material spriteLitMat = LoadUrpSpriteLitMaterial();
        Sprite shadowSprite = LoadSpriteAtPath(ShadowSpritePath);

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Setup VanNguyet Walk Sprite & Escort Follower");
        int undoGroup = Undo.GetCurrentGroup();

        // 4. Tìm hoặc tạo VanNguyet_EscortFollower cùng cấp MainCharacter (idempotent, không nhân đôi)
        Transform parentContainer = player.transform.parent;
        GameObject followerGO = FindOrCreateFollowerObject(activeScene, parentContainer, out bool createdNew);

        Undo.RecordObject(followerGO.transform, "Configure VanNguyet_EscortFollower Transform");
        followerGO.transform.localPosition = player.transform.localPosition;
        followerGO.transform.localRotation = Quaternion.identity;
        followerGO.transform.localScale = Vector3.one;
        EditorUtility.SetDirty(followerGO.transform);

        // 5. Dựng/cập nhật NpcVisual dùng bắt buộc Sprite-Lit-Default (tối theo Global Light 2D = 0f, sáng dưới đèn pin)
        SpriteRenderer visualSR = SetupVisualChild(
            followerGO.transform,
            idleSprite != null ? idleSprite : walkSprites[0],
            sortingLayerId,
            followerSortingOrder,
            spriteLitMat
        );

        // 6. Dựng/cập nhật ContactShadow mờ dưới chân giống NPC_VanNguyet
        SpriteRenderer shadowSR = SetupContactShadowChild(
            followerGO.transform,
            shadowSprite,
            sortingLayerId,
            shadowSortingOrder,
            spriteLitMat
        );

        // 7. Gắn & nối tham chiếu EscortFollowerController (cache toàn bộ Sprite Idle/Walk, target = MainCharacter)
        EscortFollowerController escortCtrl = GetOrAddComponentWithUndo<EscortFollowerController>(followerGO);
        ConfigureEscortController(escortCtrl, player.transform, visualSR, shadowSR, idleSprite, walkSprites, mainBaseHeight);

        // 8. Nối tham chiếu EscortFollowerController vào RoomTransitionManager trong Scene
        RoomTransitionManager rtm = FindRoomTransitionManagerInScene(activeScene);
        bool wiredToRtm = false;
        if (rtm != null)
        {
            Undo.RecordObject(rtm, "Bind EscortFollowerController to RoomTransitionManager");
            SerializedObject rtmSO = new SerializedObject(rtm);
            rtmSO.Update();
            SerializedProperty escortProp = rtmSO.FindProperty("escortFollower");
            if (escortProp != null)
            {
                escortProp.objectReferenceValue = escortCtrl;
                rtmSO.ApplyModifiedProperties();
                EditorUtility.SetDirty(rtm);
                wiredToRtm = true;
            }
        }

        // 9. Mặc định tắt VanNguyet_EscortFollower ngoài Scene (chỉ bật khi Bước 2 kích hoạt nhiệm vụ dẫn đường)
        Undo.RecordObject(followerGO, "Set VanNguyet_EscortFollower Inactive By Default");
        followerGO.SetActive(false);
        EditorUtility.SetDirty(followerGO);

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(activeScene);

        report.AppendLine(
            $"- Đối tượng '{FollowerObjectName}' ({(createdNew ? "tạo mới" : "cập nhật")} cùng cấp '{player.name}'): " +
            $"SetActive(false) mặc định, target='{player.name}'."
        );
        report.AppendLine(
            $"- Visual '{VisualChildName}': Material={(spriteLitMat != null ? spriteLitMat.name : "THIẾU")}, " +
            $"SortingLayer='{sortingLayerName}', Order={followerSortingOrder} (Main={mainSortingOrder}), " +
            $"ContactShadow={(shadowSR != null && shadowSR.sprite != null ? $"OK (Order={shadowSortingOrder})" : "Thiếu Sprite")}."
        );
        report.AppendLine(
            $"- Đã nạp: Idle={(idleSprite != null ? idleSprite.name : "THIẾU")} (quay trái) | " +
            $"Walk={walkSprites.Length}/{WalkFrameCount} khung (quay phải, PPU={referencePpu:0.##}, tỉ lệ 94% Main)."
        );
        report.AppendLine(
            $"- RoomTransitionManager.escortFollower: {(wiredToRtm ? $"Đã nối thành công vào '{rtm.name}'" : "KHÔNG TÌM THẤY RoomTransitionManager trong Scene")}."
        );
        report.Append("=> Hãy bấm Ctrl + S để lưu Scene!");
        Debug.Log(report.ToString());
    }

    // ================= 1. CẤU HÌNH IMPORT & CẮT 4 KHUNG WALK (UNITY 6 API) =================

    private static Sprite LoadIdleSpriteAndEnsureSettings(out float referencePpu, StringBuilder report)
    {
        referencePpu = 1024f / BaseVanNguyetWorldHeight;

        if (!File.Exists(IdleSpritePath))
        {
            report.AppendLine($"- Cảnh báo: Không tìm thấy '{IdleSpritePath}'.");
            return null;
        }

        Sprite idle = AssetDatabase.LoadAssetAtPath<Sprite>(IdleSpritePath);
        if (idle != null && idle.pixelsPerUnit > 1f)
        {
            referencePpu = idle.pixelsPerUnit;
            report.AppendLine($"- {Path.GetFileName(IdleSpritePath)}: Đã nạp sẵn (PPU={referencePpu:0.##}, cao {idle.bounds.size.y:0.00} unit).");
            return idle;
        }

        // Fallback cấu hình lại nếu Idle chưa từng chạy Menu 23
        TextureImporter importer = AssetImporter.GetAtPath(IdleSpritePath) as TextureImporter;
        if (importer != null)
        {
            importer.GetSourceTextureWidthAndHeight(out int srcW, out int srcH);
            if (srcH <= 0) srcH = 1024;
            referencePpu = srcH / BaseVanNguyetWorldHeight;

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.filterMode = FilterMode.Bilinear;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.maxTextureSize = Mathf.Max(1024, Mathf.NextPowerOfTwo(Mathf.Max(srcW, srcH)));
            importer.spritePixelsPerUnit = referencePpu;

            TextureImporterSettings settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteAlignment = (int)SpriteAlignment.BottomCenter;
            settings.spritePivot = BottomCenterPivot;
            settings.spritePixelsPerUnit = referencePpu;
            importer.SetTextureSettings(settings);

            importer.SaveAndReimport();
            idle = AssetDatabase.LoadAssetAtPath<Sprite>(IdleSpritePath);
            report.AppendLine($"- {Path.GetFileName(IdleSpritePath)}: Đã cấu hình lại (PPU={referencePpu:0.##}, Pivot Bottom Center).");
        }

        return idle;
    }

    private static Sprite[] ConfigureAndLoadWalkSprites(float referencePpu, StringBuilder report)
    {
        if (!File.Exists(WalkSheetPath))
        {
            return null;
        }

        AssetDatabase.ImportAsset(WalkSheetPath, ImportAssetOptions.ForceSynchronousImport);
        TextureImporter importer = AssetImporter.GetAtPath(WalkSheetPath) as TextureImporter;
        if (importer == null)
        {
            return null;
        }

        importer.GetSourceTextureWidthAndHeight(out int sheetWidth, out int sheetHeight);
        if (sheetWidth <= 0 || sheetHeight <= 0)
        {
            sheetWidth = 2048;
            sheetHeight = 1024;
        }

        float frameWidth = (float)sheetWidth / WalkFrameCount;
        // Bảo toàn đồng bộ chiều cao tuyệt đối giữa Idle (512x1024) và từng frame Walk (512x1024)
        float walkPpu = referencePpu > 1f ? referencePpu : (sheetHeight / BaseVanNguyetWorldHeight);

        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Multiple;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.filterMode = FilterMode.Bilinear;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.textureCompression = TextureImporterCompression.CompressedHQ;
        importer.maxTextureSize = Mathf.Max(2048, Mathf.NextPowerOfTwo(Mathf.Max(sheetWidth, sheetHeight)));
        importer.spritePixelsPerUnit = walkPpu;

        // Cắt đều 4 khung ngang bằng ISpriteEditorDataProvider (API Unity 6) và bảo toàn GUID/spriteID khi chạy lại
        SpriteDataProviderFactories factories = new SpriteDataProviderFactories();
        factories.Init();

        ISpriteEditorDataProvider dataProvider = factories.GetSpriteEditorDataProviderFromObject(importer);
        if (dataProvider == null)
        {
            Debug.LogError("[SetupVanNguyetEscortUtility] Không khởi tạo được ISpriteEditorDataProvider cho NPC_VanNguyet_Walk.png.");
            return null;
        }

        dataProvider.InitSpriteEditorDataProvider();

        Dictionary<string, GUID> existingIds = new Dictionary<string, GUID>(StringComparer.Ordinal);
        SpriteRect[] existingRects = dataProvider.GetSpriteRects();
        if (existingRects != null)
        {
            for (int i = 0; i < existingRects.Length; i++)
            {
                if (existingRects[i] != null && !string.IsNullOrEmpty(existingRects[i].name))
                {
                    existingIds[existingRects[i].name] = existingRects[i].spriteID;
                }
            }
        }

        SpriteRect[] slicedRects = new SpriteRect[WalkFrameCount];
        List<SpriteNameFileIdPair> nameFileIdPairs = new List<SpriteNameFileIdPair>(WalkFrameCount);

        for (int i = 0; i < WalkFrameCount; i++)
        {
            string frameName = $"NPC_VanNguyet_Walk_{i}";
            GUID spriteId = existingIds.TryGetValue(frameName, out GUID savedId) && !savedId.Empty()
                ? savedId
                : GUID.Generate();

            slicedRects[i] = new SpriteRect
            {
                name = frameName,
                spriteID = spriteId,
                rect = new Rect(i * frameWidth, 0f, frameWidth, sheetHeight),
                alignment = SpriteAlignment.BottomCenter,
                pivot = BottomCenterPivot,
                border = Vector4.zero
            };

            nameFileIdPairs.Add(new SpriteNameFileIdPair(frameName, spriteId));
        }

        dataProvider.SetSpriteRects(slicedRects);

        ISpriteNameFileIdDataProvider nameIdProvider = dataProvider.GetDataProvider<ISpriteNameFileIdDataProvider>();
        if (nameIdProvider != null)
        {
            nameIdProvider.SetNameFileIdPairs(nameFileIdPairs);
        }

        dataProvider.Apply();

        TextureImporter targetImporter = dataProvider.targetObject as TextureImporter ?? importer;
        targetImporter.SaveAndReimport();

        // Nạp lại đúng thứ tự NPC_VanNguyet_Walk_0..3 sau khi Reimport
        UnityEngine.Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(WalkSheetPath);
        Dictionary<string, Sprite> byName = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < subAssets.Length; i++)
        {
            if (subAssets[i] is Sprite sp)
            {
                byName[sp.name] = sp;
            }
        }

        Sprite[] ordered = new Sprite[WalkFrameCount];
        int loadedCount = 0;
        for (int i = 0; i < WalkFrameCount; i++)
        {
            if (byName.TryGetValue($"NPC_VanNguyet_Walk_{i}", out Sprite frame) && frame != null)
            {
                ordered[i] = frame;
                loadedCount++;
            }
        }

        report.AppendLine(
            $"- {Path.GetFileName(WalkSheetPath)}: {sheetWidth}x{sheetHeight}px | Multiple ({loadedCount}/{WalkFrameCount} khung {frameWidth:0.#}x{sheetHeight}px) | " +
            $"Pivot=(0.5, 0) | PPU={walkPpu:0.##} | CompressedHQ."
        );

        return loadedCount == WalkFrameCount ? ordered : null;
    }

    // ================= 2. DỰNG OBJECT VANNGUYET_ESCORTFOLLOWER & CON =================

    private static GameObject FindOrCreateFollowerObject(Scene activeScene, Transform expectedParent, out bool createdNew)
    {
        createdNew = false;

        // Ưu tiên tìm theo EscortFollowerController hoặc đúng tên trong toàn Scene (kể cả khi đang Inactive)
        EscortFollowerController[] existingControllers = UnityEngine.Object.FindObjectsByType<EscortFollowerController>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None
        );

        for (int i = 0; i < existingControllers.Length; i++)
        {
            if (existingControllers[i] != null && existingControllers[i].gameObject.scene == activeScene)
            {
                GameObject existingGO = existingControllers[i].gameObject;
                if (existingGO.transform.parent != expectedParent)
                {
                    Undo.SetTransformParent(existingGO.transform, expectedParent, "Reparent VanNguyet_EscortFollower beside MainCharacter");
                }
                if (existingGO.name != FollowerObjectName)
                {
                    Undo.RecordObject(existingGO, "Rename VanNguyet_EscortFollower");
                    existingGO.name = FollowerObjectName;
                }
                return existingGO;
            }
        }

        // Quét theo tên ở danh sách Root của Scene đề phòng object từng tạo chưa có script
        GameObject[] roots = activeScene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            Transform found = FindDescendantByName(roots[i].transform, FollowerObjectName);
            if (found != null)
            {
                if (found.parent != expectedParent)
                {
                    Undo.SetTransformParent(found, expectedParent, "Reparent VanNguyet_EscortFollower beside MainCharacter");
                }
                return found.gameObject;
            }
        }

        GameObject created = new GameObject(FollowerObjectName);
        Undo.RegisterCreatedObjectUndo(created, $"Create {FollowerObjectName}");
        if (expectedParent != null)
        {
            created.transform.SetParent(expectedParent, false);
        }
        createdNew = true;
        return created;
    }

    private static SpriteRenderer SetupVisualChild(
        Transform followerRoot,
        Sprite defaultSprite,
        int sortingLayerId,
        int sortingOrder,
        Material spriteLitMat)
    {
        Transform visualTr = followerRoot.Find(VisualChildName);
        if (visualTr == null)
        {
            GameObject visualGO = new GameObject(VisualChildName);
            Undo.RegisterCreatedObjectUndo(visualGO, $"Create {FollowerObjectName}/{VisualChildName}");
            visualTr = visualGO.transform;
            visualTr.SetParent(followerRoot, false);
        }

        Undo.RecordObject(visualTr, $"Reset {VisualChildName} Transform");
        visualTr.localPosition = Vector3.zero;
        visualTr.localRotation = Quaternion.identity;
        visualTr.localScale = Vector3.one;
        EditorUtility.SetDirty(visualTr);

        SpriteRenderer sr = GetOrAddComponentWithUndo<SpriteRenderer>(visualTr.gameObject);
        Undo.RecordObject(sr, $"Configure {VisualChildName} SpriteRenderer");
        if (defaultSprite != null)
        {
            sr.sprite = defaultSprite;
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

        return sr;
    }

    private static SpriteRenderer SetupContactShadowChild(
        Transform followerRoot,
        Sprite shadowSprite,
        int sortingLayerId,
        int shadowSortingOrder,
        Material spriteLitMat)
    {
        Transform shadowTr = followerRoot.Find(ShadowChildName);
        if (shadowTr == null)
        {
            GameObject shadowGO = new GameObject(ShadowChildName);
            Undo.RegisterCreatedObjectUndo(shadowGO, $"Create {FollowerObjectName}/{ShadowChildName}");
            shadowTr = shadowGO.transform;
            shadowTr.SetParent(followerRoot, false);
        }

        Undo.RecordObject(shadowTr, $"Configure {ShadowChildName} Transform");
        shadowTr.localPosition = ContactShadowLocalOffset;
        shadowTr.localRotation = Quaternion.identity;
        shadowTr.localScale = ContactShadowLocalScale;
        EditorUtility.SetDirty(shadowTr);

        SpriteRenderer sr = GetOrAddComponentWithUndo<SpriteRenderer>(shadowTr.gameObject);
        Undo.RecordObject(sr, $"Configure {ShadowChildName} SpriteRenderer");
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

        return sr;
    }

    private static void ConfigureEscortController(
        EscortFollowerController controller,
        Transform mainCharacterTransform,
        SpriteRenderer visualSR,
        SpriteRenderer shadowSR,
        Sprite idleSprite,
        Sprite[] walkSprites,
        float mainBaseHeight)
    {
        Undo.RecordObject(controller, "Configure EscortFollowerController");
        SerializedObject so = new SerializedObject(controller);
        so.Update();

        AssignObjectRef(so, "targetTransform", mainCharacterTransform);
        AssignObjectRef(so, "visualRenderer", visualSR);
        AssignObjectRef(so, "contactShadowRenderer", shadowSR);
        AssignObjectRef(so, "idleSprite", idleSprite);
        AssignSpriteArrayRef(so, "walkFrames", walkSprites);

        SetBoolProp(so, "targetDefaultFacesRight", true);
        SetBoolProp(so, "idleSpriteFacesRight", false); // NPC_VanNguyet_Idle.png quay sang trái
        SetBoolProp(so, "walkSpritesFaceRight", true);  // NPC_VanNguyet_Walk.png quay sang phải

        SetFloatProp(so, "followDistance", 1.35f);
        SetFloatProp(so, "stopThreshold", 0.08f);
        SetFloatProp(so, "moveSpeed", 5f);
        SetFloatProp(so, "walkFrameRate", 7f);
        SetFloatProp(so, "heightRatioToMain", EscortHeightRatioToMain);
        SetFloatProp(so, "fallbackMainBaseHeight", mainBaseHeight);

        so.ApplyModifiedProperties();
        EditorUtility.SetDirty(controller);
    }

    // ================= 3. TIỆN ÍCH TRA CỨU SCENE & SERIALIZED =================

    private static void ReadMainCharacterBaseline(
        PlayerController player,
        out int sortingLayerId,
        out string sortingLayerName,
        out int mainSortingOrder,
        out float mainBaseHeight)
    {
        // Ưu tiên Sorting Layer "Characters" đúng yêu cầu; nếu dự án dùng tên khác sẽ rơi về Sorting Layer của MainCharacter
        int charactersLayerId = SortingLayer.NameToID(CharactersSortingLayerName);
        sortingLayerId = charactersLayerId;
        sortingLayerName = CharactersSortingLayerName;
        mainSortingOrder = 10;
        mainBaseHeight = DefaultMainBaseHeight;

        SpriteRenderer sr = player.GetComponent<SpriteRenderer>();
        if (sr == null)
        {
            sr = player.GetComponentInChildren<SpriteRenderer>(true);
        }

        if (sr != null)
        {
            mainSortingOrder = sr.sortingOrder;
            if (!SortingLayer.IsValid(charactersLayerId))
            {
                sortingLayerId = sr.sortingLayerID;
                sortingLayerName = sr.sortingLayerName;
            }

            if (sr.sprite != null && sr.sprite.bounds.size.y > 0.1f)
            {
                mainBaseHeight = sr.sprite.bounds.size.y;
            }
        }
    }

    private static PlayerController FindPlayerInScene(Scene activeScene)
    {
        PlayerController[] players = UnityEngine.Object.FindObjectsByType<PlayerController>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None
        );

        for (int i = 0; i < players.Length; i++)
        {
            if (players[i] != null && players[i].gameObject.scene == activeScene)
            {
                return players[i];
            }
        }
        return null;
    }

    private static RoomTransitionManager FindRoomTransitionManagerInScene(Scene activeScene)
    {
        RoomTransitionManager[] managers = UnityEngine.Object.FindObjectsByType<RoomTransitionManager>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None
        );

        for (int i = 0; i < managers.Length; i++)
        {
            if (managers[i] != null && managers[i].gameObject.scene == activeScene)
            {
                return managers[i];
            }
        }
        return null;
    }

    private static Transform FindDescendantByName(Transform root, string targetName)
    {
        if (root == null) return null;

        Transform[] all = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] != null && string.Equals(all[i].name, targetName, StringComparison.OrdinalIgnoreCase))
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

    private static void AssignObjectRef(SerializedObject so, string propName, UnityEngine.Object value)
    {
        SerializedProperty prop = so.FindProperty(propName);
        if (prop != null)
        {
            prop.objectReferenceValue = value;
        }
    }

    private static void AssignSpriteArrayRef(SerializedObject so, string propName, Sprite[] sprites)
    {
        SerializedProperty prop = so.FindProperty(propName);
        if (prop == null || !prop.isArray) return;

        int count = sprites != null ? sprites.Length : 0;
        prop.arraySize = count;
        for (int i = 0; i < count; i++)
        {
            prop.GetArrayElementAtIndex(i).objectReferenceValue = sprites[i];
        }
    }

    private static void SetBoolProp(SerializedObject so, string propName, bool value)
    {
        SerializedProperty prop = so.FindProperty(propName);
        if (prop != null) prop.boolValue = value;
    }

    private static void SetFloatProp(SerializedObject so, string propName, float value)
    {
        SerializedProperty prop = so.FindProperty(propName);
        if (prop != null) prop.floatValue = value;
    }

    private static Sprite LoadSpriteAtPath(string assetPath)
    {
        if (string.IsNullOrEmpty(assetPath)) return null;
        return AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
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
