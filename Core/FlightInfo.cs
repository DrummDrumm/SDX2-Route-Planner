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
            Add("", Fmt.Dist(first.Distance) + "  in " + Time(first.Eta));
            Add("Then", Names.Short(n + 1 < p.Waypoints.Count ? p.Waypoints[n + 1].Name : p.TargetName ?? ""));
        }
        double top = 0;
        foreach (var l in p.Legs) top = Math.Max(top, l.PeakSpeed);
        Add("Speed", Fmt.Speed(s.ShipVel.Length) + "  top " + Fmt.Speed(top));
        if (first.HasBurnPlan && first.FlipAt > 0 && first.BrakeTime > 1 && phase != BurnGuide.Phase.Brake) Add("Flip", "in " + Time(first.BurnTime + first.CoastTime));
        if (borders != null && borders.Count > 0)
        {
            var b = borders[0];
            Add("Border", (b.From?.Dx ?? "open space") + " > " + (b.To?.Dx ?? "open space") + (b.To != null ? " " + b.To.Name : "") + "  " + Fmt.Dist(V3.Distance(s.ShipPos, b.Pos))
                + (borders.Count > 1 ? "  (+" + (borders.Count - 1) + ")" : ""));
        }
        if (s.WaterRate > 0 && s.MaxAccel > 0.01 && s.WaterCap > 0)
        {
            double used = RouteFuel.Litres(p, s.MaxAccel, s.WaterRate), left = RouteFuel.LeftAfter(s.Water, s.WaterCap, used);
            if (used > 0) Add("Water", Fmt.Num(s.Water / s.WaterCap * 100, "0") + " % now, " + (left <= 0 ? "dry before the end" : Fmt.Num(left * 100, "0") + " % on arrival"), RouteFuel.Low(s.Water, s.WaterCap, used));
        }
        if (p.Final.TooFastToStop) Add("Warning", "too fast to stop there", true);
        return f;
    }

    /// <summary>The sector borders along the rest of the route.</summary>
    public static List<(V3 Pos, SystemData.Sector From, SystemData.Sector To)> Borders(RoutePath p, V3 ship)
    {
        var pts = new List<V3> { ship };
        for (int i = p.Next; i < p.Waypoints.Count; i++) pts.Add(p.Waypoints[i].Pos);
        pts.Add(p.Target);
        return RouteHandoff.Crossings(pts);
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
