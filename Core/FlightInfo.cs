using System;
using System.Collections.Generic;

namespace SDX2_RoutePlanner;

/// <summary>
/// The route being flown, in figures: how far and how long to the destination and the next point, what comes next
/// (a flip, a sector border), speed and water. For the list in the autopilot block while it flies, else the planned
/// route. Shown on the HUD, on the System Map's full map, and handed to a map plugin (RouteApi.FlightInfo).
/// </summary>
public sealed class FlightInfo
{
    public struct Row { public string Label, Value; public bool Warn; }

    /// <summary>Who flies it and what the ship is doing: "AUTOPILOT  BRAKE".</summary>
    public string Status = "";
    public string Destination = "";
    public bool Autopilot;
    public readonly List<Row> Rows = new List<Row>();

    // the same flight laid out as the Route Plan's route info (DrawPlan)
    private RoutePath path;
    private double water = double.NaN; // litres the rest of the route burns
    private MapSnapshot snap;
    private BurnGuide.Phase doingNow;
    private IList<(V3 Pos, SystemData.Sector From, SystemData.Sector To)> ahead;
    /// <summary>The label / value rows of <see cref="DrawPlan"/>, in the colours of the theme now (it is the map's while
    /// drawn there, the planner's own elsewhere, so they aren't kept).</summary>
    public List<PlanPanel.InfoRow> Detail => PlanRows(snap, doingNow, ahead);

    /// <summary>The time, or "--" when it isn't known (no thrust read and not moving toward it).</summary>
    public static string Time(double s) => double.IsNaN(s) || double.IsInfinity(s) || s < 0 ? "--" : Fmt.Time(s);

    /// <summary>Null with no route. borders: the crossings ahead (<see cref="Borders"/>).</summary>
    public static FlightInfo Make(RoutePath p, MapSnapshot s, BurnGuide.Phase phase, bool autopilot, IList<(V3 Pos, SystemData.Sector From, SystemData.Sector To)> borders)
    {
        if (p == null || s == null || p.Legs.Count == 0) return null;
        var f = new FlightInfo { Autopilot = autopilot, Destination = Names.Short(p.TargetName ?? "") };
        string doing = phase == BurnGuide.Phase.None ? "" : "  " + phase.ToString().ToUpperInvariant();
        f.Status = (autopilot ? "AUTOPILOT" : "MANUAL") + doing;
        void Add(string label, string value, bool warn = false) => f.Rows.Add(new Row { Label = label, Value = value, Warn = warn });
        int n = p.Next, count = p.Waypoints.Count + 1;
        bool last = n >= p.Waypoints.Count;
        var first = p.First;
        Add("Destination", f.Destination + "  " + Fmt.Dist(p.Distance));
        Add("ETA", Time(p.Eta));
        if (!last)
        {
            Add("Next", Names.Short(p.Waypoints[n].Name) + " (" + (n + 1) + " of " + count + ")");
            ToNext(p, out var toNext, out var nextEta);
            Add("", Fmt.Dist(toNext) + "  in " + Time(nextEta));
            Add("Then", Names.Short(n + 1 < p.Waypoints.Count ? p.Waypoints[n + 1].Name : p.TargetName ?? ""));
        }
        double top = 0;
        foreach (var l in p.Legs) top = Math.Max(top, l.PeakSpeed);
        Add("Speed", Fmt.Speed(s.ShipVel.Length) + "  top " + Fmt.Speed(top));
        if (first.HasBurnPlan && first.FlipAt > 0 && first.BrakeTime > 1 && phase != BurnGuide.Phase.Brake) Add("Flip", "in " + Time(first.BurnTime + first.CoastTime));
        if (borders != null && borders.Count > 0)
        {
            var b = borders[0];
            Add("Border", (b.From?.Dx ?? "open space") + " > " + (b.To?.Dx ?? "open space") + (b.To != null ? " " + b.To.Name : "") + "  " + Fmt.Dist(Along(p, b.Pos))
                + (borders.Count > 1 ? "  (+" + (borders.Count - 1) + ")" : ""));
        }
        if (s.WaterRate > 0 && s.MaxAccel > 0.01 && s.WaterCap > 0)
        {
            double used = RouteFuel.Litres(p, s.MaxAccel, s.WaterRate), left = RouteFuel.LeftAfter(s.Water, s.WaterCap, used);
            if (used > 0) f.water = used;
            if (used > 0) Add("Water", Fmt.Num(s.Water / s.WaterCap * 100, "0") + " % now, " + (left <= 0 ? "dry before the end" : Fmt.Num(left * 100, "0") + " % on arrival"), RouteFuel.Low(s.Water, s.WaterCap, used));
        }
        if (p.Final.TooFastToStop) Add("Warning", "too fast to stop there", true);
        f.path = p; f.snap = s; f.doingNow = phase; f.ahead = borders;
        return f;
    }

