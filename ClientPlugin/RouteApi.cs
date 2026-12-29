using System;
using VRageMath;

namespace SDX2_RoutePlanner;

/// <summary>
/// For other client plugins (called by reflection, so neither needs the other to build or run): what a trip through
/// some stops would cost with this ship, and ways to set, read and clear the route in the planner (a map plugin uses
/// these for picks made on the map). Game thread only. Nothing here flies the ship, writes to a block or talks to the
/// server: the route only shows in the Route Plan, where the pilot can copy it as text.
/// Type name: SDX2_RoutePlanner.RouteApi, in the assembly SDX2_RoutePlanner.
/// </summary>
public static class RouteApi
{
    /// <summary>Goes up when a member changes meaning; members are only ever added within a version.</summary>
    public const int Version = 5;

    /// <summary>The most stops in one call (the destination and eight waypoints).</summary>
    public const int MaxStops = RouteEstimate.MaxStops;

    /// <summary>False with no world, off SDX2, while the planner is paused, or with no ship under control.</summary>
    public static bool Ready
    {
        get { try { return WorldGate.Active && !PlayGuard.Blocked && SidePreview.Snap.HasShip && ShipWater.Ship != null; } catch { return false; } }
    }

    /// <summary>
    /// Plans the controlled ship → stops[0] → ... → the last stop with the planner's detour settings and the Route Plan's
    /// limits (thrust, brake, top speed), as if the ship carried extraMassKg more. Doesn't change the route. etaS =
    /// seconds for all legs, waterL = litres burned (NaN when the drives' use isn't known), distanceM = metres along the
    /// path, warning = "" or what's wrong (too little water, ...). False when it can't plan (the numbers are then NaN and
    /// warning says why). About a millisecond a call; keep it to some tens of calls every few seconds.
    /// </summary>
    public static bool Estimate(Vector3D[] stops, double extraMassKg, out double etaS, out double waterL, out double distanceM, out string warning)
    {
        etaS = waterL = distanceM = double.NaN; warning = "";
        try
        {
            if (!Ready) { warning = "Route Planner has no ship to plan for."; return false; }
            if (!SidePreview.Estimate(stops, extraMassKg, out var r)) { warning = r.Warning; return false; }
            etaS = r.Eta; waterL = r.Water; distanceM = r.Distance; warning = r.Warning ?? "";
            return true;
        }
        catch (Exception e) { Plugin.LogThrottled("RouteApi.Estimate failed: " + e); warning = "Route Planner couldn't plan that route."; return false; }
    }

    /// <summary>
    /// Makes this the route in the planner: the last stop is the destination (kept in the planner; Flip and Burn's own pick is left alone), the others
    /// waypoints in order, each under its name, and brings up the Route Plan (the N list stays closed). False, with the reason in warning, if it couldn't; true with a warning when a waypoint was left out.
    /// title is shown in the notice ("PriceScout: ore run").
    /// </summary>
    public static bool Plan(string title, Vector3D[] stops, string[] names, out string warning)
    {
        warning = "";
        try
        {
            if (!Ready) { warning = "Route Planner has no ship to plan for."; return false; }
            return SidePreview.PlanStops(title, stops, names, out warning);
        }
        catch (Exception e) { Plugin.LogThrottled("RouteApi.Plan failed: " + e); warning = "Route Planner couldn't set that route."; return false; }
    }

    /// <summary>
    /// As <see cref="Plan"/>, for a run with something to do at every stop: the route comes to rest short of each one, and
    /// its flight list says "stop wait go" there, so an autopilot hands back at the stop and flies on to the next when the
    /// pilot tells it to. A place may come again later in the list (there and back). Since version 5.
    /// </summary>
    public static bool PlanStops(string title, Vector3D[] stops, string[] names, out string warning)
    {
        warning = "";
        try
        {
            if (!Ready) { warning = "Route Planner has no ship to plan for."; return false; }
            return SidePreview.PlanStops(title, stops, names, out warning, rest: true);
        }
        catch (Exception e) { Plugin.LogThrottled("RouteApi.PlanStops failed: " + e); warning = "Route Planner couldn't set that route."; return false; }
    }

