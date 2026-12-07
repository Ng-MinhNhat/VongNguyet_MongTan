using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

/// <summary>
/// Bản ghi một mục âm thanh (BGM, Ambience hoặc SFX) trong AudioLibrary.
/// Dùng [FormerlySerializedAs("id")] để tương thích ngược 100% với tệp AudioLibrary_Ch1.asset cũ.
/// Cho phép để trống AudioClip trong giai đoạn Greybox / đang đổ asset mà không lỗi runtime.
/// </summary>
[Serializable]
public class AudioEntry
{
    [FormerlySerializedAs("id")]
    [Tooltip("Mã định danh duy nhất dùng để gọi qua AudioManager (VD: BGM_MainMenu, AMB_Rain_Heavy, SFX_UI_Click).")]
    public string key;

    [Tooltip("Tệp âm thanh AudioClip. Có thể để trống nếu chưa nạp asset thật.")]
    public AudioClip clip;

    [Tooltip("Âm lượng gốc của mục âm thanh này trước khi nhân với Master và BGM/SFX Volume (0..1.5).")]
    [Range(0f, 1.5f)]
    public float defaultVolume = 1f;

    [Tooltip("Lặp lại vô hạn (áp dụng cho BGM/Ambience).")]
    public bool loop = true;

    [Tooltip("Biên độ ngẫu nhiên cao độ riêng cho SFX này (0 = dùng pitchMin/pitchMax hoặc pitchJitter mặc định).")]
    [Range(0f, 0.3f)]
    public float pitchVariance = 0f;

    [Tooltip("Cao độ nhỏ nhất cho biến thiên pitch SFX (mặc định 1.0 = không đổi).")]
    [Range(0.5f, 2f)]
    public float pitchMin = 1f;

    [Tooltip("Cao độ lớn nhất cho biến thiên pitch SFX (mặc định 1.0 = không đổi).")]
    [Range(0.5f, 2f)]
    public float pitchMax = 1f;
}

/// <summary>
/// ScriptableObject tập trung dữ liệu âm thanh theo từng Chapter (BGM, Ambience, SFX) giúp dễ mở rộng sang Chapter 2, 3.
/// Đổ dữ liệu vào Dictionary trong BuildLookup() để tra cứu O(1), tuyệt đối không duyệt vòng lặp tuyến tính lúc chơi.
/// </summary>
[CreateAssetMenu(fileName = "AudioLibrary_Chapter1", menuName = "Vong Nguyet/Audio/Audio Library")]
public class AudioLibrary : ScriptableObject
{
    [Header("Danh sách Nhạc nền (BGM)")]
    [Tooltip("Toàn bộ các bản nhạc nền theo màn hình và từng phân đoạn Chapter.")]
    [SerializeField] private List<AudioEntry> bgmEntries = new List<AudioEntry>();

    [Header("Danh sách Âm thanh môi trường (Ambience)")]
    [Tooltip("Âm thanh nền chạy song song với BGM (VD: mưa rơi, gió bão, biệt thự tĩnh lặng, suối chảy).")]
    [SerializeField] private List<AudioEntry> ambienceEntries = new List<AudioEntry>();

    [Header("Danh sách Hiệu ứng âm thanh (SFX)")]
    [Tooltip("Toàn bộ hiệu ứng tương tác UI, cửa, ổ khóa, cầu chì, nhặt đồ và sự kiện cốt truyện.")]
    [SerializeField] private List<AudioEntry> sfxEntries = new List<AudioEntry>();

    // Bảng tra cứu O(1) không phân biệt hoa thường — khởi tạo 1 lần trong BuildLookup(), không dùng LINQ
    private readonly Dictionary<string, AudioEntry> _bgmLookup = new Dictionary<string, AudioEntry>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, AudioEntry> _ambienceLookup = new Dictionary<string, AudioEntry>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, AudioEntry> _sfxLookup = new Dictionary<string, AudioEntry>(StringComparer.OrdinalIgnoreCase);
    private bool _isLookupBuilt;

    private void OnEnable()
    {
        _isLookupBuilt = false;
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        // Đánh dấu cần nạp lại bảng tra cứu mỗi khi chỉnh danh sách trên Inspector
        _isLookupBuilt = false;
    }
#endif

    /// <summary>Đổ toàn bộ danh sách BGM, Ambience và SFX vào Dictionary để tra cứu O(1) không sinh rác GC.</summary>
    public void BuildLookup()
    {
        PopulateDictionary(bgmEntries, _bgmLookup);
        PopulateDictionary(ambienceEntries, _ambienceLookup);
        PopulateDictionary(sfxEntries, _sfxLookup);
        _isLookupBuilt = true;
    }

    /// <summary>Khởi tạo bảng tra cứu O(1) (tên gọi chuẩn mở rộng, chuyển tiếp sang BuildLookup()).</summary>
    public void Initialize()
    {
        BuildLookup();
    }

    /// <summary>Tên gọi tương thích ngược với bản cũ — chuyển tiếp thẳng sang BuildLookup().</summary>
    public void BuildCache()
    {
        BuildLookup();
    }

    /// <summary>Tra cứu tổng quát O(1) theo key trên cả 3 bảng BGM, Ambience và SFX.</summary>
    public bool TryGetEntry(string key, out AudioEntry entry)
    {
        if (TryGetBgm(key, out entry)) return true;
        if (TryGetAmbience(key, out entry)) return true;
        return TryGetSfx(key, out entry);
    }

    /// <summary>Tra cứu O(1) một bản nhạc nền theo key.</summary>
    public bool TryGetBgm(string key, out AudioEntry entry)
    {
        return TryGetFromLookup(_bgmLookup, key, out entry);
    }

    /// <summary>Tra cứu O(1) một âm thanh môi trường (Ambience) theo key.</summary>
    public bool TryGetAmbience(string key, out AudioEntry entry)
    {
        return TryGetFromLookup(_ambienceLookup, key, out entry);
    }

    /// <summary>Tra cứu O(1) một hiệu ứng âm thanh (SFX) theo key.</summary>
    public bool TryGetSfx(string key, out AudioEntry entry)
    {
        return TryGetFromLookup(_sfxLookup, key, out entry);
    }

    private bool TryGetFromLookup(Dictionary<string, AudioEntry> lookup, string key, out AudioEntry entry)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            entry = null;
            return false;
        }

        if (!_isLookupBuilt)
        {
            BuildLookup();
        }

        return lookup.TryGetValue(key.Trim(), out entry);
    }

    private static void PopulateDictionary(List<AudioEntry> sourceList, Dictionary<string, AudioEntry> targetLookup)
    {
        targetLookup.Clear();
        if (sourceList == null)
        {
            return;
        }

        for (int i = 0; i < sourceList.Count; i++)
        {
            AudioEntry entry = sourceList[i];
            if (entry == null || string.IsNullOrWhiteSpace(entry.key))
            {
                continue;
            }

            targetLookup[entry.key.Trim()] = entry;
        }
    }
}
