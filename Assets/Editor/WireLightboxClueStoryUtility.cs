#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Công cụ Unity Editor đấu nối điểm tương tác Interact_HopDenSoiPhim trong Room_PhongYTe
/// cùng cờ Ch1_FoundMedicineClue và cổng khóa nhẹ (Soft Gate) cho MedicineCabinetUIController:
/// 1) Tìm Room_PhongYTe, tạo/cập nhật Interact_HopDenSoiPhim (BoxCollider2D isTrigger = true,
///    Chapter1PuzzleInteractable loại LightboxClue, nhãn gợi ý "Hộp đèn soi phim") tại vị trí X trống
///    không đè lên Tủ thuốc hay Cửa ra Hành Lang.
/// 2) Nối tham chiếu LightboxClueUIController vào Interact_HopDenSoiPhim và Chapter1Director.
/// 3) Đảm bảo MedicineCabinetUIController bật requireMedicineClueFlag = true (kiểm tra Ch1_FoundMedicineClue)
///    và vùng statusText đủ cao cho dòng cảnh báo 2 dòng.
/// Hỗ trợ Undo, FindObjectsInactive.Include và chạy lặp an toàn không nhân đôi object.
/// </summary>
public static class WireLightboxClueStoryUtility
{
    private const string RoomPhongYTeName = "Room_PhongYTe";
    private const string RoomPhongYTeId = "Ch1_PhongYTe";
    private const string LightboxInteractName = "Interact_HopDenSoiPhim";
    private const string PromptCaption = "Hộp đèn soi phim";

    private const float CutawayFloorLocalY = -3.9f;
    private const float FloorColliderMargin = 0.3f;
    private const float PreferredLightboxLocalX = -1.8f;
    private const float LightboxWallLocalY = -1.6f;

