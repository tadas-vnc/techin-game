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
    ForestEntered = 21, // walked into Needlewood, the cursed spruce wood, and G. showed up with his coal
    FourthShard = 22,   // picked up the shard at the far end of Needlewood (G. fled, and his ice gate shattered)
    FloesCrossed = 23,  // hopped the drifting floes all the way up Shatterwater to its north shore (no shard there)
    TreesLit = 24,      // repeated G.'s Christmas-light pattern six long in Twinkle Glade: his gate north opened
    PostEntered = 25,   // walked through G.'s gate into Penguin Post, where four penguins guard the fifth shard
    PresentsFound = 26, // hopped across Tinsel Creek to G.'s present stash (the checkpoint for the heavy trip back)
    PresentsGiven = 27, // got G.'s presents to the penguins before they grew too heavy: the penguins stepped aside
    FifthShard = 28,    // took the shard from the penguins' pen
    TunnelsEntered = 29, // climbed down G.'s hatch, under where the penguins' shard was, into his old tunnels (Undertunnels.cs)
    GrottoEntered = 30,  // walked into the Crystal Grotto
    GrottoLit = 31,      // led the beam of light to the lock crystal: G.'s ice door burst
    SixthShard = 32,     // took the shard behind the ice door
    HollowEntered = 33,  // crept into Snore Hollow, where Mumbles the yeti sleeps
    SeventhShard = 34,   // lifted the shard out of Mumbles' lap
    ClockFixed = 35,     // stopped G.'s cursed alarm clock at midnight (it made the hollow run at double speed)
    PhotoFound = 36,     // found the fifty-year-old photo of G. and Santa in its drawer: the hollow's gate opened
    StationReached = 37, // reached the station of G.'s Express, the old mine line
    ShardStolen = 38,    // reached for the shard at the last stop, and a shadow snatched it: after him!
    EighthShard = 39,    // caught the thief (one of Santa's own elves) and took the shard back
    MountainReached = 40, // rode the old lift up to daylight, at the foot of Icy Mountain
    SlopeStarted = 41,   // set off up Icy Mountain, and G. tipped his box of ornaments over (Bauble Slope)
    SlopeClimbed = 42,   // made it up to the ledge outside G.'s cave (he froze the door shut, and dropped a shard)
    NinthShard = 43,     // picked up the shard G. dropped on his doorstep
    TenthShard = 44,     // took the shard half way along the Howling Ledge
    SticksFound = 45,    // got the sticks and G.'s lighter at the end of the ledge
    GateMelted = 46,     // lit a campfire by G.'s door and fanned it until the ice was gone
    LairEntered = 47,    // stepped into G.'s cave (GrinchCave.cs)
    EleventhShard = 48,  // pulled the shard out of the heart of G.'s Unwrapping Machine
    PhotoShown = 49,     // got close enough to show G. the old photo, and he looked away
    PhotoShownTwice = 50, // ...and a second time
    TwelfthShard = 51,   // he took the photo, and handed over the last shard
    ChristmasSaved = 52, // the star shines again: the end
}

internal static class GameProgress
{
    public const int ShardTotal = 12;

    public static Milestone Reached { get; private set; }

    // Raised for every newly reached milestone, with the spot a reload should put the player.
    public static event Action<Milestone, Vector3, float> Autosave;
    // Raised whenever the milestone changes (also on load), so objectives can refresh.
    public static event Action Changed;

    // The last milestone with any playing left after it. From the twelfth shard on it's all ending, so nothing past
    // here is saved: the newest save stays the last round against G.
    public const Milestone LastPlayable = Milestone.PhotoShownTwice;

    public static bool Has(Milestone m) => Reached >= m;

    public static int Shards => Reached >= Milestone.TwelfthShard ? 12 : Reached >= Milestone.EleventhShard ? 11 : Reached >= Milestone.TenthShard ? 10 : Reached >= Milestone.NinthShard ? 9 : Reached >= Milestone.EighthShard ? 8 : Reached >= Milestone.SeventhShard ? 7 : Reached >= Milestone.SixthShard ? 6 : Reached >= Milestone.FifthShard ? 5 : Reached >= Milestone.FourthShard ? 4 : Reached >= Milestone.ThirdShard ? 3 : Reached >= Milestone.SecondShard ? 2 : Reached >= Milestone.FirstShard ? 1 : 0;

    // True while Changed is being raised for a loaded save (nothing was just achieved).
    public static bool Restoring { get; private set; }

    // ---------- stage select ----------
    // The furthest milestone ever reached on this machine, in any save: New Game can start at any stage up to it.

    private const string FurthestKey = "StolenStar.FurthestMilestone";

    private const string FurthestOrderKey = "StolenStar.FurthestOrder"; // 1: the clock's two milestones went in after SeventhShard; 2: ShardStolen went in after StationReached

