using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Video;

/// <summary>
/// Các mốc tiến trình cốt truyện chính của Chương 1 (State Machine).
/// </summary>
public enum Chapter1Stage
{
    NotStarted,
    Day1_TramDungChan,
    Day1_DenHomestay,
    Night1_CauChi_Gameplay,
    Day2_3_KhamPha_Gameplay,
    Day4_PhongYTe_Gameplay,
    Day5_LuQuet,
    Day6_KetCuc,
    Completed
}

/// <summary>
/// Bộ điều phối mạch cốt truyện Chương 1 theo mô hình State Machine (Decoupled qua DialogueManager.OnDialogueSequenceEnded).
/// Tự suy luận mốc hiện tại từ cờ PuzzleState sẵn có trong GameStateManager để tương thích 100% với GameSaveData cũ.
/// </summary>
public class Chapter1Director : MonoBehaviour
{
    // Các cờ cốt truyện khớp 100% với setPuzzleState trong Scene01..Scene06.json
    private const string FlagDaDenHomestay = "Da_Den_Homestay";
    private const string FlagNhanChiaKhoaKho = "Nhan_Chia_Khoa_Kho";
    private const string FlagDaDocBaiBaoCu = "Da_Doc_Bai_Bao_Cu";
    private const string FlagSanSangNguDem1 = "San_Sang_Ngu_Dem_1";
    private const string FlagKhamPhaBietThu = "Kham_Pha_Biet_Thu";
    private const string FlagDaDocNhatKyCoChu = "Da_Doc_Nhat_Ky_Co_Chu";
    private const string FlagDaXemAnhBeGai = "Da_Xem_Anh_Be_Gai";
    private const string FlagBatDauTimThuoc = "Bat_Dau_Tim_Thuoc";
    private const string FlagVuotQuaNgay4 = "Vuot_Qua_Ngay_4";
    private const string FlagMainBiNgat = "Main_Bi_Ngat";
    private const string FlagKichHoatCredit = "Kich_Hoat_Credit";

    private const string GameplayMansionBgmId = "BGM_BietThu_BinhThuong";

    // Singleton gọn nhẹ theo vòng đời Scene hiện tại (KHÔNG dùng DontDestroyOnLoad)
    public static Chapter1Director Instance { get; private set; }

    /// <summary>Mốc cốt truyện hiện tại của Chương 1.</summary>
    public Chapter1Stage CurrentStage { get; private set; } = Chapter1Stage.NotStarted;

    [Header("Cấu hình khởi chạy cốt truyện")]
    [Tooltip("Để false mặc định để không ép chạy cắt cảnh khi test tự do trong SampleScene; bật true khi chạy mạch truyện hoàn chỉnh.")]
    [SerializeField] private bool autoStartStoryOnSceneLoad = false;

    [Tooltip("Tên Scene Menu chính trong Build Settings để quay về sau khi kết thúc Chương 1.")]
    [SerializeField] private string mainMenuSceneName = "MainMenu";

    [Header("Khóa tệp JSON hội thoại (Resources/Dialogues/)")]
    [Tooltip("Tệp JSON Scene 01 - Trạm dừng chân.")]
    [SerializeField] private string scene01File = "Scene01_TramDungChan";

    [Tooltip("Tệp JSON Scene 02 - Đường đèo & Đến biệt thự.")]
    [SerializeField] private string scene02File = "Scene02_BietThu";

    [Tooltip("Tệp JSON Scene 03 - Đêm đầu tiên (Cúp điện & Cầu chì).")]
    [SerializeField] private string scene03File = "Scene03_DemDauTien";

    [Tooltip("Tệp JSON Scene 04 - Ngày 2-3 (Khám phá biệt thự & 2 manh mối).")]
    [SerializeField] private string scene04File = "Scene04_Ngay2_3";

    [Tooltip("Tệp JSON Scene 05 - Ngày 4 (Tìm thuốc hạ sốt) & Đêm ngày 5 (Lũ quét).")]
    [SerializeField] private string scene05File = "Scene05_Ngay4_5";

    [Tooltip("Tệp JSON Scene 06 - Sáng ngày 6 & Kết cục Chương 1.")]
    [SerializeField] private string scene06File = "Scene06_KetCuc";

