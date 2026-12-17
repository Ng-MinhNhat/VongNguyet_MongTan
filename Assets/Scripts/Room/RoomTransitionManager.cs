using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;

/// <summary>
/// Quản lý chuyển đổi giữa các phòng trong cùng Scene kèm hiệu ứng màn đen Fade (uGUI CanvasGroup),
/// tối ưu Draw Calls bằng cách tắt phòng cũ / bật phòng mới và đồng bộ nhảy tức thì cho Cinemachine 3.
/// </summary>
public class RoomTransitionManager : MonoBehaviour
{
    private const string DefaultSpawnId = "Default";
    private const float FixedRoomCameraZ = -10f;

    // Singleton gọn nhẹ theo vòng đời Scene hiện tại (KHÔNG dùng DontDestroyOnLoad)
    public static RoomTransitionManager Instance { get; private set; }

    /// <summary>True khi đang thực hiện hiệu ứng chuyển phòng (dùng để chặn tương tác chồng chéo).</summary>
    public bool IsTransitioning { get; private set; }

    /// <summary>True khi lớp phủ đen toàn màn hình (TransitionCanvas) đang che kín hoặc đang Fade (Alpha > 0).</summary>
    public bool IsScreenBlack { get; private set; }

    /// <summary>Sự kiện phát mỗi khi trạng thái lớp phủ đen toàn màn hình thay đổi (dùng ẩn/hiện HUD đồng bộ 0-GC).</summary>
    public event Action<bool> OnFadeStateChanged;

    /// <summary>Mã phòng hiện tại nhân vật đang đứng.</summary>
    public string CurrentRoomId { get; private set; } = string.Empty;

    /// <summary>Mã điểm spawn gần nhất đã đưa nhân vật vào phòng hiện tại.</summary>
    public string CurrentSpawnPointId { get; private set; } = string.Empty;

    /// <summary>Tham chiếu RoomNode hiện tại nhân vật đang đứng.</summary>
    public RoomNode CurrentRoom => _currentRoom;

    /// <summary>Sự kiện phát ngay khi đổi phòng xong (truyền roomId, spawnPointId).</summary>
    public event Action<string, string> OnRoomChanged;

    [Header("Nhân vật & Hiệu ứng Fade (uGUI)")]
    [Tooltip("Transform của nhân vật chính cần dịch chuyển khi đổi phòng.")]
    [SerializeField] private Transform playerTransform;

    [Tooltip("CanvasGroup của tấm màn đen phủ toàn màn hình trên TransitionCanvas (uGUI).")]
    [SerializeField] private CanvasGroup fadeCanvasGroup;

    [Header("Thời lượng chuyển cảnh (Giây)")]
    [Tooltip("Thời gian màn hình tối dần từ trong suốt (0) sang đen hoàn toàn (1).")]
    [SerializeField] private float fadeOutDuration = 0.35f;

    [Tooltip("Thời gian giữ màn hình đen sau khi đã đổi phòng để mắt người chơi dễ thích nghi.")]
    [SerializeField] private float holdBlackDuration = 0.1f;

    [Tooltip("Thời gian màn hình sáng dần từ đen hoàn toàn (1) về trong suốt (0).")]
    [SerializeField] private float fadeInDuration = 0.35f;

    [Header("Phòng khởi đầu")]
    [Tooltip("Mã phòng mặc định khi bắt đầu Scene nếu chưa có hệ thống Save gọi TeleportImmediate trước.")]
    [SerializeField] private string initialRoomId = "Ch1_PhongNgu";

    [Tooltip("Mã điểm spawn mặc định trong phòng khởi đầu.")]
    [SerializeField] private string initialSpawnPointId = DefaultSpawnId;

    [Header("Danh sách phòng trong Scene")]
    [Tooltip("Kéo toàn bộ các RoomNode của Chapter/Scene này vào đây để lập bảng tra cứu O(1) trong Awake().")]
    [SerializeField] private List<RoomNode> rooms = new List<RoomNode>();

    [Header("Đồng bộ Cinemachine 3 (Tùy chọn)")]
    [Tooltip("CinemachineCamera đang theo dõi nhân vật. Nếu để trống sẽ tự tìm 1 lần duy nhất trong Awake().")]
    [SerializeField] private CinemachineCamera virtualCamera;

    [Tooltip("CinemachineConfiner2D gắn trên Camera để tự động cập nhật BoundingShape2D theo từng phòng.")]
    [SerializeField] private CinemachineConfiner2D cameraConfiner;