    /// <summary>As <see cref="Estimate"/>, coming to rest at every stop (<see cref="PlanStops"/>). Since version 5.</summary>
    public static bool EstimateStops(Vector3D[] stops, double extraMassKg, out double etaS, out double waterL, out double distanceM, out string warning)
    {
        etaS = waterL = distanceM = double.NaN; warning = "";
        try
        {
            if (!Ready) { warning = "Route Planner has no ship to plan for."; return false; }
            if (!SidePreview.Estimate(stops, extraMassKg, out var r, true)) { warning = r.Warning; return false; }
            etaS = r.Eta; waterL = r.Water; distanceM = r.Distance; warning = r.Warning ?? "";
            return true;
        }
        catch (Exception e) { Plugin.LogThrottled("RouteApi.EstimateStops failed: " + e); warning = "Route Planner couldn't plan that route."; return false; }
    }

    /// <summary>
    /// As <see cref="Plan"/>, without bringing up the Route Plan: for a pick made on a map that is up
    /// (set the destination, add or move a waypoint: read <see cref="Stops"/>, change the list, set it again).
    /// The route is planned and published for the map (<see cref="RouteHandoff"/>) before this returns. With title
    /// null or empty no notice is shown (a drag sets the route every frame). Called while the map plugin's full map
    /// is in front, the Route Plan comes up on that map. Since version 2.
    /// </summary>
    public static bool Set(string title, Vector3D[] stops, string[] names, out string warning)
    {
        warning = "";
        try
        {
            if (!Ready) { warning = "Route Planner has no ship to plan for."; return false; }
            return SidePreview.PlanStops(title, stops, names, out warning, false);
        }
        catch (Exception e) { Plugin.LogThrottled("RouteApi.Set failed: " + e); warning = "Route Planner couldn't set that route."; return false; }
    }

    /// <summary>
    /// The route's stops as they are now: the pilot's waypoints in order, then the destination, each with its name.
    /// The detours the planner adds round worlds are not stops, nor are stops of <see cref="PlanStops"/> already made. False (and empty arrays) with no route. Since version 2.
    /// </summary>
    public static bool Stops(out Vector3D[] stops, out string[] names)
    {
        stops = new Vector3D[0]; names = new string[0];
        try { return WorldGate.Active && !PlayGuard.Blocked && SidePreview.CurrentStops(out stops, out names); }
        catch (Exception e) { Plugin.LogThrottled("RouteApi.Stops failed: " + e); return false; }
    }

    /// <summary>Clears the planner's route (Flip and Burn's own pick is left alone). False when there was none or
    /// the planner is paused. Since version 2.</summary>
    public static bool Clear()
    {
        try
        {
            if (!WorldGate.Active || PlayGuard.Blocked || !SidePreview.CurrentStops(out _, out _)) return false;
            SidePreview.ClearRoute();
            return true;
        }
        catch (Exception e) { Plugin.LogThrottled("RouteApi.Clear failed: " + e); return false; }
    }

    /// <summary>
    /// The route being flown now in figures, for a map to show: the autopilot block's list while it flies, else the
    /// planned route. status: "AUTOPILOT  BRAKE", "MANUAL  BURN"; then rows of label (may be ""), value, and whether it is a
    /// warning ("Destination", "ETA", "Next", ...: show them as given, in order). False with no route. Worked out at most
    /// four times a second. Since version 4.
    /// </summary>
    public static bool FlightInfo(out string status, out string[] labels, out string[] values, out bool[] warnings)
    {
        status = ""; labels = new string[0]; values = new string[0]; warnings = new bool[0];
        try
        {
            if (!WorldGate.Active) return false;
            var f = SidePreview.Info;
            if (f == null) return false;
            status = f.Status;
            labels = f.Rows.ConvertAll(r => r.Label).ToArray(); values = f.Rows.ConvertAll(r => r.Value).ToArray(); warnings = f.Rows.ConvertAll(r => r.Warn).ToArray();
            return true;
        }
        catch (Exception e) { Plugin.LogThrottled("RouteApi.FlightInfo failed: " + e); return false; }
    }

    /// <summary>The same figures on the HUD, drawn by the planner: on or off (a map's button switches it). Saved. Since version 4.</summary>
    public static bool FlightInfoOnHud
    {
        get { try { return SidePreview.InfoOnHud; } catch { return false; } }
        set { try { SidePreview.InfoOnHud = value; } catch (Exception e) { Plugin.LogThrottled("RouteApi.FlightInfoOnHud failed: " + e); } }
    }