    /// <summary>The route info rows as the Route Plan has them, for the flight under way: what is ahead of the ship now.</summary>
    private List<PlanPanel.InfoRow> PlanRows(MapSnapshot s, BurnGuide.Phase phase, IList<(V3 Pos, SystemData.Sector From, SystemData.Sector To)> borders)
    {
        var T = MapTheme.Current; var p = path; var r = p.First; var fin = p.Final;
        var l = new List<PlanPanel.InfoRow>();
        void Row(string label, string value, MapColor col) => l.Add(new PlanPanel.InfoRow(label, value, col));
        int n = p.Next, count = p.Waypoints.Count + 1;
        Row("To", fin.TargetSector.Dx + " " + fin.TargetSector.Name + (fin.StationAtTarget != null ? "  (" + Names.Short(fin.StationAtTarget.Name) + ")" : ""), T.Text);
        if (n < p.Waypoints.Count)
        {
            ToNext(p, out var toNext, out var nextEta);
            Row("Next point", Names.Short(p.Waypoints[n].Name) + " (" + (n + 1) + " of " + count + ")   " + Fmt.Dist(toNext) + " in " + Time(nextEta), T.Detour);
            Row("Then", Names.Short(n + 1 < p.Waypoints.Count ? p.Waypoints[n + 1].Name : p.TargetName ?? ""), T.Detour);
        }
        foreach (var x in HostileZones.On(p, p.Zones)) Row("HOSTILE", HostileZones.Say(x), T.Warn);
        Row("Speed", Fmt.Speed(s.ShipVel.Length), T.Text);
        if (s.InGravity) Row("GRAVITY", "in " + (s.GravityName ?? "a planet") + "'s well, " + Fmt.Num(s.GravityG, "0.00") + " g", T.Warn);
        if (fin.TooFastToStop) Row("OVERSHOOT", "too fast to stop at " + Names.Short(p.TargetName ?? "the end"), T.Warn);
        string leg1 = p.Legs.Count > 1 ? " (leg 1)" : "";
        if (r.HasBurnPlan)
        {
            // what is left of the leg: a burn or coast already over isn't listed
            var left = new List<string>();
            if (r.BurnTime > 1) left.Add("burn " + Fmt.Time(r.BurnTime));
            if (r.CoastTime > 1) left.Add("coast " + Fmt.Time(r.CoastTime));
            if (r.BrakeTime > 1) left.Add("brake " + Fmt.Time(r.BrakeTime));
            if (left.Count > 0) Row("Remaining" + leg1, string.Join("   ", left), T.Burn);
            if (r.FlipAt > 0 && r.BrakeTime > 1 && phase != BurnGuide.Phase.Brake) Row("Flip" + leg1, "in " + Fmt.Dist(r.FlipAt) + "  (T+" + Fmt.Time(r.BurnTime + r.CoastTime) + ")", T.Brake);
            Row("Accel", Fmt.Num(r.MaxAccel, "0.0") + " m/s²  (" + Fmt.Num(r.MaxAccel / 9.81, "0.00") + " g)", T.Dim);
        }
        if (!double.IsNaN(water))
        {
            double end = RouteFuel.LeftAfter(s.Water, s.WaterCap, water);
            Row("Water", RouteFuel.Volume(water) + ":  " + Fmt.Num(s.Water / s.WaterCap * 100, "0") + " % now → " + (end <= 0 ? "dry before " : Fmt.Num(end * 100, "0") + " % at ")
                + Names.Short(p.TargetName ?? "destination"), RouteFuel.Low(s.Water, s.WaterCap, water) ? T.Warn : T.Coast);
        }
        Row("Closing", Fmt.Speed(r.ClosingSpeed) + "   drift " + Fmt.Speed(r.LateralSpeed), r.LateralSpeed > Math.Max(50, Math.Abs(r.ClosingSpeed) * 0.1) ? T.Border : T.Dim);
        if (borders == null || borders.Count == 0) Row("Borders", "none: stays in " + SystemData.SectorAt(s.ShipPos).Dx + " (no Nexus transfer)", T.Dim);
        else
        {
            const int shown = 3;
            for (int i = 0; i < Math.Min(shown, borders.Count); i++)
            {
                var b = borders[i];
                Row(i == 0 ? "Borders" : "", (b.From?.Dx ?? "open space") + " → " + (b.To?.Dx ?? "open space") + (b.To != null ? " " + b.To.Name : "") + " @ " + Fmt.Dist(Along(p, b.Pos)), T.Border);
            }
            if (borders.Count > shown) Row("", "+ " + (borders.Count - shown) + " more (Nexus transfers: stay in the seat)", T.Border);
        }
        return l;
    }

