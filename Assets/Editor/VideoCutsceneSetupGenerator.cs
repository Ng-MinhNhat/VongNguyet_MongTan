using System;
using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.Video;

/// <summary>
/// Công cụ Unity Editor dựng (hoặc cập nhật) VideoCutsceneCanvas toàn màn hình trên SampleScene.unity
/// bằng uGUI + TextMeshPro (sortingOrder = 96: nằm trên StoryCardCanvas = 95, dưới TransitionCanvas = 100).
/// Gồm BlackBackground chặn click xuyên, VideoRawImage gắn AspectRatioFitter FitInParent (16:9 chống méo màn 20:9),
/// FallbackOverlay tiếng Việt và nút SkipButton góc dưới phải.
/// </summary>
public static class VideoCutsceneSetupGenerator
{
    private const string SampleScenePath = "Assets/Scenes/SampleScene.unity";
    private const string VideoCanvasName = "VideoCutsceneCanvas";

    private const string BuiltinSquareV2Path = "Packages/com.unity.2d.sprite/Editor/ObjectMenuCreation/DefaultAssets/Textures/v2/Square.png";
    private const string BuiltinSquareV1Path = "Packages/com.unity.2d.sprite/Editor/ObjectMenuCreation/DefaultAssets/Textures/Square.png";

    private static readonly Color SkipButtonBgColor = new Color(0.08f, 0.09f, 0.13f, 0.86f);
    private static readonly Color SkipButtonOutlineColor = new Color(0.85f, 0.78f, 0.62f, 0.70f);
    private static readonly Color PrimaryTextColor = new Color(0.96f, 0.94f, 0.90f, 1.00f);
    private static readonly Color SecondaryTextColor = new Color(0.82f, 0.85f, 0.92f, 1.00f);

