#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Video;

/// <summary>
/// Công cụ Unity Editor tự động tạo GameObject CutsceneVideoManager, Canvas toàn màn hình (sortingOrder = 98),
/// nền đen chặn Raycast, RawImage chuẩn 16:9 (AspectRatioFitter FitInParent), nút "Bỏ qua >>" dùng font tiếng Việt
/// của dự án, nối toàn bộ tham chiếu vào CutsceneVideoManager và tạo sẵn thư mục Assets/StreamingAssets/Cutscenes/.
/// </summary>
public static class SetupCutsceneVideoManagerEditor
{
    private const string ManagerObjectName = "CutsceneVideoManager";
    private const string CanvasObjectName = "CutsceneVideoCanvas";
    private const int CutsceneCanvasSortingOrder = 98; // Trên StoryCardCanvas (95) & PauseCanvas (80), dưới TransitionCanvas (100)
    private const string StreamingCutscenesFolder = "Assets/StreamingAssets/Cutscenes";
    private const string DetentionThemeAssetPath = "Assets/Data/UI/UITheme_Detention.asset";

    private static readonly Color FallbackPanelSoftColor = new Color(0.10980392f, 0.09803922f, 0.08627451f, 0.86f);
    private static readonly Color FallbackBorderColor = new Color(0.43137255f, 0.3529412f, 0.25882354f, 0.85f);
    private static readonly Color FallbackPrimaryTextColor = new Color(0.91764706f, 0.8784314f, 0.8f, 1f);
    private static readonly Color FallbackHoverColor = new Color(0.18039216f, 0.15294118f, 0.1254902f, 0.95f);
    private static readonly Color FallbackPressedColor = new Color(0.25882354f, 0.20784314f, 0.14901961f, 0.98f);

    [MenuItem("Tools/Vọng Nguyệt/Setup CutsceneVideoManager")]
    public static void SetupCutsceneVideoManager()
    {
        Scene activeScene = EditorSceneManager.GetActiveScene();
        if (!activeScene.IsValid())
        {
            EditorUtility.DisplayDialog("Lỗi Scene", "Không tìm thấy Scene đang mở hợp lệ.", "Đóng");
            return;
        }

        // 1. Tạo sẵn thư mục Assets/StreamingAssets/Cutscenes/ nếu chưa tồn tại
        EnsureStreamingAssetsCutscenesFolder();

        // 2. Xóa bản CutsceneVideoManager cũ trong Scene hiện tại (nếu có) để dựng lại sạch sẽ
        List<GameObject> existingManagers = FindSceneObjectsByName(activeScene, ManagerObjectName);
        if (existingManagers.Count > 0)
        {
            bool overwrite = EditorUtility.DisplayDialog(
                "Cập nhật CutsceneVideoManager?",
                $"Scene '{activeScene.name}' đã có '{ManagerObjectName}'.\nBạn có muốn thay thế và dựng mới lại cấu trúc UI không?",
                "Cập nhật",
                "Hủy"
            );
            if (!overwrite)
            {
                return;
            }

            for (int i = 0; i < existingManagers.Count; i++)
            {
                if (existingManagers[i] != null)
                {
                    Undo.DestroyObjectImmediate(existingManagers[i]);
                }
            }
        }

        TMP_FontAsset projectFont = FindProjectVietnameseTMPFont(activeScene);
        UIThemeSO theme = AssetDatabase.LoadAssetAtPath<UIThemeSO>(DetentionThemeAssetPath);

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Setup CutsceneVideoManager");
        int undoGroup = Undo.GetCurrentGroup();

        GameObject managerGO = BuildCutsceneVideoManagerHierarchy(activeScene, projectFont, theme);

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(activeScene);
        Selection.activeGameObject = managerGO;

        Debug.Log(
            $"[SetupCutsceneVideoManagerEditor] Đã tạo thành công '{ManagerObjectName}' (sortingOrder = {CutsceneCanvasSortingOrder}) " +
            $"trong Scene '{activeScene.name}'.\n" +
            $"- Font tiếng Việt: {(projectFont != null ? projectFont.name : "TMP Default")}\n" +
            $"- Thư mục video: '{StreamingCutscenesFolder}/' (hãy bấm Ctrl + S để lưu Scene!)."
        );
    }

