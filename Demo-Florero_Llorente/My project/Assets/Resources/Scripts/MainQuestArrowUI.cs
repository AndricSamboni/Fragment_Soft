using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// A Canvas arrow follows the player and points toward the next
/// main quest target. It updates as the quest advances.
/// The arrow points in a straight line without calculating a route.
/// </summary>
public class MainQuestArrowUI : MonoBehaviour
{
    [Header("References")]
    [UnityEngine.Serialization.FormerlySerializedAs("jugador")]
    [SerializeField] private Transform player;
    [UnityEngine.Serialization.FormerlySerializedAs("canvasExistente")]
    [SerializeField] private Canvas existingCanvas;
    [UnityEngine.Serialization.FormerlySerializedAs("camaraJuego")]
    [SerializeField] private Camera gameCamera;
    [SerializeField] private StoryQuestManager questManager;
    [SerializeField] private HUDController hud;

    [Header("Appearance")]
    [UnityEngine.Serialization.FormerlySerializedAs("desplazamientoMundo")]
    [SerializeField] private Vector3 worldOffset = new Vector3(0f, 1.10f, 0f);
    [UnityEngine.Serialization.FormerlySerializedAs("tamanoFlecha")]
    [SerializeField] private float arrowSize = 36f;
    [UnityEngine.Serialization.FormerlySerializedAs("ocultarSiCerca")]
    [SerializeField] private float hideWithinDistance = 1.6f;
    [UnityEngine.Serialization.FormerlySerializedAs("colorFlecha")]
    [SerializeField] private Color arrowColor = new Color(0.85f, 0.54f, 0.14f, 1f);

    private RectTransform arrow;
    private Image arrowImage;
    private Sprite generatedSprite;
    private Texture2D generatedTexture;
    private Transform currentTarget;
    private string currentTargetId;
    private float nextRetryTime;

    private void Start()
    {
        if (player == null)
        {
            GameObject playerObject = GameObject.FindGameObjectWithTag("Player");
            if (playerObject != null) player = playerObject.transform;
        }
        if (existingCanvas == null) existingCanvas = FindObjectOfType<Canvas>();
        if (gameCamera == null) gameCamera = Camera.main;
        if (questManager == null) questManager = StoryQuestManager.Instance;
        if (hud == null) hud = FindObjectOfType<HUDController>();
        if (player == null || existingCanvas == null || gameCamera == null || questManager == null)
        {
            Debug.LogWarning("MainQuestArrowUI: missing player, Canvas, camera or StoryQuestManager.", this);
            enabled = false;
            return;
        }
        CreateArrow();
        questManager.OnProgressChanged += FindTarget;
        FindTarget();
    }

    // Resolve the main step's target ID to an active scene object. Quest progress can change
    // which object the arrow tracks.
    private void FindTarget()
    {
        currentTarget = null;
        currentTargetId = null;
        if (questManager == null || !questManager.TryGetCurrentMainTarget(
            out string targetId, out string description))
            return;
        currentTargetId = targetId;
        QuestTarget[] availableTargets = FindObjectsOfType<QuestTarget>(true);
        foreach (QuestTarget candidate in availableTargets)
        {
            if (candidate != null && candidate.gameObject.activeInHierarchy &&
                candidate.targetId == targetId)
            {
                currentTarget = candidate.transform;
                break;
            }
        }
    }

