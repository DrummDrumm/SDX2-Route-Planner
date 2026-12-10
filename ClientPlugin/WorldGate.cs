using System;
using Sandbox.Game.World;

namespace SDX2_RoutePlanner;

/// <summary>
/// Keeps the plugin off in worlds without SDX2's Flip and Burn mod (workshop 2832248541): no keys and no drawing
/// there. Only the settings window (Ctrl+Alt+/) still opens. It runs beside the SDX2 System Map plugin, which draws
/// the route this one plans (<see cref="RouteHandoff"/>); <see cref="MapLoaded"/> says whether that map is here.
/// On when the world's mod list has Flip and Burn, or when its scripts turn up within the first minute (a local copy
/// under another id); after that the plugin stays off until the next world.
/// </summary>
internal static class WorldGate
{
    public const ulong FlipAndBurnId = 2832248541;
    private const double SearchSeconds = 60;

    private static bool inModList, begun;
    private static double startedAt = -1;

    /// <summary>True in a world with Flip and Burn.</summary>
    public static bool Active => startedAt >= 0 && (inModList || FlipAndBurnLink.Found);

    /// <summary>When a world has loaded (session BeforeStart).</summary>
    public static void Start(double now)
    {
        begun = false;
        MapLoaded = FindMap();
        Plugin.Log(MapLoaded ? "SDX2 System Map is loaded: it draws the planned route" : "SDX2 System Map isn't loaded: the route shows in the Route Plan only");
        startedAt = now;
        inModList = HasFlipAndBurn();
        if (inModList) Begin();
        else Plugin.Log("Flip and Burn isn't in this world's mods: the planner stays off");
    }

    public static void Reset() { startedAt = -1; inModList = begun = MapLoaded = false; }

    /// <summary>Every frame: true when the plugin may run. Looks for a renamed copy of F&amp;B for the first minute.</summary>
    public static bool Update(double now)
    {
        if (startedAt < 0) return false;
        if (!Active)
        {
            if (now - startedAt > SearchSeconds) return false;
            FlipAndBurnLink.Search(now);
            if (!Active) return false;
            Plugin.Log("Flip and Burn's scripts found: the planner is on");
        }
        if (!begun) Begin();
        return true;
    }

    private static void Begin()
    {
        begun = true;
        SidePreview.Start();
        Binds.WarnConflicts();
    }

    /// <summary>The SDX2 System Map plugin is loaded in this game (looked for once per world).</summary>
    public static bool MapLoaded { get; private set; }

    /// <summary>
    /// An assembly that has the System Map's plugin type. (Not found by assembly name: Pulsar compiles a hub plugin
    /// under a random one.)
    /// </summary>
    private static bool FindMap()
    {
        try
        {
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
                if (!a.IsDynamic && a.GetType("SDX2_SystemMap.Plugin", false) != null) return true;
        }
        catch { }
        return false;
    }

    private static bool HasFlipAndBurn()
    {
        try
        {
            var mods = MySession.Static?.Mods;
            if (mods == null) return false;
            foreach (var m in mods)
                if (m.PublishedFileId == FlipAndBurnId) return true;
        }
        catch (Exception e) { Plugin.Log("can't read the world's mod list: " + e.Message); }
        return false;
    }
}
