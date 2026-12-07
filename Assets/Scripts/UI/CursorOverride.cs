using UnityEngine;

/// <summary>
/// Các loại con trỏ chuột động theo ngữ cảnh tương tác (kiểu Detention / Fran Bow).
/// Dễ dàng mở rộng thêm các trạng thái mới (VD: Locked, UseItem) ở các Chapter sau.
/// </summary>
public enum CursorType
{
    Default, // Con trỏ mũi tên mặc định
    Examine, // Con mắt / soi xét (manh mối, tủ thuốc, két sắt, hộp cầu chì, giường...)
    Pickup,  // Bàn tay cầm nắm (vật phẩm nhặt được WorldItemPickup)
    Door,    // Mũi tên chuyển phòng / lối ra mép màn hình
    Talk     // Bong bóng hội thoại (NPC như Vân Nguyệt, Bà quản gia...)
}

/// <summary>
/// Component tùy chọn gắn đè lên các đối tượng đặc biệt (VD: Interact_VanNguyet_Sot -> Talk)
/// để chỉ định trực tiếp kiểu con trỏ chuột mà không cần sửa mã nguồn lõi của CustomCursorManager.
/// </summary>
[DisallowMultipleComponent]
public class CursorOverride : MonoBehaviour
{
    [Header("Ghi đè kiểu con trỏ chuột")]
    [Tooltip("Kiểu con trỏ chuột sẽ hiển thị khi rê chuột vào Collider2D của đối tượng này.")]
    public CursorType overrideType = CursorType.Examine;
}
