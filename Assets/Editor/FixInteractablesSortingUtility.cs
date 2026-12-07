#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Công cụ Unity Editor quản lý lớp hiển thị (Sorting Layer) của các vật thể tương tác trong mọi phòng,
/// tự động dựng UI nhãn gợi ý nổi kiểu Detention (uGUI + TextMeshPro) và hỗ trợ bật/tắt nhanh ô vuông placeholder (alpha 0/1)
/// sau khi đã căn chỉnh xong vị trí trên tranh nền.
/// </summary>
public static class FixInteractablesSortingUtility
{
    private const string InteractablesSortingLayer = "Interactables";
    private const int InteractableSpriteOrder = 5;
    private const int InteractableLabelOrder = 15;

    private const string PromptCanvasName = "InteractionPromptCanvas";
    private const string PromptPillName = "InteractionPromptPill";
    private const string PromptTextName = "PromptText";
    private const int PromptCanvasSortOrder = 45;

    private const string BuiltinSquareV2Path = "Packages/com.unity.2d.sprite/Editor/ObjectMenuCreation/DefaultAssets/Textures/v2/Square.png";
    private const string BuiltinSquareV1Path = "Packages/com.unity.2d.sprite/Editor/ObjectMenuCreation/DefaultAssets/Textures/Square.png";

    // Bảng màu nhãn nổi kiểu Detention: nền kính đen mờ + viền vàng nhạt thanh mảnh + chữ sáng có bóng đổ
    private static readonly Color PillBgColor = new Color(0.05f, 0.06f, 0.09f, 0.88f);
    private static readonly Color PillOutlineColor = new Color(0.94f, 0.85f, 0.61f, 0.60f);
    private static readonly Color PromptTextColor = new Color(0.97f, 0.96f, 0.92f, 1.00f);
    private static readonly Color TextShadowColor = new Color(0.00f, 0.00f, 0.00f, 0.85f);

