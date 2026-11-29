using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using VongNguyet.VN;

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
    public event Action OnDialogueEnded;
    /// <summary>Phát sau khi phiên hội thoại đã đóng hoàn toàn (truyền dialogueID vừa kết thúc).</summary>
    public event Action<string> OnDialogueSequenceEnded;

    [Header("Giao diện hội thoại (UI)")]
    [SerializeField] private TMP_Text nameText;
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

    [Header("Hiệu ứng gõ chữ (Typewriter)")]
    [SerializeField] private float typeSpeed = 0.03f;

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

    // Cấu trúc 1 slot nút lựa chọn tái sử dụng (Object Pooling) để tránh Instantiate/Destroy sinh rác GC
    private sealed class PooledChoiceSlot
    {
        public Button button;
        public TMP_Text label;
        public RectTransform rectTransform;
        public DialogueChoice boundChoice;
    }

    private readonly List<PooledChoiceSlot> _choicePool = new List<PooledChoiceSlot>(6);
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

    public bool IsDialogueActive { get; private set; }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;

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
        HideAllStageCharactersImmediate();
    }

    private void Update()
    {
#if ENABLE_LEGACY_INPUT_MANAGER
        if (!IsDialogueActive) return;

        // Tránh lỡ skip dòng đầu tiên ở đúng frame vừa bấm mở hội thoại
        if (Time.frameCount == dialogueStartedFrame) return;

        if (Input.GetMouseButtonDown(0) || Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return))
        {
            AdvanceDialogue();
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
        if (nameText != null) nameText.text = ReplacePlayerName(line.speaker);

        SetPortrait(line.portrait);
        UpdateVisualNovelStage(line);
        TryExecuteLinePuzzleState(line);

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

        isTyping = true;
        dialogueText.text = text;
        dialogueText.maxVisibleCharacters = 0;

        dialogueText.ForceMeshUpdate();
        int total = dialogueText.textInfo.characterCount;
        // Khởi tạo 1 lần trước vòng lặp for trong hàm TypeText để tái sử dụng, tránh sinh rác GC
        WaitForSeconds charDelay = new WaitForSeconds(typeSpeed);

        for (int i = 0; i <= total; i++)
        {
            dialogueText.maxVisibleCharacters = i;
            yield return charDelay; // Dùng lại biến đã cache thay vì gọi "new" liên tục
        }
        FinishTyping();
    }

    private void FinishTyping()
    {
        isTyping = false;
        typingCoroutine = null;
        if (dialogueText != null) dialogueText.maxVisibleCharacters = int.MaxValue;
    }

    public void AdvanceDialogue()
    {
        if (!IsDialogueActive || currentSequence == null) return;
        if (choicesPanel != null && choicesPanel.activeSelf) return;

        if (isTyping)
        {
            if (typingCoroutine != null) StopCoroutine(typingCoroutine);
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
            if (slot.label != null)
            {
                slot.label.text = ReplacePlayerName(choice.choiceText);
            }

            slot.button.gameObject.SetActive(true);
            shown++;
        }

        if (shown == 0)
        {
            FinishCurrentSequenceAndEnd();
            return;
        }

        choicesPanel.SetActive(true);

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
            button.onClick.RemoveAllListeners();
            button.onClick.AddListener(() => OnPooledChoiceClicked(poolIndex));

            PooledChoiceSlot slot = new PooledChoiceSlot
            {
                button = button,
                label = button.GetComponentInChildren<TMP_Text>(true),
                rectTransform = button.GetComponent<RectTransform>(),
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
        for (int i = 0; i < _choicePool.Count; i++)
        {
            if (_choicePool[i] != null && _choicePool[i].button != null)
            {
                _choicePool[i].boundChoice = null;
                _choicePool[i].button.gameObject.SetActive(false);
            }
        }

        if (choicesPanel != null) choicesPanel.SetActive(false);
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
        if (dialogueText != null) dialogueText.text = string.Empty;
        if (nameText != null) nameText.text = string.Empty;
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
