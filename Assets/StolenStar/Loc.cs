using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

internal enum Language { English, Lithuanian }

// The game's text is written in English in the code; Loc.T turns it into the chosen language where it reaches the
// screen (dialogue boxes, G.'s notes, signs, captions, the HUD and the menus). Translations live in LocLithuanian.cs,
// keyed by the exact English text. A key with {0}, {1}... also matches text built around changing parts
// ("Slot {0}   ·   {1}"); those parts are translated in turn, so place names inside a line come out right too.
internal static partial class Loc
{
    private const string Key = "StolenStar.Language";
    private static Language? current;
    private static Dictionary<string, string> exact;
    private static List<(Regex match, string format)> patterns;
    private static readonly Dictionary<string, string> cache = new();
    // English text that reached the screen with no translation (for finding gaps while testing).
    internal static readonly HashSet<string> Missing = new();

    // Has the player picked a language yet? (The title screen asks on the very first launch.)
    public static bool Chosen => PlayerPrefs.HasKey(Key);

    public static Language Current
    {
        get
        {
            current ??= PlayerPrefs.GetString(Key, "en") == "lt" ? Language.Lithuanian : Language.English;
            return current.Value;
        }
    }

    public static bool Lithuanian => Current == Language.Lithuanian;

    public static void Set(Language language)
    {
        current = language;
        PlayerPrefs.SetString(Key, language == Language.Lithuanian ? "lt" : "en");
        PlayerPrefs.Save();
        cache.Clear();
    }

    // Lines that name a key or the mouse, as they are on a touch screen.
    private static readonly Dictionary<string, string> ByTouch = new()
    {
        ["Use W A S D to move"] = "Push the stick on the left to walk",
        ["Move the mouse to look around"] = "Drag on the right side to look around",
        ["Press Space to jump"] = "Tap the arrow button to jump",
        ["Hold Shift while moving to sprint"] = "Push the stick out past its ring to sprint",
        ["E  /  Esc   close"] = "Tap to close",
        ["E   close"] = "Tap to close",
        ["E   turn over  /  close"] = "Tap to turn over  /  close",
        ["E   back to the title"] = "Tap to go back to the title",
        ["E / click  >"] = "Tap  >",
        ["Pick an answer: 1 / 2 / 3, or click"] = "Tap an answer",
        ["SPACE to jump the gaps. A and D for the points."] = "JUMP the gaps. LEFT and RIGHT for the points.",
        ["One beam of light, six crystal mirrors and G.'s ice door. E turns a mirror."] = "One beam of light, six crystal mirrors and G.'s ice door. The hand button turns a mirror.",
        ["GAP! SPACE TO JUMP"] = "GAP! JUMP!",
        ["POINTS AHEAD: A / D"] = "POINTS: LEFT / RIGHT",
        ["SPACE jump   ·   W / S faster / slower   ·   A / D points"] = "Stick: up / down faster / slower   ·   left / right points",
        ["E / SPACE  stop the hand   ·   Esc  step back"] = "Tap to stop the hand",
        ["A / D  change lane   ·   SPACE  jump   ·   S  slide"] = "Swipe:  left / right  change lane   ·   up  jump   ·   down  slide",
        ["Hold E by the fire to melt the door. But standing still is just what Max likes..."] = "Hold the hand button by the fire to melt the door. But standing still is just what Max likes...",
    };

    public static string T(string english)
    {
        if (string.IsNullOrEmpty(english)) return english;
        if (TouchControls.On && ByTouch.TryGetValue(english, out var touch)) english = touch;
        if (!Lithuanian) return english;
        if (cache.TryGetValue(english, out var known)) return known;
        Build();
        string result = null;
        if (exact.TryGetValue(english, out var direct)) result = direct;
        else
        {
            foreach (var (match, format) in patterns)
            {
                var m = match.Match(english);
                if (!m.Success) continue;
                var args = new object[m.Groups.Count - 1];
                for (int i = 1; i < m.Groups.Count; i++) args[i - 1] = T(m.Groups[i].Value);
                result = string.Format(format, args);
                break;
            }
        }
        if (result == null)
        {
            result = english;
            if (Regex.IsMatch(english, "[A-Za-z]{2}")) Missing.Add(english);
        }
        if (cache.Count > 4000) cache.Clear();
        cache[english] = result;
        return result;
    }

    // Formats an English template, then translates the whole line (so the template's own translation is used).
    public static string F(string english, params object[] args) => T(string.Format(english, args));

    private static void Build()
    {
        if (exact != null) return;
        exact = new Dictionary<string, string>();
        patterns = new List<(Regex, string)>();
        var keyed = new List<(string key, string value)>();
        for (int i = 0; i + 1 < LithuanianText.Length; i += 2)
        {
            string key = LithuanianText[i], value = LithuanianText[i + 1];
            if (Regex.IsMatch(key, @"\{\d\}")) keyed.Add((key, value));
            else exact[key] = value;
        }
        // the most specific templates (the most fixed text) are tried first
        keyed.Sort((a, b) => Regex.Replace(b.key, @"\{\d\}", "").Length.CompareTo(Regex.Replace(a.key, @"\{\d\}", "").Length));
        foreach (var (key, value) in keyed)
        {
            // each {n} becomes a capture; the captures come back in {0}, {1}... order of the English key
            var order = new List<int>();
            string body = Regex.Replace(Regex.Escape(key), @"\\\{(\d)\}", m => { order.Add(m.Groups[1].Value[0] - '0'); return "(.+?)"; });
            // reorder the value's placeholders to the order the captures appear in
            string format = Regex.Replace(value, @"\{(\d)\}", m => "{" + order.IndexOf(m.Groups[1].Value[0] - '0') + "}");
            patterns.Add((new Regex("^" + body + "$", RegexOptions.Singleline), format));
        }
    }
}
