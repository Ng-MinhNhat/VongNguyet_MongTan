using UnityEngine;

/// <summary>
/// Quản lý phát tiếng bước chân (Footsteps SFX) cho MainCharacter theo nguyên tắc Single Responsibility (0-GC):
/// - Chỉ đếm nhịp khi nhân vật thực sự dịch chuyển ngang trên sàn, không bị khóa điều khiển và Time.timeScale > 0.
/// - Chọn ngẫu nhiên 1 trong 3 biến thể clip (tránh lặp trùng đúng clip vừa phát ở bước ngay trước đó)
///   kèm biến thiên pitch nhẹ (0.93f – 1.07f) phát qua AudioManager.Instance.
/// </summary>
public class PlayerFootstepAudio : MonoBehaviour
{
    private const float InitialStepLeadDelay = 0.08f;

    [Header("Bộ âm thanh bước chân (0-GC)")]
    [Tooltip("Danh sách 3 biến thể tiếng bước chân (SFX_Footstep_01..03) phát luân phiên ngẫu nhiên không trùng bước liền kề.")]
    [SerializeField] private AudioClip[] footstepClips;

    [Tooltip("Chu kỳ thời gian (giây) giữa 2 tiếng bước chân liên tiếp khi đang đi bộ.")]
    [Min(0.15f)]
    [SerializeField] private float stepInterval = 0.42f;

    [Tooltip("Âm lượng gốc của tiếng bước chân trước khi nhân với Master & SFX Volume trong AudioManager.")]
    [Range(0f, 1.5f)]
    [SerializeField] private float footstepVolume = 0.5f;

    [Header("Ngưỡng di chuyển & Biến thiên cao độ")]
    [Tooltip("Khoảng dịch chuyển ngang tối thiểu mỗi nhịp vật lý để xác nhận nhân vật đang bước thật (tránh kêu khi đứng tì tường).")]
    [Min(0.0005f)]
    [SerializeField] private float minMoveDisplacementX = 0.002f;

    [Tooltip("Giới hạn dưới của dải biến thiên pitch ngẫu nhiên mỗi bước chân.")]
    [Range(0.7f, 1.3f)]
    [SerializeField] private float pitchMin = 0.93f;

    [Tooltip("Giới hạn trên của dải biến thiên pitch ngẫu nhiên mỗi bước chân.")]
    [Range(0.7f, 1.3f)]
    [SerializeField] private float pitchMax = 1.07f;

    // Trạng thái nội bộ 0-GC
    private float _stepTimer = InitialStepLeadDelay;
    private int _lastClipIndex = -1;

    /// <summary>True nếu đã được gán ít nhất 1 AudioClip bước chân hợp lệ.</summary>
    public bool HasValidClips
    {
        get
        {
            if (footstepClips == null || footstepClips.Length == 0)
            {
                return false;
            }

            for (int i = 0; i < footstepClips.Length; i++)
            {
                if (footstepClips[i] != null)
                {
                    return true;
                }
            }

            return false;
        }
    }

    private void OnEnable()
    {
        ResetStepTimer();
    }

    private void OnDisable()
    {
        ResetStepTimer();
    }

    /// <summary>
    /// Cập nhật bộ đếm bước chân từ PlayerController.FixedUpdate() dựa trên khoảng dịch chuyển thực tế theo trục X.
    /// </summary>
    public void TickMovement(float actualDisplacementX, bool canPlayFootstep, float deltaTime)
    {
        if (!canPlayFootstep || Time.timeScale <= 0.0001f || actualDisplacementX <= minMoveDisplacementX)
        {
            ResetStepTimer();
            return;
        }

        _stepTimer -= deltaTime;
        if (_stepTimer <= 0f)
        {
            PlayNextFootstep();
            _stepTimer = Mathf.Max(0.15f, stepInterval);
        }
    }

    /// <summary>
    /// Đặt lại bộ đếm về độ trễ khởi động ngắn để bước đầu tiên khi đi lại có phản hồi tự nhiên và không phát thừa lúc dừng.
    /// </summary>
    public void ResetStepTimer()
    {
        _stepTimer = InitialStepLeadDelay;
    }

    private void PlayNextFootstep()
    {
        if (AudioManager.Instance == null || footstepClips == null || footstepClips.Length == 0)
        {
            return;
        }

        AudioClip selected = PickNonRepeatingClip();
        if (selected == null)
        {
            return;
        }

        AudioManager.Instance.PlaySFXClip(selected, footstepVolume, pitchMin, pitchMax);
    }

    private AudioClip PickNonRepeatingClip()
    {
        int count = footstepClips.Length;
        if (count == 1)
        {
            _lastClipIndex = 0;
            return footstepClips[0];
        }

        // Chọn ngẫu nhiên tránh lặp trùng đúng index vừa phát ở bước ngay trước đó (0-GC)
        int candidateIndex = Random.Range(0, count);
        if (candidateIndex == _lastClipIndex)
        {
            candidateIndex = (candidateIndex + Random.Range(1, count)) % count;
        }

        // Nếu slot được chọn bị null thì quét vòng tìm clip hợp lệ kế tiếp
        for (int offset = 0; offset < count; offset++)
        {
            int idx = (candidateIndex + offset) % count;
            if (footstepClips[idx] != null)
            {
                _lastClipIndex = idx;
                return footstepClips[idx];
            }
        }

        return null;
    }
}