    private static GameObject BuildCutsceneVideoManagerHierarchy(Scene activeScene, TMP_FontAsset fontAsset, UIThemeSO theme)
    {
        int uiLayer = GetUILayer();
        Color borderColor = theme != null ? theme.borderColor : FallbackBorderColor;
        Color primaryTextColor = theme != null ? theme.textPrimaryColor : FallbackPrimaryTextColor;

        // 1. Root GameObject CutsceneVideoManager (gắn VideoPlayer + AudioSource + CutsceneVideoManager)
        GameObject managerGO = new GameObject(ManagerObjectName);
        SceneManager.MoveGameObjectToScene(managerGO, activeScene);
        Undo.RegisterCreatedObjectUndo(managerGO, "Create CutsceneVideoManager");

        AudioSource audioSource = managerGO.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.loop = false;
        audioSource.spatialBlend = 0f;

        VideoPlayer videoPlayer = managerGO.AddComponent<VideoPlayer>();
        videoPlayer.playOnAwake = false;
        videoPlayer.isLooping = false;
        videoPlayer.renderMode = VideoRenderMode.RenderTexture;
        videoPlayer.audioOutputMode = VideoAudioOutputMode.AudioSource;
        videoPlayer.SetTargetAudioSource(0, audioSource);

        CutsceneVideoManager manager = managerGO.AddComponent<CutsceneVideoManager>();

        // 2. Child Canvas toàn màn hình (ScreenSpaceOverlay, sortingOrder = 98, ScaleWithScreenSize 1920x1080)
        GameObject canvasGO = CreateUIObject(CanvasObjectName, managerGO.transform, uiLayer);
        Canvas canvas = canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = CutsceneCanvasSortingOrder;

        UnityEngine.UI.CanvasScaler scaler = canvasGO.AddComponent<UnityEngine.UI.CanvasScaler>();
        scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = UnityEngine.UI.CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        canvasGO.AddComponent<UnityEngine.UI.GraphicRaycaster>();

        // 3. CutscenePanelRoot — nền đen phủ toàn màn hình chặn Raycast xuống phòng chơi (mặc định tắt)
        GameObject panelRoot = CreateUIObject("CutscenePanelRoot", canvasGO.transform, uiLayer);
        StretchFull(panelRoot.GetComponent<RectTransform>());

        UnityEngine.UI.Image bgImage = panelRoot.AddComponent<UnityEngine.UI.Image>();
        bgImage.color = Color.black;
        bgImage.raycastTarget = true;

        CanvasGroup panelCanvasGroup = panelRoot.AddComponent<CanvasGroup>();
        panelCanvasGroup.alpha = 0f;
        panelCanvasGroup.interactable = false;
        panelCanvasGroup.blocksRaycasts = false;

        // 4. VideoDisplay — RawImage kèm AspectRatioFitter (FitInParent, 16:9) không méo hình
        GameObject videoDisplayGO = CreateUIObject("VideoDisplay", panelRoot.transform, uiLayer);
        StretchFull(videoDisplayGO.GetComponent<RectTransform>());

        UnityEngine.UI.RawImage rawImage = videoDisplayGO.AddComponent<UnityEngine.UI.RawImage>();
        rawImage.color = Color.white;
        rawImage.raycastTarget = false;

        UnityEngine.UI.AspectRatioFitter fitter = videoDisplayGO.AddComponent<UnityEngine.UI.AspectRatioFitter>();
        fitter.aspectMode = UnityEngine.UI.AspectRatioFitter.AspectMode.FitInParent;
        fitter.aspectRatio = 16f / 9f;

        // 5. Nút "Bỏ qua >>" góc dưới bên phải (CanvasGroup ẩn mặc định trong 1.5s đầu)
        GameObject skipBtnGO = CreateUIObject("SkipButton", panelRoot.transform, uiLayer);
        RectTransform skipRect = skipBtnGO.GetComponent<RectTransform>();
        skipRect.anchorMin = new Vector2(1f, 0f);
        skipRect.anchorMax = new Vector2(1f, 0f);
        skipRect.pivot = new Vector2(1f, 0f);
        skipRect.anchoredPosition = new Vector2(-44f, 36f);
        skipRect.sizeDelta = new Vector2(204f, 54f);

        UnityEngine.UI.Image skipBg = skipBtnGO.AddComponent<UnityEngine.UI.Image>();
        skipBg.color = Color.white;
        skipBg.raycastTarget = true;

        UnityEngine.UI.Outline skipOutline = skipBtnGO.AddComponent<UnityEngine.UI.Outline>();
        skipOutline.effectColor = borderColor;
        skipOutline.effectDistance = new Vector2(1.5f, -1.5f);

        UnityEngine.UI.Button skipButton = skipBtnGO.AddComponent<UnityEngine.UI.Button>();
        skipButton.targetGraphic = skipBg;
        skipButton.transition = UnityEngine.UI.Selectable.Transition.ColorTint;
        skipButton.colors = theme != null ? theme.CreateButtonColorBlock() : CreateFallbackButtonColorBlock();
        skipButton.interactable = false;

        skipBtnGO.AddComponent<UIButtonSound>();

        CanvasGroup skipCanvasGroup = skipBtnGO.AddComponent<CanvasGroup>();
        skipCanvasGroup.alpha = 0f;
        skipCanvasGroup.interactable = false;
        skipCanvasGroup.blocksRaycasts = false;

        GameObject labelGO = CreateUIObject("Label", skipBtnGO.transform, uiLayer);
        StretchFull(labelGO.GetComponent<RectTransform>());
        TextMeshProUGUI skipLabel = labelGO.AddComponent<TextMeshProUGUI>();
        if (fontAsset != null) skipLabel.font = fontAsset;
        skipLabel.text = "Bỏ qua >>";
        skipLabel.fontSize = 22f;
        skipLabel.fontStyle = FontStyles.Bold;
        skipLabel.alignment = TextAlignmentOptions.Center;
        skipLabel.color = primaryTextColor;
        skipLabel.raycastTarget = false;

        panelRoot.SetActive(false);

        // 6. Gán toàn bộ tham chiếu [SerializeField] vào CutsceneVideoManager
        SerializedObject managerSO = new SerializedObject(manager);
        AssignObjectReference(managerSO, "panelRoot", panelRoot);
        AssignObjectReference(managerSO, "panelCanvasGroup", panelCanvasGroup);
        AssignObjectReference(managerSO, "videoDisplay", rawImage);
        AssignObjectReference(managerSO, "aspectRatioFitter", fitter);
        AssignObjectReference(managerSO, "videoPlayer", videoPlayer);
        AssignObjectReference(managerSO, "videoAudioSource", audioSource);
        AssignObjectReference(managerSO, "skipButton", skipButton);
        AssignObjectReference(managerSO, "skipCanvasGroup", skipCanvasGroup);
        managerSO.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(manager);

        return managerGO;
    }

