using System;
using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

internal sealed partial class WorkshopTitleMenu
{
    private const int SlotCount = 3;
    private const int AutosaveCount = 3; // the last three autosaves, newest first
    private const int SaveVersion = 6; // 4: Batwing Burrow's two milestones went in after FakeShard; 5: the cursed clock's two after SeventhShard; 6: ShardStolen after StationReached
    private WorkshopWalker walker;
    private RectTransform dialog;
    private bool pauseHome;
    private int activeSlot; // 0 = playing from an autosave (no manual slot yet)
    private bool autosaveHooked;
    private CanvasGroup autosaveBadge;
    private RectTransform autosaveIcon;
    private Text autosaveText;
    private Coroutine autosaveShow;

    private void StartNewGame()
    {
        for (int slot = 1; slot <= SlotCount; slot++)
        {
            if (ReadSlot(slot) != null) continue;
            ChooseStage(slot);
            return;
        }

        OpenDialog("Choose a slot to replace");
        for (int i = 1; i <= SlotCount; i++)
        {
            int slot = i;
            var choice = Choice($"Slot {slot}   ·   {Summary(ReadSlot(slot))}", i - 1, () =>
            {
                OpenDialog($"Replace slot {slot}?");
                Select(Choice("Cancel", 0, StartNewGame));
                Choice("Replace and Choose Stage", 1, () => ChooseStage(slot));
            }, 23);
            if (i == 1) Select(choice);
        }
        Choice("Back", 4, BackToMenu);
    }

    // The furthest anyone has got here: the stored record, or any save that's further along (saves from before the record).
    private static Milestone FurthestReached()
    {
        var best = GameProgress.Furthest;
        for (int i = 1; i <= SlotCount; i++) if (ReadSlot(i) is Checkpoint s && (Milestone)s.milestone > best) best = (Milestone)s.milestone;
        for (int i = 1; i <= AutosaveCount; i++) if (ReadAuto(i) is Checkpoint s && (Milestone)s.milestone > best) best = (Milestone)s.milestone;
        GameProgress.NoteFurthest(best);
        return best;
    }

