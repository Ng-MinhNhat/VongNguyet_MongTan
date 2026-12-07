using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Cấu hình hiển thị & vùng chạm cho một trạng thái tư thế của NPC (VD: đứng sàn ngày thường vs. nằm giường ngày sốt).
/// </summary>
[Serializable]
public struct NpcPoseConfig
{
    [Tooltip("Sprite hiển thị cho trạng thái này. Để trống (null) sẽ giữ nguyên sprite hiện tại.")]
    public Sprite sprite;

    [Tooltip("Tọa độ cục bộ của NpcVisual trong khung tọa độ NPC.")]
    public Vector3 visualLocalPosition;

    [Tooltip("Tỉ lệ hiển thị (localScale) của NpcVisual.")]
    public Vector3 visualLocalScale;

    [Tooltip("Màu nhuộm (Tint) của SpriteRenderer để hòa ánh sáng phòng (VD: #CFC5B4).")]
    public Color spriteTint;

    [Tooltip("Bật/tắt bóng chân ContactShadow (true khi đứng trên sàn, false khi nằm trên giường).")]
    public bool showContactShadow;

    [Tooltip("Độ lệch (offset) của BoxCollider2D tương ứng với tư thế này.")]
    public Vector2 colliderOffset;

    [Tooltip("Kích thước (size) của BoxCollider2D tương ứng với tư thế này.")]
    public Vector2 colliderSize;
}

/// <summary>
/// Điều phối chuyển đổi 2 trạng thái hiển thị của NPC (Bình thường đứng sàn vs. Bị bệnh nằm giường)
/// hoàn toàn hướng sự kiện (0 GC trong Update), phối hợp sạch với NpcStoryVisibility.
/// </summary>
public class NpcPoseStateController : MonoBehaviour
{
    [Header("Tham chiếu hiển thị & Collider (Tự cache trong Awake nếu để trống)")]
    [Tooltip("SpriteRenderer của object con NpcVisual hiển thị nhân vật.")]
    [SerializeField] private SpriteRenderer visualRenderer;

    [Tooltip("SpriteRenderer của bóng chân ContactShadow (nếu có).")]
    [SerializeField] private SpriteRenderer contactShadowRenderer;

    [Tooltip("BoxCollider2D vùng tương tác sẽ đổi vị trí/kích thước theo từng tư thế.")]
    [SerializeField] private BoxCollider2D targetCollider;

    [Tooltip("Tọa độ Y cục bộ dùng để đặt ContactShadow bám đúng vạch sàn khi đứng (VD: -3.88f).")]
    [SerializeField] private float contactShadowFloorLocalY = -3.88f;

    [Header("2 Cấu hình tư thế hiển thị")]
    [Tooltip("Tư thế bình thường (đứng trên vạch sàn, có bóng chân).")]
    [SerializeField] private NpcPoseConfig normalPose = new NpcPoseConfig
    {
        visualLocalPosition = new Vector3(3.2f, -3.9f, 0f),
        visualLocalScale = Vector3.one,
        spriteTint = Color.white,
        showContactShadow = true,
        colliderOffset = new Vector2(3.2f, -2.7f),
        colliderSize = new Vector2(1.5f, 3.0f)
    };

    [Tooltip("Tư thế bị bệnh nằm trên giường (tắt bóng chân, Collider phủ xuống vạch sàn).")]
    [SerializeField] private NpcPoseConfig sickPose = new NpcPoseConfig
    {
        visualLocalPosition = new Vector3(0.0f, -2.2f, 0f),
        visualLocalScale = Vector3.one,
        spriteTint = Color.white,
        showContactShadow = false,
        colliderOffset = new Vector2(0.0f, -2.7f),
        colliderSize = new Vector2(2.2f, 3.0f)
    };

    [Header("Điều kiện kích hoạt trạng thái bị bệnh (Khớp Chapter1Director)")]
    [Tooltip("Cờ cốt truyện kích hoạt trạng thái bị bệnh (mặc định: Bat_Dau_Tim_Thuoc ở Ngày 4).")]
    [SerializeField] private string sickRequiredFlag = "Bat_Dau_Tim_Thuoc";

    [Tooltip("Danh sách cờ kết thúc trạng thái bị bệnh (nếu bất kỳ cờ nào bật thì không còn ở tư thế sốt, chống sai khi Load Save).")]
    [SerializeField] private List<string> sickEndFlags = new List<string> { "Vuot_Qua_Ngay4", "Main_Bi_Ngat" };

    [Tooltip("Tùy chọn kiểm tra theo ngày bị sốt (-1 = chỉ dùng cờ cốt truyện).")]
    [SerializeField] private int sickDay = -1;

    private static readonly int IsWalkingHash = Animator.StringToHash("IsWalking");

    private NpcStoryVisibility _storyVisibility;
    private Animator _visualAnimator;
    private GameStateManager _subscribedGameState;
    private RoomTransitionManager _subscribedRoomTransition;

    private bool _hasAppliedPose;
    private bool _isCurrentlySickPose;

