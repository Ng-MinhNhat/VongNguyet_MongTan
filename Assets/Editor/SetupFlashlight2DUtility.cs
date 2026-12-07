#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// Công cụ Unity Editor thiết lập trọn bộ hệ thống Ánh sáng cúp điện Đêm 1 & Đèn pin 2D (URP Light 2D):
/// - Chuyển Material của Background trong 6 phòng nội thất sang Sprite-Lit-Default để nhận ánh sáng Light 2D.
/// - Dựng cụm đèn FlashlightRig (FlashlightBeam hình nón vàng ấm #FFE6B0 + FlashlightHalo 360° #E8EEF5)
///   dưới MainCharacter (chạy nhiều lần không nhân đôi, hỗ trợ Undo, cấu hình quét đủ mọi Sorting Layer).
/// - Gắn PlayerFlashlightController vào MainCharacter, gắn PowerOutageLightingController vào Scene và nối đủ tham chiếu.
/// - Mặc định tắt FlashlightRig lúc chưa chạy game (ban ngày sáng bình thường).
/// </summary>
public static class SetupFlashlight2DUtility
{
    private const string UrpSpriteLitMaterialPath = "Packages/com.unity.render-pipelines.universal/Runtime/Materials/Sprite-Lit-Default.mat";
    private const string UrpSpriteLitShaderName = "Universal Render Pipeline/2D/Sprite-Lit-Default";
    private const string BackgroundChildName = "Background";

    private const string FlashlightRigName = "FlashlightRig";
    private const string FlashlightBeamName = "FlashlightBeam";
    private const string FlashlightHaloName = "FlashlightHalo";
    private const string GlobalLightObjectName = "Global Light 2D";
    private const string LightingControllerObjectName = "PowerOutageLightingController";

    // Bảng màu đèn pin chuẩn Detention: chùm sáng chính vàng ấm #FFE6B0, vầng sáng quanh người lạnh dịu #E8EEF5
    private static readonly Color BeamWarmColor = new Color(1.000f, 0.902f, 0.690f, 1f); // #FFE6B0
    private static readonly Color HaloSoftColor = new Color(0.910f, 0.933f, 0.961f, 1f); // #E8EEF5

    private readonly struct InteriorRoomTarget
    {
        public readonly string ObjectName;
        public readonly string FallbackRoomId;

        public InteriorRoomTarget(string objectName, string fallbackRoomId)
        {
            ObjectName = objectName;
            FallbackRoomId = fallbackRoomId;
        }
    }

    // 6 phòng nội thất biệt thự Chương 1 cần dùng Material Sprite-Lit-Default để nhận ánh sáng đèn pin 2D
    private static readonly InteriorRoomTarget[] InteriorRooms =
    {
        new InteriorRoomTarget("Room_SanhChinh",  "Ch1_SanhChinh"),
        new InteriorRoomTarget("Room_PhongNgu",   "Ch1_PhongNgu"),
        new InteriorRoomTarget("Room_HanhLang",   "Ch1_HanhLang"),
        new InteriorRoomTarget("Room_PhongKho",   "Ch1_PhongKho"),
        new InteriorRoomTarget("Room_PhongCoChu", "Ch1_PhongCoChu"),
        new InteriorRoomTarget("Room_PhongYTe",   "Ch1_PhongYTe")
    };

