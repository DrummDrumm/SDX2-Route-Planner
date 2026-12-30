using System;
using System.Reflection;
using HarmonyLib;
using Sandbox.Graphics;
using Sandbox.Graphics.GUI;
using VRage.Input;

namespace SDX2_RoutePlanner;

/// <summary>
/// The Route Plan over the map plugin's full-screen map: a destination picked there (it reaches the planner through
/// RouteApi.Set) brings the panel up on the map, so the speed, thrust, route info and COPY buttons are at hand without
/// closing the map. CLOSE puts it away until another destination is picked or the map is opened again.
/// While it is away, a ROUTE PLAN button in its place brings it back (with no route yet: how to pick a destination).
/// The map's screen is found by its name; its Draw gets a postfix (the panel is drawn over it) and its HandleInput a
/// prefix (a press that starts on the panel, or the wheel over it, doesn't also turn or zoom the map). Without the
/// map plugin none of this does anything. With a controller in use the map has a cursor of its own (a cross, drawn by
/// its Draw, so the panel would cover it): the panel reads it in place of the mouse, A clicks, and it is drawn again on top.
/// If those fields of the map aren't found, the panel works with the mouse only. Drawing and the planner's own route only: nothing is written to a block.
/// </summary>
internal static class FullMapPanel
{
    private const string ScreenName = "SDX2SystemMap";
    private const string PickHint = "Shift+click a world, station or GPS point on the map.";

    private static readonly GameCanvas canvas = new GameCanvas();
    private static readonly PanelUi ui = new PanelUi();
    private static bool patched, shown, dismissed, grab, empty;
    private static string lastDest, toast;
    private static double nextLook, drawnAt = double.MinValue, toastUntil;
    private static Box box, infoBox;

    private static MyGuiScreenBase FocusedMap()
    {
        try { var s = MyScreenManager.GetScreenWithFocus(); return s != null && s.GetFriendlyName() == ScreenName ? s : null; }
        catch { return null; }
    }

    /// <summary>RouteApi.Set took a route: with the full map in front, the Route Plan comes up on it.</summary>
    public static void Picked(string destination)
    {
        if (FocusedMap() == null) return;
        if (destination != lastDest) dismissed = false; // another destination: CLOSE no longer holds
        lastDest = destination;
        if (!dismissed) shown = true;
    }

    /// <summary>Every frame: finds the map's screen (to patch it, once) and forgets the panel when the map has closed.</summary>
    public static void Update(double now)
    {
        if (now < nextLook) return;
        nextLook = now + 0.5;
        var map = FocusedMap();
        if (map != null && !patched) Patch(map.GetType());
        if (map == null && now - drawnAt > 1) Reset();
    }

    public static void Reset() { shown = dismissed = grab = empty = aHere = aWas = false; lastDest = toast = null; box = infoBox = default; }

    private static void Patch(Type t)
    {
        patched = true;
        try
        {
            const BindingFlags f = BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly;
            var draw = t.GetMethod("Draw", f, null, Type.EmptyTypes, null);
            var input = t.GetMethod("HandleInput", f, null, new[] { typeof(bool) }, null);
            if (draw == null || Plugin.Harmony == null) { Plugin.Log("full map found, but the Route Plan can't be drawn on it"); return; }
            const BindingFlags own = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            padModeField = t.GetField("padMode", own); padXField = t.GetField("padX", own); padYField = t.GetField("padY", own);
            Plugin.Harmony.Patch(draw, postfix: new HarmonyMethod(typeof(FullMapPanel), nameof(AfterDraw)));
            if (input != null) Plugin.Harmony.Patch(input, prefix: new HarmonyMethod(typeof(FullMapPanel), nameof(BeforeInput)));
            Plugin.Log("full map found: a destination picked on it brings up the Route Plan");
        }
        catch (Exception e) { Plugin.Log("the Route Plan can't be drawn on the full map: " + e.Message); }
    }

    // the map's controller cursor: in use, and where (screen pixels)
    private static FieldInfo padModeField, padXField, padYField;

    private static bool PadCursor(object map, out float x, out float y)
    {
        x = y = 0;
        try
        {
            if (map == null || padModeField == null || padXField == null || padYField == null || !(bool)padModeField.GetValue(map)) return false;
            x = (float)padXField.GetValue(map); y = (float)padYField.GetValue(map);
            return true;
        }
        catch { padModeField = null; return false; }
    }

