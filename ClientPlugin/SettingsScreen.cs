using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Sandbox;
using Sandbox.Graphics;
using Sandbox.Graphics.GUI;
using Sandbox.ModAPI;
using VRage.Game;
using VRage.Input;
using VRage.Utils;
using VRageMath;

namespace SDX2_RoutePlanner;

/// <summary>
/// The settings window: Pulsar's Config button for the plugin, or picked from Pulsar's "Configure a plugin" list,
/// which Ctrl+Alt+/ opens in game (Pulsar's own key; ours, rebindable, opens the same list). Opened from that list,
/// closing it goes back to the list. Changes apply at once and are saved when it closes. Tabs split it into pages: the map (window, pinned map), keys, the route,
/// and the look (theme, its palette and colours). A key button waits for the next key with its Ctrl/Shift/Alt (Esc cancels, Backspace unbinds).
/// </summary>
internal sealed partial class SettingsScreen : MyGuiScreenBase
{
    private const float RowH = 0.041f, W = 0.98f, H = 0.97f, SliderW = 0.15f;
    /// <summary>The window's own background stays this opaque at least, whatever the game's UI background setting: the
    /// text reads over a bright planet too.</summary>
    private const float MinBack = 0.96f;
    private static readonly Vector4 Tint = new Vector4(0.02f, 0.03f, 0.05f, 0.82f);
    private int columnStart;
    private float columnTop, columnsBottom;
    private static SettingsScreen open;
    private float y, labelX, controlX;

    // key capture
    private sealed class Bind { public string Name, Tip; public Func<string> Get; public Action<string> Set; public bool Pad; }
    private List<Bind> bindList;
    private Bind capturing;
    private MyGuiControlButton captureButton;
    private string note;
    private static MyKeys[] allKeys;

    public static bool IsOpen => open != null;

    /// <summary>The settings in use were swapped (another ship's): show them.</summary>
    public static void Refresh() { try { open?.RecreateControls(false); } catch (Exception e) { Plugin.LogThrottled("settings window refresh failed: " + e.Message); } }

    public static void Open()
    {
        if (open != null) return;
        try
        {
            // picked from Pulsar's list (it is still up while it opens us): closing goes back to it
            bool fromList = PluginList() != null;
            open = new SettingsScreen();
            open.Closed += (s, unloading) =>
            {
                open = null; Plugin.SaveSettings();
                if (fromList && !unloading && PluginList() == null) OpenPluginList();
            };
            MyGuiSandbox.AddScreen(open);
        }
        catch (Exception e) { open = null; Plugin.Log("can't open the settings window: " + e.Message); }
    }

    private const string PluginListType = "Pulsar.Legacy.Screens.ConfigurePlugin";
    private static Type pluginListType;
    private static bool pluginListLooked;
    private static int listWanted; // updates left before the key opens the list (Pulsar's own key gets to go first)

    /// <summary>Pulsar's "Configure a plugin" list, when it is open.</summary>
    private static MyGuiScreenBase PluginList()
    {
        try { foreach (var s in MyScreenManager.Screens) if (s != null && s.GetType().FullName == PluginListType) return s; }
        catch { }
        return null;
    }

    /// <summary>Opens Pulsar's "Configure a plugin" list (every plugin with settings). False when this Pulsar has none.</summary>
    private static bool OpenPluginList()
    {
        try
        {
            if (!pluginListLooked)
            {
                pluginListLooked = true;
                foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
                {
                    try { pluginListType = a.GetType(PluginListType, false); } catch { }
                    if (pluginListType != null) break;
                }
                if (pluginListType == null) Plugin.Log("Pulsar's plugin settings list wasn't found: the settings key opens the planner's settings directly");
            }
            if (pluginListType == null) return false;
            MyGuiSandbox.AddScreen((MyGuiScreenBase)Activator.CreateInstance(pluginListType));
            return true;
        }
        catch (Exception e) { Plugin.LogThrottled("can't open Pulsar's plugin settings list: " + e.Message); return false; }
    }

    /// <summary>
    /// The settings key (Ctrl+Alt+/ by default): every frame from Plugin.Update, also while paused and in any world.
    /// It opens Pulsar's list of plugin settings, not this window: with the default key Pulsar opens the list itself in
    /// a world, so ours waits an update and only opens it when it isn't up yet (the main menu, or a rebound key).
    /// </summary>
    public static void CheckHotkey()
    {
        if (listWanted > 0 && --listWanted == 0 && open == null && PluginList() == null && !OpenPluginList()) Open();
        if (open != null || MyInput.Static == null || !Binds.Settings.Pressed() && !GamePad.Pressed(Binds.PadSettings)) return;
        if (MyAPIGateway.Gui?.ChatEntryVisible ?? false) return;
        listWanted = 2;
    }

    private SettingsScreen() : base(new Vector2(0.5f, 0.5f), MyGuiConstants.SCREEN_BACKGROUND_COLOR, new Vector2(W, H), false, null,
        Math.Max(MinBack, MySandboxGame.Config.UIBkOpacity), Math.Max(MinBack, MySandboxGame.Config.UIOpacity))
    {
        EnabledBackgroundFade = true;
        CloseButtonEnabled = true;
        RecreateControls(true);
    }

    public override string GetFriendlyName() => "SDX2RoutePlannerSettings";

    /// <summary>The page shown (kept while the game runs): 0 map, 1 keys, 2 route, 3 look, 4 second screen, 5 help.</summary>
    private static int page;
    private static readonly string[] Pages = { "Panel", "Keys", "Route", "Look", "2nd Screen", "Help" };
    /// <summary>The page left out of the tabs (-1: none): the second screen needs Windows (<see cref="SecondScreen"/>).</summary>
#if LINUX
    private const int HiddenPage = 4;
#else
    private const int HiddenPage = -1;
#endif
    /// <summary>The colour being edited on the Look page (a <see cref="MapTheme.Slots"/> index).</summary>
    private static int colorSlot;
    private bool syncing;

