using System;
using System.Collections.Generic;
#if !LINUX
using System.Drawing;
#endif
using Sandbox.Game.World;

namespace SDX2_RoutePlanner;

/// <summary>
/// The planner on a second screen: the Route Plan (with its sliders and buttons, by mouse or touch) and the route in
/// flight, each in a window of its own (<see cref="ScreenWindow"/>), both off until switched on. They join the second
/// screen the Protogen plugins share (<see cref="SecondScreenHub"/>), each with its own button in its row and its own
/// box in its layout (the rules the plugins agreed on: DIRECTIONS.md beside the hub's master copy). Windows only: on
/// Linux (Pulsar defines LINUX) there is no WinForms, so nothing opens. Drawing and the planner's own route only: nothing is written to a block.
/// </summary>
internal static class SecondScreen
{
    public const string PlanName = "Route Plan", InfoName = "Flight Info";
    public static bool Mine(string name) => name == PlanName || name == InfoName;

#if LINUX
    public static readonly SecondScreenHub Hub = new SecondScreenHub(PlanName, 40, () => false, () => false, _ => { }, () => 30, (d, x, y, w, h) => { }, () => false);
    public static bool Fills { get => false; set { } }
    public static bool OneMonitor => false;
    public static bool Waits => false;
    public static void Load() { }
    public static void Unload() { }
    public static void Reset() { }
    public static void SetPlan(bool on) { Plugin.Settings.SecondPlan.On = on; }
    public static void SetInfo(bool on) { Plugin.Settings.SecondInfo.On = on; }
    public static void SetPlanMonitor(string device) { }
    public static void SetInfoMonitor(string device) { }
    public static void Relayout() { }
    public static void Update(double now) { }
#else
    private const double Fast = 1 / 30.0, Slow = 0.1;

    private static readonly View plan = new View(PlanName, 40, false, s => s.SecondPlan, DrawPlan);
    private static readonly View flight = new View(InfoName, 41, true, s => s.SecondInfo, DrawFlight);
    private static readonly View[] views = { plan, flight };

    private static GdiCanvas measurer;
    private static Func<string, float, float> measure;

    /// <summary>The shared second screen, for the settings tab.</summary>
    public static SecondScreenHub Hub => plan.Hub;

    public static void Load() { available = !OneMonitor; foreach (var v in views) v.Hub.Load(); }
    public static void Unload() { foreach (var v in views) { v.Close(); v.Hub.Unload(); } }

    /// <summary>The world is closing: the windows go, the settings stay (they open again with the next world).</summary>
    public static void Reset()
    {
        foreach (var v in views) { v.Close(); v.Forget(); try { v.Hub.EndEdit(); v.Hub.EndLead(); } catch { } }
        toast = null;
    }

    /// <summary>No monitor beside the game's: no window opens and nothing is led, and the layout editor would cover the game.</summary>
    public static bool OneMonitor => !SecondScreenHub.Available;
    /// <summary>Switched on, but there is no second monitor: they open by themselves once there is one.</summary>
    public static bool Waits => (Plugin.Settings.SecondPlan.On || Plugin.Settings.SecondInfo.On) && OneMonitor;
    private static bool available; // looked up by the polls (Wanted is asked often)

    /// <summary>"Fill its place", for both windows.</summary>
    public static bool Fills { get => plan.Fills && flight.Fills; set { plan.Fills = value; flight.Fills = value; } }

    public static void SetPlan(bool on) => plan.Set(on);
    public static void SetInfo(bool on) => flight.Set(on);
    /// <summary>A window's monitor (its Windows device name; "" = Auto, with the others).</summary>
    public static void SetPlanMonitor(string device) => plan.SetMonitor(device);
    public static void SetInfoMonitor(string device) => flight.SetMonitor(device);

    /// <summary>The layout or a setting changed: placed again at once.</summary>
    public static void Relayout() { foreach (var v in views) v.PlaceNow(); }

    /// <summary>Every frame from Plugin.Update in an SDX2 world, also while paused (the windows then say so).</summary>
    public static void Update(double now)
    {
        foreach (var v in views)
            try { v.Update(now); } catch (Exception e) { Plugin.LogThrottled("second screen failed: " + e); }
    }

    // ------------------------------------------------------------------ one window

