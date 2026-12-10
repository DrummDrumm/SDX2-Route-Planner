using System;
using System.Collections.Generic;
using System.Reflection;
using Sandbox.Game.Entities;
using Sandbox.Game.World;
using Sandbox.ModAPI;
using VRage.Game.Components;
using VRage.Game.ModAPI;
using HarmonyLib;
using VRageMath;

namespace SDX2_RoutePlanner;

/// <summary>
/// The link to SDX2's Flip and Burn mod (workshop 2832248541). Read-only: nothing is written to its list of
/// destinations or its selection.
///  - Its public mod API (channel 9806650): true high-speed velocity, whether the N list is open, opening it.
///  - Read-only reflection for what the API doesn't offer: the destination picked in the N list (Hud._selection),
///    whether its search box has focus, the grid's speed state, F&amp;B's own max acceleration
///    (Extensions.GetThrustData).
/// Picking in the list is Flip and Burn's own. What the plugin does to its window, client side: opens and closes the N
/// list (as the N key and its close button do), and stops its search box taking typing while the mouse is over the map.
/// </summary>
internal static class FlipAndBurnLink
{
    private const long Channel = 9806650;
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

    private static bool registered;
    public static bool ApiReady { get; private set; }
    private static Func<IMyCubeGrid, Vector3D> getVelocity;
    private static Func<bool> isNavMenuOpen;
    private static Action<bool, bool> setNavMenuOpen;

    // reflection (found once the mod's scripts are loaded)
    private static bool found;
    private static double nextSearch;
    private static FieldInfo sessionHud, hudSelection, hudNavMenu, sessionConfig;
    private static PropertyInfo menuSearching;
    private static MethodInfo getThrustData, getAs;
    private static Type speedControllerType;

    public static bool Found => found;

    public static void Load()
    {
        if (registered || MyAPIGateway.Utilities == null) return;
        registered = true;
        utilities = MyAPIGateway.Utilities;
        utilities.RegisterMessageHandler(Channel, OnMessage);
        utilities.SendModMessage(Channel, "init");
    }

    // MyAPIGateway.Utilities is cleared when a world closes, but the object behind it lives on: unregister on the one
    // the handler was registered on, or it stays there and the next world gets a second one
    private static IMyUtilities utilities;

    public static void Unload()
    {
        if (registered) try { utilities?.UnregisterMessageHandler(Channel, OnMessage); } catch { }
        utilities = null;
        registered = false; ApiReady = false; found = false; nextSearch = 0;
        getVelocity = null; isNavMenuOpen = null; setNavMenuOpen = null;
    }

    private static void OnMessage(object obj)
    {
        if (ApiReady || !(obj is Dictionary<string, Delegate> d)) return;
        try
        {
            getVelocity = d.TryGetValue("GetVelocity", out var a) ? a as Func<IMyCubeGrid, Vector3D> : null;
            isNavMenuOpen = d.TryGetValue("IsNavMenuOpen", out var b) ? b as Func<bool> : null;
            setNavMenuOpen = d.TryGetValue("SetNavMenuOpen", out var c) ? c as Action<bool, bool> : null;
            // F&B opens its list on N only when no cursor shows, but the game's cursor flag can miss a screen that takes
            // typing (the terminal's search box): N typed there opened the list behind it. F&B asks its open hooks first.
            if (d.TryGetValue("RegisterNavMenuOpenHook", out var h) && h is Action<bool, Func<bool>> register) register(true, MayOpenNavMenu);
            ApiReady = true;
            Plugin.Log("Flip and Burn API connected");
        }
        catch (Exception e) { Plugin.Log("Flip and Burn API failed: " + e.Message); }
    }

