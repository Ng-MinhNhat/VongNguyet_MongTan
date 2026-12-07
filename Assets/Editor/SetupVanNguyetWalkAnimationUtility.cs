#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEditor.U2D.Sprites;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Công cụ Unity Editor chuẩn hóa, cắt khung hình (slice) và đấu nối trọn bộ hoạt ảnh bước đi (Walk Animation)
/// cho Vân Nguyệt theo kiến trúc đồng bộ với MainCharacter:
/// - Cấu hình TextureImporter cho NPC_VanNguyet_WalkSheet.png (Multiple, 4 khung ngang 512x1024, Pivot Bottom Center,
///   CompressedHQ, đồng bộ PPU với NPC_VanNguyet_Idle.png để chuyển Idle <-> Walk không bị nhảy chiều cao).
/// - Tạo/cập nhật Anim_VanNguyet_Idle.anim, Anim_VanNguyet_Walk.anim (7 FPS, loopTime = true) và AC_VanNguyet.controller
///   (2 state Idle mặc định <-> Walk qua Bool IsWalking, chuyển tức thì duration = 0f).
/// - Gắn/cập nhật Animator lên đối tượng NpcVisual của VanNguyet_EscortFollower (và NPC_VanNguyet tĩnh không dùng pose nằm giường)
///   trong Scene đang mở, đồng bộ tham chiếu trên EscortFollowerController.
/// Hỗ trợ Undo, FindObjectsInactive.Include và chạy lặp lại nhiều lần an toàn (Idempotent, bảo toàn GUID).
/// </summary>
public static class SetupVanNguyetWalkAnimationUtility
{
    private const string AnimationsFolder = "Assets/Art/Characters/NPCs/VanNguyet/Animations";

    private const string IdleSpritePath = "Assets/Art/Characters/NPCs/VanNguyet/NPC_VanNguyet_Idle.png";
    private const string WalkSheetPath = "Assets/Art/Characters/NPCs/VanNguyet/NPC_VanNguyet_WalkSheet.png";

    private const string IdleClipPath = "Assets/Art/Characters/NPCs/VanNguyet/Animations/Anim_VanNguyet_Idle.anim";
    private const string WalkClipPath = "Assets/Art/Characters/NPCs/VanNguyet/Animations/Anim_VanNguyet_Walk.anim";
    private const string AnimatorControllerPath = "Assets/Art/Characters/NPCs/VanNguyet/Animations/AC_VanNguyet.controller";

    private const string IsWalkingParamName = "IsWalking";
    private const float WalkFrameRate = 7f; // Khớp nhịp bước chậm kiểu Detention của MainCharacter (7 FPS)
    private const float BaseVanNguyetWorldHeight = 2.85f; // Mốc PPU chuẩn đồng bộ với Menu 23 & Menu 34
    private const int DefaultWalkColumns = 4;
    private static readonly Vector2 BottomCenterPivot = new Vector2(0.5f, 0f);