    private sealed class View
    {
        public readonly SecondScreenHub Hub;
        private readonly string name;
        private readonly bool doubleClickFills;
        private readonly Func<MapSettings, MapSettings.SecondWindow> settings;
        private readonly Action<View, DrawList, Box, double> draw;
        public readonly PanelUi Ui = new PanelUi();
        public ScreenWindow Win;
        private bool hidden, failed, shared, overridden;
        private string device, seenAt;
        private Rectangle rect;
        private double nextPoll, lastFrame;

        public View(string name, int order, bool doubleClickFills, Func<MapSettings, MapSettings.SecondWindow> settings, Action<View, DrawList, Box, double> draw)
        {
            this.name = name; this.doubleClickFills = doubleClickFills; this.settings = settings; this.draw = draw;
            // (these are asked while the hub lists its members: they must not ask the hub anything)
            Hub = new SecondScreenHub(name, order, () => Wanted, () => IsOpen, Show, () => Plugin.Settings.SecondShare,
                (d, x, y, w, h) => { device = d; rect = new Rectangle(x, y, w, h); if (IsOpen && Win.Full) Win.PlaceAt(rect); },
                () => IsOpen && Win.Full, Get, SetKey);
        }

        public bool IsOpen => Win != null && !Win.Gone;
        private bool Wanted => available && Mine.On && WorldGate.Active && MySession.Static != null;

        public void PlaceNow() { nextPoll = 0; Hub.Replaced(); }
        public void Forget() { hidden = failed = false; device = null; }

        /// <summary>The setting: saved, so it comes back with the next world.</summary>
        public void Set(bool value)
        {
            Forget();
            Mine.On = value;
            Plugin.SaveSettings();
            if (!value) Close();
        }

        /// <summary>Its button in the shared row: the window goes or comes back, the setting stays on.</summary>
        private void Show(bool value) { hidden = !value; failed = false; if (!value) Close(); }

        /// <summary>CLOSE, or the window's own close button: hidden, its button in the row brings it back.</summary>
        public void Dismiss() => Show(false);

        private MapSettings.SecondWindow Mine => settings(Plugin.Settings);
        /// <summary>Its monitor: the one set, else the one it was last on, else the first there is; never the game's. Null: none.</summary>
        private SecondScreenHub.Mon Target => SecondScreenHub.Pick(Mine.Monitor, Mine.Last);
        private static Rectangle Rect(SecondScreenHub.Mon m) => new Rectangle(m.Bounds.X, m.Bounds.Y, m.Bounds.W, m.Bounds.H);

        /// <summary>Saved, and it goes there at once. Hidden, it stays hidden.</summary>
        public void SetMonitor(string to)
        {
            Mine.Monitor = to ?? ""; Mine.Last = ""; device = null; failed = false;
            Plugin.SaveSettings();
            if (IsOpen && !Win.Full && Target is SecondScreenHub.Mon m && m.Device != Win.Display) Win.SendTo(Rect(m));
            Relayout();
        }

        /// <summary>The saved setting: without a border in its place.</summary>
        public bool Fills
        {
            get => Mine.Fill;
            set
            {
                Mine.Fill = value; Plugin.SaveSettings();
                if (IsOpen && !overridden) Win.SetFull(value);
                PlaceNow();
            }
        }

        public void Close()
        {
            if (IsOpen) try { Remember(true); } catch { }
            Win?.CloseSoon();
            Win = null; overridden = false;
        }

        // the hub's settings keys, for the other plugins' second-screen tabs
        private object Get(string key)
        {
            var s = Plugin.Settings;
            switch (key)
            {
                case "On": return Mine.On;
                case "Share": return s.SecondShare;
                case "Fill": return Fills;
                case "Monitor": return Mine.Monitor;
                case "Device": return IsOpen && !string.IsNullOrEmpty(Win.Display) && Win.Display != SecondScreenHub.GameDevice ? Win.Display : Target?.Device ?? "";
                default: return null;
            }
        }

        private void SetKey(string key, object value)
        {
            var s = Plugin.Settings;
            switch (key)
            {
                case "On": if (value is bool o && o != Mine.On) Set(o); break;
                case "Share": s.SecondShare = MapSettings.ShareOk(Convert.ToInt32(value)); Plugin.SaveSettings(); Relayout(); break;
                case "Fill":
                    if (value is bool fill) Fills = fill;
                    break;
                case "Monitor": if (value is string d && d != Mine.Monitor) SetMonitor(d); break;
            }
        }

