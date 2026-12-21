using System;

namespace SDX2_RoutePlanner;

/// <summary>
/// Where to point the nose while you fly a route by hand: along the route's line toward the next point (BURN), back
/// along it (BRAKE, after the flip), or across it (COAST, only when you've drifted), tilted so the burn also takes out
/// the drift off the line and brings the ship back onto it. Drawn as a marker on the screen with your nose's marker,
/// so you line one up on the other (it works in first and third person, the crosshair isn't the nose there).
/// </summary>
public static class BurnGuide
{
    /// <summary>What to do now. Turn: a parabolic route's turn burn, one heading held until the ship is on the next leg.</summary>
    public enum Phase { None, Burn, Coast, Brake, Turn }

    /// <summary>How much the cues draw. Minimal: the nose, the aim mark and its label. Active adds brackets that
    /// close in as you line up, an angle ring, moving chevrons along the lead, a thrust gauge and a velocity box.
    /// Docking is Active drawn the way Protogen Systems Docking Solutions draws its cues: a dotted line through
    /// nested boxes to the mark, the turn in words, and the thrust as a row of segments.</summary>
    public enum CueStyle { Minimal, Active, Docking }
    public static CueStyle Style = CueStyle.Minimal;
    /// <summary>Seconds, for the Active style's movement (the caller's clock).</summary>
    public static double Clock;

    /// <summary>Seconds over which a drift across the line is taken out.</summary>
    public const double FixTime = 20;
    /// <summary>The share of thrust a return to the line may use (its speed back is what that can stop again).</summary>
    public const double ReturnShare = 0.25;
    /// <summary>While coasting, a correction smaller than this share of thrust isn't worth a burn.</summary>
    public const double CoastMin = 0.05;
    /// <summary>Within this many degrees the nose counts as on the mark.</summary>
    public const double OnMark = 2;
    /// <summary>A pilot's slack (s): the flip is called this much earlier, at the speed you close on the point.</summary>
    public const double ReactTime = 6;
    /// <summary>The share of the braking thrust the hand-flown plan counts on (the rest is for a late or rough brake).</summary>
    public const double BrakeShare = 0.85;
    /// <summary>The reaction allowance never takes more than this share of the distance left.</summary>
    public const double MaxPad = 0.4;

    /// <summary>
    /// The leg to fly by hand now: the route's first leg, and when that is the last one, ending where the route stops
    /// (<see cref="RouteExport.StopPoint"/>: above a world's surface, short of a station), as the autopilot does. A
    /// world's own point is its centre: braking to stop on it flew a hauler into Deimos at 824 m/s (2026-11-19).
    /// </summary>
    public static RoutePlan HandLeg(RoutePath path)
    {
        var leg = path.First;
        if (path.Legs.Count > 1 || path.ExactStop) return leg;
        var stop = RouteExport.StopPoint(path, out _);
        return V3.Distance(stop, leg.Target) < 1 ? leg : leg.EndingAt(stop);
    }

    /// <summary>
    /// Where you are on a leg flown with turn burns (a parabolic route, or a leg you bent): the straight stretch to fly
    /// now (<see cref="Real"/>, planned to reach the next turn's start at its speed, or to the stop after the last
    /// turn) along <see cref="From"/> → <see cref="To"/>, or the turn burn being flown (<see cref="InTurn"/>).
    /// </summary>
    public sealed class Step
    {
        /// <summary>The straight stretch from the ship, unpadded; null in a turn.</summary>
        public RoutePlan Real;
        /// <summary>The line flown: from the last turn's end (or the leg's start) to the next turn's corner (or the stop).</summary>
        public V3 From, To;
        /// <summary>A turn ahead or being flown (<see cref="Turn"/>); false after the last turn.</summary>
        public bool HasTurn, InTurn;
        public RouteCurve.Turn Turn;
        /// <summary>The route point the turn is at, and the one it turns for (the next point, or the destination).</summary>
        public string TurnName, After;
        /// <summary>In a turn: seconds of its burn left, and the thrust it takes (% of full, NaN when not known).</summary>
        public double TurnLeft, TurnPct = double.NaN;
    }

    /// <summary>A turn counts as done once the velocity is this share of the way round onto the next leg.</summary>
    public const double TurnDone = 0.98;

    /// <summary>
    /// The step to fly by hand on a leg with turn burns: the first turn the ship isn't through yet. Inside a turn (past
    /// its start along the leg before) it says how much of the burn is left, from how far the velocity has swung
    /// round. Null when the leg being flown has no turn (fly it as a straight leg).
    /// </summary>
    public static Step TurnStep(RoutePath path, V3 ship, V3 vel, double fullAccel)
    {
        if (path == null || path.Legs.Count == 0) return null;
        var leg = path.First;
        if (!leg.Curved || leg.Turns.Count == 0) return null;
        // up to the first turn: from where the ship is now. The leg starts where the ship was when the path was last made
        // (ten times a second), so a line held from there was left and met again each time, and the aim mark shook
        var from = ship;
        for (int k = 0; k < leg.Turns.Count; k++)
        {
            var t = leg.Turns[k];
            if (t.Lead <= 1) continue; // straight on: nothing to do there
            bool started = (ship - t.Entry).Dot(t.In) >= 0;
            double speed = vel.Length, prog = speed > 1 ? (vel.Dot(t.Heading) / speed + t.SinHalf) / (2 * t.SinHalf) : 0;
            prog = Math.Max(0, Math.Min(1, prog));
            if (started && ((ship - t.Exit).Dot(t.Out) > 0 || prog >= TurnDone)) { from = t.Exit; continue; }
            var s = new Step { From = from, To = t.Corner, HasTurn = true, Turn = t, TurnName = PointName(path, t.Point, leg), After = AfterName(path, leg, k) };
            if (started)
            {
                s.InTurn = true;
                double v = Math.Max(1, speed);
                s.TurnLeft = (1 - prog) * 2 * t.Lead / v;
                if (fullAccel > 0.01) s.TurnPct = Math.Max(1, Math.Min(100, v * v * t.SinHalf / t.Lead / fullAccel * 100));
            }
            else { var c = leg.CapsOf(k); s.Real = RoutePlan.Make(s.TurnName, ship, t.Entry, vel, c.Accel, c.Top, leg.Clearance, c.Brake, null, t.Speed, cue: true); }
            return s;
        }
        // past the last turn: straight on to where the leg ends (the stop, on the route's last leg)
        var end = HandLeg(path); var cl = leg.CapsOf(leg.Turns.Count);
        return new Step { From = from, To = end.Target, Real = RoutePlan.Make(end.TargetName, ship, end.Target, vel, cl.Accel, cl.Top, leg.Clearance, cl.Brake, null, leg.EndSpeed, cue: true) };
    }

