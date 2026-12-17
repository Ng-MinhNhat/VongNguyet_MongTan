using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.Video;

/// <summary>
/// Quản lý phát Video Cutscene (.mp4 Motion Comic) toàn màn hình chuẩn 16:9 không méo hình:
/// - Hỗ trợ cả PlayCutsceneFromFile(fileName) đọc từ StreamingAssets/Cutscenes/ (VideoSource.Url)
///   lẫn PlayCutscene(VideoClip) kéo thả trực tiếp.
/// - Xuất ra RenderTexture 1920x1080 và tự động Release() + Destroy() sau khi xong để chống rò rỉ VRAM.
/// - Tự động tạm dừng/khôi phục BGM & Ambience qua AudioManager, đồng bộ âm lượng video theo Settings,
///   khóa phím ESC (PauseMenu) & tương tác phòng, có nút "Bỏ qua >>" hiện mượt sau 1.5s và chống softlock tuyệt đối.
/// </summary>
public class CutsceneVideoManager : MonoBehaviour
{
    private const int DefaultRenderWidth = 1920;
    private const int DefaultRenderHeight = 1080;
    private const string CutscenesSubFolder = "Cutscenes";

    // Singleton gọn nhẹ theo vòng đời Scene hiện tại (KHÔNG dùng DontDestroyOnLoad)
    public static CutsceneVideoManager Instance { get; private set; }

    /// <summary>True khi đang chuẩn bị, đang phát hoặc đang fade-out đóng cutscene video.</summary>
    public bool IsPlaying { get; private set; }

    /// <summary>Frame cuối cùng cutscene kết thúc — dùng để PauseMenuController chống mở nhầm cùng frame.</summary>
    public int LastClosedFrame { get; private set; } = -1;

    /// <summary>Sự kiện phát khi trạng thái phát video cắt cảnh thay đổi (ẩn/hiện HUD đồng bộ 0-GC).</summary>
    public event Action<bool> OnPlaybackStateChanged;

    [Header("Thành phần hiển thị uGUI & VideoPlayer")]
    [Tooltip("Panel gốc phủ toàn màn hình màu đen chặn Raycast (ẩn mặc định khi khởi động).")]
    [SerializeField] private GameObject panelRoot;

    [Tooltip("CanvasGroup trên panelRoot để fade-in/fade-out mượt khi mở và đóng cutscene.")]
    [SerializeField] private CanvasGroup panelCanvasGroup;

    [Tooltip("RawImage nhận RenderTexture từ VideoPlayer (kèm AspectRatioFitter FitInParent chuẩn 16:9).")]
    [SerializeField] private RawImage videoDisplay;

    [Tooltip("AspectRatioFitter trên videoDisplay để giữ nguyên tỷ lệ 16:9 không méo hình trên mọi màn hình.")]
    [SerializeField] private AspectRatioFitter aspectRatioFitter;

    [Tooltip("VideoPlayer phát video sang RenderTexture và xuất âm thanh sang videoAudioSource.")]
    [SerializeField] private VideoPlayer videoPlayer;

    [Tooltip("AudioSource gắn kèm phát âm thanh của video, tự đồng bộ Master/BGM Volume & Mute từ AudioManager.")]
    [SerializeField] private AudioSource videoAudioSource;

    [Header("Nút Bỏ qua (Skip) góc dưới bên phải")]
    [Tooltip("Nút 'Bỏ qua >>' cho phép kết thúc sớm video.")]
    [SerializeField] private Button skipButton;

    [Tooltip("CanvasGroup của nút Skip (ẩn và khóa trong skipShowDelay giây đầu rồi fade-in mượt).")]
    [SerializeField] private CanvasGroup skipCanvasGroup;

    [Header("Thông số thời lượng (Giây thực tế unscaled)")]
    [Tooltip("Độ trễ trước khi hiện mượt nút 'Bỏ qua >>' để tránh người chơi bấm nhầm ngay giây đầu.")]
    [SerializeField] private float skipShowDelay = 1.5f;

