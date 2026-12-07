using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

// --- PHẦN THÊM MỚI: Định nghĩa trạng thái game ---
public enum GameState
{
    FreeRoam, // Tự do đi lại giải đố
    Cutscene  // Đang xem hội thoại, khóa di chuyển
}

/// <summary>
/// Quản lý trạng thái toàn cục của game (trạng thái chơi, câu đố, rẽ nhánh, vật thể đã nhặt, lưu/tải).
/// Singleton + DontDestroyOnLoad. Kho đồ được quản lý tách biệt bởi InventoryManager.
/// DefaultExecutionOrder(-50) bảo đảm Start() luôn nạp xong file Save trước RoomTransitionManager và Chapter1Director khi khởi động nguội từ MainMenu.
/// </summary>
[DefaultExecutionOrder(-50)]
public class GameStateManager : MonoBehaviour
{
    public static GameStateManager Instance { get; private set; }

    private const int CurrentSchemaVersion = 1;
    private const string DefaultChapterId = "Ch1";
    private const string DefaultChapterLabel = "Chương 1: Mộng Tàn";
    private const string SaveFileName = "vongnguyet_save.json";

    // Các hằng số bảo vệ mốc checkpoint trước điểm rẽ nhánh Sáng Ngày 6 (chống ghi đè Phòng bệnh viện / Ending)
    public const string HospitalRoomId = "Ch1_PhongBenhVien";
    public const string Day6CheckpointRoomId = "Ch1_BoSuoi";
    private const string FlagMainBiNgat = "Main_Bi_Ngat";
    private const string FlagBranchReality = "Ch1_Branch_Reality";
    private const string FlagBranchDream = "Ch1_Branch_Dream";
    private const string FlagThucTinhBenhVien = "Thuc_Tinh_Benh_Vien";
    private const string FlagHoanThanhGame = "Hoan_Thanh_Game";
    private const string FlagKichHoatCredit = "Kich_Hoat_Credit";

    private static readonly string[] EndingPostBranchFlags =
    {
        FlagBranchReality,
        FlagBranchDream,
        FlagThucTinhBenhVien,
        FlagHoanThanhGame,
        FlagKichHoatCredit,
        "_Ch1_BadEnding_Retry",
        "_Ch1_BadEnding_MainMenu",
        "Nhanh_A_Bo_Mac_Co_Be",
        "Nhanh_B_Giup_Do_Co_Be"
    };

    [Header("Cấu hình Lưu / Tải")]
    [Tooltip("Nếu bật, tự động tải file Save cục bộ trong Start() (sau khi InventoryManager.Awake đã chạy xong).")]
    [SerializeField] private bool autoLoadOnStart = false;

    [Tooltip("Nếu bật, tự động lưu tiến độ xuống file Save ngay sau khi người chơi hoàn tất chuyển phòng.")]
    [SerializeField] private bool autoSaveOnRoomChange = true;

    // --- CÁC KÊNH PHÁT SÓNG SỰ KIỆN ---
    public event Action<GameState> OnGameStateChanged;
    public event Action<string> OnPuzzleStateTriggered;
    public event Action<string, string> OnPuzzleStateChanged;
    /// <summary>Phát mỗi khi cờ câu đố dạng bool thay đổi (VD: DaSuaCauChi, Nhan_Chia_Khoa_Kho) để UI/Lighting/Pickup tự cập nhật 0-GC.</summary>
    public event Action<string, bool> OnBoolPuzzleStateChanged;
    /// <summary>Phát ngay sau khi LoadLocalGame() nạp xong file Save để các hệ thống (Chapter1Director, Escort, NPC) đồng bộ trạng thái.</summary>
    public event Action OnSaveLoaded;

    private GameSaveData currentSaveData = new GameSaveData();

    public GameSaveData Data => currentSaveData;
    public GameSaveData currentData => currentSaveData;
    public GameState CurrentState { get; private set; }

    // Lưu trạng thái câu đố nhiều giai đoạn: Key = puzzleId, Value = stage (VD: "KeyDropped", "Solved")
    private readonly Dictionary<string, string> _puzzleStages = new Dictionary<string, string>();

    // Lưu ID các vật thể đã nhặt để chặn lỗi hồi sinh vật phẩm (Item Respawn) khi tải lại Scene
    private readonly HashSet<string> _consumedWorldObjectIds = new HashSet<string>();

    // Lưu đúng tham chiếu RoomTransitionManager của Scene hiện tại để hủy đăng ký chống Memory Leak
    private RoomTransitionManager _subscribedRoomTransitionManager;
    private bool _hasCompletedStart;
    private bool _isApplyingLoadedSave;

    private string SavePath => GetSaveFilePath();
    private string TempSavePath => SavePath + ".tmp";

    // ================= TIỆN ÍCH TĨNH CHO MAIN MENU (KHÔNG CẦN INSTANCE) =================

    /// <summary>Trả về đường dẫn đầy đủ tới file Save cục bộ vongnguyet_save.json.</summary>
    public static string GetSaveFilePath()
    {
        return Path.Combine(Application.persistentDataPath, SaveFileName);
    }

    /// <summary>Kiểm tra nhanh máy người chơi đã có file Save cục bộ hay chưa (dùng bật/tắt nút Tiếp tục ở MainMenu).</summary>
    public static bool HasSaveFile()
    {
        return File.Exists(GetSaveFilePath());
    }

