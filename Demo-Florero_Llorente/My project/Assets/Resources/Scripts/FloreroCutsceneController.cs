using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>
/// Controls independent narrative cutscene sequences (Introduction and Ending)
/// without relying on Unity Timeline. Handles fade-from-black and fade-to-black
/// transitions at sequence boundaries and between slides, typewriter dialogue rendering,
/// voice-over synchronization, subtitle completion and sequence skipping, and
/// Inspector checkboxes for quick testing.
/// </summary>
[DefaultExecutionOrder(-100)]
public class FloreroCutsceneController : MonoBehaviour
{
    /// <summary>
    /// Represents a single narrative shot/slide within a cutscene sequence.
    /// </summary>
    [Serializable]
    public struct CutsceneSlide
    {
        [Tooltip("Shot identifier for reference (e.g., I01-I04 or F01-F04).")]
        public string shotLabel;

        [Tooltip("16:9 background artwork or HUD-free map capture for this shot.")]
        public Sprite slideImage;

        [Tooltip("Subtitle text displayed after the image fades in.")]
        [TextArea(2, 5)]
        public string dialogueText;

        [Tooltip("Voice-over audio clip synchronized with this slide.")]
        public AudioClip voiceClip;
    }

    /// <summary>
    /// Represents an independent cutscene block (e.g., Introduction or Ending).
    /// </summary>
    [Serializable]
    public struct CutsceneSequence
    {
        [Tooltip("Descriptive name of the sequence (e.g., Introduction or Ending).")]
        public string sequenceName;

        [Tooltip("If enabled, keeps the black background visible after the sequence ends (recommended for Ending).")]
        public bool keepBlackScreenOnEnd;

        [Tooltip("Ordered list of slides belonging to this sequence.")]
        public List<CutsceneSlide> slides;

        [Tooltip("Callback event invoked once the sequence finishes and fades out.")]
        public UnityEvent onSequenceCompleted;
    }

    [Header("UI and Audio References")]
    [SerializeField] private GameObject blackScreen;
    [SerializeField] private CanvasGroup blackScreenCanvasGroup;
    [SerializeField] private GameObject dialoguePanel;
    [SerializeField] private Image artworkImage;
    [SerializeField] private CanvasGroup artworkCanvasGroup;
    [SerializeField] private TMP_Text dialogueTextUI;
    [SerializeField] private GameObject continueArrow;
    [SerializeField] private AudioSource voiceAudioSource;

    [Header("Gameplay During Cutscenes")]
    [Tooltip("Canvas groups containing the HUD and runtime tutorial. Keep cutscene visuals outside these groups.")]
    [SerializeField] private CanvasGroup[] gameplayUI = new CanvasGroup[0];
    [Tooltip("Tutorial and gameplay input scripts to suspend, including scripts that read input while time is paused.")]
    [SerializeField] private MonoBehaviour[] gameplayControls = new MonoBehaviour[0];
    // A HUD panel may already be transparent or have input disabled when the cutscene starts.
    private struct GroupState
    {
        public CanvasGroup group;
        public float alpha;
        public bool interactable;
        public bool blocksRaycasts;
    }

    private readonly List<GroupState> savedGroups = new List<GroupState>();
    private readonly List<MonoBehaviour> suspendedControls = new List<MonoBehaviour>();
    private bool gameplaySuspended;
    private float previousTimeScale;
    private bool listenerWasPaused;
    private bool voiceIgnoredPause;

    [Header("Dialogue and Input Settings")]
    [Tooltip("Delay in seconds between each typed character.")]
    [SerializeField] private float typingSpeed = 0.03f;

    [Tooltip("Reveal the current subtitle, or advance if it is already fully visible.")]
    [SerializeField] private KeyCode advanceKey = KeyCode.Space;

    [Tooltip("Skip the entire active cutscene, including fades and narration.")]
    [SerializeField] private KeyCode skipKey = KeyCode.Escape;

    [Tooltip("If enabled, automatically starts Sequence 0 (Introduction) on Start.")]
    [SerializeField] private bool autoStartIntroOnPlay = false;