    [Tooltip("Thời gian fade-in nút Skip sau khi hết skipShowDelay.")]
    [SerializeField] private float skipFadeInDuration = 0.4f;

    [Tooltip("Thời gian fade-in màn đen khi bắt đầu cutscene.")]
    [SerializeField] private float fadeInDuration = 0.25f;

    [Tooltip("Thời gian fade-out đóng Canvas khi kết thúc/bỏ qua cutscene.")]
    [SerializeField] private float fadeOutDuration = 0.35f;

    [Tooltip("Thời gian chờ tối đa khi Prepare() video; vượt quá sẽ tự kết thúc an toàn chống softlock.")]
    [SerializeField] private float prepareTimeoutSeconds = 8.0f;

    private RenderTexture _renderTexture;
    private Action _onCompleteCallback;
    private GameState _previousGameState = GameState.FreeRoam;
    private bool _hasCapturedPreviousGameState;
    private bool _didPauseBackgroundAudio;
    private bool _isFinishing;
    private bool _isPrepared;
    private bool _isSkipUnlocked;
    private bool _videoEventsSubscribed;
    private bool _skipListenerRegistered;
    private bool _audioSettingsSubscribed;
    private bool _keepBlackOnFinish;

    private Coroutine _playbackCoroutine;
    private Coroutine _skipRevealCoroutine;
    private Coroutine _finishCoroutine;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("[CutsceneVideoManager] Phát hiện bản sao trùng lặp trong Scene, tự động hủy bản thừa.");
            Destroy(gameObject);
            return;
        }

        Instance = this;

        CacheAndConfigureComponents();
        RegisterListeners();
        ResetVisualStateImmediate();
    }

    private void OnDestroy()
    {
        StopAllManagedCoroutines();
        UnsubscribeVideoEvents();
        UnregisterListeners();
        ReleaseRenderTextureSafe();

        if (_didPauseBackgroundAudio && AudioManager.Instance != null)
        {
            AudioManager.Instance.ResumeBackgroundAudio();
            _didPauseBackgroundAudio = false;
        }

        _onCompleteCallback = null;
        IsPlaying = false;

        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void Update()
    {
        // Hỗ trợ phím Space (PCInputBindings.AdvanceDialogueKey) để bỏ qua cắt cảnh sau khi nút Skip đã mở khóa (1.5s)
        if (!IsPlaying || _isFinishing || !_isSkipUnlocked)
        {
            return;
        }

        if (PCInputBindings.WasAdvanceDialogueKeyPressed())
        {
            SkipCutscene();
        }
    }

    // ================= API CÔNG KHAI =================

    /// <summary>
    /// Phát video cutscene từ tệp .mp4 đặt trong Assets/StreamingAssets/Cutscenes/{fileName} (VideoSource.Url).
    /// Tự động gọi onComplete ngay lập tức nếu thiếu tệp hoặc phát lỗi để chống softlock tuyệt đối.
    /// Đặt <paramref name="keepBlackOnFinish"/> = true khi nối thẳng sang StoryCard hoặc Scene mới để giữ màn hình đen đặc (Alpha == 1f) không chớp phòng cũ.
    /// </summary>
    public void PlayCutsceneFromFile(string fileName, Action onComplete = null, bool keepBlackOnFinish = false)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            Debug.LogWarning("[CutsceneVideoManager] Tên file cutscene rỗng — bỏ qua an toàn và gọi onComplete.");
            onComplete?.Invoke();
            return;
        }

        string cleanName = fileName.Trim().TrimStart('/', '\\');
        string fullPath = Path.Combine(Application.streamingAssetsPath, CutscenesSubFolder, cleanName);

