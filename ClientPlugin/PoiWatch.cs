using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sandbox.Game.World;

namespace SDX2_RoutePlanner;

/// <summary>
/// The stations among the points of interest SDX2's GameCore mod (workshop 3580646967) holds for you: the same ones it
/// lists under Flip and Burn's N (Session.ClientPointsOfInterest, sent by the server per player). Only discovered ones
/// count: the server sends an undiscovered point without its name and category, and those are skipped. Points that
/// aren't stations aren't kept. Read only; nothing is asked of the server.
/// </summary>
internal static class PoiWatch
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static bool found, failed;
    private static double nextSearch;
    private static FieldInfo cache;
    private static PropertyInfo pois;
    private static FieldInfo fName, fX, fY, fZ, fCategory;
    private static readonly List<KeyValuePair<string, V3>> none = new List<KeyValuePair<string, V3>>();

    public static void Reset() { found = false; failed = false; nextSearch = 0; fName = null; }

    /// <summary>The discovered stations (name, position); empty without the mod.</summary>
    public static List<KeyValuePair<string, V3>> Stations(double now)
    {
        try
        {
            if (!found && !failed && now >= nextSearch && MyScriptManager.Static != null)
            {
                nextSearch = now + 5;
                foreach (var asm in MyScriptManager.Static.Scripts.Values)
                {
                    cache = asm.GetType("GameCore.Session", false)?.GetField("ClientPointsOfInterest", Any);
                    pois = cache?.FieldType.GetProperty("Pois", Any);
                    if (pois == null) continue;
                    found = true;
                    Plugin.Log("GameCore found in " + asm.GetName().Name + ": discovered stations come from its points of interest too");
                    break;
                }
            }
            if (!found) return none;
            var list = new List<KeyValuePair<string, V3>>();
            if (!(pois.GetValue(cache.GetValue(null)) is IEnumerable all)) return none;
            foreach (var p in all)
            {
                if (p == null) continue;
                if (fName == null)
                {
                    var t = p.GetType();
                    fName = t.GetField("Name"); fX = t.GetField("X"); fY = t.GetField("Y"); fZ = t.GetField("Z"); fCategory = t.GetField("Category");
                    if (fName == null || fX == null || fY == null || fZ == null || fCategory == null)
                    { failed = true; found = false; Plugin.Log("GameCore's point data has changed: stations come from your GPS only"); return none; }
                }
                string name = (fName.GetValue(p) as string)?.Trim(), category = fCategory.GetValue(p) as string;
                // undiscovered (no name, no category): left alone, its position isn't read
                if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(category)) continue;
                if (category.IndexOf("Station", StringComparison.OrdinalIgnoreCase) < 0) continue;
                var pos = new V3((double)fX.GetValue(p), (double)fY.GetValue(p), (double)fZ.GetValue(p));
                list.Add(new KeyValuePair<string, V3>(name, pos));
            }
            return list;
        }
        catch (Exception e) { Plugin.LogThrottled("point of interest read failed: " + (e.InnerException ?? e).Message); return none; }
    }
}
