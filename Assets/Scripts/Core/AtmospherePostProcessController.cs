using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Điều khiển hậu kỳ URP 2D (Vignette, Film Grain, Color Adjustments) phong cách Detention:
/// - Dùng bản sao runtime globalVolume.profile trong Awake() để không làm bẩn sharedProfile gốc trong Editor.
/// - Chuyển mượt giữa trạng thái Bình thường (Có điện) và Cúp điện (Power Outage) trong ~0.6s (0-GC, chỉ chạy khi cần).
/// - Hỗ trợ hiệu ứng chớp tắt đèn (TriggerPowerFlicker) và tự đồng bộ theo cờ trạng thái khi khởi chạy hoặc Load Save.
/// - Không ảnh hưởng tới các Canvas uGUI chế độ Screen Space - Overlay.
/// </summary>
public class AtmospherePostProcessController : MonoBehaviour
{
    private const string FlagNhanChiaKhoaKho = "Nhan_Chia_Khoa_Kho";
    private const string FlagKhamPhaBietThu = "Kham_Pha_Biet_Thu";
    private const float StopEpsilon = 0.001f;

    /// <summary>Singleton gọn nhẹ theo vòng đời Scene hiện tại.</summary>
    public static AtmospherePostProcessController Instance { get; private set; }

    [Header("Tham chiếu URP Volume")]
    [Tooltip("Global Volume chứa PP_Detention_Ch1.asset. Nếu để trống sẽ tự cache từ cùng GameObject trong Awake().")]
    [SerializeField] private Volume globalVolume;

    [Tooltip("HudEnvironmentTintController tự đổi sắc độ chữ HUD khi cúp điện / có điện lại. Để trống sẽ dùng Instance.")]
    [SerializeField] private HudEnvironmentTintController hudEnvironmentTint;

    [Header("Trạng thái Bình thường (Có điện)")]
    [Tooltip("Độ phơi sáng hậu kỳ khi có điện bình thường.")]
    [SerializeField] private float normalPostExposure = -0.15f;

    [Tooltip("Cường độ tối viền (Vignette) khi có điện bình thường.")]
    [Range(0f, 1f)]
    [SerializeField] private float normalVignetteIntensity = 0.36f;

    [Tooltip("Độ bão hòa màu (Saturation) khi có điện bình thường.")]
    [Range(-100f, 100f)]
    [SerializeField] private float normalSaturation = -20f;

    [Tooltip("Độ tương phản (Contrast) phong cách Detention.")]
    [Range(-100f, 100f)]
    [SerializeField] private float normalContrast = 10f;

    [Tooltip("Cường độ nhiễu phim (Film Grain) khi có điện bình thường.")]
    [Range(0f, 1f)]
    [SerializeField] private float normalFilmGrain = 0.22f;

    [Header("Trạng thái Cúp điện (Power Outage)")]
    [Tooltip("Độ phơi sáng hậu kỳ khi mất điện.")]
    [SerializeField] private float outagePostExposure = -0.65f;

    [Tooltip("Cường độ tối viền (Vignette) khi mất điện.")]
    [Range(0f, 1f)]
    [SerializeField] private float outageVignetteIntensity = 0.54f;

    [Tooltip("Độ bão hòa màu (Saturation) khi mất điện.")]
    [Range(-100f, 100f)]
    [SerializeField] private float outageSaturation = -35f;

    [Tooltip("Cường độ nhiễu phim (Film Grain) khi mất điện.")]
    [Range(0f, 1f)]
    [SerializeField] private float outageFilmGrain = 0.32f;

    [Header("Tốc độ chuyển đổi (Zero GC)")]
    [Tooltip("Thời gian chuyển mượt giữa trạng thái Có điện <-> Cúp điện (giây thực tế unscaled).")]
    [Min(0.05f)]
    [SerializeField] private float transitionDuration = 0.6f;

    /// <summary>True nếu hiệu ứng hậu kỳ đang ở cấu hình Cúp điện.</summary>
    public bool IsPowerOutageState => _isPowerOutage;

    // 3 override URP được cache sẵn 1 lần duy nhất trong Awake() — không bao giờ gọi TryGet trong Update()
    private Vignette _vignette;
    private FilmGrain _filmGrain;
    private ColorAdjustments _colorAdjustments;
    private GameStateManager _subscribedGameState;

    // Trạng thái nội suy mục tiêu (0-GC)
    private bool _isPowerOutage;
    private bool _isTransitioning;
    private float _transitionElapsed;
    private float _transitionLength;

    private float _startPostExposure;
    private float _startVignette;
    private float _startSaturation;
    private float _startFilmGrain;

    private float _currentPostExposure;
    private float _currentVignette;
    private float _currentSaturation;
    private float _currentFilmGrain;

    private float _targetPostExposure;
    private float _targetVignette;
    private float _targetSaturation;
    private float _targetFilmGrain;

