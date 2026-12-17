using System;

/// <summary>
/// Bộ phân giải mục tiêu hiện tại (Current Objective) cho Chương 1 theo kiến trúc thuần C# (SOLID, 0-GC).
/// Kiểm tra ngược từ mốc tiến độ xa nhất về đầu game dựa trên đúng các cờ cốt truyện thực tế trong
/// GameStateManager / Chapter1Director / MedicineCabinetUIController / InventoryManager.
/// Dễ mở rộng sang Chapter2ObjectiveResolver khi phát triển các chương sau.
/// </summary>
public static class Chapter1ObjectiveResolver
{
    // Tên các cờ cốt truyện & vật phẩm thực tế đang vận hành trong Chương 1 (khớp 100% Chapter1Director & MedicineCabinetUIController)
    public const string FlagKichHoatCredit = "Kich_Hoat_Credit";
    public const string FlagHoanThanhGame = "Hoan_Thanh_Game";
    public const string FlagThucTinhBenhVien = "Thuc_Tinh_Benh_Vien";
    public const string FlagMainBiNgat = "Main_Bi_Ngat";
    public const string FlagDaSuaRadioNgay5 = "Da_Sua_Radio_Ngay_5";
    public const string FlagDaTroChuyenVanNguyetNgay5 = "Da_Tro_Chuyen_Van_Nguyet_Ngay_5";
    public const string FlagDaLapPinRadio = "Da_Lap_Pin_Radio";
    public const string FlagDaLapAngTenRadio = "Da_Lap_AngTen_Radio";
    public const string FlagVuotQuaNgay4 = "Vuot_Qua_Ngay_4";
    public const string FlagBatDauTimThuoc = "Bat_Dau_Tim_Thuoc";
    public const string FlagDaKiemTraTiengDongNgay3 = "Da_Kiem_Tra_Tieng_Dong_Ngay_3";
    public const string FlagBatDauNgay3 = "Bat_Dau_Ngay_3";
    public const string FlagDaDocNhatKyCoChu = "Da_Doc_Nhat_Ky_Co_Chu";
    public const string FlagDaXemAnhBeGai = "Da_Xem_Anh_Be_Gai";
    public const string FlagKhamPhaBietThu = "Kham_Pha_Biet_Thu";
    public const string FlagNhanChiaKhoaKho = "Nhan_Chia_Khoa_Kho";
    public const string FlagDaDenHomestay = "Da_Den_Homestay";
    public const string ItemIdThuocHaSot = "Ch1_ThuocHaSot";
    public const string ItemIdPinRadio = "Ch1_PinRadio";
    public const string ItemIdAngTenRadio = "Ch1_AngTenRadio";

    // Các chuỗi mục tiêu tiếng Việt ngắn gọn (tối đa 1 dòng) dùng hằng số tĩnh để không cấp phát rác GC
    private const string ObjectiveEmpty = "";
    private const string ObjectiveStartGame = "Trò chuyện cùng Vân Nguyệt và tìm chỗ trú mưa";
    private const string ObjectiveEscortVanNguyet = "Đưa Vân Nguyệt về phòng nghỉ";
    private const string ObjectiveFixFuseBox = "Kiểm tra và sửa hộp cầu chì để khôi phục điện";
    private const string ObjectiveRestAfterFuseBox = "Quay về phòng nghỉ ngơi cùng Vân Nguyệt sau hành trình dài.";
    private const string ObjectiveExploreMansion = "Khám phá biệt thự và tìm kiếm manh mối";
    private const string ObjectiveReturnToVanNguyetDay2 = "Quay về phòng bàn bạc với Vân Nguyệt về những manh mối vừa tìm được.";
    private const string ObjectiveCheckHallDay3 = "Ra Sảnh chính kiểm tra tiếng động lạ";
    private const string ObjectiveReturnToVanNguyetDay3 = "Trời đã tối muộn, quay về phòng trò chuyện cùng Vân Nguyệt.";
    private const string ObjectiveFindMedicineClue = "Tìm manh mối thuốc hạ sốt trong Phòng Y Tế";
    private const string ObjectiveTakeMedicine = "Lấy đúng lọ thuốc hạ sốt trong Tủ thuốc";
    private const string ObjectiveDeliverMedicine = "Mang thuốc hạ sốt về cho Vân Nguyệt";
    private const string ObjectiveFindRadioParts = "Tìm pin (Phòng Kho) và ăng-ten (Phòng Cô Chủ) để sửa chiếc radio cũ ở Sảnh chính";
    private const string ObjectiveRepairRadio = "Quay lại Sảnh chính sửa và dò sóng chiếc radio cũ để tìm tin cứu hộ";
    private const string ObjectiveReturnToVanNguyetDay5 = "Quay về phòng ngủ gặp Vân Nguyệt.";

