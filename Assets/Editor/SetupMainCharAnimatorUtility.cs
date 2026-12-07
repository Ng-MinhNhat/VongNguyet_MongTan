#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Công cụ Unity Editor thiết lập trọn bộ Animator (Idle/Walk), căn chỉnh Collider/FlashlightRig theo Pivot Bottom Center
/// và gán tỉ lệ phối cảnh characterScale cho 6 phòng nội thất biệt thự Chương 1.
/// Bảo toàn GUID khi chạy lặp lại (Idempotent) và ghi nhận toàn bộ thay đổi qua Undo.
/// </summary>
public static class SetupMainCharAnimatorUtility
{
    private const string AnimationsFolder = "Assets/Art/Characters/MainCharacter/Animations";
    private const string IdleSpritePath = "Assets/Art/Characters/MainCharacter/MainChar_Idle.png";
    private const string WalkSheetPath = "Assets/Art/Characters/MainCharacter/MainChar_WalkSheet.png";

    private const string IdleClipPath = "Assets/Art/Characters/MainCharacter/Animations/MainChar_Idle.anim";
    private const string WalkClipPath = "Assets/Art/Characters/MainCharacter/Animations/MainChar_Walk.anim";
    private const string AnimatorControllerPath = "Assets/Art/Characters/MainCharacter/Animations/MainChar_Animator.controller";

    private const string UrpSpriteLitMaterialPath = "Packages/com.unity.render-pipelines.universal/Runtime/Materials/Sprite-Lit-Default.mat";
    private const string IsWalkingParamName = "IsWalking";
    private const float WalkFrameRate = 7f; // Nhịp bước đi chậm rãi kiểu kinh dị Detention (7 FPS)

    private static readonly Vector2 PlayerColliderOffset = new Vector2(0f, 1.6f);
    private static readonly Vector2 PlayerColliderSize = new Vector2(0.9f, 3.2f);
    private static readonly Vector3 FlashlightRigHandLocalPos = new Vector3(0.35f, 1.85f, 0f);

    private readonly struct RoomScaleMapping
    {
        public readonly string RoomObjectName;
        public readonly string FallbackRoomId;
        public readonly float CharacterScale;

        public RoomScaleMapping(string roomObjectName, string fallbackRoomId, float characterScale)
        {
            RoomObjectName = roomObjectName;
            FallbackRoomId = fallbackRoomId;
            CharacterScale = characterScale;
        }
    }

    // Tỉ lệ độ lớn MainCharacter tinh chỉnh khớp phối cảnh từng phòng nội thất
    private static readonly RoomScaleMapping[] InteriorRoomScales =
    {
        new RoomScaleMapping("Room_SanhChinh",  "Ch1_SanhChinh",  0.85f),
        new RoomScaleMapping("Room_HanhLang",   "Ch1_HanhLang",   0.95f),
        new RoomScaleMapping("Room_PhongNgu",   "Ch1_PhongNgu",   1.0f),
        new RoomScaleMapping("Room_PhongCoChu", "Ch1_PhongCoChu", 1.0f),
        new RoomScaleMapping("Room_PhongKho",   "Ch1_PhongKho",   1.1f),
        new RoomScaleMapping("Room_PhongYTe",   "Ch1_PhongYTe",   1.1f)
    };

    [MenuItem("Vong Nguyet/Art/16. Setup MainCharacter Animator & Room Scales", false, 16)]
    public static void SetupMainCharacterAnimatorAndRoomScales()
    {
        Scene activeScene = EditorSceneManager.GetActiveScene();
        if (!activeScene.IsValid())
        {
            Debug.LogWarning("[SetupMainCharAnimatorUtility] Không có Scene hợp lệ nào đang mở.");
            return;
        }

        // 1. Nạp Sprite Idle và 4 khung Sprite Walk đã cắt ở Bước 1 (Menu 15)
        Sprite idleSprite = AssetDatabase.LoadAssetAtPath<Sprite>(IdleSpritePath);
        Sprite[] walkSprites = LoadOrderedWalkSprites();

        if (idleSprite == null || walkSprites == null)
        {
            Debug.LogError(
                "[SetupMainCharAnimatorUtility] Không nạp đủ Sprite Idle/Walk_0..3. " +
                "Hãy chạy menu 'Vong Nguyet > Art > 15. Configure MainCharacter Sprites (Idle & Walk)' trước rồi chạy lại menu này."
            );
            return;
        }

        // 2. Tạo thư mục Animations và tạo/cập nhật 2 AnimationClip + AnimatorController (bảo toàn GUID)
        EnsureFolderExists(AnimationsFolder);
        AnimationClip idleClip = CreateOrUpdateIdleClip(idleSprite);
        AnimationClip walkClip = CreateOrUpdateWalkClip(walkSprites);
        AnimatorController controller = CreateOrUpdateAnimatorController(idleClip, walkClip);
        AssetDatabase.SaveAssets();

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Setup MainCharacter Animator & Room Scales");
        int undoGroup = Undo.GetCurrentGroup();

        // 3. Cập nhật MainCharacter trong Scene đang mở (Sprite, Material Lit, Animator, Collider Bottom Center, FlashlightRig)
        bool updatedPlayer = ConfigureMainCharacterInScene(activeScene, idleSprite, controller, out string playerReport);

        // 4. Cập nhật characterScale cho 6 phòng nội thất (duyệt cả phòng đang tắt SetActive(false))
        int updatedRooms = UpdateInteriorRoomCharacterScales(activeScene, out List<string> missingRooms);

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(activeScene);

        string missingRoomsNote = missingRooms.Count > 0
            ? $"\n- Phòng không tìm thấy ({missingRooms.Count}): {string.Join(", ", missingRooms)}"
            : string.Empty;

        Debug.Log(
            $"[SetupMainCharAnimatorUtility] Hoàn tất thiết lập Animator & Tỉ lệ 6 phòng trên Scene '{activeScene.name}':\n" +
            $"- Animation Clips: MainChar_Idle.anim & MainChar_Walk.anim ({WalkFrameRate:0} FPS, loopTime = true).\n" +
            $"- Animator Controller: {AnimatorControllerPath} (Bool '{IsWalkingParamName}', Idle <-> Walk duration = 0s).\n" +
            $"- MainCharacter: {(updatedPlayer ? playerReport : "KHÔNG TÌM THẤY PlayerController trong Scene đang mở")}.\n" +
            $"- RoomNode.characterScale đã cập nhật: {updatedRooms}/{InteriorRoomScales.Length} phòng nội thất." +
            missingRoomsNote +
            "\n=> Hãy bấm Ctrl + S để lưu Scene!"
        );
    }