    [MenuItem("Vong Nguyet/Art/8. Fix Interactables Sorting & Highlight", false, 8)]
    public static void FixInteractablesSortingAndHighlight()
    {
        Scene activeScene = EditorSceneManager.GetActiveScene();
        if (!activeScene.IsValid())
        {
            Debug.LogWarning("[FixInteractablesSortingUtility] Không có Scene hợp lệ nào đang mở.");
            return;
        }

        // Duyệt toàn bộ RoomNode trong Scene đang mở (bao gồm cả các phòng đang SetActive(false))
        RoomNode[] allRooms = UnityEngine.Object.FindObjectsByType<RoomNode>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        List<RoomNode> sceneRooms = CollectRoomsInScene(allRooms, activeScene);

        if (sceneRooms.Count == 0)
        {
            Debug.LogWarning(
                $"[FixInteractablesSortingUtility] Không tìm thấy RoomNode nào trong Scene '{activeScene.name}'. " +
                "Hãy mở SampleScene rồi chạy lại menu này."
            );
            return;
        }

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Fix Interactables Sorting & Highlight");
        int undoGroup = Undo.GetCurrentGroup();

        int interactableObjectCount = 0;
        int spriteRendererCount = 0;
        int worldLabelCount = 0;
        int childCanvasCount = 0;

        // Tránh xử lý trùng khi vật thể tương tác có nhiều thành phần con lồng nhau
        HashSet<Transform> processedTransforms = new HashSet<Transform>();

        for (int r = 0; r < sceneRooms.Count; r++)
        {
            RoomNode room = sceneRooms[r];
            Transform[] descendants = room.GetComponentsInChildren<Transform>(true);

            for (int i = 0; i < descendants.Length; i++)
            {
                Transform child = descendants[i];
                if (child == null || child == room.transform || processedTransforms.Contains(child))
                {
                    continue;
                }

                // Bỏ qua Background, Spawn_* và khung greybox sàn/tường cũ (trừ khi thực sự có script tương tác)
                if (!IsQualifyingInteractableObject(child, room.transform))
                {
                    continue;
                }

                processedTransforms.Add(child);
                interactableObjectCount++;

                // 1. Đưa tọa độ local Z về 0f để tránh lệch chiều sâu 2D
                Vector3 localPos = child.localPosition;
                if (!Mathf.Approximately(localPos.z, 0f))
                {
                    Undo.RecordObject(child, $"Reset Local Z on {child.name}");
                    child.localPosition = new Vector3(localPos.x, localPos.y, 0f);
                    EditorUtility.SetDirty(child);
                }

                // 2. Đưa SpriteRenderer của vật thể lên Sorting Layer 'Interactables', sortingOrder = 5
                SpriteRenderer sr = child.GetComponent<SpriteRenderer>();
                if (sr != null)
                {
                    Undo.RecordObject(sr, $"Set Interactables Sorting on {child.name}");
                    sr.sortingLayerName = InteractablesSortingLayer;
                    sr.sortingOrder = InteractableSpriteOrder;
                    EditorUtility.SetDirty(sr);
                    spriteRendererCount++;
                }

                // 3. Đẩy toàn bộ MeshRenderer / TextMeshPro (World Space label) trên vật thể và con lên sortingOrder = 15
                //    (Luôn ghi trực tiếp vào MeshRenderer để an toàn tuyệt đối trong Edit Mode)
                TextMeshPro[] worldLabels = child.GetComponentsInChildren<TextMeshPro>(true);
                for (int t = 0; t < worldLabels.Length; t++)
                {
                    TextMeshPro tmp = worldLabels[t];
                    if (tmp == null) continue;

                    MeshRenderer mr = tmp.GetComponent<MeshRenderer>();
                    if (mr != null)
                    {
                        Undo.RecordObject(mr, $"Set Label Sorting on {tmp.name}");
                        mr.sortingLayerName = InteractablesSortingLayer;
                        mr.sortingOrder = InteractableLabelOrder;
                        EditorUtility.SetDirty(mr);
                        worldLabelCount++;
                    }
                }

                // Kiểm tra thêm MeshRenderer khác (không gắn TextMeshPro) nếu có trên đối tượng tương tác
                MeshRenderer selfMr = child.GetComponent<MeshRenderer>();
                if (selfMr != null && child.GetComponent<TextMeshPro>() == null)
                {
                    Undo.RecordObject(selfMr, $"Set MeshRenderer Sorting on {child.name}");
                    selfMr.sortingLayerName = InteractablesSortingLayer;
                    selfMr.sortingOrder = InteractableLabelOrder;
                    EditorUtility.SetDirty(selfMr);
                    worldLabelCount++;
                }

                // 4. Nếu có Canvas con gắn trên vật thể -> đẩy lên Interactables, sortingOrder = 15
                Canvas[] childCanvases = child.GetComponentsInChildren<Canvas>(true);
                for (int c = 0; c < childCanvases.Length; c++)
                {
                    Canvas canvas = childCanvases[c];
                    if (canvas == null) continue;

                    Undo.RecordObject(canvas, $"Set Child Canvas Sorting on {canvas.name}");
                    canvas.overrideSorting = true;
                    canvas.sortingLayerName = InteractablesSortingLayer;
                    canvas.sortingOrder = InteractableLabelOrder;
                    EditorUtility.SetDirty(canvas);
                    childCanvasCount++;
                }
            }
        }

        // 5. Tự động dựng hoặc cập nhật InteractionPromptCanvas (uGUI + TextMeshPro, 1 GameObject duy nhất tái sử dụng)
        bool createdNewPromptUI = EnsureInteractionPromptCanvas(activeScene);

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(activeScene);

        string promptStatus = createdNewPromptUI
            ? $"Đã tạo mới '{PromptCanvasName}' (InteractionPromptUI, uGUI + TMP)."
            : $"Đã đồng bộ '{PromptCanvasName}' hiện có trong Scene.";

        Debug.Log(
            $"[FixInteractablesSortingUtility] Hoàn tất trên Scene '{activeScene.name}' ({sceneRooms.Count} phòng):\n" +
            $"- Vật thể tương tác đã chuẩn hóa (local Z = 0): {interactableObjectCount}\n" +
            $"- SpriteRenderer đưa lên '{InteractablesSortingLayer}' (Order {InteractableSpriteOrder}): {spriteRendererCount}\n" +
            $"- Nhãn World Space TextMeshPro/MeshRenderer đẩy lên Order {InteractableLabelOrder}: {worldLabelCount}\n" +
            $"- Canvas con đẩy lên Order {InteractableLabelOrder}: {childCanvasCount}\n" +
            $"- Hệ thống nhãn nổi [E]: {promptStatus}\n" +
            "=> Hãy bấm Ctrl + S để lưu Scene!"
        );
    }

