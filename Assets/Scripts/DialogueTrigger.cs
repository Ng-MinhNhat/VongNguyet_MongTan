using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

[RequireComponent(typeof(BoxCollider2D))] // Đảm bảo luôn có vùng va chạm
public class DialogueTrigger : MonoBehaviour
{
    [Header("Dữ liệu Hội thoại")]
    [Tooltip("Kéo file JSON kịch bản (VD: Scene04_Ngay2_3.json) vào ô này")]
    [SerializeField] private TextAsset dialogueFile;

    [Tooltip("ID của đoạn thoại muốn gọi (VD: manh_moi_anh_be_gai)")]
    [SerializeField] private string sequenceID = "intro_01";
    
    [Header("Cài đặt tương tác")]
    [Tooltip("Phím dùng để tương tác khi đứng gần")]
    [SerializeField] private KeyCode interactKey = PCInputBindings.InteractKey;

    [Tooltip("Tầm tương tác tối đa (World Units) tính từ MainCharacter tới điểm gần nhất trên Collider2D.")]
    [SerializeField] private float maxInteractDistance = InteractionRangeUtility.DefaultMaxInteractDistance;

    [Header("Nhãn gợi ý nổi & Ẩn Placeholder")]
    [Tooltip("Nội dung hiển thị trên nhãn [E] nổi (VD: Kiểm tra Két sắt). Để trống sẽ tự suy ra từ tên vật thể.")]
    [SerializeField] private string customPromptLabel = string.Empty;

    [Tooltip("Bật (true) sau khi đã căn xong vị trí trên tranh để ẩn ô vuông placeholder (alpha = 0) mà vẫn giữ BoxCollider2D và nhãn [E].")]
    [SerializeField] private bool hidePlaceholderVisual = false;

    // Biến để biết nhân vật có đang đứng trong vùng tương tác hay không
    private bool isPlayerInRange = false;

    // Cache sẵn Component và nhãn ở Awake() để tuyệt đối không gọi GetComponent() trong Update()
    private ItemLockPuzzle _itemLockPuzzle;
    private Collider2D _collider2D;
    private SpriteRenderer _spriteRenderer;
    private string _cachedPromptLabel;