    [MenuItem("Vong Nguyet/Chapter 1/37. Wire Lightbox Clue & Medicine Cabinet Gate", false, 37)]
    public static void WireLightboxClueAndMedicineCabinetGate()
    {
        Scene activeScene = EditorSceneManager.GetActiveScene();
        if (!activeScene.IsValid())
        {
            Debug.LogWarning("[WireLightboxClueStoryUtility] Không có Scene hợp lệ nào đang mở.");
            return;
        }

        RoomNode roomPhongYTe = FindMedicalRoom(activeScene);
        if (roomPhongYTe == null)
        {
            Debug.LogWarning(
                $"[WireLightboxClueStoryUtility] Không tìm thấy '{RoomPhongYTeName}' ({RoomPhongYTeId}) trong Scene '{activeScene.name}'. " +
                "Hãy mở SampleScene rồi chạy lại Menu 37."
            );
            return;
        }

        LightboxClueUIController lightboxCtrl = FindInScene<LightboxClueUIController>(activeScene);
        MedicineCabinetUIController medicineCtrl = FindInScene<MedicineCabinetUIController>(activeScene);
        Chapter1Director director = FindInScene<Chapter1Director>(activeScene);

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Wire Lightbox Clue & Medicine Cabinet Gate");
        int undoGroup = Undo.GetCurrentGroup();

        StringBuilder report = new StringBuilder(1024);
        report.AppendLine($"[WireLightboxClueStoryUtility] Tổng kết đấu nối Hộp đèn soi phim & Cổng khóa Tủ thuốc trên Scene '{activeScene.name}':");

        // 1. Tạo hoặc cập nhật Interact_HopDenSoiPhim bên trong Room_PhongYTe ở vị trí X không chồng lấn Tủ thuốc & Cửa
        GameObject interactGO = SetupOrUpdateLightboxInteractable(roomPhongYTe, lightboxCtrl, out bool createdNew, out float chosenLocalX);
        report.AppendLine(
            $"- {roomPhongYTe.name}/{interactGO.name} ({(createdNew ? "tạo mới" : "cập nhật")}): " +
            $"localPos=({chosenLocalX:0.00}, {LightboxWallLocalY:0.00}), BoxCollider2D (isTrigger=true, chạm sàn), " +
            $"Chapter1PuzzleInteractable(LightboxClue), nhãn=\"{PromptCaption}\", " +
            $"lightboxClueController={(lightboxCtrl != null ? lightboxCtrl.name : "THIẾU (chạy Menu 36 trước)")}."
        );

        // 2. Nối LightboxClueUIController vào Chapter1Director để lắng nghe OnClueSolved -> bật & lưu Ch1_FoundMedicineClue
        if (director != null)
        {
            Undo.RecordObject(director, "Bind LightboxClueUIController to Chapter1Director");
            SerializedObject dirSO = new SerializedObject(director);
            dirSO.Update();
            SerializedProperty lbProp = dirSO.FindProperty("lightboxClueController");
            if (lbProp != null)
            {
                lbProp.objectReferenceValue = lightboxCtrl;
            }
            dirSO.ApplyModifiedProperties();
            EditorUtility.SetDirty(director);

            report.AppendLine(
                $"- Chapter1Director ('{director.name}'): lightboxClueController={(lightboxCtrl != null ? lightboxCtrl.name : "fallback Instance")} " +
                $"(OnClueSolved -> bật & lưu '{Chapter1Director.FlagFoundMedicineClue}')."
            );
        }
        else
        {
            report.AppendLine("- Cảnh báo: Không tìm thấy Chapter1Director trong Scene.");
        }

        // 3. Kiểm tra & bật cổng khóa nhẹ (Soft Gate: requireMedicineClueFlag = true) trên MedicineCabinetUIController
        if (medicineCtrl != null)
        {
            Undo.RecordObject(medicineCtrl, "Enable MedicineCabinet Soft Gate");
            SerializedObject medSO = new SerializedObject(medicineCtrl);
            medSO.Update();

            SerializedProperty reqProp = medSO.FindProperty("requireMedicineClueFlag");
            if (reqProp != null)
            {
                reqProp.boolValue = true;
            }

            // Bảo đảm vùng statusText đủ thoáng (860x58) để câu cảnh báo không bị cắt chữ trên PC & Mobile
            TMP_Text statusTmp = medSO.FindProperty("statusText")?.objectReferenceValue as TMP_Text;
            if (statusTmp != null && statusTmp.rectTransform != null)
            {
                Undo.RecordObject(statusTmp.rectTransform, "Ensure Medicine StatusText Height for Soft Gate Warning");
                Vector2 curSize = statusTmp.rectTransform.sizeDelta;
                if (curSize.y < 58f || curSize.x < 860f)
                {
                    statusTmp.rectTransform.sizeDelta = new Vector2(Mathf.Max(curSize.x, 860f), Mathf.Max(curSize.y, 58f));
                    EditorUtility.SetDirty(statusTmp.rectTransform);
                }
            }

            medSO.ApplyModifiedProperties();
            EditorUtility.SetDirty(medicineCtrl);

            report.AppendLine(
                $"- MedicineCabinetUIController ('{medicineCtrl.name}'): requireMedicineClueFlag=true " +
                $"(mở xem tủ tự do, chặn lấy thuốc khi chưa có '{Chapter1Director.FlagFoundMedicineClue}')."
            );
        }
        else
        {
            report.AppendLine("- Cảnh báo: Không tìm thấy MedicineCabinetUIController trong Scene.");
        }

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(activeScene);

        report.Append("=> Hãy bấm Ctrl + S để lưu Scene!");
        Debug.Log(report.ToString());
    }

    // ================= TẠO / CẬP NHẬT INTERACT_HOPDENSOIPHIM =================

