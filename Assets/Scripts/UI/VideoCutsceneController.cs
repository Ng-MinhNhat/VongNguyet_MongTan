using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Điều khiển phát Video Cutscene toàn màn hình (dùng chung cho mọi Chapter) theo chuẩn uGUI + TextMeshPro.
/// Hỗ trợ chế độ Fallback tự chạy khi chưa có file .mp4, khóa chống bấm bỏ qua nhầm trong 0.6s đầu,
/// tự xử lý errorReceived chống treo game (softlock) trên Android/PC và giải phóng RenderTexture chống rò rỉ VRAM.
/// </summary>
public class VideoCutsceneController : MonoBehaviour
{
    private const int RenderTextureWidth = 1920;
    private const int RenderTextureHeight = 1080;

    // Singleton gọn nhẹ theo vòng đời Scene hiện tại (KHÔNG dùng DontDestroyOnLoad)
    public static VideoCutsceneController Instance { get; private set; }

    /// <summary>True khi đang phát video cắt cảnh hoặc chế độ Fallback.</summary>
    public bool IsPlaying { get; private set; }

    /// <summary>Frame cuối cùng cutscene kết thúc/bỏ qua — dùng để PauseMenuController chống mở nhầm khi bấm Escape.</summary>
    public int LastClosedFrame { get; private set; } = -1;

    [Header("Thành phần hiển thị uGUI & VideoPlayer")]
    [Tooltip("Panel gốc chứa toàn bộ giao diện video cutscene (ẩn mặc định khi khởi động).")]
    [SerializeField] private GameObject panelRoot;

    [Tooltip("RawImage hiển thị khung hình từ RenderTexture của VideoPlayer (có gắn AspectRatioFitter FitInParent).")]
    [SerializeField] private RawImage videoDisplay;

    [Tooltip("Component VideoPlayer phát clip sang RenderTexture và xuất âm thanh qua AudioSource.")]
    [SerializeField] private VideoPlayer videoPlayer;

    [Tooltip("AudioSource phát âm thanh của video, tự đồng bộ âm lượng theo Master/BGM của AudioManager.")]
    [SerializeField] private AudioSource videoAudioSource;

    [Header("Màn hình Fallback (khi chưa gắn file .mp4)")]
    [Tooltip("Overlay hiển thị chữ tạm khi VideoClip đang để trống (null).")]
    [SerializeField] private GameObject fallbackOverlay;

    [Tooltip("Tiêu đề lớn hiển thị ở chế độ Fallback.")]
    [SerializeField] private TMP_Text fallbackTitleText;

    [Tooltip("Phụ đề mô tả và gợi ý tự chuyển ở chế độ Fallback.")]
    [SerializeField] private TMP_Text fallbackSubtitleText;

    [Header("Điều khiển Bỏ qua & Thời lượng Fallback")]
    [Tooltip("Nút 'BỎ QUA >>' ở góc dưới phải màn hình.")]
    [SerializeField] private Button skipButton;

    [Tooltip("Thời gian (giây thực tế unscaled) khóa bấm Bỏ qua lúc mới vào cutscene để tránh bấm nhầm sau hội thoại trước.")]
    [SerializeField] private float skipUnlockDelay = 0.6f;

    [Tooltip("Thời gian tự động kết thúc ở chế độ Fallback khi chưa có VideoClip.")]
    [SerializeField] private float fallbackDuration = 3.0f;