    // Trạng thái chớp tắt đèn ngắn (0-GC)
    private bool _isFlickering;
    private float _flickerElapsed;
    private float _flickerDuration;
    private float _flickerExposureOffset;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("[AtmospherePostProcessController] Phát hiện bản sao trùng lặp trong Scene, tự động hủy bản thừa.");
            Destroy(gameObject);
            return;
        }

        Instance = this;
        InitializeRuntimeProfile();
    }

    private void OnEnable()
    {
        TrySubscribeGameState();
    }

    private void Start()
    {
        TrySubscribeGameState();
        SyncFromGameState(instant: true);
    }

    private void OnDisable()
    {
        UnsubscribeGameState();
    }

    private void OnDestroy()
    {
        UnsubscribeGameState();
        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void Update()
    {
        // Dừng xử lý hoàn toàn khi đã đạt giá trị đích và không có hiệu ứng chớp tắt (0-GC, 0 CPU thừa)
        if (!_isTransitioning && !_isFlickering)
        {
            return;
        }

        float dt = Time.unscaledDeltaTime;

        if (_isTransitioning)
        {
            _transitionElapsed += dt;
            float t = _transitionLength > 0.0001f ? Mathf.Clamp01(_transitionElapsed / _transitionLength) : 1f;
            float smoothT = t * t * (3f - 2f * t);

            _currentPostExposure = Mathf.Lerp(_startPostExposure, _targetPostExposure, smoothT);
            _currentVignette = Mathf.Lerp(_startVignette, _targetVignette, smoothT);
            _currentSaturation = Mathf.Lerp(_startSaturation, _targetSaturation, smoothT);
            _currentFilmGrain = Mathf.Lerp(_startFilmGrain, _targetFilmGrain, smoothT);

            if (t >= 1f
                || (Mathf.Abs(_currentPostExposure - _targetPostExposure) <= StopEpsilon
                    && Mathf.Abs(_currentVignette - _targetVignette) <= StopEpsilon
                    && Mathf.Abs(_currentSaturation - _targetSaturation) <= StopEpsilon
                    && Mathf.Abs(_currentFilmGrain - _targetFilmGrain) <= StopEpsilon))
            {
                _currentPostExposure = _targetPostExposure;
                _currentVignette = _targetVignette;
                _currentSaturation = _targetSaturation;
                _currentFilmGrain = _targetFilmGrain;
                _isTransitioning = false;
            }
        }

        if (_isFlickering)
        {
            _flickerElapsed += dt;
            if (_flickerElapsed >= _flickerDuration)
            {
                _isFlickering = false;
                _flickerExposureOffset = 0f;
            }
            else
            {
                float progress = _flickerElapsed / _flickerDuration;
                // Dao động 4–5 nhịp chớp tắt mạnh ở đầu rồi tắt dần tự nhiên về 0
                float wave = Mathf.Sin(progress * Mathf.PI * 9f) * 0.65f + Mathf.Sin(progress * Mathf.PI * 17f) * 0.35f;
                float decay = 1f - progress;
                _flickerExposureOffset = wave * decay * 0.55f;
            }
        }

        ApplyOverrides();
    }

    // ================= API CÔNG KHAI =================

    /// <summary>
    /// Chuyển mượt trạng thái hậu kỳ giữa Có điện (false) và Cúp điện (true) trong ~0.6s (hoặc tức thì nếu instant = true).
    /// </summary>
    public void SetPowerOutageState(bool isPowerOutage, bool instant = false)
    {
        _isPowerOutage = isPowerOutage;

        // Đồng bộ sắc độ chữ HUD không khung (Thanh mục tiêu + Gợi ý [E]) theo trạng thái cúp điện
        HudEnvironmentTintController hudTint = hudEnvironmentTint != null ? hudEnvironmentTint : HudEnvironmentTintController.Instance;
        hudTint?.SetPowerOutageState(isPowerOutage, instant);

        _targetPostExposure = isPowerOutage ? outagePostExposure : normalPostExposure;
        _targetVignette = isPowerOutage ? outageVignetteIntensity : normalVignetteIntensity;
        _targetSaturation = isPowerOutage ? outageSaturation : normalSaturation;
        _targetFilmGrain = isPowerOutage ? outageFilmGrain : normalFilmGrain;

        if (instant || transitionDuration <= 0.001f)
        {
            _currentPostExposure = _targetPostExposure;
            _currentVignette = _targetVignette;
            _currentSaturation = _targetSaturation;
            _currentFilmGrain = _targetFilmGrain;
            _isTransitioning = false;
            ApplyOverrides();
            return;
        }

        _startPostExposure = _currentPostExposure;
        _startVignette = _currentVignette;
        _startSaturation = _currentSaturation;
        _startFilmGrain = _currentFilmGrain;
        _transitionElapsed = 0f;
        _transitionLength = Mathf.Max(0.05f, transitionDuration);
        _isTransitioning = true;
    }

    /// <summary>
    /// Tạo hiệu ứng chớp tắt đèn ngắn (dao động postExposure vài nhịp) khi vừa xảy ra cúp điện hoặc vừa đóng cầu chì.
    /// </summary>
    public void TriggerPowerFlicker(float duration = 0.75f)
    {
        if (duration <= 0.01f)
        {
            _isFlickering = false;
            _flickerExposureOffset = 0f;
            ApplyOverrides();
            return;
        }

        _isFlickering = true;
        _flickerElapsed = 0f;
        _flickerDuration = duration;
        _flickerExposureOffset = 0f;
    }

    /// <summary>
    /// Đọc đúng cờ trạng thái cúp điện / đã sửa cầu chì từ GameStateManager (qua nguồn chân lý PowerOutageLightingController)
    /// để đồng bộ hậu kỳ khi khởi chạy Scene hoặc tải lại file Save.
    /// </summary>
    public void SyncFromGameState(bool instant = true)
    {
        bool isOutage = EvaluateCurrentPowerOutageState();
        SetPowerOutageState(isOutage, instant);
    }

    // ================= KHỞI TẠO RUNTIME PROFILE & ĐỒNG BỘ SAVE/LOAD =================

    private void InitializeRuntimeProfile()
    {
        if (globalVolume == null)
        {
            globalVolume = GetComponent<Volume>();
        }

        if (globalVolume != null)
        {
            // Lấy bản sao runtime qua globalVolume.profile để tuyệt đối không sửa trực tiếp asset sharedProfile gốc
            VolumeProfile runtimeProfile = globalVolume.profile;
            if (runtimeProfile != null)
            {
                runtimeProfile.TryGet(out _vignette);
                runtimeProfile.TryGet(out _filmGrain);
                runtimeProfile.TryGet(out _colorAdjustments);
            }
        }

        _currentPostExposure = normalPostExposure;
        _currentVignette = normalVignetteIntensity;
        _currentSaturation = normalSaturation;
        _currentFilmGrain = normalFilmGrain;

        _targetPostExposure = normalPostExposure;
        _targetVignette = normalVignetteIntensity;
        _targetSaturation = normalSaturation;
        _targetFilmGrain = normalFilmGrain;

        ApplyOverrides();
    }

    private void ApplyOverrides()
    {
        if (_colorAdjustments != null)
        {
            _colorAdjustments.postExposure.value = _currentPostExposure + _flickerExposureOffset;
            _colorAdjustments.saturation.value = _currentSaturation;
            _colorAdjustments.contrast.value = normalContrast;
        }

        if (_vignette != null)
        {
            _vignette.intensity.value = _currentVignette;
        }

        if (_filmGrain != null)
        {
            _filmGrain.intensity.value = _currentFilmGrain;
        }
    }

    private static bool EvaluateCurrentPowerOutageState()
    {
        // Ưu tiên nguồn chân lý duy nhất của PowerOutageLightingController nếu có trong Scene
        if (PowerOutageLightingController.Instance != null)
        {
            return PowerOutageLightingController.Instance.IsCurrentlyInPowerOutage();
        }

        if (GameStateManager.Instance != null)
        {
            bool hasFixedFuseBox = GameStateManager.Instance.GetPuzzleState(Chapter1Director.FlagDaSuaCauChi)
                                   || GameStateManager.Instance.GetPuzzleState(FuseBoxUIController.SolvedFlagId);
            if (hasFixedFuseBox)
            {
                return false;
            }

            bool hasCompletedNight1 = GameStateManager.Instance.GetPuzzleState(Chapter1Director.FlagDaHoanThanhDem1)
                                      || GameStateManager.Instance.GetPuzzleState(FlagKhamPhaBietThu);
            if (hasCompletedNight1)
            {
                return false;
            }

            if (GameStateManager.Instance.GetPuzzleState(FlagNhanChiaKhoaKho))
            {
                return true;
            }
        }

        return false;
    }

    private void TrySubscribeGameState()
    {
        GameStateManager gsm = GameStateManager.Instance;
        if (gsm == null || _subscribedGameState == gsm)
        {
            return;
        }

        UnsubscribeGameState();
        _subscribedGameState = gsm;
        _subscribedGameState.OnSaveLoaded += HandleSaveLoaded;
        _subscribedGameState.OnBoolPuzzleStateChanged += HandleBoolFlagChanged;
    }

    private void UnsubscribeGameState()
    {
        if (_subscribedGameState != null)
        {
            _subscribedGameState.OnSaveLoaded -= HandleSaveLoaded;
            _subscribedGameState.OnBoolPuzzleStateChanged -= HandleBoolFlagChanged;
            _subscribedGameState = null;
        }
    }

    private void HandleSaveLoaded()
    {
        SyncFromGameState(instant: true);
    }

    private void HandleBoolFlagChanged(string puzzleId, bool state)
    {
        // Tự đồng bộ mượt khi các cờ liên quan đến cúp điện / cầu chì thay đổi
        if (string.Equals(puzzleId, Chapter1Director.FlagDaSuaCauChi, System.StringComparison.OrdinalIgnoreCase)
            || string.Equals(puzzleId, FuseBoxUIController.SolvedFlagId, System.StringComparison.OrdinalIgnoreCase)
            || string.Equals(puzzleId, FlagNhanChiaKhoaKho, System.StringComparison.OrdinalIgnoreCase)
            || string.Equals(puzzleId, Chapter1Director.FlagDaHoanThanhDem1, System.StringComparison.OrdinalIgnoreCase))
        {
            SyncFromGameState(instant: false);
        }
    }
}
