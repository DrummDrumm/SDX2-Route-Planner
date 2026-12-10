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
    /// destination; afterName / afterPos: the point after it (null at the last); fnbPick: F&amp;B's current pick.
    /// </summary>
    public static string Text(string target, int index, int count, string nextName, V3 nextPos, string afterName, V3 afterPos,
        V3 ship, V3 vel, double distLeft, double eta, string fnbPick, out string sub)
    {
        string text = "to " + Names.Short(target);
        if (count > 1) text += "    point " + (index + 1) + " of " + count;
        text += "    " + Fmt.Dist(distLeft);
        double speed = vel.Length;
        if (speed >= 1) text += "    " + Fmt.Speed(speed);
        if (eta > 0 && !double.IsInfinity(eta)) text += "    ETA " + Fmt.Time(eta);

        string next = Names.Short(nextName);
        if (fnbPick != nextName) { sub = "Pick \"" + next + "\" in N"; return text; }
        double t = TimeTo(ship, vel, nextPos), turn = afterName != null ? TurnAngle(ship, nextPos, afterPos) : 0;
        if (afterName != null && turn >= MinTurn && !double.IsNaN(t) && t <= TurnWarn)
            sub = "Turn " + Fmt.Num(turn, "0") + "° at " + next + " for " + Names.Short(afterName) + " in " + Fmt.Time(t);
        else
            sub = "Flip and Burn's box: " + next + (afterName != null ? "    then " + Names.Short(afterName) : "    (the destination)");
        return text;
    }

    /// <summary>The line's box on the HUD: MANUAL, the text, and the sub-line under it, centred on cx.</summary>
    public static Box Line(IMapCanvas c, float screenW, float y, float px, string text, string sub, float cx = float.NaN, float screenH = float.NaN)
    {
        const string head = "MANUAL";
        var t = MapTheme.Current;
        float u = px / 12f, pad = px * 1.1f, gap = px * 0.7f;
        float hw = c.TextWidth(head, px), tw = c.TextWidth(text, px);
        float w = Math.Max(hw + gap + tw, c.TextWidth(sub, px * 0.8f)) + pad * 2, h = px * 3.1f;
        if (float.IsNaN(cx)) cx = screenW / 2;
        float x = Math.Max(0, Math.Min(screenW - w, cx - w / 2));
        if (!float.IsNaN(screenH)) y = Math.Max(0, Math.Min(screenH - h, y));
        var b = new Box(x, y, w, h);
        PanelStyle.Frame(c, b, u, px, null);
        float lx = x + (w - (hw + gap + tw)) / 2, ty = y + px * 0.45f;
        c.Text(head, lx, ty, px, t.Accent);
        c.Text(text, lx + hw + gap, ty, px, t.Text);
        c.Text(sub, x + w / 2, y + px * 1.65f, px * 0.8f, t.Dim, TextAnchor.Center);
        return b;
    }
}