    public override void RecreateControls(bool constructor)
    {
        base.RecreateControls(constructor);
        layoutPreview = null; secondPreview = null;
        capturing = null; captureButton = null;
        var s = Plugin.Settings;
        var caption = AddCaption("Protogen Systems Map Companion Route Planner settings");
        float top = caption.Position.Y + caption.Size.Y / 2 + 0.02f;

        // ---- tabs
        float tabW = (W - 0.06f) / (HiddenPage < 0 ? Pages.Length : Pages.Length - 1);
        for (int i = 0, at = 0; i < Pages.Length; i++)
        {
            if (i == HiddenPage) continue;
            int p = i;
            var tab = new MyGuiControlButton(new Vector2(-W / 2 + 0.03f + tabW * at++ + tabW / 2, top), text: new StringBuilder(Pages[i]),
                originAlign: MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_TOP, onButtonClick: b => { page = p; RecreateControls(false); })
                { VisualStyle = MyGuiControlButtonStyleEnum.Rectangular, Size = new Vector2(tabW - 0.006f, 0.04f), Checked = i == page };
            Controls.Add(tab);
            if (i == page)
                Controls.Add(new MyGuiControlPanel(new Vector2(tab.Position.X, top + 0.04f), new Vector2(tabW - 0.006f, 0.005f), new Vector4(1f, 0.75f, 0.35f, 1),
                    MyGuiConstants.BLANK_TEXTURE, originAlign: MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_TOP));
        }
        top += 0.065f;
        columnsBottom = top;

        bindList = new List<Bind>
        {
            new Bind { Name = "Route plan (controller)", Pad = true, Tip = "Open the N list with the Route Plan; again closes it.", Get = () => s.PadPlan, Set = v => s.PadPlan = v },
            new Bind { Name = "Copy route plan (controller)", Pad = true, Tip = "Put the route plan on the clipboard as a GPS list.", Get = () => s.PadCopy, Set = v => s.PadCopy = v },
            new Bind { Name = "Plugin settings list (controller)", Pad = true, Tip = "Open Pulsar's list of plugin settings in game.", Get = () => s.PadSettings, Set = v => s.PadSettings = v },
            new Bind { Name = "Route plan", Tip = "Open the N list with the Route Plan beside it.", Get = () => s.KeyPlan, Set = v => s.KeyPlan = v },
            new Bind { Name = "Copy route plan", Tip = "Put the route plan on the clipboard as a GPS list: one GPS line per point, in flight order.", Get = () => s.KeyCopy, Set = v => s.KeyCopy = v },
            new Bind { Name = "Plugin settings list", Tip = "Open Pulsar's list of plugin settings in game; pick the planner there. Closing its settings goes back to the list.", Get = () => s.KeySettings, Set = v => s.KeySettings = v },
        };

        float leftL = -W / 2 + 0.03f, leftC = -0.22f, rightL = 0.02f, rightC = 0.25f;
        switch (page)
        {
            case 0: MapPage(s, top, leftL, leftC, rightL, rightC); break;
            case 1:
                Column(leftL, leftC, top);
                Section("KEYS");
                foreach (var b in bindList) if (!b.Pad) KeyRow(b);
                CursorKeyRow();
                Section("CONTROLLER");
                foreach (var b in bindList) if (b.Pad) PadRow(b);
                EndColumn();
                break;
            case 2: RoutePage(s, top, leftL, leftC, rightL, rightC); break;
            case 4: SecondPage(s, top, leftL, leftC, rightL, rightC); break;
            case 5: HelpPage(top); break;
            default: LookPage(s, top, leftL, leftC, rightL, rightC); break;
        }

        // ---- bottom
        float bottom = H / 2 - 0.025f;
        Controls.Add(new MyGuiControlButton(new Vector2(-0.1f, bottom), text: new StringBuilder("Defaults"),
            toolTip: "Reset every setting here, keys and colours included.", originAlign: MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_BOTTOM,
            onButtonClick: b => ResetDefaults()));
        Controls.Add(new MyGuiControlButton(new Vector2(0.1f, bottom), text: new StringBuilder("Close"),
            originAlign: MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_BOTTOM, onButtonClick: b => CloseScreen()));
        Controls.Add(new MyGuiControlButton(new Vector2(W / 2 - 0.03f, bottom), text: new StringBuilder("Discord"), toolTip: DiscordLink.Tip,
            originAlign: MyGuiDrawAlignEnum.HORISONTAL_RIGHT_AND_VERTICAL_BOTTOM, onButtonClick: b => DiscordLink.Open()));
        // whose settings these are
        float keepX = -W / 2 + 0.03f, keepY = bottom - 0.03f;
        const string keepTip = "Each ship: every ship you sit in keeps its own settings, keys, colours and icon, saved under its name (a ship seen for the first time starts from the set for all ships).\n"
            + "All ships: one set everywhere. Switching to it makes the settings shown here that set; each ship's own are kept on disk and come back when you switch again.";
        var keepLabel = new MyGuiControlLabel(new Vector2(keepX, keepY), text: "Settings for", textScale: 0.75f, originAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER);
        keepLabel.SetToolTip(keepTip);
        Controls.Add(keepLabel);
        var keep = new MyGuiControlCombobox(new Vector2(keepX + 0.085f, keepY), new Vector2(0.17f, 0.04f), toolTip: keepTip, originAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER);
        keep.AddItem(0, "Each ship", sort: false); keep.AddItem(1, "All ships", sort: false);
        keep.SelectItemByKey(Plugin.PerShip ? 0 : 1, sendEvent: false);
        keep.ItemSelected += () =>
        {
            try { Plugin.SetPerShip(keep.GetSelectedKey() == 0); RecreateControls(false); }
            catch (Exception e) { Plugin.LogThrottled("setting failed: " + e.Message); }
        };
        Controls.Add(keep);
        string whose = !Plugin.PerShip ? "These settings are for all ships."
            : Plugin.SettingsShip != null ? "These settings are for " + Plugin.SettingsShip + "." : "These settings are for all ships (sit in a ship for its own).";
        string foot = note ?? ((Binds.Settings.IsNone ? "Changes apply at once." : Binds.Settings.Display + " opens the plugin settings list in game. Changes apply at once.") + " " + whose);
        note = null;
        Controls.Add(new MyGuiControlLabel(new Vector2(0, bottom - 0.052f), text: foot,
            textScale: 0.7f, originAlign: MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_BOTTOM) { ColorMask = new Vector4(0.7f, 0.7f, 0.7f, 1) });
    }

    /// <summary>The Help tab: the topics of <see cref="MapHelp"/> in a scrolling box, above the window's bottom rows.</summary>
    private void HelpPage(float top)
    {
        float h = H / 2 - 0.025f - 0.115f - top;
        var box = new MyGuiControlMultilineText(new Vector2(-W / 2 + 0.03f, top), new Vector2(W - 0.06f, h), textScale: 0.75f,
            textAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_TOP, drawScrollbarV: true, drawScrollbarH: false,
            textBoxAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_TOP);
        box.OriginAlign = MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_TOP;
        var heading = new Vector4(1f, 0.75f, 0.35f, 1);
        var body = new Vector4(0.9f, 0.9f, 0.9f, 1);
        bool first = true;
        foreach (var (title, text) in MapHelp.Topics)
        {
            if (!first) box.AppendLine();
            first = false;
            box.AppendText(title, "White", 0.8f, heading);
            box.AppendLine();
            foreach (var line in text.Split('\n'))
            {
                box.AppendText(line, "Blue", 0.72f, body);
                box.AppendLine();
            }
        }
        Controls.Add(box);
        Controls.Add(new MyGuiControlButton(new Vector2(W / 2 - 0.03f, top + h + 0.012f), text: new StringBuilder("Autopilot script"), toolTip: WorkshopLink.Tip,
            originAlign: MyGuiDrawAlignEnum.HORISONTAL_RIGHT_AND_VERTICAL_TOP, onButtonClick: b => WorkshopLink.Open()));
    }

