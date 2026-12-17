using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using VongNguyet.VN;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Điều khiển hội thoại Visual Novel đọc từ JSON (Singleton).
/// Tương thích 100% với cấu trúc JSON hiện tại (Scene01..Scene06) và tự động tích hợp
/// sân khấu nhân vật đứng toàn thân (Main bên trái, Vân Nguyệt bên phải) kèm chuyển biểu cảm mượt.
/// </summary>
public class DialogueManager : MonoBehaviour
{
    public static DialogueManager Instance { get; private set; }

    // Sự kiện để các hệ thống khác (Audio, Camera, Cutscene, Quest, Chapter1Director...) lắng nghe
    public event Action<string> OnDialogueStarted;
    public event Action<string, int, DialogueLine> OnDialogueLineDisplayed;
    public event Action OnDialogueEnded;
    /// <summary>Phát sau khi phiên hội thoại đã đóng hoàn toàn (truyền dialogueID vừa kết thúc).</summary>
    public event Action<string> OnDialogueSequenceEnded;

    [Header("Giao diện hội thoại (UI)")]
    [SerializeField] private TMP_Text nameText;
    [Tooltip("Khung nền bảng tên người nói (tự động ẩn khi câu dẫn chuyện không có tên nhân vật).")]
    [SerializeField] private GameObject speakerNamePlate;
    [SerializeField] private TMP_Text dialogueText;
    [SerializeField] private Image portraitImage;
    [SerializeField] private GameObject choicesPanel;

    [Tooltip("Kéo đối tượng chứa toàn bộ background khung thoại vào đây")]
    [SerializeField] private GameObject dialoguePanel;

    [Header("Sân khấu Nhân vật Visual Novel (Tùy chọn)")]
    [Tooltip("Kéo VNCharacterDisplay vị trí Trái (mặc định hiển thị Main)")]
    [SerializeField] private VNCharacterDisplay leftCharacterDisplay;

    [Tooltip("Kéo VNCharacterDisplay vị trí Phải (mặc định hiển thị Vân Nguyệt)")]
    [SerializeField] private VNCharacterDisplay rightCharacterDisplay;

    [Tooltip("Đối tượng cha chứa cả 2 nhân vật đứng (tự bật/tắt khi vào/thoát hội thoại nếu có gán)")]
    [SerializeField] private GameObject stageRoot;

    [Header("Lựa chọn (Choices)")]
    [SerializeField] private Button choiceButtonPrefab;

    [Header("Hiệu ứng gõ chữ (Typewriter kiểu Detention, 0-GC)")]
    [Tooltip("Bật (true) để chạy chữ từng ký tự bằng TMP_Text.maxVisibleCharacters; tắt (false) để hiện trọn câu ngay lập tức.")]
    [SerializeField] private bool enableTypewriter = true;

    [Tooltip("Tốc độ chạy chữ (số ký tự hiển thị mỗi giây, dùng Time.deltaTime nên tự đứng yên khi mở PauseCanvas).")]
    [Min(1f)]
    [SerializeField] private float charactersPerSecond = 42f;

    [Tooltip("Phát 1 tiếng gõ thoại SFX_DialogueBlip sau mỗi N ký tự hiển thị (bỏ qua khoảng trắng và xuống dòng).")]
    [Min(1)]
    [SerializeField] private int blipEveryNCharacters = 3;

    [Tooltip("Hệ số âm lượng tiếng gõ thoại (0..1) nhân cùng thanh trượt SFX trong AudioManager.")]
    [Range(0f, 1f)]
    [SerializeField] private float blipVolumeScale = 0.35f;

    [Header("Chỉ dẫn phím tiếp tục (0-GC)")]
    [Tooltip("Chữ chỉ dẫn ở góc dưới-phải khung thoại (PC: Space ▸ / Space ▼, Mobile: Chạm ▸ / Chạm ▼).")]
    [SerializeField] private TMP_Text continueHintText;

    [Tooltip("CanvasGroup tùy chọn trên ContinueHintText để nhấp nháy alpha mượt không tạo rác GC.")]
    [SerializeField] private CanvasGroup continueHintCanvasGroup;

    [Header("Bố cục Chân dung & Hiệu ứng Nói/Nghe")]
    [Tooltip("Nếu bật (true): khi đoạn thoại chỉ có 1 nhân vật đứng trên sân khấu sẽ căn vào vị trí singlePortraitOffsetX (mặc định 0 = giữa màn hình).")]
    [SerializeField] private bool centerSinglePortrait = true;

    [Tooltip("Tọa độ ngang X khi chỉ có 1 nhân vật xuất hiện (0 = giữa màn hình, hoặc ±260 nếu muốn lệch nhẹ).")]
    [SerializeField] private float singlePortraitOffsetX = 0f;

    [Tooltip("Độ lệch ngang ±X đối xứng khi cả 2 nhân vật cùng xuất hiện (Left = -430, Right = +430).")]
    [SerializeField] private float portraitSideOffsetX = 430f;

    [Tooltip("Tọa độ dọc Y của chân dung neo đáy (mặc định -580 cho SizeDelta 1100x1580 để crop sprite toàn thân thành bán thân lớn gần chạm đỉnh màn hình).")]
    [SerializeField] private float portraitPosY = -580f;

    [Tooltip("Tỷ lệ phóng đại (Scale) của nhân vật đang phát biểu.")]
    [SerializeField] private float activeSpeakerScale = 1.0f;

    [Tooltip("Tỷ lệ thu nhẹ (Scale) của nhân vật đang lắng nghe.")]
    [SerializeField] private float inactiveSpeakerScale = 0.95f;

    private const string DialoguesResourceFolder = "Dialogues/";
    private const string PcHintTyping = "Space >>";
    private const string PcHintReady = "Space ▼";
    private const float ContinueHintTypingAlpha = 0.55f;
    private const float ContinueHintPulseMinAlpha = 0.45f;
    private const float ContinueHintPulseMaxAlpha = 1.0f;
    private const float ContinueHintPulseSpeed = 2.6f;

    // Cấu trúc 1 slot nút lựa chọn tái sử dụng (Object Pooling) để tránh Instantiate/Destroy sinh rác GC
    private sealed class PooledChoiceSlot
    {
        public Button button;
        public TMP_Text label;
        public RectTransform rectTransform;
        public Image backgroundImage;
        public Outline outline;
        public Color defaultBgColor;
        public Color defaultOutlineColor;
        public Color defaultTextColor;
        public string baseText;
        public DialogueChoice boundChoice;
    }

