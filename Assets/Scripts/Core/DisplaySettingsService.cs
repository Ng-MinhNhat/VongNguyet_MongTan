using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Dịch vụ quản lý Cài đặt hiển thị PC (Chế độ màn hình &amp; Độ phân giải) lưu bền vững bằng PlayerPrefs (0-GC khi đọc nhãn):
/// - Chuyển đổi giữa Toàn màn hình (FullScreenWindow — không viền để Alt+Tab mượt trên Windows) và Cửa sổ (Windowed).
/// - Lọc danh sách độ phân giải từ Screen.resolutions: gom trùng tần số quét, ưu tiên tỉ lệ 16:9 với width >= 1280
///   không vượt kích thước màn hình chính, kèm danh sách dự phòng (1280x720, 1600x900, 1920x1080).
/// - Tự áp dụng 1 lần lúc khởi chạy bản build thực tế (không làm lệch cửa sổ Unity Editor trừ khi bấm đổi trực tiếp).
/// </summary>
public static class DisplaySettingsService
{
    public struct ResolutionOption
    {
        public readonly int Width;
        public readonly int Height;
        public readonly string Label;

        public ResolutionOption(int width, int height)
        {
            Width = width;
            Height = height;
            Label = $"{width} x {height}";
        }
    }

    // Quy ước khóa PlayerPrefs đồng bộ với AudioManager (VN_*)
    private const string PrefKeyDisplayMode = "VN_Display_Mode"; // 0 = FullScreenWindow, 1 = Windowed
    private const string PrefKeyResWidth = "VN_Display_Width";
    private const string PrefKeyResHeight = "VN_Display_Height";

    private const string LabelFullscreen = "Toàn màn hình";
    private const string LabelWindowed = "Cửa sổ";
    private const int MinResolutionWidth = 1280;
    private const float TargetAspect16By9 = 16f / 9f;
    private const float AspectTolerance = 0.05f;

    /// <summary>Sự kiện phát mỗi khi chế độ màn hình hoặc độ phân giải thay đổi để mọi UI tự đồng bộ.</summary>
    public static event Action OnDisplaySettingsChanged;

    private static readonly List<ResolutionOption> _resolutions = new List<ResolutionOption>(8);
    private static bool _isInitialized;
    private static FullScreenMode _currentMode = FullScreenMode.FullScreenWindow;
    private static int _currentResolutionIndex;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void AutoApplyOnStartup()
    {
        ApplySavedSettings();
    }

    /// <summary>
    /// Nạp cấu hình hiển thị đã lưu từ PlayerPrefs và áp dụng (chỉ gọi Screen.SetResolution trên bản build thực tế
    /// để tránh làm lệch kích thước cửa sổ Game View trong Unity Editor).
    /// </summary>
    public static void ApplySavedSettings()
    {
        EnsureInitialized();

#if !UNITY_EDITOR
        ApplyCurrentResolutionToScreen();
#endif
    }

    /// <summary>Chuyển đổi qua lại giữa Toàn màn hình (FullScreenWindow) và Cửa sổ (Windowed), áp dụng và lưu ngay.</summary>
    public static void CycleDisplayMode(int delta = 1)
    {
        EnsureInitialized();

        bool isCurrentlyFullscreen = _currentMode != FullScreenMode.Windowed;
        _currentMode = isCurrentlyFullscreen ? FullScreenMode.Windowed : FullScreenMode.FullScreenWindow;

        ApplyAndSave();
    }

    /// <summary>Chuyển độ phân giải tới (+1) hoặc lui (-1) theo vòng tròn, áp dụng và lưu ngay.</summary>
    public static void CycleResolution(int delta)
    {
        EnsureInitialized();
        if (_resolutions.Count == 0)
        {
            return;
        }

        int step = delta >= 0 ? 1 : -1;
        _currentResolutionIndex = (_currentResolutionIndex + step + _resolutions.Count) % _resolutions.Count;

        ApplyAndSave();
    }

    /// <summary>Trả về nhãn tiếng Việt chế độ màn hình hiện tại (0-GC).</summary>
    public static string GetCurrentDisplayModeLabel()
    {
        EnsureInitialized();
        return _currentMode == FullScreenMode.Windowed ? LabelWindowed : LabelFullscreen;
    }

    /// <summary>Trả về nhãn độ phân giải hiện tại đã cache sẵn, VD: "1920 x 1080" (0-GC).</summary>
    public static string GetCurrentResolutionLabel()
    {
        EnsureInitialized();
        if (_resolutions.Count == 0)
        {
            return "1920 x 1080";
        }

        int safeIndex = Mathf.Clamp(_currentResolutionIndex, 0, _resolutions.Count - 1);
        return _resolutions[safeIndex].Label;
    }

    // ================= KHỞI TẠO & LỌC DANH SÁCH ĐỘ PHÂN GIẢI =================

    private static void EnsureInitialized()
    {
        if (_isInitialized)
        {
            return;
        }

        _isInitialized = true;
        BuildFilteredResolutionList();
        LoadSavedPreferences();
    }

