using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Điều khiển ẩn/hiện NPC theo tiến trình cốt truyện (Story Flags & Ngày trong GameStateManager) hoàn toàn hướng sự kiện (0 GC).
/// TUYỆT ĐỐI không gọi gameObject.SetActive(false) để script luôn sống và lắng nghe sự kiện khi cờ cốt truyện thay đổi
/// hoặc khi người chơi chuyển phòng / tải file Save.
/// </summary>
public class NpcStoryVisibility : MonoBehaviour
{
    private const float FacePlayerDeadzoneX = 0.15f;

    [Header("Điều kiện cờ cốt truyện (GameStateManager)")]
    [Tooltip("Danh sách cờ cốt truyện BẮT BUỘC phải đạt (true) thì NPC mới xuất hiện. Để trống nếu NPC hiện sẵn từ đầu.")]
    [SerializeField] private List<string> requiredFlags = new List<string>();

    [Tooltip("Danh sách cờ cốt truyện mà chỉ cần BẤT KỲ cờ nào bật (true) thì NPC sẽ ẩn đi (VD: DaHoanThanhDem1, Kham_Pha_Biet_Thu).")]
    [SerializeField] private List<string> hideWhenAnyFlagSet = new List<string>();

    [Header("Giới hạn theo Ngày (Tùy chọn, -1 = Không giới hạn)")]
    [Tooltip("Ngày tối thiểu NPC bắt đầu xuất hiện (khớp GameSaveData.currentDay & mốc Chapter1Director). Đặt -1 nếu không giới hạn.")]
    [SerializeField] private int minDay = -1;

    [Tooltip("Ngày tối đa NPC còn xuất hiện. Đặt -1 nếu không giới hạn.")]
    [SerializeField] private int maxDay = -1;

    [Header("Tương tác hướng nhìn (Tùy chọn)")]
    [Tooltip("Bật để NPC tự lật hướng (flipX) quay mặt về phía MainCharacter khi đứng gần. Tắt mặc định cho NPC nằm giường (VD: Vân Nguyệt bị sốt).")]
    [SerializeField] private bool facePlayerWhenNear = false;

    [Tooltip("Khoảng cách ngang (trục X) để NPC bắt đầu quay mặt theo nhân vật chính.")]
    [Min(0.5f)]
    [SerializeField] private float facePlayerDistance = 4.5f;

    [Tooltip("Bật (true) nếu tranh gốc của NPC mặc định quay mặt sang phải; tắt (false) nếu tranh gốc quay sang trái.")]
    [SerializeField] private bool spriteDefaultFacesRight = true;

    [Tooltip("SpriteRenderer chính của hình NPC (NpcVisual) dùng để lật flipX. Để trống sẽ tự cache trong Awake().")]
    [SerializeField] private SpriteRenderer primaryVisualRenderer;

    // Cache toàn bộ SpriteRenderer (gồm hình NPC & ContactShadow) + Collider2D 1 lần duy nhất trong Awake() (0 GC)
    private SpriteRenderer[] _cachedRenderers;
    private Collider2D[] _cachedColliders;
    private MonoBehaviour _cachedInteractable;
    private Transform _playerTransform;

    private GameStateManager _subscribedGameState;
    private RoomTransitionManager _subscribedRoomTransition;

    private bool _hasAppliedState;
    private bool _isCurrentlyVisible;

    /// <summary>Trạng thái hiển thị hiện tại của NPC (true = đang hiện).</summary>
    public bool IsVisible => _isCurrentlyVisible;

    /// <summary>Phát ngay sau khi trạng thái ẩn/hiện thay đổi để các script phụ trợ (VD: NpcPoseStateController) đồng bộ bóng chân.</summary>
    public event Action<bool> OnVisibilityChanged;

    private void Awake()
    {
        CacheComponents();
    }

    private void OnEnable()
    {
        TrySubscribeEvents();
        RefreshVisibility();
    }

    private void Start()
    {
        // Phòng trường hợp OnEnable() chạy trước Awake() của GameStateManager / RoomTransitionManager
        TrySubscribeEvents();
        CachePlayerIfNeeded();
        RefreshVisibility();
    }

    private void OnDisable()
    {
        UnsubscribeEvents();
    }

    private void OnDestroy()
    {
        UnsubscribeEvents();
    }

    private void Update()
    {
        // Zero GC: thoát ngay nếu không bật quay mặt, NPC đang ẩn hoặc chưa có tham chiếu hợp lệ
        if (!facePlayerWhenNear || !_isCurrentlyVisible || primaryVisualRenderer == null || _playerTransform == null)
        {
            return;
        }

        float deltaX = _playerTransform.position.x - transform.position.x;
        float absDeltaX = Mathf.Abs(deltaX);
        if (absDeltaX > facePlayerDistance || absDeltaX < FacePlayerDeadzoneX)
        {
            return;
        }

        bool shouldFaceRight = deltaX > 0f;
        bool desiredFlipX = spriteDefaultFacesRight ? !shouldFaceRight : shouldFaceRight;
        if (primaryVisualRenderer.flipX != desiredFlipX)
        {
            primaryVisualRenderer.flipX = desiredFlipX;
        }
    }