    private static string PointName(RoutePath path, V3 at, RoutePlan leg)
    {
        foreach (var w in path.Waypoints) if (V3.Distance(w.Pos, at) < 1) return w.Name;
        return "Bend to " + leg.TargetName;
    }

    private static string AfterName(RoutePath path, RoutePlan leg, int k)
    {
        for (int j = k + 1; j < leg.Turns.Count; j++) if (leg.Turns[j].Lead > 1) return PointName(path, leg.Turns[j].Point, leg);
        return leg.TargetName;
    }

    /// <summary>The countdown while in a turn: "TURN 45 s, then on to X".</summary>
    public static string TurnNext(Step s) => s == null || !s.InTurn ? null : "TURN " + Fmt.Time(s.TurnLeft) + ", then on to " + Names.Short(s.After);

    /// <summary>
    /// The leg replanned with a pilot's slack: the stop pulled in by <see cref="ReactTime"/> at the closing speed (so
    /// FLIP comes that much earlier, and braking aims that far short until the speed is gone) and braking at
    /// <see cref="BrakeShare"/> of the thrust. For the cues only (the autopilot's come with its own slack:
    /// <see cref="AutopilotPath"/>); the route itself is the plain plan.
    /// </summary>
    public static RoutePlan Padded(RoutePlan leg, V3 ship, V3 vel, double react = ReactTime, double brakeShare = BrakeShare)
    {
        if (leg == null || leg.MaxAccel <= 0.01) return leg;
        var d = leg.Target - ship;
        double dist = d.Length;
        if (dist < 1) return leg;
        double u = Math.Max(0, vel.Dot(d) / dist);
        double pad = Math.Min(u * react, MaxPad * dist);
        double brake = (leg.BrakeAccel > 0.01 ? leg.BrakeAccel : leg.MaxAccel) * brakeShare;
        return RoutePlan.Make(leg.TargetName, ship, leg.Target - d * (pad / dist), vel, leg.MaxAccel, leg.MaxSpeed, leg.Clearance, brake, null, leg.EndSpeed, cue: true);
    }

    /// <summary>
    /// The nose direction for the leg from <paramref name="from"/> to <paramref name="to"/>. accel: the ship's thrust
    /// (m/s²); phase: from the leg's plan (burn, coast or brake). Returns a unit vector, or zero with nothing to do.
    /// </summary>
    public static V3 Aim(V3 from, V3 to, V3 ship, V3 vel, double accel, Phase phase)
    {
        if (phase == Phase.None || accel <= 0) return V3.Zero;
        var u = (to - from).Normalized;
        if (u.LengthSq < 0.5) u = (to - ship).Normalized;
        if (u.LengthSq < 0.5) return V3.Zero;
        // off the line (e) and drifting across it (vl)
        var rel = ship - from;
        var e = rel - u * rel.Dot(u);
        var vl = vel - u * vel.Dot(u);
        // back toward the line no faster than a share of thrust can stop again, and the drift taken out over FixTime
        double el = e.Length;
        // (near the line in proportion to how far off it is: by the square root alone a few metres swung the mark by degrees)
        var back = el > 1 ? e * (-Math.Min(el / FixTime, Math.Sqrt(2 * ReturnShare * accel * el)) / el) : V3.Zero;
        var fix = (back - vl) * (1 / FixTime);
        double fl = fix.Length;
        if (fl > accel) { fix = fix * (accel / fl); fl = accel; } // at most 45° off the line
        switch (phase)
        {
            case Phase.Burn: return (u * accel + fix).Normalized;
            case Phase.Brake: return (u * -accel + fix).Normalized;
            default: return fl >= CoastMin * accel ? fix.Normalized : V3.Zero;
        }
    }

    /// <summary>The leg's phase now, from its plan: the flip point reached → brake; the coast reached → coast.</summary>
    public static Phase PhaseOf(RoutePlan leg)
    {
        if (leg == null) return Phase.None;
        if (!leg.HasBurnPlan) return Phase.Burn;
        if (leg.ClosingSpeed > 1 && leg.FlipAt <= 0) return Phase.Brake;
        if (leg.CoastAt <= 0 && leg.FlipAt > 0) return Phase.Coast;
        return Phase.Burn;
    }

    /// <summary>
    /// The countdown to the next change, from the leg's plan: BURN → "COAST in 1 m 20 s" or "FLIP in 45 s"; COAST →
    /// "FLIP in 2 m 10 s"; BRAKE → "TURN for X in 30 s" (another point follows) or "ARRIVE in 30 s". Null with no plan.
    /// </summary>
    public static string Next(RoutePlan leg, Phase phase, string afterName)
    {
        if (leg == null || !leg.HasBurnPlan) return null;
        string end = afterName != null ? "TURN for " + Names.Short(afterName) : "ARRIVE";
        switch (phase)
        {
            case Phase.Burn:
                if (leg.TooFastToStop) return "too fast: FLIP now";
                if (leg.BrakeTime <= 0.5) return end + " in " + Fmt.Time(leg.Eta); // burns the whole leg (a turn at speed)
                return (leg.CoastTime > 1 ? "COAST in " : "FLIP in ") + Fmt.Time(leg.BurnTime);
            case Phase.Coast: return "FLIP in " + Fmt.Time(leg.CoastTime);
            case Phase.Brake: return end + " in " + Fmt.Time(leg.Eta);
            default: return null;
        }
    }