    // Where to start the new game: the workshop, or any stage already reached before.
    // A scrolling list of stage cards (mouse wheel, drag, the scrollbar, or arrow keys: the list follows the selection).
    private void ChooseStage(int slot)
    {
        var furthest = FurthestReached();
        var stages = GameProgress.Stages;
        int unlocked = 0, latest = 0;
        for (int i = 0; i < stages.Length; i++) if (stages[i].milestone <= furthest) { unlocked++; latest = i; }

        OpenDialog("Where to start?");
        // A taller dialog than the rest: the heading and its rule move up, so the list and Back sit centred in the
        // panel's visible backing (which ends 30 px short of the panel's bottom edge).
        if (dialog.Find("Heading") is RectTransform heading) heading.anchoredPosition = new Vector2(heading.anchoredPosition.x, 14);
        if (dialog.Find("Gold Rule") is RectTransform rule) rule.anchoredPosition = new Vector2(rule.anchoredPosition.x, -86);
        var count = Label(dialog, "Unlocked", $"{unlocked} OF {stages.Length} STAGES UNLOCKED", 2, 94, 530, 26, 16, Gold);
        count.alignment = TextAnchor.MiddleLeft;

        const float Top = 126, ViewHeight = 440, ListWidth = 512, CardHeight = 80, Gap = 10;
        // the window onto the list
        var viewport = At(dialog, "Stage List", 0, Top, ListWidth, ViewHeight);
        viewport.gameObject.AddComponent<RectMask2D>();
        var hitArea = viewport.gameObject.AddComponent<Image>();
        hitArea.color = Color.clear; // (so the wheel and dragging work between the cards too)
        var content = NewRect(viewport, "Cards");
        content.anchorMin = new Vector2(0, 1);
        content.anchorMax = new Vector2(1, 1);
        content.pivot = new Vector2(.5f, 1);
        content.sizeDelta = new Vector2(0, stages.Length * (CardHeight + Gap) - Gap);
        content.anchoredPosition = Vector2.zero;

        var scroll = viewport.gameObject.AddComponent<ScrollRect>();
        scroll.content = content;
        scroll.viewport = viewport;
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 40;
        scroll.inertia = true;
        scroll.decelerationRate = .08f;

        // scrollbar down the right-hand side
        var barRect = At(dialog, "Scrollbar", ListWidth + 8, Top, 10, ViewHeight);
        var track = barRect.gameObject.AddComponent<Image>();
        StyleImage(track, new Color(.16f, .22f, .28f, .9f));
        var slide = Fill(barRect, "Sliding Area");
        var handle = Fill(slide, "Handle").gameObject.AddComponent<Image>();
        StyleImage(handle, Gold);
        var bar = barRect.gameObject.AddComponent<Scrollbar>();
        bar.handleRect = handle.rectTransform;
        bar.targetGraphic = handle;
        bar.direction = Scrollbar.Direction.BottomToTop;
        bar.navigation = new Navigation { mode = Navigation.Mode.None };
        bar.colors = new ColorBlock
        {
            normalColor = Color.white, highlightedColor = new Color(1f, .93f, .8f), pressedColor = new Color(.85f, .75f, .6f),
            selectedColor = Color.white, disabledColor = new Color(1, 1, 1, .3f), colorMultiplier = 1, fadeDuration = .1f,
        };
        scroll.verticalScrollbar = bar;
        scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;

        Button pick = null;
        for (int i = 0; i < stages.Length; i++)
        {
            var card = StageCard(content, stages[i], i, i * (CardHeight + Gap), CardHeight, stages[i].milestone <= furthest, i == latest,
                slot, scroll);
            if (i == latest) pick = card;
        }

        var back = MenuButton(dialog, "Back", 0, Top + ViewHeight + 16, 530, 52, false, StartNewGame);
        // the furthest stage reached is the likely pick: start with it in view
        float maxScroll = Mathf.Max(0, content.sizeDelta.y - ViewHeight);
        content.anchoredPosition = new Vector2(0, Mathf.Clamp(latest * (CardHeight + Gap) - (ViewHeight - CardHeight) * .5f, 0, maxScroll));
        Select(pick != null ? pick : back);
    }

    private Button StageCard(RectTransform content, GameProgress.Stage stage, int index, float y, float height, bool open, bool latest,
        int slot, ScrollRect scroll)
    {
        var rect = NewRect(content, open ? stage.name : "Locked stage");
        rect.anchorMin = new Vector2(0, 1);
        rect.anchorMax = new Vector2(1, 1);
        rect.pivot = new Vector2(.5f, 1);
        rect.anchoredPosition = new Vector2(0, -y);
        rect.sizeDelta = new Vector2(0, height);
        var image = rect.gameObject.AddComponent<Image>();
        StyleImage(image, Color.white);
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.colors = new ColorBlock
        {
            normalColor = Navy,
            highlightedColor = new Color(.20f, .31f, .40f),
            selectedColor = new Color(.18f, .28f, .37f),
            pressedColor = new Color(.11f, .18f, .25f),
            disabledColor = new Color(.06f, .09f, .13f, .8f),
            colorMultiplier = 1f,
            fadeDuration = .13f
        };
        button.interactable = open;
        button.onClick.AddListener(() => { if (!switching) { Click(); CreateGameIn(slot, index); } });
        var follow = rect.gameObject.AddComponent<KeepInView>();
        follow.scroll = scroll;

        // the stage number in a round badge
        var badge = At(rect, "Badge", 14, (height - 50) / 2, 50, 50).gameObject.AddComponent<Image>();
        StyleImage(badge, open ? Gold : new Color(.2f, .26f, .32f));
        badge.raycastTarget = false;
        var number = Label((RectTransform)badge.transform, "Number", open ? (index + 1).ToString() : "?", 0, 0, 50, 50, 24,
            open ? new Color(.10f, .14f, .17f) : Muted, serif);
        number.alignment = TextAnchor.MiddleCenter;

        var title = Label(rect, "Name", open ? stage.name : "Locked", 80, 8, 330, 32, 26, open ? Cream : Muted, serif);
        var line = Label(rect, "Blurb", open ? stage.blurb : "Reach this stage in a game to unlock it.", 81, 40, 410, 36, 16, // (room for two lines)
           
            open ? Muted : new Color(Muted.r, Muted.g, Muted.b, .6f));
        line.horizontalOverflow = HorizontalWrapMode.Wrap;
        TextFit.Shrink(title);
        TextFit.Shrink(line);
        if (latest && index > 0)
        {
            var tag = Label(rect, "Latest", "FURTHEST", 0, 14, 98, 22, 13, Gold);
            tag.rectTransform.anchorMin = tag.rectTransform.anchorMax = tag.rectTransform.pivot = new Vector2(1, 1);
            tag.rectTransform.anchoredPosition = new Vector2(-16, -14);
            tag.alignment = TextAnchor.MiddleRight;
        }
        return button;
    }