        private void Open()
        {
            var mon = Hub.Placed && !string.IsNullOrEmpty(device) ? SecondScreenHub.Pick(device, Mine.Monitor, Mine.Last) : Target;
            if (mon == null) return;
            overridden = shared;
            bool full = shared || Fills;
            seenAt = Mine.Place;
            Win = ScreenWindow.Start("Protogen Route Planner: " + name, Rect(mon), full, seenAt, doubleClickFills);
            if (Win == null) { failed = true; Plugin.Log("second screen: the " + name + " window didn't start"); return; }
            measurer ??= GdiCanvas.Measurer();
            measure ??= measurer.TextWidth;
            lastFrame = nextPoll = 0;
            Hub.Replaced(); // its place is passed on again
        }

        public void Update(double now)
        {
            Hub.Tick();
            if (now >= nextPoll) { nextPoll = now + 0.5; Poll(); }
            if (!Wanted) { if (Win != null) Close(); if (!Mine.On) Forget(); return; }
            if (Win != null && Win.Gone) { Win = null; Dismiss(); return; }
            if (Win == null)
            {
                if (!hidden && !failed) Open();
                return;
            }
            // a touch or click here is input too: back from AFK, and it is read once the guard has seen it
            if (PlayGuard.ViewOnly && Win.Feed.Waiting) { PlayGuard.NoteInput(now); return; }
            if (now - lastFrame < (Win.Feed.Busy ? Fast : Slow) && now >= lastFrame) return;
            var list = Win.TakeFree();
            if (list == null) return; // the window is still drawing the last one
            lastFrame = now;
            int w = Win.ClientW, h = Win.ClientH;
            list.Clear(w, h); list.Measure = measure;
            try
            {
                list.Rect(0, 0, w, h, MapColor.Rgb(0x05080C));
                string message = PlayGuard.Blocked && !PlayGuard.ViewOnly ? SidePreview.Paused
                    : SidePreview.OutOfCockpit ? "Sit in a cockpit, seat or remote control to see the route." : null;
                if (message != null) { Win.Feed.Drop(); Message(list, w, h, message); }
                else
                {
                    var f = Win.Feed;
                    f.Step();
                    Ui.Input(list, f.X, f.Y, f.Down, f.Pressed, f.Released);
                    const float m = 12; // clear of the shared frame round the window
                    draw(this, list, new Box(m, m, Math.Max(1, w - 2 * m), Math.Max(1, h - 2 * m)), now);
                }
            }
            catch (Exception e) { Plugin.LogThrottled("second screen draw failed: " + e); }
            Win?.Publish(list); // (null: its CLOSE was clicked)
        }

        /// <summary>Twice a second: the shared screen led when it's this window's turn, and this window kept in its place.</summary>
        private void Poll()
        {
            available = !OneMonitor;
            shared = Wanted && Hub.Shared;
            // led even with nobody else there: a hidden window then still has its button
            if (Wanted && Hub.Leads())
            {
                // (the hub lays out every monitor in use, and never the game's)
                var b = Target?.Bounds ?? default;
                Hub.Lead(Target?.Device, b.X, b.Y, b.W, b.H, "right", false);
            }
            else Hub.EndLead();
            if (!IsOpen || !Wanted) return; // (one that isn't wanted any more, the monitor unplugged too, is closed next)
            // shared: it fills its place. That isn't saved, and its own mode comes back after
            if (shared) { overridden = true; if (!Win.Full) Win.SetFull(true); }
            else if (overridden) { overridden = false; Win.SetFull(Fills); return; }
            if (Win.Full)
            {
                // again each time: the first place can come before the window is ready
                if (Hub.Placed && device != null) Win.PlaceAt(rect);
                else if (!shared && Target is SecondScreenHub.Mon m) Win.PlaceAt(Rect(m));
            }
            // dragged onto the monitor the game is on: back again, once let go
            else if (Win.Display == SecondScreenHub.GameDevice)
            {
                if (!Win.Dragged && Target is SecondScreenHub.Mon m) Win.SendTo(Rect(m));
                return;
            }
            Remember(false);
        }

