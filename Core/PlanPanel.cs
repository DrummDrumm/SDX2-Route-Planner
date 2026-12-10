using System;
using System.Collections.Generic;

namespace SDX2_RoutePlanner;

/// <summary>
/// The route plan's on-screen parts, drawn beside Flip and Burn's N list and in the full map (game-free, so the tests
/// render them): the route panel (limits, waypoints, summary, the COPY buttons), the full map's route card, and the
/// route card. Each draw returns what was clicked. Nothing here flies the ship: the plan is copied as text.
/// </summary>
public static class PlanPanel
{
    public static MapColor Panel => MapTheme.Current.ApPanel;
    public static MapColor Text => MapTheme.Current.ApText;
    public static MapColor Dim => MapTheme.Current.ApDim;
    public static readonly MapColor Stop = MapColor.Rgb(0xFF5A4A), Warn = MapColor.Rgb(0xFFB020);
    private static readonly MapColor GoGreen = MapColor.Rgb(0x3FD08A);
    /// <summary>The go colour in the theme's look: its accent (Tachi: its fine white, since its accent is red; Classic green).</summary>
    public static MapColor Go => MapTheme.Current.Style switch
    {
        ThemeStyle.Chart => GoGreen,
        ThemeStyle.Tachi => MapTheme.Current.Fine,
        _ => MapTheme.Current.Accent,
    };

    /// <summary>A centred button; returns its box.</summary>
    public static Box Button(IMapCanvas c, float cx, float y, float px, string text, MapColor accent, bool hover)
    {
        float w = c.TextWidth(text, px) + px * 2.4f, h = px * 1.9f;
        var b = new Box(cx - w / 2, y, w, h);
        PanelStyle.Button(c, b, px, text, accent, hover, false, true);
        return b;
    }

    /// <summary>What the panel says about the route.</summary>
    public static List<(string Text, MapColor Col)> ConfirmLines(RoutePath p, string copyKey)
    {
        var l = new List<(string, MapColor)>();
        int user = p.UserAhead, det = p.DetoursAhead - user;
        string via = (det > 0 ? "   " + det + (det == 1 ? " detour" : " detours") : "") + (user > 0 ? "   " + user + (user == 1 ? " waypoint" : " waypoints") : "");
        l.Add((Fmt.Dist(p.Distance) + "   ETA " + (double.IsNaN(p.Eta) ? "unknown" : Fmt.Time(p.Eta)) + via, Text));
        var stopAt = RouteExport.StopPoint(p, out var why, out double aside);
        double above = V3.Distance(stopAt, p.Target);
        var station = SystemData.StationNear(p.Target, RouteExport.StationRange);
        var under = why == "station" ? RouteExport.WorldUnder(p.Target, p.Clearance) : null;
        string stop = why == "station" ? "Stops " + Fmt.Dist(above) + (under != null ? (station?.Above > 0 ? " straight above " : " above ") : " short of ") + (station?.Name ?? "the station")
                + (under != null ? (station?.Above > 0 ? " (a ground facility on " + under.Name + ")" : ", on the side away from " + under.Name) : "")
            : why == "sol" ? "Stops at Sol's " + Fmt.Dist(SystemData.SolNoFly) + " no-fly sphere"
            : why == "world" ? (RouteExport.WorldUnder(stopAt, 1e12) is { } sw ? "Stops " + Fmt.Dist(V3.Distance(stopAt, sw.Pos) - sw.Radius) + " above " + sw.Name + "'s surface" : "Stops above the surface")
            : why == "surface" ? "Stops " + Fmt.Dist(above) + " straight above it (as low as your thrust holds)"
            : why == "well" ? "Stops " + Fmt.Dist(RouteExport.WellMargin) + " outside its gravity well"
            : why == "offset" ? "Stops " + Fmt.Dist(above) + " short of the point"
            : "Stops on the point";
        l.Add((stop, Text));
        if (aside > 1) l.Add(("Another ship stops there: yours stops " + Fmt.Dist(aside) + " to the side", Text));
        int bent = 0; double corner = double.PositiveInfinity;
        foreach (var leg in p.Legs) if (leg.Curved) { bent++; corner = Math.Min(corner, leg.CornerSpeed); }
        if (p.Curved && p.DetoursAhead > 0)
            l.Add(("Parabolic: curves through each point without stopping, one flip" + (double.IsInfinity(corner) ? "" : ", bends at up to " + Fmt.Speed(corner)), Text));
        else if (p.Legs.Count > 1)
            l.Add(("Flip and burn: slows at each point to turn" + (bent > 0 ? ", " + bent + (bent == 1 ? " leg bent" : " legs bent") : ""), Text));
        else if (bent > 0)
            l.Add(("Bent: curves up / down without stopping" + (double.IsInfinity(corner) ? "" : ", bend at up to " + Fmt.Speed(corner)), Text));
        int borders = 0;
        foreach (var leg in p.Legs) borders += leg.Crossings.Count;
        if (borders > 0) l.Add(("Crosses " + borders + (borders == 1 ? " sector border" : " sector borders") + " (Nexus transfers)", Warn));
        if (p.MaxAccel <= 0) l.Add(("Max acceleration unknown: the ship's own thrust is used", Warn));
        l.Add(("Asteroids are not looked for: watch Flip and Burn's own warning", Dim));
        l.Add(("Read-only: copy the plan as a GPS list" + (string.IsNullOrEmpty(copyKey) ? "" : " (" + copyKey + ")"), Dim));
        return l;
    }

