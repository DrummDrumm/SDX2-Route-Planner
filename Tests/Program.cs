using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using SDX2_RoutePlanner;
using SDX2_RoutePlanner.Tests;

/// <summary>Offline checks and preview renders. Run: dotnet run --project Tests [-- outDir]</summary>
internal static class Program
{
    private static int fails, checks;

    private static void Check(bool ok, string what)
    {
        checks++;
        if (!ok) { fails++; Console.WriteLine("FAIL  " + what); }
        else if (Environment.GetEnvironmentVariable("SHOWALL") == "1") Console.WriteLine("ok    " + what);
    }

    private static bool Near(double a, double b, double tol) => Math.Abs(a - b) <= tol;

    /// <summary>
    /// Made-up station GPS points for the checks and previews (the plugin knows only the stations in a player's own GPS
    /// list). Placed by rule from the worlds, not at the server's real spots: on a world's ground, just off it, or out
    /// in a field.
    /// </summary>
    private static List<KeyValuePair<string, V3>> TestStations()
    {
        var list = new List<KeyValuePair<string, V3>>();
        void At(string gps, V3 pos) => list.Add(new KeyValuePair<string, V3>(gps, pos));
        void On(string gps, string world, V3 dir, double height) { var w = SystemData.FindWorld(world); At(gps, w.Pos + dir.Normalized * (w.Radius + height)); }
        On("Belt.2Pallas.STN", "Pallas", new V3(1, 0.4, -0.3), 0);
        On("Belt.Eros.STN", "Eros", new V3(0.2, 1, 0.3), 2500);
        On("Belt.Hygeia.STN", "Hygeia", new V3(-0.5, 0.3, 1), -2000); // inside it
        At("Belt.Tycho.STN", new V3(-6010e3, -100e3, 6010e3));        // out in the Belt
        On("Belt.Vesta.STN", "Vesta", new V3(1, 0.2, 0.6), 2000);
        On("Ve.Andromeda.STN", "Venus", new V3(-1, -0.1, -0.8), 60e3);
        On("JU.Ganymede.STN", "Ganymede", new V3(0.6, -0.3, -1), 0);
        On("JU.IoHeliumRef.STN", "Io", new V3(0.3, 0.9, 0.4), 0);
        On("SA.Enceladus.STN", "Enceladus", new V3(-0.2, 1, 0.1), 0);
        On("SA.Iapetus.STN", "Iapetus", new V3(-0.4, 0.2, -1), 5000);
        On("SA.Mimas.STN", "Mimas", new V3(1, -0.1, -0.5), 4000);
        On("SA.Rhea.STN", "Rhea", new V3(-0.5, -0.9, -0.2), 0);
        On("NE.TriDALab.STN", "Triton", new V3(-1, 0.3, 0.2), 0);
        At("Greek.Achilles.STN", new V3(-14488887 + 500e3, -20e3, 3882285 - 150e3));
        At("Tro.Paris.STN", new V3(-6339273 - 200e3, 40e3, -13594616 + 600e3));
        At("CE.Aventine.STN", SystemData.FindWorld("Ceres").Pos + new V3(-400e3, 250e3, -200e3));
        return list;
    }

