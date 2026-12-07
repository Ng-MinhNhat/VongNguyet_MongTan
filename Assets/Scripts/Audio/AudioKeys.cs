/// <summary>
/// Tập trung toàn bộ hằng số mã khóa âm thanh (BGM, Ambience, SFX) cho toàn dự án.
/// Dùng hằng số thay vì gõ chuỗi trực tiếp (magic string) để chống lỗi sai chính tả (typo) khi tra cứu
/// trên AudioLibrary và giúp dễ dàng mở rộng thêm nhóm khóa cho Chapter 2, 3 về sau.
/// </summary>
public static class AudioKeys
{
    // ================= BGM (NHẠC NỀN — STEREO SEAMLESS LOOP) =================

    public const string BGM_MainMenu = "BGM_MainMenu";
    public const string BGM_Mansion_Calm = "BGM_Mansion_Calm";
    public const string BGM_Mansion_Tension = "BGM_Mansion_Tension";
    public const string BGM_Flood_Panic = "BGM_Flood_Panic";
    public const string BGM_Epilogue = "BGM_Epilogue";
    public const string BGM_Ending_Bad = "BGM_Ending_Bad";
    public const string BGM_Ending_Open = "BGM_Ending_Open";

    // ================= AMBIENCE (MÔI TRƯỜNG — STEREO SEAMLESS LOOP) =================

    public const string AMB_Rain_Light = "AMB_Rain_Light";
    public const string AMB_Rain_Heavy = "AMB_Rain_Heavy";
    public const string AMB_Mansion_Silent = "AMB_Mansion_Silent";
    public const string AMB_Stream_Morning = "AMB_Stream_Morning";
    public const string AMB_Hospital_Monitor = "AMB_Hospital_Monitor";

    // ================= SFX (HIỆU ỨNG — MONO TỨC THÌ) =================

    public const string SFX_UI_Click = "SFX_UI_Click";
    public const string SFX_Door_Open = "SFX_Door_Open";
    public const string SFX_Door_Locked = "SFX_Door_Locked";
    public const string SFX_Item_Pickup = "SFX_Item_Pickup";
    public const string SFX_Paper_Rustle = "SFX_Paper_Rustle";
    public const string SFX_Fuse_Switch = "SFX_Fuse_Switch";
    public const string SFX_Power_Out = "SFX_Power_Out";
    public const string SFX_Power_On = "SFX_Power_On";
    public const string SFX_Keypad_Beep = "SFX_Keypad_Beep";
    public const string SFX_Keypad_Success = "SFX_Keypad_Success";
    public const string SFX_Keypad_Error = "SFX_Keypad_Error";
    public const string SFX_Medicine_Pick = "SFX_Medicine_Pick";
    public const string SFX_Thunder = "SFX_Thunder";
    public const string SFX_FlashFlood = "SFX_FlashFlood";
    public const string SFX_Footstep = "SFX_Footstep";
    public const string SFX_Ending_ChairFall = "SFX_Ending_ChairFall";
    public const string SFX_DialogueBlip = "SFX_DialogueBlip";
}