    /// <summary>What was clicked on the full map's route card this frame.</summary>
    public struct CardHit { public bool Plan, Copy, Clear; }

    /// <summary>The route card's height at text size px.</summary>
    public static float MapCardHeight(float px) =>
        PanelStyle.HeaderH(px) + px * 1.3f + px * 1.9f + px * 0.5f + px * 1.1f + px * 0.5f;

    /// <summary>
    /// The full map's route card, at the top of the route panel and framed like it: the destination with CLEAR ROUTE,
    /// then ROUTE PLAN (opens the route panel) and COPY PLAN (the GPS list to the clipboard), and a hint line.
    /// </summary>
    public static CardHit MapCard(PanelUi ui, Box b, float px, string target, string hint)
    {
        var c = ui.C; var hit = new CardHit();
        PanelStyle.Frame(c, b, px / 12f, px, "ROUTE PLAN", null, Panel);
        float pad = px, y = b.Y + PanelStyle.HeaderH(px), cx = b.X + b.W / 2, rowH = px * 1.9f, iw = b.W - pad * 2;
        string to = "to " + Names.Short(target);
        float cp = px * 0.75f, cw = c.TextWidth("CLEAR ROUTE", cp) + px * 1.4f;
        hit.Clear = ui.Button(new Box(b.Right - pad - cw, y - px * 0.15f, cw, px * 1.3f), "CLEAR ROUTE", cp, Dim);
        float tw = iw - cw - px * 0.5f;
        c.Text(to, b.X + pad, y, Math.Min(px, tw / Math.Max(1f, c.TextWidth(to, 1))), Text);
        y += px * 1.3f;
        float w = Math.Max(c.TextWidth("ROUTE PLAN", px), c.TextWidth("COPY PLAN", px)) + px * 3, gap = px * 0.8f;
        float k = Math.Min(1f, iw / (w * 2 + gap));
        w *= k;
        hit.Plan = ui.Button(new Box(cx - gap / 2 - w, y, w, rowH), "ROUTE PLAN", px * k, Go);
        hit.Copy = ui.Button(new Box(cx + gap / 2, y, w, rowH), "COPY PLAN", px * k, CopyCol);
        y += rowH + px * 0.5f;
        float hp = Math.Min(px * 0.85f, iw / Math.Max(1f, c.TextWidth(hint, 1)));
        c.Text(hint, b.X + pad, y, hp, Dim);
        return hit;
    }