    public static Milestone Furthest
    {
        get
        {
            int f = PlayerPrefs.GetInt(FurthestKey, 0);
            int order = PlayerPrefs.GetInt(FurthestOrderKey, 0);
            if (order >= 2) return (Milestone)f;
            if (order < 1 && f > (int)Milestone.SeventhShard) f += 2;
            if (f > (int)Milestone.StationReached) f += 1;
            PlayerPrefs.SetInt(FurthestKey, f);
            PlayerPrefs.SetInt(FurthestOrderKey, 2);
            return (Milestone)f;
        }
    }

    public static void NoteFurthest(Milestone m)
    {
        if (m <= Furthest) return;
        PlayerPrefs.SetInt(FurthestKey, (int)m);
        PlayerPrefs.Save();
    }

    // Where each stage starts: unlocked once its milestone has been reached, and a game started there begins
    // with that milestone (as if loaded from its autosave). The first one is a plain new game.
    internal readonly struct Stage
    {
        public readonly string name;
        public readonly Milestone milestone;
        public readonly Vector3 position;   // (snapped down onto the ground when used)
        public readonly float yaw;
        public readonly string blurb;       // one line for the stage list
        public Stage(string name, Milestone milestone, Vector3 position, float yaw, string blurb)
        {
            this.name = name; this.milestone = milestone; this.position = position; this.yaw = yaw; this.blurb = blurb;
        }
    }

    public static readonly Stage[] Stages =
    {
        new("Santa's Workshop", Milestone.None, Vector3.zero, 0, "The very beginning: G.'s letter and the tutorial."),
        new("Firwood Trail", Milestone.GateOpen, new Vector3(-15.5f, .05f, .5f), -105f, "Through the open gate and into the firs."),
        new("Fallen Logs", Milestone.FallenLogs, new Vector3(-30f, .05f, -6f), -90f, "Hop the fallen logs along the trail."),
        new("Frozen Lake", Milestone.FirstShard, new Vector3(-89.9f, .05f, -6f), -90f, "Cross the ice before it cracks under you."),
        new("Icicle Cave", Milestone.CaveEntered, new Vector3(-138.2f, .05f, -6f), -90f, "Leap the chasm under the falling icicles."),
        new("Muddle Maze", Milestone.MazeEntered, new Vector3(-206.6f, -4.95f, -6f), -90f, "G.'s signs turn everything back to front."),
        new("The Gauntlet", Milestone.ClimbStarted, new Vector3(-239.3f, -4.95f, -15f), -90f, "The long climb up out of the caves."),
        new("Batwing Burrow", Milestone.FakeShard, new Vector3(-286.3f, 1f, -15f), -90f, "One torch, a dark tunnel and a lot of bats."),
        new("Frostbite Path", Milestone.BatsCleared, new Vector3(-280.28f, 3.28f, -2.69f), 3f, "G.'s blizzard freezes the snow beside the path."),
        new("Smog Hollow", Milestone.SmokeEntered, new Vector3(-231.3f, 1.04f, 11.7f), 90f, "Find a way past G.'s smoke machines."),
        new("Needlewood", Milestone.ForestEntered, new Vector3(-168.6f, 4.3f, 12.9f), 90f, "Cursed spruces, ice needles and a sack of G.'s coal."),
        new("Shatterwater", Milestone.FourthShard, new Vector3(-119.2f, 2.4f, 10.8f), 90f, "G. smashed the lake ice: hop the drifting floes."),
        new("Twinkle Glade", Milestone.FloesCrossed, new Vector3(-97.4f, 1.9f, 78.4f), 0f, "Remember the order G.'s Christmas trees light up in."),
        new("Penguin Post", Milestone.PostEntered, new Vector3(-99.5f, 2.6f, 91.2f), 0f, "Fetch G.'s presents across Tinsel Creek for the penguins."),
        new("G.'s Tunnels", Milestone.TunnelsEntered, Undertunnels.Spawn(Milestone.TunnelsEntered), Undertunnels.SpawnYaw(Milestone.TunnelsEntered), "Down the hatch and into G.'s old tunnels."),
        new("Crystal Grotto", Milestone.GrottoEntered, Undertunnels.Spawn(Milestone.GrottoEntered), Undertunnels.SpawnYaw(Milestone.GrottoEntered), "Turn the crystal mirrors to lead the light to G.'s ice door."),
        new("Snore Hollow", Milestone.HollowEntered, Undertunnels.Spawn(Milestone.HollowEntered), Undertunnels.SpawnYaw(Milestone.HollowEntered), "Sneak the shard out of a sleeping yeti's lap - at double speed."),
        new("G.'s Express", Milestone.StationReached, Undertunnels.Spawn(Milestone.StationReached), Undertunnels.SpawnYaw(Milestone.StationReached), "Ride G.'s old mine cart to the foot of Icy Mountain."),
        new("The Thief", Milestone.ShardStolen, Undertunnels.Spawn(Milestone.ShardStolen), Undertunnels.SpawnYaw(Milestone.ShardStolen), "Chase the shadow that stole the eighth shard."),
        new("Bauble Slope", Milestone.SlopeStarted, BaubleSlope.Start_, 180f, "Climb Icy Mountain under a hail of giant baubles."),
        new("Howling Ledge", Milestone.NinthShard, HowlingLedge.StartAt, 90f, "A windy ledge, a long drop and a dog who likes boots."),
        new("G.'s Machine", Milestone.LairEntered, GrinchCave.Spawn(Milestone.LairEntered), GrinchCave.SpawnYaw, "Inside G.'s cave: belts, presses and a furnace."),
        new("Face to Face", Milestone.EleventhShard, GrinchCave.Spawn(Milestone.EleventhShard), GrinchCave.SpawnYaw, "Get close enough to G. to show him the old photo."),
        new("Santa's Secret", Milestone.TwelfthShard, GrinchCave.Spawn(Milestone.TwelfthShard), GrinchCave.SpawnYaw, "The old box, the letter, and how it all ends."),
    };