    [MenuItem("Vong Nguyet/Art/39. Setup Van Nguyet Walk Animation", false, 39)]
    public static void SetupVanNguyetWalkAnimation()
    {
        AssetDatabase.Refresh();

        StringBuilder report = new StringBuilder(1024);
        report.AppendLine("[SetupVanNguyetWalkAnimationUtility] Tổng kết cắt khung & đấu nối Walk Animation cho Vân Nguyệt:");

        // 1. Nạp NPC_VanNguyet_Idle và đọc PPU chuẩn để đồng bộ chiều cao tuyệt đối giữa Idle và Walk
        Sprite idleSprite = LoadIdleSpriteAndReadPpu(out float referencePpu, report);
        if (idleSprite == null)
        {
            Debug.LogError(
                $"[SetupVanNguyetWalkAnimationUtility] Không tìm thấy Sprite Idle tại '{IdleSpritePath}'. " +
                "Hãy kiểm tra lại tệp NPC_VanNguyet_Idle.png rồi chạy lại Menu 39."
            );
            return;
        }

        // 2. Cấu hình TextureImporter & cắt khung hình tự động cho NPC_VanNguyet_WalkSheet.png (bảo toàn GUID/spriteID)
        Sprite[] walkSprites = SliceAndLoadWalkSheet(referencePpu, out int slicedFrameCount, report);
        if (walkSprites == null || walkSprites.Length == 0)
        {
            Debug.LogError(
                $"[SetupVanNguyetWalkAnimationUtility] Không thể cắt hoặc nạp khung hình từ '{WalkSheetPath}'. " +
                "Hãy kiểm tra tệp PNG đã nằm đúng đường dẫn chưa."
            );
            return;
        }

        // 3. Tạo thư mục Animations và tạo/cập nhật 2 AnimationClip + AnimatorController (bảo toàn GUID)
        EnsureFolderExists(AnimationsFolder);
        AnimationClip idleClip = CreateOrUpdateIdleClip(idleSprite);
        AnimationClip walkClip = CreateOrUpdateWalkClip(walkSprites);
        AnimatorController controller = CreateOrUpdateAnimatorController(idleClip, walkClip);
        AssetDatabase.SaveAssets();

        report.AppendLine($"- Animation Clips: {Path.GetFileName(IdleClipPath)} & {Path.GetFileName(WalkClipPath)} ({slicedFrameCount} khung, {WalkFrameRate:0} FPS, loopTime=true).");
        report.AppendLine($"- Animator Controller: {AnimatorControllerPath} (Idle mặc định <-> Walk qua Bool '{IsWalkingParamName}', duration=0s).");

        // 4. Đấu nối Animator vào các đối tượng Vân Nguyệt trong Scene đang mở (FindObjectsInactive.Include + Undo)
        Scene activeScene = EditorSceneManager.GetActiveScene();
        if (!activeScene.IsValid())
        {
            report.AppendLine("- Lưu ý: Không có Scene hợp lệ đang mở, chỉ hoàn tất bước cắt Sprite & tạo Animation.");
            Debug.Log(report.ToString());
            return;
        }

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Setup Van Nguyet Walk Animation");
        int undoGroup = Undo.GetCurrentGroup();

        int escortWiredCount = WireEscortFollowersInScene(activeScene, controller, idleSprite, walkSprites, report);
        int staticNpcWiredCount = WireStaticStandingVanNguyetInScene(activeScene, controller, report);

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(activeScene);

        report.AppendLine($"- Tổng số đối tượng đã gắn Animator trên Scene '{activeScene.name}': EscortFollower={escortWiredCount}, NPC tĩnh đứng sàn={staticNpcWiredCount}.");
        report.Append("=> Hãy bấm Ctrl + S để lưu Scene!");
        Debug.Log(report.ToString());
    }

    // ================= 1. ĐỌC IDLE PPU & CẮT KHUNG WALK SHEET (UNITY 6 API) =================

    private static Sprite LoadIdleSpriteAndReadPpu(out float referencePpu, StringBuilder report)
    {
        referencePpu = 1024f / BaseVanNguyetWorldHeight;

        if (!File.Exists(IdleSpritePath))
        {
            return null;
        }

        Sprite idle = AssetDatabase.LoadAssetAtPath<Sprite>(IdleSpritePath);
        if (idle != null && idle.pixelsPerUnit > 1f)
        {
            referencePpu = idle.pixelsPerUnit;
            report.AppendLine($"- {Path.GetFileName(IdleSpritePath)}: PPU={referencePpu:0.##} (cao {idle.bounds.size.y:0.00} unit, Pivot Bottom Center).");
            return idle;
        }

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
            report.AppendLine($"- {Path.GetFileName(IdleSpritePath)}: Đã chuẩn hóa (PPU={referencePpu:0.##}, Pivot Bottom Center).");
        }

