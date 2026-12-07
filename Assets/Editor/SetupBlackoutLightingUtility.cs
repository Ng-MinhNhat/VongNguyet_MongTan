#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// Công cụ Unity Editor thiết lập hệ thống ánh sáng cúp điện tối hoàn toàn (Pitch-Black Outage):
/// 1) Tạo hoặc cập nhật object con PlayerAmbientGlow (Point Light 2D dịu #C8D4E6, mặc định tắt) dưới MainCharacter.
/// 2) Quét toàn bộ Light2D đèn điện trong các phòng nội thất của Scene hiện tại (loại trừ Global Light 2D,
///    đèn con của MainCharacter, đèn cửa sổ/ánh trăng Window/Moon và phòng ngoại cảnh/bệnh viện) để gán vào
///    PowerOutageLightingController.indoorElectricLights.
/// 3) Gán playerAmbientGlow và đặt outageIntensity = 0f trên PowerOutageLightingController (hỗ trợ Undo, chạy lặp an toàn).
/// </summary>
public static class SetupBlackoutLightingUtility
{
    private const string PlayerAmbientGlowName = "PlayerAmbientGlow";
    private const string FlashlightRigName = "FlashlightRig";
    private const float DefaultAmbientGlowLocalY = 1.85f;

    // Thông số vầng sáng mắt thích nghi trong bóng tối quanh MainCharacter
    private const float AmbientGlowIntensity = 0.18f;
    private const float AmbientGlowInnerRadius = 0.2f;
    private const float AmbientGlowOuterRadius = 2.0f;
    private const float AmbientGlowFalloffStrength = 0.85f;
    private static readonly Color AmbientGlowColor = new Color(0.78431374f, 0.83137256f, 0.9019608f, 1f); // #C8D4E6

    // Từ khóa loại trừ đèn ánh sáng tự nhiên (cửa sổ / ánh trăng) không bị tắt khi mất điện lưới
    private static readonly string[] NaturalLightKeywords =
    {
        "Window",
        "Moon",
        "CuaSo",
        "AnhTrang",
        "Sun",
        "Sky"
    };

    // Các phòng ngoại cảnh / không thuộc lưới điện biệt thự
    private static readonly string[] ExcludedNonMansionRoomKeywords =
    {
        "TramDungChan",
        "DeoMenhKhu",
        "BoSuoi",
        "PhongBenhVien"
    };