    [Header("Fade Transition Settings")]
    [Tooltip("Duration in seconds for fading the black backdrop in or out at sequence boundaries.")]
    [SerializeField] private float blackScreenFadeDuration = 0.5f;

    [Tooltip("Duration in seconds of the initial black screen before the first slide.")]
    [SerializeField] private float initialBlackHold = 0.4f;

    [Tooltip("Duration in seconds for fading a slide image in.")]
    [SerializeField] private float fadeInDuration = 0.6f;

    [Tooltip("Duration in seconds for fading a slide image out to black.")]
    [SerializeField] private float fadeOutDuration = 0.45f;

    [Tooltip("Duration in seconds of the final black screen after the last slide fades out.")]
    [SerializeField] private float finalBlackHold = 0.5f;

    [Header("Inspector Test Checkboxes (Play Mode)")]
    [Tooltip("Check during Play Mode to start Sequence 0 (Introduction) and test it.")]
    [SerializeField] private bool testPlayIntro = false;

    [Tooltip("Check during Play Mode to start Sequence 1 (Ending) and test it.")]
    [SerializeField] private bool testPlayEnding = false;

    [Header("Cutscene Sequences (0 = Introduction, 1 = Ending)")]
    [SerializeField] private List<CutsceneSequence> sequences = new List<CutsceneSequence>();

    private int activeSequenceIndex = -1;
    private int currentSlideIndex = 0;
    // Set only while a subtitle has characters left to reveal.
    private string pendingSubtitle;
    private bool canAdvance = false;
    private bool isPlaying = false;
    private Coroutine activeSequenceCoroutine;

    /// <summary>
    /// Ensures CanvasGroups exist on the black screen and artwork layers, hiding all UI on startup.
    /// </summary>
    private void Awake()
    {
        if (blackScreen != null && blackScreenCanvasGroup == null)
        {
            blackScreenCanvasGroup = blackScreen.GetComponent<CanvasGroup>();
            if (blackScreenCanvasGroup == null)
            {
                blackScreenCanvasGroup = blackScreen.AddComponent<CanvasGroup>();
            }
        }

        if (artworkImage != null && artworkCanvasGroup == null)
        {
            artworkCanvasGroup = artworkImage.GetComponent<CanvasGroup>();
            if (artworkCanvasGroup == null)
            {
                artworkCanvasGroup = artworkImage.gameObject.AddComponent<CanvasGroup>();
            }
        }

        HideAllVisuals(keepBlackLayer: false);
    }

    /// <summary>
    /// Optionally triggers the Introduction sequence when the scene starts.
    /// </summary>
    private void Start()
    {
        if (autoStartIntroOnPlay)
        {
            PlayIntro();
        }
    }

    /// <summary>
    /// Handles test playback, subtitle completion, slide advancement and full-sequence skipping.
    /// </summary>
    private void Update()
    {
        HandleInspectorTestCheckboxes();

        if (!isPlaying) return;
        if (Input.GetKeyDown(skipKey))
        {
            bool keepBlack = sequences[activeSequenceIndex].keepBlackScreenOnEnd;
            if (keepBlack && blackScreenCanvasGroup != null) blackScreenCanvasGroup.alpha = 1f;
            CompleteSequence(keepBlack);
            return;
        }

        if (!Input.GetKeyDown(advanceKey)) return;
        if (pendingSubtitle != null)
        {
            // Stop the nested typing coroutine before showing the rest of the line.
            StopAllCoroutines();
            activeSequenceCoroutine = null;
            if (voiceAudioSource != null) voiceAudioSource.Stop();
            if (dialogueTextUI != null) dialogueTextUI.text = pendingSubtitle;
            MarkSubtitleComplete();
            return;
        }

        // Ignore advance input during fades. A complete subtitle can advance during narration.
        if (canAdvance)
        {
            canAdvance = false;
            if (continueArrow != null) continueArrow.SetActive(false);

            if (activeSequenceCoroutine != null) StopCoroutine(activeSequenceCoroutine);
            activeSequenceCoroutine = StartCoroutine(TransitionToNextSlide());
        }
    }