#if !UNITY_ANDROID && !UNITY_WEBGL
        if (!File.Exists(fullPath))
        {
            Debug.LogWarning(
                $"[CutsceneVideoManager] Không tìm thấy file cutscene tại '{fullPath}'. " +
                "Tự động bỏ qua để không kẹt tiến độ (softlock).");
            onComplete?.Invoke();
            return;
        }
#endif

        string videoUrl = BuildPlatformVideoUrl(fullPath);
        BeginCutsceneInternal(useUrl: true, videoUrl: videoUrl, clip: null, onComplete: onComplete, keepBlackOnFinish: keepBlackOnFinish);
    }

    /// <summary>
    /// Phát video cutscene từ một VideoClip kéo thả trực tiếp trong Inspector/Script.
    /// Tự động gọi onComplete ngay lập tức nếu clip bị null để chống softlock tuyệt đối.
    /// </summary>
    public void PlayCutscene(VideoClip clip, Action onComplete = null, bool keepBlackOnFinish = false)
    {
        if (clip == null)
        {
            Debug.LogWarning("[CutsceneVideoManager] VideoClip null — bỏ qua an toàn và gọi onComplete.");
            onComplete?.Invoke();
            return;
        }

        BeginCutsceneInternal(useUrl: false, videoUrl: string.Empty, clip: clip, onComplete: onComplete, keepBlackOnFinish: keepBlackOnFinish);
    }

    /// <summary>Bỏ qua video hiện tại (gắn với nút 'Bỏ qua >>').</summary>
    public void SkipCutscene()
    {
        if (!IsPlaying || _isFinishing || !_isSkipUnlocked)
        {
            return;
        }

        FinishCutscene();
    }

    // ================= LUỒNG PHÁT & DỌN DẸP CHỐNG SOFTLOCK =================

    private void BeginCutsceneInternal(bool useUrl, string videoUrl, VideoClip clip, Action onComplete, bool keepBlackOnFinish)
    {
        // Đảm bảo mọi trạng thái cũ (nếu gọi đè) được dọn gọn trước khi phát video mới
        StopAllManagedCoroutines();
        UnsubscribeVideoEvents();
        ReleaseRenderTextureSafe();

        if (videoPlayer == null || videoDisplay == null)
        {
            Debug.LogError("[CutsceneVideoManager] Thiếu tham chiếu VideoPlayer hoặc RawImage! Gọi onComplete ngay để chống softlock.");
            onComplete?.Invoke();
            return;
        }

        _onCompleteCallback = onComplete;
        _keepBlackOnFinish = keepBlackOnFinish;
        _isFinishing = false;
        _isPrepared = false;
        _isSkipUnlocked = false;
        IsPlaying = true;

        // 1. Khóa di chuyển/tương tác phòng (GameState.Cutscene), ẩn toàn bộ HUD và tạm dừng BGM/Ambience
        InteractionPromptUI.HideAllImmediate();
        LockGameplayAndPauseAudio();
        OnPlaybackStateChanged?.Invoke(true);

        // 2. Cấp phát mới RenderTexture 1920x1080 sạch màu đen và gắn vào VideoPlayer + RawImage chuẩn 16:9
        AllocateCleanRenderTexture(DefaultRenderWidth, DefaultRenderHeight);
        ConfigureVideoPlayerForPlayback(useUrl, videoUrl, clip);
        SubscribeVideoEvents();

        // 3. Ẩn & khóa nút Skip trong 1.5s đầu; chỉ hiện lớp video sau khi FadeToBlack đạt Alpha == 1f
        SetCanvasGroupState(skipCanvasGroup, alpha: 0f, interactable: false, blocksRaycasts: false);
        if (skipButton != null)
        {
            skipButton.interactable = false;
        }

        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;

        _playbackCoroutine = StartCoroutine(PrepareAndPlayRoutine());
    }

    private IEnumerator PrepareAndPlayRoutine()
    {
        RoomTransitionManager rtm = RoomTransitionManager.Instance;
        if (rtm != null)
        {
            // Phủ đen đặc hoàn toàn trên TransitionCanvas (sortingOrder cao nhất) trước khi bật lớp video
            if (!rtm.IsScreenBlack)
            {
                yield return rtm.FadeToBlackRoutine(fadeInDuration);
            }
            else
            {
                rtm.SetScreenBlackImmediate(true);
            }

            SetGameObjectActiveSafe(panelRoot, true);
            SetCanvasGroupState(panelCanvasGroup, alpha: 1f, interactable: true, blocksRaycasts: true);
        }
        else
        {
            SetGameObjectActiveSafe(panelRoot, true);
            SetCanvasGroupState(panelCanvasGroup, alpha: 0f, interactable: true, blocksRaycasts: true);
            yield return FadeCanvasGroupRoutine(panelCanvasGroup, 0f, 1f, fadeInDuration);
        }

        // Bắt đầu nạp trước video và chờ prepareCompleted (kèm giới hạn timeout chống treo)
        videoPlayer.Prepare();
        float waitElapsed = 0f;
        float timeout = Mathf.Max(2f, prepareTimeoutSeconds);

        while (!_isPrepared && !_isFinishing)
        {
            waitElapsed += Time.unscaledDeltaTime;
            if (waitElapsed >= timeout)
            {
                Debug.LogWarning("[CutsceneVideoManager] Quá thời gian chuẩn bị video (Prepare timeout) — tự động kết thúc chống softlock.");
                FinishCutscene();
                yield break;
            }

            yield return null;
        }

        if (_isFinishing)
        {
            yield break;
        }

        // Đồng bộ lại tỷ lệ khung hình thực tế của video (mặc định 16:9 nếu chưa đọc được)
        if (aspectRatioFitter != null && videoPlayer.width > 0 && videoPlayer.height > 0)
        {
            aspectRatioFitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            aspectRatioFitter.aspectRatio = (float)videoPlayer.width / videoPlayer.height;
        }

        SyncVideoAudioVolume();
        videoPlayer.Play();

        if (rtm != null)
        {
            // Hạ lớp phủ đen trên cùng để lộ khung hình video đang phát mượt mà
            yield return rtm.FadeFromBlackRoutine(fadeInDuration);
        }

        // Chờ skipShowDelay (1.5s) rồi hiện mượt nút 'Bỏ qua >>'
        StopCoroutineSafe(ref _skipRevealCoroutine);
        _skipRevealCoroutine = StartCoroutine(RevealSkipButtonAfterDelayRoutine());
        _playbackCoroutine = null;
    }

    private IEnumerator RevealSkipButtonAfterDelayRoutine()
    {
        float delay = Mathf.Max(0f, skipShowDelay);
        float elapsed = 0f;
        while (elapsed < delay)
        {
            if (_isFinishing || !IsPlaying)
            {
                _skipRevealCoroutine = null;
                yield break;
            }

            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }

        if (_isFinishing || !IsPlaying)
        {
            _skipRevealCoroutine = null;
            yield break;
        }

        _isSkipUnlocked = true;
        if (skipButton != null)
        {
            skipButton.interactable = true;
        }

        if (skipCanvasGroup != null)
        {
            skipCanvasGroup.interactable = true;
            skipCanvasGroup.blocksRaycasts = true;
            yield return FadeCanvasGroupRoutine(skipCanvasGroup, skipCanvasGroup.alpha, 1f, skipFadeInDuration);
        }

        _skipRevealCoroutine = null;
    }

    /// <summary>
    /// Điểm dọn dẹp duy nhất dùng chung cho cả 3 trường hợp: video phát hết (loopPointReached),
    /// người chơi bấm Skip, hoặc xảy ra lỗi đọc file (errorReceived / timeout).
    /// </summary>
    private void FinishCutscene()
    {
        if (_isFinishing)
        {
            return;
        }

        _isFinishing = true;
        _isSkipUnlocked = false;

        StopCoroutineSafe(ref _playbackCoroutine);
        StopCoroutineSafe(ref _skipRevealCoroutine);
        UnsubscribeVideoEvents();

        if (skipButton != null)
        {
            skipButton.interactable = false;
        }

        SetCanvasGroupState(skipCanvasGroup, alpha: 0f, interactable: false, blocksRaycasts: false);
        if (EventSystem.current != null)
        {
            EventSystem.current.SetSelectedGameObject(null);
        }

        if (isActiveAndEnabled)
        {
            _finishCoroutine = StartCoroutine(FadeOutAndCleanupRoutine());
        }
        else
        {
            CompleteCleanupAndInvokeCallbackImmediate();
        }
    }

    private IEnumerator FadeOutAndCleanupRoutine()
    {
        float duration = Mathf.Max(0f, fadeOutDuration);
        float startAudioVol = videoAudioSource != null ? videoAudioSource.volume : 0f;
        RoomTransitionManager rtm = RoomTransitionManager.Instance;

        if (rtm != null)
        {
            // Bước 1-2: Phủ đen đặc TransitionCanvas lên Alpha == 1f đồng thời hạ âm lượng video (tuyệt đối không lộ phòng cũ)
            Coroutine audioFade = null;
            if (videoAudioSource != null && startAudioVol > 0f && duration > 0f)
            {
                audioFade = StartCoroutine(FadeVideoAudioVolumeRoutine(startAudioVol, 0f, duration));
            }

            yield return rtm.FadeToBlackRoutine(duration);

            if (audioFade != null)
            {
                StopCoroutine(audioFade);
            }

            if (videoAudioSource != null)
            {
                videoAudioSource.volume = 0f;
            }

            // Bước 3: CHỈ KHI màn hình đã đen đặc (Alpha == 1f) mới dừng và tắt hoàn toàn lớp video cắt cảnh
            bool keepBlack = _keepBlackOnFinish;
            _finishCoroutine = null;
            CleanupVideoLayerOnly(resumeGameState: !keepBlack);

            Action callback = _onCompleteCallback;
            _onCompleteCallback = null;
            callback?.Invoke();

            // Bước 4-5: Nếu không nối sang StoryCard / Scene mới thì mới FadeFromBlack (1 -> 0) và hiện lại HUD
            if (!keepBlack)
            {
                yield return rtm.FadeFromBlackRoutine(duration);
            }

            OnPlaybackStateChanged?.Invoke(false);
            yield break;
        }

        // Fallback khi Scene test không có RoomTransitionManager
        float startAlpha = panelCanvasGroup != null ? panelCanvasGroup.alpha : 1f;
        if (duration > 0f && startAlpha > 0.001f)
        {
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                if (panelCanvasGroup != null)
                {
                    panelCanvasGroup.alpha = Mathf.Lerp(startAlpha, 0f, t);
                }

                if (videoAudioSource != null && startAudioVol > 0f)
                {
                    videoAudioSource.volume = Mathf.Lerp(startAudioVol, 0f, t);
                }

                yield return null;
            }
        }

        _finishCoroutine = null;
        CompleteCleanupAndInvokeCallbackImmediate();
    }

    private IEnumerator FadeVideoAudioVolumeRoutine(float fromVol, float toVol, float duration)
    {
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            if (videoAudioSource != null)
            {
                videoAudioSource.volume = Mathf.Lerp(fromVol, toVol, Mathf.Clamp01(elapsed / duration));
            }

            yield return null;
        }

        if (videoAudioSource != null)
        {
            videoAudioSource.volume = toVol;
        }
    }

    private void CleanupVideoLayerOnly(bool resumeGameState)
    {
        if (videoPlayer != null)
        {
            videoPlayer.Stop();
            videoPlayer.targetTexture = null;
            videoPlayer.clip = null;
            videoPlayer.url = string.Empty;
        }

        if (videoAudioSource != null)
        {
            videoAudioSource.Stop();
        }

        ReleaseRenderTextureSafe();
        ResetVisualStateImmediate();

        IsPlaying = false;
        _isFinishing = false;
        _keepBlackOnFinish = false;
        LastClosedFrame = Time.frameCount;

        if (_didPauseBackgroundAudio)
        {
            _didPauseBackgroundAudio = false;
            if (AudioManager.Instance != null)
            {
                AudioManager.Instance.ResumeBackgroundAudio();
            }
        }

        if (resumeGameState)
        {
            if (_hasCapturedPreviousGameState)
            {
                _hasCapturedPreviousGameState = false;
                if (GameStateManager.Instance != null)
                {
                    bool dialogueActive = DialogueManager.Instance != null && DialogueManager.Instance.IsDialogueActive;
                    GameStateManager.Instance.ChangeState(dialogueActive ? GameState.Cutscene : _previousGameState);
                }
            }
        }
        else
        {
            // Giữ nguyên trạng thái khóa GameState.Cutscene cho StoryCard / Scene kế tiếp
            _hasCapturedPreviousGameState = false;
        }
    }

    private void CompleteCleanupAndInvokeCallbackImmediate()
    {
        bool keepBlack = _keepBlackOnFinish;
        CleanupVideoLayerOnly(resumeGameState: !keepBlack);

        Action callback = _onCompleteCallback;
        _onCompleteCallback = null;
        callback?.Invoke();
        OnPlaybackStateChanged?.Invoke(false);
    }

    // ================= SỰ KIỆN VIDEOPLAYER =================

    private void HandleVideoPrepared(VideoPlayer source)
    {
        _isPrepared = true;
    }

    private void HandleVideoLoopPointReached(VideoPlayer source)
    {
        FinishCutscene();
    }

    private void HandleVideoErrorReceived(VideoPlayer source, string message)
    {
        Debug.LogWarning($"[CutsceneVideoManager] Lỗi phát video ({message}) — tự động thoát cutscene chống softlock.");
        FinishCutscene();
    }

    // ================= QUẢN LÝ RENDERTEXTURE, ÂM THANH & KHÓA INPUT =================

    private void AllocateCleanRenderTexture(int width, int height)
    {
        ReleaseRenderTextureSafe();

        _renderTexture = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32)
        {
            name = "RT_CutsceneVideo",
            useMipMap = false,
            autoGenerateMips = false
        };
        _renderTexture.Create();

        // Xóa sạch bộ đệm VRAM về màu đen để frame đầu không bị nháy rác đồ họa
        RenderTexture prevActive = RenderTexture.active;
        RenderTexture.active = _renderTexture;
        GL.Clear(true, true, Color.black);
        RenderTexture.active = prevActive;

        if (videoDisplay != null)
        {
            videoDisplay.texture = _renderTexture;
            videoDisplay.color = Color.white;
        }

        if (aspectRatioFitter != null)
        {
            aspectRatioFitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            aspectRatioFitter.aspectRatio = (float)width / height;
        }
    }

    private void ReleaseRenderTextureSafe()
    {
        if (videoPlayer != null)
        {
            videoPlayer.targetTexture = null;
        }

        if (videoDisplay != null)
        {
            videoDisplay.texture = null;
        }

        if (_renderTexture != null)
        {
            _renderTexture.Release();
            Destroy(_renderTexture);
            _renderTexture = null;
        }
    }

    private void ConfigureVideoPlayerForPlayback(bool useUrl, string videoUrl, VideoClip clip)
    {
        videoPlayer.playOnAwake = false;
        videoPlayer.isLooping = false;
        videoPlayer.renderMode = VideoRenderMode.RenderTexture;
        videoPlayer.targetTexture = _renderTexture;
        videoPlayer.aspectRatio = VideoAspectRatio.FitInside;
        videoPlayer.skipOnDrop = true;

        if (videoAudioSource != null)
        {
            videoAudioSource.playOnAwake = false;
            videoAudioSource.loop = false;
            videoAudioSource.spatialBlend = 0f;
            videoPlayer.audioOutputMode = VideoAudioOutputMode.AudioSource;
            videoPlayer.EnableAudioTrack(0, true);
            videoPlayer.SetTargetAudioSource(0, videoAudioSource);
        }
        else
        {
            videoPlayer.audioOutputMode = VideoAudioOutputMode.Direct;
        }

        if (useUrl)
        {
            videoPlayer.source = VideoSource.Url;
            videoPlayer.clip = null;
            videoPlayer.url = videoUrl;
        }
        else
        {
            videoPlayer.source = VideoSource.VideoClip;
            videoPlayer.url = string.Empty;
            videoPlayer.clip = clip;
        }
    }

    private void LockGameplayAndPauseAudio()
    {
        if (GameStateManager.Instance != null)
        {
            if (!_hasCapturedPreviousGameState)
            {
                _previousGameState = GameStateManager.Instance.CurrentState;
                _hasCapturedPreviousGameState = true;
            }

            GameStateManager.Instance.ChangeState(GameState.Cutscene);
        }

        if (AudioManager.Instance != null && !_didPauseBackgroundAudio)
        {
            AudioManager.Instance.PauseBackgroundAudio();
            _didPauseBackgroundAudio = true;
        }
    }

    private void UnlockGameplayAndResumeAudio()
    {
        if (_didPauseBackgroundAudio)
        {
            _didPauseBackgroundAudio = false;
            if (AudioManager.Instance != null)
            {
                AudioManager.Instance.ResumeBackgroundAudio();
            }
        }

        if (_hasCapturedPreviousGameState)
        {
            _hasCapturedPreviousGameState = false;
            if (GameStateManager.Instance != null)
            {
                bool dialogueActive = DialogueManager.Instance != null && DialogueManager.Instance.IsDialogueActive;
                GameStateManager.Instance.ChangeState(dialogueActive ? GameState.Cutscene : _previousGameState);
            }
        }
    }

    private void SyncVideoAudioVolume()
    {
        if (videoAudioSource == null)
        {
            return;
        }

        if (AudioManager.Instance != null)
        {
            bool muted = AudioManager.Instance.IsMuted;
            videoAudioSource.mute = muted;
            videoAudioSource.volume = muted ? 0f : Mathf.Clamp01(AudioManager.Instance.MasterVolume * AudioManager.Instance.BgmVolume);
            return;
        }

        bool prefMuted = PlayerPrefs.GetInt("VN_Audio_Muted", 0) != 0;
        float prefMaster = Mathf.Clamp01(PlayerPrefs.GetFloat("VN_Audio_Master", 1f));
        float prefBgm = Mathf.Clamp01(PlayerPrefs.GetFloat("VN_Audio_BGM", 1f));
        videoAudioSource.mute = prefMuted;
        videoAudioSource.volume = prefMuted ? 0f : Mathf.Clamp01(prefMaster * prefBgm);
    }

    // ================= TIỆN ÍCH NỘI BỘ =================

    private void CacheAndConfigureComponents()
    {
        if (panelCanvasGroup == null && panelRoot != null)
        {
            panelCanvasGroup = panelRoot.GetComponent<CanvasGroup>();
        }

        if (aspectRatioFitter == null && videoDisplay != null)
        {
            aspectRatioFitter = videoDisplay.GetComponent<AspectRatioFitter>();
        }

        if (skipCanvasGroup == null && skipButton != null)
        {
            skipCanvasGroup = skipButton.GetComponent<CanvasGroup>();
        }

        if (videoPlayer == null)
        {
            videoPlayer = GetComponent<VideoPlayer>();
        }

        if (videoAudioSource == null)
        {
            videoAudioSource = GetComponent<AudioSource>();
        }
    }

    private void RegisterListeners()
    {
        if (!_skipListenerRegistered && skipButton != null)
        {
            skipButton.onClick.AddListener(SkipCutscene);
            _skipListenerRegistered = true;
        }

        if (!_audioSettingsSubscribed && AudioManager.Instance != null)
        {
            AudioManager.Instance.OnSettingsChanged += SyncVideoAudioVolume;
            _audioSettingsSubscribed = true;
        }
    }

    private void UnregisterListeners()
    {
        if (_skipListenerRegistered && skipButton != null)
        {
            skipButton.onClick.RemoveListener(SkipCutscene);
            _skipListenerRegistered = false;
        }

        if (_audioSettingsSubscribed && AudioManager.Instance != null)
        {
            AudioManager.Instance.OnSettingsChanged -= SyncVideoAudioVolume;
            _audioSettingsSubscribed = false;
        }
    }

    private void SubscribeVideoEvents()
    {
        if (_videoEventsSubscribed || videoPlayer == null)
        {
            return;
        }

        videoPlayer.prepareCompleted += HandleVideoPrepared;
        videoPlayer.loopPointReached += HandleVideoLoopPointReached;
        videoPlayer.errorReceived += HandleVideoErrorReceived;
        _videoEventsSubscribed = true;
    }

    private void UnsubscribeVideoEvents()
    {
        if (!_videoEventsSubscribed || videoPlayer == null)
        {
            return;
        }

        videoPlayer.prepareCompleted -= HandleVideoPrepared;
        videoPlayer.loopPointReached -= HandleVideoLoopPointReached;
        videoPlayer.errorReceived -= HandleVideoErrorReceived;
        _videoEventsSubscribed = false;
    }

    private void ResetVisualStateImmediate()
    {
        SetCanvasGroupState(panelCanvasGroup, alpha: 0f, interactable: false, blocksRaycasts: false);
        SetCanvasGroupState(skipCanvasGroup, alpha: 0f, interactable: false, blocksRaycasts: false);
        if (skipButton != null)
        {
            skipButton.interactable = false;
        }

        SetGameObjectActiveSafe(panelRoot, false);
    }

    private static string BuildPlatformVideoUrl(string fullPath)
    {
#if UNITY_ANDROID || UNITY_WEBGL
        return fullPath;
#else
        return new Uri(fullPath).AbsoluteUri;
#endif
    }

    private static IEnumerator FadeCanvasGroupRoutine(CanvasGroup group, float fromAlpha, float toAlpha, float duration)
    {
        if (group == null)
        {
            yield break;
        }

        if (duration <= 0f)
        {
            group.alpha = toAlpha;
            yield break;
        }

        group.alpha = fromAlpha;
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            group.alpha = Mathf.Lerp(fromAlpha, toAlpha, Mathf.Clamp01(elapsed / duration));
            yield return null;
        }

        group.alpha = toAlpha;
    }

    private static void SetCanvasGroupState(CanvasGroup group, float alpha, bool interactable, bool blocksRaycasts)
    {
        if (group == null)
        {
            return;
        }

        group.alpha = alpha;
        group.interactable = interactable;
        group.blocksRaycasts = blocksRaycasts;
    }

    private static void SetGameObjectActiveSafe(GameObject target, bool active)
    {
        if (target != null && target.activeSelf != active)
        {
            target.SetActive(active);
        }
    }

    private void StopAllManagedCoroutines()
    {
        StopCoroutineSafe(ref _playbackCoroutine);
        StopCoroutineSafe(ref _skipRevealCoroutine);
        StopCoroutineSafe(ref _finishCoroutine);
    }

    private void StopCoroutineSafe(ref Coroutine routine)
    {
        if (routine != null)
        {
            StopCoroutine(routine);
            routine = null;
        }
    }
}
