using TMPro;
using UnityEngine;

/// <summary>Links an NPC or object to the current objective. NPCs using Dialogue_NPC
/// call ExecuteInteraction() after dialogue ends. Standalone objects can use E.</summary>
public class QuestTarget : MonoBehaviour
{
    [Tooltip("Must match the quest objective's targetId.")]
    public string targetId;
    [Tooltip("World-space TextMeshPro component on a child of the NPC. Use the world-space component rather than TextMeshProUGUI on the main Canvas.")]
    public TMP_Text indicator;
    [Tooltip("Disable for NPCs with Dialogue_NPC. Enable only for objects without dialogue.")]
    public bool handleInputAutomatically = false;
    public KeyCode interactKey = KeyCode.E;
    public bool hideAfterSuccessfulInteraction = false;

    private bool nearby;
    private StoryQuestManager manager;

    // Use the same targetId here and in the quest step. Progress events update the indicator as
    // the available steps change.
    private void Start()
    {
        manager = StoryQuestManager.Instance;
        if (manager != null) manager.OnProgressChanged += UpdateIndicator;
        UpdateIndicator();
    }
    private void OnDestroy()
    {
        if (manager != null) manager.OnProgressChanged -= UpdateIndicator;
    }
    // Disable automatic input when dialogue should submit the interaction on completion instead
    // of on the initial keypress.
    private void Update()
    {
        if (ControlsTutorial2D.BlocksInteractions) return;
        if (handleInputAutomatically && nearby && Input.GetKeyDown(interactKey))
            ExecuteInteraction();
    }
    // The return value reports whether the manager accepted the interaction. Optional hiding
    // occurs only after success.
    public bool ExecuteInteraction()
    {
        if (manager == null) manager = StoryQuestManager.Instance;
        if (manager == null || string.IsNullOrWhiteSpace(targetId)) return false;
        bool succeeded = manager.Interact(targetId);
        if (succeeded && hideAfterSuccessfulInteraction) gameObject.SetActive(false);
        return succeeded;
    }
    public void UpdateIndicator()
    {
        if (indicator == null) return;
        if (manager == null) manager = StoryQuestManager.Instance;
        string symbol = manager == null ? "" : manager.IndicatorFor(targetId);
        indicator.text = symbol;
        indicator.gameObject.SetActive(!string.IsNullOrEmpty(symbol));
    }
    private void OnTriggerEnter2D(Collider2D other) { if (other.CompareTag("Player")) nearby = true; }
    private void OnTriggerExit2D(Collider2D other) { if (other.CompareTag("Player")) nearby = false; }
    private void OnTriggerEnter(Collider other) { if (other.CompareTag("Player")) nearby = true; }
    private void OnTriggerExit(Collider other) { if (other.CompareTag("Player")) nearby = false; }
}
