using System.Runtime.InteropServices;
using UnityEngine;

// Holds the mouse while you're playing and lets go of it for the menus. In a browser it isn't ours to hold: Esc always
// lets go (and the game never hears that key), it's only given on a click or a key press, and not at all for a second
// after Esc. So there the page itself keeps asking for it (Assets/WebGLTemplates/StolenStar/index.html), and says
// "click to look around" if it has to wait. The browser's fullscreen mode works much the same way.
internal static class MouseGrab
{
    public static bool Wanted { get; private set; }

    public static void Set(bool hold)
    {
        Wanted = hold;
#if UNITY_WEBGL && !UNITY_EDITOR
        StolenStarMouseWant(hold && !TouchControls.On ? 1 : 0, Loc.T("Click to look around"));
        if (hold) return; // (Unity hears of it when the page has got it: see JustLost)
#endif
        hold &= !TouchControls.On;
        Cursor.lockState = hold ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !hold;
    }

    // At the click that starts a game: the opening runs for longer than a browser remembers that click.
    public static void Early()
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        Set(true);
#endif
    }

    // Every frame: true when the browser has just let go of the mouse in the middle of the game.
    public static bool JustLost()
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        if (Wanted && !TouchControls.On && StolenStarMouseHeld() != 0 && Cursor.lockState != CursorLockMode.Locked)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
        return StolenStarMouseLost() != 0;
#else
        return false;
#endif
    }

    // ---------- fullscreen, in a browser ----------

    public static bool CanFullscreen
    {
        get
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return StolenStarCanFullscreen() != 0;
#else
            return false;
#endif
        }
    }

    // (stays on while Esc has paused the game: a browser leaves fullscreen on that key too, and Resume goes back to it)
    public static bool Fullscreen
    {
        get
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return StolenStarIsFullscreen() != 0;
#else
            return false;
#endif
        }
        set
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            StolenStarFullscreen(value ? 1 : 0);
#endif
        }
    }

#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")] private static extern void StolenStarMouseWant(int hold, string hint);
    [DllImport("__Internal")] private static extern int StolenStarMouseHeld();
    [DllImport("__Internal")] private static extern int StolenStarMouseLost();
    [DllImport("__Internal")] private static extern int StolenStarCanFullscreen();
    [DllImport("__Internal")] private static extern int StolenStarIsFullscreen();
    [DllImport("__Internal")] private static extern void StolenStarFullscreen(int on);
#endif
}
