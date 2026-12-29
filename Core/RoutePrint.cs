using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace SDX2_RoutePlanner;

/// <summary>
/// The route plan as text for the clipboard: a flight list anyone can read and write by hand. Comment lines (#)
/// with the route's figures, three setting lines, then one GPS line per point in flight order. Each GPS line pastes
/// into the game's GPS tab; its name starts with how to take the point:
/// <code>
/// top 20000                               top speed for the whole route, m/s
/// burn 60                                 share of thrust for speeding up, %
/// brake 80                                share of thrust for slowing down, %
/// GPS:1 through 1850 within 2000 Rally:x:y:z:    pass it at up to 1850 m/s, already turning for the next point
/// GPS:2 through within 2000 Gate:x:y:z:          no number: as fast as the turn allows
/// GPS:3 stop within 500 Dock:x:y:z:              come to rest there
/// </code>
/// "within N" is how close (metres) counts as reached. The plugin writes to no block: the list goes to the
/// clipboard only, on the pilot's key or click.
/// </summary>
public static class RoutePrint
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    public const string Stop = "stop", Through = "through", Within = "within";

    /// <summary>How far the straight lines between the points kept of a curved leg may leave its curve: a tenth of
    /// the clearance kept above worlds, at least 2 km.</summary>
    public static double CurveSlack(RoutePath p) => Math.Max(2000, p.Clearance * 0.1);

    /// <summary>
    /// The flight list (see the class summary). A parabolic route gives one "through" point per turn burn, at the turn's
    /// corner, reached within its cut (an older list's "Arc to ..." curve points are still read). <paramref name="waterLitres"/>: NaN when not known.
    /// <paramref name="terms"/>: terms the pilot wrote for a point, by its name ("stop cap 800 wait 60 face next"),
    /// written back on its line; <paramref name="clear"/>: the pilot's clear line (NaN: none).
    /// </summary>
    public static string GpsList(RoutePath p, double waterLitres = double.NaN, double thrust = 1, double brake = -1,
        IDictionary<string, string> terms = null, double clear = double.NaN)
    {
        if (p == null) return "";
        if (!RouteExport.Parse(RouteExport.Build(p, 1, "load", thrust, brake), out var r)) return "";
        if (brake <= 0) brake = thrust;
        var sb = new StringBuilder();
        sb.Append("# Protogen Systems Map Companion Route Planner: route to ").Append(Name(p.TargetName)).Append('\n');
        sb.Append("# ").Append(Fmt.Dist(p.Distance)).Append("   ETA ").Append(double.IsNaN(p.Eta) ? "unknown" : Fmt.Time(p.Eta));
        if (!double.IsNaN(waterLitres) && waterLitres > 0) sb.Append("   water ").Append(RouteFuel.Volume(waterLitres));
        if (p.MaxAccel > 0) sb.Append("   accel ").Append((p.MaxAccel / 9.81).ToString("0.00", Inv)).Append(" g");
        sb.Append('\n');
        sb.Append("# Planned from ").Append(Xyz(p.Start)).Append('\n');
        sb.Append("# ").Append(StopNote(r.Stop)).Append('\n');
        foreach (var b in r.Borders) sb.Append("# Sector border ").Append(b.From).Append(" > ").Append(b.To).Append(" at ").Append(Xyz(b.Pos)).Append('\n');
        foreach (var x in HostileZones.On(p, p.Zones)) sb.Append("# Hostile zone: ").Append(Name(HostileZones.Say(x))).Append('\n');
        sb.Append("# stop = come to rest there.  through N = pass it at up to N m/s, already turning for the next point\n");
        sb.Append("# (no number: as fast as the turn allows).  within N = how close counts as reached, in metres.\n");
        sb.Append("# top = top speed, m/s.  burn, brake = share of thrust for speeding up and slowing down, %.\n");
        sb.Append("top ").Append(Math.Floor(Math.Max(1, p.MaxSpeed)).ToString("0", Inv)).Append('\n');
        sb.Append("burn ").Append(Pct(thrust)).Append('\n');
        sb.Append("brake ").Append(Pct(brake)).Append('\n');
        if (!double.IsNaN(clear) && clear > 0) sb.Append("clear ").Append(Math.Round(clear).ToString("0", Inv)).Append('\n');

        var keep = KeptPoints(r, p.Start, CurveSlack(p));
        int n = 0, leg = 0;
        for (int i = 0; i < r.Points.Count; i++)
        {
            var w = r.Points[i];
            double speed = double.NaN;
            if (w.Kind == "curve")
            {
                if (!keep[i]) continue;
                double corner = (p.Curved ? p.Final : p.Legs[Math.Min(leg, p.Legs.Count - 1)]).CornerSpeed;
                if (!double.IsInfinity(corner)) speed = corner;
            }
            else if (!p.Curved && w.Kind != "target" && leg < p.Legs.Count - 1)
            {
                var l = p.Legs[leg++];
                speed = l.ExitSpeed > 1 ? l.ExitSpeed : l.EndSpeed;
            }
            n++;
            // what the pilot wrote for this point (not for the planner's own curve points)
            string own = null;
            if (terms != null && w.Kind != "curve") terms.TryGetValue(w.Name ?? "", out own);
            bool stopHere = w.Kind == "target" || own == Stop || (own != null && own.StartsWith(Stop + " "));
            if (own != null) own = own == Stop ? "" : own.StartsWith(Stop + " ") ? own.Substring(Stop.Length + 1) : own;
            var line = new StringBuilder("GPS:").Append(n).Append(' ');
            if (stopHere) line.Append(Stop);
            else { line.Append(Through); if (speed > 1) line.Append(' ').Append(Math.Floor(Math.Min(speed, p.MaxSpeed)).ToString("0", Inv)); }
            line.Append(' ').Append(Within).Append(' ').Append(Math.Round(w.Arrive).ToString("0", Inv));
            if (!string.IsNullOrEmpty(own)) line.Append(' ').Append(own);
            line.Append(' ').Append(Name(w.Kind == "curve" && w.Name.StartsWith("Curving to ") ? "Arc to " + w.Name.Substring(11) : w.Name)).Append(':').Append(G(w.Pos.X)).Append(':').Append(G(w.Pos.Y)).Append(':').Append(G(w.Pos.Z)).Append(':');
            sb.Append(line).Append('\n');
        }
        return sb.ToString();
    }

    /// <summary>What the copy puts on the clipboard: the planner's flight list, lines for NAVOS's Journey, or GPS lines alone.</summary>
    public enum Format { FlightList, Navos, Gps }

    public static Format FormatOf(string s) => Enum.TryParse<Format>(s, true, out var f) ? f : Format.FlightList;

    /// <summary>A flight list (the text <see cref="GpsList"/> writes, with the pilot's edits) in the format asked for.
    /// A list that can't be read comes back as it is.</summary>
    public static string As(string flightList, Format f) =>
        f == Format.Navos ? Journey(flightList) ?? flightList : f == Format.Gps ? PlainGps(flightList) ?? flightList : flightList;

    /// <summary>
    /// The flight list as steps for the NAVOS script's Journey: one line per point,
    /// <code>&lt;speed&gt; &lt;stop&gt; GPS:name:x:y:z: [thrust 0-1]</code>
    /// to paste between a route's Start and End lines in that block's Custom Data (the markers are not written, so the
    /// lines go into whichever route the pilot picks). Speed is the list's top speed, or the point's cap when lower.
    /// Every point is a stop: NAVOS flies a point marked false at the line's speed for the whole leg and ends the
    /// journey unless it passes within 100 m, so the planner's turn speeds have no equal there. Waits, facings and
    /// "within" are left out. The through points that only shape a curved leg ("Arc to ...") are left out too:
    /// NAVOS flies straight legs, and a stop at each would be a flip and a brake every few hundred km.
    /// Null when the list can't be read or has no points.
    /// </summary>
    public static string Journey(string flightList)
    {
        var r = FlightList.Parse(flightList);
        if (r.Error != null || r.Points.Count == 0) return null;
        double top = r.Top > 0 ? r.Top : 50000;
        var pts = new List<FlightList.Point>();
        for (int i = 0; i < r.Points.Count; i++)
            if (i == r.Points.Count - 1 || !(r.Points[i].Through && r.Points[i].Name.StartsWith("Arc to "))) pts.Add(r.Points[i]);
        int arcs = r.Points.Count - pts.Count;
        var sb = new StringBuilder();
        sb.Append("// Route to ").Append(Name(pts[pts.Count - 1].Name)).Append(", ").Append(pts.Count)
          .Append(pts.Count == 1 ? " point" : " points").Append(". Paste between a Journey's Start and End lines.\n");
        if (arcs > 0) sb.Append("// The curved leg is flown straight (").Append(arcs).Append(arcs == 1 ? " arc point" : " arc points").Append(" left out).\n");
        for (int i = 0; i < pts.Count; i++)
        {
            var w = pts[i];
            double speed = top, cap = Cap(w.Terms);
            if (cap > 0 && cap < speed) speed = cap;
            sb.Append(Math.Floor(Math.Max(1, speed)).ToString("0", Inv)).Append(" true ");
            sb.Append("GPS:").Append(i + 1).Append(' ').Append(Name(w.Name)).Append(':').Append(G(w.Pos.X)).Append(':').Append(G(w.Pos.Y)).Append(':').Append(G(w.Pos.Z)).Append(':');
            if (r.Burn > 0 && r.Burn < 100) sb.Append(' ').Append(Math.Max(0.01, r.Burn / 100).ToString("0.##", Inv));
            sb.Append('\n');
        }
        return sb.ToString();
    }

    /// <summary>The flight list as GPS lines alone, in flight order: nothing but GPS:name:x:y:z: per point, for the
    /// game's GPS tab or any script that takes GPS lines. Null when the list can't be read or has no points.</summary>
    public static string PlainGps(string flightList)
    {
        var r = FlightList.Parse(flightList);
        if (r.Error != null || r.Points.Count == 0) return null;
        var sb = new StringBuilder();
        for (int i = 0; i < r.Points.Count; i++)
        {
            var w = r.Points[i];
            sb.Append("GPS:").Append(i + 1).Append(' ').Append(Name(w.Name)).Append(':').Append(G(w.Pos.X)).Append(':').Append(G(w.Pos.Y)).Append(':').Append(G(w.Pos.Z)).Append(":\n");
        }
        return sb.ToString();
    }

    /// <summary>The cap among a point's terms ("cap 800 wait 60"), m/s; 0: none.</summary>
    private static double Cap(string terms)
    {
        var t = (terms ?? "").Split(' ');
        for (int i = 0; i + 1 < t.Length; i++)
            if (t[i] == "cap" && double.TryParse(t[i + 1], NumberStyles.Float, Inv, out double v) && v > 0) return v;
        return 0;
    }

    /// <summary>Which points go in the list: all but the curve points a straight line between their neighbours
    /// replaces within <paramref name="slack"/> metres.</summary>
    private static bool[] KeptPoints(RouteExport.Parsed r, V3 start, double slack)
    {
        var pts = r.Points; var keep = new bool[pts.Count];
        for (int i = 0; i < pts.Count; i++) keep[i] = pts[i].Kind != "curve";
        for (int i = 0; i < pts.Count; i++)
        {
            if (keep[i]) continue;
            int j = i; while (j < pts.Count && pts[j].Kind == "curve") j++;
            if (j >= pts.Count) break;
            Thin(i - 1, j);
            i = j;
        }
        return keep;

        V3 At(int k) => k < 0 ? start : pts[k].Pos;
        void Thin(int a, int b)
        {
            int far = -1; double worst = slack;
            for (int k = a + 1; k < b; k++)
            {
                double d = V3.SegmentDistance(At(a), At(b), At(k), out _);
                if (d > worst) { worst = d; far = k; }
            }
            if (far < 0) return;
            keep[far] = true; Thin(a, far); Thin(far, b);
        }
    }

    private static string StopNote(string why) =>
        why == "station" ? "The stop is short of the station"
        : why == "world" || why == "well" || why == "surface" ? "The stop is above the world"
        : why == "sol" ? "The stop is at Sol's no-fly sphere"
        : why == "offset" ? "The stop is short of the point"
        : "The stop is at the point";

    private static string Pct(double f) => Math.Round(Math.Max(0.01, Math.Min(1, f)) * 100).ToString("0", Inv);
    private static string G(double v) => Math.Round(v, 2).ToString("0.##", Inv);
    private static string Xyz(V3 p) => G(p.X) + ", " + G(p.Y) + ", " + G(p.Z);
    /// <summary>A name inside a GPS line: no colons or line breaks.</summary>
    private static string Name(string s) => (s ?? "").Replace(':', ' ').Replace('\n', ' ').Replace('\r', ' ').Trim();
}