    private void MapPage(MapSettings s, float top, float leftL, float leftC, float rightL, float rightC)
    {
        Column(leftL, leftC, top);
        Section("ROUTE PANEL");
        Check("Only in a cockpit", "Show the Route Plan only while seated (cockpit, seat or remote control). The keys work only there too.",
            s.OnlyInCockpit, v => s.OnlyInCockpit = v);
        Check("Keep the N list open on a pick", "Flip and Burn closes its N list when you pick a destination; with this on the plugin opens it again, so the Route Plan stays up.", s.KeepNavOpen, v => s.KeepNavOpen = v);
        Combo("Route Plan side", "Which side of the N list the Route Plan goes. Opposite the map: the side away from the 3D Star Map's map window (left if that plugin isn't loaded). Dragging it in the screen layout puts it where it is dropped instead; picking a side here, or right-clicking it there, puts it back beside the list.",
            new List<string> { "Opposite the map", "Left of the N list", "Right of the N list" }, s.PlanSide, i => { s.PlanSide = i; SidePreview.PlanBesideList(); });
        Section("SCREEN LAYOUT");
        {
            // the screen in small: where the Route Plan sits, and the other plugins' panels, so they can be kept apart
            const string tip = "The screen in small. Drag the Route Plan (filled) to place it, and the wheel over it sizes it; right-click it to put it back beside the N list. Blue outlines: the HUD panels of the other Protogen Systems plugins that are loaded; the ones that allow it (bright) drag and size here too, the rest in their own plugin's settings. Dashed: what only comes up for a while. Grey: the game's own HUD (in a world).";
            // as wide as the window allows, down to the rows at the bottom
            var full = MyGuiManager.GetFullscreenRectangle();
            var unit = MyGuiManager.GetScreenSizeFromNormalizedSize(new Vector2(1, 1));
            float ratio = full.Height / Math.Max(1f, full.Width) * (unit.X / Math.Max(1f, unit.Y));
            float room = H / 2 - 0.125f - RowH * 2.0f - y;
            float pw = Math.Max(0.24f, Math.Min(W - 0.06f, room / Math.Max(0.1f, ratio)));
            float ph = pw * ratio;
            layoutPreview = new Vector3(-pw / 2, y - RowH * 0.3f, pw);
            y += ph + RowH * 0.1f;
            Label("Drag: move.  Wheel: size.  Right-click the Route Plan: back beside the N list.", tip);
            y += RowH * 0.7f;
            Label("Bright blue: other plugins, movable here.  Dim blue: moved in their own settings.  Dashed: temporary.  Grey: game HUD.", tip);
            y += RowH * 0.7f;
        }
        EndColumn(0.012f - labelX);   // under the whole picture
    }

    private void RoutePage(MapSettings s, float top, float leftL, float leftC, float rightL, float rightC)
    {
        Column(leftL, leftC, top);
        Section("ROUTE");
        Check("Flight cues", "With a route planned and Flip and Burn's list closed: a line saying which point you are flying to, and markers for your nose and where to point it to burn, coast or brake along the route. While the Route Autopilot flies, the same for the list in its block.", s.FlightCues, v => s.FlightCues = v);
        Check("Top panel", "The flight cues' panel at the top of the screen: MANUAL or AUTOPILOT, BRAKE while braking, the point you are flying to, distance, speed and ETA. Off: only the nose and aim markers show.", s.TopPanel, v => s.TopPanel = v);
        Check("Flight info on the HUD", "The route being flown in figures: destination and ETA, the next point, flip, sector border, speed and water. Also switched by SHOW ON HUD on the 3D Star Map's full map. Drag it into place in the screen layout on the Map page.", s.FlightInfoHud, v => s.FlightInfoHud = v);
        Combo("Cue style", "Minimal: the nose marker, the aim mark and its label. Active: adds brackets that close in as you line up, an angle ring, moving chevrons, a thrust gauge, a velocity box and the route's points under the MANUAL line. Docking: the same drawn like Docking Solutions' cues, with a dotted line through nested boxes, the turn in words and a segmented thrust bar.",
            new List<string> { "Minimal", "Active", "Docking" }, (int)s.Cues, i => s.CueStyle = ((BurnGuide.CueStyle)i).ToString());
        Combo("Copy route as", "What the copy key and the COPY buttons put on your clipboard. Flight list: the planner's own list, with stop and through and the speeds, for the Route Autopilot script or to read. NAVOS Journey: one line per point (speed, stop, GPS, thrust) to paste between a Journey's Start and End lines in a NAVOS block's Custom Data; every point is a stop. GPS lines: the points alone, for the GPS tab or any other script.",
            new List<string> { "Flight list", "NAVOS Journey", "GPS lines" }, (int)s.CopyFormat, i => s.CopyAs = ((RoutePrint.Format)i).ToString());
        Check("Nose marker for the crosshair", "While seated: replace the game's crosshair with the nose marker.", s.HideCrosshair, v => s.HideCrosshair = v);
        Slider("Top panel across", s.HudX, 0f, 1f, v => s.HudX = v, v => (v * 100).ToString("0", CultureInfo.InvariantCulture) + "%");
        Slider("Top panel down", s.HudY, 0f, 0.95f, v => s.HudY = v, v => (v * 100).ToString("0", CultureInfo.InvariantCulture) + "%");
        Slider("Top panel size", s.HudSize, 0.6f, 1.8f, v => s.HudSize = v, v => v.ToString("0.00", CultureInfo.InvariantCulture) + "x", "The panel's size, and the nose and aim markers'.");
        Check("Detours round worlds", "Bend the route round planets and moons in the way .", s.AvoidBodies, v => { s.AvoidBodies = v; Replan(); });
        Check("Keep out of asteroid fields", "Also go over or under the Belt and round the Trojans and Greeks, unless the route starts or ends in them. From or to a point in the Belt, it leaves the Belt and goes round the rest of it.", s.AvoidFields, v => { s.AvoidFields = v; Replan(); });
        Check("Avoid extra sector changes", "Go round Nexus sectors the route neither starts nor ends in, so you don't change server on the way.", s.AvoidSectors, v => { s.AvoidSectors = v; Replan(); });
        Check("Avoid hostile zones", "Go round the territories hostile to you, where Flip and Burn can hold your ship to normal speed. One the route starts or ends in can't be gone round: the Route Plan says so.", s.AvoidHostile, v => { s.AvoidHostile = v; Replan(); });
        Slider("Offset", (float)s.OffsetKm, 0.5f, 20, v => { s.OffsetKm = Math.Round(v * 2) / 2; RouteExport.Offset = s.OffsetKm * 1000; Replan(); },
            v => (Math.Round(v * 2) / 2).ToString("0.0", CultureInfo.InvariantCulture) + " km",
            "How far short of the destination the route stops. Over a base on a planet or moon: at least 3 km up, higher if your thrust can't hold lower.");
        EndColumn();
    }

