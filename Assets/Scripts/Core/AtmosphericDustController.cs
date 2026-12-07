using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Điều khiển hệ thống hạt bụi 2D lơ lửng (Atmospheric Dust VFX) chuẩn URP 2D (0-GC, tối ưu PC & Mobile):
/// - Cache sẵn EmissionModule và NoiseModule trong Awake(), tuyệt đối không dùng Update().
/// - Tự điều chỉnh mật độ & độ nhiễu gió theo bối cảnh Trong nhà / Ngoài trời.
/// - Ẩn/xóa sạch hạt ngay lập tức khi vào màn hình đen Bad Ending hoặc MainMenu.
/// </summary>
public class AtmosphericDustController : MonoBehaviour
{
    private const string MainMenuSceneName = "MainMenu";

    /// <summary>Singleton gọn nhẹ theo vòng đời Scene hiện tại.</summary>
    public static AtmosphericDustController Instance { get; private set; }

    [Header("Tham chiếu ParticleSystem (0-GC)")]
    [Tooltip("ParticleSystem phát hạt bụi lơ lửng (đặt làm con Main Camera). Để trống sẽ tự cache trong Awake().")]
    [SerializeField] private ParticleSystem dustParticleSystem;

    [Header("Thông số Trong nhà vs. Ngoài trời")]
    [Tooltip("Tốc độ phát hạt khi ở trong nhà (bụi bay lững lờ mật độ vừa).")]
    [Min(0f)]
    [SerializeField] private float indoorEmissionRate = 14f;

    [Tooltip("Tốc độ phát hạt khi ở ngoài trời (ít hạt hơn).")]
    [Min(0f)]
    [SerializeField] private float outdoorEmissionRate = 6f;

    [Tooltip("Độ nhiễu chuyển động (Noise Strength) trong nhà.")]
    [Min(0f)]
    [SerializeField] private float indoorNoiseStrength = 0.22f;

    [Tooltip("Độ nhiễu gió (Noise Strength) ngoài trời để hạt trôi nhanh hơn theo gió.")]
    [Min(0f)]
    [SerializeField] private float outdoorNoiseStrength = 0.55f;

    // Cache sẵn module 1 lần trong Awake() để thao tác 0-GC
    private ParticleSystem.EmissionModule _emissionModule;
    private ParticleSystem.NoiseModule _noiseModule;
    private bool _hasCachedModules;
    private bool _isOutdoor;
    private bool _isVisible = true;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("[AtmosphericDustController] Phát hiện bản sao trùng lặp trong Scene, tự động hủy bản thừa.");
            Destroy(gameObject);
            return;
        }

        Instance = this;
        CacheModules();
    }

    private void Start()
    {
        // Tự ẩn sạch hạt bụi nếu đang ở MainMenu
        if (string.Equals(SceneManager.GetActiveScene().name, MainMenuSceneName, System.StringComparison.OrdinalIgnoreCase))
        {
            SetVisible(false, clearImmediately: true);
        }
        else
        {
            SetEnvironmentMode(_isOutdoor);
        }
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    // ================= API CÔNG KHAI =================

    /// <summary>
    /// Chỉnh mật độ phát hạt và độ nhiễu gió theo môi trường:
    /// trong nhà (bụi bay chậm mật độ vừa) <-> ngoài trời (ít hạt hơn, trôi nhanh hơn theo gió).
    /// </summary>
    public void SetEnvironmentMode(bool isOutdoor)
    {
        _isOutdoor = isOutdoor;
        if (!_hasCachedModules)
        {
            CacheModules();
            if (!_hasCachedModules) return;
        }

        float targetRate = isOutdoor ? outdoorEmissionRate : indoorEmissionRate;
        float targetNoise = isOutdoor ? outdoorNoiseStrength : indoorNoiseStrength;

        _emissionModule.rateOverTime = targetRate;
        _noiseModule.strength = targetNoise;
    }

    /// <summary>
    /// Bật/tắt phát hạt bụi (xóa ngay toàn bộ hạt cũ nếu clearImmediately = true, dùng cho màn hình đen Bad Ending / MainMenu).
    /// </summary>
    public void SetVisible(bool visible, bool clearImmediately = false)
    {
        _isVisible = visible;
        if (!_hasCachedModules)
        {
            CacheModules();
            if (!_hasCachedModules) return;
        }

        _emissionModule.enabled = visible;

        if (!visible)
        {
            if (clearImmediately)
            {
                dustParticleSystem.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
            else
            {
                dustParticleSystem.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
            return;
        }

        if (!dustParticleSystem.isPlaying)
        {
            dustParticleSystem.Play(true);
        }
    }

    private void CacheModules()
    {
        if (dustParticleSystem == null)
        {
            dustParticleSystem = GetComponent<ParticleSystem>();
        }

        if (dustParticleSystem == null)
        {
            _hasCachedModules = false;
            return;
        }

        _emissionModule = dustParticleSystem.emission;
        _noiseModule = dustParticleSystem.noise;
        _hasCachedModules = true;
    }
}