    /// <summary>The angle (degrees) between two directions.</summary>
    public static double Angle(V3 a, V3 b)
    {
        a = a.Normalized; b = b.Normalized;
        if (a.LengthSq < 0.5 || b.LengthSq < 0.5) return 0;
        return Math.Acos(Math.Max(-1, Math.Min(1, a.Dot(b)))) * 180 / Math.PI;
    }

    /// <summary>
    /// A direction in camera space (x right, y up, looking down -z) on the screen: m11 / m22 are the projection's
    /// scales. Off the screen or behind, it's put on the screen's edge toward it (onScreen false).
    /// </summary>
    public static void Project(V3 cam, double m11, double m22, float sw, float sh, float margin, out float x, out float y, out bool onScreen)
    {
        Project(cam, m11, m22, sw, sh, margin, margin, out x, out y, out onScreen);
    }

    /// <summary>As above, with its own margin at the bottom (<paramref name="bottom"/>): a mark put on the edge stays
    /// above the game's toolbar and gauges; a mark really on the screen is left where it is.</summary>
    public static void Project(V3 cam, double m11, double m22, float sw, float sh, float margin, float bottom, out float x, out float y, out bool onScreen)
    {
        float cx = sw / 2, cy = sh / 2;
        if (cam.Z < -1e-6)
        {
            double nx = m11 * cam.X / -cam.Z, ny = m22 * cam.Y / -cam.Z;
            x = (float)(cx + nx * cx); y = (float)(cy - ny * cy);
            if (x >= margin && x <= sw - margin && y >= margin && y <= sh - margin) { onScreen = true; return; }
        }
        onScreen = false;
        double dx = cam.X * m11 * cx, dy = -cam.Y * m22 * cy;
        if (Math.Abs(dx) < 1e-9 && Math.Abs(dy) < 1e-9) dy = 1; // straight behind: point down
        double sx = (cx - margin) / Math.Max(1e-9, Math.Abs(dx)), sy = (cy - margin) / Math.Max(1e-9, Math.Abs(dy));
        double s = Math.Min(sx, sy);
        x = (float)(cx + dx * s); y = Math.Min((float)(cy + dy * s), sh - Math.Max(margin, bottom));
    }

    /// <summary>
    /// Keeps a mark put on the screen's edge, and the label above it, off a panel (the MANUAL line): a mark inside
    /// <paramref name="keep"/> grown by the label's room moves just below it, or just above when the panel is in the
    /// screen's lower half. A box with no width keeps nothing out.
    /// </summary>
    public static void Clear(Box keep, float px, float sh, float x, ref float y)
    {
        if (keep.W <= 0 || keep.H <= 0) return;
        float room = px * 4.5f, side = px * 9f;
        if (x < keep.X - side || x > keep.Right + side || y < keep.Y - room || y > keep.Bottom + room) return;
        y = keep.Y + keep.H / 2 < sh / 2 ? keep.Bottom + room : keep.Y - room;
    }

    /// <summary>
    /// Where the nose goes at the next change, and what it is: FLIP (straight back along the line, while burning or
    /// coasting to the flip) or TURN (along the next leg, from <paramref name="to"/> to <paramref name="after"/>, while
    /// braking for a route point, or burning a leg flown at speed). Zero with no change of heading ahead (arriving).
    /// </summary>
    public static V3 NextAim(RoutePlan leg, Phase phase, V3 from, V3 to, V3? after, out string label)
    {
        label = null;
        var u = (to - from).Normalized;
        bool turnNext = after.HasValue && (phase == Phase.Brake || (phase == Phase.Burn && leg != null && leg.HasBurnPlan && leg.BrakeTime <= 0.5));
        if (turnNext)
        {
            var u2 = (after.Value - to).Normalized;
            if (u2.LengthSq < 0.5) return V3.Zero;
            label = "TURN"; return u2;
        }
        if ((phase == Phase.Burn || phase == Phase.Coast) && u.LengthSq > 0.5) { label = "FLIP"; return u * -1; }
        return V3.Zero;
    }

    /// <summary>
    /// The next change's marker: a faint aim mark where the nose goes next (in the colour of what comes then: brake for
    /// FLIP, burn for TURN) with "NEXT FLIP 1 m 20 s", or, off the screen, a small arrow on the edge pointing at it.
    /// </summary>
    /// <summary>Where <see cref="Draw"/> last put its label tab.</summary>
    public static Box LastTab;

    public static void DrawNext(IMapCanvas c, float px, float x, float y, bool on, float fromX, float fromY, string label, string when)
    {
        if (label == null) return;
        var t = MapTheme.Current;
        var col = (label == "FLIP" ? t.Brake : t.Burn).WithAlpha(0.6f);
        float r = px * 0.6f, lw = Math.Max(1.2f, px / 12f);
        string text = "NEXT " + label + (string.IsNullOrEmpty(when) ? "" : " " + when);
        float tp = px * 0.62f, tw = c.TextWidth(text, tp);
        if (on)
        {
            AimMark(c, x, y, r, lw, col);
            if (Style != CueStyle.Minimal) Corners(c, x, y, r * 1.9f, r * 0.6f, lw, col.WithAlpha(0.45f));
            c.Rect(x + r * 1.4f, y - tp * 0.6f, tw + px * 0.4f, tp * 1.25f, t.ApPanel.WithAlpha(0.55f));
            c.Text(text, x + r * 1.4f + px * 0.2f, y - tp * 0.5f, tp, col);
            return;
        }
        // on the edge: a single chevron toward it, the label on the screen's side
        float dx = x - fromX, dy = y - fromY, len = (float)Math.Sqrt(dx * dx + dy * dy);
        if (len < 1) { dx = 0; dy = 1; len = 1; }
        dx /= len; dy /= len;
        float bx = x - dx * r * 1.2f, by = y - dy * r * 1.2f;
        c.Line(bx - dy * r * 0.7f, by + dx * r * 0.7f, x, y, lw * 1.3f, col);
        c.Line(bx + dy * r * 0.7f, by - dx * r * 0.7f, x, y, lw * 1.3f, col);
        float lx = dx > 0.3f ? x - r * 1.6f - tw : dx < -0.3f ? x + r * 1.6f : x - tw / 2;
        float ly = dy > 0.3f ? y - r * 1.6f - tp * 1.2f : dy < -0.3f ? y + r * 1.6f : y - tp * 0.5f;
        c.Rect(lx - px * 0.2f, ly - tp * 0.1f, tw + px * 0.4f, tp * 1.25f, t.ApPanel.WithAlpha(0.55f));
        c.Text(text, lx, ly, tp, col);
    }

