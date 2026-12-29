using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace SDX2_RoutePlanner;

/// <summary>Plain key=value settings file (Storage\SDX2_RoutePlanner.ini). Game-free so it can be tested.</summary>
public sealed class MapSettings
{
    /// <summary>Key bindings (<see cref="KeyCombo"/>; "None" unbinds). The map key cycles map window → full map → off.
    /// M alone is left to the game (its symmetry key).</summary>
    public string KeyMap = "Shift+M", KeyPlan = "Ctrl+M", KeyPin = "Alt+M", KeyCopy = "Ctrl+Shift+M", KeySettings = "Ctrl+Alt+OemQuestion", KeyPanel = "B";
    /// <summary>The full map's route panel stands on the right (mirrored); the route editor then opens on the left.</summary>
    public bool PanelRight = false;
    /// <summary>Show the map, preview, pinned map and HUD lines only while you sit in a cockpit, seat or remote control.</summary>
    public bool OnlyInCockpit = false;
    /// <summary>Default zoom with no route: the grid size round your ship, km (one of <see cref="GridChoicesKm"/>).</summary>
    public double DefaultGridKm = DefaultGridDefault;
    public const double DefaultGridDefault = 2000;
    public static readonly double[] GridChoicesKm = { 50, 100, 200, 500, 1000, 2000, 5000, 10000, 20000 };
    /// <summary>Show the map window whenever F&amp;B's N list opens.</summary>
    public bool ShowMapWithNav = true;
    /// <summary>Keep F&amp;B's N list open when you pick a destination (it closes by itself otherwise).</summary>
    public bool KeepNavOpen = true;
    /// <summary>Preview window beside the N list: right (default) or left.</summary>
    /// <summary>Which side of the N list the Route Plan goes: 0 the side away from the System Map's map window (left
    /// without it), 1 left, 2 right.</summary>
    public int PlanSide = 0;
    public float PreviewSize = 1f;
    /// <summary>The Route Plan's top-left as fractions of the display, dragged there in the settings' screen layout; -1: beside the N list.</summary>
    public float PlanX = -1, PlanY = -1;
    /// <summary>The Route Plan's size (0.6 to 1.5; 1 = as made).</summary>
    public float PlanScale = 1f;
    /// <summary>The side preview stays centred on your ship (its FOLLOW button). On at the start of each session; not saved.</summary>
    public bool PreviewFollow = true;
    /// <summary>While a view follows your ship it turns so your forward movement points up the screen (U in the full map).</summary>
    public bool FollowHeading = true;
    /// <summary>Your ship's map icon: made from the blocks of the ship you fly, else the drawn one for its class.</summary>
    public bool ShipIconFromShip = false;
    /// <summary>The side of the ship that icon shows: 0 top, 1 right, 2 bottom, 3 left; -1 picks top or right, whichever looks down its thinner dimension.</summary>
    public int ShipIconSide = -1;
    /// <summary>Each ship keeps its own settings (a file per ship name); off: one set for all ships. Read from the main file only.</summary>
    public bool PerShip = true;
    /// <summary>Flying a planned route by hand: the MANUAL line and the nose and aim markers.</summary>
    public bool FlightCues = true;
    /// <summary>The flight cues' panel at the top of the screen (MANUAL / AUTOPILOT, the next point); off: the markers alone.</summary>
    public bool TopPanel = true;
    /// <summary>A second-screen window's settings: Monitor and Last are Windows device names ("" = Auto; the one it was last on).</summary>
    public sealed class SecondWindow
    {
        public bool On;
        /// <summary>Without a border in its place, else a normal window at Place ("x,y,w,h,maximised").</summary>
        public bool Fill = true;
        public string Monitor = "", Last = "", Place = "";
        public void Set(SecondWindow o) { On = o.On; Fill = o.Fill; Monitor = o.Monitor; Last = o.Last; Place = o.Place; }
    }
    /// <summary>The second screen: the Route Plan and the flight info, each in its own window.</summary>
    public readonly SecondWindow SecondPlan = new SecondWindow(), SecondInfo = new SecondWindow();
    /// <summary>The share of the shared screen they ask for beside the map (%).</summary>
    public int SecondShare = 30;
    public static int ShareOk(int pct) => Math.Max(10, Math.Min(70, pct));
    /// <summary>The controller's buttons for the same actions as KeyPlan, KeyCopy and KeySettings (<see cref="PadCombo"/> text).</summary>
    public string PadPlan = "J05+J07", PadCopy = "None", PadSettings = "None";
    /// <summary>The route-in-flight readout, on the HUD and on the System Map's full map (its FLIGHT INFO button).</summary>
    public bool FlightInfoHud, FlightInfoMap = true;
    /// <summary>The HUD readout's top left as fractions of the display, and its size.</summary>
    public float InfoX = 0.015f, InfoY = 0.28f, InfoSize = 1f;
    /// <summary>The cues' style: Minimal, Active or Docking (BurnGuide.CueStyle).</summary>
    public string CueStyle = "Minimal";
    /// <summary>What the copy key and buttons put on the clipboard: FlightList, Navos or Gps (RoutePrint.Format).</summary>
    public string CopyAs = "FlightList";
    public RoutePrint.Format CopyFormat => RoutePrint.FormatOf(CopyAs);
    public BurnGuide.CueStyle Cues => Enum.TryParse<BurnGuide.CueStyle>(CueStyle, true, out var e) ? e : BurnGuide.CueStyle.Minimal;
    /// <summary>While seated: the game's crosshair is replaced by the nose marker.</summary>
    public bool HideCrosshair;
    /// <summary>The MANUAL line: its centre across and its top down the screen (0..1), and its size (the markers' too).</summary>
    public float HudX = 0.5f, HudY = 0.05f, HudSize = 1f;
    /// <summary>Ultra drawing quality: smooth-edged lines and circles, shapes on whole pixels, rounder curves.</summary>
    public bool Ultra = false;
    /// <summary>Picture-in-picture: the preview stays on screen in a corner while you fly (Alt+key; Q in the full map moves it).</summary>
    public bool Pip = false;
    /// <summary>Each theme's palette: another theme's name to use its colours (missing: its own).</summary>
    public readonly System.Collections.Generic.Dictionary<string, string> Palettes = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Each theme's own colours over its palette: theme → slot key (<see cref="MapTheme.Slots"/>) → 0xRRGGBB.</summary>
    public readonly System.Collections.Generic.Dictionary<string, System.Collections.Generic.Dictionary<string, int>> Colors = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The theme <paramref name="name"/> as this player has it: its palette and their colours.</summary>
    public MapTheme Look(string name)
    {
        var look = MapTheme.Find(name);
        Palettes.TryGetValue(look.Name, out var pal);
        Colors.TryGetValue(look.Name, out var cols);
        return MapTheme.Make(look, pal != null ? MapTheme.Find(pal) : null, cols);
    }

