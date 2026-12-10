using System;
using System.Collections.Generic;

namespace SDX2_RoutePlanner;

/// <summary>
/// The route as the SDX2 System Map plugin takes it to draw (it plans nothing itself): primitives only, so the two
/// plugins share no types. The planner sets it on the AppDomain under <see cref="Key"/> and the map only reads it:
/// <code>
/// r[0] int      version = 1
/// r[1] string   owner
/// r[2] string   title: the destination's name
/// r[3] double[] line: x,y,z triples, world metres, in flight order starting at the ship
/// r[4] object[] points, each object[] { double x, double y, double z, string label, int kind }
///               kind 0 = your waypoint, 1 = detour, 2 = flip point, 3 = stop
/// r[5] long     stamp: UTC ticks when set. Set again at least every 2 s; the map drops a route older than 5 s
/// </code>
/// </summary>
public static class RouteHandoff
{
    public const string Key = "Protogen.SystemMap.Route";
    public const int Version = 1;
    public const string Owner = "Protogen Systems Map Companion Route Planner";
    public const int Waypoint = 0, Detour = 1, Flip = 2, Stop = 3, Bend = 4;

    /// <summary>The route from where the ship is now. Null when there is none.</summary>
    public static object[] Build(RoutePath p, V3 ship, long stamp, IDictionary<string, V3> bends = null)
    {
        if (p == null || p.Legs.Count == 0) return null;
        var stop = RouteExport.StopPoint(p, out _);
        var line = new List<double>();
        void Add(V3 v) { line.Add(v.X); line.Add(v.Y); line.Add(v.Z); }
        Add(ship);
        for (int i = 0; i < p.Legs.Count; i++)
        {
            var leg = p.Legs[i];
            bool last = i == p.Legs.Count - 1;
            if (leg.Curved)
            {
                // the curve's own points, but for its first (the leg's start: the ship, or the point before)
                for (int k = 1; k < leg.Curve.Count - (last ? 1 : 0); k++) Add(leg.Curve[k]);
                if (last) Add(stop);
            }
            else Add(last ? stop : leg.Target);
        }

        var points = new List<object>();
        void Point(V3 v, string label, int kind) => points.Add(new object[] { v.X, v.Y, v.Z, label ?? "", kind });
        for (int i = p.Next; i < p.Waypoints.Count; i++) Point(p.Waypoints[i].Pos, p.Waypoints[i].Name, p.Waypoints[i].User ? Waypoint : Detour);
        // each leg's flip point (a bent leg has its bend point instead: it is flown without stopping)
        foreach (var leg in p.Legs)
        {
            if (bends != null && leg.TargetName != null && bends.TryGetValue(leg.TargetName, out var bend)) Point(bend, "Bend", Bend);
            else if (leg.HasBurnPlan && leg.FlipAt > 0 && leg.FlipAt < leg.Distance) Point(leg.FlipPoint, "Flip", Flip);
        }
        Point(stop, p.TargetName, Stop);
        return new object[] { Version, Owner, p.TargetName ?? "", line.ToArray(), points.ToArray(), stamp };
    }

    /// <summary>
    /// A flight list being flown by the autopilot block, from where the ship is now: the line through the points
    /// still ahead (<paramref name="next"/>: the one it is flying to, from 0), each a waypoint (through) or a stop.
    /// Null with nothing ahead.
    /// </summary>
    public static object[] Build(IList<FlightList.Point> list, int next, V3 ship, long stamp)
    {
        if (list == null || list.Count == 0) return null;
        next = Math.Max(0, Math.Min(next, list.Count - 1));
        var line = new List<double> { ship.X, ship.Y, ship.Z };
        var points = new List<object>();
        for (int i = next; i < list.Count; i++)
        {
            var q = list[i];
            line.Add(q.Pos.X); line.Add(q.Pos.Y); line.Add(q.Pos.Z);
            bool stop = i == list.Count - 1 || !q.Through;
            points.Add(new object[] { q.Pos.X, q.Pos.Y, q.Pos.Z, q.Name ?? "", stop ? Stop : Waypoint });
        }
        return new object[] { Version, Owner, list[list.Count - 1].Name ?? "", line.ToArray(), points.ToArray(), stamp };
    }
}
