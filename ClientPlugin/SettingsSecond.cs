using System;
using System.Collections.Generic;
using System.Text;
using Sandbox.Graphics;
using Sandbox.Graphics.GUI;
using VRage.Game;
using VRage.Input;
using VRage.Utils;
using VRageMath;

namespace SDX2_RoutePlanner;

/// <summary>
/// The 2nd Screen tab: the planner's own windows, and the second screen they share with the other Protogen plugins
/// (<see cref="SecondScreenHub"/>), laid out as in those plugins' tabs. The planner's boxes have the theme's colour, the
/// others are blue. Drag a box to move it, an edge or corner to size it, the wheel to scale it, right-click for its
/// automatic place.
/// </summary>
internal sealed partial class SettingsScreen
{
    /// <summary>Where the second screen's picture goes (screen-local normalized: left, top, width, height); null off the tab.</summary>
    private Vector4? secondPreview;
    private readonly SecondScreenHub.Editor secondEditor = new SecondScreenHub.Editor();
    private RectangleF secondArea; // the area below the row of buttons in the picture, in screen pixels
    private string secondHover;
    private static int pluginsPage; // of PLUGINS ON IT
    /// <summary>From the window's bottom edge up to the middle of the last row above its buttons.</summary>
    private const float ListClear = 0.125f;

    private void SecondPage(MapSettings s, float top, float leftL, float leftC, float rightL, float rightC)
    {
        Column(leftL, leftC, top);
        Section("SECOND SCREEN");
        Check("Route Plan on a second screen", "The Route Plan in its own window on another monitor, with its sliders and buttons by mouse or touch. It never takes focus from the game. Opens with each world.",
            s.SecondPlan.On, v => { SecondScreen.SetPlan(v); RecreateControls(false); });
        MonitorCombo("Route Plan", s.SecondPlan.Monitor, SecondScreen.SetPlanMonitor);
        Check("Flight info on a second screen", "The route being flown in figures, in its own window. Double-click it to fill its monitor or make it a normal window (on its own; the shared screen places it).",
            s.SecondInfo.On, v => { SecondScreen.SetInfo(v); RecreateControls(false); });
        MonitorCombo("Flight Info", s.SecondInfo.Monitor, SecondScreen.SetInfoMonitor);
        if (SecondScreen.Waits) { Label("Needs a second monitor", "There is no monitor beside the game's, so no window opens. They open by themselves once there is one."); y += RowH; }
        Check("Fill its place", "Both windows without a border, filling their place on the monitor. Off: normal windows you move and size. On a shared second screen every window fills its place.",
            SecondScreen.Fills, v => SecondScreen.Fills = v);
        Slider("Share", s.SecondShare, 10, 70, v => { s.SecondShare = (int)Math.Round(v); SecondScreen.Relayout(); }, v => (int)Math.Round(v) + " %",
            "How much of the shared second screen the planner asks for beside the 3D Star Map, until you place the windows yourself.");

        var hub = SecondScreen.Hub;
        Section("SHARED SECOND SCREEN");
        ButtonPair(("Edit on 2nd screen", "Puts the layout editor over every monitor in use, never the game's: drag each window to move it, an edge or corner to size it; Next screen moves the picked one to another monitor. Done (top right) ends it. The Edit layout button in the second screen's row of buttons does the same.", () =>
            {
                if (SecondScreen.OneMonitor) note = "The editor needs a second monitor: it would cover the game.";
                else if (!hub.StartEdit()) note = SecondScreenHub.EditingAny ? "The layout is already being edited on the second screen." : "No second screen is on to edit.";
                else note = "Editing the layout on the second screen: Done (top right) ends it.";
            }),
            ("Reset layout", "Every window back to its automatic place: the map takes the rest of the monitor, the others share a column beside it.", () =>
            {
                SecondScreenHub.ResetLayout();
                SecondScreen.Relayout();
                note = "Every window is back in its automatic place.";
            }));
        EndColumn();

        // the left column's panel reaches past rightL here (its buttons span the whole row): start this one clear of it
        Column(rightL + 0.025f, rightC, top);
        Section("LAYOUT");
        ScreenTabs(hub);
        float pw = W / 2 - 0.085f, ph = pw * 0.6f;
        secondPreview = new Vector4(labelX, y - RowH * 0.3f, pw, ph);
        y += ph + RowH * 0.1f;
        Label("Drag a window to move it; edge or corner: size; wheel: scale.", null);
        y += RowH * 0.55f;
        Label("Right-click: its automatic place again.", null);
        y += RowH * 0.7f;
        Section("PLUGINS ON IT");
        var all = hub.All();
        if (all.Count == 0) { Label("No Protogen plugin with a second screen is loaded.", null); y += RowH; }
        // down to the buttons along the bottom of the window, and no further
        int rows = (int)Math.Floor((H / 2 - ListClear - y) / RowH) + 1;
        var (first, count, at, pages) = ListPages.Of(all.Count, rows, pluginsPage);
        pluginsPage = at;
        foreach (var m in all.GetRange(first, count))
        {
            var mm = m;
            bool on = mm.Read("On", mm.Wanted);
            string state = !on ? "off" : !mm.Wanted ? "on" : mm.Shown ? "shown" : "hidden";
            Label(Short(mm.Name, 18) + ": " + state, mm.Name + "'s second-screen window.");
            ButtonPair(
                (mm.Wanted ? (mm.Shown ? "Hide" : "Show") : null, "Shows or hides its window for now (not saved: the next world opens it again).", () => { try { mm.SetShown(!mm.Shown); } catch { } }),
                (on ? "Turn off" : "Turn on", "Switches " + mm.Name + "'s second screen on or off (saved in its own settings).",
                    () => { if (!mm.Write("On", !on)) note = "Switch " + mm.Name + " in its own settings (update it for this)."; }), controlX);
        }
        if (pages > 1)
        {
            Label("Page " + (at + 1) + " of " + pages, all.Count + " second-screen windows.");
            ButtonPair((at > 0 ? "Previous" : null, "The windows before these.", () => pluginsPage = at - 1), (at < pages - 1 ? "Next" : null, "More windows.", () => pluginsPage = at + 1), controlX);
        }
        EndColumn();
    }

