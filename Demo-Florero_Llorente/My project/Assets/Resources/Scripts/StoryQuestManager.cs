using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// Extends HUDController. Disable the original MissionManager when using this component.
public class StoryQuestManager : MonoBehaviour
{
    public static StoryQuestManager Instance { get; private set; }

    [Serializable] public class Step
    {
        public string targetId;                  // ID of the NPC or object
        public string objective;                 // Visible objective text
        public string requiredItem;              // If supplied, the item must be in the inventory.
        public string giveItem;                  // Granted after the interaction
        public bool consumeRequiredItem = true;
    }

    [Serializable] public class Quest
    {
        public string id;
        public string title;
        public bool mainQuest = true;
        public string unlockAfterQuestId;       // Leave empty to make the quest available from the start.
        public List<Step> steps = new List<Step>();
        [TextArea(2, 5)] public string learning;
        public string factId;
        [Tooltip("When unchecked, the fact is saved in the journal (J) without interrupting the scene.")]
        public bool showFactAutomatically = false;
        public string factTitle;
        [TextArea(2, 6)] public string factBody;
    }

    [Header("References")]
    [SerializeField] private HUDController hud;
    [SerializeField] private HistoricalJournal journal;
    [Header("Ending Cutscene")]
    [SerializeField] private VaseCutsceneController cutsceneController;
    [SerializeField] private string finalMainQuestId = "M05";
    private bool endingPending;

    [Header("Quests")]
    [SerializeField] private List<Quest> quests = new List<Quest>();
    [Header("Startup")]
    [SerializeField] private bool createExamplesIfEmpty = true;
    [SerializeField] private string firstMainQuestId = "M01";