    [MenuItem("Vong Nguyet/Art/9. Hide Interactable Placeholders (Alpha 0)", false, 9)]
    public static void HideInteractablePlaceholders()
    {
        SetInteractablePlaceholdersVisibility(hidePlaceholders: true);
    }

    [MenuItem("Vong Nguyet/Art/10. Show Interactable Placeholders (Alpha 1)", false, 10)]
    public static void ShowInteractablePlaceholders()
    {
        SetInteractablePlaceholdersVisibility(hidePlaceholders: false);
    }

    // ================= ẨN / HIỆN Ô VUÔNG PLACEHOLDER (GIỮ COLLIDER2D & NHÃN [E]) =================

    private static void SetInteractablePlaceholdersVisibility(bool hidePlaceholders)
    {
        Scene activeScene = EditorSceneManager.GetActiveScene();
        if (!activeScene.IsValid())
        {
            Debug.LogWarning("[FixInteractablesSortingUtility] Không có Scene hợp lệ nào đang mở.");
            return;
        }

        RoomNode[] allRooms = UnityEngine.Object.FindObjectsByType<RoomNode>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        List<RoomNode> sceneRooms = CollectRoomsInScene(allRooms, activeScene);
        if (sceneRooms.Count == 0)
        {
            Debug.LogWarning($"[FixInteractablesSortingUtility] Không tìm thấy RoomNode nào trong Scene '{activeScene.name}'.");
            return;
        }

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName(hidePlaceholders ? "Hide Interactable Placeholders" : "Show Interactable Placeholders");
        int undoGroup = Undo.GetCurrentGroup();

        float targetAlpha = hidePlaceholders ? 0f : 1f;
        int spriteUpdated = 0;
        int labelUpdated = 0;
        int preservedEdgeExitLabels = 0;

        for (int r = 0; r < sceneRooms.Count; r++)
        {
            RoomNode room = sceneRooms[r];
            Transform[] descendants = room.GetComponentsInChildren<Transform>(true);

            for (int i = 0; i < descendants.Length; i++)
            {
                Transform child = descendants[i];
                if (child == null || child == room.transform) continue;
                if (!HasAnyInteractableComponent(child)) continue;

                // 1. Làm mờ (alpha = 0) hoặc hiện lại (enabled = true & alpha = 1) SpriteRenderer placeholder, giữ nguyên BoxCollider2D
                SpriteRenderer sr = child.GetComponent<SpriteRenderer>();
                if (sr != null)
                {
                    Undo.RecordObject(sr, "Toggle Placeholder Sprite Alpha");
                    // Khi Show (Alpha 1), luôn bật lại sr.enabled = true để khôi phục nếu trước đó từng bị tắt SpriteRenderer
                    if (!hidePlaceholders && !sr.enabled)
                    {
                        sr.enabled = true;
                    }

                    Color c = sr.color;
                    c.a = targetAlpha;
                    sr.color = c;
                    EditorUtility.SetDirty(sr);
                    spriteUpdated++;
                }

                // 2. Đồng bộ luôn cờ hidePlaceholderVisual trên các script tương tác để khớp cả khi bấm Play
                SyncHidePlaceholderFlagOnComponents(child, hidePlaceholders);

                // 3. Nếu là cửa lối ra mép màn hình (isEdgeExit == true) -> giữ nguyên hiển thị nhãn TMP_Text để chống Visual Softlock
                RoomDoor door = child.GetComponent<RoomDoor>();
                bool isEdgeExitDoor = door != null && door.isEdgeExit;

                if (isEdgeExitDoor)
                {
                    // Đảm bảo cả TMP_Text lẫn MeshRenderer của nhãn lối ra mép màn hình luôn bật sáng
                    if (door.edgeExitLabel != null)
                    {
                        EnsureEdgeExitLabelVisible(door.edgeExitLabel);
                    }

                    TMP_Text[] edgeLabels = child.GetComponentsInChildren<TMP_Text>(true);
                    for (int t = 0; t < edgeLabels.Length; t++)
                    {
                        if (edgeLabels[t] != null)
                        {
                            EnsureEdgeExitLabelVisible(edgeLabels[t]);
                            preservedEdgeExitLabels++;
                        }
                    }

                    continue;
                }

                // 4. Với các vật thể thường: tắt/bật chữ nhãn greybox World Space con để tranh nền sạch sẽ khi đã dùng nhãn [E] nổi
                TextMeshPro[] childLabels = child.GetComponentsInChildren<TextMeshPro>(true);
                for (int t = 0; t < childLabels.Length; t++)
                {
                    TextMeshPro tmp = childLabels[t];
                    if (tmp == null) continue;

                    if (!hidePlaceholders && !tmp.enabled)
                    {
                        Undo.RecordObject(tmp, "Enable Placeholder TMP_Text");
                        tmp.enabled = true;
                        EditorUtility.SetDirty(tmp);
                    }

                    MeshRenderer mr = tmp.GetComponent<MeshRenderer>();
                    if (mr != null)
                    {
                        Undo.RecordObject(mr, "Toggle Placeholder World Label");
                        mr.enabled = !hidePlaceholders;
                        EditorUtility.SetDirty(mr);
                        labelUpdated++;
                    }
                }
            }
        }

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(activeScene);

        string actionDesc = hidePlaceholders
            ? "Đã ẩn ô vuông placeholder (alpha = 0) & nhãn chữ greybox — giữ nguyên BoxCollider2D, nhãn [E] nổi và nhãn cửa Edge Exit"
            : "Đã hiện lại ô vuông placeholder (SpriteRenderer.enabled = true, alpha = 1) & nhãn chữ greybox để dễ căn chỉnh vị trí";

        Debug.Log(
            $"[FixInteractablesSortingUtility] {actionDesc} trong Scene '{activeScene.name}':\n" +
            $"- SpriteRenderer cập nhật: {spriteUpdated}\n" +
            $"- Nhãn chữ World Space cập nhật: {labelUpdated}\n" +
            $"- Nhãn lối ra mép màn hình (isEdgeExit) giữ hiển thị: {preservedEdgeExitLabels}\n" +
            "=> Hãy bấm Ctrl + S để lưu Scene!"
        );
    }