    /// <summary>
    /// Triggers the selected cutscene sequence when a test checkbox is ticked during Play Mode,
    /// then resets the checkbox so it can be triggered again later.
    /// </summary>
    private void HandleInspectorTestCheckboxes()
    {
        if (!Application.isPlaying) return;

        if (testPlayIntro)
        {
            testPlayIntro = false;
            testPlayEnding = false;
            PlayIntro();
        }
        else if (testPlayEnding)
        {
            testPlayEnding = false;
            testPlayIntro = false;
            PlayEnding();
        }
    }

    /// <summary>
    /// Public entry point to start Sequence 0 (Introduction).
    /// </summary>
    public void PlayIntro() => PlaySequence(0);

    /// <summary>
    /// Public entry point to start Sequence 1 (Ending / Epilogue).
    /// </summary>
    public void PlayEnding() => PlaySequence(1);

    /// <summary>
    /// Starts a specific cutscene sequence by index, fading into a black screen first.
    /// </summary>
    /// <param name="sequenceIndex">Index in the sequences list (0 = Intro, 1 = Ending).</param>
    public void PlaySequence(int sequenceIndex)
    {
        if (sequenceIndex < 0 || sequenceIndex >= sequences.Count) return;

        StopInternal(hideVisuals: false, keepBlackLayer: false);

        activeSequenceIndex = sequenceIndex;
        currentSlideIndex = 0;
        isPlaying = true;
        // Suspend gameplay before the first fade so the HUD and tutorial cannot flash over the artwork.
        SuspendGameplay();

        if (blackScreen != null) blackScreen.SetActive(true);
        if (blackScreenCanvasGroup != null) blackScreenCanvasGroup.alpha = 0f;

        if (artworkImage != null)
        {
            artworkImage.gameObject.SetActive(true);
            artworkImage.sprite = null;
        }
        if (artworkCanvasGroup != null) artworkCanvasGroup.alpha = 0f;

        if (dialoguePanel != null) dialoguePanel.SetActive(false);
        if (dialogueTextUI != null) dialogueTextUI.text = string.Empty;
        if (continueArrow != null) continueArrow.SetActive(false);

        activeSequenceCoroutine = StartCoroutine(RunSequenceFromBlack());
    }
    /// <summary>
    /// Fades in the black screen backdrop and holds briefly before displaying the first slide.
    /// </summary>
    private IEnumerator RunSequenceFromBlack()
    {
        yield return StartCoroutine(FadeCanvasGroup(blackScreenCanvasGroup, 0f, 1f, blackScreenFadeDuration));

        if (initialBlackHold > 0f)
        {
            yield return new WaitForSecondsRealtime(initialBlackHold);
        }

        yield return StartCoroutine(PlayCurrentSlide());
    }

    /// <summary>
    /// Fades the current slide out to black and advances to the next slide.
    /// </summary>
    private IEnumerator TransitionToNextSlide()
    {
        if (voiceAudioSource != null) voiceAudioSource.Stop();
        if (dialogueTextUI != null) dialogueTextUI.text = string.Empty;
        if (dialoguePanel != null) dialoguePanel.SetActive(false);

        float startAlpha = artworkCanvasGroup != null ? artworkCanvasGroup.alpha : 1f;
        yield return StartCoroutine(FadeCanvasGroup(artworkCanvasGroup, startAlpha, 0f, fadeOutDuration));

        currentSlideIndex++;
        yield return StartCoroutine(PlayCurrentSlide());
    }