    private readonly Dictionary<string, int> progress = new Dictionary<string, int>();
    private readonly HashSet<string> active = new HashSet<string>();
    private readonly HashSet<string> completed = new HashSet<string>();
    private readonly HashSet<string> items = new HashSet<string>();
    public event Action OnProgressChanged;

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        if (createExamplesIfEmpty && quests.Count == 0) BuildExampleQuests();
    }

    private void Start()
    {
        if (hud == null) hud = FindObjectOfType<HUDController>();
        if (journal == null) journal = FindObjectOfType<HistoricalJournal>();
        StartQuest(firstMainQuestId);
    }

    // Allow dialogue only with NPCs that have a current objective.
    // Include the first step of an unlocked side quest that has yet to start.
    // Dialogue selection checks active steps first, then the opening step of an eligible side
    // quest.
    public bool TryGetRelevantStep(string targetId, out string questId, out int stepIndex)
    {
        questId = null;
        stepIndex = -1;
        if (string.IsNullOrWhiteSpace(targetId)) return false;
        // Use the same priority as Interact, with main quests first.
        foreach (Quest q in quests.OrderByDescending(q => q.mainQuest))
        {
            if (!active.Contains(q.id)) continue;
            if (!progress.TryGetValue(q.id, out int p) || p >= q.steps.Count) continue;
            if (q.steps[p].targetId != targetId) continue;
            questId = q.id;
            stepIndex = p;
            return true;
        }
        foreach (Quest q in quests)
        {
            if (q.mainQuest || active.Contains(q.id) || completed.Contains(q.id) || q.steps.Count == 0) continue;
            if (!string.IsNullOrEmpty(q.unlockAfterQuestId) && !completed.Contains(q.unlockAfterQuestId)) continue;
            if (q.steps[0].targetId != targetId) continue;
            questId = q.id;
            stepIndex = 0;
            return true;
        }
        return false;
    }

    public bool CanInteractTarget(string targetId)
    {
        return TryGetRelevantStep(targetId, out _, out _);
    }

    /// <summary>Gets the pending main quest objective for the navigation arrow.</summary>
    // The guidance arrow uses the current main step's target ID to find the corresponding object
    // in the scene.
    public bool TryGetCurrentMainTarget(out string targetId, out string objective)
    {
        targetId = null;
        objective = null;
        foreach (Quest q in quests)
        {
            if (!q.mainQuest || !active.Contains(q.id)) continue;
            if (!progress.TryGetValue(q.id, out int p) || p < 0 || p >= q.steps.Count) continue;
            Step step = q.steps[p];
            targetId = step.targetId;
            objective = step.objective;
            return !string.IsNullOrWhiteSpace(targetId);
        }
        return false;
    }

    public bool IsActive(string id) => active.Contains(id);
    public bool IsCompleted(string id) => completed.Contains(id);
    public bool HasItem(string id) => items.Contains(id);
    public List<string> GetInventoryItems()
    {
        var result = new List<string>(items);
        result.Sort(StringComparer.CurrentCulture);
        return result;
    }

    // Use unlockAfterQuestId to gate a quest on completion of an earlier quest.
    public bool StartQuest(string id)
    {
        Quest q = quests.Find(x => x.id == id);
        if (q == null || active.Contains(id) || completed.Contains(id)) return false;
        if (!string.IsNullOrEmpty(q.unlockAfterQuestId) && !completed.Contains(q.unlockAfterQuestId)) return false;
        active.Add(id);
        progress[id] = 0;
        Refresh();
        return true;
    }

    
    // A target interaction can start a side quest and advance its opening step on the same call.
    public bool Interact(string targetId)
    {
        // Talking to the first NPC can start an optional side quest.
        foreach (Quest q in quests)
        {
            if (q.mainQuest || active.Contains(q.id) || completed.Contains(q.id) || q.steps.Count == 0) continue;
            if (q.steps[0].targetId == targetId) StartQuest(q.id);
        }

        // Process the main story before side quests.
        foreach (Quest q in quests.OrderByDescending(q => q.mainQuest))
        {
            if (!active.Contains(q.id)) continue;
            int p = progress[q.id];
            if (p >= q.steps.Count) continue;
            Step s = q.steps[p];
            if (s.targetId != targetId) continue;
            if (!string.IsNullOrEmpty(s.requiredItem) && !items.Contains(s.requiredItem))
            {
                Debug.Log("Missing item: " + GetItemLabel(s.requiredItem));
                return false;
            }
            if (!string.IsNullOrEmpty(s.requiredItem) && s.consumeRequiredItem)
            {
                items.Remove(s.requiredItem);
                if (hud != null) hud.RemoveItem(s.requiredItem);
            }
            if (!string.IsNullOrEmpty(s.giveItem) && items.Add(s.giveItem))
                if (hud != null) hud.AddItem(s.giveItem);
            progress[q.id] = p + 1;
            if (progress[q.id] >= q.steps.Count) Finish(q);
            else Refresh();
            return true;
        }
        return false;
    }

    // An active target displays a question mark on its final step and an exclamation mark on
    // earlier steps.
    public string IndicatorFor(string targetId)
    {
        foreach (Quest q in quests.OrderByDescending(q => q.mainQuest))
        {
            if (!active.Contains(q.id)) continue;
            if (progress[q.id] < q.steps.Count && q.steps[progress[q.id]].targetId == targetId)
                return progress[q.id] == q.steps.Count - 1 ? "?" : "!";
        }
        foreach (Quest q in quests)
        {
            if (q.mainQuest || active.Contains(q.id) || completed.Contains(q.id) || q.steps.Count == 0) continue;
            if (!string.IsNullOrEmpty(q.unlockAfterQuestId) && !completed.Contains(q.unlockAfterQuestId)) continue;
            if (q.steps[0].targetId == targetId) return "!";
        }
        return "";
    }

    // Completion records journal entries and can start the next main quest linked to this quest
    // ID.
    private void Finish(Quest q)
    {
        active.Remove(q.id);
        completed.Add(q.id);
        if (journal != null)
        {
            if (!string.IsNullOrWhiteSpace(q.learning))
                journal.Unlock(q.id + "_aprendizaje", "Lesson: " + q.title, q.learning, false);
            if (!string.IsNullOrWhiteSpace(q.factBody))
                journal.Unlock(string.IsNullOrEmpty(q.factId) ? q.id : q.factId,
                    string.IsNullOrEmpty(q.factTitle) ? "Did you know...?" : q.factTitle,
                    q.factBody, q.showFactAutomatically);
        }
        else if (hud != null && q.showFactAutomatically && !string.IsNullOrWhiteSpace(q.factBody))
            hud.ShowFact(q.factTitle, q.factBody);

        // Unlock the next main quest that depends on this one.
        Quest next = quests.Find(x => x.mainQuest && x.unlockAfterQuestId == q.id && !completed.Contains(x.id));
        if (next != null) StartQuest(next.id);
         if (q.mainQuest && q.id == finalMainQuestId)
            endingPending = true;
        Refresh();
    }

