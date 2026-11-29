using System;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using VongNguyet.VN;

/// <summary>
/// Công cụ Unity Editor dựng bố cục hội thoại Visual Novel cổ điển (phong cách Umineko) trên DialogueCanvas (SampleScene.unity):
/// - DialoguePanelRoot (gắn RectMask2D cắt gọn phần chân nhân vật thò xuống dưới mép khung hình trong Scene/Game View) chứa 4 lớp theo thứ tự:
///   1) DialogueBackdropDim: lớp phủ đen mờ nhẹ rgba(0.02, 0.03, 0.06, 0.42), chặn click xuyên xuống phòng.
///   2) LeftPortrait & RightPortrait: công thức crop bán thân lớn từ sprite toàn thân (SizeDelta = 1100x1580, posY = -580f,
///      đẩy đỉnh đầu lên ~85–90% chiều cao màn hình; 1 người x = 0, 2 người ±430).
///   3) DialogueBox: hộp thoại nổi kính mờ thụt lề (Anchor 0.06..0.94, 0.04..0.30, nền rgba 0.04/0.05/0.08/0.78 + Outline sáng mờ,
///      vẽ đè lên phần bụng/hông của chân dung; chữ sáng có Shadow đen mỏng dễ đọc).
///   4) ChoiceContainer: lớp cao nhất trên cùng tại anchoredPosition.y = 60f, nút tối giản tự giãn 2–3 dòng.
/// </summary>
public static class DialogueUIPolishGenerator
{
    private const string SampleScenePath = "Assets/Scenes/SampleScene.unity";
    private const string DefaultChoicePrefabFolder = "Assets/Prefabs/UI";
    private const string DefaultChoicePrefabPath = "Assets/Prefabs/UI/ChoiceButton.prefab";

    private const string DialoguePanelRootName = "DialoguePanelRoot";
    private const string BackdropDimName = "DialogueBackdropDim";

    private const string BuiltinSquareV2Path = "Packages/com.unity.2d.sprite/Editor/ObjectMenuCreation/DefaultAssets/Textures/v2/Square.png";
    private const string BuiltinSquareV1Path = "Packages/com.unity.2d.sprite/Editor/ObjectMenuCreation/DefaultAssets/Textures/Square.png";

    // Bảng màu Visual Novel cổ điển (Umineko) kính mờ tối giản
    private static readonly Color BackdropDimColor = new Color(0.02f, 0.03f, 0.06f, 0.42f);
    private static readonly Color FloatingBoxBgColor = new Color(0.04f, 0.05f, 0.08f, 0.78f);
    private static readonly Color FloatingBoxOutlineColor = new Color(0.85f, 0.85f, 0.90f, 0.28f);
    private static readonly Color SpeakerTextColor = new Color(0.96f, 0.91f, 0.76f, 1.00f);
    private static readonly Color DialogueBodyTextColor = new Color(0.98f, 0.98f, 1.00f, 1.00f);
    private static readonly Color TextShadowColor = new Color(0.00f, 0.00f, 0.00f, 0.85f);

    private static readonly Color ChoiceBgColor = new Color(0.08f, 0.09f, 0.13f, 0.92f);
    private static readonly Color ChoiceOutlineColor = new Color(0.85f, 0.78f, 0.62f, 0.70f);
    private static readonly Color ChoiceTextColor = new Color(0.95f, 0.94f, 0.90f, 1.00f);
    private static readonly Color ActiveSpeakerColor = Color.white;
    private static readonly Color InactiveSpeakerColor = new Color(0.55f, 0.55f, 0.60f, 1.00f);

    private const float ChoiceContainerWidth = 1050f;
    private const float ChoiceContainerPosY = 60f;
    private const float ChoiceMinHeight = 76f;

    // Công thức crop bán thân lớn từ sprite toàn thân (1080p):
    // Đỉnh ảnh nằm tại y = -580 + 1580 = +1000px (~92.6% chiều cao 1080p -> đầu nhân vật ~85–90% màn hình),
    // toàn bộ phần chân dưới hông bị giấu dưới mép màn hình & bị RectMask2D cắt gọn.
    private const float PortraitWidth = 1100f;
    private const float PortraitHeight = 1580f;
    private const float PortraitPosY = -580f;
    private const float PortraitSideOffsetX = 430f;