    [Header("Nhân vật đồng hành dẫn đường (Tùy chọn)")]
    [Tooltip("EscortFollowerController tự động đi cùng MainCharacter sang phòng mới khi đang kích hoạt chế độ dẫn đường.")]
    [SerializeField] private EscortFollowerController escortFollower;

    [Header("Âm thanh mặc định (Tùy chọn)")]
    [Tooltip("Mã nhạc nền mặc định phát khi Scene không có Chapter1Director (tra cứu qua AudioKeys / AudioLibrary).")]
    [SerializeField] private string defaultGameplayBgmId = AudioKeys.BGM_Mansion_Calm;

    [Header("Hiệu ứng hạt bụi môi trường 2D (Tùy chọn)")]
    [Tooltip("AtmosphericDustController tự đổi mật độ hạt giữa phòng trong nhà và cảnh ngoài trời. Để trống sẽ dùng Instance.")]
    [SerializeField] private AtmosphericDustController atmosphericDust;

    [Tooltip("HudEnvironmentTintController tự đổi sắc độ chữ HUD (Mục tiêu & Gợi ý [E]) theo môi trường phòng. Để trống sẽ dùng Instance.")]
    [SerializeField] private HudEnvironmentTintController hudEnvironmentTint;

    // Bảng tra cứu O(1) xây 1 lần trong Awake() — tuyệt đối không gọi Find() trong lúc chơi
    private readonly Dictionary<string, RoomNode> _roomLookup = new Dictionary<string, RoomNode>(StringComparer.OrdinalIgnoreCase);

    // Cache sẵn Rigidbody2D, PlayerController và Main Camera để cập nhật 0-GC khi chuyển phòng
    private Rigidbody2D _playerRigidbody;
    private PlayerController _playerController;
    private Camera _cachedMainCamera;
    private RoomNode _currentRoom;
    private Coroutine _transitionCoroutine;

    // Cờ chống Race Condition (Script Execution Order) giữa GameStateManager.Start() và RoomTransitionManager.Start()
    private bool _hasInitializedRoom = false;

    private void Awake()
    {
        // Chặn trùng lặp Singleton trong cùng một Scene
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("[RoomTransitionManager] Phát hiện RoomTransitionManager trùng lặp trong Scene, tự động hủy bản thừa.");
            Destroy(gameObject);
            return;
        }

        Instance = this;

