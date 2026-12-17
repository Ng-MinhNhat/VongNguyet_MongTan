using UnityEngine;
using UnityEngine.EventSystems;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Các hành động tương tác cốt truyện dùng chung trong Chương 1 (tuân thủ nguyên lý DRY).
/// </summary>
public enum StoryInteractAction
{
    ReadNewspaperInStorage, // Đọc mẩu báo cũ ở Phòng Kho (yêu cầu nối cầu chì trước)
    ReadOwnerDiary,         // Đọc Nhật ký cô chủ ở Phòng Cô Chủ
    DeliverFeverMedicine,   // Đưa thuốc hạ sốt cho Vân Nguyệt ở Phòng Ngủ
    SleepInBedroomNight1,   // Ngủ tại Giường ngủ Phòng Ngủ để chuyển từ Đêm 1 sang Ngày 2
    EscortVanNguyetBlackout // Nói chuyện với Vân Nguyệt tại Sảnh Chính lúc cúp điện để dẫn cô ấy về Phòng Ngủ
}

/// <summary>
/// Vật thể tương tác cốt truyện 2D dùng chung cho các điểm kích hoạt kịch bản Chương 1.
/// Hỗ trợ cả phím E (khi đứng trong BoxCollider2D Trigger) lẫn Click chuột / Chạm trực tiếp (PC & Mobile),
/// khóa tương tác khi đang mở bất kỳ UI/Hội thoại nào và tuyệt đối không gọi Find()/GetComponent() trong Update().
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class Chapter1StoryInteractable : MonoBehaviour
{
    private const string FlagDaNoiCauChi = "Da_Noi_Cau_Chi";
    private const string FlagDaDocBaiBaoCu = "Da_Doc_Bai_Bao_Cu";
    private const string FlagDaDocNhatKyCoChu = "Da_Doc_Nhat_Ky_Co_Chu";
    private const string FlagKhamPhaBietThu = "Kham_Pha_Biet_Thu";
    private const string FlagBatDauTimThuoc = "Bat_Dau_Tim_Thuoc";
    private const string FlagVuotQuaNgay4 = "Vuot_Qua_Ngay_4";

    private const string NewspaperItemId = "Ch1_MauBao_ChayXem";
    private const string OwnerDiaryItemId = "Ch1_NhatKyCoChu";
    private const string FeverMedicineItemId = "Ch1_ThuocHaSot";

    [Header("Hành động cốt truyện Chương 1")]
    [Tooltip("Chọn hành động cốt truyện sẽ thực thi khi người chơi tương tác với vật thể này.")]
    [SerializeField] private StoryInteractAction storyAction = StoryInteractAction.ReadNewspaperInStorage;

    [Tooltip("Tùy chọn: ScriptableObject ItemData cộng vào túi đồ khi đọc manh mối (Mẩu báo cũ / Nhật ký cô chủ).")]
    [SerializeField] private ItemData rewardItem;

    [Header("Cài đặt tương tác (PC & Mobile)")]
    [Tooltip("Phím tương tác khi nhân vật đứng trong vùng BoxCollider2D Trigger trên PC.")]
    [SerializeField] private KeyCode interactKey = PCInputBindings.InteractKey;

    [Tooltip("Cho phép click chuột (PC) hoặc chạm cảm ứng trực tiếp (Mobile) lên Collider2D của vật thể.")]
    [SerializeField] private bool allowDirectClickOrTouch = true;

    [Tooltip("Tầm tương tác tối đa (World Units) tính từ MainCharacter tới điểm gần nhất trên Collider2D của NPC/vật thể.")]
    [SerializeField] private float maxInteractDistance = InteractionRangeUtility.DefaultMaxInteractDistance;

    [Header("Nhãn gợi ý nổi & Ẩn Placeholder")]
    [Tooltip("Nội dung hiển thị trên nhãn [E] nổi. Để trống sẽ tự suy ra theo loại hành động cốt truyện.")]
    [SerializeField] private string customPromptLabel = string.Empty;

    [Tooltip("Bật (true) sau khi đã căn xong vị trí trên tranh để ẩn ô vuông placeholder (alpha = 0) mà vẫn giữ BoxCollider2D và nhãn [E].")]
    [SerializeField] private bool hidePlaceholderVisual = false;

    [Tooltip("Độ ưu tiên tương tác khi nhiều vùng Trigger chồng lên nhau (mặc định 0; đặt cao hơn cho NPC như Vân Nguyệt = 10 để ưu tiên trước Giường ngủ = 0).")]
    [SerializeField] private int interactionPriority = 0;

    // Cache sẵn Component & nhãn trong Awake() — tuyệt đối không gọi Find() hay GetComponent() trong Update()
    private Collider2D _collider2D;
    private SpriteRenderer _spriteRenderer;
    private Camera _cachedMainCamera;
    private string _cachedPromptLabel;
    private bool _isPlayerInRange;
    private bool _isProcessing;

    private void Awake()
    {
        _collider2D = GetComponent<Collider2D>();
        if (_collider2D != null)
        {
            _collider2D.isTrigger = true;
        }

        _spriteRenderer = GetComponent<SpriteRenderer>();
        _cachedMainCamera = Camera.main;
        _cachedPromptLabel = ResolvePromptLabel();

        InteractionPromptUI.ApplyPlaceholderVisualAlpha(_spriteRenderer, hidePlaceholderVisual);
    }

    private void OnValidate()
    {
        if (hidePlaceholderVisual)
        {
            InteractionPromptUI.ApplyPlaceholderVisualAlpha(GetComponent<SpriteRenderer>(), true);
        }
    }

    private void OnEnable()
    {
        // Chống hồi sinh vật phẩm cốt truyện (Mẩu báo cũ / Nhật ký) khi bật lại phòng hoặc sau khi Load Save
        HideIfAlreadyCollected();
    }

    private void Start()
    {
        // Kiểm tra dự phòng thêm ở Start() đề phòng OnEnable() chạy trước khi GameStateManager nạp file Save
        HideIfAlreadyCollected();
    }

    private void OnDisable()
    {
        // Chống Phantom Trigger khi RoomNode tắt phòng lúc nhân vật còn đứng trong Trigger
        _isPlayerInRange = false;
        _isProcessing = false;
        InteractionPromptUI.HidePrompt(this);
    }

    private void Update()
    {
        // 1. Tương tác bằng phím PC (E) khi đứng trong vùng Trigger — chỉ kích hoạt nếu đây là mục tiêu ưu tiên cao nhất
        if (_isPlayerInRange && WasInteractKeyPressed())
        {
            if (InteractionPromptUI.IsBestInteractTarget(this))
            {
                TryInteract();
            }
            return;
        }

        // 2. Tương tác bằng click chuột (PC) hoặc chạm trực tiếp (Mobile) bằng Collider2D.OverlapPoint
        if (!allowDirectClickOrTouch || _collider2D == null || !_collider2D.enabled)
        {
            return;
        }

        if (!TryGetPointerDownScreenPosition(out Vector2 screenPosition, out int pointerId))
        {
            return;
        }

        if (IsPointerOverUI(pointerId))
        {
            return;
        }

        if (_cachedMainCamera == null)
        {
            _cachedMainCamera = Camera.main;
            if (_cachedMainCamera == null)
            {
                return;
            }
        }

        float cameraDepth = Mathf.Abs(_cachedMainCamera.transform.position.z - transform.position.z);
        Vector3 worldPoint = _cachedMainCamera.ScreenToWorldPoint(new Vector3(screenPosition.x, screenPosition.y, cameraDepth));

        if (_collider2D.OverlapPoint(worldPoint))
        {
            if (InteractionRangeUtility.CheckRangeOrNotifyTooFar(this, maxInteractDistance, _isPlayerInRange))
            {
                TryInteract();
            }
        }
    }

    private void OnTriggerEnter2D(Collider2D collision)
    {
        if (IsPlayerCollider(collision))
        {
            _isPlayerInRange = true;
            InteractionPromptUI.ShowPrompt(this, transform, _collider2D, _cachedPromptLabel, interactKey, GetEffectiveInteractionPriority());
        }
    }

    private void OnTriggerStay2D(Collider2D collision)
    {
        if (IsPlayerCollider(collision))
        {
            _isPlayerInRange = true;
            InteractionPromptUI.ShowPrompt(this, transform, _collider2D, _cachedPromptLabel, interactKey, GetEffectiveInteractionPriority());
        }
    }

    private void OnTriggerExit2D(Collider2D collision)
    {
        if (IsPlayerCollider(collision))
        {
            _isPlayerInRange = false;
            InteractionPromptUI.HidePrompt(this);
        }
    }

    private int GetEffectiveInteractionPriority()
    {
        // Chống Softlock Giường ngủ: ưu tiên cao hơn cho Vân Nguyệt (DeliverFeverMedicine) khi đang ở sự kiện sốt Ngày 4
        // HOẶC khi đã sửa xong Radio Ngày 5 và cần trò chuyện với Vân Nguyệt trong Phòng Ngủ trước Đêm Ngày 5
        if (storyAction == StoryInteractAction.DeliverFeverMedicine)
        {
            bool isFeverActive = GameStateManager.Instance != null
                                 && GameStateManager.Instance.GetPuzzleState(FlagBatDauTimThuoc)
                                 && !GameStateManager.Instance.GetPuzzleState(FlagVuotQuaNgay4);
            bool isDay5PostRadioTalkPending = GameStateManager.Instance != null
                                              && GameStateManager.Instance.GetPuzzleState(Chapter1Director.FlagDaSuaRadioNgay5)
                                              && !GameStateManager.Instance.GetPuzzleState(Chapter1Director.FlagDaTroChuyenVanNguyetNgay5);
            return (isFeverActive || isDay5PostRadioTalkPending)
                ? Mathf.Max(interactionPriority, 10)
                : Mathf.Min(interactionPriority, -1);
        }

        return interactionPriority;
    }

    private string ResolvePromptLabel()
    {
        if (!string.IsNullOrWhiteSpace(customPromptLabel))
        {
            return customPromptLabel.Trim();
        }

        switch (storyAction)
        {
            case StoryInteractAction.ReadNewspaperInStorage: return "Đọc Mẩu báo cũ";
            case StoryInteractAction.ReadOwnerDiary:         return "Đọc Nhật ký cô chủ";
            case StoryInteractAction.DeliverFeverMedicine:    return "Trò chuyện với Vân Nguyệt";
            case StoryInteractAction.SleepInBedroomNight1:    return "Nghỉ ngơi tại giường";
            case StoryInteractAction.EscortVanNguyetBlackout: return "Trò chuyện với Vân Nguyệt";
            default:                                          return $"Kiểm tra {gameObject.name}";
        }
    }

    /// <summary>Hàm bọc void tiện gắn trực tiếp vào UnityEvent trên Inspector nếu cần.</summary>
    public void Interact()
    {
        TryInteract();
    }

    /// <summary>Thực thi hành động cốt truyện tương ứng nếu không có UI/Hội thoại nào đang chiếm màn hình.</summary>
    public bool TryInteract()
    {
        if (_isProcessing || IsAnyBlockingUIOrDialogueActive())
        {
            return false;
        }

        _isProcessing = true;
        try
        {
            switch (storyAction)
            {
                case StoryInteractAction.ReadNewspaperInStorage:
                    return ExecuteReadNewspaperInStorage();

                case StoryInteractAction.ReadOwnerDiary:
                    return ExecuteReadOwnerDiary();

                case StoryInteractAction.DeliverFeverMedicine:
                    return ExecuteDeliverFeverMedicine();

                case StoryInteractAction.SleepInBedroomNight1:
                    return ExecuteSleepInBedroomNight1();

                case StoryInteractAction.EscortVanNguyetBlackout:
                    return ExecuteEscortVanNguyetBlackout();

                default:
                    return false;
            }
        }
        finally
        {
            _isProcessing = false;
        }
    }

    // ================= LOGIC TỪNG HÀNH ĐỘNG CỐT TRUYỆN =================

    private bool ExecuteReadNewspaperInStorage()
    {
        // Chống nhặt/đọc lặp nếu mẩu báo đã thu thập trước đó
        if (IsAlreadyCollected())
        {
            HideIfAlreadyCollected();
            return false;
        }

        // Chống Sequence Break ở Phòng Kho: bắt buộc đã nối xong hộp cầu chì (DaSuaCauChi hoặc cờ cũ Da_Noi_Cau_Chi)
        bool hasPower = GameStateManager.Instance != null
                        && (GameStateManager.Instance.GetPuzzleState(FlagDaNoiCauChi)
                            || GameStateManager.Instance.GetPuzzleState(Chapter1Director.FlagDaSuaCauChi));
        if (!hasPower)
        {
            PlaySfxSafe(AudioKeys.SFX_Keypad_Error);
            Debug.Log("[Chapter1StoryInteractable] Phòng kho tối om, cần sửa hộp cầu chì trước mới đọc được mẩu báo.");
            return false;
        }

        PlaySfxSafe(AudioKeys.SFX_Paper_Rustle);

        // Một nguồn chân lý duy nhất tại Room_PhongKho: vừa thêm vật phẩm Ch1_MauBao_ChayXem vào Túi đồ (1 lần, chống trùng)
        // vừa kích hoạt hội thoại cốt truyện Đêm 1
        GrantClueItemOnce(NewspaperItemId);

        if (Chapter1Director.Instance != null)
        {
            Chapter1Director.Instance.NotifyFuseBoxFixedAndNewspaperRead();
        }

        // Ẩn ngay vật thể Mẩu báo cũ khỏi Phòng Kho sau khi nhặt & bắt đầu đọc
        _isPlayerInRange = false;
        gameObject.SetActive(false);
        return true;
    }

    private bool ExecuteReadOwnerDiary()
    {
        // Phát tiếng lật giấy và thêm Nhật ký cô chủ vào túi đồ đúng 1 lần (chống nhân bản) rồi báo Chapter1Director
        PlaySfxSafe(AudioKeys.SFX_Paper_Rustle);
        GrantClueItemOnce(OwnerDiaryItemId);

        if (Chapter1Director.Instance != null)
        {
            Chapter1Director.Instance.NotifyOwnerDiaryRead();
        }

        // Ẩn ngay vật thể Nhật ký cô chủ khỏi Phòng Cô Chủ sau khi nhặt & bắt đầu đọc
        _isPlayerInRange = false;
        gameObject.SetActive(false);
        return true;
    }

    private bool ExecuteDeliverFeverMedicine()
    {
        if (GameStateManager.Instance == null)
        {
            return false;
        }

        // 0. Ngày 5 sau khi đã sửa xong Radio: trò chuyện với Vân Nguyệt tại Phòng Ngủ rồi mới chuyển sang ĐÊM NGÀY 5
        if (GameStateManager.Instance.GetPuzzleState(Chapter1Director.FlagDaSuaRadioNgay5)
            && !GameStateManager.Instance.GetPuzzleState(Chapter1Director.FlagDaTroChuyenVanNguyetNgay5))
        {
            if (Chapter1Director.Instance != null)
            {
                return Chapter1Director.Instance.TryTriggerDay5BedroomDialogue();
            }

            return false;
        }

        // 1. Chưa bước sang giai đoạn tìm thuốc Ngày 4 -> Vân Nguyệt chỉ đang nghỉ ngơi
        if (!GameStateManager.Instance.GetPuzzleState(FlagBatDauTimThuoc))
        {
            Debug.Log("[Chapter1StoryInteractable] Vân Nguyệt đang nghỉ ngơi.");
            return false;
        }

        // 2. Đã vượt qua Ngày 4 trước đó -> thoát ngay để tránh kích hoạt lặp cắt cảnh
        if (GameStateManager.Instance.GetPuzzleState(FlagVuotQuaNgay4))
        {
            return false;
        }

        // 3. Kiểm tra đã lấy Thuốc hạ sốt ở Phòng Y Tế hay chưa
        if (InventoryManager.Instance == null || !InventoryManager.Instance.HasItem(FeverMedicineItemId))
        {
            PlaySfxSafe(AudioKeys.SFX_Keypad_Error);
            Debug.Log("[Chapter1StoryInteractable] Cần tìm Thuốc hạ sốt ở Phòng Y Tế trước.");
            return false;
        }

        // 4. Đủ thuốc: trừ vật phẩm, phát SFX và chuyển mạch cốt truyện hạ sốt Ngày 4 -> Đêm Ngày 5
        InventoryManager.Instance.RemoveItem(FeverMedicineItemId, 1);
        PlaySfxSafe(AudioKeys.SFX_Item_Pickup);

        if (Chapter1Director.Instance != null)
        {
            Chapter1Director.Instance.NotifyFeverMedicineDelivered();
        }

        return true;
    }

    private bool ExecuteSleepInBedroomNight1()
    {
        // 1. Chưa sửa xong hộp cầu chì (kiểm tra cả cờ mới DaSuaCauChi và cờ cũ Da_Noi_Cau_Chi) -> hiện thoại nhắc kiểm tra hộp cầu chì
        bool hasFixedFuseBox = GameStateManager.Instance != null
                               && (GameStateManager.Instance.GetPuzzleState(Chapter1Director.FlagDaSuaCauChi)
                                   || GameStateManager.Instance.GetPuzzleState(FlagDaNoiCauChi));
        if (!hasFixedFuseBox)
        {
            PlaySfxSafe(AudioKeys.SFX_Keypad_Error);
            if (Chapter1Director.Instance != null)
            {
                Chapter1Director.Instance.ShowNight1BedNeedPowerDialogue();
            }
            Debug.Log("[Chapter1StoryInteractable] Ngoài kia vẫn đang cúp điện, phải kiểm tra hộp cầu chì trước.");
            return false;
        }

        // 2. Chống ngủ lặp: nếu đã hoàn thành Đêm 1 (DaHoanThanhDem1 hoặc Kham_Pha_Biet_Thu) thì không chuyển ngày lại
        // Ngoại lệ Ngày 5 sau khi sửa Radio: nếu người chơi bấm nhầm Giường ngủ thì cũng tự nối sang thoại với Vân Nguyệt chống kẹt
        if (GameStateManager.Instance.GetPuzzleState(Chapter1Director.FlagDaSuaRadioNgay5)
            && !GameStateManager.Instance.GetPuzzleState(Chapter1Director.FlagDaTroChuyenVanNguyetNgay5))
        {
            if (Chapter1Director.Instance != null)
            {
                return Chapter1Director.Instance.TryTriggerDay5BedroomDialogue();
            }

            return false;
        }

        bool hasCompletedNight1 = GameStateManager.Instance.GetPuzzleState(Chapter1Director.FlagDaHoanThanhDem1)
                                  || GameStateManager.Instance.GetPuzzleState(FlagKhamPhaBietThu);
        if (hasCompletedNight1)
        {
            Debug.Log("[Chapter1StoryInteractable] Trời đã sáng rồi, cần đi khám phá biệt thự.");
            return false;
        }

        // 3. Nếu đã sửa cầu chì nhưng chưa nói chuyện với Vân Nguyệt trong Phòng Ngủ -> kích hoạt thoại với Vân Nguyệt trước (chống Softlock)
        bool hasTalkedToVanNguyet = GameStateManager.Instance.GetPuzzleState(Chapter1Director.FlagDaNoiChuyenVanNguyetDem1);
        if (!hasTalkedToVanNguyet)
        {
            if (Chapter1Director.Instance != null)
            {
                Chapter1Director.Instance.TryTriggerNight1VanNguyetDialogueNow();
            }
            return false;
        }

        // 4. Đủ điều kiện (DaSuaCauChi && DaNoiChuyenVanNguyetDem1 && !DaHoanThanhDem1) -> chuyển sang Ngày 2
        if (Chapter1Director.Instance != null)
        {
            Chapter1Director.Instance.NotifyNight1SleepCompleted();
        }

        return true;
    }

    private bool ExecuteEscortVanNguyetBlackout()
    {
        if (Chapter1Director.Instance == null)
        {
            Debug.LogWarning("[Chapter1StoryInteractable] Thiếu Chapter1Director.Instance để kích hoạt dẫn đường Vân Nguyệt.");
            return false;
        }

        // Chỉ kích hoạt thoại đề nghị dẫn về Phòng Ngủ khi đang cúp điện và chưa dẫn Vân Nguyệt
        return Chapter1Director.Instance.StartVanNguyetEscortOfferDialogue();
    }

    // ================= TIỆN ÍCH CHUNG =================

    /// <summary>
    /// Kiểm tra vật thể cốt truyện đã được thu thập trước đó hay chưa.
    /// Chỉ áp dụng cho vật phẩm nhặt 1 lần (Mẩu báo cũ, Nhật ký cô chủ); Vân Nguyệt và Giường ngủ luôn trả về false.
    /// </summary>
    private bool IsAlreadyCollected()
    {
        switch (storyAction)
        {
            case StoryInteractAction.ReadNewspaperInStorage:
                // Kiểm tra đồng thời cờ cốt truyện & Túi đồ để chống hồi sinh và chống nhặt trùng
                return (GameStateManager.Instance != null && GameStateManager.Instance.GetPuzzleState(FlagDaDocBaiBaoCu))
                       || HasItemInInventory(ResolveRewardItemId(NewspaperItemId));

            case StoryInteractAction.ReadOwnerDiary:
                return (GameStateManager.Instance != null && GameStateManager.Instance.GetPuzzleState(FlagDaDocNhatKyCoChu))
                       || HasItemInInventory(ResolveRewardItemId(OwnerDiaryItemId));

            case StoryInteractAction.DeliverFeverMedicine:
            case StoryInteractAction.SleepInBedroomNight1:
            default:
                return false;
        }
    }

    private void HideIfAlreadyCollected()
    {
        if (IsAlreadyCollected())
        {
            _isPlayerInRange = false;
            gameObject.SetActive(false);
        }
    }

    private string ResolveRewardItemId(string fallbackItemId)
    {
        return rewardItem != null && !string.IsNullOrEmpty(rewardItem.itemId)
            ? rewardItem.itemId
            : fallbackItemId;
    }

    private static bool HasItemInInventory(string itemId)
    {
        return InventoryManager.Instance != null
               && !string.IsNullOrEmpty(itemId)
               && InventoryManager.Instance.HasItem(itemId);
    }

    private void GrantClueItemOnce(string fallbackItemId)
    {
        if (InventoryManager.Instance == null)
        {
            return;
        }

        string targetId = ResolveRewardItemId(fallbackItemId);
        if (string.IsNullOrEmpty(targetId) || InventoryManager.Instance.HasItem(targetId))
        {
            return;
        }

        if (rewardItem != null)
        {
            InventoryManager.Instance.AddItem(rewardItem);
        }
        else
        {
            InventoryManager.Instance.AddItem(targetId);
        }
    }

    private static void PlaySfxSafe(string sfxId)
    {
        if (AudioManager.Instance != null && !string.IsNullOrEmpty(sfxId))
        {
            AudioManager.Instance.PlaySFX(sfxId);
        }
    }

    private static bool IsPlayerCollider(Collider2D collision)
    {
        if (collision == null) return false;
        return collision.CompareTag("Player") || collision.GetComponent<PlayerController>() != null;
    }

    private static bool IsAnyBlockingUIOrDialogueActive()
    {
        if (RoomTransitionManager.Instance != null && RoomTransitionManager.Instance.IsTransitioning) return true;
        if (DialogueManager.Instance != null && DialogueManager.Instance.IsDialogueActive) return true;
        if (KeypadUIController.Instance != null && KeypadUIController.Instance.IsOpen) return true;
        if (InventoryUIController.Instance != null && InventoryUIController.Instance.IsPopupOpen) return true;
        if (ItemInspectUIController.Instance != null && ItemInspectUIController.Instance.IsOpen) return true;
        if (PauseMenuController.Instance != null && PauseMenuController.Instance.IsPaused) return true;
        if (SettingsUIController.Instance != null && SettingsUIController.Instance.IsOpen) return true;
        if (StoryCardUIController.Instance != null && StoryCardUIController.Instance.IsShowing) return true;
        if (FuseBoxUIController.Instance != null && FuseBoxUIController.Instance.IsOpen) return true;
        if (MedicineCabinetUIController.Instance != null && MedicineCabinetUIController.Instance.IsOpen) return true;
        if (LightboxClueUIController.Instance != null && LightboxClueUIController.Instance.IsOpen) return true;
        return false;
    }

    private bool WasInteractKeyPressed()
    {
        return PCInputBindings.WasInteractKeyPressed();
    }

    private static bool TryGetPointerDownScreenPosition(out Vector2 screenPosition, out int pointerId)
    {
        screenPosition = Vector2.zero;
        pointerId = -1;

#if ENABLE_INPUT_SYSTEM
        Touchscreen touchscreen = Touchscreen.current;
        if (touchscreen != null)
        {
            var touches = touchscreen.touches;
            for (int i = 0; i < touches.Count; i++)
            {
                if (touches[i].press.wasPressedThisFrame)
                {
                    screenPosition = touches[i].position.ReadValue();
                    pointerId = touches[i].touchId.ReadValue();
                    return true;
                }
            }
        }

        Mouse mouse = Mouse.current;
        if (mouse != null && mouse.leftButton.wasPressedThisFrame)
        {
            screenPosition = mouse.position.ReadValue();
            pointerId = -1;
            return true;
        }

        return false;
#elif ENABLE_LEGACY_INPUT_MANAGER
        if (Input.touchCount > 0)
        {
            for (int i = 0; i < Input.touchCount; i++)
            {
                Touch touch = Input.GetTouch(i);
                if (touch.phase == TouchPhase.Began)
                {
                    screenPosition = touch.position;
                    pointerId = touch.fingerId;
                    return true;
                }
            }
        }

        if (Input.GetMouseButtonDown(0))
        {
            screenPosition = Input.mousePosition;
            pointerId = -1;
            return true;
        }

        return false;
#else
        return false;
#endif
    }

    private static bool IsPointerOverUI(int activeTouchPointerId)
    {
        if (EventSystem.current == null)
        {
            return false;
        }

        if (activeTouchPointerId >= 0 && EventSystem.current.IsPointerOverGameObject(activeTouchPointerId))
        {
            return true;
        }

        return EventSystem.current.IsPointerOverGameObject();
    }
}