    private static GameObject SetupOrUpdateLightboxInteractable(
        RoomNode roomPhongYTe,
        LightboxClueUIController lightboxCtrl,
        out bool createdNew,
        out float resolvedLocalX)
    {
        createdNew = false;

        Transform existingTr = FindDescendantByName(roomPhongYTe.transform, LightboxInteractName);
        if (existingTr == null)
        {
            GameObject go = new GameObject(LightboxInteractName);
            Undo.RegisterCreatedObjectUndo(go, $"Create {RoomPhongYTeName}/{LightboxInteractName}");
            existingTr = go.transform;
            existingTr.SetParent(roomPhongYTe.transform, false);
            createdNew = true;
        }

        // Tự động chọn tọa độ X trống trong phòng, tránh đè lên Tủ thuốc và Cửa ra Hành Lang
        resolvedLocalX = PickClearLocalXInRoom(roomPhongYTe, existingTr);

        Undo.RecordObject(existingTr, $"Position {LightboxInteractName}");
        existingTr.localPosition = new Vector3(resolvedLocalX, LightboxWallLocalY, 0f);
        existingTr.localRotation = Quaternion.identity;
        existingTr.localScale = Vector3.one;
        EditorUtility.SetDirty(existingTr);

        // Nếu có SpriteRenderer placeholder trên root -> đặt alpha = 0 để không che tranh nền Phòng Y Tế
        SpriteRenderer sr = existingTr.GetComponent<SpriteRenderer>();
        if (sr != null)
        {
            Undo.RecordObject(sr, $"Hide {LightboxInteractName} Placeholder Sprite");
            Color c = sr.color;
            c.a = 0f;
            sr.color = c;
            EditorUtility.SetDirty(sr);
        }

        // Gắn BoxCollider2D Trigger kéo xuống dưới vạch sàn (-4.2f) để cả phím [E] lẫn Click chuột trực tiếp đều nhạy
        BoxCollider2D boxCol = GetOrAddComponentWithUndo<BoxCollider2D>(existingTr.gameObject);
        Undo.RecordObject(boxCol, $"Configure {LightboxInteractName} BoxCollider2D");
        boxCol.isTrigger = true;
        boxCol.enabled = true;

        float effectiveFloorY = Mathf.Min(roomPhongYTe.floorLocalY, CutawayFloorLocalY);
        float bottomLocalY = effectiveFloorY - FloorColliderMargin;
        float topLocalY = LightboxWallLocalY + 1.1f;
        float colHeight = Mathf.Max(2.2f, topLocalY - bottomLocalY);
        float colCenterLocalY = (topLocalY + bottomLocalY) * 0.5f - LightboxWallLocalY;
        boxCol.size = new Vector2(1.8f, colHeight);
        boxCol.offset = new Vector2(0f, colCenterLocalY);
        EditorUtility.SetDirty(boxCol);

        // Dùng lại Chapter1PuzzleInteractable (hỗ trợ sẵn đổi con trỏ CustomCursorManager, Point-and-Click & phím E)
        Chapter1PuzzleInteractable puzzleInteractable = GetOrAddComponentWithUndo<Chapter1PuzzleInteractable>(existingTr.gameObject);
        Undo.RecordObject(puzzleInteractable, $"Configure {LightboxInteractName} Chapter1PuzzleInteractable");
        SerializedObject interSO = new SerializedObject(puzzleInteractable);
        interSO.Update();

        SerializedProperty typeProp = interSO.FindProperty("puzzleType");
        if (typeProp != null) typeProp.enumValueIndex = (int)Chapter1PuzzleInteractable.PuzzleType.LightboxClue;

        SerializedProperty promptProp = interSO.FindProperty("customPromptLabel");
        if (promptProp != null) promptProp.stringValue = PromptCaption;

        SerializedProperty clickProp = interSO.FindProperty("allowDirectClickOrTouch");
        if (clickProp != null) clickProp.boolValue = true;

        SerializedProperty hideVisualProp = interSO.FindProperty("hidePlaceholderVisual");
        if (hideVisualProp != null) hideVisualProp.boolValue = true;

        SerializedProperty lbRefProp = interSO.FindProperty("lightboxClueController");
        if (lbRefProp != null) lbRefProp.objectReferenceValue = lightboxCtrl;

        interSO.ApplyModifiedProperties();
        EditorUtility.SetDirty(puzzleInteractable);

        return existingTr.gameObject;
    }