    /// <summary>Giữ bật hiển thị cả TMP_Text và MeshRenderer của nhãn cửa lối ra mép màn hình (isEdgeExit).</summary>
    private static void EnsureEdgeExitLabelVisible(TMP_Text label)
    {
        if (label == null) return;

        if (!label.enabled)
        {
            Undo.RecordObject(label, "Keep Edge Exit TMP_Text Visible");
            label.enabled = true;
            EditorUtility.SetDirty(label);
        }

        MeshRenderer mr = label.GetComponent<MeshRenderer>();
        if (mr != null && !mr.enabled)
        {
            Undo.RecordObject(mr, "Keep Edge Exit MeshRenderer Visible");
            mr.enabled = true;
            EditorUtility.SetDirty(mr);
        }
    }

    // ================= DỰNG INTERACTION PROMPT CANVAS (uGUI + TMP) =================

    private static bool EnsureInteractionPromptCanvas(Scene activeScene)
    {
        InteractionPromptUI existing = UnityEngine.Object.FindFirstObjectByType<InteractionPromptUI>(FindObjectsInactive.Include);
        GameObject canvasGO;
        bool createdNew = false;

        if (existing != null && existing.gameObject.scene == activeScene)
        {
            Canvas existingCanvas = existing.GetComponentInParent<Canvas>();
            canvasGO = existingCanvas != null ? existingCanvas.gameObject : existing.gameObject;
        }
        else
        {
            canvasGO = FindRootGameObjectByName(activeScene, PromptCanvasName);
            if (canvasGO == null)
            {
                canvasGO = new GameObject(PromptCanvasName);
                SceneManager.MoveGameObjectToScene(canvasGO, activeScene);
                Undo.RegisterCreatedObjectUndo(canvasGO, "Create InteractionPromptCanvas");
                createdNew = true;
            }
        }

        int uiLayer = GetUILayer();
        canvasGO.layer = uiLayer;

        Canvas canvas = GetOrAddComponentWithUndo<Canvas>(canvasGO);
        Undo.RecordObject(canvas, "Configure InteractionPromptCanvas");
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = PromptCanvasSortOrder;

        CanvasScaler scaler = GetOrAddComponentWithUndo<CanvasScaler>(canvasGO);
        Undo.RecordObject(scaler, "Configure InteractionPromptCanvas Scaler");
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        // Tắt GraphicRaycaster nếu có để nhãn nổi không bao giờ cản click/chạm xuống vật thể 2D
        GraphicRaycaster raycaster = canvasGO.GetComponent<GraphicRaycaster>();
        if (raycaster != null)
        {
            Undo.RecordObject(raycaster, "Disable Raycaster on Prompt Canvas");
            raycaster.enabled = false;
        }

        // Tạo/tái sử dụng đúng 1 GameObject nhãn nổi duy nhất (InteractionPromptPill)
        Transform pillTransform = canvasGO.transform.Find(PromptPillName);
        GameObject pillGO;
        if (pillTransform == null)
        {
            pillGO = new GameObject(PromptPillName, typeof(RectTransform));
            Undo.RegisterCreatedObjectUndo(pillGO, "Create InteractionPromptPill");
            pillGO.transform.SetParent(canvasGO.transform, false);
        }
        else
        {
            pillGO = pillTransform.gameObject;
        }

        pillGO.layer = uiLayer;
        RectTransform pillRect = GetOrAddComponentWithUndo<RectTransform>(pillGO);
        Undo.RecordObject(pillRect, "Configure InteractionPromptPill Rect");
        pillRect.anchorMin = new Vector2(0.5f, 0.5f);
        pillRect.anchorMax = new Vector2(0.5f, 0.5f);
        pillRect.pivot = new Vector2(0.5f, 0.5f);
        pillRect.anchoredPosition = Vector2.zero;
        pillRect.localScale = Vector3.one;

        Image pillBg = GetOrAddComponentWithUndo<Image>(pillGO);
        Undo.RecordObject(pillBg, "Style InteractionPromptPill");
        Sprite squareSprite = LoadSquareSprite();
        if (pillBg.sprite == null && squareSprite != null)
        {
            pillBg.sprite = squareSprite;
        }
        pillBg.color = PillBgColor;
        pillBg.raycastTarget = false;

        Outline pillOutline = GetOrAddComponentWithUndo<Outline>(pillGO);
        Undo.RecordObject(pillOutline, "Style InteractionPromptPill Outline");
        pillOutline.effectColor = PillOutlineColor;
        pillOutline.effectDistance = new Vector2(1.5f, -1.5f);

        CanvasGroup pillCanvasGroup = GetOrAddComponentWithUndo<CanvasGroup>(pillGO);
        Undo.RecordObject(pillCanvasGroup, "Configure InteractionPromptPill CanvasGroup");
        pillCanvasGroup.alpha = 0f;
        pillCanvasGroup.interactable = false;
        pillCanvasGroup.blocksRaycasts = false;

        HorizontalLayoutGroup layout = GetOrAddComponentWithUndo<HorizontalLayoutGroup>(pillGO);
        Undo.RecordObject(layout, "Configure InteractionPromptPill Layout");
        layout.padding = new RectOffset(20, 20, 9, 9);
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;

        ContentSizeFitter fitter = GetOrAddComponentWithUndo<ContentSizeFitter>(pillGO);
        Undo.RecordObject(fitter, "Configure InteractionPromptPill Fitter");
        fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        // Tạo/cập nhật chữ TextMeshProUGUI dùng font tiếng Việt của dự án
        Transform textTransform = pillGO.transform.Find(PromptTextName);
        GameObject textGO;
        if (textTransform == null)
        {
            textGO = new GameObject(PromptTextName, typeof(RectTransform));
            Undo.RegisterCreatedObjectUndo(textGO, "Create PromptText");
            textGO.transform.SetParent(pillGO.transform, false);
        }
        else
        {
            textGO = textTransform.gameObject;
        }

        textGO.layer = uiLayer;
        TextMeshProUGUI tmp = GetOrAddComponentWithUndo<TextMeshProUGUI>(textGO);
        Undo.RecordObject(tmp, "Configure PromptText");
        TMP_FontAsset projectFont = FindProjectTMPFont(activeScene);
        if (projectFont != null)
        {
            tmp.font = projectFont;
        }
        tmp.text = "<color=#F0D89C>[E]</color> Tương tác";
        tmp.fontSize = 24f;
        tmp.fontStyle = FontStyles.Bold;
        tmp.color = PromptTextColor;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.raycastTarget = false;

        Shadow textShadow = GetOrAddComponentWithUndo<Shadow>(textGO);
        Undo.RecordObject(textShadow, "Configure PromptText Shadow");
        textShadow.effectColor = TextShadowColor;
        textShadow.effectDistance = new Vector2(1.2f, -1.2f);

        // Gắn InteractionPromptUI lên Canvas gốc và nối sẵn toàn bộ tham chiếu SerializedField
        InteractionPromptUI promptUI = GetOrAddComponentWithUndo<InteractionPromptUI>(canvasGO);
        SerializedObject promptSO = new SerializedObject(promptUI);
        AssignObjectRef(promptSO, "rootCanvas", canvas);
        AssignObjectRef(promptSO, "canvasRectTransform", canvasGO.GetComponent<RectTransform>());
        AssignObjectRef(promptSO, "promptRoot", pillGO);
        AssignObjectRef(promptSO, "promptRectTransform", pillRect);
        AssignObjectRef(promptSO, "promptCanvasGroup", pillCanvasGroup);
        AssignObjectRef(promptSO, "promptText", tmp);
        promptSO.ApplyModifiedProperties();

        // Ẩn sẵn nhãn nổi khi chưa vào Play Mode để Scene View gọn gàng
        pillGO.SetActive(false);

        EditorUtility.SetDirty(canvasGO);
        EditorUtility.SetDirty(pillGO);
        EditorUtility.SetDirty(textGO);
        EditorUtility.SetDirty(promptUI);

        return createdNew;
    }

