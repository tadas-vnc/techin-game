using System;
using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

[Serializable]
public sealed class WorkshopTitleCameraPose
{
    public int version;
    public Vector3 position;
    public Quaternion rotation;
    public float fieldOfView;
    public bool orthographic;
    public float orthographicSize;

    public static WorkshopTitleCameraPose Read(Camera camera) => new()
    {
        position = camera.transform.position,
        rotation = camera.transform.rotation,
        fieldOfView = camera.fieldOfView,
        orthographic = camera.orthographic,
        orthographicSize = camera.orthographicSize
    };

    public void Apply(Camera camera)
    {
        camera.transform.SetPositionAndRotation(position, rotation);
        camera.fieldOfView = fieldOfView;
        camera.orthographic = orthographic;
        camera.orthographicSize = orthographicSize;
    }
}

internal sealed partial class WorkshopTitleMenu : MonoBehaviour
{
    private const string SaveKey = "StolenStar.WorkshopCheckpoint";
    private const string AudioKey = "StolenStar.Audio.";
    private static readonly Color Cream = new(0.985f, 0.951f, 0.87f);
    private static readonly Color Muted = new(0.75f, 0.825f, 0.86f);
    private static readonly Color Gold = new(0.93f, 0.77f, 0.47f);
    private static readonly Color Navy = new(0.074f, 0.12f, 0.18f, 0.95f);

    private readonly string[] channelLabels = { "Background Music", "Ambience", "Sound Effects" };
    private readonly string[] channelKeys = { "BGM", "Ambience", "SFX" };
    private readonly float[] defaultVolumes = { 0.56f, 0.33f, 0.68f };
    private readonly AudioSource[] audioChannels = new AudioSource[3];
    // Gameplay BGM follows the Background Music slider/mute, but sits lower than the title theme
    // so the wind and footsteps still carry the world.
    private AudioSource gameplayMusic;
    private float gameplayMusicFade;
    private const float GameplayMusicLevel = .45f;
    private const float GameplayMusicFadeIn = 4f;
    private const float GameplayMusicLoopEnd = 161.5f; // the track's own fade-out has finished here
    // Underground (the caves, the maze, the Gauntlet, Batwing Burrow) the theme gives way to the cave music and the
    // wind outside dies away. The cave track starts over each time you go in.
    private AudioSource caveMusic;
    private float caveMix;                 // 0 = outdoors, 1 = underground
    private const float CaveMusicLevel = .5f;
    private const float CaveCrossfade = 2.5f;
    private const float CaveMusicLoopEnd = 146f; // "Under the Ice" fades out to silence by ~148 s
    private float ambienceLevel;           // the Ambience slider (the wind plays at this times what's left outdoors)
    private Camera gameCamera;
    private WorkshopTitleCameraPose gameplayView;
    private Transform player;
    private Vector3 spawnPosition;
    private Quaternion spawnRotation;
    private GameObject menuCanvas;
    private RectTransform main;
    private RectTransform settings;
    private Button newGameButton;
    private Button settingsButton;
    private Button settingsBackButton;
    private Text status;
    private Font serif;
    private Font sans;
    private Sprite buttonSprite;
    private Sprite speakerOn;
    private Sprite speakerOff;
    private WorkshopTitleNight night;
    private WorkshopTitleSnow snow;
    private WorkshopTutorial tutorial;
    private FirwoodGateQuest quest;
    private FirwoodTrailCourse course;
    private FrozenLakeStage lake;
    private IcicleCaveStage cave;
    private MuddleMazeStage maze;
    private AscentStage ascent;
    private BatBurrow burrow;
    private FrostbitePath frostbite;
    private SmogHollow smog;
    private NeedlewoodStage needlewood;
    private ShatterwaterStage shatterwater;
    private TwinkleGlade glade;
    private PenguinPost penguinPost;
    private Undertunnels undertunnels;
    private BaubleSlope slope;
    private HowlingLedge ledge;
    private GrinchCave lair;
    private ShardCounter shardCounter;
    private bool switching;
    private bool playing;