    /// <summary>The nose marker's style when the player picked one (settings), else null for the theme's own.</summary>
    public static ThemeStyle? NoseOverride;

    /// <summary>
    /// How hard to thrust, as a share (%) of the ship's full thrust (<paramref name="fullAccel"/>): BURN at the plan's
    /// thrust; BRAKE at what stops the ship (or slows it to the leg's end speed) at the point
    /// (<paramref name="dist"/> away, closing at <paramref name="closing"/>). NaN with nothing to say.
    /// </summary>
    public static double ThrustPct(Phase phase, double planAccel, double fullAccel, double dist, double closing, double endSpeed)
    {
        if (fullAccel <= 0.01) return double.NaN;
        switch (phase)
        {
            case Phase.Burn: return Math.Max(1, Math.Min(100, planAccel / fullAccel * 100));
            case Phase.Brake:
                if (dist < 1 || closing <= endSpeed) return double.NaN;
                return Math.Max(1, (closing * closing - endSpeed * endSpeed) / (2 * dist) / fullAccel * 100);
            default: return double.NaN;
        }
    }

    /// <summary>
    /// How far past the point the ship would stop braking at full thrust from now (m): + it overshoots even at 100%,
    /// − the room to spare. Not from how hard it slows this moment (that swings with every tap of the throttle), only
    /// from what the drives can do. While braking it is always given; before then only when full thrust already can't
    /// stop in time. NaN when it isn't closing or the thrust isn't known.
    /// </summary>
    public static double StopError(Phase phase, double dist, double closing, double endSpeed, double fullAccel)
    {
        if (dist < 1 || closing <= endSpeed + 0.5 || fullAccel <= 0.01) return double.NaN;
        double over = (closing * closing - endSpeed * endSpeed) / (2 * fullAccel) - dist;
        return phase == Phase.Brake || over > 0 ? over : double.NaN;
    }