    /// <summary>
    /// Suy luận chuỗi mục tiêu hiện tại của Chương 1 từ trạng thái cờ thực tế trong GameStateManager
    /// (kiểm tra ngược từ tiến độ xa nhất về đầu game). Trả về chuỗi rỗng "" khi đã vào đoạn kết / hoàn thành.
    /// </summary>
    public static string ResolveCurrentObjective(GameStateManager state)
    {
        if (state == null)
        {
            return ObjectiveStartGame;
        }

        // 1. Đã hoàn thành / vào phân nhánh Ending hoặc cắt cảnh lũ quét chuyển sang kết cục -> tự ẩn thanh mục tiêu
        if (HasFlag(state, FlagKichHoatCredit)
            || HasFlag(state, FlagHoanThanhGame)
            || HasFlag(state, FlagThucTinhBenhVien)
            || HasFlag(state, Chapter1Director.FlagBranchReality)
            || HasFlag(state, Chapter1Director.FlagBranchDream)
            || HasFlag(state, FlagMainBiNgat)
            || HasFlag(state, FlagDaTroChuyenVanNguyetNgay5))
        {
            return ObjectiveEmpty;
        }

        // 2. Ban ngày Ngày 5 — Khôi phục Radio & Chuẩn bị sơ tán
        if (HasFlag(state, FlagVuotQuaNgay4))
        {
            if (HasFlag(state, FlagDaSuaRadioNgay5))
            {
                return ObjectiveReturnToVanNguyetDay5;
            }

            bool hasPin = HasFlag(state, FlagDaLapPinRadio)
                          || (InventoryManager.Instance != null && InventoryManager.Instance.HasItem(ItemIdPinRadio));
            bool hasAntenna = HasFlag(state, FlagDaLapAngTenRadio)
                              || (InventoryManager.Instance != null && InventoryManager.Instance.HasItem(ItemIdAngTenRadio));
            return (hasPin && hasAntenna) ? ObjectiveRepairRadio : ObjectiveFindRadioParts;
        }

        // 3. Ngày 4 — Chuỗi nhiệm vụ tìm thuốc hạ sốt cho Vân Nguyệt
        if (HasFlag(state, FlagBatDauTimThuoc))
        {
            bool hasMedicine = HasFlag(state, MedicineCabinetUIController.CollectedFlagId)
                               || (InventoryManager.Instance != null && InventoryManager.Instance.HasItem(ItemIdThuocHaSot));
            if (hasMedicine)
            {
                return ObjectiveDeliverMedicine;
            }

            if (HasFlag(state, Chapter1Director.FlagFoundMedicineClue))
            {
                return ObjectiveTakeMedicine;
            }

            return ObjectiveFindMedicineClue;
        }

        // 4. Ngày 2–3 — Khám phá biệt thự tìm 2 manh mối -> Ngày 3: Cô lập (kiểm tra tiếng động ở Sảnh chính) -> về Phòng Ngủ sang Ngày 4
        if (HasFlag(state, Chapter1Director.FlagDaHoanThanhDem1) || HasFlag(state, FlagKhamPhaBietThu))
        {
            if (HasFlag(state, FlagDaKiemTraTiengDongNgay3))
            {
                return ObjectiveReturnToVanNguyetDay3;
            }

            if (HasFlag(state, FlagBatDauNgay3))
            {
                return ObjectiveCheckHallDay3;
            }

            bool foundBothClues = HasFlag(state, FlagDaDocNhatKyCoChu) && HasFlag(state, FlagDaXemAnhBeGai);
            return foundBothClues ? ObjectiveReturnToVanNguyetDay2 : ObjectiveExploreMansion;
        }

        // 4. Đêm 1 — Đã sửa xong hộp cầu chì -> về phòng ngủ kiểm tra Vân Nguyệt & nghỉ ngơi
        if (HasFlag(state, Chapter1Director.FlagDaSuaCauChi) || HasFlag(state, FuseBoxUIController.SolvedFlagId))
        {
            return ObjectiveRestAfterFuseBox;
        }

        // 5. Đêm 1 — Đã đưa Vân Nguyệt về phòng nghỉ -> đi sửa hộp cầu chì khôi phục điện
        if (HasFlag(state, Chapter1Director.FlagEscortedVanNguyet))
        {
            return ObjectiveFixFuseBox;
        }

        // 6. Đêm 1 — Đang hộ tống Vân Nguyệt hoặc đã đến biệt thự / vừa cúp điện chưa đưa Vân Nguyệt về phòng
        if (HasFlag(state, Chapter1Director.FlagEscortingVanNguyet)
            || HasFlag(state, FlagNhanChiaKhoaKho)
            || HasFlag(state, FlagDaDenHomestay))
        {
            return ObjectiveEscortVanNguyet;
        }

        // 7. Đầu game (Trạm dừng chân / trên đường lên đèo)
        return ObjectiveStartGame;
    }

    private static bool HasFlag(GameStateManager state, string flagName)
    {
        if (state == null || string.IsNullOrEmpty(flagName))
        {
            return false;
        }

        return state.GetPuzzleState(flagName)
               || !string.IsNullOrEmpty(state.GetPuzzleStateString(flagName));
    }
}
