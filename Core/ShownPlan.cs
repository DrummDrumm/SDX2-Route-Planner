using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace SDX2_RoutePlanner;

/// <summary>
/// Which route goes to the map while the autopilot block flies its list: the list, until you change the plan. Then
/// the plan is shown, so a waypoint you add is seen, until it is sent to the block (the list changes) or cancelled.
/// </summary>
public sealed class ShownPlan
{
    /// <summary>Not flying for this long (s), the next flight starts afresh. Shorter gaps (leaving the seat, a pause) don't hide an edit.</summary>
    public const double Forget = 10;

    private string list, plan;
    private double seen = double.MinValue;

    public void Reset() { list = plan = null; seen = double.MinValue; }

    /// <summary>True: hand over the plan. <paramref name="planNow"/> null: there is no plan.</summary>
    public bool Plan(bool flying, string listNow, string planNow, double now)
    {
        if (!flying) return true;
        // (the same list less the points passed, as after a detour put in on the way, is still the flight the plan was changed in)
        if (now - seen > Forget || list == null || listNow == null || !list.EndsWith(listNow, System.StringComparison.Ordinal)) plan = planNow;
        list = listNow;
        seen = now;
        return planNow != null && planNow != plan;
    }

    /// <summary>The name of a point another program put into the list in flight, round an asteroid.</summary>
    public const string Inserted = "Asteroid dodge";

    /// <summary>A flight list as text: its points' places, the same however far along it the ship is.</summary>
    public static string Of(IList<FlightList.Point> points)
    {
        if (points == null) return null;
        var b = new StringBuilder();
        foreach (var p in points) if (p.Name != Inserted) Add(b, p.Name, p.Pos);
        return b.ToString();
    }

    /// <summary>The plan as text: what the pilot sets (stops, bends, detours taken out), not what is worked out from it.</summary>
    public static string Of(RouteTracker t)
    {
        if (t.TargetName == null) return null;
        var b = new StringBuilder();
        foreach (var u in t.UserPoints) Add(b, u.Name, u.Pos);
        Add(b, t.TargetName, t.Target);
        foreach (var kv in t.Bends) Add(b, "bend " + kv.Key, kv.Value);
        foreach (string s in t.Skipped) b.Append("past ").Append(s).Append('\n');
        return b.ToString();
    }

    private static void Add(StringBuilder b, string name, V3 at) => b.Append(name).Append(' ')
        .Append((at.X / 1000).ToString("F0", CultureInfo.InvariantCulture)).Append(' ')
        .Append((at.Y / 1000).ToString("F0", CultureInfo.InvariantCulture)).Append(' ')
        .Append((at.Z / 1000).ToString("F0", CultureInfo.InvariantCulture)).Append('\n');
}