    // ================= BỘ LỌC & TIỆN ÍCH NỘI BỘ =================

    private static List<RoomNode> CollectRoomsInScene(RoomNode[] allRooms, Scene activeScene)
    {
        List<RoomNode> result = new List<RoomNode>();
        for (int i = 0; i < allRooms.Length; i++)
        {
            RoomNode room = allRooms[i];
            if (room != null && room.gameObject.scene == activeScene)
            {
                result.Add(room);
            }
        }
        return result;
    }

    /// <summary>
    /// Xác định đối tượng con bên trong RoomNode có phải vật thể tương tác/đồ đạc cần đưa lên lớp Interactables hay không.
    /// Tự động loại trừ Background, Spawn_*, khung Floor/Wall/CameraBounds/RoomTitleLabel của bản greybox cũ
    /// để tránh nền/tường xám đè lên tranh vẽ mới.
    /// </summary>
    private static bool IsQualifyingInteractableObject(Transform candidate, Transform roomRoot)
    {
        // Nếu vật thể thực sự mang script tương tác -> luôn giữ
        if (HasAnyInteractableComponent(candidate))
        {
            return true;
        }

        // Bỏ qua mọi object thuộc nhánh Background hoặc Spawn_* hoặc khung cấu trúc phòng cũ
        Transform cursor = candidate;
        while (cursor != null && cursor != roomRoot)
        {
            if (IsExcludedStructuralName(cursor.name))
            {
                return false;
            }
            cursor = cursor.parent;
        }

        // Chỉ xử lý đối tượng có SpriteRenderer hoặc Collider2D
        return candidate.GetComponent<SpriteRenderer>() != null
               || candidate.GetComponent<Collider2D>() != null;
    }

