using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Component tái sử dụng gắn trên bảng PauseCanvas & MainMenu (DRY) để nối trực tiếp 3 Slider âm lượng
/// (Master, BGM, SFX) vào AudioManager.Instance và hiển thị phần trăm 0%-100% không sinh rác GC.
/// </summary>
public class AudioSettingsSliderBinder : MonoBehaviour
{
    private const string PrefKeyMaster = "VN_Audio_Master";
    private const string PrefKeyBgm = "VN_Audio_BGM";
    private const string PrefKeySfx = "VN_Audio_SFX";

    [Header("Thanh trượt âm lượng uGUI (0..1)")]
    [Tooltip("Slider điều chỉnh Âm lượng tổng (Master Volume).")]
    [SerializeField] private Slider masterSlider;

    [Tooltip("Slider điều chỉnh Nhạc nền & Môi trường (BGM Volume).")]
    [SerializeField] private Slider bgmSlider;

    [Tooltip("Slider điều chỉnh Hiệu ứng âm thanh (SFX Volume).")]
    [SerializeField] private Slider sfxSlider;

    [Header("Hiển thị phần trăm tùy chọn (TextMeshPro, 0-GC)")]
    [Tooltip("Chữ hiển thị phần trăm Âm lượng tổng (0% - 100%).")]
    [SerializeField] private TMP_Text masterValueText;

    [Tooltip("Chữ hiển thị phần trăm Nhạc nền (0% - 100%).")]
    [SerializeField] private TMP_Text bgmValueText;

    [Tooltip("Chữ hiển thị phần trăm Hiệu ứng (0% - 100%).")]
    [SerializeField] private TMP_Text sfxValueText;

    private AudioManager _subscribedAudioManager;
    private bool _listenersRegistered;
    private bool _isDirtySinceOpen;

    private void OnEnable()
    {
        _isDirtySinceOpen = false;
        SyncSlidersWithoutNotify();
        RegisterListeners();
        TrySubscribeAudioManager();
    }

    private void OnDisable()
    {
        UnsubscribeAudioManager();
        UnregisterListeners();

        // Chỉ ghi PlayerPrefs xuống đĩa 1 lần khi đóng bảng nếu người chơi thực sự có kéo Slider (tránh giật I/O)
        if (_isDirtySinceOpen)
        {
            _isDirtySinceOpen = false;
            if (AudioManager.Instance != null)
            {
                AudioManager.Instance.SaveSettings();
            }
            else
            {
                PlayerPrefs.Save();
            }
        }
    }

    private void OnDestroy()
    {
        UnsubscribeAudioManager();
        UnregisterListeners();
    }

    /// <summary>Đọc âm lượng từ AudioManager (hoặc PlayerPrefs dự phòng) và cập nhật Slider không kích hoạt sự kiện.</summary>
    public void SyncSlidersWithoutNotify()
    {
        AudioManager audio = AudioManager.Instance;
        float master = audio != null ? audio.MasterVolume : Mathf.Clamp01(PlayerPrefs.GetFloat(PrefKeyMaster, 1f));
        float bgm = audio != null ? audio.BgmVolume : Mathf.Clamp01(PlayerPrefs.GetFloat(PrefKeyBgm, 1f));
        float sfx = audio != null ? audio.SfxVolume : Mathf.Clamp01(PlayerPrefs.GetFloat(PrefKeySfx, 1f));

        if (masterSlider != null) masterSlider.SetValueWithoutNotify(master);
        if (bgmSlider != null) bgmSlider.SetValueWithoutNotify(bgm);
        if (sfxSlider != null) sfxSlider.SetValueWithoutNotify(sfx);

        UpdatePercentText(masterValueText, master);
        UpdatePercentText(bgmValueText, bgm);
        UpdatePercentText(sfxValueText, sfx);
    }

    // ================= XỬ LÝ SỰ KIỆN KÉO SLIDER =================

    private void HandleMasterChanged(float value)
    {
        float clamped = Mathf.Clamp01(value);
        _isDirtySinceOpen = true;
        UpdatePercentText(masterValueText, clamped);

        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.SetMasterVolume(clamped);
        }
        else
        {
            PlayerPrefs.SetFloat(PrefKeyMaster, clamped);
        }
    }

    private void HandleBgmChanged(float value)
    {
        float clamped = Mathf.Clamp01(value);
        _isDirtySinceOpen = true;
        UpdatePercentText(bgmValueText, clamped);

        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.SetBgmVolume(clamped);
        }
        else
        {
            PlayerPrefs.SetFloat(PrefKeyBgm, clamped);
        }
    }

    private void HandleSfxChanged(float value)
    {
        float clamped = Mathf.Clamp01(value);
        _isDirtySinceOpen = true;
        UpdatePercentText(sfxValueText, clamped);

        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.SetSfxVolume(clamped);
        }
        else
        {
            PlayerPrefs.SetFloat(PrefKeySfx, clamped);
        }
    }

    private void HandleExternalAudioSettingsChanged()
    {
        SyncSlidersWithoutNotify();
    }

    // ================= ĐĂNG KÝ / GỠ LISTENER CHỐNG MEMORY LEAK =================

    private void RegisterListeners()
    {
        if (_listenersRegistered) return;

        if (masterSlider != null) masterSlider.onValueChanged.AddListener(HandleMasterChanged);
        if (bgmSlider != null) bgmSlider.onValueChanged.AddListener(HandleBgmChanged);
        if (sfxSlider != null) sfxSlider.onValueChanged.AddListener(HandleSfxChanged);

        _listenersRegistered = true;
    }

    private void UnregisterListeners()
    {
        if (!_listenersRegistered) return;

        if (masterSlider != null) masterSlider.onValueChanged.RemoveListener(HandleMasterChanged);
        if (bgmSlider != null) bgmSlider.onValueChanged.RemoveListener(HandleBgmChanged);
        if (sfxSlider != null) sfxSlider.onValueChanged.RemoveListener(HandleSfxChanged);

        _listenersRegistered = false;
    }

    private void TrySubscribeAudioManager()
    {
        if (_subscribedAudioManager == null && AudioManager.Instance != null)
        {
            _subscribedAudioManager = AudioManager.Instance;
            _subscribedAudioManager.OnSettingsChanged += HandleExternalAudioSettingsChanged;
        }
    }

    private void UnsubscribeAudioManager()
    {
        if (_subscribedAudioManager != null)
        {
            _subscribedAudioManager.OnSettingsChanged -= HandleExternalAudioSettingsChanged;
            _subscribedAudioManager = null;
        }
    }

    private static void UpdatePercentText(TMP_Text label, float normalizedValue)
    {
        if (label == null) return;
        // Dùng TMP SetText định dạng số nguyên để tránh cấp phát chuỗi rác GC trên Heap
        int percent = Mathf.RoundToInt(Mathf.Clamp01(normalizedValue) * 100f);
        label.SetText("{0}%", percent);
    }
}