    // Hide the arrow while a fact or tutorial is on screen and when the player is already close
    // to the target.
    private void LateUpdate()
    {
        if (arrow == null) return;
        if (ControlsTutorial2D.IsRunning || (hud != null && hud.IsFactOpen))
        {
            arrow.gameObject.SetActive(false);
            return;
        }
        if (currentTarget == null || !currentTarget.gameObject.activeInHierarchy)
        {
            if (Time.unscaledTime >= nextRetryTime)
            {
                nextRetryTime = Time.unscaledTime + 1f;
                FindTarget();
            }
        }
        if (currentTarget == null)
        {
            arrow.gameObject.SetActive(false);
            return;
        }
        if (Vector2.Distance(player.position, currentTarget.position) <= hideWithinDistance)
        {
            arrow.gameObject.SetActive(false);
            return;
        }

        // Project both positions through the gameplay camera so the arrow points in the
        // direction the player sees.
        Vector3 playerScreenPoint = gameCamera.WorldToScreenPoint(player.position + worldOffset);
        Vector3 targetScreenPoint = gameCamera.WorldToScreenPoint(currentTarget.position);
        if (playerScreenPoint.z <= 0f || targetScreenPoint.z <= 0f)
        {
            arrow.gameObject.SetActive(false);
            return;
        }
        Vector2 screenDirection = (Vector2)(targetScreenPoint - playerScreenPoint);
        if (screenDirection.sqrMagnitude < 0.01f)
        {
            arrow.gameObject.SetActive(false);
            return;
        }

        RectTransform container = arrow.parent as RectTransform;
        Camera uiCamera = existingCanvas.renderMode == RenderMode.ScreenSpaceOverlay
            ? null : existingCanvas.worldCamera;
        if (container != null && RectTransformUtility.ScreenPointToLocalPointInRectangle(
            container, playerScreenPoint, uiCamera, out Vector2 position))
        {
            float x = Mathf.Max(0f, container.rect.width * 0.5f - arrowSize);
            float y = Mathf.Max(0f, container.rect.height * 0.5f - arrowSize);
            position.x = Mathf.Clamp(position.x, -x, x);
            position.y = Mathf.Clamp(position.y, -y, y);
            arrow.anchoredPosition = position;
        }
        float angle = Mathf.Atan2(screenDirection.y, screenDirection.x) * Mathf.Rad2Deg - 90f;
        arrow.localRotation = Quaternion.Euler(0f, 0f, angle);
        if (!arrow.gameObject.activeSelf) arrow.gameObject.SetActive(true);
    }

    // Build the indicator under the existing Canvas so the scene does not need a preplaced
    // arrow.
    private void CreateArrow()
    {
        GameObject obj = new GameObject("MainQuestArrow", typeof(RectTransform),
            typeof(CanvasRenderer), typeof(Image), typeof(Outline));
        obj.transform.SetParent(existingCanvas.transform, false);
        arrow = obj.GetComponent<RectTransform>();
        arrow.anchorMin = arrow.anchorMax = arrow.pivot = new Vector2(0.5f, 0.5f);
        arrow.sizeDelta = new Vector2(arrowSize, arrowSize);
        arrow.SetAsLastSibling();
        arrowImage = obj.GetComponent<Image>();
        arrowImage.raycastTarget = false;
        arrowImage.color = arrowColor;
        arrowImage.sprite = CreateTriangleSprite();
        Outline outline = obj.GetComponent<Outline>();
        outline.effectColor = new Color(0.25f, 0.16f, 0.08f, 0.9f);
        outline.effectDistance = new Vector2(2f, -2f);
        arrow.gameObject.SetActive(false);
    }

    // Generate an upward-pointing triangle without importing a PNG.
    private Sprite CreateTriangleSprite()
    {
        const int sideLength = 48;
        generatedTexture = new Texture2D(sideLength, sideLength, TextureFormat.RGBA32, false);
        generatedTexture.filterMode = FilterMode.Bilinear;
        Color32[] pixels = new Color32[sideLength * sideLength];
        for (int y = 0; y < sideLength; y++)
        {
            float t = (sideLength - 1f - y) / (sideLength - 1f); // 0 = top vertex
            float halfWidth = 2f + t * 19f;
            for (int x = 0; x < sideLength; x++)
                pixels[y * sideLength + x] = Mathf.Abs(x - 23.5f) <= halfWidth
                    ? new Color32(255, 255, 255, 255)
                    : new Color32(255, 255, 255, 0);
        }
        generatedTexture.SetPixels32(pixels);
        generatedTexture.Apply();
        generatedSprite = Sprite.Create(generatedTexture, new Rect(0, 0, sideLength, sideLength), new Vector2(0.5f, 0.5f));
        return generatedSprite;
    }

    private void OnDestroy()
    {
        if (questManager != null) questManager.OnProgressChanged -= FindTarget;
        if (generatedSprite != null) Destroy(generatedSprite);
        if (generatedTexture != null) Destroy(generatedTexture);
    }
}
