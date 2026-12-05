using TMPro;
using UnityEngine;
using UnityEngine.UI;


/// <summary>
/// A step-by-step tutorial for WASD, I, J and E, displayed above the player
/// on the existing Canvas. The tutorial leaves Time.timeScale unchanged.
/// The panel uses the original fact panel's colors.
/// </summary>
public class ControlsTutorial2D : MonoBehaviour
{
    public static bool IsRunning { get; private set; }
    private static int completionFrame = -1;
    public static bool BlocksInteractions => IsRunning || Time.frameCount <= completionFrame;

    [Header("References")]
    [UnityEngine.Serialization.FormerlySerializedAs("jugador")]
    [SerializeField] private Transform player;
    [UnityEngine.Serialization.FormerlySerializedAs("canvasExistente")]
    [SerializeField] private Canvas existingCanvas;
    [UnityEngine.Serialization.FormerlySerializedAs("camaraJuego")]
    [SerializeField] private Camera gameCamera;

    [Header("Panel Position")]
    [UnityEngine.Serialization.FormerlySerializedAs("desplazamientoMundo")]
    [SerializeField] private Vector3 worldOffset = new Vector3(0f, 1.65f, 0f);
    [UnityEngine.Serialization.FormerlySerializedAs("tamanoPanel")]
    [SerializeField] private Vector2 panelSize = new Vector2(440f, 145f);
    [UnityEngine.Serialization.FormerlySerializedAs("margenPantalla")]
    [SerializeField] private float screenMargin = 14f;

    [Header("Startup and Replay")]
    [UnityEngine.Serialization.FormerlySerializedAs("mostrarAlIniciar")]
    [SerializeField] private bool showOnStart = true;
    [Tooltip("When enabled, the tutorial is skipped in future playthroughs on this device.")]
    [UnityEngine.Serialization.FormerlySerializedAs("soloPrimeraVez")]
    [SerializeField] private bool firstTimeOnly = false;

    [Header("Optional Audio")]
    [SerializeField] private AudioSource audioSource;
    [UnityEngine.Serialization.FormerlySerializedAs("sonidoPaso")]
    [SerializeField] private AudioClip stepSound;
    [UnityEngine.Serialization.FormerlySerializedAs("sonidoFinal")]
    [SerializeField] private AudioClip completionSound;

    private const string PlayerPrefsKey = "Florero_Tutorial_Controles_Completado";
    // Keep the key and instruction arrays in matching order. Each keypress advances the
    // instruction at the same index.
    private static readonly KeyCode[] Keys =
    {
        KeyCode.D, KeyCode.A, KeyCode.W, KeyCode.S,
        KeyCode.I, KeyCode.J, KeyCode.E
    };
    private static readonly string[] Instructions =
    {
        "Press <b>D</b> to move right.",
        "Press <b>A</b> to move left.",
        "Press <b>W</b> to move up.",
        "Press <b>S</b> to move down.",
        "Press <b>I</b> to open your inventory.",
        "Press <b>J</b> to read the “Did you know...?” entries.",
        "Press <b>E</b> to talk to people and make deliveries."
    };

[UnityEngine.Serialization.FormerlySerializedAs("panelMenuPausa")]
[SerializeField] private GameObject pauseMenuPanel;
// Suspend tutorial input and hide its prompt while the pause menu is visible.
private bool IsPauseMenuOpen =>
    pauseMenuPanel != null && pauseMenuPanel.activeInHierarchy;
    private int currentStep;
    private RectTransform panel;
    private TMP_Text title;
    private TMP_Text instructionText;
    private TMP_Text progressText;

    private void Awake()
    {
        completionFrame = -1;
        IsRunning = showOnStart && (!firstTimeOnly || PlayerPrefs.GetInt(PlayerPrefsKey, 0) == 0);
    }

    private void Start()
    {
        if (!IsRunning) return;
        if (player == null)
        {
            GameObject playerObject = GameObject.FindGameObjectWithTag("Player");
            if (playerObject != null) player = playerObject.transform;
        }
        if (existingCanvas == null) existingCanvas = FindObjectOfType<Canvas>();
        if (gameCamera == null) gameCamera = Camera.main;
        if (player == null || existingCanvas == null || gameCamera == null)
        {
            Debug.LogError("ControlsTutorial2D: assign the player, Canvas and main camera.", this);
            IsRunning = false;
            enabled = false;
            return;
        }
        CreateInterface();
        ShowStep();
    }

    private void Update()
    {
        if (!IsRunning || IsPauseMenuOpen) return;
        if (Input.GetKeyDown(Keys[currentStep]))
        {
            currentStep++;
            if (currentStep >= Keys.Length)
            {
                if (audioSource != null && completionSound != null) audioSource.PlayOneShot(completionSound);
                FinishTutorial();
            }
            else
            {
                if (audioSource != null && stepSound != null) audioSource.PlayOneShot(stepSound);
                ShowStep();
            }
        }
    }

