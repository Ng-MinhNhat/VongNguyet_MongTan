using UnityEngine;

/// <summary>
/// Tiện ích dùng chung (DRY) kiểm tra tầm tương tác giữa MainCharacter và mọi vật thể 2D trong phòng
/// (Cửa chuyển phòng, NPC, Vật phẩm nhặt, Điểm giải đố).
/// Dùng Collider2D.ClosestPoint để xử lý chính xác cả vật thể treo cao trên tường (Hộp đèn soi phim) lẫn cửa rộng.
/// </summary>
public static class InteractionRangeUtility
{
    /// <summary>Tầm tương tác mặc định (World Units) phù hợp tỷ lệ chiều cao MainCharacter trên SampleScene.</summary>
    public const float DefaultMaxInteractDistance = 2.4f;

    /// <summary>Thông báo ngắn gọn khi người chơi bấm/chạm tương tác từ quá xa.</summary>
    public const string DefaultTooFarMessage = "Lại gần hơn để tương tác.";

    private const float TooFarToastDuration = 1.2f;
    private const float FeedbackCooldownSeconds = 1.0f;

    private static Transform _cachedPlayerTransform;
    private static float _lastFeedbackUnscaledTime = -10f;

    /// <summary>
    /// Kiểm tra nhân vật chính có đang nằm trong tầm tương tác hợp lệ với target hay không.
    /// </summary>
    public static bool IsPlayerWithinInteractRange(
        Transform player,
        Component target,
        float maxDistance,
        bool isAlreadyInTrigger)
    {
        if (isAlreadyInTrigger)
        {
            return true;
        }

        if (target == null)
        {
            return false;
        }

        Transform resolvedPlayer = player != null ? player : ResolvePlayerTransform();
        if (resolvedPlayer == null)
        {
            // Fallback an toàn nếu chạy test Scene độc lập không có PlayerController
            return true;
        }

        Vector2 playerPos = resolvedPlayer.position;
        Collider2D col = target.GetComponent<Collider2D>();
        Vector2 closestPoint = (col != null && col.enabled)
            ? col.ClosestPoint(playerPos)
            : (Vector2)target.transform.position;

        float safeMaxDistance = Mathf.Max(0.1f, maxDistance);
        return Vector2.Distance(playerPos, closestPoint) <= safeMaxDistance;
    }

    /// <summary>
    /// Kiểm tra tầm tương tác; nếu đứng quá xa sẽ hiển thị thông báo ngắn "Lại gần hơn để tương tác." (có cooldown chống spam)
    /// và trả về false để chặn kích hoạt tương tác từ xa.
    /// </summary>
    public static bool CheckRangeOrNotifyTooFar(
        Component target,
        float maxDistance,
        bool isAlreadyInTrigger,
        string customMessage = null)
    {
        if (IsPlayerWithinInteractRange(null, target, maxDistance, isAlreadyInTrigger))
        {
            return true;
        }

        float now = Time.unscaledTime;
        if (now - _lastFeedbackUnscaledTime >= FeedbackCooldownSeconds)
        {
            _lastFeedbackUnscaledTime = now;
            string msg = string.IsNullOrWhiteSpace(customMessage) ? DefaultTooFarMessage : customMessage;
            InteractionPromptUI.ShowTemporaryFeedback(msg, TooFarToastDuration);
        }

        return false;
    }

    private static Transform ResolvePlayerTransform()
    {
        if (_cachedPlayerTransform != null)
        {
            return _cachedPlayerTransform;
        }

        PlayerController player = Object.FindFirstObjectByType<PlayerController>();
        if (player != null)
        {
            _cachedPlayerTransform = player.transform;
        }

        return _cachedPlayerTransform;
    }
}
