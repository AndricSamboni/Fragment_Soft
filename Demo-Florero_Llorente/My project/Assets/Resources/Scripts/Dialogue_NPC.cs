using UnityEngine;
using System;
using System.Collections;
using TMPro;

// Handles player interaction, quest-specific dialogue and optional typewriter audio.
public class Dialogue_NPC : MonoBehaviour
{
    // Lets PauseMenuManager check whether a conversation is in progress.
    public static bool IsDialogueActive { get; private set; }

    [Header("Interface")]
    [SerializeField] private GameObject DialogueMark;
    [SerializeField] private GameObject Dialoguepanel;
    [SerializeField] private TMP_Text dialogueText;
    [SerializeField, TextArea(4, 6)] private string[] dialogueLines;
    [SerializeField, Min(0f)] private float typingTime = 0.05f;

    [Header("Quests")]
    [SerializeField] private QuestTarget questTarget;
    [SerializeField] private bool advanceQuestWhenDialogueEnds = true;
    [Tooltip("When enabled, the player can talk to this NPC only while it has an available objective.")]
    [SerializeField] private bool onlyTalkDuringQuest = true;

    [Serializable]
    public class QuestDialogue
    {
        public string questId;
        [Tooltip("Zero-based index of the objective in the StoryQuestManager Steps list.")]
        public int stepIndex;
        [TextArea(3, 6)] public string[] lines;
    }
    [Tooltip("Optional dialogue for each quest and objective. Uses Dialogue Lines when no entry matches.")]
    [SerializeField] private QuestDialogue[] questDialogues;

    [Header("NPC Voice")]
    [Tooltip("Short vocal sound played as dialogue letters appear.")]
    [SerializeField] private AudioClip voiceBlip;
    [SerializeField, Range(0f, 1f)] private float voiceVolume = 0.35f;
    [SerializeField, Min(1)] private int lettersPerBlip = 2;
    private AudioSource blipSource;
    // Voice variation has its own random generator so it does not affect gameplay randomness.
    private readonly System.Random voiceRandom = new System.Random();

    private StoryQuestManager manager;
    private bool isPlayerInRange;
    private bool didDialogueStart;
    private int lineIndex;
    private Coroutine typingRoutine;
    private float previousTimeScale = 1f;
    private string[] activeLines;

    private void Awake()
    {
        if (questTarget == null) questTarget = GetComponent<QuestTarget>();
    }

    private void Start()
    {
        manager = StoryQuestManager.Instance;
        if (manager != null) manager.OnProgressChanged += UpdateAvailability;
        if (DialogueMark != null) DialogueMark.SetActive(false);
        // NPCs share this panel. Opening or closing it here could interrupt another conversation.
        UpdateAvailability();
    }

    // Enable onlyTalkDuringQuest to offer dialogue only when this target matches a relevant
    // quest step.
    private bool MissionAvailable()
    {
        if (!onlyTalkDuringQuest) return true;
        if (manager == null) manager = StoryQuestManager.Instance;
        return manager != null && questTarget != null && manager.CanInteractTarget(questTarget.targetId);
    }

    private void UpdateAvailability()
    {
        if (DialogueMark != null && !didDialogueStart)
            DialogueMark.SetActive(isPlayerInRange && MissionAvailable());
    }

    // While a line is typing, E reveals the rest of it. A subsequent press advances the
    // conversation.
    private void Update()
    {
        if (PauseMenuManager.IsPaused) return;
        if (ControlsTutorial2D.BlocksInteractions) return;
        if (!isPlayerInRange || !Input.GetKeyDown(KeyCode.E)) return;
        if (!didDialogueStart)
        {
            if (!MissionAvailable()) return;
            activeLines = SelectLines();
            if (activeLines == null || activeLines.Length == 0) return;
            StartDialogue();
        }
        else if (typingRoutine != null)
        {
            StopCoroutine(typingRoutine);
            typingRoutine = null;
            StopBlip();
            dialogueText.text = activeLines[lineIndex];
        }
        else
        {
            NextDialogueLine();
        }
    }

