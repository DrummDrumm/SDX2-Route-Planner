using System;
using System.Collections.Generic;

namespace SDX2_RoutePlanner;

/// <summary>
/// The territories hostile to you, as Flip and Burn lists them on your own client: inside one it can hold a ship to the
/// game's normal speed. Routes go round them; one you start in is left the short way, and one the route has to go into is
/// said in the Route Plan.
/// </summary>
public static class HostileZones
{
    /// <summary>Leaving a zone, the first point is this much of its radius from its centre.</summary>
    public const double ExitSlack = 1.03;
    /// <summary>A straight line out of a zone this much longer than the shortest way out is still taken.</summary>
    private const double ExitExtra = 1.25;

    /// <summary>One zone on the way: how far the route is in it, and whether it starts or ends there.</summary>
    public struct Pass { public SystemData.World Zone; public double Length; public bool Starts, Ends; }

    /// <summary>The zones as obstacles, named by faction and the world they are at, always in the same order.</summary>
    public static List<SystemData.World> Build(IEnumerable<(string Tag, V3 Pos, double Radius)> zones)
    {
        var src = new List<(string Tag, V3 Pos, double Radius)>();
        foreach (var z in zones) if (z.Radius > 0 && !double.IsInfinity(z.Radius) && !double.IsNaN(z.Pos.X + z.Pos.Y + z.Pos.Z + z.Radius)) src.Add(z);
        // (Flip and Burn sorts its own list by distance as you fly)
        src.Sort((a, b) =>
        {
            int c = string.CompareOrdinal(a.Tag, b.Tag);
            if (c == 0) c = a.Pos.X.CompareTo(b.Pos.X);
            if (c == 0) c = a.Pos.Y.CompareTo(b.Pos.Y);
            if (c == 0) c = a.Pos.Z.CompareTo(b.Pos.Z);
            return c != 0 ? c : a.Radius.CompareTo(b.Radius);
        });
        var used = new HashSet<string>(); var res = new List<SystemData.World>();
        foreach (var z in src)
        {
            string name = NameOf(z.Tag, z.Pos, z.Radius), own = name;
            for (int n = 2; !used.Add(own); n++) own = name + " " + n;
            res.Add(new SystemData.World { Name = own, Parent = SystemData.ZoneParent, Pos = z.Pos, Radius = z.Radius });
        }
        return res;
    }

    private static string NameOf(string tag, V3 pos, double radius)
    {
        string who = string.IsNullOrWhiteSpace(tag) ? "Hostile zone" : tag.Trim() + " zone";
        SystemData.World at = null; double near = radius;
        foreach (var w in SystemData.Worlds)
        {
            double d = V3.Distance(w.Pos, pos);
            if (!w.IsStar && d < near) { near = d; at = w; }
        }
        return at == null ? who : who + " (" + at.Name + ")";
    }

    public static bool Same(IList<SystemData.World> a, IList<SystemData.World> b)
    {
        if (a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++)
            if (a[i].Name != b[i].Name || V3.Distance(a[i].Pos, b[i].Pos) > 100 || Math.Abs(a[i].Radius - b[i].Radius) > 100) return false;
        return true;
    }

    public static bool In(SystemData.World z, V3 p) => V3.Distance(p, z.Pos) < z.Radius;

    /// <summary>How much of the line a→b is inside the sphere, m.</summary>
    public static double Inside(SystemData.World z, V3 a, V3 b)
    {
        var d = b - a; double len = d.Length;
        if (len < 1e-3) return 0;
        var u = d / len; var m = a - z.Pos;
        double k = m.Dot(u), q = k * k - m.Dot(m) + z.Radius * z.Radius;
        if (q <= 0) return 0;
        q = Math.Sqrt(q);
        return Math.Max(0, Math.Min(len, -k + q) - Math.Max(0, -k - q));
    }