    /// <summary>The theme's colours for editing (made when missing).</summary>
    public System.Collections.Generic.Dictionary<string, int> ColorsOf(string theme)
    {
        theme = MapTheme.Find(theme).Name;
        if (!Colors.TryGetValue(theme, out var d)) Colors[theme] = d = new System.Collections.Generic.Dictionary<string, int>();
        return d;
    }

    /// <summary>Puts the chosen theme (with its palette and colours) in use.</summary>
    public void ApplyLook()
    {
        MapTheme.Current = Look(Theme);
    }
    /// <summary>PiP corner: TR, TL, BR or BL.</summary>
    public string PipCorner = "TR";
    /// <summary>PiP size factor (0.5 to 2).</summary>
    public float PipSize = 1f;
    /// <summary>The pinned map is shown in third person only (hidden while the camera is in first person).</summary>
    public bool PipThirdPerson;
    /// <summary>The pinned map, while it follows your ship, zooms by the ship's speed (ten minutes ahead).</summary>
    public bool PipSpeedZoom = true;
    /// <summary>The map's look: a theme's name (K in the full map).</summary>
    public string Theme = "Classic";
    /// <summary>Plan detour waypoints round worlds in the way (added to F&amp;B's list as "Detour n of m - destination", the destination's short name: "Tycho").</summary>
    public bool AvoidBodies = true;
    /// <summary>Detours also keep out of the asteroid fields (over or under the Belt, round the Trojans and the Greeks) where they can.</summary>
    public bool AvoidFields = true;
    /// <summary>Routes go round Nexus sectors they neither start nor end in.</summary>
    public bool AvoidSectors = true;
    /// <summary>Routes go round the territories hostile to you (Flip and Burn's own list).</summary>
    public bool AvoidHostile = true;
    /// <summary>How far short of the destination a route stops, km (0.5 at the least; a base on a world's ground: 3 km over it at the least).</summary>
    public double OffsetKm = 3;
    /// <summary>The route panel's last limits.</summary>
    public RouteLimits Limits = new RouteLimits();
    public double Yaw = 0.9, Pitch = 0.62;
    public MapOptions Options = new MapOptions();