    // Match both the quest ID and step index so the same NPC can say different things on later
    // visits.
    private string[] SelectLines()
    {
        if (manager != null && questTarget != null &&
            manager.TryGetRelevantStep(questTarget.targetId, out string id, out int step))
        {
            if (questDialogues != null)
                foreach (QuestDialogue dialogue in questDialogues)
                    if (dialogue != null && dialogue.questId == id &&
                        dialogue.stepIndex == step && dialogue.lines != null && dialogue.lines.Length > 0)
                        return dialogue.lines;
        }
        return dialogueLines;
    }

    // Save the current time scale before pausing. Dialogue text uses real time so it can still
    // appear character by character.
    private void StartDialogue()
    {
        if (Dialoguepanel == null || dialogueText == null) return;
        didDialogueStart = true;
        IsDialogueActive = true;
        lineIndex = 0;
        previousTimeScale = Time.timeScale > 0f ? Time.timeScale : 1f;
        Time.timeScale = 0f;
        Dialoguepanel.SetActive(true);
        if (DialogueMark != null) DialogueMark.SetActive(false);
        typingRoutine = StartCoroutine(ShowLine());
    }

    private void NextDialogueLine()
    {
        StopBlip();
        lineIndex++;
        if (lineIndex < activeLines.Length)
            typingRoutine = StartCoroutine(ShowLine());
        else
            FinishDialogue();
    }

    // Quest progress is submitted here when configured, after the player has finished reading.
    private void FinishDialogue()
    {
        didDialogueStart = false;
        IsDialogueActive = false;
        if (typingRoutine != null) StopCoroutine(typingRoutine);
        typingRoutine = null;
        if (Dialoguepanel != null) Dialoguepanel.SetActive(false);
        Time.timeScale = PauseMenuManager.IsPaused ? 0f : previousTimeScale;
        // Submit the interaction only after the final line has been dismissed.
        if (advanceQuestWhenDialogueEnds && questTarget != null)
            questTarget.ExecuteInteraction();
        UpdateAvailability();
    }

    private IEnumerator ShowLine()
    {
        dialogueText.text = string.Empty;
        int letters = 0;
        bool insideTag = false;
        foreach (char ch in activeLines[lineIndex])
        {
            dialogueText.text += ch;
            // Keep rich-text tags, punctuation and spaces silent.
            if (dialogueText.richText && ch == '<') insideTag = true;
            if (!insideTag && char.IsLetterOrDigit(ch))
            {
                if (letters % Mathf.Max(1, lettersPerBlip) == 0) PlayBlip();
                letters++;
            }
            if (ch == '>') insideTag = false;
            yield return new WaitForSecondsRealtime(typingTime);
        }
        typingRoutine = null;
    }

    private void PlayBlip()
    {
        if (voiceBlip == null || voiceVolume <= 0f) return;
        // A dedicated source keeps the NPC's footsteps and ambient sounds independent.
        if (blipSource == null)
        {
            blipSource = gameObject.AddComponent<AudioSource>();
            blipSource.playOnAwake = false;
            blipSource.spatialBlend = 0f;
            blipSource.clip = voiceBlip;
        }
        blipSource.volume = voiceVolume;
        blipSource.pitch = 0.92f + (float)voiceRandom.NextDouble() * 0.16f;
        blipSource.Play();
    }

    private void StopBlip()
    {
        if (blipSource != null) blipSource.Stop();
    }

    private void OnTriggerEnter2D(Collider2D collision)
    {
        if (!collision.CompareTag("Player")) return;
        isPlayerInRange = true;
        UpdateAvailability();
    }

    private void OnTriggerExit2D(Collider2D collision)
    {
        if (!collision.CompareTag("Player")) return;
        isPlayerInRange = false;
        UpdateAvailability();
    }

    private void OnDisable()
    {
        StopBlip();
        if (didDialogueStart)
        {
            IsDialogueActive = false;
            if (Dialoguepanel != null) Dialoguepanel.SetActive(false);
            Time.timeScale = PauseMenuManager.IsPaused ? 0f : previousTimeScale;
        }
        didDialogueStart = false;
        if (typingRoutine != null) StopCoroutine(typingRoutine);
        typingRoutine = null;
        if (DialogueMark != null) DialogueMark.SetActive(false);
    }

    private void OnDestroy()
    {
        if (manager != null) manager.OnProgressChanged -= UpdateAvailability;
    }
}