    // Scrolls its list so it's in view when it's selected (moving through the cards with the keys or a pad).
    private sealed class KeepInView : MonoBehaviour, ISelectHandler
    {
        public ScrollRect scroll;

        public void OnSelect(BaseEventData eventData)
        {
            if (scroll == null || eventData is PointerEventData) return;
            var content = scroll.content;
            var card = (RectTransform)transform;
            float viewHeight = scroll.viewport.rect.height;
            float top = -card.anchoredPosition.y, bottom = top + card.rect.height;
            float at = content.anchoredPosition.y;
            if (top < at + 6) at = top - 6;
            else if (bottom > at + viewHeight - 6) at = bottom - viewHeight + 6;
            float max = Mathf.Max(0, content.rect.height - viewHeight);
            scroll.StopMovement();
            content.anchoredPosition = new Vector2(content.anchoredPosition.x, Mathf.Clamp(at, 0, max));
        }
    }

    private void CreateGameIn(int slot, int stageIndex = 0)
    {
        activeSlot = slot;
        if (stageIndex <= 0)
        {
            Store(SlotKey(slot), spawnPosition, spawnRotation, 0, 0, false, Milestone.None, "Workshop");
            StartCoroutine(EnterWorkshop(null));
            return;
        }
        var stage = GameProgress.Stages[stageIndex];
        Vector3 at = stage.position;
        // onto the ground there (ignoring the player's own body, if there is one yet)
        float ground = float.NegativeInfinity;
        foreach (var hit in Physics.RaycastAll(at + Vector3.up * 1.5f, Vector3.down, 6f, ~0, QueryTriggerInteraction.Ignore))
            if (!(hit.collider is CharacterController) && hit.point.y > ground) ground = hit.point.y;
        if (ground > float.NegativeInfinity) at.y = ground + .05f;
        var rotation = Quaternion.Euler(0, stage.yaw, 0);
        Store(SlotKey(slot), at, rotation, 4f, 0, true, stage.milestone, GameProgress.PlaceOf(stage.milestone));
        var start = ReadSlot(slot);
        // (picking "Santa's Secret" plays the ending, though the slot itself holds the last round before it)
        start.milestone = (int)stage.milestone;
        start.position = at;
        start.rotation = rotation;
        StartCoroutine(EnterWorkshop(start));
    }

    private static void Select(Button button)
    {
        EventSystem.current?.SetSelectedGameObject(button.gameObject);
    }

    private void ClearDialog()
    {
        if (dialog != null)
        {
            dialog.gameObject.SetActive(false);
            Destroy(dialog.gameObject);
            dialog = null;
        }
        pauseHome = false;
    }