    /// <summary>From p in the zone, the straight line to q leaves it about as soon as any way does, with no world in the zone in the way.</summary>
    public static bool LeavesSoon(SystemData.World z, V3 p, V3 q, double clearance)
    {
        if (Inside(z, p, q) > (z.Radius - V3.Distance(p, z.Pos)) * ExitExtra + 5000) return false;
        foreach (var w in SystemData.RouteWorlds)
        {
            if (w.IsObstacle || !In(z, w.Pos) || DetourPlanner.IsCore(w, p) || DetourPlanner.IsCore(w, q)) continue;
            double floor = DetourPlanner.Floor(w, p, q, clearance);
            if (V3.SegmentDistance(p, q, w.Pos, out _) < (double.IsNaN(floor) ? w.Radius * 0.9 : floor)) return false;
        }
        return true;
    }

    /// <summary>Just outside the zone, straight out from its centre through p.</summary>
    public static V3 Exit(SystemData.World z, V3 p, V3 target)
    {
        var d = p - z.Pos;
        if (d.Length < 1) d = target - z.Pos;
        return z.Pos + d.Normalized * (z.Radius * ExitSlack);
    }

    /// <summary>The zones the way ahead goes into (a graze of under 1 km isn't counted).</summary>
    public static List<Pass> On(RoutePath p, IList<SystemData.World> zones)
    {
        var res = new List<Pass>();
        if (p == null || zones == null || zones.Count == 0) return res;
        var pts = new List<V3> { p.Start };
        pts.AddRange(p.Ahead());
        foreach (var z in zones)
        {
            double len = 0;
            for (int i = 1; i < pts.Count; i++) len += Inside(z, pts[i - 1], pts[i]);
            var x = new Pass { Zone = z, Length = len, Starts = In(z, p.Start), Ends = In(z, p.Target) };
            if (len > 1000 || x.Starts || x.Ends) res.Add(x);
        }
        return res;
    }

    /// <summary>What a zone on the way means, for the Route Plan and the copied list.</summary>
    public static string Say(Pass x) =>
        (x.Ends ? "destination is inside " : x.Starts ? "you are inside " : "goes through ") + x.Zone.Name + ", " + Fmt.Dist(x.Length)
        + " in it: may be held to normal speed (not in the ETA)";

    /// <summary>
    /// The zones changed while a route is up: it needs planning again when it goes into one it could go round, or goes
    /// round one that isn't there any more.
    /// </summary>
    public static bool Outdated(RoutePath p, IList<SystemData.World> zones, ICollection<string> skipped)
    {
        if (p == null) return false;
        foreach (var x in On(p, zones)) if (!x.Ends && !skipped.Contains(x.Zone.Name)) return true;
        for (int i = p.Next; i < p.Waypoints.Count; i++)
        {
            var w = p.Waypoints[i].Around;
            if (w == null || !w.IsZone) continue;
            bool there = false;
            foreach (var z in zones) if (z.Name == w.Name) there = true;
            if (!there) return true;
        }
        return false;
    }

    /// <summary>
    /// Zones that touch become one sphere holding both, so no corner round one lies in the other. Not when the start or
    /// the target would then be inside; one wholly inside another is dropped.
    /// </summary>
    public static void Join(List<SystemData.World> all, ICollection<SystemData.World> skip, V3 start, V3 target)
    {
        for (bool again = true; again;)
        {
            again = false;
            for (int i = 0; i < all.Count && !again; i++)
            {
                var a = all[i];
                if (!a.IsZone || skip.Contains(a) || In(a, start) || In(a, target)) continue;
                for (int j = i + 1; j < all.Count && !again; j++)
                {
                    var b = all[j];
                    if (!b.IsZone || skip.Contains(b) || In(b, start) || In(b, target)) continue;
                    double d = V3.Distance(a.Pos, b.Pos);
                    if (d >= a.Radius + b.Radius) continue;
                    SystemData.World m;
                    if (d + b.Radius <= a.Radius) m = a;
                    else if (d + a.Radius <= b.Radius) m = b;
                    else
                    {
                        double r = (d + a.Radius + b.Radius) / 2;
                        m = new SystemData.World { Name = a.Radius >= b.Radius ? a.Name : b.Name, Parent = SystemData.ZoneParent, Pos = a.Pos + (b.Pos - a.Pos) * ((r - a.Radius) / d), Radius = r };
                        if (In(m, start) || In(m, target)) continue;
                    }
                    all[i] = m; all.RemoveAt(j); again = true;
                }
            }
        }
    }
}