    // Relay gọn nhẹ bắt IPointerEnterHandler để đồng bộ Hover chuột PC với selectedChoiceIndex (0-GC)
    private sealed class DialogueChoiceHoverRelay : MonoBehaviour, IPointerEnterHandler
    {
        private DialogueManager _owner;
        private int _slotIndex;

        public void Bind(DialogueManager owner, int slotIndex)
        {
            _owner = owner;
            _slotIndex = slotIndex;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (_owner != null)
            {
                _owner.HandleChoicePointerEnter(_slotIndex);
            }
        }
    }

    // Thông số điều hướng lựa chọn bằng bàn phím kiểu Genshin Impact (W/S/Mũi tên + F)
    private const float ChoiceConfirmGuardDelay = 0.15f;
    private const float ChoiceHintAlpha = 0.92f;
    private const string ChoiceHintMultiText = "<color=#F2B84B><b>[W/S]</b></color> Chọn • <color=#F2B84B><b>[F]</b></color> Xác nhận";
    private const string ChoiceHintSingleText = "<color=#F2B84B><b>[F]</b></color> Xác nhận";
    private static readonly Color SelectedChoiceBgColor = new Color(0.28f, 0.22f, 0.13f, 0.96f);
    private static readonly Color SelectedChoiceOutlineColor = new Color(0.95f, 0.72f, 0.29f, 1.0f);
    private static readonly Color SelectedChoiceTextColor = new Color(0.95f, 0.72f, 0.29f, 1.0f);
    private static readonly Vector3 SelectedChoiceScale = new Vector3(1.02f, 1.02f, 1.0f);

    private readonly List<PooledChoiceSlot> _choicePool = new List<PooledChoiceSlot>(6);
    private int _activeChoiceCount;
    private int _selectedChoiceIndex;
    private float _choicesOpenedUnscaledTime = -10f;
    private int _choicesOpenedFrame = -1;
    private RectTransform _choicesPanelRect;
    private RectTransform _leftPortraitRect;
    private RectTransform _rightPortraitRect;

    // Theo dõi trạng thái đang hiển thị của 2 nhân vật (tránh phụ thuộc alpha ở frame 0 khi mới bắt đầu fade-in)
    private bool _isLeftCharacterShown;
    private bool _isRightCharacterShown;

    private DialogueDatabase database;
    private DialogueSequence currentSequence;
    private string _currentDialogueResourceName = string.Empty;
    private string _currentDialogueId = string.Empty;
    private int lineIndex;
    private Coroutine typingCoroutine;
    private bool isTyping;
    private string fullLineText;
    private int dialogueStartedFrame = -1;
    private int lastAdvanceFrame = -1; // Chống kích hoạt đúp tiến thoại trong cùng 1 frame
    private string _cachedHintTyping = PcHintTyping;
    private string _cachedHintReady = PcHintReady;
    private bool _hasSetHintState;
    private bool _lastHintWasReady;

    public bool IsDialogueActive { get; private set; }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;

        // Luồng PC thuần: dùng trực tiếp chỉ dẫn phím Space (0-GC trong Update)
        _cachedHintTyping = PcHintTyping;
        _cachedHintReady = PcHintReady;

        // Cache sẵn RectTransform 1 lần ở Awake — không gọi GetComponent() trong Update() hay khi chuyển dòng thoại
        if (choicesPanel != null) _choicesPanelRect = choicesPanel.GetComponent<RectTransform>();
        if (leftCharacterDisplay != null) _leftPortraitRect = leftCharacterDisplay.GetComponent<RectTransform>();
        if (rightCharacterDisplay != null) _rightPortraitRect = rightCharacterDisplay.GetComponent<RectTransform>();

