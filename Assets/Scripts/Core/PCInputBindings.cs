using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Tập trung hóa toàn bộ phím tắt PC dùng chung toàn dự án (SOLID, DRY, 0-GC):
/// - Tương tác (Interact): F (hiển thị [F])
/// - Bật / tắt đèn pin (Flashlight): T (hiển thị [T])
/// - Mở / đóng Túi đồ (Inventory): B
/// - Thoát / Tạm dừng (Cancel / Pause): Escape
/// - Tiến thoại (Advance Dialogue): Space (kèm click chuột trái)
/// Hỗ trợ song song cả Unity Input System mới lẫn Legacy Input Manager.
/// </summary>
public static class PCInputBindings
{
    public const KeyCode InteractKey = KeyCode.F;
    public const string InteractKeyLabel = "[F]";

    public const KeyCode FlashlightKey = KeyCode.T;
    public const string FlashlightKeyLabel = "[T]";

    public const KeyCode InventoryKey = KeyCode.B;
    public const KeyCode CancelPauseKey = KeyCode.Escape;
    public const KeyCode AdvanceDialogueKey = KeyCode.Space;

    /// <summary>Một dòng mô tả phím tắt PC dùng chung cho cả MainMenu và PauseCanvas (DRY).</summary>
    public readonly struct ShortcutGuideEntry
    {
        public readonly string KeyLabel;
        public readonly string Description;

        public ShortcutGuideEntry(string keyLabel, string description)
        {
            KeyLabel = keyLabel;
            Description = description;
        }
    }

    /// <summary>Bảng phím tắt PC chuẩn duy nhất dùng chung cho PauseCanvas và MainMenu (không dùng glyph mũi tên đặc biệt dễ lỗi font).</summary>
    public static readonly ShortcutGuideEntry[] ShortcutGuideEntries =
    {
        new ShortcutGuideEntry("A / D  (hoặc  ← / →)", "Di chuyển"),
        new ShortcutGuideEntry("F  /  Chuột trái", "Tương tác / Xác nhận lựa chọn thoại"),
        new ShortcutGuideEntry("W / S  (hoặc  ↑ / ↓)", "Chọn phương án hội thoại"),
        new ShortcutGuideEntry("Space", "Tiến thoại / Bỏ qua cắt cảnh"),
        new ShortcutGuideEntry("B", "Mở / Đóng Túi đồ"),
        new ShortcutGuideEntry("T", "Bật / Tắt Đèn pin"),
        new ShortcutGuideEntry("Esc", "Đóng bảng đang mở / Tạm dừng")
    };

    /// <summary>True ở frame người chơi vừa bấm phím tương tác (F).</summary>
    public static bool WasInteractKeyPressed()
    {
#if ENABLE_INPUT_SYSTEM
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && keyboard.fKey.wasPressedThisFrame)
        {
            return true;
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(InteractKey))
        {
            return true;
        }
#endif
        return false;
    }

    /// <summary>True ở frame người chơi vừa bấm phím bật/tắt Đèn pin (T).</summary>
    public static bool WasFlashlightKeyPressed()
    {
#if ENABLE_INPUT_SYSTEM
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && keyboard.tKey.wasPressedThisFrame)
        {
            return true;
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(FlashlightKey))
        {
            return true;
        }
#endif
        return false;
    }

    /// <summary>True ở frame người chơi vừa bấm phím mở/đóng Túi đồ (B).</summary>
    public static bool WasInventoryKeyPressed()
    {
#if ENABLE_INPUT_SYSTEM
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && keyboard.bKey.wasPressedThisFrame)
        {
            return true;
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(InventoryKey))
        {
            return true;
        }
#endif
        return false;
    }

    /// <summary>True ở frame người chơi vừa bấm phím Thoát / Tạm dừng (Escape).</summary>
    public static bool WasCancelPauseKeyPressed()
    {
#if ENABLE_INPUT_SYSTEM
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
        {
            return true;
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(CancelPauseKey))
        {
            return true;
        }
#endif
        return false;
    }

    /// <summary>True ở frame người chơi vừa bấm phím Tiến thoại (Space).</summary>
    public static bool WasAdvanceDialogueKeyPressed()
    {
#if ENABLE_INPUT_SYSTEM
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && keyboard.spaceKey.wasPressedThisFrame)
        {
            return true;
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(AdvanceDialogueKey))
        {
            return true;
        }
#endif
        return false;
    }
}