    /// <summary>
    /// True when the point (screen pixels) is on one of the planner's panels or buttons over the full-screen map, or a press
    /// that began on one is still held: the map should then not highlight what is under it. Since version 4.
    /// </summary>
    public static bool OverMapPanel(float x, float y)
    {
        try { return FullMapPanel.Over(x, y); } catch { return false; }
    }

    /// <summary>The name the planner gives the next waypoint that has none of its own ("Waypoint 1", "Waypoint 2", ...:
    /// the first not in the route). A map gives it to a point in space, so such points can be told from stations and
    /// GPS points by the "Waypoint " prefix. Since version 3.</summary>
    public static string NextWaypointName()
    {
        try { return SidePreview.Tracker.NextUserName(); } catch { return "Waypoint 1"; }
    }

    /// <summary>
    /// The route goes straight past the world whose detour point (kind 1 on the hook) is nearest at, also after it is
    /// planned again, until <see cref="RestoreDetours"/> or a new destination. Published at once. Since version 3.
    /// </summary>
    public static bool RemoveDetour(Vector3D at, out string warning)
    {
        warning = "";
        try
        {
            if (!Ready) { warning = "Route Planner has no ship to plan for."; return false; }
            return SidePreview.RemoveDetourNear(new V3(at.X, at.Y, at.Z), out warning);
        }
        catch (Exception e) { Plugin.LogThrottled("RouteApi.RemoveDetour failed: " + e); warning = "Route Planner couldn't remove that detour."; return false; }
    }

    /// <summary>Plans round the worlds whose detours were removed again. False when none was. Since version 3.</summary>
    public static bool RestoreDetours(out string warning)
    {
        warning = "";
        try
        {
            if (!Ready) { warning = "Route Planner has no ship to plan for."; return false; }
            return SidePreview.RestoreDetours(out warning);
        }
        catch (Exception e) { Plugin.LogThrottled("RouteApi.RestoreDetours failed: " + e); warning = "Route Planner couldn't restore the detours."; return false; }
    }

    /// <summary>
    /// The leg whose flip point (kind 2 on the hook) or bend point (kind 4) is nearest legPoint curves through to,
    /// flown without stopping; with to back near the leg's straight line it is straight again. Published at once.
    /// Since version 3.
    /// </summary>
    public static bool Bend(Vector3D legPoint, Vector3D to, out string warning)
    {
        warning = "";
        try
        {
            if (!Ready) { warning = "Route Planner has no ship to plan for."; return false; }
            return SidePreview.BendNear(new V3(legPoint.X, legPoint.Y, legPoint.Z), new V3(to.X, to.Y, to.Z), out warning);
        }
        catch (Exception e) { Plugin.LogThrottled("RouteApi.Bend failed: " + e); warning = "Route Planner couldn't bend that leg."; return false; }
    }

    /// <summary>The bent leg whose bend point (kind 4) is nearest bendPoint is straight again. Since version 3.</summary>
    public static bool Straighten(Vector3D bendPoint, out string warning)
    {
        warning = "";
        try
        {
            if (!Ready) { warning = "Route Planner has no ship to plan for."; return false; }
            return SidePreview.StraightenNear(new V3(bendPoint.X, bendPoint.Y, bendPoint.Z), out warning);
        }
        catch (Exception e) { Plugin.LogThrottled("RouteApi.Straighten failed: " + e); warning = "Route Planner couldn't straighten that leg."; return false; }
    }

    /// <summary>
    /// The ship as the planner reads it: mass now (kg, with cargo), acceleration at full thrust (m/s²), water in the tanks
    /// and their capacity (L), and the fusion drives' water use at full thrust (L/s). 0 = not known. False with no ship.
    /// </summary>
    public static bool Ship(out double massKg, out double accel, out double waterL, out double waterCapL, out double waterRate)
    {
        massKg = accel = waterL = waterCapL = waterRate = 0;
        try
        {
            if (!Ready) return false;
            var s = SidePreview.Snap;
            massKg = SidePreview.ShipMass(); accel = s.MaxAccel; waterL = s.Water; waterCapL = s.WaterCap; waterRate = s.WaterRate;
            return true;
        }
        catch (Exception e) { Plugin.LogThrottled("RouteApi.Ship failed: " + e); return false; }
    }
}
