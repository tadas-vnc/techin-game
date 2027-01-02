using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// A browser unpacks sounds in its own time, and a sound played before that is late or cut short. So there, all of them
// are made ready while you're at the title. (Everywhere else a sound is ready the moment it's asked for.)
internal static class SoundBank
{
    private static List<AudioClip> clips; // (kept, so none of them is unloaded again)

    public static void Prepare()
    {
        if (clips != null || Application.platform != RuntimePlatform.WebGLPlayer) return;
        clips = new List<AudioClip>();
        foreach (var clip in Resources.LoadAll<AudioClip>(""))
        {
            if (clip.loadType == AudioClipLoadType.Streaming) continue; // (the long music plays as it arrives)
            clips.Add(clip);
            clip.LoadAudioData();
        }
    }

    // Waits for the last of them, though not for ever: the game can do without a sound.
    public static IEnumerator Ready()
    {
        if (clips == null) yield break;
        for (float t = 0; t < 20 && clips.Exists(c => c.loadState == AudioDataLoadState.Loading); t += Time.unscaledDeltaTime) yield return null;
    }
}