    private RenderTexture _renderTexture;
    private Action _onCompleted;
    private Coroutine _fallbackCoroutine;
    private float _elapsedUnscaled;
    private string _pausedBgmId = string.Empty;
    private bool _videoEventsSubscribed;
    private bool _skipListenerRegistered;
    private bool _audioSettingsSubscribed;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("[VideoCutsceneController] Phát hiện bản sao trùng lặp trong Scene, tự động hủy bản thừa.");
            Destroy(gameObject);
            return;
        }

        Instance = this;

        ConfigureVideoAndAudioComponents();

        if (skipButton != null)
        {
            skipButton.onClick.AddListener(SkipCutscene);
            _skipListenerRegistered = true;
        }

        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.OnSettingsChanged += SyncVideoAudioVolume;
            _audioSettingsSubscribed = true;
        }

        IsPlaying = false;
        SetGameObjectActiveSafe(fallbackOverlay, false);
        SetGameObjectActiveSafe(panelRoot, false);
    }

    private void OnDestroy()
    {
        StopFallbackCoroutine();
        UnsubscribeVideoPlayerEvents();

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

        if (videoPlayer != null)
        {
            videoPlayer.Stop();
            videoPlayer.targetTexture = null;
        }

        if (videoDisplay != null)
        {
            videoDisplay.texture = null;
        }

        // Giải phóng RenderTexture tường minh (Release + Destroy) để chống rò rỉ VRAM trên Mobile (Android)
        if (_renderTexture != null)
        {
            _renderTexture.Release();
            Destroy(_renderTexture);
            _renderTexture = null;
        }

        _onCompleted = null;

        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void Update()
    {
        if (!IsPlaying)
        {
            return;
        }

        _elapsedUnscaled += Time.unscaledDeltaTime;

        // Khóa bấm bỏ qua trong 0.6f giây đầu (skipUnlockDelay) để người chơi vừa kết thúc hội thoại không bấm nhầm skip ngay lập tức
        bool canSkip = _elapsedUnscaled >= Mathf.Max(0f, skipUnlockDelay);
        if (skipButton != null && skipButton.interactable != canSkip)
        {
            skipButton.interactable = canSkip;
        }

        if (canSkip && WasSkipKeyPressed())
        {
            SkipCutscene();
        }
    }

    // ================= API CÔNG KHAI =================

    /// <summary>
    /// Phát VideoClip toàn màn hình; nếu clip == null sẽ tự động chạy chế độ Fallback đếm unscaledDeltaTime không sinh GC.
    /// </summary>
    public void PlayCutscene(VideoClip clip, string fallbackTitle, string fallbackSubtitle, Action onCompleted)
    {
        // Dọn sạch phiên chạy trước (nếu có) mà không gọi callback cũ
        if (IsPlaying)
        {
            StopFallbackCoroutine();
            UnsubscribeVideoPlayerEvents();
            if (videoPlayer != null) videoPlayer.Stop();
            if (videoAudioSource != null) videoAudioSource.Stop();
        }

        _onCompleted = onCompleted;
        IsPlaying = true;
        _elapsedUnscaled = 0f;

        if (skipButton != null)
        {
            skipButton.interactable = skipUnlockDelay <= 0f;
        }

        SetGameObjectActiveSafe(panelRoot, true);

        // Tạm dừng BGM hiện tại (lưu lại tên track để khôi phục sau khi kết thúc cutscene mà không làm mất track)
        SuspendCurrentBgm();
        SyncVideoAudioVolume();

        if (clip != null && videoPlayer != null && videoDisplay != null)
        {
            StartRealVideoPlayback(clip);
        }
        else
        {
            StartFallbackPlayback(fallbackTitle, fallbackSubtitle);
        }
    }

    /// <summary>Bỏ qua cutscene hiện tại (chỉ có hiệu lực sau khi vượt qua skipUnlockDelay).</summary>
    public void SkipCutscene()
    {
        if (!IsPlaying || _elapsedUnscaled < Mathf.Max(0f, skipUnlockDelay))
        {
            return;
        }

        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.PlaySfx("SFX_UI_Click");
        }

        CompleteCutscene();
    }

    // ================= PHÁT VIDEO THẬT & CHẾ ĐỘ FALLBACK =================

    private void StartRealVideoPlayback(VideoClip clip)
    {
        EnsureRenderTexture();

        videoPlayer.renderMode = VideoRenderMode.RenderTexture;
        videoPlayer.targetTexture = _renderTexture;
        videoDisplay.texture = _renderTexture;

        if (videoAudioSource != null)
        {
            videoPlayer.audioOutputMode = VideoAudioOutputMode.AudioSource;
            videoPlayer.EnableAudioTrack(0, true);
            videoPlayer.SetTargetAudioSource(0, videoAudioSource);
        }

        SetGameObjectActiveSafe(fallbackOverlay, false);
        SetGameObjectActiveSafe(videoDisplay.gameObject, true);

        videoPlayer.clip = clip;
        SubscribeVideoPlayerEvents();
        videoPlayer.Prepare();
    }

    private void StartFallbackPlayback(string title, string subtitle)
    {
        if (videoDisplay != null)
        {
            SetGameObjectActiveSafe(videoDisplay.gameObject, false);
        }

        SetGameObjectActiveSafe(fallbackOverlay, true);

        if (fallbackTitleText != null)
        {
            fallbackTitleText.text = string.IsNullOrEmpty(title) ? string.Empty : title;
        }

        if (fallbackSubtitleText != null)
        {
            int seconds = Mathf.Max(1, Mathf.RoundToInt(fallbackDuration));
            string hint = $"(Chưa gắn file video — tự chuyển sau {seconds} giây hoặc bấm BỎ QUA)";
            fallbackSubtitleText.text = string.IsNullOrEmpty(subtitle)
                ? hint
                : $"{subtitle}\n\n<size=78%>{hint}</size>";
        }

        StopFallbackCoroutine();
        _fallbackCoroutine = StartCoroutine(FallbackCountdownRoutine());
    }

    private IEnumerator FallbackCountdownRoutine()
    {
        // Tối ưu GC: dùng bộ đếm Time.unscaledDeltaTime thay vì cấp phát new WaitForSeconds()
        float duration = Mathf.Max(0.1f, fallbackDuration);
        float elapsed = 0f;

        try
        {
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }
        }
        finally
        {
            _fallbackCoroutine = null;
        }

        CompleteCutscene();
    }

    private void CompleteCutscene()
    {
        if (!IsPlaying)
        {
            return;
        }

        StopFallbackCoroutine();
        UnsubscribeVideoPlayerEvents();

        if (videoPlayer != null)
        {
            videoPlayer.Stop();
            videoPlayer.clip = null;
        }

        if (videoAudioSource != null)
        {
            videoAudioSource.Stop();
        }

        IsPlaying = false;
        LastClosedFrame = Time.frameCount;

        SetGameObjectActiveSafe(fallbackOverlay, false);
        SetGameObjectActiveSafe(panelRoot, false);

        RestoreSuspendedBgm();

        // Xóa tham chiếu _onCompleted TRƯỚC khi Invoke để chống gọi đệ quy hoặc Memory Leak
        Action callback = _onCompleted;
        _onCompleted = null;
        callback?.Invoke();
    }

    // ================= SỰ KIỆN VIDEOPLAYER & CHỐNG SOFTLOCK CODEC =================

    private void HandleVideoPrepared(VideoPlayer source)
    {
        if (!IsPlaying || source == null)
        {
            return;
        }

        SyncVideoAudioVolume();
        source.Play();
    }

    private void HandleVideoLoopPointReached(VideoPlayer source)
    {
        CompleteCutscene();
    }

    private void HandleVideoError(VideoPlayer source, string message)
    {
        // Chống treo game (Softlock) trên Android/PC nếu codec video không tương thích hoặc tệp hỏng:
        // lập tức ghi cảnh báo và kết thúc cutscene để mạch truyện tiếp tục trôi bình thường
        Debug.LogWarning($"[VideoCutsceneController] Lỗi phát VideoPlayer ({message}). Tự động kết thúc cutscene để chống treo game.");
        CompleteCutscene();
    }

    // ================= ÂM THANH, RENDERTEXTURE & TIỆN ÍCH =================

    private void ConfigureVideoAndAudioComponents()
    {
        if (videoAudioSource != null)
        {
            videoAudioSource.playOnAwake = false;
            videoAudioSource.loop = false;
            videoAudioSource.spatialBlend = 0f;
        }

        if (videoPlayer != null)
        {
            videoPlayer.playOnAwake = false;
            videoPlayer.isLooping = false;
            videoPlayer.renderMode = VideoRenderMode.RenderTexture;
            videoPlayer.audioOutputMode = VideoAudioOutputMode.AudioSource;

            if (videoAudioSource != null)
            {
                videoPlayer.EnableAudioTrack(0, true);
                videoPlayer.SetTargetAudioSource(0, videoAudioSource);
            }
        }
    }

    private void EnsureRenderTexture()
    {
        if (_renderTexture == null)
        {
            _renderTexture = new RenderTexture(RenderTextureWidth, RenderTextureHeight, 0, RenderTextureFormat.ARGB32)
            {
                name = "VN_VideoCutscene_RT"
            };
            _renderTexture.Create();
        }
    }

    private void SuspendCurrentBgm()
    {
        if (AudioManager.Instance != null && !string.IsNullOrEmpty(AudioManager.Instance.CurrentBgmId))
        {
            _pausedBgmId = AudioManager.Instance.CurrentBgmId;
            AudioManager.Instance.StopBgm(0.2f);
        }
        else
        {
            _pausedBgmId = string.Empty;
        }
    }

    private void RestoreSuspendedBgm()
    {
        string trackToRestore = _pausedBgmId;
        _pausedBgmId = string.Empty;

        if (!string.IsNullOrEmpty(trackToRestore)
            && AudioManager.Instance != null
            && string.IsNullOrEmpty(AudioManager.Instance.CurrentBgmId))
        {
            AudioManager.Instance.PlayBgm(trackToRestore, 0.35f);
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
        }
        else
        {
            videoAudioSource.mute = false;
            videoAudioSource.volume = 1f;
        }
    }

    private void SubscribeVideoPlayerEvents()
    {
        if (videoPlayer == null) return;

        UnsubscribeVideoPlayerEvents();
        videoPlayer.prepareCompleted += HandleVideoPrepared;
        videoPlayer.loopPointReached += HandleVideoLoopPointReached;
        videoPlayer.errorReceived += HandleVideoError;
        _videoEventsSubscribed = true;
    }

    private void UnsubscribeVideoPlayerEvents()
    {
        if (!_videoEventsSubscribed || videoPlayer == null)
        {
            _videoEventsSubscribed = false;
            return;
        }

        videoPlayer.prepareCompleted -= HandleVideoPrepared;
        videoPlayer.loopPointReached -= HandleVideoLoopPointReached;
        videoPlayer.errorReceived -= HandleVideoError;
        _videoEventsSubscribed = false;
    }

    private void StopFallbackCoroutine()
    {
        if (_fallbackCoroutine != null)
        {
            StopCoroutine(_fallbackCoroutine);
            _fallbackCoroutine = null;
        }
    }

    private static bool WasSkipKeyPressed()
    {
#if ENABLE_INPUT_SYSTEM
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && (keyboard.escapeKey.wasPressedThisFrame || keyboard.spaceKey.wasPressedThisFrame))
        {
            return true;
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.Space))
        {
            return true;
        }
#endif
        return false;
    }

    private static void SetGameObjectActiveSafe(GameObject target, bool active)
    {
        if (target != null && target.activeSelf != active)
        {
            target.SetActive(active);
        }
    }
}