    /// <summary>
    /// Chọn vị trí X hợp lý trong biên đi bộ của Room_PhongYTe, giữ khoảng cách an toàn với Tủ thuốc và Cửa ra Hành Lang.
    /// </summary>
    private static float PickClearLocalXInRoom(RoomNode room, Transform ignoreSelf)
    {
        float minX = Mathf.Min(room.minLocalX, room.maxLocalX) + 1.4f;
        float maxX = Mathf.Max(room.minLocalX, room.maxLocalX) - 1.4f;
        if (minX > maxX)
        {
            return Mathf.Clamp(PreferredLightboxLocalX, -5f, 5f);
        }

        // Gom vị trí X cục bộ của toàn bộ cửa & vật thể tương tác hiện có trong Phòng Y Tế
        List<float> occupiedXs = new List<float>(4);
        Collider2D[] colliders = room.GetComponentsInChildren<Collider2D>(true);
        for (int i = 0; i < colliders.Length; i++)
        {
            Collider2D col = colliders[i];
            if (col == null || col.transform == ignoreSelf) continue;

            if (col.GetComponent<RoomDoor>() != null
                || col.GetComponent<Chapter1PuzzleInteractable>() != null
                || col.GetComponent<Chapter1StoryInteractable>() != null)
            {
                Vector3 localPos = room.transform.InverseTransformPoint(col.transform.position);
                occupiedXs.Add(localPos.x);
            }
        }

        // Ưu tiên điểm mặc định (-1.8f) nếu cách mọi vật thể khác ít nhất 2.2 unit
        float preferred = Mathf.Clamp(PreferredLightboxLocalX, minX, maxX);
        if (ComputeMinDistance(preferred, occupiedXs) >= 2.2f)
        {
            return preferred;
        }

        // Ngược lại quét đều 15 điểm trong phòng và chọn điểm thoáng nhất (xa Tủ thuốc & Cửa nhất)
        float bestX = preferred;
        float bestClearance = -1f;
        const int samples = 15;
        for (int i = 0; i < samples; i++)
        {
            float t = i / (float)(samples - 1);
            float candidateX = Mathf.Lerp(minX, maxX, t);
            float clearance = ComputeMinDistance(candidateX, occupiedXs);
            if (clearance > bestClearance)
            {
                bestClearance = clearance;
                bestX = candidateX;
            }
        }

        return bestX;
    }

    private static float ComputeMinDistance(float x, List<float> others)
    {
        if (others == null || others.Count == 0) return float.MaxValue;

        float minDist = float.MaxValue;
        for (int i = 0; i < others.Count; i++)
        {
            float d = Mathf.Abs(x - others[i]);
            if (d < minDist) minDist = d;
        }
        return minDist;
    }

    // ================= HÀM TIỆN ÍCH TRA CỨU SCENE =================

    private static RoomNode FindMedicalRoom(Scene activeScene)
    {
        RoomNode[] rooms = UnityEngine.Object.FindObjectsByType<RoomNode>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < rooms.Length; i++)
        {
            RoomNode room = rooms[i];
            if (room == null || room.gameObject.scene != activeScene) continue;

            if (string.Equals(room.gameObject.name, RoomPhongYTeName, StringComparison.OrdinalIgnoreCase)
                || string.Equals(room.RoomId, RoomPhongYTeId, StringComparison.OrdinalIgnoreCase))
            {
                return room;
            }
        }
        return null;
    }

    private static T FindInScene<T>(Scene activeScene) where T : Component
    {
        T[] all = UnityEngine.Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] != null && all[i].gameObject.scene == activeScene)
            {
                return all[i];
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
        T comp = target.GetComponent<T>();
        return comp != null ? comp : Undo.AddComponent<T>(target);
    }
}
#endif