    /// <summary>
    /// Draws your nose's marker and the aim marker (with the phase, the angle to go and the countdown), joined by a
    /// line, both in the map theme's style; the aim marker sits on the screen's edge with an arrow when it's off the
    /// screen.
    /// </summary>
    public static void Draw(IMapCanvas c, float px, float noseX, float noseY, bool noseOn, float aimX, float aimY, bool aimOn, Phase phase, double angle, string next = null, double thrustPct = double.NaN, string stop = null, bool stopBad = false)
    {
        var t = MapTheme.Current;
        var col = phase == Phase.Brake ? t.Brake : phase == Phase.Coast ? t.Coast : t.Burn;
        bool on = angle <= OnMark;
        var mark = on ? PlanPanel.Go : col;
        float r = px * 0.9f, lw = Math.Max(1.5f, px / 9f);
        bool active = Style != CueStyle.Minimal, dock = Style == CueStyle.Docking;
        if (noseOn && aimOn && !on)
        {
            if (dock) { Dotted(c, noseX, noseY, aimX, aimY, px, lw * 0.8f, col.WithAlpha(0.7f)); Tunnel(c, noseX, noseY, aimX, aimY, r, lw, col); }
            else Lead(c, noseX, noseY, aimX, aimY, lw * 0.7f, col.WithAlpha(0.45f));
            if (active && !dock) Chevrons(c, noseX, noseY, aimX, aimY, px, lw, col);
        }
        if (noseOn) Nose(c, px, noseX, noseY);
        if (active && noseOn)
        {
            // the nose's box, and a ring that empties as the angle to go closes
            Corners(c, noseX, noseY, r * 1.5f, r * 0.45f, lw * 0.8f, t.Ship.WithAlpha(0.7f));
            if (!on)
            {
                Arc(c, noseX, noseY, r * 2.3f, 0, 2 * Math.PI, lw * 0.5f, col.WithAlpha(0.2f));
                Arc(c, noseX, noseY, r * 2.3f, -Math.PI / 2, -Math.PI / 2 + 2 * Math.PI * Math.Min(1, angle / 180), lw, col.WithAlpha(0.75f));
            }
        }
        if (active && aimOn)
        {
            // brackets round the aim mark: wide when far off, closing in as you line up, a steady box on the mark
            if (on) { Poly(c, aimX, aimY, r * 2.1f, 4, Math.PI / 4, lw, mark); Poly(c, aimX, aimY, r * 2.6f, 4, Math.PI / 4, lw * 0.6f, mark.WithAlpha(0.4f)); }
            else
            {
                float pulse = 1 + 0.06f * (float)Math.Sin(Clock * 5);
                float h = r * (1.7f + (float)Math.Min(3, angle / 15)) * pulse;
                Corners(c, aimX, aimY, h, h * 0.32f, lw, mark);
                Corners(c, aimX, aimY, h * 1.18f, h * 0.12f, lw * 0.6f, mark.WithAlpha(0.45f));
                // ticks on the box's sides, toward the mark
                c.Line(aimX - h, aimY, aimX - h + r * 0.4f, aimY, lw * 0.7f, mark.WithAlpha(0.6f)); c.Line(aimX + h, aimY, aimX + h - r * 0.4f, aimY, lw * 0.7f, mark.WithAlpha(0.6f));
                c.Line(aimX, aimY - h, aimX, aimY - h + r * 0.4f, lw * 0.7f, mark.WithAlpha(0.6f)); c.Line(aimX, aimY + h, aimX, aimY + h - r * 0.4f, lw * 0.7f, mark.WithAlpha(0.6f));
            }
        }

        if (aimOn) AimMark(c, aimX, aimY, r, lw, mark);
        else
        {
            // an arrow on the edge pointing at it (a double chevron in the HUD themes)
            float dx = aimX - noseX, dy = aimY - noseY, len = (float)Math.Sqrt(dx * dx + dy * dy);
            if (len < 1) { dx = 0; dy = -1; len = 1; }
            dx /= len; dy /= len;
            float bx = aimX - dx * r * 1.4f, by = aimY - dy * r * 1.4f;
            c.Line(bx - dy * r * 0.8f, by + dx * r * 0.8f, aimX, aimY, lw, mark);
            c.Line(bx + dy * r * 0.8f, by - dx * r * 0.8f, aimX, aimY, lw, mark);
            if (t.Style == ThemeStyle.Tachi || t.Style == ThemeStyle.Protogen)
            {
                float ex = aimX - dx * r * 0.7f, ey = aimY - dy * r * 0.7f;
                bx -= dx * r * 0.7f; by -= dy * r * 0.7f;
                c.Line(bx - dy * r * 0.8f, by + dx * r * 0.8f, ex, ey, lw, mark.WithAlpha(0.6f));
                c.Line(bx + dy * r * 0.8f, by - dx * r * 0.8f, ex, ey, lw, mark.WithAlpha(0.6f));
            }
        }
        string pct = double.IsNaN(thrustPct) ? "" : " " + (thrustPct > 100 ? ">100" : Fmt.Num(Math.Ceiling(thrustPct), "0")) + "%";
        string label = (phase == Phase.Brake ? "BRAKE" : phase == Phase.Coast ? "CORRECT" : phase == Phase.Turn ? "TURN" : "BURN") + pct + (on ? (dock ? "  ON THE MARK" : "") : "  " + (dock ? TurnWords(noseX, noseY, aimX, aimY, angle) : Fmt.Num(angle, "0") + "°"));
        // the label, the countdown to the next change and where the ship stops, on a tab in the theme's panel colours
        float lp = px * 0.8f, np = px * 0.7f, pad0 = px * 0.35f;
        float tw = Math.Max(c.TextWidth(label, lp), Math.Max(next != null ? c.TextWidth(next, np) : 0, stop != null ? c.TextWidth(stop, np) : 0));
        int lines = (next != null ? 1 : 0) + (stop != null ? 1 : 0);
        float pad = pad0, th = lp + np * 1.25f * lines + pad * 1.4f;
        if (dock && !double.IsNaN(thrustPct)) { th += px * 0.5f + pad * 0.6f; tw = Math.Max(tw, px * 7); }
        float lx, ly;
        // Active: the label sits clear of the widest brackets, with a thrust gauge on its right
        float reach = active && aimOn && !on ? r * (1.7f + (float)Math.Min(3, angle / 15)) * 1.3f : active && aimOn ? r * 2.7f : r * 2.2f;
        float gauge = active && !double.IsNaN(thrustPct) ? px * 0.5f : 0;
        if (aimOn)
        {
            // above the mark (below with no room): the game writes a GPS marker's name, range and time to the right of
            // the same point, Flip and Burn its warning and retroburn countdown right and below, and its own marker
            // sits beside ours, so neither side is free
            lx = Math.Max(pad, aimX - (tw + pad * 2) / 2);
            ly = aimY - reach - th;
            if (ly < px * 2.5f) ly = aimY + reach;
        }
        else
        {
            bool right = aimX < tw * 2;
            lx = right ? aimX + r * 1.6f : aimX - tw - r * 1.8f - pad * 2;
            ly = aimY - th / 2;
        }
        LastTab = new Box(lx, ly, tw + pad * 2 + (gauge > 0 && !dock ? gauge + pad : 0), th); // other mods' labels are kept off it (LabelSpread)
        Tab(c, LastTab, mark, lw);
        if (active)
        {
            // a thin frame, a leader to the mark, and the thrust to use as a gauge
            var b = LastTab;
            c.Line(b.X, b.Y, b.Right, b.Y, lw * 0.5f, mark.WithAlpha(0.6f)); c.Line(b.X, b.Bottom, b.Right, b.Bottom, lw * 0.5f, mark.WithAlpha(0.6f));
            c.Line(b.X, b.Y, b.X, b.Bottom, lw * 0.5f, mark.WithAlpha(0.6f)); c.Line(b.Right, b.Y, b.Right, b.Bottom, lw * 0.5f, mark.WithAlpha(0.6f));
            if (aimOn)
            {
                float fy = b.Y > aimY ? b.Y : b.Bottom, ty0 = b.Y > aimY ? aimY + r * 1.2f : aimY - r * 1.2f;
                c.Line(aimX, ty0, aimX, fy, lw * 0.5f, mark.WithAlpha(0.5f));
            }
            if (gauge > 0 && !dock)
            {
                // the thrust to use, as a gauge on the label's right
                float gx = b.Right - pad - gauge, gy = b.Y + pad * 0.7f, gh = b.H - pad * 1.4f;
                float fill = (float)Math.Max(0.03, Math.Min(1, thrustPct / 100));
                var gcol = thrustPct > 100 ? t.Warn : mark;
                c.Rect(gx, gy, gauge, gh, gcol.WithAlpha(0.18f));
                c.Rect(gx, gy + gh * (1 - fill), gauge, gh * fill, gcol.WithAlpha(0.9f));
                for (int i = 1; i < 4; i++) c.Rect(gx, gy + gh * i / 4f, gauge, Math.Max(1, lw * 0.4f), t.ApPanel.WithAlpha(0.9f));
            }
            else if (gauge > 0)
            {
                // the thrust to use: ten segments, lit up to the share, red past full
                int lit = (int)Math.Ceiling(Math.Max(0, Math.Min(100, thrustPct)) / 10);
                float sg = px * 0.14f, sw = (b.W - pad * 2 - sg * 9) / 10, gy = b.Bottom - pad * 0.7f - gauge;
                var gcol = thrustPct > 100 ? t.Warn : mark;
                for (int i = 0; i < 10; i++) c.Rect(b.X + pad + i * (sw + sg), gy, sw, gauge, i < lit ? gcol.WithAlpha(0.95f) : gcol.WithAlpha(0.18f));
            }
        }
        c.Text(label, lx + pad, ly + pad * 0.7f, lp, mark);
        float ty = ly + pad * 0.7f + lp * 1.15f;
        if (next != null) { c.Text(next, lx + pad, ty, np, t.ApText); ty += np * 1.25f; }
        if (stop != null) c.Text(stop, lx + pad, ty, np, stopBad ? t.Warn : t.ApDim);
    }