    /// <summary>The COPY buttons' colour: the theme's coast colour (Chart: light blue).</summary>
    public static MapColor CopyCol => MapTheme.Current.Style == ThemeStyle.Chart ? MapColor.Rgb(0x4FC3F7) : MapTheme.Current.Coast;

    /// <summary>What the mouse did in the route panel this frame.</summary>
    public struct RouteHit
    {
        /// <summary>COPY GPS LIST: the plan as a GPS list to the clipboard. VIEW TEXT: show it. CLOSE: put the panel away.</summary>
        public bool CopyGps, View, Cancel, ToggleAdd, Changed;
        public int Remove;
        public Box Panel;
    }

    /// <summary>
    /// The route panel: top speed, thrust caps for the burn and the brake, your own waypoints
    /// (added by picking them in F&amp;B's list or on the map), the route summary, and COPY GPS LIST / VIEW TEXT /
    /// CLOSE. Edits <paramref name="lim"/> in place. x, y = top-left (moved up to stay on screen),
    /// w = width.
    /// </summary>
    /// <summary>The Route Plan panel with no destination yet: its frame and what to do. Returns its box.</summary>
    public static Box EmptyPlan(PanelUi ui, float x, float y, float w, float screenH, float px, string mapKey)
    {
        var c = ui.C;
        float sp = px * 0.9f, pad = px * 1.1f, lh = px * 1.5f;
        var lines = new List<(string, MapColor)>
        {
            ("No destination yet", Text),
            ("Pick one in the list, or send a GPS point from the GPS tab.", Dim),
            ("Top speed, burn, brake and waypoints are set here,", Dim),
            ("and the plan is copied as text, once there is a route.", Dim),
        };
        if (!string.IsNullOrEmpty(mapKey)) lines.Add((mapKey + ": open or close this", Dim));
        float h = px * 2.4f + px * 0.6f + lines.Count * lh + px * 0.8f;
        y = Math.Max(px, Math.Min(y, screenH - h - px));
        var panel = new Box(x, y, w, h);
        PanelStyle.Frame(c, panel, px / 12f, px, "ROUTE PLAN", null, Panel);
        float ty = y + px * 2.4f + px * 0.6f;
        foreach (var (t, col) in lines)
        {
            float size = sp, room = w - pad * 2, tw = c.TextWidth(t, size);
            if (tw > room) size *= room / tw;
            c.Text(t, x + pad, ty, size, col); ty += lh;
        }
        return panel;
    }