    private void LookPage(MapSettings s, float top, float leftL, float leftC, float rightL, float rightC)
    {
        var theme = MapTheme.Current.Base;
        Column(leftL, leftC, top);
        Section("THEME");
        var themes = new List<string>(); foreach (var t in MapTheme.All) themes.Add(t.Name);
        Combo("Theme", "The look of the panels. The palette and colours below belong to this theme.",
            themes, Math.Max(0, themes.IndexOf(theme.Name)), i => { s.Theme = MapTheme.All[i].Name; s.ApplyLook(); RecreateControls(false); });
        var pals = new List<string> { "Its own (" + theme.Name + ")" };
        foreach (var t in MapTheme.All) if (t != theme) pals.Add(t.Name);
        s.Palettes.TryGetValue(theme.Name, out var pal);
        Combo("Palette", "Which theme's colours " + theme.Name + " uses (its shapes stay). Each theme keeps its own choice.", pals, pal == null ? 0 : Math.Max(0, pals.IndexOf(pal)), i =>
        {
            if (i == 0) s.Palettes.Remove(theme.Name); else s.Palettes[theme.Name] = pals[i];
            s.ApplyLook(); RecreateControls(false);
        });
        Combo("Drawing quality", "Ultra: smooth-edged lines and circles, shapes set on whole pixels, and rounder curves. Costs a little more to draw.",
            new List<string> { "Standard", "Ultra" }, s.Ultra ? 1 : 0, i => { s.Ultra = i == 1; SidePreview.ApplyQuality(s.Ultra); });

        // every colour of the theme, as swatches (hover for the name); the one being edited is outlined
        Section("PALETTE");
        float sx = labelX + 0.01f, sz = 0.026f, gap = 0.006f;
        int perRow = 12;
        for (int i = 0; i < MapTheme.Slots.Length; i++)
        {
            var (key, label) = MapTheme.Slots[i];
            float x = sx + (i % perRow) * (sz + gap), yy = y - RowH * 0.3f + (i / perRow) * (sz + gap);
            if (i == colorSlot)
                Controls.Add(new MyGuiControlPanel(new Vector2(x - 0.003f, yy - 0.004f), new Vector2(sz + 0.006f, sz + 0.008f), new Vector4(1f, 0.75f, 0.35f, 1),
                    MyGuiConstants.BLANK_TEXTURE, originAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_TOP));
            var col = MapTheme.Current.Get(key);
            Controls.Add(new MyGuiControlPanel(new Vector2(x, yy), new Vector2(sz, sz), V4(col), MyGuiConstants.BLANK_TEXTURE, label + " " + MapTheme.Hex(col),
                originAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_TOP));
        }
        y += ((MapTheme.Slots.Length + perRow - 1) / perRow) * (sz + gap) + RowH * 0.3f;

        EndColumn();

        // the colour being edited
        Column(rightL, rightC, top);
        colorSlot = ColorEditor(s, theme, MapTheme.Slots, colorSlot, i => colorSlot = i, "COLOURS: " + theme.Name.ToUpperInvariant(), "Reset " + theme.Name,
            "Reset " + theme.Name + "'s colours and palette.",
            () => { s.Colors.Remove(theme.Name); s.Palettes.Remove(theme.Name); });
        EndColumn();
    }

    /// <summary>
    /// A colour picker for one of <paramref name="slots"/> of <paramref name="theme"/>: which colour, its hex and red, green
    /// and blue, and buttons to reset it or (<paramref name="resetAll"/>) the lot. Returns the slot shown (clamped).
    /// </summary>
    private int ColorEditor(MapSettings s, MapTheme theme, (string Key, string Label)[] slots, int slot, Action<int> pick, string title,
        string resetAllText, string resetAllTip, Action resetAll)
    {
        var colors = s.ColorsOf(theme.Name);
        slot = Math.Max(0, Math.Min(slots.Length - 1, slot));
        var (slotKey, slotLabel) = slots[slot];
        Section(title);
        var names = new List<string>(); foreach (var (k, l) in slots) names.Add(l + (colors.ContainsKey(k) ? " *" : ""));
        Combo("Colour", "The colour to set for " + theme.Name + " (* = changed from the palette).", names, slot, i => { pick(i); RecreateControls(false); });
        var cur = MapTheme.Current.Get(slotKey);
        Label("Hex", "Type a colour as #RRGGBB.");
        var swatch = new MyGuiControlPanel(new Vector2(controlX, y), new Vector2(0.03f, 0.03f), V4(cur), MyGuiConstants.BLANK_TEXTURE,
            originAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER);
        Controls.Add(swatch);
        var hex = new MyGuiControlTextbox(new Vector2(controlX + 0.04f, y), MapTheme.Hex(cur), 7) { OriginAlign = MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER, Size = new Vector2(SliderW + 0.02f, 0.04f) };
        Controls.Add(hex);
        y += RowH;
        MyGuiControlSlider red = null, green = null, blue = null;
        void SetColor(int rgb, bool fromHex)
        {
            if (syncing) return;
            syncing = true;
            try
            {
                colors[slotKey] = rgb;
                s.ApplyLook();
                var c = MapTheme.Current.Get(slotKey);
                swatch.ColorMask = V4(c);
                if (!fromHex) hex.Text = MapTheme.Hex(c);
                else { red.Value = c.R; green.Value = c.G; blue.Value = c.B; }
            }
            catch (Exception e) { Plugin.LogThrottled("colour failed: " + e.Message); }
            finally { syncing = false; }
        }
        int Rgb() => ((int)Math.Round(red.Value) << 16) | ((int)Math.Round(green.Value) << 8) | (int)Math.Round(blue.Value);
        red = Slider("Red", cur.R, 0, 255, v => SetColor(Rgb(), false), v => v.ToString("0", CultureInfo.InvariantCulture));
        green = Slider("Green", cur.G, 0, 255, v => SetColor(Rgb(), false), v => v.ToString("0", CultureInfo.InvariantCulture));
        blue = Slider("Blue", cur.B, 0, 255, v => SetColor(Rgb(), false), v => v.ToString("0", CultureInfo.InvariantCulture));
        hex.TextChanged += tb => { if (!syncing && MapTheme.ParseHex(tb.Text, out int rgb)) SetColor(rgb, true); };
        y += 0.01f;
        Controls.Add(new MyGuiControlButton(new Vector2(labelX + 0.01f, y), text: new StringBuilder("Reset colour"),
            toolTip: "Reset " + slotLabel + " to the palette's colour.", originAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER,
            onButtonClick: b => { colors.Remove(slotKey); s.ApplyLook(); RecreateControls(false); }));
        Controls.Add(new MyGuiControlButton(new Vector2(controlX, y), text: new StringBuilder(resetAllText),
            toolTip: resetAllTip, originAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER,
            onButtonClick: b => { resetAll(); s.ApplyLook(); RecreateControls(false); }));
        y += RowH * 1.3f;
        return slot;
    }