    /// <summary>
    /// Fades in the slide artwork first, then opens the dialogue panel, plays voice-over,
    /// and reveals the subtitle one character at a time.
    /// </summary>
    private IEnumerator PlayCurrentSlide()
    {
        CutsceneSequence currentSequence = sequences[activeSequenceIndex];

        // End of sequence: fade slide out to black, hold, and either fade black out or keep it
        if (currentSequence.slides == null || currentSlideIndex >= currentSequence.slides.Count)
        {
            if (artworkCanvasGroup != null && artworkCanvasGroup.alpha > 0f)
            {
                yield return StartCoroutine(FadeCanvasGroup(artworkCanvasGroup, artworkCanvasGroup.alpha, 0f, fadeOutDuration));
            }

            if (finalBlackHold > 0f)
            {
                yield return new WaitForSecondsRealtime(finalBlackHold);
            }

            if (!currentSequence.keepBlackScreenOnEnd && blackScreenCanvasGroup != null)
            {
                yield return StartCoroutine(FadeCanvasGroup(blackScreenCanvasGroup, blackScreenCanvasGroup.alpha, 0f, blackScreenFadeDuration));
            }

            CompleteSequence(currentSequence.keepBlackScreenOnEnd);
            yield break;
        }

        CutsceneSlide slide = currentSequence.slides[currentSlideIndex];
        canAdvance = false;
        if (continueArrow != null) continueArrow.SetActive(false);
        if (dialoguePanel != null) dialoguePanel.SetActive(false);
        if (dialogueTextUI != null) dialogueTextUI.text = string.Empty;

        // Step 1: Assign sprite and fade in the artwork over the black background
        if (artworkImage != null)
        {
            artworkImage.sprite = slide.slideImage;
        }

        yield return StartCoroutine(FadeCanvasGroup(artworkCanvasGroup, 0f, 1f, fadeInDuration));

        // Step 2: Reveal dialogue box, start voice-over, and type subtitle text
        if (dialoguePanel != null) dialoguePanel.SetActive(true);

        if (voiceAudioSource != null)
        {
            voiceAudioSource.Stop();
            voiceAudioSource.clip = slide.voiceClip;
            if (slide.voiceClip != null)
            {
                voiceAudioSource.Play();
            }
        }

        string subtitle = slide.dialogueText ?? string.Empty;
        if (dialogueTextUI != null && subtitle.Length > 0)
        {
            pendingSubtitle = subtitle;
            for (int i = 0; i < subtitle.Length; i++)
            {
                dialogueTextUI.text += subtitle[i];
                if (i + 1 < subtitle.Length)
                    yield return new WaitForSecondsRealtime(typingSpeed);
            }
        }

        MarkSubtitleComplete();
    }

    private void MarkSubtitleComplete()
    {
        pendingSubtitle = null;
        canAdvance = true;
        if (continueArrow != null) continueArrow.SetActive(true);
    }

    /// <summary>
    /// Smoothly interpolates the alpha value of a CanvasGroup over a given duration.
    /// </summary>
    private IEnumerator FadeCanvasGroup(CanvasGroup canvasGroup, float fromAlpha, float toAlpha, float duration)
    {
        if (canvasGroup == null) yield break;

        if (duration <= 0f)
        {
            canvasGroup.alpha = toAlpha;
            yield break;
        }

        float elapsed = 0f;
        canvasGroup.alpha = fromAlpha;

        while (elapsed < duration)
        {
            // Gameplay is paused during playback, so fades follow real elapsed time.
            elapsed += Time.unscaledDeltaTime;
            canvasGroup.alpha = Mathf.Lerp(fromAlpha, toAlpha, elapsed / duration);
            yield return null;
        }

        canvasGroup.alpha = toAlpha;
    }

    /// <summary>
    /// Cleans up cutscene state, hides UI elements (optionally keeping the black backdrop),
    /// and invokes the sequence completion event.
    /// </summary>
    private void CompleteSequence(bool keepBlackLayer)
    {
        int completedIndex = activeSequenceIndex;
        StopInternal(hideVisuals: true, keepBlackLayer: keepBlackLayer);

        // The ending keeps the gameplay hidden through the handoff to credits.
        if (completedIndex != 1) RestoreGameplay();

        if (completedIndex >= 0 && completedIndex < sequences.Count)
        {
            sequences[completedIndex].onSequenceCompleted?.Invoke();
        }
    }