    /// <summary>Looks for the F&amp;B scripts every few seconds until found (mods compile while the world loads).</summary>
    public static void Search(double now)
    {
        if (found || now < nextSearch || MyScriptManager.Static == null) return;
        nextSearch = now + 5;
        try
        {
            foreach (var asm in MyScriptManager.Static.Scripts.Values)
            {
                var hud = asm.GetType("FlipAndBurn.Hud", false);
                var session = asm.GetType("FlipAndBurn.Session", false);
                if (hud == null || session == null) continue; // other mods carry copies of F&B's API in the same namespace
                hudSelection = hud.GetField("_selection", Any);
                sessionHud = session.GetField("Hud", Any);
                if (hudSelection == null || sessionHud == null) continue;
                hudNavMenu = hud.GetField("_navMenu", Any);
                menuSearching = asm.GetType("FlipAndBurn.NavigationMenu", false)?.GetProperty("Searching", Any);
                sessionConfig = session.GetField("Config", Any);
                getThrustData = asm.GetType("FlipAndBurn.Extensions", false)?.GetMethod("GetThrustData", Any, null, new[] { typeof(MyCubeGrid) }, null);
                speedControllerType = asm.GetType("FlipAndBurn.SpeedController", false);
                try
                {
                    foreach (var m in typeof(MyComponentBase).GetMethods())
                        if (speedControllerType != null && m.Name == "GetAs" && m.IsGenericMethodDefinition && m.GetParameters().Length == 0) { getAs = m.MakeGenericMethod(speedControllerType); break; }
                }
                catch (Exception e) { Plugin.Log("Flip and Burn speed state unavailable: " + e.Message); }
                found = true;
                Plugin.Log("Flip and Burn found in " + asm.GetName().Name);
                return;
            }
        }
        catch (Exception e) { Plugin.Log("Flip and Burn search failed: " + e.Message); }
    }

    // members of Flip and Burn's own types, looked up once
    private static MethodInfo menuClose;
    private static FieldInfo thrustValid, thrustAccel, settingsMaxSpeed, ctrlState;
    private static PropertyInfo configValue, stateValue;

    private static object Hud => found ? sessionHud.GetValue(null) : null;

    private static Type selType;
    private static PropertyInfo selName, selPos;
    private static FieldInfo selRing;

    /// <summary>The destination picked in F&amp;B's N list.</summary>
    public static bool TryGetSelection(out string name, out Vector3D pos)
    {
        name = null; pos = default;
        try
        {
            var sel = Hud == null ? null : hudSelection.GetValue(Hud);
            if (sel == null) return false;
            var t = sel.GetType();
            if (t != selType)
            {
                // looked up once per kind of destination, not every frame
                selName = t.GetProperty("Name", Any); selRing = t.GetField("SelectedPosition", Any); selPos = t.GetProperty("Position", Any);
                selType = t;
            }
            name = selName?.GetValue(sel) as string ?? "Destination";
            // an asteroid ring is picked at its point nearest the camera
            var ring = selRing?.GetValue(sel) as Vector3D?;
            pos = ring ?? (Vector3D)selPos.GetValue(sel);
            return true;
        }
        catch { return false; }
    }

    public static bool IsNavMenuOpen()
    {
        try { return isNavMenuOpen?.Invoke() ?? false; } catch { return false; }
    }

    /// <summary>True while F&amp;B's search box takes typing (our key must not fire then).</summary>
    public static bool IsSearching()
    {
        try
        {
            var menu = Hud == null || hudNavMenu == null ? null : hudNavMenu.GetValue(Hud);
            return menu != null && menuSearching != null && (bool)menuSearching.GetValue(menu);
        }
        catch { return false; }
    }

    private static FieldInfo menuSearchBox;
    private static PropertyInfo boxEditing, boxHighlighting;
    private static object blockedBox;
    private static bool wasEditing, wasHighlighting;

    /// <summary>
    /// While the mouse is over the map preview, F&amp;B's search box takes no typing (its editing and highlighting are
    /// switched off), so the map's keys can be used there; switched back as they were when it leaves.
    /// </summary>
    public static void BlockSearch(bool block)
    {
        try
        {
            if (!block)
            {
                if (blockedBox == null) return;
                var b = blockedBox; blockedBox = null;
                boxEditing.SetValue(b, wasEditing);
                boxHighlighting?.SetValue(b, wasHighlighting);
                return;
            }
            var menu = Hud == null || hudNavMenu == null ? null : hudNavMenu.GetValue(Hud);
            if (menu == null) return;
            if (menuSearchBox == null || menuSearchBox.DeclaringType != menu.GetType())
            {
                menuSearchBox = menu.GetType().GetField("_searchBox", Any);
                boxEditing = menuSearchBox?.FieldType.GetProperty("EnableEditing", Any);
                boxHighlighting = menuSearchBox?.FieldType.GetProperty("EnableTextHighlighting", Any);
            }
            var box = menuSearchBox?.GetValue(menu);
            if (box == null || boxEditing == null || box == blockedBox) return;
            if (blockedBox != null) BlockSearch(false);
            wasEditing = (bool)boxEditing.GetValue(box);
            wasHighlighting = boxHighlighting != null && (bool)boxHighlighting.GetValue(box);
            boxEditing.SetValue(box, false);
            boxHighlighting?.SetValue(box, false);
            blockedBox = box;
        }
        catch (Exception e) { blockedBox = null; Plugin.LogThrottled("can't pause Flip and Burn's search box: " + (e.InnerException ?? e).Message); }
    }