    private static void ShipFilePurge()
    {
        string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "routeplanner-shipfiles-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(System.IO.Path.Combine(dir, "sub"));
        var now = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);
        string F(string name, int daysAgo)
        {
            string p = System.IO.Path.Combine(dir, name);
            System.IO.File.WriteAllText(p, "x");
            System.IO.File.SetLastWriteTimeUtc(p, now.AddDays(-daysAgo));
            return p;
        }
        string old = F("Old Ship.ini", 31), recent = F("Recent.ini", 29), revived = F("Revived.ini", 90), other = F("notes.txt", 400), deep = F(System.IO.Path.Combine("sub", "Deep.ini"), 400);
        ShipFiles.Touch(revived, now);
        int n = ShipFiles.Purge(dir);
        Check(n == 1 && !System.IO.File.Exists(old), "ship files: one not used for 30 days is removed");
        Check(System.IO.File.Exists(recent) && System.IO.File.Exists(revived), "ship files: a recent one, and an old one taken up again, are kept");
        Check(System.IO.File.Exists(other) && System.IO.File.Exists(deep), "ship files: other file types and subfolders are left alone");
        Check(ShipFiles.Purge(System.IO.Path.Combine(dir, "missing")) == 0 && ShipFiles.Purge(null) == 0 && ShipFiles.Purge(dir, 0) == 0, "ship files: no folder or no limit removes nothing");
        // time away from the game doesn't count: ages are measured against the newest file, not today
        System.IO.File.Delete(recent); System.IO.File.Delete(revived);
        string daily = F("Daily.ini", 400), week = F("Week Before.ini", 407), stale = F("Stale.ini", 431);
        Check(ShipFiles.Purge(dir) == 1 && System.IO.File.Exists(daily) && System.IO.File.Exists(week) && !System.IO.File.Exists(stale),
            "ship files: after a long break only what was stale before it is removed");
        System.IO.File.Delete(week);
        Check(ShipFiles.Purge(dir) == 0 && System.IO.File.Exists(daily), "ship files: a lone file is never removed, however old");
        try { System.IO.Directory.Delete(dir, true); } catch { }
    }

    private static void SettingsFile()
    {
        string f = Path.Combine(Path.GetTempPath(), "routeplanner-settings-" + Guid.NewGuid().ToString("N") + ".ini");
        File.WriteAllText(f, "HudX=NaN\nHudY=Infinity\nHudSize=NaN\nApMaxSpeed=NaN\nApThrustPct=NaN\nPlanX=NaN\nPreviewSize=-Infinity\nFlightCues=False\n");
        var s = MapSettings.Load(f); var d = new MapSettings();
        Check(s.HudX == 0.5f && s.HudY == 0.05f && s.HudSize == 1f && s.Limits.MaxSpeed == 0 && s.Limits.ThrustPct == 100 && s.PlanX == -1 && s.PreviewSize == 1f && !s.FlightCues, "settings: NaN and infinity read as the defaults, the rest as written");
        s.HudX = 0.25f; s.Save(f);
        Check(MapSettings.Load(f).HudX == 0.25f && !File.Exists(f + ".tmp"), "settings: saved over the old file, no temporary file left");
        // held open by something that lets it be written but not swapped: still saved
        using (new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) { s.HudX = 0.75f; s.Save(f); }
        Check(MapSettings.Load(f).HudX == 0.75f && !File.Exists(f + ".tmp"), "settings: saved while another program reads the file");
        File.Delete(f);
        s.Save(f); Check(MapSettings.Load(f).HudX == 0.75f, "settings: a new file is made"); File.Delete(f);
        // a plan for the cues: the same flight, without the border and hazard search
        V3 a = SystemData.FindWorld("Earth").Pos + new V3(3e5, 0, 0), b = SystemData.FindWorld("Mars").Pos;
        var full = RoutePlan.Make("M", a, b, new V3(10, 500, -20), 20, 20000); var cue = RoutePlan.Make("M", a, b, new V3(10, 500, -20), 20, 20000, cue: true);
        Check(full.Crossings.Count > 0 && cue.Crossings.Count == 0 && cue.Hazards.Count == 0 && cue.Eta == full.Eta && cue.FlipAt == full.FlipAt && cue.CoastAt == full.CoastAt && cue.ExitSpeed == full.ExitSpeed && cue.ClosingSpeed == full.ClosingSpeed, "cue plan: the same burn plan, no border search");
        double Time(bool c) { var w = System.Diagnostics.Stopwatch.StartNew(); for (int k = 0; k < 2000; k++) RoutePlan.Make("M", a, b, V3.Zero, 20, 20000, cue: c); return w.Elapsed.TotalMilliseconds / 2000; }
        Time(false); Time(true); Console.WriteLine("plan: " + Time(false).ToString("0.0000") + " ms, for a cue " + Time(true).ToString("0.0000") + " ms");
    }

    /// <summary>The second screen's mouse and touch, a frame at a time, on a PanelUi button.</summary>
    private static void SecondPointer()
    {
        var f = new PointerFeed(); var ui = new PanelUi(); var c = new MeasureCanvas();
        var b = new Box(10, 10, 100, 30);
        bool Frame() { f.Step(); ui.Input(c, f.X, f.Y, f.Down, f.Pressed, f.Released); return ui.Button(b, "GO", 14, MapColor.White); }
        int Frames(int n) { int k = 0; for (int i = 0; i < n; i++) if (Frame()) k++; return k; }
        f.Add(PointerFeed.Kind.Down, 7, 50, 20); f.Add(PointerFeed.Kind.Up, 7, 50, 20);
        Check(Frames(5) == 1 && float.IsNaN(f.X) && !f.Busy, "second screen: a quick tap clicks once, then nothing stays lit");
        f.Add(PointerFeed.Kind.Down, 7, 50, 20); f.Add(PointerFeed.Kind.Lost, 7, 0, 0);
        Check(Frames(5) == 0, "second screen: a touch taken away clicks nothing");
        f.Add(PointerFeed.Kind.Down, 7, 200, 200); f.Add(PointerFeed.Kind.Down, 8, 50, 20); f.Add(PointerFeed.Kind.Up, 8, 50, 20); f.Add(PointerFeed.Kind.Up, 7, 200, 200);
        Check(Frames(6) == 0, "second screen: a second finger is ignored while the first is down");
        f.Add(PointerFeed.Kind.Move, PointerFeed.Mouse, 50, 20); f.Add(PointerFeed.Kind.Down, PointerFeed.Mouse, 50, 20); f.Add(PointerFeed.Kind.Up, PointerFeed.Mouse, 50, 20);
        Check(Frames(5) == 1 && f.X == 50, "second screen: a mouse click clicks once and the pointer stays");
        Check(ListPages.Of(7, 7, 0) == (0, 7, 0, 1) && ListPages.Of(9, 7, 0) == (0, 6, 0, 2) && ListPages.Of(9, 7, 1) == (6, 3, 1, 2) && ListPages.Of(9, 7, 5) == (6, 3, 1, 2)
            && ListPages.Of(0, 7, 3) == (0, 0, 0, 1) && ListPages.Of(3, 0, 2) == (2, 1, 2, 3), "second screen: a long plugin list is cut into pages that fit");
        double v = 0; f.Add(PointerFeed.Kind.Down, 3, 60, 100); f.Add(PointerFeed.Kind.Move, 3, 90, 100); f.Add(PointerFeed.Kind.Up, 3, 90, 100);
        for (int i = 0; i < 5; i++) { f.Step(); ui.Input(c, f.X, f.Y, f.Down, f.Pressed, f.Released); v = ui.Slider("s", new Box(10, 90, 100, 20), v, 0, 100, 1, MapColor.White); }
        Check(Math.Abs(v - 50) < 1.5 || Math.Abs(v - 80) < 1.5, "second screen: a finger moves a slider (" + v + ")");
        f.Add(PointerFeed.Kind.Down, 3, 50, 20); f.Drop();
        Check(!f.Busy && Frames(2) == 0, "second screen: dropped input does nothing");
        var sf = Path.Combine(Path.GetTempPath(), "rp-second-" + Guid.NewGuid().ToString("N") + ".ini");
        var d = new MapSettings();
        Check(!d.SecondPlan.On && !d.SecondInfo.On && d.SecondPlan.Monitor == "" && d.SecondInfo.Fill, "second screen: off by default");
        d.SecondShare = 45; d.SecondPlan.On = true; d.SecondPlan.Monitor = @"\\.\DISPLAY2"; d.SecondPlan.Last = @"\\.\DISPLAY3";
        d.SecondInfo.Monitor = @"\\.\DISPLAY3"; d.SecondInfo.Fill = false; d.SecondInfo.Place = "-900,40,600,500,0"; d.Save(sf);
        var r = MapSettings.Load(sf); File.Delete(sf);
        Check(r.SecondPlan.On && !r.SecondInfo.On && r.SecondShare == 45 && r.SecondPlan.Monitor == @"\\.\DISPLAY2" && r.SecondPlan.Last == @"\\.\DISPLAY3" && r.SecondPlan.Fill
            && r.SecondInfo.Monitor == @"\\.\DISPLAY3" && !r.SecondInfo.Fill && r.SecondInfo.Place == "-900,40,600,500,0", "second screen: each window's settings saved and read back");
    }

    private static int Main(string[] args)
    {
        string root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        string outDir = args.Length > 0 ? args[0] : Path.Combine(root, "previews");
        Directory.CreateDirectory(outDir);
        SystemData.SetKnownStations(TestStations()); // the plugin has none built in: these stand in for a player's GPS points

        ShipFilePurge();
        SettingsFile();
        {
            var pc = PadCombo.Parse("J05+J07");
            Check(pc.Display == "LB+View" && pc.Last == "J07" && pc.ToString() == "J05+J07" && PadCombo.Parse("lb+view").Equals(pc), "controller binding: LB+View reads and writes as J05+J07");
            Check(PadCombo.Parse("None").IsNone && PadCombo.Parse("J05+Nope").IsNone && PadCombo.Parse("").ToString() == "None", "controller binding: unbound, and what it can't read");
            var sf = Path.Combine(Path.GetTempPath(), "rp-pad-" + Guid.NewGuid().ToString("N") + ".ini");
            new MapSettings { PadCopy = "J06+J01" }.Save(sf); var sl = MapSettings.Load(sf); File.Delete(sf);
            Check(sl.PadCopy == "J06+J01" && sl.PadPlan == "J05+J07" && sl.PadSettings == "None", "controller binding: saved and read back, LB+View the default");
        }
        SecondPointer();
        Sectors();
        Burns();
        Crossings();
        Labels();
        Detours();
        Zones();
        SectorChanges();
        Fields();
        Tracker();
        Export();
        UserWaypoints();
        Limits();
        PanelInput();
        ThemeFromMap();
        StopCallSteady();
        PadFocus();
        Trajectories();
        StationChecks();
        Render(outDir, "");
        MapTheme.Current = MapTheme.Tachi;
        Render(outDir, "-hud");
        MapTheme.Current = MapTheme.Unn;
        Render(outDir, "-unn");
        MapTheme.Current = MapTheme.Belter;
        Render(outDir, "-belter");
        MapTheme.Current = MapTheme.Protogen;
        Render(outDir, "-protogen");
        MapTheme.Current = MapTheme.Opa;
        Render(outDir, "-opa");
        MapTheme.Current = MapTheme.Classic;
        Themes();
        Curves();
        LegLimits();
        Estimates();
        Prints(outDir);

        Console.WriteLine($"{checks - fails}/{checks} checks passed");
        return fails == 0 ? 0 : 1;
    }

    private static void Sectors()
    {
        Check(SystemData.SectorAt(SystemData.FindWorld("Earth").Pos).Dx == "DX4", "Earth is in DX4");
        Check(SystemData.SectorAt(new V3(8.5e6, 0, 0)).Dx == "DX6", "on the Belt's ring: DX6");
        Check(SystemData.SectorAt(new V3(8.5e6, 600e3, 0)).Dx == "DX1", "above the Belt's tube: DX1");
        Check(SystemData.SectorAt(V3.Zero).Dx == "DX1", "Sol: DX1");
        var beltSector = Array.Find(SystemData.Sectors, x => x.Dx == "DX6");
        Check(SystemData.Belt.Major == beltSector.Radius && SystemData.Belt.Minor == beltSector.HalfWidth, "Skylark's Belt torus matches DX6's sector");
        Check(SystemData.SectorAt(SystemData.Belt.Center + new V3(SystemData.Belt.Major, SystemData.Belt.Minor * 0.9, 0)).Dx == "DX6", "inside the Skylark tube: DX6");
        Check(SystemData.SectorAt(SystemData.FindWorld("Ceres").Pos).Dx == "DX5", "Ceres sphere wins over the Belt torus");
        foreach (var s in SystemData.Stations)
            Check(SystemData.SectorAt(s.Pos).Dx != "", "station " + s.Name + " has a sector");
        Check(SystemData.SectorAt(SystemData.Stations[3].Pos).Dx == "DX6", "Tycho Station is in the Belt");
    }

    private static void Burns()
    {
        // 1,000 km from rest at 10 m/s²: peak sqrt(a·d) = 3,162 m/s, 316 s each way, flip at half
        var r = RoutePlan.Make("t", V3.Zero, new V3(1e6, 0, 0), V3.Zero, 10);
        Check(Near(r.PeakSpeed, 3162.28, 0.5), "peak speed from rest " + r.PeakSpeed);
        Check(Near(r.Eta, 632.46, 0.5), "ETA from rest " + r.Eta);
        Check(Near(r.FlipAt, 5e5, 1), "flip halfway from rest " + r.FlipAt);
        Check(Near(r.AlongAt(r.Eta), 1e6, 1) && Near(r.AlongAt(r.BurnTime), r.FlipAt, 1), "AlongAt follows the plan");

        // already closing at 1 km/s: more to brake, so the flip comes before half; (vp² − u²)/2a + vp²/2a = d
        r = RoutePlan.Make("t", V3.Zero, new V3(1e6, 0, 0), new V3(1000, 0, 0), 10);
        Check(r.FlipAt < 5e5 && Near((r.PeakSpeed * r.PeakSpeed - 1e6) / 20 + r.PeakSpeed * r.PeakSpeed / 20, 1e6, 1), "closing: flip before half, distances add up " + r.FlipAt);

        // long haul at 200 m/s²: sqrt(a·d) = 63 km/s, so capped at 50 km/s with a coast
        r = RoutePlan.Make("t", V3.Zero, new V3(2e7, 0, 0), V3.Zero, 200);
        Check(Near(r.PeakSpeed, 50000, 1e-6) && r.CoastTime > 0, "long haul coasts at 50 km/s");
        Check(Near(r.CoastAt, 6.25e6, 1) && Near(r.FlipAt, 1.375e7, 1), "coast and flip points");
        Check(Near(r.Eta, 250 + 150 + 250, 0.5), "long haul ETA = 2 burns + cruise " + r.Eta);
        Check(Near(r.AlongAt(400), 1.375e7, 1) && Near(r.AlongAt(r.Eta), 2e7, 1), "AlongAt through the coast");

        // too fast to stop
        r = RoutePlan.Make("t", V3.Zero, new V3(1e5, 0, 0), new V3(5000, 0, 0), 10);
        Check(r.TooFastToStop, "5 km/s into 100 km at 10 m/s² overshoots");

        // moving away first
        r = RoutePlan.Make("t", V3.Zero, new V3(1e6, 0, 0), new V3(-1000, 0, 0), 10);
        var still = RoutePlan.Make("t", V3.Zero, new V3(1e6, 0, 0), V3.Zero, 10);
        Check(r.Eta > still.Eta + 100, "moving away costs a turnaround");

        // unknown acceleration: ETA from closing speed only
        r = RoutePlan.Make("t", V3.Zero, new V3(1e6, 0, 0), new V3(1000, 0, 0), 0);
        Check(!r.HasBurnPlan && Near(r.Eta, 1000, 0.01), "no accel: d / v");
        r = RoutePlan.Make("t", V3.Zero, new V3(1e6, 0, 0), new V3(0, 0, 100), 0);
        Check(double.IsNaN(r.Eta) && Near(r.LateralSpeed, 100, 1e-6), "no accel and not closing: no ETA, drift shown");
    }

    private static void Crossings()
    {
        var earth = SystemData.FindWorld("Earth").Pos; var mars = SystemData.FindWorld("Mars").Pos;
        var r = RoutePlan.Make("Mars", earth + new V3(0, 300e3, 0), mars + new V3(0, 200e3, 0), V3.Zero, 10);
        Check(r.Crossings.Count >= 2 && r.Crossings[0].From.Dx == "DX4" && r.Crossings[r.Crossings.Count - 1].To.Dx == "DX2",
              "Earth to Mars: leaves DX4, arrives DX2 (" + string.Join(",", r.Crossings.ConvertAll(x => x.To.Dx)) + ")");
        Check(Near(V3.Distance(r.Crossings[0].Pos, SystemData.Sectors[2].Center), 750e3, 2000), "the DX4 border is found at its radius");

        // straight through Earth from one side of its sector to the other
        var through = RoutePlan.Make("x", earth + new V3(-600e3, 0, 0), earth + new V3(600e3, 0, 0), V3.Zero, 10);
        Check(through.Hazards.Exists(h => h.World.Name == "Earth" && h.Blocked), "a line through Earth is blocked");
        var toEarth = RoutePlan.Make("x", earth + new V3(-600e3, 0, 0), earth + new V3(0, 0, 150e3), V3.Zero, 10);
        Check(!toEarth.Hazards.Exists(h => h.World.Name == "Earth"), "flying to Earth isn't a hazard of Earth");
        var tycho = RoutePlan.Make("Tycho", earth, SystemData.Stations[3].Pos, V3.Zero, 10);
        Check(tycho.StationAtTarget?.Name == "Tycho Station" && tycho.TargetSector.Dx == "DX6", "Tycho: station and Belt sector at the end");
    }

    private static void Labels()
    {
        Check(Fmt.Dist(850) == "850 m" && Fmt.Dist(12400) == "12.4 km" && Fmt.Dist(1250e3) == "1,250 km" && Fmt.Dist(12.5e6) == "12.50 Mm", "distance text");
        Check(Fmt.Time(45) == "45 s" && Fmt.Time(725) == "12 m 05 s" && Fmt.Time(11520) == "3 h 12 m", "time text");
        Check(Fmt.Speed(950) == "950 m/s" && Fmt.Speed(50000) == "50.00 km/s", "speed text");
    }

    private static bool Clear(RoutePath p)
    {
        foreach (var l in p.Legs) if (l.Hazards.Count > 0) return false;
        return true;
    }

    /// <summary>The nearest the flown line start → waypoints → end comes to w's centre.</summary>
    private static double LowestOver(V3 start, List<Waypoint> wps, V3 end, SystemData.World w)
    {
        var pts = new List<V3> { start }; foreach (var p in wps) pts.Add(p.Pos); pts.Add(end);
        double min = double.MaxValue;
        for (int i = 0; i + 1 < pts.Count; i++) min = Math.Min(min, V3.SegmentDistance(pts[i], pts[i + 1], w.Pos, out _));
        return min;
    }

    private static string Km(double m) => (m / 1000).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " km";

    /// <summary>Nearest a route (start, points, end) comes to the Belt's tube centreline (sampled).</summary>
    private static double BeltLowest(V3 start, List<Waypoint> wps, V3 end)
    {
        var pts = new List<V3> { start }; foreach (var p in wps) pts.Add(p.Pos); pts.Add(end);
        double min = double.MaxValue;
        for (int i = 0; i + 1 < pts.Count; i++)
            for (int k = 0; k <= 2000; k++) min = Math.Min(min, SystemData.BeltDistance(pts[i] + (pts[i + 1] - pts[i]) * (k / 2000.0)));
        return min;
    }

    private static double RouteLength(V3 start, List<Waypoint> wps, V3 end)
    {
        double len = 0; V3 a = start;
        foreach (var p in wps) { len += V3.Distance(a, p.Pos); a = p.Pos; }
        return len + V3.Distance(a, end);
    }

    /// <summary>Territories hostile to you (made-up places and sizes): gone round, left the short way, and said when they can't be.</summary>
    private static void Zones()
    {
        var c = new V3(3000e3, 5000e3, 0); // open space, far over the ecliptic
        SystemData.World Z(string tag, V3 at, double r) => HostileZones.Build(new[] { (tag, at, r) })[0];
        var zone = Z("ABC", c, 400e3);
        var one = new List<SystemData.World> { zone };
        V3 a = c + new V3(-1500e3, 30e3, 0), b = c + new V3(1500e3, 0, 20e3);
        double In(V3 from, List<Waypoint> w, V3 to, SystemData.World z) { double n = 0; var p = from; foreach (var q in w) { n += HostileZones.Inside(z, p, q.Pos); p = q.Pos; } return n + HostileZones.Inside(z, p, to); }
        Check(zone.Name == "ABC zone" && zone.IsZone && zone.IsObstacle && !zone.IsStation, "zone: named by its faction");
        Check(Math.Abs(HostileZones.Inside(zone, a, c) - 400e3) < 1 && Math.Abs(HostileZones.Inside(zone, a, b) - 800e3) < 2e3 && HostileZones.Inside(zone, a, a + new V3(0, 1e6, 0)) == 0, "zone: how much of a line is in it");
        foreach (bool more in new[] { false, true })
        {
            string opt = more ? " (fields and sectors too)" : "";
            var round = DetourPlanner.Plan(a, b, "B", obstacles: one, fields: more, sectors: more);
            Check(round.Count > 0 && In(a, round, b, zone) == 0 && RouteLength(a, round, b) < V3.Distance(a, b) * 1.15, "zone in the way: gone round" + opt);
            Check(In(a, DetourPlanner.Plan(a, c + new V3(0, 100e3, 0), "C", obstacles: one, fields: more, sectors: more), c, zone) > 0
                  && DetourPlanner.Plan(a, c + new V3(-100e3, 0, 0), "C", obstacles: one).Count == 0, "destination in the zone: flown into" + opt);
            // inside near one edge, the way on right across it: out by the near edge, then round
            var deep = c + new V3(-300e3, 0, 0);
            var leave = DetourPlanner.Plan(deep, b, "B", obstacles: one, fields: more, sectors: more);
            Check(leave.Count >= 2 && leave[0].Around == zone && In(deep, leave, b, zone) < 101e3, "starting in the zone: out the short way (" + Km(In(deep, leave, b, zone)) + "), then round it" + opt);
            Check(DetourPlanner.Plan(deep, a, "A", obstacles: one, fields: more, sectors: more).Count == 0, "starting in the zone, way on is the short way out: straight" + opt);
        }
        // a high-security zone in a low-security one, and two that overlap: never into either
        var pair = HostileZones.Build(new[] { ("ABC", c, 400e3), ("ABC", c, 150e3) });
        Check(pair[0].Name != pair[1].Name, "two zones of one faction: names of their own");
        var nested = DetourPlanner.Plan(a, b, "B", obstacles: pair);
        Check(nested.Count > 0 && pair.TrueForAll(z => In(a, nested, b, z) == 0), "zone in a zone: gone round both");
        V3 mid = c + new V3(0, 275e3, 0); // between the inner and the outer edge
        var toMid = DetourPlanner.Plan(c + new V3(0, -1500e3, 0), mid, "M", obstacles: pair);
        var inner = pair.Find(z => z.Radius < 200e3);
        Check(toMid.Count > 0 && In(c + new V3(0, -1500e3, 0), toMid, mid, inner) == 0, "destination in the outer zone: still round the inner one");
        var lap = HostileZones.Build(new[] { ("ABC", c, 400e3), ("DEF", c + new V3(100e3, 550e3, 0), 350e3) });
        for (int k = 0; k < 12; k++)
        {
            V3 d = new V3(Math.Cos(k * Math.PI / 6), Math.Sin(k * Math.PI / 6), 0.1) * 2000e3;
            var w = DetourPlanner.Plan(c - d, c + d, "B", obstacles: lap);
            Check(lap.TrueForAll(z => In(c - d, w, c + d, z) == 0), "overlapping zones: neither entered (" + k * 30 + " deg)");
        }
        // round a world with stations in it: the world isn't gone round on its own inside the zone, and stays clear when the way starts in there
        var mars = SystemData.FindWorld("Mars");
        var mz = Z("ABC", mars.Pos + new V3(50e3, 0, 0), 700e3);
        Check(mz.Name == "ABC zone (Mars)", "zone: named by the world it is at");
        var stn = SystemData.Obstacle("Made-up Station", mars.Pos + new V3(0, 300e3, 0), 8000, station: true);
        var there = new List<SystemData.World> { mz, stn };
        V3 ma = mars.Pos + new V3(-1500e3, 20e3, 0), mb = mars.Pos + new V3(1500e3, 0, 0);
        var past = DetourPlanner.Plan(ma, mb, "B", obstacles: there);
        Check(past.Count > 0 && In(ma, past, mb, mz) == 0 && past.TrueForAll(w => w.Around == mz), "zone round a world: one detour, outside it");
        var low = mars.Pos + new V3(-mars.Radius - 200e3, 0, 0);
        var up = DetourPlanner.Plan(low, mb, "B", obstacles: there);
        Check(up.Count >= 2 && LowestOver(low, up, mb, mars) > DetourPlanner.Top(mars) && In(low, up, mb, mz) < 700e3, "starting over the world in the zone: clear of the world, out the near side (" + Km(In(low, up, mb, mz)) + ")");
        var ground = mars.Pos + new V3(0, 0, -mars.Radius - 50);
        var off = DetourPlanner.Plan(ground, mars.Pos + new V3(0, 0, 2000e3), "B", obstacles: there);
        double lowest = double.MaxValue; for (int i = 1; i <= off.Count; i++) lowest = Math.Min(lowest, V3.SegmentDistance(off[i - 1].Pos, i < off.Count ? off[i].Pos : mars.Pos + new V3(0, 0, 2000e3), mars.Pos, out _));
        Check(off.Count >= 2 && lowest > DetourPlanner.Top(mars) && In(ground, off, mars.Pos + new V3(0, 0, 2000e3), mz) < 760e3, "taking off in the zone: up, out and round");
        var ign = DetourPlanner.Plan(ma, mb, "B", obstacles: there, ignore: new HashSet<string> { mz.Name });
        Check(!ign.Exists(w => w.Around == mz) && LowestOver(ma, ign, mb, mars) > DetourPlanner.Top(mars), "its detour removed: through the zone, still round the world");
        // any way round random zones, worlds and fields ends without a hang, and never through a world
        var rnd = new Random(7); int bad = 0, crossed = 0, slow = 0; var sw = new System.Diagnostics.Stopwatch();
        for (int k = 0; k < 150; k++)
        {
            V3 R(double s) => new V3((rnd.NextDouble() - 0.5) * s, (rnd.NextDouble() - 0.5) * s * 0.2, (rnd.NextDouble() - 0.5) * s);
            var zs = new List<(string, V3, double)>();
            foreach (var name in new[] { "Mars", "Earth", "Ceres", "Venus", "Jupiter" }) { var w = SystemData.FindWorld(name); zs.Add(("ABC", w.Pos + R(200e3), w.Radius * 1.1 + 100e3 + rnd.NextDouble() * 500e3)); }
            var zl = HostileZones.Build(zs);
            V3 f = R(30000e3), g = R(30000e3);
            if (SystemData.Worlds.Any(w => V3.Distance(w.Pos, f) < w.Radius * 1.3 || V3.Distance(w.Pos, g) < w.Radius * 1.3)) continue;
            sw.Restart();
            var way = DetourPlanner.Plan(f, g, "R", obstacles: zl, fields: k % 2 == 0, sectors: k % 4 == 0);
            if (sw.ElapsedMilliseconds > 200) slow++;
            foreach (var w in SystemData.Worlds) if (!w.IsStar && LowestOver(f, way, g, w) < w.Radius) bad++;
            foreach (var z in zl) if (!HostileZones.In(z, f) && !HostileZones.In(z, g) && In(f, way, g, z) > 1000) crossed++;
        }
        Check(bad == 0, "random zones: no route through a world (" + bad + ")");
        Check(crossed == 0, "random zones: none entered that could be gone round (" + crossed + ")");
        Check(slow == 0, "random zones: planned at once (" + slow + " over 0.2 s)");

        // the tracker, the Route Plan's rows, the copied list and the setting
        var t = new RouteTracker { Avoid = true, Zones = one };
        t.Update("B", b, true, a, V3.Zero, 10, 0);
        Check(t.Waypoints.Exists(w => w.Around == zone) && HostileZones.On(t.Path, t.Zones).Count == 0 && !RoutePrint.GpsList(t.Path).Contains("Hostile"), "tracker: goes round the zone, nothing to warn of");
        Check(PlanPanel.InfoRows(t.Path, null).Exists(r => r.Label == "Avoids" && r.Value.Contains("ABC zone")), "route plan: the zone is among what it avoids");
        var gone = new List<SystemData.World>();
        Check(HostileZones.Outdated(t.Path, gone, t.Skipped) && !HostileZones.Outdated(t.Path, one, t.Skipped), "zones changed: planned again when the zone it goes round is gone");
        t.RemoveDetour(0); t.Update("B", b, true, a, V3.Zero, 10, 0);
        Check(HostileZones.On(t.Path, t.Zones).Count == 1 && !HostileZones.Outdated(t.Path, one, t.Skipped), "detour removed: said, not planned again");
        var off2 = new RouteTracker { Avoid = true, Zones = one, AvoidZones = false };
        off2.Update("B", b, true, a, V3.Zero, 10, 0);
        Check(off2.Waypoints.Count == 0 && PlanPanel.InfoRows(off2.Path, null).Exists(r => r.Label == "HOSTILE" && r.Value.StartsWith("goes through")), "option off: straight through, and said");
        var into = new RouteTracker { Avoid = true, Zones = one, Curved = true };
        into.Update("C", c, true, a, V3.Zero, 10, 0);
        Check(PlanPanel.InfoRows(into.Path, null).Exists(r => r.Label == "HOSTILE" && r.Value.StartsWith("destination is inside ABC zone")) && !HostileZones.Outdated(into.Path, one, into.Skipped), "destination in the zone: said in the Route Plan");
        string list = RoutePrint.GpsList(into.Path);
        Check(list.Contains("# Hostile zone: destination is inside ABC zone") && FlightList.Parse(list).Error == null, "destination in the zone: said in the copied list, which still reads");
        var late = new RouteTracker { Avoid = true };
        late.Update("B", b, true, a, V3.Zero, 10, 0);
        Check(HostileZones.Outdated(late.Path, one, late.Skipped), "a zone turns up on the way: planned again");
        var sorted = HostileZones.Build(new[] { ("B", c, 1e5), ("A", c, 2e5) });
        Check(HostileZones.Same(sorted, HostileZones.Build(new[] { ("A", c, 2e5), ("B", c, 1e5) })) && !HostileZones.Same(sorted, one) && HostileZones.Build(new[] { ("A", c, 0d), ("A", c, double.NaN) }).Count == 0, "the same zones in another order: no change");
    }

    private static void Fields()
    {
        var earth = SystemData.FindWorld("Earth"); var jupiter = SystemData.FindWorld("Jupiter");
        V3 from = earth.Pos + new V3(1000e3, 0, 0), to = jupiter.Pos + new V3(0, 0, 3000e3);
        double m = SystemData.Belt.Minor + DetourPlanner.FieldGap;
        var plain = DetourPlanner.Plan(from, to, "J");
        var keep = DetourPlanner.Plan(from, to, "J", fields: true);
        double inPlain = BeltLowest(from, plain, to), inKeep = BeltLowest(from, keep, to);
        Check(inPlain < SystemData.Belt.Minor, "belt: without the option, Earth to Jupiter goes through the Belt (" + Km(inPlain) + " from its middle)");
        Check(inKeep >= SystemData.Belt.Minor + DetourPlanner.FieldGap * 0.9 && keep.Exists(w => w.Around == SystemData.BeltField),
              "belt: with it, over or under the tube (" + Km(inKeep - SystemData.Belt.Minor) + " outside, " + keep.Count + " points)");
        double extra = RouteLength(from, keep, to) - RouteLength(from, plain, to);
        Check(extra < 600e3, "belt: going over it costs little (" + Km(extra) + " more)");
        // in the plane, straight across: over (or under) the tube
        V3 inner = new V3(6000e3, 0, 0), outer = new V3(11000e3, 0, 0);
        var flatCross = DetourPlanner.Plan(inner, outer, "O", fields: true);
        Check(BeltLowest(inner, flatCross, outer) >= m * 0.9 && flatCross.Count >= 1, "belt: a crossing in its plane goes over it (" + flatCross.Count + " points)");
        // starting in the Belt (Tycho Station): straight out of it, and not through it again
        var tycho = Array.Find(SystemData.Stations, x => x.Name == "Tycho Station");
        var fromTycho = DetourPlanner.Plan(tycho.Pos + new V3(0, 0, 10e3), to, "J", fields: true);
        V3 tyFrom = tycho.Pos + new V3(0, 0, 10e3);
        int tyBelt = Crossed(tyFrom, fromTycho, to).Count(s => s.Name == "The Belt"), tyOld = Crossed(tyFrom, DetourPlanner.Plan(tyFrom, to, "J"), to).Count(s => s.Name == "The Belt");
        double tyMore = RouteLength(tyFrom, fromTycho, to) / V3.Distance(tyFrom, to);
        Check(tyBelt == 0 && tyMore < 1.15, "belt: starting in it, left and not entered again (" + tyOld + " -> " + tyBelt + " times, " + tyMore.ToString("0.00") + "x the way)");
        // through the Trojans: round the field's sphere
        var tro = Array.Find(SystemData.Fields, f => f.Name == "Trojans");
        V3 ta = tro.Pos + new V3(-4000e3, 0, 0), tb = tro.Pos + new V3(4000e3, 0, 0);
        var round = DetourPlanner.Plan(ta, tb, "T", fields: true);
        double trLow = LowestOver(ta, round, tb, tro);
        Check(trLow >= tro.Radius + DetourPlanner.FieldGap - 1 && trLow < tro.Radius + DetourPlanner.FieldGap * 4, "trojans: gone round (" + Km(trLow - tro.Radius) + " outside)");
        Check(DetourPlanner.Plan(ta, tb, "T").Count == 0, "trojans: without the option, straight through");
        // to a station in the Greeks: flown into
        var achilles = Array.Find(SystemData.Stations, x => x.Name == "Achilles Station");
        var toGreek = DetourPlanner.Plan(achilles.Pos + new V3(0, 0, 4000e3), achilles.Pos, "A", fields: true);
        Check(!toGreek.Exists(w => w.Around != null && w.Around.Name == "Greeks"), "greeks: flying to a station in them, not gone round");
        // to a point in the Belt on its far side, or from one: not through the near side, and only its own stretch
        var hyg = SystemData.FindWorld("Hygeia").Pos + new V3(0, 20e3, 0); var sat = SystemData.FindWorld("Saturn").Pos + new V3(0, 0, -2600e3);
        foreach (bool home in new[] { false, true })
        {
            V3 fa = home ? hyg : sat, fb = home ? sat : hyg;
            int before = Crossed(fa, DetourPlanner.Plan(fa, fb, "H"), fb).Count(s => s.Name == "The Belt"), after = Crossed(fa, DetourPlanner.Plan(fa, fb, "H", fields: true), fb).Count(s => s.Name == "The Belt");
            Check(before == (home ? 1 : 2) && after == (home ? 0 : 1), "belt: " + (home ? "from" : "to") + " a world on its far side, the near side is gone round (entered " + before + " -> " + after + " times)");
        }
        SectorChanges();
        Zones();
        // a removed detour (Shift+right-click) stays removed
        var ign = DetourPlanner.Plan(from, to, "J", ignore: new HashSet<string> { "The Belt" }, fields: true);
        Check(!ign.Exists(w => w.Around == SystemData.BeltField), "belt: its detour removed, flown through");
    }

    /// <summary>The sectors a route enters, in order (not the one it starts in).</summary>
    private static List<SystemData.Sector> Crossed(V3 start, List<Waypoint> wps, V3 end)
    {
        var r = new List<SystemData.Sector>(); var last = SystemData.SectorAt(start); V3 a = start;
        for (int i = 0; i <= wps.Count; i++)
        {
            V3 b = i < wps.Count ? wps[i].Pos : end; int n = (int)Math.Max(50, V3.Distance(a, b) / 10e3);
            for (int k = 1; k <= n; k++) { var s = SystemData.SectorAt(a + (b - a) * ((double)k / n)); if (s != last) { r.Add(s); last = s; } }
            a = b;
        }
        return r;
    }

    /// <summary>Trips between random places in every sector: no sector entered that the trip doesn't start or end in.</summary>
    private static void SectorChanges()
    {
        var rnd = new Random(7); double worst = 0, slow = 0, extra = 0; int bad = 0, trips = 0, most = 0, plain = 0, into = 0; string first = "";
        V3 Dir() { while (true) { var v = new V3(rnd.NextDouble() * 2 - 1, rnd.NextDouble() * 2 - 1, rnd.NextDouble() * 2 - 1); if (v.Length < 1 && v.Length > 0.1) return v; } }
        V3 Place()
        {
            var s = SystemData.Sectors[rnd.Next(SystemData.Sectors.Length)];
            while (true)
            {
                double an = rnd.NextDouble() * 2 * Math.PI;
                V3 p = s.Shape == SystemData.SectorShape.Sphere ? s.Center + Dir() * (s.Radius * 0.9)
                    : s.Shape == SystemData.SectorShape.Torus ? new V3(Math.Cos(an), 0, Math.Sin(an)) * 8500e3 + Dir() * 440e3
                    : new V3(Math.Cos(an), 0, Math.Sin(an)) * (1500e3 + rnd.NextDouble() * 18000e3) + new V3(0, (rnd.NextDouble() - 0.5) * 2000e3, 0);
                if (SystemData.SectorAt(p) == s && Array.TrueForAll(SystemData.RouteWorlds, w => V3.Distance(p, w.Pos) > w.Radius * 1.15 + 20e3)) return p;
            }
        }
        var sw = new System.Diagnostics.Stopwatch();
        for (int i = 0; i < 1000; i++)
        {
            V3 a = Place(), b = Place(); if (V3.Distance(a, b) < 100e3) continue;
            trips++;
            plain += Crossed(a, DetourPlanner.Plan(a, b, "T"), b).Count;
            sw.Restart(); var w = DetourPlanner.Plan(a, b, "T", fields: true, sectors: true); double ms = sw.Elapsed.TotalMilliseconds;
            if (i > 5) slow = Math.Max(slow, ms);
            var c = Crossed(a, w, b); into += c.Count; most = Math.Max(most, w.Count);
            var ok = new[] { SystemData.SectorAt(a), SystemData.SectorAt(b), SystemData.Sectors[SystemData.Sectors.Length - 1] };
            var odd = c.FindAll(s => Array.IndexOf(ok, s) < 0); bool again = c.Count > (ok[0] != ok[2] ? 1 : 0) + (ok[1] != ok[2] ? 1 : 0);
            if (odd.Count > 0 || again) { bad++; if (bad <= 6) first += "\n          " + ok[0].Name + " " + a + " -> " + ok[1].Name + " " + b + ": " + string.Join(", ", c.ConvertAll(s => s.Name)) + " (" + w.Count + " points)" + string.Concat(w.ConvertAll(q => " | " + (q.Around == null ? "-" : q.Around.Name) + q.Pos)); }
            double more = RouteLength(a, w, b) / V3.Distance(a, b); worst = Math.Max(worst, more); extra += more - 1;
        }
        Check(bad == 0, "sectors: " + trips + " trips, " + bad + " with a needless sector change; " + plain + " changes -> " + into + ", " + (extra / trips * 100).ToString("0") + "% longer on average (worst " + worst.ToString("0.0") + "x), " + most + " points at most, slowest plan " + slow.ToString("0.0") + " ms" + first);
    }

    private static void Detours()
    {
        var earth = SystemData.FindWorld("Earth");
        // straight through Earth (radius 100 km): one bend over its side, every leg clear by 100 km
        var a = earth.Pos + new V3(-600e3, 0, 0); var b = earth.Pos + new V3(600e3, 0, 0);
        var wps = DetourPlanner.Plan(a, b, "B");
        Check(wps.Count >= 1 && wps.TrueForAll(w => w.Around == earth), "through Earth: detours round Earth " + wps.Count);
        var close = DetourPlanner.Plan(earth.Pos + new V3(-300e3, 0, 0), earth.Pos + new V3(300e3, 0, 0), "B");
        Check(close.Count == 2 && Clear(RoutePath.Make("B", earth.Pos + new V3(-300e3, 0, 0), earth.Pos + new V3(300e3, 0, 0), V3.Zero, 10, 50000, close, 0)), "close in: two bends (max 60 degrees each), clear " + close.Count);
        var path = RoutePath.Make("B", a, b, V3.Zero, 10, 50000, wps, 0);
        Check(Clear(path), "detoured legs keep 100 km clear");
        Check(path.Distance > 1.2e6 && path.Distance < 1.4e6, "detour adds a sensible distance " + path.Distance);
        foreach (var w in wps) Check(V3.Distance(w.Pos, earth.Pos) > earth.Radius + 100e3, "detour point outside the clearance");
        // a grazing pass (50 km over the surface) bends only a little
        var g1 = earth.Pos + new V3(-800e3, 150e3, 0); var g2 = earth.Pos + new V3(800e3, 150e3, 0);
        var graze = DetourPlanner.Plan(g1, g2, "G");
        Check(graze.Count == 1 && Clear(RoutePath.Make("G", g1, g2, V3.Zero, 10, 50000, graze, 0)), "grazing pass: one waypoint " + graze.Count);
        // already clear: nothing
        Check(DetourPlanner.Plan(earth.Pos + new V3(-800e3, 400e3, 0), earth.Pos + new V3(800e3, 400e3, 0), "C").Count == 0, "clear line: no detour");
        // flying to Earth or leaving it: never avoided
        Check(DetourPlanner.Plan(earth.Pos + new V3(-600e3, 0, 0), earth.Pos + new V3(0, 0, 130e3), "E").Count == 0, "flying to Earth: no detour");
        var sol = SystemData.Worlds[0];
        var acrossSol = DetourPlanner.Plan(sol.Pos + new V3(-1.5e6, 30e3, 0), sol.Pos + new V3(1.5e6, -20e3, 0), "X");
        double solLow = LowestOver(sol.Pos + new V3(-1.5e6, 30e3, 0), acrossSol, sol.Pos + new V3(1.5e6, -20e3, 0), sol);
        Check(sol.IsStar && acrossSol.Exists(w => w.Around == SystemData.SolZone) && solLow >= SystemData.SolNoFly - 1 && solLow < SystemData.SolNoFly * 1.3,
              "Sol: gone round outside its 800 km no-fly sphere (" + Km(solLow) + " from its centre)");
        var inSol = sol.Pos + new V3(20e3, 20e3, 20e3); var pastSol = sol.Pos + new V3(-3e6, 0, 0);
        var outSol = DetourPlanner.Plan(inSol, pastSol, "X");
        Check(outSol.Count >= 1 && V3.Distance(outSol[0].Pos, sol.Pos) >= SystemData.SolNoFly - 1
              && LowestOver(outSol[0].Pos, outSol.GetRange(1, outSol.Count - 1), pastSol, sol) >= SystemData.SolNoFly - 1,
              "starting inside Sol's no-fly: out first, then round it (" + outSol.Count + " points)");
        var solBase = SystemData.Obstacle("Base", inSol + new V3(300, 0, 0), 500);
        var fromBase = DetourPlanner.Plan(inSol, pastSol, "X", 100e3, new List<SystemData.World> { solBase });
        Check(fromBase.Count >= 2 && fromBase[0].Around == solBase && fromBase[1].Around == SystemData.SolZone,
              "base inside Sol's no-fly: out of the base, then out of Sol (" + string.Join(", ", fromBase.ConvertAll(w => w.Around?.Name)) + ")");
        Check(DetourPlanner.Plan(sol.Pos + new V3(0, 0, 3e6), sol.Pos + new V3(0, 0, 100e3), "Sol").TrueForAll(w => w.Around != SystemData.SolZone), "flying to Sol: not gone round");
        var solStop = RouteExport.StopNear(sol.Pos + new V3(0, 0, 3e6), sol.Pos, 100e3, out var solWhy);
        Check(solWhy == "sol" && Near(V3.Distance(solStop, sol.Pos), SystemData.SolNoFly, 1) && solStop.Z > sol.Pos.Z, "a route to Sol stops at 800 km, your side");
        var venus = Array.Find(SystemData.Worlds, w => w.Name == "Venus");
        var acrossVenus = DetourPlanner.Plan(venus.Pos + new V3(-1.5e6, 0, 0), venus.Pos + new V3(1.5e6, 0, 0), "X");
        double venusLow = LowestOver(venus.Pos + new V3(-1.5e6, 0, 0), acrossVenus, venus.Pos + new V3(1.5e6, 0, 0), venus);
        Check(!venus.IsStar && venusLow >= venus.Radius + 100e3 - 1 && venusLow < venus.Radius + 150e3, "planets: still the usual clearance (" + Km(venusLow - venus.Radius) + " above Venus)");
        // starting close to a world (inside the clearance) used to skip it: the line went straight through
        double R = earth.Radius;
        var lowStart = earth.Pos + new V3(-150e3, 0, 0); var farSide = earth.Pos + new V3(600e3, 0, 0); // 50 km up, target behind Earth
        var low = DetourPlanner.Plan(lowStart, farSide, "F");
        Check(low.Count >= 1 && LowestOver(lowStart, low, farSide, earth) >= R + 40e3 - 1, "low orbit: goes round near its own height, not through (" + Km(LowestOver(lowStart, low, farSide, earth) - R) + " up)");
        Check(RoutePath.Make("F", lowStart, farSide, V3.Zero, 10, 50000, null, 0).First.Hazards.Exists(h => h.World == earth && h.Blocked), "low orbit: the straight line is flagged THROUGH EARTH");
        Check(!RoutePath.Make("F", lowStart, farSide, V3.Zero, 10, 50000, low, 0).Legs.Exists(l => l.Hazards.Exists(h => h.Blocked)), "low orbit: the detoured legs aren't flagged through anything");
        var band = earth.Pos + new V3(-205e3, 0, 0); // 105 km up: the corners at 1.15 x clearance were above the ship
        var bandWps = DetourPlanner.Plan(band, farSide, "F");
        Check(bandWps.Count >= 1 && LowestOver(band, bandWps, farSide, earth) >= R + 80e3, "105 km up: goes round (" + Km(LowestOver(band, bandWps, farSide, earth) - R) + " up)");
        // on the ground: climb first, then round
        var ground = earth.Pos + new V3(-102e3, 0, 0);
        var up = DetourPlanner.Plan(ground, farSide, "F");
        Check(up.Count >= 2 && Math.Abs(V3.Distance(up[0].Pos, earth.Pos) - (R + 100e3)) < 1 && V3.Distance(up[0].Pos, earth.Pos + new V3(-200e3, 0, 0)) < 1, "take-off: climbs straight up to the clearance first");
        Check(LowestOver(up[0].Pos, up.GetRange(1, up.Count - 1), farSide, earth) >= R + 80e3, "take-off: then round, clear");
        // taking off for somewhere off to the side: the climb leans toward it and meets the way on at a tangent,
        // skimming the clearance instead of going straight up and then round with room to spare
        {
            var side = earth.Pos + new V3(300e3, 0, 600e3); // past the horizon, off to the side
            var lean = DetourPlanner.Plan(ground, side, "S");
            // (first straight up over the hills, then the climb)
            int ci = lean.FindIndex(q => Math.Abs(V3.Distance(q.Pos, earth.Pos) - (R + 100e3)) < 1);
            double leanDeg = ci >= 0 ? Math.Acos((lean[ci].Pos - earth.Pos).Normalized.Dot((ground - earth.Pos).Normalized)) * 180 / Math.PI : 0;
            Check(ci >= 0 && leanDeg > 5 && (lean[ci].Pos - ground).Normalized.Dot((side - ground).Normalized) > 0,
                  "take-off to the side: climbs leaning toward it (" + leanDeg.ToString("0") + " deg round), to the clearance");
            double lowLean = ci < 0 ? 0 : LowestOver(lean[ci].Pos, lean.GetRange(ci + 1, lean.Count - ci - 1), side, earth);
            Check(lowLean >= R + 80e3 && lowLean < R + 116e3, "take-off to the side: then skims the clearance (" + Km(lowLean - R) + " up)");
        }
        // a known gravity well: worlds are gone round about 5 km outside it, not by the clearance setting
        {
            double wasWell = earth.Well;
            earth.Well = R * 1.6;
            var across = DetourPlanner.Plan(earth.Pos + new V3(-900e3, 0, 0), earth.Pos + new V3(900e3, 0, 0), "X");
            double lowW = LowestOver(earth.Pos + new V3(-900e3, 0, 0), across, earth.Pos + new V3(900e3, 0, 0), earth);
            double corner = 0; foreach (var wp in across) corner = Math.Max(corner, V3.Distance(wp.Pos, earth.Pos));
            Check(across.Count >= 1 && lowW >= earth.Well && lowW <= earth.Well + DetourPlanner.WellGap * 1.2,
                  "gravity well: the route stays outside it (" + Km(lowW - earth.Well) + " outside)");
            Check(across.Count >= 1 && corner < earth.Well + DetourPlanner.WellGap * 2, "gravity well: corners a few km outside it (" + Km(corner - earth.Well) + ")");
            var wellUp = DetourPlanner.Plan(ground, farSide, "F");
            Check(wellUp.Count >= 2 && Math.Abs(V3.Distance(wellUp[0].Pos, earth.Pos) - (earth.Well + DetourPlanner.WellGap)) < 1, "gravity well: take-off climbs to 5 km outside it");
            earth.Well = wasWell;
        }
        // the ship's thrust against the world's gravity (1.5x margin): as low as 10 km over the hills when it holds
        // (3 km, and TurnGap for the turns there), higher where it doesn't, outside the well when it can't hold anywhere in it; above any atmosphere
        try
        {
            earth.Well = R * 1.6; earth.Hills = R * 1.04; earth.SurfaceG = 9.81; earth.Falloff = 7;
            var ea = earth.Pos + new V3(-900e3, 0, 0); var eb = earth.Pos + new V3(900e3, 0, 0);
            double Lowest(double accel) { DetourPlanner.ShipAccel = accel; var wp = DetourPlanner.Plan(ea, eb, "X"); return wp.Count == 0 ? 0 : LowestOver(ea, wp, eb, earth); }
            double strong = Lowest(20), want = earth.Hills + DetourPlanner.SurfaceGap + DetourPlanner.TurnGap;
            Check(strong >= want - 1 && strong < want + 3e3, "thrust holds (20 m/s² vs 1 g): round Earth 10 km over its hills (" + Km(strong - earth.Hills) + " over them)");
            double weakR = DetourPlanner.SafeRadius(earth, 5), weak = Lowest(5);
            Check(Near(weakR, earth.Hills * Math.Pow(1.5 * 9.81 / 5, 1 / 7.0), 1) && weak >= weakR + DetourPlanner.TurnGap - 1 && weak < weakR + DetourPlanner.TurnGap + 3e3
                  && DetourPlanner.GravityAt(earth, weakR) * DetourPlanner.GravityMargin <= 5 + 1e-6,
                  "weak thrust (5 m/s²): 7 km over where 1.5x the pull is held (" + Km(weak - R) + " up, " + (DetourPlanner.GravityAt(earth, weak) / 9.81).ToString("0.00") + " g)");
            double none = Lowest(0.5);
            Check(none >= earth.Well && none <= earth.Well + DetourPlanner.WellGap * 1.2, "too weak to hold anywhere in the well: outside it (" + Km(none - earth.Well) + " outside)");
            double unknown = Lowest(0);
            Check(unknown >= earth.Well, "thrust not known: outside the well");
            DetourPlanner.ShipAccel = 20;
            var tUp = DetourPlanner.Plan(ground, farSide, "F");
            Check(tUp.Count >= 1 && Near(V3.Distance(tUp[0].Pos, earth.Pos), (want - DetourPlanner.TurnGap), 1), "thrust holds: take-off climbs to 3 km over the hills (" + Km(V3.Distance(tUp[0].Pos, earth.Pos) - R) + " up)");
            var tDown = DetourPlanner.Plan(lowStart, earth.Pos + new V3(101e3, 0, 0), "B");
            Check(tDown.Count >= 1 && Near(V3.Distance(tDown[tDown.Count - 1].Pos, earth.Pos), (want - DetourPlanner.TurnGap), 1), "thrust holds: landing comes down from 3 km over the hills");
            var gStop = RouteExport.StopNear(earth.Pos + new V3(0, 0, 2e6), earth.Pos, 100e3, out var gWhy);
            Check(gWhy == "well" && Near(V3.Distance(gStop, earth.Pos), earth.Well + RouteExport.WellMargin, 1), "pick Earth, thrust holds: still stops just outside its well (" + gWhy + ")");
            // a base on Earth's ground: straight above it, 3 km up when the thrust holds there
            var eBase = earth.Pos + new V3(0, R * 1.01, 0);
            var bStop = RouteExport.StopNear(earth.Pos + new V3(0, 0, 2e6), eBase, 100e3, out var bWhy);
            Check(bWhy == "surface" && Near(V3.Distance(bStop, eBase), DetourPlanner.SurfaceGap, 1) && (bStop - eBase).Normalized.Dot((eBase - earth.Pos).Normalized) > 0.9999,
                  "base on Earth, thrust holds: stops 3 km straight above it (" + Km(V3.Distance(bStop, eBase)) + ")");
            var oStop = RouteExport.StopNear(earth.Pos + new V3(0, 0, 2e6), eBase, 100e3, out _, 7000);
            Check(Near(V3.Distance(oStop, eBase), 7000, 1), "base on Earth, offset 7 km: stops 7 km above it");
            var o2Stop = RouteExport.StopNear(earth.Pos + new V3(0, 0, 2e6), eBase, 100e3, out _, 500);
            Check(Near(V3.Distance(o2Stop, eBase), DetourPlanner.SurfaceGap, 1), "base on Earth, offset 0.5 km: still 3 km above it");
            DetourPlanner.ShipAccel = 5;
            var wkStop = RouteExport.StopNear(earth.Pos + new V3(0, 0, 2e6), eBase, 100e3, out _);
            Check(Near(V3.Distance(wkStop, earth.Pos), earth.Hills * Math.Pow(1.5 * 9.81 / 5, 1 / 7.0), 1), "base on Earth, weak thrust: stops where 1.5x the pull is held (" + Km(V3.Distance(wkStop, eBase)) + " up)");
            DetourPlanner.ShipAccel = 20;
            DetourPlanner.ShipAccel = 0.5;
            var wStop2 = RouteExport.StopNear(earth.Pos + new V3(0, 0, 2e6), earth.Pos, 100e3, out _);
            Check(V3.Distance(wStop2, earth.Pos) > earth.Well, "pick Earth, too weak: stops outside the well");
            Check(DetourPlanner.HoldsAtSurface(earth, 14.8) && !DetourPlanner.HoldsAtSurface(earth, 14.6) && !DetourPlanner.HoldsAtSurface(earth, 0), "holds at the surface: 1.5 g of thrust for 1 g");
            // a fast, strong ship to a point just past a small world (flown into Mercury, 2026-12-23): the corner leaves room for the turn
            {
                var me = SystemData.FindWorld("Mercury"); double w0 = me.Well, h0 = me.Hills, g0 = me.SurfaceG, f0 = me.Falloff, a0 = DetourPlanner.ShipAccel;
                me.Well = me.Radius * 1.46; me.Hills = me.Radius * 1.1; me.SurfaceG = 3.6; me.Falloff = 7; DetourPlanner.ShipAccel = 270;
                V3 mFrom = me.Pos + new V3(-1000e3, -2500e3, 0), mTo = me.Pos + new V3(10e3, 60e3, 0);
                var mWp = DetourPlanner.Plan(mFrom, mTo, "X");
                double mLow = double.MaxValue; foreach (var q in mWp) mLow = Math.Min(mLow, V3.Distance(q.Pos, me.Pos) - me.Hills);
                Check(mWp.Count > 0 && mLow >= DetourPlanner.SurfaceGap + DetourPlanner.TurnGap - 1, "past a small world at speed: its corner is " + Km(mLow) + " over the hills");
                me.Well = w0; me.Hills = h0; me.SurfaceG = g0; me.Falloff = f0; DetourPlanner.ShipAccel = a0;
            }
            // an atmosphere: kept above it, whatever the thrust
            earth.Atmosphere = R * 1.3;
            double atmo = Lowest(20);
            Check(atmo >= earth.Atmosphere + DetourPlanner.SurfaceGap + DetourPlanner.TurnGap - 1 && atmo < earth.Atmosphere + DetourPlanner.TurnGap + 6e3, "atmosphere: route stays above it (" + Km(atmo - earth.Atmosphere) + " over its top)");
            DetourPlanner.ShipAccel = 20;
            var aUp = DetourPlanner.Plan(ground, farSide, "F");
            Check(aUp.Count >= 1 && Near(V3.Distance(aUp[0].Pos, earth.Pos), earth.Atmosphere + DetourPlanner.SurfaceGap, 1), "atmosphere: take-off climbs out of it first");
            earth.Atmosphere = R * 1.7; // past the well: outside the well, and the atmosphere's top is the limit still
            double thick = Lowest(20);
            Check(thick >= earth.Atmosphere + DetourPlanner.SurfaceGap - 1, "atmosphere past the well: still above the atmosphere (" + Km(thick - R) + " up)");
        }
        finally { earth.Well = 0; earth.Hills = earth.SurfaceG = earth.Falloff = earth.Atmosphere = 0; DetourPlanner.ShipAccel = 0; }
        // a hop by a small moon's ground (the Rhea crash): from low over it to 3 km above a station 50 degrees round.
        // The straight line stayed over its radius but went through a hill (hills reach 6% up): now over the hills
        {
            var rhea = SystemData.FindWorld("Rhea"); double rr = rhea.Radius;
            V3 Dir(double deg) => new V3(Math.Cos(deg * Math.PI / 180), 0, Math.Sin(deg * Math.PI / 180));
            var lowShip = rhea.Pos + Dir(0) * (rr * 1.04); var aboveStn = rhea.Pos + Dir(50) * (rr * 1.28);
            var hop = DetourPlanner.Plan(lowShip, aboveStn, "Rhea Station");
            Check(hop.Count >= 1 && V3.Distance(hop[0].Pos, rhea.Pos + Dir(0) * DetourPlanner.HillTop(rhea)) < 1, "moon hop: climbs straight up over the hills first (" + hop.Count + " points)");
            Check(hop.Count >= 1 && LowestOver(hop[0].Pos, hop.GetRange(1, hop.Count - 1), aboveStn, rhea) >= DetourPlanner.Top(rhea) - 1,
                  "moon hop: then stays over the hills (" + Km(LowestOver(hop[0].Pos, hop.GetRange(1, hop.Count - 1), aboveStn, rhea) - rr) + " up, hills to " + Km(rr * 0.06) + ")");
            // two bases on its ground, opposite sides: over it, not through it
            var b1 = rhea.Pos + Dir(0) * (rr * 1.01); var b2 = rhea.Pos + Dir(180) * (rr * 1.01);
            var across = DetourPlanner.Plan(b1, b2, "B2");
            Check(across.Count >= 3 && LowestOver(across[0].Pos, across.GetRange(1, across.Count - 2), across[across.Count - 1].Pos, rhea) >= DetourPlanner.Top(rhea) - 1
                  && V3.Distance(across[across.Count - 1].Pos, rhea.Pos + Dir(180) * DetourPlanner.HillTop(rhea)) < 1,
                  "base to base across a moon: up, over the hills, down from above (" + across.Count + " points)");
            // Rhea Station is a ground facility: routes to it stop 8 km straight above it, and it gets no orbit line
            var rs = Array.Find(SystemData.Stations, x => x.Name == "Rhea Station");
            var rsStop = RouteExport.StopNear(rhea.Pos + Dir(90) * 60e3, rs.Pos, 100e3, out var rsWhy);
            Check(rs.Above == 8000 && rsWhy == "station" && Near(V3.Distance(rsStop, rs.Pos), 8000, 1) && (rsStop - rs.Pos).Normalized.Dot((rs.Pos - rhea.Pos).Normalized) > 0.9999,
                  "Rhea Station: stops 8 km straight above it (" + Km(V3.Distance(rsStop, rs.Pos)) + ")");
            // every station within 5% of a world's radius from its centre (on its ground) is one; the rest aren't
            foreach (var st in SystemData.Stations)
            {
                bool onGround = st.Name == "Hygeia Station" || Array.Exists(SystemData.Worlds, w => !w.IsStar && V3.Distance(st.Pos, w.Pos) > w.Radius * 0.9 && V3.Distance(st.Pos, w.Pos) < Math.Max(w.Radius * 1.05, w.TallHills)); // Hygeia's is inside it: treated as on it for now
                var under = RouteExport.WorldUnder(st.Pos, 100e3);
                var gStop = RouteExport.StopNear(st.Pos + new V3(0, 0, 500e3), st.Pos, 100e3, out _);
                // (on an asteroid: no gravity, so 3 km above it; elsewhere, gravity not read here: its own 8 km)
                double wantUp = under != null && under.IsAsteroid && V3.Distance(st.Pos, under.Pos) >= under.Radius * 0.99 ? DetourPlanner.SurfaceGap : 8000; // (buried, like Hygeia's: 8 km)
                Check(onGround == (st.Above == 8000) && (!onGround || under != null && Near(V3.Distance(gStop, st.Pos), wantUp, 1) && (under.IsAsteroid || V3.Distance(gStop, under.Pos) > DetourPlanner.Top(under))),
                      st.Name + ": " + (onGround ? "ground facility, stops " + Km(wantUp) + " straight above (on " + under?.Name + ")" : "ordinary station"));
            }
            // Vesta's hills reach twice its radius, known before the planet is loaded: a station among them is a ground
            // facility, and a route from far off comes down to it from over the hills (a frigate flew into them, 2026-11-20)
            {
                var vesta = SystemData.FindWorld("Vesta");
                var vs = Array.Find(SystemData.Stations, x => x.Name == "Vesta Station");
                V3 vfar = vesta.Pos + new V3(-300e3, 40e3, -7000e3);
                var vdet = DetourPlanner.Plan(vfar, vs.Pos, vs.Name);
                var vp = RoutePath.Make(vs.Name, vfar, vs.Pos, V3.Zero, 100, 50000, vdet, 0, 100e3, 100);
                var vstop = RouteExport.StopPoint(vp, out var vwhy);
                Check(vesta.Hills == 0 && DetourPlanner.Top(vesta) == 12000 && DetourPlanner.HillTop(vesta) == 15000 && vs.Above > 0 && DetourPlanner.OnGround(vesta, vs.Pos),
                      "Vesta: its hills reach 12 km before it's loaded; a station among them is a ground facility");
                Check(vwhy == "station" && Near(V3.Distance(vstop, vs.Pos), DetourPlanner.SurfaceGap, 1) && (vstop - vs.Pos).Normalized.Dot((vs.Pos - vesta.Pos).Normalized) > 0.9999,
                      "Vesta Station: stops 3 km straight above it (" + Km(V3.Distance(vstop, vs.Pos)) + ")");
                double lowest = double.MaxValue; V3 at = vfar;
                foreach (var wp in vdet) { lowest = Math.Min(lowest, V3.SegmentDistance(at, wp.Pos, vesta.Pos, out _)); at = wp.Pos; }
                Check(vdet.Count >= 1 && lowest >= 12000 && V3.Distance(at, vesta.Pos) >= 15000 - 1
                      && (at - vesta.Pos).Normalized.Dot((vs.Pos - vesta.Pos).Normalized) > Math.Cos(DetourPlanner.MaxLean),
                      "Vesta Station from far off: over the hills all the way (lowest " + Km(lowest) + "), then down from above it");
            }
            // every world itself picked, with a station in its hills or not: the stop is over its hills, never at its centre
            // (Vesta's own station is within 20 km of its centre: the route went to the centre, 2026-12-18)
            foreach (var w in SystemData.Worlds)
            {
                if (w.IsStar || w.IsObstacle || w.IsField) continue;
                var dir = new V3(0.35, 0.02, -0.94).Normalized;
                var near = SystemData.StationNear(w.Pos, RouteExport.StationRange);
                if (near != null && V3.Distance(near.Pos, w.Pos) < 100) continue;
                var ws = RouteExport.StopNear(w.Pos + dir * 3843e3, w.Pos, 100e3, out var wpWhy, 3000);
                Check(wpWhy != "station" && V3.Distance(ws, w.Pos) > DetourPlanner.Top(w) && (ws - w.Pos).Normalized.Dot(dir) > 0.999,
                      w.Name + " itself picked" + (near != null ? " (" + near.Name + " is near)" : "") + ": stops over its hills on your side (" + Km(V3.Distance(ws, w.Pos)) + " from its centre, " + wpWhy + ")");
            }
            // Hygeia Station sits inside Hygeia (under its listed radius): from the far side, round over it, down from above
            {
                var hy = SystemData.FindWorld("Hygeia"); var hs = Array.Find(SystemData.Stations, x => x.Name == "Hygeia Station");
                var hup = (hs.Pos - hy.Pos).Normalized; var hFar = hy.Pos - hup * 60e3;
                var hw = DetourPlanner.Plan(hFar, hs.Pos, hs.Name);
                Check(hw.Count >= 2 && LowestOver(hFar, hw.GetRange(0, hw.Count - 1), hw[hw.Count - 1].Pos, hy) >= DetourPlanner.Top(hy) - 1 && (hw[hw.Count - 1].Pos - hy.Pos).Normalized.Dot(hup) > 0.999,
                      "Hygeia Station from the hFar side: round the asteroid, then down from straight above (" + hw.Count + " points)");
            }
            // well clear of it: nothing added
            Check(DetourPlanner.Plan(rhea.Pos + Dir(0) * (rr * 1.5), rhea.Pos + Dir(30) * (rr * 1.5), "C").Count == 0, "moon hop high over it: no points");
        }
        // landing on the far side: round, then down from above it
        var base2 = earth.Pos + new V3(101e3, 0, 0);
        var down = DetourPlanner.Plan(lowStart, base2, "B");
        Check(down.Count >= 2 && V3.Distance(down[down.Count - 1].Pos, earth.Pos + new V3(200e3, 0, 0)) < 1, "landing: comes down from straight above the base");
        Check(LowestOver(lowStart, down.GetRange(0, down.Count - 1), down[down.Count - 1].Pos, earth) >= R + 40e3 - 1, "landing: round, clear, before coming down");
        // picking Earth itself from low orbit: stop above you, never at the centre
        var stop = RouteExport.StopNear(lowStart, earth.Pos, 100e3, out var why);
        Check(why == "world" && Near(V3.Distance(stop, earth.Pos), R + 100e3, 1) && stop.X < earth.Pos.X, "pick Earth, gravity not read: the fallback height on your side, not its centre");
        Check(DetourPlanner.Plan(lowStart, earth.Pos, "Earth").Count == 0, "pick Earth: no detours round Earth itself");
        // with its gravity well known: picking Earth itself stops outside the well, from far off or from inside it
        earth.Well = 250e3; // past the 100 km clearance stop (the guard only ever moves a stop out)
        try
        {
            var farStart = earth.Pos + new V3(0, 0, 2e6);
            var wStop = RouteExport.StopNear(farStart, earth.Pos, 100e3, out var wWhy);
            Check(wWhy == "well" && Near(V3.Distance(wStop, earth.Pos), 252e3, 1) && wStop.Z > earth.Pos.Z, "pick Earth: stops 2 km outside its gravity well, on your side");
            var inStop = RouteExport.StopNear(lowStart, earth.Pos, 100e3, out var inWhy);
            Check(inWhy == "well" && Near(V3.Distance(inStop, earth.Pos), 252e3, 1), "pick Earth from inside its well: climbs out of it");
            var spot = earth.Pos + new V3(0, 101e3, 0);
            var sStop = RouteExport.StopNear(farStart, spot, 100e3, out var sWhy);
            Check(sWhy == "surface" && V3.Distance(sStop, earth.Pos) > earth.Well, "a point on Earth, thrust not known: straight above it, outside the well");
            // no well worth the name (too weak to reach past the hills): 3 km over them
            earth.Well = R * 1.05;
            var nStop = RouteExport.StopNear(farStart, earth.Pos, 100e3, out var nWhy);
            Check(nWhy == "world" && Near(V3.Distance(nStop, earth.Pos), DetourPlanner.Top(earth) + DetourPlanner.SurfaceGap, 1), "pick a world with no well past its hills: 3 km over them");
            var nWp = DetourPlanner.Plan(earth.Pos + new V3(-900e3, 0, 0), earth.Pos + new V3(900e3, 0, 0), "X");
            double nLow = nWp.Count == 0 ? 0 : LowestOver(earth.Pos + new V3(-900e3, 0, 0), nWp, earth.Pos + new V3(900e3, 0, 0), earth);
            Check(nLow >= DetourPlanner.Top(earth) + DetourPlanner.SurfaceGap * 0.79 + DetourPlanner.TurnGap && nLow < DetourPlanner.Top(earth) + DetourPlanner.TurnGap + 6e3, "no well: round it 10 km over the hills (" + Km(nLow - DetourPlanner.Top(earth)) + " over them)");
            earth.Well = 250e3;
            var ePath = RoutePath.Make("Earth", farStart, earth.Pos, V3.Zero, 20, 50e3, new List<Waypoint>(), 0, 100e3);
            Check(Near(V3.Distance(RouteExport.StopPoint(ePath, out _), earth.Pos), 252e3, 1), "the exported route to Earth stops outside the well");
        }
        finally { earth.Well = 0; }

        // your own grids and the known stations: gone round outside their sphere, except the one you leave or fly to
        var o1 = earth.Pos + new V3(0, 0, 3e6);                     // well clear of Earth
        var baseObs = SystemData.Obstacle("Home Base", o1, 3000);
        var obs = new List<SystemData.World> { baseObs };
        var oa = o1 + new V3(-50e3, 200, 0); var ob = o1 + new V3(50e3, -200, 0);
        var round = DetourPlanner.Plan(oa, ob, "X", 100e3, obs);
        Check(round.Count >= 1 && round.TrueForAll(w => w.Around == baseObs) && LowestOver(oa, round, ob, baseObs) >= 3000 - 1, "grid in the way: gone round outside its sphere (" + Km(LowestOver(oa, round, ob, baseObs)) + " from its centre)");
        Check(LowestOver(oa, round, ob, baseObs) < 3000 * DetourPlanner.Slack + 100, "grid in the way: no 100 km clearance on top of its margin");
        Check(DetourPlanner.Plan(oa, ob, "X", 100e3).Count == 0, "no obstacles given: straight");
        Check(DetourPlanner.Plan(o1 + new V3(0, 0, 1000), ob, "X", 100e3, obs).Count == 0, "leaving your base, target off to the side: straight away");
        Check(DetourPlanner.Plan(oa, o1 + new V3(0, 1500, 0), "Home", 100e3, obs).Count == 0, "flying to your base: not gone round");
        Check(DetourPlanner.Plan(oa + new V3(0, 0, 20e3), ob + new V3(0, 0, 20e3), "X", 100e3, obs).Count == 0, "base well off the line: straight");
        var tr = new RouteTracker { Avoid = true, Obstacles = obs };
        tr.Update("Far", ob, true, oa, V3.Zero, 10, 0);
        Check(tr.Waypoints.Exists(w => w.Around == baseObs), "tracker: plans round your grids");
        var merged = new List<SystemData.World> { SystemData.Obstacle("A", V3.Zero, 3000), SystemData.Obstacle("B", new V3(4000, 0, 0), 2500), SystemData.Obstacle("C", new V3(50e3, 0, 0), 2000) };
        DetourPlanner.Merge(merged);
        Check(merged.Count == 2 && merged[0].Radius >= (4000 + 2500 + 3000) / 2.0 - 1e-6 && V3.Distance(merged[0].Pos, V3.Zero) + 3000 <= merged[0].Radius + 1e-6 && V3.Distance(merged[0].Pos, new V3(4000, 0, 0)) + 2500 <= merged[0].Radius + 1e-6, "merge: overlapping grids become one sphere holding both, apart ones stay");

        // a station you start at (undocking) or near: straight out of it first, then round it; your own grid: not gone round
        var stn = SystemData.Obstacle("Tycho Station", o1, 8000, station: true);
        var stns = new List<SystemData.World> { stn };
        var docked = o1 + new V3(-2000, 300, 0); var behind = o1 + new V3(60e3, 0, 0);
        var undock = DetourPlanner.Plan(docked, behind, "X", 100e3, stns);
        Check(undock.Count >= 2 && undock[0].Around == stn && Math.Abs(V3.Distance(undock[0].Pos, o1) - 8000 * DetourPlanner.Slack) < 1 && undock[0].Pos.X < o1.X, "undock, target behind: straight out of the station first");
        Check(LowestOver(undock[0].Pos, undock.GetRange(1, undock.Count - 1), behind, stn) >= 8000 - 1, "undock, target behind: then round it, outside its 8 km");
        Check(DetourPlanner.Plan(docked, o1 + new V3(-60e3, 0, 0), "X", 100e3, stns).Count == 0, "undock, target ahead: straight away");
        Check(DetourPlanner.Plan(o1 + new V3(-7000, 0, 0), behind, "X", 100e3, stns).Exists(w => w.Around == stn), "near a station (7 km): gone round too");
        Check(DetourPlanner.Plan(oa, o1 + new V3(0, 1500, 0), "Tycho", 100e3, stns).Count == 0, "flying to a station: not gone round");
        Check(SystemData.IsBaseCore("sdx_shipcoreOutpost") && SystemData.IsBaseCore("sdx_shipcoreInstallation") && !SystemData.IsBaseCore("sdx_shipcoreNoCore") && !SystemData.IsBaseCore("sdx_shipcoreSkiff") && !SystemData.IsBaseCore(null), "base: an Outpost or Installation core, no other core");
        // your own base you start at: the same as a station (out first, then round); flying to it: not gone round
        var home = SystemData.Obstacle("Home Base", o1, 2300);
        var homes = new List<SystemData.World> { home };
        var atHome = o1 + new V3(-400, 100, 0);
        var leave = DetourPlanner.Plan(atHome, behind, "X", 100e3, homes);
        Check(leave.Count >= 2 && leave[0].Around == home && Math.Abs(V3.Distance(leave[0].Pos, o1) - 2300 * DetourPlanner.Slack) < 1 && leave[0].Pos.X < o1.X, "leave your base, target behind: straight out of it first");
        Check(LowestOver(leave[0].Pos, leave.GetRange(1, leave.Count - 1), behind, home) >= 2300 - 1, "leave your base, target behind: then round it");
        Check(DetourPlanner.Plan(atHome, o1 + new V3(-60e3, 0, 0), "X", 100e3, homes).Count == 0, "leave your base, target ahead: straight away");
        var lt = new RouteTracker { Avoid = true, Obstacles = homes };
        lt.Update("X", behind, true, atHome, V3.Zero, 10, 0);
        Check(RouteExport.Parse(RouteExport.Build(lt.Path, 11), out var lr) && lr.Points.Count >= 3 && lr.Points[0].Kind == "detour"
              && lr.Points.TrueForAll(q => q.Kind == "target" || q.Arrive <= 2000)
              && lr.Points[0].Arrive < V3.Distance(atHome, lr.Points[0].Pos) * 0.3,
              "leave your base: the short detours' reach radius is well inside the 2 km legs (not reached where you start)");
        Check(Math.Abs(RouteExport.ArriveFor(V3.Zero, new V3(1e6, 0, 0), new V3(2e6, 0, 0)) - RouteExport.DetourArrive) < 1e-9
              && Math.Abs(RouteExport.ArriveFor(V3.Zero, new V3(2000, 0, 0), new V3(2000, 3000, 0)) - 500) < 1e-9
              && RouteExport.ArriveFor(V3.Zero, new V3(10, 0, 0), new V3(20, 0, 0)) == 100, "reach radius: 2 km on long legs, a quarter of a short one, at least 100 m");
        Check(DetourPlanner.Plan(behind, o1 + new V3(-300, 0, 0), "Home", 100e3, homes).Count == 0, "fly home: your base isn't gone round");
        var mix = new List<SystemData.World> { SystemData.Obstacle("Home", V3.Zero, 3000), SystemData.Obstacle("Stn", new V3(4000, 0, 0), 8000, station: true), SystemData.Obstacle("Stn2", new V3(5000, 0, 0), 8000, station: true) };
        DetourPlanner.Merge(mix);
        Check(mix.Count == 2 && mix.Exists(w => w.Name == "Home" && !w.IsStation) && mix.Exists(w => w.IsStation), "merge: stations aren't merged into your grids (two stations are)");

        // the geometry: corners of a semicircle around a unit sphere
        var c = DetourPlanner.Around(new V3(-3, 0, 0), new V3(3, 0, 0), V3.Zero, 1);
        Check(c.Count == 1 && c[0].Length > 1 && Math.Abs(c[0].X) < 1e-9, "Around: one corner over the middle, outside the sphere");
        // a path with every planet in the way still ends at the target
        var far = DetourPlanner.Plan(SystemData.FindWorld("Neptune").Pos + new V3(3e6, 0, 0), SystemData.FindWorld("Mercury").Pos + new V3(0, 400e3, 0), "M");
        Check(far.Count <= DetourPlanner.MaxWaypoints, "waypoint count is capped");
    }

    private static void Tracker()
    {
        var earth = SystemData.FindWorld("Earth").Pos;
        var t = new RouteTracker();
        var a = earth + new V3(-300e3, 0, 0); var b = earth + new V3(300e3, 0, 0);
        t.Update("Far side", b, true, a, V3.Zero, 10, 50000);
        int rev = t.Revision, n = t.Waypoints.Count;
        Check(n >= 2 && t.Path.Legs.Count == n + 1, "tracker plans detours on a new pick");
        // picking our own detour 1 in F&B's list keeps the plan
        t.Update(t.Waypoints[0].Name, t.Waypoints[0].Pos, true, a + new V3(1e3, 0, 0), V3.Zero, 10, 50000);
        Check(t.Revision == rev && t.TargetName == "Far side", "picking a detour keeps the plan");
        // reaching detour 1 moves on
        t.Update(t.Waypoints[0].Name, t.Waypoints[0].Pos, true, t.Waypoints[0].Pos, V3.Zero, 10, 50000);
        Check(t.Next == 1 && t.Path.Legs.Count == n, "reaching a detour moves to the next " + t.Next);
        Check(t.NextPick == t.Waypoints[1].Name, "next pick is detour 2");
        // the autopilot block flies the plan's list: the plan is set to the point the block is at, ahead or back
        {
            var st = new RouteTracker { Avoid = false };
            V3 p1 = new V3(1e6, 0, 0), p2 = new V3(1e6, 1e6, 0), end = new V3(2e6, 1e6, 0);
            st.Update("End", end, true, V3.Zero, V3.Zero, 10, 50000);
            st.AddUser("One", p1); st.AddUser("Two", p2);
            FlightList.Point Pt(string n, V3 at) => new FlightList.Point { Name = n, Pos = at };
            var all = new List<FlightList.Point> { Pt("One", p1), Pt("Bend to Two", new V3(1.1e6, 5e5, 0)), Pt("Two", p2), Pt("End", end) };
            Check(st.Waypoints.Count == 2 && st.SyncTo(all, 1) && st.Next == 1 && st.SyncTo(all, 3) && st.Next == 2, "block sync: the plan goes on with the block (a bend between points isn't one)");
            Check(!st.SyncTo(all, 3) && st.SyncTo(all, 0) && st.Next == 0, "block sync: nothing when alike; go 1 sets the plan back");
            Check(st.SyncTo(all.GetRange(2, 2), 0) && st.Next == 1 && st.SyncTo(all.GetRange(2, 2), 1) && st.Next == 2, "block sync: a list copied on the way starts where the plan was");
            all[3] = Pt("Elsewhere", new V3(0, 0, 9e6));
            Check(!st.SyncTo(all, 0) && st.Next == 2, "block sync: a list to another destination leaves the plan alone");
            all[3] = Pt("End", end); all.RemoveAt(2);
            Check(!st.SyncTo(all, 0) && st.Next == 2, "block sync: a plan with points the list hasn't got is left alone");
        }

        // the route sent to the PB says, per point, which detour it's on the way to; the PB's progress moves the plan on
        {
            var at = new RouteTracker();
            at.Update("Far side", b, true, a, V3.Zero, 10, 50000);
            int nw = at.Waypoints.Count;
            string text = RouteExport.Build(at.Path, 1, out var marks, "load");
            int lines = 0; foreach (var l in text.Split('\n')) if (l.StartsWith("wp=")) lines++;
            bool order = true; for (int i = 1; i < marks.Count; i++) order &= marks[i] >= marks[i - 1];
            int firstD = text.Split('\n').Where(l => l.StartsWith("wp=")).ToList().FindIndex(l => l.Contains(",detour,"));
            Check(marks.Count == lines && order && marks[marks.Count - 1] == nw && firstD >= 0 && marks[firstD] == 0,
                "export marks: one per point sent, in order, the detours' own index, the stop after all of them (" + string.Join(",", marks) + ")");
            int r0 = at.Revision;
            Check(at.PassedTo(2) && at.Next == 2 && at.Revision == r0 && !at.PassedTo(1) && at.Next == 2 && !at.PassedTo(nw + 1),
                "PB progress: the plan moves on to where the PB is (never back, no re-send)");
            // flown by fast without coming near: the next update still holds the PB's progress
            at.Update("Far side", b, true, a + new V3(0, 1e6, 0), V3.Zero, 10, 50000);
            Check(at.Next == 2 && RouteExport.Build(at.Path, 2, out var m2, "update").Split('\n').Count(l => l.Contains(",detour,")) == nw - 2,
                "PB progress: an update sends only the points still ahead (no flying back to detour 1)");
        }
        // removing a detour: straight past that world, also after a re-plan; Load puts it back
        {
            var d = new RouteTracker();
            d.Update("Far side", b, true, a, V3.Zero, 10, 50000);
            var saved = d.Save();
            string w = d.RemoveDetour(0);
            Check(w == "Earth" && d.Waypoints.Count == 0 && d.Skipped.Contains("Earth"), "remove detour: every detour round Earth goes (" + w + ", " + d.Waypoints.Count + " left)");
            d.Replan(a);
            Check(d.Waypoints.Count == 0, "remove detour: stays gone after a re-plan");
            d.Load(saved); d.Replan(a);
            Check(d.Waypoints.Count >= 2 && d.Skipped.Count == 0, "remove detour: undone by loading the saved plan");
            d.RemoveDetour(0); d.Update("Elsewhere", earth + new V3(0, 900e3, 0), true, a, V3.Zero, 10, 50000);
            Check(d.Skipped.Count == 0, "remove detour: a new destination brings detours back");
            Check(d.RemoveDetour(99) == null, "remove detour: out of range is nothing");
        }
        // a new destination re-plans
        t.Update("Elsewhere", earth + new V3(0, 900e3, 0), true, a, V3.Zero, 10, 50000);
        Check(t.Revision > rev && t.Next == 0, "new destination re-plans");
        // avoidance off: straight line
        var off = new RouteTracker { Avoid = false };
        off.Update("Far side", b, true, a, V3.Zero, 10, 50000);
        Check(off.Waypoints.Count == 0 && off.Path.Legs.Count == 1 && off.Path.First.Hazards.Count > 0, "avoid off: straight, hazard shown");
        t.Update(null, V3.Zero, true, a, V3.Zero, 10, 50000);
        Check(t.Path != null && t.TargetName == "Elsewhere", "no pick: the route stays until cleared");
        t.Cancel(null, V3.Zero); t.Update(null, V3.Zero, true, a, V3.Zero, 10, 50000);
        Check(t.Path == null && t.Waypoints.Count == 0, "cleared: no route");
    }

    private static void Export()
    {
        var earth = SystemData.FindWorld("Earth").Pos;
        var t = new RouteTracker();
        t.Update("Far [side]", earth + new V3(600e3, 0, 0), true, earth + new V3(-600e3, 0, 0), V3.Zero, 12.5, 50000);
        string sec = RouteExport.Build(t.Path, 7);
        Check(RouteExport.Parse("[SDX2 Autopilot Config]\nspeed=500\n\n" + sec + "\n[Other]\nx=1\n", out var r) && r.Id == 7 && r.Points.Count == t.Waypoints.Count + 1, "export parses back, with other sections round it");
        var last = r.Points[r.Points.Count - 1];
        Check(last.Kind == "target" && last.Name == "Far (side)" && V3.Distance(r.Dest, earth + new V3(600e3, 0, 0)) < 0.01 && r.Command == "load", "last point is the target, dest and command kept");
        var stop = RouteExport.StopPoint(t.Path, out var why);
        Check(V3.Distance(last.Pos, stop) < 0.01 && r.Stop == why, "last point is the stop point");
        // a curved route starting next to a moon (the 19 Nov crash: stopped 3.3 km over Phobos, route on to Tycho): the
        // corners round it are a few km apart on a 4,000 km route, and the points sent to the PB must keep them
        {
            var phobos = SystemData.FindWorld("Phobos");
            double wWell = phobos.Well, wG = phobos.SurfaceG, wF = phobos.Falloff, wH = phobos.Hills;
            try
            {
                phobos.Well = 4400; phobos.Hills = 4400; phobos.SurfaceG = 0.05 * 9.81; phobos.Falloff = 7; // the game's numbers
                var ship = new V3(-3506274.91, -585056.39, 5897633.21); var tychoAt = new V3(-6517288.60, -351506.97, 4537578.92); // a point out past Phobos (no station)
                var ct = new RouteTracker { Avoid = true, Curved = true };
                ct.Update("Tycho Station", tychoAt, true, ship, V3.Zero, 169.26, 50000);
                Check(ct.Waypoints.Exists(w => w.Around == phobos) && ct.Path.Curved, "by Phobos: the route goes round it, curved");
                Check(RouteExport.Parse(RouteExport.Build(ct.Path, 3), out var cr), "by Phobos: export parses");
                double lowest = double.MaxValue; V3 pa = ship;
                foreach (var q in cr.Points) { lowest = Math.Min(lowest, V3.SegmentDistance(pa, q.Pos, phobos.Pos, out _)); pa = q.Pos; }
                Check(lowest > DetourPlanner.Top(phobos) + 1000, "by Phobos: the points sent to the PB stay clear of it (" + Km(lowest) + " from its centre)");
                Check(cr.Points.Count <= ct.Path.DetoursAhead + 2, "by Phobos: one point per turn, then the stop (" + cr.Points.Count + ")");
                double flown = double.MaxValue;
                foreach (var leg in ct.Path.Legs) for (double s0 = 0; s0 <= leg.Distance; s0 += 500) flown = Math.Min(flown, V3.Distance(leg.PointAt(s0), phobos.Pos));
                Check(flown > DetourPlanner.Top(phobos), "by Phobos: the turns' curves stay clear of it too (" + Km(flown) + " from its centre)");
                Check(cr.Points[0].Arrive <= V3.Distance(ship, cr.Points[0].Pos) * 0.25 + 1 || cr.Points[0].Arrive <= 100, "by Phobos: the first point isn't reached where the ship starts");
            }
            finally { phobos.Well = wWell; phobos.SurfaceG = wG; phobos.Falloff = wF; phobos.Hills = wH; }
        }

        // stop points: 3 km short of a station, at the clearance above a world, the point itself in open space
        var tycho = SystemData.Stations[3].Pos;
        var ps = RoutePath.Make("Tycho", tycho + new V3(3e6, 0, 0), tycho, V3.Zero, 10, 50000, new List<Waypoint>(), 0, 100e3);
        var sp = RouteExport.StopPoint(ps, out why);
        Check(why == "station" && Near(V3.Distance(sp, tycho), RouteExport.StationStandoff, 1) && sp.X > tycho.X, "station stop 3 km short, on the near side");
        // a station near or on a world: stop above it (away from the world), round to it if you come from the world's side
        var low = Array.Find(SystemData.Stations, x => x.Above == 0 && RouteExport.WorldUnder(x.Pos, 100e3) != null);
        Check(low != null, "a station sits near a world (" + (low?.Name ?? "none") + ")");
        if (low != null)
        {
            var lw = RouteExport.WorldUnder(low.Pos, 100e3); var lup = (low.Pos - lw.Pos).Normalized;
            var under = low.Pos - lup * 50e3 + (lup.Cross(new V3(0, 1, 0)).Length > 0.1 ? lup.Cross(new V3(0, 1, 0)).Normalized : new V3(1, 0, 0)) * 1000;
            var pl = RoutePath.Make(low.Name, under, low.Pos, V3.Zero, 10, 50000, new List<Waypoint>(), 0, 100e3);
            var lsp = RouteExport.StopPoint(pl, out why);
            Check(why == "station" && Near(V3.Distance(lsp, low.Pos), RouteExport.StationStandoff, 1) && (lsp - low.Pos).Normalized.Dot(lup) > 0.999,
                  "station by a world: stop 3 km above it, away from " + lw.Name);
            Check(RouteExport.Parse(RouteExport.Build(pl, 9), out var lr) && lr.Points.Count == 2 && lr.Points[0].Name.StartsWith("Approach")
                  && LowestOver(under, new List<Waypoint> { new Waypoint { Pos = lr.Points[0].Pos } }, lsp, SystemData.Obstacle("s", low.Pos, 1)) >= RouteExport.StationStandoff * 0.9,
                  "coming up from the world's side: round the station to the stop, not through it");
            var above = low.Pos + lup * 400e3;
            Check(RouteExport.Parse(RouteExport.Build(RoutePath.Make(low.Name, above, low.Pos, V3.Zero, 10, 50000, new List<Waypoint>(), 0, 100e3), 9), out lr) && lr.Points.Count == 1,
                  "coming from above: straight to the stop");
        }
        // a ground facility (2 Pallas Station, in Pallas's hills): the planner's descent detour ends ~3.7 km from it, and
        // the stop must still be above it, never on it (2026-11-19: stop=point on the station flew a hauler into the ground)
        {
            var pal = Array.Find(SystemData.Stations, x => x.Name == "2Pallas Station");
            var pw = SystemData.FindWorld("Pallas");
            foreach (var from in new[] { new V3(11342873.83, -157987.76, 13924813.76), new V3(6222641.78, -274072.35, 6284849.9) })
                foreach (bool curved in new[] { false, true })
                {
                    var dets = DetourPlanner.Plan(from, pal.Pos, pal.Name, 100e3);
                    var palPath = RoutePath.Make(pal.Name, from, pal.Pos, V3.Zero, 161.58, 50000, dets, 0, 100e3, 0, curved);
                    var stopP = RouteExport.StopPoint(palPath, out why);
                    double over = V3.Distance(stopP, pw.Pos) - V3.Distance(pal.Pos, pw.Pos);
                    Check(why == "station" && over >= DetourPlanner.SurfaceGap - 1 && (stopP - pal.Pos).Normalized.Dot((pal.Pos - pw.Pos).Normalized) > 0.999
                          && RouteExport.Parse(RouteExport.Build(palPath, 9), out var palRoute) && V3.Distance(palRoute.Points[palRoute.Points.Count - 1].Pos, stopP) < 1,
                          "Pallas station (" + (curved ? "curved" : "straight") + ", " + dets.Count + " detour): stop " + over.ToString("0") + " m straight above it, not on it");
                }
        }
        var mars = SystemData.FindWorld("Mars");
        var pm = RoutePath.Make("Mars", mars.Pos + new V3(0, 0, 2e6), mars.Pos, V3.Zero, 10, 50000, new List<Waypoint>(), 0, 100e3);
        sp = RouteExport.StopPoint(pm, out why);
        Check(why == "world" && Near(V3.Distance(sp, mars.Pos), mars.Radius + 100e3, 1) && sp.Z > mars.Pos.Z, "world stop at the clearance, facing the approach");
        var open = new V3(3e6, 2e6, 1e6);
        var po = RoutePath.Make("Open", open + new V3(1e6, 0, 0), open, V3.Zero, 10, 50000, new List<Waypoint>(), 0, 100e3);
        double keepOffset = RouteExport.Offset;
        try
        {
            RouteExport.Offset = 0;
            var op = RouteExport.StopPoint(po, out why);
            Check(Near(V3.Distance(op, open), RouteExport.MinOffset, 1) && why == "offset", "offset never under 0.5 km");
            RouteExport.Offset = 4000;
            op = RouteExport.StopPoint(po, out why);
            Check(Near(V3.Distance(op, open), 4000, 1) && op.X > open.X && why == "offset", "open space: stops the offset short, on your side");
            Check(V3.Distance(RouteExport.StopNear(open + new V3(1e6, 0, 0), open, 100e3, out why), open) < 0.01 && why == "point", "a waypoint on the way: on the point");
        }
        finally { RouteExport.Offset = keepOffset; }

        Check(r.Points[0].Kind == "detour" && V3.Distance(r.Points[0].Pos, t.Waypoints[0].Pos) < 0.01 && Near(r.Accel, 12.5, 1e-9), "detours and accel round-trip");
    }

    private static void UserWaypoints()
    {
        var earth = SystemData.FindWorld("Earth").Pos;
        var t = new RouteTracker();
        var ship = earth + new V3(-3e6, 0, 0);
        var dest = earth + new V3(3e6, 2e6, 0);
        t.Update("Dest", dest, true, ship, V3.Zero, 10, 50000);
        int rev = t.Revision;
        // adding: a pick becomes a waypoint, the destination stays
        t.Hold = t.Adding = true;
        var wpPos = earth + new V3(0, 3e6, 0);
        t.Update("Waypoint A", wpPos, true, ship, V3.Zero, 10, 50000);
        Check(t.TargetName == "Dest" && t.UserPoints.Count == 1 && t.Revision > rev, "adding: a pick becomes a waypoint");
        int ui = t.Waypoints.FindIndex(w => w.User);
        Check(ui >= 0 && t.Waypoints[ui].Name == "Waypoint A" && t.Path.Legs.Count == t.Waypoints.Count + 1 && t.Next == 0, "the waypoint is in the route, flown first");
        // deselecting while the panel holds the route keeps it; picking the same point again adds nothing
        t.Update(null, V3.Zero, true, ship, V3.Zero, 10, 50000);
        Check(t.Path != null && t.TargetName == "Dest", "hold keeps the route with nothing picked");
        t.Update("Waypoint A", wpPos, true, ship, V3.Zero, 10, 50000);
        Check(t.UserPoints.Count == 1, "the same point isn't added twice");
        // a station waypoint stops 3 km short
        var tycho = SystemData.Stations[3];
        t.Update(tycho.Name, tycho.Pos, true, ship, V3.Zero, 10, 50000);
        var sw = t.Waypoints.Find(w => w.User && w.Name == tycho.Name);
        Check(t.UserPoints.Count == 2 && Near(V3.Distance(sw.Pos, tycho.Pos), RouteExport.StationStandoff, 1), "a station waypoint stops 3 km short");
        // the export marks them as waypoints, in order before the target
        RouteExport.Parse(RouteExport.Build(t.Path, 3, "load", 0.6), out var r);
        int ka = r.Points.FindIndex(x => x.Kind == "waypoint" && x.Name == "Waypoint A"), kb = r.Points.FindIndex(x => x.Kind == "waypoint" && x.Name == tycho.Name);
        Check(ka >= 0 && kb > ka && r.Points[r.Points.Count - 1].Kind == "target" && Near(r.Thrust, 0.6, 1e-9), "export: waypoints in order, then the target; thrust cap kept");
        RouteExport.Parse(RouteExport.Build(t.Path, 4, "load", 0.6, 0.25), out var rb);
        Check(Near(rb.Thrust, 0.6, 1e-9) && Near(rb.Brake, 0.25, 1e-9) && Near(r.Brake, 0.6, 1e-9), "export: brake cap kept (defaults to the burn cap)");
        // removing one plans again
        t.RemoveUser(0);
        Check(t.UserPoints.Count == 1 && !t.Waypoints.Exists(w => w.Name == "Waypoint A"), "removing a waypoint");
        // panel closed: the selection (the station) is ours, so the plan stays; a new pick is a new destination
        t.Hold = t.Adding = false;
        t.Update(tycho.Name, tycho.Pos, true, ship, V3.Zero, 10, 50000);
        Check(t.TargetName == "Dest" && t.UserPoints.Count == 1, "closing the panel keeps the route");
        t.Update("Other", earth + new V3(0, -4e6, 0), true, ship, V3.Zero, 10, 50000);
        Check(t.TargetName == "Other" && t.UserPoints.Count == 0, "a new destination drops your waypoints");
        // detour names are numbered over the whole route
        int det = 0; foreach (var w in t.Waypoints) if (!w.User) det++;
        Check(det == 0 || t.Waypoints.TrueForAll(w => w.User || w.Name.Contains(" of " + det + " - Other")), "detours numbered over the whole route");
    }

    private static void Limits()
    {
        Check(Near(new RouteLimits { ThrustPct = 40 }.ThrustFraction(), 0.4, 1e-9) && Near(new RouteLimits { ThrustPct = 1 }.ThrustFraction(), RouteLimits.MinThrustPct / 100, 1e-9) && Near(new RouteLimits().BrakeFraction(), 1, 1e-9), "thrust caps as a share of thrust, never under the minimum");
        Check(new RouteLimits { MaxSpeed = 20000 }.SpeedCap(50000) == 20000 && new RouteLimits().SpeedCap(50000) == 50000, "speed cap");
        // the tracker plans with the caps: slower, so a longer ETA
        var a = new V3(5e6, 3e6, 1e6); var b = a + new V3(4e7, 0, 0);
        var t = new RouteTracker { Avoid = false };
        t.Update("Far", b, true, a, V3.Zero, 10, 50000);
        double eta = t.Path.Eta;
        t.AccelScale = 0.5; t.BrakeScale = 0.5; t.SpeedCap = 20000;
        t.Update("Far", b, true, a, V3.Zero, 10, 50000);
        Check(t.Path.Eta > eta * 1.3 && Near(t.Path.MaxSpeed, 20000, 1e-9) && Near(t.Path.MaxAccel, 5, 1e-9), "capped plan is slower");
        {
            // separate burn and brake: (vp² − 0)/2a + vp²/2b = d; brake time vp/b; the flip comes where braking at b just stops
            var pl = RoutePlan.Make("x", V3.Zero, new V3(1e6, 0, 0), V3.Zero, 10, 50000, 0, 2.5);
            double vp = Math.Sqrt(1e6 / (1 / 20.0 + 1 / 5.0));
            Check(Near(pl.PeakSpeed, vp, 1e-6) && Near(pl.BrakeTime, vp / 2.5, 1e-6) && Near(pl.FlipAt, vp * vp / 20, 1e-3)
                  && Near(pl.AlongAt(pl.Eta), 1e6, 1), "plan burns at a, brakes at b (" + pl.PeakSpeed.ToString("0") + " m/s peak)");
            var sym = RoutePlan.Make("x", V3.Zero, new V3(1e6, 0, 0), V3.Zero, 10, 50000);
            Check(Near(sym.Eta, 2 * Math.Sqrt(1e6 / 10), 1e-6), "no brake accel given = same as the burn");
            var lim2 = new RouteLimits { ThrustPct = 30, BrakePct = 80 };
            Check(Near(lim2.ThrustFraction(), 0.3, 1e-9) && Near(lim2.BrakeFraction(), 0.8, 1e-9), "separate burn / brake thrust caps");
            var ms = new MapSettings(); ms.Limits.BrakePct = 42;
            var sf = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sdx2map-brake-test.cfg");
            ms.Save(sf);
            var back = MapSettings.Load(sf);
            Check(Near(back.Limits.BrakePct, 42, 1e-9), "brake cap saved in settings");
            System.IO.File.WriteAllText(sf, "ApBySignature=True" + Environment.NewLine + "ApConeSignatureKm=40" + Environment.NewLine + "ApThrustPct=55" + Environment.NewLine);
            Check(Near(MapSettings.Load(sf).Limits.ThrustPct, 55, 1e-9), "a System Map settings file with signature caps loads: they are passed over");
        }
        // settings round-trip
        string f = Path.Combine(Path.GetTempPath(), "sdx2map-test.ini");
        Check(new MapSettings().FollowHeading, "turn with ship: on by default");
        var s = new MapSettings { KeepNavOpen = false, FollowHeading = false };
        s.Limits.ThrustPct = 35; s.Limits.MaxSpeed = 12000;
        s.Save(f);
        var l = MapSettings.Load(f);
        Check(!l.KeepNavOpen && l.ShowMapWithNav && Near(l.Limits.ThrustPct, 35, 1e-9) && Near(l.Limits.MaxSpeed, 12000, 1e-9), "settings keep the limits");
        Check(!l.FollowHeading, "settings keep turn-with-ship off");
        File.Delete(f);
    }

    /// <summary>The stop call: tied to what full thrust can do, not to how hard the ship slows this moment.</summary>
    private static void StopCallSteady()
    {
        var brake = BurnGuide.Phase.Brake;
        // 26.4 km/s, 4 000 km out, 120 m/s2 at full thrust: 2 904 km to stop, room to spare whatever the throttle is
        double err = BurnGuide.StopError(brake, 4e6, 26400, 0, 120);
        Check(err < 0, "stop error: full thrust stops in time, whatever the throttle does now (" + err.ToString("0") + " m)");
        Check(BurnGuide.StopError(BurnGuide.Phase.Burn, 4e6, 26400, 0, 120) is double e0 && double.IsNaN(e0), "stop error: nothing said before braking while full thrust has room");
        double over = BurnGuide.StopError(BurnGuide.Phase.Burn, 2e6, 26400, 0, 120);
        Check(over > 0, "stop error: past the point even at full thrust is said before braking too");
        var r = new StopReadout();
        string t = null; bool bad = false;
        Check(r.Update(0, brake, err, 4e6, out _) == null, "stop call: nothing said at the first reading");
        for (int i = 1; i <= 4; i++) t = r.Update(i * 0.5, brake, err, 4e6, out bad);
        Check(t == "stops in time" && !bad, "stop call: room to stop reads 'stops in time' (" + t + ")");
        r.Reset();
        for (int i = 0; i <= 4; i++) t = r.Update(i * 0.5, brake, 812345 + i, 1e6, out bad);
        Check(t == "overshoot 810 km at full thrust" && bad, "stop call: overshoot at full thrust, rounded to two digits (" + t + ")");
        Check(r.Update(2.2, brake, 900e3, 1e6, out _) == t, "stop call: the figure changes at most once a second");
        Check(StopReadout.TwoDigits(1234567) == 1200000 && StopReadout.TwoDigits(96) == 96, "two significant digits");
        Check(r.Update(3, brake, double.NaN, 1e6, out bad) == null && !bad, "stop call: nothing to say clears it");
    }

    /// <summary>The full map's Route Plan takes the map plugin's theme: a look-alike type is copied field by field.</summary>
    private static void ThemeFromMap()
    {
        var other = new ForeignTheme { Name = "Tachi", Style = ForeignStyle.Tachi, Stars = 0.4f,
            ApPanel = new ForeignColor { R = 1, G = 2, B = 3, A = 200 }, Accent = new ForeignColor { R = 250, G = 10, B = 20, A = 255 } };
        var t = MapTheme.CopyOf(other);
        Check(t != null && t.Name == "Tachi" && t.Style == ThemeStyle.Tachi && Near(t.Stars, 0.4, 1e-6), "map theme copied: name, style and numbers");
        Check(t != null && t.ApPanel.R == 1 && t.ApPanel.G == 2 && t.ApPanel.B == 3 && t.ApPanel.A == 200 && t.Accent.R == 250, "map theme copied: panel and accent colours");
        Check(MapTheme.CopyOf(null) == null && MapTheme.CopyOf(new object()) == null, "no map theme: the planner keeps its own");
        Check(ReferenceEquals(MapTheme.CopyOf(MapTheme.Unn), MapTheme.Unn), "the planner's own theme is used as it is");
    }

    private enum ForeignStyle { Chart, Tachi }
    private struct ForeignColor { public byte R, G, B, A; }
    private sealed class ForeignTheme { public string Name; public ForeignStyle Style; public float Stars; public ForeignColor ApPanel, Accent; }

    /// <summary>Drives the route panel with a fake mouse: drag the thrust slider, click the COPY buttons.</summary>
    private static void PanelInput()
    {
        var a = new V3(5e6, 3e6, 1e6);
        var t = new RouteTracker { Avoid = false };
        t.Update("Far", a + new V3(4e7, 0, 0), true, a, V3.Zero, 10, 50000);
        var lim = new RouteLimits();
        var ui = new PanelUi();
        var c = new MeasureCanvas();
        var names = new List<string>();
        PlanPanel.RouteHit Frame(float mx, float my, bool down, bool pressed, bool released)
        {
            ui.Input(c, mx, my, down, pressed, released);
            return PlanPanel.RoutePanel(ui, 0, 0, 600, 1080, 20, t.Path, lim, 50000, 10, "Ctrl+M");
        }
        Frame(-1, -1, false, false, false);
        var tr = c.Find("Burn", 0);   // the burn slider row label
        float rowY = tr.Y + 9;
        // press on the slider's left end, drag to the middle, release
        float sx0 = tr.X + 200, sxEnd = 600 - 22 - 100;
        Frame(sx0, rowY, true, true, false);
        var h = Frame((sx0 + sxEnd) / 2, rowY, true, false, false);
        Frame((sx0 + sxEnd) / 2, rowY, false, false, true);
        Check(h.Changed && lim.ThrustPct > 20 && lim.ThrustPct < 90, "dragging the burn slider changes the cap " + lim.ThrustPct.ToString("0"));
        {
            double burnBefore = lim.ThrustPct;
            Frame(-1, -1, false, false, false);
            var br = c.Find("Brake", 0);
            float by2 = br.Y + 9;
            Frame(sx0, by2, true, true, false);
            Frame(sx0 + 30, by2, true, false, false);
            Frame(sx0 + 30, by2, false, false, true);
            Check(lim.BrakePct < 60 && Near(lim.ThrustPct, burnBefore, 1e-9), "the brake slider sets only the brake cap " + lim.BrakePct.ToString("0"));
        }
        {
            // what a button said: on the screen and beside the panel, also when the panel reaches down to the edge
            string said = "Pasted 3 points into [ECL] Program - Nav's Custom Data. Starting in 2 seconds (2 autopilot blocks here; this one was used)";
            foreach (float at in new[] { 20f, 1300f })
            {
                var pan = new Box(at, 60, 600, 1000);
                var nb = PlanPanel.Note(c, pan, 1920, 1080, 20, said);
                Check(nb.X >= 0 && nb.Right <= 1920 && nb.Y >= 0 && nb.Bottom <= 1080 && nb.H > 40 && (nb.X >= pan.Right || nb.Right <= pan.X), "a button's message is on the screen, beside the panel at " + at);
            }
        }
        Check(c.Find("SIGNATURE", 0).X < 0 && c.Find("THRUST", 0).X < 0, "no signature cap in the panel");
        {
            // the Cues row: OFF switches the manual cues off, MANUAL back on; the side already on does nothing
            PlanPanel.RouteHit Cue(PlanPanel.CueRow st, string label)
            {
                ui.Input(c, -1, -1, false, false, false);
                PlanPanel.RoutePanel(ui, 0, 0, 600, 1080, 20, t.Path, lim, 50000, 10, "Ctrl+M", st);
                var at = c.Find(label, 0);
                ui.Input(c, at.X + 4, at.Y + 6, true, true, false);
                PlanPanel.RoutePanel(ui, 0, 0, 600, 1080, 20, t.Path, lim, 50000, 10, "Ctrl+M", st);
                ui.Input(c, at.X + 4, at.Y + 6, false, false, true);
                return PlanPanel.RoutePanel(ui, 0, 0, 600, 1080, 20, t.Path, lim, 50000, 10, "Ctrl+M", st);
            }
            Check(Cue(PlanPanel.CueRow.On, "OFF").ToggleCues, "Cues row: OFF switches the manual cues off");
            Check(Cue(PlanPanel.CueRow.Off, "MANUAL").ToggleCues, "Cues row: MANUAL switches them back on");
            Check(!Cue(PlanPanel.CueRow.On, "MANUAL").ToggleCues, "Cues row: MANUAL when already on changes nothing");
            Check(!Cue(PlanPanel.CueRow.AutopilotFlying, "AUTOPILOT").ToggleCues, "Cues row: says when the autopilot is flying, still on");
        }
        Check(c.Find("COPY FOR " + "AUTOPILOT", 0).X < 0, "no autopilot copy in the panel");
        var gl = c.Find("COPY GPS LIST", 0);
        Frame(gl.X, gl.Y + 5, true, true, false);
        h = Frame(gl.X, gl.Y + 5, false, false, true);
        Check(h.CopyGps && !h.View && !h.Cancel, "clicking COPY GPS LIST asks for the GPS list");
        var vt = c.Find("EDIT TEXT", 0);
        Frame(vt.X, vt.Y + 5, true, true, false);
        h = Frame(vt.X, vt.Y + 5, false, false, true);
        Check(h.View && !h.CopyGps && !h.Cancel, "clicking EDIT TEXT opens the text");
        var cr = c.Find("CANCEL ROUTE", 0);
        Frame(cr.X, cr.Y + 5, true, true, false);
        h = Frame(cr.X, cr.Y + 5, false, false, true);
        Check(h.ClearRoute && !h.Cancel && !h.CopyGps, "clicking CANCEL ROUTE asks to drop the route");
        var cl = c.Find("CLOSE", 0);
        Frame(cl.X, cl.Y + 5, true, true, false);
        h = Frame(cl.X, cl.Y + 5, false, false, true);
        Check(h.Cancel && !h.ClearRoute, "clicking CLOSE only puts the panel away");
    }

    /// <summary>Stations are only the station GPS points a player has.</summary>
    private static void StationChecks()
    {
        // no station is built in: they are the station GPS points you have, and nothing else
        {
            var had = new List<KeyValuePair<string, V3>>();
            foreach (var s in SystemData.Stations) had.Add(new KeyValuePair<string, V3>(s.Gps, s.Pos));
            SystemData.SetKnownStations(null);
            Check(SystemData.Stations.Length == 0 && SystemData.StationNear(had[3].Value, 1e9) == null, "stations: none known without their GPS points");
            var rhea = SystemData.FindWorld("Rhea");
            SystemData.SetKnownStations(new[] {
                new KeyValuePair<string, V3>("SA.Rhea.STN", rhea.Pos + new V3(0, rhea.Radius, 0)), new KeyValuePair<string, V3>("Belt.Tycho.STN", had[3].Value),
                new KeyValuePair<string, V3>("My base", new V3(1, 2, 3)), new KeyValuePair<string, V3>("Belt.Tycho.STN", new V3(9, 9, 9)) });
            Check(SystemData.Stations.Length == 2 && SystemData.Stations[0].Name == "Rhea Station" && SystemData.Stations[0].Above == SystemData.GroundAbove
                  && SystemData.Stations[1].Name == "Tycho Station" && SystemData.Stations[1].Above == 0 && SystemData.Stations[1].Pos.X == had[3].Value.X,
                  "stations: from region.place.STN GPS points only, once each; on a world's ground = ground facility");
            Check(!SystemData.IsStationGps("Tycho") && !SystemData.IsStationGps("a.b.c") && !SystemData.IsStationGps("Belt..STN") && SystemData.IsStationGps(" belt.Tycho.stn "), "stations: only names of the form region.place.STN count");
            Check(SystemData.IsStationGps("Belt.Tycho.STN", out var st1) && st1 == "Tycho Station" && SystemData.IsStationGps("Ceres.Ceres Station.STN", out var st2) && st2 == "Ceres Station" && SystemData.IsStationGps("Earth.Lovell City.STN", out var st3) && st3 == "Lovell City" && SystemData.IsStationGps("Mars.Mariner Valley.STN", out var st4) && st4 == "Mariner Valley" && SystemData.IsStationGps("Mars.Tharsis.STN", out var st5) && st5 == "Tharsis Station", "stations: names that already say what they are get no extra \"Station\"");
            SystemData.SetKnownStations(had);
        }
    }

    /// <summary>The controller on the route panel: D-pad focus, A on release, left / right on a slider, and the A that opened it.</summary>
    private static void PadFocus()
    {
        // the focus moves by direction between boxes: a 2 x 2 grid
        var grid = new List<PanelUi.Item>
        {
            new PanelUi.Item { Box = new Box(0, 0, 100, 30), Enabled = true },
            new PanelUi.Item { Box = new Box(120, 0, 100, 30), Enabled = true },
            new PanelUi.Item { Box = new Box(0, 50, 100, 30), Enabled = true },
            new PanelUi.Item { Box = new Box(120, 50, 100, 30), Enabled = false },
        };
        Check(PanelUi.Next(grid, 0, PanelUi.PadDir.Right) == 1 && PanelUi.Next(grid, 0, PanelUi.PadDir.Down) == 2, "pad: right and down go to the neighbours");
        Check(PanelUi.Next(grid, 1, PanelUi.PadDir.Down) == 2, "pad: down skips a disabled button and takes the nearest one below");
        Check(PanelUi.Next(grid, 0, PanelUi.PadDir.Up) == 0 && PanelUi.Next(grid, 0, PanelUi.PadDir.Left) == 0, "pad: nothing that way: the focus stays");

        var a = new V3(5e6, 3e6, 1e6);
        var t = new RouteTracker { Avoid = false };
        t.Update("Far", a + new V3(4e7, 0, 0), true, a, V3.Zero, 10, 50000);
        var lim = new RouteLimits();
        var ui = new PanelUi { PadActive = true };
        var c = new MeasureCanvas();
        var names = new List<string>();
        PlanPanel.RouteHit Frame(PanelUi.PadDir move, bool aDown)
        {
            ui.Input(c, float.NaN, float.NaN, false, false, false);
            ui.Pad(move, aDown);
            return PlanPanel.RoutePanel(ui, 0, 0, 600, 1080, 20, t.Path, lim, 50000, 10, "Ctrl+M");
        }
        // A held as the panel opens (the A that opened it): letting go presses nothing
        var h = Frame(PanelUi.PadDir.None, true);
        h = Frame(PanelUi.PadDir.None, false);
        Check(ui.Focus == 0 && !h.CopyGps && !h.Cancel && !h.Changed, "pad: the panel opens focused on its first control, and the A that opened it presses nothing");
        // left / right on the top speed slider change it
        int slider = -1;
        for (int i = 0; i < ui.Drawn.Count; i++) if (ui.Drawn[i].Slider) { slider = i; break; }
        ui.Focus = slider;
        Frame(PanelUi.PadDir.None, false);
        h = Frame(PanelUi.PadDir.Left, false);
        Check(slider >= 0 && h.Changed && lim.MaxSpeed > 0 && lim.MaxSpeed < 50000, "pad: left on the speed slider lowers the cap " + lim.MaxSpeed.ToString("0"));
        // down to COPY GPS LIST, then A down and up presses it
        var en = c.Find("COPY GPS LIST", 0);
        bool OnEngage() => ui.Focus >= 0 && ui.Focus < ui.Drawn.Count && ui.Drawn[ui.Focus].Box.Contains(en.X + 2, en.Y + 5);
        for (int i = 0; i < 40 && !OnEngage(); i++)
        {
            Frame(PanelUi.PadDir.Down, false);
            Frame(PanelUi.PadDir.None, false);
            if (!OnEngage() && ui.Focus >= 0 && ui.Drawn[ui.Focus].Box.Bottom > en.Y) { Frame(PanelUi.PadDir.Left, false); Frame(PanelUi.PadDir.None, false); }
        }
        Check(OnEngage(), "pad: down reaches COPY GPS LIST");
        h = Frame(PanelUi.PadDir.None, true);
        Check(!h.CopyGps, "pad: A pressing down doesn't press yet");
        h = Frame(PanelUi.PadDir.None, false);
        Check(h.CopyGps && !h.Cancel, "pad: letting A go presses COPY GPS LIST");
        // the focus is only on screen while the controller has the panel
        ui.PadActive = false;
        h = Frame(PanelUi.PadDir.Down, true); h = Frame(PanelUi.PadDir.None, false);
        Check(!h.CopyGps, "pad: with the controller elsewhere, A presses nothing");
    }

    private static void Themes()
    {
        Check(MapTheme.Find("tachi") == MapTheme.Tachi && MapTheme.Find("Solar HUD") == MapTheme.Tachi && MapTheme.Find("nonsense") == MapTheme.Classic, "themes: found by name, unknown = Classic");
        {
            // palettes: a theme's shapes with another's colours, the player's colours over them, built-ins untouched
            var t = MapTheme.Make(MapTheme.Tachi, MapTheme.Unn, new Dictionary<string, int> { ["Burn"] = 0x123456 });
            Check(t.Style == ThemeStyle.Tachi && t.Name == "Tachi" && t.Base == MapTheme.Tachi, "palette: keeps the theme's name and style");
            Check(t.Accent.R == MapTheme.Unn.Accent.R && t.Burn.R == 0x12 && t.Burn.B == 0x56 && MapTheme.Tachi.Burn.R != 0x12, "palette: other theme's colours, own colour on top, built-in unchanged");
            Check(t.Bg.A == MapTheme.Unn.Bg.A && t.Next() == MapTheme.Unn, "palette: opacity kept, K moves to the next built-in");
            bool slots = true; foreach (var (k, _) in MapTheme.Slots) slots &= t.Set(k, t.Get(k));
            Check(slots && MapTheme.ParseHex("#abc", out int h3) && h3 == 0xAABBCC && !MapTheme.ParseHex("zz", out _), "palette: every slot set and read, hex parsed");
            var ms = new MapSettings { Theme = "Protogen" };
            ms.Palettes["Protogen"] = "Belter"; ms.ColorsOf("Protogen")["Ship"] = 0xFF00FF;
            var f = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sdx2map-palette-test.cfg");
            ms.Save(f);
            var back = MapSettings.Load(f);
            var look = back.Look("Protogen");
            Check(look.Style == ThemeStyle.Protogen && look.Accent.R == MapTheme.Belter.Accent.R && look.Ship.R == 255 && look.Ship.G == 0,
                "palette: palette and colours saved per theme");
            Check(back.Look("Tachi").Accent.R == MapTheme.Tachi.Accent.R, "palette: other themes keep their own");
            // a file saved before OPA and Belter changed names keeps the looks it chose
            System.IO.File.WriteAllText(f, "Theme=OPA\nPalette.Tachi=Belter\nColor.OPA.Ship=#FF00FF\n");
            var old = MapSettings.Load(f);
            Check(old.Theme == "Belter" && old.Palettes["Tachi"] == "OPA" && old.ColorsOf("Belter")["Ship"] == 0xFF00FF, "themes: an older file's OPA and Belter choices follow the looks");
            old.Save(f); var again = MapSettings.Load(f);
            Check(again.Theme == "Belter" && again.Palettes["Tachi"] == "OPA", "themes: a file saved since is read as written");
        }
        {
            var leg = RoutePath.Make("T", V3.Zero, new V3(4e9, 0, 0), V3.Zero, 30, 50000, null, 0).First;
            bool inv = true;
            foreach (double f in new[] { 0.05, 0.3, 0.5, 0.8, 0.99 }) { double t = leg.Eta * f; inv &= Math.Abs(leg.TimeAt(leg.AlongAt(t)) - t) < 1; }
            Check(inv, "route: TimeAt is the inverse of AlongAt (for the pinned T+ marks)");
        }
        {
            // water, a worked example (a drive of 0.87 MW; the plugin reads the real figures from the ship): 0.87 / (efficiency 10 x water 0.00156) = 55.8 L/s at 100 %, burning and braking only
            double rate = 0.87 / (10 * 0.00156);
            Check(Math.Abs(rate - 55.77) < 0.05, "fuel: a 0.87 MW drive burns 55.8 L/s");
            var fp = RoutePath.Make("T", V3.Zero, new V3(4e9, 0, 0), V3.Zero, 30, 50000, null, 0);
            var fl = fp.First;
            double full = RouteFuel.Litres(fp, 30, rate), half = RouteFuel.Litres(fp, 60, rate);
            Check(Math.Abs(full - (fl.BurnTime + fl.BrakeTime) * rate) < 1 && fl.CoastTime > 0, "fuel: litres = burn + brake time x rate (none on the coast)");
            Check(Math.Abs(half - full / 2) < 1, "fuel: half the thrust share burns half the water");
            Check(RouteFuel.Low(1000, 10000, 950) && !RouteFuel.Low(5000, 10000, 1000) && !RouteFuel.Low(1000, 0, 500) && RouteFuel.Low(100, 10000, 500),
                "fuel: warns below 10 % left (and when it runs dry), not without tanks");
            Check(RouteFuel.Volume(512) == "512 L" && RouteFuel.Volume(12_300) == "12.3 kL" && RouteFuel.Volume(2_500_000) == "2.50 ML", "fuel: volume text");
        }
        Check(MapTheme.Classic.Next() == MapTheme.Tachi && MapTheme.Tachi.Next() == MapTheme.Unn && MapTheme.Unn.Next() == MapTheme.Belter && MapTheme.Belter.Next() == MapTheme.Protogen && MapTheme.Protogen.Next() == MapTheme.Opa && MapTheme.Opa.Next() == MapTheme.Classic, "themes: Next cycles through all six");
        Check(MapTheme.Find("opa") == MapTheme.Opa && MapTheme.Match("green") == MapTheme.Opa && MapTheme.Opa.Style == ThemeStyle.Contact && !MapTheme.Opa.Hud, "themes: OPA found by name and colour, the contact chart style");
        Check(MapTheme.Find("protogen") == MapTheme.Protogen && MapTheme.Match("cyan") == MapTheme.Protogen && MapTheme.Protogen.Style == ThemeStyle.Protogen && !MapTheme.Protogen.Hud, "themes: Protogen found by name and colour, its own style");
        Check(MapTheme.Find("unn") == MapTheme.Unn && MapTheme.Find("Belter") == MapTheme.Belter, "themes: UNN and Belter found by name");
        Check(MapTheme.Match("mcrn") == MapTheme.Tachi && MapTheme.Match("navy") == MapTheme.Unn && MapTheme.Match("un") == MapTheme.Unn
            && MapTheme.Match("belt") == MapTheme.Belter && MapTheme.Match("ceres") == MapTheme.Opa && MapTheme.Match("salvage") == MapTheme.Belter && MapTheme.Match("classic") == MapTheme.Classic && MapTheme.Match("purple") == null, "themes: faction words pick a theme");
        Check(MapTheme.Unn.Style == ThemeStyle.Naval && MapTheme.Belter.Style == ThemeStyle.Belter && MapTheme.Tachi.Hud && !MapTheme.Unn.Hud, "themes: each has its own style");
        var dir = Path.Combine(Path.GetTempPath(), "sdx2map-theme-test.ini");
        var st = new MapSettings { Theme = "Tachi" }; st.Save(dir);
        Check(MapSettings.Load(dir).Theme == "Tachi", "themes: saved and loaded");
        Check(MapSettings.NearestGrid(1800) == 2000 && MapSettings.NearestGrid(70) == 50 && MapSettings.NearestGrid(-3) == 2000 && MapSettings.NearestGrid(1e9) == 20000, "default zoom: odd values snap to a choice");
        new MapSettings { DefaultGridKm = 500 }.Save(dir);
        Check(MapSettings.Load(dir).DefaultGridKm == 500, "default zoom: saved and loaded");
        // key bindings
        var kc = KeyCombo.Parse("shift+ctrl+m");
        Check(kc.Ctrl && kc.Shift && !kc.Alt && kc.Key == "m" && kc.ToString() == "Ctrl+Shift+m", "keys: parse any order and case");
        Check(KeyCombo.Parse("Ctrl+Alt+OemQuestion").Display == "Ctrl+Alt+/" && KeyCombo.Parse("Ctrl+Alt+/").Key == "OemQuestion", "keys: / shown and read back");
        Check(KeyCombo.Parse("Alt+5").Key == "D5" && KeyCombo.Parse("Alt+D5").Display == "Alt+5", "keys: digits");
        Check(KeyCombo.Parse("ExtraButton1").Display == "Mouse 4" && KeyCombo.Parse("mouse5").Key == "ExtraButton2" && KeyCombo.Parse("Shift+Mouse 4").ToString() == "Shift+ExtraButton1", "keys: side mouse buttons");
        Check(KeyCombo.Parse("None").IsNone && KeyCombo.Parse("Ctrl+").IsNone && KeyCombo.Parse("").ToString() == "None" && KeyCombo.Parse("None").Display == "unbound", "keys: unbound");
        Check(KeyCombo.Parse("Shift+M").Equals(KeyCombo.Parse("shift+m")) && !KeyCombo.Parse("Shift+M").Equals(KeyCombo.Parse("Ctrl+Shift+M")), "keys: equality is exact on modifiers");
        var kd = new MapSettings();
        Check(kd.KeyMap == "Shift+M" && kd.KeyPlan == "Ctrl+M" && kd.KeyPin == "Alt+M" && kd.KeyCopy == "Ctrl+Shift+M", "keys: defaults leave M alone to the game");
        var ks = new MapSettings { KeyMap = "F8", KeyCopy = "None" }; ks.Save(dir);
        var kl = MapSettings.Load(dir);
        Check(!kd.OnlyInCockpit, "only-in-cockpit: off by default");
        new MapSettings { OnlyInCockpit = true }.Save(dir);
        Check(MapSettings.Load(dir).OnlyInCockpit, "only-in-cockpit: saved and loaded");
        ks.Save(dir); kl = MapSettings.Load(dir);
        Check(kl.KeyMap == "F8" && kl.KeyCopy == "None" && kl.KeyPin == "Alt+M", "keys: saved and loaded");
        File.WriteAllText(dir, "PreviewKey=N" + Environment.NewLine);
        var ko = MapSettings.Load(dir);
        Check(ko.KeyMap == "Shift+N" && ko.KeyPlan == "Ctrl+N" && ko.KeyPin == "Alt+N" && ko.KeyCopy == "Ctrl+Shift+N", "keys: an old PreviewKey carries over");
        {
            // a background inside a cut-corner frame: nothing in the cut corners, all of the middle filled
            var rec = new RecordCanvas();
            var fb = new Box(100, 50, 400, 200);
            PanelStyle.FillInside(rec, fb, fb, 14, 34, new MapColor(0, 0, 0, 200));
            bool inside = true; double area = 0;
            foreach (var r in rec.Rects)
            {
                area += r.W * r.H;
                foreach (var (px2, py2) in new[] { (r.X, r.Y), (r.X + r.W, r.Y), (r.X, r.Y + r.H), (r.X + r.W, r.Y + r.H) })
                {
                    float dl = px2 - fb.X, dr = fb.Right - px2, dt = py2 - fb.Y, db = fb.Bottom - py2;
                    if (dl + dt < 14 - 0.01f || dr + dt < 34 - 0.01f || dr + db < 14 - 0.01f || dl + db < 14 - 0.01f) inside = false;
                }
            }
            double want = 400.0 * 200 - 3 * 14 * 14 / 2.0 - 34 * 34 / 2.0;
            Check(inside && Math.Abs(area - want) / want < 0.02 && rec.Rects.Count < 80, "panels: a background stays inside its cut-corner frame");
            rec.Rects.Clear();
            PanelStyle.FillInside(rec, new Box(100, 50, 400, 20), fb, 14, 34, new MapColor(0, 0, 0, 200));
            bool clipped = true; foreach (var r in rec.Rects) if (r.Y < 50 || r.Y + r.H > 70.01f || r.X + r.W > fb.Right - (34 - (r.Y - 50)) + 0.01f) clipped = false;
            Check(clipped && rec.Rects.Count > 0, "panels: a title bar in the frame's top keeps inside its cut corners");
        }
        MapTheme.Current = MapTheme.Tachi;
        Check(PlanPanel.Panel.A == MapTheme.Tachi.ApPanel.A, "themes: scene and panels read the current theme");
        MapTheme.Current = MapTheme.Classic;
    }

    private static void Trajectories()
    {
        var pts = new List<V3>();
        // at rest, straight to a point 1000 km away at 10 m/s²: arrives there
        bool ok = Trajectory.Predict(V3.Zero, V3.Zero, new[] { new V3(1e6, 0, 0) }, 10, 50000, 25e3, pts);
        Check(ok && V3.Distance(pts[pts.Count - 1], new V3(1e6, 0, 0)) < 100, "projection: reaches the destination from rest");
        double maxOff = 0; foreach (var q in pts) maxOff = Math.Max(maxOff, Math.Abs(q.Y) + Math.Abs(q.Z));
        Check(maxOff < 1, "projection: straight line when already lined up");
        // drifting sideways at 2 km/s: bends back and still arrives, off the straight line on the way
        ok = Trajectory.Predict(V3.Zero, new V3(0, 0, 2000), new[] { new V3(1e6, 0, 0) }, 10, 50000, 25e3, pts);
        maxOff = 0; foreach (var q in pts) maxOff = Math.Max(maxOff, q.Z);
        Check(ok && maxOff > 50e3 && maxOff < 400e3, "projection: sideways drift curves back to the route (" + (maxOff / 1e3).ToString("0") + " km out)");
        // through a waypoint first
        var wpS0 = new V3(5e5, 3e5, 0);
        ok = Trajectory.Predict(V3.Zero, V3.Zero, new[] { new V3(5e5, 3e5, 0), new V3(1e6, 0, 0) }, 10, 50000, 25e3, pts);
        double nearWp = double.MaxValue; foreach (var q in pts) nearWp = Math.Min(nearWp, V3.Distance(q, new V3(5e5, 3e5, 0)));
        Check(ok && nearWp < 40e3, "projection: passes the waypoint, then arrives");
        // flip and burn: stops at the waypoint (within the 2 km reach), then a straight leg on
        ok = Trajectory.Predict(V3.Zero, V3.Zero, new[] { wpS0, new V3(1e6, 0, 0) }, 10, 50000, 25e3, pts, phases: new List<byte>(), stops: true);
        nearWp = double.MaxValue; foreach (var q in pts) nearWp = Math.Min(nearWp, V3.Distance(q, wpS0));
        double off2 = 0; foreach (var q in pts) if (q.X > wpS0.X + 1e3) off2 = Math.Max(off2, V3.SegmentDistance(wpS0, new V3(1e6, 0, 0), q, out _));
        Check(ok && nearWp < 2500 && off2 < 5e3, "projection, flip and burn: stops at the waypoint (" + nearWp.ToString("0") + " m), then flies straight on (" + off2.ToString("0") + " m off)");
        // a curved route, the ship moving across it: an arc from its velocity onto the curve, then the curve
        var cleg = RoutePlan.Make("C", V3.Zero, new V3(2e6, 0, 0), V3.Zero, 10, 50000, through: new[] { new V3(1e6, 3e5, 0) });
        var jph = new List<byte>();
        ok = Trajectory.Join(V3.Zero, new V3(0, -3000, 0), cleg, 10, 50000, pts, jph);
        double minY = 0; foreach (var q in pts) minY = Math.Min(minY, q.Y);
        Check(ok && pts.Count == jph.Count && minY < -50e3 && V3.Distance(pts[pts.Count - 1], new V3(2e6, 0, 0)) < 1e3 && jph.Contains(Trajectory.Brake),
            "curve join: swings round from the drift (" + (minY / 1e3).ToString("0") + " km out), then the curve to its end");
        Check(!Trajectory.Join(V3.Zero, cleg.Dir * 3000, cleg, 10, 50000, pts, jph) && pts.Count == 0, "curve join: nothing to correct when already heading along it");
        // a sharp corner (the screenshot: past a waypoint, then most of the way back): arcs round it, no long overshoot
        var wpS = new V3(3e6, 0, 0); var destS = new V3(1.2e6, 1.2e6, 0);
        ok = Trajectory.Predict(V3.Zero, V3.Zero, new[] { wpS, destS }, 113, 50000, 25e3, pts);
        double past = 0; foreach (var q in pts) past = Math.Max(past, q.X - wpS.X);
        Check(ok && past < 300e3, "projection: sharp corner arcs round the waypoint (" + (past / 1e3).ToString("0") + " km past it)");
        int sharpTurns = 0;
        for (int i = 2; i < pts.Count; i++)
        {
            var a1 = (pts[i - 1] - pts[i - 2]).Normalized; var b1 = (pts[i] - pts[i - 1]).Normalized;
            if (a1.Length > 0.5 && b1.Length > 0.5 && a1.Dot(b1) < 0.5) sharpTurns++;
        }
        Check(sharpTurns == 0, "projection: no kinks over 60° between samples (" + sharpTurns + ")");
        Check(Math.Abs(Trajectory.SinHalfTurn(V3.Zero, new V3(1, 0, 0), new V3(2, 0, 0))) < 1e-9 && Math.Abs(Trajectory.SinHalfTurn(V3.Zero, new V3(1, 0, 0), V3.Zero) - 1) < 1e-9, "corner: straight 0, U-turn 1");
        Check(Trajectory.CornerSpeed(V3.Zero, new V3(1e6, 0, 0), new V3(2e6, 0, 0), 10, 50000) == 50000 && Trajectory.CornerSpeed(V3.Zero, new V3(1e6, 0, 0), V3.Zero, 10, 50000) < 2000, "corner: full speed straight on, slow for a U-turn");
        // phases: burn first, brake last, one per point
        var ph = new List<byte>();
        ok = Trajectory.Predict(V3.Zero, V3.Zero, new[] { new V3(1e6, 0, 0) }, 10, 50000, 25e3, pts, phases: ph);
        Check(ok && ph.Count == pts.Count && ph[0] == Trajectory.Burn && ph[ph.Count - 2] == Trajectory.Brake, "projection: phases burn → brake, one per point");
        ok = Trajectory.Predict(V3.Zero, V3.Zero, new[] { new V3(4e7, 0, 0) }, 10, 3000, 25e3, pts, phases: ph);
        Check(ok && ph.Contains(Trajectory.Coast), "projection: coasts at the top speed on a long trip");
        // no thrust known: the drift line only
        ok = Trajectory.Predict(V3.Zero, new V3(100, 0, 0), new[] { new V3(1e6, 0, 0) }, 0, 50000, 25e3, pts);
        Check(!ok && pts.Count == 2, "projection: no thrust, drift line, doesn't arrive");

        var snap = new MapSnapshot();
        for (int i = 0; i < 20000; i++) snap.RecordTrack(new V3(i * 1000.0, 0, 0), i * 1.0, 1e6);
        Check(snap.Track.Count <= 3000 && snap.Track[0].X == 0, "track: thinned under 3000 points, start kept");
        snap.Track.Clear();
        snap.RecordTrack(V3.Zero, 0, 1e6); snap.RecordTrack(new V3(50, 0, 0), 5, 1e6); snap.RecordTrack(new V3(5000, 0, 0), 0.2, 1e6);
        Check(snap.Track.Count == 1, "track: skips short moves and too-soon samples");
    }

    /// <summary>The ship's label in the small pinned map: drawn every frame, in the same spot while the speed digits change.</summary>
    private static double LastExit(RoutePlan l)
    {
        double d = 0; for (int i = 1; i <= l.Turns[l.Turns.Count - 1].ExitIndex; i++) d += V3.Distance(l.Curve[i - 1], l.Curve[i]);
        return d;
    }

    private static void LegLimits()
    {
        // the map is shown where the route crosses a sector border (a Nexus transfer)
        {
            var earth = SystemData.FindWorld("Earth").Pos; var mars = SystemData.FindWorld("Mars").Pos;
            var bp = RoutePath.Make("Mars", earth + new V3(0, 300e3, 0), mars + new V3(0, 200e3, 0), V3.Zero, 10, 50000, new List<Waypoint>(), 0);
            var h = RouteHandoff.Build(bp, bp.Start, 1L);
            var borders = new List<object[]>();
            foreach (object[] q in (object[])h[4]) if ((int)q[4] == RouteHandoff.Border) borders.Add(q);
            int crossings = 0; foreach (var l in bp.Legs) crossings += l.Crossings.Count;
            Check(crossings >= 2 && borders.Count == crossings && (string)borders[0][3] == "Border DX4 > DX1" && (string)borders[borders.Count - 1][3] == "Border DX1 > DX2"
                  && (int)((object[])((object[])h[4])[((object[])h[4]).Length - 1])[4] == RouteHandoff.Stop,
                "hand-off: each sector border on the way is a labelled point (" + string.Join(", ", borders.ConvertAll(q => (string)q[3])) + "), the stop still last");
            // the same route copied to the autopilot block and flown: its list's hand-off shows the same borders
            var bfl = FlightList.Parse(RoutePrint.GpsList(bp));
            var fh = RouteHandoff.Build(bfl.Points, 0, bp.Start, 1L);
            var fb = new List<string>();
            foreach (object[] q in (object[])fh[4]) if ((int)q[4] == RouteHandoff.Border) fb.Add((string)q[3]);
            Check(bfl.Error == null && fb.Count == borders.Count && fb[0] == "Border DX4 > DX1" && fb[fb.Count - 1] == "Border DX1 > DX2",
                "autopilot-list hand-off: the sector borders are labelled points too (" + string.Join(", ", fb) + ")");
        }

        var O = new V3(5e6, 0, 0);
        var b = O + new V3(3000e3, 0, 0);
        var wps = new List<Waypoint> { new Waypoint { Name = "W1", Pos = O + new V3(1000e3, 300e3, 0), User = true }, new Waypoint { Name = "W2", Pos = O + new V3(2000e3, 300e3, 0), User = true } };
        double full = 10;
        // the last leg at 30 % thrust and 800 m/s, the rest as the route says (100 %)
        var t = new RouteTracker();
        t.LegLimits["Dest"] = new LegLimit { ThrustPct = 30, BrakePct = 30, MaxSpeed = 800 };
        var caps = t.LegCapsFor(full, 1, 1, 50000, 50000);
        var plain = RoutePath.Make("Dest", O, b, V3.Zero, full, 50000, wps, 0);
        var own = RoutePath.Make("Dest", O, b, V3.Zero, full, 50000, wps, 0, RoutePlan.DefaultClearance, full, false, null, caps);
        var last = own.Legs[own.Legs.Count - 1];
        Check(own.Legs.Count == 3 && Math.Abs(last.MaxAccel - 3) < 1e-9 && Math.Abs(last.BrakeUsed - 3) < 1e-9 && last.PeakSpeed <= 800.5
              && Math.Abs(own.Legs[0].MaxAccel - full) < 1e-9 && own.Legs[1].PeakSpeed > 800 && own.Eta > plain.Eta,
            "legs: the last leg flies at its own 30 % and 800 m/s, the others at the route's (peak " + last.PeakSpeed.ToString("0") + " m/s, ETA " + Fmt.Time(plain.Eta) + " to " + Fmt.Time(own.Eta) + ")");
        Check(own.Legs[1].EndSpeed <= RouteCurve.TurnSpeed(wps[0].Pos, wps[1].Pos, b, 3, RouteExport.ArriveFor(wps[0].Pos, wps[1].Pos, b), 800) + 0.5,
            "legs: the turn onto the slow leg is planned on its lower thrust and speed (" + own.Legs[1].EndSpeed.ToString("0") + " m/s)");
        Check(RouteFuel.Litres(own, full, 1) < RouteFuel.Litres(plain, full, 1), "legs: a slower last leg burns less water");

        // parabolic: one leg through the points, each stretch planned on its own limits
        var pPlain = RoutePath.Make("Dest", O, b, V3.Zero, full, 50000, wps, 0, RoutePlan.DefaultClearance, full, true);
        var pOwn = RoutePath.Make("Dest", O, b, V3.Zero, full, 50000, wps, 0, RoutePlan.DefaultClearance, full, true, null, caps);
        var pl = pOwn.Legs[0];
        Check(pOwn.Legs.Count == 1 && pl.SegCaps != null && Math.Abs(pl.CapsOf(2).Accel - 3) < 1e-9 && pl.Turns.Count == 2 && pl.Turns[1].Speed <= 800.5 && pl.Turns[0].Speed > 800
              && pOwn.Eta > pPlain.Eta,
            "legs, parabolic: the last stretch at its own limits, its turn no faster than 800 m/s (turns " + pl.Turns[0].Speed.ToString("0") + ", " + pl.Turns[1].Speed.ToString("0") + " m/s, ETA " + Fmt.Time(pPlain.Eta) + " to " + Fmt.Time(pOwn.Eta) + ")");
        {
            double top = 0, endT = pl.Eta;
            // from the last turn's exit on: speed by the distance flown each step
            double dt = endT / 2000, exit = LastExit(pl);
            for (double tt = 0; tt < endT; tt += dt) { double s2 = pl.AlongAt(tt); if (s2 >= exit) top = Math.Max(top, (pl.AlongAt(tt + dt) - s2) / dt); }
            Check(top <= 801, "legs, parabolic: the last stretch is flown no faster than its cap (" + top.ToString("0") + " m/s)");
        }
        // the same limits for every leg: the plain plan
        var allSame = new RouteTracker(); foreach (var n in new[] { "W1", "W2", "Dest" }) allSame.LegLimits[n] = new LegLimit { ThrustPct = 50, BrakePct = 50 };
        var half = RoutePath.Make("Dest", O, b, V3.Zero, full, 50000, wps, 0, RoutePlan.DefaultClearance, full, true, null, allSame.LegCapsFor(full, 1, 1, 50000, 50000));
        var halfR = RoutePath.Make("Dest", O, b, V3.Zero, full * 0.5, 50000, wps, 0, RoutePlan.DefaultClearance, full * 0.5, true);
        Check(half.Legs[0].SegCaps == null && Math.Abs(half.Eta - halfR.Eta) < 1, "legs, parabolic: every leg at 50 % is the route at 50 % (" + half.Eta.ToString("0") + " vs " + halfR.Eta.ToString("0") + " s, " + half.Legs[0].MaxAccel + " " + half.Legs[0].BrakeUsed + " " + half.Legs[0].MaxSpeed + " / " + halfR.Legs[0].MaxAccel + " " + halfR.Legs[0].BrakeUsed + " " + halfR.Legs[0].MaxSpeed + ")");

        // the autopilot flying a parabolic route's list: the map gets the turn curves, through the route's own points
        {
            var gl = RoutePrint.GpsList(pPlain);
            var pr = FlightList.Parse(gl);
            var hh = RouteHandoff.Build(pr.Points, 0, O, 1L);
            var ln = (double[])hh[3]; var pp = (object[])hh[4];
            double n1 = double.MaxValue, n2 = double.MaxValue;
            for (int k = 0; k < ln.Length; k += 3) { var q = new V3(ln[k], ln[k + 1], ln[k + 2]); n1 = Math.Min(n1, V3.Distance(q, wps[0].Pos)); n2 = Math.Min(n2, V3.Distance(q, wps[1].Pos)); }
            var m1 = (object[])pp[0];
            Check(pr.Points.Count == 3 && ln.Length / 3 > 20 && n1 < 20e3 && n2 < 20e3 && V3.Distance(new V3((double)m1[0], (double)m1[1], (double)m1[2]), wps[0].Pos) < 20e3,
                "hand-off, autopilot list: a parabolic route is drawn as its turns, through the points (" + Km(n1) + ", " + Km(n2) + " off), not corner to corner");
        }
        // the flight list: cap, burn and brake on the point's line, read back as the leg's limits
        Check(new LegLimit { MaxSpeed = 800.7, ThrustPct = 30, BrakePct = 45 }.Terms() == "cap 800 burn 30 brake 45" && new LegLimit().Terms() == "", "legs: written as cap, burn and brake");
        var took = LegLimit.Take("stop cap 800 burn 30 wait 60 brake 45 face next", out string rest);
        Check(took != null && took.MaxSpeed == 800 && took.ThrustPct == 30 && took.BrakePct == 45 && rest == "stop wait 60 face next" && LegLimit.Take("stop wait 60", out _) == null,
            "legs: read back from a point's terms, the rest kept (" + rest + ")");
        var fl = FlightList.Parse("top 5000\nGPS:1 through within 500 cap 800 burn 30% brake 45 W1:1:2:3:\nGPS:2 stop Dest:4:5:6:\n");
        Check(fl.Error == null && fl.Points.Count == 2 && fl.Points[0].Terms == "cap 800 burn 30 brake 45" && fl.Points[0].Name == "W1", "flight list: burn and brake terms are read (" + fl.Points[0].Terms + ")");
        var list = RoutePrint.GpsList(own, double.NaN, 1, 1, new Dictionary<string, string> { ["Dest"] = t.LegLimits["Dest"].Terms() });
        Check(list.Contains(" cap 800 burn 30 brake 30 Dest:"), "flight list: the last leg's limits on the stop's line");
    }

    private static void Curves()
    {
        var O = new V3(5e6, 0, 0);
        var a = O; var b = O + new V3(2000e3, 0, 0); var bend = O + new V3(1000e3, 300e3, 0);

        // one bend point: straight to it, one turn burn through it, straight on
        var cv = RouteCurve.Build(a, new[] { bend }, b, 10, 50000, out var cturns);
        double near = double.MaxValue; foreach (var q in cv) near = Math.Min(near, V3.Distance(q, bend));
        Check(V3.Distance(cv[0], a) < 1 && V3.Distance(cv[cv.Count - 1], b) < 1 && near < 1 && cturns.Count == 1, "curve: starts, ends and passes through the bend (" + near.ToString("0") + " m)");
        {
            // the turn is one heading held at full thrust: from its entry at speed along the leg before, burning for its
            // time along that heading ends at its exit at the same speed along the leg after, through the bend half way
            var ct = cturns[0];
            var pos = ct.Entry; var vel = ct.In * ct.Speed; var acc = ct.Heading * 10; V3 half = pos;
            int steps = 2000; double dt = ct.BurnTime / steps;
            for (int k = 0; k < steps; k++) { pos = pos + vel * dt + acc * (dt * dt / 2); vel = vel + acc * dt; if (k == steps / 2 - 1) half = pos; }
            Check(V3.Distance(pos, ct.Exit) < 10 && (vel - ct.Out * ct.Speed).Length < 0.01 && V3.Distance(half, bend) < 10,
                "turn burn: one heading at full thrust for " + ct.BurnTime.ToString("0") + " s takes the ship from the leg before onto the leg after through the bend ("
                + V3.Distance(pos, ct.Exit).ToString("0") + " m off its exit, " + V3.Distance(half, bend).ToString("0") + " m off the bend)");
            Check(ct.Heading.Dot(ct.In + ct.Out) < 1e-9 && Math.Abs(ct.SinHalf - Trajectory.SinHalfTurn(a, ct.Corner, b)) < 1e-6 && ct.Cut > 0 && V3.Distance(ct.Corner, bend) > ct.Cut * 0.99,
                "turn burn: the heading is square to the speed (no speeding up or slowing), the corner just outside the bend (" + ct.Degrees.ToString("0.0") + " degrees, " + Km(ct.Cut) + " out)");
            // the autopilot works out the same turn from the corner and its reach
            double pb = RouteCurve.TurnSpeed(a, ct.Corner, b, 10, ct.Cut, 50000);
            Check(Math.Abs(pb - ct.Speed) < ct.Speed * 0.01, "turn burn: the autopilot plans it at the same speed (" + pb.ToString("0") + " vs " + ct.Speed.ToString("0") + " m/s)");
        }

        // a detour close to the start (Sol's on the way, the ship a fifth of the way there): the turn goes through it
        // without swinging out behind the start first, so it isn't held to a U-turn's crawl
        var far = O + new V3(18000e3, 0, 0); var side = O + new V3(3600e3, 900e3, 0);
        var dc = RouteCurve.Build(a, new[] { side }, far, 107, 50000, out _);
        double back = 0; foreach (var q in dc) back = Math.Min(back, (q - a).Dot(new V3(1, 0, 0)));
        double nearSide = double.MaxValue; foreach (var q in dc) nearSide = Math.Min(nearSide, V3.Distance(q, side));
        var dp = RoutePlan.Make("D", a, far, V3.Zero, 107, 50000, RoutePlan.DefaultClearance, 0, new[] { side });
        Check(back > -50e3 && nearSide < 1 && dp.CornerSpeed > 20000 && dp.Eta < 3600,
            "curve: a detour near the start doesn't swing back (" + (back / 1000).ToString("0") + " km behind, corner " + (dp.CornerSpeed / 1000).ToString("0.0") + " km/s, ETA " + (dp.Eta / 60).ToString("0") + " min)");

        // a bent leg: longer than the chord, planned along the arc, no faster than its corner speed
        var r = RoutePlan.Make("B", a, b, V3.Zero, 10, 50000, RoutePlan.DefaultClearance, 0, new[] { bend });
        double arc = 0; for (int i = 1; i < r.Curve.Count; i++) arc += V3.Distance(r.Curve[i - 1], r.Curve[i]);
        Check(r.Curved && Math.Abs(r.Distance - arc) < 1 && r.Distance > 2000e3 * 1.02, "curve: distance is the path's length (" + (r.Distance / 1000).ToString("0") + " km)");
        double rPlain = RoutePlan.Make("B", a, a + new V3(r.Distance, 0, 0), V3.Zero, 10, 50000).Eta;
        Check(!double.IsInfinity(r.CornerSpeed) && r.MaxSpeed == 50000 && r.Eta > rPlain + 1 && r.Eta < rPlain * 1.1 && Math.Abs(r.BurnTime + r.CoastTime + r.BrakeTime - r.Eta) < 0.01,
            "curve: slowed for the turn (" + r.CornerSpeed.ToString("0") + " m/s there), a little slower than a straight line as long (" + r.Eta.ToString("0") + " s; " + rPlain.ToString("0") + " straight)");
        // the water: a bent leg burns and brakes at every bend too, so more than its first burn and last brake; a straight one just those
        {
            var straight = RoutePlan.Make("B", a, b, V3.Zero, 10, 50000);
            Check(straight.FuelBurn == straight.BurnTime && straight.FuelBrake == straight.BrakeTime, "fuel: a straight leg burns for its burn and brake times");
            double turnBurn = 2 * r.CornerSpeed * r.Turns[0].SinHalf / 10;
            Check(r.FuelBurn > turnBurn + 1 && r.FuelBurn + r.FuelBrake <= r.Eta + 0.01 && r.FuelBrake > 0,
                "fuel: a bent leg counts its turn burn (" + turnBurn.ToString("0") + " s) as well as the burn and the brake (" + (r.FuelBurn + r.FuelBrake).ToString("0") + " s of thrust in " + r.Eta.ToString("0") + " s)");
            // range on the water in the tanks: 1000 L at 10 L/s and 20 m/s2 is 2000 m/s of speed in all: up to 1000 m/s and back down
            double rg = RouteFuel.Range(1000, 10, 20, 20, 20, 0, 50000);
            Check(Math.Abs(rg - 2 * 1000.0 * 1000 / (2 * 20)) < 1, "fuel range: burn to the speed the water allows, then brake (" + (rg / 1000).ToString("0") + " km)");
            Check(Math.Abs(RouteFuel.Range(1000, 10, 20, 10, 10, 0, 50000) - 2 * rg) < 1, "fuel range: half the thrust goes twice as far on the same water");
            Check(RouteFuel.Range(1000, 10, 20, 20, 20, 3000, 50000) == 0 && RouteFuel.Range(1000, 10, 20, 20, 20, 1000, 50000) > rg,
                "fuel range: the speed you have must be braked too (no water left over for it: 0)");
            Check(double.IsNaN(RouteFuel.Range(1e9, 10, 20, 20, 20, 0, 50000)) && double.IsNaN(RouteFuel.Range(1000, 0, 20, 20, 20, 0, 50000)), "fuel range: no ring when the water reaches the speed cap, or the drives' use isn't known");
            // a route as long as the range just empties the tanks
            var rp = RoutePath.Make("T", V3.Zero, new V3(rg, 0, 0), V3.Zero, 20, 50000, null, 0);
            Check(Math.Abs(RouteFuel.Litres(rp, 20, 10) - 1000) < 5, "fuel range: a route to the ring burns what's in the tanks (" + RouteFuel.Litres(rp, 20, 10).ToString("0") + " L of 1000)");
        }
        Check(Math.Abs(r.AlongAt(r.Eta) - r.Distance) < 1 && r.AlongAt(r.Eta / 2) > r.AlongAt(r.Eta / 4) && Math.Abs(r.AlongAt(r.TimeAt(r.Distance * 0.3)) - r.Distance * 0.3) < 50, "curve: place by time follows the slowed plan");
        // a tight bend beside the dock on a very long flight: slow there only (it was 52 hours for a 20 minute flight)
        {
            var lFar = a + new V3(34000e3, 0, 0);
            var lp = RoutePlan.Make("L", a, lFar, V3.Zero, 62, 50000, RoutePlan.DefaultClearance, 0, new[] { a + new V3(1500, 4000, 0), a + new V3(9000, 6000, 0) });
            double lPlain = RoutePlan.Make("L", a, lFar, V3.Zero, 62, 50000).Eta;
            Check(!double.IsInfinity(lp.CornerSpeed) && lp.CornerSpeed < 2000 && lp.Eta > lPlain && lp.Eta < lPlain + 300 && lp.PeakSpeed > 40000,
                "curve: a tight bend at the start costs minutes, not days (bend " + lp.CornerSpeed.ToString("0") + " m/s, " + (lp.Eta / 60).ToString("0") + " min; " + (lPlain / 60).ToString("0") + " straight)");
        }
        Check(V3.Distance(r.PointAt(0), a) < 1 && V3.Distance(r.PointAt(r.Distance), b) < 1, "curve: PointAt follows the arc end to end");

        // flip and burn: a leg per waypoint; parabolic: one leg through them all
        var wps = new List<Waypoint> { new Waypoint { Name = "W1", Pos = O + new V3(700e3, 200e3, 0), User = true }, new Waypoint { Name = "W2", Pos = O + new V3(1400e3, 100e3, 0), User = true } };
        var fb = RoutePath.Make("Dest", a, b, V3.Zero, 10, 50000, wps, 0);
        var pa = RoutePath.Make("Dest", a, b, V3.Zero, 10, 50000, wps, 0, RoutePlan.DefaultClearance, 0, true);
        Check(fb.Legs.Count == 3 && !fb.Curved && pa.Legs.Count == 1 && pa.Curved && pa.Final.Curved, "legs: flip and burn stops at each point, parabolic is one leg");
        Check(fb.Legs[0].ExitSpeed > 100 && fb.Legs[0].ExitSpeed < fb.Legs[0].PeakSpeed && fb.Legs[1].ClosingSpeed > 100 && fb.Final.ExitSpeed == 0,
            "legs: flip and burn slows to a turn speed at each point (" + fb.Legs[0].ExitSpeed.ToString("0") + " m/s), not a stop, and stops at the end");
        double tv = RouteCurve.TurnSpeed(a, O + new V3(700e3, 200e3, 0), O + new V3(1400e3, 100e3, 0), 10, 2000, 50000);
        double sh0 = Trajectory.SinHalfTurn(a, O + new V3(700e3, 200e3, 0), O + new V3(1400e3, 100e3, 0));
        Check(tv * tv * sh0 * sh0 / 20 <= 2000 + 1, "legs: the turn cuts the corner by no more than the 2 km reach (" + (tv * tv * sh0 * sh0 / 20).ToString("0") + " m)");
        Check(RouteCurve.TurnSpeed(a, O + new V3(1e6, 0, 0), O + new V3(2e6, 0, 0), 10, 2000, 50000) == 50000 && RouteCurve.TurnSpeed(a, O + new V3(1e6, 0, 0), a, 10, 2000, 50000) < 250,
            "legs: no slowing for a straight-on point, nearly a stop to double back");
        Check(pa.Eta < fb.Eta, "legs: parabolic is quicker than stopping at each point (" + pa.Eta.ToString("0") + " s vs " + fb.Eta.ToString("0") + " s)");
        // flying it by hand: straight to the first turn's start at its speed, then TURN on one heading, then on
        {
            var t1 = pa.Final.Turns[0]; var t2 = pa.Final.Turns[1];
            var st = BurnGuide.TurnStep(pa, a, V3.Zero, 10);
            Check(st != null && st.HasTurn && !st.InTurn && st.TurnName == "W1" && st.After == "W2" && V3.Distance(st.Real.Target, t1.Entry) < 1
                && Math.Abs(st.Real.EndSpeed - t1.Speed) < 0.01 && V3.Distance(st.From, a) < 1 && V3.Distance(st.To, t1.Corner) < 1,
                "hand turn: from the start, fly straight to the first turn's start, arriving at its speed (" + st.Real.EndSpeed.ToString("0") + " m/s)");
            // between two makings of the path (0.1 s) the aim stays put, drifting sideways at 50 m/s too
            {
                var slip = new V3(-t1.In.Z, 0, t1.In.X) * 50; V3 first = V3.Zero; double most = 0;
                for (int i = 0; i <= 6; i++)
                {
                    var at = a + slip * (i / 60.0);
                    var sn = BurnGuide.TurnStep(pa, at, slip, 10);
                    var am = BurnGuide.Aim(sn.From, sn.To, at, slip, 10, BurnGuide.Phase.Burn);
                    if (i == 0) first = am; else most = Math.Max(most, BurnGuide.Angle(first, am));
                }
                Check(most < 0.05, "hand turn: the aim mark doesn't shake between updates (" + most.ToString("0.000") + " deg)");
                var close30 = BurnGuide.Aim(V3.Zero, new V3(1e9, 0, 0), new V3(1e6, 30, 0), new V3(1000, 0, 0), 10, BurnGuide.Phase.Burn);
                Check(BurnGuide.Angle(close30, new V3(1, 0, 0)) < 1, "burn guide: 30 m off the line barely moves the mark");
            }
            var s1 = BurnGuide.TurnStep(pa, t1.Entry + t1.In * 1, t1.In * t1.Speed, 10);
            Check(s1 != null && s1.InTurn && Math.Abs(s1.TurnLeft - t1.BurnTime) < 1 && Math.Abs(s1.TurnPct - 100) < 0.5 && BurnGuide.TurnNext(s1).StartsWith("TURN ") && BurnGuide.TurnNext(s1).EndsWith("then on to W2"),
                "hand turn: at its start, TURN on the heading at full thrust for its whole burn (" + s1.TurnLeft.ToString("0") + " s, " + BurnGuide.TurnNext(s1) + ")");
            var half = RouteCurve.Along(t1, 0.5); var vHalf = (t1.In + t1.Out) * (t1.Speed / 2);
            var s2 = BurnGuide.TurnStep(pa, half, vHalf, 10);
            Check(s2 != null && s2.InTurn && Math.Abs(s2.TurnLeft - t1.BurnTime / 2) < t1.BurnTime * 0.05, "hand turn: half way round, half the burn left (" + s2.TurnLeft.ToString("0") + " of " + t1.BurnTime.ToString("0") + " s)");
            var s3 = BurnGuide.TurnStep(pa, t1.Exit + t1.Out * 1, t1.Out * t1.Speed, 10);
            Check(s3 != null && !s3.InTurn && s3.TurnName == "W2" && V3.Distance(s3.From, t1.Exit) < 1 && V3.Distance(s3.To, t2.Corner) < 1, "hand turn: through it, on to the next turn");
            var s4 = BurnGuide.TurnStep(pa, t2.Exit + t2.Out * 1, t2.Out * t2.Speed, 10);
            Check(s4 != null && !s4.HasTurn && s4.Real.EndSpeed == 0 && V3.Distance(s4.To, BurnGuide.HandLeg(pa).Target) < 1, "hand turn: after the last turn, straight on to the stop (" + (s4 == null ? "none" : s4.HasTurn + " " + s4.Real.EndSpeed + " " + Km(V3.Distance(s4.To, b))) + ")");
            Check(BurnGuide.TurnStep(fb, a, V3.Zero, 10) == null, "hand turn: a flip and burn route has none");
        }
        Check(RouteExport.Parse(RouteExport.Build(pa, 5), out var ex) && ex.Points.Count == 3 && ex.Points[0].Name == "W1" && ex.Points[1].Name == "W2" && ex.Points[0].Kind == "waypoint"
            && Math.Abs(ex.Points[0].Arrive - pa.Final.Turns[0].Cut) < 1 && V3.Distance(ex.Points[0].Pos, pa.Final.Turns[0].Corner) < 1,
            "legs: parabolic export is one point per turn (at its corner, reached within its cut), then the stop (" + ex.Points.Count + ")");
        bool beyond = false; var stop = ex.Points[ex.Points.Count - 1].Pos;
        for (int i = 0; i + 1 < ex.Points.Count; i++) if (V3.Distance(ex.Points[i].Pos, b) < V3.Distance(stop, b)) beyond = true;
        Check(!beyond, "legs: no turn point lies beyond the stop");

        // a bent leg in flip and burn mode
        var bends = new Dictionary<string, V3> { ["Dest"] = bend };
        var bp = RoutePath.Make("Dest", a, b, V3.Zero, 10, 50000, null, 0, RoutePlan.DefaultClearance, 0, false, bends);
        Check(bp.Legs.Count == 1 && bp.Final.Curved, "bend: the dragged leg curves");
        Check(RouteExport.Parse(RouteExport.Build(bp, 6), out ex) && ex.Points.Count == 2 && ex.Points[0].Name == "Bend to Dest", "bend: exported as one turn point");
        var past = RoutePath.Make("Dest", O + new V3(1500e3, 0, 0), b, V3.Zero, 10, 50000, null, 0, RoutePlan.DefaultClearance, 0, false, bends);
        Check(!past.Final.Curved, "bend: dropped once the ship is past it");

        // the tracker keeps bends across a replan and drops them on a new destination
        var t = new RouteTracker { Avoid = false };
        t.Update("Dest", b, true, a, V3.Zero, 10, 0);
        t.Bend("Dest", bend);
        t.Update("Dest", b, true, a, V3.Zero, 10, 0);
        Check(t.Path != null && t.Path.Final.Curved, "bend: the tracker plans through it");
        t.Update("Dest", b, true, a + new V3(1000, 0, 0), V3.Zero, 10, 0);
        Check(t.Bends.ContainsKey("Dest"), "bend: kept as the ship moves");
        t.Update("Other", O + new V3(0, 0, 900e3), true, a, V3.Zero, 10, 0);
        Check(t.Bends.Count == 0, "bend: dropped on a new destination");
        int rev = t.Revision; t.Curved = true;
        Check(t.Revision > rev, "legs: switching mode replans");
    }

    /// <summary>The route plan as text (RoutePrint): what the copy buttons put on the clipboard. Made-up places only.</summary>
    private static void Prints(string outDir)
    {
        var mars = SystemData.FindWorld("Mars");
        var from = mars.Pos + new V3(-2.5e6, 150e3, 0); var dest = mars.Pos + new V3(3.5e6, -200e3, 400e3);
        var t = new RouteTracker { Avoid = true };
        t.Update("Dock: Alpha", dest, true, from, V3.Zero, 14.7, 50000);
        t.AddUser("Rally point", mars.Pos + new V3(0, 1.6e6, 300e3));
        t.AccelScale = 0.6; t.BrakeScale = 0.8; t.SpeedCap = 20000;
        t.Update("Dock: Alpha", dest, true, from, V3.Zero, 14.7, 50000);
        var p = t.Path;
        Check(p != null && t.UserPoints.Count == 1, "print: a route with one waypoint of your own");
        bool read = RouteExport.Parse(RouteExport.Build(p, 1, "load", 0.6, 0.8), out var r);
        Check(read, "print: the plan's points list reads back");
        string gps = RoutePrint.GpsList(p, 125000, 0.6, 0.8);
        var lines = new List<string>(gps.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries));
        var gl = lines.FindAll(l => l.StartsWith("GPS:"));
        int plain = r.Points.FindAll(w => w.Kind != "curve").Count;
        Check(lines[0] == "# Protogen Systems Map Companion Route Planner: route to Dock  Alpha" && lines.TrueForAll(l => l.StartsWith("#") || l.StartsWith("GPS:") || l.StartsWith("top ") || l.StartsWith("burn ") || l.StartsWith("brake ")), "print: the list is comment lines, three settings and GPS lines only (" + lines[0] + ")");
        Check(gl.Count >= plain && gl.Count >= 2 && gl[gl.Count - 1].Contains(" stop within 500 ") && gl.FindAll(l => l.Contains(" stop ")).Count == 1 && gl.FindAll(l => l.Contains(" through ")).Count == gl.Count - 1, "print: every point is taken through but the last, the stop (" + gl.Count + ")");
        Check(lines.Contains("top 20000") && lines.Contains("burn 60") && lines.Contains("brake 80"), "print: top speed and the thrust shares as plain setting lines");
        bool form = true; int nth = 0;
        foreach (var l in gl)
        {
            var f = l.Split(':'); nth++;
            form &= f.Length == 6 && f[0] == "GPS" && f[5] == "" && f[1].StartsWith(nth + " ")
                && double.TryParse(f[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _)
                && double.TryParse(f[3], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _)
                && double.TryParse(f[4], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _);
        }
        Check(form, "print: every GPS line is GPS:n name:x:y:z: (a colon in a name is taken out)");
        Check(gl.Exists(l => l.Contains("Rally point") && l.Contains(" through ") && l.Contains(" within ")) && gps.Contains("water "), "print: your waypoint is a through point with its reach, and the water is in the list");
        Check(RoutePrint.GpsList(null) == "" && !gps.Contains("[") && !gps.Contains("command=") && !gps.Contains("wp="), "print: no route, no text; and nothing of a script's format in the list");
        File.WriteAllText(Path.Combine(outDir, "example-plan-gps.txt"), gps);

        // ---- the list read back, and an edited list turned into changes to the route
        // an edge mark stays off the MANUAL line
        {
            var keep = new Box(600, 40, 300, 60); float ky = 110, kpx = 16;
            BurnGuide.Clear(keep, kpx, 1080, 700, ref ky);
            float far = 500; BurnGuide.Clear(keep, kpx, 1080, 700, ref far);
            float side = 110; BurnGuide.Clear(keep, kpx, 1080, 100, ref side);
            float low = 990; BurnGuide.Clear(new Box(600, 1000, 300, 60), kpx, 1080, 700, ref low);
            float none = 110; BurnGuide.Clear(default(Box), kpx, 1080, 700, ref none);
            Check(ky == 100 + kpx * 4.5f && far == 500 && side == 110 && low == 1000 - kpx * 4.5f && none == 110,
                "cues: an edge mark by the MANUAL line moves below it (above it when the line is low); others stay put");
        }
        // the same list for NAVOS's Journey and as GPS lines alone
        string nav = RoutePrint.Journey("top 20000\nburn 60\nbrake 80\nGPS:1 through 1850 within 2000 Gate A:1:2:3:\nGPS:2 stop within 500 cap 800 wait 60 Dock:10:20.5:-30:\n");
        var navL = (nav ?? "").TrimEnd('\n').Split('\n');
        Check(navL.Length == 3 && navL[0].StartsWith("//") && navL[1] == "20000 true GPS:1 Gate A:1:2:3: 0.6" && navL[2] == "800 true GPS:2 Dock:10:20.5:-30: 0.6",
            "navos: a comment, then speed, stop, GPS and thrust per point; a cap lowers the speed; every point a stop");
        string arc = RoutePrint.Journey("GPS:1 through 900 Arc to Dock:1:2:3:\nGPS:2 through 900 Arc to Dock:4:5:6:\nGPS:3 stop Dock:7:8:9:\n");
        Check(arc.Contains("1 point.") && arc.Contains("2 arc points left out") && arc.TrimEnd('\n').EndsWith("50000 true GPS:1 Dock:7:8:9:"), "NAVOS: a curved leg's arc points are left out (" + arc + ")");
        Check(RoutePrint.Journey("top 500\nGPS:stop Dock:1:2:3:\n").TrimEnd('\n').EndsWith("500 true GPS:1 Dock:1:2:3:") && RoutePrint.Journey("fly there\n") == null && RoutePrint.Journey("top 5\n") == null,
            "navos: no thrust figure without a burn line; no steps from a list that can't be read or has no points");
        Check(RoutePrint.PlainGps("top 9\nGPS:1 through 80 within 200 Gate A:1:2:3:\nGPS:stop Dock:4:5:6:#FF00FF:\n") == "GPS:1 Gate A:1:2:3:\nGPS:2 Dock:4:5:6:\n",
            "gps lines: the points alone, numbered in flight order");
        Check(RoutePrint.As(gps, RoutePrint.Format.FlightList) == gps && RoutePrint.As("fly there", RoutePrint.Format.Navos) == "fly there"
            && RoutePrint.As(gps, RoutePrint.Format.Navos).Contains(" true GPS:") && !RoutePrint.As(gps, RoutePrint.Format.Gps).Contains("through")
            && RoutePrint.FormatOf("navos") == RoutePrint.Format.Navos && RoutePrint.FormatOf("x") == RoutePrint.Format.FlightList,
            "copy as: the flight list as it is, NAVOS steps or GPS lines; unread text is copied as it stands; an unknown setting is the flight list");
        var fl = FlightList.Parse(gps);
        Check(fl.Error == null && fl.Top == 20000 && fl.Burn == 60 && fl.Brake == 80 && double.IsNaN(fl.Clear) && fl.Points.Count == gl.Count, "edit: the planner's own list reads back (" + fl.Points.Count + " points)");
        Check(fl.Points[fl.Points.Count - 1].Stop && fl.Points[fl.Points.Count - 1].Name == "Dock Alpha" && fl.Points.Exists(q => q.Name == "Rally point" && !q.Stop), "edit: names and stop / through are read");
        var hand = FlightList.Parse("top 500\nclear 300\nGPS:1 through 80 within 200 cap 40 Gate A:1:2:3:\nGPS:stop wait 2m face back Dock:10:20.5:-30:#FF00FF:\n");
        Check(hand.Error == null && hand.Clear == 300 && hand.Points.Count == 2 && hand.Points[0].Name == "Gate A" && hand.Points[0].Terms == "cap 40"
            && hand.Points[1].Stop && hand.Points[1].Terms == "wait 2m face back" && hand.Points[1].Name == "Dock" && hand.Points[1].Pos.Z == -30, "edit: a hand-written list with cap, wait, face and clear");
        Check(FlightList.Parse("top fast\n").Error == "Line 1: top needs a number" && FlightList.Parse("fly there\n").Error.StartsWith("Line 1:") && FlightList.Parse("GPS:A:1:2:\n").Error != null, "edit: what can't be read is named by its line");

        var same = FlightList.Plan(gps, gps, p, t.TargetName, t.Target);
        Check(same.Ok && same.DestinationKept && same.Stops.Count == 2 && same.Stops[0].Name == "Rally point" && V3.Distance(same.Stops[0].Pos, t.UserPoints[0].Pos) < 1
            && same.Stops[1].Name == "Dock: Alpha" && V3.Distance(same.Stops[1].Pos, dest) < 1 && double.IsNaN(same.Top) && same.DetoursRemoved.Count == 0 && same.Terms.Count == 0,
            "edit: the list unchanged changes nothing (your waypoint and the destination itself, not the stop short of it)");

        string rally = gl.Find(l => l.Contains("Rally point"));
        string stopLine = gl[gl.Count - 1];
        // limits, a term on the waypoint, a new point before the stop
        string ed1 = gps.Replace("top 20000", "top 12000").Replace("burn 60", "burn 45")
            .Replace(rally, rally.Replace(" Rally point", " cap 900 Rally point").Replace("through", "stop wait 30 through"))
            .Replace(stopLine, "GPS:Gate:1000:2000:3000:\n" + stopLine);
        var e1 = FlightList.Plan(gps, ed1, p, t.TargetName, t.Target);
        Check(e1.Ok && e1.Top == 12000 && e1.Burn == 45 && double.IsNaN(e1.Brake) && e1.DestinationKept && e1.Stops.Count == 3 && e1.Stops[1].Name == "Gate" && e1.Stops[1].Pos.X == 1000,
            "edit: new limits and a new point before the stop (" + e1.Error + ")");
        Check(e1.Terms.TryGetValue("Rally point", out var rt) && rt == "stop wait 30 cap 900" && e1.Terms.Count == 1, "edit: stop, wait and cap on a waypoint are kept (" + rt + ")");
        string back = RoutePrint.GpsList(p, 125000, 0.6, 0.8, e1.Terms, 250);
        Check(back.Contains("\nclear 250\n") && back.Contains(" stop within ") && System.Text.RegularExpressions.Regex.IsMatch(back, @"GPS:\d+ stop within \d+ wait 30 cap 900 Rally point:"), "edit: the kept terms are written back on the point's line");
        var again = FlightList.Plan(back, back, p, t.TargetName, t.Target);
        Check(again.Ok && again.Terms.TryGetValue("Rally point", out var rt2) && rt2 == "stop wait 30 cap 900" && again.Clear == 250, "edit: and read again from that text");

        // the waypoint's line deleted, a new last line: a new destination
        string ed2 = gps.Replace(rally + "\n", "") + "GPS:stop face ahead New dock:5:6:7:\n";
        var e2 = FlightList.Plan(gps, ed2, p, t.TargetName, t.Target);
        Check(e2.Ok && !e2.DestinationKept && e2.Stops.Count == 2 && e2.Stops[0].Name == "Dock: Alpha" && e2.Stops[1].Name == "New dock" && e2.Terms["New dock"] == "face ahead",
            "edit: a line after the stop is the new destination, the old one a waypoint");
        var det = gl.FindAll(l => l.Contains("Detour "));
        if (det.Count > 0)
        {
            var e3 = FlightList.Plan(gps, gps.Replace(det[0] + "\n", ""), p, t.TargetName, t.Target);
            Check(e3.Ok && e3.DetoursRemoved.Count == 1 && e3.Stops.Count == 2, "edit: a detour's line deleted removes that detour");
        }
        string noName = gps.Replace(stopLine, "GPS:1:2:3:4:\n" + stopLine);
        var e4 = FlightList.Plan(gps, noName, p, t.TargetName, t.Target);
        Check(e4.Ok && e4.Stops.Count == 3, "edit: a point with no name gets one (" + (e4.Ok ? e4.Stops[1].Name : e4.Error) + ")");
        Check(!FlightList.Plan(gps, "top 5\n", p, t.TargetName, t.Target).Ok && !FlightList.Plan(gps, gps + "nonsense\n", p, t.TargetName, t.Target).Ok, "edit: no GPS line, or a line that can't be read: nothing is changed");
        // the route as handed to the System Map to draw
        {
            var ship = from + new V3(1000, 0, 0);
            var h = RouteHandoff.Build(p, ship, 123456789L);
            var line = (double[])h[3]; var pts = (object[])h[4];
            var stopAt = RouteExport.StopPoint(p, out _);
            var first = (object[])pts[0]; var lastPt = (object[])pts[pts.Length - 1];
            Check(h.Length == 6 && (int)h[0] == 1 && (string)h[1] == "Protogen Systems Map Companion Route Planner" && (string)h[2] == p.TargetName && (long)h[5] == 123456789L, "hand-off: version, owner, title and stamp");
            Check(line.Length % 3 == 0 && line.Length >= 9 && line[0] == ship.X && line[1] == ship.Y && line[2] == ship.Z
                  && V3.Distance(new V3(line[line.Length - 3], line[line.Length - 2], line[line.Length - 1]), stopAt) < 0.01, "hand-off: the line runs from the ship to the stop (" + line.Length / 3 + " points)");
            Check((string)first[3] == "Rally point" && (int)first[4] == RouteHandoff.Waypoint && (int)lastPt[4] == RouteHandoff.Stop && (string)lastPt[3] == p.TargetName
                  && first.Length == 5 && first[0] is double, "hand-off: your waypoint first, the stop last, primitives only");
            Check(RouteHandoff.Build(null, ship, 1) == null, "hand-off: no route, nothing handed");
        }
        // the flight list the autopilot block flies, as pbRead from its Custom Data and handed to the map
        {
            string cd = "top 5000\nGPS:through Old top:1:2:3:\n[Nav Config]\nMaxSpeed=3\n[Nav Flight List]\nburn 80\nGPS:through A:1000:0:0:\nGPS:stop wait 30 B:2000:0:0:\nGPS:C:3000:500:0:\n"
                + "[Nav Log]\nGPS:not a point:9:9:9:\n[Nav Status]\nscript=Route Autopilot\nstate=flying\npoint=2\npoints=4\n";
            var pbRead = FlightList.Parse(FlightList.Section(cd));
            Check(pbRead.Error == null && pbRead.Points.Count == 4 && pbRead.Points[0].Name == "Old top" && pbRead.Points[3].Name == "C" && pbRead.Top == 5000 && pbRead.Burn == 80,
                "block: the list is the lines above any tag and under the Flight List tag, nothing from the config or the log (" + pbRead.Error + ", " + pbRead.Points.Count + ")");
            Check(pbRead.Points[1].Through && !pbRead.Points[1].Stop && pbRead.Points[2].Stop && !pbRead.Points[2].Through && !pbRead.Points[3].Through, "block: through and stop are told apart");
            Check(FlightList.Status(cd, out string pbSt, out int pbPt) && pbSt == "flying" && pbPt == 2, "block: the script's status is pbRead (" + pbSt + ", " + pbPt + ")");
            Check(!FlightList.Status("[Other Status]\nscript=Something else\nstate=flying\npoint=1\n", out _, out _) && !FlightList.Status("GPS:A:1:2:3:\n", out _, out _) && !FlightList.Status(null, out _, out _),
                "block: another script's status, or none, is not ours");
            Check(FlightList.Parse(FlightList.Section("[Flight List]\nGPS:A:1:2:3:\n")).Points.Count == 1, "block: the plain [Flight List] tag is pbRead too");
            var pbShip = new V3(-500, 0, 0);
            var pbH = RouteHandoff.Build(pbRead.Points, 1, pbShip, 77L);
            var pbLine = (double[])pbH[3]; var pbPts = (object[])pbH[4];
            Check((int)pbH[0] == 1 && (string)pbH[2] == "C" && (long)pbH[5] == 77L && pbLine.Length == 12 && pbLine[0] == -500 && pbLine[3] == 1000 && pbLine[9] == 3000,
                "block hand-off: the line runs from the ship through the points still ahead (" + pbLine.Length / 3 + ")");
            Check(pbPts.Length == 3 && (int)((object[])pbPts[0])[4] == RouteHandoff.Waypoint && (string)((object[])pbPts[0])[3] == "A"
                && (int)((object[])pbPts[1])[4] == RouteHandoff.Stop && (int)((object[])pbPts[2])[4] == RouteHandoff.Stop, "block hand-off: through points are waypoints, the rest stops");
            // while the block flies: its list, until the plan is changed; then the plan, until it is sent or cancelled
            {
                var shownP = new ShownPlan(); var trk = new RouteTracker { Avoid = false };
                string flown = ShownPlan.Of(pbRead.Points);
                Check(shownP.Plan(false, null, null, 0) && !shownP.Plan(true, flown, ShownPlan.Of(trk), 1), "shown plan: the flown list with no plan");
                trk.Update("Far", new V3(9e6, 0, 0), true, V3.Zero, V3.Zero, 50, 5000);
                string plan0 = ShownPlan.Of(trk);
                Check(plan0 != null && shownP.Plan(true, flown, plan0, 2), "shown plan: a plan made in flight is shown");
                trk.AddUser("Waypoint 1", new V3(3e6, 2e6, 0));
                Check(ShownPlan.Of(trk) != plan0 && shownP.Plan(true, flown, ShownPlan.Of(trk), 3), "shown plan: an added waypoint is shown");
                Check(shownP.Plan(false, null, ShownPlan.Of(trk), 4) && shownP.Plan(true, flown, ShownPlan.Of(trk), 5), "shown plan: a short gap keeps the edit");
                Check(!shownP.Plan(true, flown + "x", ShownPlan.Of(trk), 6), "shown plan: sent to the block, its list is shown");
                trk.MoveUser(0, new V3(3e6, 3e6, 0));
                Check(shownP.Plan(true, flown + "x", ShownPlan.Of(trk), 7) && !shownP.Plan(true, flown + "x", null, 8), "shown plan: moved it shows, cancelled the list is back");
                {
                    var cut = new System.Collections.Generic.List<FlightList.Point>(pbRead.Points); cut.RemoveAt(0);
                    cut.Insert(0, new FlightList.Point { Name = ShownPlan.Inserted, Pos = new V3(1, 2, 3) });
                    var shownQ = new ShownPlan(); shownQ.Plan(true, flown, null, 0);
                    Check(cut.Count > 1 && shownQ.Plan(true, flown, ShownPlan.Of(trk), 1) && shownQ.Plan(true, ShownPlan.Of(cut), ShownPlan.Of(trk), 2), "shown plan: a dodge put into the flown list keeps the edit on the map");
                }
                Check(!shownP.Plan(true, flown, ShownPlan.Of(trk), 100), "shown plan: a new flight starts with its list");
            }
            Check(((object[])RouteHandoff.Build(pbRead.Points, 99, pbShip, 1)[4]).Length == 1 && RouteHandoff.Build(new System.Collections.Generic.List<FlightList.Point>(), 0, pbShip, 1) == null,
                "block hand-off: a point past the end is the last one; an empty list hands nothing");
        }
        // the route's start follows a ship that isn't under way on it
        {
            var ft = new RouteTracker { Avoid = false, FollowShip = true };
            var farDest = new V3(5000e3, 0, 0);
            ft.Update("Far", farDest, true, V3.Zero, V3.Zero, 10, 1000);
            ft.Update("Far", farDest, true, new V3(0, 300, 0), V3.Zero, 10, 1000);
            bool kept = ft.PlanFrom.Length < 1;
            ft.Update("Far", farDest, true, new V3(0, 40e3, 0), new V3(0, 5, 0), 10, 1000);
            bool moved = Math.Abs(ft.PlanFrom.Y - 40e3) < 1;
            ft.Update("Far", farDest, true, new V3(50e3, 60e3, 0), new V3(500, 0, 0), 10, 1000);
            Check(kept && moved && Math.Abs(ft.PlanFrom.Y - 40e3) < 1, "route start: follows the ship at rest (past 500 m), stays put once under way");
        }
        // flying by hand: the MANUAL line and the heads-up before a turn
        {
            // the cues while the autopilot flies: for the list in its block
            {
                var rd = FlightList.Parse("top 20000\nburn 50\nbrake 80\nGPS:1 through 1850 within 2000 Rally:1000000:0:0:\nGPS:2 stop within 500 cap 800 Gate:1000000:1000000:0:\nGPS:3 stop within 500 Dock:3000000:1000000:0:\n");
                var ap = AutopilotPath.Make(rd, 0, V3.Zero, V3.Zero, 100, 50000);
                Check(rd.Error == null && ap.Legs.Count == 3 && ap.Waypoints.Count == 2 && ap.TargetName == "Dock" && ap.First.MaxAccel == 50 && ap.First.BrakeAccel == 80 && ap.First.MaxSpeed == 20000
                    && ap.First.EndSpeed > 0 && ap.First.EndSpeed <= 1850 && ap.Legs[1].MaxSpeed == 800 && ap.Legs[1].EndSpeed == 0 && ap.Eta > 0, "autopilot cues: the list's speeds, thrust, cap and stops");
                // a stop by a world is flown to as written: nothing more is taken off it
                var vw = SystemData.FindWorld("Vesta"); var vAt = vw.Pos + new V3(15000, 0, 0);
                var one = FlightList.Parse("GPS:1 stop within 500 Vesta:" + (vAt.X.ToString("R", System.Globalization.CultureInfo.InvariantCulture)) + ":" + vAt.Y.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + ":" + vAt.Z.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + ":\n");
                var vp2 = AutopilotPath.Make(one, 0, vAt + new V3(1e6, 0, 0), V3.Zero, 100, 50000);
                Check(V3.Distance(BurnGuide.HandLeg(vp2).Target, vAt) < 1, "autopilot cues: to the list's own stop, not short of it");
                // half way and fast: braking as soon as the nose has come round, whatever the plan says; burning with it ahead
                var mid = AutopilotPath.Make(FlightList.Parse("GPS:1 stop Far:10000000:0:0:\n"), 0, V3.Zero, new V3(5000, 0, 0), 100, 50000);
                V3 Aimed(V3 v, V3 nose, out BurnGuide.Phase ph) { var mp = AutopilotPath.Make(FlightList.Parse("GPS:1 stop Far:10000000:0:0:\n"), 0, V3.Zero, v, 100, 50000); ph = AutopilotPath.Guide(mp, V3.Zero, v, nose, V3.Zero, out var am); return am; }
                V3 fwd = new V3(1, 0, 0);
                var am1 = Aimed(new V3(5000, 0, 0), fwd, out var ph1); var am2 = Aimed(new V3(5000, 0, 0), fwd * -1, out var ph2);
                Check(ph1 == BurnGuide.Phase.Burn && am1.X > 0.999 && ph2 == BurnGuide.Phase.Brake && am2.X < -0.99, "autopilot cues: braking once it has flipped");
                var am3 = Aimed(new V3(20000, 85, 0), fwd, out var ph3);
                Check(ph3 == BurnGuide.Phase.Burn && BurnGuide.Angle(am3, fwd) < 1, "autopilot cues: a little drift moves the mark a little, as it does the script's nose (" + BurnGuide.Angle(am3, fwd).ToString("0.0") + " deg)");
                Check(AutopilotPath.Resting(rd, 2, new V3(3000000, 1000000, 100), new V3(1, 0, 0)) && !AutopilotPath.Resting(rd, 2, new V3(3000000, 1000000, 100), new V3(50, 0, 0)) && !AutopilotPath.Resting(rd, 0, new V3(1000000, 0, 0), V3.Zero), "autopilot cues: at rest at a stop, not at a through point");
                var noThrust = AutopilotPath.Make(rd, 0, V3.Zero, new V3(1000, 0, 0), 0, 0);
                Check(noThrust != null && noThrust.Legs.Count == rd.Points.Count && noThrust.Distance > 0 && !noThrust.First.HasBurnPlan && AutopilotPath.Make(null, 0, V3.Zero, V3.Zero, 1, 0) == null, "autopilot cues: the HUD line's route without thrust known, none without a list");
                // two points of a list at one place (a stop, then the detour out from it) don't lose the time to the destination
                var twice = FlightList.Parse("GPS:1 stop Hygeia:1000000:0:0:\nGPS:2 through Detour:1000000:0:0:\nGPS:3 stop Dock:1000000:0:9000000:\n");
                var tw = AutopilotPath.Make(twice, 0, V3.Zero, V3.Zero, 100, 50000);
                Check(tw.Eta > 0 && tw.Legs[1].Eta == 0, "top panel: the ETA is there with two points at one place (" + Fmt.Time(tw.Eta) + ")");
                Check(ManualGuide.Text("Dock", 0, 3, "A", new V3(1e6, 0, 0), "B", new V3(2e6, 0, 0), V3.Zero, V3.Zero, 1e6, double.NaN, null, out _, true).EndsWith("ETA --"), "top panel: an ETA that isn't known says so");
                var fs = new MapSnapshot { HasShip = true, ShipVel = new V3(13500, 0, 0), MaxAccel = 100, WaterRate = 1, Water = 500, WaterCap = 1000 };
                var fi = FlightInfo.Make(tw, fs, BurnGuide.Phase.Brake, true, FlightInfo.Borders(tw));
                Check(fi.Status == "AUTOPILOT  BRAKE" && fi.Rows.Exists(r => r.Label == "ETA" && r.Value == Fmt.Time(tw.Eta)) && fi.Rows.Exists(r => r.Label == "Next" && r.Value == "Hygeia (1 of 3)") && fi.Rows.Exists(r => r.Label == "Border"), "flight info: destination, ETA, next point and border");
                Check(FlightInfo.Make(null, fs, BurnGuide.Phase.None, false, null) == null, "flight info: none without a route");
                var fc = new MeasureCanvas();
                Check(Math.Abs(fi.Draw(fc, null, 0, 0, 500, 20).Panel.H - fi.Height(20, false)) < 0.1, "flight info: the panel's height");
                foreach (float shH in new[] { 1080f, 520f })
                {
                    var pm = new MeasureCanvas(); var pu = new PanelUi(); pu.Input(pm, -1, -1, false, false, false);
                    var ph = fi.DrawPlan(pu, 0, 80, 600, shH, 20, false);
                    Check(ph.Panel.Bottom <= shH && pu.HasControls && pm.Find("DISTANCE", 0).X >= 0 && pm.Find("WATER LEFT", 0).X >= 0 && (shH < 1000 || pm.Find("Borders", 0).X >= 0), "flight info on the map: the Route Plan's figures and rows, inside a screen " + shH + " high");
                }
                {
                    var was = MapTheme.Current; var a = fi.Detail[0].Col; bool follows = false;
                    foreach (var th in MapTheme.All) { MapTheme.Current = th; follows |= !fi.Detail[0].Col.Equals(a); }
                    MapTheme.Current = was;
                    Check(follows, "flight info on the map: drawn in the theme of the moment, not the one it was worked out in");
                }
                Check(fi.Detail.Exists(r => r.Label == "Next point" && r.Value.StartsWith("Hygeia (1 of 3)")) && fi.Detail.Exists(r => r.Label == "Speed" && r.Value == Fmt.Speed(13500)) && !fi.Detail.Exists(r => r.Label.StartsWith("Flip")), "flight info on the map: the next point, the speed now, no flip while braking");
                string stopT = ManualGuide.StopText(1000, 10, out string stopS);
                Check(stopT.StartsWith("to a stop") && stopT.Contains("about " + Fmt.Time(100)) && !ManualGuide.StopText(1000, 0, out _).Contains("about") && stopS.Contains("full stop"), "top panel: the autopilot's full stop");
                Check(FlightList.Status("[A Status]\nscript=Route Autopilot\nstate=brake\npoint=0\n", out string brSt, out _) && brSt == "brake", "top panel: the script's brake state is read");
                var cPlain = new MeasureCanvas(); var cBrake = new MeasureCanvas();
                float wPlain = ManualGuide.Line(cPlain, 1920, 50, 20, "to X", "s").W, wBrake = ManualGuide.Line(cBrake, 1920, 50, 20, "to X", "s", status: "BRAKE").W;
                Check(wBrake > wPlain, "top panel: BRAKE gets its own room");
                ManualGuide.Text(noThrust.TargetName, 0, 3, "A", rd.Points[0].Pos, "B", rd.Points[1].Pos, V3.Zero, new V3(1000, 0, 0), noThrust.Distance, noThrust.Eta, null, out _, true);
                ManualGuide.Text("Dock", 2, 3, "Dock", new V3(1e6, 0, 0), null, default, V3.Zero, V3.Zero, 1e6, 100, null, out string aSub, true);
                Check(aSub == "the last point: it stops there", "autopilot cues: no pick asked for (" + aSub + ")");
            }
            Check(Math.Abs(ManualGuide.TurnAngle(V3.Zero, new V3(100e3, 0, 0), new V3(100e3, 100e3, 0)) - 90) < 0.01, "manual: turn angle");
            Check(double.IsNaN(ManualGuide.TimeTo(V3.Zero, new V3(-500, 0, 0), new V3(100e3, 0, 0))), "manual: no time when moving away");
            string mt = ManualGuide.Text("Hygeia", 1, 3, "Waypoint 2", new V3(100e3, 0, 0), "Hygeia", new V3(100e3, 900e3, 0),
                new V3(90e3, 0, 0), new V3(500, 0, 0), 910e3, 1800, "Waypoint 2", out string ms);
            Check(mt.StartsWith("next Waypoint 2 (2 of 3)    ") && mt.Contains("    Hygeia ") && ms.StartsWith("Turn 90") && ms.Contains("in 20 s"), "manual: turn heads-up 20 s out (" + ms + ")");
            ManualGuide.Text("Hygeia", 1, 3, "Waypoint 2", new V3(100e3, 0, 0), "Hygeia", new V3(100e3, 900e3, 0),
                new V3(0, 0, 0), new V3(500, 0, 0), 1000e3, 1800, "Waypoint 2", out ms);
            Check(ms.StartsWith("Flip and Burn's box: Waypoint 2"), "manual: no heads-up far out (" + ms + ")");
            ManualGuide.Text("Hygeia", 1, 3, "Waypoint 2", new V3(100e3, 0, 0), "Hygeia", new V3(100e3, 900e3, 0),
                new V3(90e3, 0, 0), new V3(500, 0, 0), 910e3, 1800, "Somewhere", out ms);
            Check(ms == "Pick \"Waypoint 2\" in N    then Hygeia", "manual: asks for the pick when F&B points elsewhere");
        }
        // burn guide: on the line, burn along it; off it, tilt back toward it; brake points back along it
        {
            var a0 = BurnGuide.Aim(V3.Zero, new V3(1e9, 0, 0), new V3(1e6, 0, 0), new V3(1000, 0, 0), 10, BurnGuide.Phase.Burn);
            Check(BurnGuide.Angle(a0, new V3(1, 0, 0)) < 0.01, "burn guide: on the line, along it");
            var a1 = BurnGuide.Aim(V3.Zero, new V3(1e9, 0, 0), new V3(1e6, 50e3, 0), new V3(1000, 0, 0), 10, BurnGuide.Phase.Burn);
            Check(a1.Y < 0 && BurnGuide.Angle(a1, new V3(1, 0, 0)) <= 45.01, "burn guide: off the line, tilted back");
            var a2 = BurnGuide.Aim(V3.Zero, new V3(1e9, 0, 0), new V3(1e6, 0, 0), new V3(1000, 300, 0), 10, BurnGuide.Phase.Burn);
            Check(a2.Y < 0, "burn guide: a drift across is taken out");
            var a3 = BurnGuide.Aim(V3.Zero, new V3(1e9, 0, 0), new V3(1e6, 0, 0), new V3(1000, 0, 0), 10, BurnGuide.Phase.Brake);
            Check(BurnGuide.Angle(a3, new V3(-1, 0, 0)) < 0.01, "burn guide: brake points back");
            Check(BurnGuide.Aim(V3.Zero, new V3(1e9, 0, 0), new V3(1e6, 0, 0), new V3(1000, 0, 0), 10, BurnGuide.Phase.Coast).LengthSq < 0.5, "burn guide: on the line coasting, nothing to do");
            BurnGuide.Project(new V3(0, 0, -1), 1, 1.7, 1920, 1080, 40, out float gx, out float gy, out bool gon);
            Check(gon && Math.Abs(gx - 960) < 0.5 && Math.Abs(gy - 540) < 0.5, "burn guide: ahead is the screen's centre");
            BurnGuide.Project(new V3(1, 0, 1), 1, 1.7, 1920, 1080, 40, out gx, out gy, out gon);
            Check(!gon && Math.Abs(gx - 1880) < 0.5, "burn guide: behind-right goes to the right edge");
            // the brake share that stops the ship at the point: v2 / 2d as a share of what the drives give
            double pct = BurnGuide.ThrustPct(BurnGuide.Phase.Brake, 170.27, 170.27, 126900, 6305, 0);
            Check(Math.Abs(pct - 6305.0 * 6305 / (2 * 126900) / 170.27 * 100) < 0.5, "burn guide: the brake share stops the ship at the point (" + pct.ToString("0") + "%)");
        }
        // the same route flown parabolic: one through line per turn (each point of the route), then the stop
        t.Curved = true;
        t.Update("Dock: Alpha", dest, true, from, V3.Zero, 14.7, 50000);
        var cp = t.Path;
        RouteExport.Parse(RouteExport.Build(cp, 1, "load", 0.6, 0.8), out var cr);
        string cg = RoutePrint.GpsList(cp, 125000, 0.6, 0.8);
        var cl = new List<string>(cg.Split((char)10)).FindAll(l => l.StartsWith("GPS:"));
        Check(cp.Curved && cl.Count == cp.DetoursAhead + 1 && cr.Points.FindAll(w => w.Kind == "curve").Count == 0 && cl[cl.Count - 1].Contains(" stop ") && cl.FindAll(l => l.Contains(" stop ")).Count == 1,
            "print: a parabolic route is one through line per turn, then the stop (" + cl.Count + " lines for " + cp.DetoursAhead + " points)");
        File.WriteAllText(Path.Combine(outDir, "example-plan-gps-curved.txt"), cg);
        var ch = RouteHandoff.Build(cp, from, 1);
        Check(((double[])ch[3]).Length / 3 > 20, "hand-off: a curved route hands its curve's points (" + ((double[])ch[3]).Length / 3 + ")");
    }

    /// <summary>A run with a stop at each place (RouteApi.PlanStops): rested at, listed as stop wait go, done with once made.</summary>
    private static void RestStops(bool curved)
    {
        string how = curved ? "stops (parabolic): " : "stops: ";
        var ship = new V3(30e6, 40e6, 0); // open space, no worlds near
        V3 a = ship + new V3(600e3, 0, 0), b = ship + new V3(600e3, 700e3, 0), end = ship + new V3(1500e3, 700e3, 0);
        var t = new RouteTracker { Curved = curved };
        t.Update("Home", end, true, ship, V3.Zero, 10, 50e3);
        t.Rests["A"] = t.Rests["B"] = RouteTracker.RestTerms;
        Check(t.AddUser("A", a, true) && t.AddUser("B", b, true) && t.AddUser("Gate", b + new V3(300e3, 200e3, 0), true) && !t.AddUser("Gate 2", b + new V3(300e3, 200e3, 0), true), how + "added in order, not twice in a row");
        t.Update("Home", end, true, ship, V3.Zero, 10, 50e3);
        var p = t.Path;
        int i = p.Waypoints.FindIndex(w => w.Name == "A");
        Check(Math.Abs(V3.Distance(p.Waypoints[i].Pos, a) - RouteExport.Offset) < 1 && string.Join(",", p.RestsAhead) == "A,B", how + "the route rests short of each place");
        Check(p.Legs[p.LegTo("A")].EndSpeed == 0 && p.Legs[p.LegTo("B")].EndSpeed == 0 && p.LegTo("Home") == p.Legs.Count - 1 && p.Eta > 0, how + "each leg ends at rest");
        string text = RoutePrint.GpsList(p, 1000, 1, 1, t.Rests);
        var read = FlightList.Parse(text);
        var qa = read.Points.Find(q => q.Name == "A"); var qb = read.Points.Find(q => q.Name == "B"); var qg = read.Points.Find(q => q.Name == "Gate");
        Check(read.Error == null && qa != null && qa.Stop && qa.Terms == "wait go" && V3.Distance(qa.Pos, p.Waypoints[i].Pos) < 1 && qb != null && qb.Stop && qb.Terms == "wait go" && qg != null && qg.Through
            && read.Points.FindAll(q => q.Name == "A" || q.Name == "B").Count == 2 && read.Points.IndexOf(qa) < read.Points.IndexOf(qb) && read.Points.IndexOf(qb) < read.Points.IndexOf(qg), how + "listed once each, as stop wait go at the place itself");
        var ed = FlightList.Plan(text, text, p, t.TargetName, t.Target);
        Check(ed.Ok && ed.Terms.Count == 2 && ed.Terms["A"] == "stop wait go" && ed.Terms["B"] == "stop wait go", how + "kept when the text is edited");
        // straight on past the place: round it, not through it
        var t2 = new RouteTracker { Curved = curved };
        t2.Update("Far", ship + new V3(1400e3, 0, 0), true, ship, V3.Zero, 10, 50e3);
        t2.Rests["A"] = "stop"; t2.AddUser("A", a, true);
        t2.Update("Far", ship + new V3(1400e3, 0, 0), true, ship, V3.Zero, 10, 50e3);
        double near = double.MaxValue; var from = t2.Path.Waypoints[0].Pos;
        for (int k = 1; k <= t2.Path.Waypoints.Count; k++) { var to = k < t2.Path.Waypoints.Count ? t2.Path.Waypoints[k].Pos : t2.Target; near = Math.Min(near, V3.SegmentDistance(from, to, a, out _)); from = to; }
        Check(near > RouteExport.Offset * 0.9, how + "leaving a stop for the far side goes round the place (" + Fmt.Dist(near) + ")");

        // flown by at speed is no stop; at rest there it is made
        t.Update("Home", end, true, p.Waypoints[i].Pos, new V3(5000, 0, 0), 10, 50e3);
        Check(!t.Rested("A"), how + "passing by at speed doesn't count");
        t.Update("Home", end, true, a, V3.Zero, 10, 50e3); // docked
        Check(t.Rested("A") && !t.Rested("B") && string.Join(",", t.Path.RestsAhead) == "B", how + "docked there, the route goes on to the next");
        t.Replan(a);
        t.Update("Home", end, true, a, V3.Zero, 8, 50e3);
        Check(t.UserPoints.Count == 2 && t.UserPoints[0].Name == "B" && string.Join(",", t.Path.RestsAhead) == "B", how + "planned again after loading, it doesn't go back to a stop already made");
        var st = t.Save(); t.Clear();
        Check(t.Rests.Count == 0, how + "gone with the route");
        t.Load(st);
        Check(t.Rests.Count == 2, how + "and back with it");
    }

    /// <summary>RouteApi's estimate: a trip through some stops, costed like the map's own route.</summary>
    private static void Estimates()
    {
        var ceres = SystemData.FindWorld("Ceres").Pos; var mars = SystemData.FindWorld("Mars").Pos;
        V3 ship = ceres + new V3(300e3, 0, 0), a = ceres + new V3(0, 0, 900e3), b = mars + new V3(0, 400e3, 0), c = ceres + new V3(-2000e3, 0, 0);
        var like = new RouteTracker();
        bool Est(IList<V3> stops, double extra, double water, out RouteEstimate.Result r) =>
            RouteEstimate.Make(like, stops, ship, V3.Zero, 10, 50e3, 1e6, extra, water, 1e6, 50, out r);
        Check(Est(new[] { a }, 0, 1e6, out var one) && one.Eta > 0 && one.Distance > 500e3 && one.Water > 0 && one.Warning == "", "estimate: one stop has a time, a distance and water");
        Check(Est(new[] { a, b }, 0, 1e6, out var two) && two.Eta > one.Eta && two.Distance > one.Distance + 1e6, "estimate: a second stop across the system adds to both");
        Check(Est(new[] { a, b }, 1e6, 1e6, out var heavy) && heavy.Eta > two.Eta * 1.1 && Math.Abs(heavy.Distance - two.Distance) < two.Distance * 0.01,
            "estimate: twice the mass takes longer over the same path (" + Fmt.Time(two.Eta) + " -> " + Fmt.Time(heavy.Eta) + ")");
        Check(Est(new[] { a, b }, 0, two.Water * 0.5, out var dry) && dry.Warning.StartsWith("Not enough water"), "estimate: too little water is said (" + dry.Warning + ")");
        Check(Est(new[] { a, b }, 0, two.Water + 5e4, out var low) && low.Warning.StartsWith("Low water"), "estimate: nearly dry tanks are said (" + low.Warning + ")");
        Check(!Est(new V3[0], 0, 1e6, out var none) && none.Warning != "" && double.IsNaN(none.Eta), "estimate: no stops is refused");
        Check(!Est(new[] { a, a }, 0, 1e6, out var same) && same.Warning.Contains("same place"), "estimate: the same stop twice is refused");
        bool passOk = RouteEstimate.Make(like, new[] { a, b }, ship, V3.Zero, 10, 50e3, 1e6, 0, 1e6, 1e6, 50, out var pass), restOk = RouteEstimate.Make(like, new[] { a, b }, ship, V3.Zero, 10, 50e3, 1e6, 0, 1e6, 1e6, 50, out var rests, true);
        Check(passOk && restOk && rests.Eta >= pass.Eta && rests.Path.RestsAhead.Count == 1, "estimate: resting at each stop takes no less time (" + Fmt.Time(pass.Eta) + " -> " + Fmt.Time(rests.Eta) + ")");
        Check(Est(new[] { a, b, a }, 0, 1e6, out var back) && back.Eta > two.Eta, "estimate: there and back again is a trip");
        RestStops(false); RestStops(true);
        Check(!RouteEstimate.Make(like, new[] { a }, ship, V3.Zero, 0, 50e3, 1e6, 0, 1e6, 1e6, 50, out var dead) && dead.Warning == "No working drives.", "estimate: no drives is refused");
        var direct = RoutePath.Make("x", ship, c, V3.Zero, 10, 50e3, DetourPlanner.Plan(ship, c, "x"), 0);
        Check(Est(new[] { c }, 0, 1e6, out var round) && Math.Abs(round.Distance - direct.Distance) < 1e3 && Math.Abs(round.Eta - direct.Eta) < 1,
            "estimate: the same route as the map's planner (detours and all)");
        like.AccelScale = 0.25; like.BrakeScale = 0.25;
        Check(Est(new[] { a, b }, 0, 1e6, out var soft) && soft.Eta > two.Eta * 1.5, "estimate: the route's thrust limits are used");
        like.AccelScale = like.BrakeScale = 1;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < 40; i++) Est(new[] { a + new V3(i * 1e3, 0, 0), b, c }, 0, 1e6, out _);
        sw.Stop();
        Check(sw.ElapsedMilliseconds < 400, "estimate: 40 three-stop trips in " + sw.ElapsedMilliseconds + " ms");
        Console.WriteLine("estimate: 40 three-stop trips took " + sw.ElapsedMilliseconds + " ms");
    }

    private static void Render(string outDir, string sfx)
    {
        var earth = SystemData.FindWorld("Earth").Pos;
        var tychoPos = SystemData.Stations[3].Pos;
        var ship = earth - (tychoPos - earth).Normalized * 420e3 + new V3(0, 30e3, 0); // behind Earth: the straight line goes through it
        var snap = new MapSnapshot
        {
            HasShip = true, ShipName = "Rocinante", ShipPos = ship, ShipVel = new V3(900, 40, 2600), FnbReady = true, FnbState = "HighSpeed",
            FnbTargetName = "Belt.Tycho.STN", FnbTarget = SystemData.Stations[3].Pos, MaxAccel = 12.5,
            Water = 400e3, WaterCap = 1e6, WaterRate = 55.8,
        };
        snap.Gps.Add(new MapSnapshot.Marker { Name = "Ice Field", Pos = earth + new V3(500e3, -80e3, 300e3), Color = MapColor.Rgb(0x75C9FF) });
        snap.Gps.Add(new MapSnapshot.Marker { Name = "Old Wreck", Pos = earth + new V3(-200e3, 60e3, 420e3), Color = MapColor.Rgb(0xFFB060) });
        var tracker = new RouteTracker();
        tracker.Update(snap.FnbTargetName, snap.FnbTarget, true, snap.ShipPos, snap.ShipVel, snap.MaxAccel, 50000);
        var route = tracker.Path;
        Check(route.HasDetours, "preview route bends round Earth");
        int borders = 0; foreach (var l in route.Legs) borders += l.Crossings.Count;
        Check(borders >= 2, "preview route crosses into DX1 and DX6");
        // a flown track that strayed off to the side, and the projection back onto the route
        var start = ship - snap.ShipVel.Normalized * 150e3 + new V3(60e3, 0, -40e3);
        for (int i = 0; i <= 30; i++) { double t = i / 30.0; snap.Track.Add(V3.Lerp(start, ship, t) + new V3(0, 0, Math.Sin(t * Math.PI) * 40e3)); }
        var ahead = new List<V3>(); foreach (var w in route.Waypoints) ahead.Add(w.Pos); ahead.Add(route.Target);
        snap.PredictionArrives = Trajectory.Predict(ship, snap.ShipVel, ahead, 12.5, 50000, 25e3, snap.Prediction, route.Eta, phases: snap.PredictionPhases);
        Check(snap.PredictionArrives, "preview: projected track reaches the destination");

        // 3) the route plan: the route panel left of the N list
        using (var bmp = new Bitmap(1920, 1080))
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.FromArgb(52, 60, 70));
            using (var b = new SolidBrush(Color.FromArgb(230, 34, 48, 52))) g.FillRectangle(b, 660, 290, 600, 500);
            using (var f = new Font("Segoe UI", 20, GraphicsUnit.Pixel)) g.DrawString("Navigation  (Flip and Burn's N list)", f, Brushes.White, 672, 296);
            var c = new GdiMapCanvas(g);
            float px = Math.Max(14f, 1080 / 52f);
            var list = SideLayout.FnbList(1920, 1080);
            // the route panel left of the list, with one of your own waypoints and a 60 % thrust cap
            var t2 = new RouteTracker();
            t2.Update(snap.FnbTargetName, snap.FnbTarget, true, snap.ShipPos, snap.ShipVel, snap.MaxAccel, 50000);
            t2.Adding = true;
            var ceres = SystemData.FindWorld("Ceres");
            t2.Update("Ceres", ceres != null ? ceres.Pos : earth + new V3(2e6, 0, 0), true, snap.ShipPos, snap.ShipVel, snap.MaxAccel, 50000);
            var lim = new RouteLimits { MaxSpeed = 30000, ThrustPct = 60 };
            t2.Adding = false; t2.AccelScale = lim.ThrustFraction(); t2.SpeedCap = lim.MaxSpeed;
            t2.Update("Ceres", ceres != null ? ceres.Pos : earth + new V3(2e6, 0, 0), true, snap.ShipPos, snap.ShipVel, snap.MaxAccel, 50000);
            var ui = new PanelUi();
            ui.Input(c, 500, 640, false, false, false);
            var names = new List<string>(); foreach (var u in t2.UserPoints) names.Add(u.Name);
            float pw = Math.Min(list.X - 1080 * 0.044f, px * 32);
            var hit = PlanPanel.RoutePanel(ui, list.X - 1080 * 0.022f - pw, list.Y, pw, 1080, px, t2.Path, lim, 50000, snap.MaxAccel, "Ctrl+M", PlanPanel.CueRow.On, t2.LegLimits, snap);
            var rows = PlanPanel.InfoRows(t2.Path, snap);
            bool Row(string label, string start) => rows.Exists(r => r.Label == label && r.Value.StartsWith(start));
            Check(rows.Exists(r => r.Label == "Water" && r.Value.Contains(":  40 % now → ")) && Row("Flip (leg 1)", "in ") && Row("Burn (leg 1)", "")
                && Row("Borders", "DX") && Row("Stops", "") && rows.Exists(r => r.Label == "Stops" && r.Value.Contains("short of")) && Row("Via", "1 waypoint"),
                "route info rows: water now → on arrival, flip, burn, borders, where it stops, your waypoint");
            var tiles = PlanPanel.Tiles(t2.Path, snap);
            Check(tiles.Count == 4 && tiles[0].Label == "DISTANCE" && tiles[1].Label == "ETA" && tiles[3].Label == "WATER LEFT" && tiles[3].Value.EndsWith(" %"), "route info tiles: distance, ETA, top speed, water left");
            snap.WaterRate = 0;
            Check(!PlanPanel.InfoRows(t2.Path, snap).Exists(r => r.Label == "Water") && PlanPanel.Tiles(t2.Path, snap)[3].Value == "--", "no water row when the drives' use isn't known");
            snap.WaterRate = 55.8;
            Check(hit.Panel.Bottom <= 1080 && hit.Panel.X >= 0 && hit.Panel.Right < list.X, "route panel fits left of the list");
            Check(!hit.CopyGps && !hit.View && !hit.Cancel && !hit.Changed, "no clicks: nothing happens");
            var mc = new MeasureCanvas(); var mui = new PanelUi(); mui.Input(mc, -1, -1, false, false, false);
            PlanPanel.RoutePanel(mui, 0, 0, pw, 1080, px, t2.Path, lim, 50000, snap.MaxAccel, "Ctrl+M", PlanPanel.CueRow.On, t2.LegLimits, snap);
            Check(mc.Find("DISTANCE", 0).X >= 0 && mc.Find("WAYPOINTS", 0).X < 0 && mc.Find("+ ADD WAYPOINT", 0).X < 0,
                "the panel draws the route info tiles, and no waypoint list or ADD WAYPOINT");
            bmp.Save(Path.Combine(outDir, "route-plan" + sfx + ".png"), ImageFormat.Png);
            // the Route Plan in a second-screen window: it fits, whole, in tall, wide and small windows, played back from a DrawList
            foreach (var (ww, wh) in new[] { (640, 1400), (1900, 700), (576, 520), (480, 1044), (300, 250) })
            {
                float fpx = PlanPanel.FitPx(ww, wh, t2.Path, snap, true), fw = Math.Min(ww, fpx * 44);
                var dl = new DrawList(); dl.Clear(ww, wh); dl.Measure = c.TextWidth;
                var wui = new PanelUi(); wui.Input(dl, float.NaN, float.NaN, false, false, false);
                var wh2 = PlanPanel.RoutePanel(wui, (ww - fw) / 2, 0, fw, wh, fpx, t2.Path, lim, 50000, snap.MaxAccel, "Ctrl+M", PlanPanel.CueRow.On, t2.LegLimits, snap);
                if (wh >= 500) Check(wh2.Panel.Bottom <= wh && wh2.Panel.X >= -0.5f && wh2.Panel.Right <= ww + 0.5f, "second screen: the Route Plan fits a " + ww + " x " + wh + " window");
                using var wb = new Bitmap(ww, wh); using var wg = Graphics.FromImage(wb);
                wg.Clear(Color.Black); dl.Replay(new GdiMapCanvas(wg));
                if (sfx == "") wb.Save(Path.Combine(outDir, "second-" + ww + "x" + wh + ".png"), ImageFormat.Png);
            }
            // the route in flight, as on the full map (with its buttons) and on the HUD
            using (var fb = new Bitmap(1240, 640))
            using (var fg = Graphics.FromImage(fb))
            {
                fg.Clear(Color.FromArgb(8, 12, 18));
                var fl = FlightList.Parse("top 20000\nGPS:1 stop Hygeia:5000000:0:0:\nGPS:2 through 900 Detour 1 of 11 - Achilles:5000000:400000:0:\nGPS:3 stop Achilles:5000000:400000:40000000:\n");
                var fs = new MapSnapshot { HasShip = true, ShipVel = new V3(13500, 0, 0), MaxAccel = 40, WaterRate = 20, Water = 400000, WaterCap = 500000 };
                var fp = AutopilotPath.Make(fl, 0, V3.Zero, fs.ShipVel, 40, 50000);
                var ff = FlightInfo.Make(fp, fs, BurnGuide.Phase.Burn, true, FlightInfo.Borders(fp));
                // the same border crossing reads the same distance in the Route Plan and in Flight Info (on a curved
                // route Flight Info once measured along straight lines between the points: 6,206 km against 6,259 km)
                var cw = new List<Waypoint> { new Waypoint { Name = "Hygeia", Pos = new V3(5000000, 0, 0), User = true }, new Waypoint { Name = "Achilles", Pos = new V3(5000000, 400000, 0), User = true } };
                var cp = RoutePath.Make("Far", V3.Zero, new V3(5000000, 400000, 40000000), fs.ShipVel, 40, 50000, cw, 0, curved: true);
                var ci = FlightInfo.Make(cp, fs, BurnGuide.Phase.Burn, false, FlightInfo.Borders(cp));
                bool BorderRow(PlanPanel.InfoRow r) => r.Value.Contains(" → ") && r.Value.Contains(" @ ");
                var planB = PlanPanel.InfoRows(cp, fs).FindAll(BorderRow).ConvertAll(r => r.Value);
                var infoB = ci.Detail.FindAll(BorderRow).ConvertAll(r => r.Value);
                Check(cp.Curved && cp.Legs.Exists(g => g.Curved) && planB.Count > 0 && string.Join("|", planB) == string.Join("|", infoB),
                    "Flight Info's border rows read as the Route Plan's on a curved route (" + string.Join(", ", planB) + " / " + string.Join(", ", infoB) + ")");
                var compact = ci.Rows.Find(r => r.Label == "Border").Value ?? "";
                Check(planB.Count > 0 && compact.Contains(planB[0].Substring(planB[0].LastIndexOf(" @ ") + 3) + "  "),
                    "the ROUTE IN FLIGHT panel gives the first border at the same distance along the route (" + compact + ")");
                // the next point on a curved leg: the distance along the curve to where it passes the point, not the whole leg
                // (once "Next point Kink (1 of 2) 7,760 km", the whole leg to the destination)
                cp.First.Nearest(cw[0].Pos, out var atNext);
                var nextRow = ci.Detail.Find(r => r.Label == "Next point").Value ?? "";
                var nextHud = ci.Rows.SkipWhile(r => r.Label != "Next").Skip(1).FirstOrDefault().Value ?? "";
                Check(cp.Legs.Count == 1 && atNext > 1e3 && atNext < cp.First.Distance * 0.8 && nextRow.Contains("   " + Fmt.Dist(atNext) + " in ")
                    && !nextRow.Contains(Fmt.Dist(cp.First.Distance)) && nextHud.StartsWith(Fmt.Dist(atNext) + "  in "),
                    "Flight Info's next point on a curved leg: the distance to it along the curve (" + nextRow + " / " + nextHud + ", the leg " + Fmt.Dist(cp.First.Distance) + ")");
                FlightInfo.ToNext(cp, out _, out var etaNext);
                Check(etaNext > 0 && etaNext < cp.First.Eta, "Flight Info's next point on a curved leg: the time to it, not to the leg's end (" + Fmt.Time(etaNext) + " of " + Fmt.Time(cp.First.Eta) + ")");
                FlightInfo.ToNext(fp, out var fpNext, out _);
                Check(Near(fpNext, fp.First.Nearest(fp.Waypoints[fp.Next].Pos, out var fpAt) < 1 ? fpAt : fp.First.Distance, 1), "Flight Info's next point on the autopilot route: along its line too");
                // flown by the autopilot block (legs made for the cues, which skip the borders): found on the line flown
                var fb0 = FlightInfo.Borders(fp);
                bool onLine = fb0.Count > 0;
                foreach (var x in fb0) onLine &= fp.Legs.Exists(g => g.Nearest(x.Pos, out _) < 1) && SystemData.SectorAt(x.Pos) == x.To;
                Check(onLine, "Flight Info finds the autopilot route's borders on the line it flies (" + fb0.Count + ")");
                var fc = new GdiMapCanvas(fg); var fu = new PanelUi();
                fu.Input(fc, -1, -1, false, false, false);
                ff.DrawPlan(fu, 20, 20, 600, 640, 20, true);
                ff.Draw(fc, null, 680, 20, 17 * FlightInfo.WidthPx, 17);
                fb.Save(Path.Combine(outDir, "flight-info" + sfx + ".png"), ImageFormat.Png);
            }
        }
        // 4) the flight cues, Minimal and Active
        foreach (var style in new[] { BurnGuide.CueStyle.Minimal, BurnGuide.CueStyle.Active, BurnGuide.CueStyle.Docking })
            using (var bmp = new Bitmap(1920, 1080))
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.FromArgb(14, 18, 26));
                var c = new GdiMapCanvas(g);
                float px = Math.Max(14f, 1080 / 52f);
                BurnGuide.Style = style; BurnGuide.Clock = 0.4;
                var line = ManualGuide.Line(c, 1920, 1080 * 0.05f, px * 0.9f, "to Ceres   point 2 of 4   1,240 km   ETA 6 m 10 s", "Turn 38 deg for Ceres in 24 s", 960, 1080, 1, 4);
                BurnGuide.DrawNext(c, px, 520, 700, true, 960, 560, "FLIP", "1 m 20 s");
                BurnGuide.Draw(c, px, 960, 560, true, 1320, 380, true, BurnGuide.Phase.Burn, 24, "FLIP in 1 m 20 s", 60, "overshoot 3.2 km", true);
                BurnGuide.DrawVector(c, px, 1100, 640, true, "VEL 1.24 km/s");
                Check(line.W > 0 && BurnGuide.LastTab.W > 0 && BurnGuide.LastTab.Right <= 1920, "cues (" + style + "): the line and the label tab are drawn on the screen");
                bmp.Save(Path.Combine(outDir, "flight-cues-" + style.ToString().ToLowerInvariant() + sfx + ".png"), ImageFormat.Png);
            }
        {
            // the Active style draws more than the Minimal one, and the label keeps clear of its widest brackets
            var rec = new MeasureCanvas();
            BurnGuide.Style = BurnGuide.CueStyle.Minimal;
            BurnGuide.Draw(rec, 20, 960, 560, true, 1320, 380, true, BurnGuide.Phase.Burn, 40, "FLIP in 45 s", 60);
            var minTab = BurnGuide.LastTab;
            BurnGuide.Style = BurnGuide.CueStyle.Active;
            BurnGuide.Draw(rec, 20, 960, 560, true, 1320, 380, true, BurnGuide.Phase.Burn, 40, "FLIP in 45 s", 60);
            Check(BurnGuide.LastTab.Bottom < minTab.Bottom && BurnGuide.LastTab.W > minTab.W, "cues: the Active label sits further out and carries the thrust gauge");
            BurnGuide.Style = BurnGuide.CueStyle.Docking;
            BurnGuide.Draw(rec, 20, 960, 560, true, 1320, 380, true, BurnGuide.Phase.Burn, 40, "FLIP in 45 s", 60);
            Check(BurnGuide.LastTab.H > minTab.H, "cues: the Docking label carries the segmented thrust bar");
            string sf = Path.Combine(Path.GetTempPath(), "rp-cues-" + Guid.NewGuid().ToString("N") + ".txt");
            File.WriteAllText(sf, "CuesActive=true\n"); var ms1 = MapSettings.Load(sf);
            File.WriteAllText(sf, "CueStyle=docking\n"); var ms2 = MapSettings.Load(sf);
            File.WriteAllText(sf, "CueStyle=nonsense\n"); var ms3 = MapSettings.Load(sf);
            ms2.Save(sf); var ms4 = MapSettings.Load(sf); File.Delete(sf);
            Check(ms1.Cues == BurnGuide.CueStyle.Active && ms2.Cues == BurnGuide.CueStyle.Docking && ms3.Cues == BurnGuide.CueStyle.Minimal && ms4.Cues == BurnGuide.CueStyle.Docking,
                "cues: the style is saved and read, an unknown one is Minimal");
            Check(BurnGuide.TurnWords(960, 560, 1320, 380, 40) == "RIGHT 36°, UP 18°" && BurnGuide.TurnWords(960, 560, 600, 560, 12) == "LEFT 12°" && BurnGuide.TurnWords(960, 560, 960, 700, 7) == "DOWN 7°",
                "cues: the turn in words (" + BurnGuide.TurnWords(960, 560, 1320, 380, 40) + ")");
            BurnGuide.Style = BurnGuide.CueStyle.Minimal;
        }
        Console.WriteLine("previews written to " + outDir);
    }

}