    /// <summary>Your nose's marker in the map theme's style (also drawn on its own in third person, in place of the crosshair).</summary>
    public static void Nose(IMapCanvas c, float px, float x, float y)
    {
        var t = MapTheme.Current;
        var col = t.Ship.WithAlpha(0.95f);
        float r = px * 0.55f, lw = Math.Max(1.5f, px / 9f);
        switch (NoseOverride ?? t.Style)
        {
            case ThemeStyle.Tachi:
                // four arc segments with gaps, a centre dot
                for (int q = 0; q < 4; q++) Arc(c, x, y, r, q * Math.PI / 2 + 0.25, q * Math.PI / 2 + Math.PI / 2 - 0.25, lw, col);
                c.Disc(x, y, lw, col);
                break;
            case ThemeStyle.Naval:
                // a ring with ruler ticks out at three bearings and a gold pip on top
                Arc(c, x, y, r, 0, 2 * Math.PI, lw, col);
                c.Line(x - r * 1.7f, y, x - r, y, lw, col); c.Line(x + r, y, x + r * 1.7f, y, lw, col);
                c.Line(x, y + r, x, y + r * 1.5f, lw, col);
                c.Rect(x - lw * 1.2f, y - r - lw * 3.2f, lw * 2.4f, lw * 2.4f, t.Trim);
                break;
            case ThemeStyle.Belter:
                // a hexagon with a hazard bar under it
                Poly(c, x, y, r * 1.1f, 6, Math.PI / 6, lw, col);
                c.Line(x - r * 0.4f, y + r * 1.5f, x + r * 0.4f, y + r * 1.5f, lw * 1.6f, t.Trim);
                c.Disc(x, y, lw * 0.9f, col);
                break;
            case ThemeStyle.Protogen:
                // a ring with chevrons either side, a magenta centre
                Arc(c, x, y, r, 0, 2 * Math.PI, lw, col);
                float g = r * 1.35f, k = r * 0.45f;
                c.Line(x - g - k, y - k, x - g, y, lw, col); c.Line(x - g - k, y + k, x - g, y, lw, col);
                c.Line(x + g + k, y - k, x + g, y, lw, col); c.Line(x + g + k, y + k, x + g, y, lw, col);
                c.Disc(x, y, lw, t.Trim);
                break;
            case ThemeStyle.Contact:
                // a radar contact cross with a gap and a dashed ring
                for (int i = 0; i < 8; i += 2) Arc(c, x, y, r, i * Math.PI / 4, (i + 1) * Math.PI / 4, lw, col.WithAlpha(0.7f));
                c.Line(x - r * 1.6f, y, x - r * 0.4f, y, lw, col); c.Line(x + r * 0.4f, y, x + r * 1.6f, y, lw, col);
                c.Line(x, y - r * 1.6f, x, y - r * 0.4f, lw, col); c.Line(x, y + r * 0.4f, x, y + r * 1.6f, lw, col);
                break;
            default:
                Arc(c, x, y, r, 0, 2 * Math.PI, lw, t.Text.WithAlpha(0.9f));
                c.Disc(x, y, lw * 0.8f, t.Text.WithAlpha(0.9f));
                break;
        }
    }

    /// <summary>Where to point, in the theme's style: a diamond (Classic), a lock box (Tachi), an octagon lock with a
    /// gold pip (UNN), a hazard triangle (Belter), a lock reticle (Protogen) or a bracketed contact (OPA).</summary>
    private static void AimMark(IMapCanvas c, float x, float y, float r, float lw, MapColor col)
    {
        var t = MapTheme.Current;
        switch (t.Style)
        {
            case ThemeStyle.Tachi:
                Corners(c, x, y, r, r * 0.55f, lw, col);
                c.Line(x - r * 0.35f, y, x + r * 0.35f, y, lw, col); c.Line(x, y - r * 0.35f, x, y + r * 0.35f, lw, col);
                break;
            case ThemeStyle.Naval:
                Poly(c, x, y, r * 1.05f, 8, Math.PI / 8, lw, col);
                c.Rect(x - lw * 1.3f, y - lw * 1.3f, lw * 2.6f, lw * 2.6f, t.Trim);
                break;
            case ThemeStyle.Belter:
                Poly(c, x, y + r * 0.15f, r * 1.15f, 3, -Math.PI / 2, lw, col);
                c.Line(x, y - r * 0.2f, x, y + r * 0.35f, lw * 1.4f, col);
                c.Disc(x, y + r * 0.6f, lw * 0.9f, col);
                break;
            case ThemeStyle.Protogen:
                Arc(c, x, y, r, 0, 2 * Math.PI, lw, col);
                Arc(c, x, y, r * 1.45f, -0.5, 0.5, lw, col.WithAlpha(0.7f)); Arc(c, x, y, r * 1.45f, Math.PI - 0.5, Math.PI + 0.5, lw, col.WithAlpha(0.7f));
                c.Line(x - r * 1.9f, y, x - r * 0.45f, y, lw, col); c.Line(x + r * 0.45f, y, x + r * 1.9f, y, lw, col);
                c.Line(x, y - r * 1.9f, x, y - r * 0.45f, lw, col); c.Line(x, y + r * 0.45f, x, y + r * 1.9f, lw, col);
                c.Disc(x, y, lw, t.Trim);
                break;
            case ThemeStyle.Contact:
                float b = r * 1.1f, k = r * 0.45f;
                c.Line(x - b, y - b, x - b + k, y - b, lw, col); c.Line(x - b, y - b, x - b, y + b, lw, col); c.Line(x - b, y + b, x - b + k, y + b, lw, col);
                c.Line(x + b, y - b, x + b - k, y - b, lw, col); c.Line(x + b, y - b, x + b, y + b, lw, col); c.Line(x + b, y + b, x + b - k, y + b, lw, col);
                Poly(c, x, y, r * 0.5f, 3, -Math.PI / 2, lw, col);
                break;
            default:
                Poly(c, x, y, r, 4, 0, lw, col);
                c.Disc(x, y, lw * 1.2f, col);
                break;
        }
    }

