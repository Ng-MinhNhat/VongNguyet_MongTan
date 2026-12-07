#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Công cụ Unity Editor tự động gắn trọn bộ 6 ảnh nền nội thất biệt thự (Assets/Art/Backgrounds/BG_*.png|jpg)
/// vào 6 phòng tương ứng trong SampleScene (kể cả các phòng đang SetActive(false)).
/// Đảm bảo chạy nhiều lần không nhân đôi object (Idempotent), giữ nguyên trạng thái active và toàn bộ vật thể tương tác.
/// </summary>
public static class AssignInteriorBackgroundsUtility
{
    private const string BackgroundsFolder = "Assets/Art/Backgrounds";
    private const string BackgroundChildName = "Background";
    private const string BackgroundSortingLayer = "Background";
    private const int BackgroundSortingOrder = 0;

    private readonly struct RoomBackgroundMapping
    {
        public readonly string RoomObjectName;
        public readonly string FallbackRoomId;
        public readonly string SpriteName;

        public RoomBackgroundMapping(string roomObjectName, string fallbackRoomId, string spriteName)
        {
            RoomObjectName = roomObjectName;
            FallbackRoomId = fallbackRoomId;
            SpriteName = spriteName;
        }
    }

    // Bảng ánh xạ cố định giữa 6 phòng nội thất biệt thự Chương 1 và tên ảnh nền trong Assets/Art/Backgrounds
    private static readonly RoomBackgroundMapping[] InteriorRoomMappings =
    {
        new RoomBackgroundMapping("Room_SanhChinh", "Ch1_SanhChinh", "BG_SanhChinh"),
        new RoomBackgroundMapping("Room_PhongNgu",  "Ch1_PhongNgu",  "BG_PhongNgu"),
        new RoomBackgroundMapping("Room_HanhLang",  "Ch1_HanhLang",  "BG_HanhLang"),
        new RoomBackgroundMapping("Room_PhongKho",  "Ch1_PhongKho",  "BG_PhongKho"),
        new RoomBackgroundMapping("Room_PhongCoChu","Ch1_PhongCoChu","BG_PhongCoChu"),
        new RoomBackgroundMapping("Room_PhongYTe",  "Ch1_PhongYTe",  "BG_PhongYTe")
    };

    [MenuItem("Vong Nguyet/Art/6. Assign 6 Interior Backgrounds", false, 6)]
    public static void AssignSixInteriorBackgrounds()
    {
        Scene activeScene = EditorSceneManager.GetActiveScene();
        if (!activeScene.IsValid())
        {
            Debug.LogWarning("[AssignInteriorBackgroundsUtility] Không có Scene hợp lệ nào đang mở.");
            return;
        }

        // Chặn chạy nhầm trên MainMenu hoặc Scene không có hệ thống phòng
        RoomTransitionManager roomManager = UnityEngine.Object.FindFirstObjectByType<RoomTransitionManager>(FindObjectsInactive.Include);
        if (roomManager == null)
        {
            Debug.LogWarning(
                $"[AssignInteriorBackgroundsUtility] Không tìm thấy RoomTransitionManager trong Scene '{activeScene.name}'. " +
                "Hãy mở SampleScene rồi chạy lại menu này."
            );
            return;
        }

        if (!AssetDatabase.IsValidFolder(BackgroundsFolder))
        {
            Debug.LogWarning($"[AssignInteriorBackgroundsUtility] Thư mục '{BackgroundsFolder}' chưa tồn tại.");
            return;
        }

        // Thu thập toàn bộ RoomNode trong Scene (bao gồm cả 5 phòng đang SetActive(false) — KHÔNG dùng GameObject.Find)
        RoomNode[] allRoomNodes = UnityEngine.Object.FindObjectsByType<RoomNode>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        GameObject[] rootObjects = activeScene.GetRootGameObjects();

        int assignedCount = 0;
        List<string> missingRooms = new List<string>();
        List<string> missingSprites = new List<string>();

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Assign 6 Interior Backgrounds");
        int undoGroup = Undo.GetCurrentGroup();

        for (int i = 0; i < InteriorRoomMappings.Length; i++)
        {
            RoomBackgroundMapping mapping = InteriorRoomMappings[i];

            GameObject roomObj = FindRoomGameObjectIncludingInactive(activeScene, allRoomNodes, rootObjects, mapping);
            if (roomObj == null)
            {
                missingRooms.Add(mapping.RoomObjectName);
                continue;
            }

            Sprite bgSprite = FindSpriteInBackgroundsFolder(mapping.SpriteName);
            if (bgSprite == null)
            {
                missingSprites.Add($"{mapping.RoomObjectName} -> {mapping.SpriteName}");
                continue;
            }

            // Giữ nguyên trạng thái activeSelf hiện tại của từng Room_ và mọi Interactables con bên trong
            bool originalActiveState = roomObj.activeSelf;

            Transform bgTransform = EnsureBackgroundChild(roomObj.transform);
            SpriteRenderer sr = bgTransform.GetComponent<SpriteRenderer>();
            if (sr == null)
            {
                sr = Undo.AddComponent<SpriteRenderer>(bgTransform.gameObject);
            }

            Undo.RecordObject(sr, $"Assign {mapping.SpriteName}");
            sr.sprite = bgSprite;
            sr.sortingLayerName = BackgroundSortingLayer;
            sr.sortingOrder = BackgroundSortingOrder;
            sr.color = Color.white;
            EditorUtility.SetDirty(sr);

            if (roomObj.activeSelf != originalActiveState)
            {
                roomObj.SetActive(originalActiveState);
            }

            assignedCount++;
        }

        Undo.CollapseUndoOperations(undoGroup);

        if (assignedCount > 0)
        {
            EditorSceneManager.MarkSceneDirty(activeScene);
        }

        string missingRoomsNote = missingRooms.Count > 0
            ? $"\n- Thiếu GameObject phòng ({missingRooms.Count}): {string.Join(", ", missingRooms)}"
            : string.Empty;

        string missingSpritesNote = missingSprites.Count > 0
            ? $"\n- Thiếu/chưa import Sprite ({missingSprites.Count}): {string.Join(", ", missingSprites)} " +
              "(Hãy chạy 'Vong Nguyet > Art > 3. Optimize All Art Sprite Import Settings (PC 16:9)' trước)."
            : string.Empty;

        Debug.Log(
            $"[AssignInteriorBackgroundsUtility] Đã gắn nền thành công cho {assignedCount}/{InteriorRoomMappings.Length} phòng nội thất " +
            $"trong Scene '{activeScene.name}' (Sorting Layer: {BackgroundSortingLayer}, Order: {BackgroundSortingOrder})." +
            missingRoomsNote +
            missingSpritesNote +
            "\n=> Hãy bấm Ctrl + S để lưu Scene!"
        );
    }