    private readonly GameCanvas previewCanvas = new GameCanvas();

    /// <summary>Where the screen-layout picture goes on the Map page (screen-local normalized: left, top, width); null off it.</summary>
    private Vector3? layoutPreview;
    private readonly List<Box> layoutLabels = new List<Box>(); // the names written in the picture this frame

    /// <summary>The screen in small with the map's own HUD areas filled and the other plugins' as blue outlines.</summary>
    private void DrawLayout(Vector3 lv)
    {
        var tl = MyGuiManager.GetScreenCoordinateFromNormalizedCoordinate(GetPosition() + new Vector2(lv.X, lv.Y));
        var sz = MyGuiManager.GetScreenSizeFromNormalizedSize(new Vector2(lv.Z, 0));
        var full = MyGuiManager.GetFullscreenRectangle();
        float bw = sz.X, bh = bw * full.Height / Math.Max(1f, full.Width);
        var c = previewCanvas;
        var th = MapTheme.Current;
        var screen = new Box(tl.X, tl.Y, bw, bh);
        c.Rect(screen.X, screen.Y, bw, bh, MapColor.Rgb(0x05080C, 235));
        LayoutFrame(screen, th.Dim, 1f, 0);
        float px = Math.Max(9f, bh / 15f);
        var blue = MapColor.Rgb(0x4FA8FF);
        var others = HudAreas.Others();
        layoutLabels.Clear();
        layoutHits.Clear();
        layoutScreen = screen;
        // the game's own HUD first, in grey with no names; then the other plugins' panels (bright where they can be
        // moved from here), ours on top
        foreach (var a in others)
            if (a.Item1 == HudAreasVanilla.Owner) LayoutArea(screen, a.Item3, null, MapColor.Rgb(0x8A9099), a.Item4, false, a.Item6, px);
        foreach (var a in others)
        {
            if (a.Item1 == HudAreasVanilla.Owner || a.Item3.Z * a.Item3.W > 0.9f) continue; // (not what fills the screen: it is only up when the rest is covered anyway)
            bool movable = HudAreas.CanMove(a.Item1);
            var r = Placed(a.Item1, a.Item2, a.Item3);
            var b = LayoutArea(screen, r, a.Item1 + ": " + a.Item2, movable ? MapColor.Rgb(0x7FC4FF) : blue, a.Item4 || movable, false, a.Item6, px);
            if (movable) layoutHits.Add(new LayoutHit { Owner = a.Item1, Name = a.Item2, Rect = r, Box = b });
        }
        // ours at full strength whether up or not: with this window open nothing of it is drawn, and these are what is
        // being placed here
        foreach (var a in HudAreas.Temporary())
        {
            var r = Placed(null, a.Item1, a.Item2);
            var b = LayoutArea(screen, r, a.Item1, th.Accent, true, true, false, px);
            if (a.Item1 == "Route panel") layoutHits.Add(new LayoutHit { Owner = null, Name = a.Item1, Rect = r, Box = b });
        }
        foreach (var a in HudAreas.Mine())
        {
            var r = Placed(null, a.Item1, a.Item2);
            layoutHits.Add(new LayoutHit { Owner = null, Name = a.Item1, Rect = r, Box = LayoutArea(screen, r, a.Item1, th.Accent, true, true, false, px) });
        }
    }

    /// <summary>An area that can be dragged in the picture: whose (null: ours), its name, where it is, its box on screen.</summary>
    private struct LayoutHit { public string Owner, Name; public Vector4 Rect; public Box Box; }
    private readonly List<LayoutHit> layoutHits = new List<LayoutHit>();
    private Box layoutScreen;
    private bool dragging;
    private LayoutHit dragHit;
    private Vector2 dragFrom;
    private Vector4 dragRect;
    // just dropped: drawn where it was dropped until the plugin reports its new place (other plugins are asked 4 times a second)
    private string heldOwner, heldName;
    private Vector4 heldRect;
    private DateTime heldUntil;

    /// <summary>Where an area is drawn: being dragged, just dropped, or where its plugin says.</summary>
    private Vector4 Placed(string owner, string name, Vector4 r)
    {
        if (dragging && dragHit.Owner == owner && dragHit.Name == name) return dragRect;
        if (heldName == name && heldOwner == owner && DateTime.UtcNow < heldUntil) return heldRect;
        return r;
    }

    /// <summary>
    /// The mouse in the screen layout: a press on a movable area drags it, letting go puts it there; the wheel over one
    /// sizes it; a right-click on the Route Plan puts it back beside the N list.
    /// </summary>
    private void LayoutMouse()
    {
        var input = MyInput.Static;
        if (input == null || layoutPreview == null || layoutScreen.W <= 0) { dragging = false; return; }
        var m = MyGuiManager.GetScreenCoordinateFromNormalizedCoordinate(MyGuiManager.MouseCursorPosition);
        if (dragging)
        {
            var r = dragHit.Rect;
            if (input.IsLeftMousePressed())
            {
                float dx = (m.X - dragFrom.X) / layoutScreen.W, dy = (m.Y - dragFrom.Y) / layoutScreen.H;
                dragRect = new Vector4(MathHelper.Clamp(r.X + dx, 0, Math.Max(0, 1 - r.Z)), MathHelper.Clamp(r.Y + dy, 0, Math.Max(0, 1 - r.W)), r.Z, r.W);
            }
            else { dragging = false; Drop(dragHit, dragRect); }
            return;
        }
        LayoutHit? over = null;
        for (int i = layoutHits.Count - 1; i >= 0; i--)
            if (layoutHits[i].Box.Contains(m.X, m.Y)) { over = layoutHits[i]; break; }
        if (!(over is LayoutHit h)) return;
        if (input.IsNewLeftMousePressed()) { dragging = true; dragHit = h; dragFrom = new Vector2(m.X, m.Y); dragRect = h.Rect; return; }
        if (input.IsNewRightMousePressed() && h.Owner == null) { SidePreview.AreaHome(h.Name); heldName = null; return; }
        int wheel = input.DeltaMouseScrollWheelValue();
        if (wheel != 0)
        {
            float k = wheel > 0 ? 1.08f : 1 / 1.08f;
            var r = h.Rect;
            float w = Math.Min(1, r.Z * k), hh = Math.Min(1, r.W * k);
            Drop(h, new Vector4(Math.Min(r.X, 1 - w), Math.Min(r.Y, 1 - hh), w, hh));
        }
    }