    /// <summary>True nếu NPC hiện đang ở trạng thái nằm giường bị bệnh.</summary>
    public bool IsSickPoseActive => _isCurrentlySickPose;

    private void Awake()
    {
        CacheComponents();
    }

    private void OnEnable()
    {
        TrySubscribeEvents();
        RefreshPose();
    }

    private void Start()
    {
        // Bảo đảm đồng bộ đúng cả khi Awake/OnEnable chạy trước GameStateManager hoặc khi Load Save
        TrySubscribeEvents();
        RefreshPose();
    }

    private void OnDisable()
    {
        UnsubscribeEvents();
    }

    private void OnDestroy()
    {
        UnsubscribeEvents();
    }

    /// <summary>
    /// Đánh giá điều kiện bị sốt từ GameStateManager và chỉ cập nhật Transform/Sprite/Collider khi trạng thái đổi (0 GC).
    /// </summary>
    public void RefreshPose()
    {
        bool shouldUseSickPose = EvaluateIsSickState();
        if (_hasAppliedPose && _isCurrentlySickPose == shouldUseSickPose)
        {
            SyncContactShadowVisibility();
            return;
        }

        ApplyPose(shouldUseSickPose);
    }

    /// <summary>Áp dụng tư thế trực tiếp (tiện gọi từ Editor Script để xem trước trong Scene View).</summary>
    public void ApplyPoseInEditor(bool useSickPose)
    {
        CacheComponents();
        ApplyPose(useSickPose);
    }

    // ================= ĐÁNH GIÁ & ÁP DỤNG TƯ THẾ =================

    private bool EvaluateIsSickState()
    {
        // 1. Nếu đã có cờ kết thúc giai đoạn sốt (hạ sốt xong / qua Ngày 5-6) -> không còn ở trạng thái sốt
        if (sickEndFlags != null)
        {
            for (int i = 0; i < sickEndFlags.Count; i++)
            {
                string endFlag = sickEndFlags[i];
                if (!string.IsNullOrEmpty(endFlag) && IsStoryFlagActive(endFlag))
                {
                    return false;
                }
            }
        }

        // 2. Kiểm tra cờ bắt đầu bị sốt (ưu tiên nguồn chân lý Bat_Dau_Tim_Thuoc từ Chapter1Director)
        bool hasSickFlag = !string.IsNullOrEmpty(sickRequiredFlag) && IsStoryFlagActive(sickRequiredFlag);
        if (hasSickFlag)
        {
            return true;
        }

        // 3. Tùy chọn kiểm tra theo ngày nếu người dùng cấu hình sickDay >= 0
        if (sickDay >= 0 && ResolveCurrentDay() == sickDay)
        {
            return true;
        }

        return false;
    }

    private void ApplyPose(bool useSickPose)
    {
        _hasAppliedPose = true;
        _isCurrentlySickPose = useSickPose;

        NpcPoseConfig pose = useSickPose ? sickPose : normalPose;

        // 1. Bảo vệ Sprite khi nằm giường: tắt Animator trong tư thế sickPose để Animator không ghi đè NPC_VanNguyet_SickBed
        if (_visualAnimator != null)
        {
            bool shouldEnableAnimator = !useSickPose && _visualAnimator.runtimeAnimatorController != null;
            if (_visualAnimator.enabled != shouldEnableAnimator)
            {
                _visualAnimator.enabled = shouldEnableAnimator;
            }

            if (shouldEnableAnimator && _visualAnimator.isActiveAndEnabled)
            {
                _visualAnimator.SetBool(IsWalkingHash, false);
            }
        }

        // 2. Cập nhật Sprite, vị trí, tỉ lệ và màu nhuộm trên NpcVisual
        if (visualRenderer != null)
        {
            if (pose.sprite != null)
            {
                visualRenderer.sprite = pose.sprite;
            }

            visualRenderer.color = pose.spriteTint.a > 0.001f ? pose.spriteTint : Color.white;

            Transform visualTr = visualRenderer.transform;
            visualTr.localPosition = pose.visualLocalPosition;
            if (pose.visualLocalScale.sqrMagnitude > 0.0001f)
            {
                visualTr.localScale = pose.visualLocalScale;
            }
        }

        // 2. Cập nhật vị trí & trạng thái bóng chân ContactShadow (tôn trọng cả NpcStoryVisibility.IsVisible)
        if (contactShadowRenderer != null)
        {
            Transform shadowTr = contactShadowRenderer.transform;
            shadowTr.localPosition = new Vector3(pose.visualLocalPosition.x, contactShadowFloorLocalY, 0f);
            SyncContactShadowVisibility();
        }

        // 3. Cập nhật BoxCollider2D theo đúng tư thế (luôn phủ chạm sàn ở cả 2 tư thế)
        if (targetCollider != null && pose.colliderSize.x > 0.01f && pose.colliderSize.y > 0.01f)
        {
            targetCollider.offset = pose.colliderOffset;
            targetCollider.size = pose.colliderSize;
        }
    }