    /// <summary>
    /// Kiểm tra file Save cục bộ đã hoàn thành True Ending hay chưa (không cần GameStateManager.Instance).
    /// Tương thích cả file Save cũ bản Beta bị kẹt ở Phòng bệnh viện / nhánh Open Ending.
    /// </summary>
    public static bool HasCompletedTrueEndingInSaveFile()
    {
        try
        {
            string savePath = GetSaveFilePath();
            if (!File.Exists(savePath))
            {
                return false;
            }

            string json = File.ReadAllText(savePath);
            if (string.IsNullOrWhiteSpace(json))
            {
                return false;
            }

            GameSaveData loaded = JsonUtility.FromJson<GameSaveData>(json);
            if (loaded == null)
            {
                return false;
            }

            if (loaded.hasCompletedTrueEnding)
            {
                return true;
            }

            // Nhận diện file Save cũ từ bản Beta đã đi hết True/Open Ending nhưng chưa có trường hasCompletedTrueEnding
            bool hasDreamBranch = HasBoolFlagInSaveData(loaded, FlagBranchDream);
            bool hasRealityBranch = HasBoolFlagInSaveData(loaded, FlagBranchReality);
            bool hasCompletedFlags = HasBoolFlagInSaveData(loaded, FlagKichHoatCredit)
                                     || HasBoolFlagInSaveData(loaded, FlagHoanThanhGame)
                                     || string.Equals(loaded.currentRoomId, HospitalRoomId, StringComparison.OrdinalIgnoreCase);

            return (hasDreamBranch && hasCompletedFlags)
                   || (HasBoolFlagInSaveData(loaded, FlagKichHoatCredit) && !hasRealityBranch);
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[GameStateManager] Không thể đọc trạng thái hasCompletedTrueEnding từ file Save: {e.Message}");
            return false;
        }
    }

    /// <summary>Xóa file Save cục bộ an toàn từ MainMenu mà không cần khởi tạo GameStateManager.</summary>
    public static void DeleteSaveFileStatic()
    {
        try
        {
            string savePath = GetSaveFilePath();
            if (File.Exists(savePath))
                File.Delete(savePath);

            string tempPath = savePath + ".tmp";
            if (File.Exists(tempPath))
                File.Delete(tempPath);
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[GameStateManager] Không thể xóa file save cục bộ (Static): {e.Message}");
        }
    }

    private void Awake()
    {
        // Chặn nhân bản Singleton khi người chơi chuyển hoặc quay lại Scene cũ
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;

        // Edge Case: DontDestroyOnLoad chỉ hoạt động khi GameObject nằm ở cấp Root của Hierarchy
        if (transform.parent != null)
            transform.SetParent(null);

        DontDestroyOnLoad(gameObject);
    }

    private void OnEnable()
    {
        SceneManager.sceneLoaded += HandleSceneLoaded;
        TrySubscribeRoomTransition();
    }

    private void Start()
    {
        // Đăng ký lại trong Start() đề phòng GameStateManager.OnEnable chạy trước RoomTransitionManager.Awake
        TrySubscribeRoomTransition();

        // Edge Case Execution Order: chỉ tiêu thụ LaunchMode trong Start() sau khi InventoryManager.Awake đã chạy xong
        ApplyPendingLaunchMode(allowEditorAutoLoadFallback: true);

        _hasCompletedStart = true;

        // Mặc định vào game là cho phép đi lại tự do
        ChangeState(GameState.FreeRoam);
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        UnsubscribeRoomTransition();
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        UnsubscribeRoomTransition();

        if (Instance == this)
            Instance = null;
    }

    // ================= ĐỒNG BỘ CHUYỂN PHÒNG & CHẾ ĐỘ KHỞI CHẠY =================

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        // Khi sang Scene mới, gắn lại sự kiện với RoomTransitionManager mới của Scene đó
        UnsubscribeRoomTransition();
        TrySubscribeRoomTransition();