    // ================= 1. TẠO / CẬP NHẬT ANIMATION CLIPS & ANIMATOR CONTROLLER =================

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

        // Đặt 4 khung chính tại t = 0..3 và lặp khung 0 ở t = 4 để khung 3 hiển thị đủ trọn 1/7 giây trước khi vòng lặp quay đầu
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

        // Bảo đảm có đúng tham số Bool 'IsWalking' (không nhân đôi khi chạy lại)
        EnsureBoolParameter(controller, IsWalkingParamName);

        AnimatorStateMachine stateMachine = controller.layers[0].stateMachine;

        // Dọn sạch các state cũ trên Base Layer để dựng gọn 2 state Idle <-> Walk không bị trùng lặp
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

        // Chuyển tiếp 2 chiều tức thì (hasExitTime = false, duration = 0f) theo Bool IsWalking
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

    // ================= 2. CẬP NHẬT MAINCHARACTER TRONG SCENE =================

    private static bool ConfigureMainCharacterInScene(
        Scene activeScene,
        Sprite idleSprite,
        AnimatorController controller,
        out string report)
    {
        report = string.Empty;
        PlayerController player = FindPlayerInScene(activeScene);
        if (player == null)
        {
            return false;
        }

        GameObject playerGO = player.gameObject;

        // 2a. Gán Sprite MainChar_Idle và Material Sprite-Lit-Default để nhận ánh sáng 2D
        SpriteRenderer sr = playerGO.GetComponent<SpriteRenderer>();
        if (sr == null)
        {
            sr = playerGO.GetComponentInChildren<SpriteRenderer>(true);
        }

        if (sr != null)
        {
            Undo.RecordObject(sr, "Assign MainChar_Idle Sprite & Lit Material");
            sr.sprite = idleSprite;
            Material spriteLitMat = LoadUrpSpriteLitMaterial();
            if (spriteLitMat != null)
            {
                sr.sharedMaterial = spriteLitMat;
            }
            EditorUtility.SetDirty(sr);
        }

        // 2b. Gắn hoặc cập nhật Animator trỏ tới MainChar_Animator.controller
        Animator animator = playerGO.GetComponent<Animator>();
        if (animator == null)
        {
            animator = Undo.AddComponent<Animator>(playerGO);
        }

        Undo.RecordObject(animator, "Assign MainChar_Animator Controller");
        animator.runtimeAnimatorController = controller;
        EditorUtility.SetDirty(animator);

        // 2c. Căn chỉnh Collider2D khớp Pivot Bottom Center và chiều cao 3.2 unit
        string colliderNote = "không có Box/CapsuleCollider2D";
        BoxCollider2D boxCol = playerGO.GetComponent<BoxCollider2D>();
        if (boxCol != null)
        {
            Undo.RecordObject(boxCol, "Configure MainCharacter BoxCollider2D");
            boxCol.offset = PlayerColliderOffset;
            boxCol.size = PlayerColliderSize;
            EditorUtility.SetDirty(boxCol);
            colliderNote = $"BoxCollider2D (offset={PlayerColliderOffset}, size={PlayerColliderSize})";
        }
        else
        {
            CapsuleCollider2D capsuleCol = playerGO.GetComponent<CapsuleCollider2D>();
            if (capsuleCol != null)
            {
                Undo.RecordObject(capsuleCol, "Configure MainCharacter CapsuleCollider2D");
                capsuleCol.offset = PlayerColliderOffset;
                capsuleCol.size = PlayerColliderSize;
                EditorUtility.SetDirty(capsuleCol);
                colliderNote = $"CapsuleCollider2D (offset={PlayerColliderOffset}, size={PlayerColliderSize})";
            }
        }

        // 2d. Đưa FlashlightRig lên ngang tầm tay cầm (0.35, 1.85, 0) và căn gọn đèn con bên trong
        string flashlightNote = "chưa có FlashlightRig";
        Transform rigTransform = playerGO.transform.Find("FlashlightRig");
        if (rigTransform != null)
        {
            Undo.RecordObject(rigTransform, "Position FlashlightRig at Hand Height");
            rigTransform.localPosition = FlashlightRigHandLocalPos;
            EditorUtility.SetDirty(rigTransform);

            Transform beamTransform = rigTransform.Find("FlashlightBeam");
            if (beamTransform != null)
            {
                Undo.RecordObject(beamTransform, "Reset FlashlightBeam Local Offset");
                beamTransform.localPosition = Vector3.zero;
                EditorUtility.SetDirty(beamTransform);
            }

            Transform haloTransform = rigTransform.Find("FlashlightHalo");
            if (haloTransform != null)
            {
                Undo.RecordObject(haloTransform, "Reset FlashlightHalo Local Offset");
                haloTransform.localPosition = Vector3.zero;
                EditorUtility.SetDirty(haloTransform);
            }

            PlayerFlashlightController flashCtrl = playerGO.GetComponent<PlayerFlashlightController>();
            if (flashCtrl != null)
            {
                Undo.RecordObject(flashCtrl, "Sync Flashlight Rig Hand Offset X");
                SerializedObject flashSO = new SerializedObject(flashCtrl);
                SerializedProperty handOffsetProp = flashSO.FindProperty("rigHandOffsetX");
                if (handOffsetProp != null)
                {
                    handOffsetProp.floatValue = Mathf.Abs(FlashlightRigHandLocalPos.x);
                    flashSO.ApplyModifiedProperties();
                }
                EditorUtility.SetDirty(flashCtrl);
            }

            flashlightNote = $"FlashlightRig tại {FlashlightRigHandLocalPos}";
        }

        EditorUtility.SetDirty(playerGO);
        report = $"đã gắn Sprite Lit + Animator + {colliderNote} + {flashlightNote}";
        return true;
    }

