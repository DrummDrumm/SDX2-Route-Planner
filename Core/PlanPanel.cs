using System;
using System.Collections.Generic;

namespace SDX2_RoutePlanner;

/// <summary>
/// The route plan's on-screen parts, drawn beside Flip and Burn's N list and in the full map (game-free, so the tests
/// render them): the route panel (limits, route info, the COPY buttons), the full map's route card, and the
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

    /// <summary>One row of the route info: a short label, its value, and the value's colour.</summary>
    public struct InfoRow
    {
        public string Label, Value; public MapColor Col;
        public InfoRow(string label, string value, MapColor col) { Label = label; Value = value; Col = col; }
    }

    /// <summary>One of the big figures across the top of the route info: label, value, colour.</summary>
    public struct Tile
    {
        public string Label, Value; public MapColor Col;
        public Tile(string label, string value, MapColor col) { Label = label; Value = value; Col = col; }
    }

    /// <summary>The route's water in litres at its caps (NaN: the drives' use isn't known).</summary>
    private static double WaterUsed(RoutePath p, MapSnapshot s)
    {
        if (p == null || s == null || !s.HasShip || !(s.WaterRate > 0)) return double.NaN;
        double used = double.IsNaN(s.WaterUse) ? RouteFuel.Litres(p, s.MaxAccel, s.WaterRate) : s.WaterUse;
        return used > 0 ? used : double.NaN;
    }

    /// <summary>
    /// The big figures across the top of the route info: distance, ETA, top speed and the water left on arrival (the
    /// warning colour when the route leaves the tanks under <see cref="RouteFuel.WarnBelow"/> or runs them dry).
    /// </summary>
    public static List<Tile> Tiles(RoutePath p, MapSnapshot s) => Tiles(p, s, WaterUsed(p, s));

    /// <summary>The same with the route's water given (litres; NaN: not known).</summary>
    public static List<Tile> Tiles(RoutePath p, MapSnapshot s, double used)
    {
        var T = MapTheme.Current;
        var l = new List<Tile>();
        if (p == null || p.Legs.Count == 0) return l;
        bool over = false; double peak = 0;
        foreach (var g in p.Legs) { over |= g.TooFastToStop; peak = Math.Max(peak, g.PeakSpeed); }
        l.Add(new Tile("DISTANCE", Fmt.Dist(p.Distance), T.Text));
        l.Add(new Tile("ETA", double.IsNaN(p.Eta) ? "--" : Fmt.Time(p.Eta), over ? T.Warn : T.Brake));
        l.Add(new Tile("TOP SPEED", Fmt.Speed(peak), T.Coast));
        if (double.IsNaN(used)) l.Add(new Tile("WATER", "--", T.Dim));
        else if (!(s.WaterCap > 0)) l.Add(new Tile("WATER", "no tanks", T.Warn));
        else
        {
            double left = RouteFuel.LeftAfter(s.Water, s.WaterCap, used);
            l.Add(new Tile("WATER LEFT", left <= 0 ? "dry" : Fmt.Num(left * 100, "0") + " %", RouteFuel.Low(s.Water, s.WaterCap, used) ? T.Warn : T.Coast));
        }
        return l;
    }

    /// <summary>
    /// The route info rows, by subject: where it goes and stops, how it flies, its timings, water and the flip, then the
    /// ship's motion now, the sector borders crossed and worlds passed close. Warnings in the warning colour.
    /// </summary>
    public static List<InfoRow> InfoRows(RoutePath p, MapSnapshot s)
    {
        var T = MapTheme.Current;
        var l = new List<InfoRow>();
        if (p == null || p.Legs.Count == 0) return l;
        var r = p.First; var fin = p.Final;
        int ahead = p.DetoursAhead, user = p.UserAhead, det = ahead - user;

        // where it goes and where it stops
        l.Add(new InfoRow("To", fin.TargetSector.Dx + " " + fin.TargetSector.Name + (fin.StationAtTarget != null ? "  (" + Names.Short(fin.StationAtTarget.Name) + ")" : ""), T.Text));
        var stopAt = RouteExport.StopPoint(p, out var why);
        double above = V3.Distance(stopAt, p.Target);
        var station = SystemData.StationNear(p.Target, RouteExport.StationRange);
        var under = why == "station" ? RouteExport.WorldUnder(p.Target, p.Clearance) : null;
        string stop = why == "station" ? Fmt.Dist(above) + (under != null ? (station?.Above > 0 ? " straight above " : " above ") : " short of ") + (station?.Name ?? "the station")
                + (under != null ? (station?.Above > 0 ? " (a ground facility on " + under.Name + ")" : ", on the side away from " + under.Name) : "")
            : why == "sol" ? "at Sol's " + Fmt.Dist(SystemData.SolNoFly) + " no-fly sphere"
            : why == "world" ? (RouteExport.WorldUnder(stopAt, 1e12) is { } sw ? Fmt.Dist(V3.Distance(stopAt, sw.Pos) - sw.Radius) + " above " + sw.Name + "'s surface" : "above the surface")
            : why == "surface" ? Fmt.Dist(above) + " straight above it (as low as your thrust holds)"
            : why == "well" ? Fmt.Dist(RouteExport.WellMargin) + " outside its gravity well"
            : why == "offset" ? Fmt.Dist(above) + " short of the point"
            : "on the point";
        l.Add(new InfoRow("Stops", stop, T.Text));
        if (det > 0 || user > 0)
            l.Add(new InfoRow("Via", (user > 0 ? user + (user == 1 ? " waypoint" : " waypoints") : "") + (user > 0 && det > 0 ? ", " : "") + (det > 0 ? det + (det == 1 ? " detour" : " detours") : ""), T.Detour));
        if (ahead > 0)
        {
            l.Add(new InfoRow("Next point", p.Waypoints[p.Next].Name, T.Detour));
            var names = new List<string>();
            bool wells = false, other = false, low = false, bare = false;
            for (int i = p.Next; i < p.Waypoints.Count; i++)
            {
                var w = p.Waypoints[i].Around; if (w == null) continue;
                if (DetourPlanner.InWell(w)) { wells = true; low |= DetourPlanner.Clear(w, p.Clearance) + w.Radius < w.Well; }
                else if (DetourPlanner.NoWell(w)) bare = true;
                else if (!w.IsObstacle && !w.IsField) other = true;
                var n = w == SystemData.SolZone ? "Sol " + Fmt.Dist(SystemData.SolNoFly) + " no-fly" : w.Name;
                if (!names.Contains(n)) names.Add(n);
            }
            var hows = new List<string>();
            if (wells) hows.Add(low ? "as low as thrust holds" : Fmt.Dist(DetourPlanner.WellGap) + " outside gravity");
            if (bare) hows.Add(Fmt.Dist(DetourPlanner.SurfaceGap) + " above terrain");
            if (other) hows.Add(Fmt.Dist(p.Clearance) + " clear (gravity not known)");
            if (names.Count > 0) l.Add(new InfoRow("Avoids", string.Join(", ", names) + (hows.Count > 0 ? "  (" + string.Join(", ", hows) + ")" : ""), T.Detour));
        }

        var rests = p.RestsAhead;
        if (rests.Count > 0) l.Add(new InfoRow("Stops at", string.Join(", ", rests.ConvertAll(Names.Short)), T.Detour));

        foreach (var x in HostileZones.On(p, p.Zones)) l.Add(new InfoRow("HOSTILE", HostileZones.Say(x), T.Warn));

        // how it flies
        int bent = 0, turns = 0; double corner = double.PositiveInfinity, longest = 0;
        foreach (var leg in p.Legs)
        {
            if (!leg.Curved) continue;
            bent++; corner = Math.Min(corner, leg.CornerSpeed);
            foreach (var t in leg.Turns) if (t.Lead > 1) { turns++; longest = Math.Max(longest, t.BurnTime); }
        }
        string fly = p.Curved && p.DetoursAhead > 0
                ? "Parabolic: " + (turns == 1 ? "1 turn burn" : turns + " turn burns") + (rests.Count > 0 ? ", a flip for each stop" : ", one flip") + (double.IsInfinity(corner) ? "" : ", turns up to " + Fmt.Speed(corner)) + (longest > 0 ? ", longest " + Fmt.Time(longest) : "")
            : p.Legs.Count > 1 ? "Flip and burn: stops to turn at each point" + (bent > 0 ? ", " + bent + (bent == 1 ? " leg bent" : " legs bent") : "")
            : bent > 0 ? "Bent: one turn burn at the bend" + (double.IsInfinity(corner) ? "" : ", up to " + Fmt.Speed(corner))
            : "Straight: burn, coast, flip, brake";
        l.Add(new InfoRow("Flight", fly, T.Text));
        if (s != null && s.InGravity) l.Add(new InfoRow("GRAVITY", "in " + (s.GravityName ?? "a planet") + "'s well, " + Fmt.Num(s.GravityG, "0.00") + " g", T.Warn));
        if (p.MaxAccel <= 0) l.Add(new InfoRow("Accel", "unknown: the ship's own thrust is used", T.Warn));

        // timings, water and the flip
        string leg1 = p.Legs.Count > 1 ? " (leg 1)" : "";
        if (r.HasBurnPlan)
        {
            if (fin.TooFastToStop) l.Add(new InfoRow("OVERSHOOT", "too fast to stop at " + Names.Short(fin.TargetName ?? "the end"), T.Warn));
            l.Add(new InfoRow("Burn" + leg1, Fmt.Time(r.BurnTime) + (r.CoastTime > 1 ? "   coast " + Fmt.Time(r.CoastTime) : "") + "   brake " + Fmt.Time(r.BrakeTime), T.Burn));
            l.Add(new InfoRow("Flip" + leg1, "in " + Fmt.Dist(r.FlipAt) + "  (T+" + Fmt.Time(r.BurnTime + r.CoastTime) + ")", T.Brake));
            l.Add(new InfoRow("Accel", Fmt.Num(r.MaxAccel, "0.0") + " m/s²  (" + Fmt.Num(r.MaxAccel / 9.81, "0.00") + " g)", T.Dim));
        }
        else l.Add(new InfoRow("ETA", double.IsNaN(r.Eta) ? "-- (not closing)" : Fmt.Time(r.Eta) + " at current speed", T.Dim));
        double used = WaterUsed(p, s);
        if (!double.IsNaN(used))
        {
            if (!(s.WaterCap > 0)) l.Add(new InfoRow("Water", "no tanks", T.Warn));
            else
            {
                double left = RouteFuel.LeftAfter(s.Water, s.WaterCap, used);
                double share = double.IsNaN(s.WaterThrust) ? 1 : s.WaterThrust;
                l.Add(new InfoRow("Water", RouteFuel.Volume(used) + ":  " + Fmt.Num(s.Water / s.WaterCap * 100, "0") + " % now → "
                    + (left <= 0 ? "dry before " : Fmt.Num(left * 100, "0") + " % at ") + Names.Short(fin.TargetName ?? "destination")
                    + "  (max " + Fmt.Num(share * 100, "0") + " % thrust)", RouteFuel.Low(s.Water, s.WaterCap, used) ? T.Warn : T.Coast));
            }
        }
        l.Add(new InfoRow("Closing", Fmt.Speed(r.ClosingSpeed) + "   drift " + Fmt.Speed(r.LateralSpeed), r.LateralSpeed > Math.Max(50, Math.Abs(r.ClosingSpeed) * 0.1) ? T.Border : T.Dim));

        // sector borders and worlds passed close
        var borders = new List<string>(); var hazards = new List<InfoRow>();
        double along = 0;
        foreach (var g in p.Legs)
        {
            foreach (var x in g.Crossings) borders.Add((x.From?.Dx ?? "open space") + " → " + (x.To?.Dx ?? "open space") + (x.To != null ? " " + x.To.Name : "") + " @ " + Fmt.Dist(along + x.At));
            foreach (var h in g.Hazards)
                hazards.Add(new InfoRow(h.Blocked ? "BLOCKED" : "Passes", h.World.Name + (h.Blocked ? "" : " @ " + Fmt.Dist(h.Clearance)) + "  (" + Fmt.Dist(along + h.At) + " along)", T.Warn));
            along += g.Distance;
        }
        if (borders.Count == 0) l.Add(new InfoRow("Borders", "none: stays in " + r.StartSector.Dx + " (no Nexus transfer)", T.Dim));
        else
        {
            const int shown = 3;
            for (int i = 0; i < Math.Min(shown, borders.Count); i++) l.Add(new InfoRow(i == 0 ? "Borders" : "", borders[i], T.Border));
            if (borders.Count > shown) l.Add(new InfoRow("", "+ " + (borders.Count - shown) + " more (Nexus transfers: stay in the seat)", T.Border));
        }
        l.AddRange(hazards);
        return l;
    }

    /// <summary>A line of text kept to a width: drawn smaller if it is too long, and cut short if that is not enough.</summary>
    public static void FitText(IMapCanvas c, string t, float x, float y, float size, MapColor col, float room)
    {
        float tw = c.TextWidth(t, size);
        if (tw > room)
        {
            float small = Math.Max(size * 0.72f, size * room / tw);
            y += (size - small) * 0.5f; size = small;
            if (c.TextWidth(t, size) > room)
            {
                while (t.Length > 4 && c.TextWidth(t + "...", size) > room) t = t.Substring(0, t.Length - 1);
                t = t.TrimEnd() + "...";
            }
        }
        c.Text(t, x, y, size, col);
    }

    /// <summary>The height of one label / value row of the route info at text size px.</summary>
    public static float InfoRowH(float px) => px * 1.3f * 1.02f;

    /// <summary>The height of <see cref="DrawInfo"/>.</summary>
    public static float InfoH(float px, bool timeline, int rows) =>
        px * 2.9f + (timeline ? PanelStyle.TimeBarH(px * 0.9f * 0.95f) : 0) + px * 0.3f + rows * InfoRowH(px);

    /// <summary>
    /// The route info, the same in the Route Plan and the flight info: the big figures in a row of tiles, the burn /
    /// coast / brake timeline of leg (null: none), then the label / value rows. x, w: inside the panel's padding.
    /// </summary>
    public static void DrawInfo(IMapCanvas c, float x, float ty, float w, float px, List<Tile> tiles, RoutePlan leg, bool moreLegs, List<InfoRow> rows)
    {
        float sp = px * 0.9f, tileH = px * 2.9f;
        if (tiles.Count > 0)
        {
            float tg = px * 0.5f, tw = (w - tg * (tiles.Count - 1)) / tiles.Count;
            for (int i = 0; i < tiles.Count; i++)
            {
                float tx = x + i * (tw + tg);
                c.Rect(tx, ty, tw, tileH - px * 0.4f, Dim.WithAlpha(0.08f));
                c.Rect(tx, ty, Math.Max(2f, px / 8f), tileH - px * 0.4f, tiles[i].Col.WithAlpha(0.8f));
                FitText(c, tiles[i].Label, tx + px * 0.5f, ty + px * 0.25f, sp * 0.7f, Dim, tw - px * 0.8f);
                FitText(c, tiles[i].Value, tx + px * 0.5f, ty + px * 1.05f, px * 1.1f, tiles[i].Col, tw - px * 0.8f);
            }
        }
        ty += tileH;
        if (leg != null)
        {
            PanelStyle.TimeBar(c, new Box(x, ty, w, 0), px / 12f, sp * 0.95f, leg.BurnTime, leg.CoastTime, leg.BrakeTime, moreLegs ? "LEG 1 " : "ETA ");
            ty += PanelStyle.TimeBarH(sp * 0.95f);
        }
        ty += px * 0.3f;
        // then label / value rows: the labels in one column, the values beside them
        float rlw = 0, rsp = sp * 0.92f;
        foreach (var r in rows) rlw = Math.Max(rlw, c.TextWidth(r.Label, rsp * 0.9f));
        rlw = Math.Min(rlw, w * 0.32f) + px * 0.8f;
        foreach (var r in rows)
        {
            if (r.Label.Length > 0) FitText(c, r.Label, x, ty + rsp * 0.05f, rsp * 0.9f, r.Col.Equals(MapTheme.Current.Warn) ? r.Col : Dim, rlw - px * 0.4f);
            FitText(c, r.Value, x + rlw, ty, rsp, r.Col, w - rlw);
            ty += InfoRowH(px);
        }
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

    /// <summary>The Cues row: off, on, or on but hidden while the Route Autopilot flies the ship.</summary>
    public enum CueRow { Off, On, AutopilotFlying }

    /// <summary>What the mouse did in the route panel this frame.</summary>
    public struct RouteHit
    {
        /// <summary>COPY GPS LIST: the plan as a GPS list to the clipboard. EDIT TEXT: show it. CLOSE: put the panel away.</summary>
        public bool CopyGps, View, Cancel, Changed;
        /// <summary>CANCEL ROUTE: drop the planned route (destination, waypoints, bends and leg limits).</summary>
        public bool ClearRoute;
        /// <summary>MANUAL or OFF on the Cues row: the flight cues switched on or off.</summary>
        public bool ToggleCues;
        public Box Panel;
    }

    /// <summary>The Route Plan panel with no destination yet: its frame and what to do. Returns its box.</summary>
    public static Box EmptyPlan(PanelUi ui, float x, float y, float w, float screenH, float px, string mapKey, string howToPick = null)
    {
        var c = ui.C;
        float sp = px * 0.9f, pad = px * 1.1f, lh = px * 1.5f;
        var lines = new List<(string, MapColor)>
        {
            ("No destination yet", Text),
            (howToPick ?? "Pick one in the list, or send a GPS point from the GPS tab.", Dim),
            ("Top speed, burn and brake are set here (waypoints on the map),", Dim),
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

    /// <summary>
    /// What a button of the panel said: beside the panel, level with its buttons (the panel can reach down to the
    /// screen's edge, so there is no room under it), on the side with more room, in as many lines as it takes.
    /// </summary>
    public static Box Note(IMapCanvas c, Box panel, float screenW, float screenH, float px, string text)
    {
        float size = px * 0.95f, pad = px * 0.9f, lh = px * 1.35f, gap = px * 0.6f;
        bool right = screenW - panel.Right >= panel.X;
        float most = Math.Min(px * 30, (right ? screenW - panel.Right : panel.X) - gap - px);
        var lines = new List<string>(); string line = "";
        foreach (string word in text.Split(new[] { ' ', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            string longer = line.Length > 0 ? line + " " + word : word;
            if (line.Length > 0 && c.TextWidth(longer, size) > most - pad * 2) { lines.Add(line); line = word; }
            else line = longer;
        }
        if (line.Length > 0) lines.Add(line);
        float w = 0;
        foreach (string l in lines) w = Math.Max(w, c.TextWidth(l, size));
        w = Math.Min(most, w + pad * 2);
        float h = lines.Count * lh + pad * 1.2f, y = Math.Max(px, Math.Min(panel.Bottom, screenH - px) - h);
        var box = new Box(right ? panel.Right + gap : panel.X - gap - w, y, w, h);
        var th = MapTheme.Current;
        c.Rect(box.X, box.Y, box.W, box.H, th.ApPanel);
        c.Rect(box.X, box.Y, Math.Max(2f, px / 8f), box.H, Go);
        float ty = y + pad * 0.6f;
        foreach (string l in lines) { c.Text(l, box.X + pad, ty, size, th.ApText); ty += lh; }
        return box;
    }

    /// <summary>The leg the speed, burn and brake rows set (-1: the whole route), by its place among the legs ahead.</summary>
    public static int LegSel = -1;

    /// <summary>The route panel's height without its label / value rows.</summary>
    private static float Fixed(float px, bool legs, bool timeline) => px * 2.4f + px * 2.0f * (legs ? 6 : 5) + px * 1.3f * 2.2f + px * 0.8f
        + px * 0.6f + px * 2.9f + (timeline ? PanelStyle.TimeBarH(px * 0.9f * 0.95f) : 0) + px * 0.3f + px * 5.8f;

    /// <summary>The text size at which the whole route panel, every row, fits a window of its own (w x h px).</summary>
    public static float FitPx(float w, float h, RoutePath p, MapSnapshot s, bool legs)
    {
        float units = Fixed(1, legs, p.First.HasBurnPlan) + InfoRows(p, s).Count * 1.3f * 1.02f;
        // too low a window for them all: smaller to a point, then the last rows are left out
        return Math.Max(Math.Min(9f, w / 30), Math.Min(w / 30, h / (units + 2.1f)));
    }

    /// <summary>
    /// The route panel: top speed, thrust caps for the burn and the brake (for the whole route or one leg), the route
    /// info (big figures, the timeline, then label / value rows), and COPY GPS LIST / EDIT TEXT / CANCEL ROUTE / CLOSE. Waypoints are
    /// added, moved and removed on the map. Edits <paramref name="lim"/> in place. x, y = top-left (moved up to stay on
    /// screen), w = width.
    /// </summary>
    public static RouteHit RoutePanel(PanelUi ui, float x, float y, float w, float screenH, float px, RoutePath p, RouteLimits lim,
        double fnbCap, double fullAccel, string copyKey, CueRow cues = CueRow.On, IDictionary<string, LegLimit> legLimits = null, MapSnapshot snap = null)
    {
        var c = ui.C;
        var hit = new RouteHit();
        void Fit(string t, float fx, float fy, float size, MapColor col, float room = -1) =>
            FitText(c, t, fx, fy, size, col, room < 0 ? x + w - px * 1.1f - fx : room);
        if (fnbCap <= 0) fnbCap = RoutePlan.DefaultMaxSpeed;
        float sp = px * 0.9f, pad = px * 1.1f, row = px * 2.0f, lh = px * 1.3f;
        // the route info: the big figures, the burn / coast / brake timeline, then one row per subject (rows from the
        // end are left out when the screen is too short for them all)
        var tiles = Tiles(p, snap);
        var rows = InfoRows(p, snap);
        bool timeline = p.First.HasBurnPlan;
        float rh = InfoRowH(px);
        float h = Fixed(px, legLimits != null, timeline);
        while (rows.Count > 3 && h + rows.Count * rh > screenH - px * 2) rows.RemoveAt(rows.Count - 1);
        h += rows.Count * rh;
        y = Math.Max(px, Math.Min(y, screenH - h - px));
        var panel = hit.Panel = new Box(x, y, w, h);
        // the theme's frame and header (PanelStyle.HeaderH is the 2.4 px the rows start below)
        PanelStyle.Frame(c, panel, px / 12f, px, "ROUTE PLAN  to " + Names.Short(p.TargetName), p.Final.TargetSector.Dx, Panel);
        float labelW = c.TextWidth("Top speed", sp) + px * 1.4f, valueW = c.TextWidth("50.00 km/s max", sp) + px * 0.6f;
        float sx = x + pad + labelW, sw = w - pad * 2 - labelW - valueW, ty = y + px * 2.4f;

        // which the speed, burn and brake rows set: the whole route, or one leg (the stretch ending at a point)
        var legs = new List<string>();
        for (int i = p.Next; i < p.Waypoints.Count; i++) legs.Add(p.Waypoints[i].Name);
        legs.Add(p.TargetName);
        if (LegSel >= legs.Count || legLimits == null) LegSel = -1;
        string legName = LegSel >= 0 ? legs[LegSel] : null;
        LegLimit own = null;
        if (legName != null && legLimits != null && !legLimits.TryGetValue(legName, out own)) own = null;
        if (legLimits != null)
        {
            c.Text("Set for", x + pad, ty + (row - sp) / 2, sp, Dim);
            float ab = row * 0.9f, rw = legName != null && own != null && !own.Empty ? c.TextWidth("ROUTE'S", sp * 0.8f) + px * 1.2f : 0;
            if (ui.Button(new Box(sx, ty + row * 0.1f, ab, row * 0.8f), "<", sp, Go)) { LegSel = LegSel < 0 ? legs.Count - 1 : LegSel - 1; }
            float lx = sx + ab + px * 0.4f, lr = x + w - pad - ab - px * 0.4f - (rw > 0 ? rw + px * 0.4f : 0);
            string what = legName == null ? "Whole route" : "Leg " + (LegSel + 1) + "/" + legs.Count + " to " + Names.Short(legName) + (own != null && !own.Empty ? " (own)" : "");
            Fit(what, lx, ty + (row - sp) / 2, sp, legName == null ? Text : MapTheme.Current.Waypoint, lr - lx);
            if (ui.Button(new Box(x + w - pad - ab, ty + row * 0.1f, ab, row * 0.8f), ">", sp, Go)) { LegSel = LegSel + 1 >= legs.Count ? -1 : LegSel + 1; }
            // back to the route's limits for this leg
            if (rw > 0 && ui.Button(new Box(x + w - pad - ab - px * 0.4f - rw, ty + row * 0.1f, rw, row * 0.8f), "ROUTE'S", sp * 0.8f, Dim))
            { legLimits.Remove(legName); own = null; hit.Changed = true; }
            ty += row;
        }
        LegLimit Own() { if (own == null) { own = new LegLimit(); legLimits[legName] = own; } return own; }

        // top speed
        double routeTop = lim.MaxSpeed > 0 ? Math.Min(lim.MaxSpeed, fnbCap) : fnbCap;
        double cap = own != null && own.MaxSpeed > 0 ? Math.Min(own.MaxSpeed, fnbCap) : routeTop;
        c.Text("Top speed", x + pad, ty + (row - sp) / 2, sp, Dim);
        double v = ui.Slider(legName == null ? "speed" : "speed:" + legName, new Box(sx, ty + row * 0.2f, sw, row * 0.6f), cap, Math.Min(1000, fnbCap), fnbCap, 500, Go);
        if (Math.Abs(v - cap) > 1)
        {
            if (legName == null) lim.MaxSpeed = v >= fnbCap - 1 ? 0 : v;
            else Own().MaxSpeed = v;
            hit.Changed = true; cap = v;
        }
        c.Text(Fmt.Speed(cap) + (legName == null && lim.MaxSpeed <= 0 ? " max" : legName != null && !(own?.MaxSpeed > 0) ? " route" : ""), x + w - pad, ty + (row - sp) / 2, sp, Text, TextAnchor.Right);
        ty += row;

        // how the legs meet at each direction change: stop there (flip and burn), or curve through it (parabolic)
        c.Text("Legs", x + pad, ty + (row - sp) / 2, sp, Dim);
        float bw = (sw + valueW) / 2 - px * 0.3f;
        if (ui.Button(new Box(sx, ty + row * 0.1f, bw, row * 0.8f), "FLIP & BURN", sp, Go, !lim.Parabolic) && lim.Parabolic) { lim.Parabolic = false; hit.Changed = true; }
        if (ui.Button(new Box(sx + bw + px * 0.6f, ty + row * 0.1f, bw, row * 0.8f), "PARABOLIC", sp, Go, lim.Parabolic) && !lim.Parabolic) { lim.Parabolic = true; hit.Changed = true; }
        ty += row;

        // the flight cues (the HUD line and the nose / burn markers), for you or the autopilot flying; OFF hides them
        c.Text("Cues", x + pad, ty + (row - sp) / 2, sp, Dim);
        bool on = cues != CueRow.Off;
        string man = cues == CueRow.AutopilotFlying ? "AUTOPILOT" : "MANUAL";
        if (ui.Button(new Box(sx, ty + row * 0.1f, bw, row * 0.8f), man, Math.Min(sp, bw * 0.9f / Math.Max(1f, c.TextWidth(man, 1))), Go, on) && !on) hit.ToggleCues = true;
        if (ui.Button(new Box(sx + bw + px * 0.6f, ty + row * 0.1f, bw, row * 0.8f), "OFF", sp, Dim, !on) && on) hit.ToggleCues = true;
        ty += row;

        // the caps: one for burning toward a point, one for braking
        for (int k = 0; k < 2; k++)
        {
            bool brake = k == 1;
            string label = brake ? "Brake" : "Burn", id = brake ? "brake" : "burn";
            float my = ty + (row - sp) / 2;
            c.Text(label, x + pad, my, sp, Dim);
            double mine = own == null ? 0 : brake ? own.BrakePct : own.ThrustPct;
            double pct = mine > 0 ? mine : brake ? lim.BrakePct : lim.ThrustPct;
            double t = ui.Slider(legName == null ? id + "%" : id + "%:" + legName, new Box(sx, ty + row * 0.2f, sw, row * 0.6f), pct, RouteLimits.MinThrustPct, 100, 1, brake ? Stop : Warn);
            if (Math.Abs(t - pct) > 0.01)
            {
                if (legName == null) { if (brake) lim.BrakePct = t; else lim.ThrustPct = t; }
                else if (brake) Own().BrakePct = t; else Own().ThrustPct = t;
                hit.Changed = true; pct = t; mine = t;
            }
            c.Text(Fmt.Num(pct, "0") + " % thrust" + (legName != null && mine <= 0 ? " route" : ""), x + w - pad, my, sp, Text, TextAnchor.Right);
            ty += row;
        }

        // what each cap gives: thrust share and acceleration
        for (int k = 0; k < 2; k++)
        {
            double mine = own == null ? 0 : k == 0 ? own.ThrustPct : own.BrakePct;
            double f = mine > 0 ? Math.Max(RouteLimits.MinThrustPct, Math.Min(100, mine)) / 100 : k == 0 ? lim.ThrustFraction() : lim.BrakeFraction();
            string t = (k == 0 ? "Burn " : "Brake ") + Fmt.Num(f * 100, "0") + " %  " + (fullAccel > 0 ? Fmt.Num(fullAccel * f / 9.81, "0.00") + " g" : "accel ?");
            Fit(t, x + pad, ty, sp * 0.9f, k == 0 ? Text : Text.WithAlpha(0.85f));
            ty += lh;
        }
        ty += lh * 0.2f + px * 0.8f;

        // the route info: the big figures in a row of tiles
        c.Rect(x + pad, ty - px * 0.4f, w - pad * 2, 1, Dim.WithAlpha(0.4f));
        ty += px * 0.2f;
        DrawInfo(c, x + pad, ty, w - pad * 2, px, tiles, timeline ? p.First : null, p.Legs.Count > 1, rows);
        // COPY GPS LIST and EDIT TEXT, then CLOSE: each row fills the panel, the text smaller
        // when the panel is narrow
        float by = panel.Bottom - px * 5.0f, gap = px * 0.6f, room = w - pad * 2 - gap;
        void Pair(string ta, string tb, MapColor ca, MapColor cb, out bool a, out bool b)
        {
            float na = c.TextWidth(ta, px) + px * 1.6f, nb = c.TextWidth(tb, px) + px * 1.6f;
            float k = room / (na + nb), bpx = px * Math.Min(1f, k);
            a = ui.Button(new Box(x + pad, by, na * k, px * 1.9f), ta, bpx, ca);
            b = ui.Button(new Box(x + pad + na * k + gap, by, nb * k, px * 1.9f), tb, bpx, cb);
        }
        Pair("COPY GPS LIST", "EDIT TEXT", Go, CopyCol, out hit.CopyGps, out hit.View);
        by += px * 2.4f;
        Pair("CANCEL ROUTE", "CLOSE", Stop, Dim, out hit.ClearRoute, out hit.Cancel);
        return hit;
    }
}
