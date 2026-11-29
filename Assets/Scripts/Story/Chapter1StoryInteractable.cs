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
    SleepInBedroomNight1    // Ngủ tại Giường ngủ Phòng Ngủ để chuyển từ Đêm 1 sang Ngày 2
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
    [SerializeField] private KeyCode interactKey = KeyCode.E;

    [Tooltip("Cho phép click chuột (PC) hoặc chạm cảm ứng trực tiếp (Mobile) lên Collider2D của vật thể.")]
    [SerializeField] private bool allowDirectClickOrTouch = true;

    // Cache sẵn Component trong Awake() — tuyệt đối không gọi Find() hay GetComponent() trong Update()
    private Collider2D _collider2D;
    private Camera _cachedMainCamera;
    private bool _isPlayerInRange;
    private bool _isProcessing;

    private void Awake()
    {
        _collider2D = GetComponent<Collider2D>();
        if (_collider2D != null)
        {
            _collider2D.isTrigger = true;
        }

        _cachedMainCamera = Camera.main;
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
    }

    private void Update()
    {
        // 1. Tương tác bằng phím PC (E) khi đứng trong vùng Trigger (không bị vị trí con trỏ chuột trên HUD chặn)
        if (_isPlayerInRange && WasInteractKeyPressed())
        {
            TryInteract();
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
            TryInteract();
        }
    }

    private void OnTriggerEnter2D(Collider2D collision)
    {
        if (IsPlayerCollider(collision))
        {
            _isPlayerInRange = true;
        }
    }

    private void OnTriggerStay2D(Collider2D collision)
    {
        if (!_isPlayerInRange && IsPlayerCollider(collision))
        {
            _isPlayerInRange = true;
        }
    }

    private void OnTriggerExit2D(Collider2D collision)
    {
        if (IsPlayerCollider(collision))
        {
            _isPlayerInRange = false;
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
        // 1. Chưa bước sang giai đoạn tìm thuốc Ngày 4 -> Vân Nguyệt chỉ đang nghỉ ngơi
        if (GameStateManager.Instance == null || !GameStateManager.Instance.GetPuzzleState(FlagBatDauTimThuoc))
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

    // ================= TIỆN ÍCH CHUNG =================

    /// <summary>
    /// Kiểm tra vật thể cốt truyện đã được thu thập trước đó hay chưa.
    /// Chỉ áp dụng cho vật phẩm nhặt 1 lần (Mẩu báo cũ, Nhật ký cô chủ); Vân Nguyệt và Giường ngủ luôn trả về false.
    /// </summary>
    private bool IsAlreadyCollected()
    {
        if (GameStateManager.Instance == null)
        {
            return false;
        }

        switch (storyAction)
        {
            case StoryInteractAction.ReadNewspaperInStorage:
                return GameStateManager.Instance.GetPuzzleState(FlagDaDocBaiBaoCu);

            case StoryInteractAction.ReadOwnerDiary:
                return GameStateManager.Instance.GetPuzzleState(FlagDaDocNhatKyCoChu);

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

    private void GrantClueItemOnce(string fallbackItemId)
    {
        if (InventoryManager.Instance == null)
        {
            return;
        }

        string targetId = rewardItem != null && !string.IsNullOrEmpty(rewardItem.itemId)
            ? rewardItem.itemId
            : fallbackItemId;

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
        return false;
    }

    private bool WasInteractKeyPressed()
    {
#if ENABLE_INPUT_SYSTEM
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && interactKey == KeyCode.E && keyboard.eKey.wasPressedThisFrame)
        {
            return true;
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(interactKey))
        {
            return true;
        }
#endif
        return false;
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