        // Edge Case DontDestroyOnLoad: khi quay về MainMenu rồi vào lại Gameplay Scene,
        // Start() của GameStateManager không chạy lại -> phải tiêu thụ LaunchMode tại sceneLoaded
        if (_hasCompletedStart)
        {
            ApplyPendingLaunchMode(allowEditorAutoLoadFallback: false);
            ChangeState(GameState.FreeRoam);
        }
    }

    private void ApplyPendingLaunchMode(bool allowEditorAutoLoadFallback)
    {
        SessionLaunchMode launchMode = GameSessionLaunchContext.ConsumePendingLaunchMode();
        switch (launchMode)
        {
            case SessionLaunchMode.NewGame:
                // Xóa sạch tiến độ cũ trong bộ nhớ để bắt đầu lại từ phòng khởi đầu
                ResetSaveData();
                break;

            case SessionLaunchMode.ContinueSave:
                LoadLocalGame();
                break;

            case SessionLaunchMode.EditorDefault:
            default:
                // Giữ nguyên hành vi test trực tiếp Scene trong Editor theo cờ autoLoadOnStart trên Inspector
                if (allowEditorAutoLoadFallback && autoLoadOnStart && File.Exists(SavePath))
                {
                    LoadLocalGame();
                }
                break;
        }
    }

    private void TrySubscribeRoomTransition()
    {
        RoomTransitionManager currentRoomManager = RoomTransitionManager.Instance;
        if (currentRoomManager == null || _subscribedRoomTransitionManager == currentRoomManager)
            return;

        UnsubscribeRoomTransition();
        _subscribedRoomTransitionManager = currentRoomManager;
        _subscribedRoomTransitionManager.OnRoomChanged += HandleRoomChanged;
    }

    private void UnsubscribeRoomTransition()
    {
        if (_subscribedRoomTransitionManager != null)
        {
            _subscribedRoomTransitionManager.OnRoomChanged -= HandleRoomChanged;
            _subscribedRoomTransitionManager = null;
        }
    }

    private void HandleRoomChanged(string roomId, string spawnPointId)
    {
        EnsureSaveDataIntegrity(currentSaveData);

        // Chặn tuyệt đối ghi đè phòng hiện tại và Auto-Save khi đang ở Phòng bệnh viện hoặc trong chuỗi Ending
        if (IsHospitalRoom(roomId) || IsInEndingOrHospitalState())
        {
            return;
        }

        currentSaveData.currentRoomId = roomId ?? string.Empty;
        currentSaveData.currentSpawnPointId = spawnPointId ?? string.Empty;

        // Chống Race Condition / ghi đè Save khi khởi tạo phòng đầu hoặc đang nạp file Save:
        // Chỉ tự động lưu xuống đĩa khi thực sự đang chuyển phòng trong lúc chơi (IsTransitioning == true)
        if (autoSaveOnRoomChange
            && _hasCompletedStart
            && !_isApplyingLoadedSave
            && RoomTransitionManager.Instance != null
            && RoomTransitionManager.Instance.IsTransitioning)
        {
            SaveGameProgress();
        }
    }

    // ================= QUẢN LÝ TRẠNG THÁI =================

    public void ChangeState(GameState newState)
    {
        CurrentState = newState;
        OnGameStateChanged?.Invoke(newState);
    }

    public void TriggerPuzzleState(string stateName)
    {
        if (!string.IsNullOrEmpty(stateName))
        {
            Debug.Log($"[GameStateManager] Kích hoạt cờ cốt truyện: {stateName}");
            OnPuzzleStateTriggered?.Invoke(stateName);

            // Tự động lưu cờ này vào dữ liệu Save để ghi nhớ
            SetPuzzleState(stateName, true);
        }
    }

    // ================= CÂU ĐỐ & RẼ NHÁNH (BOOL) =================

    public void SetPuzzleState(string puzzleID, bool state)
    {
        if (string.IsNullOrEmpty(puzzleID)) return;

        EnsureSaveDataIntegrity(currentSaveData);

        for (int i = 0; i < currentSaveData.puzzleStates.Count; i++)
        {
            PuzzleState p = currentSaveData.puzzleStates[i];
            if (p != null && p.puzzleID == puzzleID)
            {
                if (p.state != state)
                {
                    p.state = state;
                    OnBoolPuzzleStateChanged?.Invoke(puzzleID, state);
                }
                return;
            }
        }

        currentSaveData.puzzleStates.Add(new PuzzleState(puzzleID, state));
        OnBoolPuzzleStateChanged?.Invoke(puzzleID, state);
    }

    public bool GetPuzzleState(string puzzleID)
    {
        if (string.IsNullOrEmpty(puzzleID) || currentSaveData == null || currentSaveData.puzzleStates == null)
            return false;

        for (int i = 0; i < currentSaveData.puzzleStates.Count; i++)
        {
            PuzzleState p = currentSaveData.puzzleStates[i];
            if (p != null && p.puzzleID == puzzleID)
                return p.state;
        }

        return false;
    }

    /// <summary>
    /// Xóa hoàn toàn một cờ cốt truyện / câu đố khỏi dữ liệu hiện tại (cả dạng bool lẫn dạng chuỗi đa giai đoạn).
    /// Dùng khi quay lại mốc phân nhánh (VD: Bad Ending -> chọn lại ở Sáng Ngày 6) để tránh dính cờ nhánh cũ.
    /// </summary>
    public bool RemoveFlag(string flagName)
    {
        if (string.IsNullOrEmpty(flagName)) return false;

        bool removed = false;
        bool wasBoolTrue = false;

        if (currentSaveData != null && currentSaveData.puzzleStates != null)
        {
            for (int i = currentSaveData.puzzleStates.Count - 1; i >= 0; i--)
            {
                PuzzleState p = currentSaveData.puzzleStates[i];
                if (p != null && string.Equals(p.puzzleID, flagName, StringComparison.Ordinal))
                {
                    if (p.state) wasBoolTrue = true;
                    currentSaveData.puzzleStates.RemoveAt(i);
                    removed = true;
                }
            }
        }

        if (_puzzleStages.Remove(flagName))
        {
            removed = true;
        }

        if (currentSaveData != null && currentSaveData.puzzleStages != null)
        {
            for (int i = currentSaveData.puzzleStages.Count - 1; i >= 0; i--)
            {
                PuzzleStageEntry e = currentSaveData.puzzleStages[i];
                if (e != null && string.Equals(e.puzzleId, flagName, StringComparison.Ordinal))
                {
                    currentSaveData.puzzleStages.RemoveAt(i);
                    removed = true;
                }
            }
        }

        if (wasBoolTrue)
        {
            OnBoolPuzzleStateChanged?.Invoke(flagName, false);
        }

        return removed;
    }

    // ================= CÂU ĐỐ ĐA TRẠNG THÁI & VẬT THỂ ĐÃ NHẶT =================

    /// <summary>Cập nhật trạng thái câu đố dạng chuỗi (Overload của bản bool cũ).</summary>
    public void SetPuzzleState(string puzzleId, string newState)
    {
        if (string.IsNullOrEmpty(puzzleId) || string.IsNullOrEmpty(newState)) return;

        // Chặn phát sự kiện thừa nếu trạng thái mới trùng với trạng thái hiện tại
        if (_puzzleStages.TryGetValue(puzzleId, out string currentState) && currentState == newState)
            return;

        _puzzleStages[puzzleId] = newState;
        Debug.Log($"[GameStateManager] Đổi trạng thái câu đố: {puzzleId} -> {newState}");

        OnPuzzleStateChanged?.Invoke(puzzleId, newState);
    }

    /// <summary>Đọc trạng thái câu đố dạng chuỗi (tránh trùng chữ ký với hàm bool GetPuzzleState cũ).</summary>
    public string GetPuzzleStateString(string puzzleId)
    {
        if (string.IsNullOrEmpty(puzzleId)) return string.Empty;
        return _puzzleStages.TryGetValue(puzzleId, out string state) ? state : string.Empty;
    }

    /// <summary>Đánh dấu vật thể ngoài bản đồ đã bị nhặt/tiêu thụ vĩnh viễn.</summary>
    public void MarkObjectConsumed(string objectId)
    {
        if (!string.IsNullOrEmpty(objectId))
            _consumedWorldObjectIds.Add(objectId);
    }

    public bool IsObjectConsumed(string objectId)
    {
        return !string.IsNullOrEmpty(objectId) && _consumedWorldObjectIds.Contains(objectId);
    }

    // ================= NGƯỜI CHƠI =================

    public void SetPlayerName(string name)
    {
        EnsureSaveDataIntegrity(currentSaveData);
        PlayerProfile.SetDisplayName(name, true);
        currentSaveData.playerName = PlayerProfile.GetDisplayName();
    }

    // ================= LƯU / TẢI / ĐẶT LẠI DỮ LIỆU =================

    public void SaveGameProgress()
    {
        // Chặn Auto-Save / lưu thủ công ghi đè checkpoint khi đang ở Phòng bệnh viện hoặc đang trong chuỗi cắt cảnh Ending
        if (IsInEndingOrHospitalState())
        {
            Debug.Log("[GameStateManager] Bỏ qua SaveGameProgress() trong cảnh Phòng bệnh viện / Ending để bảo vệ mốc checkpoint trước điểm rẽ nhánh.");
            return;
        }

        SaveGameProgressInternal(overrideRoomId: null, overrideSpawnPointId: null, allowEndingContext: false);
    }

    /// <summary>
    /// Lưu tiến độ với mã phòng / điểm spawn chỉ định tường minh mà không cần đổi phòng hiển thị trên màn hình
    /// (VD: bảo toàn checkpoint Ch1_BoSuoi khi thoát từ màn đen Bad Ending sang CreditsScene).
    /// </summary>
    public void SaveGameProgressWithRoomOverride(string overrideRoomId, string overrideSpawnPointId = "")
    {
        string safeRoomId = IsHospitalRoom(overrideRoomId) ? Day6CheckpointRoomId : overrideRoomId;
        SaveGameProgressInternal(safeRoomId, overrideSpawnPointId ?? string.Empty, allowEndingContext: true);
    }

    /// <summary>
    /// Gọi khi hoàn thành True/Open Ending (trước khi chuyển sang CreditsScene):
    /// Chỉ cập nhật hasCompletedTrueEnding = true và bảo toàn sạch mốc checkpoint ngay trước điểm rẽ nhánh
    /// (giữ nguyên kho đồ, xóa sạch các cờ Ending/Phòng bệnh viện, tuyệt đối không ghi đè phòng sang Ch1_PhongBenhVien).
    /// </summary>
    public void SaveTrueEndingCompletionPreservingCheckpoint(string checkpointRoomId = Day6CheckpointRoomId)
    {
        EnsureSaveDataIntegrity(currentSaveData);

        currentSaveData.hasCompletedTrueEnding = true;
        SetPuzzleState(FlagMainBiNgat, true);

        // Xóa toàn bộ cờ hậu rẽ nhánh / Bệnh viện / Ending khỏi Save để lần Continue sau quay đúng về điểm rẽ nhánh
        for (int i = 0; i < EndingPostBranchFlags.Length; i++)
        {
            RemoveFlag(EndingPostBranchFlags[i]);
        }

        string safeCheckpointRoom = string.IsNullOrWhiteSpace(checkpointRoomId) || IsHospitalRoom(checkpointRoomId)
            ? Day6CheckpointRoomId
            : checkpointRoomId.Trim();

        SaveGameProgressInternal(safeCheckpointRoom, string.Empty, allowEndingContext: true);
    }

    /// <summary>Kiểm tra nhanh hiện tại có đang đứng trong Phòng bệnh viện hoặc mang cờ hậu rẽ nhánh/Ending hay không.</summary>
    public bool IsInEndingOrHospitalState()
    {
        if (RoomTransitionManager.Instance != null && IsHospitalRoom(RoomTransitionManager.Instance.CurrentRoomId))
        {
            return true;
        }

        return GetPuzzleState(FlagBranchReality)
               || GetPuzzleState(FlagBranchDream)
               || GetPuzzleState(FlagThucTinhBenhVien)
               || GetPuzzleState(FlagHoanThanhGame)
               || GetPuzzleState(FlagKichHoatCredit);
    }

    private void SaveGameProgressInternal(string overrideRoomId, string overrideSpawnPointId, bool allowEndingContext)
    {
        try
        {
            EnsureSaveDataIntegrity(currentSaveData);

            if (!allowEndingContext && IsInEndingOrHospitalState())
            {
                return;
            }

            // Đọc saveVersion cao nhất giữa RAM và file hiện có trên đĩa rồi tăng 1 để so sánh xung đột Cloud Save
            int existingDiskVersion = ReadExistingSaveVersionFromDisk();
            int baseSaveVersion = Mathf.Max(0, Mathf.Max(currentSaveData.saveVersion, existingDiskVersion));
            currentSaveData.schemaVersion = CurrentSchemaVersion;
            currentSaveData.saveVersion = baseSaveVersion + 1;
            currentSaveData.lastSavedUtc = DateTime.UtcNow.ToString("o");
            currentSaveData.playerName = PlayerProfile.GetDisplayName();
            currentSaveData.chapterLabel = ResolveCurrentChapterLabel();

            currentSaveData.chapterId = string.IsNullOrWhiteSpace(currentSaveData.chapterId)
                ? DefaultChapterId
                : currentSaveData.chapterId;
            currentSaveData.currentScene = SceneManager.GetActiveScene().name;

            // Ưu tiên phòng checkpoint chỉ định tường minh; tuyệt đối không ghi phòng Phòng bệnh viện vào Save
            if (!string.IsNullOrWhiteSpace(overrideRoomId) && !IsHospitalRoom(overrideRoomId))
            {
                currentSaveData.currentRoomId = overrideRoomId.Trim();
                currentSaveData.currentSpawnPointId = overrideSpawnPointId ?? string.Empty;
            }
            else if (RoomTransitionManager.Instance != null
                     && !string.IsNullOrEmpty(RoomTransitionManager.Instance.CurrentRoomId)
                     && !IsHospitalRoom(RoomTransitionManager.Instance.CurrentRoomId))
            {
                currentSaveData.currentRoomId = RoomTransitionManager.Instance.CurrentRoomId;
                currentSaveData.currentSpawnPointId = RoomTransitionManager.Instance.CurrentSpawnPointId ?? string.Empty;
            }
            else if (IsHospitalRoom(currentSaveData.currentRoomId))
            {
                currentSaveData.currentRoomId = Day6CheckpointRoomId;
                currentSaveData.currentSpawnPointId = string.Empty;
            }

            // Đồng bộ kho đồ từ InventoryManager (bản sao độc lập)
            if (InventoryManager.Instance != null)
            {
                currentSaveData.inventory = InventoryManager.Instance.ExportSaveData();
            }

            // Đồng bộ Dictionary câu đố đa giai đoạn -> List<PuzzleStageEntry> (tái sử dụng List để giảm GC)
            currentSaveData.puzzleStages.Clear();
            foreach (KeyValuePair<string, string> pair in _puzzleStages)
            {
                if (string.IsNullOrEmpty(pair.Key) || string.IsNullOrEmpty(pair.Value))
                    continue;

                currentSaveData.puzzleStages.Add(new PuzzleStageEntry(pair.Key, pair.Value));
            }

            // Đồng bộ HashSet vật thể đã nhặt -> List<string> (tái sử dụng List để giảm GC)
            currentSaveData.consumedWorldObjectIds.Clear();
            foreach (string objectId in _consumedWorldObjectIds)
            {
                if (!string.IsNullOrEmpty(objectId))
                    currentSaveData.consumedWorldObjectIds.Add(objectId);
            }

            string directory = Path.GetDirectoryName(SavePath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                Directory.CreateDirectory(directory);

            string json = JsonUtility.ToJson(currentSaveData, true);

            // Edge Case Android/Crash: Atomic Write - ghi ra file tạm .tmp trước rồi mới thay thế file chính
            File.WriteAllText(TempSavePath, json);

            if (File.Exists(SavePath))
            {
                File.Replace(TempSavePath, SavePath, null);
            }
            else
            {
                File.Move(TempSavePath, SavePath);
            }
        }
        catch (Exception e)
        {
            Debug.LogError($"[GameStateManager] Lưu game thất bại: {e.Message}");
            TryDeleteTempFile();
        }
    }

    public void LoadLocalGame()
    {
        _isApplyingLoadedSave = true;
        try
        {
            TrySubscribeRoomTransition();

            if (!File.Exists(SavePath))
            {
                Debug.LogWarning("[GameStateManager] Không tìm thấy file save. Khởi tạo dữ liệu mới sạch.");
                InitializeCleanSaveState();
                return;
            }

            string json = File.ReadAllText(SavePath);
            if (string.IsNullOrWhiteSpace(json))
            {
                Debug.LogWarning("[GameStateManager] File save rỗng. Khởi tạo dữ liệu mới sạch.");
                InitializeCleanSaveState();
                return;
            }

            GameSaveData loaded = JsonUtility.FromJson<GameSaveData>(json);
            if (loaded == null)
            {
                Debug.LogWarning("[GameStateManager] Không parse được dữ liệu từ file save. Khởi tạo dữ liệu mới sạch.");
                InitializeCleanSaveState();
                return;
            }

            // Tương thích ngược: file Save cũ chưa lưu playerName thì giữ nguyên tên trong PlayerProfile hiện tại
            string loadedPlayerName = loaded.playerName;

            // Chống null cho mọi danh sách để tương thích ngược với file Save phiên bản cũ
            EnsureSaveDataIntegrity(loaded);

            // Cứu file Save cũ bị kẹt ở Phòng bệnh viện hoặc trạng thái Ending không hợp lệ -> chuyển hướng an toàn về mốc trước điểm rẽ nhánh
            bool rescuedLegacyStuckSave = SanitizeStuckEndingSaveData(loaded);

            // Tương thích ngược file Save cũ đã có tiến độ chơi (bấm Tiếp tục / quay lại rẽ nhánh không bao giờ phát lại Prologue)
            if (!loaded.hasPlayedPrologue
                && (loaded.hasCompletedTrueEnding
                    || HasAnyStoryProgressInSaveData(loaded)))
            {
                loaded.hasPlayedPrologue = true;
            }

            currentSaveData = loaded;

            if (!string.IsNullOrEmpty(loadedPlayerName))
            {
                PlayerProfile.SetDisplayName(loadedPlayerName, true);
                currentSaveData.playerName = PlayerProfile.GetDisplayName();
            }

            // Nạp ngược puzzleStages vào Dictionary nội bộ (bỏ qua entry rỗng do Edge Case JsonUtility)
            _puzzleStages.Clear();
            for (int i = 0; i < currentSaveData.puzzleStages.Count; i++)
            {
                PuzzleStageEntry entry = currentSaveData.puzzleStages[i];
                if (entry == null || string.IsNullOrEmpty(entry.puzzleId) || string.IsNullOrEmpty(entry.stage))
                    continue;

                _puzzleStages[entry.puzzleId] = entry.stage;
            }

            // Nạp ngược consumedWorldObjectIds vào HashSet nội bộ
            _consumedWorldObjectIds.Clear();
            for (int i = 0; i < currentSaveData.consumedWorldObjectIds.Count; i++)
            {
                string objectId = currentSaveData.consumedWorldObjectIds[i];
                if (!string.IsNullOrEmpty(objectId))
                    _consumedWorldObjectIds.Add(objectId);
            }

            // Khôi phục kho đồ sang InventoryManager (dùng != null đúng chuẩn UnityEngine.Object)
            if (InventoryManager.Instance != null)
            {
                InventoryManager.Instance.ImportSaveData(currentSaveData.inventory);
            }

            // Thông báo lại các trạng thái câu đố đã nạp để vật thể ngoài bản đồ đồng bộ hiển thị
            foreach (KeyValuePair<string, string> pair in _puzzleStages)
            {
                OnPuzzleStateChanged?.Invoke(pair.Key, pair.Value);
            }

            // Khôi phục vị trí phòng đã lưu (nếu Save cũ chưa có currentRoomId thì để RoomTransitionManager tự dùng phòng khởi đầu)
            if (RoomTransitionManager.Instance != null && !string.IsNullOrEmpty(currentSaveData.currentRoomId))
            {
                RoomTransitionManager.Instance.TeleportImmediate(
                    currentSaveData.currentRoomId,
                    currentSaveData.currentSpawnPointId
                );
            }

            // Ghi đè lại bản Save sạch đã giải cứu xuống đĩa để lần tải sau luôn sạch sẽ
            if (rescuedLegacyStuckSave)
            {
                WriteCurrentSaveDataToDiskAtomic();
            }

            // Thông báo đồng bộ trạng thái hậu nạp Save (dẫn đường Vân Nguyệt, ẩn/hiện NPC bản tĩnh...)
            OnSaveLoaded?.Invoke();
        }
        catch (Exception e)
        {
            // Edge Case: file JSON bị hỏng định dạng -> không làm sập game, fallback về Save sạch
            Debug.LogWarning($"[GameStateManager] Tải game thất bại do lỗi đọc/định dạng file save ({e.Message}). Khởi tạo dữ liệu mới sạch.");
            InitializeCleanSaveState();
        }
        finally
        {
            _isApplyingLoadedSave = false;
        }
    }

    /// <summary>Đặt lại toàn bộ dữ liệu Save về trạng thái sạch (dùng cho nút Chơi mới / New Game và test nhanh).</summary>
    public void ResetSaveData(bool deleteLocalFile = false)
    {
        currentSaveData = new GameSaveData();
        currentSaveData.currentRoomId = string.Empty;
        currentSaveData.currentSpawnPointId = string.Empty;
        _puzzleStages.Clear();
        _consumedWorldObjectIds.Clear();

        if (InventoryManager.Instance != null)
        {
            InventoryManager.Instance.ClearInventory();
        }

        if (deleteLocalFile)
        {
            try
            {
                if (File.Exists(SavePath))
                    File.Delete(SavePath);

                TryDeleteTempFile();
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[GameStateManager] Không thể xóa file save cục bộ: {e.Message}");
            }
        }
    }

    private void InitializeCleanSaveState()
    {
        currentSaveData = new GameSaveData();
        _puzzleStages.Clear();
        _consumedWorldObjectIds.Clear();

        if (InventoryManager.Instance != null)
        {
            InventoryManager.Instance.ImportSaveData(currentSaveData.inventory);
        }
    }

    private void EnsureSaveDataIntegrity(GameSaveData data)
    {
        if (data == null)
        {
            currentSaveData = new GameSaveData();
            data = currentSaveData;
        }

        if (data.schemaVersion <= 0) data.schemaVersion = CurrentSchemaVersion;
        if (data.saveVersion < 0) data.saveVersion = 0;
        if (data.lastSavedUtc == null) data.lastSavedUtc = string.Empty;
        if (string.IsNullOrWhiteSpace(data.chapterLabel)) data.chapterLabel = DefaultChapterLabel;
        if (string.IsNullOrWhiteSpace(data.chapterId)) data.chapterId = DefaultChapterId;
        // Giữ nguyên chuỗi rỗng nếu Save cũ không có playerName để tránh ghi đè tên PlayerProfile bằng giá trị cũ
        if (data.playerName == null) data.playerName = string.Empty;
        if (data.currentDay <= 0) data.currentDay = 1;
        if (data.currentRoomId == null) data.currentRoomId = string.Empty;
        if (data.currentSpawnPointId == null) data.currentSpawnPointId = string.Empty;
        if (data.puzzleStates == null) data.puzzleStates = new List<PuzzleState>();
        if (data.puzzleStages == null) data.puzzleStages = new List<PuzzleStageEntry>();
        if (data.consumedWorldObjectIds == null) data.consumedWorldObjectIds = new List<string>();
        if (data.inventory == null) data.inventory = new List<InventorySlotData>();
    }

    private int ReadExistingSaveVersionFromDisk()
    {
        try
        {
            if (!File.Exists(SavePath))
                return 0;

            string existingJson = File.ReadAllText(SavePath);
            if (string.IsNullOrWhiteSpace(existingJson))
                return 0;

            GameSaveData existingData = JsonUtility.FromJson<GameSaveData>(existingJson);
            return existingData != null && existingData.saveVersion > 0 ? existingData.saveVersion : 0;
        }
        catch
        {
            // Nếu file cũ hỏng JSON thì coi như bản mới từ 0 để vẫn lưu đè an toàn
            return 0;
        }
    }

    private string ResolveCurrentChapterLabel()
    {
        if (Chapter1Director.Instance != null)
        {
            Chapter1Stage stage = Chapter1Director.Instance.ResolveCurrentStageFromState();
            switch (stage)
            {
                case Chapter1Stage.Day1_TramDungChan:
                    return "Chương 1 - Ngày 1: Trạm dừng chân";
                case Chapter1Stage.Day1_DenHomestay:
                    return "Chương 1 - Ngày 1: Đến biệt thự";
                case Chapter1Stage.Night1_CauChi_Gameplay:
                    return "Chương 1 - Đêm đầu tiên";
                case Chapter1Stage.Day2_3_KhamPha_Gameplay:
                    return GetPuzzleState(Chapter1Director.FlagBatDauNgay3)
                        ? "Chương 1 - Ngày 3: Cô lập"
                        : "Chương 1 - Ngày 2";
                case Chapter1Stage.Day4_PhongYTe_Gameplay:
                    return "Chương 1 - Ngày 4";
                case Chapter1Stage.Day5_SoTan_Gameplay:
                    return "Chương 1 - Ngày 5: Chuẩn bị sơ tán";
                case Chapter1Stage.Day5_LuQuet:
                    return "Chương 1 - Đêm ngày 5";
                case Chapter1Stage.Day6_KetCuc:
                    return "Chương 1 - Sáng ngày 6";
                case Chapter1Stage.Completed:
                    return "Chương 1 - Hoàn thành";
                case Chapter1Stage.NotStarted:
                default:
                    return DefaultChapterLabel;
            }
        }

        return string.IsNullOrWhiteSpace(currentSaveData.chapterLabel)
            ? DefaultChapterLabel
            : currentSaveData.chapterLabel;
    }

    private static bool IsHospitalRoom(string roomId)
    {
        return !string.IsNullOrWhiteSpace(roomId)
               && string.Equals(roomId.Trim(), HospitalRoomId, StringComparison.OrdinalIgnoreCase);
    }

    private static bool HasAnyStoryProgressInSaveData(GameSaveData data)
    {
        if (data == null)
        {
            return false;
        }

        if (data.puzzleStates != null)
        {
            for (int i = 0; i < data.puzzleStates.Count; i++)
            {
                if (data.puzzleStates[i] != null && data.puzzleStates[i].state)
                {
                    return true;
                }
            }
        }

        return !string.IsNullOrWhiteSpace(data.currentRoomId);
    }

    private static bool HasBoolFlagInSaveData(GameSaveData data, string flagId)
    {
        if (data == null || data.puzzleStates == null || string.IsNullOrEmpty(flagId))
        {
            return false;
        }

        for (int i = 0; i < data.puzzleStates.Count; i++)
        {
            PuzzleState p = data.puzzleStates[i];
            if (p != null && p.state && string.Equals(p.puzzleID, flagId, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static void SetBoolFlagInSaveData(GameSaveData data, string flagId, bool value)
    {
        if (data == null || data.puzzleStates == null || string.IsNullOrEmpty(flagId))
        {
            return;
        }

        for (int i = 0; i < data.puzzleStates.Count; i++)
        {
            PuzzleState p = data.puzzleStates[i];
            if (p != null && string.Equals(p.puzzleID, flagId, StringComparison.Ordinal))
            {
                p.state = value;
                return;
            }
        }

        data.puzzleStates.Add(new PuzzleState(flagId, value));
    }

    private static void RemoveFlagFromSaveData(GameSaveData data, string flagId)
    {
        if (data == null || string.IsNullOrEmpty(flagId))
        {
            return;
        }

        if (data.puzzleStates != null)
        {
            for (int i = data.puzzleStates.Count - 1; i >= 0; i--)
            {
                PuzzleState p = data.puzzleStates[i];
                if (p != null && string.Equals(p.puzzleID, flagId, StringComparison.Ordinal))
                {
                    data.puzzleStates.RemoveAt(i);
                }
            }
        }

        if (data.puzzleStages != null)
        {
            for (int i = data.puzzleStages.Count - 1; i >= 0; i--)
            {
                PuzzleStageEntry e = data.puzzleStages[i];
                if (e != null && string.Equals(e.puzzleId, flagId, StringComparison.Ordinal))
                {
                    data.puzzleStages.RemoveAt(i);
                }
            }
        }
    }

    /// <summary>
    /// Phát hiện và giải cứu file Save bản cũ đã lỡ lưu vào Phòng bệnh viện hoặc trạng thái Ending/Completed:
    /// tự động đánh dấu hasCompletedTrueEnding (nếu thuộc nhánh True/Open Ending), xóa sạch cờ Ending/Bệnh viện
    /// và chuyển hướng về mốc ngay trước điểm rẽ nhánh Sáng Ngày 6 (giữ nguyên kho đồ & tiến độ trước đó).
    /// </summary>
    private static bool SanitizeStuckEndingSaveData(GameSaveData data)
    {
        if (data == null)
        {
            return false;
        }

        bool isHospitalRoom = IsHospitalRoom(data.currentRoomId);
        bool hasBranchReality = HasBoolFlagInSaveData(data, FlagBranchReality);
        bool hasBranchDream = HasBoolFlagInSaveData(data, FlagBranchDream);
        bool hasHospitalFlag = HasBoolFlagInSaveData(data, FlagThucTinhBenhVien);
        bool hasCompletedFlag = HasBoolFlagInSaveData(data, FlagHoanThanhGame);
        bool hasCreditFlag = HasBoolFlagInSaveData(data, FlagKichHoatCredit);

        bool isInvalidEndingSave = isHospitalRoom
                                   || hasBranchReality
                                   || hasBranchDream
                                   || hasHospitalFlag
                                   || hasCompletedFlag
                                   || hasCreditFlag;

        if (!isInvalidEndingSave)
        {
            return false;
        }

        // Nếu là dữ liệu True/Open Ending từ bản build cũ -> tự động ghi nhận hasCompletedTrueEnding = true
        if (hasBranchDream || (hasCreditFlag && !hasBranchReality))
        {
            data.hasCompletedTrueEnding = true;
        }

        // Đảm bảo mốc trước điểm rẽ nhánh Sáng Ngày 6 luôn hợp lệ (giữ nguyên kho đồ & cờ Ngày 1–5)
        SetBoolFlagInSaveData(data, FlagMainBiNgat, true);

        for (int i = 0; i < EndingPostBranchFlags.Length; i++)
        {
            RemoveFlagFromSaveData(data, EndingPostBranchFlags[i]);
        }

        data.currentRoomId = Day6CheckpointRoomId;
        data.currentSpawnPointId = string.Empty;
        data.chapterLabel = "Chương 1 - Sáng ngày 6";

        Debug.Log(
            $"[GameStateManager] Phát hiện file Save cũ bị kẹt ở Phòng bệnh viện / Ending -> " +
            $"đã tự động chuyển hướng an toàn về checkpoint '{Day6CheckpointRoomId}' (hasCompletedTrueEnding={data.hasCompletedTrueEnding}).");
        return true;
    }

    private void WriteCurrentSaveDataToDiskAtomic()
    {
        try
        {
            string directory = Path.GetDirectoryName(SavePath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string json = JsonUtility.ToJson(currentSaveData, true);
            File.WriteAllText(TempSavePath, json);

            if (File.Exists(SavePath))
            {
                File.Replace(TempSavePath, SavePath, null);
            }
            else
            {
                File.Move(TempSavePath, SavePath);
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[GameStateManager] Không thể ghi lại bản Save đã khôi phục: {e.Message}");
            TryDeleteTempFile();
        }
    }

    private void TryDeleteTempFile()
    {
        try
        {
            if (File.Exists(TempSavePath))
                File.Delete(TempSavePath);
        }
        catch
        {
            // Bỏ qua lỗi dọn file tạm để không che khuất lỗi gốc
        }
    }
}