    private void OpenDialog(string heading)
    {
        menuCanvas.SetActive(true);
        main.gameObject.SetActive(false);
        settings.gameObject.SetActive(false);
        ClearDialog();
        dialog = Panel((RectTransform)menuCanvas.transform, heading, 590, 694);
        PanelBacking(dialog, new Color(.04f, .063f, .10f, .98f));
        TextFit.Shrink(Label(dialog, "Heading", heading, 0, 24, 530, 85, 52, Cream, serif));
        Rule(dialog, 0, 128, 530);
    }

    private Button Choice(string label, int row, Action action, int fontSize = 27, bool primary = false) =>
        MenuButton(dialog, label, 0, 160 + row * 80, 530, 64, primary, action, fontSize);

    private void ShowPause()
    {
        walker.SetControl(false);
        Time.timeScale = 0;
        OpenDialog("Paused");
        pauseHome = true;
        Select(Choice("Resume", 0, ResumeGame, primary: true));
        Choice("Save Game", 1, () => OpenSlots(true));
        Choice("Load Game", 2, () => OpenSlots(false)).interactable = HasSave();
        Choice("Settings", 3, () => SetSettingsOpen(true));
        Choice("Exit to Main Menu", 4, ConfirmExit);
    }

    private void ResumeGame()
    {
        ClearDialog();
        menuCanvas.SetActive(false);
        Time.timeScale = 1;
        walker.SetControl(true);
    }

    private void BackToMenu()
    {
        if (playing) ShowPause();
        else SetSettingsOpen(false);
    }

    private void ConfirmExit()
    {
        OpenDialog("Save before leaving?");
        // Playing on from an autosave: pick a slot to save into first.
        Select(Choice("Save and Exit", 0, () => { if (activeSlot > 0) WriteSlot(activeSlot, true); else OpenSlots(true, true); }, primary: true));
        Choice("Exit Without Saving", 1, ReturnToTitle);
        Choice("Cancel", 2, ShowPause);
    }

    // For the end of the story.
    internal static void BackToTitle() => FindAnyObjectByType<WorkshopTitleMenu>()?.ReturnToTitle();

    private void ReturnToTitle()
    {
        switching = true;
        Time.timeScale = 1;
        Cursor.lockState = CursorLockMode.None; // (the ending comes here straight from playing, with the mouse still captured)
        Cursor.visible = true;
        PlayerPrefs.Save();
        SceneManager.sceneLoaded += TitleLoaded;
        SceneManager.LoadScene(gameObject.scene.name);
    }

    private static void TitleLoaded(Scene scene, LoadSceneMode mode)
    {
        SceneManager.sceneLoaded -= TitleLoaded;
        OpenAtStartup();
    }

    private static string SlotKey(int slot) => SaveKey + ".Slot" + slot;
    private static string AutoKey(int index) => SaveKey + ".Auto" + index;

    private static Checkpoint ReadSlot(int slot) =>
        ReadKey(SlotKey(slot), slot == 1 ? PlayerPrefs.GetString(SaveKey, "") : "");

    private static Checkpoint ReadAuto(int index) => ReadKey(AutoKey(index), "");

    private static Checkpoint ReadKey(string key, string fallback)
    {
        string json = PlayerPrefs.GetString(key, fallback);
        if (string.IsNullOrEmpty(json)) return null;
        try
        {
            var save = JsonUtility.FromJson<Checkpoint>(json);
            if (save == null || save.version < 1 || save.version > SaveVersion) return null;
            if (save.version < 3) save.milestone = (int)(save.gateOpen ? Milestone.GateOpen : Milestone.None);
            if (save.version < 4 && save.milestone > (int)Milestone.FakeShard) save.milestone += 2; // already past the burrow
            if (save.version < 5 && save.milestone > (int)Milestone.SeventhShard) save.milestone += 2; // already past the clock
            if (save.version < 6 && save.milestone > (int)Milestone.StationReached) save.milestone += 1; // already past the thief
            if (save.milestone > (int)GameProgress.LastPlayable) // a save from the ending: back to the last round against G.
            {
                save.milestone = (int)GameProgress.LastPlayable;
                save.position = GrinchCave.Spawn(GameProgress.LastPlayable);
                save.rotation = Quaternion.Euler(0, GrinchCave.SpawnYaw, 0);
                save.place = GameProgress.PlaceOf(GameProgress.LastPlayable);
            }
            return save;
        }
        catch (ArgumentException) { return null; }
    }

