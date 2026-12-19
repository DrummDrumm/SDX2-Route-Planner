using System;
using System.Collections.Generic;

namespace SDX2_RoutePlanner;

/// <summary>
/// What the route keeps out of besides the worlds: the stations you know (those with a GPS point in
/// your list, and those among the points of interest you have discovered).
/// No grid is read: not yours, not your faction's, not anyone's (SDX2's plugin rules). Refreshed every few seconds;
/// used when a route is planned.
/// </summary>
internal static class GridObstacles
{
    /// <summary>Kept this far outside a grid's own size.</summary>
    public const double Margin = 2000;
    /// <summary>Kept this far from a known station's centre (as far as a route to one stops short).</summary>
    public const double StationRadius = RouteExport.StationAvoid;
    private const double Interval = 3;

    private static readonly List<SystemData.World> list = new List<SystemData.World>();
    private static double next;

    public static IList<SystemData.World> Current => list;

    public static void Reset() { list.Clear(); next = 0; }

    public static void Update(double now)
    {
        if (now < next) return;
        next = now + Interval;
        list.Clear();
        foreach (var s in SystemData.Stations) list.Add(SystemData.Obstacle(s.Name, s.Pos, StationRadius, station: true));
        var taken = new List<(V3 Pos, double R)>();
        DetourPlanner.Merge(list);
        // where a route's stop is moved aside: the stops of routes shared with you
        RouteExport.Taken = taken;
    }
}
