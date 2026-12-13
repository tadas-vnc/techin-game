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
    private const int SaveVersion = 4; // 4: Batwing Burrow's two milestones went in after FakeShard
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
            CreateGameIn(slot);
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
                Choice("Replace and Start", 1, () => CreateGameIn(slot));
            }, 23);
            if (i == 1) Select(choice);
        }
        Choice("Back", 4, BackToMenu);
    }

    private void CreateGameIn(int slot)
    {
        activeSlot = slot;
        Store(SlotKey(slot), spawnPosition, spawnRotation, 0, 0, false, Milestone.None, "Workshop");
        StartCoroutine(EnterWorkshop(null));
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
        Label(dialog, "Heading", heading, 0, 24, 555, 85, 52, Cream, serif);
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

    private void ReturnToTitle()
    {
        switching = true;
        Time.timeScale = 1;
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
        if (save == null) return "Empty";
        string when = save.savedAt ?? "";
        if (when.Length > 5 && when[4] == '-') when = when.Substring(5); // drop the year
        return $"{save.place ?? "Workshop"}  ·  {when}";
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
    }

    private IEnumerator ShowAutosaveBadge()
    {
        if (autosaveBadge == null) BuildAutosaveBadge();
        autosaveText.text = "Saving...";
        float shown = 2.4f;
        for (float t = 0; t < shown; t += Time.unscaledDeltaTime)
        {
            float fadeIn = Mathf.Clamp01(t / .25f), fadeOut = Mathf.Clamp01((shown - t) / .45f);
            autosaveBadge.alpha = Mathf.Min(fadeIn, fadeOut);
            autosaveIcon.localRotation = Quaternion.Euler(0, 0, 45 + t * 220);
            if (t > 1.1f) autosaveText.text = "Game saved";
            yield return null;
        }
        autosaveBadge.alpha = 0;
        autosaveShow = null;
    }
}
