using System;
using System.Collections.Generic;
using ProtogenVirtualDisplays.Api;
using VRage;
using VRage.Game.ModAPI;
using VRageMath;

namespace SDX2_RoutePlanner;

/// <summary>
/// The planner's app on the Virtual Displays plugin's in-cockpit screens: a card of the route's figures. Optional:
/// without Virtual Displays nothing happens. Drawn on this PC only, from what the planner already knows. (The map
/// apps are the SDX2 System Map plugin's.)
/// </summary>
internal static class VdApps
{
    public const string Name = "Protogen Systems Map Companion Route Planner";
    public const string InfoKey = "route.info";
    private static VirtualDisplaysApi api;
    private static readonly GameCanvas canvas = new GameCanvas();

    private static readonly List<MyTuple<string, string, string>> apps = new List<MyTuple<string, string, string>>
    {
        new MyTuple<string, string, string>(InfoKey, "ROUTE - Route info", "The route's figures: destination, distance, time, top speed, flip point, water it needs and the state"),
    };

    /// <summary>Listed outside an SDX2 world (where the planner doesn't run): nothing.</summary>
    private static readonly List<MyTuple<string, string, string>> none = new List<MyTuple<string, string, string>>();

    public static void Load()
    {
        if (api != null) return;
        try
        {
            api = new VirtualDisplaysApi();
            api.Load(() =>
            {
                api.AddApps(Name, _ => WorldGate.Active ? apps : none, Draw);
            });
        }
        catch (Exception e) { Plugin.LogThrottled("Virtual Displays link failed: " + e.Message); api = null; }
    }

    public static void Unload()
    {
        try { api?.Unload(); } catch { }
        api = null;
    }

    private static bool Draw(IMyCubeBlock seat, string key, int slot, Vector4 rect, float opacity)
    {
        if (key != InfoKey) return false;
        var box = new Box(rect.X, rect.Y, rect.Z, rect.W);
        if (box.W < 32 || box.H < 24) return true;
        canvas.PushClip(box.X, box.Y, box.W, box.H);
        try
        {
            if (!WorldGate.Active) Note(canvas, box, "ROUTE PLANNER", "Not an SDX2 world");
            else if (PlayGuard.Blocked && !PlayGuard.ViewOnly) Note(canvas, box, "ROUTE PLANNER", "Paused");
            else Info(canvas, box, opacity);
        }
        catch (Exception e) { Plugin.LogThrottled("virtual screen draw failed: " + e.Message); }
        finally { canvas.PopClip(); }
        return true;
    }

    internal static void Note(IMapCanvas canvas, Box b, string title, string msg)
    {
        var th = MapTheme.Current;
        float px = Math.Max(10, b.H / 12);
        canvas.Text(title, b.X + b.W / 2, b.Y + b.H / 2 - px * 1.4f, px, th.Accent, TextAnchor.Center);
        canvas.Text(msg, b.X + b.W / 2, b.Y + b.H / 2 + px * 0.2f, px * 0.8f, th.Dim, TextAnchor.Center);
    }