    private static void BuildFilteredResolutionList()
    {
        _resolutions.Clear();

        int maxScreenW = Display.main != null && Display.main.systemWidth > 0
            ? Display.main.systemWidth
            : Screen.currentResolution.width;
        int maxScreenH = Display.main != null && Display.main.systemHeight > 0
            ? Display.main.systemHeight
            : Screen.currentResolution.height;

        if (maxScreenW < MinResolutionWidth)
        {
            maxScreenW = 1920;
            maxScreenH = 1080;
        }

        Resolution[] systemResolutions = Screen.resolutions;
        HashSet<long> seenKeys = new HashSet<long>();

        // Ưu tiên lọc các độ phân giải 16:9 hợp lệ (width >= 1280, không vượt màn hình chính, gom trùng tần số quét)
        if (systemResolutions != null)
        {
            for (int i = 0; i < systemResolutions.Length; i++)
            {
                int w = systemResolutions[i].width;
                int h = systemResolutions[i].height;
                if (w < MinResolutionWidth || h <= 0 || w > maxScreenW || h > maxScreenH)
                {
                    continue;
                }

                float aspect = (float)w / h;
                if (Mathf.Abs(aspect - TargetAspect16By9) > AspectTolerance)
                {
                    continue;
                }

                long key = ((long)w << 32) | (uint)h;
                if (seenKeys.Add(key))
                {
                    _resolutions.Add(new ResolutionOption(w, h));
                }
            }
        }

        // Luôn bảo đảm có danh sách dự phòng chuẩn 16:9 khi chạy trong Unity Editor hoặc màn hình không trả danh sách chuẩn
        if (_resolutions.Count == 0)
        {
            AddFallbackIfFits(1280, 720, maxScreenW, maxScreenH, seenKeys);
            AddFallbackIfFits(1600, 900, maxScreenW, maxScreenH, seenKeys);
            AddFallbackIfFits(1920, 1080, maxScreenW, maxScreenH, seenKeys);

            if (_resolutions.Count == 0)
            {
                _resolutions.Add(new ResolutionOption(1280, 720));
                _resolutions.Add(new ResolutionOption(1920, 1080));
            }
        }

        _resolutions.Sort((a, b) => a.Width != b.Width ? a.Width.CompareTo(b.Width) : a.Height.CompareTo(b.Height));
    }

    private static void AddFallbackIfFits(int w, int h, int maxW, int maxH, HashSet<long> seenKeys)
    {
        if (w > maxW || h > maxH) return;
        long key = ((long)w << 32) | (uint)h;
        if (seenKeys.Add(key))
        {
            _resolutions.Add(new ResolutionOption(w, h));
        }
    }

    private static void LoadSavedPreferences()
    {
        int savedModeInt = PlayerPrefs.GetInt(PrefKeyDisplayMode, 0);
        _currentMode = savedModeInt == 1 ? FullScreenMode.Windowed : FullScreenMode.FullScreenWindow;

        int defaultW = Screen.width >= MinResolutionWidth ? Screen.width : 1920;
        int defaultH = Screen.height > 0 ? Screen.height : 1080;

        int savedW = PlayerPrefs.GetInt(PrefKeyResWidth, defaultW);
        int savedH = PlayerPrefs.GetInt(PrefKeyResHeight, defaultH);

        _currentResolutionIndex = FindClosestResolutionIndex(savedW, savedH);
    }

    private static int FindClosestResolutionIndex(int targetW, int targetH)
    {
        if (_resolutions.Count == 0)
        {
            return 0;
        }

        int bestIdx = _resolutions.Count - 1;
        int bestDiff = int.MaxValue;

        for (int i = 0; i < _resolutions.Count; i++)
        {
            int diff = Mathf.Abs(_resolutions[i].Width - targetW) + Mathf.Abs(_resolutions[i].Height - targetH);
            if (diff < bestDiff)
            {
                bestDiff = diff;
                bestIdx = i;
            }
        }

        return bestIdx;
    }

    private static void ApplyAndSave()
    {
        ApplyCurrentResolutionToScreen();

        ResolutionOption current = _resolutions[Mathf.Clamp(_currentResolutionIndex, 0, _resolutions.Count - 1)];
        PlayerPrefs.SetInt(PrefKeyDisplayMode, _currentMode == FullScreenMode.Windowed ? 1 : 0);
        PlayerPrefs.SetInt(PrefKeyResWidth, current.Width);
        PlayerPrefs.SetInt(PrefKeyResHeight, current.Height);
        PlayerPrefs.Save();

        OnDisplaySettingsChanged?.Invoke();
    }

    private static void ApplyCurrentResolutionToScreen()
    {
        if (_resolutions.Count == 0)
        {
            return;
        }

        ResolutionOption current = _resolutions[Mathf.Clamp(_currentResolutionIndex, 0, _resolutions.Count - 1)];
        Screen.SetResolution(current.Width, current.Height, _currentMode);
    }
}
