using System;
using UnityEngine;

// The game's three typefaces. On a computer that has them, the ones it was designed with; anywhere else (a browser can't
// see the player's fonts, and not every computer has Windows' ones) free look-alikes that come with the game.
internal static class GameFonts
{
    private static Font serif, sans, hand;

    public static Font Serif => serif != null ? serif : serif = Pick("Gelasio", 80, "Georgia", "Liberation Serif", "Times New Roman");
    public static Font Hand => hand != null ? hand : hand = Pick("PatrickHand", 60, "Ink Free", "Segoe Print", "Comic Sans MS");
    public static Font Sans => sans != null ? sans : sans = Browser ? Ours("Arimo") : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

    private static bool Browser => Application.platform == RuntimePlatform.WebGLPlayer;

    private static Font Pick(string ours, int size, params string[] system)
    {
        if (!Browser)
        {
            var installed = Font.GetOSInstalledFontNames();
            if (Array.Exists(system, name => Array.IndexOf(installed, name) >= 0)) return Font.CreateDynamicFontFromOSFont(system, size);
        }
        return Ours(ours);
    }

    private static Font Ours(string name)
    {
        var font = Resources.Load<Font>("Fonts/" + name);
        return font != null ? font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
    }
}
