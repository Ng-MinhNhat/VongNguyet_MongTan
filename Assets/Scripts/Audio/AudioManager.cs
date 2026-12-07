using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Quản lý toàn bộ hệ thống âm thanh bền vững xuyên Scene (DontDestroyOnLoad):
/// - Nạp nhiều AudioLibrary theo từng Chapter (ưu tiên clip thật, tự fallback về audioLibrary tạm/placeholder để không bị câm tiếng).
/// - Kênh BGM (2 AudioSource) và Ambience (2 AudioSource) hỗ trợ Crossfade mượt bằng Time.unscaledDeltaTime (hoạt động cả khi Pause).
/// - Kênh SFX dùng Pool cố định 6 AudioSource (Zero-GC, không AddComponent lúc chơi), hỗ trợ pitchJitter và cooldown 0.04s chống nổ loa.
/// - Giữ nguyên 100% các API public cũ (PlayBgm, StopBgm, PlaySfx, SetMasterVolume, SetBgmVolume, SetSfxVolume, SetMuted, SaveSettings).
/// </summary>
public class AudioManager : MonoBehaviour
{
    private const string PrefKeyMaster = "VN_Audio_Master";
    private const string PrefKeyBgm = "VN_Audio_BGM";
    private const string PrefKeySfx = "VN_Audio_SFX";
    private const string PrefKeyMuted = "VN_Audio_Muted";
    private const int SfxPoolSize = 6;

    public static AudioManager Instance { get; private set; }

    /// <summary>Âm lượng tổng (0..1).</summary>
    public float MasterVolume { get; private set; } = 1f;

    /// <summary>Âm lượng nhạc nền & môi trường (0..1).</summary>
    public float BgmVolume { get; private set; } = 1f;

    /// <summary>Âm lượng hiệu ứng (0..1).</summary>
    public float SfxVolume { get; private set; } = 1f;

    /// <summary>Trạng thái tắt tiếng toàn bộ âm thanh.</summary>
    public bool IsMuted { get; private set; }

    /// <summary>Mã nhạc nền hiện đang phát (rỗng nếu không phát bản nào).</summary>
    public string CurrentBgmId { get; private set; } = string.Empty;

    /// <summary>Mã âm thanh môi trường (Ambience) hiện đang phát (rỗng nếu không phát).</summary>
    public string CurrentAmbienceId { get; private set; } = string.Empty;

    /// <summary>Sự kiện phát mỗi khi âm lượng hoặc trạng thái Mute thay đổi để SettingsUIController đồng bộ.</summary>
    public event Action OnSettingsChanged;

    [Header("Thư viện âm thanh (Đa Chapter + Fallback)")]
    [Tooltip("Danh sách AudioLibrary theo từng Chapter (ưu tiên tìm clip thật tại đây trước theo thứ tự từ trên xuống).")]
    [SerializeField] private List<AudioLibrary> audioLibraries = new List<AudioLibrary>();

    [Tooltip("Thư viện dự phòng/Placeholder cũ (tự động fallback nếu danh sách audioLibraries chưa gán clip thật cho key).")]
    [SerializeField] private AudioLibrary audioLibrary;

    [Header("Các kênh phát AudioSource (Tự tạo nếu để trống)")]
    [Tooltip("Kênh nhạc nền A dùng luân phiên với kênh B để Crossfade BGM mượt.")]
    [SerializeField] private AudioSource bgmSourceA;

    [Tooltip("Kênh nhạc nền B dùng luân phiên với kênh A để Crossfade BGM mượt.")]
    [SerializeField] private AudioSource bgmSourceB;

    [Tooltip("Kênh Ambience A chạy song song với BGM để Crossfade tiếng mưa/gió/môi trường.")]
    [SerializeField] private AudioSource ambSourceA;

    [Tooltip("Kênh Ambience B chạy song song với BGM để Crossfade tiếng mưa/gió/môi trường.")]
    [SerializeField] private AudioSource ambSourceB;

    [Tooltip("Kênh Ambient mưa/gió độc lập (loop = true, playOnAwake = false), tự chỉnh cường độ giữa ngoài trời và trong nhà.")]
    [SerializeField] private AudioSource ambientSource;

    [Tooltip("Clip mưa gió môi trường mặc định (AMB_RainWind_Loop) được nạp sẵn qua Menu 40.")]
    [SerializeField] private AudioClip defaultAmbientClip;

    [Tooltip("Kênh SFX chuyên dụng cho UI (dùng PlayOneShot, giữ cố định pitch = 1.0 không bị méo tiếng nút bấm).")]
    [SerializeField] private AudioSource uiSfxSource;

    [Tooltip("Kênh SFX Gameplay gốc (được gộp làm slot đầu tiên trong Pool 6 AudioSource SFX).")]
    [SerializeField] private AudioSource sfxSource;

    [Header("Cấu hình Crossfade, Ambience & Chống spam SFX")]
    [Tooltip("Thời gian (giây thực tế unscaled) Crossfade mặc định khi đổi BGM.")]
    [SerializeField] private float defaultCrossfadeDuration = 0.8f;

    [Tooltip("Hệ số âm lượng cho kênh Ambience (mặc định 0.40 để tiếng môi trường làm nền dịu tai, không đè BGM và SFX).")]
    [SerializeField, Range(0f, 1.5f)] private float ambienceVolumeMultiplier = 0.40f;

    [Tooltip("Thời gian hồi tối thiểu (giây) giữa 2 lần phát cùng một key SFX để tránh nổ loa khi gọi trùng trong cùng frame.")]
    [SerializeField] private float sfxCooldownSeconds = 0.04f;

    [Tooltip("Hệ số khuếch đại riêng cho tiếng ghế đổ (SFX_Ending_ChairFall) ở cảnh Bad Ending — nhân trực tiếp vào PlayOneShot volumeScale cùng SFX Volume của Settings.")]
    [SerializeField, Range(0.1f, 2.5f)] private float chairKickSfxVolume = 1.6f;

    // 2 cặp AudioSource luân phiên cho Crossfade BGM & Ambience
    private AudioSource _activeBgmSource;
    private AudioSource _inactiveBgmSource;
    private float _activeBgmBaseVolume = 1f;
    private float _inactiveBgmBaseVolume = 1f;
    private float _activeBgmFadeFactor;
    private float _inactiveBgmFadeFactor;
    private Coroutine _bgmFadeCoroutine;

