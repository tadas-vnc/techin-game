using System;
using UnityEngine;

// How far along the journey the player is. Each milestone is reached once, in order; reaching a new
// one autosaves (the title menu listens) and moves the objective on.
internal enum Milestone
{
    None = 0,
    GateOpen = 1,     // the Firwood gate is unlocked
    FallenLogs = 2,   // arrived at the fallen-log course
    LogsCleared = 3,  // made it past the last log
    FirstShard = 4,   // picked up the first star shard (the frozen lake lies ahead)
    LakeCrossed = 5,  // reached the far shore of the frozen lake
    CaveEntered = 6,  // stepped into the Icicle Cave
    CaveCrossed = 7,  // leapt the last ledge over the cave chasm
    SecondShard = 8,  // picked up the shard at the end of the Icicle Cave (the icefall shatters)
    MazeEntered = 9,  // reached the bottom of the descent: the Muddle Maze
    MazeSolved = 10,  // found the way out of the maze
    ClimbStarted = 11, // started up the Gauntlet, the climb out of the caves
    ClimbTopped = 12,  // made the last ledge of the Gauntlet
    FakeShard = 13,    // grabbed the "shard" by the cave mouth... and got coal and a note from G.
    BatsEntered = 14,  // took G.'s torch from its bracket inside Batwing Burrow, the dark tunnel behind the side door
    BatsCleared = 15,  // made it through Batwing Burrow before the torch went out
    BlizzardHit = 16,  // stepped out onto Frostbite Path just as G.'s blizzard froze the snow beside it
    PathCrossed = 17,  // made it to the far end of Frostbite Path
    ThirdShard = 18,   // picked up the shard at the end of Frostbite Path
    SmokeEntered = 19, // stepped into Smog Hollow, where G.'s smoke machines are
    SmokeCleared = 20, // got past the machines at the far end of Smog Hollow
}

internal static class GameProgress
{
    public const int ShardTotal = 12;

    public static Milestone Reached { get; private set; }

    // Raised for every newly reached milestone, with the spot a reload should put the player.
    public static event Action<Milestone, Vector3, float> Autosave;
    // Raised whenever the milestone changes (also on load), so objectives can refresh.
    public static event Action Changed;

    public static bool Has(Milestone m) => Reached >= m;

    public static int Shards => Reached >= Milestone.ThirdShard ? 3 : Reached >= Milestone.SecondShard ? 2 : Reached >= Milestone.FirstShard ? 1 : 0;

    // True while Changed is being raised for a loaded save (nothing was just achieved).
    public static bool Restoring { get; private set; }

    public static void Restore(Milestone m)
    {
        Reached = m;
        Restoring = true;
        try { Changed?.Invoke(); }
        finally { Restoring = false; }
    }

    public static void Reach(Milestone m, Vector3 position, float yaw)
    {
        if (m <= Reached) return;
        Reached = m;
        Changed?.Invoke();
        Autosave?.Invoke(m, position, yaw);
    }

    // Label for an autosave made at a milestone.
    public static string PlaceOf(Milestone m) => m switch
    {
        Milestone.GateOpen => "Firwood Gate",
        Milestone.FallenLogs => "Fallen Logs",
        Milestone.LogsCleared => "Past the Fallen Logs",
        Milestone.FirstShard => "Frozen Lake Shore",
        Milestone.LakeCrossed => "Across the Frozen Lake",
        Milestone.CaveEntered => "Icicle Cave",
        Milestone.CaveCrossed => "Across the Cave Chasm",
        Milestone.SecondShard => "Icicle Cave Shard",
        Milestone.MazeEntered => "Muddle Maze",
        Milestone.MazeSolved => "Past the Muddle Maze",
        Milestone.ClimbStarted => "The Gauntlet",
        Milestone.ClimbTopped => "Top of the Gauntlet",
        Milestone.FakeShard => "Mouth of the Gauntlet",
        Milestone.BatsEntered => "Batwing Burrow",
        Milestone.BatsCleared => "End of Batwing Burrow",
        Milestone.BlizzardHit => "Frostbite Path",
        Milestone.PathCrossed => "End of Frostbite Path",
        Milestone.ThirdShard => "Frostbite Path Shard",
        Milestone.SmokeEntered => "Smog Hollow",
        Milestone.SmokeCleared => "Past Smog Hollow",
        _ => "Workshop",
    };

    // Label for a manual save, from where the player stands.
    public static string PlaceAt(Vector3 p)
    {
        if (BatBurrow.InTunnel(p)) return BatBurrow.Along(p, out _, out _) > BatBurrow.Length - 8f ? "End of Batwing Burrow" : "Batwing Burrow";
        if (p.x > -232.5f && p.x < -165f && p.z > 7f && p.y > .5f) return p.x > -177.5f ? "Past Smog Hollow" : "Smog Hollow";
        if (p.x < -228f && p.x > -282f && p.z > -3f && p.y > .5f) return p.x > -237f ? "End of Frostbite Path" : "Frostbite Path";
        if (p.x > -13f) return "Workshop";
        if (p.x > -28.8f) return "Firwood Trail";
        if (p.x > -84f) return "Fallen Logs";
        if (p.x > -90.5f) return "Rocky Pass";
        if (p.x > -127f) return "Frozen Lake";
        if (p.x > -136.4f) return "Across the Frozen Lake";
        if (p.x > -152f) return "Icicle Cave";
        if (p.x > -176f) return "Cave Chasm";
        if (p.x > -193.3f) return "Across the Cave Chasm";
        if (p.x > -205f) return "Cave Descent";
        if (p.x > -232f) return "Muddle Maze";
        if (p.x > -238.5f) return "Past the Muddle Maze";
        if (p.x > -281.5f) return "The Gauntlet";
        return "Top of the Gauntlet";
    }
}
