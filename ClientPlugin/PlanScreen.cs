using System;
using System.Text;
using Sandbox;
using Sandbox.Graphics.GUI;
using VRage.Utils;
using VRageMath;

namespace SDX2_RoutePlanner;

/// <summary>
/// The route plan as text, in a window (EDIT TEXT on the Route Plan panel): the flight list, which can be edited
/// there. APPLY makes the edited list the planner's route (<see cref="SidePreview.ApplyText"/>), which a map plugin
/// then draws. The two copy buttons put what is shown on the clipboard, as the flight list for the Route Autopilot
/// script or as NAVOS Journey steps. Only the planner's own route changes: the plugin writes nothing to any block.
/// </summary>
internal sealed class PlanScreen : MyGuiScreenBase
{
    private const float W = 0.96f, H = 0.86f;
    private static PlanScreen open;
    /// <summary>The text as the planner wrote it (what an edit is compared with), and as it is in the box.</summary>
    private string planned, shown;
    private MyGuiControlMultilineEditableText box;
    private string note;

    public static void Open()
    {
        if (open != null) return;
        if (PlayGuard.Blocked) { SidePreview.Notify(SidePreview.Paused, false); return; }
        if (SidePreview.Path == null) { SidePreview.Notify("No route to show: pick a destination first.", false); return; }
        try
        {
            open = new PlanScreen();
            open.Closed += (s, unloading) => open = null;
            MyGuiSandbox.AddScreen(open);
        }
        catch (Exception e) { open = null; Plugin.Log("can't open the route plan text: " + e.Message); }
    }

    private PlanScreen() : base(new Vector2(0.5f, 0.5f), MyGuiConstants.SCREEN_BACKGROUND_COLOR, new Vector2(W, H), false, null,
        Math.Max(0.82f, MySandboxGame.Config.UIBkOpacity), Math.Max(0.82f, MySandboxGame.Config.UIOpacity))
    {
        EnabledBackgroundFade = true;
        CloseButtonEnabled = true;
        planned = shown = SidePreview.PlanText();
        RecreateControls(true);
    }

    public override string GetFriendlyName() => "SDX2RoutePlannerPlanText";

    /// <summary>The box's text now (kept when the controls are made again).</summary>
    private string Current()
    {
        try { if (box != null) shown = box.Text.ToString().Replace("\r", ""); } catch { }
        return shown;
    }

    public override void RecreateControls(bool constructor)
    {
        base.RecreateControls(constructor);
        var caption = AddCaption("Route plan as text");
        float top = caption.Position.Y + caption.Size.Y / 2 + 0.02f;

        const string how = "Edit the list, then Apply. Add, delete or move GPS lines; change top, burn, brake. stop = come to rest; through = pass; cap, wait, face are kept as written.";
        Controls.Add(new MyGuiControlLabel(new Vector2(-W / 2 + 0.03f, top), text: how, textScale: 0.7f,
            originAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_TOP) { ColorMask = new Vector4(0.8f, 0.8f, 0.8f, 1) });
        top += 0.035f;

        float bottom = H / 2 - 0.025f;
        float h = bottom - 0.085f - top;
        box = new MyGuiControlMultilineEditableText(new Vector2(-W / 2 + 0.03f, top), new Vector2(W - 0.06f, h), null, "Blue", 0.7f,
            MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_TOP, new StringBuilder(shown ?? ""), true, true,
            MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_TOP);
        box.OriginAlign = MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_TOP;
        box.TextWrap = false;
        Controls.Add(box);
        FocusedControl = box;

        float bx = -0.37f, step = 0.185f;
        Controls.Add(new MyGuiControlButton(new Vector2(bx, bottom), text: new StringBuilder("Apply to route"),
            toolTip: "Makes the list as edited the planner's route. A map plugin then draws it. Nothing is written to any block.",
            originAlign: MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_BOTTOM, onButtonClick: b => Apply()));
        Controls.Add(new MyGuiControlButton(new Vector2(bx + step, bottom), text: new StringBuilder("Copy for Autopilot"),
            toolTip: "Puts the text shown on the clipboard as it is: the flight list the Route Autopilot script reads.",
            originAlign: MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_BOTTOM, onButtonClick: b => Copy(RoutePrint.Format.FlightList)));
        Controls.Add(new MyGuiControlButton(new Vector2(bx + step * 2, bottom), text: new StringBuilder("Copy for NAVOS"),
            toolTip: "Puts the text shown on the clipboard as NAVOS Journey steps: paste them between a Journey's Start and End lines.",
            originAlign: MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_BOTTOM, onButtonClick: b => Copy(RoutePrint.Format.Navos)));
        Controls.Add(new MyGuiControlButton(new Vector2(bx + step * 3, bottom), text: new StringBuilder("Undo edits"),
            toolTip: "Back to the plan as the planner has it now.", originAlign: MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_BOTTOM,
            onButtonClick: b => Revert()));
        Controls.Add(new MyGuiControlButton(new Vector2(bx + step * 4, bottom), text: new StringBuilder("Close"),
            originAlign: MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_BOTTOM, onButtonClick: b => CloseScreen()));
        Controls.Add(new MyGuiControlLabel(new Vector2(0, bottom - 0.052f),
            text: note ?? "Speeds, reach and the planner's own points (detours, arcs) are written again from the plan. Nothing is written to any block.",
            textScale: 0.7f, originAlign: MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_BOTTOM) { ColorMask = new Vector4(0.7f, 0.7f, 0.7f, 1) });
    }

    private void Apply()
    {
        try
        {
            string edited = Current();
            if (SidePreview.ApplyText(planned, edited, out string said))
            {
                // the plan as it is now: the planner's own points, speeds and stop are written again
                string text = SidePreview.PlanText();
                if (!string.IsNullOrEmpty(text)) planned = shown = text;
            }
            note = said;
        }
        catch (Exception e) { note = "Can't apply: " + e.Message; Plugin.LogThrottled("applying the plan text failed: " + e); }
        box = null;
        RecreateControls(false);
    }

    private void Revert()
    {
        string text = SidePreview.PlanText();
        if (!string.IsNullOrEmpty(text)) { planned = shown = text; note = "The plan as the planner has it now."; }
        else note = "There is no route any more.";
        box = null;
        RecreateControls(false);
    }

    private void Copy(RoutePrint.Format f)
    {
        string text = RoutePrint.As(Current(), f);
        try
        {
            MyClipboardHelper.SetClipboard(text);
            note = "Copied: " + text.TrimEnd('\n').Split('\n').Length + " lines on the clipboard" + (f == RoutePrint.Format.Navos ? ", as NAVOS Journey steps." : ", for the Route Autopilot script.");
        }
        catch (Exception e) { note = "Can't copy: " + e.Message; }
        box = null;
        RecreateControls(false);
    }
}
