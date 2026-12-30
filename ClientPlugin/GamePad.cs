using System;
using System.Collections.Generic;
using Sandbox;
using VRage.Input;

namespace SDX2_RoutePlanner;

/// <summary>
/// The controller for the plugin's own buttons, read through the game's GUI bindings like its menus: D-pad (MOVE_*),
/// A (ACCEPT), B (CANCEL). The left stick moves focus too, where the stick isn't flying the ship. Moves are read once
/// per game update (<see cref="Poll"/>) and kept until a draw takes them, so a draw rate above the update rate doesn't
/// move twice.
/// </summary>
internal static class GamePad
{
    private const float StickOn = 0.6f, StickOff = 0.35f;
    private const double RepeatFirst = 0.45, RepeatNext = 0.16;
    private static PanelUi.PadDir pending, stickDir;
    private static double stickNext;

    /// <summary>A controller is connected and was used last (the game shows controller icons).</summary>
    public static bool Active
    {
        get
        {
            var i = MyInput.Static;
            return i != null && i.IsJoystickLastUsed && i.IsJoystickConnected();
        }
    }

    private static bool Gui(VRage.Utils.MyStringId control, MyControlStateType state) =>
        MyControllerHelper.IsControl(MyControllerHelper.CX_GUI, control, state);

    /// <summary>A held (the game's ACCEPT).</summary>
    public static bool ADown => Active && Gui(MyControlsGUI.ACCEPT, MyControlStateType.PRESSED);
    /// <summary>B went down / came up this update (the game's CANCEL).</summary>
    public static bool BPressed => Active && Gui(MyControlsGUI.CANCEL, MyControlStateType.NEW_PRESSED);
    public static bool BReleased => Active && Gui(MyControlsGUI.CANCEL, MyControlStateType.NEW_RELEASED);
    public static bool BDown => Active && Gui(MyControlsGUI.CANCEL, MyControlStateType.PRESSED);

    private static readonly Dictionary<string, MyJoystickButtonsEnum> byName = new Dictionary<string, MyJoystickButtonsEnum>();
    private static MyJoystickButtonsEnum[] allButtons;

    /// <summary>Every button the game reads (not None).</summary>
    public static MyJoystickButtonsEnum[] AllButtons => allButtons ??= Array.FindAll((MyJoystickButtonsEnum[])Enum.GetValues(typeof(MyJoystickButtonsEnum)), b => b != MyJoystickButtonsEnum.None);

    /// <summary>The game's button for a <see cref="PadCombo"/> name; None if it has no such button.</summary>
    public static MyJoystickButtonsEnum Button(string name)
    {
        if (name == null) return MyJoystickButtonsEnum.None;
        if (!byName.TryGetValue(name, out var b)) byName[name] = b = Enum.TryParse(name, out MyJoystickButtonsEnum e) ? e : MyJoystickButtonsEnum.None;
        return b;
    }

    /// <summary>
    /// The binding's last button went down this update with its other buttons held and no other button held, read from
    /// the buttons themselves, whatever the game has bound to them (LB+View doesn't fire on LB+RB+View).
    /// </summary>
    public static bool Pressed(PadCombo c)
    {
        try
        {
            var i = MyInput.Static;
            if (c == null || c.IsNone || i == null || !i.IsJoystickConnected()) return false;
            var last = Button(c.Last);
            if (last == MyJoystickButtonsEnum.None || !i.IsJoystickButtonNewPressed(last)) return false;
            foreach (var b in AllButtons)
                if (i.IsJoystickButtonPressed(b) != (Array.IndexOf(c.Buttons, b.ToString()) >= 0)) return false;
            return true;
        }
        catch (Exception e) { Plugin.LogThrottled("controller read failed: " + e.Message); return false; }
    }

    private static MyJoystickButtonsEnum held;

    /// <summary>
    /// From the game screen's input, each update: one of the plugin's controller bindings went down and its last button
    /// hasn't been let go yet, plus the update it comes up in. The game screen skips its input meanwhile, so the game's own
    /// action on that button (View: the control panel) doesn't happen as well, whether it acts on the press or the release.
    /// </summary>
    public static bool ChordHeld(IEnumerable<PadCombo> binds)
    {
        try
        {
            var i = MyInput.Static;
            if (i == null || !i.IsJoystickConnected()) { held = MyJoystickButtonsEnum.None; return false; }
            foreach (var c in binds) if (Pressed(c)) held = Button(c.Last);
            bool was = held != MyJoystickButtonsEnum.None;
            if (was && !i.IsJoystickButtonPressed(held)) held = MyJoystickButtonsEnum.None;
            return was;
        }
        catch { held = MyJoystickButtonsEnum.None; return false; }
    }

    /// <summary>The buttons held now.</summary>
    public static List<string> Held()
    {
        var l = new List<string>();
        try
        {
            var i = MyInput.Static;
            if (i == null || !i.IsJoystickConnected()) return l;
            foreach (var b in AllButtons) if (i.IsJoystickButtonPressed(b)) l.Add(b.ToString());
        }
        catch { }
        return l;
    }

