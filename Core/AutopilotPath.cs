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
        for (int i = 0; i < last; i++) p.Waypoints.Add(new Waypoint { Name = NameOf(pts, i), Pos = pts[i].Pos, Pick = pts[i].Pos, User = true, Reach = list.Clear > 0 ? list.Clear : Reach(pts[i]) });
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

    /// <summary>The flip rate the script plans with until it has seen the ship turn (rad/s), and the seconds it holds
    /// back before a flip for a short takeover.</summary>
    private const double FlipRate = 0.3, Reserve = 2;

    /// <summary>
    /// Where the script points the drives now, and what for, by its own rule (Nav.Steer): the thrust goes the way from
    /// the velocity it has to the velocity it wants, so a little drift is taken out over the whole burn and the nose
    /// stays close to the point. (A pilot's mark, <see cref="BurnGuide.Aim"/>, takes the drift out within seconds and
    /// stood 12 degrees off the autopilot's nose for 0.2 degrees of drift.) aim is zero when it only coasts.
    /// path: from <see cref="Make"/>. g: gravity (m/s²).
    /// </summary>
    public static BurnGuide.Phase Guide(RoutePath path, V3 ship, V3 vel, V3 nose, V3 g, out V3 aim)
    {
        aim = V3.Zero;
        if (path == null || path.Legs.Count == 0 || path.First.MaxAccel <= 0.01) return BurnGuide.Phase.None;
        var first = path.First;
        var to = first.Target - ship;
        if (to.Length < 1) return BurnGuide.Phase.None;
        var dir = to.Normalized;
        double sp = vel.Length, cap = first.MaxSpeed * 0.98, closing = vel.Dot(dir);
        // the most speed it can still slow from for what is ahead: each turn, up to the next stop
        double back = Math.Acos(Math.Max(-1, Math.Min(1, -nose.Dot(dir))));
        double flip = back / FlipRate + 2 + 2 * Math.Min(1, sp / 1000) + Math.Min(1, back / 0.5) * (1 + FlipBuffer + Reserve);
        double speed = cap, along = 0, room = to.Length, end = first.EndSpeed, brake = double.MaxValue;
        foreach (var l in path.Legs)
        {
            along += l.Distance;
            brake = Math.Min(brake, l.BrakeAccel > 0.01 ? l.BrakeAccel : l.MaxAccel);
            double a = brake * BrakeShare, w = l.EndSpeed;
            double can = Math.Max(w, a * (-flip + Math.Sqrt(flip * flip + (2 * along + w * w / a) / a)));
            if (can < speed) { speed = can; room = along; end = w; }
            if (w <= 0) break;
        }
        var ahead = LookAhead(path, ship, sp);
        double va = vel.Dot(ahead);
        var drift = vel - ahead * va;
        double band = Math.Max(first.MaxAccel * 0.01, sp * 0.004 / 3);
        bool flipped = closing > 10 && nose.Dot(dir) < -0.5;
        V3 acc; BurnGuide.Phase phase;
        if (flipped || speed < cap * 0.999 && va > speed)
        {
            // braking: what it takes to be down to the speed at the point, and the drift
            phase = BurnGuide.Phase.Brake;
            double need = (va * va - end * end) / (2 * Math.Max(1, room));
            acc = ahead * -Math.Max(brake * 0.1, Math.Min(brake, need)) - drift / 3 - g;
        }
        else if (speed >= cap * 0.999 && va > cap * 0.97)
        {
            phase = BurnGuide.Phase.Coast;
            acc = drift / -3 - g;
            if (acc.Length < band) return phase;
        }
        else
        {
            acc = (ahead * speed - vel) / 3 - g;
            phase = sp > 1 && acc.Dot(vel) < 0 ? BurnGuide.Phase.Brake : BurnGuide.Phase.Burn;
            if (acc.Length < band) return BurnGuide.Phase.Coast;
        }
        aim = acc.Normalized;
        return phase;
    }

    /// <summary>The way to the point; on a gentle curve (through points close together bending under 25 degrees, which the
    /// script flies as one: its Nav.Shape) to a place 15 s ahead along the route.</summary>
    private static V3 LookAhead(RoutePath path, V3 ship, double speed)
    {
        int i = path.Next, n = path.Waypoints.Count;
        V3 P(int k) => k < n ? path.Waypoints[k].Pos : path.Target;
        bool Bends(int k)
        {
            if (k >= n || path.Legs[k - path.Next].EndSpeed <= 0) return false;
            V3 u = P(k) - (k > 0 ? P(k - 1) : ship), w = P(k + 1) - P(k);
            double cos = u.Normalized.Dot(w.Normalized);
            return cos > 0.906 && (Math.Min(u.Length, w.Length) * Math.Sqrt(Math.Max(0, (1 - cos) / 2)) <= path.Waypoints[k].Reach
                || (path.Waypoints[k].Name ?? "").StartsWith("Arc to "));
        }
        var dir = (P(i) - ship).Normalized;
        if (!Bends(i)) return dir;
        var a = i > 0 ? P(i - 1) : ship; var seg = P(i) - a; double len = seg.Length;
        if (len < 1) return dir;
        double s0 = Math.Max(0, Math.Min(len, (ship - a).Dot(seg) / len)), left = Math.Max(speed * 15, 8000) - (len - s0);
        var look = left <= 0 ? a + seg / len * (len + left) : P(i);
        for (int k = i; left > 0 && Bends(k); k++)
        {
            var u = P(k + 1) - P(k); double ul = u.Length;
            look = ul >= left ? P(k) + u / ul * left : P(k + 1);
            left -= ul;
        }
        return V3.Distance(look, ship) > 1 ? (look - ship).Normalized : dir;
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
