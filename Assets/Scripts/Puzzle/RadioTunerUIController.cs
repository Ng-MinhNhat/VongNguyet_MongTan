using System;
using System.Collections;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Điều khiển Mini-game Dò sóng Radio cổ (Ban ngày Ngày 5 — Khôi phục Radio & Chuẩn bị sơ tán) theo chuẩn uGUI + TextMeshPro.
/// - Chọn băng tần AM/FM và kéo thanh tần số (88.0 - 108.0 MHz) về đúng kênh mục tiêu (FM 98.5 MHz ± 0.4 MHz) và giữ 1.5s.
/// - Tích hợp âm thanh nhiễu sóng radio tổng hợp (Procedural AudioClip) tự động giảm rè / tăng tín hiệu rõ theo thời gian thực.
/// - Chuyển GameState.Cutscene <-> GameState.FreeRoam an toàn, hỗ trợ nút Đóng (X) & ESC khi chưa giải xong.
/// </summary>
public class RadioTunerUIController : MonoBehaviour
{
    public const string SolvedFlagId = "Da_Sua_Radio_Ngay_5";

    private const string PromptStatusMessage = "Chuyển sang băng tần FM và kéo thanh dò sóng tới tần số cảnh báo.";
    private const string WrongBandStatusMessage = "Đang ở băng tần AM — tín hiệu nhiễu mạnh, hãy thử chuyển sang FM.";
    private const string HoldingSignalStatusMessage = "Đang bắt được sóng... Giữ nguyên tần số để chốt tín hiệu!";
    private const string SolvedStatusMessage = "Đã bắt được tín hiệu cảnh báo mờ... (Chế độ chờ)";

    // Singleton gọn nhẹ theo vòng đời Scene hiện tại (KHÔNG dùng DontDestroyOnLoad)
    public static RadioTunerUIController Instance { get; private set; }

    /// <summary>Trạng thái popup Radio hiện đang mở hay đóng.</summary>
    public bool IsOpen { get; private set; }

    /// <summary>Trạng thái người chơi đã dò xong sóng Radio hay chưa.</summary>
    public bool IsSolved { get; private set; }

    /// <summary>Frame gần nhất popup vừa đóng (giúp PauseMenuController tránh mở Pause cùng frame bấm ESC).</summary>
    public int LastClosedFrame { get; private set; } = -1;

    /// <summary>Sự kiện phát sau khi giải xong và popup tự đóng.</summary>
    public event Action OnRadioSolved;

    [Header("Thành phần hiển thị uGUI & TextMeshPro")]
    [Tooltip("Container gốc của popup Radio (ẩn mặc định khi chưa mở).")]
    [SerializeField] private GameObject panelRoot;

    [Tooltip("Text hiển thị tần số hiện tại (VD: 98.5 MHz).")]
    [SerializeField] private TMP_Text frequencyText;

    [Tooltip("Text hiển thị băng tần hiện tại (AM / FM) trên màn hình số.")]
    [SerializeField] private TMP_Text bandDisplayText;

    [Tooltip("Dòng thông báo trạng thái / hướng dẫn / kết quả.")]
    [SerializeField] private TMP_Text statusText;

    [Tooltip("Mảnh giấy ghi chú gợi ý tần số dán trên mặt máy Radio.")]
    [SerializeField] private TMP_Text stickyNoteText;

    [Header("Điều khiển băng tần & Thanh dò sóng")]
    [Tooltip("Nút chọn băng tần AM.")]
    [SerializeField] private Button amButton;

    [Tooltip("Nút chọn băng tần FM.")]
    [SerializeField] private Button fmButton;

    [Tooltip("Image nền nút AM để đổi màu khi đang chọn.")]
    [SerializeField] private Image amButtonImage;

    [Tooltip("Image nền nút FM để đổi màu khi đang chọn.")]
    [SerializeField] private Image fmButtonImage;

    [Tooltip("Thanh trượt dò tần số (88.0 - 108.0 MHz).")]
    [SerializeField] private Slider frequencySlider;

    [Header("Thanh đo tín hiệu & Tiến độ chốt sóng")]
    [Tooltip("Image dạng Filled (Horizontal) hiển thị cường độ tín hiệu (SignalMeter).")]
    [SerializeField] private Image signalMeterFill;

