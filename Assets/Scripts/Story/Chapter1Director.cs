using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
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
    Day5_SoTan_Gameplay,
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
    private const string FlagThucTinhBenhVien = "Thuc_Tinh_Benh_Vien";
    private const string FlagHoanThanhGame = "Hoan_Thanh_Game";
    private const string FlagKichHoatCredit = "Kich_Hoat_Credit";

    // Hai cờ phân nhánh Sáng Ngày 6 quyết định Ending Chương 1 (public const dùng chung cho Bước 2 chỉnh ánh sáng Bệnh viện)
    public const string FlagBranchReality = "Ch1_Branch_Reality"; // Nhánh (Bỏ đi) -> Bad Ending
    public const string FlagBranchDream = "Ch1_Branch_Dream";     // Nhánh (Giúp đỡ) -> Open Ending

    // Cờ tạm nội bộ cho 2 nút lựa chọn sau Bad Ending (tự xóa ngay sau khi xử lý)
    private const string FlagBadEndingRetryChoice = "_Ch1_BadEnding_Retry";
    private const string FlagBadEndingReturnMenu = "_Ch1_BadEnding_MainMenu";

    // Danh sách toàn bộ cờ hậu phân nhánh Sáng Ngày 6 cần dọn sạch khi bấm [Quay lại thời điểm lựa chọn]
    private static readonly string[] Day6PostChoiceFlagsToClear =
    {
        FlagBranchReality,
        FlagBranchDream,
        FlagThucTinhBenhVien,
        FlagHoanThanhGame,
        FlagKichHoatCredit,
        FlagBadEndingRetryChoice,
        FlagBadEndingReturnMenu,
        "Nhanh_A_Bo_Mac_Co_Be",
        "Nhanh_B_Giup_Do_Co_Be"
    };

    // ID các phân đoạn hội thoại Ngày 6 trong Scene06_KetCuc.json
    private const string DialogueIdDay6Start = "ngay_6_tinh_day";
    private const string DialogueIdBranchReality = "nhanh_a_hien_thuc";
    private const string DialogueIdBranchDream = "nhanh_b_tinh_mong";
    private const string DialogueIdHospitalReality = "benh_vien_hien_thuc";
    private const string DialogueIdHospitalDream = "benh_vien_tinh_giac";
    private const string DialogueIdEpilogueBad = "epilogue_bad";
    private const string DialogueIdEpilogueOpen = "epilogue_open";
    private const string DialogueIdBadEndingMenu = "bad_ending_action_menu";

    // Các cờ Soft-Gating & Dẫn đường Đêm 1 + Manh mối Phòng Y Tế (KHÔNG chèn phần tử vào enum Chapter1Stage để tương thích 100% file Save cũ)
    public const string FlagEscortingVanNguyet = "Ch1_EscortingVanNguyet";
    public const string FlagEscortedVanNguyet = "Ch1_EscortedVanNguyet";
    public const string FlagFoundMedicineClue = "Ch1_FoundMedicineClue";
    public const string FlagDaSuaCauChi = "DaSuaCauChi";
    public const string FlagDaNoiChuyenBaQuanGiaDem1 = "DaNoiChuyenBaQuanGiaDem1";
    public const string FlagDaNoiChuyenVanNguyetDem1 = "DaNoiChuyenVanNguyetDem1";
    public const string FlagDaHoanThanhDem1 = "DaHoanThanhDem1";
    private const string FlagDaNoiCauChiLegacy = FuseBoxUIController.SolvedFlagId; // "Da_Noi_Cau_Chi" tương thích Save cũ

    // Các cờ cho phân đoạn chuyển nhịp Ngày 3 — Cô lập (tương thích ngược: Save cũ đã có Bat_Dau_Tim_Thuoc sẽ bỏ qua hoàn toàn)
    public const string FlagBatDauNgay3 = "Bat_Dau_Ngay_3";
    public const string FlagDaKiemTraTiengDongNgay3 = "Da_Kiem_Tra_Tieng_Dong_Ngay_3";

    // Các cờ cho ải giải đố Ban ngày Ngày 5 — Khôi phục Radio & Chuẩn bị sơ tán
    public const string FlagDaLapPinRadio = "Da_Lap_Pin_Radio";
    public const string FlagDaLapAngTenRadio = "Da_Lap_AngTen_Radio";
    public const string FlagDaSuaRadioNgay5 = "Da_Sua_Radio_Ngay_5";
    public const string FlagDaTroChuyenVanNguyetNgay5 = "Da_Tro_Chuyen_Van_Nguyet_Ngay_5";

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

    private const string DialogueIdPrologueTramDungChan = "prologue_tram_dung_chan";
    private const string DialogueIdGapQuanGia = "gap_quan_gia";
    private const string DialogueIdNight1FuseFixed = "night1_sua_cau_chi_xong";
    private const string DialogueIdNight1LockedDoor = "night1_cua_khoa_mem";
    private const string DialogueIdNight1BedNeedPower = "night1_giuong_chua_sua_dien";
    private const string DialogueIdNight1Housekeeper = "night1_ba_quan_gia_thoi_tiet";
    private const string DialogueIdNight1VanNguyet = "night1_van_nguyet_phong_ngu";
    private const string DialogueIdNight1EscortOffer = "night1_escort_van_nguyet_offer";
    private const string DialogueIdNight1EscortArrived = "night1_escort_van_nguyet_arrived";
    private const string DialogueIdNight1NeedEscortFuseBox = "night1_can_dan_van_nguyet_truoc";
    private const string DialogueIdDay3Start = "ngay_3_bat_dau";
    private const string DialogueIdDay3CheckHall = "ngay_3_kiem_tra_sanh";
    private const string DialogueIdDay5MorningStart = "ngay_5_chuan_bi_so_tan";
    private const string DialogueIdDay5AfterRadioSolved = "ngay_5_sau_sua_radio";
    private const string DialogueIdDay5BedroomBeforeFlood = "ngay_5_phong_ngu_truoc_lu";
    private const string FloodCutsceneFileName = "Cutscene_01_Flood.mp4";
    private const string HospitalWakeupCutsceneFileName = "Cutscene_02_HospitalWakeup.mp4";
    private const string Chapter2TeaserCutsceneFileName = "Cutscene_03_Chapter2Teaser.mp4";
    private const float Night1ThunderDelaySeconds = 0.75f;
    private const float Day5ThunderDelaySeconds = 0.85f;

    // Cache sẵn 3 nhịp dẫn chuyện Prologue Phần 1 & 4 câu thoại mở màn Phần 2 tại Trạm dừng chân (static readonly, 0-GC)
    private static readonly string[] PrologueStoryCardBeats =
    {
        "Chỉ còn một tuần nữa là đến ngày cưới. Trước khi chính thức về chung một nhà, tôi tự tay lên kế hoạch cho một chuyến đi năm ngày cùng Vân Nguyệt — vị hôn thê của mình — để hai đứa kịp ngắm một đêm trăng tròn trọn vẹn trên Đồi Mộng Mơ.",
        "Trên mạng, người ta ca tụng nơi này là điểm ngắm trăng đẹp nhất vùng. Vậy mà càng tiến sát chân núi, mây đen càng kéo về nặng trĩu, che khuất cả vầng trăng vốn phải sáng rực đêm nay.",
        "Đèo Mệnh Khư — con đường dốc hẹp duy nhất dẫn lên đồi — không cho phép ô tô đi qua. Chúng tôi buộc phải ghé Trạm dừng chân Mộng Mơ để gửi xe, thuê xe máy băng qua đèo sang khu biệt thự nghỉ dưỡng phía bên kia trước khi cơn bão ập xuống."
    };

    private static readonly DialogueSequence PrologueOpeningDialogueSequence = new DialogueSequence
    {
        dialogueID = DialogueIdPrologueTramDungChan,
        lines = new List<DialogueLine>
        {
            new DialogueLine
            {
                speaker = "Vân Nguyệt",
                text = "Anh ơi... mây kéo đen kịt cả rồi, gió cũng lạnh nữa. Em thấy trong lòng bất an sao ấy, hay là mình quay về thành phố đi anh?",
                portrait = "VanNguyet_LoLang"
            },
            new DialogueLine
            {
                speaker = "{playerName}",
                text = "Đừng lo quá, thời tiết vùng núi hay thay đổi thất thường vậy thôi. Anh đã chuẩn bị cho chuyến đi này cả tháng trời rồi, lặn lội tới tận đây chẳng lẽ lại quay đầu?",
                portrait = "Main_BinhThuong"
            },
            new DialogueLine
            {
                speaker = "Vân Nguyệt",
                text = "Nhưng con đèo phía trước nhìn hẹp và vắng quá...",
                portrait = "VanNguyet_LoLang"
            },
            new DialogueLine
            {
                speaker = "{playerName}",
                text = "Có anh cầm lái mà, tin anh đi. Gửi ô tô ở đây rồi mình thuê xe máy sang homestay bên kia nghỉ sớm, mai trời quang là ngắm trăng đẹp ngay thôi.",
                portrait = "Main_TuTin"
            }
        }
    };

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

    // Cache sẵn 3 hội thoại luồng dẫn Vân Nguyệt về Phòng Ngủ Đêm cúp điện (static readonly, 0-GC)
    private static readonly DialogueSequence Night1EscortOfferSequence = new DialogueSequence
    {
        dialogueID = DialogueIdNight1EscortOffer,
        lines = new List<DialogueLine>
        {
            new DialogueLine
            {
                speaker = "Vân Nguyệt",
                text = "Anh ơi... cả biệt thự tối om thế này, em đứng đây một mình thấy lạnh sống lưng quá...",
                portrait = "VanNguyet_SoHai"
            },
            new DialogueLine
            {
                speaker = "{playerName}",
                text = "Đừng sợ, đi sát ngay sau lưng anh nhé. Anh soi đèn pin đưa em về Phòng Ngủ nghỉ trước cho an toàn, rồi anh sang Phòng Kho sửa cầu chì sau.",
                portrait = "Main_BinhThuong"
            },
            new DialogueLine
            {
                speaker = "Vân Nguyệt",
                text = "Ừ... anh đi chậm thôi nhé, đừng để lạc nhau.",
                portrait = "VanNguyet_LoLang"
            }
        }
    };

    private static readonly DialogueSequence Night1EscortArrivedSequence = new DialogueSequence
    {
        dialogueID = DialogueIdNight1EscortArrived,
        lines = new List<DialogueLine>
        {
            new DialogueLine
            {
                speaker = "{playerName}",
                text = "Về tới phòng rồi. Em cứ ở yên trong này nghỉ ngơi nhé, đừng ra ngoài hành lang lúc trời còn tối.",
                portrait = "Main_BinhThuong"
            },
            new DialogueLine
            {
                speaker = "Vân Nguyệt",
                text = "Anh nhớ cẩn thận đấy... Phòng kho ở cuối hành lang nghe gió rít ghê lắm. Sửa xong cầu chì anh quay về ngay nhé.",
                portrait = "VanNguyet_LoLang"
            },
            new DialogueLine
            {
                speaker = "{playerName}",
                text = "Yên tâm, anh đi kiểm tra hộp cầu chì rồi về với em ngay.",
                portrait = "Main_TuTin"
            }
        }
    };

    private static readonly DialogueSequence Night1NeedEscortFuseBoxSequence = new DialogueSequence
    {
        dialogueID = DialogueIdNight1NeedEscortFuseBox,
        lines = new List<DialogueLine>
        {
            new DialogueLine
            {
                speaker = "{playerName}",
                text = "Trời tối quá, mình phải đưa Vân Nguyệt về phòng nghỉ trước rồi mới đi sửa cầu chì được.",
                portrait = "Main_LoLang"
            }
        }
    };

    // Cache sẵn menu 2 lựa chọn sau BAD ENDING — MỘNG TÀN (tái sử dụng hệ thống Choice của DialogueManager, 0 GC, không tạo Canvas mới)
    private static readonly DialogueSequence BadEndingChoiceMenuSequence = new DialogueSequence
    {
        dialogueID = DialogueIdBadEndingMenu,
        lines = new List<DialogueLine>
        {
            new DialogueLine
            {
                speaker = "",
                text = "[BAD ENDING — MỘNG TÀN]\nMọi thứ đã khép lại trong hối tiếc... Bạn muốn quay lại thời điểm lựa chọn bên bờ suối Sáng Ngày 6 không?",
                portrait = "",
                clearStage = true
            }
        },
        choices = new List<DialogueChoice>
        {
            new DialogueChoice
            {
                choiceText = "Quay lại thời điểm lựa chọn",
                nextDialogueID = "",
                requiredPuzzleState = "",
                setPuzzleState = FlagBadEndingRetryChoice
            },
            new DialogueChoice
            {
                choiceText = "Về Màn hình chính",
                nextDialogueID = "",
                requiredPuzzleState = "",
                setPuzzleState = FlagBadEndingReturnMenu
            }
        }
    };

    // Thoại mở đầu Ban ngày Ngày 5 tại Phòng Ngủ (sau Story Card "NGÀY 5 — Chuẩn bị sơ tán")
    private static readonly DialogueSequence Day5MorningPreparationSequence = new DialogueSequence
    {
        dialogueID = DialogueIdDay5MorningStart,
        lines = new List<DialogueLine>
        {
            new DialogueLine
            {
                speaker = "",
                text = "[Sáng Ngày 5: Cơn sốt của Vân Nguyệt đã hạ, nhưng mưa bão ngoài đồi vẫn không ngớt và điện thoại hoàn toàn mất sóng.]",
                portrait = ""
            },
            new DialogueLine
            {
                speaker = "Vân Nguyệt",
                text = "Em thấy đỡ hơn nhiều rồi anh ạ... Nhưng mưa ngoài kia vẫn lớn quá, không biết dưới chân đồi có đội cứu hộ nào lên không...",
                portrait = "VanNguyet_BinhThuong"
            },
            new DialogueLine
            {
                speaker = "{playerName}",
                text = "Em cứ nghỉ ngơi ở đây nhé. Anh nhớ ở Sảnh chính có một chiếc radio cũ, để anh ra kiểm tra sửa nó xem có dò được tin cứu hộ hay cảnh báo thời tiết không.",
                portrait = "Main_KienQuyet"
            }
        },
        choices = new List<DialogueChoice>()
    };

    // Thoại chuyển tiếp ngay sau khi hoàn thành dò sóng Radio ở Sảnh chính -> vào Đêm Ngày 5 lũ quét
    private static readonly DialogueSequence Day5AfterRadioSolvedSequence = new DialogueSequence
    {
        dialogueID = DialogueIdDay5AfterRadioSolved,
        lines = new List<DialogueLine>
        {
            new DialogueLine
            {
                speaker = "{playerName}",
                text = "Tín hiệu vẫn chập chờn vì mây bão dày đặc... Mình cứ để radio bật chế độ chờ rồi quay về bên Nguyệt.",
                portrait = "Main_LoLang"
            }
        },
        choices = new List<DialogueChoice>()
    };

    private static readonly DialogueSequence Day5BedroomBeforeFloodSequence = new DialogueSequence
    {
        dialogueID = DialogueIdDay5BedroomBeforeFlood,
        setPuzzleStateOnEnd = FlagDaTroChuyenVanNguyetNgay5,
        lines = new List<DialogueLine>
        {
            new DialogueLine
            {
                speaker = "{playerName}",
                text = "Anh vừa thay pin và nối lại ăng-ten cho chiếc radio cũ ngoài sảnh rồi. Mây bão dày quá nên sóng còn chập chờn, anh đã bật sẵn chế độ chờ tín hiệu cứu hộ.",
                portrait = "Main_BinhThuong"
            },
            new DialogueLine
            {
                speaker = "Vân Nguyệt",
                text = "Anh sửa xong rồi à... Nghe vậy em cũng thấy nhẹ lòng hơn một chút. Cả ngày nay anh chạy ngược xuôi khắp nhà chắc mệt lắm rồi.",
                portrait = "VanNguyet_BinhThuong"
            },
            new DialogueLine
            {
                speaker = "{playerName}",
                text = "Anh không sao đâu, miễn em thấy đỡ hơn là được. Trời bên ngoài lại sập tối rồi, gió rít nghe còn dữ hơn ban chiều...",
                portrait = "Main_LoLang"
            },
            new DialogueLine
            {
                speaker = "Vân Nguyệt",
                text = "Ừ... cơn sốt của em hạ hẳn rồi nhưng người vẫn hơi rã rời. Anh lại đây nghỉ một lát đi, có tín hiệu radio thì mình sẽ nghe thấy ngay thôi.",
                portrait = "VanNguyet_LoLang"
            },
            new DialogueLine
            {
                speaker = "{playerName}",
                text = "Được rồi, anh ở ngay đây với em. Đêm nay mình cố chợp mắt lấy sức, sáng mai có tin cứu hộ là rời khỏi đây ngay.",
                portrait = "Main_BinhThuong"
            }
        },
        choices = new List<DialogueChoice>()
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

    [Tooltip("Tên Scene After-Credit trong Build Settings để chuyển sang sau khi hoàn thành Ending Chương 1.")]
    [SerializeField] private string creditsSceneName = CreditsContext.CreditsSceneName;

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

    [Header("Phòng ngoại cảnh thuần hội thoại (Scene 01, Đèo Mệnh Khư & Scene 06)")]
    [Tooltip("Mã RoomId của phòng ngoại cảnh Trạm dừng chân (dùng cho Scene 01 mở đầu).")]
    [SerializeField] private string tramDungChanRoomId = "Ch1_TramDungChan";

    [Tooltip("Mã RoomId của phòng ngoại cảnh Đèo Mệnh Khư (dùng cho đoạn check-in, cuộc gọi Hoa và mất sóng trên đèo).")]
    [SerializeField] private string deoMenhKhuRoomId = "Ch1_DeoMenhKhu";

    [Tooltip("Mã RoomId của phòng ngoại cảnh Bờ suối sáng sớm (dùng cho Scene 06 kết cục).")]
    [SerializeField] private string boSuoiRoomId = "Ch1_BoSuoi";

    [Tooltip("Mã RoomId của phòng bệnh viện kết thúc Chương 1 (dùng cho phân đoạn tỉnh dậy gặp Hoa).")]
    [SerializeField] private string phongBenhVienRoomId = "Ch1_PhongBenhVien";

    [Header("Dẫn đường Vân Nguyệt (Đêm cúp điện)")]
    [Tooltip("EscortFollowerController của VanNguyet_EscortFollower dùng để bám theo MainCharacter qua các phòng.")]
    [SerializeField] private EscortFollowerController escortFollower;

    [Tooltip("Danh sách NpcStoryVisibility của các bản tĩnh Vân Nguyệt (Sảnh Chính & Phòng Ngủ) để đồng bộ ẩn/hiện 0-GC.")]
    [SerializeField] private NpcStoryVisibility[] staticVanNguyetVisibilities;

    [Header("Manh mối Phòng Y Tế (Ngày 4 - Hộp đèn soi phim)")]
    [Tooltip("LightboxClueUIController để lắng nghe sự kiện OnClueSolved và bật cờ Ch1_FoundMedicineClue. Để trống sẽ dùng LightboxClueUIController.Instance.")]
    [SerializeField] private LightboxClueUIController lightboxClueController;

    [Header("Hậu kỳ URP 2D (Detention Atmosphere)")]
    [Tooltip("AtmospherePostProcessController điều khiển Vignette/FilmGrain/ColorAdjustments khi cúp điện & đóng cầu chì. Để trống sẽ dùng Instance.")]
    [SerializeField] private AtmospherePostProcessController atmospherePostProcess;

    [Tooltip("AtmosphericDustController ẩn sạch hạt bụi 2D khi chuyển sang màn hình đen Bad Ending. Để trống sẽ dùng Instance.")]
    [SerializeField] private AtmosphericDustController atmosphericDust;

    // Tông màu & cường độ Global Light 2D tạo tương phản cảm xúc giữa 2 nhánh Ending tại Phòng Bệnh Viện
    private static readonly Color BadEndingHospitalLightColor = new Color(0.48235294f, 0.57254905f, 0.65882355f, 1f);  // #7B92A8 (xanh xám lạnh u ám)
    private const float BadEndingHospitalLightIntensity = 0.78f;
    private static readonly Color OpenEndingHospitalLightColor = new Color(0.91764706f, 0.8784314f, 0.8000000f, 1f);  // #EAE0CC (sáng ấm dịu qua rèm)
    private const float OpenEndingHospitalLightIntensity = 0.95f;

    // VideoCutsceneCanvas vẫn được giữ nguyên trong Scene để dành riêng cho Đêm 5 (sạt lở/chạy lũ) và cảnh Ký ức vụn vỡ ở bệnh viện.

    private DialogueManager _subscribedDialogueManager;
    private RoomTransitionManager _subscribedRoomTransitionManager;
    private FuseBoxUIController _subscribedFuseBoxController;
    private LightboxClueUIController _subscribedLightboxController;
    private GameStateManager _subscribedGameStateManager;
    private PlayerController _cachedPlayerController;
    private SpriteRenderer[] _cachedPlayerRenderers;
    private Light2D _cachedGlobalLight2D;
    private bool _hasSavedDefaultGlobalLight;
    private Color _defaultGlobalLightColor = Color.white;
    private float _defaultGlobalLightIntensity = 1f;
    private bool _hasAttemptedPlayerCache;
    private bool _hasStartedDay6Resume;
    private Coroutine _delayedSfxCoroutine;
    private Coroutine _pendingRoomDialogueCoroutine;
    private Coroutine _backdropFadeCoroutine;
    private Canvas _cutsceneBackdropCanvas;
    private Image _cutsceneBackdropImage;
    private SpriteRenderer[] _cachedBedroomNpcRenderers;
    private bool _hasAttemptedNpcCache;
    private bool _worldCharactersHiddenForCutscene;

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
        TrySubscribeLightboxEvents();
        TrySubscribeGameStateEvents();
    }

    private void Start()
    {
        // Đăng ký dự phòng trong Start() đề phòng OnEnable chạy trước Awake() của các Manager khác
        TrySubscribeDialogueEvents();
        TrySubscribeRoomEvents();
        TrySubscribeFuseBoxEvents();
        TrySubscribeLightboxEvents();
        TrySubscribeGameStateEvents();

        CurrentStage = ResolveCurrentStageFromState();

        if (autoStartStoryOnSceneLoad)
        {
            // Chống lặp cắt cảnh khi Load Save:
            // - Nếu tiến độ là NotStarted (Chơi mới) -> tự động chạy mở đầu Scene01_TramDungChan / "tram_dung_chan_start".
            // - Nếu đang Load Save giữa chừng (Night1, Day2_3, Day4, Day5, Day6...) -> CHỈ đồng bộ CurrentStage & âm thanh, KHÔNG phát lại mở đầu.
            if (CurrentStage == Chapter1Stage.NotStarted)
            {
                StartNewGamePrologueOrDay1Intro();
            }
            else if (CurrentStage == Chapter1Stage.Day6_KetCuc || CurrentStage == Chapter1Stage.Completed)
            {
                // Khôi phục sạch trạng thái khi quay lại điểm rẽ nhánh (hoặc tự giải cứu nếu còn cờ Completed cũ)
                if (CurrentStage == Chapter1Stage.Completed)
                {
                    if (GameStateManager.Instance != null)
                    {
                        GameStateManager.Instance.SetPuzzleState(FlagMainBiNgat, true);
                        ResetDay6BranchFlagsForRetry(saveImmediately: false);
                    }
                    CurrentStage = Chapter1Stage.Day6_KetCuc;
                }

                ResetEndingVisualsForCleanResume();
                SyncEscortFollowerStateFromGameState();
                ResumeDay6FromCurrentFlags();
                Debug.Log("[Chapter1Director] Đã khôi phục sạch checkpoint ngay trước điểm rẽ nhánh Sáng Ngày 6 từ file Save.");
            }
            else
            {
                // Bảo đảm khôi phục sạch Time.timeScale & ánh sáng khi tải Save chế độ chơi thường
                ResetEndingVisualsForCleanResume();
                SyncRoomAndPlayerForLoadedStage(CurrentStage);
                ApplyAudioForStage(CurrentStage, playTransitionSfx: false);
                SyncEscortFollowerStateFromGameState();
                TryTriggerNight1ReturnDialogueForCurrentRoom();
                Debug.Log($"[Chapter1Director] Đã đồng bộ mốc Load Save: {CurrentStage} (không phát lại cắt cảnh mở đầu).");
            }
        }
        else
        {
            // Đồng bộ BGM & Ambience đúng mốc hiện tại kể cả khi test tự do hoặc vừa Load Save giữa Đêm 1
            SyncMainCharacterVisibilityForCurrentRoom();
            ApplyAudioForStage(CurrentStage, playTransitionSfx: false);
            SyncEscortFollowerStateFromGameState();
            TryTriggerNight1ReturnDialogueForCurrentRoom();
        }
    }

    private void OnDisable()
    {
        RestoreDefaultGlobalLight();
        StopDelayedSfxCoroutine();
        StopPendingRoomDialogueCoroutine();
        HideCutsceneBackdropImmediate();
        if (_worldCharactersHiddenForCutscene)
        {
            SetWorldCharactersVisualVisible(true);
        }
        UnsubscribeDialogueEvents();
        UnsubscribeRoomEvents();
        UnsubscribeFuseBoxEvents();
        UnsubscribeLightboxEvents();
        UnsubscribeGameStateEvents();
    }

    private void OnDestroy()
    {
        StopDelayedSfxCoroutine();
        StopPendingRoomDialogueCoroutine();
        HideCutsceneBackdropImmediate();
        if (_worldCharactersHiddenForCutscene)
        {
            SetWorldCharactersVisualVisible(true);
        }
        UnsubscribeDialogueEvents();
        UnsubscribeRoomEvents();
        UnsubscribeFuseBoxEvents();
        UnsubscribeLightboxEvents();
        UnsubscribeGameStateEvents();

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
        if (HasStoryFlag(FlagDaTroChuyenVanNguyetNgay5)) return Chapter1Stage.Day5_LuQuet;
        if (HasStoryFlag(FlagVuotQuaNgay4)) return Chapter1Stage.Day5_SoTan_Gameplay;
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

    /// <summary>True khi đang trong trạng thái dẫn Vân Nguyệt về Phòng Ngủ (Ch1_EscortingVanNguyet == true &amp;&amp; !Ch1_EscortedVanNguyet).</summary>
    public bool IsEscortingVanNguyet()
    {
        return HasStoryFlag(FlagEscortingVanNguyet) && !HasStoryFlag(FlagEscortedVanNguyet);
    }

    /// <summary>True khi đã đưa Vân Nguyệt vào Phòng Ngủ và hoàn tất thoại trấn an Đêm cúp điện.</summary>
    public bool HasEscortedVanNguyet()
    {
        return HasStoryFlag(FlagEscortedVanNguyet);
    }

    /// <summary>Kiểm tra hiện tại có đang trong giai đoạn cúp điện Đêm 1 (chưa sửa cầu chì) hay không.</summary>
    public bool IsBlackoutBeforePowerRestored()
    {
        if (PowerOutageLightingController.Instance != null)
        {
            return PowerOutageLightingController.Instance.IsCurrentlyInPowerOutage();
        }

        return CurrentStage == Chapter1Stage.Night1_CauChi_Gameplay
               && !HasFixedFuseBoxNight1()
               && !IsNight1Completed();
    }

    /// <summary>Kiểm tra điều kiện hợp lệ để bắt đầu thoại đề nghị dẫn Vân Nguyệt về Phòng Ngủ trong Đêm cúp điện.</summary>
    public bool CanStartVanNguyetEscort()
    {
        return IsBlackoutBeforePowerRestored()
               && !HasStoryFlag(FlagEscortingVanNguyet)
               && !HasStoryFlag(FlagEscortedVanNguyet);
    }

    /// <summary>Mở thoại đề nghị dẫn Vân Nguyệt về Phòng Ngủ trước cho an toàn; kết thúc thoại sẽ bật EscortFollower.</summary>
    public bool StartVanNguyetEscortOfferDialogue()
    {
        if (!CanStartVanNguyetEscort())
        {
            return false;
        }

        StartInlineDialogueSafe(Night1EscortOfferSequence);
        return true;
    }

    /// <summary>Hiện thoại tự nhủ ngắn chặn Sequence Break tại Hộp cầu chì khi chưa đưa Vân Nguyệt về Phòng Ngủ.</summary>
    public void ShowNight1NeedEscortBeforeFuseBoxDialogue()
    {
        StartInlineDialogueSafe(Night1NeedEscortFuseBoxSequence);
    }

    /// <summary>
    /// Đồng bộ an toàn trạng thái EscortFollower &amp; NPC Vân Nguyệt bản tĩnh từ GameStateManager (dùng cho Start, Load Save &amp; DebugStoryJump).
    /// </summary>
    public void SyncEscortFollowerStateFromGameState()
    {
        Chapter1Stage resolvedStage = ResolveCurrentStageFromState();
        if (resolvedStage != Chapter1Stage.NotStarted)
        {
            CurrentStage = resolvedStage;
        }

        // Tương thích ngược Save cũ / DebugStoryJump nhảy thẳng Ngày 2-4: tự đánh dấu đã đưa Vân Nguyệt về phòng
        if (GameStateManager.Instance != null
            && !HasStoryFlag(FlagEscortingVanNguyet)
            && !HasStoryFlag(FlagEscortedVanNguyet)
            && (HasFixedFuseBoxNight1() || IsNight1Completed() || HasStoryFlag(FlagBatDauTimThuoc) || HasStoryFlag(FlagVuotQuaNgay4)))
        {
            GameStateManager.Instance.SetPuzzleState(FlagEscortedVanNguyet, true);
        }

        EscortFollowerController follower = ResolveEscortFollowerOnce();
        bool isEscorting = IsEscortingVanNguyet();
        bool isEscorted = HasEscortedVanNguyet();

        if (isEscorting)
        {
            RoomNode currentRoom = RoomTransitionManager.Instance != null ? RoomTransitionManager.Instance.CurrentRoom : null;
            if (follower != null)
            {
                follower.SetEscortActive(true, currentRoom);
            }

            RefreshStaticVanNguyetVisibilities();

            // Edge Case Load Save ngay trong Phòng Ngủ khi vẫn còn cờ Ch1_EscortingVanNguyet -> chạy ngay thoại trấn an chống kẹt
            if (currentRoom != null
                && string.Equals(currentRoom.RoomId, BedroomRoomId, StringComparison.OrdinalIgnoreCase)
                && (DialogueManager.Instance == null || !DialogueManager.Instance.IsDialogueActive))
            {
                QueueEscortArrivalDialogueInBedroom();
            }
            return;
        }

        // Trường hợp đã đưa về phòng (Ch1_EscortedVanNguyet == true) hoặc chưa bắt đầu dẫn đường -> luôn đảm bảo follower tắt
        if (follower != null)
        {
            follower.SetEscortActive(false);
        }

        if (isEscorted || !isEscorting)
        {
            RefreshStaticVanNguyetVisibilities();
        }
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
        TrySubscribeLightboxEvents();
        TrySubscribeGameStateEvents();
        CurrentStage = ResolveCurrentStageFromState();
        SyncEscortFollowerStateFromGameState();

        switch (CurrentStage)
        {
            case Chapter1Stage.NotStarted:
                StartNewGamePrologueOrDay1Intro();
                break;

            case Chapter1Stage.Day1_TramDungChan:
                EnterExteriorCutsceneRoom(tramDungChanRoomId);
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
                        // Dịch chuyển sang Sảnh chính, bật lại MainCharacter & chuyển nhạc căng thẳng + cúp điện lúc màn tối
                        EnterInteriorMansionRoom(MainHallRoomId);
                        ApplyAudioForStage(Chapter1Stage.Night1_CauChi_Gameplay, playTransitionSfx: true);
                        ApplyPowerOutagePostProcess(isOutage: true, triggerFlicker: true);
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
                ApplyAudioForStage(CurrentStage, playTransitionSfx: false);
                TryTriggerDay3OrDay4ForCurrentRoom();
                break;

            case Chapter1Stage.Day4_PhongYTe_Gameplay:
                // Người chơi tiếp tục khám phá tự do để tìm thuốc hạ sốt cho Vân Nguyệt
                ApplyAudioForStage(CurrentStage, playTransitionSfx: false);
                break;

            case Chapter1Stage.Day5_SoTan_Gameplay:
                // Người chơi tiếp tục khám phá tự do tìm pin, ăng-ten và sửa chiếc radio cũ ở Sảnh chính
                ApplyAudioForStage(CurrentStage, playTransitionSfx: false);
                break;

            case Chapter1Stage.Day5_LuQuet:
                StartDay5FloodNightSequence();
                break;

            case Chapter1Stage.Day6_KetCuc:
                ResumeDay6FromCurrentFlags();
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

        // Kết thúc 4 câu thoại mở màn (Prologue Phần 2) tại Trạm dừng chân -> đánh dấu hasPlayedPrologue = true,
        // cập nhật Save an toàn, mở khóa điều khiển/ESC và nối tiếp mạch lạc sang cuộc trò chuyện với Ông lão
        if (string.Equals(finishedDialogueId, DialogueIdPrologueTramDungChan, StringComparison.Ordinal))
        {
            if (GameStateManager.Instance != null)
            {
                GameStateManager.Instance.Data.hasPlayedPrologue = true;
                GameStateManager.Instance.SaveGameProgress();
                GameStateManager.Instance.ChangeState(GameState.FreeRoam);
            }

            CurrentStage = Chapter1Stage.Day1_TramDungChan;
            StartDialogueSafe(scene01File, "tram_dung_chan_start");
            return;
        }

        // Kết hợp CẢ CurrentStage + finishedDialogueId để phân tách chính xác "end_scene" trùng tên giữa Scene01 và Scene02
        if (CurrentStage == Chapter1Stage.Day1_TramDungChan
            && string.Equals(finishedDialogueId, "end_scene", StringComparison.Ordinal))
        {
            CurrentStage = Chapter1Stage.Day1_DenHomestay;

            // Thay VideoCutsceneCanvas bằng luồng hội thoại trực tiếp trên nền Ch1_DeoMenhKhu (đủ 3 nhịp:
            // 1. Ông lão cười ma mị tại trạm -> 2. Check-in & cuộc gọi Hoa trên đèo -> 3. Mất sóng & Main cười trêu -> rồi sang Sảnh Chính)
            ShowCardThenDialogue(
                "ĐÈO MỆNH KHƯ",
                "Trên đường lên đồi Mộng Mơ...",
                scene02File,
                "tren_duong_deo",
                onDark: () =>
                {
                    // Chuyển sang phòng ngoại cảnh Đèo Mệnh Khư (ẩn MainCharacter) và giữ nền âm thanh không mưa/không sấm
                    EnterExteriorCutsceneRoom(deoMenhKhuRoomId);
                    ApplyAudioForStage(Chapter1Stage.Day1_DenHomestay, playTransitionSfx: false);
                }
            );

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
                    ApplyPowerOutagePostProcess(isOutage: true, triggerFlicker: true);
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

        // Kết thúc thoại đề nghị đưa Vân Nguyệt về phòng trong Đêm cúp điện -> kích hoạt EscortFollower bám theo Main
        if (string.Equals(finishedDialogueId, DialogueIdNight1EscortOffer, StringComparison.Ordinal))
        {
            BeginEscortingVanNguyet();
            return;
        }

        // Kết thúc thoại trấn an trong Room_PhongNgu -> tắt EscortFollower, chuyển sang bản tĩnh trong Phòng Ngủ & mở khóa di chuyển
        if (string.Equals(finishedDialogueId, DialogueIdNight1EscortArrived, StringComparison.Ordinal))
        {
            CompleteVanNguyetEscortInBedroom();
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
            // Khi đã tìm đủ 2 manh mối, lưu tiến độ và để người chơi tự quay về Phòng Ngủ để kích hoạt Ngày 3 — Cô lập
            if (HasBothDay2Clues() && !HasStoryFlag(FlagBatDauTimThuoc) && !HasStoryFlag(FlagVuotQuaNgay4))
            {
                if (GameStateManager.Instance != null)
                {
                    GameStateManager.Instance.SaveGameProgress();
                }

                Debug.Log("[Chapter1Director] Đã thu thập đủ 2 manh mối Ngày 2 — quay về Phòng Ngủ để sang Ngày 3: Cô lập.");
            }

            return;
        }

        if (CurrentStage == Chapter1Stage.Day2_3_KhamPha_Gameplay
            && string.Equals(finishedDialogueId, DialogueIdDay3Start, StringComparison.Ordinal))
        {
            if (GameStateManager.Instance != null)
            {
                GameStateManager.Instance.SetPuzzleState(FlagBatDauNgay3, true);
                GameStateManager.Instance.SaveGameProgress();
            }

            return;
        }

        if (CurrentStage == Chapter1Stage.Day2_3_KhamPha_Gameplay
            && string.Equals(finishedDialogueId, DialogueIdDay3CheckHall, StringComparison.Ordinal))
        {
            if (GameStateManager.Instance != null)
            {
                GameStateManager.Instance.SetPuzzleState(FlagDaKiemTraTiengDongNgay3, true);
                GameStateManager.Instance.SaveGameProgress();
            }

            return;
        }

        if (CurrentStage == Chapter1Stage.Day4_PhongYTe_Gameplay
            && string.Equals(finishedDialogueId, "end_scene_ha_sot", StringComparison.Ordinal))
        {
            if (GameStateManager.Instance != null)
            {
                GameStateManager.Instance.SetPuzzleState(FlagVuotQuaNgay4, true);
            }

            if (!HasStoryFlag(FlagDaTroChuyenVanNguyetNgay5))
            {
                CurrentStage = Chapter1Stage.Day5_SoTan_Gameplay;
                ShowCardThenInlineDialogue(
                    "NGÀY 5",
                    "Chuẩn bị sơ tán",
                    Day5MorningPreparationSequence,
                    onDark: () =>
                    {
                        TeleportRoomInstantSafe(BedroomRoomId);
                        ApplyAudioForStage(Chapter1Stage.Day5_SoTan_Gameplay, playTransitionSfx: true);
                        GameStateManager.Instance?.SaveGameProgress();
                    }
                );
                return;
            }

            StartDay5FloodNightSequence();
            return;
        }

        if (CurrentStage == Chapter1Stage.Day5_SoTan_Gameplay
            && string.Equals(finishedDialogueId, DialogueIdDay5MorningStart, StringComparison.Ordinal))
        {
            if (GameStateManager.Instance != null)
            {
                if (GameStateManager.Instance.CurrentState != GameState.FreeRoam)
                {
                    GameStateManager.Instance.ChangeState(GameState.FreeRoam);
                }

                GameStateManager.Instance.SaveGameProgress();
            }

            return;
        }

        // Sau khi sửa xong Radio ở Sảnh Chính: KHÔNG nhảy thẳng sang ĐÊM NGÀY 5 mà trả về FreeRoam
        // để người chơi tự đi về Phòng Ngủ gặp và trò chuyện với Vân Nguyệt
        if (string.Equals(finishedDialogueId, DialogueIdDay5AfterRadioSolved, StringComparison.Ordinal))
        {
            CurrentStage = Chapter1Stage.Day5_SoTan_Gameplay;
            if (GameStateManager.Instance != null)
            {
                GameStateManager.Instance.SetPuzzleState(FlagDaSuaRadioNgay5, true);
                if (GameStateManager.Instance.CurrentState != GameState.FreeRoam)
                {
                    GameStateManager.Instance.ChangeState(GameState.FreeRoam);
                }

                GameStateManager.Instance.SaveGameProgress();
            }

            CurrentObjectiveUIController.Instance?.RefreshObjective(animateOnChange: true);
            return;
        }

        // Sau khi trò chuyện với Vân Nguyệt tại Phòng Ngủ tối Ngày 5 -> mới chuyển cảnh sang ĐÊM NGÀY 5
        if (string.Equals(finishedDialogueId, DialogueIdDay5BedroomBeforeFlood, StringComparison.Ordinal))
        {
            if (GameStateManager.Instance != null)
            {
                GameStateManager.Instance.SetPuzzleState(FlagDaTroChuyenVanNguyetNgay5, true);
                GameStateManager.Instance.SaveGameProgress();
            }

            StartDay5FloodNightSequence();
            return;
        }

        if (CurrentStage == Chapter1Stage.Day5_LuQuet
            && string.Equals(finishedDialogueId, "end_scene_lu_quet", StringComparison.Ordinal))
        {
            if (GameStateManager.Instance != null)
            {
                GameStateManager.Instance.SetPuzzleState(FlagMainBiNgat, true);
            }

            Action transitionToDay6Stream = () =>
            {
                if (GameStateManager.Instance != null)
                {
                    GameStateManager.Instance.SetPuzzleState(FlagMainBiNgat, true);
                }

                CurrentStage = Chapter1Stage.Day6_KetCuc;
                ShowCardThenDialogue(
                    "SÁNG NGÀY 6",
                    "Bên bờ suối",
                    scene06File,
                    DialogueIdDay6Start,
                    onDark: () =>
                    {
                        // Chỉ tắt nền tối Đêm Ngày 5 và chuyển phòng khi TransitionCanvas đang đen đặc (Alpha == 1f)
                        HideCutsceneBackdropImmediate();
                        SetWorldCharactersVisualVisible(true);
                        EnterExteriorCutsceneRoom(boSuoiRoomId);
                        ApplyAudioForStage(Chapter1Stage.Day6_KetCuc, playTransitionSfx: true);
                        GameStateManager.Instance?.SaveGameProgress();
                    }
                );
            };

            PlayCutsceneOrFallback(FloodCutsceneFileName, transitionToDay6Stream, keepBlackOnFinish: true);
            return;
        }

        // ================= LUỒNG PHÂN NHÁNH NGÀY 6 -> BỆNH VIỆN -> 2 ENDING =================

        // Nhánh A (Bỏ đi -> Bị đá văng bất tỉnh): phát Video 2 tỉnh dậy ở bệnh viện rồi hiện Story Card & thoại Bệnh viện gặp Hoa (Bad Ending)
        if (string.Equals(finishedDialogueId, DialogueIdBranchReality, StringComparison.Ordinal))
        {
            CurrentStage = Chapter1Stage.Day6_KetCuc;
            SetBranchFlagsClean(isBadEnding: true);
            PlayCutsceneOrFallback(HospitalWakeupCutsceneFileName, () =>
            {
                ShowCardThenDialogue(
                    "BỆNH VIỆN",
                    "Thực tại nghiệt ngã...",
                    scene06File,
                    DialogueIdHospitalReality,
                    onDark: () => EnterHospitalEndingScene(isBadEnding: true)
                );
            }, keepBlackOnFinish: true);
            return;
        }

        // Nhánh B (Giúp đỡ -> Giấc mơ cứu Vân Nguyệt): phát Video 2 tỉnh dậy ở bệnh viện rồi hiện Story Card & thoại Bệnh viện gặp Hoa (Open Ending)
        if (string.Equals(finishedDialogueId, DialogueIdBranchDream, StringComparison.Ordinal))
        {
            CurrentStage = Chapter1Stage.Day6_KetCuc;
            SetBranchFlagsClean(isBadEnding: false);
            PlayCutsceneOrFallback(HospitalWakeupCutsceneFileName, () =>
            {
                ShowCardThenDialogue(
                    "BỆNH VIỆN",
                    "Giấc mộng tan vỡ...",
                    scene06File,
                    DialogueIdHospitalDream,
                    onDark: () => EnterHospitalEndingScene(isBadEnding: false)
                );
            }, keepBlackOnFinish: true);
            return;
        }

        // Kết thúc thoại Bệnh viện nhánh Thực tại -> chuyển màn đen "BA THÁNG SAU..." rồi chạy Epilogue Bad Ending
        if (string.Equals(finishedDialogueId, DialogueIdHospitalReality, StringComparison.Ordinal))
        {
            CurrentStage = Chapter1Stage.Day6_KetCuc;
            ShowCardThenDialogue(
                "BA THÁNG SAU...",
                string.Empty,
                scene06File,
                DialogueIdEpilogueBad,
                onDark: PrepareEpilogueBlackScreen
            );
            return;
        }

        // Kết thúc thoại Bệnh viện nhánh Giấc mơ -> chuyển màn đen "BA THÁNG SAU..." rồi chạy Epilogue Open Ending
        if (string.Equals(finishedDialogueId, DialogueIdHospitalDream, StringComparison.Ordinal))
        {
            CurrentStage = Chapter1Stage.Day6_KetCuc;
            ShowCardThenDialogue(
                "BA THÁNG SAU...",
                string.Empty,
                scene06File,
                DialogueIdEpilogueOpen,
                onDark: PrepareEpilogueBlackScreen
            );
            return;
        }

        // Kết thúc Epilogue Bad Ending -> chiếu thẻ "BAD ENDING — MỘNG TÀN" rồi hiện 2 lựa chọn (Quay lại lựa chọn / Về MainMenu)
        if (string.Equals(finishedDialogueId, DialogueIdEpilogueBad, StringComparison.Ordinal))
        {
            ShowBadEndingCardThenChoices();
            return;
        }

        // Xử lý 2 lựa chọn sau thẻ "BAD ENDING — MỘNG TÀN"
        if (string.Equals(finishedDialogueId, DialogueIdBadEndingMenu, StringComparison.Ordinal))
        {
            HandleBadEndingMenuSelection();
            return;
        }

        // Kết thúc Epilogue Open Ending -> giữ nguyên luồng hiện thẻ "OPEN ENDING — CHẤP NIỆM" rồi về thẳng MainMenu
        if (string.Equals(finishedDialogueId, DialogueIdEpilogueOpen, StringComparison.Ordinal))
        {
            CompleteChapter1Ending(isBadEnding: false);
            return;
        }

        // Giữ tương thích ngược nếu bản Save/test cũ kết thúc ở post_credit
        if (CurrentStage == Chapter1Stage.Day6_KetCuc
            && string.Equals(finishedDialogueId, "post_credit", StringComparison.Ordinal))
        {
            CompleteChapter1Ending(isBadEnding: HasStoryFlag(FlagBranchReality) && !HasStoryFlag(FlagBranchDream));
        }
    }

    /// <summary>
    /// Chuyển tức thì sang phòng bệnh viện gặp Hoa (chạy đúng lúc màn hình đang đen 100%)
    /// và điều chỉnh màu sắc Global Light 2D tương phản giữa Bad Ending (xanh lạnh) vs. Open Ending (ấm dịu).
    /// </summary>
    private void EnterHospitalEndingScene(bool isBadEnding)
    {
        // 1. Lưu lại màu & cường độ mặc định của Global Light 2D trước khi đổi tông màu Ending
        CacheAndSaveDefaultGlobalLightOnce();

        // 2. Chuyển phòng tức thì sang Ch1_PhongBenhVien và ẩn hoàn toàn MainCharacter (góc nhìn Visual Novel)
        EnterExteriorCutsceneRoom(phongBenhVienRoomId);

        // 3. Áp tông màu ánh sáng Ending SAU khi chuyển phòng để không bị PowerOutageLightingController ghi đè về trắng
        ApplyHospitalEndingLighting(isBadEnding);

        if (AudioManager.Instance != null)
        {
            // Crossfade sang nhạc kết riêng theo từng nhánh Ending và bật tiếng máy đo nhịp tim phòng bệnh viện dịu nhẹ
            string endingBgmKey = isBadEnding ? AudioKeys.BGM_Ending_Bad : AudioKeys.BGM_Ending_Open;
            AudioManager.Instance.PlayBGM(endingBgmKey, 1.4f);
            AudioManager.Instance.PlayAmbience(AudioKeys.AMB_Hospital_Monitor, 1.2f);
            AudioManager.Instance.SetAmbienceSceneScale(0.75f, 0.8f);
        }

        Debug.Log($"[Chapter1Director] EnterHospitalEndingScene(isBadEnding={isBadEnding}) -> '{phongBenhVienRoomId}'.");
    }

    private void PrepareEpilogueBlackScreen()
    {
        // Khôi phục Global Light 2D về mặc định, xóa sạch hạt bụi và giữ nền đen tĩnh lặng hoàn toàn cho Epilogue "Ba tháng sau..."
        RestoreDefaultGlobalLight();
        HideAllRoomsForCutsceneSafe();
        SetMainCharacterVisualVisible(false);

        AtmosphericDustController dust = atmosphericDust != null ? atmosphericDust : AtmosphericDustController.Instance;
        dust?.SetVisible(false, clearImmediately: true);

        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.StopAmbience(0.5f);
            AudioManager.Instance.StopAmbient(0.3f);
        }
    }

    private void CacheAndSaveDefaultGlobalLightOnce()
    {
        if (_cachedGlobalLight2D == null)
        {
            Light2D[] lights = FindObjectsByType<Light2D>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i] != null && lights[i].lightType == Light2D.LightType.Global)
                {
                    _cachedGlobalLight2D = lights[i];
                    break;
                }
            }
        }

        // Chỉ lưu giá trị gốc 1 lần duy nhất trước khi bất kỳ nhánh Ending nào đổi màu ánh sáng
        if (_cachedGlobalLight2D != null && !_hasSavedDefaultGlobalLight)
        {
            _defaultGlobalLightColor = _cachedGlobalLight2D.color;
            _defaultGlobalLightIntensity = _cachedGlobalLight2D.intensity;
            _hasSavedDefaultGlobalLight = true;
        }
    }

    private void ApplyHospitalEndingLighting(bool isBadEnding)
    {
        CacheAndSaveDefaultGlobalLightOnce();
        if (_cachedGlobalLight2D == null)
        {
            return;
        }

        // Bad Ending: xanh xám lạnh #7B92A8 (0.78) | Open Ending: sáng ấm dịu qua rèm #EAE0CC (0.95)
        _cachedGlobalLight2D.color = isBadEnding ? BadEndingHospitalLightColor : OpenEndingHospitalLightColor;
        _cachedGlobalLight2D.intensity = isBadEnding ? BadEndingHospitalLightIntensity : OpenEndingHospitalLightIntensity;
    }

    private void RestoreDefaultGlobalLight()
    {
        if (_cachedGlobalLight2D != null && _hasSavedDefaultGlobalLight)
        {
            // Trả Global Light 2D về đúng màu/cường độ mặc định để bờ suối hoặc cảnh sau không bị ám màu phòng bệnh viện
            _cachedGlobalLight2D.color = _defaultGlobalLightColor;
            _cachedGlobalLight2D.intensity = _defaultGlobalLightIntensity;
        }
    }

    private void SetBranchFlagsClean(bool isBadEnding)
    {
        if (GameStateManager.Instance == null)
        {
            return;
        }

        // Chỉ đặt cờ nhánh & Bệnh viện trong RAM cho phiên cắt cảnh Ending hiện tại;
        // TUYỆT ĐỐI KHÔNG gọi SaveGameProgress() ở đây để không ghi đè mốc checkpoint trước điểm rẽ nhánh trên đĩa
        GameStateManager.Instance.SetPuzzleState(FlagBranchReality, isBadEnding);
        GameStateManager.Instance.SetPuzzleState(FlagBranchDream, !isBadEnding);
        GameStateManager.Instance.SetPuzzleState(FlagThucTinhBenhVien, true);
    }

    private void ShowBadEndingCardThenChoices()
    {
        // Xóa sẵn cờ tạm trước khi mở 2 lựa chọn để chống lẫn trạng thái nếu người chơi vào Bad Ending lần 2
        if (GameStateManager.Instance != null)
        {
            GameStateManager.Instance.RemoveFlag(FlagBadEndingRetryChoice);
            GameStateManager.Instance.RemoveFlag(FlagBadEndingReturnMenu);
        }

        if (StoryCardUIController.Instance != null)
        {
            StoryCardUIController.Instance.ShowCard(
                "BAD ENDING — MỘNG TÀN",
                "Vọng Nguyệt: Mộng Tàn",
                holdDuration: -1f,
                onScreenFullyDark: PrepareEpilogueBlackScreen,
                onComplete: () => StartInlineDialogueSafe(BadEndingChoiceMenuSequence)
            );
            return;
        }

        // Fallback an toàn nếu Scene test thiếu StoryCardCanvas
        PrepareEpilogueBlackScreen();
        StartInlineDialogueSafe(BadEndingChoiceMenuSequence);
    }

    private void HandleBadEndingMenuSelection()
    {
        bool choseRetry = HasStoryFlag(FlagBadEndingRetryChoice);

        if (choseRetry)
        {
            // Lựa chọn 1: Dọn sạch toàn bộ cờ nhánh Bad Ending & hậu Ngày 6, tắt ngay tiếng máy đo nhịp tim rồi quay về bờ suối
            AudioManager.Instance?.StopAmbience(0.35f);
            ResetDay6BranchFlagsForRetry();
            CurrentStage = Chapter1Stage.Day6_KetCuc;

            ShowCardThenDialogue(
                "SÁNG NGÀY 6",
                "Bên bờ suối",
                scene06File,
                DialogueIdDay6Start,
                onDark: () =>
                {
                    // Khôi phục Global Light 2D và âm thanh bờ suối Sáng Ngày 6 (tắt hẳn AMB_Hospital_Monitor)
                    RestoreDefaultGlobalLight();
                    EnterExteriorCutsceneRoom(boSuoiRoomId);
                    ApplyAudioForStage(Chapter1Stage.Day6_KetCuc, playTransitionSfx: true);
                }
            );
            return;
        }

        // Lựa chọn 2 ([Về Màn hình chính]): bảo toàn mốc checkpoint trước điểm rẽ nhánh Sáng Ngày 6 trong Save
        // (KHÔNG gắn cờ hoàn thành/nhánh Bad Ending) để người chơi bấm Tiếp tục từ MainMenu có thể chọn lại nhánh khác,
        // sau đó gán CreditsContext.IsTrueEnding = false và chuyển sang CreditsScene.
        CurrentStage = Chapter1Stage.Day6_KetCuc;
        if (GameStateManager.Instance != null)
        {
            GameStateManager.Instance.SetPuzzleState(FlagMainBiNgat, true);
            ResetDay6BranchFlagsForRetry(saveImmediately: false);
            GameStateManager.Instance.SaveGameProgressWithRoomOverride(boSuoiRoomId, string.Empty);
        }

        LoadCreditsSceneSafe(isTrueEnding: false);
    }

    private void ResetDay6BranchFlagsForRetry(bool saveImmediately = true)
    {
        if (GameStateManager.Instance == null)
        {
            return;
        }

        // Xóa sạch Ch1_Branch_Reality và mọi cờ hậu lựa chọn Sáng Ngày 6 để nhánh Open Ending không bị dính dữ liệu cũ
        for (int i = 0; i < Day6PostChoiceFlagsToClear.Length; i++)
        {
            GameStateManager.Instance.RemoveFlag(Day6PostChoiceFlagsToClear[i]);
        }

        if (saveImmediately)
        {
            GameStateManager.Instance.SaveGameProgress();
        }
    }

    private void ResetEndingVisualsForCleanResume()
    {
        // Đảm bảo Time.timeScale = 1f, trả ánh sáng Global Light 2D về mặc định và tắt mọi lớp phủ tối còn sót
        Time.timeScale = 1f;
        RestoreDefaultGlobalLight();
        HideCutsceneBackdropImmediate();
        SetWorldCharactersVisualVisible(true);

        if (GameStateManager.Instance != null)
        {
            GameStateManager.Instance.ChangeState(GameState.FreeRoam);
        }
    }

    private void ResumeDay6FromCurrentFlags()
    {
        if (_hasStartedDay6Resume)
        {
            return;
        }

        _hasStartedDay6Resume = true;
        ResetEndingVisualsForCleanResume();

        // Dọn sạch mọi cờ Ending/Bệnh viện còn sót (nếu có) để luôn vào đúng mốc trước điểm rẽ nhánh
        if (HasStoryFlag(FlagThucTinhBenhVien)
            || HasStoryFlag(FlagBranchReality)
            || HasStoryFlag(FlagBranchDream)
            || HasStoryFlag(FlagHoanThanhGame)
            || HasStoryFlag(FlagKichHoatCredit))
        {
            ResetDay6BranchFlagsForRetry(saveImmediately: false);
        }

        // Tắt hoàn toàn nền Phòng bệnh viện bằng cách chuyển tức thì sang Bờ suối Sáng Ngày 6 rồi chạy thoại chọn nhánh
        EnterExteriorCutsceneRoom(boSuoiRoomId);
        ShowCardThenDialogue(
            "SÁNG NGÀY 6",
            "Bên bờ suối",
            scene06File,
            DialogueIdDay6Start,
            onDark: () =>
            {
                RestoreDefaultGlobalLight();
                EnterExteriorCutsceneRoom(boSuoiRoomId);
                ApplyAudioForStage(Chapter1Stage.Day6_KetCuc, playTransitionSfx: true);
            }
        );
    }

    private void CompleteChapter1Ending(bool isBadEnding)
    {
        CurrentStage = Chapter1Stage.Completed;
        if (GameStateManager.Instance != null)
        {
            if (!isBadEnding)
            {
                // True/Open Ending: chỉ cập nhật hasCompletedTrueEnding = true vào Save,
                // tuyệt đối KHÔNG ghi đè phòng sang Phòng bệnh viện hay lưu cờ Completed/Ending
                GameStateManager.Instance.SaveTrueEndingCompletionPreservingCheckpoint(boSuoiRoomId);
            }
            else
            {
                // Fallback Bad Ending: giữ sạch checkpoint ngay trước điểm rẽ nhánh
                GameStateManager.Instance.SetPuzzleState(FlagMainBiNgat, true);
                ResetDay6BranchFlagsForRetry(saveImmediately: false);
                GameStateManager.Instance.SaveGameProgressWithRoomOverride(boSuoiRoomId, string.Empty);
            }
        }

        string endingTitle = isBadEnding ? "BAD ENDING — MỘNG TÀN" : "OPEN ENDING — CHẤP NIỆM";
        ShowCardThenLoadCredits(endingTitle, "Vọng Nguyệt: Mộng Tàn", isTrueEnding: !isBadEnding);
    }

    // ================= HÀM TIỆN ÍCH CHUYỂN CẢNH & SỰ KIỆN =================

    private bool HasPlayedPrologue()
    {
        return GameStateManager.Instance != null
               && GameStateManager.Instance.Data != null
               && GameStateManager.Instance.Data.hasPlayedPrologue;
    }

    private bool _hasShownNewGameControlsOverlay;

    private bool ShouldShowNewGameControlsOverlay()
    {
        if (_hasShownNewGameControlsOverlay)
        {
            return false;
        }

        // Bỏ qua hoàn toàn khi người chơi vào game bằng nút TIẾP TỤC (Load Game)
        if (GameSessionLaunchContext.LastConsumedLaunchMode == SessionLaunchMode.ContinueSave)
        {
            return false;
        }

        return !HasPlayedPrologue();
    }

    private void OnPrologueStoryCardCompleted()
    {
        if (ShouldShowNewGameControlsOverlay())
        {
            _hasShownNewGameControlsOverlay = true;
            NewGameControlsOverlay.ShowOnce(() => StartInlineDialogueSafe(PrologueOpeningDialogueSequence));
            return;
        }

        StartInlineDialogueSafe(PrologueOpeningDialogueSequence);
    }

    private void StartNewGamePrologueOrDay1Intro()
    {
        CurrentStage = Chapter1Stage.Day1_TramDungChan;
        // Chuyển ngay sang phòng ngoại cảnh Trạm dừng chân & ẩn MainCharacter trước khi hiện StoryCard để không lộ Room_PhongNgu
        EnterExteriorCutsceneRoom(tramDungChanRoomId);

        if (!HasPlayedPrologue())
        {
            // Khóa di chuyển & tương tác cảnh trong suốt thời gian chiếu Prologue (StoryCardUIController.IsShowing tự khóa ESC)
            if (GameStateManager.Instance != null)
            {
                GameStateManager.Instance.ChangeState(GameState.Cutscene);
            }

            // Bật nền gió/mưa nhẹ + nhạc nền dịu khi chiếu 3 nhịp dẫn chuyện Prologue Phần 1
            if (AudioManager.Instance != null)
            {
                AudioManager.Instance.PlayBGM(AudioKeys.BGM_Mansion_Calm, 1.2f);
                AudioManager.Instance.PlayAmbience(AudioKeys.AMB_Rain_Light, 1.0f);
                AudioManager.Instance.SetAmbienceSceneScale(0.6f, 0.5f);
            }

            if (StoryCardUIController.Instance != null)
            {
                StoryCardUIController.Instance.ShowPrologueSequence(
                    PrologueStoryCardBeats,
                    minInputDelay: 0.5f,
                    onBeforeFadeOut: () =>
                    {
                        EnterExteriorCutsceneRoom(tramDungChanRoomId);
                        ApplyAudioForStage(Chapter1Stage.Day1_TramDungChan, playTransitionSfx: false);
                    },
                    onComplete: OnPrologueStoryCardCompleted
                );
                return;
            }

            // Fallback an toàn nếu Scene test thiếu StoryCardCanvas
            ApplyAudioForStage(Chapter1Stage.Day1_TramDungChan, playTransitionSfx: false);
            OnPrologueStoryCardCompleted();
            return;
        }

        ApplyAudioForStage(CurrentStage, playTransitionSfx: false);
        ShowCardThenDialogue(
            "NGÀY 1",
            "Trạm dừng chân dưới chân đèo...",
            scene01File,
            "tram_dung_chan_start",
            onDark: () =>
            {
                EnterExteriorCutsceneRoom(tramDungChanRoomId);
                ApplyAudioForStage(Chapter1Stage.Day1_TramDungChan, playTransitionSfx: false);
            }
        );
    }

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

    private void ShowCardThenInlineDialogue(string title, string subtitle, DialogueSequence sequence, Action onDark = null)
    {
        if (StoryCardUIController.Instance != null)
        {
            StoryCardUIController.Instance.ShowCard(
                title,
                subtitle,
                holdDuration: -1f,
                onScreenFullyDark: onDark,
                onComplete: () => StartInlineDialogueSafe(sequence)
            );
            return;
        }

        onDark?.Invoke();
        StartInlineDialogueSafe(sequence);
    }

    /// <summary>
    /// Được gọi từ RadioInteractable / RadioTunerUIController khi người chơi hoàn thành dò sóng Radio ở Ban ngày Ngày 5:
    /// bật cờ Da_Sua_Radio_Ngay_5 và phát câu thoại kết thúc tại Sảnh Chính, sau đó trả về FreeRoam để quay về Phòng Ngủ gặp Vân Nguyệt.
    /// </summary>
    public void HandleDay5RadioSolved()
    {
        CurrentStage = Chapter1Stage.Day5_SoTan_Gameplay;
        if (GameStateManager.Instance != null)
        {
            GameStateManager.Instance.SetPuzzleState(FlagDaSuaRadioNgay5, true);
            GameStateManager.Instance.SaveGameProgress();
        }

        if (DialogueManager.Instance != null)
        {
            StartInlineDialogueSafe(Day5AfterRadioSolvedSequence);
        }
        else
        {
            CurrentObjectiveUIController.Instance?.RefreshObjective(animateOnChange: true);
        }
    }

    /// <summary>
    /// Kích hoạt đoạn thoại với Vân Nguyệt tại Phòng Ngủ sau khi đã sửa xong Radio Ngày 5.
    /// Kết thúc đoạn thoại này mới chuyển cảnh sang ĐÊM NGÀY 5 (lũ quét).
    /// </summary>
    public bool TryTriggerDay5BedroomDialogue()
    {
        if (!HasStoryFlag(FlagDaSuaRadioNgay5) || HasStoryFlag(FlagDaTroChuyenVanNguyetNgay5))
        {
            return false;
        }

        CurrentStage = Chapter1Stage.Day5_SoTan_Gameplay;
        if (DialogueManager.Instance != null)
        {
            StartInlineDialogueSafe(Day5BedroomBeforeFloodSequence);
        }
        else
        {
            if (GameStateManager.Instance != null)
            {
                GameStateManager.Instance.SetPuzzleState(FlagDaTroChuyenVanNguyetNgay5, true);
                GameStateManager.Instance.SaveGameProgress();
            }

            StartDay5FloodNightSequence();
        }

        return true;
    }

    private void StartDay5FloodNightSequence()
    {
        CurrentStage = Chapter1Stage.Day5_LuQuet;
        ShowCardThenDialogue(
            "ĐÊM NGÀY 5",
            "Đỉnh điểm",
            scene05File,
            "ngay_5_dinh_diem_lu_quet",
            onDark: () =>
            {
                TeleportRoomInstantSafe(BedroomRoomId);
                // Ẩn nhân vật thế giới (MainCharacter & Vân Nguyệt) và phủ nền tối 65% lên Phòng Ngủ khi Radio phát cảnh báo
                SetWorldCharactersVisualVisible(false);
                SetCutsceneBackdropAlpha(0.65f, 0f);
                ApplyAudioForStage(Chapter1Stage.Day5_LuQuet, playTransitionSfx: true);
            }
        );
    }

    private void PlayCutsceneOrFallback(string fileName, Action onComplete, bool keepBlackOnFinish = false)
    {
        if (CutsceneVideoManager.Instance != null)
        {
            CutsceneVideoManager.Instance.PlayCutsceneFromFile(fileName, onComplete, keepBlackOnFinish);
            return;
        }

        Debug.LogWarning($"[Chapter1Director] Không tìm thấy CutsceneVideoManager trong Scene — bỏ qua '{fileName}' và tiếp tục ngay để tránh softlock.");
        onComplete?.Invoke();
    }

    private void ShowCardThenLoadCredits(string title, string subtitle, bool isTrueEnding)
    {
        // Chỉ phát Video 3 Teaser Chương 2 ở nhánh True/Open Ending (tuyệt đối KHÔNG chạy ở Bad Ending),
        // thực thi ngay trên SampleScene nơi CutsceneVideoManager hiện diện sẵn trước khi chuyển sang CreditsScene
        Action proceedToCredits = () =>
        {
            if (isTrueEnding)
            {
                PlayCutsceneOrFallback(
                    Chapter2TeaserCutsceneFileName,
                    () => LoadCreditsSceneSafe(isTrueEnding: true),
                    keepBlackOnFinish: true
                );
            }
            else
            {
                LoadCreditsSceneSafe(isTrueEnding: false);
            }
        };

        if (StoryCardUIController.Instance != null)
        {
            StoryCardUIController.Instance.ShowCard(
                title,
                subtitle,
                holdDuration: -1f,
                onScreenFullyDark: null,
                onComplete: proceedToCredits,
                keepBlackOnComplete: true
            );
            return;
        }

        proceedToCredits.Invoke();
    }

    private void LoadCreditsSceneSafe(bool isTrueEnding)
    {
        Time.timeScale = 1f;

        string resolvedReturnScene = string.IsNullOrWhiteSpace(mainMenuSceneName)
            ? CreditsContext.DefaultReturnSceneName
            : mainMenuSceneName.Trim();

        string targetBgmKey = isTrueEnding ? AudioKeys.BGM_Ending_Open : AudioKeys.BGM_Ending_Bad;
        CreditsContext.Configure(
            isTrueEnding: isTrueEnding,
            bgmClipName: targetBgmKey,
            returnSceneName: resolvedReturnScene,
            jsonResourcePath: CreditsContext.DefaultJsonResourcePath
        );

        string targetCreditsScene = string.IsNullOrWhiteSpace(creditsSceneName)
            ? CreditsContext.CreditsSceneName
            : creditsSceneName.Trim();

        if (Application.CanStreamedLevelBeLoaded(targetCreditsScene))
        {
            SceneManager.LoadScene(targetCreditsScene);
            return;
        }

        Debug.LogWarning(
            $"[Chapter1Director] Không thể nạp Scene '{targetCreditsScene}'. " +
            "Hãy chạy menu 'Vong Nguyet/Setup Credits Scene' để tạo và đăng ký CreditsScene vào Build Settings. Tạm quay về MainMenu.");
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
        // Đồng bộ ánh sáng cúp điện Đêm 1 & đèn pin theo nguồn chân lý duy nhất của PowerOutageLightingController
        RefreshOutageLighting(instant: true);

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
            case Chapter1Stage.Day5_SoTan_Gameplay:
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

        // Khoảnh khắc kết thúc đoạn qua đèo, tới cổng Biệt thự / Sảnh Chính gặp Bà quản gia:
        // Chuyển nền từ Ch1_DeoMenhKhu sang Sảnh Chính (bật lại MainCharacter) và phát tiếng mở cửa (chưa có mưa/sấm trước Đêm 1)
        if (string.Equals(startedDialogueId, DialogueIdGapQuanGia, StringComparison.Ordinal))
        {
            EnterInteriorMansionRoom(MainHallRoomId);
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

        // Sau khi nối xong cầu chì: lập tức đồng bộ ánh sáng biệt thự về sáng trắng (tắt đèn pin), chớp đèn hậu kỳ về trạng thái Có điện
        RefreshOutageLighting(instant: false);
        ApplyPowerOutagePostProcess(isOutage: false, triggerFlicker: true);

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

    /// <summary>Gọi PowerOutageLightingController và AtmospherePostProcessController để đồng bộ sáng/tối & hậu kỳ từ GameStateManager.</summary>
    private void RefreshOutageLighting(bool instant)
    {
        if (PowerOutageLightingController.Instance != null)
        {
            PowerOutageLightingController.Instance.RefreshLightingState(instant);
        }

        AtmospherePostProcessController postProcess = ResolveAtmospherePostProcess();
        if (postProcess != null)
        {
            postProcess.SyncFromGameState(instant);
        }
    }

    private void ApplyPowerOutagePostProcess(bool isOutage, bool triggerFlicker)
    {
        AtmospherePostProcessController postProcess = ResolveAtmospherePostProcess();
        if (postProcess == null)
        {
            return;
        }

        postProcess.SetPowerOutageState(isOutage, instant: false);
        if (triggerFlicker)
        {
            postProcess.TriggerPowerFlicker();
        }
    }

    private AtmospherePostProcessController ResolveAtmospherePostProcess()
    {
        return atmospherePostProcess != null ? atmospherePostProcess : AtmospherePostProcessController.Instance;
    }

    private void HandleRoomChanged(string roomId, string spawnPointId)
    {
        if (string.IsNullOrEmpty(roomId))
        {
            return;
        }

        // Nếu đã rời khỏi Đêm Ngày 5 (hoặc vừa chuyển sang Bờ suối Sáng Ngày 6) -> chắc chắn tắt lớp phủ tối & trả cờ hiển thị nhân vật
        if (CurrentStage != Chapter1Stage.Day5_LuQuet
            || (!string.IsNullOrEmpty(boSuoiRoomId) && string.Equals(roomId, boSuoiRoomId, StringComparison.OrdinalIgnoreCase)))
        {
            HideCutsceneBackdropImmediate();
            if (_worldCharactersHiddenForCutscene)
            {
                SetWorldCharactersVisualVisible(true);
            }
        }

        // Tự động ẩn MainCharacter trong 2 cảnh ngoại cảnh thuần hội thoại và hiện lại khi vào các phòng biệt thự
        SyncMainCharacterVisibilityForRoom(roomId);

        // Chống Race Condition Execution Order nếu GameStateManager nạp file Save sau Chapter1Director.Start()
        Chapter1Stage resolvedStage = ResolveCurrentStageFromState();
        if (CurrentStage == Chapter1Stage.NotStarted && resolvedStage != Chapter1Stage.NotStarted)
        {
            CurrentStage = resolvedStage;
            ApplyAudioForStage(CurrentStage, playTransitionSfx: false);
        }

        // Bước vào Phòng Ngủ trong lúc đang dẫn Vân Nguyệt (cúp điện) -> khóa di chuyển tạm thời, giữ nguyên bóng tối 0f và chạy thoại trấn an
        if (string.Equals(roomId, BedroomRoomId, StringComparison.OrdinalIgnoreCase) && IsEscortingVanNguyet())
        {
            QueueEscortArrivalDialogueInBedroom();
            return;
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

        // Chuyển sắc thái BGM mượt khi bước vào Phòng Cô Chủ / quay ra Sảnh Chính hoặc Hành Lang ở Ngày 2–3
        if (CurrentStage != Chapter1Stage.Day2_3_KhamPha_Gameplay)
        {
            return;
        }

        if (AudioManager.Instance != null)
        {
            if (string.Equals(roomId, OwnerRoomId, StringComparison.OrdinalIgnoreCase))
            {
                AudioManager.Instance.PlayBGM(AudioKeys.BGM_Mansion_Tension);
            }
            else if (string.Equals(roomId, MainHallRoomId, StringComparison.OrdinalIgnoreCase)
                     || string.Equals(roomId, HallwayRoomId, StringComparison.OrdinalIgnoreCase))
            {
                AudioManager.Instance.PlayBGM(AudioKeys.BGM_Mansion_Calm);
            }
        }

        TryTriggerDay3OrDay4ForRoom(roomId);
    }

    private void TryTriggerDay3OrDay4ForCurrentRoom()
    {
        if (CurrentStage != Chapter1Stage.Day2_3_KhamPha_Gameplay || RoomTransitionManager.Instance == null)
        {
            return;
        }

        TryTriggerDay3OrDay4ForRoom(RoomTransitionManager.Instance.CurrentRoomId);
    }

    private void TryTriggerDay3OrDay4ForRoom(string roomId)
    {
        if (string.IsNullOrEmpty(roomId)
            || CurrentStage != Chapter1Stage.Day2_3_KhamPha_Gameplay
            || HasStoryFlag(FlagBatDauTimThuoc)
            || HasStoryFlag(FlagVuotQuaNgay4)
            || (DialogueManager.Instance != null && DialogueManager.Instance.IsDialogueActive))
        {
            return;
        }

        // 1) Quay về Phòng Ngủ sau khi đủ 2 manh mối Ngày 2 -> kích hoạt Ngày 3 — Cô lập (Node 1)
        if (string.Equals(roomId, BedroomRoomId, StringComparison.OrdinalIgnoreCase)
            && HasBothDay2Clues()
            && !HasStoryFlag(FlagBatDauNgay3))
        {
            QueueDay3OrDay4ActionAfterRoomFade(() =>
            {
                if (CurrentStage != Chapter1Stage.Day2_3_KhamPha_Gameplay
                    || !HasBothDay2Clues()
                    || HasStoryFlag(FlagBatDauNgay3)
                    || HasStoryFlag(FlagBatDauTimThuoc))
                {
                    return;
                }

                ShowCardThenDialogue(
                    "NGÀY 3",
                    "Cô lập",
                    scene04File,
                    DialogueIdDay3Start,
                    onDark: () =>
                    {
                        ApplyAudioForStage(Chapter1Stage.Day2_3_KhamPha_Gameplay, playTransitionSfx: false);
                    }
                );
            });
            return;
        }

        // 2) Bước vào Sảnh chính sau khi đã bắt đầu Ngày 3 và chưa kiểm tra tiếng động -> phát SFX bước chân + chạy Node 2
        if (string.Equals(roomId, MainHallRoomId, StringComparison.OrdinalIgnoreCase)
            && HasStoryFlag(FlagBatDauNgay3)
            && !HasStoryFlag(FlagDaKiemTraTiengDongNgay3))
        {
            QueueDay3OrDay4ActionAfterRoomFade(() =>
            {
                if (CurrentStage != Chapter1Stage.Day2_3_KhamPha_Gameplay
                    || !HasStoryFlag(FlagBatDauNgay3)
                    || HasStoryFlag(FlagDaKiemTraTiengDongNgay3)
                    || HasStoryFlag(FlagBatDauTimThuoc))
                {
                    return;
                }

                PlaySfxSafe(AudioKeys.SFX_Footstep);
                StartDialogueSafe(scene04File, DialogueIdDay3CheckHall);
            });
            return;
        }

        // 3) Quay lại Phòng Ngủ sau khi đã kiểm tra tiếng động ở Sảnh chính -> chuyển sang Ngày 4 — Dằn vặt
        if (string.Equals(roomId, BedroomRoomId, StringComparison.OrdinalIgnoreCase)
            && HasStoryFlag(FlagDaKiemTraTiengDongNgay3))
        {
            QueueDay3OrDay4ActionAfterRoomFade(() =>
            {
                if (CurrentStage != Chapter1Stage.Day2_3_KhamPha_Gameplay
                    || !HasStoryFlag(FlagDaKiemTraTiengDongNgay3)
                    || HasStoryFlag(FlagBatDauTimThuoc)
                    || HasStoryFlag(FlagVuotQuaNgay4))
                {
                    return;
                }

                CurrentStage = Chapter1Stage.Day4_PhongYTe_Gameplay;
                ShowCardThenDialogue(
                    "NGÀY 4",
                    "Dằn vặt",
                    scene05File,
                    "ngay_4_van_nguyet_sot",
                    onDark: () =>
                    {
                        TeleportRoomInstantSafe(BedroomRoomId);
                        ApplyAudioForStage(Chapter1Stage.Day4_PhongYTe_Gameplay, playTransitionSfx: true);
                    }
                );
            });
        }
    }

    private void QueueDay3OrDay4ActionAfterRoomFade(Action action)
    {
        if (action == null)
        {
            return;
        }

        StopPendingRoomDialogueCoroutine();

        if (RoomTransitionManager.Instance != null && RoomTransitionManager.Instance.IsTransitioning)
        {
            _pendingRoomDialogueCoroutine = StartCoroutine(WaitRoomFadeThenRunDay3ActionRoutine(action));
            return;
        }

        action.Invoke();
    }

    private IEnumerator WaitRoomFadeThenRunDay3ActionRoutine(Action action)
    {
        try
        {
            while (RoomTransitionManager.Instance != null && RoomTransitionManager.Instance.IsTransitioning)
            {
                yield return null;
            }

            if (CurrentStage == Chapter1Stage.Day2_3_KhamPha_Gameplay
                && (DialogueManager.Instance == null || !DialogueManager.Instance.IsDialogueActive))
            {
                action?.Invoke();
            }
        }
        finally
        {
            _pendingRoomDialogueCoroutine = null;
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

    /// <summary>
    /// Chuyển tức thì sang phòng ngoại cảnh thuần hội thoại (Trạm dừng chân / Bờ suối) và tạm ẩn MainCharacter
    /// để khối sprite placeholder không che giữa bức tranh nền; tự fallback về HideAllRoomsForCutscene nếu phòng chưa được dựng.
    /// </summary>
    private void EnterExteriorCutsceneRoom(string exteriorRoomId)
    {
        if (RoomTransitionManager.Instance != null
            && !string.IsNullOrEmpty(exteriorRoomId)
            && RoomTransitionManager.Instance.HasRoom(exteriorRoomId))
        {
            RoomTransitionManager.Instance.TeleportInstantToRoom(exteriorRoomId);
        }
        else
        {
            HideAllRoomsForCutsceneSafe();
        }

        SetMainCharacterVisualVisible(false);
    }

    /// <summary>Chuyển vào phòng nội thất biệt thự và bật lại hiển thị MainCharacter.</summary>
    private void EnterInteriorMansionRoom(string interiorRoomId)
    {
        TeleportRoomInstantSafe(interiorRoomId);
        SetMainCharacterVisualVisible(true);
    }

    private void SyncRoomAndPlayerForLoadedStage(Chapter1Stage loadedStage)
    {
        if (loadedStage == Chapter1Stage.Day1_TramDungChan)
        {
            EnterExteriorCutsceneRoom(tramDungChanRoomId);
            return;
        }

        if (loadedStage == Chapter1Stage.Day6_KetCuc)
        {
            EnterExteriorCutsceneRoom(boSuoiRoomId);
            return;
        }

        SyncMainCharacterVisibilityForCurrentRoom();
    }

    private void SyncMainCharacterVisibilityForCurrentRoom()
    {
        string activeRoomId = RoomTransitionManager.Instance != null ? RoomTransitionManager.Instance.CurrentRoomId : string.Empty;
        SyncMainCharacterVisibilityForRoom(activeRoomId);
    }

    private void SyncMainCharacterVisibilityForRoom(string roomId)
    {
        if (_worldCharactersHiddenForCutscene && CurrentStage == Chapter1Stage.Day5_LuQuet)
        {
            SetMainCharacterVisualVisible(false);
            return;
        }

        SetMainCharacterVisualVisible(!IsExteriorCutsceneRoom(roomId));
    }

    /// <summary>
    /// Bật/tắt chỉ SpriteRenderer (và renderer con như bóng chân) của MainCharacter cùng NPC Vân Nguyệt trong phòng,
    /// tuyệt đối không tắt GameObject gốc để không ngắt sự kiện/script.
    /// </summary>
    private void SetWorldCharactersVisualVisible(bool visible)
    {
        _worldCharactersHiddenForCutscene = !visible;
        SetMainCharacterVisualVisible(visible);
        SetBedroomNpcVisualVisible(visible);

        if (visible)
        {
            RefreshStaticVanNguyetVisibilities();
        }
    }

    private void SetBedroomNpcVisualVisible(bool visible)
    {
        CacheBedroomNpcVisualsOnce();
        if (_cachedBedroomNpcRenderers == null)
        {
            return;
        }

        for (int i = 0; i < _cachedBedroomNpcRenderers.Length; i++)
        {
            if (_cachedBedroomNpcRenderers[i] != null && _cachedBedroomNpcRenderers[i].enabled != visible)
            {
                _cachedBedroomNpcRenderers[i].enabled = visible;
            }
        }
    }

    private void CacheBedroomNpcVisualsOnce()
    {
        if (_hasAttemptedNpcCache && _cachedBedroomNpcRenderers != null)
        {
            return;
        }

        _hasAttemptedNpcCache = true;
        List<SpriteRenderer> collected = new List<SpriteRenderer>(8);
        NpcPoseStateController[] poses = FindObjectsByType<NpcPoseStateController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < poses.Length; i++)
        {
            if (poses[i] == null) continue;
            SpriteRenderer[] renderers = poses[i].GetComponentsInChildren<SpriteRenderer>(true);
            for (int r = 0; r < renderers.Length; r++)
            {
                if (renderers[r] != null && !collected.Contains(renderers[r]))
                {
                    collected.Add(renderers[r]);
                }
            }
        }

        NpcStoryVisibility[] visibilities = FindObjectsByType<NpcStoryVisibility>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < visibilities.Length; i++)
        {
            if (visibilities[i] == null) continue;
            SpriteRenderer[] renderers = visibilities[i].GetComponentsInChildren<SpriteRenderer>(true);
            for (int r = 0; r < renderers.Length; r++)
            {
                if (renderers[r] != null && !collected.Contains(renderers[r]))
                {
                    collected.Add(renderers[r]);
                }
            }
        }

        _cachedBedroomNpcRenderers = collected.ToArray();
    }

    // ================= LỚP PHỦ NỀN TỐI CUTSCENE ĐÊM NGÀY 5 (DƯỚI DIALOGUECANVAS) =================

    private void EnsureCutsceneBackdropOverlay()
    {
        if (_cutsceneBackdropCanvas != null && _cutsceneBackdropImage != null)
        {
            return;
        }

        int dialogueSortingOrder = ResolveDialogueCanvasSortingOrder();
        GameObject canvasGO = new GameObject("Day5CutsceneBackdropCanvas", typeof(RectTransform), typeof(Canvas));
        canvasGO.transform.SetParent(transform, false);

        _cutsceneBackdropCanvas = canvasGO.GetComponent<Canvas>();
        _cutsceneBackdropCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _cutsceneBackdropCanvas.overrideSorting = true;
        // Đặt ngay dưới DialogueCanvas (sortingOrder = dialogueSortingOrder - 1, VD: -1 < 0)
        // để che phủ hoàn toàn 2D World (Phòng Ngủ) nhưng giữ hộp thoại & chân dung nổi rõ phía trên
        _cutsceneBackdropCanvas.sortingOrder = dialogueSortingOrder - 1;

        GameObject imgGO = new GameObject("BackdropOverlay", typeof(RectTransform), typeof(Image));
        imgGO.transform.SetParent(canvasGO.transform, false);
        RectTransform rt = imgGO.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        _cutsceneBackdropImage = imgGO.GetComponent<Image>();
        _cutsceneBackdropImage.color = new Color(0f, 0f, 0f, 0f);
        _cutsceneBackdropImage.raycastTarget = false;
        canvasGO.SetActive(false);
    }

    private static int ResolveDialogueCanvasSortingOrder()
    {
        if (DialogueManager.Instance != null)
        {
            Canvas dlgCanvas = DialogueManager.Instance.GetComponentInParent<Canvas>();
            if (dlgCanvas == null)
            {
                dlgCanvas = DialogueManager.Instance.GetComponentInChildren<Canvas>(true);
            }

            if (dlgCanvas != null)
            {
                return dlgCanvas.sortingOrder;
            }
        }

        return 0;
    }

    private void SetCutsceneBackdropAlpha(float targetAlpha, float fadeDuration)
    {
        EnsureCutsceneBackdropOverlay();
        if (_cutsceneBackdropCanvas == null || _cutsceneBackdropImage == null)
        {
            return;
        }

        // Đồng bộ lại sortingOrder phòng trường hợp DialogueManager khởi tạo sau
        _cutsceneBackdropCanvas.sortingOrder = ResolveDialogueCanvasSortingOrder() - 1;

        StopBackdropFadeCoroutine();
        float clampedTarget = Mathf.Clamp01(targetAlpha);

        if (clampedTarget <= 0.001f && fadeDuration <= 0.001f)
        {
            _cutsceneBackdropImage.color = new Color(0f, 0f, 0f, 0f);
            _cutsceneBackdropCanvas.gameObject.SetActive(false);
            return;
        }

        if (!_cutsceneBackdropCanvas.gameObject.activeSelf)
        {
            _cutsceneBackdropCanvas.gameObject.SetActive(true);
        }

        if (fadeDuration <= 0.001f || !isActiveAndEnabled)
        {
            _cutsceneBackdropImage.color = new Color(0f, 0f, 0f, clampedTarget);
            return;
        }

        _backdropFadeCoroutine = StartCoroutine(FadeCutsceneBackdropRoutine(clampedTarget, fadeDuration));
    }

    private IEnumerator FadeCutsceneBackdropRoutine(float targetAlpha, float duration)
    {
        try
        {
            float startAlpha = _cutsceneBackdropImage != null ? _cutsceneBackdropImage.color.a : 0f;
            float elapsed = 0f;

            while (elapsed < duration && _cutsceneBackdropImage != null)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float a = Mathf.Lerp(startAlpha, targetAlpha, t);
                _cutsceneBackdropImage.color = new Color(0f, 0f, 0f, a);
                yield return null;
            }

            if (_cutsceneBackdropImage != null)
            {
                _cutsceneBackdropImage.color = new Color(0f, 0f, 0f, targetAlpha);
            }

            if (targetAlpha <= 0.001f && _cutsceneBackdropCanvas != null)
            {
                _cutsceneBackdropCanvas.gameObject.SetActive(false);
            }
        }
        finally
        {
            _backdropFadeCoroutine = null;
        }
    }

    private void HideCutsceneBackdropImmediate()
    {
        StopBackdropFadeCoroutine();
        if (_cutsceneBackdropImage != null)
        {
            _cutsceneBackdropImage.color = new Color(0f, 0f, 0f, 0f);
        }

        if (_cutsceneBackdropCanvas != null && _cutsceneBackdropCanvas.gameObject.activeSelf)
        {
            _cutsceneBackdropCanvas.gameObject.SetActive(false);
        }
    }

    private void StopBackdropFadeCoroutine()
    {
        if (_backdropFadeCoroutine != null)
        {
            StopCoroutine(_backdropFadeCoroutine);
            _backdropFadeCoroutine = null;
        }
    }

    private void HandleDialogueLineDisplayed(string dialogueId, int lineIdx, DialogueLine line)
    {
        if (CurrentStage != Chapter1Stage.Day5_LuQuet || string.IsNullOrEmpty(dialogueId))
        {
            return;
        }

        if (string.Equals(dialogueId, "ngay_5_dinh_diem_lu_quet", StringComparison.Ordinal))
        {
            // Câu 0-1: Radio phát cảnh báo trong Phòng Ngủ tối mờ (65% đen)
            if (lineIdx <= 1)
            {
                SetCutsceneBackdropAlpha(0.65f, 0.25f);
            }
            // Câu 2-3 ("[RẦM! Mặt đất rung chuyển dữ dội...]"): phủ đen đặc 96% che hẳn Phòng Ngủ nguyên vẹn
            else if (lineIdx < 4)
            {
                SetCutsceneBackdropAlpha(0.96f, 0.30f);
            }
            // Câu 4 trở đi ("[Bạn bế Vân Nguyệt chui qua khung cửa sổ vỡ...]"): đen tuyệt đối 100% nổi bật chân dung & hộp thoại lũ quét
            else
            {
                SetCutsceneBackdropAlpha(1.0f, 0.25f);
            }
        }
        else if (string.Equals(dialogueId, "end_scene_lu_quet", StringComparison.Ordinal))
        {
            SetCutsceneBackdropAlpha(1.0f, 0f);
        }
    }

    private bool IsExteriorCutsceneRoom(string roomId)
    {
        if (string.IsNullOrEmpty(roomId))
        {
            return false;
        }

        return (!string.IsNullOrEmpty(tramDungChanRoomId) && string.Equals(roomId, tramDungChanRoomId, StringComparison.OrdinalIgnoreCase))
               || (!string.IsNullOrEmpty(deoMenhKhuRoomId) && string.Equals(roomId, deoMenhKhuRoomId, StringComparison.OrdinalIgnoreCase))
               || (!string.IsNullOrEmpty(boSuoiRoomId) && string.Equals(roomId, boSuoiRoomId, StringComparison.OrdinalIgnoreCase))
               || (!string.IsNullOrEmpty(phongBenhVienRoomId) && string.Equals(roomId, phongBenhVienRoomId, StringComparison.OrdinalIgnoreCase));
    }

    private void SetMainCharacterVisualVisible(bool isVisible)
    {
        CachePlayerVisualsOnce();
        if (_cachedPlayerRenderers == null)
        {
            return;
        }

        for (int i = 0; i < _cachedPlayerRenderers.Length; i++)
        {
            if (_cachedPlayerRenderers[i] != null && _cachedPlayerRenderers[i].enabled != isVisible)
            {
                _cachedPlayerRenderers[i].enabled = isVisible;
            }
        }
    }

    private void CachePlayerVisualsOnce()
    {
        if (_hasAttemptedPlayerCache && _cachedPlayerController != null)
        {
            return;
        }

        _hasAttemptedPlayerCache = true;
        _cachedPlayerController = FindFirstObjectByType<PlayerController>(FindObjectsInactive.Include);
        if (_cachedPlayerController != null)
        {
            _cachedPlayerRenderers = _cachedPlayerController.GetComponentsInChildren<SpriteRenderer>(true);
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
            _subscribedDialogueManager.OnDialogueLineDisplayed += HandleDialogueLineDisplayed;
            _subscribedDialogueManager.OnDialogueSequenceEnded += HandleDialogueEnded;
        }
    }

    private void UnsubscribeDialogueEvents()
    {
        if (_subscribedDialogueManager != null)
        {
            _subscribedDialogueManager.OnDialogueStarted -= HandleDialogueStarted;
            _subscribedDialogueManager.OnDialogueLineDisplayed -= HandleDialogueLineDisplayed;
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

    private void BeginEscortingVanNguyet()
    {
        if (HasEscortedVanNguyet())
        {
            return;
        }

        if (GameStateManager.Instance != null)
        {
            GameStateManager.Instance.SetPuzzleState(FlagEscortingVanNguyet, true);
            GameStateManager.Instance.SaveGameProgress();
        }

        // Ẩn ngay NPC_VanNguyet bản tĩnh ngoài Sảnh Chính để tránh phân thân 2 Vân Nguyệt cùng lúc
        RefreshStaticVanNguyetVisibilities();

        EscortFollowerController follower = ResolveEscortFollowerOnce();
        if (follower != null)
        {
            RoomNode currentRoom = RoomTransitionManager.Instance != null ? RoomTransitionManager.Instance.CurrentRoom : null;
            follower.SetEscortActive(true, currentRoom);
        }
    }

    private void QueueEscortArrivalDialogueInBedroom()
    {
        if (!IsEscortingVanNguyet())
        {
            return;
        }

        // Khóa di chuyển tạm thời ngay khi vào Room_PhongNgu, tuyệt đối KHÔNG reset Global Light 2D = 0f + PlayerAmbientGlow
        if (GameStateManager.Instance != null)
        {
            GameStateManager.Instance.ChangeState(GameState.Cutscene);
        }

        StopPendingRoomDialogueCoroutine();

        if (RoomTransitionManager.Instance != null && RoomTransitionManager.Instance.IsTransitioning)
        {
            _pendingRoomDialogueCoroutine = StartCoroutine(WaitRoomFadeThenStartEscortArrivalRoutine());
            return;
        }

        StartInlineDialogueSafe(Night1EscortArrivedSequence);
    }

    private IEnumerator WaitRoomFadeThenStartEscortArrivalRoutine()
    {
        try
        {
            // Chờ Fade chuyển phòng xong rồi mở thoại trấn an; giữ khóa Cutscene liên tục để người chơi không trượt đi mất
            while (RoomTransitionManager.Instance != null && RoomTransitionManager.Instance.IsTransitioning)
            {
                yield return null;
            }

            if (IsEscortingVanNguyet())
            {
                if (GameStateManager.Instance != null)
                {
                    GameStateManager.Instance.ChangeState(GameState.Cutscene);
                }

                StartInlineDialogueSafe(Night1EscortArrivedSequence);
            }
        }
        finally
        {
            _pendingRoomDialogueCoroutine = null;
        }
    }

    private void CompleteVanNguyetEscortInBedroom()
    {
        EscortFollowerController follower = ResolveEscortFollowerOnce();
        if (follower != null)
        {
            follower.SetEscortActive(false);
        }

        if (GameStateManager.Instance != null)
        {
            // Xóa cờ đang dẫn đường qua RemoveFlag và bật cờ đã đưa Vân Nguyệt vào Phòng Ngủ an toàn
            GameStateManager.Instance.RemoveFlag(FlagEscortingVanNguyet);
            GameStateManager.Instance.SetPuzzleState(FlagEscortedVanNguyet, true);
            GameStateManager.Instance.SaveGameProgress();
        }

        // Hiện ngay bản tĩnh Vân Nguyệt trong Room_PhongNgu và giữ ẩn ở phòng cũ
        RefreshStaticVanNguyetVisibilities();

        // Mở khóa di chuyển cho MainCharacter sau khi thoại trấn an khép lại (giữ nguyên ánh sáng cúp điện 0f)
        if (GameStateManager.Instance != null
            && (DialogueManager.Instance == null || !DialogueManager.Instance.IsDialogueActive))
        {
            GameStateManager.Instance.ChangeState(GameState.FreeRoam);
        }
    }

    private EscortFollowerController ResolveEscortFollowerOnce()
    {
        if (escortFollower == null)
        {
            escortFollower = FindFirstObjectByType<EscortFollowerController>(FindObjectsInactive.Include);
        }
        return escortFollower;
    }

    private void RefreshStaticVanNguyetVisibilities()
    {
        if (staticVanNguyetVisibilities != null && staticVanNguyetVisibilities.Length > 0)
        {
            for (int i = 0; i < staticVanNguyetVisibilities.Length; i++)
            {
                if (staticVanNguyetVisibilities[i] != null)
                {
                    staticVanNguyetVisibilities[i].RefreshVisibility();
                }
            }
            return;
        }

        // Fallback dự phòng khi Scene chưa chạy Menu 35 nối mảng staticVanNguyetVisibilities
        NpcStoryVisibility[] allVisibilities = FindObjectsByType<NpcStoryVisibility>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < allVisibilities.Length; i++)
        {
            if (allVisibilities[i] != null)
            {
                allVisibilities[i].RefreshVisibility();
            }
        }
    }

    private void HandleSaveLoaded()
    {
        HideCutsceneBackdropImmediate();
        if (_worldCharactersHiddenForCutscene)
        {
            SetWorldCharactersVisualVisible(true);
        }
        SyncMainCharacterVisibilityForCurrentRoom();
        SyncEscortFollowerStateFromGameState();
    }

    private void TrySubscribeGameStateEvents()
    {
        if (_subscribedGameStateManager == null && GameStateManager.Instance != null)
        {
            _subscribedGameStateManager = GameStateManager.Instance;
            _subscribedGameStateManager.OnSaveLoaded += HandleSaveLoaded;
        }
    }

    private void UnsubscribeGameStateEvents()
    {
        if (_subscribedGameStateManager != null)
        {
            _subscribedGameStateManager.OnSaveLoaded -= HandleSaveLoaded;
            _subscribedGameStateManager = null;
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

    private void TrySubscribeLightboxEvents()
    {
        LightboxClueUIController target = lightboxClueController != null ? lightboxClueController : LightboxClueUIController.Instance;
        if (_subscribedLightboxController == null && target != null)
        {
            _subscribedLightboxController = target;
            _subscribedLightboxController.OnClueSolved += HandleLightboxClueSolved;
        }
    }

    private void UnsubscribeLightboxEvents()
    {
        if (_subscribedLightboxController != null)
        {
            _subscribedLightboxController.OnClueSolved -= HandleLightboxClueSolved;
            _subscribedLightboxController = null;
        }
    }

    private void HandleLightboxClueSolved()
    {
        if (GameStateManager.Instance == null)
        {
            return;
        }

        // Bật cờ manh mối Phòng Y Tế và lưu ngay xuống file Save để giữ nguyên khi thoát ra MainMenu rồi bấm Tiếp tục
        GameStateManager.Instance.SetPuzzleState(FlagFoundMedicineClue, true);
        GameStateManager.Instance.SaveGameProgress();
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
        SyncEscortFollowerStateFromGameState();
        Debug.Log($"[Chapter1Director][Debug] Đã nhảy tới Đêm 1 (CurrentStage = {CurrentStage}). Có thể test dẫn Vân Nguyệt & nối cầu chì.");
    }

    [ContextMenu("Debug: Nhảy tới Ngày 2")]
    private void DebugJumpToDay2_3()
    {
        if (!ValidateEditorDebugJump()) return;

        GameStateManager.Instance.SetPuzzleState(FlagDaDenHomestay, true);
        GameStateManager.Instance.SetPuzzleState(FlagNhanChiaKhoaKho, true);
        GameStateManager.Instance.SetPuzzleState(FlagEscortedVanNguyet, true);
        GameStateManager.Instance.SetPuzzleState("Da_Noi_Cau_Chi", true);
        GameStateManager.Instance.SetPuzzleState(FlagDaDocBaiBaoCu, true);
        GameStateManager.Instance.SetPuzzleState(FlagSanSangNguDem1, true);
        GameStateManager.Instance.SetPuzzleState(FlagKhamPhaBietThu, true);
        CurrentStage = ResolveCurrentStageFromState();
        ApplyAudioForStage(CurrentStage, playTransitionSfx: false);
        SyncEscortFollowerStateFromGameState();
        Debug.Log($"[Chapter1Director][Debug] Đã nhảy tới Ngày 2 (CurrentStage = {CurrentStage}). Đã mở khóa cửa Phòng Cô Chủ.");
    }

    [ContextMenu("Debug: Nhảy tới Ngày 4")]
    private void DebugJumpToDay4()
    {
        if (!ValidateEditorDebugJump()) return;

        GameStateManager.Instance.SetPuzzleState(FlagDaDenHomestay, true);
        GameStateManager.Instance.SetPuzzleState(FlagNhanChiaKhoaKho, true);
        GameStateManager.Instance.SetPuzzleState(FlagEscortedVanNguyet, true);
        GameStateManager.Instance.SetPuzzleState("Da_Noi_Cau_Chi", true);
        GameStateManager.Instance.SetPuzzleState(FlagDaDocBaiBaoCu, true);
        GameStateManager.Instance.SetPuzzleState(FlagKhamPhaBietThu, true);
        GameStateManager.Instance.SetPuzzleState(FlagDaDocNhatKyCoChu, true);
        GameStateManager.Instance.SetPuzzleState(FlagDaXemAnhBeGai, true);
        GameStateManager.Instance.SetPuzzleState(FlagBatDauTimThuoc, true);
        CurrentStage = ResolveCurrentStageFromState();
        ApplyAudioForStage(CurrentStage, playTransitionSfx: false);
        SyncEscortFollowerStateFromGameState();
        Debug.Log($"[Chapter1Director][Debug] Đã nhảy tới Ngày 4 (CurrentStage = {CurrentStage}). Đã mở khóa Phòng Y Tế và cho phép đưa thuốc cho Vân Nguyệt.");
    }

    [ContextMenu("Debug: Nhảy tới Ngày 6 Bờ suối")]
    private void DebugJumpToDay6Lakeside()
    {
        if (!ValidateEditorDebugJump()) return;

        GameStateManager.Instance.SetPuzzleState(FlagDaDenHomestay, true);
        GameStateManager.Instance.SetPuzzleState(FlagNhanChiaKhoaKho, true);
        GameStateManager.Instance.SetPuzzleState(FlagEscortedVanNguyet, true);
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
                EnterExteriorCutsceneRoom(boSuoiRoomId);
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