    private static bool IsExcludedStructuralName(string objectName)
    {
        if (string.IsNullOrEmpty(objectName)) return false;

        return string.Equals(objectName, "Background", StringComparison.OrdinalIgnoreCase)
               || objectName.StartsWith("Spawn_", StringComparison.OrdinalIgnoreCase)
               || string.Equals(objectName, "CameraBounds", StringComparison.OrdinalIgnoreCase)
               || string.Equals(objectName, "Floor", StringComparison.OrdinalIgnoreCase)
               || objectName.StartsWith("Floor_", StringComparison.OrdinalIgnoreCase)
               || objectName.StartsWith("Wall_", StringComparison.OrdinalIgnoreCase)
               || string.Equals(objectName, "RoomTitleLabel", StringComparison.OrdinalIgnoreCase);
    }

    private static bool HasAnyInteractableComponent(Transform target)
    {
        return target.GetComponent<RoomDoor>() != null
               || target.GetComponent<WorldItemPickup>() != null
               || target.GetComponent<Chapter1StoryInteractable>() != null
               || target.GetComponent<Chapter1PuzzleInteractable>() != null
               || target.GetComponent<KeypadInteractable>() != null
               || target.GetComponent<ItemLockPuzzle>() != null
               || target.GetComponent<DialogueTrigger>() != null;
    }

