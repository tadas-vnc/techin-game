using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// The language choice: asked once on the very first launch, and changeable from Settings.
// At the title screen the menus are simply rebuilt in the new language. Mid-game the world (G.'s notes, the signs)
// is already built, so the game saves where you stand, reloads the scene and carries straight on from there.
internal sealed partial class WorkshopTitleMenu
{
    private const string LanguageReloadKey = "StolenStar.LanguageReload";
    private static int reloadSlot;

    private static readonly (Language language, string name)[] Languages =
    {
        (Language.English, "English"),
        (Language.Lithuanian, "Lietuvių"),
    };

    // Called at the end of Show(): carry on after a language reload, or ask for a language on the first launch.
    private void AfterShow()
    {
        if (ReadKey(LanguageReloadKey, "") is Checkpoint resume)
        {
            PlayerPrefs.DeleteKey(LanguageReloadKey);
            PlayerPrefs.Save();
            activeSlot = reloadSlot;
            StartCoroutine(ResumeAfterReload(resume));
            return;
        }
        PlayerPrefs.DeleteKey(LanguageReloadKey);
        if (!Loc.Chosen) ShowLanguagePicker();
    }

    private IEnumerator ResumeAfterReload(Checkpoint resume)
    {
        yield return EnterWorkshop(resume);
        ShowPause();
        SetSettingsOpen(true);
    }

    private void ShowLanguagePicker()
    {
        OpenDialog("Language  ·  Kalba");
        for (int i = 0; i < Languages.Length; i++)
        {
            var language = Languages[i].language;
            var button = Choice(Languages[i].name, i, () =>
            {
                Loc.Set(language);
                StartCoroutine(RebuildMenu(false));
            }, primary: i == 0);
            if (i == 0) Select(button);
        }
    }

    // The row in Settings: one button per language, the current one lit up.
    private void LanguageRow(RectTransform parent, float y)
    {
        Label(parent, "Language", "Language", 0, y, 420, 30, 25, Cream);
        const float Width = 278, Gap = 14;
        for (int i = 0; i < Languages.Length; i++)
        {
            var language = Languages[i].language;
            bool active = Loc.Current == language;
            var button = MenuButton(parent, Languages[i].name, i * (Width + Gap), y + 38, Width, 56, active, () => ChangeLanguage(language), 24);
            // (a button's label goes through Loc.T, but language names stay in their own language)
            button.GetComponentInChildren<Text>().text = Languages[i].name;
        }
    }

    private void ChangeLanguage(Language language)
    {
        if (language == Loc.Current) return;
        Loc.Set(language);
        if (playing && walker != null) ReloadInLanguage();
        else StartCoroutine(RebuildMenu(true));
    }

    // (on the next frame: the click that asked for it is still being handled by the menu's own event system)
    private IEnumerator RebuildMenu(bool openSettings)
    {
        switching = true;
        yield return null;
        dialog = null;
        DestroyImmediate(menuCanvas);
        CreateUI();
        switching = false;
        SetSettingsOpen(openSettings);
    }

    private void ReloadInLanguage()
    {
        var p = walker.transform.position;
        Store(LanguageReloadKey, p, walker.transform.rotation, walker.Pitch,
            quest != null ? quest.FoundMask : 0, quest != null && quest.GateOpen, GameProgress.Reached, GameProgress.PlaceAt(p));
        reloadSlot = activeSlot;
        switching = true;
        Time.timeScale = 1;
        SceneManager.sceneLoaded += TitleLoaded;
        SceneManager.LoadScene(gameObject.scene.name);
    }
}