    /// <summary>One window's Monitor setting. The game's monitor isn't in the list; a saved one that can't be used now counts as Auto and is kept.</summary>
    private void MonitorCombo(string window, string saved, Action<string> set)
    {
        var l = SecondScreenHub.Choices();
        int at = l.FindIndex(k => k.Key == saved);
        if (at < 0) { at = l.Count; l.Add(new KeyValuePair<string, string>(saved, "Auto (the one picked isn't free)")); }
        Combo("Monitor", "Which monitor " + window + " opens on. Auto: with the other plugins' windows. The monitor the game is on is never used, so it isn't listed.",
            l.ConvertAll(k => k.Value), at, i => { set(l[i].Key); RecreateControls(false); });
    }

    private string secondScreen, secondTabs; // the monitor in the picture, and those the tabs were made for

    private static string TabsOf(List<SecondScreenHub.ScreenPreview> l) => string.Join("|", l.ConvertAll(p => p.Mon.Device));

    /// <summary>With several monitors in use: a button for each, above the picture.</summary>
    private void ScreenTabs(SecondScreenHub hub)
    {
        var l = hub.Previews();
        secondTabs = TabsOf(l);
        if (l.Count < 2) return;
        if (!l.Exists(p => p.Mon.Device == secondScreen)) secondScreen = l[0].Mon.Device;
        float bw = Math.Min(0.11f, (W / 2 - 0.085f) / l.Count);
        for (int i = 0; i < l.Count; i++)
        {
            string d = l[i].Mon.Device;
            Controls.Add(new MyGuiControlButton(new Vector2(labelX + bw * i + bw / 2, y), text: new StringBuilder(l[i].Title), toolTip: "Show this monitor's windows in the picture.",
                originAlign: MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_CENTER, onButtonClick: _ => { secondScreen = d; RecreateControls(false); })
                { VisualStyle = MyGuiControlButtonStyleEnum.Rectangular, Size = new Vector2(bw - 0.006f, 0.036f), Checked = d == secondScreen });
        }
        y += RowH * 1.1f;
    }