    [MenuItem("Vong Nguyet/Art/14. Setup 2D Flashlight & Outage Lighting", false, 14)]
    public static void SetupFlashlightAndOutageLighting()
    {
        Scene activeScene = EditorSceneManager.GetActiveScene();
        if (!activeScene.IsValid())
        {
            Debug.LogWarning("[SetupFlashlight2DUtility] Không có Scene hợp lệ nào đang mở.");
            return;
        }

        // Chặn chạy nhầm trên MainMenu hoặc Scene không có nhân vật chính
        PlayerController player = FindPlayerInScene(activeScene);
        if (player == null)
        {
            Debug.LogWarning(
                $"[SetupFlashlight2DUtility] Không tìm thấy MainCharacter (PlayerController) trong Scene '{activeScene.name}'. " +
                "Hãy mở SampleScene rồi chạy lại menu này."
            );
            return;
        }

        Material spriteLitMat = LoadUrpSpriteLitMaterial();
        if (spriteLitMat == null)
        {
            Debug.LogError("[SetupFlashlight2DUtility] Không nạp được Material 'Sprite-Lit-Default' của URP 2D.");
            return;
        }

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Setup 2D Flashlight & Outage Lighting");
        int undoGroup = Undo.GetCurrentGroup();

        // Thu thập toàn bộ Sorting Layer ID hiện có (Background, Default, Interactables, Characters/Player, Foreground...)
        int[] allSortingLayerIds = CollectAllSortingLayerIds();

        // 1. Chuyển Material nền của 6 phòng nội thất sang Sprite-Lit-Default (kể cả phòng đang SetActive(false))
        int litUpdatedRooms = EnsureSixInteriorBackgroundsLit(activeScene, spriteLitMat, out int alreadyLitRooms, out List<string> missingRooms);

        // 2. Tìm hoặc tạo Global Light 2D trong Scene (mặc định ban ngày intensity = 1, màu trắng, phủ đủ mọi Sorting Layer)
        Light2D globalLight = EnsureGlobalLight2D(activeScene, allSortingLayerIds, out bool createdGlobalLight);

        // 3. Tạo hoặc cập nhật cụm FlashlightRig (FlashlightBeam + FlashlightHalo) dưới MainCharacter
        GameObject rigGO = EnsureFlashlightRig(player.transform, allSortingLayerIds, out Light2D beamLight, out Light2D haloLight);

        // Mặc định tắt FlashlightRig lúc chưa chạy game để giữ cảnh ban ngày sáng bình thường
        if (rigGO.activeSelf)
        {
            Undo.RecordObject(rigGO, "Disable FlashlightRig by Default");
            rigGO.SetActive(false);
            EditorUtility.SetDirty(rigGO);
        }

        // 4. Gắn PlayerFlashlightController vào MainCharacter và nối sẵn toàn bộ tham chiếu
        PlayerFlashlightController flashlightController = GetOrAddComponentWithUndo<PlayerFlashlightController>(player.gameObject);
        SpriteRenderer playerSprite = player.GetComponent<SpriteRenderer>();
        if (playerSprite == null)
        {
            playerSprite = player.GetComponentInChildren<SpriteRenderer>(true);
        }

        Undo.RecordObject(flashlightController, "Configure PlayerFlashlightController");
        SerializedObject flashSO = new SerializedObject(flashlightController);
        flashSO.Update();
        AssignObjectRef(flashSO, "flashlightRig", rigGO);
        AssignObjectRef(flashSO, "beamLight", beamLight);
        AssignObjectRef(flashSO, "haloLight", haloLight);
        AssignObjectRef(flashSO, "characterSpriteRenderer", playerSprite);
        flashSO.ApplyModifiedProperties();
        EditorUtility.SetDirty(flashlightController);

        // 5. Gắn PowerOutageLightingController vào Chapter1Director (hoặc tạo GameObject riêng) và nối Global Light 2D + Flashlight
        PowerOutageLightingController outageController = EnsureOutageLightingController(activeScene, out string controllerHostName);
        Undo.RecordObject(outageController, "Configure PowerOutageLightingController");
        SerializedObject outageSO = new SerializedObject(outageController);
        outageSO.Update();
        AssignObjectRef(outageSO, "globalLight2D", globalLight);
        AssignObjectRef(outageSO, "playerFlashlight", flashlightController);
        outageSO.ApplyModifiedProperties();
        EditorUtility.SetDirty(outageController);

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(activeScene);

        string missingRoomsNote = missingRooms.Count > 0
            ? $"\n- Phòng không tìm thấy hoặc thiếu Background ({missingRooms.Count}): {string.Join(", ", missingRooms)}"
            : string.Empty;

        Debug.Log(
            $"[SetupFlashlight2DUtility] Hoàn tất thiết lập Đèn pin & Ánh sáng cúp điện 2D trên Scene '{activeScene.name}':\n" +
            $"- 6 phòng nội thất Sprite-Lit-Default: đã chuyển mới {litUpdatedRooms}, đã đạt chuẩn sẵn {alreadyLitRooms} phòng.\n" +
            $"- Global Light 2D: {(createdGlobalLight ? "đã tạo mới" : "đã đồng bộ bản hiện có")} (Intensity = 1, Color = #FFFFFF, phủ {allSortingLayerIds.Length} Sorting Layers).\n" +
            $"- MainCharacter ({player.name}): đã dựng '{FlashlightRigName}' gồm '{FlashlightBeamName}' (#FFE6B0, 25°/58°, R=0.8/7.5, I=1.45, Falloff=0.6) & '{FlashlightHaloName}' (#E8EEF5, 360°, R=2.4, I=0.55) — mặc định tắt lúc chưa Play.\n" +
            $"- PowerOutageLightingController: gắn trên '{controllerHostName}' và đã nối đủ Global Light 2D + PlayerFlashlightController." +
            missingRoomsNote +
            "\n=> Hãy bấm Ctrl + S để lưu Scene!"
        );
    }