    /// <summary>The map's cross again, over the panel.</summary>
    private static void DrawPadCursor(float x, float y, float unit)
    {
        float r = unit * 1.1f, g = unit * 0.35f, w = Math.Max(2f, unit * 0.14f);
        for (int pass = 0; pass < 2; pass++)
        {
            float lw = pass == 0 ? w * 2.2f : w;
            var col = pass == 0 ? MapColor.Rgb(0x05090E, 200) : MapColor.Rgb(0xFFFFFF);
            canvas.Line(x - r, y, x - g, y, lw, col); canvas.Line(x + g, y, x + r, y, lw, col);
            canvas.Line(x, y - r, x, y - g, lw, col); canvas.Line(x, y + g, x, y + r, lw, col);
        }
    }

    private static bool aWas, aHere; // A held at the last draw; it went down on the panel

    private static void Cursor(out float x, out float y)
    {
        var m = MyGuiManager.GetScreenCoordinateFromNormalizedCoordinate(MyGuiManager.MouseCursorPosition);
        x = m.X; y = m.Y;
    }

    // the map's own theme (SDX2_SystemMap.MapTheme.Current), read so the panel on its map looks like the map
    private static FieldInfo mapThemeField;
    private static bool mapThemeLooked;
    private static object mapThemeSeen;
    private static MapTheme mapTheme;

    /// <summary>The map plugin's theme now, as the planner's own MapTheme; null if it can't be read.</summary>
    private static MapTheme MapLook()
    {
        try
        {
            if (!mapThemeLooked)
            {
                mapThemeLooked = true;
                foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
                {
                    var t = a.GetType("SDX2_SystemMap.MapTheme", false);
                    if (t == null) continue;
                    mapThemeField = t.GetField("Current", BindingFlags.Public | BindingFlags.Static);
                    break;
                }
                Plugin.Log(mapThemeField != null ? "full map: the Route Plan follows the map's theme" : "full map: the map's theme can't be read, the Route Plan keeps its own");
            }
            var cur = mapThemeField?.GetValue(null);
            if (!ReferenceEquals(cur, mapThemeSeen)) { mapThemeSeen = cur; mapTheme = MapTheme.CopyOf(cur); }
            return mapTheme;
        }
        catch { return null; }
    }

    private static void AfterDraw(MyGuiScreenBase __instance)
    {
        var own = MapTheme.Current;
        bool pad = false; float cx = 0, cy = 0;
        try
        {
            MapTheme.Current = MapLook() ?? own; // drawn in the map's look; the planner's own theme is put back below
            double now = Plugin.Now;
            drawnAt = now;
            Box wasBox = box, wasInfo = infoBox;
            box = infoBox = default;
            if (!WorldGate.Active || PlayGuard.Blocked) return;
            if (SidePreview.Path == null) shown = false; // no route, or it was cleared
            else empty = false;
            var full = MyGuiManager.GetFullscreenRectangle();
            float sw = full.Width, sh = full.Height, px = Math.Max(14f, sh / 52f), margin = sh * 0.022f;
            float w = Math.Min(px * 30, sw * 0.3f), x = Plugin.Settings.PlanSide == 2 ? sw - margin - w : margin, y = sh * 0.08f;
            var input = MyInput.Static;
            bool focus = input != null && MyScreenManager.GetScreenWithFocus() == __instance;
            Cursor(out float mx, out float my);
            pad = PadCursor(__instance, out cx, out cy);
            if (pad)
            {
                // the controller's cursor is the mouse here, and A its button (one that went down on the panel)
                bool a = focus && GamePad.ADown, pressed = a && !aWas && (wasBox.Contains(cx, cy) || wasInfo.Contains(cx, cy)), released = !a && aHere;
                aHere = a && (aHere || pressed); aWas = a;
                ui.Input(canvas, cx, cy, aHere, pressed, focus && released);
            }
            else
            {
                aHere = false; aWas = GamePad.ADown;
                ui.Input(canvas, mx, my, focus && input.IsLeftMousePressed(), focus && input.IsNewLeftMousePressed(), focus && input.IsNewLeftMouseReleased());
            }
            // a route is being flown: its figures on the side away from the Route Plan, and the button that shows them
            var flown = SidePreview.Info;
            bool only = flown != null && SidePreview.Path == null; // the list is in the autopilot block, not planned here
            var set = Plugin.Settings;
            if (flown != null && !(only && empty && !shown))
            {
                float ix = set.PlanSide == 2 ? margin : sw - margin - w;
                if (set.FlightInfoMap)
                {
                    var ih = flown.DrawPlan(ui, ix, y, w, sh, px, set.FlightInfoHud);
                    infoBox = ih.Panel;
                    if (ih.Hud) SidePreview.InfoOnHud = !set.FlightInfoHud;
                    if (ih.Close) { set.FlightInfoMap = false; Plugin.SaveSettings(); }
                }
                else
                {
                    float fw = canvas.TextWidth("FLIGHT INFO", px) + px * 2.4f;
                    infoBox = new Box(set.PlanSide == 2 ? margin : sw - margin - fw, y, fw, px * 1.9f);
                    if (ui.Button(infoBox, "FLIGHT INFO", px, PlanPanel.Go)) { set.FlightInfoMap = true; Plugin.SaveSettings(); }
                }
            }
            if (!shown)
            {
                // the ROUTE PLAN button where the panel goes: brings the panel back (with no route yet, how to pick a
                // destination; pressed again, that goes away)
                string label = empty ? "CLOSE ROUTE PLAN" : "ROUTE PLAN";
                float bw = canvas.TextWidth(label, px) + px * 2.4f, bh = px * 1.9f;
                var b = new Box(Plugin.Settings.PlanSide == 2 ? sw - margin - bw : margin, y, bw, bh);
                box = b;
                if (ui.Button(b, label, px, empty ? PlanPanel.Dim : PlanPanel.Go))
                {
                    if (SidePreview.Path != null) { shown = true; dismissed = false; }
                    else empty = !empty;
                }
                if (empty)
                {
                    Box e;
                    if (only)
                    {
                        var ih = flown.DrawPlan(ui, x, b.Bottom + px * 0.5f, w, sh, px, set.FlightInfoHud, SidePreview.FlownNote);
                        if (ih.Hud) SidePreview.InfoOnHud = !set.FlightInfoHud;
                        if (ih.Close) empty = false;
                        e = ih.Panel;
                    }
                    else e = PlanPanel.EmptyPlan(ui, x, b.Bottom + px * 0.5f, w, sh, px, null, PickHint);
                    box = new Box(Math.Min(b.X, e.X), b.Y, Math.Max(b.Right, e.Right) - Math.Min(b.X, e.X), e.Bottom - b.Y);
                }
                return;
            }
            var hit = SidePreview.MapRoutePanel(ui, x, y, w, sh, px, out string note);
            box = hit.Panel;
            if (note != null) { toast = note; toastUntil = now + Math.Max(4, note.Length / 15.0); } // (time to read a long one)
            if (hit.Cancel) { shown = false; dismissed = true; }
            if (toast != null && now < toastUntil) PlanPanel.Note(canvas, box, sw, sh, px, toast);
        }
        catch (Exception e) { Plugin.LogThrottled("route plan on the full map failed: " + e); }
        finally
        {
            MapTheme.Current = own;
            if (pad && Over(cx, cy)) try { DrawPadCursor(cx, cy, Math.Max(14f, MyGuiManager.GetFullscreenRectangle().Height / 50f)); } catch { }
        }
    }