    private static bool HasSave()
    {
        for (int i = 1; i <= SlotCount; i++)
            if (ReadSlot(i) != null) return true;
        for (int i = 1; i <= AutosaveCount; i++)
            if (ReadAuto(i) != null) return true;
        return false;
    }

    // "Fallen Logs  ·  12-07  10:31"
    private static string Summary(Checkpoint save)
    {
        if (save == null) return Loc.T("Empty");
        string when = save.savedAt ?? "";
        if (when.Length > 5 && when[4] == '-') when = when.Substring(5); // drop the year
        return $"{Loc.T(save.place ?? "Workshop")}  ·  {when}";
    }

    private void OpenSlots(bool saving, bool exitAfter = false)
    {
        if (saving) OpenSaveSlots(exitAfter);
        else OpenLoadSlots();
    }

    private void OpenSaveSlots(bool exitAfter)
    {
        OpenDialog("Save Game");
        Button first = null;
        for (int i = 1; i <= SlotCount; i++)
        {
            int slot = i;
            var save = ReadSlot(slot);
            var button = Choice($"Slot {slot}   ·   {Summary(save)}", i - 1, () =>
            {
                if (save == null) WriteSlot(slot, exitAfter);
                else
                {
                    OpenDialog($"Replace slot {slot}?");
                    Select(Choice("Replace Save", 0, () => WriteSlot(slot, exitAfter), primary: true));
                    Choice("Cancel", 1, () => OpenSlots(true, exitAfter));
                }
            }, 23);
            if (first == null) first = button;
        }
        Choice("Back", 4, exitAfter ? ConfirmExit : BackToMenu);
        Select(first);
    }

    // Manual slots on top, the three most recent autosaves below.
    private void OpenLoadSlots()
    {
        OpenDialog("Load Game");
        Button first = null;
        const float Row = 62, Height = 54;
        void Add(string label, float y, Checkpoint save, int slot)
        {
            var button = MenuButton(dialog, label, 0, y, 530, Height, false, () =>
            {
                activeSlot = slot;
                StartCoroutine(EnterWorkshop(save));
            }, 22);
            button.interactable = save != null;
            if (save == null) button.GetComponentInChildren<Text>().color = Muted;
            if (first == null && button.interactable) first = button;
        }
        for (int i = 1; i <= SlotCount; i++)
            Add($"Slot {i}   ·   {Summary(ReadSlot(i))}", 146 + (i - 1) * Row, ReadSlot(i), i);
        Label(dialog, "Autosaves", "AUTOSAVES", 2, 146 + SlotCount * Row + 4, 530, 30, 17, Gold);
        for (int i = 1; i <= AutosaveCount; i++)
            Add($"Auto   ·   {Summary(ReadAuto(i))}", 146 + SlotCount * Row + 40 + (i - 1) * Row, ReadAuto(i), 0);
        var back = MenuButton(dialog, "Back", 0, 146 + SlotCount * Row + 40 + AutosaveCount * Row + 14, 530, 58, false, BackToMenu);
        Select(first != null ? first : back);
    }

    private static void Store(string key, Vector3 position, Quaternion rotation, float pitch, int keyFragments, bool gateOpen,
        Milestone milestone, string place)
    {
        var save = new Checkpoint
        {
            version = SaveVersion, position = position, rotation = rotation,
            pitch = pitch, savedAt = DateTime.Now.ToString("yyyy-MM-dd  HH:mm"),
            keyFragments = keyFragments, gateOpen = gateOpen,
            milestone = (int)milestone, place = place
        };
        PlayerPrefs.SetString(key, JsonUtility.ToJson(save));
        PlayerPrefs.Save();
    }