    private AudioSource _activeAmbSource;
    private AudioSource _inactiveAmbSource;
    private float _activeAmbBaseVolume = 1f;
    private float _inactiveAmbBaseVolume = 1f;
    private float _activeAmbFadeFactor;
    private float _inactiveAmbFadeFactor;
    private Coroutine _ambFadeCoroutine;

    // Hệ số tạm thời theo bối cảnh (VD: 1.0 ngoài trời, 0.35 trong nhà kín) — dùng chung cho mọi Chapter
    private float _ambienceSceneScale = 1f;
    private Coroutine _ambSceneScaleCoroutine;

    // Trạng thái kênh Ambient mưa/gió độc lập (0-GC, dùng Time.unscaledDeltaTime)
    private float _ambientBaseVolume = 1f;
    private float _ambientFadeFactor;
    private float _ambientIntensity = 1f;
    private Coroutine _ambientFadeCoroutine;
    private Coroutine _ambientIntensityCoroutine;

    // Pool cố định 6 AudioSource SFX (khởi tạo 1 lần ở Awake — 0 GC lúc chơi) + bảng cooldown theo từng key
    private readonly AudioSource[] _sfxPool = new AudioSource[SfxPoolSize];
    private int _sfxPoolIndex;
    private readonly Dictionary<string, float> _sfxLastPlayedTime = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);

    // Trạng thái tạm dừng âm thanh nền khi phát VideoCutsceneController
    private bool _isBackgroundAudioPaused;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;

        if (transform.parent != null)
        {
            transform.SetParent(null);
        }

        DontDestroyOnLoad(gameObject);

        EnsureAudioSourcesAndSfxPool();
        _activeBgmSource = bgmSourceA;
        _inactiveBgmSource = bgmSourceB;
        _activeAmbSource = ambSourceA;
        _inactiveAmbSource = ambSourceB;

        BuildAllLibraryLookups();
        LoadSettings();
    }

    private void OnDestroy()
    {
        StopBgmFadeCoroutine();
        StopAmbFadeCoroutine();
        StopAmbSceneScaleCoroutine();
        StopAmbientFadeCoroutine();
        StopAmbientIntensityCoroutine();

        if (Instance == this)
        {
            Instance = null;
        }

        OnSettingsChanged = null;
    }

    // ================= QUẢN LÝ ÂM LƯỢNG & LƯU TRỮ PLAYERPREFS =================

    public void SetMasterVolume(float value)
    {
        float clamped = Mathf.Clamp01(value);
        if (Mathf.Approximately(MasterVolume, clamped)) return;

        MasterVolume = clamped;
        ApplyLiveVolumes();
        OnSettingsChanged?.Invoke();
    }

    public void SetBgmVolume(float value)
    {
        float clamped = Mathf.Clamp01(value);
        if (Mathf.Approximately(BgmVolume, clamped)) return;

        BgmVolume = clamped;
        ApplyLiveVolumes();
        OnSettingsChanged?.Invoke();
    }

    public void SetSfxVolume(float value)
    {
        float clamped = Mathf.Clamp01(value);
        if (Mathf.Approximately(SfxVolume, clamped)) return;

        SfxVolume = clamped;
        ApplyLiveVolumes();
        OnSettingsChanged?.Invoke();
    }

    public void SetMuted(bool muted)
    {
        if (IsMuted == muted) return;

        IsMuted = muted;
        ApplyLiveVolumes();
        OnSettingsChanged?.Invoke();
    }

    /// <summary>Ghi toàn bộ cấu hình âm lượng hiện tại xuống PlayerPrefs.</summary>
    public void SaveSettings()
    {
        PlayerPrefs.SetFloat(PrefKeyMaster, MasterVolume);
        PlayerPrefs.SetFloat(PrefKeyBgm, BgmVolume);
        PlayerPrefs.SetFloat(PrefKeySfx, SfxVolume);
        PlayerPrefs.SetInt(PrefKeyMuted, IsMuted ? 1 : 0);
        PlayerPrefs.Save();
    }

    private void LoadSettings()
    {
        MasterVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefKeyMaster, 1f));
        BgmVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefKeyBgm, 1f));
        SfxVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefKeySfx, 1f));
        IsMuted = PlayerPrefs.GetInt(PrefKeyMuted, 0) != 0;

        ApplyLiveVolumes();
    }

    private float GetEffectiveBgmVolume()
    {
        return IsMuted ? 0f : MasterVolume * BgmVolume;
    }

    private float GetEffectiveAmbienceVolume()
    {
        // Nhân thêm _ambienceSceneScale (ngoài trời 1.0 / trong nhà 0.35) cùng ambienceVolumeMultiplier (0.40)
        return IsMuted ? 0f : MasterVolume * BgmVolume * ambienceVolumeMultiplier * _ambienceSceneScale;
    }

    private float GetEffectiveSfxVolume()
    {
        return IsMuted ? 0f : MasterVolume * SfxVolume;
    }

    private void ApplyLiveVolumes()
    {
        float effectiveBgm = GetEffectiveBgmVolume();
        if (_activeBgmSource != null)
        {
            _activeBgmSource.mute = IsMuted;
            _activeBgmSource.volume = _activeBgmBaseVolume * effectiveBgm * _activeBgmFadeFactor;
        }

        if (_inactiveBgmSource != null)
        {
            _inactiveBgmSource.mute = IsMuted;
            _inactiveBgmSource.volume = _inactiveBgmBaseVolume * effectiveBgm * _inactiveBgmFadeFactor;
        }

        float effectiveAmb = GetEffectiveAmbienceVolume();
        if (_activeAmbSource != null)
        {
            _activeAmbSource.mute = IsMuted;
            _activeAmbSource.volume = _activeAmbBaseVolume * effectiveAmb * _activeAmbFadeFactor;
        }

        if (_inactiveAmbSource != null)
        {
            _inactiveAmbSource.mute = IsMuted;
            _inactiveAmbSource.volume = _inactiveAmbBaseVolume * effectiveAmb * _inactiveAmbFadeFactor;
        }

        // Cập nhật tức thì kênh Ambient mưa/gió theo Master * BGM và trạng thái Mute từ Cài đặt
        if (ambientSource != null)
        {
            ambientSource.mute = IsMuted;
            ambientSource.volume = Mathf.Clamp01(_ambientBaseVolume * effectiveBgm * _ambientFadeFactor * _ambientIntensity);
        }

        if (uiSfxSource != null)
        {
            uiSfxSource.mute = IsMuted;
        }

        for (int i = 0; i < _sfxPool.Length; i++)
        {
            if (_sfxPool[i] != null)
            {
                _sfxPool[i].mute = IsMuted;
            }
        }
    }

    // ================= PHÁT NHẠC NỀN (BGM) VỚI CROSSFADE 2 AUDIOSOURCE =================

    /// <summary>Phát nhạc nền theo key (API mới chuẩn hóa viết hoa, mặc định fade 1.2s).</summary>
    public void PlayBGM(string key, float fadeDuration = 1.2f)
    {
        PlayBgm(key, fadeDuration);
    }

    /// <summary>
    /// Phát nhạc nền theo ID từ AudioLibrary kèm Crossfade mượt bằng 2 AudioSource + Time.unscaledDeltaTime.
    /// Nếu đang phát đúng key hiện tại thì bỏ qua, không khởi động lại từ đầu.
    /// </summary>
    public void PlayBgm(string bgmId, float fadeDuration = -1f)
    {
        if (string.IsNullOrWhiteSpace(bgmId)) return;

        string normalizedKey = bgmId.Trim();
        if (!TryResolveBgm(normalizedKey, out AudioEntry entry) || entry == null || entry.clip == null)
        {
            return;
        }

        EnsureAudioSourcesAndSfxPool();

        // Nếu đang phát đúng key hiện tại -> bỏ qua để tránh bị giật/khởi động lại bản nhạc từ đầu
        if (_activeBgmSource != null
            && (_activeBgmSource.isPlaying || _isBackgroundAudioPaused)
            && _activeBgmSource.clip == entry.clip
            && string.Equals(CurrentBgmId, normalizedKey, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        StopBgmFadeCoroutine();

        // Đảo vai trò 2 AudioSource: kênh cũ giảm dần (Fade Out) trong lúc kênh mới tăng dần (Fade In)
        AudioSource previousActive = _activeBgmSource;
        float previousBaseVolume = _activeBgmBaseVolume;
        float previousFadeFactor = _activeBgmFadeFactor;

        _activeBgmSource = _inactiveBgmSource;
        _inactiveBgmSource = previousActive;

        _inactiveBgmBaseVolume = previousBaseVolume;
        _inactiveBgmFadeFactor = (_inactiveBgmSource != null && _inactiveBgmSource.isPlaying) ? previousFadeFactor : 0f;

        _activeBgmBaseVolume = Mathf.Clamp(entry.defaultVolume, 0f, 1.5f);
        _activeBgmFadeFactor = 0f;
        CurrentBgmId = normalizedKey;

        _activeBgmSource.clip = entry.clip;
        _activeBgmSource.loop = entry.loop;
        _activeBgmSource.mute = IsMuted;
        _activeBgmSource.volume = 0f;

        if (!_isBackgroundAudioPaused)
        {
            _activeBgmSource.Play();
        }

        float duration = fadeDuration < 0f ? Mathf.Max(0f, defaultCrossfadeDuration) : fadeDuration;
        if (duration <= 0f)
        {
            FinishBgmCrossfadeImmediate();
            return;
        }

        _bgmFadeCoroutine = StartCoroutine(CrossfadeBgmRoutine(duration));
    }

    /// <summary>Kiểm tra nhanh một mã BGM có tồn tại clip hợp lệ trong các AudioLibrary hay không (O(1), 0-GC).</summary>
    public bool HasBgm(string bgmId)
    {
        if (string.IsNullOrWhiteSpace(bgmId))
        {
            return false;
        }

        return TryResolveBgm(bgmId.Trim(), out AudioEntry entry) && entry != null && entry.clip != null;
    }

    /// <summary>
    /// Phát trực tiếp một AudioClip nhạc nền qua hệ thống Crossfade 2 AudioSource (dùng cho clip dự phòng như Credits fallback BGM),
    /// tuân thủ trọn vẹn MasterVolume, BgmVolume và trạng thái Mute.
    /// </summary>
    public void PlayBgmClip(AudioClip clip, float volumeScale = 0.75f, bool loop = true, float fadeDuration = -1f)
    {
        if (clip == null) return;

        EnsureAudioSourcesAndSfxPool();

        if (_activeBgmSource != null
            && (_activeBgmSource.isPlaying || _isBackgroundAudioPaused)
            && _activeBgmSource.clip == clip)
        {
            return;
        }

        StopBgmFadeCoroutine();

        AudioSource previousActive = _activeBgmSource;
        float previousBaseVolume = _activeBgmBaseVolume;
        float previousFadeFactor = _activeBgmFadeFactor;

        _activeBgmSource = _inactiveBgmSource;
        _inactiveBgmSource = previousActive;

        _inactiveBgmBaseVolume = previousBaseVolume;
        _inactiveBgmFadeFactor = (_inactiveBgmSource != null && _inactiveBgmSource.isPlaying) ? previousFadeFactor : 0f;

        _activeBgmBaseVolume = Mathf.Clamp(volumeScale, 0f, 1.5f);
        _activeBgmFadeFactor = 0f;
        CurrentBgmId = clip.name;

        _activeBgmSource.clip = clip;
        _activeBgmSource.loop = loop;
        _activeBgmSource.mute = IsMuted;
        _activeBgmSource.volume = 0f;

        if (!_isBackgroundAudioPaused)
        {
            _activeBgmSource.Play();
        }

        float duration = fadeDuration < 0f ? Mathf.Max(0f, defaultCrossfadeDuration) : fadeDuration;
        if (duration <= 0f)
        {
            FinishBgmCrossfadeImmediate();
            return;
        }

        _bgmFadeCoroutine = StartCoroutine(CrossfadeBgmRoutine(duration));
    }

    public void StopBGM(float fadeDuration = 0.5f)
    {
        StopBgm(fadeDuration);
    }

    /// <summary>Dừng nhạc nền hiện tại với hiệu ứng nhỏ dần bằng Time.unscaledDeltaTime.</summary>
    public void StopBgm(float fadeDuration = 0.5f)
    {
        StopBgmFadeCoroutine();
        CurrentBgmId = string.Empty;

        bool anyPlaying = (_activeBgmSource != null && _activeBgmSource.isPlaying)
                          || (_inactiveBgmSource != null && _inactiveBgmSource.isPlaying);
        if (!anyPlaying)
        {
            _activeBgmFadeFactor = 0f;
            _inactiveBgmFadeFactor = 0f;
            return;
        }

        if (fadeDuration <= 0f)
        {
            StopAllBgmSourcesImmediate();
            return;
        }

        _bgmFadeCoroutine = StartCoroutine(FadeOutAllBgmRoutine(fadeDuration));
    }

    // ================= PHÁT ÂM THANH MÔI TRƯỜNG (AMBIENCE) SONG SONG BGM =================

    /// <summary>
    /// Phát âm thanh môi trường (mưa, gió, biệt thự tĩnh lặng, suối...) chạy song song với BGM kèm Crossfade 2 AudioSource.
    /// </summary>
    public void PlayAmbience(string key, float fadeDuration = 1.5f)
    {
        if (string.IsNullOrWhiteSpace(key)) return;

        string normalizedKey = key.Trim();
        if (!TryResolveAmbience(normalizedKey, out AudioEntry entry) || entry == null || entry.clip == null)
        {
            return;
        }

        EnsureAudioSourcesAndSfxPool();

        if (_activeAmbSource != null
            && (_activeAmbSource.isPlaying || _isBackgroundAudioPaused)
            && _activeAmbSource.clip == entry.clip
            && string.Equals(CurrentAmbienceId, normalizedKey, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        StopAmbFadeCoroutine();
        StopAmbSceneScaleCoroutine(); // Hủy Coroutine scale cũ để tránh xung đột âm lượng khi đổi track Ambience mới

        AudioSource previousActive = _activeAmbSource;
        float previousBaseVolume = _activeAmbBaseVolume;
        float previousFadeFactor = _activeAmbFadeFactor;

        _activeAmbSource = _inactiveAmbSource;
        _inactiveAmbSource = previousActive;

        _inactiveAmbBaseVolume = previousBaseVolume;
        _inactiveAmbFadeFactor = (_inactiveAmbSource != null && _inactiveAmbSource.isPlaying) ? previousFadeFactor : 0f;

        _activeAmbBaseVolume = Mathf.Clamp(entry.defaultVolume, 0f, 1.5f);
        _activeAmbFadeFactor = 0f;
        CurrentAmbienceId = normalizedKey;

        _activeAmbSource.clip = entry.clip;
        _activeAmbSource.loop = true;
        _activeAmbSource.mute = IsMuted;
        _activeAmbSource.volume = 0f;

        if (!_isBackgroundAudioPaused)
        {
            _activeAmbSource.Play();
        }

        if (fadeDuration <= 0f)
        {
            FinishAmbCrossfadeImmediate();
            return;
        }

        _ambFadeCoroutine = StartCoroutine(CrossfadeAmbRoutine(fadeDuration));
    }

    /// <summary>Dừng kênh âm thanh môi trường (Ambience) với hiệu ứng nhỏ dần không sinh rác GC.</summary>
    public void StopAmbience(float fadeDuration = 1.0f)
    {
        StopAmbFadeCoroutine();
        StopAmbSceneScaleCoroutine(); // Hủy Coroutine scale cũ để tránh xung đột âm lượng khi đổi track Ambience mới
        CurrentAmbienceId = string.Empty;

        bool anyPlaying = (_activeAmbSource != null && _activeAmbSource.isPlaying)
                          || (_inactiveAmbSource != null && _inactiveAmbSource.isPlaying);
        if (!anyPlaying)
        {
            _activeAmbFadeFactor = 0f;
            _inactiveAmbFadeFactor = 0f;
            return;
        }

        if (fadeDuration <= 0f)
        {
            StopAllAmbSourcesImmediate();
            return;
        }

        _ambFadeCoroutine = StartCoroutine(FadeOutAllAmbRoutine(fadeDuration));
    }

    /// <summary>
    /// Hạ hoặc nâng mượt âm lượng Ambience hiện tại theo bối cảnh (ngoài trời <-> trong nhà kín) bằng Time.unscaledDeltaTime
    /// mà không khởi động lại track đang phát.
    /// </summary>
    public void SetAmbienceSceneScale(float targetScale, float fadeDuration = 0.8f)
    {
        float clampedTarget = Mathf.Clamp(targetScale, 0f, 1.5f);
        StopAmbSceneScaleCoroutine();

        if (fadeDuration <= 0f || Mathf.Approximately(_ambienceSceneScale, clampedTarget))
        {
            _ambienceSceneScale = clampedTarget;
            ApplyLiveVolumes();
            return;
        }

        _ambSceneScaleCoroutine = StartCoroutine(FadeAmbienceSceneScaleRoutine(clampedTarget, fadeDuration));
    }

    // ================= KÊNH AMBIENT MƯA/GIÓ ĐỘC LẬP (PLAY / INTENSITY / STOP) =================

    /// <summary>Phát clip mưa/gió mặc định (AMB_RainWind_Loop) nếu đã được gắn và chưa phát.</summary>
    public void PlayDefaultAmbient(float volumeScale = 1f, float fadeDuration = 0.6f)
    {
        if (defaultAmbientClip == null)
        {
            return;
        }

        PlayAmbient(defaultAmbientClip, volumeScale, fadeDuration);
    }

    /// <summary>
    /// Phát vòng lặp âm thanh môi trường trên kênh ambientSource độc lập với BGM và SFX (fade mượt bằng Time.unscaledDeltaTime).
    /// </summary>
    public void PlayAmbient(AudioClip clip, float volumeScale = 1f, float fadeDuration = 0.6f)
    {
        if (clip == null)
        {
            return;
        }

        EnsureAudioSourcesAndSfxPool();
        if (ambientSource == null)
        {
            return;
        }

        float clampedVolume = Mathf.Clamp(volumeScale, 0f, 1.5f);

        // Nếu đang phát đúng clip hiện tại -> chỉ cập nhật mượt biên độ mà không khởi động lại từ đầu vòng lặp
        if ((ambientSource.isPlaying || _isBackgroundAudioPaused) && ambientSource.clip == clip)
        {
            _ambientBaseVolume = clampedVolume;
            if (_ambientFadeFactor < 0.999f)
            {
                StopAmbientFadeCoroutine();
                if (fadeDuration <= 0f)
                {
                    _ambientFadeFactor = 1f;
                    ApplyLiveVolumes();
                }
                else
                {
                    _ambientFadeCoroutine = StartCoroutine(FadeAmbientRoutine(_ambientFadeFactor, 1f, fadeDuration, stopOnComplete: false));
                }
            }
            else
            {
                ApplyLiveVolumes();
            }
            return;
        }

        StopAmbientFadeCoroutine();

        _ambientBaseVolume = clampedVolume;
        _ambientFadeFactor = fadeDuration <= 0f ? 1f : 0f;

        ambientSource.clip = clip;
        ambientSource.loop = true;
        ambientSource.mute = IsMuted;
        ApplyLiveVolumes();

        if (!_isBackgroundAudioPaused)
        {
            ambientSource.Play();
        }

        if (fadeDuration > 0f)
        {
            _ambientFadeCoroutine = StartCoroutine(FadeAmbientRoutine(0f, 1f, fadeDuration, stopOnComplete: false));
        }
    }

    /// <summary>
    /// Điều chỉnh cường độ kênh Ambient theo bối cảnh (VD: 1.0f ngoài trời, 0.32f trong nhà kín) bằng Time.unscaledDeltaTime.
    /// </summary>
    public void SetAmbientIntensity(float multiplier, float fadeDuration = 0.5f)
    {
        float clampedTarget = Mathf.Clamp(multiplier, 0f, 1.5f);
        StopAmbientIntensityCoroutine();

        if (fadeDuration <= 0f || Mathf.Approximately(_ambientIntensity, clampedTarget))
        {
            _ambientIntensity = clampedTarget;
            ApplyLiveVolumes();
            return;
        }

        _ambientIntensityCoroutine = StartCoroutine(FadeAmbientIntensityRoutine(clampedTarget, fadeDuration));
    }

    /// <summary>Dừng kênh Ambient mưa/gió kèm fade mượt (dùng khi vào cảnh yên lặng tuyệt đối / Bad Ending).</summary>
    public void StopAmbient(float fadeDuration = 0.3f)
    {
        StopAmbientFadeCoroutine();

        if (ambientSource == null || !ambientSource.isPlaying)
        {
            _ambientFadeFactor = 0f;
            if (ambientSource != null)
            {
                ambientSource.Stop();
                ambientSource.volume = 0f;
            }
            return;
        }

        if (fadeDuration <= 0f)
        {
            _ambientFadeFactor = 0f;
            ambientSource.Stop();
            ambientSource.volume = 0f;
            return;
        }

        _ambientFadeCoroutine = StartCoroutine(FadeAmbientRoutine(_ambientFadeFactor, 0f, fadeDuration, stopOnComplete: true));
    }

    // ================= TẠM DỪNG / PHÁT TIẾP NỀN (DÙNG CHO VIDEO CUTSCENE) =================

    /// <summary>Tạm dừng cả BGM lẫn Ambience khi chạy Video Cutscene mà không làm mất tên track hay vị trí phát.</summary>
    public void PauseBackgroundAudio()
    {
        if (_isBackgroundAudioPaused) return;

        _isBackgroundAudioPaused = true;
        if (_activeBgmSource != null && _activeBgmSource.isPlaying) _activeBgmSource.Pause();
        if (_inactiveBgmSource != null && _inactiveBgmSource.isPlaying) _inactiveBgmSource.Pause();
        if (_activeAmbSource != null && _activeAmbSource.isPlaying) _activeAmbSource.Pause();
        if (_inactiveAmbSource != null && _inactiveAmbSource.isPlaying) _inactiveAmbSource.Pause();
        if (ambientSource != null && ambientSource.isPlaying) ambientSource.Pause();
    }

    /// <summary>Phát tiếp cả BGM lẫn Ambience sau khi kết thúc hoặc bỏ qua Video Cutscene.</summary>
    public void ResumeBackgroundAudio()
    {
        if (!_isBackgroundAudioPaused) return;

        _isBackgroundAudioPaused = false;
        if (_activeBgmSource != null && _activeBgmSource.clip != null && !string.IsNullOrEmpty(CurrentBgmId))
        {
            _activeBgmSource.UnPause();
            if (!_activeBgmSource.isPlaying) _activeBgmSource.Play();
        }

        if (_inactiveBgmSource != null && _inactiveBgmSource.clip != null && _inactiveBgmFadeFactor > 0.01f)
        {
            _inactiveBgmSource.UnPause();
        }

        if (_activeAmbSource != null && _activeAmbSource.clip != null && !string.IsNullOrEmpty(CurrentAmbienceId))
        {
            _activeAmbSource.UnPause();
            if (!_activeAmbSource.isPlaying) _activeAmbSource.Play();
        }

        if (_inactiveAmbSource != null && _inactiveAmbSource.clip != null && _inactiveAmbFadeFactor > 0.01f)
        {
            _inactiveAmbSource.UnPause();
        }

        if (ambientSource != null && ambientSource.clip != null && _ambientFadeFactor > 0.01f)
        {
            ambientSource.UnPause();
            if (!ambientSource.isPlaying) ambientSource.Play();
        }

        ApplyLiveVolumes();
    }

    // ================= PHÁT HIỆU ỨNG ÂM THANH (SFX POOL 6 KÊNH - 0 GC) =================

    /// <summary>Phát hiệu ứng âm thanh (API cũ tương thích ngược 100%, mặc định dùng pitchJitter = 0.04f).</summary>
    public void PlaySfx(string sfxId)
    {
        PlaySFX(sfxId, 0.04f);
    }

    /// <summary>
    /// Phát hiệu ứng UI chuyên dụng qua kênh uiSfxSource (PlayOneShot, cố định pitch = 1.0, không bị lệch cao độ).
    /// </summary>
    public void PlayUISfx(string key)
    {
        if (string.IsNullOrWhiteSpace(key) || IsMuted)
        {
            return;
        }

        string normalizedKey = key.Trim();
        float now = Time.unscaledTime;
        if (sfxCooldownSeconds > 0f
            && _sfxLastPlayedTime.TryGetValue(normalizedKey, out float lastPlayed)
            && (now - lastPlayed) < sfxCooldownSeconds)
        {
            return;
        }

        if (!TryResolveSfx(normalizedKey, out AudioEntry entry) || entry == null || entry.clip == null)
        {
            return;
        }

        float finalVolume = Mathf.Clamp01(Mathf.Clamp(entry.defaultVolume, 0f, 1.5f) * GetEffectiveSfxVolume());
        if (finalVolume <= 0f)
        {
            return;
        }

        EnsureAudioSourcesAndSfxPool();
        if (uiSfxSource == null)
        {
            return;
        }

        // Kênh UI luôn giữ pitch cố định 1.0 và phát bằng PlayOneShot để không cắt tiếng khi bấm nhanh
        uiSfxSource.pitch = 1f;
        uiSfxSource.mute = IsMuted;
        uiSfxSource.PlayOneShot(entry.clip, finalVolume);
        _sfxLastPlayedTime[normalizedKey] = now;
    }

    /// <summary>Tên gọi phụ (camelCase) chuyển tiếp sang PlayUISfx().</summary>
    public void PlayUiSfx(string key)
    {
        PlayUISfx(key);
    }

    /// <summary>
    /// Phát hiệu ứng âm thanh qua Pool cố định 6 AudioSource (0 GC, chống cắt tiếng khi nhiều SFX kêu cùng lúc),
    /// hỗ trợ pitchMin..pitchMax trên AudioEntry hoặc pitchJitter nhẹ, volumeScale (0..1) và cooldown 0.04s chống nổ loa.
    /// </summary>
    public void PlaySFX(string key, float pitchJitter = 0.04f, float volumeScale = 1f)
    {
        if (string.IsNullOrWhiteSpace(key) || IsMuted || volumeScale <= 0f)
        {
            return;
        }

        string normalizedKey = key.Trim();

        // Tự động chuyển SFX_UI_Click sang kênh UI chuyên dụng (pitch cố định 1.0)
        if (string.Equals(normalizedKey, AudioKeys.SFX_UI_Click, StringComparison.OrdinalIgnoreCase))
        {
            PlayUISfx(normalizedKey);
            return;
        }

        // Chống spam / nổ loa khi 2 sự kiện gọi cùng 1 key SFX trong cùng frame (cooldown 0.04s)
        float now = Time.unscaledTime;
        if (sfxCooldownSeconds > 0f
            && _sfxLastPlayedTime.TryGetValue(normalizedKey, out float lastPlayed)
            && (now - lastPlayed) < sfxCooldownSeconds)
        {
            return;
        }

        if (!TryResolveSfx(normalizedKey, out AudioEntry entry) || entry == null || entry.clip == null)
        {
            return;
        }

        bool isChairKickSfx = string.Equals(normalizedKey, AudioKeys.SFX_Ending_ChairFall, StringComparison.OrdinalIgnoreCase);
        if (isChairKickSfx)
        {
            // Giảm nhanh / dừng BGM & Ambience nếu còn đang chạy để tiếng ghế đổ nổi bật rõ ràng
            StopBGM(0.1f);
            StopAmbience(0.1f);
            StopAmbient(0.1f);
        }

        float finalVolume = Mathf.Clamp(entry.defaultVolume, 0f, 1.5f) * GetEffectiveSfxVolume() * Mathf.Clamp01(volumeScale);
        if (finalVolume <= 0f)
        {
            return;
        }

        EnsureAudioSourcesAndSfxPool();

        // Xoay vòng Pool cố định 6 AudioSource — tuyệt đối không AddComponent hay Instantiate trong lúc chơi
        AudioSource channel = _sfxPool[_sfxPoolIndex];
        _sfxPoolIndex = (_sfxPoolIndex + 1) % _sfxPool.Length;

        if (channel == null)
        {
            return;
        }

        // Ưu tiên dải pitchMin..pitchMax khai báo trên AudioEntry; nếu giữ mặc định 1..1 sẽ fallback về pitchVariance / pitchJitter
        channel.pitch = ResolveSfxPitch(entry, pitchJitter);
        channel.mute = IsMuted;
        channel.spatialBlend = 0f; // Bảo đảm âm thanh 2D, không suy hao theo khoảng cách camera

        if (isChairKickSfx)
        {
            // Dùng PlayOneShot để hỗ trợ khuếch đại > 1.0 theo chairKickSfxVolume (vẫn nhân cùng Master/SFX Volume từ Settings)
            channel.volume = 1f;
            channel.PlayOneShot(entry.clip, finalVolume * chairKickSfxVolume);
        }
        else
        {
            channel.volume = Mathf.Clamp01(finalVolume);
            channel.clip = entry.clip;
            channel.Play();
        }

        _sfxLastPlayedTime[normalizedKey] = now;
    }

    /// <summary>
    /// Phát trực tiếp một AudioClip SFX qua Pool 6 kênh (0-GC) kèm biến thiên pitch nhẹ, tuân thủ Master/SFX Volume và Mute.
    /// </summary>
    public void PlaySFXClip(AudioClip clip, float volumeScale = 1f, float pitchMin = 1f, float pitchMax = 1f)
    {
        if (clip == null || IsMuted || volumeScale <= 0f)
        {
            return;
        }

        float finalVolume = Mathf.Clamp01(GetEffectiveSfxVolume() * Mathf.Clamp(volumeScale, 0f, 1.5f));
        if (finalVolume <= 0f)
        {
            return;
        }

        EnsureAudioSourcesAndSfxPool();

        AudioSource channel = _sfxPool[_sfxPoolIndex];
        _sfxPoolIndex = (_sfxPoolIndex + 1) % _sfxPool.Length;
        if (channel == null)
        {
            return;
        }

        float lo = Mathf.Min(pitchMin, pitchMax);
        float hi = Mathf.Max(pitchMin, pitchMax);
        channel.pitch = Mathf.Approximately(lo, hi) ? lo : UnityEngine.Random.Range(lo, hi);
        channel.mute = IsMuted;
        channel.volume = finalVolume;
        channel.clip = clip;
        channel.Play();
    }

    private static float ResolveSfxPitch(AudioEntry entry, float fallbackJitter)
    {
        if (entry != null)
        {
            float pMin = entry.pitchMin > 0.01f ? entry.pitchMin : 1f;
            float pMax = entry.pitchMax > 0.01f ? entry.pitchMax : 1f;
            if (!Mathf.Approximately(pMin, 1f) || !Mathf.Approximately(pMax, 1f))
            {
                float lo = Mathf.Min(pMin, pMax);
                float hi = Mathf.Max(pMin, pMax);
                return Mathf.Approximately(lo, hi) ? lo : UnityEngine.Random.Range(lo, hi);
            }

            if (entry.pitchVariance > 0f)
            {
                return 1f + UnityEngine.Random.Range(-entry.pitchVariance, entry.pitchVariance);
            }
        }

        float jitter = Mathf.Max(0f, fallbackJitter);
        return jitter > 0f ? 1f + UnityEngine.Random.Range(-jitter, jitter) : 1f;
    }

    // ================= TRA CỨU ĐA THƯ VIỆN (ƯU TIÊN CLIP THẬT -> FALLBACK PLACEHOLDER) =================

    private void BuildAllLibraryLookups()
    {
        if (audioLibraries != null)
        {
            for (int i = 0; i < audioLibraries.Count; i++)
            {
                if (audioLibraries[i] != null) audioLibraries[i].BuildLookup();
            }
        }

        if (audioLibrary != null)
        {
            audioLibrary.BuildLookup();
        }
    }

    private bool TryResolveBgm(string key, out AudioEntry result)
    {
        if (audioLibraries != null)
        {
            for (int i = 0; i < audioLibraries.Count; i++)
            {
                AudioLibrary lib = audioLibraries[i];
                if (lib != null && lib.TryGetBgm(key, out AudioEntry found) && found != null && found.clip != null)
                {
                    result = found;
                    return true;
                }
            }
        }

        // Fallback về thư viện tạm/placeholder cũ nếu chưa gắn clip thật
        if (audioLibrary != null && audioLibrary.TryGetBgm(key, out AudioEntry fallback) && fallback != null && fallback.clip != null)
        {
            result = fallback;
            return true;
        }

        result = null;
        return false;
    }

    private bool TryResolveAmbience(string key, out AudioEntry result)
    {
        if (audioLibraries != null)
        {
            for (int i = 0; i < audioLibraries.Count; i++)
            {
                AudioLibrary lib = audioLibraries[i];
                if (lib != null && lib.TryGetAmbience(key, out AudioEntry found) && found != null && found.clip != null)
                {
                    result = found;
                    return true;
                }
            }
        }

        if (audioLibrary != null && audioLibrary.TryGetAmbience(key, out AudioEntry fallback) && fallback != null && fallback.clip != null)
        {
            result = fallback;
            return true;
        }

        result = null;
        return false;
    }

    private bool TryResolveSfx(string key, out AudioEntry result)
    {
        if (audioLibraries != null)
        {
            for (int i = 0; i < audioLibraries.Count; i++)
            {
                AudioLibrary lib = audioLibraries[i];
                if (lib != null && lib.TryGetSfx(key, out AudioEntry found) && found != null && found.clip != null)
                {
                    result = found;
                    return true;
                }
            }
        }

        if (audioLibrary != null && audioLibrary.TryGetSfx(key, out AudioEntry fallback) && fallback != null && fallback.clip != null)
        {
            result = fallback;
            return true;
        }

        result = null;
        return false;
    }

    // ================= COROUTINE CROSSFADE ZERO-GC (TIME.UNSCALEDDELTATIME) =================

    private IEnumerator CrossfadeBgmRoutine(float duration)
    {
        float startInactiveFactor = _inactiveBgmFadeFactor;
        float elapsed = 0f;

        try
        {
            while (elapsed < duration)
            {
                if (!_isBackgroundAudioPaused)
                {
                    elapsed += Time.unscaledDeltaTime;
                    float t = Mathf.Clamp01(elapsed / duration);
                    _activeBgmFadeFactor = t;
                    _inactiveBgmFadeFactor = Mathf.Lerp(startInactiveFactor, 0f, t);
                    ApplyLiveVolumes();
                }

                yield return null;
            }
        }
        finally
        {
            _bgmFadeCoroutine = null;
        }

        FinishBgmCrossfadeImmediate();
    }

    private IEnumerator FadeOutAllBgmRoutine(float duration)
    {
        float startActive = _activeBgmFadeFactor;
        float startInactive = _inactiveBgmFadeFactor;
        float elapsed = 0f;

        try
        {
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                _activeBgmFadeFactor = Mathf.Lerp(startActive, 0f, t);
                _inactiveBgmFadeFactor = Mathf.Lerp(startInactive, 0f, t);
                ApplyLiveVolumes();
                yield return null;
            }
        }
        finally
        {
            _bgmFadeCoroutine = null;
        }

        StopAllBgmSourcesImmediate();
    }

    private IEnumerator CrossfadeAmbRoutine(float duration)
    {
        float startInactiveFactor = _inactiveAmbFadeFactor;
        float elapsed = 0f;

        try
        {
            while (elapsed < duration)
            {
                if (!_isBackgroundAudioPaused)
                {
                    elapsed += Time.unscaledDeltaTime;
                    float t = Mathf.Clamp01(elapsed / duration);
                    _activeAmbFadeFactor = t;
                    _inactiveAmbFadeFactor = Mathf.Lerp(startInactiveFactor, 0f, t);
                    ApplyLiveVolumes();
                }

                yield return null;
            }
        }
        finally
        {
            _ambFadeCoroutine = null;
        }

        FinishAmbCrossfadeImmediate();
    }

    private IEnumerator FadeOutAllAmbRoutine(float duration)
    {
        float startActive = _activeAmbFadeFactor;
        float startInactive = _inactiveAmbFadeFactor;
        float elapsed = 0f;

        try
        {
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                _activeAmbFadeFactor = Mathf.Lerp(startActive, 0f, t);
                _inactiveAmbFadeFactor = Mathf.Lerp(startInactive, 0f, t);
                ApplyLiveVolumes();
                yield return null;
            }
        }
        finally
        {
            _ambFadeCoroutine = null;
        }

        StopAllAmbSourcesImmediate();
    }

    private IEnumerator FadeAmbienceSceneScaleRoutine(float targetScale, float duration)
    {
        float startScale = _ambienceSceneScale;
        float elapsed = 0f;

        try
        {
            // Đếm bằng Time.unscaledDeltaTime để không cấp phát GC và vẫn mượt khi Pause/Cutscene
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                _ambienceSceneScale = Mathf.Lerp(startScale, targetScale, t);
                ApplyLiveVolumes();
                yield return null;
            }

            _ambienceSceneScale = targetScale;
            ApplyLiveVolumes();
        }
        finally
        {
            _ambSceneScaleCoroutine = null;
        }
    }

    private void FinishBgmCrossfadeImmediate()
    {
        _activeBgmFadeFactor = 1f;
        _inactiveBgmFadeFactor = 0f;

        if (_inactiveBgmSource != null)
        {
            _inactiveBgmSource.Stop();
            _inactiveBgmSource.volume = 0f;
        }

        ApplyLiveVolumes();
    }

    private void StopAllBgmSourcesImmediate()
    {
        _activeBgmFadeFactor = 0f;
        _inactiveBgmFadeFactor = 0f;

        if (_activeBgmSource != null) { _activeBgmSource.Stop(); _activeBgmSource.volume = 0f; }
        if (_inactiveBgmSource != null) { _inactiveBgmSource.Stop(); _inactiveBgmSource.volume = 0f; }
    }

    private void FinishAmbCrossfadeImmediate()
    {
        _activeAmbFadeFactor = 1f;
        _inactiveAmbFadeFactor = 0f;

        if (_inactiveAmbSource != null)
        {
            _inactiveAmbSource.Stop();
            _inactiveAmbSource.volume = 0f;
        }

        ApplyLiveVolumes();
    }

    private void StopAllAmbSourcesImmediate()
    {
        _activeAmbFadeFactor = 0f;
        _inactiveAmbFadeFactor = 0f;

        if (_activeAmbSource != null) { _activeAmbSource.Stop(); _activeAmbSource.volume = 0f; }
        if (_inactiveAmbSource != null) { _inactiveAmbSource.Stop(); _inactiveAmbSource.volume = 0f; }
    }

    // ================= KHỞI TẠO AUDIOSOURCE & SFX POOL =================

    private void EnsureAudioSourcesAndSfxPool()
    {
        // Tạo 2 GameObject con riêng cho BGM và Ambience (nếu chưa gán trên Inspector) để Hierarchy gọn và dễ theo dõi khi debug
        if (bgmSourceA == null) bgmSourceA = CreateChildAudioSource("BgmSourceA", loop: true);
        if (bgmSourceB == null) bgmSourceB = CreateChildAudioSource("BgmSourceB", loop: true);
        if (ambSourceA == null) ambSourceA = CreateChildAudioSource("AmbSourceA", loop: true);
        if (ambSourceB == null) ambSourceB = CreateChildAudioSource("AmbSourceB", loop: true);
        if (ambientSource == null) ambientSource = CreateChildAudioSource("AmbientSource", loop: true);

        if (_activeBgmSource == null) _activeBgmSource = bgmSourceA;
        if (_inactiveBgmSource == null) _inactiveBgmSource = bgmSourceB;
        if (_activeAmbSource == null) _activeAmbSource = ambSourceA;
        if (_inactiveAmbSource == null) _inactiveAmbSource = ambSourceB;

        if (uiSfxSource == null) uiSfxSource = CreateChildAudioSource("UiSfxSource", loop: false);
        if (sfxSource == null) sfxSource = CreateInternalAudioSource(loop: false);

        // Khởi tạo sẵn 6 AudioSource SFX cố định 1 lần duy nhất (slot 0 tái sử dụng sfxSource)
        if (_sfxPool[0] == null) _sfxPool[0] = sfxSource;
        for (int i = 1; i < _sfxPool.Length; i++)
        {
            if (_sfxPool[i] == null)
            {
                _sfxPool[i] = CreateInternalAudioSource(loop: false);
            }
        }
    }

    private AudioSource CreateChildAudioSource(string childName, bool loop)
    {
        Transform existingChild = transform.Find(childName);
        GameObject childObj = existingChild != null ? existingChild.gameObject : new GameObject(childName);
        if (existingChild == null)
        {
            childObj.transform.SetParent(transform, false);
        }

        AudioSource source = childObj.GetComponent<AudioSource>();
        if (source == null)
        {
            source = childObj.AddComponent<AudioSource>();
        }

        source.playOnAwake = false;
        source.loop = loop;
        source.spatialBlend = 0f; // Âm thanh 2D toàn màn hình
        return source;
    }

    private AudioSource CreateInternalAudioSource(bool loop)
    {
        AudioSource source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = loop;
        source.spatialBlend = 0f; // Âm thanh 2D toàn màn hình
        return source;
    }

    private void StopBgmFadeCoroutine()
    {
        if (_bgmFadeCoroutine != null)
        {
            StopCoroutine(_bgmFadeCoroutine);
            _bgmFadeCoroutine = null;
        }
    }

    private void StopAmbFadeCoroutine()
    {
        if (_ambFadeCoroutine != null)
        {
            StopCoroutine(_ambFadeCoroutine);
            _ambFadeCoroutine = null;
        }
    }

    private IEnumerator FadeAmbientRoutine(float fromFactor, float toFactor, float duration, bool stopOnComplete)
    {
        float elapsed = 0f;
        try
        {
            while (elapsed < duration)
            {
                if (!_isBackgroundAudioPaused)
                {
                    elapsed += Time.unscaledDeltaTime;
                    float t = Mathf.Clamp01(elapsed / duration);
                    _ambientFadeFactor = Mathf.Lerp(fromFactor, toFactor, t);
                    ApplyLiveVolumes();
                }

                yield return null;
            }

            _ambientFadeFactor = toFactor;
            if (stopOnComplete && ambientSource != null)
            {
                ambientSource.Stop();
                ambientSource.volume = 0f;
            }
            else
            {
                ApplyLiveVolumes();
            }
        }
        finally
        {
            _ambientFadeCoroutine = null;
        }
    }

    private IEnumerator FadeAmbientIntensityRoutine(float targetIntensity, float duration)
    {
        float startIntensity = _ambientIntensity;
        float elapsed = 0f;

        try
        {
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                _ambientIntensity = Mathf.Lerp(startIntensity, targetIntensity, t);
                ApplyLiveVolumes();
                yield return null;
            }

            _ambientIntensity = targetIntensity;
            ApplyLiveVolumes();
        }
        finally
        {
            _ambientIntensityCoroutine = null;
        }
    }

    private void StopAmbientFadeCoroutine()
    {
        if (_ambientFadeCoroutine != null)
        {
            StopCoroutine(_ambientFadeCoroutine);
            _ambientFadeCoroutine = null;
        }
    }

    private void StopAmbientIntensityCoroutine()
    {
        if (_ambientIntensityCoroutine != null)
        {
            StopCoroutine(_ambientIntensityCoroutine);
            _ambientIntensityCoroutine = null;
        }
    }

    private void StopAmbSceneScaleCoroutine()
    {
        if (_ambSceneScaleCoroutine != null)
        {
            StopCoroutine(_ambSceneScaleCoroutine);
            _ambSceneScaleCoroutine = null;
        }
    }
}