    public static MapSettings Load(string path)
    {
        var s = new MapSettings();
        string legacyKey = null; bool keys = false, swapped = false;
        var names = new System.Collections.Generic.List<(string K, string V)>(); // theme-keyed lines, read once the file's version is known
        try
        {
            if (!File.Exists(path)) return s;
            foreach (var raw in File.ReadAllLines(path))
            {
                var line = raw.Trim();
                int eq = line.IndexOf('=');
                if (line.StartsWith("#") || eq < 1) continue;
                string k = line.Substring(0, eq).Trim(), v = line.Substring(eq + 1).Trim();
                switch (k)
                {
                    case "PreviewKey": legacyKey = v; break; // older files: one key with Shift/Ctrl/Alt/Ctrl+Shift
                    case "KeyMap": s.KeyMap = KeyCombo.Parse(v).ToString(); keys = true; break;
                    case "KeyPlan": s.KeyPlan = KeyCombo.Parse(v).ToString(); keys = true; break;
                    case "KeyPin": s.KeyPin = KeyCombo.Parse(v).ToString(); keys = true; break;
                    case "KeyCopy": s.KeyCopy = KeyCombo.Parse(v).ToString(); keys = true; break;
                    case "KeySettings": s.KeySettings = KeyCombo.Parse(v).ToString(); keys = true; break;
                    case "SecondPlan": s.SecondPlan.On = B(v, false); break;
                    case "SecondInfo": s.SecondInfo.On = B(v, false); break;
                    case "SecondShare": s.SecondShare = ShareOk((int)D(v, 30)); break;
                    case "SecondPlanFill": s.SecondPlan.Fill = B(v, true); break;
                    case "SecondInfoFill": s.SecondInfo.Fill = B(v, true); break;
                    case "SecondPlanMonitor": s.SecondPlan.Monitor = v; break;
                    case "SecondInfoMonitor": s.SecondInfo.Monitor = v; break;
                    case "SecondPlanLast": s.SecondPlan.Last = v; break;
                    case "SecondInfoLast": s.SecondInfo.Last = v; break;
                    case "SecondPlanWindow": s.SecondPlan.Place = v; break;
                    case "SecondInfoWindow": s.SecondInfo.Place = v; break;
                    case "PadPlan": s.PadPlan = PadCombo.Parse(v).ToString(); break;
                    case "PadCopy": s.PadCopy = PadCombo.Parse(v).ToString(); break;
                    case "PadSettings": s.PadSettings = PadCombo.Parse(v).ToString(); break;
                    case "KeyPanel": s.KeyPanel = KeyCombo.Parse(v).ToString(); break;
                    case "PanelRight": s.PanelRight = B(v, false); break;
                    case "ShowMapWithNav": s.ShowMapWithNav = B(v, true); break;
                    case "OnlyInCockpit": s.OnlyInCockpit = B(v, false); break;
                    case "FollowHeading": s.FollowHeading = B(v, true); break;
                    case "ShipIconFromShip": case "RealShipIcons": s.ShipIconFromShip = B(v, false); break;
                    case "ShipIconSide": { int side = (int)D(v, -1); s.ShipIconSide = side >= 0 && side <= 3 ? side : -1; break; }
                    case "PerShip": s.PerShip = B(v, true); break;
                    case "FlightCues": s.FlightCues = B(v, true); break;
                    case "TopPanel": s.TopPanel = B(v, true); break;
                    case "FlightInfoHud": s.FlightInfoHud = B(v, false); break;
                    case "FlightInfoMap": s.FlightInfoMap = B(v, true); break;
                    case "InfoX": s.InfoX = Math.Max(0f, Math.Min(0.95f, (float)D(v, 0.015))); break;
                    case "InfoY": s.InfoY = Math.Max(0f, Math.Min(0.95f, (float)D(v, 0.28))); break;
                    case "InfoSize": s.InfoSize = Math.Max(0.6f, Math.Min(1.8f, (float)D(v, 1))); break;
                    case "CuesActive": if (B(v, false)) s.CueStyle = "Active"; break;
                    case "CueStyle": s.CueStyle = v; break;
                    case "CopyAs": s.CopyAs = v; break;
                    case "HideCrosshair": s.HideCrosshair = B(v, false); break;
                    case "HudX": s.HudX = Math.Max(0f, Math.Min(1f, (float)D(v, 0.5))); break;
                    case "HudY": s.HudY = Math.Max(0f, Math.Min(0.95f, (float)D(v, 0.05))); break;
                    case "HudSize": s.HudSize = Math.Max(0.6f, Math.Min(1.8f, (float)D(v, 1))); break;
                    case "Ultra": s.Ultra = B(v, false); break;
                    case "DefaultGridKm": s.DefaultGridKm = NearestGrid(D(v, DefaultGridDefault)); break;
                    case "KeepNavOpen": s.KeepNavOpen = B(v, true); break;
                    case "ApMaxSpeed": s.Limits.MaxSpeed = Math.Max(0, D(v, 0)); break;
                    case "ApParabolic": s.Limits.Parabolic = B(v, false); break;
                    case "ApThrustPct": s.Limits.ThrustPct = Math.Max(RouteLimits.MinThrustPct, Math.Min(100, D(v, 100))); break;
                    case "ApBrakePct": s.Limits.BrakePct = Math.Max(RouteLimits.MinThrustPct, Math.Min(100, D(v, 100))); break;
                    case "PlanSide": s.PlanSide = Math.Max(0, Math.Min(2, (int)D(v, 0))); break;
                    case "PreviewSize": s.PreviewSize = (float)D(v, 1); break;
                    case "PlanX": s.PlanX = (float)D(v, -1); break;
                    case "PlanY": s.PlanY = (float)D(v, -1); break;
                    case "PlanScale": s.PlanScale = (float)D(v, 1); break;
                    case "Pip": s.Pip = B(v, false); break;
                    case "PipCorner": s.PipCorner = SideLayout.Corner(v) ?? "TR"; break;
                    case "PipThirdPerson": s.PipThirdPerson = B(v, false); break;
                    case "PipSpeedZoom": s.PipSpeedZoom = B(v, true); break;
                    case "PipSize": s.PipSize = (float)D(v, 1); break;
                    case "ThemeNames": swapped = D(v, 1) >= 2; break;
                    case "Theme": names.Add((k, v)); break;
                    case "AvoidBodies": s.AvoidBodies = B(v, true); break;
                    case "AvoidFields": s.AvoidFields = B(v, true); break;
                    case "AvoidSectors": s.AvoidSectors = B(v, true); break;
                    case "AvoidHostile": s.AvoidHostile = B(v, true); break;
                    case "OffsetKm": s.OffsetKm = D(v, 3); break;
                    case "Yaw": s.Yaw = D(v, s.Yaw); break;
                    case "Pitch": s.Pitch = D(v, s.Pitch); break;
                    case "Grid": s.Options.Grid = B(v, true); break;
                    case "Orbits": s.Options.Orbits = B(v, true); break;
                    case "Sectors": s.Options.Sectors = B(v, true); break;
                    case "Stations": s.Options.Stations = B(v, true); break;
                    case "Gps": s.Options.Gps = B(v, true); break;
                    case "Labels": s.Options.Labels = B(v, true); break;
                    case "Moons": s.Options.Moons = B(v, true); break;
                    default:
                        // Palette.<theme>=<theme>; Color.<theme>.<slot>=#RRGGBB
                        if (k.StartsWith("Palette.", StringComparison.OrdinalIgnoreCase)
                            || k.StartsWith("Color.", StringComparison.OrdinalIgnoreCase)) names.Add((k, v));
                        break;
                }
            }
            // A file from before the OPA and Belter names changed places (no ThemeNames=2) keeps each look it chose.
            string N(string name) => swapped ? name : string.Equals(name, "OPA", StringComparison.OrdinalIgnoreCase) ? "Belter"
                : string.Equals(name, "Belter", StringComparison.OrdinalIgnoreCase) ? "OPA" : name;
            foreach (var (k, v) in names)
            {
                if (k == "Theme") s.Theme = MapTheme.Find(N(v)).Name;
                else if (k.StartsWith("Palette.", StringComparison.OrdinalIgnoreCase))
                {
                    var th = MapTheme.Find(N(k.Substring(8))).Name; var pal = MapTheme.Find(N(v)).Name;
                    if (pal != th) s.Palettes[th] = pal;
                }
                else
                {
                    var parts = k.Split('.');
                    if (parts.Length == 3 && MapTheme.ParseHex(v, out int rgb) && Array.Exists(MapTheme.AllSlots, x => x.Key == parts[2]))
                        s.ColorsOf(N(parts[1]))[parts[2]] = rgb;
                }
            }
        }
        catch { }
        if (!keys && !string.IsNullOrWhiteSpace(legacyKey))
        {
            string k = KeyCombo.Parse(legacyKey).Key ?? "M";
            s.KeyMap = "Shift+" + k; s.KeyPlan = "Ctrl+" + k; s.KeyPin = "Alt+" + k; s.KeyCopy = "Ctrl+Shift+" + k;
        }
        if (double.IsNaN(s.Yaw) || double.IsInfinity(s.Yaw)) s.Yaw = 0.9;
        if (double.IsNaN(s.Pitch) || double.IsInfinity(s.Pitch)) s.Pitch = 0.62;
        s.OffsetKm = double.IsNaN(s.OffsetKm) ? 3 : Math.Max(0.5, Math.Min(20, s.OffsetKm));
        s.PreviewSize = Math.Max(0.5f, Math.Min(1.5f, float.IsNaN(s.PreviewSize) ? 1 : s.PreviewSize));
        s.PipSize = Math.Max(0.5f, Math.Min(2f, float.IsNaN(s.PipSize) ? 1 : s.PipSize));
        s.PlanScale = Math.Max(0.6f, Math.Min(1.5f, float.IsNaN(s.PlanScale) ? 1 : s.PlanScale));
        if (float.IsNaN(s.PlanX) || float.IsNaN(s.PlanY) || s.PlanX < 0 || s.PlanY < 0) s.PlanX = s.PlanY = -1;
        else { s.PlanX = Math.Min(0.95f, s.PlanX); s.PlanY = Math.Min(0.95f, s.PlanY); }
        return s;
    }