    [Serializable]
    private sealed class Checkpoint
    {
        public int version;
        public float pitch;
        public string savedAt;
        public Vector3 position;
        public Quaternion rotation;
        public int keyFragments; // bitmask of the Firwood key pieces picked up (older saves read 0)
        public bool gateOpen;
        public int milestone;    // GameProgress milestone (version 3+)
        public string place;     // shown in the save/load lists (version 3+)
    }

    // Gameplay one-shots scale by this so the Sound Effects slider/mute covers them; 1 = the default level.
    internal static float SfxVolume { get; private set; } = 1f;
    internal static float MusicVolume { get; private set; } = 1f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void OpenAtStartup()
    {
        var camera = Camera.main;
        if (camera != null && camera.gameObject.scene.path == "Assets/Scenes/WorkshopExterior.unity")
            new GameObject("Workshop Title Menu").AddComponent<WorkshopTitleMenu>().Show(camera);
    }

    private void Show(Camera camera)
    {
        TouchControls.Begin(gameObject, TouchMode);
        IcyMountain.Build();
        gameCamera = camera;
        FarCull.Begin(camera);
        gameplayView = WorkshopTitleCameraPose.Read(camera);
        player = GameObject.Find("Player - Toy Repair Elf")?.transform;
        if (player != null)
        {
            spawnPosition = player.position;
            spawnRotation = Quaternion.Euler(0, gameplayView.rotation.eulerAngles.y, 0);
            foreach (var mesh in player.GetComponentsInChildren<Renderer>(true))
                mesh.enabled = false;
        }

        var asset = Resources.Load<TextAsset>("TitleCameraPose");
        var pose = asset == null ? null : JsonUtility.FromJson<WorkshopTitleCameraPose>(asset.text);
        if (pose?.version == 1)
            pose.Apply(camera);
        else if (GameObject.Find("CAM_Title") is GameObject titleCamera)
        {
            camera.transform.SetPositionAndRotation(titleCamera.transform.position, titleCamera.transform.rotation);
            camera.fieldOfView = 43f;
        }

        sans = GameFonts.Sans;
        serif = GameFonts.Serif;
        if (serif == null)
            serif = sans;
        night = gameObject.AddComponent<WorkshopTitleNight>();
        night.Begin(camera);
        snow = gameObject.AddComponent<WorkshopTitleSnow>();
        snow.Begin(camera);
        buttonSprite = CreateButtonSprite();
        speakerOn = CreateSpeakerSprite(false);
        speakerOff = CreateSpeakerSprite(true);
        SoundBank.Prepare();
        CreateAudio();
        CreateUI();
        SetSettingsOpen(false);
        AfterShow();
    }

    private void CreateAudio()
    {
        string[] files =
        {
            "Frosty Quiet", "soundreality-wind-blowing-457954", "menu-click"
        };
        for (int i = 0; i < files.Length; i++)
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = i < 2;
            source.spatialBlend = 0;
            source.clip = Resources.Load<AudioClip>("TitleAudio/" + files[i]);
            source.volume = Mathf.Clamp01(PlayerPrefs.GetFloat(AudioKey + channelKeys[i] + ".Volume", defaultVolumes[i]));
            source.mute = PlayerPrefs.GetInt(AudioKey + channelKeys[i] + ".Mute", 0) != 0;
            audioChannels[i] = source;
            if (source.clip == null)
                Debug.LogWarning("Missing title audio: " + files[i], this);
            else if (source.loop)
                source.Play();
        }

        gameplayMusic = gameObject.AddComponent<AudioSource>();
        gameplayMusic.playOnAwake = false;
        gameplayMusic.spatialBlend = 0;
        gameplayMusic.clip = Resources.Load<AudioClip>("Music/WhereTheStarWentOut");
        if (gameplayMusic.clip == null)
            Debug.LogWarning("Missing gameplay music: Music/WhereTheStarWentOut", this);