/// <summary>A canvas that draws nothing, with proportional digits ('1' narrow), remembering where text went.</summary>
internal sealed class PropCanvas : IMapCanvas
{
    public readonly List<(string Text, float X, float Y)> Texts = new List<(string, float, float)>();
    public void Rect(float x, float y, float w, float h, MapColor col, float rotation = 0) { }
    public void Line(float x1, float y1, float x2, float y2, float width, MapColor col) { }
    public void Disc(float cx, float cy, float r, MapColor col) { }
    public void Text(string text, float x, float y, float px, MapColor col, TextAnchor anchor = TextAnchor.Left) => Texts.Add((text, x, y));
    public float TextWidth(string text, float px) { float w = 0; foreach (char ch in text) w += (ch == '1' ? 0.3f : ch == '0' ? 0.6f : 0.55f) * px; return w; }
    public void PushClip(float x, float y, float w, float h) { }
    public void PopClip() { }
}

/// <summary>A canvas that draws nothing and remembers where text went (for clicking things by their label).</summary>
internal sealed class MeasureCanvas : IMapCanvas
{
    private readonly List<(string Text, float X, float Y)> texts = new List<(string, float, float)>();
    public void Rect(float x, float y, float w, float h, MapColor col, float rotation = 0) { }
    public void Line(float x1, float y1, float x2, float y2, float width, MapColor col) { }
    public void Disc(float cx, float cy, float r, MapColor col) { }
    public void Text(string text, float x, float y, float px, MapColor col, TextAnchor anchor = TextAnchor.Left) => texts.Add((text, x, y));
    public float TextWidth(string text, float px) => text.Length * px * 0.5f;
    public void PushClip(float x, float y, float w, float h) { }
    public void PopClip() { }
    /// <summary>Where the n-th text equal to s was drawn in the last frame (texts reset when one is found again from the start).</summary>
    public (float X, float Y) Find(string s, int n)
    {
        int k = 0;
        for (int i = texts.Count - 1; i >= 0; i--) if (texts[i].Text == "ROUTE PLAN  to Far") { texts.RemoveRange(0, i); break; }
        foreach (var t in texts) if (t.Text == s && k++ == n) return (t.X, t.Y);
        return (-1000, -1000);
    }
}

/// <summary>A canvas that remembers its rects (for checking where backgrounds go).</summary>
internal sealed class RecordCanvas : IMapCanvas
{
    public readonly List<Box> Rects = new List<Box>();
    public void Rect(float x, float y, float w, float h, MapColor col, float rotation = 0) { Rects.Add(new Box(x, y, w, h)); Count++; }
    public int Count;
    public void Line(float x1, float y1, float x2, float y2, float width, MapColor col) => Count++;
    public void Disc(float cx, float cy, float r, MapColor col) => Count++;
    public void Text(string text, float x, float y, float px, MapColor col, TextAnchor anchor = TextAnchor.Left) => Count++;
    public float TextWidth(string text, float px) => text.Length * px * 0.5f;
    public void PushClip(float x, float y, float w, float h) { }
    public void PopClip() { }
}