    /// <summary>The point (screen pixels, as <see cref="Cursor"/>) is on a panel or button of ours as last drawn, or a
    /// press that began on one is still held: the map shows nothing under it.</summary>
    public static bool Over(float x, float y) =>
        WorldGate.Active && !PlayGuard.Blocked && Plugin.Now - drawnAt < 0.5 && (box.W > 0 || infoBox.W > 0)
        && (grab || box.Contains(x, y) || infoBox.Contains(x, y));

    /// <summary>False: the map's own input is skipped this frame (the mouse is the panel's).</summary>
    private static bool BeforeInput(MyGuiScreenBase __instance)
    {
        try
        {
            if (box.W <= 0 && infoBox.W <= 0 || !WorldGate.Active || PlayGuard.Blocked) { grab = false; return true; }
            var input = MyInput.Static;
            if (input == null || input.IsNewKeyPressed(MyKeys.Escape)) return true; // Esc still closes the map
            if (PadCursor(__instance, out float cx, out float cy) && GamePad.Active)
            {
                // on the panel, what the map does at its cursor is left out: A and R3 (focus) as they go down, and
                // the triggers (destination, waypoint) while pulled. The rest goes on, so the stick still moves the cursor
                grab = false;
                return !((box.Contains(cx, cy) || infoBox.Contains(cx, cy))
                    && (GamePad.New(MyJoystickButtonsEnum.J01) || GamePad.New(MyJoystickButtonsEnum.J10) || GamePad.AnyTrigger));
            }
            Cursor(out float mx, out float my);
            bool over = box.Contains(mx, my) || infoBox.Contains(mx, my);
            if (input.IsNewLeftMousePressed() || input.IsNewRightMousePressed()) grab = over;
            if (grab)
            {
                if (!input.IsLeftMousePressed() && !input.IsRightMousePressed()) grab = false; // let go: this frame is still the panel's
                return false;
            }
            return !(over && input.DeltaMouseScrollWheelValue() != 0);
        }
        catch { return true; }
    }
}
