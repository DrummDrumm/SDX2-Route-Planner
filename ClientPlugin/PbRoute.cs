using System;
using System.Collections.Generic;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using IngamePB = Sandbox.ModAPI.Ingame.IMyProgrammableBlock;

namespace SDX2_RoutePlanner;

/// <summary>
/// The flight list the Route Autopilot script is flying on the ship you control, read so the map can show it.
/// Every two seconds it looks at the Custom Data of the programmable blocks on that ship you have access to, for
/// the script's Status section (FlightList.Status) and the flight list beside it. Read only: nothing is written
/// to any block, no block is run or switched, and what is read goes no further than the route handed to the map
/// (RouteHandoff). Other ships are not looked at.
/// </summary>
internal static class PbRoute
{
    private static readonly List<IngamePB> pbs = new List<IngamePB>();
    private static double nextScan;
    private static string seenData;
    private static bool told;

    /// <summary>The script is flying its list now.</summary>
    public static bool Flying { get; private set; }
    /// <summary>The list being flown, and the point it is flying to (from 0).</summary>
    public static List<FlightList.Point> List { get; private set; }
    public static int Next { get; private set; }

    public static void Reset() { Flying = false; List = null; Next = 0; nextScan = 0; seenData = null; told = false; pbs.Clear(); }

    public static void Update(double now)
    {
        if (now < nextScan) return;
        nextScan = now + 2;
        bool was = Flying;
        try { Read(); }
        catch (Exception e) { Flying = false; Plugin.LogThrottled("reading the autopilot block failed: " + e.Message); }
        if (Flying && !was && !told)
        {
            told = true;
            string to = List != null && List.Count > 0 ? List[List.Count - 1].Name : "";
            SidePreview.Notify("Autopilot flying" + (to.Length > 0 ? " to " + to : "") + ": its flight list is on the map.");
        }
        if (!Flying) told = false;
    }

    private static void Read()
    {
        Flying = false;
        if (!WorldGate.Active || PlayGuard.Blocked) return;
        var grid = Sandbox.Game.World.MySession.Static?.ControlledEntity?.Entity?.GetTopMostParent() as MyCubeGrid;
        if (grid == null) return;
        pbs.Clear();
        MyAPIGateway.TerminalActionsHelper.GetTerminalSystemForGrid(grid)?.GetBlocksOfType(pbs);
        foreach (var pb in pbs)
        {
            // a block switched off isn't flying, whatever its Custom Data still says
            if (!(pb is IMyTerminalBlock tb) || !tb.IsWorking || !tb.HasLocalPlayerAccess()) continue;
            string cd = tb.CustomData;
            if (string.IsNullOrEmpty(cd) || !FlightList.Status(cd, out string state, out int point) || state != "flying") continue;
            // the list is read again only when the Custom Data changed
            if (!ReferenceEquals(cd, seenData) && cd != seenData)
            {
                var read = FlightList.Parse(FlightList.Section(cd));
                List = read.Error == null && read.Points.Count > 0 ? read.Points : null;
            }
            seenData = cd;
            if (List == null) continue;
            Next = Math.Max(0, Math.Min(point - 1, List.Count - 1));
            Flying = true;
            return;
        }
    }
}