    private void WriteSlot(int slot, bool exit)
    {
        var p = walker.transform.position;
        Store(SlotKey(slot), p, walker.transform.rotation, walker.Pitch,
            quest != null ? quest.FoundMask : 0, quest != null && quest.GateOpen, GameProgress.Reached, GameProgress.PlaceAt(p));
        activeSlot = slot;
        if (exit) ReturnToTitle();
        else
        {
            ShowPause();
            Label(dialog, "Saved", $"Saved to slot {slot}.", 0, 575, 530, 36, 21, Gold);
        }
    }

    // A milestone was reached: push the older autosaves down and write the new one on top.
    private void Autosave(Milestone milestone, Vector3 position, float yaw)
    {
        if (!playing || walker == null) return;
        for (int i = AutosaveCount; i > 1; i--)
        {
            string older = PlayerPrefs.GetString(AutoKey(i - 1), "");
            if (string.IsNullOrEmpty(older)) PlayerPrefs.DeleteKey(AutoKey(i));
            else PlayerPrefs.SetString(AutoKey(i), older);
        }
        Store(AutoKey(1), position, Quaternion.Euler(0, yaw, 0), 4f,
            quest != null ? quest.FoundMask : 0, quest != null && quest.GateOpen, milestone, GameProgress.PlaceOf(milestone));
        if (autosaveShow != null) StopCoroutine(autosaveShow);
        autosaveShow = StartCoroutine(ShowAutosaveBadge());
    }

    private void BuildAutosaveBadge()
    {
        var canvasGo = new GameObject("Autosave Badge", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));
        canvasGo.transform.SetParent(transform, false);
        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32;
        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1600, 900);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        autosaveBadge = canvasGo.GetComponent<CanvasGroup>();
        autosaveBadge.alpha = 0;
        autosaveBadge.blocksRaycasts = false;

        var box = NewRect((RectTransform)canvasGo.transform, "Badge");
        box.anchorMin = box.anchorMax = box.pivot = new Vector2(1, 0);
        box.anchoredPosition = new Vector2(-36, 34);
        box.sizeDelta = new Vector2(236, 52);
        var back = box.gameObject.AddComponent<Image>();
        StyleImage(back, new Color(.035f, .059f, .10f, .82f));
        back.raycastTarget = false;
        autosaveIcon = At(box, "Star", 22, 17, 18, 18);
        autosaveIcon.pivot = new Vector2(.5f, .5f);
        autosaveIcon.anchoredPosition = new Vector2(31, -26);
        var icon = autosaveIcon.gameObject.AddComponent<Image>();
        icon.color = Gold;
        icon.raycastTarget = false;
        autosaveText = Label(box, "Text", "Saving...", 56, 0, 170, 52, 21, Cream);
        TextFit.Hug(autosaveText, box, 56 + 20);
    }

    private IEnumerator ShowAutosaveBadge()
    {
        if (autosaveBadge == null) BuildAutosaveBadge();
        autosaveText.text = Loc.T("Saving...");
        float shown = 2.4f;
        for (float t = 0; t < shown; t += Time.unscaledDeltaTime)
        {
            float fadeIn = Mathf.Clamp01(t / .25f), fadeOut = Mathf.Clamp01((shown - t) / .45f);
            autosaveBadge.alpha = Mathf.Min(fadeIn, fadeOut);
            autosaveIcon.localRotation = Quaternion.Euler(0, 0, 45 + t * 220);
            if (t > 1.1f) autosaveText.text = Loc.T("Game saved");
            yield return null;
        }
        autosaveBadge.alpha = 0;
        autosaveShow = null;
    }
}