    public static void OpenNavMenu()
    {
        if (!MayOpenNavMenu()) return;
        try { setNavMenuOpen?.Invoke(true, false); } catch { }
    }

    /// <summary>
    /// The N list may open: nothing but the game view (or the full map, or a pop-up that is closing) has focus, and chat
    /// isn't open. Not while the terminal, the inventory or any other screen that takes typing is up.
    /// </summary>
    public static bool MayOpenNavMenu()
    {
        try
        {
            if (MyAPIGateway.Gui?.ChatEntryVisible ?? false) return false;
            var s = Sandbox.Graphics.GUI.MyScreenManager.GetScreenWithFocus();
            return s == null || s is Sandbox.Game.Gui.MyGuiScreenGamePlay || s.GetFriendlyName() == SharedCursor.Name
                || s.State != Sandbox.Graphics.GUI.MyGuiScreenState.OPENED;
        }
        catch { return true; }
    }

    /// <summary>Closes the N list (F&amp;B's own Close, as its close button does).</summary>
    public static void CloseNavMenu()
    {
        try
        {
            var menu = Hud == null || hudNavMenu == null ? null : hudNavMenu.GetValue(Hud);
            if (menu != null && menuClose == null) menuClose = menu.GetType().GetMethod("Close", Any, null, Type.EmptyTypes, null);
            if (menu != null && menuClose != null) { menuClose.Invoke(menu, null); return; }
            setNavMenuOpen?.Invoke(false, false);
        }
        catch (Exception e) { Plugin.LogThrottled("can't close Flip and Burn's list: " + (e.InnerException ?? e).Message); }
    }

    public static Vector3D Velocity(IMyCubeGrid grid)
    {
        try { if (getVelocity != null) return getVelocity(grid); } catch { }
        return grid?.Physics?.LinearVelocity ?? Vector3D.Zero;
    }

    /// <summary>F&amp;B's own max acceleration for the grid's physical group (m/s²), 0 if unknown.</summary>
    public static double MaxAcceleration(MyCubeGrid grid)
    {
        try
        {
            if (getThrustData == null || grid == null) return 0;
            var data = getThrustData.Invoke(null, new object[] { grid });
            if (thrustValid == null) { var t = data.GetType(); thrustValid = t.GetField("IsValid"); thrustAccel = t.GetField("MaxAcceleration"); }
            if (!(bool)thrustValid.GetValue(data)) return 0;
            return (double)thrustAccel.GetValue(data);
        }
        catch { return 0; }
    }

    /// <summary>F&amp;B's speed cap (Settings.MaxSpeed), or 50 km/s.</summary>
    public static double MaxSpeed()
    {
        try
        {
            var sync = sessionConfig?.GetValue(null);
            if (sync == null) return RoutePlan.DefaultMaxSpeed;
            configValue ??= sync.GetType().GetProperty("Value", Any);
            var settings = configValue?.GetValue(sync);
            if (settings != null) settingsMaxSpeed ??= settings.GetType().GetField("MaxSpeed", Any);
            var v = settings == null ? null : settingsMaxSpeed?.GetValue(settings);
            if (v is double d && d > 0) return d;
        }
        catch { }
        return RoutePlan.DefaultMaxSpeed;
    }

    /// <summary>The grid's F&amp;B speed state ("HighSpeed", "Normal", ...), or "".</summary>
    public static string State(IMyCubeGrid grid)
    {
        try
        {
            if (getAs == null || grid?.GameLogic == null) return "";
            var ctrl = getAs.Invoke(grid.GameLogic, null);
            if (ctrl == null) return "";
            ctrlState ??= ctrl.GetType().GetField("State", Any);
            var sync = ctrlState?.GetValue(ctrl);
            if (sync == null) return "";
            stateValue ??= sync.GetType().GetProperty("Value", Any);
            return stateValue?.GetValue(sync)?.ToString() ?? "";
        }
        catch { return ""; }
    }
}
