using UnityEngine;
using UnityEngine.Rendering.Universal;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Điều khiển đèn pin 2D gắn trên MainCharacter (URP Light 2D) theo phong cách Detention:
/// - Quản lý 2 nguồn sáng con: beamLight (hình nón lia mượt theo hướng SpriteRenderer.flipX) và haloLight (360° dịu quanh thân).
/// - Hiệu ứng nhấp nháy nhẹ bằng Mathf.PerlinNoise (tùy chọn, 0-GC).
/// - Hỗ trợ bật/tắt thủ công bằng phím F khi đang trong trạng thái cúp điện (tự bỏ qua khi mở Dialogue / Inventory / Pause / Mini-game).
/// - Tuyệt đối không gọi Find() hay GetComponent() trong Update().
/// </summary>
public class PlayerFlashlightController : MonoBehaviour
{
    private const float FacingRightAngleZ = -90f;
    private const float FacingLeftAngleZ = 90f;

    [Header("Nguồn sáng đèn pin (URP Light 2D)")]
    [Tooltip("Object cha FlashlightRig chứa 2 đèn con (dùng để bật/tắt gọn toàn bộ cụm đèn pin).")]
    [SerializeField] private GameObject flashlightRig;

    [Tooltip("Point Light 2D hình nón chiếu về phía trước mặt nhân vật.")]
    [SerializeField] private Light2D beamLight;

    [Tooltip("Point Light 2D tròn 360° bán kính nhỏ chiếu dịu quanh người nhân vật để lưng/chân không bị đen kịt.")]
    [SerializeField] private Light2D haloLight;

    [Header("Đồng bộ hướng nhìn MainCharacter")]
    [Tooltip("SpriteRenderer của MainCharacter dùng để đọc flipX. Để trống sẽ tự cache 1 lần duy nhất trong Awake().")]
    [SerializeField] private SpriteRenderer characterSpriteRenderer;

    [Tooltip("Bật (true) nếu ảnh gốc của nhân vật quay mặt sang phải (khớp PlayerController.spriteDefaultFacesRight).")]
    [SerializeField] private bool spriteDefaultFacesRight = true;

    [Tooltip("Tốc độ xoay mượt chùm đèn khi nhân vật quay đầu (Mathf.LerpAngle kiểu Detention).")]
    [SerializeField] private float beamRotateSpeed = 12f;

    [Tooltip("Khoảng lệch ngang localPosition.x của FlashlightRig theo phía tay cầm đèn pin (+X khi quay phải, -X khi quay trái).")]
    [SerializeField] private float rigHandOffsetX = 0.35f;

    [Header("Hiệu ứng nhấp nháy nhẹ (0-GC)")]
    [Tooltip("Bật để tạo độ rung cường độ rất nhẹ bằng PerlinNoise tăng không khí rùng rợn.")]
    [SerializeField] private bool enableSubtleFlicker = true;

    [Tooltip("Biên độ nhấp nháy cường độ ánh sáng (nên giữ nhỏ từ 0.04 đến 0.10 để không gây mỏi mắt).")]
    [Range(0f, 0.2f)]
    [SerializeField] private float flickerAmplitude = 0.06f;

    [Tooltip("Tốc độ biến thiên PerlinNoise cho hiệu ứng nhấp nháy.")]
    [SerializeField] private float flickerSpeed = 6.5f;

    /// <summary>Đèn pin hiện đang bật sáng hay không.</summary>
    public bool IsFlashlightActive => _isFlashlightActive;

    // Cache Transform FlashlightRig, cường độ gốc & góc xoay hiện tại trong Awake() để không sinh GC trong Update()
    private Transform _flashlightRigTransform;
    private float _baseBeamIntensity = 1.45f;
    private float _baseHaloIntensity = 0.55f;
    private float _intensityMultiplier = 1f;
    private float _currentBeamAngleZ = FacingRightAngleZ;
    private float _flickerSeed;
    private bool _isFlashlightActive;
    private bool _isOutageToggleAllowed;