private void LateUpdate()
    {
        // Wait for the HUD to dismiss the final fact, regardless of how the player closes it.
        if (!endingPending || (hud != null && hud.IsFactOpen)) return;

        // Consume the request before playback so subsequent frames cannot restart the ending.
        endingPending = false;
        if (cutsceneController == null)
        {
            Debug.LogWarning("Assign the ending cutscene controller in StoryQuestManager.", this);
            return;
        }
        cutsceneController.PlayEnding();
    }
    
    // Publish progress after updating objective text so subscribed indicators and inventory
    // views can refresh.
    public void Refresh()
    {
        if (hud != null)
        {
            List<string> lines = new List<string>();
            foreach (Quest q in quests)
            {
                if (!active.Contains(q.id)) continue;
                int p = progress[q.id];
                if (p < q.steps.Count)
                    lines.Add((q.mainQuest ? "[Main] " : "[Side] ") + q.title + "\n• " + q.steps[p].objective);
            }
            hud.SetMission(lines.Count > 0 ? string.Join("\n\n", lines) : "Journey complete");
        }
        OnProgressChanged?.Invoke();
    }

    // Item names double as inventory keys in existing scenes. Translate only their labels.
    public static string GetItemLabel(string item)
    {
        switch (item)
        {
            case "Carta del comerciante": return "Merchant's letter";
            case "Paquete de documentos": return "Document package";
            case "Carta para la plaza": return "Letter for the square";
            case "Nota del Cabildo": return "Council note";
            case "Paquete final": return "Final package";
            case "Paquete perdido": return "Lost package";
            case "Carta antigua": return "Old letter";
            default: return item;
        }
    }

    private static Step S(string target, string text, string required = "", string give = "")
        => new Step { targetId = target, objective = text, requiredItem = required, giveItem = give };

    private void BuildExampleQuests()
    {
        quests = new List<Quest>
        {
            new Quest { id="M01", title="A People in Discontent", steps=new List<Step>{
                S("comerciante_inicio", "Talk to the merchant and collect the letter", "", "Carta del comerciante"),
                S("comerciante_mercado", "Deliver the letter to the merchant at the market", "Carta del comerciante"),
                S("ciudadano_mercado", "Listen to what the citizen has to say about the Creoles") },
                learning="The Creoles sought greater political representation in the colonial government." },
            new Quest { id="M02", title="The Famous Vase", unlockAfterQuestId="M01", steps=new List<Step>{
                S("comerciante_inicio", "Collect the package for the shop", "", "Paquete de documentos"),
                S("comerciante_tienda", "Deliver the documents near Llorente's shop", "Paquete de documentos"),
                S("testigo_florero", "Ask why the vase was requested") },
                learning="Villavicencio's reception provided a pretext for the political incident.",
                factId="villavicencio", factTitle="Did you know...? Antonio Villavicencio",
                factBody="Antonio Villavicencio's reception gave the organizers a reason to ask José González Llorente for a decoration." },
            new Quest { id="M03", title="Conflict Breaks Out", unlockAfterQuestId="M02", steps=new List<Step>{
                S("comerciante_inicio", "Collect the letter for the square", "", "Carta para la plaza"),
                S("testigo_discusion", "Witness the argument and speak to a bystander"),
                S("habitante_plaza", "Follow the residents and ask what is happening in the square", "Carta para la plaza") },
                learning="The argument helped spark the popular protest of July 20, 1810." },
            new Quest { id="M04", title="The People Demand Answers", unlockAfterQuestId="M03", steps=new List<Step>{
                S("ciudadano_cabildo", "Collect the note for the town council", "", "Nota del Cabildo"),
                S("funcionario_cabildo", "Deliver the note to the official", "Nota del Cabildo"),
                S("habitante_plaza", "Listen to the residents' demands") },
                learning="The mobilization helped bring about a governing council." },
            new Quest { id="M05", title="A Change That Made History", unlockAfterQuestId="M04", steps=new List<Step>{
                S("comerciante_inicio", "Collect the final package", "", "Paquete final"),
                S("funcionario_cabildo", "Deliver the package to the town council", "Paquete final"),
                S("acta_1810", "Examine the record of July 20") },
                learning="The governing council was a decisive step, although full independence was still to come.",
                factId="boyaca", factTitle="Did you know...? Independence",
                factBody="The struggle for independence continued for years. The Battle of Boyacá on August 7, 1819, was decisive for New Granada." },
            new Quest { id="S01", title="News from Afar", mainQuest=false,
                steps=new List<Step>{S("cura_callejon", "Talk to the priest about the situation in Spain"),
                S("documento_1808", "Find the old document in the alley")},
                learning="The crisis of the Spanish monarchy in 1808 affected its territories in the Americas.",
                factId="espana_1808", factTitle="Did you know...? The Crisis of 1808",
                factBody="In 1808, Napoleon's intervention triggered a crisis of authority in the Spanish monarchy." },
            new Quest { id="S02", title="Voices of the City", mainQuest=false,
                steps=new List<Step>{S("mujer_mercado", "Help the vendor find her package"),
                S("paquete_perdido", "Find the lost package", "", "Paquete perdido"),
                S("mujer_mercado", "Return the package to its owner", "Paquete perdido")},
                learning="Different groups in colonial society experienced political problems in different ways." },
            new Quest { id="S03", title="The Secret of the Alley", mainQuest=false,
                steps=new List<Step>{S("anciano_callejon", "Talk to the old man"),
                S("baul_documentos", "Search the chest", "", "Carta antigua"),
                S("anciano_callejon", "Deliver the letter to the old man", "Carta antigua")},
                learning="Documents and eyewitness accounts help us piece together events from the past." }
        };
    }
}