        caveMusic = gameObject.AddComponent<AudioSource>();
        caveMusic.playOnAwake = false;
        caveMusic.loop = true;
        caveMusic.spatialBlend = 0;
        caveMusic.clip = Resources.Load<AudioClip>("Music/UnderTheIce");
        if (caveMusic.clip == null)
            Debug.LogWarning("Missing cave music: Music/UnderTheIce", this);
        ambienceLevel = audioChannels[1].volume;
    }

    private bool Underground()
    {
        if (!playing || walker == null) return false;
        return IcicleCaveStage.PlayerInCave || BatBurrow.InTunnel(walker.transform.position) || Undertunnels.PlayerInside || GrinchCave.PlayerInside;
    }

    private void StartGameplayMusic()
    {
        if (gameplayMusic.clip == null || gameplayMusic.isPlaying) return;
        gameplayMusicFade = 0;
        gameplayMusic.volume = 0;
        gameplayMusic.Play();
        SyncGameplayMusic();
    }

    private void SyncGameplayMusic()
    {
        // underground or out in the open: crossfade the music, and the wind fades out underground
        caveMix = Mathf.MoveTowards(caveMix, Underground() ? 1 : 0, Time.unscaledDeltaTime / CaveCrossfade);
        audioChannels[1].volume = ambienceLevel * (1 - caveMix);
        if (gameplayMusic == null || !gameplayMusic.isPlaying) return;
        gameplayMusicFade = Mathf.MoveTowards(gameplayMusicFade, 1, Time.unscaledDeltaTime / GameplayMusicFadeIn);
        var channel = audioChannels[0];
        if (caveMusic.clip != null)
        {
            if (caveMix > 0 && !caveMusic.isPlaying) { caveMusic.time = 0; caveMusic.Play(); }
            else if (caveMix <= 0 && caveMusic.isPlaying) caveMusic.Stop();
            caveMusic.mute = channel.mute;
            caveMusic.volume = channel.volume * CaveMusicLevel * caveMix * (1 - Undertunnels.ChaseMusic) * (1 - GrinchCave.Music); // (the chase has its own)
            // loop before the track's own fade-out has gone to silence
            if (caveMusic.isPlaying && caveMusic.clip.length > 1 && caveMusic.time >= Mathf.Min(CaveMusicLoopEnd, caveMusic.clip.length - .05f)) caveMusic.time = 0;
        }
        else caveMix = 0; // (no cave track: the theme carries on)
        gameplayMusic.mute = channel.mute;
        gameplayMusic.volume = channel.volume * GameplayMusicLevel * gameplayMusicFade * (1 - caveMix) * (1 - BaubleSlope.Music) * (1 - GrinchCave.Music);
        // Loop before the silent tail so the theme comes straight back in.
        float loopEnd = Mathf.Min(GameplayMusicLoopEnd, gameplayMusic.clip.length - .05f);
        if (loopEnd > 0 && gameplayMusic.time >= loopEnd) gameplayMusic.time = 0;
    }

    private void CreateUI()
    {
        menuCanvas = new GameObject("Title Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        menuCanvas.transform.SetParent(transform, false);
        var canvas = menuCanvas.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 30;
        var scaler = menuCanvas.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1600, 900);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        scaler.referencePixelsPerUnit = 100;
        var root = (RectTransform)menuCanvas.transform;

        var backdrop = Fill(root, "Left Gradient").gameObject.AddComponent<WorkshopTitleGradient>();
        backdrop.raycastTarget = false;

        if (EventSystem.current == null)
        {
            var input = new GameObject("Title Input", typeof(EventSystem), typeof(InputSystemUIInputModule));
            input.transform.SetParent(menuCanvas.transform, false);
            var module = input.GetComponent<InputSystemUIInputModule>();
            if (module.actionsAsset == null)
                module.AssignDefaultActions();
        }

        main = Panel(root, "Main Menu", 548, 694);
        PanelBacking(main, new Color(.035f, .059f, .10f, .92f));
        var ornament = At(main, "Star Ornament", 6, 9, 16, 16).gameObject.AddComponent<Image>();
        ornament.color = Gold;
        ornament.rectTransform.localRotation = Quaternion.Euler(0, 0, 45);
        ornament.raycastTarget = false;
        Rule(main, 39, 16, 100);
        TextFit.Shrink(Label(main, "Title", "The Stolen\nStar", 0, 38, 504, 210, 91, Cream, serif));
        Rule(main, 0, 263, 504);
        newGameButton = MenuButton(main, "New Game", 0, 293, 504, 64, true, StartNewGame);
        var loadButton = MenuButton(main, "Load Game", 0, 369, 504, 64, false, () => OpenSlots(false));
        loadButton.interactable = HasSave();
        settingsButton = MenuButton(main, "Settings", 0, 445, 504, 64, false, () => SetSettingsOpen(true));
        if (Application.platform != RuntimePlatform.WebGLPlayer) // (a browser tab is closed, not quit)
            MenuButton(main, "Exit", 0, 521, 504, 64, false, () => StartCoroutine(ExitAfterClick()));
        status = Label(main, "Save Status", loadButton.interactable ? "" : "No saved game yet.",
            3, 608, 490, 28, 18, Muted);

        settings = Panel(root, "Settings Menu", 652, 694);
        PanelBacking(settings, new Color(.041f, .067f, .11f, .98f));
        TextFit.Shrink(Label(settings, "Heading", "Settings", 0, 14, 570, 95, 70, Cream, serif));
        Rule(settings, 0, 116, 570);
        bool full = MouseGrab.CanFullscreen; // (one row more, in a browser)
        for (int i = 0; i < audioChannels.Length; i++)
            AudioRow(settings, i, full ? 130 + i * 90 : 136 + i * 104);
        LanguageRow(settings, full ? 400 : 452);
        if (full) FullscreenRow(settings, 506);
        settingsBackButton = MenuButton(settings, "Back", 0, 574, 570, 60, false, () => SetSettingsOpen(false));
    }

    private void FullscreenRow(RectTransform parent, float y)
    {
        var label = Label(parent, "Fullscreen", "Fullscreen", 0, y, 270, 52, 25, Cream);
        label.alignment = TextAnchor.MiddleLeft;
        var button = MenuButton(parent, "Off", 292, y, 278, 52, false, () => MouseGrab.Fullscreen = !MouseGrab.Fullscreen, 24);
        fullscreenText = button.GetComponentInChildren<Text>();
    }

    private Text fullscreenText;

    private void AudioRow(RectTransform parent, int index, float y)
    {
        var source = audioChannels[index];
        Label(parent, channelLabels[index], channelLabels[index], 0, y, 420, 30, 25, Cream);
        var percentage = Label(parent, "Volume", Percent(source.volume), 497, y + 43, 73, 34, 20, Cream);
        percentage.alignment = TextAnchor.MiddleRight;
        const float sliderWidth = 420;
        var sliderRect = At(parent, channelLabels[index] + " Slider", 62, y + 38, sliderWidth, 44);
        var slider = sliderRect.gameObject.AddComponent<Slider>();
        sliderRect.gameObject.AddComponent<Image>().color = Color.clear;
        var track = At(sliderRect, "Track", 0, 17, sliderWidth, 10).gameObject.AddComponent<Image>();
        StyleImage(track, new Color(0.31f, 0.39f, 0.45f));
        var fillArea = Fill(sliderRect, "Fill Area");
        fillArea.offsetMin = new Vector2(0, 17);
        fillArea.offsetMax = new Vector2(0, -17);
        var fill = Fill(fillArea, "Fill").gameObject.AddComponent<Image>();
        StyleImage(fill, Gold);
        fill.raycastTarget = false;
        var handleArea = Fill(sliderRect, "Handle Area");
        handleArea.anchorMin = new Vector2(0, .5f);
        handleArea.anchorMax = new Vector2(1, .5f);
        handleArea.offsetMin = new Vector2(12, 0);
        handleArea.offsetMax = new Vector2(-12, 0);
        var handle = At(handleArea, "Handle", 0, 9, 24, 26).gameObject.AddComponent<Image>();
        handle.rectTransform.anchorMin = handle.rectTransform.anchorMax = new Vector2(0, 0.5f);
        handle.rectTransform.pivot = new Vector2(.5f, .5f);
        handle.rectTransform.anchoredPosition = Vector2.zero;
        StyleImage(handle, Cream);
        slider.fillRect = fill.rectTransform;
        slider.handleRect = handle.rectTransform;
        slider.targetGraphic = handle;
        slider.value = source.volume;
        var sliderClick = sliderRect.gameObject.AddComponent<EventTrigger>();
        var pointerDown = new EventTrigger.Entry { eventID = EventTriggerType.PointerDown };
        pointerDown.callback.AddListener(_ => Click());
        sliderClick.triggers.Add(pointerDown);
        slider.onValueChanged.AddListener(value =>
        {
            source.volume = value;
            if (index == 1) ambienceLevel = value; // (the wind's own level; underground it's faded from this)
            percentage.text = Percent(value);
            PlayerPrefs.SetFloat(AudioKey + channelKeys[index] + ".Volume", value);
        });

        var speakerRect = At(parent, channelLabels[index] + " Speaker", 0, y + 38, 48, 44);
        var surface = speakerRect.gameObject.AddComponent<Image>();
        StyleImage(surface, new Color(.19f, .275f, .37f));
        var button = speakerRect.gameObject.AddComponent<Button>();
        button.targetGraphic = surface;
        var icon = At(speakerRect, "Speaker Icon", 8, 6, 32, 32).gameObject.AddComponent<Image>();
        icon.preserveAspect = true;
        icon.raycastTarget = false;

        void RefreshSpeaker()
        {
            icon.sprite = source.mute ? speakerOff : speakerOn;
            icon.color = source.mute ? Muted : Gold;
            speakerRect.name = (source.mute ? "Unmute " : "Mute ") + channelLabels[index];
        }

        RefreshSpeaker();
        button.onClick.AddListener(() =>
        {
            source.mute = !source.mute;
            RefreshSpeaker();
            PlayerPrefs.SetInt(AudioKey + channelKeys[index] + ".Mute", source.mute ? 1 : 0);
            PlayerPrefs.Save();
            Click();
        });
    }

    private static string Percent(float value) => Mathf.RoundToInt(value * 100) + "%";

    private void SetSettingsOpen(bool open)
    {
        ClearDialog();
        settings.gameObject.SetActive(open);
        main.gameObject.SetActive(!open && !playing);
        if (!open && playing) { ShowPause(); return; }
        if (!open) PlayerPrefs.Save();
        Select(open ? settingsBackButton : newGameButton);
    }

    // What fingers do at the moment, on a touch screen. (The menus see to themselves.)
    private TouchControls.Mode TouchMode()
    {
        if (switching || !playing || walker == null || menuCanvas.activeSelf || Time.timeScale == 0) return TouchControls.Mode.None;
        return Undertunnels.TouchMode ?? (walker.enabled ? TouchControls.Mode.Walk : TouchControls.Mode.Tap);
    }

    private float ignoreEscape; // (in a browser: the Esc that let go of the mouse has already paused the game)

    private void Update()
    {
        SyncGameplayMusic();
        if (fullscreenText != null && settings.gameObject.activeSelf)
        {
            string now = Loc.T(MouseGrab.Fullscreen ? "On" : "Off");
            if (fullscreenText.text != now) fullscreenText.text = now;
        }
        var sfx = audioChannels[2];
        MusicVolume = audioChannels[0].mute ? 0 : audioChannels[0].volume / defaultVolumes[0];
        SfxVolume = sfx.mute ? 0 : sfx.volume / defaultVolumes[2];
        bool lost = MouseGrab.JustLost();
        if (lost) ignoreEscape = Time.unscaledTime + .4f;
        if (switching || WorkshopTutorial.LetterOpen || FirwoodGateQuest.Busy || FirwoodTrailCourse.Busy || FrozenLakeStage.Busy || IcicleCaveStage.Busy || MuddleMazeStage.Busy || AscentStage.Busy || BatBurrow.Busy || FrostbitePath.Busy || SmogHollow.Busy || NeedlewoodStage.Busy || ShatterwaterStage.Busy || TwinkleGlade.Busy || PenguinPost.Busy || Undertunnels.Busy || BaubleSlope.Busy || HowlingLedge.Busy || GrinchCave.Busy) return;
        if (lost && playing && dialog == null && !settings.gameObject.activeSelf) { ShowPause(); return; } // (Esc, or away to another tab)
        if (Keyboard.current?.escapeKey.wasPressedThisFrame != true || Time.unscaledTime < ignoreEscape) return;
        if (settings.gameObject.activeSelf) SetSettingsOpen(false);
        else if (dialog != null) { if (pauseHome) ResumeGame(); else BackToMenu(); }
        else if (playing) ShowPause();
    }

    private void Click()
    {
        var source = audioChannels[2];
        if (source.clip != null && !source.mute && source.volume > 0)
            source.PlayOneShot(source.clip);
    }

    private IEnumerator EnterWorkshop(Checkpoint checkpoint)
    {
        switching = true;
        MouseGrab.Early();
        yield return SoundBank.Ready();
        ClearDialog();
        main.gameObject.SetActive(false);
        settings.gameObject.SetActive(false);
        menuCanvas.SetActive(false);
        if (checkpoint == null)
        {
            audioChannels[0].Stop();
            audioChannels[1].Stop();
            yield return StarOpening.Play(gameCamera, audioChannels[2], menuCanvas, serif);
            audioChannels[1].Play();
        }
        if (!playing)
        {
            snow.Stop();
            night.End();
            audioChannels[0].Stop();
            gameplayView.Apply(gameCamera);
        }
        if (walker == null)
        {
            var body = new GameObject("First Person Elf");
            walker = body.AddComponent<WorkshopWalker>();
            walker.Initialize(gameCamera);
            body.transform.SetPositionAndRotation(spawnPosition, spawnRotation);
            if (player != null) player.SetParent(body.transform, true);
        }
        walker.Place(checkpoint?.position ?? spawnPosition, checkpoint?.rotation ?? spawnRotation, checkpoint?.pitch ?? 0);
        playing = true;
        switching = false;
        ResumeGame();
        StartGameplayMusic();
        var milestone = (Milestone)(checkpoint?.milestone ?? 0);
        GameProgress.Restore(milestone);
        // New games get the full tutorial; loaded saves can still read G.'s letter with E.
        if (tutorial == null)
            tutorial = WorkshopTutorial.Begin(walker, gameCamera, serif, sans, checkpoint == null);
        if (quest == null)
            quest = FirwoodGateQuest.Begin(tutorial, walker, gameCamera);
        quest.Restore(checkpoint?.keyFragments ?? 0, (checkpoint?.gateOpen ?? false) || milestone >= Milestone.GateOpen);
        if (course == null)
            course = FirwoodTrailCourse.Begin(walker, serif);
        if (lake == null)
            lake = FrozenLakeStage.Begin(walker, gameCamera, serif);
        else
            lake.Restore();
        if (cave == null)
            cave = IcicleCaveStage.Begin(walker, gameCamera, serif);
        else
            cave.Restore();
        if (maze == null)
            maze = MuddleMazeStage.Begin(walker, gameCamera, serif);
        else
            maze.Restore();
        if (ascent == null)
            ascent = AscentStage.Begin(walker, gameCamera, serif, tutorial);
        else
            ascent.Restore();
        if (burrow == null)
            burrow = BatBurrow.Begin(walker, gameCamera, serif, tutorial);
        else
            burrow.Restore();
        if (frostbite == null)
            frostbite = FrostbitePath.Begin(walker, gameCamera, serif);
        else
            frostbite.Restore();
        if (smog == null)
            smog = SmogHollow.Begin(walker, serif);
        else
            smog.Restore();
        if (needlewood == null)
            needlewood = NeedlewoodStage.Begin(walker, gameCamera, serif);
        else
            needlewood.Restore();
        if (shatterwater == null)
            shatterwater = ShatterwaterStage.Begin(walker, gameCamera, serif);
        else
            shatterwater.Restore();
        if (glade == null)
            glade = TwinkleGlade.Begin(walker, serif);
        else
            glade.Restore();
        if (penguinPost == null)
            penguinPost = PenguinPost.Begin(walker, gameCamera, serif, tutorial);
        else
            penguinPost.Restore();
        if (undertunnels == null)
            undertunnels = Undertunnels.Begin(walker, gameCamera, serif, tutorial);
        else
            undertunnels.Restore();
        if (slope == null)
            slope = BaubleSlope.Begin(walker, gameCamera, serif, tutorial);
        else
            slope.Restore();
        if (ledge == null)
            ledge = HowlingLedge.Begin(walker, gameCamera, serif, tutorial);
        else
            ledge.Restore();
        if (lair == null)
            lair = GrinchCave.Begin(walker, gameCamera, serif, tutorial);
        else
            lair.Restore();
        if (shardCounter == null)
            shardCounter = ShardCounter.Create(serif, sans);
        else
            shardCounter.Sync(false);
        if (!autosaveHooked)
        {
            GameProgress.Autosave += Autosave;
            autosaveHooked = true;
        }
    }

    private void OnDestroy()
    {
        if (autosaveHooked) GameProgress.Autosave -= Autosave;
    }

    private IEnumerator ExitAfterClick()
    {
        if (switching)
            yield break;
        switching = true;
        PlayerPrefs.Save();
        yield return new WaitForSecondsRealtime(0.18f);
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private Button MenuButton(RectTransform parent, string title, float x, float y, float w, float h, bool primary, Action action,
        int fontSize = 27)
    {
        var rect = At(parent, title, x, y, w, h);
        var image = rect.gameObject.AddComponent<Image>();
        StyleImage(image, Color.white);
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        Color normal = primary ? Gold : Navy;
        var colors = new ColorBlock
        {
            normalColor = normal,
            highlightedColor = primary ? new Color(1f, .87f, .59f) : new Color(.20f, .31f, .40f),
            selectedColor = primary ? new Color(.985f, .85f, .57f) : new Color(.163f, .25f, .33f),
            pressedColor = primary ? new Color(.79f, .60f, .33f) : new Color(.11f, .18f, .25f),
            disabledColor = new Color(.104f, .15f, .20f, .72f),
            colorMultiplier = 1f,
            fadeDuration = .13f
        };
        button.colors = colors;
        // the label sits in a clipped strip: a label too long for the button slides along it on hover (MenuMarquee)
        var clip = At(rect, "Label Clip", 25, 0, w - 50, h);
        clip.gameObject.AddComponent<RectMask2D>();
        var label = Label(clip, "Label", title, 0, 0, w - 50, h, fontSize, primary ? new Color(.10f, .14f, .17f) : Cream);
        var marquee = rect.gameObject.AddComponent<MenuMarquee>();
        marquee.label = label;
        marquee.clip = clip;
        button.onClick.AddListener(() => { if (!switching) { Click(); action(); } });
        if (title == "Load Game" && !HasSave())
            label.color = Muted;
        return button;
    }

    private Text Label(RectTransform parent, string name, string text, float x, float y, float w, float h,
        int size, Color color, Font font = null)
    {
        var label = At(parent, name, x, y, w, h).gameObject.AddComponent<Text>();
        label.font = font == null ? sans : font;
        label.fontSize = size;
        label.text = Loc.T(text);
        label.color = color;
        label.alignment = TextAnchor.MiddleLeft;
        label.lineSpacing = .89f;
        label.raycastTarget = false;
        label.horizontalOverflow = HorizontalWrapMode.Overflow;
        label.verticalOverflow = VerticalWrapMode.Overflow;
        return label;
    }

    private void Rule(RectTransform parent, float x, float y, float w)
    {
        var line = At(parent, "Gold Rule", x, y, w, 1.5f).gameObject.AddComponent<Image>();
        line.color = new Color(Gold.r, Gold.g, Gold.b, .54f);
        line.raycastTarget = false;
    }

    private void StyleImage(Image image, Color color)
    {
        image.sprite = buttonSprite;
        image.type = Image.Type.Sliced;
        image.color = color;
    }

    private void PanelBacking(RectTransform parent, Color color)
    {
        var border = Fill(parent, "Panel Border");
        border.offsetMin = new Vector2(-37, 30);
        border.offsetMax = new Vector2(7, 28);
        var borderImage = border.gameObject.AddComponent<Image>();
        StyleImage(borderImage, new Color(.32f, .36f, .40f, .89f));
        borderImage.raycastTarget = false;
        var inset = Fill(border, "Panel Surface");
        inset.offsetMin = Vector2.one * 1.5f;
        inset.offsetMax = Vector2.one * -1.5f;
        var surface = inset.gameObject.AddComponent<Image>();
        StyleImage(surface, color);
        surface.raycastTarget = false;
    }

    private static RectTransform Panel(RectTransform parent, string name, float w, float h)
    {
        var rect = NewRect(parent, name);
        rect.anchorMin = rect.anchorMax = new Vector2(0, .5f);
        rect.pivot = new Vector2(0, .5f);
        rect.sizeDelta = new Vector2(w, h);
        rect.anchoredPosition = new Vector2(104, -10);
        return rect;
    }

    private static RectTransform NewRect(RectTransform parent, string name)
    {
        var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        return rect;
    }

    private static RectTransform At(RectTransform parent, string name, float x, float y, float w, float h)
    {
        var rect = NewRect(parent, name);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
        rect.anchoredPosition = new Vector2(x, -y);
        rect.sizeDelta = new Vector2(w, h);
        return rect;
    }

    private static RectTransform Fill(RectTransform parent, string name)
    {
        var rect = NewRect(parent, name);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        return rect;
    }

    private static Sprite CreateButtonSprite()
    {
        const int size = 32;
        const float radius = 7;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "Title Button Corners" };
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float dx = Mathf.Max(Mathf.Abs(x + .5f - size / 2f) - (size / 2f - radius), 0);
            float dy = Mathf.Max(Mathf.Abs(y + .5f - size / 2f) - (size / 2f - radius), 0);
            byte opacity = (byte)Mathf.RoundToInt(255 * Mathf.Clamp01(radius + .5f - Mathf.Sqrt(dx * dx + dy * dy)));
            pixels[y * size + x] = new Color32(255, 255, 255, opacity);
        }
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.one * .5f, 100f, 0,
            SpriteMeshType.FullRect, new Vector4(8, 8, 8, 8));
    }

    private static Sprite CreateSpeakerSprite(bool muted)
    {
        const int size = 48;
        string name = muted ? "Speaker Muted" : "Speaker On";
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = name };
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            int covered = 0;
            for (int sy = 0; sy < 2; sy++)
            for (int sx = 0; sx < 2; sx++)
                if (SpeakerShape(new Vector2((x + .25f + .5f * sx) / size, (y + .25f + .5f * sy) / size), muted))
                    covered++;
            pixels[y * size + x] = new Color32(255, 255, 255, (byte)(255 * covered / 4));
        }
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        var sprite = Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.one * .5f, 100f, 0, SpriteMeshType.FullRect);
        sprite.name = name;
        return sprite;
    }

    private static bool SpeakerShape(Vector2 point, bool muted)
    {
        float height = Mathf.Abs(point.y - .5f);
        if (point.x >= .055f && point.x <= .49f &&
            height <= Mathf.Lerp(.15f, .35f, Mathf.InverseLerp(.21f, .49f, point.x)))
            return true;

        if (muted)
        {
            const float stroke = .048f;
            return StrokeDistance(point, new Vector2(.63f, .33f), new Vector2(.93f, .67f)) < stroke ||
                StrokeDistance(point, new Vector2(.63f, .67f), new Vector2(.93f, .33f)) < stroke;
        }

        Vector2 wave = point - new Vector2(.53f, .5f);
        float radius = wave.magnitude;
        return wave.x > Mathf.Abs(wave.y) * .72f &&
            (Mathf.Abs(radius - .22f) < .042f || Mathf.Abs(radius - .37f) < .042f);
    }

    private static float StrokeDistance(Vector2 point, Vector2 start, Vector2 end)
    {
        Vector2 direction = end - start;
        float t = Mathf.Clamp01(Vector2.Dot(point - start, direction) / direction.sqrMagnitude);
        return Vector2.Distance(point, start + direction * t);
    }
}