    [Tooltip("Image dạng Filled (Horizontal) hiển thị tiến độ giữ đúng sóng 1.5s (LockProgressBar).")]
    [SerializeField] private Image lockProgressFill;

    [Header("Nút đóng")]
    [Tooltip("Nút Đóng (X) trên góc bảng Radio.")]
    [SerializeField] private Button closeButton;

    [Tooltip("Tùy chọn: nút nền tối phía sau để bấm ra ngoài là đóng tạm.")]
    [SerializeField] private Button backdropCloseButton;

    [Header("Thông số giải đố Radio")]
    [Tooltip("Băng tần mục tiêu: true = FM, false = AM.")]
    [SerializeField] private bool targetIsFM = true;

    [Tooltip("Tần số nhỏ nhất trên Slider (MHz).")]
    [SerializeField] private float minFrequency = 88.0f;

    [Tooltip("Tần số lớn nhất trên Slider (MHz).")]
    [SerializeField] private float maxFrequency = 108.0f;

    [Tooltip("Tần số mục tiêu cần dò (MHz).")]
    [SerializeField] private float targetFrequency = 98.5f;

    [Tooltip("Dung sai cho phép quanh tần số mục tiêu (MHz).")]
    [Min(0.05f)]
    [SerializeField] private float tolerance = 0.4f;

    [Tooltip("Thời gian (giây) cần giữ đúng sóng để chốt tín hiệu.")]
    [Min(0.2f)]
    [SerializeField] private float holdDuration = 1.5f;

    [Tooltip("Thời gian (giây) giữ dòng thông báo hoàn thành trước khi tự đóng popup.")]
    [Min(0.2f)]
    [SerializeField] private float postSolveCloseDelay = 1.5f;

    [Tooltip("Tần số khởi tạo ban đầu mỗi khi mở Radio chưa giải (MHz).")]
    [SerializeField] private float initialFrequency = 91.2f;

    [Header("Âm thanh nhiễu sóng tổng hợp (Procedural Audio)")]
    [Tooltip("AudioSource phát tiếng nhiễu rè rè lặp vòng (nếu để trống sẽ tự tạo trên cùng GameObject).")]
    [SerializeField] private AudioSource staticAudioSource;

    [Tooltip("Âm lượng tiếng nhiễu rè lớn nhất khi lệch sóng hoàn toàn.")]
    [Range(0f, 1f)]
    [SerializeField] private float maxStaticVolume = 0.26f;

    [Tooltip("Âm lượng tiếng nhiễu nhỏ nhất khi gần đúng sóng.")]
    [Range(0f, 1f)]
    [SerializeField] private float minStaticVolume = 0.025f;

    [Tooltip("Âm lượng tín hiệu rõ (carrier tone) tối đa khi bắt đúng sóng.")]
    [Range(0f, 1f)]
    [SerializeField] private float maxSignalToneVolume = 0.12f;

    [Header("Bảng màu phản hồi tín hiệu")]
    [SerializeField] private Color signalLowColor = new Color(0.78f, 0.22f, 0.22f, 1f);
    [SerializeField] private Color signalMidColor = new Color(0.88f, 0.72f, 0.22f, 1f);
    [SerializeField] private Color signalHighColor = new Color(0.26f, 0.84f, 0.44f, 1f);
    [SerializeField] private Color activeBandButtonColor = new Color(0.76f, 0.58f, 0.29f, 1f);
    [SerializeField] private Color inactiveBandButtonColor = new Color(0.20f, 0.18f, 0.16f, 1f);
    [SerializeField] private Color normalStatusColor = new Color(0.91f, 0.87f, 0.78f, 1f);
    [SerializeField] private Color successStatusColor = new Color(0.35f, 0.92f, 0.52f, 1f);

    private AudioSource _signalToneAudioSource;
    private AudioClip _proceduralStaticClip;
    private AudioClip _proceduralToneClip;