    public static void Restore(Milestone m)
    {
        NoteFurthest(m);
        Reached = m;
        Restoring = true;
        try { Changed?.Invoke(); }
        finally { Restoring = false; }
    }

    public static void Reach(Milestone m, Vector3 position, float yaw)
    {
        if (m <= Reached) return;
        Reached = m;
        NoteFurthest(m);
        Changed?.Invoke();
        if (m <= LastPlayable) Autosave?.Invoke(m, position, yaw);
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
        Milestone.ForestEntered => "Needlewood",
        Milestone.FourthShard => "Needlewood Shard",
        Milestone.FloesCrossed => "Twinkle Glade",
        Milestone.TreesLit => "G.'s Open Gate",
        Milestone.PostEntered => "Penguin Post",
        Milestone.PresentsFound => "G.'s Present Stash",
        Milestone.PresentsGiven => "Penguin Post",
        Milestone.FifthShard => "Penguin Post Shard",
        Milestone.TunnelsEntered => "G.'s Tunnel",
        Milestone.GrottoEntered => "Crystal Grotto",
        Milestone.GrottoLit => "Crystal Grotto",
        Milestone.SixthShard => "Behind G.'s Ice Door",
        Milestone.HollowEntered => "Snore Hollow",
        Milestone.SeventhShard => "Snore Hollow Shard",
        Milestone.ClockFixed => "G.'s Cursed Clock",
        Milestone.PhotoFound => "G.'s Cursed Clock",
        Milestone.StationReached => "G.'s Express",
        Milestone.ShardStolen => "Last Stop",
        Milestone.EighthShard => "The Old Lift",
        Milestone.MountainReached => "Foot of Icy Mountain",
        Milestone.SlopeStarted => "Bauble Slope",
        Milestone.SlopeClimbed => "G.'s Doorstep",
        Milestone.NinthShard => "G.'s Doorstep",
        Milestone.TenthShard => "Howling Ledge",
        Milestone.SticksFound => "End of the Howling Ledge",
        Milestone.GateMelted => "G.'s Open Door",
        Milestone.LairEntered => "G.'s Cave",
        Milestone.EleventhShard => "G.'s Machine",
        Milestone.PhotoShown => "G.'s Home",
        Milestone.PhotoShownTwice => "G.'s Home",
        Milestone.TwelfthShard => "Santa's Secret",
        Milestone.ChristmasSaved => "Christmas is Saved!",
        _ => "Workshop",
    };

    // Label for a manual save, from where the player stands.
    public static string PlaceAt(Vector3 p)
    {
        if (GrinchCave.PlaceAt(p) is string lair) return lair;
        if (Undertunnels.PlaceAt(p) is string below) return below;
        if (HowlingLedge.PlaceAt(p) is string ledge) return ledge;
        if (BaubleSlope.PlaceAt(p) is string slope) return slope;
        if (PenguinPost.OnLedge(p)) return "G.'s Present Stash";
        if (PenguinPost.OverCreek(p) || PenguinPost.OnDock(p)) return "Tinsel Creek";
        if (PenguinPost.InPost(p) && p.z > 89.7f || p.x > -104.2f && p.x < -94.8f && p.z > 96.7f && p.z < 103.7f && p.y > -3f) return "Penguin Post";
        if (BatBurrow.InTunnel(p)) return BatBurrow.Along(p, out _, out _) > BatBurrow.Length - 8f ? "End of Batwing Burrow" : "Batwing Burrow";
        if (p.x > -118.2f && p.x < -86f && p.z > 3.5f && p.z < 91f && p.y > -1f) return p.z > 77f ? "Twinkle Glade" : "Shatterwater";
        if (p.x > -172f && p.x < -118f && p.z > 5.5f && p.z < 27f && p.y > 1f) return p.x > -127f ? "End of Needlewood" : "Needlewood";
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
