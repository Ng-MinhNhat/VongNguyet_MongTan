using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// ScriptableObject tập trung bảng màu chủ đề UI phong cách Detention cổ điển (DRY, dùng chung đa Canvas & đa Chapter).
/// Lưu tại Assets/Data/UI/UITheme_Detention.asset để mọi Editor Script và UI Controller tái sử dụng đồng bộ.
/// </summary>
[CreateAssetMenu(fileName = "UITheme_Detention", menuName = "Vong Nguyet/UI/UI Theme")]
public class UIThemeSO : ScriptableObject
{
    [Header("Nền khung & Nút (Tông than tối cổ điển)")]
    [Tooltip("Nền tối than cổ điển dùng cho hộp thoại chính, khung nhắc tương tác và cửa sổ lớn (#141210, alpha 0.90).")]
    public Color panelBgColor = new Color(0.078431375f, 0.07058824f, 0.0627451f, 0.90f);

    [Tooltip("Nền dịu hơn dùng cho nút HUD, khung tên nhân vật và nút lựa chọn thoại (#1C1916, alpha 0.84).")]
    public Color panelBgSoftColor = new Color(0.10980392f, 0.09803922f, 0.08627451f, 0.84f);

    [Header("Viền & Điểm nhấn hổ phách")]
    [Tooltip("Màu viền đồng cũ mảnh dùng cho Outline khung và nút (#6E5A42, alpha 0.85).")]
    public Color borderColor = new Color(0.43137255f, 0.3529412f, 0.25882354f, 0.85f);

    [Tooltip("Màu điểm nhấn hổ phách dùng cho tên nhân vật, viền tên, badge số lượng túi đồ (#C2934B).")]
    public Color accentColor = new Color(0.7607843f, 0.5764706f, 0.29411766f, 1f);

    [Header("Màu chữ TextMeshPro")]
    [Tooltip("Màu chữ nội dung chính tông giấy cũ dịu mắt trên nền tối (#EAE0CC).")]
    public Color textPrimaryColor = new Color(0.91764706f, 0.8784314f, 0.8f, 1f);

    [Tooltip("Màu chữ phụ / gợi ý thao tác (#A89F8F).")]
    public Color textMutedColor = new Color(0.65882355f, 0.62352943f, 0.56078434f, 1f);

    [Header("Trạng thái tương tác nút (ColorBlock chuẩn Selectable, 0-GC)")]
    [Tooltip("Màu nền nút khi rê chuột / chọn (#2E2720).")]
    public Color buttonHoverColor = new Color(0.18039216f, 0.15294118f, 0.1254902f, 0.95f);

    [Tooltip("Màu nền nút khi nhấn giữ (#423526).")]
    public Color buttonPressedColor = new Color(0.25882354f, 0.20784314f, 0.14901961f, 0.98f);

    /// <summary>
    /// Tạo ColorBlock chuẩn cho Selectable/Button (dùng với Image.color = Color.white để hiển thị chính xác màu chủ đề).
    /// </summary>
    public ColorBlock CreateButtonColorBlock()
    {
        ColorBlock cb = ColorBlock.defaultColorBlock;
        cb.normalColor = panelBgSoftColor;
        cb.highlightedColor = buttonHoverColor;
        cb.pressedColor = buttonPressedColor;
        cb.selectedColor = buttonHoverColor;
        cb.disabledColor = new Color(panelBgColor.r, panelBgColor.g, panelBgColor.b, 0.55f);
        cb.colorMultiplier = 1f;
        cb.fadeDuration = 0.08f;
        return cb;
    }

    /// <summary>Màu chữ tối đậm dùng trên nền điểm nhấn hổ phách (VD: số đếm trong badge túi đồ #141210).</summary>
    public Color GetDarkTextOnAccentColor()
    {
        return new Color(panelBgColor.r, panelBgColor.g, panelBgColor.b, 1f);
    }

    /// <summary>Mã Hex RGB (6 ký tự, không gồm #) của màu accent để dùng cho Rich Text TMP như [E].</summary>
    public string GetAccentHexRgb()
    {
        return ColorUtility.ToHtmlStringRGB(accentColor);
    }
}
