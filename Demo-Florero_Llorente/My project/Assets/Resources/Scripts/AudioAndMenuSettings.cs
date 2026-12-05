using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Audio settings and subpanels for the existing pause menu.
/// Existing Inspector references and button callbacks are supported.
/// Sliders and toggles are wired automatically through OnValueChanged.
/// Supports slider ranges of 0–1 or 0–100.
/// The component's context menu includes audio diagnostics.
/// Only restarting the scene changes Time.timeScale.
/// </summary>
public class AudioAndMenuSettings : MonoBehaviour
{
    [Header("Canvas Subpanels")]
    [UnityEngine.Serialization.FormerlySerializedAs("panelAjustesAudio")]
    [SerializeField] private GameObject audioSettingsPanel;
    [UnityEngine.Serialization.FormerlySerializedAs("panelControles")]
    [SerializeField] private GameObject controlsPanel;
    [UnityEngine.Serialization.FormerlySerializedAs("textoControles")]
    [SerializeField] private TMP_Text controlsText;

    [Header("Audio (assign music AudioSource components here, not AudioClips)")]
    [UnityEngine.Serialization.FormerlySerializedAs("fuentesMusica")]
    [SerializeField] private AudioSource[] musicSources;
    [UnityEngine.Serialization.FormerlySerializedAs("sliderVolumenGeneral")]
    [SerializeField] private Slider masterVolumeSlider;
    [UnityEngine.Serialization.FormerlySerializedAs("sliderVolumenMusica")]
    [SerializeField] private Slider musicVolumeSlider;
    [UnityEngine.Serialization.FormerlySerializedAs("toggleSilenciarTodo")]
    [SerializeField] private Toggle masterMuteToggle;
    [UnityEngine.Serialization.FormerlySerializedAs("toggleSilenciarMusica")]
    [SerializeField] private Toggle musicMuteToggle;

    [Header("HUD Music Button")]
    [UnityEngine.Serialization.FormerlySerializedAs("imagenBotonMusica")]
    [SerializeField] private Image musicButtonImage;
    [UnityEngine.Serialization.FormerlySerializedAs("iconoMusicaActiva")]
    [SerializeField] private Sprite musicOnIcon;
    [UnityEngine.Serialization.FormerlySerializedAs("iconoMusicaSilenciada")]
    [SerializeField] private Sprite mutedMusicIcon;
    [UnityEngine.Serialization.FormerlySerializedAs("etiquetaBotonMusica")]
    [SerializeField] private TMP_Text musicButtonLabel;

    [Header("Diagnostics")]
    [Tooltip("Log each slider and toggle change to the Console.")]
    [UnityEngine.Serialization.FormerlySerializedAs("mostrarLogs")]
    [SerializeField] private bool logChanges = true;
    [Tooltip("Enable only if another script continually overrides the audio settings. Disabled by default.")]
    [UnityEngine.Serialization.FormerlySerializedAs("mantenerValoresEnLateUpdate")]
    [SerializeField] private bool reapplyInLateUpdate = false;

    private float[] baseSourceVolumes;
    private float masterVolume = 1f;
    private float musicVolume = 1f;
    private bool masterMuted;
    private bool musicMuted;

    private const string MasterVolumeKey = "Florero_Audio_General";
    private const string MusicVolumeKey = "Florero_Audio_Musica";
    private const string MasterMuteKey = "Florero_Audio_MuteGeneral";
    private const string MusicMuteKey = "Florero_Audio_MuteMusica";