    /// <summary>
    /// Đánh giá lại toàn bộ điều kiện cờ & ngày rồi cập nhật trạng thái bật/tắt SpriteRenderer + Collider2D.
    /// An toàn để gọi nhiều lần (0 GC, chỉ thay đổi Component khi trạng thái thực sự đổi).
    /// </summary>
    public void RefreshVisibility()
    {
        bool shouldShow = EvaluateVisibilityConditions();
        if (_hasAppliedState && _isCurrentlyVisible == shouldShow)
        {
            return;
        }

        ApplyVisibility(shouldShow);
    }

    // ================= ĐÁNH GIÁ ĐIỀU KIỆN ẨN / HIỆN =================

    private bool EvaluateVisibilityConditions()
    {
        // 1. Kiểm tra giới hạn theo Ngày nếu có cấu hình (minDay / maxDay >= 0)
        if (minDay >= 0 || maxDay >= 0)
        {
            int currentDay = ResolveCurrentDay();
            if (minDay >= 0 && currentDay < minDay)
            {
                return false;
            }

            if (maxDay >= 0 && currentDay > maxDay)
            {
                return false;
            }
        }

        // 2. Nếu BẤT KỲ cờ ẩn nào đã bật -> ẩn NPC ngay lập tức
        if (hideWhenAnyFlagSet != null)
        {
            for (int i = 0; i < hideWhenAnyFlagSet.Count; i++)
            {
                string hideFlag = hideWhenAnyFlagSet[i];
                if (!string.IsNullOrEmpty(hideFlag) && IsStoryFlagActive(hideFlag))
                {
                    return false;
                }
            }
        }

        // 3. Mọi cờ bắt buộc (nếu có) đều phải đã bật thì NPC mới được phép hiện
        if (requiredFlags != null)
        {
            for (int i = 0; i < requiredFlags.Count; i++)
            {
                string reqFlag = requiredFlags[i];
                if (!string.IsNullOrEmpty(reqFlag) && !IsStoryFlagActive(reqFlag))
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static bool IsStoryFlagActive(string flagName)
    {
        if (GameStateManager.Instance == null || string.IsNullOrEmpty(flagName))
        {
            return false;
        }

        if (GameStateManager.Instance.GetPuzzleState(flagName))
        {
            return true;
        }

        // Hỗ trợ dự phòng cả trường hợp cờ lưu dưới dạng chuỗi đa giai đoạn (puzzleStages)
        return !string.IsNullOrEmpty(GameStateManager.Instance.GetPuzzleStateString(flagName));
    }

    private static int ResolveCurrentDay()
    {
        int saveDay = 1;
        if (GameStateManager.Instance != null && GameStateManager.Instance.Data != null && GameStateManager.Instance.Data.currentDay > 0)
        {
            saveDay = GameStateManager.Instance.Data.currentDay;
        }

        // Đồng bộ ngày chính xác theo mốc cốt truyện Chapter1Director (vì GameSaveData.currentDay mặc định vẫn là 1 trong Ch1)
        if (Chapter1Director.Instance != null)
        {
            int stageDay = MapChapter1StageToDay(Chapter1Director.Instance.ResolveCurrentStageFromState());
            return Mathf.Max(saveDay, stageDay);
        }

        return saveDay;
    }

    private static int MapChapter1StageToDay(Chapter1Stage stage)
    {
        switch (stage)
        {
            case Chapter1Stage.NotStarted:
            case Chapter1Stage.Day1_TramDungChan:
            case Chapter1Stage.Day1_DenHomestay:
            case Chapter1Stage.Night1_CauChi_Gameplay:
                return 1;

            case Chapter1Stage.Day2_3_KhamPha_Gameplay:
                return 2;

            case Chapter1Stage.Day4_PhongYTe_Gameplay:
                return 4;

            case Chapter1Stage.Day5_SoTan_Gameplay:
            case Chapter1Stage.Day5_LuQuet:
                return 5;

            case Chapter1Stage.Day6_KetCuc:
            case Chapter1Stage.Completed:
                return 6;

            default:
                return 1;
        }
    }

    private void ApplyVisibility(bool isVisible)
    {
        _hasAppliedState = true;
        _isCurrentlyVisible = isVisible;

        if (_cachedRenderers != null)
        {
            for (int i = 0; i < _cachedRenderers.Length; i++)
            {
                if (_cachedRenderers[i] != null)
                {
                    _cachedRenderers[i].enabled = isVisible;
                }
            }
        }

        if (_cachedColliders != null)
        {
            for (int i = 0; i < _cachedColliders.Length; i++)
            {
                if (_cachedColliders[i] != null)
                {
                    _cachedColliders[i].enabled = isVisible;
                }
            }
        }

        // Nếu NPC vừa ẩn đi khi người chơi còn đứng sát bên -> tắt ngay nhãn gợi ý [E] nổi
        if (!isVisible && _cachedInteractable != null)
        {
            InteractionPromptUI.HidePrompt(_cachedInteractable);
        }

        OnVisibilityChanged?.Invoke(isVisible);
    }

    // ================= CACHE COMPONENT & ĐĂNG KÝ SỰ KIỆN =================

    private void CacheComponents()
    {
        _cachedRenderers = GetComponentsInChildren<SpriteRenderer>(true);
        _cachedColliders = GetComponentsInChildren<Collider2D>(true);
        _cachedInteractable = GetComponent<Chapter1StoryInteractable>();

        if (primaryVisualRenderer == null && _cachedRenderers != null)
        {
            // Ưu tiên lấy SpriteRenderer của object con NpcVisual để lật flipX đúng hình nhân vật (không lật nhầm bóng chân)
            for (int i = 0; i < _cachedRenderers.Length; i++)
            {
                SpriteRenderer sr = _cachedRenderers[i];
                if (sr != null && string.Equals(sr.gameObject.name, "NpcVisual", StringComparison.OrdinalIgnoreCase))
                {
                    primaryVisualRenderer = sr;
                    break;
                }
            }

            if (primaryVisualRenderer == null)
            {
                for (int i = 0; i < _cachedRenderers.Length; i++)
                {
                    SpriteRenderer sr = _cachedRenderers[i];
                    if (sr != null && !string.Equals(sr.gameObject.name, "ContactShadow", StringComparison.OrdinalIgnoreCase))
                    {
                        primaryVisualRenderer = sr;
                        break;
                    }
                }
            }
        }

        CachePlayerIfNeeded();
    }

    private void CachePlayerIfNeeded()
    {
        if (!facePlayerWhenNear || _playerTransform != null)
        {
            return;
        }

        PlayerController player = FindFirstObjectByType<PlayerController>(FindObjectsInactive.Include);
        if (player != null)
        {
            _playerTransform = player.transform;
        }
    }

    private void TrySubscribeEvents()
    {
        GameStateManager gsm = GameStateManager.Instance;
        if (gsm != null && _subscribedGameState != gsm)
        {
            UnsubscribeGameState();
            _subscribedGameState = gsm;
            _subscribedGameState.OnBoolPuzzleStateChanged += HandleBoolFlagChanged;
            _subscribedGameState.OnPuzzleStateTriggered += HandleFlagTriggered;
            _subscribedGameState.OnPuzzleStateChanged += HandleStageChanged;
            _subscribedGameState.OnSaveLoaded += HandleSaveLoaded;
        }

        RoomTransitionManager rtm = RoomTransitionManager.Instance;
        if (rtm != null && _subscribedRoomTransition != rtm)
        {
            UnsubscribeRoomTransition();
            _subscribedRoomTransition = rtm;
            _subscribedRoomTransition.OnRoomChanged += HandleRoomChanged;
        }
    }

    private void UnsubscribeEvents()
    {
        UnsubscribeGameState();
        UnsubscribeRoomTransition();
    }

    private void UnsubscribeGameState()
    {
        if (_subscribedGameState != null)
        {
            _subscribedGameState.OnBoolPuzzleStateChanged -= HandleBoolFlagChanged;
            _subscribedGameState.OnPuzzleStateTriggered -= HandleFlagTriggered;
            _subscribedGameState.OnPuzzleStateChanged -= HandleStageChanged;
            _subscribedGameState.OnSaveLoaded -= HandleSaveLoaded;
            _subscribedGameState = null;
        }
    }

    private void UnsubscribeRoomTransition()
    {
        if (_subscribedRoomTransition != null)
        {
            _subscribedRoomTransition.OnRoomChanged -= HandleRoomChanged;
            _subscribedRoomTransition = null;
        }
    }

    private void HandleBoolFlagChanged(string puzzleId, bool state)
    {
        RefreshVisibility();
    }

    private void HandleFlagTriggered(string flagName)
    {
        RefreshVisibility();
    }

    private void HandleStageChanged(string puzzleId, string newStage)
    {
        RefreshVisibility();
    }

    private void HandleRoomChanged(string roomId, string spawnPointId)
    {
        RefreshVisibility();
    }

    private void HandleSaveLoaded()
    {
        RefreshVisibility();
    }
}