        CacheComponents();
        BuildRoomLookup();
        ResetFadeStateImmediate();
    }

    private void Start()
    {
        // Chống Race Condition: nếu GameStateManager.LoadLocalGame() đã gọi TeleportImmediate() trước Start(),
        // _hasInitializedRoom đã là true nên sẽ KHÔNG ghi đè ngược nhân vật về phòng khởi đầu
        if (!_hasInitializedRoom && !string.IsNullOrEmpty(initialRoomId))
        {
            TeleportImmediate(initialRoomId, initialSpawnPointId);
        }

        // Nếu Scene có Chapter1Director thì nhường quyền điều phối BGM/Ambience theo đúng mốc ngày cho Chapter1Director
        if (Chapter1Director.Instance == null
            && AudioManager.Instance != null
            && !string.IsNullOrEmpty(defaultGameplayBgmId))
        {
            AudioManager.Instance.PlayBGM(defaultGameplayBgmId);
        }
    }

    private void OnDisable()
    {
        // Chống kẹt màn hình đen nếu Manager bị tắt đột ngột giữa chừng Coroutine
        if (_transitionCoroutine != null)
        {
            StopCoroutine(_transitionCoroutine);
            _transitionCoroutine = null;
        }

        ResetFadeStateImmediate();
        IsTransitioning = false;
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }

        OnRoomChanged = null;
    }

    // ================= CHUYỂN PHÒNG CÓ FADE & CHUYỂN TỨC THÌ =================

    /// <summary>
    /// Chuyển sang phòng đích kèm hiệu ứng Fade đen mượt (dùng Time.unscaledDeltaTime, không cấp phát WaitForSeconds).
    /// Trả về false nếu đang chuyển phòng hoặc không tìm thấy targetRoomId.
    /// </summary>
    public bool TransitionToRoom(string targetRoomId, string targetSpawnPointId = DefaultSpawnId)
    {
        // Chống spam trigger / gọi chồng Coroutine khi đang chuyển phòng
        if (IsTransitioning)
        {
            return false;
        }

        if (string.IsNullOrEmpty(targetRoomId) || !_roomLookup.TryGetValue(targetRoomId, out RoomNode targetRoom) || targetRoom == null)
        {
            Debug.LogWarning($"[RoomTransitionManager] Không tìm thấy phòng '{targetRoomId}' trong danh sách rooms.");
            return false;
        }

        // Edge Case: đóng Popup Kho đồ nếu đang mở để tránh UI đè lên hiệu ứng chuyển phòng
        if (InventoryUIController.Instance != null && InventoryUIController.Instance.IsPopupOpen)
        {
            InventoryUIController.Instance.ClosePopup();
        }

        // Chỉ phát SFX mở cửa khi chuyển phòng có Fade (cooldown 0.04s trong AudioManager tự chống phát lặp nếu RoomDoor vừa gọi)
        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.PlaySFX(AudioKeys.SFX_Door_Open);
        }

        string safeSpawnId = string.IsNullOrEmpty(targetSpawnPointId) ? DefaultSpawnId : targetSpawnPointId;
        _transitionCoroutine = StartCoroutine(TransitionRoutine(targetRoom, safeSpawnId));
        return true;
    }

    /// <summary>
    /// Dịch chuyển ngay sang phòng đích không qua Fade (dùng cho Start() hoặc khi tải file Save).
    /// Tự động fallback về initialRoomId nếu targetRoomId rỗng hoặc không tồn tại (file Save cũ/lỗi) để chống Softlock.
    /// </summary>
    public void TeleportImmediate(string targetRoomId, string targetSpawnPointId = DefaultSpawnId)
    {
        RoomNode targetRoom = null;
        string resolvedSpawnId = string.IsNullOrEmpty(targetSpawnPointId) ? DefaultSpawnId : targetSpawnPointId;

        if (!string.IsNullOrEmpty(targetRoomId))
        {
            _roomLookup.TryGetValue(targetRoomId, out targetRoom);
        }

        // Chống Softlock Save cũ/lỗi: nếu phòng yêu cầu rỗng hoặc không tồn tại trong Dictionary -> fallback về phòng khởi đầu
        if (targetRoom == null)
        {
            Debug.LogWarning(
                $"[RoomTransitionManager] Không tìm thấy phòng '{targetRoomId}' (Save cũ/không hợp lệ). " +
                $"Tự động fallback về phòng khởi đầu '{initialRoomId}'.");

            if (!string.IsNullOrEmpty(initialRoomId))
            {
                _roomLookup.TryGetValue(initialRoomId, out targetRoom);
            }

            // Fallback cấp 2: lấy phòng hợp lệ đầu tiên trong danh sách nếu initialRoomId cũng bị thiếu
            if (targetRoom == null && rooms != null)
            {
                for (int i = 0; i < rooms.Count; i++)
                {
                    if (rooms[i] != null)
                    {
                        targetRoom = rooms[i];
                        break;
                    }
                }
            }

            if (targetRoom == null)
            {
                Debug.LogError("[RoomTransitionManager] TeleportImmediate thất bại: danh sách rooms không có RoomNode nào hợp lệ.");
                return;
            }

            resolvedSpawnId = string.IsNullOrEmpty(initialSpawnPointId) ? DefaultSpawnId : initialSpawnPointId;
        }

        // Hủy Coroutine chuyển phòng đang chạy dở (nếu có) và đưa màn Fade về trạng thái an toàn
        if (_transitionCoroutine != null)
        {
            StopCoroutine(_transitionCoroutine);
            _transitionCoroutine = null;
        }

        if (!IsScreenBlack)
        {
            ResetFadeStateImmediate();
        }
        IsTransitioning = false;

        // Tắt toàn bộ các phòng khác để chỉ giữ đúng 1 phòng đang hoạt động (tối ưu Draw Calls)
        DeactivateAllRoomsExcept(targetRoom);

        ApplyRoomSwitchAndTeleport(targetRoom, resolvedSpawnId);
        _hasInitializedRoom = true;
    }

    /// <summary>
    /// Dịch chuyển tức thì không Fade sang targetRoomId (dùng bên trong callback onScreenFullyDark của StoryCard
    /// khi màn hình đang đen hoàn toàn để đổi phòng âm thầm mà tuyệt đối không bị chớp hình).
    /// </summary>
    public void TeleportInstantToRoom(string targetRoomId, string spawnPointId = "")
    {
        if (string.IsNullOrEmpty(targetRoomId))
        {
            Debug.LogWarning("[RoomTransitionManager] TeleportInstantToRoom nhận targetRoomId rỗng.");
            return;
        }

        if (_roomLookup.Count == 0 && rooms != null && rooms.Count > 0)
        {
            BuildRoomLookup();
        }

        if (!_roomLookup.TryGetValue(targetRoomId, out RoomNode targetRoom) || targetRoom == null)
        {
            Debug.LogWarning($"[RoomTransitionManager] TeleportInstantToRoom không tìm thấy phòng '{targetRoomId}' trong danh sách rooms.");
            return;
        }

        if (_transitionCoroutine != null)
        {
            StopCoroutine(_transitionCoroutine);
            _transitionCoroutine = null;
        }

        // Tuyệt đối không xóa lớp phủ đen nếu đang giữ màn hình đen (Alpha == 1f) cho chuyển ngày / video cắt cảnh
        if (!IsScreenBlack)
        {
            ResetFadeStateImmediate();
        }
        IsTransitioning = false;

        // Tắt toàn bộ các phòng khác, bật phòng đích và đưa Player về đúng SpawnPoint (hoặc SpawnPoints[0]/tâm phòng)
        DeactivateAllRoomsExcept(targetRoom);
        string resolvedSpawnId = string.IsNullOrEmpty(spawnPointId) ? DefaultSpawnId : spawnPointId;
        ApplyRoomSwitchAndTeleport(targetRoom, resolvedSpawnId);
    }

    /// <summary>
    /// Tắt tạm toàn bộ các phòng biệt thự trong Scene khi chiếu cắt cảnh ngoài trời (VD: Sáng Ngày 6 - Bên bờ suối),
    /// tránh lộ nền phòng Greybox/biệt thự phía sau khung thoại.
    /// </summary>
    public void HideAllRoomsForCutscene()
    {
        if (_transitionCoroutine != null)
        {
            StopCoroutine(_transitionCoroutine);
            _transitionCoroutine = null;
        }

        if (!IsScreenBlack)
        {
            ResetFadeStateImmediate();
        }
        IsTransitioning = false;

        if (_playerRigidbody != null)
        {
            _playerRigidbody.linearVelocity = Vector2.zero;
        }

        if (rooms != null)
        {
            for (int i = 0; i < rooms.Count; i++)
            {
                if (rooms[i] != null)
                {
                    rooms[i].SetRoomActive(false);
                }
            }
        }

        if (escortFollower != null && escortFollower.IsEscorting)
        {
            escortFollower.SnapToTargetInRoom(null);
        }

        // Dừng âm thanh mưa/gió và ẩn sạch hạt bụi khi ẩn toàn bộ phòng cho cắt cảnh màn đen
        AudioManager.Instance?.StopAmbient(0.3f);
        ResolveAtmosphericDust()?.SetVisible(false, clearImmediately: true);

        _currentRoom = null;
    }

    /// <summary>Kiểm tra nhanh phòng có tồn tại trong bảng tra cứu O(1) hay không.</summary>
    public bool HasRoom(string roomId)
    {
        return !string.IsNullOrEmpty(roomId) && _roomLookup.ContainsKey(roomId);
    }

    /// <summary>Lấy tham chiếu RoomNode theo roomId (O(1)).</summary>
    public RoomNode GetRoom(string roomId)
    {
        return !string.IsNullOrEmpty(roomId) && _roomLookup.TryGetValue(roomId, out RoomNode node) ? node : null;
    }

    // ================= COROUTINE CHUYỂN PHÒNG (ZERO-GC) =================

    private IEnumerator TransitionRoutine(RoomNode targetRoom, string targetSpawnPointId)
    {
        IsTransitioning = true;
        bool didLockPlayerMovement = false;

        // Khóa di chuyển tạm thời trong lúc màn đen để chống nhân vật trượt vào cửa khác gây Softlock
        if (GameStateManager.Instance != null && GameStateManager.Instance.CurrentState == GameState.FreeRoam)
        {
            GameStateManager.Instance.ChangeState(GameState.Cutscene);
            didLockPlayerMovement = true;
        }

        if (_playerRigidbody != null)
        {
            _playerRigidbody.linearVelocity = Vector2.zero;
        }

        // Khối try/finally chống Softlock kẹt màn hình đen hoặc kẹt blocksRaycasts trong mọi tình huống
        try
        {
            // Phát tiếng mở cửa khi chuyển giữa các phòng nội thất (không phát với cảnh ngoại cảnh / Phòng Bệnh Viện)
            if (ShouldPlayInteriorDoorSfx(_currentRoom, targetRoom))
            {
                AudioManager.Instance?.PlaySFX(AudioKeys.SFX_Door_Open);
            }

            // 1. Bật chặn click xuyên UI ngay khi bắt đầu Fade Out
            SetScreenBlackState(true);
            if (fadeCanvasGroup != null)
            {
                if (!fadeCanvasGroup.gameObject.activeSelf)
                {
                    fadeCanvasGroup.gameObject.SetActive(true);
                }

                fadeCanvasGroup.blocksRaycasts = true;
                fadeCanvasGroup.interactable = true;
            }

            // 2. Fade alpha 0 -> 1 dùng Time.unscaledDeltaTime (không tạo rác GC new WaitForSeconds)
            yield return FadeCanvasAlpha(0f, 1f, fadeOutDuration);

            // 3-6. Tắt phòng cũ, bật phòng mới, dịch chuyển nhân vật, nhảy Cinemachine và phát OnRoomChanged
            ApplyRoomSwitchAndTeleport(targetRoom, targetSpawnPointId);

            // 7. Giữ màn hình đen bằng bộ đếm unscaledDeltaTime (tối ưu GC)
            if (holdBlackDuration > 0f)
            {
                float holdElapsed = 0f;
                while (holdElapsed < holdBlackDuration)
                {
                    holdElapsed += Time.unscaledDeltaTime;
                    yield return null;
                }
            }

            // 8. Fade alpha 1 -> 0
            yield return FadeCanvasAlpha(1f, 0f, fadeInDuration);
        }
        finally
        {
            // Đảm bảo tuyệt đối luôn mở khóa raycast và trạng thái chuyển phòng để không bao giờ kẹt màn hình đen
            ResetFadeStateImmediate();
            IsTransitioning = false;
            _transitionCoroutine = null;

            // Chỉ trả lại FreeRoam nếu không có đoạn hội thoại mới vừa kích hoạt khi vào phòng
            if (didLockPlayerMovement
                && GameStateManager.Instance != null
                && (DialogueManager.Instance == null || !DialogueManager.Instance.IsDialogueActive))
            {
                GameStateManager.Instance.ChangeState(GameState.FreeRoam);
            }
        }
    }

    // ================= API MÀN PHỦ ĐEN DÙNG CHUNG CHO CHUYỂN NGÀY & CẮT CẢNH (DRY) =================

    /// <summary>
    /// Làm tối dần lớp phủ đen cao nhất (TransitionCanvas) về Alpha == 1f tuyệt đối.
    /// Chỉ khi Coroutine này kết thúc mới được tắt video / đổi phòng / bật thẻ tiêu đề ngày.
    /// </summary>
    public IEnumerator FadeToBlackRoutine(float duration = -1f)
    {
        SetScreenBlackState(true);
        if (fadeCanvasGroup == null)
        {
            yield break;
        }

        if (!fadeCanvasGroup.gameObject.activeSelf)
        {
            fadeCanvasGroup.gameObject.SetActive(true);
        }

        fadeCanvasGroup.blocksRaycasts = true;
        fadeCanvasGroup.interactable = true;

        float resolvedDuration = duration < 0f ? fadeOutDuration : duration;
        float startAlpha = fadeCanvasGroup.alpha;
        if (startAlpha >= 0.999f || resolvedDuration <= 0f)
        {
            fadeCanvasGroup.alpha = 1f;
            yield break;
        }

        yield return FadeCanvasAlpha(startAlpha, 1f, resolvedDuration);
    }

    /// <summary>
    /// Làm mờ dần lớp phủ đen cao nhất từ trạng thái hiện tại về Alpha == 0f rồi mở khóa raycast.
    /// </summary>
    public IEnumerator FadeFromBlackRoutine(float duration = -1f)
    {
        if (fadeCanvasGroup == null)
        {
            SetScreenBlackState(false);
            yield break;
        }

        float resolvedDuration = duration < 0f ? fadeInDuration : duration;
        float startAlpha = fadeCanvasGroup.alpha;
        if (startAlpha > 0.001f && resolvedDuration > 0f)
        {
            yield return FadeCanvasAlpha(startAlpha, 0f, resolvedDuration);
        }

        ResetFadeStateImmediate();
    }

    /// <summary>Đặt tức thì trạng thái đen kín (Alpha == 1f) hoặc trong suốt (Alpha == 0f) không qua hoạt ảnh.</summary>
    public void SetScreenBlackImmediate(bool isBlack)
    {
        if (isBlack)
        {
            SetScreenBlackState(true);
            if (fadeCanvasGroup != null)
            {
                if (!fadeCanvasGroup.gameObject.activeSelf)
                {
                    fadeCanvasGroup.gameObject.SetActive(true);
                }

                fadeCanvasGroup.alpha = 1f;
                fadeCanvasGroup.blocksRaycasts = true;
                fadeCanvasGroup.interactable = true;
            }
        }
        else
        {
            ResetFadeStateImmediate();
        }
    }

    private void SetScreenBlackState(bool isBlack)
    {
        if (IsScreenBlack == isBlack)
        {
            return;
        }

        IsScreenBlack = isBlack;
        OnFadeStateChanged?.Invoke(isBlack);
    }

    private IEnumerator FadeCanvasAlpha(float fromAlpha, float toAlpha, float duration)
    {
        if (fadeCanvasGroup == null)
        {
            yield break;
        }

        if (duration <= 0f)
        {
            fadeCanvasGroup.alpha = toAlpha;
            yield break;
        }

        fadeCanvasGroup.alpha = fromAlpha;
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            fadeCanvasGroup.alpha = Mathf.Lerp(fromAlpha, toAlpha, t);
            yield return null;
        }

        fadeCanvasGroup.alpha = toAlpha;
    }

    // ================= ĐỔI PHÒNG, DỊCH CHUYỂN & CINEMACHINE 3 =================

    private void ApplyRoomSwitchAndTeleport(RoomNode targetRoom, string targetSpawnPointId)
    {
        // Tắt phòng hiện tại (nếu khác phòng đích) rồi bật phòng đích để tối ưu Draw Calls
        if (_currentRoom != null && _currentRoom != targetRoom)
        {
            _currentRoom.SetRoomActive(false);
        }

        targetRoom.SetRoomActive(true);

        if (playerTransform != null)
        {
            // Bật lại MainCharacter trước khi đặt vị trí nếu phòng mới cho phép hiển thị nhân vật
            bool shouldShowCharacter = !targetRoom.hideCharacterInRoom;
            if (shouldShowCharacter && !playerTransform.gameObject.activeSelf)
            {
                playerTransform.gameObject.SetActive(true);
            }

            Transform spawnPoint = targetRoom.GetSpawnPoint(targetSpawnPointId);
            Vector3 oldPosition = playerTransform.position;

            // Ép vị trí spawn khớp chính xác mặt sàn ngang (GetWorldFloorY) và kẹp trong biên phòng (ClampWorldX)
            float clampedSpawnX = targetRoom.ClampWorldX(spawnPoint.position.x);
            float worldFloorY = targetRoom.GetWorldFloorY();
            Vector3 targetPosition = new Vector3(clampedSpawnX, worldFloorY, oldPosition.z);

            // Reset vận tốc Rigidbody2D (API Unity 6 linearVelocity) trước khi đặt vị trí để chống trôi quán tính
            if (_playerRigidbody != null)
            {
                _playerRigidbody.linearVelocity = Vector2.zero;
                _playerRigidbody.angularVelocity = 0f;
                _playerRigidbody.position = new Vector2(targetPosition.x, targetPosition.y);
            }

            playerTransform.position = targetPosition;

            // Đồng bộ tỉ lệ MainCharacter khớp phối cảnh từng phòng (luôn giữ scale dương vì hướng trái/phải dùng SpriteRenderer.flipX)
            float safeCharacterScale = targetRoom.characterScale > 0.01f ? targetRoom.characterScale : 1f;
            playerTransform.localScale = new Vector3(safeCharacterScale, safeCharacterScale, 1f);

            // Truyền RoomNode mới cho PlayerController để đồng bộ giới hạn đi bộ ngang & danh sách Interactable
            if (_playerController != null)
            {
                _playerController.SetActiveRoom(targetRoom);
            }

            // Tự động ẩn MainCharacter trong các phòng ngoại cảnh thuần Visual Novel (hideCharacterInRoom == true)
            if (!shouldShowCharacter && playerTransform.gameObject.activeSelf)
            {
                playerTransform.gameObject.SetActive(false);
            }
        }

        // Đồng bộ vị trí, biên phòng và tỉ lệ cho nhân vật đồng hành nếu đang trong nhiệm vụ dẫn đường
        if (escortFollower != null && escortFollower.IsEscorting)
        {
            escortFollower.SnapToTargetInRoom(targetRoom);
        }

        // Đồng bộ ánh sáng cúp điện & đèn pin theo phòng mới (tự ẩn đèn pin và giữ nền sáng ở các phòng ngoại cảnh)
        if (PowerOutageLightingController.Instance != null)
        {
            PowerOutageLightingController.Instance.HandleRoomSwitched(targetRoom);
        }

        // Đồng bộ cường độ tiếng mưa gió môi trường giữa ngoài trời (1.0) và trong nhà (0.32)
        SyncAmbientForRoom(targetRoom);

        // Khóa Camera cố định vào tâm phòng mới (Fixed Room Camera) và cắt nội suy để không trượt ngang qua khoảng không
        UpdateCinemachineForRoom(targetRoom);

        _currentRoom = targetRoom;
        CurrentRoomId = targetRoom.RoomId;
        CurrentSpawnPointId = targetSpawnPointId;
        _hasInitializedRoom = true;

        OnRoomChanged?.Invoke(CurrentRoomId, CurrentSpawnPointId);
    }

    private void UpdateCinemachineForRoom(RoomNode targetRoom)
    {
        if (targetRoom == null)
        {
            return;
        }

        // Cập nhật BoundingShape2D của CinemachineConfiner2D và xóa cache biên cũ
        if (cameraConfiner != null)
        {
            cameraConfiner.BoundingShape2D = targetRoom.CameraBounds;
            cameraConfiner.InvalidateBoundingShapeCache();
        }

        // Tâm phòng đích (giữ nguyên trục Z = -10f để nhìn trọn mặt phẳng 2D của phòng)
        Vector3 roomCenterCamPos = new Vector3(targetRoom.transform.position.x, targetRoom.transform.position.y, FixedRoomCameraZ);

        if (virtualCamera != null)
        {
            // Khóa cố định CinemachineCamera vào tâm RoomNode thay vì bám theo MainCharacter
            CameraTarget camTarget = virtualCamera.Target;
            camTarget.TrackingTarget = targetRoom.transform;
            virtualCamera.Target = camTarget;

            // Nhảy tức thì về tâm phòng mới và hủy trạng thái nội suy cũ để không bị trượt ngang qua khoảng đen
            virtualCamera.transform.position = roomCenterCamPos;
            virtualCamera.ForceCameraPosition(roomCenterCamPos, Quaternion.identity);
            virtualCamera.PreviousStateIsValid = false;
        }

        // Đồng bộ trực tiếp vị trí Main Camera ở cùng frame để tránh chớp khung hình cũ khi khởi tạo / Load Save
        if (_cachedMainCamera == null)
        {
            _cachedMainCamera = Camera.main;
        }

        if (_cachedMainCamera != null)
        {
            _cachedMainCamera.transform.position = roomCenterCamPos;
        }
    }

    // ================= KHỞI TẠO & TIỆN ÍCH NỘI BỘ =================

    private static bool ShouldPlayInteriorDoorSfx(RoomNode fromRoom, RoomNode toRoom)
    {
        if (fromRoom == null || toRoom == null || fromRoom == toRoom)
        {
            return false;
        }

        if (fromRoom.hideCharacterInRoom || toRoom.hideCharacterInRoom)
        {
            return false;
        }

        // Loại trừ các cảnh ngoại cảnh & Phòng Bệnh Viện chuyển bằng cutscene màn đen
        return !IsNonInteriorCutsceneRoom(fromRoom.RoomId) && !IsNonInteriorCutsceneRoom(toRoom.RoomId);
    }

    private void SyncAmbientForRoom(RoomNode targetRoom)
    {
        if (targetRoom == null)
        {
            return;
        }

        string roomId = targetRoom.RoomId;
        bool isOutdoor = IsOutdoorRainWindRoom(roomId) || string.Equals(roomId, "Ch1_BoSuoi", StringComparison.OrdinalIgnoreCase);

        // Đồng bộ hạt bụi 2D theo không gian trong nhà / ngoài trời
        AtmosphericDustController dust = ResolveAtmosphericDust();
        if (dust != null)
        {
            dust.SetEnvironmentMode(isOutdoor);
            dust.SetVisible(true);
        }

        // Đồng bộ sắc độ chữ HUD (Thanh mục tiêu + Gợi ý [E]) theo môi trường phòng & trạng thái cúp điện
        HudEnvironmentTintController hudTint = ResolveHudEnvironmentTint();
        if (hudTint != null)
        {
            bool isOutage = AtmospherePostProcessController.Instance != null
                ? AtmospherePostProcessController.Instance.IsPowerOutageState
                : (PowerOutageLightingController.Instance != null && PowerOutageLightingController.Instance.IsCurrentlyInPowerOutage());
            hudTint.SetEnvironmentTint(isOutdoor, isOutage, instant: false);
        }

        if (AudioManager.Instance == null)
        {
            return;
        }

        if (IsSilentAmbientRoom(roomId))
        {
            // Tắt mưa gió ở phòng bệnh viện hiện đại hoặc bờ suối sáng nắng
            AudioManager.Instance.StopAmbient(0.4f);
            return;
        }

        // Tự động khởi chạy vòng lặp mưa gió mặc định nếu chưa phát, sau đó chỉnh cường độ theo không gian
        AudioManager.Instance.PlayDefaultAmbient(1f, 0.6f);
        float intensity = IsOutdoorRainWindRoom(roomId) ? 1.0f : 0.32f;
        AudioManager.Instance.SetAmbientIntensity(intensity, 0.5f);
    }

    private AtmosphericDustController ResolveAtmosphericDust()
    {
        return atmosphericDust != null ? atmosphericDust : AtmosphericDustController.Instance;
    }

    private HudEnvironmentTintController ResolveHudEnvironmentTint()
    {
        return hudEnvironmentTint != null ? hudEnvironmentTint : HudEnvironmentTintController.Instance;
    }

    private static bool IsOutdoorRainWindRoom(string roomId)
    {
        if (string.IsNullOrEmpty(roomId)) return false;

        return string.Equals(roomId, "Ch1_TramDungChan", StringComparison.OrdinalIgnoreCase)
               || string.Equals(roomId, "Ch1_DeoMenhKhu", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsSilentAmbientRoom(string roomId)
    {
        if (string.IsNullOrEmpty(roomId)) return false;

        return string.Equals(roomId, "Ch1_PhongBenhVien", StringComparison.OrdinalIgnoreCase)
               || string.Equals(roomId, "Ch1_BoSuoi", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsNonInteriorCutsceneRoom(string roomId)
    {
        if (string.IsNullOrEmpty(roomId)) return false;

        return string.Equals(roomId, "Ch1_PhongBenhVien", StringComparison.OrdinalIgnoreCase)
               || string.Equals(roomId, "Ch1_BoSuoi", StringComparison.OrdinalIgnoreCase)
               || string.Equals(roomId, "Ch1_TramDungChan", StringComparison.OrdinalIgnoreCase)
               || string.Equals(roomId, "Ch1_DeoMenhKhu", StringComparison.OrdinalIgnoreCase);
    }

    private void CacheComponents()
    {
        if (playerTransform != null)
        {
            _playerRigidbody = playerTransform.GetComponent<Rigidbody2D>();
            _playerController = playerTransform.GetComponent<PlayerController>();
        }

        _cachedMainCamera = Camera.main;

        // Dự phòng 1 lần duy nhất trong Awake() nếu người dùng chưa kéo CinemachineCamera trên Inspector
        if (virtualCamera == null)
        {
            virtualCamera = FindFirstObjectByType<CinemachineCamera>(FindObjectsInactive.Include);
        }

        if (cameraConfiner == null && virtualCamera != null)
        {
            cameraConfiner = virtualCamera.GetComponent<CinemachineConfiner2D>();
        }
    }

    private void BuildRoomLookup()
    {
        _roomLookup.Clear();

        if (rooms == null)
        {
            return;
        }

        for (int i = 0; i < rooms.Count; i++)
        {
            RoomNode node = rooms[i];
            if (node == null || string.IsNullOrEmpty(node.RoomId))
            {
                continue;
            }

            if (_roomLookup.ContainsKey(node.RoomId))
            {
                Debug.LogWarning($"[RoomTransitionManager] Trùng mã roomId '{node.RoomId}' trong danh sách rooms.");
            }

            _roomLookup[node.RoomId] = node;
        }
    }

    private void DeactivateAllRoomsExcept(RoomNode activeRoom)
    {
        if (rooms == null)
        {
            return;
        }

        for (int i = 0; i < rooms.Count; i++)
        {
            RoomNode node = rooms[i];
            if (node != null && node != activeRoom)
            {
                node.SetRoomActive(false);
            }
        }
    }

    private void ResetFadeStateImmediate()
    {
        if (fadeCanvasGroup != null)
        {
            fadeCanvasGroup.alpha = 0f;
            fadeCanvasGroup.blocksRaycasts = false;
            fadeCanvasGroup.interactable = false;
        }

        SetScreenBlackState(false);
    }
}
