using System;
using UnityEngine;

/// <summary>
/// Một nhóm vai trò và danh sách thành viên trong tệp JSON Credit Roll (tương thích Unity JsonUtility).
/// </summary>
[Serializable]
public class CreditsSection
{
    public string role;
    public string[] names;
}

/// <summary>
/// Cấu trúc dữ liệu After-Credit duy nhất (DRY), nạp từ Resources/Data/Credits/credits_ending.json bằng JsonUtility.
/// </summary>
[Serializable]
public class CreditsData
{
    public string gameTitle = "VỌNG NGUYỆT: MỘNG TÀN";
    public float scrollSpeed = 85.0f;
    public float skipUnlockDelay = 3.0f;
    public float finalMessageDuration = 5.0f;
    public CreditsSection[] sections;
    public string badEndingMessage;
    public string trueEndingMessage;
}

/// <summary>
/// Ngữ cảnh tĩnh truyền tham số xuyên Scene từ Ending (Chapter1Director) sang CreditsScene và về lại MainMenu.
/// Tự đặt lại về giá trị mặc định khi bật/tắt Play Mode không Domain Reload trong Unity 6 Editor.
/// </summary>
public static class CreditsContext
{
    public const string CreditsSceneName = "CreditsScene";
    public const string DefaultJsonResourcePath = "Data/Credits/credits_ending";
    public const string DefaultBgmClipName = AudioKeys.BGM_Epilogue;
    public const string DefaultReturnSceneName = "MainMenu";

    /// <summary>True nếu người chơi đạt True/Open Ending; False nếu từ Bad Ending.</summary>
    public static bool IsTrueEnding { get; set; } = false;

    /// <summary>Đường dẫn tương đối trong Resources (không có đuôi .json) tới tệp dữ liệu Credit.</summary>
    public static string JsonResourcePath { get; set; } = DefaultJsonResourcePath;

    /// <summary>Mã khóa BGM trong AudioLibrary (AudioKeys) để AudioManager phát trong CreditsScene.</summary>
    public static string BgmClipName { get; set; } = DefaultBgmClipName;

    /// <summary>Tên Scene đích trong Build Settings để quay về sau Pha 2 (mặc định "MainMenu").</summary>
    public static string ReturnSceneName { get; set; } = DefaultReturnSceneName;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        ResetToDefaults();
    }

    /// <summary>Thiết lập gọn toàn bộ tham số trước khi nạp CreditsScene.</summary>
    public static void Configure(
        bool isTrueEnding,
        string bgmClipName = DefaultBgmClipName,
        string returnSceneName = DefaultReturnSceneName,
        string jsonResourcePath = DefaultJsonResourcePath)
    {
        IsTrueEnding = isTrueEnding;
        BgmClipName = string.IsNullOrWhiteSpace(bgmClipName) ? DefaultBgmClipName : bgmClipName.Trim();
        ReturnSceneName = string.IsNullOrWhiteSpace(returnSceneName) ? DefaultReturnSceneName : returnSceneName.Trim();
        JsonResourcePath = string.IsNullOrWhiteSpace(jsonResourcePath) ? DefaultJsonResourcePath : jsonResourcePath.Trim();
    }

    /// <summary>Khôi phục toàn bộ tham số về giá trị mặc định an toàn.</summary>
    public static void ResetToDefaults()
    {
        IsTrueEnding = false;
        JsonResourcePath = DefaultJsonResourcePath;
        BgmClipName = DefaultBgmClipName;
        ReturnSceneName = DefaultReturnSceneName;
    }
}
