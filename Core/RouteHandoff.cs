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
///               kind 0 = your waypoint, 1 = detour, 2 = flip point, 3 = stop, 4 = bend, 5 = sector border
///               (a Nexus transfer: "Border DX6 > DX1"; a map that doesn't know the kind draws it as a plain route point)
/// r[5] long     stamp: UTC ticks when set. Set again at least every 2 s; the map drops a route older than 5 s
/// </code>
/// </summary>
public static class RouteHandoff
{
    public const string Key = "Protogen.SystemMap.Route";
    public const int Version = 1;
    public const string Owner = "Protogen Systems Map Companion Route Planner";
    public const int Waypoint = 0, Detour = 1, Flip = 2, Stop = 3, Bend = 4, Border = 5;

    /// <summary>A border crossing's label: "Border DX6 > DX1".</summary>
    public static string BorderLabel(RoutePlan.Crossing x) => "Border " + (x.From?.Dx ?? "open space") + " > " + (x.To?.Dx ?? "open space");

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
        // where the route crosses a sector border (each one a Nexus transfer to another server)
        foreach (var leg in p.Legs)
            foreach (var x in leg.Crossings) Point(x.Pos, BorderLabel(x), Border);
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
        var path = new List<V3> { ship };
        void Add(V3 v) { line.Add(v.X); line.Add(v.Y); line.Add(v.Z); path.Add(v); }
        var prev = ship;
        for (int i = next; i < list.Count; i++)
        {
            var q = list[i];
            bool stop = i == list.Count - 1 || !q.Through;
            var mark = q.Pos;
            // a through point is flown as one turn burn round it (the planner's parabolic turn): the curve the
            // autopilot flies, not a corner, with the point marked where the curve passes
            if (!stop && TurnCurve(prev, q.Pos, list[i + 1].Pos, q.Within, out var entry, out var exit))
            {
                for (int k = 0; k <= 16; k++) Add(RouteCurve.Along(entry, q.Pos, exit, k / 16.0));
                mark = RouteCurve.Along(entry, q.Pos, exit, 0.5);
            }
            else Add(q.Pos);
            points.Add(new object[] { mark.X, mark.Y, mark.Z, q.Name ?? "", stop ? Stop : Waypoint });
            prev = q.Pos;
        }
        // the sector borders the line crosses (Nexus transfers), as on the planner's own route
        foreach (var (pos, from, to) in Crossings(path))
            points.Add(new object[] { pos.X, pos.Y, pos.Z, "Border " + (from?.Dx ?? "open space") + " > " + (to?.Dx ?? "open space"), Border });
        return new object[] { Version, Owner, list[list.Count - 1].Name ?? "", line.ToArray(), points.ToArray(), stamp };
    }

    /// <summary>
    /// Where a line through the points changes sector: each stretch sampled about every 25 km (at most 4000 samples
    /// in all, at least 8 a stretch), each change found to within metres by halving.
    /// </summary>
    public static List<(V3 Pos, SystemData.Sector From, SystemData.Sector To)> Crossings(IList<V3> pts)
    {
        var found = new List<(V3, SystemData.Sector, SystemData.Sector)>();
        if (pts == null || pts.Count < 2) return found;
        double total = 0;
        for (int i = 1; i < pts.Count; i++) total += V3.Distance(pts[i - 1], pts[i]);
        if (total < 1) return found;
        double step = Math.Max(25e3, total / 4000);
        var last = SystemData.SectorAt(pts[0]);
        for (int i = 1; i < pts.Count; i++)
        {
            V3 a = pts[i - 1], b = pts[i];
            int n = (int)Math.Max(8, Math.Min(4000, V3.Distance(a, b) / step));
            for (int k = 1; k <= n; k++)
            {
                double t = (double)k / n;
                var sec = SystemData.SectorAt(V3.Lerp(a, b, t));
                if (sec == last) continue;
                double lo = (double)(k - 1) / n, hi = t;
                for (int j = 0; j < 30; j++) { double mid = (lo + hi) / 2; if (SystemData.SectorAt(V3.Lerp(a, b, mid)) == last) lo = mid; else hi = mid; }
                found.Add((V3.Lerp(a, b, hi), last, sec));
                last = sec;
            }
        }
        return found;
    }

    /// <summary>
    /// The turn burn at a through point written at its corner, reached within <paramref name="cut"/>: it starts and ends
    /// the lead L = 2·cut / sin(θ/2) either side of the corner (no more than half of either leg). False for a turn too
    /// small to draw as a curve.
    /// </summary>
    public static bool TurnCurve(V3 prev, V3 corner, V3 next, double cut, out V3 entry, out V3 exit)
    {
        entry = exit = corner;
        double a = V3.Distance(prev, corner), b = V3.Distance(corner, next);
        if (cut <= 0 || a < 1 || b < 1) return false;
        var din = (corner - prev) / a; var dout = (next - corner) / b;
        double sh = Math.Sqrt(Math.Max(0, (1 - din.Dot(dout)) / 2));
        if (sh < 1e-3) return false;
        double lead = Math.Min(2 * cut / sh, 0.5 * Math.Min(a, b));
        if (lead < Math.Max(50, 0.001 * Math.Min(a, b))) return false;
        entry = corner - din * lead; exit = corner + dout * lead;
        return true;
    }
}