    /// <summary>Puts an area where it was dropped: ours by the setting, another plugin's through the shared HUD areas.</summary>
    private void Drop(LayoutHit h, Vector4 rect)
    {
        heldOwner = h.Owner; heldName = h.Name; heldRect = rect; heldUntil = DateTime.UtcNow.AddSeconds(0.6);
        if (h.Owner == null) SidePreview.MoveArea(h.Name, rect);
        else if (!HudAreas.Move(h.Owner, h.Name, rect)) heldName = null;
    }

    /// <summary>One area in the picture (its box returned). dashed: something that only comes up for a while (never filled).</summary>
    private Box LayoutArea(Box screen, Vector4 r, string name, MapColor col, bool shown, bool fill, bool dashed, float px)
    {
        // kept inside the picture, whatever a plugin reports
        float x0 = Math.Max(0, Math.Min(1, r.X)), y0 = Math.Max(0, Math.Min(1, r.Y));
        float x1 = Math.Max(x0, Math.Min(1, r.X + r.Z)), y1 = Math.Max(y0, Math.Min(1, r.Y + r.W));
        var b = new Box(screen.X + x0 * screen.W, screen.Y + y0 * screen.H, Math.Max(2f, (x1 - x0) * screen.W), Math.Max(2f, (y1 - y0) * screen.H));
        // hidden ones a step fainter, still easy to read (from the main menu everything is hidden)
        float k = shown ? 0.87f : 0.6f, kText = shown ? 0.95f : 0.73f;
        if (fill && !dashed) previewCanvas.Rect(b.X, b.Y, b.W, b.H, col.WithAlpha(0.22f * k));
        LayoutFrame(b, col.WithAlpha(k), Math.Max(1f, px / 9f), dashed ? Math.Max(3f, px * 0.45f) : 0);
        if (string.IsNullOrEmpty(name)) return b;
        // the name stays in its box: too long, it loses its plugin's name first, then its end (a box too narrow for any
        // name lets it out a little); two names never share a place
        float tx = Math.Max(screen.X + 2, Math.Min(b.X + 3, screen.Right - px * 4)), avail = Math.Min(screen.Right - 2 - tx, Math.Max(b.W - 5, px * 5));
        float tw = previewCanvas.TextWidth(name, px);
        int colon = name.IndexOf(": ", StringComparison.Ordinal);
        if (tw > avail && colon > 0 && colon + 2 < name.Length)
        {
            name = name.Substring(colon + 2);
            tw = previewCanvas.TextWidth(name, px);
        }
        while (tw > avail && name.Length > 3)
        {
            name = name.Substring(0, name.Length - 3).TrimEnd() + "..";
            tw = previewCanvas.TextWidth(name, px);
        }
        // at the box's top left; if a name is there already, its bottom left; if there too, no name (the outline stays)
        float lh = px * 1.15f, ty = Math.Min(b.Y + 2, screen.Bottom - lh);
        if (LabelClash(tx, ty, tw, lh))
        {
            ty = Math.Max(screen.Y + 2, Math.Min(b.Bottom - lh - 1, screen.Bottom - lh));
            if (LabelClash(tx, ty, tw, lh)) return b;
        }
        layoutLabels.Add(new Box(tx, ty, tw, lh));
        previewCanvas.Text(name, tx, ty, px, col.WithAlpha(kText));
        return b;
    }

    private bool LabelClash(float x, float y, float w, float h)
    {
        foreach (var l in layoutLabels)
            if (x < l.Right && x + w > l.X && y < l.Bottom && y + h > l.Y) return true;
        return false;
    }

    /// <summary>A frame t thick; dash > 0: in dashes that long with gaps as long.</summary>
    private void LayoutFrame(Box b, MapColor col, float t, float dash = 0)
    {
        var c = previewCanvas;
        if (dash <= 0)
        {
            c.Rect(b.X, b.Y, b.W, t, col); c.Rect(b.X, b.Bottom - t, b.W, t, col);
            c.Rect(b.X, b.Y, t, b.H, col); c.Rect(b.Right - t, b.Y, t, b.H, col);
            return;
        }
        for (float x = 0; x < b.W; x += dash * 2)
        {
            float len = Math.Min(dash, b.W - x);
            c.Rect(b.X + x, b.Y, len, t, col); c.Rect(b.X + x, b.Bottom - t, len, t, col);
        }
        for (float yy = 0; yy < b.H; yy += dash * 2)
        {
            float len = Math.Min(dash, b.H - yy);
            c.Rect(b.X, b.Y + yy, t, len, col); c.Rect(b.Right - t, b.Y + yy, t, len, col);
        }
    }

    /// <summary>The window.</summary>
    public override bool Draw()
    {
        if (!base.Draw()) return false;
        if (layoutPreview is Vector3 lv)
        {
            try { DrawLayout(lv); }
            catch (Exception e) { layoutPreview = null; Plugin.LogThrottled("screen layout preview failed: " + e.Message); }
        }
        if (secondPreview is Vector4 sv)
        {
            try { DrawSecond(sv); }
            catch (Exception e) { secondPreview = null; Plugin.LogThrottled("second screen preview failed: " + e.Message); }
        }
        return true;
    }

    private static Vector4 V4(MapColor c) => new Vector4(c.R / 255f, c.G / 255f, c.B / 255f, 1);

    private void ResetDefaults()
    {
        var s = Plugin.Settings; var d = new MapSettings();
        s.OnlyInCockpit = d.OnlyInCockpit; s.KeepNavOpen = d.KeepNavOpen; s.PlanSide = d.PlanSide;
        s.PlanX = d.PlanX; s.PlanY = d.PlanY; s.PlanScale = d.PlanScale;
        s.TopPanel = d.TopPanel; s.FlightInfoHud = d.FlightInfoHud; s.FlightInfoMap = d.FlightInfoMap; s.InfoX = d.InfoX; s.InfoY = d.InfoY; s.InfoSize = d.InfoSize; s.HudX = d.HudX; s.HudY = d.HudY; s.HudSize = d.HudSize;
        s.Theme = d.Theme; s.Palettes.Clear(); s.Colors.Clear(); s.ApplyLook();
        s.Ultra = d.Ultra; SidePreview.ApplyQuality(d.Ultra);
        s.AvoidBodies = d.AvoidBodies; s.AvoidFields = d.AvoidFields; s.AvoidSectors = d.AvoidSectors; s.AvoidHostile = d.AvoidHostile; s.OffsetKm = d.OffsetKm; RouteExport.Offset = d.OffsetKm * 1000;
        s.KeyPlan = d.KeyPlan; s.KeyCopy = d.KeyCopy; s.KeySettings = d.KeySettings; s.PadPlan = d.PadPlan; s.PadCopy = d.PadCopy; s.PadSettings = d.PadSettings;
        SecondScreen.SetPlan(false); SecondScreen.SetInfo(false);
        s.SecondPlan.Set(d.SecondPlan); s.SecondInfo.Set(d.SecondInfo); s.SecondShare = d.SecondShare;
        Replan();
        RecreateControls(false);
    }

