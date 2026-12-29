using System;
using System.Collections.Generic;
using System.Globalization;

namespace SDX2_RoutePlanner;

/// <summary>
/// Reads a flight list (the text <see cref="RoutePrint.GpsList"/> writes, or one written by hand) and works out what
/// an edited list changes in the planned route: the limits (top, burn, brake), your waypoints and the destination,
/// detours taken out, and the terms the planner only carries along (stop on a waypoint, cap, wait, face, clear).
/// The planner still plans: the points it puts in itself (detours, the points of a curved leg) and each point's speed
/// and reach are written again from the plan, so editing those does nothing; deleting a detour's line removes it.
/// </summary>
public static class FlightList
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public sealed class Point
    {
        public string Name = "";
        public V3 Pos;
        /// <summary>The line says stop.</summary>
        public bool Stop;
        /// <summary>The line says through (a line with neither word is a stop).</summary>
        public bool Through;
        /// <summary>The speed written after through, m/s (NaN: none).</summary>
        public double Speed = double.NaN;
        /// <summary>The reach written after within, metres (0: none). On a parabolic route's turn point: the turn's cut.</summary>
        public double Within;
        /// <summary>The terms the planner carries along as written: "cap 800 wait 60 face next" (empty: none).</summary>
        public string Terms = "";
        /// <summary>Its line in the text, from 1.</summary>
        public int Line;
    }

    public sealed class Read
    {
        /// <summary>NaN: not in the text.</summary>
        public double Top = double.NaN, Burn = double.NaN, Brake = double.NaN, Clear = double.NaN;
        public readonly List<Point> Points = new List<Point>();
        /// <summary>The first thing wrong ("Line 14: ..."), or null.</summary>
        public string Error;
    }

    /// <summary>Reads the text. Comment lines (#) and blank lines are skipped; anything else that is not a setting or
    /// a GPS line is an error.</summary>
    public static Read Parse(string text)
    {
        var r = new Read();
        var lines = (text ?? "").Replace("\r", "").Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].Trim();
            if (line.Length == 0 || line.StartsWith("#")) continue;
            string where = "Line " + (i + 1) + ": ";
            if (line.StartsWith("GPS:", StringComparison.OrdinalIgnoreCase))
            {
                var p = ReadPoint(line, out string err);
                if (p == null) { r.Error = r.Error ?? where + err; continue; }
                p.Line = i + 1;
                r.Points.Add(p);
                continue;
            }
            var t = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            string key = t[0].ToLowerInvariant();
            if (key != "top" && key != "burn" && key != "brake" && key != "clear") { r.Error = r.Error ?? where + "not a setting or a GPS line"; continue; }
            if (t.Length < 2 || !Num(t[1], out double v) || v < 0) { r.Error = r.Error ?? where + key + " needs a number"; continue; }
            if (key == "top") r.Top = v; else if (key == "burn") r.Burn = v; else if (key == "brake") r.Brake = v; else r.Clear = v;
        }
        return r;
    }

    private static Point ReadPoint(string line, out string err)
    {
        err = null;
        var parts = line.Split(':');
        if (parts.Length < 5) { err = "a GPS line is GPS:name:x:y:z:"; return null; }
        if (!Num(parts[2], out double x) || !Num(parts[3], out double y) || !Num(parts[4], out double z)) { err = "can't read the coordinates"; return null; }
        var p = new Point { Pos = new V3(x, y, z) };
        var t = parts[1].Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
        int i = 0;
        // the number in front (GPS:3 ...), when a term or a name follows it
        if (t.Length > 1 && int.TryParse(t[0], NumberStyles.None, Inv, out _)) i = 1;
        var terms = new List<string>();
        for (; i < t.Length; i++)
        {
            string k = t[i].ToLowerInvariant();
            bool next = i + 1 < t.Length;
            if (k == "stop") p.Stop = true;
            else if (k == "through") { p.Through = true; if (next && Num(t[i + 1], out double sp)) { p.Speed = sp; i++; } }
            else if (k == "within" && next && Num(t[i + 1], out double wr)) { p.Within = Math.Max(0, wr); i++; }
            else if (k == "cap" && next && Num(t[i + 1], out double cap) && cap > 0) { terms.Add("cap " + t[i + 1]); i++; }
            else if ((k == "burn" || k == "brake") && next && Num(t[i + 1].TrimEnd('%'), out double pc) && pc > 0 && pc <= 100) { terms.Add(k + " " + t[i + 1].TrimEnd('%')); i++; }
            else if (k == "wait" && next && Time(t[i + 1])) { terms.Add("wait " + t[i + 1].ToLowerInvariant()); i++; }
            else if (k == "face" && next && Facing(t[i + 1])) { terms.Add("face " + t[i + 1].ToLowerInvariant()); i++; }
            else break;
        }
        p.Name = string.Join(" ", t, i, t.Length - i).Trim();
        p.Terms = string.Join(" ", terms);
        return p;
    }

    private static bool Num(string s, out double v) =>
        double.TryParse((s ?? "").Trim(), NumberStyles.Float, Inv, out v) && !double.IsNaN(v) && !double.IsInfinity(v);

    /// <summary>A wait: seconds, or a number with s, m or h ("90", "2m"); "go": until the pilot runs the script with go.</summary>
    private static bool Time(string s)
    {
        s = (s ?? "").Trim().ToLowerInvariant();
        if (s == "go") return true;
        if (s.Length > 1 && (s.EndsWith("s") || s.EndsWith("m") || s.EndsWith("h"))) s = s.Substring(0, s.Length - 1);
        return Num(s, out double v) && v >= 0;
    }

    private static bool Facing(string s)
    {
        s = (s ?? "").ToLowerInvariant();
        return s == "next" || s == "ahead" || s == "back";
    }

    /// <summary>
    /// The flight list in a programmable block's Custom Data, as the Route Autopilot script reads it: the lines at
    /// the top (above any [tag]) and under a tag ending in "Flight List]".
    /// </summary>
    public static string Section(string customData)
    {
        var sb = new System.Text.StringBuilder(); bool inside = true;
        foreach (var raw in (customData ?? "").Replace("\r", "").Split('\n'))
        {
            string line = raw.Trim();
            if (line.StartsWith("[") && line.EndsWith("]")) { inside = line == "[Flight List]" || line.EndsWith(" Flight List]"); continue; }
            if (inside && line.Length > 0) sb.Append(line).Append('\n');
        }
        return sb.ToString();
    }

    /// <summary>
    /// The Route Autopilot script's Status section (a tag ending in "Status]" with a script=Route Autopilot line):
    /// its state ("flying" while it flies the list) and the point it is flying to, from 1. False when the Custom
    /// Data has none.
    /// </summary>
    public static bool Status(string customData, out string state, out int point)
    {
        state = ""; point = 0;
        bool inside = false, ours = false;
        foreach (var raw in (customData ?? "").Replace("\r", "").Split('\n'))
        {
            string line = raw.Trim();
            if (line.StartsWith("[") && line.EndsWith("]")) { inside = line.EndsWith(" Status]"); continue; }
            int eq = line.IndexOf('=');
            if (!inside || eq < 1) continue;
            string k = line.Substring(0, eq).Trim(), v = line.Substring(eq + 1).Trim();
            if (k == "script") ours = v == "Route Autopilot";
            else if (k == "state") state = v;
            else if (k == "point") int.TryParse(v, NumberStyles.None, Inv, out point);
        }
        return ours;
    }

    /// <summary>What an edited list changes.</summary>
    public sealed class Edit
    {
        public bool Ok;
        public string Error = "";
        /// <summary>NaN: as it was.</summary>
        public double Top = double.NaN, Burn = double.NaN, Brake = double.NaN;
        /// <summary>The clear line as written (NaN: none).</summary>
        public double Clear = double.NaN;
        /// <summary>The route's stops: your waypoints in order, then the destination.</summary>
        public readonly List<(string Name, V3 Pos)> Stops = new List<(string, V3)>();
        /// <summary>The last stop is the destination the route had.</summary>
        public bool DestinationKept;
        /// <summary>Detour points whose lines were taken out.</summary>
        public readonly List<V3> DetoursRemoved = new List<V3>();
        /// <summary>The terms carried along, by the stop's name ("stop cap 800 wait 60 face next").</summary>
        public readonly Dictionary<string, string> Terms = new Dictionary<string, string>();
    }

    /// <summary>
    /// Compares the edited text with the text it was made from (<paramref name="original"/>, written from
    /// <paramref name="p"/>). A line whose place is unchanged keeps what it was: one of your waypoints, the
    /// destination, or a point the planner put in (left to the planner). A line at a new place is a new waypoint,
    /// or the destination when it is last. <paramref name="target"/>: the destination itself (the list's last
    /// point is where the route stops, which may be short of it).
    /// </summary>
    public static Edit Plan(string original, string edited, RoutePath p, string targetName, V3 target)
    {
        var e = new Edit();
        var was = Parse(original);
        var now = Parse(edited);
        if (now.Error != null) { e.Error = now.Error; return e; }
        if (p == null || was.Points.Count == 0) { e.Error = "There is no route to change."; return e; }
        if (now.Points.Count == 0) { e.Error = "The list needs at least one GPS line."; return e; }

        if (!double.IsNaN(now.Top) && now.Top != was.Top) e.Top = now.Top;
        if (!double.IsNaN(now.Burn) && now.Burn != was.Burn) e.Burn = now.Burn;
        if (!double.IsNaN(now.Brake) && now.Brake != was.Brake) e.Brake = now.Brake;
        e.Clear = now.Clear;

        const double Same = 1;
        // what each of the original points is: -1 the destination, -2 a point of the planner's, else a waypoint's index
        var role = new int[was.Points.Count];
        var detour = new bool[was.Points.Count];
        for (int i = 0; i < was.Points.Count; i++)
        {
            role[i] = -2;
            if (i == was.Points.Count - 1) { role[i] = -1; continue; }
            for (int k = 0; k < p.Waypoints.Count; k++)
            {
                if (V3.Distance(p.Waypoints[k].Pos, was.Points[i].Pos) > Same) continue;
                if (p.Waypoints[k].User) role[i] = k; else detour[i] = true;
                break;
            }
        }

        var kept = new bool[was.Points.Count];
        int destAt = -1;
        foreach (var q in now.Points)
        {
            int m = -1;
            for (int i = 0; i < was.Points.Count && m < 0; i++)
                if (!kept[i] && V3.Distance(was.Points[i].Pos, q.Pos) <= Same) m = i;
            string name; V3 pos;
            if (m < 0) { name = q.Name; pos = q.Pos; }
            else
            {
                kept[m] = true;
                if (role[m] == -2) continue; // the planner's own point: planned again
                if (role[m] == -1) { name = q.Name.Length > 0 && q.Name != was.Points[m].Name ? q.Name : targetName; pos = target; destAt = e.Stops.Count; }
                else { var w = p.Waypoints[role[m]]; name = q.Name.Length > 0 && q.Name != was.Points[m].Name ? q.Name : w.Name; pos = w.Pick; }
            }
            if (string.IsNullOrWhiteSpace(name)) name = FreeName(e.Stops);
            e.Stops.Add((name, pos));
            string terms = ((q.Stop ? "stop " : "") + q.Terms).Trim();
            if (terms.Length > 0) e.Terms[name] = terms;
        }
        if (e.Stops.Count == 0) { e.Error = "The list has only the planner's own points: add a point, or keep the stop's line."; return e; }
        if (e.Stops.Count > RouteEstimate.MaxStops) { e.Error = (RouteEstimate.MaxStops - 1) + " waypoints at most."; return e; }
        e.DestinationKept = destAt == e.Stops.Count - 1;
        // the last point always stops: "stop" there says nothing
        string last = e.Stops[e.Stops.Count - 1].Name;
        if (e.Terms.TryGetValue(last, out var lt))
        {
            lt = lt == "stop" ? "" : lt.StartsWith("stop ") ? lt.Substring(5) : lt;
            if (lt.Length > 0) e.Terms[last] = lt; else e.Terms.Remove(last);
        }
        for (int i = 0; i < was.Points.Count; i++) if (detour[i] && !kept[i]) e.DetoursRemoved.Add(was.Points[i].Pos);
        e.Ok = true;
        return e;
    }

    private static string FreeName(List<(string Name, V3 Pos)> used)
    {
        for (int n = 1; ; n++)
        {
            string name = "Waypoint " + n;
            if (!used.Exists(u => u.Name == name)) return name;
        }
    }
}