    // Follow the player's projected position in Canvas coordinates and hide the prompt when the
    // player is behind the camera.
    private void LateUpdate()
    {
        if (!IsRunning || panel == null || player == null) return;
        if (IsPauseMenuOpen)
{
    panel.gameObject.SetActive(false);
    return;
}
        RectTransform container = panel.parent as RectTransform;
        if (container == null) return;
        Vector3 screenPoint = gameCamera.WorldToScreenPoint(player.position + worldOffset);
        if (screenPoint.z <= 0f) { panel.gameObject.SetActive(false); return; }
        if (!panel.gameObject.activeSelf) panel.gameObject.SetActive(true);

        Camera uiCamera = existingCanvas.renderMode == RenderMode.ScreenSpaceOverlay
            ? null : existingCanvas.worldCamera;
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
            container, screenPoint, uiCamera, out Vector2 position))
        {
            float halfWidth = container.rect.width * 0.5f;
            float halfHeight = container.rect.height * 0.5f;
            float marginX = panelSize.x * 0.5f + screenMargin;
            float marginY = panelSize.y * 0.5f + screenMargin;
            position.x = Mathf.Clamp(position.x, -Mathf.Max(0f, halfWidth - marginX),
                Mathf.Max(0f, halfWidth - marginX));
            position.y = Mathf.Clamp(position.y, -Mathf.Max(0f, halfHeight - marginY),
                Mathf.Max(0f, halfHeight - marginY));
            panel.anchoredPosition = position;
        }
    }

    private void ShowStep()
    {
        title.text = "MESSENGER CONTROLS";
        instructionText.text = Instructions[currentStep];
        progressText.text = "Control " + (currentStep + 1) + " of " + Keys.Length;
    }

    private void CreateInterface()
    {
        var baseUI = new GameObject("ControlsTutorialPanel", typeof(RectTransform),
            typeof(CanvasRenderer), typeof(Image), typeof(Outline));
        baseUI.transform.SetParent(existingCanvas.transform, false);
        panel = baseUI.GetComponent<RectTransform>();
        panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(0.5f, 0.5f);
        panel.sizeDelta = panelSize;
        panel.SetAsLastSibling();

        Image background = baseUI.GetComponent<Image>();
        background.color = new Color(0.9882353f, 0.9529412f, 0.8235294f, 0.97f); // FactPanel
        background.raycastTarget = false;
        Outline outline = baseUI.GetComponent<Outline>();
        outline.effectColor = new Color(0.41960785f, 0.26666668f, 0.13725491f, 0.85f);
        outline.effectDistance = new Vector2(3f, -3f);

        title = CreateText("Title", 17, new Color(0.36f, 0.21f, 0.11f),
            new Vector2(0.5f, 1f), new Vector2(0f, -18f), new Vector2(panelSize.x - 30f, 30f));
        title.fontStyle = FontStyles.Bold;
        instructionText = CreateText("Instruction", 21, new Color(0.20f, 0.15f, 0.12f),
            new Vector2(0.5f, 0.5f), new Vector2(0f, -2f), new Vector2(panelSize.x - 26f, 75f));
        progressText = CreateText("Progress", 14, new Color(0.42f, 0.31f, 0.23f),
            new Vector2(0.5f, 0f), new Vector2(0f, 15f), new Vector2(panelSize.x - 30f, 22f));
    }

    private TMP_Text CreateText(string objectName, int size, Color color,
        Vector2 anchor, Vector2 position, Vector2 dimensions)
    {
        GameObject textObject = new GameObject(objectName, typeof(RectTransform), typeof(TextMeshProUGUI));
        textObject.transform.SetParent(panel, false);
        RectTransform rt = textObject.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = position;
        rt.sizeDelta = dimensions;
        TMP_Text tmp = textObject.GetComponent<TMP_Text>();
        tmp.fontSize = size;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = color;
        tmp.textWrappingMode = TextWrappingModes.Normal;
        tmp.raycastTarget = false;
        return tmp;
    }

    public void SkipTutorial() => FinishTutorial();

    // Block other interactions through the completion frame so the final E press cannot also
    // open a conversation.
    private void FinishTutorial()
    {
        if (!IsRunning) return;
        completionFrame = Time.frameCount; // Prevent E from starting a conversation on the same frame.
        IsRunning = false;
        if (panel != null) panel.gameObject.SetActive(false);
        if (firstTimeOnly)
        {
            PlayerPrefs.SetInt(PlayerPrefsKey, 1);
            PlayerPrefs.Save();
        }
    }

    [ContextMenu("Reset Saved Tutorial Progress (PlayerPrefs)")]
    private void ClearTutorialCompletion()
    {
        PlayerPrefs.DeleteKey(PlayerPrefsKey);
        PlayerPrefs.Save();
    }

    private void OnDestroy()
    {
        if (IsRunning) IsRunning = false;
    }

    // Existing UnityEvents store these callback names in scenes and prefabs.
    public void SaltarTutorial() => SkipTutorial();
}
