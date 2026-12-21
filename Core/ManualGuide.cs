using System;

namespace SDX2_RoutePlanner;

/// <summary>
/// The HUD line while you fly a route by hand (MANUAL): which point Flip and Burn's box points at now, how far along
/// the route you are, and a heads-up shortly before a point where the route turns (F&amp;B plans to stop at each point
/// it's given, so you know the next leg is coming).
/// </summary>
public static class ManualGuide
{
    /// <summary>The heads-up shows this long before a turning point (at the speed you close on it).</summary>
    public const double TurnWarn = 30;
    /// <summary>Turns smaller than this (degrees) get no heads-up.</summary>
    public const double MinTurn = 10;

    /// <summary>The angle (degrees) between flying ship → next and next → after.</summary>
    public static double TurnAngle(V3 ship, V3 next, V3 after)
    {
        V3 a = (next - ship).Normalized, b = (after - next).Normalized;
        if (a.LengthSq < 0.5 || b.LengthSq < 0.5) return 0;
        return Math.Acos(Math.Max(-1, Math.Min(1, a.Dot(b)))) * 180 / Math.PI;
    }

    /// <summary>Seconds to the point at the speed you close on it; NaN when you aren't closing on it.</summary>
    public static double TimeTo(V3 ship, V3 vel, V3 point)
    {
        var d = point - ship;
        double dist = d.Length, closing = dist > 0 ? vel.Dot(d) / dist : 0;
        return closing > 1 ? dist / closing : double.NaN;
    }

    /// <summary>
    /// The line's text and sub-line. index / count: the point flown to (0-based) of all points including the
    /// destination; afterName / afterPos: the point after it (null at the last); fnbPick: F&amp;B's current pick;
    /// autopilot: the Route Autopilot is flying it, so there is nothing to pick.
    /// </summary>
    public static string Text(string target, int index, int count, string nextName, V3 nextPos, string afterName, V3 afterPos,
        V3 ship, V3 vel, double distLeft, double eta, string fnbPick, out string sub, bool autopilot = false)
    {
        // with points on the way, the line says which one is flown to now and how far it is; the destination and
        // the whole distance come after (the points behind are the filled segments under the line)
        string next = Names.Short(nextName);
        bool onTheWay = count > 1 && index + 1 < count;
        string text = onTheWay ? "next " + next + " (" + (index + 1) + " of " + count + ")    " + Fmt.Dist(V3.Distance(ship, nextPos))
            : "to " + Names.Short(target) + (count > 1 ? " (" + (index + 1) + " of " + count + ")" : "") + "    " + Fmt.Dist(distLeft);
        double speed = vel.Length;
        if (speed >= 1) text += "    " + Fmt.Speed(speed);
        if (onTheWay) text += "    " + Names.Short(target) + " " + Fmt.Dist(distLeft);
        text += "    ETA " + FlightInfo.Time(eta); // to the destination, always there ("--" when it isn't known)

        if (!autopilot && fnbPick != nextName) { sub = "Pick \"" + next + "\" in N" + (afterName != null ? "    then " + Names.Short(afterName) : ""); return text; }
        double t = TimeTo(ship, vel, nextPos), turn = afterName != null ? TurnAngle(ship, nextPos, afterPos) : 0;
        if (afterName != null && turn >= MinTurn && !double.IsNaN(t) && t <= TurnWarn)
            sub = "Turn " + Fmt.Num(turn, "0") + "° at " + next + " for " + Names.Short(afterName) + " in " + Fmt.Time(t);
        else if (autopilot)
            sub = afterName != null ? "then " + Names.Short(afterName) : "the last point: it stops there";
        else
            sub = "Flip and Burn's box: " + next + (afterName != null ? "    then " + Names.Short(afterName) : "    (the destination)");
        return text;
    }

    /// <summary>The text while the Route Autopilot's own full stop runs: the speed left, and the time to rest at the
    /// ship's full thrust (accel 0: not known).</summary>
    public static string StopText(double speed, double accel, out string sub)
    {
        sub = "Route Autopilot: full stop";
        return "to a stop    " + Fmt.Speed(speed) + (accel > 0.01 && speed >= 1 ? "    about " + Fmt.Time(speed / accel) : "");
    }

    /// <summary>The line's box on the HUD: MANUAL (or AUTOPILOT), a status after it (BRAKE; null: none), the text, and the sub-line under it, centred on cx.</summary>
    public static Box Line(IMapCanvas c, float screenW, float y, float px, string text, string sub, float cx = float.NaN, float screenH = float.NaN, int index = -1, int count = 0, string head = "MANUAL", string status = null)
    {
        var t = MapTheme.Current;
        float u = px / 12f, pad = px * 1.1f, gap = px * 0.7f;
        float headW = c.TextWidth(head, px), hw = headW + (status == null ? 0 : gap + c.TextWidth(status, px)), tw = c.TextWidth(text, px);
        float w = Math.Max(hw + gap + tw, c.TextWidth(sub, px * 0.8f)) + pad * 2, h = px * 3.1f;
        if (float.IsNaN(cx)) cx = screenW / 2;
        float x = Math.Max(0, Math.Min(screenW - w, cx - w / 2));
        if (!float.IsNaN(screenH)) y = Math.Max(0, Math.Min(screenH - h, y));
        var b = new Box(x, y, w, h);
        PanelStyle.Frame(c, b, u, px, null);
        float lx = x + (w - (hw + gap + tw)) / 2, ty = y + px * 0.45f;
        c.Text(head, lx, ty, px, t.Accent);
        if (status != null) c.Text(status, lx + headW + gap, ty, px, t.Brake);
        c.Text(text, lx + hw + gap, ty, px, t.Text);
        c.Text(sub, x + w / 2, y + px * 1.65f, px * 0.8f, t.Dim, TextAnchor.Center);
        if (BurnGuide.Style != BurnGuide.CueStyle.Minimal)
        {
            // brackets on the box's corners, and the route's points as segments along its foot (passed ones filled)
            float k = px * 0.7f, lw = Math.Max(1.2f, px / 10f), o = px * 0.3f;
            for (int sx = 0; sx <= 1; sx++)
                for (int sy = 0; sy <= 1; sy++)
                {
                    float qx = sx == 0 ? x - o : x + w + o, qy = sy == 0 ? y - o : y + h + o;
                    c.Line(qx, qy, qx + (sx == 0 ? k : -k), qy, lw, t.Accent); c.Line(qx, qy, qx, qy + (sy == 0 ? k : -k), lw, t.Accent);
                }
            if (count > 1 && index >= 0)
            {
                float sg = px * 0.25f, sw2 = (w - sg * (count - 1)) / count, sy2 = y + h + o * 0.4f;
                for (int i = 0; i < count; i++)
                    c.Rect(x + i * (sw2 + sg), sy2, sw2, Math.Max(2f, px * 0.16f), i < index ? t.Accent : i == index ? t.Accent.WithAlpha(0.55f) : t.Dim.WithAlpha(0.35f));
            }
        }
        return b;
    }
}