    private static string Short(string s, int n) => s == null || s.Length <= n ? s : s.Substring(0, Math.Max(1, n - 1)) + "..";

    /// <summary>Two half-width buttons from x (default: the label's place) on this row; a null text leaves its place empty.</summary>
    private void ButtonPair((string Text, string Tip, Action Click) a, (string Text, string Tip, Action Click) b, float? from = null)
    {
        float x0 = from ?? labelX + 0.01f, x1 = controlX + SliderW + 0.06f;
        float bw = (x1 - x0) / 2;
        int i = 0;
        foreach (var (t, tip, click) in new[] { a, b })
        {
            if (t != null)
            {
                var c = click;
                Controls.Add(new MyGuiControlButton(new Vector2(x0 + bw * i + bw / 2, y), text: new StringBuilder(t), toolTip: tip,
                    originAlign: MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_CENTER,
                    onButtonClick: _ => { try { c(); } catch (Exception e) { Plugin.LogThrottled("second screen setting failed: " + e.Message); } RecreateControls(false); })
                    { VisualStyle = MyGuiControlButtonStyleEnum.Rectangular, Size = new Vector2(bw - 0.006f, 0.036f) });
            }
            i++;
        }
        y += RowH;
    }

    /// <summary>The monitor in the picture: the row of buttons, the windows as boxes, their handles; and the mouse on them.</summary>
    private void DrawSecond(Vector4 pv)
    {
        var tl = MyGuiManager.GetScreenCoordinateFromNormalizedCoordinate(GetPosition() + new Vector2(pv.X, pv.Y));
        var br = MyGuiManager.GetScreenCoordinateFromNormalizedCoordinate(GetPosition() + new Vector2(pv.X + pv.Z, pv.Y + pv.W));
        float bw = br.X - tl.X, bh = br.Y - tl.Y;
        var c = previewCanvas;
        var th = MapTheme.Current;
        float px = Math.Max(9f, bh / 18f);
        var hub = SecondScreen.Hub;
        var screens = hub.Previews();
        if (TabsOf(screens) != secondTabs && !secondEditor.Busy) { RecreateControls(false); return; } // a monitor came into use, or went
        if (screens.Count == 0)
        {
            secondArea = default;
            secondEditor.Set(new List<SecondScreenHub.Editor.Item>());
            c.Rect(tl.X, tl.Y, bw, bh, MapColor.Rgb(0x05080C, 235));
            c.Text("No second screen is on.", tl.X + bw / 2, tl.Y + bh / 2 - px / 2, px, th.Dim, TextAnchor.Center);
            return;
        }
        var shown = screens.Find(p => p.Mon.Device == secondScreen) ?? screens[0];
        float aspect = shown.Aspect;
        var bar = shown.Bar; var area = shown.Area; var boxes = shown.Boxes;
        float dw = Math.Min(bw, bh * aspect), dh = dw / aspect;
        float ox = (float)Math.Round(tl.X + (bw - dw) / 2), oy = (float)Math.Round(tl.Y + (bh - dh) / 2);
        var screen = new Box(ox, oy, dw, dh);
        c.Rect(ox, oy, dw, dh, MapColor.Rgb(0x05080C, 235));
        LayoutFrame(screen, th.Dim, 1f);
        if (bar != null)
        {
            c.Rect(ox + bar.X * dw, oy + bar.Y * dh, bar.W * dw, bar.H * dh, MapColor.Rgb(0x1E2832, 230));
            c.Text("plugin buttons  ·  Edit layout", ox + bar.X * dw + 4, oy + bar.Y * dh + 1, Math.Max(8f, Math.Min(px * 0.8f, bar.H * dh * 0.8f)), MapColor.Rgb(0x96B4C8));
        }
        secondArea = new RectangleF(ox + area.X * dw, oy + area.Y * dh, area.W * dw, area.H * dh);
        SecondInput();
        secondEditor.Set(SecondScreenHub.EditorItems(area, boxes));
        var a = secondArea;
        var blue = MapColor.Rgb(0x6EB4FF);
        foreach (var it in secondEditor.Items)
        {
            var b = new Box((float)Math.Round(a.X + it.Box.X * a.Width), (float)Math.Round(a.Y + it.Box.Y * a.Height),
                (float)Math.Round(it.Box.W * a.Width), (float)Math.Round(it.Box.H * a.Height));
            bool mine = SecondScreen.Mine(it.Name), hot = it.Name == secondHover || (secondEditor.Busy && it.Name == secondEditor.Picked);
            var col = mine ? th.Accent : blue;
            c.Rect(b.X, b.Y, b.W, b.H, col.WithAlpha(mine ? 0.22f : 0.15f));
            LayoutFrame(b, col.WithAlpha(hot ? 1f : 0.85f), hot ? 2f : 1f);
            float tp = Math.Max(8f, Math.Min(px, b.H * 0.14f));
            c.Text(Short(it.Name, Math.Max(4, (int)(b.W / (tp * 0.55f)))), b.X + b.W / 2, b.Y + b.H / 2 - tp, tp, col, TextAnchor.Center);
            c.Text(it.Custom ? (int)Math.Round(it.Box.W * 100) + "% x " + (int)Math.Round(it.Box.H * 100) + "%" : "automatic",
                b.X + b.W / 2, b.Y + b.H / 2 + tp * 0.2f, tp * 0.8f, th.Dim, TextAnchor.Center);
            float hs = Math.Max(4f, px * 0.5f);
            c.Rect(b.Right - hs, b.Bottom - hs, hs, hs, col);
        }
    }