    /// <summary>
    /// Stops active coroutines and audio playback, resetting internal flags.
    /// </summary>
    private void StopInternal(bool hideVisuals, bool keepBlackLayer)
    {
        isPlaying = false;
        pendingSubtitle = null;
        canAdvance = false;
        activeSequenceIndex = -1;

        // Nested slide and fade coroutines also belong to this controller.
        StopAllCoroutines();
        activeSequenceCoroutine = null;

        if (voiceAudioSource != null)
        {
            voiceAudioSource.Stop();
            voiceAudioSource.clip = null;
        }

        if (hideVisuals)
        {
            HideAllVisuals(keepBlackLayer);
        }
    }

    private void SuspendGameplay()
    {
        // A new sequence can interrupt another one. Keep the state captured before the first sequence.
        if (gameplaySuspended) return;
        gameplaySuspended = true;
        previousTimeScale = Time.timeScale;
        listenerWasPaused = AudioListener.pause;
        if (voiceAudioSource != null)
        {
            voiceIgnoredPause = voiceAudioSource.ignoreListenerPause;
            // The narrator must stay audible while the listener pauses music and ambient sounds.
            voiceAudioSource.ignoreListenerPause = true;
        }
        AudioListener.pause = true;
        Time.timeScale = 0f;

        // Keep cutscene artwork outside these groups. Children of a HUD group inherit its opacity.
        foreach (CanvasGroup group in gameplayUI)
        {
            if (group == null || savedGroups.Exists(state => state.group == group)) continue;
            savedGroups.Add(new GroupState {
                group = group, alpha = group.alpha, interactable = group.interactable,
                blocksRaycasts = group.blocksRaycasts
            });
            group.alpha = 0f;
            group.interactable = false;
            // A transparent panel can still intercept clicks unless raycast blocking is disabled.
            group.blocksRaycasts = false;
        }
        // Update can still read keys at zero time scale. Suspend the tutorial and inventory shortcuts here.
        foreach (MonoBehaviour control in gameplayControls)
        {
            if (control == null || control == this || !control.enabled) continue;
            // Remember only scripts that were enabled so previously disabled controls stay disabled on return.
            suspendedControls.Add(control);
            control.enabled = false;
        }
    }

    private void RestoreGameplay()
    {
        if (!gameplaySuspended) return;
        gameplaySuspended = false;
        // Resume the original game speed, including an existing pause or slow-motion setting.
        Time.timeScale = previousTimeScale;
        AudioListener.pause = listenerWasPaused;
        if (voiceAudioSource != null) voiceAudioSource.ignoreListenerPause = voiceIgnoredPause;

        // Restore each panel's own opacity and input settings before re-enabling gameplay controls.
        foreach (GroupState state in savedGroups)
        {
            if (state.group == null) continue;
            state.group.alpha = state.alpha;
            state.group.interactable = state.interactable;
            state.group.blocksRaycasts = state.blocksRaycasts;
        }
        savedGroups.Clear();
        foreach (MonoBehaviour control in suspendedControls)
            if (control != null) control.enabled = true;
        suspendedControls.Clear();
    }

    // Release the listener and time scale if the controller is disabled or its scene is unloaded.
    private void OnDisable()
    {
        if (!gameplaySuspended && !isPlaying) return;
        StopInternal(hideVisuals: true, keepBlackLayer: false);
        RestoreGameplay();
    }

    /// <summary>
    /// Deactivates cutscene UI layers so gameplay or menus are unobstructed.
    /// </summary>
    private void HideAllVisuals(bool keepBlackLayer)
    {
        if (continueArrow != null) continueArrow.SetActive(false);
        if (dialoguePanel != null) dialoguePanel.SetActive(false);
        if (artworkCanvasGroup != null) artworkCanvasGroup.alpha = 0f;
        if (artworkImage != null) artworkImage.gameObject.SetActive(false);

        if (!keepBlackLayer)
        {
            if (blackScreenCanvasGroup != null) blackScreenCanvasGroup.alpha = 0f;
            if (blackScreen != null) blackScreen.SetActive(false);
        }
    }
}