    // ================= HÀM TIỆN ÍCH NỘI BỘ =================

    /// <summary>
    /// Tìm GameObject phòng an toàn kể cả khi đang SetActive(false) qua danh sách RoomNode và RootGameObjects của Scene.
    /// </summary>
    private static GameObject FindRoomGameObjectIncludingInactive(
        Scene activeScene,
        RoomNode[] allRoomNodes,
        GameObject[] rootObjects,
        RoomBackgroundMapping mapping)
    {
        // 1. Ưu tiên khớp chính xác tên GameObject trong danh sách RoomNode (bao gồm phòng đang inactive)
        for (int i = 0; i < allRoomNodes.Length; i++)
        {
            RoomNode node = allRoomNodes[i];
            if (node == null || node.gameObject.scene != activeScene) continue;

            if (string.Equals(node.gameObject.name, mapping.RoomObjectName, StringComparison.OrdinalIgnoreCase))
            {
                return node.gameObject;
            }
        }

        // 2. Fallback khớp theo RoomNode.RoomId trong trường hợp tên GameObject từng được đổi nhẹ
        for (int i = 0; i < allRoomNodes.Length; i++)
        {
            RoomNode node = allRoomNodes[i];
            if (node == null || node.gameObject.scene != activeScene) continue;

            if (string.Equals(node.RoomId, mapping.FallbackRoomId, StringComparison.OrdinalIgnoreCase))
            {
                return node.gameObject;
            }
        }

        // 3. Fallback duyệt trực tiếp các RootGameObjects của Scene đang mở
        for (int i = 0; i < rootObjects.Length; i++)
        {
            GameObject root = rootObjects[i];
            if (root == null) continue;

            if (string.Equals(root.name, mapping.RoomObjectName, StringComparison.OrdinalIgnoreCase))
            {
                return root;
            }

            Transform nested = root.transform.Find(mapping.RoomObjectName);
            if (nested != null)
            {
                return nested.gameObject;
            }
        }

        return null;
    }

    /// <summary>
    /// Tìm hoặc tạo mới con 'Background', đặt làm con đầu tiên (SetAsFirstSibling) ở (0,0,0), xoay 0, scale (1,1,1).
    /// </summary>
    private static Transform EnsureBackgroundChild(Transform roomTransform)
    {
        Transform bgTransform = roomTransform.Find(BackgroundChildName);
        if (bgTransform == null)
        {
            GameObject bgObj = new GameObject(BackgroundChildName);
            Undo.RegisterCreatedObjectUndo(bgObj, $"Create {roomTransform.name}/{BackgroundChildName}");
            bgTransform = bgObj.transform;
            bgTransform.SetParent(roomTransform, false);
        }
        else
        {
            Undo.RecordObject(bgTransform, $"Update {roomTransform.name}/{BackgroundChildName}");
        }

        bgTransform.SetAsFirstSibling();
        bgTransform.localPosition = Vector3.zero;
        bgTransform.localRotation = Quaternion.identity;
        bgTransform.localScale = Vector3.one;
        return bgTransform;
    }

    /// <summary>
    /// Tìm Sprite khớp tên tệp trong Assets/Art/Backgrounds (hỗ trợ cả .png và .jpg, ưu tiên khớp tên chính xác).
    /// </summary>
    private static Sprite FindSpriteInBackgroundsFolder(string spriteName)
    {
        string[] guids = AssetDatabase.FindAssets($"{spriteName} t:Sprite", new[] { BackgroundsFolder });
        Sprite partialFallback = null;

        for (int i = 0; i < guids.Length; i++)
        {
            string assetPath = AssetDatabase.GUIDToAssetPath(guids[i]);
            if (string.IsNullOrEmpty(assetPath)) continue;

            string fileNameNoExt = Path.GetFileNameWithoutExtension(assetPath);
            Sprite candidate = AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
            if (candidate == null) continue;

            // Ưu tiên khớp tuyệt đối tên tệp (VD: BG_PhongNgu khớp BG_PhongNgu.png/.jpg, tránh nhầm hậu tố khác)
            if (string.Equals(fileNameNoExt, spriteName, StringComparison.OrdinalIgnoreCase))
            {
                return candidate;
            }

            if (partialFallback == null)
            {
                partialFallback = candidate;
            }
        }

        return partialFallback;
    }
}
#endif