    [Header("Video Cutscene")]
    [Tooltip("Video cắt cảnh chuyển tiếp khi lái xe từ Trạm dừng chân lên đèo Mệnh Khư (để trống sẽ tự chạy chế độ Fallback).")]
    [SerializeField] private VideoClip driveToMountainPassClip;

    private DialogueManager _subscribedDialogueManager;

    private void Awake()
    {
        // Chặn trùng lặp Singleton trong cùng một Scene
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("[Chapter1Director] Phát hiện Chapter1Director trùng lặp trong Scene, tự động hủy bản thừa.");
            Destroy(gameObject);
            return;
        }

        Instance = this;
    }

    private void OnEnable()
    {
        TrySubscribeDialogueEvents();
    }

    private void Start()
    {
        // Đăng ký dự phòng trong Start() đề phòng OnEnable chạy trước DialogueManager.Awake()
        TrySubscribeDialogueEvents();

        CurrentStage = ResolveCurrentStageFromState();

        if (autoStartStoryOnSceneLoad)
        {
            // Chống lặp cắt cảnh khi Load Save:
            // - Nếu tiến độ là NotStarted (Chơi mới) -> tự động chạy mở đầu Scene01_TramDungChan / "tram_dung_chan_start".
            // - Nếu đang Load Save giữa chừng (Night1, Day2_3, Day4, Day5, Day6...) -> CHỈ đồng bộ CurrentStage, KHÔNG phát lại mở đầu.
            if (CurrentStage == Chapter1Stage.NotStarted)
            {
                CurrentStage = Chapter1Stage.Day1_TramDungChan;
                ShowCardThenDialogue("NGÀY 1", "Trạm dừng chân dưới chân đèo...", scene01File, "tram_dung_chan_start");
            }
            else
            {
                Debug.Log($"[Chapter1Director] Đã đồng bộ mốc Load Save: {CurrentStage} (không phát lại cắt cảnh mở đầu).");
            }
        }
    }

    private void OnDisable()
    {
        UnsubscribeDialogueEvents();
    }

    private void OnDestroy()
    {
        UnsubscribeDialogueEvents();

        if (Instance == this)
        {
            Instance = null;
        }
    }

    // ================= SUY LUẬN MỐC CỐT TRUYỆN TỪ SAVE / PUZZLE STATE =================

    /// <summary>
    /// Suy luận chính xác mốc Chương 1 từ các cờ PuzzleState có sẵn trong GameStateManager (kiểm tra từ mốc cao xuống thấp).
    /// </summary>
    public Chapter1Stage ResolveCurrentStageFromState()
    {
        if (HasStoryFlag(FlagKichHoatCredit)) return Chapter1Stage.Completed;
        if (HasStoryFlag(FlagMainBiNgat)) return Chapter1Stage.Day6_KetCuc;
        if (HasStoryFlag(FlagVuotQuaNgay4)) return Chapter1Stage.Day5_LuQuet;
        if (HasStoryFlag(FlagBatDauTimThuoc)) return Chapter1Stage.Day4_PhongYTe_Gameplay;
        if (HasStoryFlag(FlagKhamPhaBietThu)) return Chapter1Stage.Day2_3_KhamPha_Gameplay;
        if (HasStoryFlag(FlagNhanChiaKhoaKho)) return Chapter1Stage.Night1_CauChi_Gameplay;
        if (HasStoryFlag(FlagDaDenHomestay)) return Chapter1Stage.Day1_DenHomestay;

        return Chapter1Stage.NotStarted;
    }

    // ================= API CÔNG KHAI CHO PUZZLE / TRIGGER =================

    /// <summary>Bắt đầu mới hoặc tiếp tục Chương 1 đúng tại mốc cốt truyện đã suy luận từ GameStateManager.</summary>
    public void StartOrResumeChapter1()
    {
        TrySubscribeDialogueEvents();
        CurrentStage = ResolveCurrentStageFromState();

        switch (CurrentStage)
        {
            case Chapter1Stage.NotStarted:
                CurrentStage = Chapter1Stage.Day1_TramDungChan;
                ShowCardThenDialogue("NGÀY 1", "Trạm dừng chân dưới chân đèo...", scene01File, "tram_dung_chan_start");
                break;

            case Chapter1Stage.Day1_TramDungChan:
                StartDialogueSafe(scene01File, "tram_dung_chan_start");
                break;

            case Chapter1Stage.Day1_DenHomestay:
                // Đã có cờ Da_Den_Homestay nhưng chưa qua sự cố cúp điện -> bước vào Đêm đầu tiên
                CurrentStage = Chapter1Stage.Night1_CauChi_Gameplay;
                ShowCardThenDialogue(
                    "ĐÊM ĐẦU TIÊN",
                    "Cơn bão kéo đến...",
                    scene03File,
                    "cup_dien_bat_ngo",
                    onDark: () =>
                    {
                        // Dịch chuyển sang Sảnh chính ngay lúc StoryCard che đen hoàn toàn để không chớp hình
                        TeleportRoomInstantSafe("Ch1_SanhChinh");
                        PlayBgmSafe(GameplayMansionBgmId);
                    }
                );
                break;

            case Chapter1Stage.Night1_CauChi_Gameplay:
                // Giữ nguyên ở Đêm 1 để người chơi tự quay về Phòng Ngủ tương tác với Giường ngủ mới sang Ngày 2
                if (HasStoryFlag(FlagDaDocBaiBaoCu))
                {
                    Debug.Log("[Chapter1Director] Đã đọc mẩu báo Đêm 1 — hãy quay về Phòng Ngủ tương tác với Giường ngủ để sang Ngày 2.");
                }
                break;

            case Chapter1Stage.Day2_3_KhamPha_Gameplay:
                // Kiểm tra trường hợp tải Save ngay khi đã có đủ 2 manh mối nhưng chưa sang Ngày 4
                if (HasBothDay2Clues() && !HasStoryFlag(FlagBatDauTimThuoc))
                {
                    CurrentStage = Chapter1Stage.Day4_PhongYTe_Gameplay;
                    ShowCardThenDialogue(
                        "NGÀY 4",
                        "Dằn vặt",
                        scene05File,
                        "ngay_4_van_nguyet_sot",
                        onDark: () => TeleportRoomInstantSafe("Ch1_PhongNgu")
                    );
                }
                break;

            case Chapter1Stage.Day4_PhongYTe_Gameplay:
                // Người chơi tiếp tục khám phá tự do để tìm thuốc hạ sốt cho Vân Nguyệt
                break;

            case Chapter1Stage.Day5_LuQuet:
                ShowCardThenDialogue(
                    "ĐÊM NGÀY 5",
                    "Đỉnh điểm",
                    scene05File,
                    "ngay_5_dinh_diem_lu_quet",
                    onDark: () => TeleportRoomInstantSafe("Ch1_PhongNgu")
                );
                break;

            case Chapter1Stage.Day6_KetCuc:
                ShowCardThenDialogue(
                    "SÁNG NGÀY 6",
                    "Bên bờ suối",
                    scene06File,
                    "ngay_6_tinh_day",
                    onDark: HideAllRoomsForCutsceneSafe
                );
                break;

            case Chapter1Stage.Completed:
                Debug.Log("[Chapter1Director] Chương 1 đã được hoàn thành trước đó.");
                break;
        }
    }

    /// <summary>Gọi sau khi sửa xong cầu chì và đọc mẩu báo cũ (chặn gọi lặp nếu đã có cờ Da_Doc_Bai_Bao_Cu).</summary>
    public void NotifyFuseBoxFixedAndNewspaperRead()
    {
        if (HasStoryFlag(FlagDaDocBaiBaoCu))
        {
            return;
        }

        CurrentStage = Chapter1Stage.Night1_CauChi_Gameplay;
        StartDialogueSafe(scene03File, "tim_thay_bai_bao");
    }

    /// <summary>
    /// Gọi khi người chơi về Phòng Ngủ tương tác với Giường ngủ sau khi đã sửa cầu chì và đọc mẩu báo cũ ở Đêm 1.
    /// Chống ngủ sớm (phải có Da_Doc_Bai_Bao_Cu) và chống ngủ lặp (chưa có Kham_Pha_Biet_Thu).
    /// </summary>
    public void NotifyNight1SleepCompleted()
    {
        if (!HasStoryFlag(FlagDaDocBaiBaoCu) || HasStoryFlag(FlagKhamPhaBietThu))
        {
            return;
        }

        CurrentStage = Chapter1Stage.Day2_3_KhamPha_Gameplay;
        ShowCardThenDialogue(
            "NGÀY 2",
            "Biệt thự im ắng đến kỳ lạ...",
            scene04File,
            "sang_ngay_2_quan_gia_di",
            onDark: () => TeleportRoomInstantSafe("Ch1_PhongNgu")
        );
    }

    /// <summary>Gọi khi người chơi đọc Nhật ký cô chủ ở Ngày 2-3 (chặn gọi lặp nếu đã có cờ Da_Doc_Nhat_Ky_Co_Chu).</summary>
    public void NotifyOwnerDiaryRead()
    {
        if (HasStoryFlag(FlagDaDocNhatKyCoChu))
        {
            return;
        }

        CurrentStage = Chapter1Stage.Day2_3_KhamPha_Gameplay;
        StartDialogueSafe(scene04File, "manh_moi_nhat_ky");
    }

    /// <summary>Gọi khi người chơi soi Ảnh bé gái ở Ngày 2-3 (chặn gọi lặp nếu đã có cờ Da_Xem_Anh_Be_Gai).</summary>
    public void NotifyGirlPhotoInspected()
    {
        if (HasStoryFlag(FlagDaXemAnhBeGai))
        {
            return;
        }

        CurrentStage = Chapter1Stage.Day2_3_KhamPha_Gameplay;
        StartDialogueSafe(scene04File, "manh_moi_anh_be_gai");
    }

    /// <summary>Gọi khi người chơi mang thuốc hạ sốt cho Vân Nguyệt ở Ngày 4 (chặn gọi lặp nếu đã có cờ Vuot_Qua_Ngay_4).</summary>
    public void NotifyFeverMedicineDelivered()
    {
        if (HasStoryFlag(FlagVuotQuaNgay4))
        {
            return;
        }

        CurrentStage = Chapter1Stage.Day4_PhongYTe_Gameplay;
        StartDialogueSafe(scene05File, "ngay_4_ha_sot");
    }

    // ================= STATE MACHINE CHUYỂN MẠCH KHI KẾT THÚC HỘI THOẠI =================

    private void HandleDialogueEnded(string finishedDialogueId)
    {
        if (string.IsNullOrEmpty(finishedDialogueId))
        {
            return;
        }

        // Kết hợp CẢ CurrentStage + finishedDialogueId để phân tách chính xác "end_scene" trùng tên giữa Scene01 và Scene02
        if (CurrentStage == Chapter1Stage.Day1_TramDungChan
            && string.Equals(finishedDialogueId, "end_scene", StringComparison.Ordinal))
        {
            CurrentStage = Chapter1Stage.Day1_DenHomestay;

            // Phát Video Cutscene chuyển cảnh (hoặc chế độ Fallback nếu chưa gắn clip) trước khi mở Scene02_BietThu
            if (VideoCutsceneController.Instance != null)
            {
                VideoCutsceneController.Instance.PlayCutscene(
                    driveToMountainPassClip,
                    "ĐÈO MỆNH KHƯ",
                    "Chiếc xe lao vào màn mưa dày đặc hướng lên đồi Mộng Mơ...",
                    () => ShowCardThenDialogue("ĐÈO MỆNH KHƯ", "Trên đường lên đồi Mộng Mơ...", scene02File, "tren_duong_deo")
                );
            }
            else
            {
                // Fallback an toàn cho Scene cũ chưa dựng VideoCutsceneCanvas
                ShowCardThenDialogue("ĐÈO MỆNH KHƯ", "Trên đường lên đồi Mộng Mơ...", scene02File, "tren_duong_deo");
            }

            return;
        }

        if (CurrentStage == Chapter1Stage.Day1_DenHomestay
            && string.Equals(finishedDialogueId, "end_scene", StringComparison.Ordinal))
        {
            CurrentStage = Chapter1Stage.Night1_CauChi_Gameplay;
            ShowCardThenDialogue(
                "ĐÊM ĐẦU TIÊN",
                "Cơn bão kéo đến...",
                scene03File,
                "cup_dien_bat_ngo",
                onDark: () =>
                {
                    // Dịch chuyển tức thì trong lúc StoryCard đang tối đen để tránh chớp hình khi đổi phòng
                    TeleportRoomInstantSafe("Ch1_SanhChinh");
                    PlayBgmSafe(GameplayMansionBgmId);
                }
            );
            return;
        }

        if (CurrentStage == Chapter1Stage.Night1_CauChi_Gameplay
            && string.Equals(finishedDialogueId, "end_scene_bai_bao", StringComparison.Ordinal))
        {
            // KHÔNG nhảy thẳng sang Ngày 2 ngay sau khi đọc báo:
            // Giữ nguyên ở Đêm 1, lưu cờ sẵn sàng đi ngủ để người chơi tự đi bộ về Phòng Ngủ tương tác với Giường ngủ
            if (GameStateManager.Instance != null)
            {
                GameStateManager.Instance.SetPuzzleState(FlagSanSangNguDem1, true);
                GameStateManager.Instance.SaveGameProgress();
            }

            Debug.Log("[Chapter1Director] Đã hoàn tất mẩu báo Đêm 1 — hãy quay về Phòng Ngủ tương tác với Giường ngủ để nghỉ ngơi sang Ngày 2.");
            return;
        }

        if (CurrentStage == Chapter1Stage.Day2_3_KhamPha_Gameplay
            && string.Equals(finishedDialogueId, "end_scene_manh_moi", StringComparison.Ordinal))
        {
            // Điều kiện KHÔNG phân biệt thứ tự ở Ngày 2:
            // Người chơi có thể tìm Nhật ký trước hoặc Ảnh bé gái trước; chỉ chuyển sang Ngày 4 khi ĐÃ CÓ ĐỦ CẢ 2 cờ
            if (HasBothDay2Clues() && !HasStoryFlag(FlagBatDauTimThuoc) && !HasStoryFlag(FlagVuotQuaNgay4))
            {
                CurrentStage = Chapter1Stage.Day4_PhongYTe_Gameplay;
                ShowCardThenDialogue(
                    "NGÀY 4",
                    "Dằn vặt",
                    scene05File,
                    "ngay_4_van_nguyet_sot",
                    onDark: () => TeleportRoomInstantSafe("Ch1_PhongNgu")
                );
            }

            return;
        }

        if (CurrentStage == Chapter1Stage.Day4_PhongYTe_Gameplay
            && string.Equals(finishedDialogueId, "end_scene_ha_sot", StringComparison.Ordinal))
        {
            CurrentStage = Chapter1Stage.Day5_LuQuet;
            ShowCardThenDialogue(
                "ĐÊM NGÀY 5",
                "Đỉnh điểm",
                scene05File,
                "ngay_5_dinh_diem_lu_quet",
                onDark: () => TeleportRoomInstantSafe("Ch1_PhongNgu")
            );
            return;
        }

        if (CurrentStage == Chapter1Stage.Day5_LuQuet
            && string.Equals(finishedDialogueId, "end_scene_lu_quet", StringComparison.Ordinal))
        {
            CurrentStage = Chapter1Stage.Day6_KetCuc;
            ShowCardThenDialogue(
                "SÁNG NGÀY 6",
                "Bên bờ suối",
                scene06File,
                "ngay_6_tinh_day",
                onDark: HideAllRoomsForCutsceneSafe
            );
            return;
        }

        if (CurrentStage == Chapter1Stage.Day6_KetCuc
            && string.Equals(finishedDialogueId, "post_credit", StringComparison.Ordinal))
        {
            CurrentStage = Chapter1Stage.Completed;
            if (GameStateManager.Instance != null)
            {
                GameStateManager.Instance.SaveGameProgress();
            }

            ShowCardThenReturnMainMenu("HẾT CHƯƠNG 1", "Vọng Nguyệt: Mộng Tàn");
        }
    }

    // ================= HÀM TIỆN ÍCH CHUYỂN CẢNH & SỰ KIỆN =================

    private void ShowCardThenDialogue(string title, string subtitle, string resourceFileName, string dialogueId, Action onDark = null)
    {
        if (StoryCardUIController.Instance != null)
        {
            StoryCardUIController.Instance.ShowCard(
                title,
                subtitle,
                holdDuration: -1f,
                onScreenFullyDark: onDark,
                onComplete: () => StartDialogueSafe(resourceFileName, dialogueId)
            );
            return;
        }

        // Fallback an toàn nếu Scene test chưa dựng StoryCardCanvas -> vẫn tiếp tục mạch truyện không bị Softlock
        onDark?.Invoke();
        StartDialogueSafe(resourceFileName, dialogueId);
    }

    private void ShowCardThenReturnMainMenu(string title, string subtitle)
    {
        if (StoryCardUIController.Instance != null)
        {
            StoryCardUIController.Instance.ShowCard(
                title,
                subtitle,
                holdDuration: -1f,
                onScreenFullyDark: null,
                onComplete: ReturnToMainMenuSafe
            );
            return;
        }

        ReturnToMainMenuSafe();
    }

    private void ReturnToMainMenuSafe()
    {
        Time.timeScale = 1f;

        if (string.IsNullOrWhiteSpace(mainMenuSceneName) || !Application.CanStreamedLevelBeLoaded(mainMenuSceneName))
        {
            Debug.LogWarning($"[Chapter1Director] Không thể quay về Scene '{mainMenuSceneName}'. Hãy kiểm tra Build Settings.");
            return;
        }

        SceneManager.LoadScene(mainMenuSceneName);
    }

    private static void StartDialogueSafe(string resourceFileName, string dialogueId)
    {
        if (DialogueManager.Instance == null)
        {
            Debug.LogWarning($"[Chapter1Director] Không tìm thấy DialogueManager.Instance để chạy '{resourceFileName}/{dialogueId}'.");
            return;
        }

        DialogueManager.Instance.StartDialogueFromFile(resourceFileName, dialogueId);
    }

    private static void PlayBgmSafe(string bgmId)
    {
        if (AudioManager.Instance != null && !string.IsNullOrEmpty(bgmId))
        {
            AudioManager.Instance.PlayBgm(bgmId);
        }
    }

    private static void TeleportRoomInstantSafe(string targetRoomId)
    {
        if (RoomTransitionManager.Instance != null && !string.IsNullOrEmpty(targetRoomId))
        {
            RoomTransitionManager.Instance.TeleportInstantToRoom(targetRoomId);
        }
    }

    private static void HideAllRoomsForCutsceneSafe()
    {
        if (RoomTransitionManager.Instance != null)
        {
            RoomTransitionManager.Instance.HideAllRoomsForCutscene();
        }
    }

    private static bool HasStoryFlag(string flagId)
    {
        return GameStateManager.Instance != null && GameStateManager.Instance.GetPuzzleState(flagId);
    }

    private static bool HasBothDay2Clues()
    {
        return HasStoryFlag(FlagDaDocNhatKyCoChu) && HasStoryFlag(FlagDaXemAnhBeGai);
    }

    private void TrySubscribeDialogueEvents()
    {
        if (_subscribedDialogueManager == null && DialogueManager.Instance != null)
        {
            _subscribedDialogueManager = DialogueManager.Instance;
            _subscribedDialogueManager.OnDialogueSequenceEnded += HandleDialogueEnded;
        }
    }

    private void UnsubscribeDialogueEvents()
    {
        if (_subscribedDialogueManager != null)
        {
            _subscribedDialogueManager.OnDialogueSequenceEnded -= HandleDialogueEnded;
            _subscribedDialogueManager = null;
        }
    }

