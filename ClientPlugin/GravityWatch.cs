using System;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Planet;
using Sandbox.Game.GameSystems;
using VRage.Game.ModAPI;
using VRageMath;

namespace SDX2_RoutePlanner;

/// <summary>
/// Whether the ship is in a planet's or moon's gravity well right now (the gravity the game's own HUD shows), once a
/// second, for the map (<see cref="MapSnapshot.InGravity"/>). It also takes each loaded planet's size and well from the
/// game for the route's detours. Nothing is asked about places the ship isn't at.
/// </summary>
internal static class GravityWatch
{
    private const double Interval = 1.0;
    /// <summary>Gravity under this (m/s²) is counted as none (0.05 g, about where the game's wells end).</summary>
    public const double Threshold = 0.49;

    private static double nextScan;
    private static bool wasIn;

    public static void Reset()
    {
        WorldStore.Restore(); // the table's numbers, then what the game said about each world when it was last loaded
    }

    private const double WellsInterval = 10;
    private static double nextWells;

    /// <summary>
    /// Each loaded planet's or moon's gravity well edge (the game's own limit, where it falls to 0.05 g) onto the
    /// world it is, so a route to that world stops outside it (<see cref="RouteExport.WellStop"/>). Its centre and
    /// radius too, as the game has them; all of it is stored (<see cref="WorldStore"/>) and used from then on.
    /// </summary>
    private static void ReadWells()
    {
        bool changed = false, store = false;
        try
        {
            foreach (var planet in MyPlanets.GetPlanets())
            {
                var c = planet.PositionComp.GetPosition();
                var pos = new V3(c.X, c.Y, c.Z);
                var gravity = planet.Components.Get<MyGravityProviderComponent>();
                if (gravity == null) continue;
                for (int i = 0; i < SystemData.Worlds.Length; i++)
                {
                    var w = SystemData.Worlds[i];
                    if (!w.IsObstacle && !w.IsStar && V3.Distance(WorldStore.TablePos[i], pos) < WorldStore.TableRadius[i] * 0.5)
                    {
                        double was = w.Well, now = gravity.GravityLimit;
                        w.Well = now;
                        if (Math.Abs(now - was) > 1000) changed = true;
                        if (Math.Abs(now - was) > 1) store = true;
                        // where the game has it, and how big
                        double radius = planet.AverageRadius;
                        if (WorldStore.Plausible(i, pos, radius) && (V3.Distance(w.Pos, pos) > 1 || Math.Abs(w.Radius - radius) > 1))
                        {
                            if (V3.Distance(w.Pos, pos) > 100 || Math.Abs(w.Radius - radius) > 100) changed = true;
                            w.Pos = pos; w.Radius = radius; store = true;
                        }
                        // its gravity by the game's formula (for how low the ship can safely go), and its atmosphere
                        if (gravity is IMySphericalNaturalGravityComponent sph)
                        {
                            double g = sph.Intensity * 9.81;
                            if (Math.Abs(g - w.SurfaceG) > 0.01 || Math.Abs(sph.MaxRadius - w.Hills) > 100) changed = store = true;
                            w.SurfaceG = g; w.Falloff = sph.Falloff; w.Hills = sph.MaxRadius;
                        }
                        double atmo = planet.HasAtmosphere ? planet.AtmosphereRadius : 0;
                        if (Math.Abs(atmo - w.Atmosphere) > 100) changed = store = true;
                        w.Atmosphere = atmo;
                    }
                }
            }
        }
        catch (Exception e) { Plugin.LogThrottled("gravity wells: " + e.Message); }
        if (store) WorldStore.Save();
        // routes go round worlds just outside their wells: a route planned before a well was known is planned again
        if (changed && SidePreview.Path != null) SidePreview.Replan();
    }


    public static void Update(double now, MapSnapshot snap)
    {
        if (now < nextScan) return;
        nextScan = now + Interval;
        if (now >= nextWells) { nextWells = now + WellsInterval; ReadWells(); }
        snap.GravityName = null; snap.InGravity = false; snap.GravityG = 0;
        if (!snap.HasShip) { wasIn = false; return; }
        try
        {
            double gHere = G(snap.ShipPos);
            snap.InGravity = gHere >= Threshold;
            snap.GravityG = gHere / 9.81;
            if (snap.InGravity) snap.GravityName = Nearest(snap.ShipPos);
            wasIn = snap.InGravity;
        }
        catch (Exception e) { Plugin.LogThrottled("gravity watch: " + e.Message); }
    }

    /// <summary>Natural gravity at p, m/s², as a vector.</summary>
    public static V3 At(V3 p) { var g = MyGravityProviderSystem.CalculateNaturalGravityInPoint(new Vector3D(p.X, p.Y, p.Z)); return new V3(g.X, g.Y, g.Z); }

    private static double G(V3 p) => MyGravityProviderSystem.CalculateNaturalGravityInPoint(new Vector3D(p.X, p.Y, p.Z)).Length();

    /// <summary>
    /// Whose well the point is in: the game's closest planet (its voxel map is named "Pallas-12345d10000"), else the
    /// map's world nearest the point by distance to its surface. The Belt's dwarf planets count: Pallas's well was
    /// called Ceres's when they were left out.
    /// </summary>
    private static string Nearest(V3 p)
    {
        try
        {
            var planet = MyGamePruningStructure.GetClosestPlanet(new Vector3D(p.X, p.Y, p.Z));
            string sn = planet?.StorageName;
            if (!string.IsNullOrEmpty(sn))
            {
                int dash = sn.IndexOf('-');
                string key = dash > 0 ? sn.Substring(0, dash) : sn;
                foreach (var w in SystemData.Worlds)
                    if (string.Equals(w.Name, key, StringComparison.OrdinalIgnoreCase)) return w.Name;
                return key;
            }
        }
        catch { /* the map's own list below */ }
        string best = "a planet"; double bd = double.MaxValue;
        foreach (var w in SystemData.Worlds)
        {
            if (w.IsObstacle || w.Name == "Sol" || w.IsField) continue;
            double d = V3.Distance(p, w.Pos) - w.Radius;
            if (d < bd) { bd = d; best = w.Name; }
        }
        return best;
    }
}