    /// <summary>
    /// The route card: title, then label / value rows. opacity is Virtual Displays' background setting for the screen (0-1):
    /// the title bar's dark fill fades to 0.25 + 0.75 x opacity of its strength and is left out at 0 (a transparent panel),
    /// so only the lines and text stay; the card has no backing of its own (Virtual Displays draws the screen's).
    /// </summary>
    internal static void Info(IMapCanvas canvas, Box b, float opacity = 1)
    {
        var th = MapTheme.Current;
        var snap = SidePreview.Snap;
        // what the autopilot block flies comes first, as on the flight cues and the map: the ship is going there, and
        // with a list pasted or left in the block there may be no plan here at all
        var flown = PbRoute.CuePath(snap.ShipPos, snap.ShipVel, snap.MaxAccel, snap.MaxSpeed);
        bool autopilot = flown != null;
        var path = flown ?? SidePreview.Path;
        float pad = Math.Max(3, b.W / 40), titleH = Math.Max(12, b.H / 9), tpx = titleH * 0.6f;
        if (float.IsNaN(opacity)) opacity = 1;
        float fill = opacity <= 0 ? 0 : 0.25f + 0.75f * Math.Min(1, opacity);
        if (fill > 0) canvas.Rect(b.X, b.Y, b.W, titleH, th.PanelBg.WithAlpha(0.8f * fill));
        canvas.Rect(b.X, b.Y + titleH - Math.Max(1, b.H / 200), b.W, Math.Max(1, b.H / 200), th.Accent.WithAlpha(0.7f));
        canvas.Text("ROUTE", b.X + pad, b.Y + (titleH - tpx) / 2, tpx, th.Accent);
        if (autopilot || PbRoute.Braking)
            canvas.Text(PbRoute.Braking ? "AUTOPILOT BRAKE" : "AUTOPILOT", b.Right - pad, b.Y + (titleH - tpx * 0.8f) / 2, tpx * 0.8f, th.Dim, TextAnchor.Right);

        var rows = new List<(string Label, string Value, bool Warn)>();
        string speedNow = snap.HasShip ? Fmt.Speed(snap.ShipVel.Length) : "--";
        if (path == null)
        {
            rows.Add(("Destination", snap.FnbTargetName ?? "None picked", false));
            rows.Add(("", "Pick one in Flip and Burn's list (N)", false));
            rows.Add(("Speed", speedNow, false));
        }
        else
        {
            rows.Add(("Destination", Names.Short(path.TargetName), false));
            rows.Add(("Distance", Fmt.Dist(path.Distance), false));
            rows.Add(("Time", Fmt.Time(path.Eta), false));
            if (path.Waypoints.Count > 0) rows.Add(("Waypoints", Math.Min(path.Next, path.Waypoints.Count) + " / " + path.Waypoints.Count + " passed", false));
            if (path.Next < path.Waypoints.Count)
            {
                var w = path.Waypoints[path.Next];
                rows.Add(("Next", Names.Short(w.Name) + ", " + Fmt.Dist(V3.Distance(snap.ShipPos, w.User ? w.Pick : w.Pos)), false));
            }
            double peak = 0, burn = 0;
            foreach (var leg in path.Legs) { peak = Math.Max(peak, leg.PeakSpeed); burn += leg.FuelBurn + leg.FuelBrake; }
            rows.Add(("Speed now / top", speedNow + " / " + Fmt.Speed(peak), false));
            if (path.Legs.Count > 0 && path.First.HasBurnPlan && (!autopilot || path.First.FlipAt > 0)) rows.Add((autopilot ? "Flip in" : "Flip at", Fmt.Dist(Math.Max(0, path.First.FlipAt)) + (autopilot ? "" : " along"), false));
            double water = autopilot ? (snap.WaterRate > 0 && snap.MaxAccel > 0.01 ? RouteFuel.Litres(path, snap.MaxAccel, snap.WaterRate) : double.NaN)
                : !double.IsNaN(snap.WaterUse) ? snap.WaterUse : snap.WaterRate > 0 ? burn * snap.WaterRate : double.NaN;
            if (!double.IsNaN(water))
                rows.Add(("Water needed / aboard", Litres(water) + " / " + Litres(snap.Water), snap.Water < water));
            if (path.Legs.Count > 0 && path.Final.TooFastToStop) rows.Add(("Warning", "Too fast to stop there", true));
        }

        float y = b.Y + titleH + pad * 0.6f;
        int n = Math.Max(7, rows.Count);
        float rowH = (b.Bottom - y - pad * 0.5f) / n, px = Math.Min(rowH * 0.62f, b.H / 13);
        foreach (var r in rows)
        {
            float ty = y + (rowH - px) / 2;
            // a long name or hint is drawn smaller, so it stays on the card
            float room = b.W - 2 * pad - (r.Label.Length > 0 ? canvas.TextWidth(r.Label, px) + pad : 0);
            float vpx = Math.Min(px, room / Math.Max(1f, canvas.TextWidth(r.Value, 1)));
            if (r.Label.Length > 0) canvas.Text(r.Label, b.X + pad, ty, px, th.Dim);
            canvas.Text(r.Value, b.Right - pad, ty + (px - vpx) / 2, vpx, r.Warn ? th.Warn : th.Text, TextAnchor.Right);
            y += rowH;
        }
    }


    private static string Litres(double l)
    {
        if (double.IsNaN(l)) return "--";
        if (l >= 1e6) return Fmt.Num(l / 1e6, "0.00") + " ML";
        if (l >= 1e4) return Fmt.Num(l / 1000, "0.0") + " kL";
        return Fmt.Num(l, "#,0") + " L";
    }
}