    private static void Replan()
    {
        try { if (Sandbox.Game.World.MySession.Static != null) SidePreview.Replan(); else SidePreview.ApplySettings(Plugin.Settings); }
        catch (Exception e) { Plugin.LogThrottled("re-plan from settings failed: " + e.Message); }
    }

    // ---- key capture

    /// <summary>Waiting for the shared mouse cursor's new binding.</summary>
    private bool cursorCapture;

    private void CursorKeyRow()
    {
        const string tip = "Hold for a mouse cursor without turning the ship. Shared by all the Protogen plugins. Click, then press a key or a side "
            + "mouse button, or hold modifiers and let go. Esc keeps it, Delete puts Ctrl+Alt back.";
        Label("Mouse cursor (hold)", tip);
        Controls.Add(new MyGuiControlButton(new Vector2(controlX, y), text: new StringBuilder(cursorCapture ? "Press, then let go... (Esc cancels)" : SharedCursor.Binding),
            toolTip: tip, originAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER, onButtonClick: x =>
            {
                if (capturing != null || cursorCapture) return;
                cursorCapture = true;
                SharedCursor.BeginCapture();
                RecreateControls(false);
            })
            { VisualStyle = MyGuiControlButtonStyleEnum.Rectangular, Size = new Vector2(SliderW + 0.06f, 0.038f) });
        y += RowH;
    }

    public override void HandleInput(bool receivedFocusInThisUpdate)
    {
        if (cursorCapture)
        {
            try { if (SharedCursor.Capture(MyInput.Static)) { cursorCapture = false; RecreateControls(false); } }
            catch (Exception e) { cursorCapture = false; Plugin.LogThrottled("key binding failed: " + e.Message); RecreateControls(false); }
            return;
        }
        if (capturing == null)
        {
            try { LayoutMouse(); } catch (Exception e) { dragging = false; Plugin.LogThrottled("screen layout drag failed: " + e.Message); }
            base.HandleInput(receivedFocusInThisUpdate);
            return;
        }
        var input = MyInput.Static;
        if (input == null || receivedFocusInThisUpdate) return;
        if (capturing.Pad) { PadCapture(input); return; }
        try
        {
            if (input.IsNewKeyPressed(MyKeys.Escape) || GamePad.BackPressed) { RecreateControls(false); return; } // cancel, and the window stays open
            if (input.IsNewKeyPressed(MyKeys.Back) || input.IsNewKeyPressed(MyKeys.Delete)) { Assign(capturing, KeyCombo.None); return; }
            allKeys ??= (MyKeys[])Enum.GetValues(typeof(MyKeys));
            foreach (var k in allKeys)
            {
                if (!Binds.Bindable(k) || !Binds.IsNew(input, k)) continue;
                Assign(capturing, new KeyCombo(k.ToString(), input.IsAnyCtrlKeyPressed(), input.IsAnyShiftKeyPressed(), input.IsAnyAltKeyPressed()));
                return;
            }
        }
        catch (Exception e) { Plugin.LogThrottled("key binding failed: " + e.Message); RecreateControls(false); }
    }

    /// <summary>
    /// A new combo: if it's also one of the game's keys with the same modifiers, a pop-up asks first. Then
    /// <see cref="Apply"/>.
    /// </summary>
    private void Assign(Bind b, KeyCombo combo)
    {
        bool exact = false;
        string game = combo.IsNone ? null : Binds.GameConflict(combo, out exact);
        if (game != null && exact)
        {
            capturing = null; // stop listening while the pop-up is up
            MyGuiSandbox.AddScreen(MyGuiSandbox.CreateMessageBox(MyMessageBoxStyleEnum.Info, MyMessageBoxButtonsType.YES_NO,
                new StringBuilder(combo.Display + " is already the game's \"" + game + "\" key, so both would happen when you press it."
                    + "\n\nBind \"" + b.Name + "\" to " + combo.Display + " anyway?"),
                new StringBuilder("Key already in use"),
                callback: r => { if (r == MyGuiScreenMessageBox.ResultEnum.YES) Apply(b, combo); else RecreateControls(false); },
                focusedResult: MyGuiScreenMessageBox.ResultEnum.NO));
            return;
        }
        if (game != null) note = "Note: the game's \"" + game + "\" key (" + KeyCombo.KeyName(combo.Key) + ") also fires on " + combo.Display + ".";
        Apply(b, combo);
    }

    /// <summary>Sets the binding; another of this plugin's actions on the same keys is unbound, and the footer says so.</summary>
    private void Apply(Bind b, KeyCombo combo)
    {
        if (!combo.IsNone)
            foreach (var other in bindList)
                if (other != b && KeyCombo.Parse(other.Get()).Equals(combo))
                {
                    other.Set(KeyCombo.None.ToString());
                    note = combo.Display + " was on \"" + other.Name + "\": that one is unbound now.";
                }
        b.Set(combo.ToString());
        RecreateControls(false);
    }

    // ---- controller capture

    /// <summary>The buttons held when the capture started: they must come up before a press counts (A clicked the row).</summary>
    private bool padWaitRelease;

    /// <summary>
    /// Waiting for a controller binding: the buttons held when one more goes down are the modifiers, that one the
    /// button. B alone or Esc cancels; Backspace or Delete unbinds.
    /// </summary>
    private void PadCapture(VRage.Input.IMyInput input)
    {
        try
        {
            if (input.IsNewKeyPressed(MyKeys.Escape)) { RecreateControls(false); return; }
            if (input.IsNewKeyPressed(MyKeys.Back) || input.IsNewKeyPressed(MyKeys.Delete)) { ApplyPad(capturing, PadCombo.None); return; }
            var held = GamePad.Held();
            if (padWaitRelease) { if (held.Count == 0) padWaitRelease = false; return; }
            var news = GamePad.NewPressed();
            if (news.Count == 0) return;
            string last = news[news.Count - 1];
            var mods = held.FindAll(b => b != last && !news.Contains(b));
            if (mods.Count == 0 && last == "J02") { RecreateControls(false); return; } // B alone: cancel
            mods.Add(last);
            ApplyPad(capturing, new PadCombo(mods));
        }
        catch (Exception e) { Plugin.LogThrottled("controller binding failed: " + e.Message); RecreateControls(false); }
    }