    // ================= 1. CHUẨN HÓA MATERIAL SPRITE-LIT-DEFAULT CHO 6 PHÒNG NỘI THẤT =================

    private static int EnsureSixInteriorBackgroundsLit(
        Scene activeScene,
        Material spriteLitMat,
        out int alreadyLitCount,
        out List<string> missingRooms)
    {
        RoomNode[] allRooms = UnityEngine.Object.FindObjectsByType<RoomNode>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        int updatedCount = 0;
        alreadyLitCount = 0;
        missingRooms = new List<string>();

        for (int i = 0; i < InteriorRooms.Length; i++)
        {
            InteriorRoomTarget target = InteriorRooms[i];
            RoomNode room = FindMatchingRoom(allRooms, activeScene, target);
            if (room == null)
            {
                missingRooms.Add(target.ObjectName);
                continue;
            }

            Transform bgTransform = room.transform.Find(BackgroundChildName);
            SpriteRenderer sr = bgTransform != null ? bgTransform.GetComponent<SpriteRenderer>() : null;
            if (sr == null)
            {
                missingRooms.Add($"{room.name}/Background");
                continue;
            }

            bool isAlreadySpriteLit = sr.sharedMaterial != null
                                      && sr.sharedMaterial.shader != null
                                      && string.Equals(sr.sharedMaterial.shader.name, UrpSpriteLitShaderName, StringComparison.Ordinal);

            if (isAlreadySpriteLit)
            {
                alreadyLitCount++;
                continue;
            }

            // Đổi từ Unlit / Sprites-Default sang URP Sprite-Lit-Default để nền nhận ánh sáng từ Light 2D
            Undo.RecordObject(sr, $"Assign Sprite-Lit-Default to {room.name}/Background");
            sr.sharedMaterial = spriteLitMat;
            EditorUtility.SetDirty(sr);
            updatedCount++;
        }

        return updatedCount;
    }

    // ================= 2. GLOBAL LIGHT 2D & FLASHLIGHT RIG =================

    private static Light2D EnsureGlobalLight2D(Scene activeScene, int[] allSortingLayerIds, out bool createdNew)
    {
        createdNew = false;
        Light2D[] allLights = UnityEngine.Object.FindObjectsByType<Light2D>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        Light2D globalLight = null;

        for (int i = 0; i < allLights.Length; i++)
        {
            if (allLights[i] != null
                && allLights[i].gameObject.scene == activeScene
                && allLights[i].lightType == Light2D.LightType.Global)
            {
                globalLight = allLights[i];
                break;
            }
        }

        if (globalLight == null)
        {
            GameObject lightGO = new GameObject(GlobalLightObjectName);
            SceneManager.MoveGameObjectToScene(lightGO, activeScene);
            Undo.RegisterCreatedObjectUndo(lightGO, "Create Global Light 2D");
            globalLight = Undo.AddComponent<Light2D>(lightGO);
            createdNew = true;
        }

        Undo.RecordObject(globalLight, "Configure Global Light 2D");
        globalLight.lightType = Light2D.LightType.Global;
        globalLight.intensity = 1f;
        globalLight.color = Color.white;
        ApplyTargetSortingLayers(globalLight, allSortingLayerIds);
        EditorUtility.SetDirty(globalLight);

        return globalLight;
    }