    private Action _onSolvedCallback;
    private Coroutine _solveCompleteCoroutine;
    private bool _areListenersRegistered;
    private bool _isFMSelected;
    private bool _isCompletingSolve;
    private bool _switchedToCutscene;
    private float _currentFrequency;
    private float _signalStrength;
    private float _holdTimer;
    private float _lastDisplayedFrequency = -1f;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("[RadioTunerUIController] Phát hiện RadioTunerUIController trùng lặp trong Scene, tự động hủy bản thừa.");
            Destroy(gameObject);
            return;
        }

        Instance = this;
        EnsureAudioSources();
        RegisterUIListeners();

        IsOpen = false;
        SetGameObjectActiveSafe(panelRoot, false);
    }

    private void OnDisable()
    {
        StopSolveCoroutine();
        StopRadioAudio();
        _isCompletingSolve = false;
        IsOpen = false;
        SetGameObjectActiveSafe(panelRoot, false);
    }

    private void OnDestroy()
    {
        StopSolveCoroutine();
        StopRadioAudio();
        UnregisterUIListeners();
        OnRadioSolved = null;
        _onSolvedCallback = null;

        if (_proceduralStaticClip != null)
        {
            Destroy(_proceduralStaticClip);
            _proceduralStaticClip = null;
        }

        if (_proceduralToneClip != null)
        {
            Destroy(_proceduralToneClip);
            _proceduralToneClip = null;
        }

        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void Update()
    {
        if (!IsOpen)
        {
            return;
        }

        if (PauseMenuController.Instance != null && PauseMenuController.Instance.IsPaused)
        {
            return;
        }

        // Cho phép bấm ESC để thoát tạm khi chưa hoàn thành giải đố
        if (!_isCompletingSolve && WasEscapeKeyPressed())
        {
            ClosePuzzle();
            return;
        }

        if (_isCompletingSolve || IsSolved)
        {
            return;
        }

        UpdateLockProgressAndAudio(Time.unscaledDeltaTime);
    }

    // ================= API CÔNG KHAI =================

    /// <summary>
    /// Mở popup mini-game Dò sóng Radio cổ.
    /// Tự động khóa điều khiển nhân vật sang GameState.Cutscene và bật tiếng nhiễu sóng tổng hợp.
    /// </summary>
    public void OpenPuzzle(Action onSolvedCallback = null)
    {
        if (IsOpen)
        {
            return;
        }

        if (RoomTransitionManager.Instance != null && RoomTransitionManager.Instance.IsTransitioning) return;
        if (PauseMenuController.Instance != null && PauseMenuController.Instance.IsPaused) return;
        if (StoryCardUIController.Instance != null && StoryCardUIController.Instance.IsShowing) return;
        if (DialogueManager.Instance != null && DialogueManager.Instance.IsDialogueActive) return;

        StopSolveCoroutine();
        _onSolvedCallback = onSolvedCallback;
        _isCompletingSolve = false;
        _holdTimer = 0f;
        _lastDisplayedFrequency = -1f;

        IsSolved = GameStateManager.Instance != null
                   && GameStateManager.Instance.GetPuzzleState(SolvedFlagId);

        if (frequencySlider != null)
        {
            frequencySlider.minValue = minFrequency;
            frequencySlider.maxValue = maxFrequency;
            frequencySlider.wholeNumbers = false;
        }

        if (IsSolved)
        {
            _isFMSelected = targetIsFM;
            _currentFrequency = Mathf.Clamp(targetFrequency, minFrequency, maxFrequency);
            _holdTimer = holdDuration;
        }
        else
        {
            // Mặc định bắt đầu ở AM và lệch xa 98.5 MHz để người chơi tự chỉnh băng tần + kéo sóng
            _isFMSelected = !targetIsFM;
            _currentFrequency = Mathf.Clamp(initialFrequency, minFrequency, maxFrequency);
        }

        if (frequencySlider != null)
        {
            frequencySlider.SetValueWithoutNotify(_currentFrequency);
        }

        SetControlsInteractable(!IsSolved);

        // Chuyển sang GameState.Cutscene để khóa di chuyển nhân vật
        _switchedToCutscene = false;
        if (GameStateManager.Instance != null && GameStateManager.Instance.CurrentState == GameState.FreeRoam)
        {
            GameStateManager.Instance.ChangeState(GameState.Cutscene);
            _switchedToCutscene = true;
        }

        SetGameObjectActiveSafe(panelRoot, true);
        IsOpen = true;

        RefreshBandVisuals();
        RefreshFrequencyDisplay(force: true);
        RecalculateSignalStrength();
        RefreshSignalMeterVisuals();
        RefreshLockProgressVisuals();

        if (IsSolved)
        {
            SetStatusMessage(SolvedStatusMessage, successStatusColor);
            StopRadioAudio();
        }
        else
        {
            UpdatePromptStatusForCurrentBand();
            StartRadioAudio();
            UpdateRadioAudioMix();
        }
    }

    /// <summary>
    /// Đóng popup mini-game Radio, tắt ngay âm thanh nhiễu sóng và trả lại GameState.FreeRoam.
    /// </summary>
    public void ClosePuzzle()
    {
        if (!IsOpen)
        {
            return;
        }

        StopSolveCoroutine();
        StopRadioAudio();

        _isCompletingSolve = false;
        IsOpen = false;
        LastClosedFrame = Time.frameCount;
        SetGameObjectActiveSafe(panelRoot, false);

        if (_switchedToCutscene && GameStateManager.Instance != null && GameStateManager.Instance.CurrentState == GameState.Cutscene)
        {
            GameStateManager.Instance.ChangeState(GameState.FreeRoam);
        }
        _switchedToCutscene = false;
    }

    // ================= LOGIC DÒ SÓNG & PHẢN HỒI THỜI GIAN THỰC =================

    private void HandleSelectAM()
    {
        if (!IsOpen || IsSolved || _isCompletingSolve) return;
        if (!_isFMSelected) return;

        _isFMSelected = false;
        _holdTimer = 0f;
        PlayUiClickSafe();
        RefreshBandVisuals();
        RecalculateSignalStrength();
        RefreshSignalMeterVisuals();
        RefreshLockProgressVisuals();
        UpdatePromptStatusForCurrentBand();
        UpdateRadioAudioMix();
    }

    private void HandleSelectFM()
    {
        if (!IsOpen || IsSolved || _isCompletingSolve) return;
        if (_isFMSelected) return;

        _isFMSelected = true;
        _holdTimer = 0f;
        PlayUiClickSafe();
        RefreshBandVisuals();
        RecalculateSignalStrength();
        RefreshSignalMeterVisuals();
        RefreshLockProgressVisuals();
        UpdatePromptStatusForCurrentBand();
        UpdateRadioAudioMix();
    }

    private void HandleFrequencySliderChanged(float newFrequency)
    {
        if (!IsOpen || IsSolved || _isCompletingSolve) return;

        _currentFrequency = Mathf.Clamp(newFrequency, minFrequency, maxFrequency);
        RefreshFrequencyDisplay(force: false);
        RecalculateSignalStrength();
        RefreshSignalMeterVisuals();
        UpdateRadioAudioMix();
    }

    private void RecalculateSignalStrength()
    {
        float distance = Mathf.Abs(_currentFrequency - targetFrequency);
        float maxFalloffRange = 4.5f;
        float proximity = Mathf.Clamp01(1f - (distance / maxFalloffRange));

        if (_isFMSelected != targetIsFM)
        {
            // Chọn sai băng tần (AM): tín hiệu luôn thấp <= 0.15f
            _signalStrength = Mathf.Clamp(0.05f + 0.10f * proximity, 0f, 0.15f);
            return;
        }

        // Đúng băng tần (FM): tính độ khớp tín hiệu mượt theo khoảng cách tới 98.5 MHz
        if (distance <= tolerance)
        {
            float insideRatio = 1f - (distance / Mathf.Max(0.01f, tolerance));
            _signalStrength = Mathf.Lerp(0.86f, 1f, insideRatio);
        }
        else
        {
            float outerDistance = distance - tolerance;
            float outerRatio = Mathf.Clamp01(1f - (outerDistance / maxFalloffRange));
            _signalStrength = Mathf.Pow(outerRatio, 1.35f) * 0.85f;
        }
    }

    private void UpdateLockProgressAndAudio(float deltaTime)
    {
        bool isCorrectBand = (_isFMSelected == targetIsFM);
        bool isWithinTolerance = isCorrectBand && Mathf.Abs(_currentFrequency - targetFrequency) <= tolerance;

        if (isWithinTolerance)
        {
            _holdTimer = Mathf.Min(holdDuration, _holdTimer + deltaTime);
            SetStatusMessage(HoldingSignalStatusMessage, signalMidColor);
        }
        else if (_holdTimer > 0f)
        {
            _holdTimer = Mathf.Max(0f, _holdTimer - deltaTime * 2f);
            if (_holdTimer <= 0.001f)
            {
                UpdatePromptStatusForCurrentBand();
            }
        }

        RefreshLockProgressVisuals();
        UpdateRadioAudioMix();

        if (isWithinTolerance && _holdTimer >= holdDuration)
        {
            HandlePuzzleSolved();
        }
    }

    private void HandlePuzzleSolved()
    {
        IsSolved = true;
        _isCompletingSolve = true;
        _holdTimer = holdDuration;

        SetControlsInteractable(false);
        StopRadioAudio();

        RefreshSignalMeterVisuals();
        RefreshLockProgressVisuals();
        SetStatusMessage(SolvedStatusMessage, successStatusColor);

        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.PlaySFX(AudioKeys.SFX_Keypad_Success);
        }

        if (GameStateManager.Instance != null)
        {
            GameStateManager.Instance.SetPuzzleState(SolvedFlagId, true);
            GameStateManager.Instance.SaveGameProgress();
        }

        StopSolveCoroutine();
        _solveCompleteCoroutine = StartCoroutine(AutoCloseAfterSolveRoutine());
    }

    private IEnumerator AutoCloseAfterSolveRoutine()
    {
        yield return new WaitForSecondsRealtime(Mathf.Max(0.2f, postSolveCloseDelay));
        _solveCompleteCoroutine = null;

        Action callback = _onSolvedCallback;
        _onSolvedCallback = null;

        ClosePuzzle();

        OnRadioSolved?.Invoke();
        callback?.Invoke();
    }

    // ================= CẬP NHẬT GIAO DIỆN =================

    private void RefreshBandVisuals()
    {
        if (bandDisplayText != null)
        {
            bandDisplayText.text = _isFMSelected ? "FM" : "AM";
        }

        if (amButtonImage != null)
        {
            amButtonImage.color = _isFMSelected ? inactiveBandButtonColor : activeBandButtonColor;
        }

        if (fmButtonImage != null)
        {
            fmButtonImage.color = _isFMSelected ? activeBandButtonColor : inactiveBandButtonColor;
        }
    }

    private void RefreshFrequencyDisplay(bool force)
    {
        if (frequencyText == null)
        {
            return;
        }

        float rounded = Mathf.Round(_currentFrequency * 10f) * 0.1f;
        if (!force && Mathf.Approximately(rounded, _lastDisplayedFrequency))
        {
            return;
        }

        _lastDisplayedFrequency = rounded;
        frequencyText.text = $"{rounded.ToString("F1", CultureInfo.InvariantCulture)} MHz";
    }

    private void RefreshSignalMeterVisuals()
    {
        if (signalMeterFill == null)
        {
            return;
        }

        signalMeterFill.fillAmount = Mathf.Clamp01(_signalStrength);

        // Chuyển màu mượt Đỏ (0.0) -> Vàng (0.55) -> Xanh lá (1.0)
        if (_signalStrength < 0.55f)
        {
            float t = _signalStrength / 0.55f;
            signalMeterFill.color = Color.Lerp(signalLowColor, signalMidColor, t);
        }
        else
        {
            float t = (_signalStrength - 0.55f) / 0.45f;
            signalMeterFill.color = Color.Lerp(signalMidColor, signalHighColor, t);
        }
    }

    private void RefreshLockProgressVisuals()
    {
        if (lockProgressFill == null)
        {
            return;
        }

        float progress = holdDuration > 0.001f ? Mathf.Clamp01(_holdTimer / holdDuration) : 1f;
        lockProgressFill.fillAmount = progress;
    }

    private void UpdatePromptStatusForCurrentBand()
    {
        if (_isFMSelected != targetIsFM)
        {
            SetStatusMessage(WrongBandStatusMessage, normalStatusColor);
        }
        else
        {
            SetStatusMessage(PromptStatusMessage, normalStatusColor);
        }
    }

    private void SetStatusMessage(string message, Color color)
    {
        if (statusText == null)
        {
            return;
        }

        statusText.text = message;
        statusText.color = color;
    }

    private void SetControlsInteractable(bool interactable)
    {
        if (amButton != null) amButton.interactable = interactable;
        if (fmButton != null) fmButton.interactable = interactable;
        if (frequencySlider != null) frequencySlider.interactable = interactable;
        if (closeButton != null) closeButton.interactable = interactable || IsSolved;
        if (backdropCloseButton != null) backdropCloseButton.interactable = interactable || IsSolved;
    }

    // ================= ÂM THANH NHIỄU SÓNG TỔNG HỢP (PROCEDURAL AUDIO) =================

    private void EnsureAudioSources()
    {
        if (staticAudioSource == null)
        {
            staticAudioSource = GetComponent<AudioSource>();
            if (staticAudioSource == null)
            {
                staticAudioSource = gameObject.AddComponent<AudioSource>();
            }
        }

        ConfigureProceduralAudioSource(staticAudioSource);

        if (_signalToneAudioSource == null)
        {
            _signalToneAudioSource = gameObject.AddComponent<AudioSource>();
            ConfigureProceduralAudioSource(_signalToneAudioSource);
        }
    }

    private static void ConfigureProceduralAudioSource(AudioSource source)
    {
        source.playOnAwake = false;
        source.loop = true;
        source.spatialBlend = 0f;
        source.volume = 0f;
    }

    private void EnsureProceduralClipsCreated()
    {
        const int sampleRate = 22050;

        if (_proceduralStaticClip == null)
        {
            int sampleCount = sampleRate * 2; // 2 giây lặp vòng mượt
            float[] samples = new float[sampleCount];
            System.Random rng = new System.Random(1985);
            float lpState = 0f;
            float hpPrev = 0f;

            for (int i = 0; i < sampleCount; i++)
            {
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                // Lọc thông dải đơn giản để nghe giống tiếng rè radio cổ thay vì white noise gắt
                lpState += 0.28f * (white - lpState);
                float bandSample = lpState - hpPrev * 0.65f;
                hpPrev = lpState;

                // Thêm lách tách nhẹ ngẫu nhiên
                if (rng.NextDouble() < 0.0018)
                {
                    bandSample += (float)(rng.NextDouble() * 0.9 - 0.45);
                }

                samples[i] = Mathf.Clamp(bandSample * 0.65f, -1f, 1f);
            }

            // Crossfade nhẹ 256 mẫu đầu-cuối để vòng lặp không bị tiếng "tách"
            const int fadeSamples = 256;
            for (int i = 0; i < fadeSamples; i++)
            {
                float t = i / (float)fadeSamples;
                samples[i] = Mathf.Lerp(samples[sampleCount - fadeSamples + i], samples[i], t);
            }

            _proceduralStaticClip = AudioClip.Create("ProceduralRadioStatic", sampleCount, 1, sampleRate, false);
            _proceduralStaticClip.SetData(samples, 0);
        }

        if (_proceduralToneClip == null)
        {
            int sampleCount = sampleRate; // 1 giây chẵn chu kỳ sin (520Hz + họa âm nhẹ 1040Hz)
            float[] samples = new float[sampleCount];
            const float baseFreq = 520f;
            const float twoPi = Mathf.PI * 2f;

            for (int i = 0; i < sampleCount; i++)
            {
                float t = i / (float)sampleRate;
                float carrier = Mathf.Sin(twoPi * baseFreq * t) * 0.72f
                              + Mathf.Sin(twoPi * (baseFreq * 2f) * t) * 0.16f;
                // Điều biên chậm 2Hz tạo cảm giác tín hiệu phát thanh đang bắt sóng
                float mod = 0.85f + 0.15f * Mathf.Sin(twoPi * 2f * t);
                samples[i] = carrier * mod * 0.55f;
            }

            _proceduralToneClip = AudioClip.Create("ProceduralRadioCarrier", sampleCount, 1, sampleRate, false);
            _proceduralToneClip.SetData(samples, 0);
        }
    }

    private void StartRadioAudio()
    {
        EnsureAudioSources();
        EnsureProceduralClipsCreated();

        if (staticAudioSource != null)
        {
            staticAudioSource.clip = _proceduralStaticClip;
            if (!staticAudioSource.isPlaying)
            {
                staticAudioSource.Play();
            }
        }

        if (_signalToneAudioSource != null)
        {
            _signalToneAudioSource.clip = _proceduralToneClip;
            if (!_signalToneAudioSource.isPlaying)
            {
                _signalToneAudioSource.Play();
            }
        }
    }

    private void UpdateRadioAudioMix()
    {
        if (!IsOpen || IsSolved || _isCompletingSolve)
        {
            return;
        }

        float sfxScale = 1f;
        if (AudioManager.Instance != null)
        {
            sfxScale = AudioManager.Instance.IsMuted
                ? 0f
                : Mathf.Clamp01(AudioManager.Instance.MasterVolume * AudioManager.Instance.SfxVolume);
        }

        if (staticAudioSource != null)
        {
            float staticVol = Mathf.Lerp(maxStaticVolume, minStaticVolume, _signalStrength);
            staticAudioSource.volume = staticVol * sfxScale;
        }

        if (_signalToneAudioSource != null)
        {
            float toneFactor = Mathf.Clamp01((_signalStrength - 0.5f) / 0.5f);
            _signalToneAudioSource.volume = (toneFactor * maxSignalToneVolume) * sfxScale;
        }
    }

    private void StopRadioAudio()
    {
        if (staticAudioSource != null)
        {
            staticAudioSource.Stop();
            staticAudioSource.volume = 0f;
        }

        if (_signalToneAudioSource != null)
        {
            _signalToneAudioSource.Stop();
            _signalToneAudioSource.volume = 0f;
        }
    }

    // ================= ĐĂNG KÝ LISTENER & TIỆN ÍCH =================

    private void RegisterUIListeners()
    {
        if (_areListenersRegistered) return;

        if (amButton != null) amButton.onClick.AddListener(HandleSelectAM);
        if (fmButton != null) fmButton.onClick.AddListener(HandleSelectFM);
        if (frequencySlider != null) frequencySlider.onValueChanged.AddListener(HandleFrequencySliderChanged);
        if (closeButton != null) closeButton.onClick.AddListener(HandleCloseButtonClicked);
        if (backdropCloseButton != null) backdropCloseButton.onClick.AddListener(HandleCloseButtonClicked);

        _areListenersRegistered = true;
    }

    private void UnregisterUIListeners()
    {
        if (!_areListenersRegistered) return;

        if (amButton != null) amButton.onClick.RemoveListener(HandleSelectAM);
        if (fmButton != null) fmButton.onClick.RemoveListener(HandleSelectFM);
        if (frequencySlider != null) frequencySlider.onValueChanged.RemoveListener(HandleFrequencySliderChanged);
        if (closeButton != null) closeButton.onClick.RemoveListener(HandleCloseButtonClicked);
        if (backdropCloseButton != null) backdropCloseButton.onClick.RemoveListener(HandleCloseButtonClicked);

        _areListenersRegistered = false;
    }

    private void HandleCloseButtonClicked()
    {
        if (_isCompletingSolve)
        {
            return;
        }

        PlayUiClickSafe();
        ClosePuzzle();
    }

    private void StopSolveCoroutine()
    {
        if (_solveCompleteCoroutine != null)
        {
            StopCoroutine(_solveCompleteCoroutine);
            _solveCompleteCoroutine = null;
        }
    }

    private static void PlayUiClickSafe()
    {
        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.PlaySFX(AudioKeys.SFX_UI_Click);
        }
    }

    private static void SetGameObjectActiveSafe(GameObject target, bool active)
    {
        if (target != null && target.activeSelf != active)
        {
            target.SetActive(active);
        }
    }

    private static bool WasEscapeKeyPressed()
    {
#if ENABLE_INPUT_SYSTEM
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
        {
            return true;
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(KeyCode.Escape))
        {
            return true;
        }
#endif
        return false;
    }
}