    private void Awake()
    {
        if (flashlightRig != null)
        {
            _flashlightRigTransform = flashlightRig.transform;
            // Nếu người dùng đã tinh chỉnh độ lệch ngang X trên FlashlightRig trong Scene -> ưu tiên lấy giá trị tuyệt đối đó
            float initialAbsX = Mathf.Abs(_flashlightRigTransform.localPosition.x);
            if (initialAbsX > 0.01f)
            {
                rigHandOffsetX = initialAbsX;
            }
        }

        if (characterSpriteRenderer == null)
        {
            characterSpriteRenderer = GetComponent<SpriteRenderer>();
            if (characterSpriteRenderer == null)
            {
                characterSpriteRenderer = GetComponentInChildren<SpriteRenderer>(true);
            }
        }

        if (beamLight != null)
        {
            _baseBeamIntensity = beamLight.intensity;
        }

        if (haloLight != null)
        {
            _baseHaloIntensity = haloLight.intensity;
        }

        _flickerSeed = Random.Range(0f, 100f);
        _currentBeamAngleZ = GetTargetBeamAngleZ();

        // Mặc định tắt đèn pin khi khởi chạy (PowerOutageLightingController sẽ bật khi bước vào Đêm 1 cúp điện)
        ApplyRigActiveState(false);
    }

    private void Update()
    {
        // 1. Cho phép bật/tắt đèn pin bằng phím T (PCInputBindings.FlashlightKey) CHỈ KHI đang cúp điện và không bị UI/Hội thoại/Cutscene chặn
        if (_isOutageToggleAllowed && !IsAnyBlockingUIActive() && WasToggleKeyPressed())
        {
            SetFlashlightActive(!_isFlashlightActive);
        }

        // Thoát sớm khi đèn pin đang tắt để tiết kiệm hoàn toàn CPU
        if (!_isFlashlightActive)
        {
            return;
        }

        // 2. Xoay mượt chùm sáng beamLight theo hướng nhìn SpriteRenderer.flipX bằng Mathf.LerpAngle
        UpdateBeamOrientation(instant: false);

        // 3. Áp dụng hiệu ứng nhấp nháy nhẹ bằng Mathf.PerlinNoise (0-GC)
        if (enableSubtleFlicker && flickerAmplitude > 0.0001f)
        {
            float noise = Mathf.PerlinNoise(_flickerSeed, Time.time * flickerSpeed);
            float delta = (noise - 0.5f) * 2f * flickerAmplitude;

            if (beamLight != null)
            {
                // Nhân thêm hệ số cường độ hiện hành (ví dụ 1.3x khi cúp điện tối hoàn toàn)
                beamLight.intensity = Mathf.Max(0.1f, _baseBeamIntensity * _intensityMultiplier * (1f + delta));
            }

            if (haloLight != null)
            {
                // Halo quanh người rung nhẹ bằng nửa biên độ chùm chính để giữ cảm giác ổn định
                haloLight.intensity = Mathf.Max(0.05f, _baseHaloIntensity * _intensityMultiplier * (1f + delta * 0.5f));
            }
        }
    }

    /// <summary>
    /// Bật hoặc tắt đèn pin (dùng cho PowerOutageLightingController / cốt truyện hoặc phím F).
    /// Khi bật sẽ căn ngay hướng chùm sáng theo hướng mặt nhân vật để tránh quét ngược từ góc cũ.
    /// </summary>
    public void SetFlashlightActive(bool active)
    {
        _isFlashlightActive = active;
        ApplyRigActiveState(active);

        if (active)
        {
            RestoreBaseIntensities();
            UpdateBeamOrientation(instant: true);
        }
    }

    /// <summary>
    /// Cho phép hoặc khóa quyền bấm phím F bật/tắt đèn pin (chỉ cho phép khi đang trong trạng thái cúp điện).
    /// </summary>
    public void SetOutageTogglePermission(bool allowed)
    {
        _isOutageToggleAllowed = allowed;
    }

    /// <summary>
    /// Điều chỉnh hệ số cường độ đèn pin (VD: 1.3f khi cúp điện tối hoàn toàn, 1.0f để khôi phục mặc định).
    /// Không phát sinh GC và đồng bộ ngay với hiệu ứng nhấp nháy PerlinNoise.
    /// </summary>
    public void SetIntensityMultiplier(float multiplier)
    {
        _intensityMultiplier = Mathf.Max(0.1f, multiplier);
        if (_isFlashlightActive)
        {
            RestoreBaseIntensities();
        }
    }

    /// <summary>Khôi phục hệ số cường độ đèn pin về mặc định (1.0x).</summary>
    public void ResetIntensityMultiplier()
    {
        SetIntensityMultiplier(1f);
    }

    // ================= CẬP NHẬT HƯỚNG CHIẾU & TRẠNG THÁI ĐÈN =================