    // ================= 3. CẬP NHẬT CHARACTER SCALE CHO 6 PHÒNG NỘI THẤT =================

    private static int UpdateInteriorRoomCharacterScales(Scene activeScene, out List<string> missingRooms)
    {
        RoomNode[] allRooms = UnityEngine.Object.FindObjectsByType<RoomNode>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        int updatedCount = 0;
        missingRooms = new List<string>();

        for (int i = 0; i < InteriorRoomScales.Length; i++)
        {
            RoomScaleMapping mapping = InteriorRoomScales[i];
            RoomNode room = FindMatchingRoom(allRooms, activeScene, mapping);
            if (room == null)
            {
                missingRooms.Add(mapping.RoomObjectName);
                continue;
            }

            Undo.RecordObject(room, $"Set CharacterScale on {room.name}");
            room.characterScale = mapping.CharacterScale;
            EditorUtility.SetDirty(room);
            updatedCount++;
        }

        return updatedCount;
    }

    // ================= HÀM TIỆN ÍCH NỘI BỘ =================

    private static Sprite[] LoadOrderedWalkSprites()
    {
        UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath(WalkSheetPath);
        if (assets == null || assets.Length == 0)
        {
            return null;
        }

        Dictionary<string, Sprite> byName = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < assets.Length; i++)
        {
            if (assets[i] is Sprite sp)
            {
                byName[sp.name] = sp;
            }
        }

        Sprite[] ordered = new Sprite[4];
        for (int i = 0; i < 4; i++)
        {
            string expectedName = $"MainChar_Walk_{i}";
            if (!byName.TryGetValue(expectedName, out Sprite found) || found == null)
            {
                return null;
            }
            ordered[i] = found;
        }

        return ordered;
    }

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

    private static RoomNode FindMatchingRoom(RoomNode[] allRooms, Scene activeScene, RoomScaleMapping mapping)
    {
        for (int i = 0; i < allRooms.Length; i++)
        {
            RoomNode room = allRooms[i];
            if (room == null || room.gameObject.scene != activeScene) continue;

            if (string.Equals(room.gameObject.name, mapping.RoomObjectName, StringComparison.OrdinalIgnoreCase))
            {
                return room;
            }
        }

        for (int i = 0; i < allRooms.Length; i++)
        {
            RoomNode room = allRooms[i];
            if (room == null || room.gameObject.scene != activeScene) continue;

            if (string.Equals(room.RoomId, mapping.FallbackRoomId, StringComparison.OrdinalIgnoreCase))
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