    public void Save(string path)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# Protogen Systems Map Companion Route Planner settings. Keys are Ctrl/Shift/Alt plus a game key name (M, F8, OemQuestion...), or None.");
        void L(string k, object v) => sb.Append(k).Append('=').AppendLine(Convert.ToString(v, CultureInfo.InvariantCulture));
        L("KeyMap", KeyMap); L("KeyPlan", KeyPlan); L("KeyPin", KeyPin); L("KeyCopy", KeyCopy); L("KeySettings", KeySettings); L("SecondShare", SecondShare);
        foreach (var (n, w) in new[] { ("SecondPlan", SecondPlan), ("SecondInfo", SecondInfo) })
        { L(n, w.On); L(n + "Fill", w.Fill); L(n + "Monitor", w.Monitor); L(n + "Last", w.Last); L(n + "Window", w.Place); }
        L("PadPlan", PadPlan); L("PadCopy", PadCopy); L("PadSettings", PadSettings); L("KeyPanel", KeyPanel); L("PanelRight", PanelRight);
        L("OnlyInCockpit", OnlyInCockpit); L("FollowHeading", FollowHeading); L("ShipIconFromShip", ShipIconFromShip); L("ShipIconSide", ShipIconSide); L("PerShip", PerShip); L("FlightCues", FlightCues); L("TopPanel", TopPanel); L("FlightInfoHud", FlightInfoHud); L("FlightInfoMap", FlightInfoMap); L("InfoX", InfoX); L("InfoY", InfoY); L("InfoSize", InfoSize); L("CueStyle", Cues.ToString()); L("CopyAs", CopyFormat.ToString()); L("HideCrosshair", HideCrosshair); L("HudX", HudX); L("HudY", HudY); L("HudSize", HudSize); L("Ultra", Ultra); L("DefaultGridKm", DefaultGridKm); L("ShowMapWithNav", ShowMapWithNav); L("KeepNavOpen", KeepNavOpen); L("PlanSide", PlanSide); L("PreviewSize", PreviewSize); L("PlanX", PlanX); L("PlanY", PlanY); L("PlanScale", PlanScale); L("Theme", Theme);
        L("Pip", Pip); L("PipCorner", PipCorner); L("PipSize", PipSize); L("PipThirdPerson", PipThirdPerson); L("PipSpeedZoom", PipSpeedZoom);
        L("AvoidBodies", AvoidBodies); L("AvoidFields", AvoidFields); L("AvoidSectors", AvoidSectors); L("AvoidHostile", AvoidHostile); L("OffsetKm", OffsetKm);
        L("ApMaxSpeed", Limits.MaxSpeed); L("ApParabolic", Limits.Parabolic); L("ApThrustPct", Limits.ThrustPct);
        L("ApBrakePct", Limits.BrakePct);
        L("Yaw", Yaw); L("Pitch", Pitch);
        L("Grid", Options.Grid); L("Orbits", Options.Orbits); L("Sectors", Options.Sectors); L("Stations", Options.Stations);
        L("Gps", Options.Gps); L("Labels", Options.Labels); L("Moons", Options.Moons);
        L("ThemeNames", 2);
        foreach (var kv in Palettes) L("Palette." + kv.Key, kv.Value);
        foreach (var th in Colors)
            foreach (var kv in th.Value) L("Color." + th.Key + "." + kv.Key, MapTheme.Hex(MapColor.Rgb(kv.Value)));
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        SafeFile.Write(path, sb.ToString());
    }

    /// <summary>The grid choice nearest to <paramref name="km"/> (by ratio).</summary>
    public static double NearestGrid(double km)
    {
        if (double.IsNaN(km) || km <= 0) return DefaultGridDefault;
        double best = GridChoicesKm[0];
        foreach (var g in GridChoicesKm) if (Math.Abs(Math.Log(g / km)) < Math.Abs(Math.Log(best / km))) best = g;
        return best;
    }

    private static bool B(string v, bool def) => bool.TryParse(v, out var b) ? b : def;
    /// <summary>The number, or the default for anything that isn't one ("NaN" and infinity too).</summary>
    private static double D(string v, double def) => double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && !double.IsNaN(d) && !double.IsInfinity(d) ? d : def;
}