    private void UpdateBeamOrientation(bool instant)
    {
        if (beamLight == null)
        {
            return;
        }

        bool facingRight = IsFacingRight();
        float targetAngleZ = facingRight ? FacingRightAngleZ : FacingLeftAngleZ;

        if (instant)
        {
            _currentBeamAngleZ = targetAngleZ;
        }
        else
        {
            // Hệ số nội suy độc lập FPS giúp lia đèn mượt kiểu Detention trên mọi màn hình
            float t = 1f - Mathf.Exp(-Mathf.Max(1f, beamRotateSpeed) * Time.deltaTime);
            _currentBeamAngleZ = Mathf.LerpAngle(_currentBeamAngleZ, targetAngleZ, t);
        }

        Transform beamTransform = beamLight.transform;
        beamTransform.localRotation = Quaternion.Euler(0f, 0f, _currentBeamAngleZ);

        // Đảo dấu localPosition.x của FlashlightRig (+X khi quay phải, -X khi quay trái) để chùm sáng luôn xuất phát từ tay trước mặt
        if (_flashlightRigTransform != null)
        {
            float absOffsetX = Mathf.Abs(rigHandOffsetX);
            float targetRigX = facingRight ? absOffsetX : -absOffsetX;
            Vector3 rigPos = _flashlightRigTransform.localPosition;
            if (!Mathf.Approximately(rigPos.x, targetRigX))
            {
                _flashlightRigTransform.localPosition = new Vector3(targetRigX, rigPos.y, rigPos.z);
            }
        }
    }

    private bool IsFacingRight()
    {
        if (characterSpriteRenderer == null)
        {
            return spriteDefaultFacesRight;
        }

        return spriteDefaultFacesRight ? !characterSpriteRenderer.flipX : characterSpriteRenderer.flipX;
    }

    private float GetTargetBeamAngleZ()
    {
        return IsFacingRight() ? FacingRightAngleZ : FacingLeftAngleZ;
    }

    private void ApplyRigActiveState(bool active)
    {
        if (flashlightRig != null)
        {
            if (flashlightRig.activeSelf != active)
            {
                flashlightRig.SetActive(active);
            }
        }

        if (beamLight != null && beamLight.enabled != active)
        {
            beamLight.enabled = active;
        }

        if (haloLight != null && haloLight.enabled != active)
        {
            haloLight.enabled = active;
        }
    }

    private void RestoreBaseIntensities()
    {
        if (beamLight != null)
        {
            beamLight.intensity = _baseBeamIntensity * _intensityMultiplier;
        }

        if (haloLight != null)
        {
            haloLight.intensity = _baseHaloIntensity * _intensityMultiplier;
        }
    }

    private bool WasToggleKeyPressed()
    {
        return PCInputBindings.WasFlashlightKeyPressed();
    }

    /// <summary>Chặn bật/tắt đèn pin bằng phím T khi đang ở MainMenu, Hội thoại, Túi đồ, Pause, Mini-game hoặc chuyển phòng.</summary>
    private static bool IsAnyBlockingUIActive()
    {
        if (string.Equals(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name, "MainMenu", System.StringComparison.OrdinalIgnoreCase)) return true;
        if (DialogueManager.Instance != null && DialogueManager.Instance.IsDialogueActive) return true;
        if (InventoryUIController.Instance != null && InventoryUIController.Instance.IsPopupOpen) return true;
        if (ItemInspectUIController.Instance != null && ItemInspectUIController.Instance.IsOpen) return true;
        if (PauseMenuController.Instance != null && PauseMenuController.Instance.IsPaused) return true;
        if (SettingsUIController.Instance != null && SettingsUIController.Instance.IsOpen) return true;
        if (StoryCardUIController.Instance != null && StoryCardUIController.Instance.IsShowing) return true;
        if (VideoCutsceneController.Instance != null && VideoCutsceneController.Instance.IsPlaying) return true;
        if (CutsceneVideoManager.Instance != null && CutsceneVideoManager.Instance.IsPlaying) return true;
        if (FuseBoxUIController.Instance != null && FuseBoxUIController.Instance.IsOpen) return true;
        if (MedicineCabinetUIController.Instance != null && MedicineCabinetUIController.Instance.IsOpen) return true;
        if (LightboxClueUIController.Instance != null && LightboxClueUIController.Instance.IsOpen) return true;
        if (RadioTunerUIController.Instance != null && RadioTunerUIController.Instance.IsOpen) return true;
        if (KeypadUIController.Instance != null && KeypadUIController.Instance.IsOpen) return true;
        if (RoomTransitionManager.Instance != null && RoomTransitionManager.Instance.IsTransitioning) return true;
        return false;
    }
}