#if UNITY_EDITOR
    // ================= CÔNG CỤ DEBUG NHẢY MỐC NHANH TRONG UNITY INSPECTOR =================

    [ContextMenu("Debug: Nhảy tới Đêm 1")]
    private void DebugJumpToNight1()
    {
        if (!ValidateEditorDebugJump()) return;

        GameStateManager.Instance.SetPuzzleState(FlagDaDenHomestay, true);
        GameStateManager.Instance.SetPuzzleState(FlagNhanChiaKhoaKho, true);
        CurrentStage = ResolveCurrentStageFromState();
        Debug.Log($"[Chapter1Director][Debug] Đã nhảy tới Đêm 1 (CurrentStage = {CurrentStage}). Có thể test nối cầu chì & đọc báo tại Phòng Kho.");
    }

    [ContextMenu("Debug: Nhảy tới Ngày 2")]
    private void DebugJumpToDay2_3()
    {
        if (!ValidateEditorDebugJump()) return;

        GameStateManager.Instance.SetPuzzleState(FlagDaDenHomestay, true);
        GameStateManager.Instance.SetPuzzleState(FlagNhanChiaKhoaKho, true);
        GameStateManager.Instance.SetPuzzleState("Da_Noi_Cau_Chi", true);
        GameStateManager.Instance.SetPuzzleState(FlagDaDocBaiBaoCu, true);
        GameStateManager.Instance.SetPuzzleState(FlagSanSangNguDem1, true);
        GameStateManager.Instance.SetPuzzleState(FlagKhamPhaBietThu, true);
        CurrentStage = ResolveCurrentStageFromState();
        Debug.Log($"[Chapter1Director][Debug] Đã nhảy tới Ngày 2 (CurrentStage = {CurrentStage}). Đã mở khóa cửa Phòng Cô Chủ.");
    }

    [ContextMenu("Debug: Nhảy tới Ngày 4")]
    private void DebugJumpToDay4()
    {
        if (!ValidateEditorDebugJump()) return;

        GameStateManager.Instance.SetPuzzleState(FlagDaDenHomestay, true);
        GameStateManager.Instance.SetPuzzleState(FlagNhanChiaKhoaKho, true);
        GameStateManager.Instance.SetPuzzleState("Da_Noi_Cau_Chi", true);
        GameStateManager.Instance.SetPuzzleState(FlagDaDocBaiBaoCu, true);
        GameStateManager.Instance.SetPuzzleState(FlagKhamPhaBietThu, true);
        GameStateManager.Instance.SetPuzzleState(FlagDaDocNhatKyCoChu, true);
        GameStateManager.Instance.SetPuzzleState(FlagDaXemAnhBeGai, true);
        GameStateManager.Instance.SetPuzzleState(FlagBatDauTimThuoc, true);
        CurrentStage = ResolveCurrentStageFromState();
        Debug.Log($"[Chapter1Director][Debug] Đã nhảy tới Ngày 4 (CurrentStage = {CurrentStage}). Đã mở khóa Phòng Y Tế và cho phép đưa thuốc cho Vân Nguyệt.");
    }

    [ContextMenu("Debug: Nhảy tới Ngày 6 Bờ suối")]
    private void DebugJumpToDay6Lakeside()
    {
        if (!ValidateEditorDebugJump()) return;

        GameStateManager.Instance.SetPuzzleState(FlagDaDenHomestay, true);
        GameStateManager.Instance.SetPuzzleState(FlagNhanChiaKhoaKho, true);
        GameStateManager.Instance.SetPuzzleState("Da_Noi_Cau_Chi", true);
        GameStateManager.Instance.SetPuzzleState(FlagDaDocBaiBaoCu, true);
        GameStateManager.Instance.SetPuzzleState(FlagKhamPhaBietThu, true);
        GameStateManager.Instance.SetPuzzleState(FlagDaDocNhatKyCoChu, true);
        GameStateManager.Instance.SetPuzzleState(FlagDaXemAnhBeGai, true);
        GameStateManager.Instance.SetPuzzleState(FlagBatDauTimThuoc, true);
        GameStateManager.Instance.SetPuzzleState(FlagVuotQuaNgay4, true);
        GameStateManager.Instance.SetPuzzleState(FlagMainBiNgat, true);

        CurrentStage = Chapter1Stage.Day6_KetCuc;
        Debug.Log("[Chapter1Director][Debug] Đã nhảy tới Ngày 6 Bờ suối — kích hoạt Scene06_KetCuc / ngay_6_tinh_day.");
        ShowCardThenDialogue("SÁNG NGÀY 6", "Bên bờ suối", scene06File, "ngay_6_tinh_day", onDark: HideAllRoomsForCutsceneSafe);
    }

    private bool ValidateEditorDebugJump()
    {
        if (!Application.isPlaying)
        {
            Debug.LogWarning("[Chapter1Director][Debug] Hãy vào Play Mode trước khi dùng lệnh Debug nhảy mốc.");
            return false;
        }

        if (GameStateManager.Instance == null)
        {
            Debug.LogWarning("[Chapter1Director][Debug] Không tìm thấy GameStateManager.Instance trong Scene.");
            return false;
        }

        TrySubscribeDialogueEvents();
        return true;
    }
#endif
}