    private static GameObject EnsureFlashlightRig(
        Transform playerTransform,
        int[] allSortingLayerIds,
        out Light2D beamLight,
        out Light2D haloLight)
    {
        Transform rigTransform = EnsureDirectChild(playerTransform, FlashlightRigName, Vector3.zero);

        // Chùm đèn pin chính (Point Light 2D hình nón chiếu về phía trước mặt nhân vật)
        Transform beamTransform = EnsureDirectChild(rigTransform, FlashlightBeamName, new Vector3(0.25f, 0.25f, 0f));
        beamTransform.localRotation = Quaternion.Euler(0f, 0f, -90f);

        beamLight = GetOrAddComponentWithUndo<Light2D>(beamTransform.gameObject);
        Undo.RecordObject(beamLight, "Configure FlashlightBeam Light2D");
        beamLight.lightType = Light2D.LightType.Point;
        beamLight.pointLightInnerAngle = 25f;
        beamLight.pointLightOuterAngle = 58f;
        beamLight.pointLightInnerRadius = 0.8f;
        beamLight.pointLightOuterRadius = 7.5f;
        beamLight.intensity = 1.45f;
        beamLight.color = BeamWarmColor;
        beamLight.falloffIntensity = 0.6f;
        ApplyTargetSortingLayers(beamLight, allSortingLayerIds);
        EditorUtility.SetDirty(beamLight);

        // Vầng sáng 360° bán kính nhỏ dịu quanh thân nhân vật
        Transform haloTransform = EnsureDirectChild(rigTransform, FlashlightHaloName, new Vector3(0f, 0.1f, 0f));
        haloLight = GetOrAddComponentWithUndo<Light2D>(haloTransform.gameObject);
        Undo.RecordObject(haloLight, "Configure FlashlightHalo Light2D");
        haloLight.lightType = Light2D.LightType.Point;
        haloLight.pointLightInnerAngle = 360f;
        haloLight.pointLightOuterAngle = 360f;
        haloLight.pointLightInnerRadius = 0.2f;
        haloLight.pointLightOuterRadius = 2.4f;
        haloLight.intensity = 0.55f;
        haloLight.color = HaloSoftColor;
        haloLight.falloffIntensity = 0.6f;
        ApplyTargetSortingLayers(haloLight, allSortingLayerIds);
        EditorUtility.SetDirty(haloLight);

        return rigTransform.gameObject;
    }

    private static PowerOutageLightingController EnsureOutageLightingController(Scene activeScene, out string hostName)
    {
        // Ưu tiên tìm bản đã có trong Scene để tránh nhân đôi
        PowerOutageLightingController[] existing = UnityEngine.Object.FindObjectsByType<PowerOutageLightingController>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None
        );

        for (int i = 0; i < existing.Length; i++)
        {
            if (existing[i] != null && existing[i].gameObject.scene == activeScene)
            {
                hostName = existing[i].gameObject.name;
                return existing[i];
            }
        }