    [MenuItem("Vong Nguyet/Chapter 1/26. Setup Pitch-Black Outage Lighting", false, 26)]
    public static void SetupPitchBlackOutageLighting()
    {
        Scene activeScene = EditorSceneManager.GetActiveScene();
        if (!activeScene.IsValid())
        {
            Debug.LogWarning("[SetupBlackoutLightingUtility] Không có Scene hợp lệ nào đang mở.");
            return;
        }

        // Chặn chạy nhầm trên MainMenu hoặc Scene chưa có MainCharacter
        PlayerController player = FindPlayerInScene(activeScene);
        if (player == null)
        {
            Debug.LogWarning(
                $"[SetupBlackoutLightingUtility] Không tìm thấy MainCharacter (PlayerController) trong Scene '{activeScene.name}'. " +
                "Hãy mở SampleScene rồi chạy lại menu này."
            );
            return;
        }

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Setup Pitch-Black Outage Lighting");
        int undoGroup = Undo.GetCurrentGroup();

        // 1. Tạo hoặc cập nhật vầng sáng mắt thích nghi PlayerAmbientGlow dưới MainCharacter (mặc định tắt)
        int[] allSortingLayerIds = CollectAllSortingLayerIds();
        Light2D ambientGlow = EnsurePlayerAmbientGlow(player.transform, allSortingLayerIds, out bool createdGlow);

        // 2. Quét toàn bộ đèn điện nội thất trong các phòng thuộc Scene hiện tại
        List<Light2D> indoorLights = CollectIndoorElectricLights(activeScene, player.transform, out List<string> excludedNaturalLights);

        // 3. Tìm (hoặc tạo nếu thiếu) PowerOutageLightingController và gán toàn bộ tham chiếu + outageIntensity = 0f
        PowerOutageLightingController outageController = FindOrCreateOutageController(activeScene);
        Light2D globalLight = FindGlobalLightInScene(activeScene);
        PlayerFlashlightController playerFlashlight = player.GetComponent<PlayerFlashlightController>();

        Undo.RecordObject(outageController, "Configure Pitch-Black Outage Lighting");
        SerializedObject outageSO = new SerializedObject(outageController);
        outageSO.Update();

        // Đảm bảo nối đủ Global Light 2D và đèn pin nếu trường đang để trống
        AssignObjectRefIfNotNull(outageSO, "globalLight2D", globalLight);
        AssignObjectRefIfNotNull(outageSO, "playerFlashlight", playerFlashlight);

        // Gán vầng sáng mắt thích nghi & đặt cường độ Global Light khi cúp điện về 0f (tối hoàn toàn)
        AssignObjectRefIfNotNull(outageSO, "playerAmbientGlow", ambientGlow);
        SerializedProperty outageIntensityProp = outageSO.FindProperty("outageIntensity");
        if (outageIntensityProp != null)
        {
            outageIntensityProp.floatValue = 0f;
        }

        // Ghi danh sách đèn điện nội thất vào indoorElectricLights
        SerializedProperty indoorListProp = outageSO.FindProperty("indoorElectricLights");
        if (indoorListProp != null && indoorListProp.isArray)
        {
            indoorListProp.ClearArray();
            indoorListProp.arraySize = indoorLights.Count;
            for (int i = 0; i < indoorLights.Count; i++)
            {
                indoorListProp.GetArrayElementAtIndex(i).objectReferenceValue = indoorLights[i];
            }
        }

        outageSO.ApplyModifiedProperties();
        EditorUtility.SetDirty(outageController);

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(activeScene);

        // 4. In báo cáo chi tiết các đèn đã gắn và nhắc lưu Scene
        LogSummaryReport(activeScene, player, outageController, ambientGlow, createdGlow, indoorLights, excludedNaturalLights);
    }

    // ================= 1. TẠO / CẬP NHẬT PLAYER AMBIENT GLOW =================

    private static Light2D EnsurePlayerAmbientGlow(Transform playerTransform, int[] sortingLayerIds, out bool createdNew)
    {
        createdNew = false;
        Transform glowTransform = playerTransform.Find(PlayerAmbientGlowName);
        if (glowTransform == null)
        {
            GameObject glowGO = new GameObject(PlayerAmbientGlowName);
            Undo.RegisterCreatedObjectUndo(glowGO, "Create PlayerAmbientGlow");
            glowTransform = glowGO.transform;
            glowTransform.SetParent(playerTransform, false);
            createdNew = true;
        }
        else
        {
            Undo.RecordObject(glowTransform, "Update PlayerAmbientGlow Transform");
            if (!glowTransform.gameObject.activeSelf)
            {
                // Giữ GameObject con luôn active để PowerOutageLightingController bật/tắt nhanh qua Light2D.enabled
                Undo.RecordObject(glowTransform.gameObject, "Activate PlayerAmbientGlow GameObject");
                glowTransform.gameObject.SetActive(true);
            }
        }

        // Căn tâm ngang (x = 0) và độ cao ngang ngực nhân vật khớp chiều cao FlashlightRig nếu có
        float targetLocalY = DefaultAmbientGlowLocalY;
        Transform flashlightRig = playerTransform.Find(FlashlightRigName);
        if (flashlightRig != null && flashlightRig.localPosition.y > 0.1f)
        {
            targetLocalY = flashlightRig.localPosition.y;
        }

        glowTransform.localPosition = new Vector3(0f, targetLocalY, 0f);
        glowTransform.localRotation = Quaternion.identity;
        glowTransform.localScale = Vector3.one;

        Light2D glowLight = glowTransform.GetComponent<Light2D>();
        if (glowLight == null)
        {
            glowLight = Undo.AddComponent<Light2D>(glowTransform.gameObject);
        }

        Undo.RecordObject(glowLight, "Configure PlayerAmbientGlow Light2D");
        glowLight.lightType = Light2D.LightType.Point;
        glowLight.pointLightInnerAngle = 360f;
        glowLight.pointLightOuterAngle = 360f;
        glowLight.pointLightInnerRadius = AmbientGlowInnerRadius;
        glowLight.pointLightOuterRadius = AmbientGlowOuterRadius;
        glowLight.intensity = AmbientGlowIntensity;
        glowLight.color = AmbientGlowColor;
        glowLight.falloffIntensity = AmbientGlowFalloffStrength;
        ApplyTargetSortingLayers(glowLight, sortingLayerIds);

        // Mặc định tắt ngoài Scene; PowerOutageLightingController sẽ tự bật khi bước vào trạng thái cúp điện
        glowLight.enabled = false;

        EditorUtility.SetDirty(glowTransform.gameObject);
        EditorUtility.SetDirty(glowLight);
        return glowLight;
    }

