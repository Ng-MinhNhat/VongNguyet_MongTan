using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Điều khiển Popup nhập tên nhân vật trên MainMenu theo chuẩn uGUI + TextMeshPro.
/// Kiểm tra ký tự hợp lệ (chống Rich Text Injection &lt; &gt;, độ dài 2–16 ký tự),
/// hỗ trợ cả PC (Enter / Escape) lẫn Mobile (bấm nút / bấm vùng tối nền).
/// </summary>
public class NameInputPopupController : MonoBehaviour
{
    private const string UiClickSfxId = "SFX_UI_Click";
    private const string ErrorAngleBracketMessage = "Tên không được chứa ký tự < hoặc >.";
    private const string ErrorLengthMessage = "Tên nhân vật cần từ 2 đến 16 ký tự.";

    // Singleton gọn nhẹ theo vòng đời Scene MainMenu (KHÔNG dùng DontDestroyOnLoad)
    public static NameInputPopupController Instance { get; private set; }

    /// <summary>Trạng thái Popup nhập tên đang mở hay đóng.</summary>
    public bool IsOpen { get; private set; }

    /// <summary>Frame cuối cùng Popup vừa đóng, dùng chặn Escape đóng nhầm Popup khác trong cùng frame.</summary>
    public int LastClosedFrame { get; private set; } = -1;

    [Header("Cấu trúc Popup nhập tên (uGUI)")]
    [Tooltip("Container tổng bật/tắt cả Popup nhập tên (mặc định ẩn khi khởi động).")]
    [SerializeField] private GameObject panelRoot;

    [Tooltip("Ô nhập tên nhân vật TextMeshPro (tự giới hạn tối đa theo PlayerProfile.MaxNameLength).")]
    [SerializeField] private TMP_InputField nameInputField;

    [Tooltip("Dòng thông báo lỗi nhập liệu (ẩn/rỗng khi không có lỗi).")]
    [SerializeField] private TMP_Text errorText;

    [Header("Các nút điều khiển (uGUI)")]
    [Tooltip("Nút xác nhận tên và bắt đầu Chơi mới ('BẮT ĐẦU').")]
    [SerializeField] private Button confirmButton;

    [Tooltip("Nút hủy bỏ và quay lại MainMenu ('HỦY').")]
    [SerializeField] private Button cancelButton;

    [Tooltip("Nút nền tối đặt làm Sibling dưới NameInputWindow để bấm ra ngoài là đóng nhanh.")]
    [SerializeField] private Button backdropCloseButton;

