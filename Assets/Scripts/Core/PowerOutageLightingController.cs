using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Quản lý ánh sáng cúp điện Đêm 1 (URP Global Light 2D) và đồng bộ đèn pin MainCharacter:
/// - Dùng 1 hàm nguồn chân lý duy nhất IsCurrentlyInPowerOutage() đọc trực tiếp từ GameStateManager
///   (chỉ true khi đang ở cúp điện Đêm 1 VÀ chưa có cờ sửa xong Hộp cầu chì DaSuaCauChi / Da_Noi_Cau_Chi).
/// - Tự lắng nghe GameStateManager.OnBoolPuzzleStateChanged để lập tức bật sáng khi sửa xong cầu chì (0-GC).
/// - Khi vào phòng ngoại cảnh (RoomNode.hideCharacterInRoom == true): luôn giữ đèn pin tắt và ánh sáng bình thường.
/// </summary>
public class PowerOutageLightingController : MonoBehaviour
{
    private const string FlagNhanChiaKhoaKho = "Nhan_Chia_Khoa_Kho";
    private const string FlagKhamPhaBietThu = "Kham_Pha_Biet_Thu";
    private const string PlayerAmbientGlowChildName = "PlayerAmbientGlow";

    /// <summary>Singleton gọn nhẹ theo vòng đời Scene hiện tại.</summary>
    public static PowerOutageLightingController Instance { get; private set; }

    [Header("Tham chiếu ánh sáng 2D & Đèn pin")]
    [Tooltip("Global Light 2D trong Scene để điều chỉnh ánh sáng tổng thể khi cúp điện / có điện.")]
    [SerializeField] private Light2D globalLight2D;

    [Tooltip("PlayerFlashlightController gắn trên MainCharacter. Để trống sẽ tự cache 1 lần duy nhất trong Awake().")]
    [SerializeField] private PlayerFlashlightController playerFlashlight;

    [Header("Đèn điện nội thất & Vầng sáng mắt thích nghi")]
    [Tooltip("Danh sách đèn điện trong nhà (đèn bàn sảnh chính, đèn ngủ, đèn hành lang...) sẽ tắt khi cúp điện và bật lại khi có điện.")]
    [SerializeField] private List<Light2D> indoorElectricLights = new();

    [Tooltip("Vầng sáng yếu quanh MainCharacter mô phỏng mắt thích nghi trong bóng tối (chỉ bật khi cúp điện để tránh màn hình đen 100%).")]
    [SerializeField] private Light2D playerAmbientGlow;

    [Header("Thông số ánh sáng Bình thường (Ban ngày / Đã có điện)")]
    [Tooltip("Cường độ Global Light 2D ở trạng thái bình thường (mặc định 1.0).")]
    [SerializeField] private float normalIntensity = 1f;

    [Tooltip("Màu sắc Global Light 2D ở trạng thái bình thường (mặc định #FFFFFF).")]
    [SerializeField] private Color normalColor = Color.white;

    [Header("Thông số ánh sáng Cúp điện (Tối hoàn toàn kiểu Detention)")]
    [Tooltip("Cường độ Global Light 2D khi cúp điện (mặc định 0f để tắt sáng tổng thể hoàn toàn, có thể tinh chỉnh lại trên Inspector).")]
    [SerializeField] private float outageIntensity = 0f;

    [Tooltip("Màu xanh đêm lạnh khi cúp điện (mặc định #4A5D7A).")]
    [SerializeField] private Color blackoutColor = new Color(0.2901961f, 0.3647059f, 0.4784314f, 1f);

    [Tooltip("Hệ số tăng cường độ đèn pin của MainCharacter khi đang cúp điện (mặc định 1.3x, tự khôi phục 1.0x khi có điện lại).")]
    [Min(0.1f)]
    [SerializeField] private float outageFlashlightIntensityMultiplier = 1.3f;

    [Header("Chuyển đổi mượt (Zero GC)")]
    [Tooltip("Thời gian chuyển mượt ánh sáng Global Light 2D (giây, dùng Time.unscaledDeltaTime).")]
    [SerializeField] private float transitionDuration = 0.55f;

    /// <summary>Trạng thái cúp điện logic hiện tại theo nguồn chân lý IsCurrentlyInPowerOutage().</summary>
    public bool IsStoryBlackout => _isStoryBlackout;

