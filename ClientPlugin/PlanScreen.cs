using System;
using System.Text;
using Sandbox;
using Sandbox.Graphics.GUI;
using VRage.Utils;
using VRageMath;

namespace SDX2_RoutePlanner;

/// <summary>
/// The route plan as text, in a window (VIEW TEXT on the Route Plan panel): the GPS list as it was when the window
/// opened, with a button that copies exactly what is shown. The plugin writes nothing to any block.
/// </summary>
internal sealed class PlanScreen : MyGuiScreenBase
{
    private const float W = 0.74f, H = 0.86f;
    private static PlanScreen open;
    private readonly string gpsText;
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
        gpsText = SidePreview.PlanText();
        RecreateControls(true);
    }

    public override string GetFriendlyName() => "SDX2RoutePlannerPlanText";

    private string Shown => gpsText;

    public override void RecreateControls(bool constructor)
    {
        base.RecreateControls(constructor);
        var caption = AddCaption("Route plan as text");
        float top = caption.Position.Y + caption.Size.Y / 2 + 0.02f;

        const string how = "One GPS line per point, in flight order. stop = come to rest; through N = pass at up to N m/s; within N = reach in metres. Each GPS line pastes into the GPS tab.";
        Controls.Add(new MyGuiControlLabel(new Vector2(-W / 2 + 0.03f, top), text: how, textScale: 0.7f,
            originAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_TOP) { ColorMask = new Vector4(0.8f, 0.8f, 0.8f, 1) });
        top += 0.035f;

        float bottom = H / 2 - 0.025f;
        float h = bottom - 0.085f - top;
        var box = new MyGuiControlMultilineText(new Vector2(-W / 2 + 0.03f, top), new Vector2(W - 0.06f, h), textScale: 0.7f,
            textAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_TOP, drawScrollbarV: true, drawScrollbarH: false,
            textBoxAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_TOP);
        box.OriginAlign = MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_TOP;
        var body = new Vector4(0.9f, 0.9f, 0.9f, 1);
        foreach (var line in Shown.Split('\n'))
        {
            box.AppendText(line, "Blue", 0.7f, body);
            box.AppendLine();
        }
        Controls.Add(box);

        Controls.Add(new MyGuiControlButton(new Vector2(-0.1f, bottom), text: new StringBuilder("Copy this text"),
            toolTip: "Puts exactly the text shown on the clipboard.", originAlign: MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_BOTTOM,
            onButtonClick: b => Copy()));
        Controls.Add(new MyGuiControlButton(new Vector2(0.1f, bottom), text: new StringBuilder("Close"),
            originAlign: MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_BOTTOM, onButtonClick: b => CloseScreen()));
        Controls.Add(new MyGuiControlLabel(new Vector2(0, bottom - 0.052f),
            text: note ?? "The plan as it was when this window opened. The plugin writes nothing to any block.",
            textScale: 0.7f, originAlign: MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_BOTTOM) { ColorMask = new Vector4(0.7f, 0.7f, 0.7f, 1) });
    }

    private void Copy()
    {
        try { MyClipboardHelper.SetClipboard(Shown); note = "Copied: " + Shown.Split('\n').Length + " lines on the clipboard."; }
        catch (Exception e) { note = "Can't copy: " + e.Message; }
        RecreateControls(false);
    }
}