    private static void SyncHidePlaceholderFlagOnComponents(Transform target, bool hidePlaceholders)
    {
        MonoBehaviour[] components = target.GetComponents<MonoBehaviour>();
        for (int i = 0; i < components.Length; i++)
        {
            MonoBehaviour comp = components[i];
            if (comp == null) continue;

            SerializedObject so = new SerializedObject(comp);
            SerializedProperty prop = so.FindProperty("hidePlaceholderVisual");
            if (prop != null && prop.propertyType == SerializedPropertyType.Boolean)
            {
                prop.boolValue = hidePlaceholders;
                so.ApplyModifiedProperties();
                EditorUtility.SetDirty(comp);
            }
        }
    }

    private static TMP_FontAsset FindProjectTMPFont(Scene activeScene)
    {
        // Ưu tiên lấy đúng font tiếng Việt đang dùng trong DialogueManager của Scene hiện tại
        DialogueManager dm = UnityEngine.Object.FindFirstObjectByType<DialogueManager>(FindObjectsInactive.Include);
        if (dm != null && dm.gameObject.scene == activeScene)
        {
            SerializedObject dmSO = new SerializedObject(dm);
            TMP_Text dialogueText = dmSO.FindProperty("dialogueText")?.objectReferenceValue as TMP_Text;
            if (dialogueText != null && dialogueText.font != null)
            {
                return dialogueText.font;
            }
        }

        string[] guids = AssetDatabase.FindAssets("t:TMP_FontAsset");
        TMP_FontAsset fallback = null;
        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            TMP_FontAsset loaded = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
            if (loaded == null) continue;

            if (fallback == null) fallback = loaded;
            if (path.IndexOf("LiberationSans", StringComparison.OrdinalIgnoreCase) < 0)
            {
                return loaded;
            }
        }

        return fallback != null ? fallback : TMP_Settings.defaultFontAsset;
    }

    private static Sprite LoadSquareSprite()
    {
        Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(BuiltinSquareV2Path);
        if (sprite != null) return sprite;

        sprite = AssetDatabase.LoadAssetAtPath<Sprite>(BuiltinSquareV1Path);
        if (sprite != null) return sprite;

        return AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Background.psd");
    }

    private static GameObject FindRootGameObjectByName(Scene scene, string name)
    {
        GameObject[] roots = scene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            if (roots[i] != null && string.Equals(roots[i].name, name, StringComparison.Ordinal))
            {
                return roots[i];
            }
        }
        return null;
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

    private static int GetUILayer()
    {
        int layer = LayerMask.NameToLayer("UI");
        return layer >= 0 ? layer : 5;
    }
}
#endif