    private static void EnsureStreamingAssetsCutscenesFolder()
    {
        string projectRoot = Path.GetDirectoryName(Application.dataPath) ?? string.Empty;
        string fullFolder = Path.Combine(projectRoot, StreamingCutscenesFolder);
        if (!Directory.Exists(fullFolder))
        {
            Directory.CreateDirectory(fullFolder);
            AssetDatabase.Refresh();
        }
    }

    private static TMP_FontAsset FindProjectVietnameseTMPFont(Scene activeScene)
    {
        if (activeScene.IsValid())
        {
            string[] priorityCanvases = { "DialogueCanvas", "StoryCardCanvas", "PauseCanvas", "MainMenuCanvas" };
            for (int i = 0; i < priorityCanvases.Length; i++)
            {
                List<GameObject> matches = FindSceneObjectsByName(activeScene, priorityCanvases[i]);
                for (int j = 0; j < matches.Count; j++)
                {
                    TMP_Text[] texts = matches[j].GetComponentsInChildren<TMP_Text>(true);
                    for (int k = 0; k < texts.Length; k++)
                    {
                        if (texts[k] != null && texts[k].font != null)
                        {
                            return texts[k].font;
                        }
                    }
                }
            }
        }

        string[] guids = AssetDatabase.FindAssets("t:TMP_FontAsset", new[] { "Assets" });
        TMP_FontAsset liberationPrimary = null;
        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]).Replace('\\', '/');
            if (path.IndexOf("Examples & Extras", StringComparison.OrdinalIgnoreCase) >= 0) continue;
            if (path.IndexOf("Fallback", StringComparison.OrdinalIgnoreCase) >= 0) continue;

            TMP_FontAsset loaded = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
            if (loaded == null) continue;

            if (path.IndexOf("LiberationSans", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                if (liberationPrimary == null) liberationPrimary = loaded;
                continue;
            }

            return loaded;
        }

        return liberationPrimary != null ? liberationPrimary : TMP_Settings.defaultFontAsset;
    }

    private static UnityEngine.UI.ColorBlock CreateFallbackButtonColorBlock()
    {
        UnityEngine.UI.ColorBlock cb = UnityEngine.UI.ColorBlock.defaultColorBlock;
        cb.normalColor = FallbackPanelSoftColor;
        cb.highlightedColor = FallbackHoverColor;
        cb.pressedColor = FallbackPressedColor;
        cb.selectedColor = FallbackHoverColor;
        cb.disabledColor = new Color(0.078f, 0.071f, 0.063f, 0.55f);
        cb.colorMultiplier = 1f;
        cb.fadeDuration = 0.08f;
        return cb;
    }

    private static GameObject CreateUIObject(string name, Transform parent, int uiLayer)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.layer = uiLayer;
        if (parent != null) go.transform.SetParent(parent, false);
        return go;
    }

    private static void StretchFull(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        rect.pivot = new Vector2(0.5f, 0.5f);
    }

    private static List<GameObject> FindSceneObjectsByName(Scene scene, string targetName)
    {
        List<GameObject> matches = new List<GameObject>();
        GameObject[] roots = scene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            Transform[] children = roots[i].GetComponentsInChildren<Transform>(true);
            for (int j = 0; j < children.Length; j++)
            {
                if (string.Equals(children[j].name, targetName, StringComparison.Ordinal))
                {
                    matches.Add(children[j].gameObject);
                }
            }
        }

        return matches;
    }

    private static void AssignObjectReference(SerializedObject serializedObject, string propertyName, UnityEngine.Object value)
    {
        SerializedProperty prop = serializedObject.FindProperty(propertyName);
        if (prop == null)
        {
            Debug.LogError($"[SetupCutsceneVideoManagerEditor] Không tìm thấy SerializedProperty '{propertyName}' trên '{serializedObject.targetObject.GetType().Name}'.");
            return;
        }

        prop.objectReferenceValue = value;
    }

    private static int GetUILayer()
    {
        int layer = LayerMask.NameToLayer("UI");
        return layer >= 0 ? layer : 5;
    }
}
#endif
