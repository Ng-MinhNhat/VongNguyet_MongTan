using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Component gọn nhẹ gắn lên bất kỳ nút uGUI nào (PauseCanvas, InventoryCanvas, DialogueCanvas, MainMenu...)
/// để tự động phát âm thanh click qua kênh UI chuyên dụng của AudioManager (0-GC, không dùng Update).
/// </summary>
[RequireComponent(typeof(Button))]
public class UIButtonSound : MonoBehaviour
{
    [Header("Cấu hình âm thanh nút UI")]
    [Tooltip("Mã khóa SFX trong AudioLibrary (mặc định SFX_UI_Click).")]
    [SerializeField] private string sfxKey = AudioKeys.SFX_UI_Click;

    [Tooltip("Bật (true) để phát qua kênh UI cố định pitch = 1.0; tắt (false) để phát qua kênh SFX Gameplay.")]
    [SerializeField] private bool useDedicatedUiChannel = true;

    private Button _button;

    private void Awake()
    {
        // Cache Button 1 lần duy nhất trong Awake()
        _button = GetComponent<Button>();
    }

    private void OnEnable()
    {
        if (_button != null)
        {
            _button.onClick.AddListener(HandleButtonClicked);
        }
    }

    private void OnDisable()
    {
        // Luôn hủy đăng ký khi tắt/chuyển Scene để chống Memory Leak
        if (_button != null)
        {
            _button.onClick.RemoveListener(HandleButtonClicked);
        }
    }

    private void HandleButtonClicked()
    {
        if (AudioManager.Instance == null || string.IsNullOrEmpty(sfxKey))
        {
            return;
        }

        if (useDedicatedUiChannel)
        {
            AudioManager.Instance.PlayUISfx(sfxKey);
        }
        else
        {
            AudioManager.Instance.PlaySFX(sfxKey);
        }
    }
}