    /// <summary>The buttons that went down this update.</summary>
    public static List<string> NewPressed()
    {
        var l = new List<string>();
        try
        {
            var i = MyInput.Static;
            if (i == null || !i.IsJoystickConnected()) return l;
            foreach (var b in AllButtons) if (i.IsJoystickButtonNewPressed(b)) l.Add(b.ToString());
        }
        catch { }
        return l;
    }

    /// <summary>B (the game's J02) went down this update, read from the button itself: closes what Esc closes.</summary>
    public static bool BackPressed
    {
        get
        {
            try { var i = MyInput.Static; return i != null && i.IsJoystickConnected() && i.IsJoystickButtonNewPressed(MyJoystickButtonsEnum.J02); }
            catch { return false; }
        }
    }

    /// <summary>A new D-pad push this update (with the game's key repeat while held).</summary>
    public static PanelUi.PadDir Dpad()
    {
        if (!Active) return PanelUi.PadDir.None;
        const MyControlStateType r = MyControlStateType.NEW_PRESSED_REPEATING;
        return Gui(MyControlsGUI.MOVE_UP, r) ? PanelUi.PadDir.Up
            : Gui(MyControlsGUI.MOVE_DOWN, r) ? PanelUi.PadDir.Down
            : Gui(MyControlsGUI.MOVE_LEFT, r) ? PanelUi.PadDir.Left
            : Gui(MyControlsGUI.MOVE_RIGHT, r) ? PanelUi.PadDir.Right
            : PanelUi.PadDir.None;
    }

    /// <summary>Once per game update: the D-pad, and the left stick (pushed past 60%, repeating while held).</summary>
    public static void Poll(double now)
    {
        try
        {
            if (!Active) { pending = stickDir = PanelUi.PadDir.None; return; }
            var d = Dpad();
            if (d != PanelUi.PadDir.None) { pending = d; return; }
            var s = Stick();
            if (s == PanelUi.PadDir.None) { stickDir = s; return; }
            if (s != stickDir) { stickDir = s; stickNext = now + RepeatFirst; pending = s; }
            else if (now >= stickNext) { stickNext = now + RepeatNext; pending = s; }
        }
        catch (Exception e) { Plugin.LogThrottled("controller read failed: " + e.Message); }
    }

    private const float ViewDead = 0.2f;

    /// <summary>RB (J06) and LB (J05) both held, read from the buttons themselves.</summary>
    public static bool BothBumpers
    {
        get
        {
            try
            {
                var i = MyInput.Static;
                return i != null && i.IsJoystickConnected() && i.IsJoystickButtonPressed(MyJoystickButtonsEnum.J05) && i.IsJoystickButtonPressed(MyJoystickButtonsEnum.J06);
            }
            catch { return false; }
        }
    }

    private static float Axis(IMyInput i, MyJoystickAxesEnum a) => i.GetJoystickAxisStateForGameplay(a);

    /// <summary>LT or RT is pulled.</summary>
    public static bool AnyTrigger
    {
        get
        {
            try
            {
                var i = MyInput.Static;
                if (i == null || !i.IsJoystickConnected()) return false;
                // XInput's own axes, or the shared Z axis of an older pad
                return Math.Max(Math.Max(Axis(i, MyJoystickAxesEnum.ZLeft), Axis(i, MyJoystickAxesEnum.ZRight)),
                    Math.Max(Axis(i, MyJoystickAxesEnum.Zneg), Axis(i, MyJoystickAxesEnum.Zpos))) > 0.4f;
            }
            catch { return false; }
        }
    }

    /// <summary>A controller button went down this update, read from the button itself.</summary>
    public static bool New(MyJoystickButtonsEnum b)
    {
        try { var i = MyInput.Static; return i != null && i.IsJoystickConnected() && i.IsJoystickButtonNewPressed(b); }
        catch { return false; }
    }

    private static float Dead(float v)
    {
        float a = Math.Abs(v);
        if (a < ViewDead) return 0;
        return Math.Sign(v) * Math.Min(1f, (a - ViewDead) / (1f - ViewDead));
    }

    private static PanelUi.PadDir Stick()
    {
        var i = MyInput.Static;
        float up = i.GetJoystickAxisStateForGameplay(MyJoystickAxesEnum.Yneg), down = i.GetJoystickAxisStateForGameplay(MyJoystickAxesEnum.Ypos);
        float left = i.GetJoystickAxisStateForGameplay(MyJoystickAxesEnum.Xneg), right = i.GetJoystickAxisStateForGameplay(MyJoystickAxesEnum.Xpos);
        float y = down - up, x = right - left;
        float on = stickDir == PanelUi.PadDir.None ? StickOn : StickOff; // held: let go a little before it counts as released
        if (Math.Abs(y) >= Math.Abs(x)) return Math.Abs(y) < on ? PanelUi.PadDir.None : y < 0 ? PanelUi.PadDir.Up : PanelUi.PadDir.Down;
        return Math.Abs(x) < on ? PanelUi.PadDir.None : x < 0 ? PanelUi.PadDir.Left : PanelUi.PadDir.Right;
    }

    /// <summary>The move since the last draw (taken once).</summary>
    public static PanelUi.PadDir Take()
    {
        var d = pending;
        pending = PanelUi.PadDir.None;
        return d;
    }
}