    /// <summary>The line from the nose to the aim: solid, or dashed in the themes with dashed orbits.</summary>
    private static void Lead(IMapCanvas c, float x0, float y0, float x1, float y1, float w, MapColor col)
    {
        var st = MapTheme.Current.Style;
        if (st != ThemeStyle.Belter && st != ThemeStyle.Contact && st != ThemeStyle.Tachi) { c.Line(x0, y0, x1, y1, w, col); return; }
        float dx = x1 - x0, dy = y1 - y0, len = (float)Math.Sqrt(dx * dx + dy * dy), dash = Math.Max(6, w * 6);
        if (len < 1) return;
        for (float s = 0; s < len; s += dash * 2)
        {
            float e = Math.Min(len, s + dash);
            c.Line(x0 + dx * s / len, y0 + dy * s / len, x0 + dx * e / len, y0 + dy * e / len, w, col);
        }
    }

    /// <summary>The label's tab: the theme's panel colour with an edge in the marker's colour (and the theme's trim).</summary>
    private static void Tab(IMapCanvas c, Box b, MapColor col, float lw)
    {
        var t = MapTheme.Current;
        c.Rect(b.X, b.Y, b.W, b.H, t.ApPanel.WithAlpha(0.8f));
        switch (t.Style)
        {
            case ThemeStyle.Tachi: Corners(c, b.X + b.W / 2, b.Y + b.H / 2, b.W / 2, Math.Min(b.H, b.W) * 0.3f, lw * 0.8f, col); break;
            case ThemeStyle.Naval: case ThemeStyle.Contact: c.Rect(b.X, b.Y, lw * 1.5f, b.H, t.Trim); break;
            case ThemeStyle.Belter: c.Rect(b.X, b.Bottom - lw * 1.5f, b.W, lw * 1.5f, t.Trim); break;
            case ThemeStyle.Protogen: c.Rect(b.X, b.Y, b.W, lw, col); c.Rect(b.X, b.Y + lw, Math.Min(b.W * 0.3f, b.H), lw, t.Trim); break;
            default: c.Rect(b.X, b.Y, lw * 1.5f, b.H, col); break;
        }
    }

    private static void Arc(IMapCanvas c, float x, float y, float r, double a0, double a1, float w, MapColor col)
    {
        int n = Math.Max(2, (int)Math.Ceiling((a1 - a0) / (Math.PI / 8)));
        for (int i = 0; i < n; i++)
        {
            double p = a0 + (a1 - a0) * i / n, q = a0 + (a1 - a0) * (i + 1) / n;
            c.Line(x + r * (float)Math.Cos(p), y + r * (float)Math.Sin(p), x + r * (float)Math.Cos(q), y + r * (float)Math.Sin(q), w, col);
        }
    }

    private static void Poly(IMapCanvas c, float x, float y, float r, int sides, double start, float w, MapColor col)
    {
        for (int i = 0; i < sides; i++)
        {
            double p = start + i * 2 * Math.PI / sides, q = start + (i + 1) * 2 * Math.PI / sides;
            c.Line(x + r * (float)Math.Cos(p), y + r * (float)Math.Sin(p), x + r * (float)Math.Cos(q), y + r * (float)Math.Sin(q), w, col);
        }
    }

    /// <summary>"RIGHT 21°, UP 12°": the turn from the nose to the aim, from where they sit on the screen.</summary>
    public static string TurnWords(float noseX, float noseY, float aimX, float aimY, double angle)
    {
        float dx = aimX - noseX, dy = aimY - noseY, len = (float)Math.Sqrt(dx * dx + dy * dy);
        if (len < 1) return Fmt.Num(angle, "0") + "°";
        double rt = angle * dx / len, up = -angle * dy / len;
        string a = Math.Abs(rt) >= 0.5 ? (rt > 0 ? "RIGHT " : "LEFT ") + Fmt.Num(Math.Abs(rt), "0") + "°" : null;
        string b = Math.Abs(up) >= 0.5 ? (up > 0 ? "UP " : "DOWN ") + Fmt.Num(Math.Abs(up), "0") + "°" : null;
        return a != null && b != null ? a + ", " + b : a ?? b ?? Fmt.Num(angle, "0") + "°";
    }

    /// <summary>Active style: a dotted line from the nose's box to the aim mark.</summary>
    private static void Dotted(IMapCanvas c, float x0, float y0, float x1, float y1, float px, float w, MapColor col)
    {
        float dx = x1 - x0, dy = y1 - y0, len = (float)Math.Sqrt(dx * dx + dy * dy);
        float skip = px * 1.5f, dash = Math.Max(2, px * 0.22f), step = Math.Max(5, px * 0.5f);
        if (len < skip * 2) return;
        dx /= len; dy /= len;
        for (float d = skip; d + dash < len - skip; d += step)
            c.Line(x0 + dx * d, y0 + dy * d, x0 + dx * (d + dash), y0 + dy * (d + dash), w, col);
    }