    private void SyncContactShadowVisibility()
    {
        if (contactShadowRenderer == null)
        {
            return;
        }

        bool npcIsVisible = _storyVisibility == null || _storyVisibility.IsVisible;
        bool poseWantsShadow = _isCurrentlySickPose ? sickPose.showContactShadow : normalPose.showContactShadow;
        bool desiredEnabled = npcIsVisible && poseWantsShadow;

        if (contactShadowRenderer.enabled != desiredEnabled)
        {
            contactShadowRenderer.enabled = desiredEnabled;
        }
    }

    // ================= CACHE & SỰ KIỆN =================

    private void CacheComponents()
    {
        if (_storyVisibility == null)
        {
            _storyVisibility = GetComponent<NpcStoryVisibility>();
        }

        if (targetCollider == null)
        {
            targetCollider = GetComponent<BoxCollider2D>();
        }

        if (visualRenderer == null || contactShadowRenderer == null)
        {
            SpriteRenderer[] renderers = GetComponentsInChildren<SpriteRenderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                SpriteRenderer sr = renderers[i];
                if (sr == null) continue;

                if (visualRenderer == null && string.Equals(sr.gameObject.name, "NpcVisual", StringComparison.OrdinalIgnoreCase))
                {
                    visualRenderer = sr;
                }
                else if (contactShadowRenderer == null && string.Equals(sr.gameObject.name, "ContactShadow", StringComparison.OrdinalIgnoreCase))
                {
                    contactShadowRenderer = sr;
                }
            }
        }

        if (_visualAnimator == null && visualRenderer != null)
        {
            _visualAnimator = visualRenderer.GetComponent<Animator>();
        }
        if (_visualAnimator == null)
        {
            _visualAnimator = GetComponent<Animator>();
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
        }

        RoomTransitionManager rtm = RoomTransitionManager.Instance;
        if (rtm != null && _subscribedRoomTransition != rtm)
        {
            UnsubscribeRoomTransition();
            _subscribedRoomTransition = rtm;
            _subscribedRoomTransition.OnRoomChanged += HandleRoomChanged;
        }

        if (_storyVisibility != null)
        {
            _storyVisibility.OnVisibilityChanged -= HandleNpcVisibilityChanged;
            _storyVisibility.OnVisibilityChanged += HandleNpcVisibilityChanged;
        }
    }

    private void UnsubscribeEvents()
    {
        UnsubscribeGameState();
        UnsubscribeRoomTransition();

        if (_storyVisibility != null)
        {
            _storyVisibility.OnVisibilityChanged -= HandleNpcVisibilityChanged;
        }
    }

    private void UnsubscribeGameState()
    {
        if (_subscribedGameState != null)
        {
            _subscribedGameState.OnBoolPuzzleStateChanged -= HandleBoolFlagChanged;
            _subscribedGameState.OnPuzzleStateTriggered -= HandleFlagTriggered;
            _subscribedGameState.OnPuzzleStateChanged -= HandleStageChanged;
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

    private void HandleBoolFlagChanged(string puzzleId, bool state) => RefreshPose();
    private void HandleFlagTriggered(string flagName) => RefreshPose();
    private void HandleStageChanged(string puzzleId, string newStage) => RefreshPose();
    private void HandleRoomChanged(string roomId, string spawnPointId) => RefreshPose();

    private void HandleNpcVisibilityChanged(bool isVisible)
    {
        // Bảo đảm bóng chân không bị bật nhầm khi NpcStoryVisibility vừa bật toàn bộ SpriteRenderer lúc NPC đang nằm giường
        SyncContactShadowVisibility();
    }

    private static bool IsStoryFlagActive(string flagName)
    {
        if (GameStateManager.Instance == null || string.IsNullOrEmpty(flagName))
        {
            return false;
        }

        return GameStateManager.Instance.GetPuzzleState(flagName)
               || !string.IsNullOrEmpty(GameStateManager.Instance.GetPuzzleStateString(flagName));
    }

    private static int ResolveCurrentDay()
    {
        int saveDay = 1;
        if (GameStateManager.Instance != null && GameStateManager.Instance.Data != null && GameStateManager.Instance.Data.currentDay > 0)
        {
            saveDay = GameStateManager.Instance.Data.currentDay;
        }

        if (Chapter1Director.Instance != null)
        {
            Chapter1Stage stage = Chapter1Director.Instance.ResolveCurrentStageFromState();
            int stageDay = stage switch
            {
                Chapter1Stage.Day2_3_KhamPha_Gameplay => 2,
                Chapter1Stage.Day4_PhongYTe_Gameplay => 4,
                Chapter1Stage.Day5_SoTan_Gameplay or Chapter1Stage.Day5_LuQuet => 5,
                Chapter1Stage.Day6_KetCuc or Chapter1Stage.Completed => 6,
                _ => 1
            };
            return Mathf.Max(saveDay, stageDay);
        }

        return saveDay;
    }
}