    // Each music source keeps its Inspector volume as a baseline. The music slider scales that
    // baseline.
    private void Awake()
    {
        masterVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(MasterVolumeKey, 1f));
        musicVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(MusicVolumeKey, 1f));
        masterMuted = PlayerPrefs.GetInt(MasterMuteKey, 0) != 0;
        musicMuted = PlayerPrefs.GetInt(MusicMuteKey, 0) != 0;

        if (musicSources == null) musicSources = new AudioSource[0];
        baseSourceVolumes = new float[musicSources.Length];
        for (int i = 0; i < musicSources.Length; i++)
            baseSourceVolumes[i] = musicSources[i] != null ? musicSources[i].volume : 1f;

        ApplyAudio();
    }

    // Assign the sliders and toggles in the Inspector. This component registers their change
    // callbacks when enabled.
    private void OnEnable()
    {
        // Register callbacks here so the Inspector does not need dynamic float or bool events.
        if (masterVolumeSlider != null)
            masterVolumeSlider.onValueChanged.AddListener(SetMasterVolume);
        if (musicVolumeSlider != null)
            musicVolumeSlider.onValueChanged.AddListener(SetMusicVolume);
        if (masterMuteToggle != null)
            masterMuteToggle.onValueChanged.AddListener(SetMasterMuted);
        if (musicMuteToggle != null)
            musicMuteToggle.onValueChanged.AddListener(SetMusicMuted);
    }

    private void OnDisable()
    {
        if (masterVolumeSlider != null)
            masterVolumeSlider.onValueChanged.RemoveListener(SetMasterVolume);
        if (musicVolumeSlider != null)
            musicVolumeSlider.onValueChanged.RemoveListener(SetMusicVolume);
        if (masterMuteToggle != null)
            masterMuteToggle.onValueChanged.RemoveListener(SetMasterMuted);
        if (musicMuteToggle != null)
            musicMuteToggle.onValueChanged.RemoveListener(SetMusicMuted);
        PlayerPrefs.Save();
    }

    private void Start()
    {
        SyncUI();
        if (controlsText != null)
            controlsText.text = "W  - Move up\nS  - Move down\nA  - Move left\nD  - Move right\n" +
                                 "E  - Interact / advance dialogue\nI  - Inventory\nJ  - Did you know...?";
        if (audioSettingsPanel != null) audioSettingsPanel.SetActive(false);
        if (controlsPanel != null) controlsPanel.SetActive(false);
        if (musicSources.Length == 0)
            Debug.LogWarning("[AudioSettings] No music sources assigned. The master volume control works, but the music control has no sources to adjust.", this);
        if (masterVolumeSlider == null || musicVolumeSlider == null || masterMuteToggle == null || musicMuteToggle == null)
            Debug.LogWarning("[AudioSettings] One or more sliders or toggles are missing in the Inspector.", this);
        UpdateIcons();
    }

    // Restore saved values without firing UI events that would write those values back to
    // PlayerPrefs.
    private void SyncUI()
    {
        if (masterVolumeSlider != null)
            masterVolumeSlider.SetValueWithoutNotify(Mathf.Lerp(masterVolumeSlider.minValue, masterVolumeSlider.maxValue, masterVolume));
        if (musicVolumeSlider != null)
            musicVolumeSlider.SetValueWithoutNotify(Mathf.Lerp(musicVolumeSlider.minValue, musicVolumeSlider.maxValue, musicVolume));
        if (masterMuteToggle != null) masterMuteToggle.SetIsOnWithoutNotify(masterMuted);
        if (musicMuteToggle != null) musicMuteToggle.SetIsOnWithoutNotify(musicMuted);
    }

    // Map the slider's own range to an audio gain between zero and one.
    private static float Normalize(Slider slider, float value)
    {
        if (slider == null) return Mathf.Clamp01(value);
        if (Mathf.Approximately(slider.minValue, slider.maxValue)) return 0f;
        return Mathf.Clamp01(Mathf.InverseLerp(slider.minValue, slider.maxValue, value));
    }

    public void SetMasterVolume(float value)
    {
        masterVolume = Normalize(masterVolumeSlider, value);
        PlayerPrefs.SetFloat(MasterVolumeKey, masterVolume);
        ApplyAudio();
        if (logChanges) Debug.Log($"[AudioSettings] Master slider={value:0.##}; applied volume={masterVolume:0.00}; Listener={AudioListener.volume:0.00}", this);
    }

    public void SetMusicVolume(float value)
    {
        musicVolume = Normalize(musicVolumeSlider, value);
        PlayerPrefs.SetFloat(MusicVolumeKey, musicVolume);
        ApplyAudio();
        if (logChanges) Debug.Log($"[AudioSettings] Music slider={value:0.##}; applied gain={musicVolume:0.00}; assigned sources={musicSources.Length}", this);
    }

    public void SetMasterMuted(bool muted)
    {
        masterMuted = muted;
        PlayerPrefs.SetInt(MasterMuteKey, masterMuted ? 1 : 0);
        ApplyAudio();
        PlayerPrefs.Save();
        if (logChanges) Debug.Log($"[AudioSettings] Mute all={muted}; Listener={AudioListener.volume:0.00}", this);
    }

    public void SetMusicMuted(bool muted)
    {
        musicMuted = muted;
        PlayerPrefs.SetInt(MusicMuteKey, musicMuted ? 1 : 0);
        ApplyAudio();
        PlayerPrefs.Save();
        if (logChanges) Debug.Log($"[AudioSettings] Mute music={muted}; assigned sources={musicSources.Length}", this);
    }

    public void ToggleMusicMute()
    {
        SetMusicMuted(!musicMuted);
        if (musicMuteToggle != null)
            musicMuteToggle.SetIsOnWithoutNotify(musicMuted);
    }

    // Master mute acts on the listener. Music mute acts on the listed sources and preserves
    // their volume settings.
    private void ApplyAudio()
    {
        AudioListener.volume = masterMuted ? 0f : masterVolume;
        for (int i = 0; i < musicSources.Length; i++)
        {
            AudioSource source = musicSources[i];
            if (source == null) continue;
            source.volume = baseSourceVolumes[i] * musicVolume;
            source.mute = musicMuted;
        }
        UpdateIcons();
    }

    // Enable this option when another component writes to a music source's volume earlier in the
    // frame.
    private void LateUpdate()
    {
        if (reapplyInLateUpdate) ApplyAudio();
    }

    private void UpdateIcons()
    {
        if (musicButtonImage != null)
        {
            Sprite sprite = musicMuted ? mutedMusicIcon : musicOnIcon;
            if (sprite != null) musicButtonImage.sprite = sprite;
        }
        if (musicButtonLabel != null)
            musicButtonLabel.text = musicMuted ? "Music: off" : "Music: on";
    }

    public void OpenAudioSettings()
    {
        if (controlsPanel != null) controlsPanel.SetActive(false);
        if (audioSettingsPanel != null) audioSettingsPanel.SetActive(true);
        SyncUI();
    }

    public void CloseAudioSettings()
    {
        if (audioSettingsPanel != null) audioSettingsPanel.SetActive(false);
        if (controlsPanel != null) controlsPanel.SetActive(false);
        PlayerPrefs.Save();
    }

    public void OpenControls()
    {
        if (audioSettingsPanel != null) audioSettingsPanel.SetActive(false);
        if (controlsPanel != null) controlsPanel.SetActive(true);
    }

    public void ReturnFromControls()
    {
        if (controlsPanel != null) controlsPanel.SetActive(false);
        if (audioSettingsPanel != null) audioSettingsPanel.SetActive(true);
    }

    public void RestartScene()
    {
        PlayerPrefs.Save();
        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().name);
    }

    [ContextMenu("Diagnostics: Show Audio Status")]
    private void LogAudioState()
    {
        Debug.Log($"[AudioSettings] Object={name}; Active={isActiveAndEnabled}; Master={masterVolume:0.00}; Music={musicVolume:0.00}; MasterMuted={masterMuted}; MusicMuted={musicMuted}; ListenerVolume={AudioListener.volume:0.00}; ListenerPause={AudioListener.pause}; MusicSources={musicSources.Length}", this);
        for (int i = 0; i < musicSources.Length; i++)
        {
            AudioSource source = musicSources[i];
            if (source == null) { Debug.LogWarning($"[AudioSettings] Source {i}: missing reference", this); continue; }
            Debug.Log($"[AudioSettings] Source {i}: object={source.gameObject.name}, clip={(source.clip != null ? source.clip.name : "(no clip assigned)")}, isPlaying={source.isPlaying}, volume={source.volume:0.00}, mute={source.mute}", source);
        }
    }

    [ContextMenu("Test: Mute All")]
    private void TestMuteAll() { SetMasterMuted(true); SyncUI(); }

    [ContextMenu("Test: Unmute All")]
    private void TestUnmuteAll() { SetMasterMuted(false); SyncUI(); }

    private void OnApplicationPause(bool paused)
    {
        if (paused) PlayerPrefs.Save();
    }

    private void OnApplicationQuit() { PlayerPrefs.Save(); }

    // Existing UnityEvents store these callback names in scenes and prefabs.
    public void CambiarVolumenGeneral(float value) => SetMasterVolume(value);
    public void CambiarVolumenMusica(float value) => SetMusicVolume(value);
    public void SilenciarTodo(bool muted) => SetMasterMuted(muted);
    public void SilenciarMusica(bool muted) => SetMusicMuted(muted);
    public void AlternarSilenciarMusica() => ToggleMusicMute();
    public void AbrirAjustesAudio() => OpenAudioSettings();
    public void CerrarAjustesAudio() => CloseAudioSettings();
    public void AbrirControles() => OpenControls();
    public void VolverDeControles() => ReturnFromControls();
    public void ReiniciarEscena() => RestartScene();
}