    /// <summary>
    /// How far along the line flown to the next point, and how long by the burn plan. A leg ends at the next point
    /// unless the route curves through it (one leg to each point the ship rests at): then up to where the curve passes it.
    /// </summary>
    public static void ToNext(RoutePath p, out double dist, out double eta)
    {
        var g = p.First; dist = g.Distance; eta = g.Eta;
        if (p.Next >= p.Waypoints.Count || V3.Distance(g.Target, p.Waypoints[p.Next].Pos) < 1) return;
        g.Nearest(p.Waypoints[p.Next].Pos, out dist);
        eta = g.TimeAt(dist);
    }

    /// <summary>How far along the route a point on it is, along the line flown (curves and all), as the Route Plan measures.</summary>
    private static double Along(RoutePath p, V3 at)
    {
        double sum = 0, best = double.MaxValue, res = 0;
        foreach (var g in p.Legs)
        {
            double off = g.Nearest(at, out var along);
            if (off < best) { best = off; res = sum + along; }
            sum += g.Distance;
        }
        return res;
    }

    /// <summary>
    /// The flight info laid out as the Route Plan is: its header, who flies and what the ship is doing, the big figures,
    /// the timeline and the route info rows, then SHOW ON HUD and CLOSE. The last rows are left out on a screen too short for them.
    /// </summary>
    public Hit DrawPlan(PanelUi ui, float x, float y, float w, float screenH, float px, bool onHud, string note = null)
    {
        var c = ui.C; var T = MapTheme.Current;
        bool timeline = path.First.HasBurnPlan;
        float pad = px * 1.1f, sp = px * 0.9f, head = PanelStyle.HeaderH(px), top = px * 1.7f, foot = (note == null ? 0 : px * 1.4f) + px * 3.0f;
        var rows = Detail;
        while (rows.Count > 3 && y + head + top + PlanPanel.InfoH(px, timeline, rows.Count) + foot > screenH - px) rows.RemoveAt(rows.Count - 1);
        var hit = new Hit { Panel = new Box(x, y, w, head + top + PlanPanel.InfoH(px, timeline, rows.Count) + foot) };
        PanelStyle.Frame(c, hit.Panel, px / 12f, px, "FLIGHT INFO  to " + Destination, path.Final.TargetSector.Dx, PlanPanel.Panel);
        float ty = y + head, iw = w - pad * 2;
        PlanPanel.FitText(c, Status, x + pad, ty, sp, T.Accent, iw);
        ty += top;
        PlanPanel.DrawInfo(c, x + pad, ty, iw, px, PlanPanel.Tiles(path, snap, water), timeline ? path.First : null, path.Legs.Count > 1, rows);
        if (note != null) PlanPanel.FitText(c, note, x + pad, hit.Panel.Bottom - foot + px * 0.1f, sp * 0.85f, PlanPanel.Dim, iw);
        float by = hit.Panel.Bottom - px * 2.6f, gap = px * 0.6f, bw = iw - gap;
        hit.Hud = ui.Button(new Box(x + pad, by, bw * 0.62f, px * 1.9f), onHud ? "HIDE ON HUD" : "SHOW ON HUD", px, PlanPanel.Go, onHud);
        hit.Close = ui.Button(new Box(x + pad + bw * 0.62f + gap, by, bw * 0.38f, px * 1.9f), "CLOSE", px, PlanPanel.Dim);
        return hit;
    }