    private Action<string> _onConfirmed;
    private bool _listenersRegistered;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("[NameInputPopupController] Phát hiện bản sao trùng lặp trong Scene, tự động hủy bản thừa.");
            Destroy(gameObject);
            return;
        }

        Instance = this;

        if (nameInputField != null)
        {
            nameInputField.characterLimit = PlayerProfile.MaxNameLength;
        }

        RegisterListeners();
        SetError(string.Empty);
        IsOpen = false;

        if (panelRoot != null && panelRoot.activeSelf)
        {
            panelRoot.SetActive(false);
        }
    }

    private void OnDestroy()
    {
        UnregisterListeners();
        _onConfirmed = null;

        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void Update()
    {
        if (!IsOpen)
        {
            return;
        }

        if (WasEscapePressed())
        {
            PlayUiClickSfx();
            Close();
            return;
        }

        if (WasConfirmKeyPressed())
        {
            OnConfirmClicked();
        }
    }

    // ================= API CÔNG KHAI =================

    /// <summary>
    /// Mở Popup nhập tên nhân vật, điền sẵn tên hiện tại trong PlayerProfile và focus vào ô nhập.
    /// </summary>
    public void Open(Action<string> onConfirmed)
    {
        _onConfirmed = onConfirmed;
        SetError(string.Empty);

        if (panelRoot != null && !panelRoot.activeSelf)
        {
            panelRoot.SetActive(true);
        }

        IsOpen = true;

        if (nameInputField != null)
        {
            nameInputField.characterLimit = PlayerProfile.MaxNameLength;
            nameInputField.SetTextWithoutNotify(PlayerProfile.GetDisplayName());
            nameInputField.Select();
            nameInputField.ActivateInputField();
            nameInputField.caretPosition = nameInputField.text.Length;
        }
    }

    /// <summary>Đóng Popup nhập tên và xóa callback đang chờ mà không chạm tới file Save.</summary>
    public void Close()
    {
        if (!IsOpen)
        {
            return;
        }

        _onConfirmed = null;
        IsOpen = false;
        LastClosedFrame = Time.frameCount;

        if (nameInputField != null)
        {
            nameInputField.DeactivateInputField();
        }

        SetError(string.Empty);

        if (panelRoot != null && panelRoot.activeSelf)
        {
            panelRoot.SetActive(false);
        }
    }

    // ================= XỬ LÝ SỰ KIỆN & KIỂM TRA HỢP LỆ =================

    private void OnConfirmClicked()
    {
        if (!IsOpen)
        {
            return;
        }

        PlayUiClickSfx();

        string raw = nameInputField != null ? nameInputField.text : string.Empty;
        if (raw == null)
        {
            raw = string.Empty;
        }

        // Chặn trực tiếp ký tự '<' và '>' để ngăn Rich Text Injection trong TextMeshPro
        if (raw.IndexOf('<') >= 0 || raw.IndexOf('>') >= 0)
        {
            SetError(ErrorAngleBracketMessage);
            FocusInputFieldSafe();
            return;
        }

        string trimmed = raw.Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.Length < PlayerProfile.MinNameLength || trimmed.Length > PlayerProfile.MaxNameLength)
        {
            SetError(ErrorLengthMessage);
            FocusInputFieldSafe();
            return;
        }

        string validName = PlayerProfile.SanitizeDisplayName(raw);

        // Lưu callback ra biến tạm trước khi Close() xóa _onConfirmed để đảm bảo thứ tự đóng bảng sạch sẽ
        Action<string> callback = _onConfirmed;
        Close();
        callback?.Invoke(validName);
    }

    private void OnCancelOrBackdropClicked()
    {
        if (!IsOpen)
        {
            return;
        }

        PlayUiClickSfx();
        Close();
    }

    private void OnNameTextChanged(string _)
    {
        // Xóa thông báo lỗi ngay khi người chơi chỉnh sửa lại nội dung
        if (errorText != null && errorText.gameObject.activeSelf)
        {
            SetError(string.Empty);
        }
    }

    // ================= TIỆN ÍCH NỘI BỘ =================

    private void RegisterListeners()
    {
        if (_listenersRegistered)
        {
            return;
        }

        if (confirmButton != null) confirmButton.onClick.AddListener(OnConfirmClicked);
        if (cancelButton != null) cancelButton.onClick.AddListener(OnCancelOrBackdropClicked);
        if (backdropCloseButton != null) backdropCloseButton.onClick.AddListener(OnCancelOrBackdropClicked);
        if (nameInputField != null) nameInputField.onValueChanged.AddListener(OnNameTextChanged);

        _listenersRegistered = true;
    }

    private void UnregisterListeners()
    {
        if (!_listenersRegistered)
        {
            return;
        }

        if (confirmButton != null) confirmButton.onClick.RemoveListener(OnConfirmClicked);
        if (cancelButton != null) cancelButton.onClick.RemoveListener(OnCancelOrBackdropClicked);
        if (backdropCloseButton != null) backdropCloseButton.onClick.RemoveListener(OnCancelOrBackdropClicked);
        if (nameInputField != null) nameInputField.onValueChanged.RemoveListener(OnNameTextChanged);

        _listenersRegistered = false;
    }

    private void SetError(string message)
    {
        if (errorText == null)
        {
            return;
        }

        bool hasError = !string.IsNullOrEmpty(message);
        errorText.text = hasError ? message : string.Empty;

        if (errorText.gameObject.activeSelf != hasError)
        {
            errorText.gameObject.SetActive(hasError);
        }
    }

    private void FocusInputFieldSafe()
    {
        if (nameInputField != null)
        {
            nameInputField.ActivateInputField();
        }
    }

    private static void PlayUiClickSfx()
    {
        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.PlaySfx(UiClickSfxId);
        }
    }

    private static bool WasEscapePressed()
    {
#if ENABLE_INPUT_SYSTEM
        Keyboard keyboard = Keyboard.current;
        return keyboard != null && keyboard.escapeKey.wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetKeyDown(KeyCode.Escape);
#else
        return false;
#endif
    }

    private static bool WasConfirmKeyPressed()
    {
#if ENABLE_INPUT_SYSTEM
        Keyboard keyboard = Keyboard.current;
        return keyboard != null && (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame);
#elif ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter);
#else
        return false;
#endif
    }
}