    public static RouteHit RoutePanel(PanelUi ui, float x, float y, float w, float screenH, float px, RoutePath p, RouteLimits lim,
        double fnbCap, double fullAccel, IList<string> waypoints, bool adding, string copyKey, double now = 0, string addHint = null)
    {
        var c = ui.C;
        var hit = new RouteHit { Remove = -1 };
        // a line of text kept inside the panel: drawn smaller if it is too long, and cut short if that is not enough
        void Fit(string t, float fx, float fy, float size, MapColor col, float room = -1)
        {
            if (room < 0) room = x + w - px * 1.1f - fx;
            float tw = c.TextWidth(t, size);
            if (tw > room)
            {
                float small = Math.Max(size * 0.72f, size * room / tw);
                fy += (size - small) * 0.5f; size = small;
                if (c.TextWidth(t, size) > room)
                {
                    while (t.Length > 4 && c.TextWidth(t + "...", size) > room) t = t.Substring(0, t.Length - 1);
                    t = t.TrimEnd() + "...";
                }
            }
            c.Text(t, fx, fy, size, col);
        }
        if (fnbCap <= 0) fnbCap = RoutePlan.DefaultMaxSpeed;
        var lines = ConfirmLines(p, copyKey);
        const int infoN = 2;
        float sp = px * 0.9f, pad = px * 1.1f, row = px * 2.0f, lh = px * 1.3f;
        float h = px * 2.4f + row * 4 + lh * (infoN + 0.2f) + px * 0.8f + px * 1.6f + Math.Max(1, waypoints.Count) * lh * 1.15f + row + px * 0.8f + lines.Count * lh + px * 5.8f;
        y = Math.Max(px, Math.Min(y, screenH - h - px));
        var panel = hit.Panel = new Box(x, y, w, h);
        // the theme's frame and header (PanelStyle.HeaderH is the 2.4 px the rows start below)
        PanelStyle.Frame(c, panel, px / 12f, px, "ROUTE PLAN  to " + Names.Short(p.TargetName), p.Final.TargetSector.Dx, Panel);
        float labelW = c.TextWidth("Top speed", sp) + px * 1.4f, valueW = c.TextWidth("50.00 km/s max", sp) + px * 0.6f;
        float sx = x + pad + labelW, sw = w - pad * 2 - labelW - valueW, ty = y + px * 2.4f;

        // top speed
        double cap = lim.MaxSpeed > 0 ? Math.Min(lim.MaxSpeed, fnbCap) : fnbCap;
        c.Text("Top speed", x + pad, ty + (row - sp) / 2, sp, Dim);
        double v = ui.Slider("speed", new Box(sx, ty + row * 0.2f, sw, row * 0.6f), cap, Math.Min(1000, fnbCap), fnbCap, 500, Go);
        if (Math.Abs(v - cap) > 1) { lim.MaxSpeed = v >= fnbCap - 1 ? 0 : v; hit.Changed = true; }
        c.Text(Fmt.Speed(lim.MaxSpeed > 0 ? lim.MaxSpeed : fnbCap) + (lim.MaxSpeed > 0 ? "" : " max"), x + w - pad, ty + (row - sp) / 2, sp, Text, TextAnchor.Right);
        ty += row;

        // how the legs meet at each direction change: stop there (flip and burn), or curve through it (parabolic)
        c.Text("Legs", x + pad, ty + (row - sp) / 2, sp, Dim);
        float bw = (sw + valueW) / 2 - px * 0.3f;
        if (ui.Button(new Box(sx, ty + row * 0.1f, bw, row * 0.8f), "FLIP & BURN", sp, Go, !lim.Parabolic) && lim.Parabolic) { lim.Parabolic = false; hit.Changed = true; }
        if (ui.Button(new Box(sx + bw + px * 0.6f, ty + row * 0.1f, bw, row * 0.8f), "PARABOLIC", sp, Go, lim.Parabolic) && !lim.Parabolic) { lim.Parabolic = true; hit.Changed = true; }
        ty += row;

        // the caps: one for burning toward a point, one for braking
        for (int k = 0; k < 2; k++)
        {
            bool brake = k == 1;
            string label = brake ? "Brake" : "Burn", id = brake ? "brake" : "burn";
            float my = ty + (row - sp) / 2;
            c.Text(label, x + pad, my, sp, Dim);
            double pct = brake ? lim.BrakePct : lim.ThrustPct;
            double t = ui.Slider(id + "%", new Box(sx, ty + row * 0.2f, sw, row * 0.6f), pct, RouteLimits.MinThrustPct, 100, 1, brake ? Stop : Warn);
            if (Math.Abs(t - pct) > 0.01) { if (brake) lim.BrakePct = t; else lim.ThrustPct = t; hit.Changed = true; pct = t; }
            c.Text(Fmt.Num(pct, "0") + " % thrust", x + w - pad, my, sp, Text, TextAnchor.Right);
            ty += row;
        }

        // what each cap gives: thrust share and acceleration
        for (int k = 0; k < 2; k++)
        {
            double f = k == 0 ? lim.ThrustFraction() : lim.BrakeFraction();
            string t = (k == 0 ? "Burn " : "Brake ") + Fmt.Num(f * 100, "0") + " %  " + (fullAccel > 0 ? Fmt.Num(fullAccel * f / 9.81, "0.00") + " g" : "accel ?");
            Fit(t, x + pad, ty, sp * 0.9f, k == 0 ? Text : Text.WithAlpha(0.85f));
            ty += lh;
        }
        ty += lh * 0.2f + px * 0.8f;

        // your own waypoints
        c.Rect(x + pad, ty - px * 0.4f, w - pad * 2, 1, Dim.WithAlpha(0.4f));
        c.Text("WAYPOINTS", x + pad, ty, sp, Text);
        c.Text("flown in order, then the destination", x + pad + c.TextWidth("WAYPOINTS", sp) + px, ty + sp * 0.1f, sp * 0.85f, Dim);
        ty += px * 1.6f;
        if (waypoints.Count == 0) { c.Text("None yet (detours round worlds are automatic)", x + pad, ty, sp * 0.9f, Dim); ty += lh * 1.15f; }
        for (int i = 0; i < waypoints.Count; i++)
        {
            var xb = new Box(x + w - pad - lh, ty - lh * 0.1f, lh, lh);
            Fit((i + 1) + ".  " + waypoints[i], x + pad, ty, sp, MapTheme.Current.Waypoint, xb.X - px * 0.5f - x - pad);
            if (ui.Button(xb, "x", sp * 0.9f, Stop)) hit.Remove = i;
            ty += lh * 1.15f;
        }
        if (adding)
        {
            bool blink = now % 1.0 < 0.6;
            c.Text(addHint ?? "Pick a point in the N list", x + pad, ty + (row - sp) / 2, sp, blink ? Warn : Warn.WithAlpha(0.6f));
            float dw = c.TextWidth("DONE", sp) + px * 2.4f;
            if (ui.Button(new Box(x + w - pad - dw, ty + row * 0.1f, dw, row * 0.8f), "DONE", sp, Warn, true)) hit.ToggleAdd = true;
        }
        else
        {
            float aw = c.TextWidth("+ ADD WAYPOINT", sp) + px * 2.4f;
            if (ui.Button(new Box(x + pad, ty + row * 0.1f, aw, row * 0.8f), "+ ADD WAYPOINT", sp, MapTheme.Current.Waypoint, false, waypoints.Count < 8)) hit.ToggleAdd = true;
        }
        ty += row + px * 0.8f;

        // the route
        c.Rect(x + pad, ty - px * 0.4f, w - pad * 2, 1, Dim.WithAlpha(0.4f));
        foreach (var (t, col) in lines) { Fit(t, x + pad, ty, sp, col); ty += lh; }
        // COPY GPS LIST and VIEW TEXT, then CLOSE: each row fills the panel, the text smaller
        // when the panel is narrow
        float by = panel.Bottom - px * 5.0f, gap = px * 0.6f, room = w - pad * 2 - gap;
        void Pair(string ta, string tb, MapColor ca, MapColor cb, out bool a, out bool b)
        {
            float na = c.TextWidth(ta, px) + px * 1.6f, nb = c.TextWidth(tb, px) + px * 1.6f;
            float k = room / (na + nb), bpx = px * Math.Min(1f, k);
            a = ui.Button(new Box(x + pad, by, na * k, px * 1.9f), ta, bpx, ca);
            b = ui.Button(new Box(x + pad + na * k + gap, by, nb * k, px * 1.9f), tb, bpx, cb);
        }
        Pair("COPY GPS LIST", "VIEW TEXT", Go, CopyCol, out hit.CopyGps, out hit.View);
        by += px * 2.4f;
        hit.Cancel = ui.Button(new Box(x + pad, by, w - pad * 2, px * 1.9f), "CLOSE", px, Dim);
        return hit;
    }
}
