using System;
using System.Text;
using UnityEngine;

/// <summary>
/// Quản lý hồ sơ người chơi (tên hiển thị, mã tài khoản) dạng lớp static gọn nhẹ.
/// Cache tên trên RAM để tra cứu O(1) khi chạy hội thoại và sẵn sàng nối với Backend ASP.NET Core sau này.
/// </summary>
public static class PlayerProfile
{
    private const string DisplayNamePrefsKey = "VN_Player_DisplayName";
    private const string PlayerNameToken = "{playerName}";

    /// <summary>Tên mặc định khi người chơi chế độ Offline / Guest chưa đặt tên.</summary>
    public const string DefaultDisplayName = "Minh";

    public const int MinNameLength = 2;
    public const int MaxNameLength = 16;

    // Cache trên RAM để GetDisplayName() chạy O(1), không đọc PlayerPrefs lặp lại mỗi dòng thoại
    private static string _cachedDisplayName;
    private static string _accountId;

    /// <summary>Mã tài khoản đang đăng nhập (rỗng nếu đang chơi Offline / Guest).</summary>
    public static string AccountId => _accountId ?? string.Empty;

    // Reset cache tĩnh khi Unity 6 chạy Play Mode với tùy chọn tắt Domain Reload
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticCache()
    {
        _cachedDisplayName = null;
        _accountId = null;
    }

    /// <summary>
    /// Chuẩn hóa tên người chơi: loại bỏ ký tự '&lt;' và '&gt;' chống Rich Text Injection làm vỡ TextMeshPro,
    /// cắt khoảng trắng đầu/cuối, gộp nhiều dấu cách liên tiếp thành 1 và giới hạn độ dài [MinNameLength..MaxNameLength].
    /// </summary>
    public static string SanitizeDisplayName(string rawName)
    {
        if (string.IsNullOrWhiteSpace(rawName))
        {
            return DefaultDisplayName;
        }

        StringBuilder sb = new StringBuilder(Mathf.Min(rawName.Length, MaxNameLength));
        bool previousWasSpace = true; // Bỏ qua mọi dấu cách ở đầu chuỗi

        for (int i = 0; i < rawName.Length; i++)
        {
            char c = rawName[i];

            // Chống Rich Text Injection (VD: <color=red>, <size=999>) và ký tự điều khiển làm vỡ khung thoại TMP
            if (c == '<' || c == '>' || char.IsControl(c))
            {
                continue;
            }

            if (char.IsWhiteSpace(c))
            {
                if (!previousWasSpace)
                {
                    sb.Append(' ');
                    previousWasSpace = true;
                }
                continue;
            }

            sb.Append(c);
            previousWasSpace = false;

            if (sb.Length >= MaxNameLength)
            {
                break;
            }
        }

        string cleaned = sb.ToString().Trim();
        if (cleaned.Length < MinNameLength)
        {
            return DefaultDisplayName;
        }

        if (cleaned.Length > MaxNameLength)
        {
            cleaned = cleaned.Substring(0, MaxNameLength).TrimEnd();
            if (cleaned.Length < MinNameLength)
            {
                return DefaultDisplayName;
            }
        }

        return cleaned;
    }

    /// <summary>Lấy tên hiển thị hiện tại từ cache RAM (O(1)); chỉ đọc PlayerPrefs một lần duy nhất nếu chưa nạp.</summary>
    public static string GetDisplayName()
    {
        if (!string.IsNullOrEmpty(_cachedDisplayName))
        {
            return _cachedDisplayName;
        }

        string stored = PlayerPrefs.GetString(DisplayNamePrefsKey, DefaultDisplayName);
        _cachedDisplayName = SanitizeDisplayName(stored);
        return _cachedDisplayName;
    }

    /// <summary>Cập nhật tên hiển thị đã chuẩn hóa lên cache RAM và tùy chọn lưu xuống PlayerPrefs.</summary>
    public static void SetDisplayName(string newName, bool saveToDisk = true)
    {
        _cachedDisplayName = SanitizeDisplayName(newName);

        if (saveToDisk)
        {
            PlayerPrefs.SetString(DisplayNamePrefsKey, _cachedDisplayName);
            PlayerPrefs.Save();
        }
    }

    /// <summary>
    /// Áp dụng phiên đăng nhập tài khoản (dùng khi tích hợp API Backend ASP.NET Core / Webshop).
    /// </summary>
    public static void ApplyAccountSession(string accountId, string displayName)
    {
        _accountId = string.IsNullOrWhiteSpace(accountId) ? string.Empty : accountId.Trim();
        SetDisplayName(displayName, true);
    }

    /// <summary>
    /// Thay thế token "{playerName}" bằng tên hiển thị của người chơi.
    /// Tối ưu GC: nếu chuỗi không chứa "{playerName}" thì trả nguyên tham chiếu gốc mà không cấp phát chuỗi mới.
    /// </summary>
    public static string ReplacePlayerNameToken(string input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return input;
        }

        // Chỉ gọi Replace khi thực sự xuất hiện token để tránh cấp phát rác chuỗi trên Heap ở mọi dòng thoại thường
        if (input.IndexOf(PlayerNameToken, StringComparison.Ordinal) < 0)
        {
            return input;
        }

        return input.Replace(PlayerNameToken, GetDisplayName());
    }
}