        /// <summary>Its monitor, and filling it or where it stands as a normal window, kept for the next time.</summary>
        private void Remember(bool closing)
        {
            if (OneMonitor || Win.Display == SecondScreenHub.GameDevice) return; // off an unplugged monitor, or on its way back: not where you left it
            bool changed = false, toggled = Win.TakeToggled(); // (only a double-click changes Fill: SetFull takes a moment to show)
            if (!overridden)
            {
                string d = Win.Display;
                if (toggled && Win.Full != Mine.Fill) { Mine.Fill = Win.Full; changed = true; }
                // (a window filling its place stands where it was put: only a normal one is yours to move)
                if (!Win.Full && !string.IsNullOrEmpty(d) && d != Mine.Last) { Mine.Last = d; changed = true; }
            }
            string at = Win.Windowed;
            bool still = closing || at == seenAt; // not while it is being dragged
            seenAt = at;
            if (still && at.Length > 0 && at != Mine.Place) { Mine.Place = at; changed = true; }
            if (changed) Plugin.SaveSettings();
        }
    }

    // ------------------------------------------------------------------ what they show

    private static string toast;
    private static double toastUntil;

    private static void DrawPlan(View v, DrawList c, Box b, double now)
    {
        var path = SidePreview.Path;
        if (path == null)
        {
            // no plan here: the list in the autopilot block while that is flown, else how to pick a destination
            if (SidePreview.Info is FlightInfo f) { DrawInfo(c, b, f, SidePreview.FlownNote); return; }
            float ep = Math.Min(b.W / 30, b.H / 14);
            PlanPanel.EmptyPlan(v.Ui, b.X, b.Y, Math.Min(b.W, ep * 44), c.Height, ep, null);
            return;
        }
        float px = PlanPanel.FitPx(b.W, b.H, path, SidePreview.Snap, true), w = Math.Min(b.W, px * 44);
        var hit = SidePreview.MapRoutePanel(v.Ui, b.X + (b.W - w) / 2, b.Y, w, c.Height, px, out string note);
        if (hit.View) note = "The plan's text is open in the game.";
        if (note != null) { toast = note; toastUntil = now + Math.Max(4, note.Length / 15.0); }
        if (toast != null && now < toastUntil) Toast(c, b, px, toast);
        if (hit.Cancel) v.Dismiss();
    }

    private static void DrawFlight(View v, DrawList c, Box b, double now)
    {
        if (SidePreview.Info is FlightInfo f) DrawInfo(c, b, f, null);
        else Message(c, c.Width, c.Height, "No route: pick a destination, or fly a list with the autopilot.");
    }

    private static void DrawInfo(DrawList c, Box b, FlightInfo f, string note)
    {
        float px = Math.Min(b.W / FlightInfo.WidthPx, b.H / f.Height(1, false, note)), w = Math.Min(b.W, px * 40);
        f.Draw(c, null, b.X + (b.W - w) / 2, b.Y, w, px, note: note);
    }

    /// <summary>What a button said, across the top of the window (the buttons are at the bottom).</summary>
    private static void Toast(DrawList c, Box b, float px, string text)
    {
        var th = MapTheme.Current;
        float size = px * 0.95f, room = b.W - px * 2;
        size = Math.Max(size * 0.6f, Math.Min(size, size * room / Math.Max(1, c.TextWidth(text, size))));
        c.Rect(b.X, b.Y, b.W, px * 2.2f, th.ApPanel);
        c.Rect(b.X, b.Y, b.W, Math.Max(2f, px / 8f), PlanPanel.Go);
        c.PushClip(b.X, b.Y, b.W, px * 2.2f);
        c.Text(text, b.X + b.W / 2, b.Y + px * 0.6f, size, th.ApText, TextAnchor.Center);
        c.PopClip();
    }

    private static void Message(DrawList c, int w, int h, string text)
    {
        float t = Math.Max(14f, Math.Min(h / 24f, 26f));
        t = Math.Min(t, t * (w - 30) / Math.Max(1f, c.TextWidth(text, t)));
        c.Text(text, w / 2f, h / 2f - t / 2, t, MapColor.Rgb(0xB8C6D0), TextAnchor.Center);
    }
#endif
}