        // Gắn gọn cùng GameObject với Chapter1Director nếu có trong Scene
        Chapter1Director[] directors = UnityEngine.Object.FindObjectsByType<Chapter1Director>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None
        );
        for (int i = 0; i < directors.Length; i++)
        {
            if (directors[i] != null && directors[i].gameObject.scene == activeScene)
            {
                hostName = directors[i].gameObject.name;
                return GetOrAddComponentWithUndo<PowerOutageLightingController>(directors[i].gameObject);
            }
        }

        // Fallback: tạo GameObject gốc riêng nếu Scene không có Chapter1Director
        GameObject controllerGO = new GameObject(LightingControllerObjectName);
        SceneManager.MoveGameObjectToScene(controllerGO, activeScene);
        Undo.RegisterCreatedObjectUndo(controllerGO, "Create PowerOutageLightingController");
        hostName = controllerGO.name;
        return Undo.AddComponent<PowerOutageLightingController>(controllerGO);
    }

    // ================= HÀM TIỆN ÍCH NỘI BỘ =================

    /// <summary>Gán m_ApplyToSortingLayers của Light2D quét đủ toàn bộ Sorting Layer hiện có qua SerializedObject.</summary>
    private static void ApplyTargetSortingLayers(Light2D light, int[] sortingLayerIds)
    {
        if (light == null || sortingLayerIds == null || sortingLayerIds.Length == 0)
        {
            return;
        }

        SerializedObject lightSO = new SerializedObject(light);
        lightSO.Update();

        SerializedProperty layersProp = lightSO.FindProperty("m_ApplyToSortingLayers");
        if (layersProp != null && layersProp.isArray)
        {
            layersProp.arraySize = sortingLayerIds.Length;
            for (int i = 0; i < sortingLayerIds.Length; i++)
            {
                layersProp.GetArrayElementAtIndex(i).intValue = sortingLayerIds[i];
            }
            lightSO.ApplyModifiedProperties();
        }
    }

    private static int[] CollectAllSortingLayerIds()
    {
        SortingLayer[] layers = SortingLayer.layers;
        int[] ids = new int[layers.Length];
        for (int i = 0; i < layers.Length; i++)
        {
            ids[i] = layers[i].id;
        }
        return ids;
    }

    private static Material LoadUrpSpriteLitMaterial()
    {
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(UrpSpriteLitMaterialPath);
        if (mat != null)
        {
            return mat;
        }

        // Fallback quét toàn bộ project/packages theo tên Sprite-Lit-Default
        string[] guids = AssetDatabase.FindAssets("Sprite-Lit-Default t:Material");
        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            Material candidate = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (candidate != null)
            {
                return candidate;
            }
        }

        return null;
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

    private static RoomNode FindMatchingRoom(RoomNode[] allRooms, Scene activeScene, InteriorRoomTarget target)
    {
        for (int i = 0; i < allRooms.Length; i++)
        {
            RoomNode room = allRooms[i];
            if (room == null || room.gameObject.scene != activeScene) continue;

            if (string.Equals(room.gameObject.name, target.ObjectName, StringComparison.OrdinalIgnoreCase))
            {
                return room;
            }
        }

        for (int i = 0; i < allRooms.Length; i++)
        {
            RoomNode room = allRooms[i];
            if (room == null || room.gameObject.scene != activeScene) continue;

            if (string.Equals(room.RoomId, target.FallbackRoomId, StringComparison.OrdinalIgnoreCase))
            {
                return room;
            }
        }

        return null;
    }

    private static Transform EnsureDirectChild(Transform parent, string childName, Vector3 localPosition)
    {
        Transform child = parent.Find(childName);
        if (child == null)
        {
            GameObject obj = new GameObject(childName);
            Undo.RegisterCreatedObjectUndo(obj, $"Create {childName}");
            child = obj.transform;
            child.SetParent(parent, false);
        }
        else
        {
            Undo.RecordObject(child, $"Update {childName}");
        }

        child.localPosition = localPosition;
        child.localRotation = Quaternion.identity;
        child.localScale = Vector3.one;
        return child;
    }

    private static T GetOrAddComponentWithUndo<T>(GameObject target) where T : Component
    {
        T comp = target.GetComponent<T>();
        if (comp == null)
        {
            comp = Undo.AddComponent<T>(target);
        }
        return comp;
    }

    private static void AssignObjectRef(SerializedObject so, string propName, UnityEngine.Object value)
    {
        SerializedProperty prop = so.FindProperty(propName);
        if (prop != null)
        {
            prop.objectReferenceValue = value;
        }
    }
}
#endif
