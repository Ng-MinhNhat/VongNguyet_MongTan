using TMPro;
using UnityEngine;

/// <summary>
/// Tự động đổi sắc độ chữ cho các HUD tối giản không khung (Thanh mục tiêu + Gợi ý tương tác [E])
/// theo môi trường thực tế (Ngoài trời / Trong nhà có điện / Cúp điện) với chuyển màu mượt 0-GC (~0.45s).
/// </summary>
public class HudEnvironmentTintController : MonoBehaviour
{
    private const float ColorEpsilon = 0.002f;

    /// <summary>Singleton gọn nhẹ theo vòng đời Scene hiện tại.</summary>
    public static HudEnvironmentTintController Instance { get; private set; }

    [Header("Danh sách chữ HUD đồng bộ màu (0-GC)")]
    [Tooltip("Các TMP_Text sẽ tự đổi màu theo môi trường (Thanh mục tiêu trên HUD & Chữ gợi ý tương tác [E]).")]
    [SerializeField] private TMP_Text[] targetTexts;

    [Header("Bảng màu thích ứng môi trường")]
    [Tooltip("Màu chữ khi ở Ngoài trời mưa gió — trắng sương lạnh (#D8E4EE).")]
    [SerializeField] private Color outdoorTextColor = new Color(216f / 255f, 228f / 255f, 238f / 255f, 1f);

    [Tooltip("Màu chữ khi ở Trong nhà có điện — kem ngà ấm (#EBE2D0).")]
    [SerializeField] private Color indoorLitTextColor = new Color(235f / 255f, 226f / 255f, 208f / 255f, 1f);

    [Tooltip("Màu chữ khi Cúp điện / Phòng tối sâu — vàng ấm dịu hạ chói (#D6C4A0).")]
    [SerializeField] private Color powerOutageTextColor = new Color(214f / 255f, 196f / 255f, 160f / 255f, 1f);

    [Header("Tốc độ chuyển màu mượt")]
    [Tooltip("Thời gian chuyển mượt sắc độ chữ (giây thực tế unscaled, mặc định 0.45s).")]
    [Min(0.05f)]
    [SerializeField] private float transitionDuration = 0.45f;

    private bool _isOutdoor;
    private bool _isPowerOutage;
    private bool _isTransitioning;
    private float _elapsed;
    private Color _startColor;
    private Color _currentColor;
    private Color _targetColor;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("[HudEnvironmentTintController] Phát hiện bản sao trùng lặp trong Scene, tự động hủy bản thừa.");
            Destroy(gameObject);
            return;
        }

        Instance = this;
        _currentColor = indoorLitTextColor;
        _targetColor = indoorLitTextColor;
        ApplyColorToTargets(_currentColor);
    }

    private void Start()
    {
        // Đồng bộ tức thì màu sắc ban đầu theo trạng thái phòng & cúp điện hiện có
        bool isOutage = AtmospherePostProcessController.Instance != null
            ? AtmospherePostProcessController.Instance.IsPowerOutageState
            : (PowerOutageLightingController.Instance != null && PowerOutageLightingController.Instance.IsCurrentlyInPowerOutage());

        SetEnvironmentTint(_isOutdoor, isOutage, instant: true);
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void Update()
    {
        // Chỉ chạy khi màu đích khác màu hiện tại — 0-GC, 0 CPU thừa khi đã đạt màu đích
        if (!_isTransitioning)
        {
            return;
        }

        _elapsed += Time.unscaledDeltaTime;
        float t = transitionDuration > 0.001f ? Mathf.Clamp01(_elapsed / transitionDuration) : 1f;
        _currentColor = Color.Lerp(_startColor, _targetColor, t);
        ApplyColorToTargets(_currentColor);

        if (t >= 1f || IsColorClose(_currentColor, _targetColor))
        {
            _currentColor = _targetColor;
            ApplyColorToTargets(_currentColor);
            _isTransitioning = false;
        }
    }

    // ================= API CÔNG KHAI =================

    /// <summary>
    /// Đặt sắc độ chữ HUD theo môi trường: ưu tiên màu Cúp điện khi mất điện trong nhà,
    /// ngược lại chọn màu Ngoài trời hoặc Trong nhà có điện.
    /// </summary>
    public void SetEnvironmentTint(bool isOutdoor, bool isPowerOutage, bool instant = false)
    {
        _isOutdoor = isOutdoor;
        _isPowerOutage = isPowerOutage;

        Color resolvedTarget = (isPowerOutage && !isOutdoor)
            ? powerOutageTextColor
            : (isOutdoor ? outdoorTextColor : indoorLitTextColor);

        if (instant || transitionDuration <= 0.001f || IsColorClose(_currentColor, resolvedTarget))
        {
            _currentColor = resolvedTarget;
            _targetColor = resolvedTarget;
            _isTransitioning = false;
            ApplyColorToTargets(_currentColor);
            return;
        }

        if (IsColorClose(_targetColor, resolvedTarget) && _isTransitioning)
        {
            return;
        }

        _startColor = _currentColor;
        _targetColor = resolvedTarget;
        _elapsed = 0f;
        _isTransitioning = true;
    }

    /// <summary>Cập nhật nhanh riêng trạng thái Cúp điện trong khi giữ nguyên trạng thái Ngoài trời / Trong nhà.</summary>
    public void SetPowerOutageState(bool isPowerOutage, bool instant = false)
    {
        SetEnvironmentTint(_isOutdoor, isPowerOutage, instant);
    }

    private void ApplyColorToTargets(Color color)
    {
        if (targetTexts == null)
        {
            return;
        }

        for (int i = 0; i < targetTexts.Length; i++)
        {
            TMP_Text txt = targetTexts[i];
            if (txt != null)
            {
                txt.color = color;
            }
        }
    }

    private static bool IsColorClose(Color a, Color b)
    {
        return Mathf.Abs(a.r - b.r) <= ColorEpsilon
               && Mathf.Abs(a.g - b.g) <= ColorEpsilon
               && Mathf.Abs(a.b - b.b) <= ColorEpsilon
               && Mathf.Abs(a.a - b.a) <= ColorEpsilon;
    }
}