    [MenuItem("Vong Nguyet/UI/Polish Dialogue Portraits & Choice Buttons")]
    public static void PolishDialoguePortraitsAndChoices()
    {
        Scene activeScene = SceneManager.GetActiveScene();
        if (!activeScene.IsValid() || !string.Equals(activeScene.name, "SampleScene", StringComparison.OrdinalIgnoreCase))
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(SampleScenePath) == null)
            {
                Debug.LogError($"[DialogueUIPolishGenerator] Không tìm thấy Scene '{SampleScenePath}'.");
                return;
            }

            activeScene = EditorSceneManager.OpenScene(SampleScenePath, OpenSceneMode.Single);
        }

        DialogueManager dialogueManager = UnityEngine.Object.FindFirstObjectByType<DialogueManager>(FindObjectsInactive.Include);
        if (dialogueManager == null)
        {
            Debug.LogError("[DialogueUIPolishGenerator] Không tìm thấy DialogueManager trong SampleScene.unity.");
            return;
        }

        SerializedObject dmSO = new SerializedObject(dialogueManager);
        TMP_Text dialogueText = dmSO.FindProperty("dialogueText")?.objectReferenceValue as TMP_Text;
        TMP_Text nameText = dmSO.FindProperty("nameText")?.objectReferenceValue as TMP_Text;
        GameObject currentDialoguePanel = dmSO.FindProperty("dialoguePanel")?.objectReferenceValue as GameObject;
        GameObject choicesPanel = dmSO.FindProperty("choicesPanel")?.objectReferenceValue as GameObject;
        Button choiceButtonPrefab = dmSO.FindProperty("choiceButtonPrefab")?.objectReferenceValue as Button;
        VNCharacterDisplay leftDisplay = dmSO.FindProperty("leftCharacterDisplay")?.objectReferenceValue as VNCharacterDisplay;
        VNCharacterDisplay rightDisplay = dmSO.FindProperty("rightCharacterDisplay")?.objectReferenceValue as VNCharacterDisplay;
        GameObject stageRoot = dmSO.FindProperty("stageRoot")?.objectReferenceValue as GameObject;

        TMP_FontAsset fontAsset = (dialogueText != null && dialogueText.font != null)
            ? dialogueText.font
            : ((nameText != null && nameText.font != null) ? nameText.font : FindProjectTMPFont(activeScene));

        Sprite squareSprite = LoadSquareSprite();

        Transform dialogueCanvasTransform = ResolveDialogueCanvasTransform(activeScene, currentDialoguePanel, choicesPanel, stageRoot);
        if (dialogueCanvasTransform == null)
        {
            Debug.LogError("[DialogueUIPolishGenerator] Không tìm thấy DialogueCanvas trong SampleScene.unity.");
            return;
        }

        int uiLayer = dialogueCanvasTransform.gameObject.layer;

        // 1. Bảo đảm DialoguePanelRoot (full stretch 0..1 + RectMask2D cắt gọn phần chân nhân vật thò ra ngoài màn hình)
        GameObject panelRoot = EnsureDialoguePanelRoot(dialogueCanvasTransform, currentDialoguePanel, dialogueText, uiLayer, out GameObject dialogueBox);
        GetOrAddComponent<RectMask2D>(panelRoot);
        AssignObjectReference(dmSO, "dialoguePanel", panelRoot);

        // 2. Lớp 1 (dưới cùng): DialogueBackdropDim phủ mờ nhẹ làm dịu nền phòng & chặn click xuyên xuống phòng
        GameObject backdropDim = EnsureBackdropDim(panelRoot.transform, squareSprite, uiLayer);

        // 3. Lớp 2: LeftPortrait & RightPortrait (SizeDelta = 1100x1580, posY = -580f, ±430f)
        Transform portraitLayerContainer = EnsurePortraitsInsideRoot(panelRoot.transform, stageRoot, leftDisplay, rightDisplay);
        if (leftDisplay != null)
        {
            PolishCharacterPortrait(leftDisplay, isLeft: true);
        }

        if (rightDisplay != null)
        {
            PolishCharacterPortrait(rightDisplay, isLeft: false);
        }

        // 4. Lớp 3: DialogueBox nổi kính mờ thụt lề (0.06..0.94, 0.04..0.30) vẽ đè lên phần bụng/hông nhân vật
        if (dialogueBox != null)
        {
            if (dialogueBox.transform.parent != panelRoot.transform)
            {
                dialogueBox.transform.SetParent(panelRoot.transform, false);
            }

            dialogueBox.SetActive(true);
            PolishFloatingGlassDialogueBox(dialogueBox, nameText, dialogueText, fontAsset, squareSprite);
        }

        // 5. Lớp 4 (cao nhất trên cùng): ChoiceContainer đặt tại anchoredPosition.y = 60f
        if (choicesPanel == null)
        {
            choicesPanel = new GameObject("ChoiceContainer", typeof(RectTransform));
            choicesPanel.layer = uiLayer;
            choicesPanel.transform.SetParent(panelRoot.transform, false);
            Undo.RegisterCreatedObjectUndo(choicesPanel, "Create ChoiceContainer");
            AssignObjectReference(dmSO, "choicesPanel", choicesPanel);
        }
        else if (choicesPanel.transform.parent != panelRoot.transform)
        {
            choicesPanel.transform.SetParent(panelRoot.transform, false);
        }

        PolishChoiceContainer(choicesPanel);

        string choiceStyleTargetInfo;
        if (choiceButtonPrefab == null)
        {
            choiceButtonPrefab = CreateAndPolishChoiceButtonPrefabAsset(fontAsset, squareSprite);
            AssignObjectReference(dmSO, "choiceButtonPrefab", choiceButtonPrefab);
            choiceStyleTargetInfo = $"Đã tạo mới Prefab '{DefaultChoicePrefabPath}'";
        }
        else if (PrefabUtility.IsPartOfPrefabAsset(choiceButtonPrefab.gameObject))
        {
            string prefabPath = AssetDatabase.GetAssetPath(choiceButtonPrefab.gameObject);
            PolishChoiceButtonPrefabAsset(prefabPath, fontAsset, squareSprite);
            choiceStyleTargetInfo = $"Đã cập nhật Prefab '{prefabPath}'";
        }
        else
        {
            ApplyChoiceButtonStyle(choiceButtonPrefab.gameObject, fontAsset, squareSprite);
            choiceButtonPrefab.gameObject.SetActive(false);
            EditorUtility.SetDirty(choiceButtonPrefab.gameObject);
            choiceStyleTargetInfo = $"Đã cập nhật Scene Template '{choiceButtonPrefab.gameObject.name}'";
        }

        // 6. Cố định đúng thứ tự lớp trong DialoguePanelRoot:
        //    [0] DialogueBackdropDim -> [1] Stage/Portraits -> [2] DialogueBox -> [Last] ChoiceContainer
        ApplyStrictLayerOrder(panelRoot.transform, backdropDim, portraitLayerContainer, leftDisplay, rightDisplay, dialogueBox, choicesPanel);

        // 7. Đồng bộ các tham số tinh chỉnh nhanh trên Inspector của DialogueManager (giữ nguyên toàn bộ tham chiếu cũ)
        AssignBool(dmSO, "centerSinglePortrait", true);
        AssignFloat(dmSO, "singlePortraitOffsetX", 0f);
        AssignFloat(dmSO, "portraitSideOffsetX", PortraitSideOffsetX);
        AssignFloat(dmSO, "portraitPosY", PortraitPosY);
        AssignFloat(dmSO, "activeSpeakerScale", 1.0f);
        AssignFloat(dmSO, "inactiveSpeakerScale", 0.95f);
        dmSO.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(dialogueManager);

        panelRoot.SetActive(false);
        EditorUtility.SetDirty(panelRoot);

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(activeScene);

        Debug.Log(
            "[DialogueUIPolishGenerator] Hoàn tất dựng bố cục Visual Novel cổ điển (Umineko) trên DialogueCanvas!\n" +
            $"- DialoguePanelRoot (có RectMask2D): [1] BackdropDim (alpha 0.42) -> [2] Portraits (1100x1580, posY = {PortraitPosY}, 1 người x=0 / 2 người ±{PortraitSideOffsetX}) -> [3] DialogueBox nổi kính mờ (Anchor 0.06..0.94, 0.04..0.30, alpha 0.78 + Outline) -> [4] ChoiceContainer (posY = {ChoiceContainerPosY}).\n" +
            $"- ChoiceButton: {choiceStyleTargetInfo}.\n" +
            "- Hãy bấm Ctrl+S để lưu SampleScene.unity."
        );
    }

    // ================= 1. DIALOGUE PANEL ROOT & BACKDROP DIM =================

    private static GameObject EnsureDialoguePanelRoot(
        Transform canvasRoot,
        GameObject currentDialoguePanel,
        TMP_Text dialogueText,
        int uiLayer,
        out GameObject dialogueBox)
    {
        Transform existingRootTransform = canvasRoot.Find(DialoguePanelRootName);
        GameObject panelRoot;

        if (existingRootTransform != null)
        {
            panelRoot = existingRootTransform.gameObject;
            StretchFull(GetOrAddComponent<RectTransform>(panelRoot));
            dialogueBox = FindDialogueBoxObject(panelRoot.transform, currentDialoguePanel, dialogueText);
            return panelRoot;
        }

        panelRoot = new GameObject(DialoguePanelRootName, typeof(RectTransform));
        panelRoot.layer = uiLayer;
        panelRoot.transform.SetParent(canvasRoot, false);
        StretchFull(panelRoot.GetComponent<RectTransform>());
        Undo.RegisterCreatedObjectUndo(panelRoot, "Create DialoguePanelRoot");

        dialogueBox = null;
        if (currentDialoguePanel != null && currentDialoguePanel.transform != canvasRoot && currentDialoguePanel != panelRoot)
        {
            currentDialoguePanel.transform.SetParent(panelRoot.transform, false);
            currentDialoguePanel.SetActive(true);
            dialogueBox = currentDialoguePanel;
        }
        else
        {
            dialogueBox = FindDialogueBoxObject(canvasRoot, null, dialogueText);
            if (dialogueBox != null && dialogueBox.transform != canvasRoot && dialogueBox != panelRoot)
            {
                dialogueBox.transform.SetParent(panelRoot.transform, false);
                dialogueBox.SetActive(true);
            }
        }

        return panelRoot;
    }

    private static GameObject FindDialogueBoxObject(Transform searchRoot, GameObject currentDialoguePanel, TMP_Text dialogueText)
    {
        if (currentDialoguePanel != null
            && currentDialoguePanel.transform.parent == searchRoot
            && !string.Equals(currentDialoguePanel.name, DialoguePanelRootName, StringComparison.Ordinal))
        {
            return currentDialoguePanel;
        }

        Transform namedBox = searchRoot.Find("DialogueBox");
        if (namedBox != null) return namedBox.gameObject;

        if (dialogueText != null)
        {
            Transform t = dialogueText.transform;
            while (t != null && t.parent != null && t.parent != searchRoot)
            {
                t = t.parent;
            }

            if (t != null && t.parent == searchRoot && !string.Equals(t.name, BackdropDimName, StringComparison.Ordinal))
            {
                return t.gameObject;
            }
        }

        return null;
    }

    private static GameObject EnsureBackdropDim(Transform panelRoot, Sprite squareSprite, int uiLayer)
    {
        Transform existing = panelRoot.Find(BackdropDimName);
        GameObject backdropGO = existing != null ? existing.gameObject : new GameObject(BackdropDimName, typeof(RectTransform));
        backdropGO.layer = uiLayer;
        if (existing == null)
        {
            backdropGO.transform.SetParent(panelRoot, false);
        }

        StretchFull(GetOrAddComponent<RectTransform>(backdropGO));

        Image img = GetOrAddComponent<Image>(backdropGO);
        if (img.sprite == null && squareSprite != null)
        {
            img.sprite = squareSprite;
        }

        img.color = BackdropDimColor;
        img.raycastTarget = true; // Chặn click xuyên xuống vật thể phòng khi đang đọc thoại

        backdropGO.SetActive(true);
        EditorUtility.SetDirty(backdropGO);
        return backdropGO;
    }

    // ================= 2. CHÂN DUNG BÁN THÂN LỚN & HỘP THOẠI NỔI KÍNH MỜ =================

    private static Transform EnsurePortraitsInsideRoot(
        Transform panelRoot,
        GameObject stageRoot,
        VNCharacterDisplay leftDisplay,
        VNCharacterDisplay rightDisplay)
    {
        if (stageRoot != null && stageRoot.transform != panelRoot)
        {
            if (stageRoot.transform.parent != panelRoot)
            {
                stageRoot.transform.SetParent(panelRoot, false);
            }

            StretchFull(GetOrAddComponent<RectTransform>(stageRoot));
            EditorUtility.SetDirty(stageRoot);
            return stageRoot.transform;
        }

        if (leftDisplay != null && leftDisplay.transform.parent != panelRoot)
        {
            leftDisplay.transform.SetParent(panelRoot, false);
        }

        if (rightDisplay != null && rightDisplay.transform.parent != panelRoot)
        {
            rightDisplay.transform.SetParent(panelRoot, false);
        }

        return null;
    }

    /// <summary>
    /// Công thức crop bán thân lớn từ sprite toàn thân (SizeDelta = 1100 x 1580, posY = -580f):
    /// Giấu hoàn toàn phần chân dưới mép màn hình (được cắt gọn bằng RectMask2D trên DialoguePanelRoot),
    /// đẩy đỉnh đầu nhân vật lên khoảng 85%–90% chiều cao khung hình chuẩn Visual Novel cổ điển.
    /// </summary>
    private static void PolishCharacterPortrait(VNCharacterDisplay display, bool isLeft)
    {
        RectTransform rect = display.GetComponent<RectTransform>();
        if (rect != null)
        {
            rect.anchorMin = new Vector2(0.5f, 0f);
            rect.anchorMax = new Vector2(0.5f, 0f);
            rect.pivot = new Vector2(0.5f, 0f);
            rect.sizeDelta = new Vector2(PortraitWidth, PortraitHeight);
            rect.anchoredPosition = new Vector2(isLeft ? -PortraitSideOffsetX : PortraitSideOffsetX, PortraitPosY);
            rect.localScale = Vector3.one;
        }

        Image[] images = display.GetComponentsInChildren<Image>(true);
        for (int i = 0; i < images.Length; i++)
        {
            if (images[i] == null) continue;
            images[i].preserveAspect = true;
            images[i].raycastTarget = false;
        }

        SerializedObject displaySO = new SerializedObject(display);
        SerializedProperty activeColorProp = displaySO.FindProperty("activeSpeakerColor");
        if (activeColorProp != null) activeColorProp.colorValue = ActiveSpeakerColor;

        SerializedProperty inactiveColorProp = displaySO.FindProperty("inactiveSpeakerColor");
        if (inactiveColorProp != null) inactiveColorProp.colorValue = InactiveSpeakerColor;

        displaySO.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(display);
    }

    /// <summary>
    /// Thiết kế hộp thoại nổi kính mờ (Floating Frosted Glass Box):
    /// Thụt lề trái/phải 6%, cách đáy 4%, cao 26% màn hình (Anchor 0.06..0.94, 0.04..0.30),
    /// nền đen kính mờ 78% + viền sáng mảnh giúp thấy thoáng phần chân dung phía sau mà chữ thoại vẫn nổi bật nhờ Shadow đen.
    /// </summary>
    private static void PolishFloatingGlassDialogueBox(
        GameObject dialogueBox,
        TMP_Text nameText,
        TMP_Text dialogueText,
        TMP_FontAsset fontAsset,
        Sprite squareSprite)
    {
        RectTransform boxRect = GetOrAddComponent<RectTransform>(dialogueBox);
        boxRect.anchorMin = new Vector2(0.06f, 0.04f);
        boxRect.anchorMax = new Vector2(0.94f, 0.30f);
        boxRect.offsetMin = Vector2.zero;
        boxRect.offsetMax = Vector2.zero;
        boxRect.pivot = new Vector2(0.5f, 0.5f);
        boxRect.localScale = Vector3.one;

        Image boxImg = GetOrAddComponent<Image>(dialogueBox);
        if (boxImg.sprite == null && squareSprite != null)
        {
            boxImg.sprite = squareSprite;
        }

        boxImg.color = FloatingBoxBgColor;
        boxImg.raycastTarget = true;

        Outline boxOutline = GetOrAddComponent<Outline>(dialogueBox);
        boxOutline.effectColor = FloatingBoxOutlineColor;
        boxOutline.effectDistance = new Vector2(1.5f, -1.5f);

        // Căn lề tên nhân vật (SpeakerText): padding trái/phải 40px, trên 22px, cỡ 30 in đậm + Shadow đen mảnh
        if (nameText != null)
        {
            if (fontAsset != null) nameText.font = fontAsset;
            nameText.fontSize = 30f;
            nameText.fontStyle = FontStyles.Bold;
            nameText.color = SpeakerTextColor;
            nameText.alignment = TextAlignmentOptions.MidlineLeft;
            nameText.raycastTarget = false;

            Shadow nameShadow = GetOrAddComponent<Shadow>(nameText.gameObject);
            nameShadow.effectColor = TextShadowColor;
            nameShadow.effectDistance = new Vector2(1.5f, -1.5f);

            if (nameText.transform.parent == dialogueBox.transform)
            {
                RectTransform nameRect = nameText.GetComponent<RectTransform>();
                if (nameRect != null)
                {
                    nameRect.anchorMin = new Vector2(0f, 1f);
                    nameRect.anchorMax = new Vector2(1f, 1f);
                    nameRect.pivot = new Vector2(0.5f, 1f);
                    nameRect.offsetMin = new Vector2(40f, -66f);
                    nameRect.offsetMax = new Vector2(-40f, -20f);
                }
            }

            EditorUtility.SetDirty(nameText);
        }

        // Căn lề nội dung thoại (DialogueText): padding trái/phải 40px, đáy 22px, dưới dòng tên, cỡ 28 trắng sáng + Shadow đen mảnh
        if (dialogueText != null)
        {
            if (fontAsset != null) dialogueText.font = fontAsset;
            dialogueText.fontSize = 28f;
            dialogueText.color = DialogueBodyTextColor;
            dialogueText.alignment = TextAlignmentOptions.TopLeft;
            dialogueText.textWrappingMode = TextWrappingModes.Normal;
            dialogueText.raycastTarget = false;

            Shadow bodyShadow = GetOrAddComponent<Shadow>(dialogueText.gameObject);
            bodyShadow.effectColor = TextShadowColor;
            bodyShadow.effectDistance = new Vector2(1.5f, -1.5f);

            if (dialogueText.transform.parent == dialogueBox.transform)
            {
                RectTransform bodyRect = dialogueText.GetComponent<RectTransform>();
                if (bodyRect != null)
                {
                    bodyRect.anchorMin = Vector2.zero;
                    bodyRect.anchorMax = Vector2.one;
                    bodyRect.pivot = new Vector2(0.5f, 0.5f);
                    bodyRect.offsetMin = new Vector2(40f, 22f);
                    bodyRect.offsetMax = new Vector2(-40f, -74f);
                }
            }

            EditorUtility.SetDirty(dialogueText);
        }

        EditorUtility.SetDirty(dialogueBox);
    }

    private static void ApplyStrictLayerOrder(
        Transform panelRoot,
        GameObject backdropDim,
        Transform portraitLayerContainer,
        VNCharacterDisplay leftDisplay,
        VNCharacterDisplay rightDisplay,
        GameObject dialogueBox,
        GameObject choicesPanel)
    {
        int siblingIndex = 0;

        // 1) DialogueBackdropDim ở lớp dưới cùng
        if (backdropDim != null && backdropDim.transform.parent == panelRoot)
        {
            backdropDim.transform.SetSiblingIndex(siblingIndex++);
        }

        // 2) Chân dung (stageRoot hoặc LeftPortrait/RightPortrait) nằm trên nền tối, dưới DialogueBox
        if (portraitLayerContainer != null && portraitLayerContainer.parent == panelRoot)
        {
            portraitLayerContainer.SetSiblingIndex(siblingIndex++);
        }
        else
        {
            if (leftDisplay != null && leftDisplay.transform.parent == panelRoot)
            {
                leftDisplay.transform.SetSiblingIndex(siblingIndex++);
            }

            if (rightDisplay != null && rightDisplay.transform.parent == panelRoot)
            {
                rightDisplay.transform.SetSiblingIndex(siblingIndex++);
            }
        }

        // 3) DialogueBox vẽ đè lên phần bụng/hông của chân dung
        if (dialogueBox != null && dialogueBox.transform.parent == panelRoot)
        {
            dialogueBox.transform.SetSiblingIndex(siblingIndex++);
        }

        // 4) ChoiceContainer luôn ở lớp cao nhất trên cùng
        if (choicesPanel != null && choicesPanel.transform.parent == panelRoot)
        {
            choicesPanel.transform.SetAsLastSibling();
        }
    }

    // ================= 3. BỐ CỤC CHOICE CONTAINER & CHOICE BUTTON =================

    private static void PolishChoiceContainer(GameObject choicesPanel)
    {
        RectTransform rect = GetOrAddComponent<RectTransform>(choicesPanel);
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = new Vector2(0f, ChoiceContainerPosY);
        rect.sizeDelta = new Vector2(ChoiceContainerWidth, 260f);

        Image containerImg = choicesPanel.GetComponent<Image>();
        if (containerImg != null)
        {
            containerImg.color = new Color(0f, 0f, 0f, 0f);
            containerImg.raycastTarget = false;
        }

        HorizontalLayoutGroup oldHlg = choicesPanel.GetComponent<HorizontalLayoutGroup>();
        if (oldHlg != null) UnityEngine.Object.DestroyImmediate(oldHlg);
        GridLayoutGroup oldGlg = choicesPanel.GetComponent<GridLayoutGroup>();
        if (oldGlg != null) UnityEngine.Object.DestroyImmediate(oldGlg);

        VerticalLayoutGroup vlg = GetOrAddComponent<VerticalLayoutGroup>(choicesPanel);
        vlg.childAlignment = TextAnchor.MiddleCenter;
        vlg.spacing = 16f;
        vlg.padding = new RectOffset(0, 0, 8, 8);
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;

        ContentSizeFitter fitter = GetOrAddComponent<ContentSizeFitter>(choicesPanel);
        fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        EditorUtility.SetDirty(choicesPanel);
    }

    private static Button CreateAndPolishChoiceButtonPrefabAsset(TMP_FontAsset fontAsset, Sprite squareSprite)
    {
        EnsureFolderExists("Assets/Prefabs");
        EnsureFolderExists(DefaultChoicePrefabFolder);

        GameObject tempRoot = new GameObject("ChoiceButton", typeof(RectTransform));
        tempRoot.layer = GetUILayer();
        ApplyChoiceButtonStyle(tempRoot, fontAsset, squareSprite);

        GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(tempRoot, DefaultChoicePrefabPath);
        UnityEngine.Object.DestroyImmediate(tempRoot);

        return savedPrefab != null ? savedPrefab.GetComponent<Button>() : null;
    }

    private static void PolishChoiceButtonPrefabAsset(string prefabPath, TMP_FontAsset fontAsset, Sprite squareSprite)
    {
        GameObject prefabRoot = PrefabUtility.LoadPrefabContents(prefabPath);
        if (prefabRoot == null)
        {
            Debug.LogError($"[DialogueUIPolishGenerator] Không thể mở Prefab '{prefabPath}'.");
            return;
        }

        try
        {
            ApplyChoiceButtonStyle(prefabRoot, fontAsset, squareSprite);
            PrefabUtility.SaveAsPrefabAsset(prefabRoot, prefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(prefabRoot);
        }
    }

    private static void ApplyChoiceButtonStyle(GameObject buttonGO, TMP_FontAsset fontAsset, Sprite squareSprite)
    {
        RectTransform btnRect = GetOrAddComponent<RectTransform>(buttonGO);
        btnRect.sizeDelta = new Vector2(ChoiceContainerWidth, ChoiceMinHeight);

        Image bgImg = GetOrAddComponent<Image>(buttonGO);
        if (bgImg.sprite == null && squareSprite != null)
        {
            bgImg.sprite = squareSprite;
        }

        bgImg.color = ChoiceBgColor;
        bgImg.raycastTarget = true;

        Outline outline = GetOrAddComponent<Outline>(buttonGO);
        outline.effectColor = ChoiceOutlineColor;
        outline.effectDistance = new Vector2(1.5f, -1.5f);

        Button button = GetOrAddComponent<Button>(buttonGO);
        button.targetGraphic = bgImg;
        ColorBlock colors = button.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1.18f, 1.15f, 1.08f, 1f);
        colors.pressedColor = new Color(0.82f, 0.80f, 0.76f, 1f);
        colors.selectedColor = new Color(1.12f, 1.10f, 1.04f, 1f);
        colors.disabledColor = new Color(0.55f, 0.55f, 0.60f, 0.5f);
        button.colors = colors;

        HorizontalLayoutGroup oldHlg = buttonGO.GetComponent<HorizontalLayoutGroup>();
        if (oldHlg != null) UnityEngine.Object.DestroyImmediate(oldHlg);
        GridLayoutGroup oldGlg = buttonGO.GetComponent<GridLayoutGroup>();
        if (oldGlg != null) UnityEngine.Object.DestroyImmediate(oldGlg);

        LayoutElement layoutElem = GetOrAddComponent<LayoutElement>(buttonGO);
        layoutElem.minHeight = ChoiceMinHeight;
        layoutElem.preferredWidth = ChoiceContainerWidth;
        layoutElem.flexibleWidth = 1f;

        VerticalLayoutGroup btnVlg = GetOrAddComponent<VerticalLayoutGroup>(buttonGO);
        btnVlg.padding = new RectOffset(32, 32, 16, 16);
        btnVlg.childAlignment = TextAnchor.MiddleCenter;
        btnVlg.childControlWidth = true;
        btnVlg.childControlHeight = true;
        btnVlg.childForceExpandWidth = true;
        btnVlg.childForceExpandHeight = false;

        ContentSizeFitter btnFitter = GetOrAddComponent<ContentSizeFitter>(buttonGO);
        btnFitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        btnFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        TMP_Text tmp = buttonGO.GetComponentInChildren<TMP_Text>(true);
        if (tmp == null)
        {
            GameObject labelGO = new GameObject("Text (TMP)", typeof(RectTransform));
            labelGO.layer = buttonGO.layer;
            labelGO.transform.SetParent(buttonGO.transform, false);
            tmp = labelGO.AddComponent<TextMeshProUGUI>();
        }

        ContentSizeFitter childFitter = tmp.GetComponent<ContentSizeFitter>();
        if (childFitter != null) UnityEngine.Object.DestroyImmediate(childFitter);

        if (fontAsset != null)
        {
            tmp.font = fontAsset;
        }

        tmp.fontSize = 26f;
        tmp.color = ChoiceTextColor;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.textWrappingMode = TextWrappingModes.Normal;
        tmp.overflowMode = TextOverflowModes.Overflow;
        tmp.raycastTarget = false;
    }

    // ================= HÀM TIỆN ÍCH CHUNG =================

    private static Transform ResolveDialogueCanvasTransform(
        Scene activeScene,
        GameObject dialoguePanel,
        GameObject choicesPanel,
        GameObject stageRoot)
    {
        Canvas canvas = null;
        if (dialoguePanel != null) canvas = dialoguePanel.GetComponentInParent<Canvas>(true);
        if (canvas == null && choicesPanel != null) canvas = choicesPanel.GetComponentInParent<Canvas>(true);
        if (canvas == null && stageRoot != null) canvas = stageRoot.GetComponentInParent<Canvas>(true);

        if (canvas != null) return canvas.transform;

        GameObject[] roots = activeScene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            if (roots[i] != null && string.Equals(roots[i].name, "DialogueCanvas", StringComparison.Ordinal))
            {
                return roots[i].transform;
            }
        }

        return null;
    }

    private static void StretchFull(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.localScale = Vector3.one;
    }

    private static TMP_FontAsset FindProjectTMPFont(Scene activeScene)
    {
        if (activeScene.IsValid())
        {
            GameObject[] roots = activeScene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                TMP_Text[] texts = roots[i].GetComponentsInChildren<TMP_Text>(true);
                for (int j = 0; j < texts.Length; j++)
                {
                    if (texts[j] != null && texts[j].font != null)
                    {
                        return texts[j].font;
                    }
                }
            }
        }

        string[] guids = AssetDatabase.FindAssets("t:TMP_FontAsset", new[] { "Assets" });
        TMP_FontAsset fallbackAsset = null;
        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            TMP_FontAsset loaded = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
            if (loaded == null) continue;

            if (fallbackAsset == null) fallbackAsset = loaded;
            if (path.IndexOf("LiberationSans", StringComparison.OrdinalIgnoreCase) < 0)
            {
                return loaded;
            }
        }

        return fallbackAsset != null ? fallbackAsset : TMP_Settings.defaultFontAsset;
    }

    private static Sprite LoadSquareSprite()
    {
        Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(BuiltinSquareV2Path);
        if (sprite != null) return sprite;

        sprite = AssetDatabase.LoadAssetAtPath<Sprite>(BuiltinSquareV1Path);
        if (sprite != null) return sprite;

        return AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Background.psd");
    }

    private static T GetOrAddComponent<T>(GameObject target) where T : Component
    {
        T comp = target.GetComponent<T>();
        if (comp == null) comp = target.AddComponent<T>();
        return comp;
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

    private static void AssignObjectReference(SerializedObject so, string propName, UnityEngine.Object value)
    {
        SerializedProperty prop = so.FindProperty(propName);
        if (prop != null) prop.objectReferenceValue = value;
        else Debug.LogError($"[DialogueUIPolishGenerator] Không tìm thấy SerializedProperty '{propName}' trên '{so.targetObject.GetType().Name}'.");
    }

    private static void AssignBool(SerializedObject so, string propName, bool value)
    {
        SerializedProperty prop = so.FindProperty(propName);
        if (prop != null) prop.boolValue = value;
        else Debug.LogError($"[DialogueUIPolishGenerator] Không tìm thấy SerializedProperty '{propName}' trên '{so.targetObject.GetType().Name}'.");
    }

    private static void AssignFloat(SerializedObject so, string propName, float value)
    {
        SerializedProperty prop = so.FindProperty(propName);
        if (prop != null) prop.floatValue = value;
        else Debug.LogError($"[DialogueUIPolishGenerator] Không tìm thấy SerializedProperty '{propName}' trên '{so.targetObject.GetType().Name}'.");
    }

    private static int GetUILayer()
    {
        int layer = LayerMask.NameToLayer("UI");
        return layer >= 0 ? layer : 5;
    }
}
