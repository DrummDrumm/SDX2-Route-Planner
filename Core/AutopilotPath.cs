using System;
using System.Collections.Generic;
using System.Globalization;

namespace SDX2_RoutePlanner;

/// <summary>
/// The flight list the Route Autopilot is flying as a route the flight cues can be drawn for: the list's own points,
/// speeds and thrust caps from where the ship is now, not the planner's route (which may be another one). The list's
/// last point is where the ship stops, so nothing is taken off it again (<see cref="RoutePath.ExactStop"/>).
/// </summary>
public static class AutopilotPath
{
    /// <summary>The autopilot's own plan for a stop, as its script's settings have it: the share of the brake thrust it
    /// counts on (BrakeMargin) and the seconds it starts the flip early (FlipBuffer).</summary>
    public const double BrakeShare = 0.8, FlipBuffer = 10;

    /// <summary>
    /// The route from the ship through the points still ahead. next: the point being flown to, from 0. fullAccel: the
    /// ship's full thrust (m/s²); shipTop: its top speed (0: not known). With no thrust known the legs have
    /// no burn plan (their time is from the speed now), so the HUD line still shows. Null with no list.
    /// </summary>
    public static RoutePath Make(FlightList.Read list, int next, V3 ship, V3 vel, double fullAccel, double shipTop)
    {
        if (list == null || list.Points.Count == 0) return null;
        fullAccel = Math.Max(0, fullAccel);
        var pts = list.Points;
        int last = pts.Count - 1;
        next = Math.Max(0, Math.Min(next, last));
        double top = shipTop > 0 ? shipTop : RoutePlan.DefaultMaxSpeed;
        if (list.Top > 0) top = Math.Min(top, list.Top);
        double burn = Share(list.Burn, 1), brake = Share(list.Brake, burn);
        LegCaps Caps(FlightList.Point q)
        {
            double cap = Term(q.Terms, "cap"), b = Share(Term(q.Terms, "burn"), burn), k = Share(Term(q.Terms, "brake"), brake);
            return new LegCaps(fullAccel * b, fullAccel * k, cap > 0 ? Math.Min(top, cap) : top);
        }

        var p = new RoutePath { TargetName = NameOf(pts, last), Start = ship, Target = pts[last].Pos, Next = next, MaxAccel = fullAccel * burn, MaxSpeed = top, ExactStop = true };
        for (int i = 0; i < last; i++) p.Waypoints.Add(new Waypoint { Name = NameOf(pts, i), Pos = pts[i].Pos, Pick = pts[i].Pos, User = true });
        var from = ship; var v = vel; double eta = 0;
        for (int i = next; i <= last; i++)
        {
            var q = pts[i]; var c = Caps(q);
            double end = 0;
            if (i < last && q.Through)
            {
                var cn = Caps(pts[i + 1]);
                end = RouteCurve.TurnSpeed(from, q.Pos, pts[i + 1].Pos, Math.Min(c.Accel, cn.Accel), Reach(q), Math.Min(c.Top, cn.Top));
                if (q.Speed > 0) end = Math.Min(end, q.Speed);
            }
            var leg = RoutePlan.Make(NameOf(pts, i), from, q.Pos, v, c.Accel, c.Top, 0, c.Brake, null, end, cue: true);
            p.Legs.Add(leg); p.Distance += leg.Distance; eta += leg.Eta;
            from = q.Pos;
            if (i < last) v = (pts[i + 1].Pos - q.Pos).Normalized * leg.ExitSpeed;
        }
        p.Eta = eta;
        return p;
    }

    /// <summary>How close to the point counts as reached: as written, else the script's own (2 km through, 500 m a stop; never under 100).</summary>
    public static double Reach(FlightList.Point q) => Math.Max(100, q.Within > 0 ? q.Within : q.Through ? 2000 : 500);

    /// <summary>The ship is at the stop it is flying to and nearly at rest (waiting there, or turning to face): nothing to point at.</summary>
    public static bool Resting(FlightList.Read list, int next, V3 ship, V3 vel)
    {
        if (list == null || next < 0 || next >= list.Points.Count) return false;
        var q = list.Points[next];
        return (!q.Through || next == list.Points.Count - 1) && V3.Distance(ship, q.Pos) <= Reach(q) && vel.Length < 10;
    }

    /// <summary>
    /// What the ship is doing on the leg: the plan's phase, but braking once the nose points back along it (the
    /// autopilot flips by its own reckoning, a little before or after the plan's).
    /// </summary>
    public static BurnGuide.Phase PhaseOf(RoutePlan leg, V3 ship, V3 vel, V3 nose)
    {
        var phase = BurnGuide.PhaseOf(leg);
        if (leg == null) return phase;
        var to = (leg.Target - ship).Normalized;
        return vel.Dot(to) > 10 && nose.Dot(to) < -0.5 ? BurnGuide.Phase.Brake : phase;
    }

    private static string NameOf(List<FlightList.Point> pts, int i) => string.IsNullOrEmpty(pts[i].Name) ? "Point " + (i + 1) : pts[i].Name;

    private static double Share(double pct, double otherwise) => pct > 0 ? Math.Min(1, pct / 100) : otherwise; // (NaN: not given)

    /// <summary>The number after a word in a point's terms ("cap 800 wait 60"); NaN when it isn't there.</summary>
    private static double Term(string terms, string word)
    {
        var t = (terms ?? "").Split(' ');
        for (int i = 0; i + 1 < t.Length; i++)
            if (t[i] == word && double.TryParse(t[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out double v)) return v;
        return double.NaN;
    }
}