    /// <summary>Sets a controller binding; another action on the same buttons is unbound, and the footer says so.</summary>
    private void ApplyPad(Bind b, PadCombo combo)
    {
        if (!combo.IsNone)
            foreach (var other in bindList)
                if (other != b && other.Pad && PadCombo.Parse(other.Get()).Equals(combo))
                {
                    other.Set(PadCombo.None.ToString());
                    note = combo.Display + " was on \"" + other.Name + "\": that one is unbound now.";
                }
        b.Set(combo.ToString());
        Plugin.SaveSettings();
        RecreateControls(false);
    }

    private void PadRow(Bind b)
    {
        Label(b.Name, b.Tip);
        MyGuiControlButton btn = null;
        string tip = b.Tip + " Click, then hold any buttons and press the last one (LB, then View: LB+View). B alone or Esc cancels; Backspace unbinds.";
        btn = new MyGuiControlButton(new Vector2(controlX, y), text: new StringBuilder(PadCombo.Parse(b.Get()).Display), toolTip: tip,
            originAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER, onButtonClick: x =>
            {
                if (capturing != null || cursorCapture) return;
                capturing = b; captureButton = btn; padWaitRelease = true;
                btn.Text = "Hold buttons, press the last... (B or Esc cancels)";
            })
            { VisualStyle = MyGuiControlButtonStyleEnum.Rectangular, Size = new Vector2(SliderW + 0.06f, 0.038f) };
        Controls.Add(btn);
        y += RowH;
    }

    private void KeyRow(Bind b)
    {
        Label(b.Name, b.Tip);
        MyGuiControlButton btn = null;
        var combo = KeyCombo.Parse(b.Get());
        string game = Binds.GameConflict(combo, out bool exact);
        string tip = b.Tip + " Click, then press the keys (a side mouse button works too).";
        if (game != null) tip += exact ? "\nAlso the game's \"" + game + "\" key: both happen." : "\nThe game's \"" + game + "\" key (" + KeyCombo.KeyName(combo.Key) + ") also fires on this.";
        btn = new MyGuiControlButton(new Vector2(controlX, y), text: new StringBuilder(combo.Display + (exact ? "  (!)" : "")), toolTip: tip,
            originAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER, onButtonClick: x =>
            {
                if (capturing != null) return;
                capturing = b; captureButton = btn;
                btn.Text = "Press keys or a side button... (Esc cancels, Backspace unbinds)";
            })
            { VisualStyle = MyGuiControlButtonStyleEnum.Rectangular, Size = new Vector2(SliderW + 0.06f, 0.038f) };
        Controls.Add(btn);
        y += RowH;
    }

    // ---- rows

    private void Column(float label, float control, float top) { labelX = label; controlX = control; y = top; columnTop = top; columnStart = Controls.Count; }

    /// <summary>A dark panel behind the column just laid out (under its controls), so its text reads on a bright screen.</summary>
    private void EndColumn(float? right = null)
    {
        float x0 = labelX - 0.012f, x1 = right ?? controlX + SliderW + 0.085f, y0 = columnTop - 0.012f, y1 = y - RowH * 0.35f;
        Controls.Add(new MyGuiControlPanel(new Vector2(x0, y0), new Vector2(x1 - x0, y1 - y0), Tint, MyGuiConstants.BLANK_TEXTURE,
            originAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_TOP), columnStart);
        columnsBottom = Math.Max(columnsBottom, y1);
    }

    private void Section(string title)
    {
        y += 0.012f;
        Controls.Add(new MyGuiControlLabel(new Vector2(labelX, y), text: title, textScale: 0.75f, originAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER)
            { ColorMask = new Vector4(1f, 0.75f, 0.35f, 1) });
        var sep = new MyGuiControlSeparatorList();
        sep.AddHorizontal(new Vector2(labelX, y + 0.018f), controlX + SliderW + 0.07f - labelX);
        Controls.Add(sep);
        y += RowH;   // clear of a button on the next row
    }

    /// <summary>A tooltip broken into lines of about 70 characters, so a long one stays on the screen.</summary>
    internal static string Wrap(string tip, int width = 70)
    {
        if (tip == null || tip.Length <= width || tip.IndexOf('\n') >= 0) return tip;
        var sb = new StringBuilder(); int col = 0;
        foreach (string w in tip.Split(' '))
        {
            if (col > 0 && col + 1 + w.Length > width) { sb.Append('\n'); col = 0; }
            else if (col > 0) { sb.Append(' '); col++; }
            sb.Append(w); col += w.Length;
        }
        return sb.ToString();
    }

    private void Label(string text, string tip)
    {
        tip = Wrap(tip);
        var l = new MyGuiControlLabel(new Vector2(labelX + 0.01f, y), text: text, textScale: 0.75f, originAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER);
        if (tip != null) l.SetToolTip(tip);
        Controls.Add(l);
    }

    private void Check(string text, string tip, bool value, Action<bool> set)
    {
        tip = Wrap(tip);
        Label(text, tip);
        var c = new MyGuiControlCheckbox(new Vector2(controlX, y), toolTip: tip, isChecked: value, originAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER);
        c.IsCheckedChanged += cb => { try { set(cb.IsChecked); } catch (Exception e) { Plugin.LogThrottled("setting failed: " + e.Message); } };
        Controls.Add(c);
        y += RowH;
    }

    private MyGuiControlSlider Slider(string text, float value, float min, float max, Action<float> set, Func<float, string> show, string tip = null)
    {
        tip = Wrap(tip);
        Label(text, tip);
        var sl = new MyGuiControlSlider(new Vector2(controlX, y), min, max, SliderW, value, toolTip: tip, originAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER);
        sl.Value = value;
        var v = new MyGuiControlLabel(new Vector2(controlX + SliderW + 0.01f, y), text: show(value), textScale: 0.75f, originAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER);
        sl.ValueChanged += x => { v.Text = show(x.Value); try { set(x.Value); } catch (Exception e) { Plugin.LogThrottled("setting failed: " + e.Message); } };
        Controls.Add(sl); Controls.Add(v);
        y += RowH;
        return sl;
    }

    private void Combo(string text, string tip, IList<string> items, int selected, Action<int> set)
    {
        tip = Wrap(tip);
        Label(text, tip);
        var c = new MyGuiControlCombobox(new Vector2(controlX, y), new Vector2(SliderW + 0.06f, 0.04f), toolTip: tip, originAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER);
        for (int i = 0; i < items.Count; i++) c.AddItem(i, items[i], sort: false);
        c.SelectItemByKey(selected, sendEvent: false);
        c.ItemSelected += () => { try { set((int)c.GetSelectedKey()); } catch (Exception e) { Plugin.LogThrottled("setting failed: " + e.Message); } };
        Controls.Add(c);
        y += RowH;
    }

    private static string Cap(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);
}