    /// <summary>Active style: nested boxes from the nose toward the aim mark, smaller and brighter as they near it.</summary>
    private static void Tunnel(IMapCanvas c, float x0, float y0, float x1, float y1, float r, float lw, MapColor col)
    {
        float dx = x1 - x0, dy = y1 - y0, len = (float)Math.Sqrt(dx * dx + dy * dy);
        if (len < r * 8) return;
        for (int i = 1; i <= 3; i++)
        {
            float f = i / 4f, h = r * (2.6f - 1.5f * f);
            Poly(c, x0 + dx * f, y0 + dy * f, h * 1.414f, 4, Math.PI / 4, lw * 0.5f, col.WithAlpha(0.12f + 0.14f * i));
        }
    }

    /// <summary>Active style: chevrons along the lead from the nose toward the aim, moving that way.</summary>
    private static void Chevrons(IMapCanvas c, float x0, float y0, float x1, float y1, float px, float lw, MapColor col)
    {
        float dx = x1 - x0, dy = y1 - y0, len = (float)Math.Sqrt(dx * dx + dy * dy);
        float gap = px * 2.4f, k = px * 0.32f, skip = px * 1.6f;
        if (len < skip * 2 + gap) return;
        dx /= len; dy /= len;
        float off = (float)(Clock * px * 3 % gap);
        if (off < 0) off += gap;
        for (float d = skip + off; d < len - skip; d += gap)
        {
            float x = x0 + dx * d, y = y0 + dy * d, a = 0.35f + 0.5f * (d / len);
            c.Line(x - dx * k - dy * k, y - dy * k + dx * k, x, y, lw * 0.8f, col.WithAlpha(a));
            c.Line(x - dx * k + dy * k, y - dy * k - dx * k, x, y, lw * 0.8f, col.WithAlpha(a));
        }
    }

    /// <summary>
    /// Active style: the velocity box, where the ship is moving (a square with side ticks and a centre dot) with its
    /// speed under it. Nothing in the Minimal style or off the screen.
    /// </summary>
    public static void DrawVector(IMapCanvas c, float px, float x, float y, bool on, string label)
    {
        if (Style == CueStyle.Minimal || !on) return;
        var t = MapTheme.Current;
        var col = t.Coast.WithAlpha(0.85f);
        float r = px * 0.75f, lw = Math.Max(1.2f, px / 11f);
        Poly(c, x, y, r * 1.414f, 4, Math.PI / 4, lw, col);
        c.Line(x - r * 1.6f, y, x - r, y, lw, col); c.Line(x + r, y, x + r * 1.6f, y, lw, col);
        c.Line(x, y - r * 1.6f, x, y - r, lw, col);
        c.Disc(x, y, lw * 0.9f, col);
        if (string.IsNullOrEmpty(label)) return;
        float tp = px * 0.6f, tw = c.TextWidth(label, tp);
        c.Rect(x - tw / 2 - px * 0.2f, y + r * 1.3f, tw + px * 0.4f, tp * 1.3f, t.ApPanel.WithAlpha(0.6f));
        c.Text(label, x - tw / 2, y + r * 1.3f + tp * 0.12f, tp, col);
    }

    /// <summary>Four corner brackets round a square of half-size h, arms k long.</summary>
    private static void Corners(IMapCanvas c, float x, float y, float h, float k, float w, MapColor col)
    {
        for (int sx = -1; sx <= 1; sx += 2)
            for (int sy = -1; sy <= 1; sy += 2)
            {
                float cx = x + sx * h, cy = y + sy * h;
                c.Line(cx, cy, cx - sx * k, cy, w, col);
                c.Line(cx, cy, cx, cy - sy * k, w, col);
            }
    }
}

/// <summary>
/// The stop call under the brake marker: whether full thrust still stops the ship in time
/// (<see cref="BurnGuide.StopError"/>). "stops in time" while braking with room to spare; "overshoot X at full thrust"
/// when even 100% can't. A change shows once it has held <see cref="Hold"/> s, and the figure is rounded to two digits
/// and changes at most every <see cref="Refresh"/> s.
/// </summary>
public sealed class StopReadout
{
    /// <summary>Seconds a new call must hold before it is shown.</summary>
    public const double Hold = 1.0;
    /// <summary>Seconds between changes of the figure.</summary>
    public const double Refresh = 1.0;

    private const int None = int.MinValue;
    private int shown = None, pending = None;
    private double pendingSince, shownAt;
    private string text;
    private BurnGuide.Phase phase;

    public void Reset() { shown = pending = None; text = null; }

    /// <summary>The call to show now (null: nothing), and whether it is a warning (it overshoots at full thrust).</summary>
    public string Update(double now, BurnGuide.Phase ph, double err, double dist, out bool bad)
    {
        bad = false;
        if (ph != phase) { Reset(); phase = ph; }
        if (double.IsNaN(err) || double.IsNaN(dist)) { Reset(); return null; }
        // within 100 m, or 1% of the way, of stopping on the point at full thrust counts as stopping in time
        int sign = err > Math.Max(100, 0.01 * dist) ? 1 : 0;
        if (sign == shown) pending = None;
        else
        {
            if (sign != pending) { pending = sign; pendingSince = now; }
            if (now - pendingSince >= Hold) { shown = sign; pending = None; shownAt = double.NegativeInfinity; }
        }
        if (shown == None) return null;
        if (now - shownAt >= Refresh && (shown == 0 || sign == shown))
        {
            shownAt = now;
            text = shown == 0 ? (ph == BurnGuide.Phase.Brake ? "stops in time" : null) : "overshoot " + Fmt.Dist(TwoDigits(err)) + " at full thrust";
        }
        bad = shown > 0 && text != null;
        return text;
    }

    /// <summary>A distance rounded to two significant digits (1 234 567 m → 1 200 000 m).</summary>
    public static double TwoDigits(double a)
    {
        if (a <= 0 || double.IsNaN(a) || double.IsInfinity(a)) return a;
        double p = Math.Pow(10, Math.Floor(Math.Log10(a)) - 1);
        return Math.Round(a / p) * p;
    }
}
