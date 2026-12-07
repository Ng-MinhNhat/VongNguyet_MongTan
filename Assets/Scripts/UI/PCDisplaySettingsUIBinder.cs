using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Component gắn trên bảng Cài đặt (SettingsCanvas / PauseCanvas) để điều khiển 2 hàng tùy chọn hiển thị PC:
/// - Hàng 1: Chế độ màn hình (< Toàn màn hình > / < Cửa sổ >)
/// - Hàng 2: Độ phân giải (< 1920 x 1080 >)
/// Tái sử dụng chung cho cả SampleScene và MainMenu (DRY, 0-GC, không dùng Update).
/// </summary>
public class PCDisplaySettingsUIBinder : MonoBehaviour
{
    [Header("Hàng 1 — Chế độ màn hình")]
    [Tooltip("Nút '<' đổi chế độ màn hình.")]
    [SerializeField] private Button displayModePrevButton;

    [Tooltip("Nút '>' đổi chế độ màn hình.")]
    [SerializeField] private Button displayModeNextButton;

    [Tooltip("Chữ hiển thị chế độ màn hình hiện tại ('Toàn màn hình' / 'Cửa sổ').")]
    [SerializeField] private TMP_Text displayModeValueText;

    [Header("Hàng 2 — Độ phân giải")]
    [Tooltip("Nút '<' giảm độ phân giải.")]
    [SerializeField] private Button resolutionPrevButton;

    [Tooltip("Nút '>' tăng độ phân giải.")]
    [SerializeField] private Button resolutionNextButton;

    [Tooltip("Chữ hiển thị độ phân giải hiện tại (VD: '1920 x 1080').")]
    [SerializeField] private TMP_Text resolutionValueText;

    private bool _listenersRegistered;

    private void Awake()
    {
        RegisterListeners();
    }

    private void OnEnable()
    {
        RegisterListeners();
        DisplaySettingsService.OnDisplaySettingsChanged -= RefreshLabels;
        DisplaySettingsService.OnDisplaySettingsChanged += RefreshLabels;
        RefreshLabels();
    }

    private void OnDisable()
    {
        DisplaySettingsService.OnDisplaySettingsChanged -= RefreshLabels;
    }

    private void OnDestroy()
    {
        DisplaySettingsService.OnDisplaySettingsChanged -= RefreshLabels;
        UnregisterListeners();
    }

    /// <summary>Đồng bộ nhãn hiển thị trên UI khớp tức thì với cấu hình hiện tại của DisplaySettingsService (0-GC).</summary>
    public void RefreshLabels()
    {
        if (displayModeValueText != null)
        {
            displayModeValueText.text = DisplaySettingsService.GetCurrentDisplayModeLabel();
        }

        if (resolutionValueText != null)
        {
            resolutionValueText.text = DisplaySettingsService.GetCurrentResolutionLabel();
        }
    }

    private void RegisterListeners()
    {
        if (_listenersRegistered)
        {
            return;
        }

        if (displayModePrevButton != null) displayModePrevButton.onClick.AddListener(HandleDisplayModePrev);
        if (displayModeNextButton != null) displayModeNextButton.onClick.AddListener(HandleDisplayModeNext);
        if (resolutionPrevButton != null) resolutionPrevButton.onClick.AddListener(HandleResolutionPrev);
        if (resolutionNextButton != null) resolutionNextButton.onClick.AddListener(HandleResolutionNext);

        _listenersRegistered = true;
    }

    private void UnregisterListeners()
    {
        if (!_listenersRegistered)
        {
            return;
        }

        if (displayModePrevButton != null) displayModePrevButton.onClick.RemoveListener(HandleDisplayModePrev);
        if (displayModeNextButton != null) displayModeNextButton.onClick.RemoveListener(HandleDisplayModeNext);
        if (resolutionPrevButton != null) resolutionPrevButton.onClick.RemoveListener(HandleResolutionPrev);
        if (resolutionNextButton != null) resolutionNextButton.onClick.RemoveListener(HandleResolutionNext);

        _listenersRegistered = false;
    }

    private void HandleDisplayModePrev()
    {
        DisplaySettingsService.CycleDisplayMode(-1);
        RefreshLabels();
    }

    private void HandleDisplayModeNext()
    {
        DisplaySettingsService.CycleDisplayMode(1);
        RefreshLabels();
    }

    private void HandleResolutionPrev()
    {
        DisplaySettingsService.CycleResolution(-1);
        RefreshLabels();
    }

    private void HandleResolutionNext()
    {
        DisplaySettingsService.CycleResolution(1);
        RefreshLabels();
    }
}