    // ================= 2. QUÉT ĐÈN ĐIỆN TRONG CÁC PHÒNG NỘI THẤT =================

    private static List<Light2D> CollectIndoorElectricLights(
        Scene activeScene,
        Transform playerTransform,
        out List<string> excludedNaturalLights)
    {
        Light2D[] allLights = UnityEngine.Object.FindObjectsByType<Light2D>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        List<Light2D> result = new List<Light2D>();
        excludedNaturalLights = new List<string>();

        for (int i = 0; i < allLights.Length; i++)
        {
            Light2D light = allLights[i];
            if (light == null || light.gameObject.scene != activeScene)
            {
                continue;
            }

            // Loại trừ Global Light 2D
            if (light.lightType == Light2D.LightType.Global)
            {
                continue;
            }

            // Loại trừ toàn bộ đèn con gắn trên MainCharacter (FlashlightBeam, FlashlightHalo, PlayerAmbientGlow...)
            if (playerTransform != null && light.transform.IsChildOf(playerTransform))
            {
                continue;
            }

            // Chỉ thu thập các đèn nằm trong phòng nội thất (có RoomNode cha và không phải phòng ngoại cảnh / bệnh viện)
            RoomNode parentRoom = light.GetComponentInParent<RoomNode>(true);
            if (parentRoom == null || IsExcludedNonMansionRoom(parentRoom))
            {
                continue;
            }

            // Loại trừ đèn ánh trăng / ánh sáng cửa sổ để giữ ánh sáng tự nhiên khi cúp điện
            if (IsNaturalWindowOrMoonLight(light.transform, parentRoom.transform))
            {
                excludedNaturalLights.Add(GetHierarchyPath(light.transform));
                continue;
            }

            result.Add(light);
        }

        // Sắp xếp cố định theo đường dẫn Hierarchy để chạy lặp không xáo trộn thứ tự trên Inspector
        result.Sort((a, b) => string.Compare(GetHierarchyPath(a.transform), GetHierarchyPath(b.transform), StringComparison.Ordinal));
        return result;
    }