        // Nếu choiceButtonPrefab là template đặt trực tiếp trong Scene thì ẩn sẵn để không lẫn vào danh sách nút đang bật
        if (choiceButtonPrefab != null && choiceButtonPrefab.gameObject.scene.IsValid() && choiceButtonPrefab.gameObject.activeSelf)
        {
            choiceButtonPrefab.gameObject.SetActive(false);
        }
    }

    private void OnDisable()
    {
        // Dọn dẹp sạch coroutine chạy chữ khi đối tượng bị tắt để tránh rò rỉ trạng thái
        if (typingCoroutine != null)
        {
            StopCoroutine(typingCoroutine);
            typingCoroutine = null;
        }

        isTyping = false;
        HideContinueHintImmediate();
    }

    private void OnDestroy()
    {
        for (int i = 0; i < _choicePool.Count; i++)
        {
            if (_choicePool[i] != null && _choicePool[i].button != null)
            {
                _choicePool[i].button.onClick.RemoveAllListeners();
            }
        }

        _choicePool.Clear();

        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void Start()
    {
        if (dialoguePanel != null) dialoguePanel.SetActive(false);
        if (stageRoot != null) stageRoot.SetActive(false);
        HideContinueHintImmediate();
        HideAllStageCharactersImmediate();
    }

    private void Update()
    {
        if (!IsDialogueActive) return;

        // Nhấp nháy nhẹ chỉ dẫn tiếp tục khi chữ đã chạy xong và không có nút lựa chọn (dừng khi PauseCanvas mở)
        UpdateContinueHintPulse();

        // Khi bảng lựa chọn thoại đang mở: xử lý điều hướng bàn phím kiểu Genshin (W/S/Mũi tên + F)
        // và chặn Space / Enter / Click ngoài để không tự ý nhảy qua câu thoại khi chưa chọn
        if (choicesPanel != null && choicesPanel.activeSelf && _activeChoiceCount > 0)
        {
            HandleChoicesKeyboardNavigation();
            return;
        }

        // Tránh lỡ skip dòng đầu tiên ở đúng frame vừa bấm mở hội thoại
        if (Time.frameCount == dialogueStartedFrame) return;

        if (PCInputBindings.WasAdvanceDialogueKeyPressed())
        {
            HandleAdvanceInput();
            return;
        }

#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(KeyCode.Return))
        {
            HandleAdvanceInput();
            return;
        }

        // Chỉ xử lý click chuột ngoài vùng UI (nếu bấm trực tiếp lên nút của DialoguePanel thì để Button.onClick gọi 1 lần duy nhất, chống double-trigger MouseDown + MouseUp)
        if (Input.GetMouseButtonDown(0) && !IsPointerOverUI())
        {
            HandleAdvanceInput();
        }
#endif
    }

    // ---------------- Bắt đầu hội thoại ----------------

    /// <summary>
    /// Nạp tệp JSON hội thoại từ Resources/Dialogues/ (tự bỏ đuôi .json nếu có).
    /// Tối ưu hiệu suất: bỏ qua Resources.Load và JsonUtility.FromJson nếu đang nạp đúng tệp hiện tại.
    /// </summary>
    public bool LoadDialogueFile(string resourceFileName)
    {
        if (string.IsNullOrWhiteSpace(resourceFileName))
        {
            Debug.LogWarning("[DialogueManager] resourceFileName bị rỗng khi gọi LoadDialogueFile.");
            return false;
        }

        string normalizedName = NormalizeDialogueResourceName(resourceFileName);

        // Nếu đang nạp sẵn đúng tệp JSON này rồi thì tái sử dụng database hiện có, tránh parse lại
        if (database != null
            && database.sequences != null
            && string.Equals(_currentDialogueResourceName, normalizedName, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        TextAsset jsonAsset = Resources.Load<TextAsset>($"{DialoguesResourceFolder}{normalizedName}");
        if (jsonAsset == null)
        {
            Debug.LogWarning($"[DialogueManager] Không tìm thấy tệp hội thoại tại 'Resources/{DialoguesResourceFolder}{normalizedName}'. Hãy kiểm tra lại tên file.");
            return false;
        }

        DialogueDatabase parsedDatabase = JsonUtility.FromJson<DialogueDatabase>(jsonAsset.text);
        if (parsedDatabase == null || parsedDatabase.sequences == null)
        {
            Debug.LogWarning($"[DialogueManager] Không parse được JSON từ 'Resources/{DialoguesResourceFolder}{normalizedName}'.");
            return false;
        }

        database = parsedDatabase;
        _currentDialogueResourceName = normalizedName;
        return true;
    }

    /// <summary>Nạp tệp JSON từ Resources/Dialogues/ (nếu khác tệp đang cache) và khởi chạy ngay dialogueID.</summary>
    public void StartDialogueFromFile(string resourceFileName, string dialogueID)
    {
        if (string.IsNullOrWhiteSpace(dialogueID))
        {
            Debug.LogWarning("[DialogueManager] dialogueID bị rỗng khi gọi StartDialogueFromFile.");
            return;
        }

        if (!LoadDialogueFile(resourceFileName))
        {
            return;
        }

        // Xóa sân khấu cũ trước khi mở cuộc hội thoại mới
        HideAllStageCharactersImmediate();

        PlaySequence(dialogueID);
    }

    public void StartDialogue(TextAsset jsonFile, string sequenceID)
    {
        if (jsonFile == null)
        {
            Debug.LogError("[DialogueManager] jsonFile bị null.");
            return;
        }

        database = JsonUtility.FromJson<DialogueDatabase>(jsonFile.text);
        if (database == null || database.sequences == null)
        {
            Debug.LogError($"[DialogueManager] Không parse được JSON: {jsonFile.name}");
            return;
        }

        // Đặt rỗng _currentDialogueResourceName vì nguồn này nạp trực tiếp từ TextAsset Inspector thay vì Resources/Dialogues/
        _currentDialogueResourceName = string.Empty;

        // Xóa sân khấu cũ trước khi mở cuộc hội thoại mới
        HideAllStageCharactersImmediate();

        PlaySequence(sequenceID);
    }

    /// <summary>
    /// Phát trực tiếp một DialogueSequence khai báo sẵn trong C# (không cần nạp tệp JSON ngoài, tránh tạo rác GC khi cache sẵn).
    /// Dùng cho thoại nhắc nhở ngắn, khóa cửa mềm và các đoạn hội thoại điều hướng Đêm 1.
    /// </summary>
    public void StartInlineDialogue(DialogueSequence sequence)
    {
        if (sequence == null || sequence.lines == null || sequence.lines.Count == 0)
        {
            return;
        }

        if (IsDialogueActive)
        {
            return;
        }

        HideAllStageCharactersImmediate();
        PlaySequenceDirect(sequence, sequence.dialogueID);
    }

    private void PlaySequence(string sequenceID)
    {
        DialogueSequence found = database.sequences.Find(s => s.dialogueID == sequenceID);
        if (found == null)
        {
            Debug.LogError($"[DialogueManager] Không tìm thấy dialogueID '{sequenceID}'.");
            EndDialogue();
            return;
        }

        PlaySequenceDirect(found, sequenceID);
    }

    private void PlaySequenceDirect(DialogueSequence found, string fallbackSequenceId)
    {
        currentSequence = found;
        _currentDialogueId = !string.IsNullOrEmpty(found.dialogueID) ? found.dialogueID : fallbackSequenceId;
        lineIndex = 0;
        IsDialogueActive = true;
        dialogueStartedFrame = Time.frameCount;

        if (dialoguePanel != null) dialoguePanel.SetActive(true);
        if (stageRoot != null) stageRoot.SetActive(true);

        // Khóa di chuyển khi bắt đầu hội thoại
        if (GameStateManager.Instance != null)
        {
            GameStateManager.Instance.ChangeState(GameState.Cutscene);
        }

        if (choicesPanel != null) choicesPanel.SetActive(false);

        OnDialogueStarted?.Invoke(_currentDialogueId);

        if (currentSequence.lines == null || currentSequence.lines.Count == 0)
        {
            Debug.LogWarning($"[DialogueManager] Sequence '{_currentDialogueId}' có 0 dòng thoại (lines rỗng). Kiểm tra lại file JSON hoặc [System.Serializable] trong DialogueData.cs!");
            ShowChoicesOrEnd();
            return;
        }

        ShowLine(currentSequence.lines[lineIndex]);
    }

    // ---------------- Hiển thị dòng thoại & sân khấu ----------------

    private void ShowLine(DialogueLine line)
    {
        string resolvedSpeaker = ReplacePlayerName(line.speaker);
        if (nameText != null) nameText.text = resolvedSpeaker;
        // Ẩn khung tên khi lời dẫn chuyện không có tên người nói để tránh hiện khung trống trên hộp thoại
        if (speakerNamePlate != null) speakerNamePlate.SetActive(!string.IsNullOrWhiteSpace(resolvedSpeaker));

        SetPortrait(line.portrait);
        UpdateVisualNovelStage(line);
        TryExecuteLinePuzzleState(line);
        TryExecuteLineAudioCues(line);
        OnDialogueLineDisplayed?.Invoke(_currentDialogueId, lineIndex, line);

        fullLineText = ReplacePlayerName(line.text);

        if (typingCoroutine != null) StopCoroutine(typingCoroutine);
        typingCoroutine = StartCoroutine(TypeText(fullLineText));
    }
    // Tách riêng hàm theo nguyên tắc SRP (Đơn trách nhiệm)
    private void TryExecuteLinePuzzleState(DialogueLine line)
    {
        // Lưu ý Edge Case: JsonUtility của Unity vẫn tự khởi tạo object rỗng dù JSON không khai báo field này,
        // nên bắt buộc phải kiểm tra IsNullOrEmpty cho cả puzzleId và state.
        if (line?.setPuzzleState == null || GameStateManager.Instance == null) return;

        if (!string.IsNullOrEmpty(line.setPuzzleState.puzzleId) &&
            !string.IsNullOrEmpty(line.setPuzzleState.state))
        {
            GameStateManager.Instance.SetPuzzleState(
                line.setPuzzleState.puzzleId,
                line.setPuzzleState.state
            );
        }
    }

    // Thực thi lệnh âm thanh theo từng dòng thoại (cắt BGM / phát SFX đúng 1 lần, ăn đúng thanh trượt SFX & Mute)
    private static void TryExecuteLineAudioCues(DialogueLine line)
    {
        if (line == null || AudioManager.Instance == null)
        {
            return;
        }

        if (line.stopBgm)
        {
            // Giảm nhanh nhạc nền và âm thanh môi trường trong 0.1s để tạo khoảng lặng tuyệt đối (VD: Bad Ending)
            AudioManager.Instance.StopBGM(0.1f);
            AudioManager.Instance.StopAmbient(0.1f);
            AudioManager.Instance.StopAmbience(0.1f);
        }

        if (!string.IsNullOrEmpty(line.playSfx))
        {
            // Giữ nguyên cao độ gốc (pitchJitter = 0f) cho SFX kịch tính theo mạch thoại
            AudioManager.Instance.PlaySFX(line.playSfx, pitchJitter: 0f);
        }
    }

    private void UpdateVisualNovelStage(DialogueLine line)
    {
        if (leftCharacterDisplay == null && rightCharacterDisplay == null) return;

        if (line.clearStage)
        {
            if (leftCharacterDisplay != null) leftCharacterDisplay.Hide();
            if (rightCharacterDisplay != null) rightCharacterDisplay.Hide();
            _isLeftCharacterShown = false;
            _isRightCharacterShown = false;
            return;
        }

        bool hasExplicitLeft = !string.IsNullOrEmpty(line.leftCharacter);
        bool hasExplicitRight = !string.IsNullOrEmpty(line.rightCharacter);

        // 1. Xử lý chỉ định thủ công từ JSON (nếu có)
        if (hasExplicitLeft && leftCharacterDisplay != null)
        {
            if (line.leftCharacter.Equals("hide", StringComparison.OrdinalIgnoreCase))
            {
                leftCharacterDisplay.Hide();
                _isLeftCharacterShown = false;
            }
            else
            {
                Sprite leftSprite = VNCharacterLibrary.LoadFullBody(line.leftCharacter);
                leftCharacterDisplay.ShowSprite(leftSprite);
                _isLeftCharacterShown = leftSprite != null;
            }
        }

        if (hasExplicitRight && rightCharacterDisplay != null)
        {
            if (line.rightCharacter.Equals("hide", StringComparison.OrdinalIgnoreCase))
            {
                rightCharacterDisplay.Hide();
                _isRightCharacterShown = false;
            }
            else
            {
                Sprite rightSprite = VNCharacterLibrary.LoadFullBody(line.rightCharacter);
                rightCharacterDisplay.ShowSprite(rightSprite);
                _isRightCharacterShown = rightSprite != null;
            }
        }

        // 2. Tự động suy diễn từ line.portrait (tương thích 100% với toàn bộ Scene01..06.json)
        string folder = VNCharacterLibrary.GetCharacterFolder(line.portrait);
        bool isPhoneCall = !string.IsNullOrEmpty(line.speaker)
                           && line.speaker.IndexOf("Điện thoại", StringComparison.OrdinalIgnoreCase) >= 0;

        if (!hasExplicitLeft && folder == "Main" && leftCharacterDisplay != null)
        {
            Sprite full = VNCharacterLibrary.LoadFullBody(line.portrait);
            if (full != null)
            {
                leftCharacterDisplay.ShowSprite(full);
                _isLeftCharacterShown = true;
            }
        }
        else if (!hasExplicitRight && !string.IsNullOrEmpty(folder) && folder != "Main" && !isPhoneCall && rightCharacterDisplay != null)
        {
            Sprite full = VNCharacterLibrary.LoadFullBody(line.portrait);
            if (full != null)
            {
                rightCharacterDisplay.ShowSprite(full);
                _isRightCharacterShown = true;
            }
        }

        // 3. Căn vị trí ngang tự động: 1 nhân vật căn giữa/lệch nhẹ theo centerSinglePortrait, 2 nhân vật đứng đối xứng ±460
        UpdatePortraitStageLayout();

        // 4. Làm sáng + phóng 1.0x nhân vật đang nói, làm tối nhẹ + thu 0.95x nhân vật đang nghe
        ApplySpeakerHighlight(line.activeSide, isPhoneCall ? null : folder);
    }

    /// <summary>
    /// Công thức crop bán thân lớn phong cách Visual Novel cổ điển (Umineko):
    /// - Kết hợp SizeDelta = (1100, 1580) và portraitPosY = -580f để giấu toàn bộ phần chân dưới mép màn hình,
    ///   đẩy đỉnh đầu nhân vật lên ~85–90% chiều cao khung hình và để DialogueBox nổi che phần bụng/hông.
    /// - Khi chỉ có 1 nhân vật (centerSinglePortrait = true) -> căn tại x = singlePortraitOffsetX (mặc định 0).
    /// - Khi có 2 nhân vật -> đặt đối xứng 2 bên tại Left = -portraitSideOffsetX (-430), Right = +portraitSideOffsetX (+430).
    /// </summary>
    private void UpdatePortraitStageLayout()
    {
        float sideOffset = Mathf.Abs(portraitSideOffsetX);

        if (_isLeftCharacterShown && !_isRightCharacterShown)
        {
            if (_leftPortraitRect != null)
            {
                float targetX = centerSinglePortrait ? singlePortraitOffsetX : -sideOffset;
                _leftPortraitRect.anchoredPosition = new Vector2(targetX, portraitPosY);
            }
        }
        else if (!_isLeftCharacterShown && _isRightCharacterShown)
        {
            if (_rightPortraitRect != null)
            {
                float targetX = centerSinglePortrait ? singlePortraitOffsetX : sideOffset;
                _rightPortraitRect.anchoredPosition = new Vector2(targetX, portraitPosY);
            }
        }
        else if (_isLeftCharacterShown && _isRightCharacterShown)
        {
            if (_leftPortraitRect != null)
            {
                _leftPortraitRect.anchoredPosition = new Vector2(-sideOffset, portraitPosY);
            }

            if (_rightPortraitRect != null)
            {
                _rightPortraitRect.anchoredPosition = new Vector2(sideOffset, portraitPosY);
            }
        }
    }

    private void ApplySpeakerHighlight(string explicitSide, string portraitFolder)
    {
        string side = explicitSide;
        if (string.IsNullOrEmpty(side))
        {
            if (portraitFolder == "Main") side = "left";
            else if (!string.IsNullOrEmpty(portraitFolder)) side = "right";
            else side = "none"; // Người dẫn chuyện hoặc cuộc gọi điện thoại
        }

        bool leftSpeaking = side.Equals("left", StringComparison.OrdinalIgnoreCase)
                            || side.Equals("both", StringComparison.OrdinalIgnoreCase);
        bool rightSpeaking = side.Equals("right", StringComparison.OrdinalIgnoreCase)
                             || side.Equals("both", StringComparison.OrdinalIgnoreCase);

        // Khi chỉ có đúng 1 nhân vật đang đứng một mình và đang nói -> luôn giữ scale 1.0f rõ nét
        if (leftCharacterDisplay != null)
        {
            leftCharacterDisplay.SetSpeaking(leftSpeaking);
            if (_leftPortraitRect != null)
            {
                float scale = leftSpeaking ? activeSpeakerScale : inactiveSpeakerScale;
                _leftPortraitRect.localScale = new Vector3(scale, scale, 1f);
            }
        }

        if (rightCharacterDisplay != null)
        {
            rightCharacterDisplay.SetSpeaking(rightSpeaking);
            if (_rightPortraitRect != null)
            {
                float scale = rightSpeaking ? activeSpeakerScale : inactiveSpeakerScale;
                _rightPortraitRect.localScale = new Vector3(scale, scale, 1f);
            }
        }
    }

    private void HideAllStageCharactersImmediate()
    {
        _isLeftCharacterShown = false;
        _isRightCharacterShown = false;
        if (leftCharacterDisplay != null) leftCharacterDisplay.Hide(0f);
        if (rightCharacterDisplay != null) rightCharacterDisplay.Hide(0f);
    }

    private IEnumerator TypeText(string text)
    {
        if (dialogueText == null)
        {
            Debug.LogError("[DialogueManager] Chưa gán dialogueText trên Inspector.");
            yield break;
        }

        dialogueText.text = text;
        dialogueText.ForceMeshUpdate();
        int totalVisible = dialogueText.textInfo.characterCount;

        if (!enableTypewriter || charactersPerSecond <= 0f || totalVisible <= 0)
        {
            dialogueText.maxVisibleCharacters = int.MaxValue;
            FinishTyping();
            yield break;
        }

        isTyping = true;
        dialogueText.maxVisibleCharacters = 0;
        RefreshContinueHintState();

        TMP_CharacterInfo[] charInfo = dialogueText.textInfo.characterInfo;
        int blipInterval = Mathf.Max(1, blipEveryNCharacters);
        int nonWhitespaceCount = 0;
        int revealed = 0;
        float elapsedChars = 0f;

        try
        {
            while (revealed < totalVisible)
            {
                // Dùng Time.deltaTime (0-GC) để hiệu ứng gõ chữ tự động đứng yên khi PauseCanvas đặt Time.timeScale == 0
                elapsedChars += Time.deltaTime * charactersPerSecond;
                int targetRevealed = Mathf.Min(totalVisible, Mathf.FloorToInt(elapsedChars));

                if (targetRevealed > revealed)
                {
                    bool shouldPlayBlip = false;
                    for (int c = revealed; c < targetRevealed; c++)
                    {
                        char ch = (charInfo != null && c < charInfo.Length) ? charInfo[c].character : 'a';
                        if (ch != ' ' && ch != '\n' && ch != '\r' && ch != '\t')
                        {
                            nonWhitespaceCount++;
                            if (nonWhitespaceCount % blipInterval == 0)
                            {
                                shouldPlayBlip = true;
                            }
                        }
                    }

                    revealed = targetRevealed;
                    dialogueText.maxVisibleCharacters = revealed;

                    if (shouldPlayBlip)
                    {
                        PlayDialogueBlipSfx();
                    }
                }

                yield return null;
            }
        }
        finally
        {
            typingCoroutine = null;
        }

        FinishTyping();
    }

    private void PlayDialogueBlipSfx()
    {
        if (blipVolumeScale <= 0f || AudioManager.Instance == null)
        {
            return;
        }

        // Biến thiên pitch nhẹ 0.94..1.06 (jitter 0.06) và ăn đúng thanh âm lượng SFX + cờ Mute
        AudioManager.Instance.PlaySFX(AudioKeys.SFX_DialogueBlip, pitchJitter: 0.06f, volumeScale: blipVolumeScale);
    }

    private void FinishTyping()
    {
        isTyping = false;
        typingCoroutine = null;
        if (dialogueText != null) dialogueText.maxVisibleCharacters = int.MaxValue;
        RefreshContinueHintState();
    }

    /// <summary>Cổng tương thích cho Button.onClick trên DialoguePanel — chuyển tiếp vào HandleAdvanceInput().</summary>
    public void AdvanceDialogue()
    {
        HandleAdvanceInput();
    }

    /// <summary>
    /// Cổng duy nhất (DRY &amp; SRP) xử lý mọi thao tác tiến thoại (Space, Enter, Click ngoài khung, Button.onClick trên khung thoại).
    /// Chống kích hoạt đúp trong cùng 1 frame qua lastAdvanceFrame.
    /// </summary>
    public void HandleAdvanceInput()
    {
        if (!IsDialogueActive || currentSequence == null) return;
        if (PauseMenuController.Instance != null && PauseMenuController.Instance.IsPaused) return;
        if (choicesPanel != null && choicesPanel.activeSelf) return;

        // Chống kích hoạt đúp trong cùng 1 frame (VD: bấm Space + Click hoặc hai sự kiện UI trùng frame)
        if (lastAdvanceFrame == Time.frameCount) return;
        lastAdvanceFrame = Time.frameCount;

        if (isTyping)
        {
            // Bấm lần 1 khi chữ đang chạy -> dừng coroutine ngay & hiện đủ 100% câu, KHÔNG chuyển sang câu kế
            if (typingCoroutine != null) StopCoroutine(typingCoroutine);
            typingCoroutine = null;
            if (dialogueText != null) dialogueText.text = fullLineText;
            FinishTyping();
            return;
        }

        lineIndex++;
        if (lineIndex < currentSequence.lines.Count)
        {
            ShowLine(currentSequence.lines[lineIndex]);
        }
        else
        {
            ShowChoicesOrEnd();
        }
    }

    private static bool IsPointerOverUI()
    {
        return EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
    }

    // ---------------- Chỉ dẫn phím tiếp tục góc dưới-phải (0-GC) ----------------

    private void RefreshContinueHintState()
    {
        if (continueHintText == null) return;

        if (!IsDialogueActive)
        {
            HideContinueHintImmediate();
            return;
        }

        // Phương án A: khi bảng lựa chọn mở trên PC, thay thế vị trí "Space >>" góc dưới-phải hộp thoại bằng gợi ý phím chọn
        bool choicesOpen = choicesPanel != null && choicesPanel.activeSelf;
        if (choicesOpen)
        {
#if UNITY_ANDROID || UNITY_IOS
            HideContinueHintImmediate();
            return;
#else
            if (Application.isMobilePlatform || _activeChoiceCount <= 0)
            {
                HideContinueHintImmediate();
                return;
            }

            if (!continueHintText.gameObject.activeSelf)
            {
                continueHintText.gameObject.SetActive(true);
            }

            continueHintText.overflowMode = TextOverflowModes.Overflow;
            continueHintText.richText = true;
            _hasSetHintState = false;
            continueHintText.text = _activeChoiceCount >= 2 ? ChoiceHintMultiText : ChoiceHintSingleText;
            SetContinueHintAlpha(ChoiceHintAlpha);
            return;
#endif
        }

        if (!continueHintText.gameObject.activeSelf)
        {
            continueHintText.gameObject.SetActive(true);
        }

        bool isReady = !isTyping;
        if (!_hasSetHintState || _lastHintWasReady != isReady)
        {
            _hasSetHintState = true;
            _lastHintWasReady = isReady;
            continueHintText.text = isReady ? _cachedHintReady : _cachedHintTyping;
        }

        if (!isReady)
        {
            SetContinueHintAlpha(ContinueHintTypingAlpha);
        }
    }

    private void UpdateContinueHintPulse()
    {
        if (continueHintText == null || isTyping) return;
        if (choicesPanel != null && choicesPanel.activeSelf) return;
        if (PauseMenuController.Instance != null && PauseMenuController.Instance.IsPaused) return;

        // Dao động alpha mượt 0.45..1.0 theo Time.unscaledTime (không sinh rác GC)
        float t = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * ContinueHintPulseSpeed);
        SetContinueHintAlpha(Mathf.Lerp(ContinueHintPulseMinAlpha, ContinueHintPulseMaxAlpha, t));
    }

    private void HideContinueHintImmediate()
    {
        _hasSetHintState = false;
        if (continueHintText != null && continueHintText.gameObject.activeSelf)
        {
            continueHintText.gameObject.SetActive(false);
        }

        SetContinueHintAlpha(0f);
    }

    private void SetContinueHintAlpha(float alpha)
    {
        if (continueHintCanvasGroup != null)
        {
            continueHintCanvasGroup.alpha = alpha;
        }
        else if (continueHintText != null)
        {
            continueHintText.alpha = alpha;
        }
    }

    // ---------------- Lựa chọn (Object Pooling tối ưu GC) ----------------

    private void ShowChoicesOrEnd()
    {
        if (choicesPanel == null || choiceButtonPrefab == null
            || currentSequence.choices == null || currentSequence.choices.Count == 0)
        {
            FinishCurrentSequenceAndEnd();
            return;
        }

        // Bảo đảm tắt hết các nút cũ đang dùng trước khi nạp lượt lựa chọn mới (tái sử dụng Pool, không Instantiate/Destroy liên tục)
        for (int i = 0; i < _choicePool.Count; i++)
        {
            if (_choicePool[i] != null && _choicePool[i].button != null)
            {
                _choicePool[i].boundChoice = null;
                _choicePool[i].button.gameObject.SetActive(false);
            }
        }

        int shown = 0;
        for (int i = 0; i < currentSequence.choices.Count; i++)
        {
            DialogueChoice choice = currentSequence.choices[i];
            if (choice == null) continue;

            if (!string.IsNullOrEmpty(choice.requiredPuzzleState)
                && (GameStateManager.Instance == null
                    || !GameStateManager.Instance.GetPuzzleState(choice.requiredPuzzleState)))
            {
                continue;
            }

            PooledChoiceSlot slot = GetOrCreateChoiceSlot(shown);
            slot.boundChoice = choice;
            slot.baseText = FormatChoiceDisplayText(ReplacePlayerName(choice.choiceText));
            if (slot.label != null)
            {
                slot.label.text = slot.baseText;
            }

            slot.button.gameObject.SetActive(true);
            shown++;
        }

        if (shown == 0)
        {
            FinishCurrentSequenceAndEnd();
            return;
        }

        _activeChoiceCount = shown;
        _selectedChoiceIndex = 0;
        _choicesOpenedUnscaledTime = Time.unscaledTime;
        _choicesOpenedFrame = Time.frameCount;

        // Xóa focus EventSystem cũ để tránh phím Space/Enter ăn nhầm nút UI trước đó
        if (EventSystem.current != null)
        {
            EventSystem.current.SetSelectedGameObject(null);
        }

        choicesPanel.SetActive(true);

        // Cập nhật highlight & chỉ báo [F] cho lựa chọn đầu tiên (index 0), đồng thời chuyển góc dưới-phải hộp thoại sang gợi ý chọn thoại
        UpdateChoiceSelectionVisuals();
        RefreshContinueHintState();

        // Ép tính toán lại bố cục đúng 1 lần lúc mở để các nút có ContentSizeFitter giãn chiều cao ngay trong frame đầu
        for (int i = 0; i < shown; i++)
        {
            if (_choicePool[i].rectTransform != null)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(_choicePool[i].rectTransform);
            }
        }

        if (_choicesPanelRect == null)
        {
            _choicesPanelRect = choicesPanel.GetComponent<RectTransform>();
        }

        if (_choicesPanelRect != null)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(_choicesPanelRect);
        }
    }

    private PooledChoiceSlot GetOrCreateChoiceSlot(int index)
    {
        while (_choicePool.Count <= index)
        {
            int poolIndex = _choicePool.Count;
            Button button = Instantiate(choiceButtonPrefab, choicesPanel.transform);
            button.gameObject.name = $"ChoiceButton_Pool_{poolIndex}";
            // Tắt Navigation mặc định của Unity Button để không xung đột với W/S/Mũi tên/F tùy chỉnh
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.onClick.RemoveAllListeners();
            button.onClick.AddListener(() => OnPooledChoiceClicked(poolIndex));

            DialogueChoiceHoverRelay hoverRelay = button.GetComponent<DialogueChoiceHoverRelay>();
            if (hoverRelay == null)
            {
                hoverRelay = button.gameObject.AddComponent<DialogueChoiceHoverRelay>();
            }
            hoverRelay.Bind(this, poolIndex);

            Image bgImage = button.targetGraphic as Image;
            if (bgImage == null)
            {
                bgImage = button.GetComponent<Image>();
            }

            Outline outline = button.GetComponent<Outline>();
            TMP_Text label = button.GetComponentInChildren<TMP_Text>(true);
            if (label != null)
            {
                label.richText = true;
            }

            PooledChoiceSlot slot = new PooledChoiceSlot
            {
                button = button,
                label = label,
                rectTransform = button.GetComponent<RectTransform>(),
                backgroundImage = bgImage,
                outline = outline,
                defaultBgColor = bgImage != null ? bgImage.color : new Color(0.11f, 0.10f, 0.09f, 0.90f),
                defaultOutlineColor = outline != null ? outline.effectColor : new Color(0.45f, 0.37f, 0.25f, 0.85f),
                defaultTextColor = label != null ? label.color : new Color(0.92f, 0.88f, 0.80f, 1f),
                baseText = string.Empty,
                boundChoice = null
            };
            _choicePool.Add(slot);
        }

        return _choicePool[index];
    }

    private void OnPooledChoiceClicked(int poolIndex)
    {
        if (poolIndex < 0 || poolIndex >= _choicePool.Count) return;

        DialogueChoice chosen = _choicePool[poolIndex].boundChoice;
        if (chosen != null)
        {
            OnChoiceSelected(chosen);
        }
    }

    private void OnChoiceSelected(DialogueChoice choice)
    {
        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.PlaySFX(AudioKeys.SFX_UI_Click);
        }

        if (!string.IsNullOrEmpty(choice.setPuzzleState) && GameStateManager.Instance != null)
        {
            GameStateManager.Instance.TriggerPuzzleState(choice.setPuzzleState);
        }

        HideChoicesPanel();

        if (string.IsNullOrEmpty(choice.nextDialogueID))
        {
            FinishCurrentSequenceAndEnd();
        }
        else
        {
            PlaySequence(choice.nextDialogueID);
        }
    }

    private void HideChoicesPanel()
    {
        _activeChoiceCount = 0;
        _selectedChoiceIndex = 0;
        _choicesOpenedFrame = -1;

        for (int i = 0; i < _choicePool.Count; i++)
        {
            if (_choicePool[i] != null && _choicePool[i].button != null)
            {
                _choicePool[i].boundChoice = null;
                _choicePool[i].baseText = string.Empty;
                if (_choicePool[i].rectTransform != null)
                {
                    _choicePool[i].rectTransform.localScale = Vector3.one;
                }
                _choicePool[i].button.gameObject.SetActive(false);
            }
        }

        if (choicesPanel != null) choicesPanel.SetActive(false);
        RefreshContinueHintState();
    }

    // ---------------- Điều hướng lựa chọn bằng bàn phím kiểu Genshin Impact (W/S/Mũi tên + F) ----------------

    private void HandleChoicesKeyboardNavigation()
    {
        if (PauseMenuController.Instance != null && PauseMenuController.Instance.IsPaused)
        {
            return;
        }

        if (_activeChoiceCount <= 0)
        {
            return;
        }

        // Di chuyển lên/xuống vòng tròn khi có từ 2 lựa chọn trở lên
        if (_activeChoiceCount >= 2)
        {
            if (WasChoiceUpPressed())
            {
                int prev = (_selectedChoiceIndex - 1 + _activeChoiceCount) % _activeChoiceCount;
                SetSelectedChoiceIndex(prev, playSfx: true);
                return;
            }

            if (WasChoiceDownPressed())
            {
                int next = (_selectedChoiceIndex + 1) % _activeChoiceCount;
                SetSelectedChoiceIndex(next, playSfx: true);
                return;
            }
        }

        // Chống ăn phím F cùng frame khi vừa mở thoại/bảng lựa chọn (độ trễ an toàn 0.15s)
        bool pastGuardWindow = Time.frameCount > _choicesOpenedFrame
                               && (Time.unscaledTime - _choicesOpenedUnscaledTime) >= ChoiceConfirmGuardDelay;
        if (pastGuardWindow && WasChoiceConfirmPressed())
        {
            int confirmIndex = Mathf.Clamp(_selectedChoiceIndex, 0, _activeChoiceCount - 1);
            OnPooledChoiceClicked(confirmIndex);
        }
    }

    private void HandleChoicePointerEnter(int slotIndex)
    {
        if (!IsDialogueActive || choicesPanel == null || !choicesPanel.activeSelf) return;
        if (slotIndex < 0 || slotIndex >= _activeChoiceCount) return;

        SetSelectedChoiceIndex(slotIndex, playSfx: false);
    }

    private void SetSelectedChoiceIndex(int newIndex, bool playSfx)
    {
        if (_activeChoiceCount <= 0) return;

        int clamped = Mathf.Clamp(newIndex, 0, _activeChoiceCount - 1);
        if (clamped == _selectedChoiceIndex) return;

        _selectedChoiceIndex = clamped;
        UpdateChoiceSelectionVisuals();

        if (playSfx && AudioManager.Instance != null)
        {
            AudioManager.Instance.PlaySFX(AudioKeys.SFX_UI_Click);
        }
    }

    private void UpdateChoiceSelectionVisuals()
    {
        for (int i = 0; i < _activeChoiceCount && i < _choicePool.Count; i++)
        {
            PooledChoiceSlot slot = _choicePool[i];
            if (slot == null || slot.button == null) continue;

            bool isSelected = (i == _selectedChoiceIndex);

            if (slot.backgroundImage != null)
            {
                slot.backgroundImage.color = isSelected ? SelectedChoiceBgColor : slot.defaultBgColor;
            }

            if (slot.outline != null)
            {
                slot.outline.effectColor = isSelected ? SelectedChoiceOutlineColor : slot.defaultOutlineColor;
            }

            if (slot.label != null)
            {
                slot.label.color = isSelected ? SelectedChoiceTextColor : slot.defaultTextColor;
                slot.label.text = slot.baseText;
            }

            if (slot.rectTransform != null)
            {
                slot.rectTransform.localScale = isSelected ? SelectedChoiceScale : Vector3.one;
            }
        }
    }

    private static bool WasChoiceUpPressed()
    {
#if ENABLE_INPUT_SYSTEM
        Keyboard kb = Keyboard.current;
        if (kb != null)
        {
            return kb.wKey.wasPressedThisFrame || kb.upArrowKey.wasPressedThisFrame;
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetKeyDown(KeyCode.W) || Input.GetKeyDown(KeyCode.UpArrow);
#else
        return false;
#endif
    }

    private static bool WasChoiceDownPressed()
    {
#if ENABLE_INPUT_SYSTEM
        Keyboard kb = Keyboard.current;
        if (kb != null)
        {
            return kb.sKey.wasPressedThisFrame || kb.downArrowKey.wasPressedThisFrame;
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetKeyDown(KeyCode.S) || Input.GetKeyDown(KeyCode.DownArrow);
#else
        return false;
#endif
    }

    private static bool WasChoiceConfirmPressed()
    {
#if ENABLE_INPUT_SYSTEM
        Keyboard kb = Keyboard.current;
        if (kb != null)
        {
            return kb.fKey.wasPressedThisFrame;
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetKeyDown(KeyCode.F);
#else
        return false;
#endif
    }

    private void FinishCurrentSequenceAndEnd()
    {
        string endState = currentSequence != null ? currentSequence.setPuzzleStateOnEnd : null;
        string nextScene = currentSequence != null ? currentSequence.nextSceneName : null;

        if (!string.IsNullOrEmpty(endState) && GameStateManager.Instance != null)
        {
            GameStateManager.Instance.TriggerPuzzleState(endState);
        }

        EndDialogue();

        if (!string.IsNullOrEmpty(nextScene))
        {
            SceneManager.LoadScene(nextScene);
        }
    }

    public void EndDialogue()
    {
        // Lưu biến tạm finishedId trước khi đặt lại toàn bộ trạng thái đóng thoại
        string finishedId = _currentDialogueId;
        _currentDialogueId = string.Empty;

        if (typingCoroutine != null) StopCoroutine(typingCoroutine);
        typingCoroutine = null;
        isTyping = false;
        IsDialogueActive = false;
        currentSequence = null;

        HideChoicesPanel();
        HideContinueHintImmediate();
        if (dialogueText != null) dialogueText.text = string.Empty;
        if (nameText != null) nameText.text = string.Empty;
        if (speakerNamePlate != null) speakerNamePlate.SetActive(false);
        if (portraitImage != null) portraitImage.gameObject.SetActive(false);
        HideAllStageCharactersImmediate();
        if (stageRoot != null) stageRoot.SetActive(false);
        if (dialoguePanel != null) dialoguePanel.SetActive(false);

        // Trả lại quyền điều khiển cho người chơi TRƯỚC khi bắn sự kiện kết thúc
        // để nếu Chapter1Director mở ngay thoại mới hoặc Title Card trong callback sẽ không bị xung đột IsDialogueActive
        if (GameStateManager.Instance != null)
        {
            GameStateManager.Instance.ChangeState(GameState.FreeRoam);
        }

        OnDialogueEnded?.Invoke();

        if (!string.IsNullOrEmpty(finishedId))
        {
            OnDialogueSequenceEnded?.Invoke(finishedId);
        }
    }

    // ---------------- Tiện ích ----------------

    private string ReplacePlayerName(string input)
    {
        // Dùng PlayerProfile cache trên RAM (tránh cấp phát chuỗi rác khi không có "{playerName}")
        return PlayerProfile.ReplacePlayerNameToken(input);
    }

    /// <summary>
    /// Chuẩn hóa nội dung nút lựa chọn (bỏ cặp ngoặc vuông '[' ']' bọc ngoài nếu có và Trim khoảng trắng thừa).
    /// </summary>
    private static string FormatChoiceDisplayText(string rawText)
    {
        if (string.IsNullOrEmpty(rawText))
        {
            return string.Empty;
        }

        string trimmed = rawText.Trim();
        if (trimmed.Length >= 2 && trimmed[0] == '[' && trimmed[trimmed.Length - 1] == ']')
        {
            return trimmed.Substring(1, trimmed.Length - 2).Trim();
        }

        return trimmed;
    }

    private static string NormalizeDialogueResourceName(string rawName)
    {
        string normalized = rawName.Trim().Replace('\\', '/');

        if (normalized.StartsWith(DialoguesResourceFolder, StringComparison.OrdinalIgnoreCase))
        {
            normalized = normalized.Substring(DialoguesResourceFolder.Length);
        }

        if (normalized.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
        {
            normalized = normalized.Substring(0, normalized.Length - 5);
        }

        return normalized;
    }

    private void SetPortrait(string portraitName)
    {
        if (portraitImage == null) return;

        if (string.IsNullOrEmpty(portraitName))
        {
            portraitImage.gameObject.SetActive(false);
            return;
        }

        Sprite sprite = VNCharacterLibrary.LoadPortrait(portraitName);
        if (sprite == null)
        {
            Debug.LogWarning($"[DialogueManager] Không tìm thấy portrait cho key '{portraitName}'.");
            portraitImage.gameObject.SetActive(false);
            return;
        }

        portraitImage.sprite = sprite;
        portraitImage.preserveAspect = true;
        portraitImage.gameObject.SetActive(true);
    }
}
