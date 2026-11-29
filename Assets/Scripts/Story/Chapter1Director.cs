using System;
using System.Collections;
using System.Collections.Generic;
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

    // Các cờ Soft-Gating Đêm 1 (KHÔNG chèn phần tử vào enum Chapter1Stage để tương thích 100% file Save cũ)
    public const string FlagDaSuaCauChi = "DaSuaCauChi";
    public const string FlagDaNoiChuyenBaQuanGiaDem1 = "DaNoiChuyenBaQuanGiaDem1";
    public const string FlagDaNoiChuyenVanNguyetDem1 = "DaNoiChuyenVanNguyetDem1";
    public const string FlagDaHoanThanhDem1 = "DaHoanThanhDem1";
    private const string FlagDaNoiCauChiLegacy = FuseBoxUIController.SolvedFlagId; // "Da_Noi_Cau_Chi" tương thích Save cũ

    // Mã Room ID thực tế trong SampleScene (khớp Chapter1MapSetupGenerator)
    private const string StorageRoomId = "Ch1_PhongKho";
    private const string MainHallRoomId = "Ch1_SanhChinh";
    private const string HallwayRoomId = "Ch1_HanhLang";
    private const string BedroomRoomId = "Ch1_PhongNgu";
    private const string OwnerRoomId = "Ch1_PhongCoChu";

    // Whitelist khóa mềm Đêm 1: chỉ mở trục đường về Phòng Kho <-> Sảnh Chính <-> Hành Lang <-> Phòng Ngủ
    private static readonly string[] Night1AllowedRoomIds =
    {
        StorageRoomId,
        MainHallRoomId,
        HallwayRoomId,
        BedroomRoomId
    };

    private const string DialogueIdGapQuanGia = "gap_quan_gia";
    private const string DialogueIdNight1FuseFixed = "night1_sua_cau_chi_xong";
    private const string DialogueIdNight1LockedDoor = "night1_cua_khoa_mem";
    private const string DialogueIdNight1BedNeedPower = "night1_giuong_chua_sua_dien";
    private const string DialogueIdNight1Housekeeper = "night1_ba_quan_gia_thoi_tiet";
    private const string DialogueIdNight1VanNguyet = "night1_van_nguyet_phong_ngu";
    private const float Night1ThunderDelaySeconds = 0.75f;
    private const float Day5ThunderDelaySeconds = 0.85f;

    // Cache sẵn các DialogueSequence Đêm 1 dưới dạng static readonly để phát 0-GC khi tương tác / đổi phòng
    private static readonly DialogueSequence Night1FuseFixedSequence = new DialogueSequence
    {
        dialogueID = DialogueIdNight1FuseFixed,
        lines = new List<DialogueLine>
        {
            new DialogueLine
            {
                speaker = "{playerName}",
                text = "Có điện lại rồi... Mưa bão ngoài kia vẫn lớn quá. Mình nên quay về Phòng Ngủ xem Vân Nguyệt thế nào rồi nghỉ ngơi sớm.",
                portrait = "Main_BinhThuong"
            }
        }
    };

    private static readonly DialogueSequence Night1LockedDoorSequence = new DialogueSequence
    {
        dialogueID = DialogueIdNight1LockedDoor,
        lines = new List<DialogueLine>
        {
            new DialogueLine
            {
                speaker = "{playerName}",
                text = "Khuya rồi, ngoài kia đang bão lớn. Nên quay về phòng nghỉ trước đã.",
                portrait = "Main_LoLang"
            }
        }
    };

    private static readonly DialogueSequence Night1BedNeedPowerSequence = new DialogueSequence
    {
        dialogueID = DialogueIdNight1BedNeedPower,
        lines = new List<DialogueLine>
        {
            new DialogueLine
            {
                speaker = "{playerName}",
                text = "Ngoài kia vẫn đang cúp điện, phải kiểm tra hộp cầu chì trước.",
                portrait = "Main_LoLang"
            }
        }
    };

    private static readonly DialogueSequence Night1HousekeeperSequence = new DialogueSequence
    {
        dialogueID = DialogueIdNight1Housekeeper,
        setPuzzleStateOnEnd = FlagDaNoiChuyenBaQuanGiaDem1,
        lines = new List<DialogueLine>
        {
            new DialogueLine
            {
                speaker = "Bà quản gia",
                text = "Đèn sáng lại rồi! Cảm ơn cậu trai nhiều lắm, không có cậu thì đêm nay tối om cả biệt thự.",
                portrait = "QuanGia_BinhThuong"
            },
            new DialogueLine
            {
                speaker = "{playerName}",
                text = "Dạ không có gì đâu bà. Mà ngoài kia mưa gió có vẻ ngày càng lớn hơn...",
                portrait = "Main_BinhThuong"
            },
            new DialogueLine
            {
                speaker = "Bà quản gia",
                text = "Bão trên đồi Mộng Mơ đêm nay lớn bất thường lắm, mưa kiểu này rất dễ làm sạt lở đường đèo.",
                portrait = "QuanGia_Buon"
            },
            new DialogueLine
            {
                speaker = "Bà quản gia",
                text = "Hai đứa mau về phòng, nhớ khóa chặt cửa rồi nghỉ ngơi sớm đi nhé. Đừng ra ngoài lúc này.",
                portrait = "QuanGia_BinhThuong"
            }
        }
    };

    private static readonly DialogueSequence Night1VanNguyetSequence = new DialogueSequence
    {
        dialogueID = DialogueIdNight1VanNguyet,
        setPuzzleStateOnEnd = FlagDaNoiChuyenVanNguyetDem1,
        lines = new List<DialogueLine>
        {
            new DialogueLine
            {
                speaker = "Vân Nguyệt",
                text = "Anh về rồi! Lúc nãy cúp điện tối om làm em giật cả mình... Anh có bị sao không?",
                portrait = "VanNguyet_LoLang"
            },
            new DialogueLine
            {
                speaker = "{playerName}",
                text = "Anh không sao, chỉ là cầu chì phòng kho bị ngắt thôi. Anh nối lại điện rồi.",
                portrait = "Main_BinhThuong"
            },
            new DialogueLine
            {
                speaker = "Vân Nguyệt",
                text = "May quá... Nhưng nghe tiếng mưa bão đập vào cửa sổ ngoài kia mà em cứ thấy bất an sao ấy.",
                portrait = "VanNguyet_LoLang"
            },
            new DialogueLine
            {
                speaker = "{playerName}",
                text = "Bà quản gia dặn đêm nay bão lớn, mình cứ ở yên trong phòng khóa cửa nghỉ ngơi. Có chuyện gì để sáng mai trời tạnh rồi tính tiếp nhé.",
                portrait = "Main_TuTin"
            },
            new DialogueLine
            {
                speaker = "Vân Nguyệt",
                text = "Ừ... vậy anh cũng nghỉ sớm đi, em thấy hơi mệt rồi.",
                portrait = "VanNguyet_BinhThuong"
            }
        }
    };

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
    private RoomTransitionManager _subscribedRoomTransitionManager;
    private FuseBoxUIController _subscribedFuseBoxController;
    private Coroutine _delayedSfxCoroutine;
    private Coroutine _pendingRoomDialogueCoroutine;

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
        TrySubscribeRoomEvents();
        TrySubscribeFuseBoxEvents();
    }

    private void Start()
    {
        // Đăng ký dự phòng trong Start() đề phòng OnEnable chạy trước Awake() của các Manager khác
        TrySubscribeDialogueEvents();
        TrySubscribeRoomEvents();
        TrySubscribeFuseBoxEvents();

        CurrentStage = ResolveCurrentStageFromState();

        if (autoStartStoryOnSceneLoad)
        {
            // Chống lặp cắt cảnh khi Load Save:
            // - Nếu tiến độ là NotStarted (Chơi mới) -> tự động chạy mở đầu Scene01_TramDungChan / "tram_dung_chan_start".
            // - Nếu đang Load Save giữa chừng (Night1, Day2_3, Day4, Day5, Day6...) -> CHỈ đồng bộ CurrentStage & âm thanh, KHÔNG phát lại mở đầu.
            if (CurrentStage == Chapter1Stage.NotStarted)
            {
                CurrentStage = Chapter1Stage.Day1_TramDungChan;
                ApplyAudioForStage(CurrentStage, playTransitionSfx: false);
                ShowCardThenDialogue(
                    "NGÀY 1",
                    "Trạm dừng chân dưới chân đèo...",
                    scene01File,
                    "tram_dung_chan_start",
                    onDark: () => ApplyAudioForStage(Chapter1Stage.Day1_TramDungChan, playTransitionSfx: false)
                );
            }
            else
            {
                ApplyAudioForStage(CurrentStage, playTransitionSfx: false);
                TryTriggerNight1ReturnDialogueForCurrentRoom();
                Debug.Log($"[Chapter1Director] Đã đồng bộ mốc Load Save: {CurrentStage} (không phát lại cắt cảnh mở đầu).");
            }
        }
        else
        {
            // Đồng bộ BGM & Ambience đúng mốc hiện tại kể cả khi test tự do hoặc vừa Load Save giữa Đêm 1
            ApplyAudioForStage(CurrentStage, playTransitionSfx: false);
            TryTriggerNight1ReturnDialogueForCurrentRoom();
        }
    }

    private void OnDisable()
    {
        StopDelayedSfxCoroutine();
        StopPendingRoomDialogueCoroutine();
        UnsubscribeDialogueEvents();
        UnsubscribeRoomEvents();
        UnsubscribeFuseBoxEvents();
    }

    private void OnDestroy()
    {
        StopDelayedSfxCoroutine();
        StopPendingRoomDialogueCoroutine();
        UnsubscribeDialogueEvents();
        UnsubscribeRoomEvents();
        UnsubscribeFuseBoxEvents();

        if (Instance == this)
        {
            Instance = null;
        }
    }

    // ================= SUY LUẬN MỐC CỐT TRUYỆN TỪ SAVE / PUZZLE STATE =================

    /// <summary>
    /// Suy luận chính xác mốc Chương 1 từ các cờ PuzzleState có sẵn trong GameStateManager (kiểm tra từ mốc cao xuống thấp).
    /// Khôi phục chính xác cả trường hợp lưu game giữa chừng Đêm 1 (DaSuaCauChi == true &amp;&amp; !DaHoanThanhDem1).
    /// </summary>
    public Chapter1Stage ResolveCurrentStageFromState()
    {
        if (HasStoryFlag(FlagKichHoatCredit)) return Chapter1Stage.Completed;
        if (HasStoryFlag(FlagMainBiNgat)) return Chapter1Stage.Day6_KetCuc;
        if (HasStoryFlag(FlagVuotQuaNgay4)) return Chapter1Stage.Day5_LuQuet;
        if (HasStoryFlag(FlagBatDauTimThuoc)) return Chapter1Stage.Day4_PhongYTe_Gameplay;
        if (HasStoryFlag(FlagKhamPhaBietThu) || HasStoryFlag(FlagDaHoanThanhDem1)) return Chapter1Stage.Day2_3_KhamPha_Gameplay;
        if (HasStoryFlag(FlagNhanChiaKhoaKho) || HasFixedFuseBoxNight1()) return Chapter1Stage.Night1_CauChi_Gameplay;
        if (HasStoryFlag(FlagDaDenHomestay)) return Chapter1Stage.Day1_DenHomestay;

        return Chapter1Stage.NotStarted;
    }

    // ================= API TRUY VẤN & SOFT-GATING ĐÊM 1 =================

    /// <summary>Kiểm tra người chơi đã sửa xong hộp cầu chì Đêm 1 hay chưa (hỗ trợ cả cờ mới DaSuaCauChi và cờ cũ Da_Noi_Cau_Chi).</summary>
    public bool HasFixedFuseBoxNight1()
    {
        return HasStoryFlag(FlagDaSuaCauChi) || HasStoryFlag(FlagDaNoiCauChiLegacy);
    }

    /// <summary>Kiểm tra đã nói chuyện với Bà quản gia ở Sảnh Chính trong Đêm 1 hay chưa.</summary>
    public bool HasTalkedToHousekeeperNight1()
    {
        return HasStoryFlag(FlagDaNoiChuyenBaQuanGiaDem1);
    }

    /// <summary>Kiểm tra đã trò chuyện với Vân Nguyệt tại Phòng Ngủ trong Đêm 1 hay chưa.</summary>
    public bool HasTalkedToVanNguyetNight1()
    {
        return HasStoryFlag(FlagDaNoiChuyenVanNguyetDem1);
    }

    /// <summary>Kiểm tra đã hoàn thành toàn bộ Đêm 1 (tương thích cả cờ mới DaHoanThanhDem1 lẫn cờ cũ Kham_Pha_Biet_Thu).</summary>
    public bool IsNight1Completed()
    {
        return HasStoryFlag(FlagDaHoanThanhDem1) || HasStoryFlag(FlagKhamPhaBietThu);
    }

    /// <summary>
    /// Cơ chế Whitelist khóa mềm (Soft-Gating) cho Đêm 1:
    /// Khi đang ở Night1_CauChi_Gameplay và chưa hoàn thành Đêm 1, CHỈ cho đi lại trên trục
    /// Ch1_PhongKho &lt;-&gt; Ch1_SanhChinh &lt;-&gt; Ch1_HanhLang &lt;-&gt; Ch1_PhongNgu; mọi phòng Ngày 2-4 đều bị khóa mềm.
    /// </summary>
    public bool IsDoorBlockedByNight1SoftGate(string targetRoomId)
    {
        if (CurrentStage != Chapter1Stage.Night1_CauChi_Gameplay || IsNight1Completed())
        {
            return false;
        }

        if (string.IsNullOrEmpty(targetRoomId))
        {
            return true;
        }

        for (int i = 0; i < Night1AllowedRoomIds.Length; i++)
        {
            if (string.Equals(targetRoomId, Night1AllowedRoomIds[i], StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Hiện thoại ngắn khi người chơi bấm vào các phòng Ngày 2-4 bị khóa mềm trong Đêm 1.</summary>
    public void ShowNight1LockedDoorDialogue()
    {
        StartInlineDialogueSafe(Night1LockedDoorSequence);
    }

    /// <summary>Hiện thoại nhắc khi bấm vào Giường ngủ lúc chưa sửa xong hộp cầu chì Đêm 1.</summary>
    public void ShowNight1BedNeedPowerDialogue()
    {
        StartInlineDialogueSafe(Night1BedNeedPowerSequence);
    }

    /// <summary>Kích hoạt ngay thoại trò chuyện với Vân Nguyệt tại Phòng Ngủ nếu chưa nói chuyện trong Đêm 1.</summary>
    public void TryTriggerNight1VanNguyetDialogueNow()
    {
        if (CurrentStage == Chapter1Stage.Night1_CauChi_Gameplay
            && HasFixedFuseBoxNight1()
            && !HasTalkedToVanNguyetNight1()
            && !IsNight1Completed())
        {
            StartInlineDialogueSafe(Night1VanNguyetSequence);
        }
    }

    // ================= API CÔNG KHAI CHO PUZZLE / TRIGGER =================

    /// <summary>Bắt đầu mới hoặc tiếp tục Chương 1 đúng tại mốc cốt truyện đã suy luận từ GameStateManager.</summary>
    public void StartOrResumeChapter1()
    {
        TrySubscribeDialogueEvents();
        TrySubscribeRoomEvents();
        TrySubscribeFuseBoxEvents();
        CurrentStage = ResolveCurrentStageFromState();

        switch (CurrentStage)
        {
            case Chapter1Stage.NotStarted:
                CurrentStage = Chapter1Stage.Day1_TramDungChan;
                ApplyAudioForStage(CurrentStage, playTransitionSfx: false);
                ShowCardThenDialogue(
                    "NGÀY 1",
                    "Trạm dừng chân dưới chân đèo...",
                    scene01File,
                    "tram_dung_chan_start",
                    onDark: () => ApplyAudioForStage(Chapter1Stage.Day1_TramDungChan, playTransitionSfx: false)
                );
                break;

            case Chapter1Stage.Day1_TramDungChan:
                ApplyAudioForStage(CurrentStage, playTransitionSfx: false);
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
                        // Dịch chuyển sang Sảnh chính & chuyển nhạc căng thẳng + cúp điện ngay lúc màn hình tối hoàn toàn
                        TeleportRoomInstantSafe("Ch1_SanhChinh");
                        ApplyAudioForStage(Chapter1Stage.Night1_CauChi_Gameplay, playTransitionSfx: true);
                    }
                );
                break;

            case Chapter1Stage.Night1_CauChi_Gameplay:
                ApplyAudioForStage(CurrentStage, playTransitionSfx: false);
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
                        onDark: () =>
                        {
                            TeleportRoomInstantSafe("Ch1_PhongNgu");
                            ApplyAudioForStage(Chapter1Stage.Day4_PhongYTe_Gameplay, playTransitionSfx: true);
                        }
                    );
                }
                else
                {
                    ApplyAudioForStage(CurrentStage, playTransitionSfx: false);
                }
                break;

            case Chapter1Stage.Day4_PhongYTe_Gameplay:
                // Người chơi tiếp tục khám phá tự do để tìm thuốc hạ sốt cho Vân Nguyệt
                ApplyAudioForStage(CurrentStage, playTransitionSfx: false);
                break;

            case Chapter1Stage.Day5_LuQuet:
                ShowCardThenDialogue(
                    "ĐÊM NGÀY 5",
                    "Đỉnh điểm",
                    scene05File,
                    "ngay_5_dinh_diem_lu_quet",
                    onDark: () =>
                    {
                        TeleportRoomInstantSafe("Ch1_PhongNgu");
                        ApplyAudioForStage(Chapter1Stage.Day5_LuQuet, playTransitionSfx: true);
                    }
                );
                break;

            case Chapter1Stage.Day6_KetCuc:
                ShowCardThenDialogue(
                    "SÁNG NGÀY 6",
                    "Bên bờ suối",
                    scene06File,
                    "ngay_6_tinh_day",
                    onDark: () =>
                    {
                        HideAllRoomsForCutsceneSafe();
                        ApplyAudioForStage(Chapter1Stage.Day6_KetCuc, playTransitionSfx: true);
                    }
                );
                break;

            case Chapter1Stage.Completed:
                ApplyAudioForStage(CurrentStage, playTransitionSfx: false);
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
    /// Gọi khi người chơi về Phòng Ngủ tương tác với Giường ngủ sau khi đã sửa cầu chì và trò chuyện với Vân Nguyệt ở Đêm 1.
    /// Đặt cờ DaHoanThanhDem1 + Kham_Pha_Biet_Thu, chạy StoryCard sang Ngày 2, đổi âm thanh Ngày 2 và mở khóa các phòng Ngày 2.
    /// </summary>
    public void NotifyNight1SleepCompleted()
    {
        if (!HasFixedFuseBoxNight1() || !HasTalkedToVanNguyetNight1() || IsNight1Completed())
        {
            return;
        }

        if (GameStateManager.Instance != null)
        {
            GameStateManager.Instance.SetPuzzleState(FlagDaHoanThanhDem1, true);
            GameStateManager.Instance.SetPuzzleState(FlagKhamPhaBietThu, true);
            GameStateManager.Instance.SaveGameProgress();
        }

        CurrentStage = Chapter1Stage.Day2_3_KhamPha_Gameplay;
        ShowCardThenDialogue(
            "NGÀY 2",
            "Biệt thự im ắng đến kỳ lạ...",
            scene04File,
            "sang_ngay_2_quan_gia_di",
            onDark: () =>
            {
                TeleportRoomInstantSafe(BedroomRoomId);
                ApplyAudioForStage(Chapter1Stage.Day2_3_KhamPha_Gameplay, playTransitionSfx: true);
            }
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
                    () =>
                    {
                        ApplyAudioForStage(Chapter1Stage.Day1_DenHomestay, playTransitionSfx: true);
                        ShowCardThenDialogue("ĐÈO MỆNH KHƯ", "Trên đường lên đồi Mộng Mơ...", scene02File, "tren_duong_deo");
                    }
                );
            }
            else
            {
                // Fallback an toàn cho Scene cũ chưa dựng VideoCutsceneCanvas
                ShowCardThenDialogue(
                    "ĐÈO MỆNH KHƯ",
                    "Trên đường lên đồi Mộng Mơ...",
                    scene02File,
                    "tren_duong_deo",
                    onDark: () => ApplyAudioForStage(Chapter1Stage.Day1_DenHomestay, playTransitionSfx: true)
                );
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
                    // Dịch chuyển tức thì và đổi BGM + Ambience + SFX cúp điện/sấm trong lúc StoryCard đang tối đen
                    TeleportRoomInstantSafe("Ch1_SanhChinh");
                    ApplyAudioForStage(Chapter1Stage.Night1_CauChi_Gameplay, playTransitionSfx: true);
                }
            );
            return;
        }

        if (CurrentStage == Chapter1Stage.Night1_CauChi_Gameplay
            && string.Equals(finishedDialogueId, DialogueIdNight1Housekeeper, StringComparison.Ordinal))
        {
            if (GameStateManager.Instance != null)
            {
                GameStateManager.Instance.SetPuzzleState(FlagDaNoiChuyenBaQuanGiaDem1, true);
                GameStateManager.Instance.SaveGameProgress();
            }

            return;
        }

        if (CurrentStage == Chapter1Stage.Night1_CauChi_Gameplay
            && string.Equals(finishedDialogueId, DialogueIdNight1VanNguyet, StringComparison.Ordinal))
        {
            if (GameStateManager.Instance != null)
            {
                GameStateManager.Instance.SetPuzzleState(FlagDaNoiChuyenVanNguyetDem1, true);
                GameStateManager.Instance.SaveGameProgress();
            }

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
                    onDark: () =>
                    {
                        TeleportRoomInstantSafe("Ch1_PhongNgu");
                        ApplyAudioForStage(Chapter1Stage.Day4_PhongYTe_Gameplay, playTransitionSfx: true);
                    }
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
                onDark: () =>
                {
                    TeleportRoomInstantSafe("Ch1_PhongNgu");
                    ApplyAudioForStage(Chapter1Stage.Day5_LuQuet, playTransitionSfx: true);
                }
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
                onDark: () =>
                {
                    HideAllRoomsForCutsceneSafe();
                    ApplyAudioForStage(Chapter1Stage.Day6_KetCuc, playTransitionSfx: true);
                }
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

    // ================= ĐIỀU PHỐI ÂM THANH TẬP TRUNG (CHƠI MỚI + LOAD SAVE) =================

    /// <summary>
    /// Điều phối tập trung BGM, Ambience và SFX chuyển cảnh theo từng mốc Chương 1 bằng hằng số AudioKeys (chống sai chính tả).
    /// Dùng chung cho cả luồng Chơi mới (playTransitionSfx = true tại mốc chuyển) lẫn Load Save (playTransitionSfx = false trong Start/Resume)
    /// để tải Save ở bất kỳ ngày nào cũng tự động phát đúng nhạc nền và tiếng mưa/môi trường của ngày đó.
    /// </summary>
    private void ApplyAudioForStage(Chapter1Stage stage, bool playTransitionSfx = false)
    {
        if (AudioManager.Instance == null)
        {
            return;
        }

        StopDelayedSfxCoroutine();

        switch (stage)
        {
            case Chapter1Stage.NotStarted:
            case Chapter1Stage.Day1_TramDungChan:
            case Chapter1Stage.Day1_DenHomestay:
                // Toàn bộ Ngày 1 (Trạm dừng chân -> Đèo Mệnh Khư -> gặp Bà quản gia nhận phòng): trời chưa mưa, tắt hẳn Ambience
                AudioManager.Instance.PlayBGM(AudioKeys.BGM_Mansion_Calm);
                AudioManager.Instance.StopAmbience(0.6f);
                AudioManager.Instance.SetAmbienceSceneScale(1f, 0f);
                break;

            case Chapter1Stage.Night1_CauChi_Gameplay:
            {
                // Khôi phục Save giữa Đêm 1: nếu đã sửa cầu chì (DaSuaCauChi) thì giữ BGM_Mansion_Calm + AMB_Rain_Heavy;
                // nếu chưa sửa điện thì phát BGM_Mansion_Tension + AMB_Rain_Heavy (kèm cúp điện/sấm lúc mới chuyển vào Đêm 1)
                bool hasFixedPower = HasFixedFuseBoxNight1();
                AudioManager.Instance.PlayBGM(hasFixedPower ? AudioKeys.BGM_Mansion_Calm : AudioKeys.BGM_Mansion_Tension);
                AudioManager.Instance.PlayAmbience(AudioKeys.AMB_Rain_Heavy);
                AudioManager.Instance.SetAmbienceSceneScale(1f, 0.5f);
                if (playTransitionSfx && !hasFixedPower)
                {
                    PlaySfxSafe(AudioKeys.SFX_Power_Out);
                    PlayDelayedSfx(AudioKeys.SFX_Thunder, Night1ThunderDelaySeconds);
                }
                break;
            }

            case Chapter1Stage.Day2_3_KhamPha_Gameplay:
            {
                // Nếu Load Save đang đứng sẵn trong Phòng Cô Chủ ở Ngày 2 thì bật thẳng nhạc căng thẳng
                bool inOwnerRoom = RoomTransitionManager.Instance != null
                                   && string.Equals(RoomTransitionManager.Instance.CurrentRoomId, OwnerRoomId, StringComparison.OrdinalIgnoreCase);
                AudioManager.Instance.PlayBGM(inOwnerRoom ? AudioKeys.BGM_Mansion_Tension : AudioKeys.BGM_Mansion_Calm);
                AudioManager.Instance.PlayAmbience(AudioKeys.AMB_Mansion_Silent);
                AudioManager.Instance.SetAmbienceSceneScale(1f, 0.5f);
                break;
            }

            case Chapter1Stage.Day4_PhongYTe_Gameplay:
                AudioManager.Instance.PlayBGM(AudioKeys.BGM_Mansion_Tension);
                AudioManager.Instance.PlayAmbience(AudioKeys.AMB_Rain_Light);
                AudioManager.Instance.SetAmbienceSceneScale(1f, 0.5f);
                break;

            case Chapter1Stage.Day5_LuQuet:
                // Đêm Ngày 5 lũ quét: khôi phục scale Ambience 1.0 và phát tiếng lũ quét kèm sấm sét
                AudioManager.Instance.PlayBGM(AudioKeys.BGM_Flood_Panic);
                AudioManager.Instance.PlayAmbience(AudioKeys.AMB_Rain_Heavy);
                AudioManager.Instance.SetAmbienceSceneScale(1f, 0.5f);
                if (playTransitionSfx)
                {
                    PlaySfxSafe(AudioKeys.SFX_FlashFlood);
                    PlayDelayedSfx(AudioKeys.SFX_Thunder, Day5ThunderDelaySeconds);
                }
                break;

            case Chapter1Stage.Day6_KetCuc:
            case Chapter1Stage.Completed:
                AudioManager.Instance.PlayBGM(AudioKeys.BGM_Epilogue);
                AudioManager.Instance.PlayAmbience(AudioKeys.AMB_Stream_Morning);
                AudioManager.Instance.SetAmbienceSceneScale(1f, 0.5f);
                break;
        }
    }

    private void HandleDialogueStarted(string startedDialogueId)
    {
        if (CurrentStage != Chapter1Stage.Day1_DenHomestay || string.IsNullOrEmpty(startedDialogueId))
        {
            return;
        }

        // Khoảnh khắc bước vào sảnh Homestay gặp Bà quản gia: chỉ giữ điểm nhấn tiếng mở cửa (chưa có mưa trước Đêm 1)
        if (string.Equals(startedDialogueId, DialogueIdGapQuanGia, StringComparison.Ordinal))
        {
            PlaySfxSafe(AudioKeys.SFX_Door_Open);
        }
    }

    private void HandleFuseBoxSolved()
    {
        if (GameStateManager.Instance != null)
        {
            GameStateManager.Instance.SetPuzzleState(FlagDaSuaCauChi, true);
            GameStateManager.Instance.SetPuzzleState(FlagDaNoiCauChiLegacy, true);
            GameStateManager.Instance.SaveGameProgress();
        }

        if (CurrentStage == Chapter1Stage.NotStarted || CurrentStage == Chapter1Stage.Day1_DenHomestay)
        {
            CurrentStage = Chapter1Stage.Night1_CauChi_Gameplay;
        }

        // Sau khi nối xong cầu chì: phát SFX_Power_On, chuyển mượt BGM sang Calm và GIỮ NGUYÊN AMB_Rain_Heavy
        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.PlaySFX(AudioKeys.SFX_Power_On);
            AudioManager.Instance.PlayBGM(AudioKeys.BGM_Mansion_Calm);
            AudioManager.Instance.PlayAmbience(AudioKeys.AMB_Rain_Heavy);
            AudioManager.Instance.SetAmbienceSceneScale(1f, 0.5f);
        }

        // Hiện câu thoại ngắn của Main nhắc quay về Phòng Ngủ kiểm tra Vân Nguyệt và nghỉ ngơi
        StartInlineDialogueSafe(Night1FuseFixedSequence);
    }

    private void HandleRoomChanged(string roomId, string spawnPointId)
    {
        if (string.IsNullOrEmpty(roomId))
        {
            return;
        }

        // Chống Race Condition Execution Order nếu GameStateManager nạp file Save sau Chapter1Director.Start()
        Chapter1Stage resolvedStage = ResolveCurrentStageFromState();
        if (CurrentStage == Chapter1Stage.NotStarted && resolvedStage != Chapter1Stage.NotStarted)
        {
            CurrentStage = resolvedStage;
            ApplyAudioForStage(CurrentStage, playTransitionSfx: false);
        }

        // Tự động kích hoạt 2 hội thoại trên đường về sau khi sửa cầu chì Đêm 1:
        // 1) Bước vào Sảnh Chính (phòng bắt buộc đi qua từ Phòng Kho về Phòng Ngủ) -> gặp Bà quản gia bàn thời tiết
        // 2) Bước vào Phòng Ngủ -> trò chuyện với Vân Nguyệt trước khi đi ngủ
        if (CurrentStage == Chapter1Stage.Night1_CauChi_Gameplay
            && HasFixedFuseBoxNight1()
            && !IsNight1Completed())
        {
            TryTriggerNight1ReturnDialogueForRoom(roomId);
            return;
        }

        // Chuyển sắc thái BGM mượt khi bước vào Phòng Cô Chủ / quay ra Hành Lang ở Ngày 2
        if (CurrentStage != Chapter1Stage.Day2_3_KhamPha_Gameplay || AudioManager.Instance == null)
        {
            return;
        }

        if (string.Equals(roomId, OwnerRoomId, StringComparison.OrdinalIgnoreCase))
        {
            AudioManager.Instance.PlayBGM(AudioKeys.BGM_Mansion_Tension);
        }
        else if (string.Equals(roomId, HallwayRoomId, StringComparison.OrdinalIgnoreCase))
        {
            AudioManager.Instance.PlayBGM(AudioKeys.BGM_Mansion_Calm);
        }
    }

    private void TryTriggerNight1ReturnDialogueForCurrentRoom()
    {
        if (CurrentStage != Chapter1Stage.Night1_CauChi_Gameplay
            || !HasFixedFuseBoxNight1()
            || IsNight1Completed()
            || RoomTransitionManager.Instance == null)
        {
            return;
        }

        TryTriggerNight1ReturnDialogueForRoom(RoomTransitionManager.Instance.CurrentRoomId);
    }

    private void TryTriggerNight1ReturnDialogueForRoom(string roomId)
    {
        if (string.IsNullOrEmpty(roomId))
        {
            return;
        }

        if (string.Equals(roomId, MainHallRoomId, StringComparison.OrdinalIgnoreCase)
            && !HasTalkedToHousekeeperNight1())
        {
            QueueInlineDialogueAfterRoomFade(Night1HousekeeperSequence);
            return;
        }

        if (string.Equals(roomId, BedroomRoomId, StringComparison.OrdinalIgnoreCase)
            && !HasTalkedToVanNguyetNight1())
        {
            QueueInlineDialogueAfterRoomFade(Night1VanNguyetSequence);
        }
    }

    private void QueueInlineDialogueAfterRoomFade(DialogueSequence sequence)
    {
        if (sequence == null)
        {
            return;
        }

        StopPendingRoomDialogueCoroutine();

        if (RoomTransitionManager.Instance != null && RoomTransitionManager.Instance.IsTransitioning)
        {
            _pendingRoomDialogueCoroutine = StartCoroutine(WaitRoomFadeThenStartDialogueRoutine(sequence));
            return;
        }

        StartInlineDialogueSafe(sequence);
    }

    private IEnumerator WaitRoomFadeThenStartDialogueRoutine(DialogueSequence sequence)
    {
        try
        {
            // Chờ màn đen chuyển phòng sáng hẳn rồi mới mở thoại để tránh khung thoại hiện đè lúc màn hình đang đen (0 GC)
            while (RoomTransitionManager.Instance != null && RoomTransitionManager.Instance.IsTransitioning)
            {
                yield return null;
            }

            if (CurrentStage == Chapter1Stage.Night1_CauChi_Gameplay && !IsNight1Completed())
            {
                StartInlineDialogueSafe(sequence);
            }
        }
        finally
        {
            _pendingRoomDialogueCoroutine = null;
        }
    }

    private void StopPendingRoomDialogueCoroutine()
    {
        if (_pendingRoomDialogueCoroutine != null)
        {
            StopCoroutine(_pendingRoomDialogueCoroutine);
            _pendingRoomDialogueCoroutine = null;
        }
    }

    private static void StartInlineDialogueSafe(DialogueSequence sequence)
    {
        if (DialogueManager.Instance == null || sequence == null)
        {
            return;
        }

        DialogueManager.Instance.StartInlineDialogue(sequence);
    }

    private static void PlaySfxSafe(string sfxKey)
    {
        if (AudioManager.Instance != null && !string.IsNullOrEmpty(sfxKey))
        {
            AudioManager.Instance.PlaySFX(sfxKey);
        }
    }

    private void PlayDelayedSfx(string sfxKey, float delaySeconds)
    {
        if (string.IsNullOrEmpty(sfxKey))
        {
            return;
        }

        StopDelayedSfxCoroutine();
        _delayedSfxCoroutine = StartCoroutine(PlayDelayedSfxRoutine(sfxKey, delaySeconds));
    }

    private IEnumerator PlayDelayedSfxRoutine(string sfxKey, float delaySeconds)
    {
        // Đếm bằng Time.unscaledDeltaTime thay vì new WaitForSeconds() để không sinh rác GC
        float elapsed = 0f;
        try
        {
            while (elapsed < delaySeconds)
            {
                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }

            PlaySfxSafe(sfxKey);
        }
        finally
        {
            _delayedSfxCoroutine = null;
        }
    }

    private void StopDelayedSfxCoroutine()
    {
        if (_delayedSfxCoroutine != null)
        {
            StopCoroutine(_delayedSfxCoroutine);
            _delayedSfxCoroutine = null;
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
            _subscribedDialogueManager.OnDialogueStarted += HandleDialogueStarted;
            _subscribedDialogueManager.OnDialogueSequenceEnded += HandleDialogueEnded;
        }
    }

    private void UnsubscribeDialogueEvents()
    {
        if (_subscribedDialogueManager != null)
        {
            _subscribedDialogueManager.OnDialogueStarted -= HandleDialogueStarted;
            _subscribedDialogueManager.OnDialogueSequenceEnded -= HandleDialogueEnded;
            _subscribedDialogueManager = null;
        }
    }

    private void TrySubscribeRoomEvents()
    {
        if (_subscribedRoomTransitionManager == null && RoomTransitionManager.Instance != null)
        {
            _subscribedRoomTransitionManager = RoomTransitionManager.Instance;
            _subscribedRoomTransitionManager.OnRoomChanged += HandleRoomChanged;
        }
    }

    private void UnsubscribeRoomEvents()
    {
        if (_subscribedRoomTransitionManager != null)
        {
            _subscribedRoomTransitionManager.OnRoomChanged -= HandleRoomChanged;
            _subscribedRoomTransitionManager = null;
        }
    }

    private void TrySubscribeFuseBoxEvents()
    {
        if (_subscribedFuseBoxController == null && FuseBoxUIController.Instance != null)
        {
            _subscribedFuseBoxController = FuseBoxUIController.Instance;
            _subscribedFuseBoxController.OnFuseBoxSolved += HandleFuseBoxSolved;
        }
    }

    private void UnsubscribeFuseBoxEvents()
    {
        if (_subscribedFuseBoxController != null)
        {
            _subscribedFuseBoxController.OnFuseBoxSolved -= HandleFuseBoxSolved;
            _subscribedFuseBoxController = null;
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
        ApplyAudioForStage(CurrentStage, playTransitionSfx: true);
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
        ApplyAudioForStage(CurrentStage, playTransitionSfx: false);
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
        ApplyAudioForStage(CurrentStage, playTransitionSfx: false);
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
        ShowCardThenDialogue(
            "SÁNG NGÀY 6",
            "Bên bờ suối",
            scene06File,
            "ngay_6_tinh_day",
            onDark: () =>
            {
                HideAllRoomsForCutsceneSafe();
                ApplyAudioForStage(Chapter1Stage.Day6_KetCuc, playTransitionSfx: true);
            }
        );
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
        TrySubscribeRoomEvents();
        TrySubscribeFuseBoxEvents();
        return true;
    }
#endif
}