    private void Awake()
    {
        _itemLockPuzzle = GetComponent<ItemLockPuzzle>();
        _collider2D = GetComponent<Collider2D>();
        _spriteRenderer = GetComponent<SpriteRenderer>();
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

    private void OnDisable()
    {
        // Edge Case chuyển phòng: khi RoomNode tắt GameObject lúc người chơi đứng trong vùng Trigger,
        // Unity không gọi OnTriggerExit2D -> phải reset cờ và ẩn nhãn gợi ý để tránh kẹt trạng thái
        isPlayerInRange = false;
        InteractionPromptUI.HidePrompt(this);
    }

    private void Update()
    {
        // Thoát sớm khi người chơi đứng ngoài vùng tương tác
        if (!isPlayerInRange) return;

        // Edge Case: chặn lọt phím tương tác (E) khi đang Pause, chuyển phòng, mở Popup Kho đồ, mở Keypad hoặc đang Soi manh mối
        if (PauseMenuController.Instance != null && PauseMenuController.Instance.IsPaused) return;
        if (RoomTransitionManager.Instance != null && RoomTransitionManager.Instance.IsTransitioning) return;
        if (InventoryUIController.Instance != null && InventoryUIController.Instance.IsPopupOpen) return;
        if (KeypadUIController.Instance != null && KeypadUIController.Instance.IsOpen) return;
        if (ItemInspectUIController.Instance != null && ItemInspectUIController.Instance.IsOpen) return;

        if (!WasInteractKeyPressed()) return;

        // Nếu vật thể có gắn ItemLockPuzzle (VD: Két Sắt) -> nhường quyền xử lý chính cho câu đố
        if (_itemLockPuzzle != null)
        {
            _itemLockPuzzle.TryInteract();
            return;
        }

        // Đối tượng hội thoại thông thường: giữ nguyên luồng kích hoạt đoạn thoại mặc định
        PlayDialogue();
    }

    // Bắt sự kiện khi có vật thể chạm vào vùng Trigger
    private void OnTriggerEnter2D(Collider2D collision)
    {
        // Kiểm tra xem vật chạm vào có phải là Nhân vật chính (Player) không
        if (IsPlayerCollider(collision))
        {
            isPlayerInRange = true;
            InteractionPromptUI.ShowPrompt(this, transform, _collider2D, _cachedPromptLabel, interactKey);
            Debug.Log("[DialogueTrigger] Đã vào vùng tương tác. Bấm 'E' để tương tác.");
        }
    }

    private void OnTriggerStay2D(Collider2D collision)
    {
        if (!isPlayerInRange && IsPlayerCollider(collision))
        {
            isPlayerInRange = true;
            InteractionPromptUI.ShowPrompt(this, transform, _collider2D, _cachedPromptLabel, interactKey);
        }
    }

    // Bắt sự kiện khi vật thể rời khỏi vùng Trigger
    private void OnTriggerExit2D(Collider2D collision)
    {
        if (IsPlayerCollider(collision))
        {
            isPlayerInRange = false;
            InteractionPromptUI.HidePrompt(this);
            Debug.Log("[DialogueTrigger] Đã rời khỏi vùng tương tác.");
        }
    }

    private static bool IsPlayerCollider(Collider2D collision)
    {
        if (collision == null) return false;
        return collision.CompareTag("Player") || collision.GetComponent<PlayerController>() != null;
    }

    private string ResolvePromptLabel()
    {
        if (!string.IsNullOrWhiteSpace(customPromptLabel))
        {
            return customPromptLabel.Trim();
        }

        if (gameObject.name.IndexOf("KetSat", System.StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return "Kiểm tra Két sắt";
        }

        return $"Kiểm tra {gameObject.name}";
    }

    private bool WasInteractKeyPressed()
    {
        return PCInputBindings.WasInteractKeyPressed();
    }

    /// <summary>Gọi đoạn thoại mặc định theo trường sequenceID cấu hình trên Inspector.</summary>
    public void PlayDialogue()
    {
        if (!InteractionRangeUtility.CheckRangeOrNotifyTooFar(this, maxInteractDistance, isPlayerInRange))
        {
            return;
        }

        PlaySequence(sequenceID);
    }

    /// <summary>
    /// Gọi bất kỳ nhánh thoại nào trong cùng file dialogueFile.
    /// Có thể kéo thả trực tiếp vào các UnityEvent của ItemLockPuzzle trên Inspector (truyền ID nhánh thoại dạng chuỗi).
    /// </summary>
    public void PlaySequence(string overrideSequenceID)
    {
        // Edge Case: chặn kích hoạt hội thoại mới khi đang Pause, đang Fade chuyển phòng hoặc bảng Keypad đang mở
        if (PauseMenuController.Instance != null && PauseMenuController.Instance.IsPaused)
        {
            return;
        }

        if (RoomTransitionManager.Instance != null && RoomTransitionManager.Instance.IsTransitioning)
        {
            return;
        }

        if (KeypadUIController.Instance != null && KeypadUIController.Instance.IsOpen)
        {
            return;
        }

        if (ItemInspectUIController.Instance != null && ItemInspectUIController.Instance.IsOpen)
        {
            return;
        }

        // Kiểm tra an toàn tránh NullReferenceException và chặn bật chồng khi hội thoại đang chạy
        if (DialogueManager.Instance == null)
        {
            Debug.LogError("[DialogueTrigger] LỖI: DialogueManager.Instance đang bị NULL! Hãy kiểm tra đối tượng DialogueManager trong Hierarchy.");
            return;
        }

        if (DialogueManager.Instance.IsDialogueActive)
        {
            Debug.LogWarning("[DialogueTrigger] Bị chặn vì DialogueManager.IsDialogueActive đang là TRUE.");
            return;
        }

        if (dialogueFile == null)
        {
            Debug.LogError($"[DialogueTrigger] Chưa gán file JSON kịch bản (dialogueFile) trên '{gameObject.name}'.");
            return;
        }

        if (string.IsNullOrEmpty(overrideSequenceID))
        {
            Debug.LogWarning($"[DialogueTrigger] overrideSequenceID đang rỗng trên '{gameObject.name}'.");
            return;
        }

        Debug.Log($"[DialogueTrigger] Gọi nhánh hội thoại: '{overrideSequenceID}' từ '{dialogueFile.name}'.");
        DialogueManager.Instance.StartDialogue(dialogueFile, overrideSequenceID);
    }
}