    [MenuItem("Vong Nguyet/UI/Generate Video Cutscene Canvas")]
    public static void GenerateVideoCutsceneCanvas()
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
                Debug.LogError($"[VideoCutsceneSetupGenerator] Không tìm thấy Scene '{SampleScenePath}'.");
                return;
            }

            activeScene = EditorSceneManager.OpenScene(SampleScenePath, OpenSceneMode.Single);
        }

        TMP_FontAsset fontAsset = FindProjectTMPFont(activeScene);
        Sprite squareSprite = LoadSquareSprite();

        // Xóa bản cũ (nếu có) để dựng mới đồng bộ 100% không trùng lặp Hierarchy
        List<GameObject> existingCanvases = FindSceneObjectsByName(activeScene, VideoCanvasName);
        for (int i = 0; i < existingCanvases.Count; i++)
        {
            if (existingCanvases[i] != null)
            {
                UnityEngine.Object.DestroyImmediate(existingCanvases[i]);
            }
        }

        int uiLayer = GetUILayer();

        // Root VideoCutsceneCanvas luôn Active ở cấp Root Scene để Awake() khởi tạo Singleton VideoCutsceneController.Instance
        GameObject canvasGO = CreateUIObject(VideoCanvasName, null, uiLayer);
        SceneManager.MoveGameObjectToScene(canvasGO, activeScene);
        Undo.RegisterCreatedObjectUndo(canvasGO, "Create VideoCutsceneCanvas");

        Canvas canvas = canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        // Thứ tự chuẩn: StoryCardCanvas (95) < VideoCutsceneCanvas (96) < TransitionCanvas (100)
        canvas.sortingOrder = 96;

        CanvasScaler scaler = canvasGO.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        canvasGO.AddComponent<GraphicRaycaster>();

        AudioSource videoAudioSource = canvasGO.AddComponent<AudioSource>();
        videoAudioSource.playOnAwake = false;
        videoAudioSource.loop = false;
        videoAudioSource.spatialBlend = 0f;

        VideoPlayer videoPlayer = canvasGO.AddComponent<VideoPlayer>();
        videoPlayer.playOnAwake = false;
        videoPlayer.isLooping = false;
        videoPlayer.renderMode = VideoRenderMode.RenderTexture;
        videoPlayer.audioOutputMode = VideoAudioOutputMode.AudioSource;
        videoPlayer.EnableAudioTrack(0, true);
        videoPlayer.SetTargetAudioSource(0, videoAudioSource);

        VideoCutsceneController controller = canvasGO.AddComponent<VideoCutsceneController>();

        // VideoPanelRoot (ẩn mặc định khi khởi động)
        GameObject panelRoot = CreateUIObject("VideoPanelRoot", canvasGO.transform, uiLayer);
        StretchFull(panelRoot.GetComponent<RectTransform>());

        // 1) BlackBackground: full stretch màu đen tuyệt đối, bật raycastTarget chặn click xuyên xuống phòng
        GameObject blackBgGO = CreateUIObject("BlackBackground", panelRoot.transform, uiLayer);
        StretchFull(blackBgGO.GetComponent<RectTransform>());
        Image blackBgImg = blackBgGO.AddComponent<Image>();
        if (squareSprite != null) blackBgImg.sprite = squareSprite;
        blackBgImg.color = Color.black;
        blackBgImg.raycastTarget = true;

        // 2) VideoRawImage: gắn AspectRatioFitter FitInParent (16:9) để không bị kéo méo trên màn hình điện thoại 20:9
        GameObject videoRawGO = CreateUIObject("VideoRawImage", panelRoot.transform, uiLayer);
        StretchFull(videoRawGO.GetComponent<RectTransform>());
        RawImage videoRawImage = videoRawGO.AddComponent<RawImage>();
        videoRawImage.color = Color.white;
        videoRawImage.raycastTarget = false;

        AspectRatioFitter aspectFitter = videoRawGO.AddComponent<AspectRatioFitter>();
        aspectFitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        aspectFitter.aspectRatio = 16f / 9f;

        // 3) FallbackOverlay: hiển thị tiêu đề + mô tả khi chưa gắn file .mp4
        GameObject fallbackOverlay = CreateUIObject("FallbackOverlay", panelRoot.transform, uiLayer);
        StretchFull(fallbackOverlay.GetComponent<RectTransform>());

        GameObject titleGO = CreateUIObject("FallbackTitleText", fallbackOverlay.transform, uiLayer);
        RectTransform titleRect = titleGO.GetComponent<RectTransform>();
        titleRect.anchorMin = new Vector2(0.5f, 0.5f);
        titleRect.anchorMax = new Vector2(0.5f, 0.5f);
        titleRect.pivot = new Vector2(0.5f, 0.5f);
        titleRect.anchoredPosition = new Vector2(0f, 52f);
        titleRect.sizeDelta = new Vector2(1400f, 90f);
        TMP_Text fallbackTitleText = CreateTMPText(titleGO, "ĐÈO MỆNH KHƯ", 44f, FontStyles.Bold, TextAlignmentOptions.Center, PrimaryTextColor, fontAsset);

        GameObject subtitleGO = CreateUIObject("FallbackSubtitleText", fallbackOverlay.transform, uiLayer);
        RectTransform subtitleRect = subtitleGO.GetComponent<RectTransform>();
        subtitleRect.anchorMin = new Vector2(0.5f, 0.5f);
        subtitleRect.anchorMax = new Vector2(0.5f, 0.5f);
        subtitleRect.pivot = new Vector2(0.5f, 0.5f);
        subtitleRect.anchoredPosition = new Vector2(0f, -54f);
        subtitleRect.sizeDelta = new Vector2(1320f, 160f);
        TMP_Text fallbackSubtitleText = CreateTMPText(subtitleGO, string.Empty, 26f, FontStyles.Normal, TextAlignmentOptions.Center, SecondaryTextColor, fontAsset);

        fallbackOverlay.SetActive(false);

        // 4) SkipButton: góc dưới phải (220 x 68, cách mép phải 40px, cách đáy 36px)
        GameObject skipBtnGO = CreateUIObject("SkipButton", panelRoot.transform, uiLayer);
        RectTransform skipRect = skipBtnGO.GetComponent<RectTransform>();
        skipRect.anchorMin = new Vector2(1f, 0f);
        skipRect.anchorMax = new Vector2(1f, 0f);
        skipRect.pivot = new Vector2(1f, 0f);
        skipRect.anchoredPosition = new Vector2(-40f, 36f);
        skipRect.sizeDelta = new Vector2(220f, 68f);

        Image skipImg = skipBtnGO.AddComponent<Image>();
        if (squareSprite != null) skipImg.sprite = squareSprite;
        skipImg.color = SkipButtonBgColor;
        skipImg.raycastTarget = true;

        Outline skipOutline = skipBtnGO.AddComponent<Outline>();
        skipOutline.effectColor = SkipButtonOutlineColor;
        skipOutline.effectDistance = new Vector2(1.5f, -1.5f);

        Button skipButton = skipBtnGO.AddComponent<Button>();
        skipButton.targetGraphic = skipImg;
        ColorBlock colors = skipButton.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1.18f, 1.15f, 1.08f, 1f);
        colors.pressedColor = new Color(0.84f, 0.82f, 0.78f, 1f);
        colors.disabledColor = new Color(0.55f, 0.55f, 0.60f, 0.45f);
        skipButton.colors = colors;

        GameObject skipLabelGO = CreateUIObject("Label", skipBtnGO.transform, uiLayer);
        StretchFull(skipLabelGO.GetComponent<RectTransform>());
        CreateTMPText(skipLabelGO, "BỎ QUA >>", 24f, FontStyles.Bold, TextAlignmentOptions.Center, PrimaryTextColor, fontAsset);

        panelRoot.SetActive(false);

        // Nối đủ toàn bộ tham chiếu [SerializeField] của VideoCutsceneController bằng SerializedObject
        SerializedObject controllerSO = new SerializedObject(controller);
        AssignObjectReference(controllerSO, "panelRoot", panelRoot);
        AssignObjectReference(controllerSO, "videoDisplay", videoRawImage);
        AssignObjectReference(controllerSO, "videoPlayer", videoPlayer);
        AssignObjectReference(controllerSO, "videoAudioSource", videoAudioSource);
        AssignObjectReference(controllerSO, "fallbackOverlay", fallbackOverlay);
        AssignObjectReference(controllerSO, "fallbackTitleText", fallbackTitleText);
        AssignObjectReference(controllerSO, "fallbackSubtitleText", fallbackSubtitleText);
        AssignObjectReference(controllerSO, "skipButton", skipButton);
        controllerSO.ApplyModifiedPropertiesWithoutUndo();

        EditorUtility.SetDirty(controller);
        EditorSceneManager.MarkSceneDirty(activeScene);
        Selection.activeGameObject = canvasGO;

        Debug.Log(
            $"[VideoCutsceneSetupGenerator] Đã dựng thành công '{VideoCanvasName}' (sortingOrder = 96) trong SampleScene.unity!\n" +
            $"- Font tiếng Việt: {(fontAsset != null ? fontAsset.name : "Mặc định TMP")}\n" +
            "- Gồm BlackBackground, VideoRawImage (AspectRatioFitter 16:9 FitInParent), FallbackOverlay và SkipButton ('BỎ QUA >>').\n" +
            "- Hãy bấm Ctrl+S để lưu SampleScene.unity."
        );
    }

    // ================= HÀM TIỆN ÍCH CHUNG =================

    private static GameObject CreateUIObject(string name, Transform parent, int uiLayer)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.layer = uiLayer;
        if (parent != null)
        {
            go.transform.SetParent(parent, false);
        }

        return go;
    }

    private static TextMeshProUGUI CreateTMPText(
        GameObject target,
        string content,
        float fontSize,
        FontStyles fontStyle,
        TextAlignmentOptions alignment,
        Color color,
        TMP_FontAsset fontAsset)
    {
        TextMeshProUGUI tmp = target.AddComponent<TextMeshProUGUI>();
        if (fontAsset != null) tmp.font = fontAsset;
        tmp.text = content;
        tmp.fontSize = fontSize;
        tmp.fontStyle = fontStyle;
        tmp.alignment = alignment;
        tmp.color = color;
        tmp.textWrappingMode = TextWrappingModes.Normal;
        tmp.raycastTarget = false;
        return tmp;
    }

    private static void StretchFull(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        rect.pivot = new Vector2(0.5f, 0.5f);
    }

    private static TMP_FontAsset FindProjectTMPFont(Scene activeScene)
    {
        if (activeScene.IsValid())
        {
            string[] priorityCanvases = { "DialogueCanvas", "StoryCardCanvas", "InventoryCanvas", "PauseCanvas" };
            for (int i = 0; i < priorityCanvases.Length; i++)
            {
                List<GameObject> canvases = FindSceneObjectsByName(activeScene, priorityCanvases[i]);
                for (int j = 0; j < canvases.Count; j++)
                {
                    TMP_Text[] texts = canvases[j].GetComponentsInChildren<TMP_Text>(true);
                    for (int k = 0; k < texts.Length; k++)
                    {
                        if (texts[k] != null && texts[k].font != null) return texts[k].font;
                    }
                }
            }

            GameObject[] roots = activeScene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                TMP_Text[] texts = roots[i].GetComponentsInChildren<TMP_Text>(true);
                for (int j = 0; j < texts.Length; j++)
                {
                    if (texts[j] != null && texts[j].font != null) return texts[j].font;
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
            if (path.IndexOf("LiberationSans", StringComparison.OrdinalIgnoreCase) < 0) return loaded;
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

    private static void AssignObjectReference(SerializedObject so, string propName, UnityEngine.Object value)
    {
        SerializedProperty prop = so.FindProperty(propName);
        if (prop != null) prop.objectReferenceValue = value;
        else Debug.LogError($"[VideoCutsceneSetupGenerator] Không tìm thấy SerializedProperty '{propName}' trên '{so.targetObject.GetType().Name}'.");
    }

    private static int GetUILayer()
    {
        int layer = LayerMask.NameToLayer("UI");
        return layer >= 0 ? layer : 5;
    }
}
