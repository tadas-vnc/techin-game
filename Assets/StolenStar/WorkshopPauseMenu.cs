using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

internal sealed partial class WorkshopTitleMenu
{
    private const int SlotCount = 3;
    private WorkshopWalker walker;
    private RectTransform dialog;
    private bool pauseHome;
    private int activeSlot;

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
            var choice = Choice($"Slot {slot}   ·   {ReadSlot(slot).savedAt ?? "Workshop"}", i - 1, () =>
            {
                OpenDialog($"Replace slot {slot}?");
                Select(Choice("Cancel", 0, StartNewGame));
                Choice("Replace and Start", 1, () => CreateGameIn(slot));
            });
            if (i == 1) Select(choice);
        }
        Choice("Back", 4, BackToMenu);
    }

    private void CreateGameIn(int slot)
    {
        activeSlot = slot;
        Store(slot, spawnPosition, spawnRotation, 0);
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

    private Button Choice(string label, int row, Action action, bool primary = false) =>
        MenuButton(dialog, label, 0, 160 + row * 80, 530, 64, primary, action);

    private void ShowPause()
    {
        walker.SetControl(false);
        Time.timeScale = 0;
        OpenDialog("Paused");
        pauseHome = true;
        Select(Choice("Resume", 0, ResumeGame, true));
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
        Select(Choice("Save and Exit", 0, () => WriteSlot(activeSlot, true), true));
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

    private static Checkpoint ReadSlot(int slot)
    {
        string json = PlayerPrefs.GetString(SlotKey(slot), slot == 1 ? PlayerPrefs.GetString(SaveKey, "") : "");
        if (string.IsNullOrEmpty(json)) return null;
        try
        {
            var save = JsonUtility.FromJson<Checkpoint>(json);
            return save != null && (save.version == 1 || save.version == 2) ? save : null;
        }
        catch (ArgumentException) { return null; }
    }

    private static bool HasSave()
    {
        for (int i = 1; i <= SlotCount; i++)
            if (ReadSlot(i) != null) return true;
        return false;
    }

    private void OpenSlots(bool saving)
    {
        OpenDialog(saving ? "Save Game" : "Load Game");
        Button first = null;
        for (int i = 1; i <= SlotCount; i++)
        {
            int slot = i;
            var save = ReadSlot(slot);
            string summary = save == null ? "Empty" : save.savedAt ?? "Workshop";
            var button = Choice($"Slot {slot}   ·   {summary}", i - 1, () =>
            {
                if (!saving)
                {
                    activeSlot = slot;
                    StartCoroutine(EnterWorkshop(save));
                }
                else if (save == null) WriteSlot(slot, false);
                else
                {
                    OpenDialog($"Replace slot {slot}?");
                    Select(Choice("Replace Save", 0, () => WriteSlot(slot, false), true));
                    Choice("Cancel", 1, () => OpenSlots(true));
                }
            });
            button.interactable = saving || save != null;
            if (first == null && button.interactable) first = button;
        }
        var back = Choice("Back", 4, BackToMenu);
        Select(first != null ? first : back);
    }

    private static void Store(int slot, Vector3 position, Quaternion rotation, float pitch, int keyFragments = 0, bool gateOpen = false)
    {
        var save = new Checkpoint
        {
            version = 2, position = position, rotation = rotation,
            pitch = pitch, savedAt = DateTime.Now.ToString("yyyy-MM-dd  HH:mm"),
            keyFragments = keyFragments, gateOpen = gateOpen
        };
        PlayerPrefs.SetString(SlotKey(slot), JsonUtility.ToJson(save));
        PlayerPrefs.Save();
    }

    private void WriteSlot(int slot, bool exit)
    {
        Store(slot, walker.transform.position, walker.transform.rotation, walker.Pitch,
            quest != null ? quest.FoundMask : 0, quest != null && quest.GateOpen);
        activeSlot = slot;
        if (exit) ReturnToTitle();
        else
        {
            ShowPause();
            Label(dialog, "Saved", $"Saved to slot {slot}.", 0, 575, 530, 36, 21, Gold);
        }
    }
}