    /// <summary>The mouse on the picture: drag to move, an edge or corner to size, the wheel to scale, right-click for automatic.</summary>
    private void SecondInput()
    {
        var input = MyInput.Static;
        if (input == null || secondArea.Width <= 0 || secondArea.Height <= 0) { secondHover = null; return; }
        var m = MyGuiManager.GetScreenCoordinateFromNormalizedCoordinate(MyGuiManager.MouseCursorPosition);
        float fx = (m.X - secondArea.X) / secondArea.Width, fy = (m.Y - secondArea.Y) / secondArea.Height;
        float hx = 6f / secondArea.Width, hy = 6f / secondArea.Height;
        if (secondEditor.Busy)
        {
            if (input.IsLeftMousePressed()) { secondEditor.Move(fx, fy); return; }
            secondEditor.Up();
            SecondScreen.Relayout();
            return;
        }
        secondHover = secondEditor.EdgesAt(fx, fy, hx, hy, out var item) != 0 ? item?.Name : null;
        if (secondHover == null) return;
        if (input.IsNewLeftMousePressed()) { secondEditor.Down(fx, fy, hx, hy); return; }
        if (input.IsNewRightMousePressed())
        {
            SecondScreenHub.ClearPart(secondHover);
            SecondScreen.Relayout();
            note = secondHover + " is back in its automatic place.";
            RecreateControls(false);
            return;
        }
        int wheel = input.DeltaMouseScrollWheelValue();
        if (wheel != 0)
        {
            secondEditor.Picked = secondHover;
            if (secondEditor.Scale(wheel > 0 ? 1.1f : 1 / 1.1f)) SecondScreen.Relayout();
        }
    }
}