    private static bool IsExcludedNonMansionRoom(RoomNode room)
    {
        if (room.hideCharacterInRoom)
        {
            return true;
        }

        string roomName = room.gameObject.name;
        string roomId = room.RoomId;

        for (int i = 0; i < ExcludedNonMansionRoomKeywords.Length; i++)
        {
            string keyword = ExcludedNonMansionRoomKeywords[i];
            if ((!string.IsNullOrEmpty(roomName) && roomName.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0)
                || (!string.IsNullOrEmpty(roomId) && roomId.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsNaturalWindowOrMoonLight(Transform lightTransform, Transform stopAtRoom)
    {
        Transform current = lightTransform;
        while (current != null && current != stopAtRoom)
        {
            string objName = current.name;
            for (int i = 0; i < NaturalLightKeywords.Length; i++)
            {
                if (objName.IndexOf(NaturalLightKeywords[i], StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }
            current = current.parent;
        }

        return false;
    }

    // ================= 3. HÀM TÌM KIẾM & TIỆN ÍCH SERIALIZED =================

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

    private static Light2D FindGlobalLightInScene(Scene activeScene)
    {
        Light2D[] lights = UnityEngine.Object.FindObjectsByType<Light2D>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < lights.Length; i++)
        {
            if (lights[i] != null && lights[i].gameObject.scene == activeScene && lights[i].lightType == Light2D.LightType.Global)
            {
                return lights[i];
            }
        }
        return null;
    }

    private static PowerOutageLightingController FindOrCreateOutageController(Scene activeScene)
    {
        PowerOutageLightingController[] existing = UnityEngine.Object.FindObjectsByType<PowerOutageLightingController>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None
        );

        for (int i = 0; i < existing.Length; i++)
        {
            if (existing[i] != null && existing[i].gameObject.scene == activeScene)
            {
                return existing[i];
            }
        }

        Chapter1Director[] directors = UnityEngine.Object.FindObjectsByType<Chapter1Director>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None
        );
        for (int i = 0; i < directors.Length; i++)
        {
            if (directors[i] != null && directors[i].gameObject.scene == activeScene)
            {
                return Undo.AddComponent<PowerOutageLightingController>(directors[i].gameObject);
            }
        }

        GameObject controllerGO = new GameObject("PowerOutageLightingController");
        SceneManager.MoveGameObjectToScene(controllerGO, activeScene);
        Undo.RegisterCreatedObjectUndo(controllerGO, "Create PowerOutageLightingController");
        return Undo.AddComponent<PowerOutageLightingController>(controllerGO);
    }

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

    private static void AssignObjectRefIfNotNull(SerializedObject so, string propName, UnityEngine.Object value)
    {
        if (value == null)
        {
            return;
        }

        SerializedProperty prop = so.FindProperty(propName);
        if (prop != null)
        {
            prop.objectReferenceValue = value;
        }
    }

    private static string GetHierarchyPath(Transform target)
    {
        if (target == null)
        {
            return string.Empty;
        }

        Stack<string> segments = new Stack<string>();
        Transform current = target;
        while (current != null)
        {
            segments.Push(current.name);
            current = current.parent;
        }

        return string.Join("/", segments);
    }

    private static void LogSummaryReport(
        Scene activeScene,
        PlayerController player,
        PowerOutageLightingController controller,
        Light2D ambientGlow,
        bool createdGlow,
        List<Light2D> indoorLights,
        List<string> excludedNaturalLights)
    {
        StringBuilder sb = new StringBuilder(512);
        sb.AppendLine($"[SetupBlackoutLightingUtility] Hoàn tất thiết lập ánh sáng cúp điện tối hoàn toàn trên Scene '{activeScene.name}':");
        sb.AppendLine(
            $"- PlayerAmbientGlow ({GetHierarchyPath(ambientGlow.transform)}): " +
            $"{(createdGlow ? "đã tạo mới" : "đã cập nhật")} | Point Light 2D, Intensity={AmbientGlowIntensity:0.00}, " +
            $"Color=#C8D4E6, Radius={AmbientGlowInnerRadius:0.0}/{AmbientGlowOuterRadius:0.0}, Falloff={AmbientGlowFalloffStrength:0.00}, enabled=false."
        );
        sb.AppendLine(
            $"- PowerOutageLightingController (trên '{controller.gameObject.name}'): " +
            "đã gán playerAmbientGlow, đặt outageIntensity = 0f, giữ hệ số tăng đèn pin khi cúp điện = 1.3x."
        );

        if (indoorLights.Count > 0)
        {
            sb.AppendLine($"- Đèn điện nội thất đã gán vào indoorElectricLights ({indoorLights.Count} đèn):");
            for (int i = 0; i < indoorLights.Count; i++)
            {
                sb.AppendLine($"   + {GetHierarchyPath(indoorLights[i].transform)} ({indoorLights[i].lightType}, I={indoorLights[i].intensity:0.00})");
            }
        }
        else
        {
            sb.AppendLine(
                "- Đèn điện nội thất trong các phòng: hiện chưa có Light2D đèn bàn/đèn phòng nào trong SampleScene " +
                "(khi bổ sung đèn điện vào các phòng nội thất sau này, chỉ cần bấm chạy lại Menu 26 để tự động quét & gán)."
            );
        }

        if (excludedNaturalLights.Count > 0)
        {
            sb.AppendLine($"- Đèn tự nhiên cửa sổ/ánh trăng được giữ lại không tắt ({excludedNaturalLights.Count}): {string.Join(", ", excludedNaturalLights)}");
        }

        sb.Append("=> Hãy bấm Ctrl + S để lưu Scene!");
        Debug.Log(sb.ToString());
    }
}
#endif
