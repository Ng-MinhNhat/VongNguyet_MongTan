#if UNITY_EDITOR
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Công cụ Unity Editor chuẩn hóa Camera 16:9 (Orthographic Size = 5, nền đen)
/// và tự động phóng đồng đều (uniform scale) toàn bộ ảnh Background trong mọi RoomNode của Scene
/// để phủ kín 4 cạnh khung hình 16:9 mà không bị méo tỉ lệ hay hở viền.
/// </summary>
public static class FixCameraAndBackgroundFitUtility
{
    private const string BackgroundChildName = "Background";
    private const float TargetOrthographicSize = 5f;

    // Dư nhẹ 0.05 unit ở chiều cao (10.05 thay vì 10.00) để khử hoàn toàn khe hở sub-pixel ở 4 mép màn hình
    private const float TargetBackgroundHeight = 10.05f;
    private const float TargetBackgroundWidth = TargetBackgroundHeight * (16f / 9f);

    [MenuItem("Vong Nguyet/Art/7. Fix Camera & Auto-Fit All Room Backgrounds (16:9)", false, 7)]
    public static void FixCameraAndAutoFitAllRoomBackgrounds()
    {
        Scene activeScene = EditorSceneManager.GetActiveScene();
        if (!activeScene.IsValid())
        {
            Debug.LogWarning("[FixCameraAndBackgroundFitUtility] Không có Scene hợp lệ nào đang mở.");
            return;
        }

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Fix Camera & Auto-Fit Room Backgrounds (16:9)");
        int undoGroup = Undo.GetCurrentGroup();

        bool didModifyScene = false;

        // 1. Chỉnh nền Main Camera sang màu đen tuyệt đối (và đồng bộ Orthographic Size = 5 nếu là camera 2D)
        Camera mainCam = FindMainCameraInScene(activeScene);
        if (mainCam != null)
        {
            Undo.RecordObject(mainCam, "Set Main Camera Background Black");
            mainCam.backgroundColor = Color.black;
            if (mainCam.orthographic)
            {
                mainCam.orthographicSize = TargetOrthographicSize;
            }
            EditorUtility.SetDirty(mainCam);
            didModifyScene = true;
        }

        // 2. Đặt CinemachineCamera Lens.OrthographicSize = 5f
        CinemachineCamera cmCamera = UnityEngine.Object.FindFirstObjectByType<CinemachineCamera>(FindObjectsInactive.Include);
        if (cmCamera != null && cmCamera.gameObject.scene == activeScene)
        {
            Undo.RecordObject(cmCamera, "Set CinemachineCamera OrthographicSize = 5");
            LensSettings lens = cmCamera.Lens;
            lens.OrthographicSize = TargetOrthographicSize;
            cmCamera.Lens = lens;
            EditorUtility.SetDirty(cmCamera);
            didModifyScene = true;
        }
        else
        {
            cmCamera = null;
        }

        // 3. Duyệt toàn bộ RoomNode trong Scene (bao gồm cả các phòng đang tắt SetActive(false))
        RoomNode[] allRooms = UnityEngine.Object.FindObjectsByType<RoomNode>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        int fittedRoomCount = 0;
        List<string> skippedRooms = new List<string>();

        for (int i = 0; i < allRooms.Length; i++)
        {
            RoomNode room = allRooms[i];
            if (room == null || room.gameObject.scene != activeScene)
            {
                continue;
            }

            Transform bgTransform = room.transform.Find(BackgroundChildName);
            SpriteRenderer sr = bgTransform != null ? bgTransform.GetComponent<SpriteRenderer>() : null;
            if (sr == null || sr.sprite == null)
            {
                skippedRooms.Add(room.gameObject.name);
                continue;
            }

            // Đọc sr.sprite.bounds (kích thước gốc chưa nhân localScale) để công thức phóng chạy lặp nhiều lần vẫn cho kết quả y hệt
            Bounds spriteBounds = sr.sprite.bounds;
            if (spriteBounds.size.x <= 0.0001f || spriteBounds.size.y <= 0.0001f)
            {
                skippedRooms.Add(room.gameObject.name);
                continue;
            }

            float scaleFactor = Mathf.Max(
                TargetBackgroundWidth / spriteBounds.size.x,
                TargetBackgroundHeight / spriteBounds.size.y
            );

            Undo.RecordObject(bgTransform, $"Auto-Fit {room.gameObject.name} Background");
            bgTransform.localPosition = Vector3.zero;
            bgTransform.localScale = new Vector3(scaleFactor, scaleFactor, 1f);
            EditorUtility.SetDirty(bgTransform);

            fittedRoomCount++;
            didModifyScene = true;
        }

        Undo.CollapseUndoOperations(undoGroup);

        if (didModifyScene)
        {
            EditorSceneManager.MarkSceneDirty(activeScene);
        }

        string skippedNote = skippedRooms.Count > 0
            ? $"\n- Bỏ qua ({skippedRooms.Count} phòng chưa có Background/Sprite): {string.Join(", ", skippedRooms)}"
            : string.Empty;

        Debug.Log(
            $"[FixCameraAndBackgroundFitUtility] Hoàn tất căn chuẩn Camera & Ảnh nền 16:9 trong Scene '{activeScene.name}'!\n" +
            $"- Main Camera: {(mainCam != null ? "Đã đặt backgroundColor = Color.black" : "Không tìm thấy")}\n" +
            $"- CinemachineCamera: {(cmCamera != null ? $"Đã đặt Lens.OrthographicSize = {TargetOrthographicSize:0.##}" : "Không tìm thấy")}\n" +
            $"- Đã căn khít (uniform scale phủ kín 16:9) cho {fittedRoomCount} phòng." +
            skippedNote +
            "\n=> Hãy bấm Ctrl + S để lưu Scene!"
        );
    }

    private static Camera FindMainCameraInScene(Scene activeScene)
    {
        if (Camera.main != null && Camera.main.gameObject.scene == activeScene)
        {
            return Camera.main;
        }

        Camera[] cameras = UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < cameras.Length; i++)
        {
            Camera cam = cameras[i];
            if (cam == null || cam.gameObject.scene != activeScene) continue;

            if (cam.CompareTag("MainCamera") || cam.gameObject.name == "Main Camera")
            {
                return cam;
            }
        }

        return cameras.Length > 0 && cameras[0] != null && cameras[0].gameObject.scene == activeScene ? cameras[0] : null;
    }
}
#endif