    /// <summary>The sector borders along the rest of the route: where its legs' line (curves and all) crosses them, the
    /// crossings the Route Plan lists.</summary>
    public static List<(V3 Pos, SystemData.Sector From, SystemData.Sector To)> Borders(RoutePath p)
    {
        var found = new List<(V3, SystemData.Sector, SystemData.Sector)>();
        foreach (var g in p.Legs)
            foreach (var x in g.BordersCrossed()) found.Add((x.Pos, x.From, x.To));
        return found;
    }

    public const float WidthPx = 25;
    public float Height(float px, bool buttons, string note = null) => PanelStyle.HeaderH(px) + px * 1.5f * (Rows.Count + 1) + (note == null ? 0 : px * 1.4f) + (buttons ? px * 2.6f : 0) + px * 0.7f;

    public struct Hit { public Box Panel; public bool Hud, Close; }

    /// <summary>The panel, with its top left at x, y. ui: with its buttons (SHOW ON HUD, CLOSE); null: the figures alone.</summary>
    public Hit Draw(IMapCanvas c, PanelUi ui, float x, float y, float w, float px, bool onHud = false, string note = null)
    {
        var t = MapTheme.Current;
        var hit = new Hit { Panel = new Box(x, y, w, Height(px, ui != null, note)) };
        PanelStyle.Frame(c, hit.Panel, px / 12f, px, "ROUTE IN FLIGHT", null, PlanPanel.Panel);
        float pad = px * 1.1f, sp = px * 0.95f, ty = y + PanelStyle.HeaderH(px), lw = c.TextWidth("Destination", sp) + px;
        void Fit(string s, float fx, float size, MapColor col)
        {
            float room = x + w - pad - fx, k = Math.Min(1f, room / Math.Max(1f, c.TextWidth(s, size)));
            c.Text(s, fx, ty + size * (1 - k) / 2, size * k, col);
        }
        Fit(Status, x + pad, sp, t.Accent); ty += px * 1.5f;
        foreach (var r in Rows)
        {
            if (r.Label.Length > 0) c.Text(r.Label, x + pad, ty, sp, PlanPanel.Dim);
            Fit(r.Value, x + pad + lw, sp, r.Warn ? t.Warn : PlanPanel.Text); ty += px * 1.5f;
        }
        if (note != null) { Fit(note, x + pad, sp * 0.85f, PlanPanel.Dim); ty += px * 1.4f; }
        if (ui == null) return hit;
        ty += px * 0.4f;
        float gap = px * 0.6f, bw = w - pad * 2 - gap;
        hit.Hud = ui.Button(new Box(x + pad, ty, bw * 0.62f, px * 1.9f), onHud ? "HIDE ON HUD" : "SHOW ON HUD", px * 0.9f, PlanPanel.Go, onHud);
        hit.Close = ui.Button(new Box(x + pad + bw * 0.62f + gap, ty, bw * 0.38f, px * 1.9f), "CLOSE", px * 0.9f, PlanPanel.Dim);
        return hit;
    }
}
