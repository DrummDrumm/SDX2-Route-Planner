using System;
using System.Collections.Generic;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using IngamePB = Sandbox.ModAPI.Ingame.IMyProgrammableBlock;

namespace SDX2_RoutePlanner;

/// <summary>
/// The flight list the Route Autopilot script is flying on the ship you control, read so the map can show it.
/// Twice a second it looks at the Custom Data of the programmable blocks on that ship you have access to (the blocks
/// themselves are looked up every two seconds), for
/// the script's Status section (FlightList.Status) and the flight list beside it. Read only: nothing is written
/// to any block, no block is run or switched, and what is read goes no further than the route handed to the map
/// (RouteHandoff). Other ships are not looked at.
/// </summary>
internal static class PbRoute
{
    private static readonly List<IngamePB> pbs = new List<IngamePB>();
    private static double nextScan, nextBlocks;
    private static MyCubeGrid scanned; // the ship pbs was read from
    private static string seenData;
    private static bool told;

    /// <summary>The script is flying its list now.</summary>
    public static bool Flying { get; private set; }
    /// <summary>The script is braking the ship to a stop (its brake command, or low water), whatever its list says.</summary>
    public static bool Braking { get; private set; }
    /// <summary>The list being flown, and the point it is flying to (from 0).</summary>
    public static List<FlightList.Point> List { get; private set; }
    public static int Next { get; private set; }
    /// <summary>True once each time the script starts flying or moves to another point (or another list).</summary>
    public static bool TakeMoved() { bool m = moved; moved = false; return m && Flying; }
    private static bool moved;
    /// <summary>The list with its speed and thrust lines, for the flight cues.</summary>
    public static FlightList.Read Full { get; private set; }

    private static int ahead, reported; // the point the cues are at: the script's own, or past a point just flown through

    /// <summary>The list as a route from where the ship is now, for the flight cues; null with none.</summary>
    public static RoutePath CuePath(V3 ship, V3 vel, double fullAccel, double maxSpeed)
    {
        if (!Flying || Full == null) return null;
        if (reported != Next) { reported = Next; ahead = Next; }
        // a through point flown past goes at once: the script's word for it is read up to half a second later
        while (ahead < List.Count - 1 && List[ahead].Through && V3.Distance(ship, List[ahead].Pos) < AutopilotPath.Reach(List[ahead])) ahead++;
        return AutopilotPath.Make(Full, ahead, ship, vel, fullAccel, maxSpeed);
    }

    /// <summary>At rest at a stop of the list (a wait, or turning to face).</summary>
    public static bool Resting(V3 ship, V3 vel) => AutopilotPath.Resting(Full, ahead, ship, vel);

    public static void Reset() { Flying = Braking = moved = false; movedList = null; List = null; Full = null; Next = 0; reported = -1; nextScan = nextBlocks = 0; scanned = null; seenData = null; told = false; pbs.Clear(); }

    public static void Update(double now)
    {
        if (now < nextScan) return;
        nextScan = now + 0.5; // (the HUD line says MANUAL until this sees it fly; the cues follow it from point to point)
        bool was = Flying;
        try { Read(now); }
        catch (Exception e) { Flying = Braking = false; Plugin.LogThrottled("reading the autopilot block failed: " + e.Message); }
        if (Flying && !was && !told)
        {
            told = true;
            string to = List != null && List.Count > 0 ? List[List.Count - 1].Name : "";
            if (!PlayGuard.Blocked) SidePreview.Notify("Autopilot flying" + (to.Length > 0 ? " to " + to : "") + ": its flight list is on the map.");
        }
        if (!Flying) told = false;
    }

    private static List<FlightList.Point> movedList;

    private static void Read(double now)
    {
        bool flew = Flying;
        Flying = Braking = false;
        if (!WorldGate.Active || PlayGuard.Blocked && !PlayGuard.ViewOnly) return; // (AFK: still read, so the cues and the map follow the script)
        var grid = Sandbox.Game.World.MySession.Static?.ControlledEntity?.Entity?.GetTopMostParent() as MyCubeGrid;
        if (grid == null) return;
        if (grid != scanned || now >= nextBlocks)
        {
            nextBlocks = now + 2; scanned = grid;
            pbs.Clear();
            MyAPIGateway.TerminalActionsHelper.GetTerminalSystemForGrid(grid)?.GetBlocksOfType(pbs);
        }
        foreach (var pb in pbs)
        {
            // a block switched off isn't flying, whatever its Custom Data still says
            if (!(pb is IMyTerminalBlock tb) || tb.Closed || !tb.IsWorking || !tb.HasLocalPlayerAccess()) continue;
            string cd = tb.CustomData;
            if (string.IsNullOrEmpty(cd) || !FlightList.Status(cd, out string state, out int point)) continue;
            if (state == "brake") { Braking = true; return; }
            if (state != "flying") continue;
            // the list is read again only when the Custom Data changed
            if (!ReferenceEquals(cd, seenData) && cd != seenData)
            {
                var read = FlightList.Parse(FlightList.Section(cd));
                List = read.Error == null && read.Points.Count > 0 ? read.Points : null;
                Full = List != null ? read : null; reported = -1;
            }
            seenData = cd;
            if (List == null) continue;
            int to = Math.Max(0, Math.Min(point - 1, List.Count - 1));
            moved |= !flew || to != Next || !ReferenceEquals(List, movedList);
            Next = to; movedList = List;
            Flying = true;
            return;
        }
    }
}