    private bool _isStoryBlackout;
    private bool _isExteriorRoomOverride;
    private bool _hasInitializedAudioState; // Tránh phát SFX cúp điện khi vừa khởi chạy Start / Load Save
    private bool _lastEffectiveBlackout;
    private Coroutine _transitionCoroutine;
    private GameStateManager _subscribedGameState;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("[PowerOutageLightingController] Phát hiện bản sao trùng lặp trong Scene, tự động hủy bản thừa.");
            Destroy(gameObject);
            return;
        }

        Instance = this;
        CacheReferencesOnce();
    }

    private void OnEnable()
    {
        TrySubscribeGameState();
    }

    private void Start()
    {
        // Đăng ký dự phòng đề phòng Execution Order và đồng bộ ngay trạng thái sáng/tối khi khởi chạy / Load Save
        TrySubscribeGameState();
        RefreshLightingState(instant: true);
    }

    private void OnDisable()
    {
        StopTransitionCoroutine();
        UnsubscribeGameState();
    }

    private void OnDestroy()
    {
        StopTransitionCoroutine();
        UnsubscribeGameState();

        if (Instance == this)
        {
            Instance = null;
        }
    }

    // ================= NGUỒN CHÂN LÝ DUY NHẤT & API ĐIỀU KHIỂN =================

    /// <summary>
    /// Nguồn chân lý duy nhất kiểm tra hiện tại có đang trong trạng thái mất điện Đêm 1 hay không.
    /// Trả về true CHỈ KHI đã bước vào sự kiện cúp điện Đêm 1 VÀ chưa có cờ sửa xong Hộp cầu chì.
    /// </summary>
    public bool IsCurrentlyInPowerOutage()
    {
        if (GameStateManager.Instance != null)
        {
            // Hễ đã sửa xong cầu chì (cờ mới hoặc cờ cũ) -> lập tức hết mất điện
            bool hasFixedFuseBox = GameStateManager.Instance.GetPuzzleState(Chapter1Director.FlagDaSuaCauChi)
                                   || GameStateManager.Instance.GetPuzzleState(FuseBoxUIController.SolvedFlagId);
            if (hasFixedFuseBox)
            {
                return false;
            }

            // Đã ngủ qua Đêm 1 / sang Ngày 2 -> tuyệt đối không còn cúp điện
            bool hasCompletedNight1 = GameStateManager.Instance.GetPuzzleState(Chapter1Director.FlagDaHoanThanhDem1)
                                      || GameStateManager.Instance.GetPuzzleState(FlagKhamPhaBietThu);
            if (hasCompletedNight1)
            {
                return false;
            }

            // Đã cầm chìa khóa đi tìm cầu chì trong Đêm 1 và chưa sửa xong -> đang cúp điện
            if (GameStateManager.Instance.GetPuzzleState(FlagNhanChiaKhoaKho))
            {
                return true;
            }
        }

        // Khoảnh khắc vừa vào sự kiện cúp điện Đêm 1 (trong lúc thoại cup_dien_bat_ngo chưa bấm nhận chìa khóa)
        if (Chapter1Director.Instance != null
            && Chapter1Director.Instance.CurrentStage == Chapter1Stage.Night1_CauChi_Gameplay
            && !Chapter1Director.Instance.HasFixedFuseBoxNight1()
            && !Chapter1Director.Instance.IsNight1Completed())
        {
            return true;
        }

        return false;
    }

    /// <summary>
    /// Đọc lại nguồn chân lý IsCurrentlyInPowerOutage() + trạng thái phòng ngoại cảnh để cập nhật Global Light 2D & đèn pin.
    /// Gọi tại 3 thời điểm chuẩn: vào cúp điện Đêm 1, sửa xong FuseBox, và mỗi khi chuyển phòng / Load Save.
    /// </summary>
    public void RefreshLightingState(bool instant = false)
    {
        if (RoomTransitionManager.Instance != null && !string.IsNullOrEmpty(RoomTransitionManager.Instance.CurrentRoomId))
        {
            RoomNode currentRoom = RoomTransitionManager.Instance.GetRoom(RoomTransitionManager.Instance.CurrentRoomId);
            _isExteriorRoomOverride = currentRoom != null && currentRoom.hideCharacterInRoom;
        }

        _isStoryBlackout = IsCurrentlyInPowerOutage();
        ApplyEffectiveLightingState(instant);
    }

    /// <summary>
    /// Đặt trạng thái cúp điện tường minh (giữ tương thích API cũ, luôn ưu tiên chặn tắt điện nếu đã sửa xong cầu chì).
    /// </summary>
    public void SetPowerOutageState(bool isBlackout, bool instant = false)
    {
        // Chống kẹt tối: nếu yêu cầu bật blackout nhưng GameStateManager đã có cờ sửa cầu chì -> ép về sáng bình thường
        bool hasFixedPower = GameStateManager.Instance != null
                             && (GameStateManager.Instance.GetPuzzleState(Chapter1Director.FlagDaSuaCauChi)
                                 || GameStateManager.Instance.GetPuzzleState(FuseBoxUIController.SolvedFlagId));

        _isStoryBlackout = isBlackout && !hasFixedPower;
        ApplyEffectiveLightingState(instant);
    }

    /// <summary>
    /// Gọi từ RoomTransitionManager mỗi khi chuyển phòng hoặc khởi tạo phòng đầu tiên:
    /// luôn tính lại IsCurrentlyInPowerOutage() hai chiều (kể cả từ tối -> sáng) và giữ sáng ở phòng ngoại cảnh.
    /// </summary>
    public void HandleRoomSwitched(RoomNode targetRoom)
    {
        _isExteriorRoomOverride = targetRoom != null && targetRoom.hideCharacterInRoom;
        _isStoryBlackout = IsCurrentlyInPowerOutage();
        ApplyEffectiveLightingState(instant: true);
    }

    /// <summary>Đồng bộ ánh sáng từ dữ liệu Save hiện tại (gọi sau LoadLocalGame).</summary>
    public void SyncFromGameState(bool instant = true)
    {
        RefreshLightingState(instant);
    }

    // ================= XỬ LÝ SỰ KIỆN CỜ & CHUYỂN MƯỢT ÁNH SÁNG =================

    private void HandleBoolPuzzleStateChanged(string puzzleId, bool state)
    {
        if (string.IsNullOrEmpty(puzzleId))
        {
            return;
        }

        // Tự động phản ứng tức thì khi cờ sửa cầu chì hoặc cờ cúp điện Đêm 1 thay đổi trong GameStateManager
        bool isRelevantFlag = string.Equals(puzzleId, Chapter1Director.FlagDaSuaCauChi, StringComparison.Ordinal)
                              || string.Equals(puzzleId, FuseBoxUIController.SolvedFlagId, StringComparison.Ordinal)
                              || string.Equals(puzzleId, FlagNhanChiaKhoaKho, StringComparison.Ordinal)
                              || string.Equals(puzzleId, Chapter1Director.FlagDaHoanThanhDem1, StringComparison.Ordinal)
                              || string.Equals(puzzleId, FlagKhamPhaBietThu, StringComparison.Ordinal);

        if (isRelevantFlag)
        {
            RefreshLightingState(instant: false);
        }
    }

    private void ApplyEffectiveLightingState(bool instant)
    {
        CacheReferencesIfMissing();

        // Ở phòng ngoại cảnh thuần Visual Novel (Trạm dừng chân, Đèo Mệnh Khư, Bờ suối) luôn giữ nền sáng & tắt đèn pin
        bool effectiveBlackout = _isStoryBlackout && !_isExteriorRoomOverride;

        // Đồng bộ âm thanh khi trạng thái cúp điện thực sự chuyển đổi lúc runtime (bỏ qua lần đồng bộ khởi tạo ban đầu)
        SyncPowerOutageAudioOnTransition(effectiveBlackout);

        float targetIntensity = effectiveBlackout ? outageIntensity : normalIntensity;
        Color targetColor = effectiveBlackout ? blackoutColor : normalColor;

        // Tắt toàn bộ đèn điện trong nhà khi mất điện và bật lại khi có điện
        ApplyIndoorElectricLightsState(lightsOn: !effectiveBlackout);

        // Chỉ bật vầng sáng mắt thích nghi quanh nhân vật khi đang cúp điện tối hoàn toàn
        ApplyPlayerAmbientGlowState(active: effectiveBlackout);

        if (playerFlashlight != null)
        {
            // Tăng nhẹ cường độ đèn pin (~1.3x) khi cúp điện và khôi phục về 1.0x khi có điện lại
            playerFlashlight.SetIntensityMultiplier(effectiveBlackout ? outageFlashlightIntensityMultiplier : 1f);
            playerFlashlight.SetOutageTogglePermission(effectiveBlackout);
            playerFlashlight.SetFlashlightActive(effectiveBlackout);
        }

        if (globalLight2D == null)
        {
            return;
        }

        StopTransitionCoroutine();

        if (instant || transitionDuration <= 0.01f || !isActiveAndEnabled)
        {
            globalLight2D.intensity = targetIntensity;
            globalLight2D.color = targetColor;
            return;
        }

        _transitionCoroutine = StartCoroutine(TransitionGlobalLightRoutine(targetIntensity, targetColor, transitionDuration));
    }

    private IEnumerator TransitionGlobalLightRoutine(float targetIntensity, Color targetColor, float duration)
    {
        float startIntensity = globalLight2D.intensity;
        Color startColor = globalLight2D.color;
        float elapsed = 0f;

        try
        {
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float smoothT = t * t * (3f - 2f * t);

                if (globalLight2D != null)
                {
                    globalLight2D.intensity = Mathf.Lerp(startIntensity, targetIntensity, smoothT);
                    globalLight2D.color = Color.Lerp(startColor, targetColor, smoothT);
                }

                yield return null;
            }

            if (globalLight2D != null)
            {
                globalLight2D.intensity = targetIntensity;
                globalLight2D.color = targetColor;
            }
        }
        finally
        {
            _transitionCoroutine = null;
        }
    }

    private void TrySubscribeGameState()
    {
        if (_subscribedGameState == null && GameStateManager.Instance != null)
        {
            _subscribedGameState = GameStateManager.Instance;
            _subscribedGameState.OnBoolPuzzleStateChanged += HandleBoolPuzzleStateChanged;
        }
    }

    private void UnsubscribeGameState()
    {
        if (_subscribedGameState != null)
        {
            _subscribedGameState.OnBoolPuzzleStateChanged -= HandleBoolPuzzleStateChanged;
            _subscribedGameState = null;
        }
    }

    private void CacheReferencesOnce()
    {
        if (globalLight2D == null)
        {
            Light2D[] lights = FindObjectsByType<Light2D>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i] != null && lights[i].lightType == Light2D.LightType.Global)
                {
                    globalLight2D = lights[i];
                    break;
                }
            }
        }

        if (playerFlashlight == null)
        {
            playerFlashlight = FindFirstObjectByType<PlayerFlashlightController>(FindObjectsInactive.Include);
        }

        // Cache 1 lần vầng sáng mắt thích nghi trên MainCharacter nếu chưa kéo sẵn trên Inspector
        if (playerAmbientGlow == null && playerFlashlight != null)
        {
            Transform glowTransform = playerFlashlight.transform.Find(PlayerAmbientGlowChildName);
            if (glowTransform != null)
            {
                playerAmbientGlow = glowTransform.GetComponent<Light2D>();
            }
        }
    }

    private void ApplyIndoorElectricLightsState(bool lightsOn)
    {
        if (indoorElectricLights == null || indoorElectricLights.Count == 0)
        {
            return;
        }

        // Duyệt bằng vòng for theo chỉ số để tránh phát sinh GC enumerator
        for (int i = 0; i < indoorElectricLights.Count; i++)
        {
            Light2D lamp = indoorElectricLights[i];
            if (lamp != null && lamp.enabled != lightsOn)
            {
                lamp.enabled = lightsOn;
            }
        }
    }

    private void ApplyPlayerAmbientGlowState(bool active)
    {
        if (playerAmbientGlow == null)
        {
            return;
        }

        // Đảm bảo GameObject con đang bật để toggle Component Light2D.enabled hoạt động đúng
        if (active && !playerAmbientGlow.gameObject.activeSelf)
        {
            playerAmbientGlow.gameObject.SetActive(true);
        }

        if (playerAmbientGlow.enabled != active)
        {
            playerAmbientGlow.enabled = active;
        }
    }

    /// <summary>
    /// Phát SFX và crossfade BGM/Ambience đúng 1 lần khi trạng thái cúp điện chuyển đổi (có điện <-> mất điện).
    /// Bỏ qua lần khởi tạo đầu tiên để không phát tiếng cúp điện đột ngột khi tải file Save.
    /// </summary>
    private void SyncPowerOutageAudioOnTransition(bool effectiveBlackout)
    {
        if (!_hasInitializedAudioState)
        {
            _hasInitializedAudioState = true;
            _lastEffectiveBlackout = effectiveBlackout;
            return;
        }

        if (_lastEffectiveBlackout == effectiveBlackout)
        {
            return;
        }

        _lastEffectiveBlackout = effectiveBlackout;

        // Không đổi nhạc cúp điện khi vừa chuyển sang phòng ngoại cảnh thuần Visual Novel
        if (_isExteriorRoomOverride || AudioManager.Instance == null)
        {
            return;
        }

        if (effectiveBlackout)
        {
            // Bắt đầu cúp điện: phát SFX mất điện, crossfade sang nhạc đêm căng thẳng và bật tiếng mưa
            AudioManager.Instance.PlaySFX(AudioKeys.SFX_Power_Out);
            AudioManager.Instance.PlayBGM(AudioKeys.BGM_Mansion_Tension);
            AudioManager.Instance.PlayAmbience(AudioKeys.AMB_Rain_Heavy);
        }
        else
        {
            // Khôi phục điện: phát SFX đóng điện và crossfade về nhạc biệt thự bình thường
            AudioManager.Instance.PlaySFX(AudioKeys.SFX_Power_On);
            AudioManager.Instance.PlayBGM(AudioKeys.BGM_Mansion_Calm);
        }
    }

    private void CacheReferencesIfMissing()
    {
        if (globalLight2D == null || playerFlashlight == null)
        {
            CacheReferencesOnce();
        }
    }

    private void StopTransitionCoroutine()
    {
        if (_transitionCoroutine != null)
        {
            StopCoroutine(_transitionCoroutine);
            _transitionCoroutine = null;
        }
    }
}