        return idle;
    }

    private static Sprite[] SliceAndLoadWalkSheet(float referencePpu, out int frameCount, StringBuilder report)
    {
        frameCount = 0;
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

        // Xác định số cột khung hình ngang theo tỉ lệ ảnh thực tế (2048x1024 -> 4 khung 512x1024)
        int cols = ResolveColumnCount(sheetWidth, sheetHeight);
        float frameWidth = (float)sheetWidth / cols;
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

        // Cắt khung hình bằng ISpriteEditorDataProvider (API Unity 6) và bảo toàn spriteID/GUID cũ khi chạy lại
        SpriteDataProviderFactories factories = new SpriteDataProviderFactories();
        factories.Init();

        ISpriteEditorDataProvider dataProvider = factories.GetSpriteEditorDataProviderFromObject(importer);
        if (dataProvider == null)
        {
            Debug.LogError("[SetupVanNguyetWalkAnimationUtility] Không khởi tạo được ISpriteEditorDataProvider cho NPC_VanNguyet_WalkSheet.png.");
            return null;
        }

        dataProvider.InitSpriteEditorDataProvider();

        Dictionary<string, GUID> existingIdsByName = new Dictionary<string, GUID>(StringComparer.Ordinal);
        SpriteRect[] existingRects = dataProvider.GetSpriteRects();
        if (existingRects != null)
        {
            for (int i = 0; i < existingRects.Length; i++)
            {
                if (existingRects[i] != null && !string.IsNullOrEmpty(existingRects[i].name))
                {
                    existingIdsByName[existingRects[i].name] = existingRects[i].spriteID;
                }
            }
        }

        SpriteRect[] slicedRects = new SpriteRect[cols];
        List<SpriteNameFileIdPair> nameFileIdPairs = new List<SpriteNameFileIdPair>(cols);

        for (int i = 0; i < cols; i++)
        {
            string frameName = $"NPC_VanNguyet_Walk_{i}";
            GUID spriteId = existingIdsByName.TryGetValue(frameName, out GUID savedId) && !savedId.Empty()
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

        // Nạp lại đúng thứ tự NPC_VanNguyet_Walk_0..(cols-1) sau khi Reimport
        UnityEngine.Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(WalkSheetPath);
        Dictionary<string, Sprite> byName = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < subAssets.Length; i++)
        {
            if (subAssets[i] is Sprite sp)
            {
                byName[sp.name] = sp;
            }
        }

        Sprite[] ordered = new Sprite[cols];
        int loadedCount = 0;
        for (int i = 0; i < cols; i++)
        {
            if (byName.TryGetValue($"NPC_VanNguyet_Walk_{i}", out Sprite frame) && frame != null)
            {
                ordered[i] = frame;
                loadedCount++;
            }
        }

        frameCount = loadedCount;
        report.AppendLine(
            $"- {Path.GetFileName(WalkSheetPath)}: {sheetWidth}x{sheetHeight}px | Multiple ({loadedCount}/{cols} khung {frameWidth:0.#}x{sheetHeight}px) | " +
            $"Pivot=(0.5, 0) | PPU={walkPpu:0.##} | CompressedHQ."
        );

        return loadedCount == cols ? ordered : null;
    }

    private static int ResolveColumnCount(int sheetWidth, int sheetHeight)
    {
        if (sheetWidth <= 0 || sheetHeight <= 0)
        {
            return DefaultWalkColumns;
        }

        // Khung nhân vật đứng chuẩn tỉ lệ 1:2 (VD: 512x1024 -> 4 cột cho 2048x1024)
        float estimatedCols = (float)sheetWidth / (sheetHeight * 0.5f);
        int roundedCols = Mathf.RoundToInt(estimatedCols);
        return Mathf.Clamp(roundedCols, 2, 12);
    }

    // ================= 2. TẠO / CẬP NHẬT ANIMATION CLIPS & ANIMATOR CONTROLLER =================

    private static AnimationClip CreateOrUpdateIdleClip(Sprite idleSprite)
    {
        AnimationClip clip = LoadOrCreateAnimationClip(IdleClipPath);
        clip.frameRate = WalkFrameRate;

        EditorCurveBinding spriteBinding = EditorCurveBinding.PPtrCurve(string.Empty, typeof(SpriteRenderer), "m_Sprite");
        ObjectReferenceKeyframe[] keyframes =
        {
            new ObjectReferenceKeyframe { time = 0f, value = idleSprite }
        };

        AnimationUtility.SetObjectReferenceCurve(clip, spriteBinding, keyframes);
        ApplyLoopSettings(clip, loopTime: true);
        EditorUtility.SetDirty(clip);
        return clip;
    }

    private static AnimationClip CreateOrUpdateWalkClip(Sprite[] walkSprites)
    {
        AnimationClip clip = LoadOrCreateAnimationClip(WalkClipPath);
        clip.frameRate = WalkFrameRate;

        float frameDuration = 1f / WalkFrameRate;
        EditorCurveBinding spriteBinding = EditorCurveBinding.PPtrCurve(string.Empty, typeof(SpriteRenderer), "m_Sprite");

        // Đặt đủ N khung chính và lặp khung 0 ở cuối để khung cuối giữ trọn 1/7 giây trước khi quay vòng mượt mà
        ObjectReferenceKeyframe[] keyframes = new ObjectReferenceKeyframe[walkSprites.Length + 1];
        for (int i = 0; i < walkSprites.Length; i++)
        {
            keyframes[i] = new ObjectReferenceKeyframe
            {
                time = i * frameDuration,
                value = walkSprites[i]
            };
        }

        keyframes[walkSprites.Length] = new ObjectReferenceKeyframe
        {
            time = walkSprites.Length * frameDuration,
            value = walkSprites[0]
        };

        AnimationUtility.SetObjectReferenceCurve(clip, spriteBinding, keyframes);
        ApplyLoopSettings(clip, loopTime: true);
        EditorUtility.SetDirty(clip);
        return clip;
    }

    private static AnimationClip LoadOrCreateAnimationClip(string assetPath)
    {
        AnimationClip existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(assetPath);
        if (existing != null)
        {
            existing.ClearCurves();
            return existing;
        }

        AnimationClip created = new AnimationClip();
        AssetDatabase.CreateAsset(created, assetPath);
        return created;
    }

    private static void ApplyLoopSettings(AnimationClip clip, bool loopTime)
    {
        AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = loopTime;
        AnimationUtility.SetAnimationClipSettings(clip, settings);
    }

    private static AnimatorController CreateOrUpdateAnimatorController(AnimationClip idleClip, AnimationClip walkClip)
    {
        AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(AnimatorControllerPath);
        if (controller == null)
        {
            controller = AnimatorController.CreateAnimatorControllerAtPath(AnimatorControllerPath);
        }

        EnsureBoolParameter(controller, IsWalkingParamName);

        AnimatorStateMachine stateMachine = controller.layers[0].stateMachine;

        // Xóa các state cũ trên Base Layer để đảm bảo chạy lặp lại không sinh state trùng lặp
        ChildAnimatorState[] existingStates = stateMachine.states;
        for (int i = existingStates.Length - 1; i >= 0; i--)
        {
            stateMachine.RemoveState(existingStates[i].state);
        }

        AnimatorState idleState = stateMachine.AddState("Idle", new Vector3(260f, 80f, 0f));
        idleState.motion = idleClip;
        stateMachine.defaultState = idleState;

        AnimatorState walkState = stateMachine.AddState("Walk", new Vector3(540f, 80f, 0f));
        walkState.motion = walkClip;

        // Chuyển tiếp tức thì 2 chiều (hasExitTime = false, duration = 0f) theo Bool IsWalking
        AnimatorStateTransition toWalk = idleState.AddTransition(walkState);
        toWalk.hasExitTime = false;
        toWalk.exitTime = 0f;
        toWalk.hasFixedDuration = true;
        toWalk.duration = 0f;
        toWalk.AddCondition(AnimatorConditionMode.If, 0f, IsWalkingParamName);

        AnimatorStateTransition toIdle = walkState.AddTransition(idleState);
        toIdle.hasExitTime = false;
        toIdle.exitTime = 0f;
        toIdle.hasFixedDuration = true;
        toIdle.duration = 0f;
        toIdle.AddCondition(AnimatorConditionMode.IfNot, 0f, IsWalkingParamName);

        EditorUtility.SetDirty(stateMachine);
        EditorUtility.SetDirty(controller);
        return controller;
    }

    private static void EnsureBoolParameter(AnimatorController controller, string paramName)
    {
        AnimatorControllerParameter[] parameters = controller.parameters;
        for (int i = 0; i < parameters.Length; i++)
        {
            if (string.Equals(parameters[i].name, paramName, StringComparison.Ordinal))
            {
                if (parameters[i].type == AnimatorControllerParameterType.Bool)
                {
                    return;
                }

                controller.RemoveParameter(i);
                break;
            }
        }

        controller.AddParameter(paramName, AnimatorControllerParameterType.Bool);
    }

    // ================= 3. ĐẤU NỐI ANIMATOR VÀO SCENE (VANNGUYET_ESCORTFOLLOWER & NPC TĨNH) =================

    private static int WireEscortFollowersInScene(
        Scene activeScene,
        AnimatorController controller,
        Sprite idleSprite,
        Sprite[] walkSprites,
        StringBuilder report)
    {
        EscortFollowerController[] followers = UnityEngine.Object.FindObjectsByType<EscortFollowerController>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None
        );

        int wiredCount = 0;
        for (int i = 0; i < followers.Length; i++)
        {
            EscortFollowerController follower = followers[i];
            if (follower == null || follower.gameObject.scene != activeScene)
            {
                continue;
            }

            // Tìm đúng GameObject chứa SpriteRenderer (NpcVisual) để khớp EditorCurveBinding path ""
            SpriteRenderer visualSR = ResolveVisualRenderer(follower.transform);
            GameObject animatorHost = visualSR != null ? visualSR.gameObject : follower.gameObject;

            Animator animator = animatorHost.GetComponent<Animator>();
            if (animator == null)
            {
                animator = Undo.AddComponent<Animator>(animatorHost);
            }

            Undo.RecordObject(animator, "Assign AC_VanNguyet Controller to EscortFollower");
            animator.runtimeAnimatorController = controller;
            animator.enabled = true;
            EditorUtility.SetDirty(animator);

            // Nếu trước đây có Animator gắn nhầm trên object cha không chứa SpriteRenderer thì dọn gọn tránh xung đột
            if (animatorHost != follower.gameObject && follower.GetComponent<SpriteRenderer>() == null)
            {
                Animator strayRootAnimator = follower.GetComponent<Animator>();
                if (strayRootAnimator != null)
                {
                    Undo.DestroyObjectImmediate(strayRootAnimator);
                }
            }

            if (visualSR != null && visualSR.sprite == null)
            {
                Undo.RecordObject(visualSR, "Assign Default Idle Sprite to NpcVisual");
                visualSR.sprite = idleSprite;
                EditorUtility.SetDirty(visualSR);
            }

            // Đồng bộ toàn bộ trường SerializeField trên EscortFollowerController (Animator + Idle/Walk fallback + hướng mặt)
            Undo.RecordObject(follower, "Wire Animator & Walk Frames to EscortFollowerController");
            SerializedObject so = new SerializedObject(follower);
            so.Update();

            AssignObjectRef(so, "visualRenderer", visualSR);
            AssignObjectRef(so, "visualAnimator", animator);
            AssignObjectRef(so, "idleSprite", idleSprite);
            AssignSpriteArrayRef(so, "walkFrames", walkSprites);
            SetBoolProp(so, "idleSpriteFacesRight", false); // NPC_VanNguyet_Idle.png quay trái
            SetBoolProp(so, "walkSpritesFaceRight", true);  // NPC_VanNguyet_WalkSheet.png quay phải
            SetFloatProp(so, "walkFrameRate", WalkFrameRate);

            so.ApplyModifiedProperties();
            EditorUtility.SetDirty(follower);

            report.AppendLine(
                $"- Đã nối '{follower.name}/{animatorHost.name}': Animator=AC_VanNguyet.controller, " +
                $"Idle quay trái (false), Walk quay phải (true), fallback {walkSprites.Length} khung."
            );
            wiredCount++;
        }

        if (wiredCount == 0)
        {
            report.AppendLine(
                "- Lưu ý: Chưa tìm thấy VanNguyet_EscortFollower trong Scene. " +
                "Hãy chạy Menu 34 (Setup VanNguyet Walk Sprite & Escort Follower) trước rồi chạy lại Menu 39."
            );
        }

        return wiredCount;
    }

    private static int WireStaticStandingVanNguyetInScene(
        Scene activeScene,
        AnimatorController controller,
        StringBuilder report)
    {
        int wiredCount = 0;
        GameObject[] roots = activeScene.GetRootGameObjects();

        for (int r = 0; r < roots.Length; r++)
        {
            Transform[] descendants = roots[r].GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < descendants.Length; i++)
            {
                Transform tr = descendants[i];
                if (tr == null) continue;

                // Chỉ gắn cho NPC Vân Nguyệt đứng sàn (VD: Room_SanhChinh/Npc_VanNguyet),
                // bỏ qua EscortFollower (đã xử lý ở trên) và bỏ qua object có NpcPoseStateController (nằm giường sốt ở Room_PhongNgu)
                if (!string.Equals(tr.name, "Npc_VanNguyet", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(tr.name, "NPC_VanNguyet", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (tr.GetComponent<EscortFollowerController>() != null
                    || tr.GetComponent<NpcPoseStateController>() != null)
                {
                    continue;
                }

                SpriteRenderer visualSR = ResolveVisualRenderer(tr);
                if (visualSR == null) continue;

                Animator animator = visualSR.gameObject.GetComponent<Animator>();
                if (animator == null)
                {
                    animator = Undo.AddComponent<Animator>(visualSR.gameObject);
                }

                Undo.RecordObject(animator, "Assign AC_VanNguyet Controller to Static VanNguyet");
                animator.runtimeAnimatorController = controller;
                animator.enabled = true;
                EditorUtility.SetDirty(animator);

                report.AppendLine($"- Đã nối NPC tĩnh '{GetHierarchyPath(visualSR.transform)}': Animator=AC_VanNguyet.controller (mặc định Idle).");
                wiredCount++;
            }
        }

        return wiredCount;
    }

    // ================= 4. TIỆN ÍCH NỘI BỘ =================

    private static SpriteRenderer ResolveVisualRenderer(Transform npcRoot)
    {
        if (npcRoot == null) return null;

        Transform visualTr = npcRoot.Find("NpcVisual");
        if (visualTr != null)
        {
            SpriteRenderer sr = visualTr.GetComponent<SpriteRenderer>();
            if (sr != null) return sr;
        }

        SpriteRenderer rootSr = npcRoot.GetComponent<SpriteRenderer>();
        if (rootSr != null) return rootSr;

        return npcRoot.GetComponentInChildren<SpriteRenderer>(true);
    }

    private static string GetHierarchyPath(Transform target)
    {
        if (target == null) return string.Empty;

        string path = target.name;
        Transform current = target.parent;
        while (current != null)
        {
            path = $"{current.name}/{path}";
            current = current.parent;
        }
        return path;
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
