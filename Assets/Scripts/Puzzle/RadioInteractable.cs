using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Điểm tương tác chiếc Radio cũ tại Sảnh chính (Room_SanhChinh) cho ải Ban ngày Ngày 5:
/// - Trước Day5_SoTan_Gameplay: hiện câu thoại ngắn báo radio phủ bụi chưa cần dùng tới.
/// - Trong Day5_SoTan_Gameplay: hỗ trợ cả dùng vật phẩm đang cầm từ Inventory lẫn tự động lắp QoL
///   khi người chơi mang sẵn Ch1_PinRadio / Ch1_AngTenRadio trong túi đồ; khi đủ cả 2 sẽ mở RadioTunerUIController.
/// - Sau Da_Sua_Radio_Ngay_5: báo chiếc radio đang để chế độ chờ dò tín hiệu cứu hộ.
/// Hỗ trợ cả phím E (khi đứng trong BoxCollider2D Trigger) lẫn Point-and-Click PC & Mobile.
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class RadioInteractable : MonoBehaviour
{
    private const string PinItemId = "Ch1_PinRadio";
    private const string AntennaItemId = "Ch1_AngTenRadio";

    private const string MsgBeforeDay5 = "Một chiếc radio cũ phủ bụi, thiếu cả pin lẫn ăng-ten. Hiện tại chưa cần dùng tới.";
    private const string MsgInstalledPin = "Đã lắp pin đại vào chiếc radio cũ.";
    private const string MsgInstalledAntenna = "Đã gắn thanh ăng-ten đồng vào radio.";
    private const string MsgPinAlreadyInstalled = "Pin đại đã được lắp sẵn vào chiếc radio rồi.";
    private const string MsgAntennaAlreadyInstalled = "Thanh ăng-ten đồng đã được gắn vào chiếc radio rồi.";
    private const string MsgWrongItem = "Thứ này không lắp vào chiếc radio được.";
    private const string MsgMissingBoth = "Chiếc radio cũ vẫn thiếu pin đại dự phòng (Phòng Kho) và đoạn ăng-ten đồng (Phòng Cô Chủ).";
    private const string MsgMissingPin = "Chiếc radio đã có ăng-ten nhưng vẫn còn thiếu pin đại dự phòng — hãy thử tìm trong Phòng Kho.";
    private const string MsgMissingAntenna = "Chiếc radio đã có pin nhưng vẫn còn thiếu đoạn ăng-ten đồng — hãy thử tìm trong Phòng Cô Chủ.";
    private const string MsgStandbyAfterSolved = "Chiếc radio đang để chế độ chờ dò tín hiệu cứu hộ.";

    [Header("Cài đặt tương tác (PC & Mobile)")]
    [Tooltip("Phím tương tác khi nhân vật đứng trong vùng BoxCollider2D Trigger trên PC.")]
    [SerializeField] private KeyCode interactKey = PCInputBindings.InteractKey;

    [Tooltip("Cho phép click chuột (PC) hoặc chạm trực tiếp (Mobile) lên Collider2D của chiếc radio.")]
    [SerializeField] private bool allowDirectClickOrTouch = true;

    [Tooltip("Tầm tương tác tối đa (World Units) tính từ MainCharacter tới điểm gần nhất trên Collider2D của chiếc radio.")]
    [SerializeField] private float maxInteractDistance = InteractionRangeUtility.DefaultMaxInteractDistance;

    [Header("Nhãn gợi ý nổi & Ẩn Placeholder")]
    [Tooltip("Nội dung hiển thị trên nhãn [E] nổi.")]
    [SerializeField] private string promptLabel = "Kiểm tra Radio cũ";

    [Tooltip("Bật (true) sau khi đã căn đúng vị trí trên tranh nền để ẩn ô vuông placeholder (alpha = 0).")]
    [SerializeField] private bool hidePlaceholderVisual = false;

    [Tooltip("Độ ưu tiên tương tác khi chồng vùng Trigger với vật thể khác.")]
    [SerializeField] private int interactionPriority = 5;

    private Collider2D _collider2D;
    private SpriteRenderer _spriteRenderer;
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

        _spriteRenderer = GetComponent<SpriteRenderer>();
        _cachedMainCamera = Camera.main;
        if (hidePlaceholderVisual)
        {
            InteractionPromptUI.ApplyPlaceholderVisualAlpha(_spriteRenderer, true);
        }
        else if (_spriteRenderer != null && _spriteRenderer.sprite != null && _spriteRenderer.color.a <= 0.001f)
        {
            Color c = _spriteRenderer.color;
            c.a = 1f;
            _spriteRenderer.color = c;
        }
    }

    private void OnValidate()
    {
        if (hidePlaceholderVisual)
        {
            InteractionPromptUI.ApplyPlaceholderVisualAlpha(GetComponent<SpriteRenderer>(), true);
        }
    }

    private void OnDisable()
    {
        _isPlayerInRange = false;
        _isProcessing = false;
        InteractionPromptUI.HidePrompt(this);
    }

    private void Update()
    {
        // 1. Tương tác bằng phím PC (E) khi đứng trong vùng Trigger
        if (_isPlayerInRange && WasInteractKeyPressed())
        {
            if (InteractionPromptUI.IsBestInteractTarget(this))
            {
                TryInteract();
                return;
            }
        }

        // 2. Tương tác bấm/chạm trực tiếp lên Collider2D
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

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (!IsPlayerCollider(other)) return;

        _isPlayerInRange = true;
        InteractionPromptUI.ShowPrompt(this, transform, _collider2D, ResolveCurrentPromptLabel(), interactKey, interactionPriority);
    }

    private void OnTriggerStay2D(Collider2D other)
    {
        if (!IsPlayerCollider(other)) return;

        if (!_isPlayerInRange)
        {
            _isPlayerInRange = true;
        }

        InteractionPromptUI.ShowPrompt(this, transform, _collider2D, ResolveCurrentPromptLabel(), interactKey, interactionPriority);
    }

    private void OnTriggerExit2D(Collider2D other)
    {
        if (!IsPlayerCollider(other)) return;

        _isPlayerInRange = false;
        InteractionPromptUI.HidePrompt(this);
    }

    private static bool IsPlayerCollider(Collider2D collision)
    {
        if (collision == null) return false;
        return collision.CompareTag("Player") || collision.GetComponent<PlayerController>() != null;
    }

    // ================= LOGIC TƯƠNG TÁC RADIO =================

    /// <summary>Hàm bọc không trả về giá trị để gắn trực tiếp vào UnityEvent / Button nếu cần.</summary>
    public void Interact()
    {
        TryInteract();
    }

    /// <summary>Xử lý tương tác với chiếc Radio cũ theo đúng tiến độ Ngày 5 và vật phẩm trong túi đồ.</summary>
    public bool TryInteract()
    {
        if (_isProcessing || IsInteractionBlocked())
        {
            return false;
        }

        _isProcessing = true;
        try
        {
            GameStateManager state = GameStateManager.Instance;
            if (state == null)
            {
                ShowSingleLineMessage("radio_fallback_before", MsgBeforeDay5);
                return false;
            }

            // 1. Đã sửa xong Radio ở Ngày 5 -> chế độ chờ
            if (state.GetPuzzleState(Chapter1Director.FlagDaSuaRadioNgay5))
            {
                ShowSingleLineMessage("radio_standby_msg", MsgStandbyAfterSolved);
                return true;
            }

            // 2. Trước giai đoạn Day5_SoTan_Gameplay (chưa vượt qua Ngày 4)
            bool isDay5EvacPhase = IsInDay5RadioStage(state);
            if (!isDay5EvacPhase)
            {
                ShowSingleLineMessage("radio_before_day5_msg", MsgBeforeDay5);
                return true;
            }

            // 3. Trong giai đoạn Day5_SoTan_Gameplay (chưa sửa xong Radio)
            bool hasPinInstalled = state.GetPuzzleState(Chapter1Director.FlagDaLapPinRadio);
            bool hasAntennaInstalled = state.GetPuzzleState(Chapter1Director.FlagDaLapAngTenRadio);

            string equippedId = InventoryUIController.Instance != null
                ? InventoryUIController.Instance.EquippedItemId
                : string.Empty;

            // 3a. Ưu tiên kiểm tra vật phẩm người chơi đang cầm từ Inventory
            if (!string.IsNullOrEmpty(equippedId))
            {
                if (string.Equals(equippedId, PinItemId, StringComparison.OrdinalIgnoreCase))
                {
                    if (hasPinInstalled)
                    {
                        ShowSingleLineMessage("radio_pin_exists", MsgPinAlreadyInstalled);
                        return true;
                    }

                    if (TryInstallComponent(state, PinItemId, Chapter1Director.FlagDaLapPinRadio, clearEquipped: true))
                    {
                        ShowSingleLineMessage("radio_install_pin", MsgInstalledPin);
                        return true;
                    }
                }
                else if (string.Equals(equippedId, AntennaItemId, StringComparison.OrdinalIgnoreCase))
                {
                    if (hasAntennaInstalled)
                    {
                        ShowSingleLineMessage("radio_antenna_exists", MsgAntennaAlreadyInstalled);
                        return true;
                    }

                    if (TryInstallComponent(state, AntennaItemId, Chapter1Director.FlagDaLapAngTenRadio, clearEquipped: true))
                    {
                        ShowSingleLineMessage("radio_install_antenna", MsgInstalledAntenna);
                        return true;
                    }
                }
                else
                {
                    ShowSingleLineMessage("radio_wrong_item", MsgWrongItem);
                    return false;
                }
            }

            // 3b. QoL: nếu người chơi không cầm sẵn trên tay nhưng có linh kiện trong túi đồ -> tự động lắp luôn
            if (!hasPinInstalled && InventoryManager.Instance != null && InventoryManager.Instance.HasItem(PinItemId))
            {
                if (TryInstallComponent(state, PinItemId, Chapter1Director.FlagDaLapPinRadio, clearEquipped: false))
                {
                    ShowSingleLineMessage("radio_auto_install_pin", MsgInstalledPin);
                    return true;
                }
            }

            if (!hasAntennaInstalled && InventoryManager.Instance != null && InventoryManager.Instance.HasItem(AntennaItemId))
            {
                if (TryInstallComponent(state, AntennaItemId, Chapter1Director.FlagDaLapAngTenRadio, clearEquipped: false))
                {
                    ShowSingleLineMessage("radio_auto_install_antenna", MsgInstalledAntenna);
                    return true;
                }
            }

            // 3c. Đã lắp đủ cả Pin & Ăng-ten -> mở mini-game dò sóng Radio
            if (hasPinInstalled && hasAntennaInstalled)
            {
                OpenRadioTunerPuzzle();
                return true;
            }

            // 3d. Chưa đủ linh kiện -> báo rõ đang thiếu món nào & phòng cần tìm
            if (!hasPinInstalled && !hasAntennaInstalled)
            {
                ShowSingleLineMessage("radio_missing_both", MsgMissingBoth);
            }
            else if (!hasPinInstalled)
            {
                ShowSingleLineMessage("radio_missing_pin", MsgMissingPin);
            }
            else
            {
                ShowSingleLineMessage("radio_missing_antenna", MsgMissingAntenna);
            }

            return true;
        }
        finally
        {
            _isProcessing = false;
        }
    }

    private bool TryInstallComponent(GameStateManager state, string itemId, string flagId, bool clearEquipped)
    {
        if (state == null || InventoryManager.Instance == null || !InventoryManager.Instance.HasItem(itemId))
        {
            return false;
        }

        // Chống softlock: đặt cờ đã lắp TRƯỚC khi tiêu thụ vật phẩm khỏi Inventory
        state.SetPuzzleState(flagId, true);
        InventoryManager.Instance.RemoveItem(itemId, 1);

        if (clearEquipped && InventoryUIController.Instance != null)
        {
            InventoryUIController.Instance.ClearEquippedItem();
        }
        else if (InventoryUIController.Instance != null
                 && string.Equals(InventoryUIController.Instance.EquippedItemId, itemId, StringComparison.OrdinalIgnoreCase))
        {
            InventoryUIController.Instance.ClearEquippedItem();
        }

        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.PlaySFX(AudioKeys.SFX_Fuse_Switch);
        }

        state.SaveGameProgress();
        return true;
    }

    private void OpenRadioTunerPuzzle()
    {
        if (RadioTunerUIController.Instance != null)
        {
            RadioTunerUIController.Instance.OpenPuzzle(HandleRadioPuzzleSolved);
            return;
        }

        // Fallback chống softlock nếu Scene chưa dựng RadioTunerCanvas
        Debug.LogWarning("[RadioInteractable] Không tìm thấy RadioTunerUIController trong Scene — tự động hoàn tất cờ radio để tránh softlock.");
        if (GameStateManager.Instance != null)
        {
            GameStateManager.Instance.SetPuzzleState(Chapter1Director.FlagDaSuaRadioNgay5, true);
            GameStateManager.Instance.SaveGameProgress();
        }

        HandleRadioPuzzleSolved();
    }

    private static void HandleRadioPuzzleSolved()
    {
        if (Chapter1Director.Instance != null)
        {
            Chapter1Director.Instance.HandleDay5RadioSolved();
        }
    }

    private static bool IsInDay5RadioStage(GameStateManager state)
    {
        if (Chapter1Director.Instance != null)
        {
            Chapter1Stage stage = Chapter1Director.Instance.ResolveCurrentStageFromState();
            return stage == Chapter1Stage.Day5_SoTan_Gameplay;
        }

        return state.GetPuzzleState("Vuot_Qua_Ngay_4")
               && !state.GetPuzzleState(Chapter1Director.FlagDaSuaRadioNgay5)
               && !state.GetPuzzleState("Main_Bi_Ngat");
    }

    private string ResolveCurrentPromptLabel()
    {
        GameStateManager state = GameStateManager.Instance;
        if (state != null && IsInDay5RadioStage(state))
        {
            bool hasPin = state.GetPuzzleState(Chapter1Director.FlagDaLapPinRadio);
            bool hasAntenna = state.GetPuzzleState(Chapter1Director.FlagDaLapAngTenRadio);
            if (hasPin && hasAntenna)
            {
                return "Dò sóng Radio cũ";
            }

            return "Sửa Radio cũ";
        }

        return string.IsNullOrWhiteSpace(promptLabel) ? "Kiểm tra Radio cũ" : promptLabel;
    }

    private static void ShowSingleLineMessage(string dialogueId, string text)
    {
        if (DialogueManager.Instance == null)
        {
            Debug.Log($"[RadioInteractable] {text}");
            return;
        }

        DialogueSequence sequence = new DialogueSequence
        {
            dialogueID = dialogueId,
            lines = new List<DialogueLine>
            {
                new DialogueLine
                {
                    speaker = "{playerName}",
                    text = text,
                    portrait = "Main_BinhThuong"
                }
            },
            choices = new List<DialogueChoice>()
        };

        DialogueManager.Instance.StartInlineDialogue(sequence);
    }

    private static bool IsInteractionBlocked()
    {
        if (DialogueManager.Instance != null && DialogueManager.Instance.IsDialogueActive) return true;
        if (RoomTransitionManager.Instance != null && RoomTransitionManager.Instance.IsTransitioning) return true;
        if (InventoryUIController.Instance != null && InventoryUIController.Instance.IsPopupOpen) return true;
        if (PauseMenuController.Instance != null && PauseMenuController.Instance.IsPaused) return true;
        if (SettingsUIController.Instance != null && SettingsUIController.Instance.IsOpen) return true;
        if (StoryCardUIController.Instance != null && StoryCardUIController.Instance.IsShowing) return true;
        if (RadioTunerUIController.Instance != null && RadioTunerUIController.Instance.IsOpen) return true;
        if (CutsceneVideoManager.Instance != null && CutsceneVideoManager.Instance.IsPlaying) return true;
        if (FuseBoxUIController.Instance != null && FuseBoxUIController.Instance.IsOpen) return true;
        if (KeypadUIController.Instance != null && KeypadUIController.Instance.IsOpen) return true;
        if (MedicineCabinetUIController.Instance != null && MedicineCabinetUIController.Instance.IsOpen) return true;
        if (LightboxClueUIController.Instance != null && LightboxClueUIController.Instance.IsOpen) return true;
        return false;
    }

    private static bool WasInteractKeyPressed()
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
        if (EventSystem.current == null) return false;
        if (activeTouchPointerId >= 0 && EventSystem.current.IsPointerOverGameObject(activeTouchPointerId)) return true;
        return EventSystem.current.IsPointerOverGameObject();
    }
}
