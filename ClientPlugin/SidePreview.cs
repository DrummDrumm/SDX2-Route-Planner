using System;
using System.Collections.Generic;
using Sandbox.Game.Gui;
using Sandbox.Graphics;
using Sandbox.Graphics.GUI;
using Sandbox.ModAPI;
using VRage.Input;

namespace SDX2_RoutePlanner;

/// <summary>
/// The map window beside Flip and Burn's N list and the route plan behind it. Read-only: nothing here writes to a
/// block, the ship, or Flip and Burn's list and selection.
///  - Opening the N list shows the map window (ShowMapWithNav); Shift+M cycles map window, full map, off. M alone stays the game's symmetry key.
///    Flip and Burn closes its list on a pick; with KeepNavOpen on, the plugin opens it again.
///  - The destination is the one you set in the planner (Shift+click in a map, the GPS tab's button, another plugin
///    through RouteApi), else the one picked in the N list. A destination set in the planner stays in the planner.
///  - With a destination, the Route Plan panel stands beside the list (Ctrl+M opens both): top speed, thrust
///    caps, your own waypoints (picked in the list or on the map while adding), and the COPY buttons, which
///    put the plan on the clipboard as a plain GPS list (RoutePrint, PlanScreen).
///  - Over the map window while the list is open: right-drag orbits, the wheel zooms, a middle click re-frames.
/// </summary>
internal static class SidePreview
{
    public static readonly MapSnapshot Snap = new MapSnapshot();
    public static readonly RouteTracker Tracker = new RouteTracker();
    public static RoutePath Path => Tracker.Path;

    private static readonly GameCanvas canvas = new GameCanvas();
    private static readonly PanelUi ui = new PanelUi();
    private static double nextRoute, promptUntil, lastDraw;
    private static int lastNext = -1;
    private static string lastTarget, prevSel;
    private static bool navOpen;
    private static bool routePanel, adding, closingSelf;
    private static double panelGrace; // Ctrl+M opens the N list: give F&B a moment before "list closed" closes the panel

    // ---- the destination: yours (set in the planner), else Flip and Burn's pick ----
    /// <summary>The destination set in the planner (null: Flip and Burn's pick is the destination).</summary>
    private static string ownName;
    private static V3 ownPos;
    /// <summary>Flip and Burn's own pick as last read, and as it was when the planner's destination was set (another
    /// pick in the N list since then takes over).</summary>
    private static string fnbName, fnbSeen;
    private static V3 fnbPos;

    /// <summary>
    /// Reads the game into the snapshot. The snapshot's destination is the planner's own when one is set, else Flip
    /// and Burn's pick (read only: the planner's destination is never written to Flip and Burn).
    /// </summary>
    private static void FillSnap(double now)
    {
        GameState.Fill(Snap, now);
        fnbName = Snap.FnbTargetName; fnbPos = Snap.FnbTarget;
        // ADD WAYPOINT is on: a new pick in the N list becomes a waypoint, and the destination stays as it is
        if (routePanel && adding && Tracker.TargetName != null && fnbName != null && fnbName != fnbSeen && fnbName != Tracker.TargetName)
        {
            if (ownName == null) { ownName = Tracker.TargetName; ownPos = Tracker.Target; }
            fnbSeen = fnbName;
            PickWaypoint(fnbName, fnbPos);
        }
        if (ownName == null) { fnbSeen = fnbName; return; }
        if (fnbName != fnbSeen)
        {
            fnbSeen = fnbName;
            if (fnbName != null) { ownName = null; ownTarget = null; return; } // picked in the N list since: that is the destination now
        }
        Snap.FnbTargetName = ownName; Snap.FnbTarget = ownPos;
    }

    /// <summary>Makes a point the planner's destination and plans to it.</summary>
    private static void SetOwn(string name, V3 pos, bool movable)
    {
        ownName = name; ownPos = pos; fnbSeen = fnbName;
        ownTarget = movable ? name : null;
        Snap.FnbTargetName = name; Snap.FnbTarget = pos;
        Tracker.Update(name, pos, Snap.HasShip, Snap.ShipPos, Snap.ShipVel, Snap.MaxAccel, Snap.MaxSpeed);
        nextRoute = 0;
    }

    private static Sandbox.Game.Entities.MyCubeGrid shipWas;
    private static Sandbox.Game.Entities.MyCubeGrid ControlledGrid() =>
        Sandbox.Game.World.MySession.Static?.ControlledEntity?.Entity?.GetTopMostParent() as Sandbox.Game.Entities.MyCubeGrid;

    /// <summary>
    /// You took a seat in another ship than the one you last flew (not another seat of the same ship, or one on a rotor
    /// or piston part of it; a ship docked to it is another ship). True once, as it happens.
    /// </summary>
    private static bool ShipChanged()
    {
        var g = ControlledGrid();
        if (g == null || g == shipWas) return false;
        var was = shipWas; shipWas = g;
        if (was == null || was.MarkedForClose) return false;
        try { return !Sandbox.Game.Entities.MyCubeGridGroups.Static.Mechanical.HasSameGroup(was, g); } catch { return true; }
    }

    /// <summary>The ship you fly (0: none) and its name.</summary>
    public static long FlownShip => ControlledGrid()?.EntityId ?? 0;
    public static string FlownShipName => ControlledGrid()?.DisplayName ?? "";

    private static RouteLimits Limits => Plugin.Settings.Limits;

    public static void Reset()
    {
        lastTarget = null; prevSel = null; promptUntil = 0; nextRoute = 0; Snap.FnbTargetName = null;
        Tracker.Clear(); Tracker.Hold = Tracker.Adding = false;
        lastNext = -1;
        routePanel = adding = false;
        FullMapPanel.Reset();
        info = null; infoAt = bordersAt = -10; ownName = ownTarget = fnbName = fnbSeen = null; shipWas = null; awayFromTarget = false;
        padCaptured = false; ui.Focus = -1;
        Seat.Reset(); GridObstacles.Reset();
        shownPlan.Reset(); ClearHandOff();
    }

    // ---- the route, for the SDX2 System Map plugin to draw (RouteHandoff) ----

    private static double handedAt = -10;
    private static bool handed;
    private static readonly ShownPlan shownPlan = new ShownPlan();

    /// <summary>
    /// Once a second: the route you planned, set where the System Map plugin reads it to draw it (it plans nothing
    /// itself). Your own plan and your own ship's position only; nothing in admin mode or spectator.
    /// </summary>
    private static void HandOff(double now)
    {
        if (now - handedAt < 1) return;
        handedAt = now;
        // the list the autopilot block is flying comes first (that is where the ship is going), until you change the plan
        object[] r = null;
        if (Snap.HasShip && (!PlayGuard.Blocked || PlayGuard.ViewOnly))
        {
            long stamp = DateTime.UtcNow.Ticks;
            if (shownPlan.Plan(PbRoute.Flying, ShownPlan.Of(PbRoute.List), ShownPlan.Of(Tracker), now) && Path != null)
                r = RouteHandoff.Build(Path, Snap.ShipPos, stamp, Tracker.Bends);
            if (r == null && PbRoute.Flying) r = RouteHandoff.Build(PbRoute.List, PbRoute.Next, Snap.ShipPos, stamp);
        }
        if (r == null) { ClearHandOff(); return; }
        try { AppDomain.CurrentDomain.SetData(RouteHandoff.Key, r); handed = true; } catch { }
    }

    public static void ClearHandOff()
    {
        if (!handed) return;
        handed = false;
        try { AppDomain.CurrentDomain.SetData(RouteHandoff.Key, null); } catch { }
    }

    /// <summary>Drawing quality, everywhere it applies: the sprite canvas and the map's curves.</summary>
    public static void ApplyQuality(bool ultra)
    {
        GameCanvas.Ultra = ultra;
    }

    /// <summary>Another set of settings came into use (a different ship's): the map takes them up.</summary>
    public static void SettingsSwapped()
    {
        var s = Plugin.Settings;
        ApplySettings(s);
        try { if (Sandbox.Game.World.MySession.Static != null) Replan(); } catch (Exception e) { Plugin.LogThrottled("re-plan for the ship's settings failed: " + e.Message); }
    }

    public static void ApplySettings(MapSettings s)
    {
        ApplyQuality(s.Ultra);
        Tracker.Avoid = s.AvoidBodies;
        Tracker.AvoidFields = s.AvoidFields;
        Tracker.AvoidSectors = s.AvoidSectors;
        Tracker.AvoidZones = s.AvoidHostile;
        RouteExport.Offset = s.OffsetKm * 1000;
    }


    /// <summary>
    /// Admin mode or AFK (<see cref="PlayGuard"/>): the route panel closes and F&amp;B's list is left to itself.
    /// The route is kept, so it all comes back as it was.
    /// </summary>
    public static void Pause()
    {
        routePanel = adding = false;
    }

    /// <summary>What the autopilot block is doing now, the plan set to the point it is at, and the route for the map.
    /// Reads only, so it goes on while you're AFK (watching it fly).</summary>
    private static void FollowScript(double now)
    {
        PbRoute.Update(now);
        if (PbRoute.TakeMoved()) Tracker.SyncTo(PbRoute.List, PbRoute.Next);
        HandOff(now);
    }

    /// <summary>
    /// Every frame while AFK: your ship, the route and the autopilot block's progress keep updating (the route handed to the System Map stays
    /// current); no input is taken.
    /// </summary>
    public static void ViewUpdate(double now)
    {
        cursorFree = false;
        FillSnap(now);
        if (ShipChanged()) NewShip();
        if (now >= nextRoute)
        {
            nextRoute = now + 0.1; // as often as when you're here: the figures on show stay current
            Tracker.Update(Snap.FnbTargetName, Snap.FnbTarget, Snap.HasShip, Snap.ShipPos, Snap.ShipVel, Snap.MaxAccel, Snap.MaxSpeed);
            Project();
        }
        if (Path != null && Snap.HasShip) Snap.RecordTrack(Snap.ShipPos, now, Path.Distance);
        FollowScript(now);
    }

    /// <summary>Every frame, from Plugin.Update.</summary>
    public static void Update(double now)
    {
        FillSnap(now);
        FullMapPanel.Update(now);
        // the route stays until you clear it or arrive (getting out of the seat, or respawning, doesn't drop it)
        Seat.Update(Snap.InCockpit, Snap.CharacterId, Snap.Dead);
        bool was = navOpen;
        navOpen = FlipAndBurnLink.IsNavMenuOpen();
        if (!navOpen && was)
        {
            // F&B closed the list on a pick (our patch missing or bypassed): open it again
            if (Plugin.Settings.KeepNavOpen && !closingSelf && fnbName != null && fnbName != prevSel)
            { FlipAndBurnLink.OpenNavMenu(); navOpen = true; }
            else adding = false; // the Route Plan stays up: CLOSE, Esc or the plan key put it away
        }
        prevSel = fnbName;
        closingSelf = false;
        if (!navOpen) panelDismissed = false;
        if (!navOpen && now > panelGrace) adding = false;

        if (ShipChanged()) NewShip();
        GridObstacles.Update(now);
        Tracker.Obstacles = GridObstacles.Current;
        if (Tracker.Zones != GridObstacles.Zones)
        {
            // the hostile zones changed (another sector's server, or who is hostile to you): the route only when it matters
            Tracker.Zones = GridObstacles.Zones;
            if (Snap.HasShip && Tracker.Avoid && Tracker.AvoidZones && HostileZones.Outdated(Path, Tracker.Zones, Tracker.Skipped))
            {
                Replan();
                Notify("Hostile zones changed: route planned again. If the autopilot flies it, copy the new list.");
            }
        }
        if (now >= nextRoute)
        {
            nextRoute = now + 0.1;
            // the plan is always made with the route panel's limits: they are what the copied text says
            Tracker.AccelScale = Limits.ThrustFraction();
            Tracker.BrakeScale = Limits.BrakeFraction();
            Tracker.SpeedCap = Limits.MaxSpeed;
            // what the ship can hold itself up with near a planet: its thrust at the burn cap over its mass now (how
            // low routes go round, onto and off worlds). The route is planned again when that changes a lot.
            double lift = Snap.MaxAccel * Tracker.AccelScale;
            DetourPlanner.ShipAccel = lift;
            if (Path != null && GravityKnown() && (plannedLift > 0 ? Math.Abs(lift - plannedLift) > plannedLift * 0.1 : lift > 0) && now >= nextLiftReplan)
            {
                nextLiftReplan = now + 2;
                plannedLift = lift;
                Replan();
            }
            else if (plannedLift <= 0) plannedLift = lift;
            Tracker.Hold = routePanel;
            Tracker.Adding = routePanel && adding;
            Tracker.Curved = Limits.Parabolic;
            Tracker.FollowShip = !PbRoute.Flying;
            Tracker.Update(Snap.FnbTargetName, Snap.FnbTarget, Snap.HasShip, Snap.ShipPos, Snap.ShipVel, Snap.MaxAccel, Snap.MaxSpeed);
            UpdateWater();
            Project();
        }

        // a new destination (not one of our own points)
        if (Tracker.TargetName != lastTarget)
        {
            lastTarget = Tracker.TargetName;
            if (lastTarget != null) promptUntil = now + 8;
            panelDismissed = false;
            Snap.Track.Clear(); // a new route: start the flown track again
        }
        if (Path == null) { Snap.Track.Clear(); Snap.Prediction.Clear(); Snap.PredictionPhases.Clear(); }
        else if (Snap.HasShip) Snap.RecordTrack(Snap.ShipPos, now, Path.Distance);
        CheckArrived();
        GravityWatch.Update(now, Snap);
        FollowScript(now);
        // reached a detour: say what comes next
        if (Tracker.Next != lastNext)
        {
            if (lastNext >= 0 && Tracker.Next > lastNext && Path != null) promptUntil = now + 10;
            lastNext = Tracker.Next;
        }
        if (Path == null) { routePanel = false; adding = false; }

        if (OutOfCockpit) return;
        HandleKeys();
        HoldCursor(now);
        cursorFree = InGame && (navOpen || holding || RichHudCursor.Shown);
        ClaimCursor(now);
    }

    private static bool holding; // the shared mouse cursor is up

    private const string CursorOwner = "ProtogenRoutePlanner";
    private static bool claimHeld; // this plugin holds the shared cursor's claim
    private static bool clicksOurs = true; // the mouse buttons and wheel are ours to act on this frame
    private static double hudDrawnAt; // when the HUD panels were last drawn (their boxes are from then)

    /// <summary>
    /// What is drawn on the HUD lies over the Virtual Displays screens, so while the shared cursor is over the side map
    /// or one of our panels (or a drag of ours is going) this plugin holds the cursor's claim: the screen underneath then
    /// leaves the click alone. Where another plugin's panel holds it, our clicks wait. Let go as the cursor leaves.
    /// </summary>
    private static void ClaimCursor(double now)
    {
        bool want = false;
        if (cursorFree && SharedCursor.IsUp)
        {
            Mouse(out float mx, out float my);
            want = ui.Dragging != null;
            if (!want && now - hudDrawnAt < 0.25)
            {
                want = panelBox.Contains(mx, my);
                if (!want) foreach (var item in ui.Drawn) if (item.Box.Contains(mx, my)) { want = true; break; }
            }
        }
        if (want) { claimHeld = SharedCursor.Claim(CursorOwner); clicksOurs = claimHeld; return; }
        if (claimHeld) SharedCursor.Release(CursorOwner);
        claimHeld = false;
        clicksOurs = true;
    }

    /// <summary>
    /// The mouse key all the Protogen plugins share (Ctrl+Alt unless changed), held: a cursor comes up and takes the mouse
    /// off the ship, so you can use the map without turning the ship.
    /// </summary>
    private static void HoldCursor(double now)
    {
        // with the N list or another Rich HUD menu open the mouse is free already
        bool wanted = KeysFree() && !navOpen && !RichHudCursor.Shown && routePanel;
        holding = SharedCursor.Offer(wanted);
    }

    /// <summary>The mouse cursor is free on the game screen: F&amp;B's N list or another Rich HUD menu is open.</summary>
    private static bool cursorFree;

    /// <summary>The game screen has focus (no menu, terminal or pop-up over it).</summary>
    private static bool InGame => GameOrCursor();

    private static bool GameOrCursor() => MyScreenManager.GetScreenWithFocus() is MyGuiScreenGamePlay || SharedCursor.IsUp;

    /// <summary>Our keys fire only on the plain game screen, with chat and F&amp;B's search box closed.</summary>
    public static bool KeysFree() =>
        GameOrCursor()
        && !(MyAPIGateway.Gui?.ChatEntryVisible ?? false)
        && !FlipAndBurnLink.IsSearching();

    private static void HandleKeys()
    {
        var input = MyInput.Static;
        if (input == null || !KeysFree()) return;
        // each binding fires only with exactly its modifiers, so plain M stays the game's symmetry key
        if (Binds.Copy.Pressed() || GamePad.Pressed(Binds.PadCopy)) Notify(CopyPlan(out bool ok), ok);
        else if (Binds.Plan.Pressed())
        {
            // again with the list and the panel up: close them (as N does)
            if (navOpen && (routePanel || Path == null)) { closingSelf = true; FlipAndBurnLink.CloseNavMenu(); routePanel = false; }
            else if (routePanel) routePanel = adding = false; // the Route Plan up without the list: put it away
            else PlanKey();
        }
        // the controller's: again with the list up, close it (as N does)
        else if (GamePad.Pressed(Binds.PadPlan)) { if (navOpen) { closingSelf = true; FlipAndBurnLink.CloseNavMenu(); } else PlanKey(); }
    }

    /// <summary>
    /// Esc (or the controller's B) on the game screen: closes what we have up (the N list with its Route Plan, else the map window unless it is
    /// pinned) and returns true, so the game's pause menu stays shut. False with nothing to close: Esc is the game's.
    /// </summary>
    public static bool EscapeClose()
    {
        if (!WorldGate.Active || (PlayGuard.Blocked && !PlayGuard.ViewOnly)) return false;
        if (!(MyScreenManager.GetScreenWithFocus() is MyGuiScreenGamePlay) || (MyAPIGateway.Gui?.ChatEntryVisible ?? false)) return false;
        if (navOpen || FlipAndBurnLink.IsNavMenuOpen())
        {
            closingSelf = true; FlipAndBurnLink.CloseNavMenu();
            routePanel = false;
            adding = false; panelGrace = 0;
            return true;
        }
        if (routePanel) { routePanel = adding = false; return true; } // the Route Plan left up after the list closed
        return false;
    }

    /// <summary>Ctrl+M: open the N list with the route panel.</summary>
    public static void PlanKey()
    {
        // no route yet: the list to pick from, with the Route Plan panel beside it
        panelDismissed = false;
        if (!navOpen) FlipAndBurnLink.OpenNavMenu();
        if (Path == null) return;
        routePanel = true; adding = false; panelGrace = Plugin.Now + 1.5;
    }

    private static bool panelDismissed; // CANCEL on the Route Plan beside the N list: not brought up again by itself

    private static void OpenRoutePanel() { routePanel = true; adding = false; }

    /// <summary>A pick in F&amp;B's list while ADD WAYPOINT is on: it becomes a waypoint and the planner's destination stays.</summary>
    private static bool PickWaypoint(string name, V3 v)
    {
        if (!routePanel || !adding || Tracker.TargetName == null) return false;
        if (Tracker.AddUser(name, v)) Notify("Waypoint added: " + name, false);
        else Notify(Tracker.UserPoints.Count >= 8 ? "8 waypoints at most" : "Already in the route: " + name, false);
        return true;
    }

    /// <summary>The route's water at the route panel's thrust and brake caps.</summary>
    private static void UpdateWater()
    {
        Snap.WaterThrust = Limits.ThrustFraction();
        double brake = Limits.BrakeFraction();
        if (!(Snap.WaterRate > 0)) { Snap.WaterUse = double.NaN; return; }
        var p = Tracker.PathWith(Snap.WaterThrust, brake, Limits.MaxSpeed, Snap.ShipVel, Snap.MaxAccel, Snap.MaxSpeed);
        Snap.WaterUse = p == null ? double.NaN : RouteFuel.Litres(p, Snap.MaxAccel, Snap.WaterRate);
        // the water row's "max N % thrust": the highest burn any leg ahead uses (a leg's own limit can be above the route's)
        if (p != null)
            foreach (var kv in Tracker.LegLimits)
                if (kv.Value.ThrustPct > 0 && p.LegTo(kv.Key) >= 0)
                    Snap.WaterThrust = Math.Max(Snap.WaterThrust, Math.Min(100, kv.Value.ThrustPct) / 100);
    }

    // ---- the route plan as text ----

    /// <summary>The route plan as text: a plain GPS list (RoutePrint).</summary>
    public static string PlanText()
    {
        var p = Path;
        if (p == null) return "";
        return RoutePrint.GpsList(p, Snap.WaterUse, Limits.ThrustFraction(), Limits.BrakeFraction(), TermsWithLegs(), clearTerm);
    }

    /// <summary>The pilot's terms by point name, with each leg's own limits (cap / burn / brake) added on the line of the
    /// point the leg ends at.</summary>
    private static Dictionary<string, string> TermsWithLegs()
    {
        var all = new Dictionary<string, string>(pointTerms);
        foreach (var kv in Tracker.Rests) all[kv.Key] = kv.Value;
        foreach (var kv in Tracker.LegLimits)
        {
            string t = kv.Value.Terms();
            if (t.Length == 0) continue;
            all.TryGetValue(kv.Key, out var had);
            // after "stop", ahead of wait and face
            bool stop = had == "stop" || had != null && had.StartsWith("stop ");
            string rest = stop ? had.Substring(4).Trim() : had ?? "";
            all[kv.Key] = ((stop ? "stop " : "") + t + " " + rest).Trim();
        }
        // a bent leg's bend point ("Bend to X") flies the first half of that leg: the same limits
        foreach (var kv in Tracker.LegLimits)
            if (Tracker.Bends.ContainsKey(kv.Key) && kv.Value.Terms().Length > 0 && !all.ContainsKey("Bend to " + kv.Key)) all["Bend to " + kv.Key] = kv.Value.Terms();
        return all;
    }

    // what the pilot wrote in the plan's text that the planner only carries along: terms by point name, and the clear line
    private static readonly Dictionary<string, string> pointTerms = new Dictionary<string, string>();
    private static double clearTerm = double.NaN;

    /// <summary>
    /// The plan's text window, APPLY: the edited flight list becomes the route. <paramref name="original"/> is the
    /// text the window started from. The limits, your waypoints, the destination and detours taken out change the
    /// plan; stop on a waypoint, cap, wait, face and clear are kept and written back. Only the planner's own route
    /// changes: nothing is written to any block, and Flip and Burn's pick is left alone.
    /// </summary>
    public static bool ApplyText(string original, string edited, out string note)
    {
        note = "";
        if (PlayGuard.Blocked) { note = Paused; return false; }
        if (Path == null || !Snap.HasShip) { note = "No route to change: pick a destination first."; return false; }
        var e = FlightList.Plan(original, edited, Path, Tracker.TargetName, Tracker.Target);
        if (!e.Ok) { note = e.Error; return false; }

        var said = new List<string>();
        var lim = Limits;
        if (!double.IsNaN(e.Top)) { lim.MaxSpeed = Math.Max(0, Math.Floor(e.Top)); said.Add("top speed"); }
        if (!double.IsNaN(e.Burn)) { lim.ThrustPct = Math.Max(RouteLimits.MinThrustPct, Math.Min(100, e.Burn)); said.Add("burn"); }
        if (!double.IsNaN(e.Brake)) { lim.BrakePct = Math.Max(RouteLimits.MinThrustPct, Math.Min(100, e.Brake)); said.Add("brake"); }
        Tracker.AccelScale = lim.ThrustFraction(); Tracker.BrakeScale = lim.BrakeFraction(); Tracker.SpeedCap = lim.MaxSpeed;

        int gone = 0;
        foreach (var d in e.DetoursRemoved) if (RemoveDetourNear(d, out _)) gone++;
        if (gone > 0) said.Add(gone == 1 ? "a detour removed" : gone + " detours removed");

        string warning = "";
        int n = e.Stops.Count;
        CurrentStops(out var have, out var haveNames);
        bool same = have.Length == n;
        for (int i = 0; same && i < n; i++)
            same = haveNames[i] == e.Stops[i].Name && V3.Distance(new V3(have[i].X, have[i].Y, have[i].Z), e.Stops[i].Pos) < 1;
        if (!same)
        {
            if (e.DestinationKept)
            {
                // the destination stays as it is (a pick in Flip and Burn's list stays that pick): only your waypoints change
                Tracker.UserPoints.Clear();
                for (int i = 0; i < n - 1; i++)
                    if (!Tracker.AddUser(e.Stops[i].Name, e.Stops[i].Pos, true)) warning += " " + e.Stops[i].Name + " was left out (it's at the same place as another stop).";
                Tracker.Replan(Snap.ShipPos);
            }
            else
            {
                var stops = new VRageMath.Vector3D[n]; var names = new string[n];
                for (int i = 0; i < n; i++) { stops[i] = new VRageMath.Vector3D(e.Stops[i].Pos.X, e.Stops[i].Pos.Y, e.Stops[i].Pos.Z); names[i] = e.Stops[i].Name; }
                if (!PlanStops("", stops, names, out string w, false)) { note = w; return false; }
                if (!string.IsNullOrEmpty(w)) warning += " " + w;
            }
            said.Add(n == 1 ? "1 stop" : n + " stops");
        }
        var restsWere = new Dictionary<string, string>(Tracker.Rests);
        Tracker.Rests.Clear();
        bool termsWere = pointTerms.Count > 0 || restsWere.Count > 0 || !double.IsNaN(clearTerm);
        pointTerms.Clear();
        // cap, burn and brake on a point's line are that leg's own limits (planned with, and set in the route panel)
        var legsWere = new Dictionary<string, LegLimit>(Tracker.LegLimits);
        Tracker.LegLimits.Clear();
        foreach (var kv in e.Terms)
        {
            var leg = LegLimit.Take(kv.Value, out string rest);
            if (leg != null) Tracker.LegLimits[kv.Key] = leg;
            if (rest == "stop" || rest.StartsWith("stop ")) Tracker.Rests[kv.Key] = rest;
            else if (rest.Length > 0) pointTerms[kv.Key] = rest;
        }
        // a waypoint that is now a stop, or no longer one, is planned as such
        bool restsSame = restsWere.Count == Tracker.Rests.Count;
        foreach (var kv in restsWere) restsSame &= Tracker.Rests.ContainsKey(kv.Key);
        if (Snap.HasShip && (!restsSame || !same && Tracker.Rests.Count > 0)) Tracker.Replan(Snap.ShipPos);
        bool legsSame = legsWere.Count == Tracker.LegLimits.Count;
        foreach (var kv in legsWere) legsSame &= Tracker.LegLimits.TryGetValue(kv.Key, out var now) && now.SameAs(kv.Value);
        if (!legsSame) said.Add(Tracker.LegLimits.Count == 0 ? "legs back to the route's limits" : Tracker.LegLimits.Count == 1 ? "1 leg with its own limits" : Tracker.LegLimits.Count + " legs with their own limits");
        clearTerm = e.Clear;
        if (pointTerms.Count > 0 || Tracker.Rests.Count > 0 || !double.IsNaN(clearTerm) || termsWere) said.Add("terms");
        nextRoute = 0;
        PublishNow();
        Plugin.SaveSettings();
        note = (said.Count == 0 ? "Nothing to change: the route is as the text says." : "Route changed: " + string.Join(", ", said) + ".") + warning;
        return true;
    }

    /// <summary>
    /// Puts the route plan on the clipboard as a GPS list (the copy key, the route panel's COPY button). Returns what
    /// to tell the pilot.
    /// </summary>
    public static string CopyPlan(out bool ok)
    {
        ok = false;
        if (PlayGuard.Blocked) return Paused;
        if (Path == null) return "No route to copy: pick a destination first.";
        string text = PlanText();
        if (string.IsNullOrEmpty(text)) return "The route can't be written out.";
        var f = Plugin.Settings.CopyFormat;
        try { VRage.Utils.MyClipboardHelper.SetClipboard(RoutePrint.As(text, f)); } catch (Exception e) { return "Can't copy: " + e.Message; }
        ok = true;
        return CopiedNote(f);
    }

    /// <summary>What to tell the pilot after a copy in that format.</summary>
    public static string CopiedNote(RoutePrint.Format f)
    {
        return f == RoutePrint.Format.Navos ? "Route copied for NAVOS: paste it between a Journey's Start and End lines."
            : f == RoutePrint.Format.Gps ? "Route copied as GPS lines."
            : "Route copied as a GPS list: each GPS line pastes into the GPS tab.";
    }


    /// <summary>Shift+right-click on one of your waypoints in the full map: removes it. Null when it isn't one.</summary>
    public static string RemoveWaypoint(string name, V3 pos)
    {
        int i = Tracker.UserPoints.FindIndex(u => u.Name == name);
        if (i < 0) i = Tracker.UserPoints.FindIndex(u => V3.Distance(u.Pos, pos) < 100);
        if (i < 0) return null;
        string n = Tracker.UserPoints[i].Name;
        Tracker.RemoveUser(i);
        nextRoute = 0;
        return "Waypoint removed: " + n + (Tracker.UserPoints.Count > 0 ? " (" + Tracker.UserPoints.Count + " left)" : "");
    }

    /// <summary>
    /// Shift+right-click on a detour in the map: the route goes straight past that world (every detour round it), also
    /// after it's planned again; R in the full map, or a new destination, brings the detours back.
    /// </summary>
    public static string RemoveDetour(string name, V3 pos)
    {
        int i = Tracker.Waypoints.FindIndex(w => !w.User && w.Name == name);
        if (i < 0) i = Tracker.Waypoints.FindIndex(w => !w.User && V3.Distance(w.Pos, pos) < 100);
        if (i < 0) return "That detour is gone";
        string around = Tracker.Waypoints[i].Around?.Name;
        string past = Tracker.RemoveDetour(i);
        if (past == null) return "That isn't a detour";
        nextRoute = 0;
        return around != null ? "Detour removed: straight past " + past + " (R re-plans)" : "Detour removed: " + Names.Short(past);
    }

    /// <summary>Where one of your waypoints is (the point you placed, not the stop short of a station). False when it isn't one.</summary>
    public static bool UserWaypoint(string name, out V3 pos)
    {
        int i = Tracker.UserPoints.FindIndex(u => u.Name == name);
        pos = i >= 0 ? Tracker.UserPoints[i].Pos : default;
        return i >= 0;
    }

    /// <summary>Dragging one of your waypoints up or down in the full map: moves it and plans the route again.</summary>
    public static string MoveWaypoint(string name, V3 pos, double rise, bool flat = false)
    {
        int i = Tracker.UserPoints.FindIndex(u => u.Name == name);
        if (i < 0) return "That waypoint is gone";
        var from = Tracker.UserPoints[i].Pos;
        if (!Tracker.MoveUser(i, pos)) return "Can't move " + name + " onto another point of the route";
        nextRoute = 0;
        if (flat) return name + " moved " + Fmt.Dist(V3.Distance(from, pos)) + " across";
        return name + " moved " + Fmt.Dist(Math.Abs(rise)) + (rise >= 0 ? " up" : " down");
    }

    /// <summary>
    /// Dragging a flip point (or a bend) up or down in the full map: the leg ending at <paramref name="leg"/> curves
    /// through the new point without stopping. Back near the straight line, it's straight again.
    /// </summary>
    public static string BendLeg(string leg, V3 pos)
    {
        var p = Path;
        int i = p?.LegTo(leg) ?? -1;
        if (i < 0) return "That leg is gone";
        var r = p.Legs[i];
        double len = V3.Distance(r.Start, r.Target);
        double off = V3.SegmentDistance(r.Start, r.Target, pos, out _);
        nextRoute = 0;
        if (off < Math.Max(1000, len * 0.005)) { Tracker.Bend(leg, null); return "Leg straightened"; }
        Tracker.Bend(leg, pos);
        return "Leg bent " + Fmt.Dist(off) + " off the line (flown without stopping)";
    }

    /// <summary>Shift+right-click on a bend: the leg is straight again.</summary>
    public static string StraightenLeg(string leg)
    {
        if (leg == null || !Tracker.Bends.ContainsKey(leg)) return "That leg isn't bent";
        Tracker.Bend(leg, null);
        nextRoute = 0;
        return "Leg straightened";
    }

    /// <summary>Where a leg's flip point drag starts from: its bend, if it has one.</summary>
    public static bool LegBend(string leg, out V3 pos) => Tracker.Bends.TryGetValue(leg ?? "", out pos);

    /// <summary>Shift+right-click in the full map: a waypoint into the route where it fits (name null = "Waypoint n").</summary>
    public static string InsertWaypoint(string name, V3 pos)
    {
        if (Tracker.TargetName == null) return "Set a destination first (Shift+click)";
        if (Tracker.UserPoints.Count >= 8) return "8 waypoints at most";
        name = name ?? Tracker.NextUserName();
        if (!Tracker.InsertUser(name, pos)) return "Can't add " + name + ": it's in the route already";
        nextRoute = 0;
        int i = Tracker.UserPoints.FindIndex(u => u.Name == name);
        return "Waypoint added: " + name + " (point " + (i + 1) + " of " + (Tracker.UserPoints.Count + 1) + ")";
    }

    /// <summary>Shift+click in a map: make the point the planner's destination (a waypoint while adding). Flip and
    /// Burn's own pick is left as it is.</summary>
    public static string SetDestination(string name, string kind, V3 pos, string detail = null)
    {
        if (kind == "Your ship") return "That's your ship.";
        if (routePanel && adding && Tracker.TargetName != null)
            return Tracker.AddUser(name, pos) ? "Waypoint added: " + name : "Can't add " + name + " (already in the route, or 8 waypoints)";
        if (name == Tracker.TargetName && V3.Distance(pos, Tracker.Target) < 100) return name + " is the destination already.";
        SetOwn(name, pos, kind == "Waypoint");
        return "Destination: " + name + ". " + (Binds.Plan.IsNone ? "Open the route plan" : Binds.Plan.Display + ": route plan") + ".";
    }

    /// <summary>The controlled ship's mass now (kg, with cargo); 0 when it can't be read.</summary>
    public static double ShipMass()
    {
        try { var g = ControlledGrid(); return g == null ? 0 : Math.Max(0, g.GetCurrentMass()); } catch { return 0; }
    }

    /// <summary>RouteApi.Estimate: a trip through these stops with the Route Plan's limits; the map's route is left alone.</summary>
    public static bool Estimate(VRageMath.Vector3D[] stops, double extraMassKg, out RouteEstimate.Result r, bool rest = false)
    {
        var pts = new List<V3>();
        if (stops != null) foreach (var s in stops) pts.Add(new V3(s.X, s.Y, s.Z));
        var like = new RouteTracker
        {
            Avoid = Tracker.Avoid, AvoidFields = Tracker.AvoidFields, AvoidSectors = Tracker.AvoidSectors, Clearance = Tracker.Clearance, ArriveRadius = Tracker.ArriveRadius, Obstacles = Tracker.Obstacles, Zones = Tracker.Zones, AvoidZones = Tracker.AvoidZones,
            AccelScale = Limits.ThrustFraction(), BrakeScale = Limits.BrakeFraction(), SpeedCap = Limits.MaxSpeed, Curved = Limits.Parabolic,
        };
        return RouteEstimate.Make(like, pts, Snap.ShipPos, Snap.ShipVel, Snap.MaxAccel, Snap.MaxSpeed, ShipMass(), extraMassKg, Snap.Water, Snap.WaterCap, Snap.WaterRate, out r, rest);
    }

    /// <summary>RouteApi.Plan / Set: the last stop becomes the destination, the others waypoints in order; with
    /// <paramref name="open"/> the Route Plan comes up (without the N list). <paramref name="rest"/>: the ship rests at each stop
    /// (<see cref="RouteApi.PlanStops"/>).</summary>
    public static bool PlanStops(string title, VRageMath.Vector3D[] stops, string[] names, out string warning, bool open = true, bool rest = false)
    {
        warning = "";
        int n = stops?.Length ?? 0;
        if (n == 0) { warning = "No stops."; return false; }
        if (n > RouteEstimate.MaxStops) { warning = RouteEstimate.MaxStops + " stops at most."; return false; }
        // each stop under its own name: the route keeps what belongs to a stop by name, and a run can come back to a place
        // (the destination keeps the plain name)
        var own = new string[n];
        for (int i = n - 1; i >= 0; i--)
        {
            string s = names != null && i < names.Length ? (names[i] ?? "").Trim() : "";
            if (s.Length == 0) s = "Stop " + (i + 1);
            own[i] = s;
            for (int k = 2; Array.IndexOf(own, own[i], i + 1) >= 0; k++) own[i] = s + " (" + k + ")";
        }
        string Name(int i) => own[i];
        // stops the route already has stay stops when a map sets it again with a point moved
        var rests = rest || open ? new Dictionary<string, string>() : new Dictionary<string, string>(Tracker.Rests);
        if (rest) for (int i = 0; i < n - 1; i++) rests[own[i]] = RouteTracker.RestTerms;
        var end = new V3(stops[n - 1].X, stops[n - 1].Y, stops[n - 1].Z);
        adding = false;
        SetOwn(Name(n - 1), end, false);
        if (Tracker.TargetName != Name(n - 1)) { warning = "The planner didn't take the destination."; return false; }
        // (the same place picked again keeps the old route's waypoints: the route is these stops and no others)
        if (Tracker.UserPoints.Count > 0) { Tracker.UserPoints.Clear(); Tracker.Replan(Snap.ShipPos); }
        Tracker.Rests.Clear();
        for (int i = 0; i < n - 1; i++) if (rests.TryGetValue(own[i], out var terms)) Tracker.Rests[own[i]] = terms;
        if (rest) { pointTerms.Clear(); clearTerm = double.NaN; }
        for (int i = 0; i < n - 1; i++)
            if (i == n - 2 && VRageMath.Vector3D.Distance(stops[i], stops[n - 1]) < 100 || !Tracker.AddUser(Name(i), new V3(stops[i].X, stops[i].Y, stops[i].Z), true))
                warning += (warning.Length > 0 ? " " : "") + Name(i) + " was left out (it's at the same place as another stop).";
        Tracker.Update(Name(n - 1), end, Snap.HasShip, Snap.ShipPos, Snap.ShipVel, Snap.MaxAccel, Snap.MaxSpeed);
        nextRoute = 0;
        // the Route Plan by itself: the N list has nothing to pick for a route that is already set
        if (open) { panelDismissed = false; OpenRoutePanel(); }
        FullMapPanel.Picked(Name(n - 1)); // set from the full map: the Route Plan comes up on it
        PublishNow();
        if (!open && string.IsNullOrWhiteSpace(title)) return true; // set from a map (a drag sets it every frame): no notice
        Notify((string.IsNullOrWhiteSpace(title) ? "Route" : title.Trim()) + ": " + n + (n == 1 ? " stop" : " stops") + " to " + Name(n - 1) + ".");
        return true;
    }

    /// <summary>RouteApi.Stops: the route's stops as they are now, your waypoints in order and then the destination
    /// (the detours the planner adds are not stops). False with no route.</summary>
    public static bool CurrentStops(out VRageMath.Vector3D[] stops, out string[] names)
    {
        stops = new VRageMath.Vector3D[0]; names = new string[0];
        if (Tracker.TargetName == null) return false;
        var points = Tracker.UserPoints.FindAll(u => !Tracker.Rested(u.Name));
        int n = points.Count + 1;
        stops = new VRageMath.Vector3D[n]; names = new string[n];
        for (int i = 0; i < n - 1; i++)
        {
            var u = points[i];
            stops[i] = new VRageMath.Vector3D(u.Pos.X, u.Pos.Y, u.Pos.Z); names[i] = u.Name;
        }
        var t = Tracker.Target;
        stops[n - 1] = new VRageMath.Vector3D(t.X, t.Y, t.Z); names[n - 1] = Tracker.TargetName;
        return true;
    }

    /// <summary>The destination is a point in space set from the map (so it can be dragged about).</summary>
    private static string ownTarget;
    public static bool OwnDestination(string name) => name != null && name == ownTarget && Tracker.TargetName == name;

    /// <summary>Dragging the destination you set in space: moves it (up / down, or across the plane when flat).</summary>
    public static string MoveDestination(string name, V3 from, V3 to, bool flat)
    {
        if (!OwnDestination(name)) return "Only a destination you placed can be moved";
        SetOwn(name, to, true);
        double d = flat ? V3.Distance(from, to) : Math.Abs(to.Y - from.Y);
        return name + " moved " + Fmt.Dist(d) + (flat ? "" : to.Y >= from.Y ? " up" : " down");
    }

    /// <summary>Right-click on the destination in the full map: the route is dropped.</summary>
    public static string ClearDestination() => ClearRoute();


    private static readonly SeatWatch Seat = new SeatWatch();

    /// <summary>
    /// CLEAR ROUTE (the map card, Delete in the full map, right-click on the destination): drops the route and your
    /// waypoints. Flip and Burn's own pick is left alone; it isn't planned again until you pick another.
    /// </summary>
    public static string ClearRoute()
    {
        if (Tracker.TargetName == null && Tracker.UserPoints.Count == 0) return "No route to clear";
        string name = Tracker.TargetName;
        DropRoute();
        return "Route cleared" + (name != null ? ": " + name : "");
    }


    /// <summary>After a change made through RouteApi: the route is planned and handed to the map now, not at the
    /// next tick, so what was dragged on the map doesn't jump back for a moment.</summary>
    public static void PublishNow()
    {
        if (Tracker.TargetName != null && Snap.HasShip)
            Tracker.Update(Tracker.TargetName, Tracker.Target, true, Snap.ShipPos, Snap.ShipVel, Snap.MaxAccel, Snap.MaxSpeed);
        handedAt = double.MinValue;
        HandOff(Plugin.Now);
    }

    /// <summary>RouteApi.RemoveDetour: the detour point nearest <paramref name="at"/>; the route then goes straight
    /// past that world until <see cref="RestoreDetours"/>.</summary>
    public static bool RemoveDetourNear(V3 at, out string warning)
    {
        warning = "";
        int best = -1; double bd = double.MaxValue;
        for (int i = Tracker.Next; i < Tracker.Waypoints.Count; i++)
        {
            if (Tracker.Waypoints[i].User) continue;
            double d = V3.Distance(Tracker.Waypoints[i].Pos, at);
            if (d < bd) { bd = d; best = i; }
        }
        if (best < 0) { warning = "The route has no detour."; return false; }
        if (Tracker.RemoveDetour(best) == null) { warning = "That isn't a detour."; return false; }
        PublishNow();
        return true;
    }

    /// <summary>RouteApi.RestoreDetours: plans round the worlds whose detours were removed again.</summary>
    public static bool RestoreDetours(out string warning)
    {
        warning = "";
        if (Tracker.Skipped.Count == 0) { warning = "No detour was removed."; return false; }
        Replan(true);
        PublishNow();
        return true;
    }

    /// <summary>The leg whose flip point or bend point is nearest <paramref name="at"/> (its end's name), or null.</summary>
    private static string LegNear(V3 at, bool bentOnly)
    {
        var p = Path;
        if (p == null) return null;
        string best = null; double bd = double.MaxValue;
        foreach (var leg in p.Legs)
        {
            if (leg.TargetName == null) continue;
            bool bent = Tracker.Bends.TryGetValue(leg.TargetName, out var bend);
            if (bentOnly && !bent) continue;
            double d = bent ? V3.Distance(bend, at) : V3.Distance(leg.FlipPoint, at);
            if (d < bd) { bd = d; best = leg.TargetName; }
        }
        return best;
    }

    /// <summary>RouteApi.Bend: the leg whose flip point or bend is nearest <paramref name="legPoint"/> curves through
    /// <paramref name="to"/> (back near the straight line: straight again).</summary>
    public static bool BendNear(V3 legPoint, V3 to, out string warning)
    {
        warning = "";
        string leg = LegNear(legPoint, false);
        if (leg == null) { warning = "No route to bend."; return false; }
        BendLeg(leg, to);
        PublishNow();
        return true;
    }

    /// <summary>RouteApi.Straighten: the bent leg whose bend point is nearest <paramref name="bendPoint"/> is straight again.</summary>
    public static bool StraightenNear(V3 bendPoint, out string warning)
    {
        warning = "";
        string leg = LegNear(bendPoint, true);
        if (leg == null) { warning = "No leg is bent."; return false; }
        StraightenLeg(leg);
        PublishNow();
        return true;
    }

    /// <summary>You sat down in another ship: the route planned in the last one stays behind.</summary>
    private static void NewShip()
    {
        if (Tracker.TargetName == null && Tracker.UserPoints.Count == 0) return;
        string was = Tracker.TargetName;
        DropRoute();
        Notify("Another ship: the route" + (was != null ? " to " + Names.Short(was) : "") + " stays with the last one.", false);
    }

    /// <summary>The route is gone: cleared, or flown to the end. Flip and Burn's pick (not ours to clear) is ignored until it changes.</summary>
    private static void DropRoute()
    {
        ownName = null; ownTarget = null;
        pointTerms.Clear(); clearTerm = double.NaN;
        Tracker.Cancel(fnbName, fnbPos);
        Snap.FnbTargetName = fnbName; Snap.FnbTarget = fnbPos;
        routePanel = adding = false;
        awayFromTarget = false;
        nextRoute = 0;
    }

    /// <summary>The ship has been well away from the destination since the route was set (so being there now is arriving).</summary>
    private static bool awayFromTarget;

    /// <summary>At the destination (inside the arrive radius, nearly stopped) after being away from it.</summary>
    private static void CheckArrived()
    {
        if (Path == null || !Snap.HasShip) { awayFromTarget = false; return; }
        // at where the route stops (above a world, short of a station), or on the point itself
        double d = Math.Min(V3.Distance(Snap.ShipPos, Tracker.Target), V3.Distance(Snap.ShipPos, RouteExport.StopPoint(Path, out _)));
        if (d > Tracker.ArriveRadius * 2) { awayFromTarget = true; return; }
        if (!awayFromTarget || Tracker.Next < Tracker.Waypoints.Count) return;
        if (d < Tracker.ArriveRadius && Snap.ShipVel.Length < 100)
        {
            string name = Tracker.TargetName;
            DropRoute();
            Notify("Arrived at " + name + ".");
        }
    }

    public static void Notify(string text, bool ok = true)
    {
        if (string.IsNullOrEmpty(text)) return;
        try { MyAPIGateway.Utilities.ShowNotification(text, 4000, ok ? "White" : "Red"); } catch { }
        if (!ok) Plugin.Log("notice: " + text);
    }

    /// <summary>Picks the route again from where the ship is now (new detours).</summary>
    /// <param name="detoursBack">Plan round the worlds whose detours you removed again (R in the full map).</param>
    public static void Replan(bool detoursBack = false)
    {
        if (detoursBack) Tracker.Skipped.Clear();
        Tracker.Avoid = Plugin.Settings.AvoidBodies;
        Tracker.AvoidFields = Plugin.Settings.AvoidFields;
        Tracker.AvoidSectors = Plugin.Settings.AvoidSectors;
        Tracker.AvoidZones = Plugin.Settings.AvoidHostile;
        RouteExport.Offset = Plugin.Settings.OffsetKm * 1000;
        if (Snap.HasShip) Tracker.Replan(Snap.ShipPos);
        Snap.Track.Clear();
        nextRoute = 0;
    }

    private static readonly List<V3> ahead = new List<V3>();

    /// <summary>The ship's lift (<see cref="DetourPlanner.ShipAccel"/>) the route was last planned again for.</summary>
    private static double plannedLift, nextLiftReplan;

    private static bool GravityKnown()
    {
        foreach (var w in SystemData.Worlds) if (w.SurfaceG > 0) return true;
        return false;
    }

    /// <summary>Where the ship will go from here as it corrects onto the route, to the destination (drawn dashed).</summary>
    private static void Project()
    {
        var p = Path;
        if (p == null || !Snap.HasShip) { Snap.Prediction.Clear(); Snap.PredictionPhases.Clear(); Snap.PredictionArrives = true; return; }
        // a curved route: the point-to-point projection would overshoot a curve's many points, so instead the arc the
        // ship flies from its velocity now onto the curve, then the curve (nothing to correct: drawn as planned)
        if (p.Legs.Exists(l => l.Curved))
        {
            var leg = p.Curved ? p.First : p.Legs.Find(l => l.Curved);
            if (leg.Curved)
            {
                Trajectory.Join(Snap.ShipPos, Snap.ShipVel, leg, p.MaxAccel, p.MaxSpeed, Snap.Prediction, Snap.PredictionPhases);
                Snap.PredictionArrives = true;
                return;
            }
        }
        ahead.Clear();
        // (a parabolic route with a stop first: as far as that stop)
        if (p.Curved && p.Legs.Count > 1) ahead.Add(p.First.Target); else ahead.AddRange(p.Ahead());
        Snap.PredictionArrives = Trajectory.Predict(Snap.ShipPos, Snap.ShipVel, ahead, p.MaxAccel, p.MaxSpeed, Tracker.ArriveRadius, Snap.Prediction, p.Eta, phases: Snap.PredictionPhases, stops: true);
    }

    /// <summary>Mouse in screen pixels (works under RichHud's cursor, where the GUI cursor isn't updated).</summary>
    public static void Mouse(out float x, out float y)
    {
        var input = MyInput.Static;
        var full = MyGuiManager.GetFullscreenRectangle();
        var area = input.GetMouseAreaSize();
        var p = input.GetMousePosition();
        x = area.X > 0 ? p.X / area.X * full.Width : p.X;
        y = area.Y > 0 ? p.Y / area.Y * full.Height : p.Y;
    }

    public static bool InGameScreen => InGame;

    /// <summary>
    /// Where the map draws on the HUD, for the other plugins' settings previews (<see cref="SDX2_RoutePlanner.HudAreas"/>):
    /// name, x / y / width / height as fractions of the display, and whether it is drawn right now. The map's windows
    /// are listed where the settings put them even while hidden. temporary: what only comes up for a while instead
    /// (the route panel), where it was last drawn.
    /// </summary>
    public static void HudAreas(List<VRage.MyTuple<string, VRageMath.Vector4, bool>> list, bool temporary)
    {
        var full = MyGuiManager.GetFullscreenRectangle();
        float w = full.Width, h = full.Height;
        if (w <= 0 || h <= 0) return;
        bool drawn = Plugin.Now - hudDrawnAt < 0.5;
        if (!temporary)
        {
            if (Plugin.Settings.FlightInfoHud) AddArea(list, InfoArea, InfoBox(w, h), drawn && infoUp, w, h);
            return;
        }
        AddArea(list, "Route panel", PlanArea(w, h), drawn && routeUp, w, h);
    }

    // where the route panel was last drawn (zero until first seen), and whether it was up in the last frame
    private static Box lastRouteBox;
    private static bool routeUp;

    /// <summary>After each HUD draw: remembers where the route panel is.</summary>
    private static void RememberAreas()
    {
        routeUp = panelBox.W > 0;
        if (routeUp) lastRouteBox = panelBox;
    }

    private static void AddArea(List<VRage.MyTuple<string, VRageMath.Vector4, bool>> list, string name, Box b, bool visible, float w, float h)
    {
        if (b.W > 0 && b.H > 0) list.Add(VRage.MyTuple.Create(name, new VRageMath.Vector4(b.X / w, b.Y / h, b.W / w, b.H / h), visible));
    }

    public static string Paused => "Route Planner is paused (" + PlayGuard.Reason + ").";

    /// <summary>When a world with Flip and Burn has loaded.</summary>
    public static void Start() { }

    // ---- the controller on the buttons under the N list ----
    // The N list (Rich HUD) has its own controller cursor (right stick, LB clicks). These buttons take the D-pad instead:
    // a D-pad push while they show gives them the controller, and from then the game screen's input is held (GamePlayInputPatch)
    // so A, the D-pad and the sticks don't fly the ship or use the toolbar. B closes the list and the Route Plan (as Esc does) and
    // the controller goes back to the ship. Keyboard or mouse use, or the buttons going away, gives it back too.
    private static bool padCaptured;
    private static double panelsDrawn = -1; // when DrawAll last drew buttons under the list

    /// <summary>The D-pad has the buttons under the N list (the game's input is held meanwhile).</summary>
    public static bool PadCaptured => padCaptured;

    /// <summary>
    /// From the game screen's input (each update): whether the buttons have the controller now, so the game screen
    /// skips its input. The D-pad push that takes them and the B that closes the list go no further either.
    /// </summary>
    public static bool PadInput()
    {
        bool up = navOpen && !OutOfCockpit && !PlayGuard.Blocked && GamePad.Active;
        bool shown = up && Plugin.Now - panelsDrawn < 0.25 && ui.HasControls;
        const bool mapUsed = false;
        if (!shown) { padCaptured = false; return mapUsed; }
        if (!padCaptured)
        {
            if (GamePad.Dpad() == PanelUi.PadDir.None) return mapUsed;
            padCaptured = true; ui.Focus = -1; // the first push lands on the first button
            return true;
        }
        // B closes the list and the Route Plan, as Esc does
        if (GamePad.BPressed || GamePad.BackPressed) { padCaptured = false; ui.Focus = -1; EscapeClose(); }
        return true;
    }

    /// <summary>OnlyInCockpit is on and you're not in a ship controller: nothing drawn, no keys. Visible and the pin are
    /// kept, so it all comes back when you sit down.</summary>
    public static bool OutOfCockpit => Plugin.Settings.OnlyInCockpit && !Snap.InCockpit;

    /// <summary>Drawn after the game screen (GamePlayDrawPatch), on the main thread. Not over the pause menu, the
    /// terminal or a pop-up. While Rich HUD's cursor shows, a cursor is drawn over the map too (its own goes under).</summary>
    public static void Draw()
    {
        double now = Plugin.Now, dt = Math.Min(0.1, Math.Max(0, now - lastDraw));
        lastDraw = now;
        if (OutOfCockpit || !InGame) return;
        if (PlayGuard.Blocked && !PlayGuard.ViewOnly) return; // AFK: everything is still shown, read-only (no keys, mouse, prompts or writes)
        panelBox = default;
        hudDrawnAt = now;
        DrawAll(now, dt);
        RememberAreas();
        if (!cursorFree || !RichHudCursor.Shown) return; // the shared cursor is the game's own, drawn on top already
        Mouse(out float cx, out float cy);
        if (panelBox.Contains(cx, cy))
            RichHudCursor.Draw(cx, cy, MyGuiManager.GetFullscreenRectangle().Height);
    }

    private static Box panelBox; // the route panel this frame

    /// <summary>Under the figures where the Route Plan would be, when only the autopilot block has a route.</summary>
    public const string FlownNote = "From the autopilot block. Pick a destination to plan another.";

    /// <summary>What the ship is to do now on the route: the turn step (or null), the leg, the leg with its slack, the phase.</summary>
    private struct CueStep { public BurnGuide.Step Step; public RoutePlan Real, Leg; public BurnGuide.Phase Phase; public V3 Aim; }

    private static CueStep StepNow(RoutePath path, bool autopilot)
    {
        var c = new CueStep();
        if (path.Legs.Count == 0) return c;
        // a parabolic route (or a leg you bent): straight stretches between turn burns, each turn one heading held
        c.Step = BurnGuide.TurnStep(path, Snap.ShipPos, Snap.ShipVel, Snap.MaxAccel);
        bool turning = c.Step != null && c.Step.InTurn;
        c.Real = c.Step != null ? c.Step.Real : BurnGuide.HandLeg(path); // ends where the route stops, not on a world's centre
        c.Leg = turning ? null // with a pilot's slack, or the autopilot's own
            : autopilot ? BurnGuide.Padded(c.Real, Snap.ShipPos, Snap.ShipVel, AutopilotPath.FlipBuffer, AutopilotPath.BrakeShare)
            : BurnGuide.Padded(c.Real, Snap.ShipPos, Snap.ShipVel);
        c.Phase = turning ? BurnGuide.Phase.Turn : autopilot ? AutopilotPath.Guide(path, Snap.ShipPos, Snap.ShipVel, Snap.ShipFwd, GravityWatch.At(Snap.ShipPos), out c.Aim) : BurnGuide.PhaseOf(c.Leg);
        return c;
    }

    /// <summary>
    /// Flying by hand: your nose's marker and where to point it to burn onto the route's line (or brake along it, or
    /// correct a drift while coasting), projected through the game's camera. Drawing only.
    /// </summary>
    private static bool DrawBurnGuide(RoutePath path, CueStep cue, float sw, float sh, float px, Box line, bool autopilot)
    {
        var cam = Sandbox.Game.World.MySector.MainCamera;
        if (cam == null || path.Legs.Count == 0) return false;
        var step = cue.Step; var real = cue.Real; var leg = cue.Leg; var phase = cue.Phase;
        bool turning = phase == BurnGuide.Phase.Turn;
        int n = path.Next;
        // (the autopilot flies at the point from where it is, not back onto a line)
        var from = step != null ? step.From : autopilot ? Snap.ShipPos : n > 0 && n - 1 < path.Waypoints.Count ? path.Waypoints[n - 1].Pos : Tracker.PlanFrom;
        var to = step != null ? step.To : n < path.Waypoints.Count ? path.Waypoints[n].Pos : path.Target;
        double accel = turning ? 0 : phase == BurnGuide.Phase.Brake && leg.BrakeAccel > 0 ? leg.BrakeAccel : leg.MaxAccel;
        var aim = turning ? step.Turn.Heading : autopilot ? cue.Aim : BurnGuide.Aim(from, to, Snap.ShipPos, Snap.ShipVel, accel, phase);
        if (aim.LengthSq < 0.5) return false;
        var proj = cam.ProjectionMatrix;
        float margin = px * 2.5f, foot = sh * 0.21f; // edge marks stay above the game's toolbar and gauges
        BurnGuide.Project(ToCam(cam, Snap.ShipFwd), proj.M11, proj.M22, sw, sh, margin, out float nx, out float ny, out bool noseOn);
        BurnGuide.Project(ToCam(cam, aim), proj.M11, proj.M22, sw, sh, margin, foot, out float ax, out float ay, out bool aimOn);
        if (!aimOn) BurnGuide.Clear(line, px, sh, ax, ref ay); // an edge mark and its label stay off the MANUAL line
        string after = step != null ? (step.HasTurn ? step.After : null)
            : n < path.Waypoints.Count ? (n + 1 < path.Waypoints.Count ? path.Waypoints[n + 1].Name : path.TargetName) : null;
        // how hard to thrust, and whether full thrust still stops the ship in time (a turn: the push it takes)
        double pct = step?.TurnPct ?? double.NaN, err = double.NaN, dist = 0;
        if (!turning)
        {
            var toPoint = real.Target - Snap.ShipPos;
            dist = toPoint.Length;
            double closing = dist > 1 ? Snap.ShipVel.Dot(toPoint) / dist : 0;
            pct = BurnGuide.ThrustPct(phase, leg.MaxAccel, Snap.MaxAccel, dist, closing, real.EndSpeed);
            err = BurnGuide.StopError(phase, dist, closing, real.EndSpeed, Snap.MaxAccel);
        }
        string stop = stopCall.Update(Plugin.Now, phase, err, dist, out bool bad);
        // where the nose goes at the next change (the flip, or the turn: onto the next leg, or a turn burn's heading)
        V3? afterPos = step != null ? (step.HasTurn ? step.Turn.Corner + step.Turn.Out * 1000 : (V3?)null)
            : n < path.Waypoints.Count ? (n + 1 < path.Waypoints.Count ? path.Waypoints[n + 1].Pos : path.Target) : (V3?)null;
        string nextLabel = null;
        var nextAim = turning ? V3.Zero : BurnGuide.NextAim(leg, phase, from, to, afterPos, out nextLabel);
        if (nextLabel == "TURN" && step != null && step.HasTurn) nextAim = step.Turn.Heading;
        bool hasNext = nextLabel != null && nextAim.LengthSq > 0.5;
        double inT = !hasNext || !leg.HasBurnPlan ? double.NaN : nextLabel == "TURN" ? leg.Eta
            : phase == BurnGuide.Phase.Coast ? leg.CoastTime : leg.BurnTime + leg.CoastTime;
        string nextWhen = double.IsNaN(inT) || leg.TooFastToStop ? null : Fmt.Time(inT);
        double angle = BurnGuide.Angle(Snap.ShipFwd, aim);
        string nextText = turning ? BurnGuide.TurnNext(step) : BurnGuide.Next(leg, phase, after);
        // the markers, for Protogen Systems Camera Overlays to draw; while it does, they are not drawn here
        var f = Snap.ShipFwd;
        AppDomain.CurrentDomain.SetData(CuesKey, new object[]
        {
            1, RouteHandoff.Owner, DateTime.UtcNow.Ticks,
            new[] { f.X, f.Y, f.Z }, new[] { aim.X, aim.Y, aim.Z }, phase.ToString(), angle, nextText, pct, stop, bad,
            hasNext ? new[] { nextAim.X, nextAim.Y, nextAim.Z } : null, hasNext ? nextLabel : null, nextWhen,
        });
        cuesSet = true;
        if (CuesTaken()) return true;
        if (hasNext)
        {
            BurnGuide.Project(ToCam(cam, nextAim), proj.M11, proj.M22, sw, sh, margin, foot, out float qx, out float qy, out bool qOn);
            if (!qOn) BurnGuide.Clear(line, px, sh, qx, ref qy);
            BurnGuide.DrawNext(canvas, px, qx, qy, qOn, nx, ny, nextLabel, nextWhen);
        }
        BurnGuide.Draw(canvas, px, nx, ny, noseOn, ax, ay, aimOn, phase, angle, nextText, pct, stop, bad);
        double speed = Snap.ShipVel.Length;
        if (speed > 5)
        {
            BurnGuide.Project(ToCam(cam, Snap.ShipVel.Normalized), proj.M11, proj.M22, sw, sh, margin, out float vx, out float vy, out bool vOn);
            BurnGuide.DrawVector(canvas, px, vx, vy, vOn, "VEL " + Fmt.Speed(speed));
        }
        return noseOn;
    }

    /// <summary>
    /// The nose and aim markers handed to Protogen Systems Camera Overlays (AppDomain data, version 1), set each
    /// frame they apply and null otherwise: { 1, owner, UTC ticks, nose xyz, aim xyz, phase (Burn | Coast | Brake |
    /// Turn | None; Turn: a turn burn, one heading held), degrees between them, the next step's text, thrust % (NaN: none), where it stops (text or null), that
    /// text is a warning, the next aim xyz or null, its label (FLIP | TURN | ...) or null, the time to it or null }.
    /// Directions are world unit vectors. A plugin that draws them sets <see cref="CuesTakenKey"/> to
    /// DateTime.UtcNow.Ticks each frame it does; while that is under a second old they are not drawn here.
    /// </summary>
    public const string CuesKey = "Protogen.RoutePlanner.Cues", CuesTakenKey = "Protogen.RoutePlanner.Cues.DrawnBy";
    private static bool cuesSet;

    private static bool CuesTaken()
    {
        try { return AppDomain.CurrentDomain.GetData(CuesTakenKey) is long t && DateTime.UtcNow.Ticks - t < TimeSpan.TicksPerSecond && DateTime.UtcNow.Ticks >= t; }
        catch { return false; }
    }

    private static void ClearCues() { if (cuesSet) { cuesSet = false; AppDomain.CurrentDomain.SetData(CuesKey, null); } }

    /// <summary>The game's crosshair is hidden for the nose marker (the setting, in a seat).</summary>
    public static bool CrosshairHidden => Plugin.Settings.HideCrosshair && Snap.InCockpit && Snap.HasShip && !(PlayGuard.Blocked && !PlayGuard.ViewOnly) && WorldGate.Active;

    /// <summary>The nose marker on its own, where the crosshair was hidden (no route flown by hand).</summary>
    private static void DrawNose(float sw, float sh, float px)
    {
        var cam = Sandbox.Game.World.MySector.MainCamera;
        if (cam == null) return;
        var proj = cam.ProjectionMatrix;
        BurnGuide.Project(ToCam(cam, Snap.ShipFwd), proj.M11, proj.M22, sw, sh, px * 2.5f, out float nx, out float ny, out bool on);
        if (on) BurnGuide.Nose(canvas, px, nx, ny);
    }

    private static readonly StopReadout stopCall = new StopReadout();

    /// <summary>A world direction in the camera's frame (x right, y up, looking down -z).</summary>
    private static V3 ToCam(VRage.Game.Utils.MyCamera cam, V3 d)
    {
        var v = VRageMath.Vector3D.TransformNormal(new VRageMath.Vector3D(d.X, d.Y, d.Z), cam.ViewMatrix);
        return new V3(v.X, v.Y, v.Z);
    }

    /// <summary>The flight cues: the MANUAL line (AUTOPILOT while the script flies its list) and the nose and aim markers.</summary>
    private static bool DrawCues(RoutePath path, float sw, float sh, float px, bool autopilot)
    {
        var hs = Plugin.Settings;
        int n = path.Next;
        bool last = n >= path.Waypoints.Count;
        string nextName = last ? path.TargetName : path.Waypoints[n].Name;
        var nextPos = last ? path.Target : path.Waypoints[n].User ? path.Waypoints[n].Pick : path.Waypoints[n].Pos;
        string afterName = last ? null : n + 1 < path.Waypoints.Count ? path.Waypoints[n + 1].Name : path.TargetName;
        var afterPos = last ? path.Target : n + 1 < path.Waypoints.Count ? path.Waypoints[n + 1].Pos : path.Target;
        string text = ManualGuide.Text(path.TargetName, n, path.Waypoints.Count + 1, nextName, nextPos, afterName, afterPos,
            Snap.ShipPos, Snap.ShipVel, path.Distance, path.Eta, Snap.FnbTargetName, out string sub, autopilot);
        BurnGuide.Style = hs.Cues;
        BurnGuide.Clock = Plugin.Now;
        var cue = StepNow(path, autopilot);
        bool resting = autopilot && PbRoute.Resting(Snap.ShipPos, Snap.ShipVel);
        Box line = default;
        if (hs.TopPanel)
            line = ManualGuide.Line(canvas, sw, sh * hs.HudY, px * 0.9f * hs.HudSize, text, sub, sw * hs.HudX, sh, n, path.Waypoints.Count + 1,
                autopilot ? "AUTOPILOT" : "MANUAL", cue.Phase == BurnGuide.Phase.Brake && !resting ? "BRAKE" : null);
        BurnGuide.LastTab = default;
        if (autopilot && (Snap.MaxAccel <= 0.01 || resting)) return false; // no thrust known, or holding at a stop: the line alone
        return DrawBurnGuide(path, cue, sw, sh, px * hs.HudSize, line, autopilot);
    }

    /// <summary>The Route Autopilot's own full stop (its brake command): the top panel alone, as it follows no route.</summary>
    private static void DrawStop(float sw, float sh, float px)
    {
        var hs = Plugin.Settings;
        if (!hs.TopPanel) return;
        BurnGuide.Style = hs.Cues;
        string text = ManualGuide.StopText(Snap.ShipVel.Length, Snap.MaxAccel, out string sub);
        ManualGuide.Line(canvas, sw, sh * hs.HudY, px * 0.9f * hs.HudSize, text, sub, sw * hs.HudX, sh, head: "AUTOPILOT", status: "BRAKE");
    }

    // ---- the route in flight, in figures (FlightInfo) ----

    private const string InfoArea = "Flight info";
    private static FlightInfo info;
    private static double infoAt = -10, bordersAt = -10;
    private static List<(V3 Pos, SystemData.Sector From, SystemData.Sector To)> borders;
    private static bool infoUp;

    /// <summary>The route being flown now: the autopilot block's list while it flies, else the planned route. Null with
    /// neither. Worked out four times a second at most.</summary>
    public static FlightInfo Info
    {
        get
        {
            double now = Plugin.Now;
            if (now - infoAt < 0.25 && now >= infoAt) return info;
            infoAt = now; info = null;
            if (!Snap.HasShip || PbRoute.Braking || PlayGuard.Blocked && !PlayGuard.ViewOnly) return null;
            bool byPb = PbRoute.Flying;
            var p = byPb ? PbRoute.CuePath(Snap.ShipPos, Snap.ShipVel, Snap.MaxAccel, Snap.MaxSpeed) : Path;
            if (p == null || p.Legs.Count == 0) return null;
            if (now - bordersAt > 1 || now < bordersAt) { bordersAt = now; borders = FlightInfo.Borders(p, Snap.ShipPos); }
            return info = FlightInfo.Make(p, Snap, StepNow(p, byPb).Phase, byPb, borders);
        }
    }

    /// <summary>The readout on the HUD, switched from the map or the settings.</summary>
    public static bool InfoOnHud
    {
        get => Plugin.Settings.FlightInfoHud;
        set { if (Plugin.Settings.FlightInfoHud == value) return; Plugin.Settings.FlightInfoHud = value; Plugin.SaveSettings(); }
    }

    private static Box InfoBox(float sw, float sh)
    {
        var s = Plugin.Settings;
        float px = PlanPx(sh) * 0.85f * s.InfoSize, w = px * FlightInfo.WidthPx, h = Info?.Height(px, false) ?? px * 18;
        return new Box(Math.Max(0, Math.Min(sw - w, s.InfoX * sw)), Math.Max(0, Math.Min(sh - h, s.InfoY * sh)), w, h);
    }

    private static void DrawInfo(float sw, float sh)
    {
        var f = Info;
        if (f == null) return;
        var b = InfoBox(sw, sh);
        f.Draw(canvas, null, b.X, b.Y, b.W, b.W / FlightInfo.WidthPx);
        infoUp = true;
    }

    /// <summary>One of our areas dragged or sized in a screen layout (this plugin's settings, or Virtual Displays' HUD tab).</summary>
    public static void MoveArea(string name, VRageMath.Vector4 rect)
    {
        if (name == "Route panel") { MovePlan(rect); return; }
        if (name != InfoArea) return;
        var full = MyGuiManager.GetFullscreenRectangle();
        if (full.Width <= 0 || full.Height <= 0) return;
        var s = Plugin.Settings;
        s.InfoSize = Math.Max(0.6f, Math.Min(1.8f, rect.Z * full.Width / (PlanPx(full.Height) * 0.85f * FlightInfo.WidthPx)));
        s.InfoX = Math.Max(0f, Math.Min(0.95f, rect.X));
        s.InfoY = Math.Max(0f, Math.Min(0.95f, rect.Y));
        Plugin.SaveSettings();
    }

    /// <summary>One of our areas back where it was made to go.</summary>
    public static void AreaHome(string name)
    {
        if (name == "Route panel") { PlanBesideList(); return; }
        var s = Plugin.Settings; var d = new MapSettings();
        s.InfoX = d.InfoX; s.InfoY = d.InfoY; s.InfoSize = d.InfoSize;
        Plugin.SaveSettings();
    }

    /// <summary>Nothing but the game view is up: no pause menu, terminal, settings window or other screen over it.</summary>
    private static bool GameViewClear()
    {
        try
        {
            var s = MyScreenManager.GetScreenWithFocus();
            return s == null || s is Sandbox.Game.Gui.MyGuiScreenGamePlay || s.GetFriendlyName() == SharedCursor.Name;
        }
        catch { return true; }
    }

    private static void DrawAll(double now, double dt)
    {
        var full = MyGuiManager.GetFullscreenRectangle();
        float sw = full.Width, sh = full.Height;
        float px = Math.Max(14f, sh / 52f);
        var path = Path;
        string k = Binds.Plan.Display;
        var input = MyInput.Static;
        float mx = float.NaN, my = float.NaN;
        if (cursorFree) Mouse(out mx, out my);
        bool click = cursorFree && clicksOurs;
        ui.Input(canvas, mx, my, click && input.IsLeftMousePressed(), click && input.IsNewLeftMousePressed(), click && input.IsNewLeftMouseReleased());
        var padMove = GamePad.Take();
        ui.PadActive = padCaptured;
        ui.Pad(padCaptured ? padMove : PanelUi.PadDir.None, padCaptured && GamePad.ADown);
        if (navOpen) panelsDrawn = now;

        // flying the planned route by hand, or the autopilot block flying its list: the cues (not under the list)
        bool clear = GameViewClear(); // not over the pause menu or another screen
        bool noseDrawn = false, cues = clear && Snap.HasShip && !navOpen && Plugin.Settings.FlightCues, byPb = PbRoute.Flying;
        if (cues && PbRoute.Braking) { DrawStop(sw, sh, px); cues = false; }
        var cuePath = !cues ? null : byPb ? PbRoute.CuePath(Snap.ShipPos, Snap.ShipVel, Snap.MaxAccel, Snap.MaxSpeed) : path;
        bool hadCues = cuesSet; cuesSet = false;
        if (cuePath != null) noseDrawn = DrawCues(cuePath, sw, sh, px, byPb);
        if (hadCues && !cuesSet) { cuesSet = true; ClearCues(); }
        if (!noseDrawn && clear && CrosshairHidden && !navOpen) DrawNose(sw, sh, px * Plugin.Settings.HudSize);

        infoUp = false;
        if (clear && !navOpen && Plugin.Settings.FlightInfoHud) DrawInfo(sw, sh);

        if (PlayGuard.Blocked) return; // AFK: no prompts or buttons
        var list = SideLayout.FnbList(sw, sh);
        if (path == null)
        {
            // no destination yet: the Route Plan panel is there all the same, saying what to do
            if (navOpen) { float epx = px * Plugin.Settings.PlanScale; PlanPlace(list, sw, sh, epx, out float ex, out float ey, out float ew); panelBox = Info is FlightInfo flown ? flown.Draw(canvas, null, ex, ey, ew, epx, note: FlownNote).Panel : PlanPanel.EmptyPlan(ui, ex, ey, ew, sh, epx, k); }
            return;
        }
        float y = navOpen ? list.Bottom + px * 0.8f : sh * 0.72f;

        // the prompt: after a pick or reaching a detour while the list is closed, or with the map hidden
        if (!routePanel && (now < promptUntil || navOpen))
        {
            string text = path.DetoursAhead > 0
                ? "Route to " + Names.Short(path.TargetName) + " goes via \"" + path.Waypoints[path.Next].Name + "\" first    route plan [" + k + "]"
                : "Route to " + path.TargetName + "   route plan [" + k + "]";
            float w = canvas.TextWidth(text, px) + px * 2, h = px * 1.8f;
            var promptBox = new Box((sw - w) / 2, y, w, h);
            float fade = navOpen ? 1 : (float)Math.Min(1, (promptUntil - now) / 1.5);
            var th = MapTheme.Current;
            var accent = path.DetoursAhead > 0 ? th.Detour : th.Accent;
            canvas.Rect(promptBox.X, promptBox.Y, w, h, th.ApPanel.WithAlpha(fade));
            canvas.Rect(promptBox.X, promptBox.Y, Math.Max(2f, px / 7f), h, th.Trim.WithAlpha(fade));
            canvas.Rect(promptBox.X, promptBox.Bottom - 2, w, 2, accent.WithAlpha(fade));
            canvas.Text(text, promptBox.X + px, promptBox.Y + px * 0.38f, px, th.ApText.WithAlpha(fade));
            if (ui.Released && promptBox.Contains(mx, my)) PlanKey();
        }
        if (!navOpen && (!routePanel || !clear)) return; // left up after the list closed: not over another screen
        if (!routePanel)
        {
            // the Route Plan comes up with the list every time; after CLOSE it stays away until the list opens again
            // or the destination changes
            if (panelDismissed) return;
            routePanel = true; adding = false;
        }

        // the route panel, on the other side of the list from the map
        float ppx = px * Plugin.Settings.PlanScale;
        PlanPlace(list, sw, sh, ppx, out float px0, out float py0, out float pw);
        var hit = PlanPanel.RoutePanel(ui, px0, py0, pw, sh, ppx, path, Limits, Snap.MaxSpeed, Snap.MaxAccel, Binds.Copy.Display, CueState, Tracker.LegLimits, Snap);
        panelBox = hit.Panel;
        RouteHit(hit);
    }

    /// <summary>
    /// Where the Route Plan panel goes (px: its text size, with its size setting in): left or right of F&amp;B's list (a
    /// setting), or where it was dragged in the settings' screen layout (PlanX / PlanY).
    /// </summary>
    private static void PlanPlace(Box list, float sw, float sh, float px, out float x, out float y, out float w)
    {
        var s = Plugin.Settings;
        float margin = sh * 0.022f;
        if (s.PlanX >= 0 && s.PlanY >= 0)
        {
            w = Math.Max(px * 18, Math.Min(sw * 0.6f, px * 32));
            x = Math.Max(0, Math.Min(sw - w, s.PlanX * sw));
            y = Math.Max(0, Math.Min(sh * 0.9f, s.PlanY * sh));
            return;
        }
        bool left = PlanLeft(list, sw);
        float room = left ? list.X - margin * 2 : sw - list.Right - margin * 2;
        w = Math.Max(px * 18, Math.Min(room, px * 32));
        x = left ? list.X - margin - w : list.Right + margin;
        y = list.Y;
    }

    /// <summary>
    /// Whether the Route Plan goes left of the N list: as set, or (Opposite the map) on the side away from the System
    /// Map's map window, as that plugin reports it in the shared HUD areas; left when it isn't loaded.
    /// </summary>
    private static bool PlanLeft(Box list, float sw)
    {
        int side = Plugin.Settings.PlanSide;
        if (side == 1) return true;
        if (side == 2) return false;
        try
        {
            foreach (var a in global::SDX2_RoutePlanner.HudAreas.Others())
                if (a.Item1 == "3D Star Map" && !a.Item6 && a.Item2.StartsWith("Map window", StringComparison.Ordinal) && a.Item3.Z > 0)
                    return (a.Item3.X + a.Item3.Z / 2) * sw >= list.X + list.W / 2;
        }
        catch { }
        return true;
    }

    /// <summary>The Route Plan's text size at size 1 on this display.</summary>
    private static float PlanPx(float sh) => Math.Max(14f, sh / 52f);

    /// <summary>
    /// Where the Route Plan is, or would be (display pixels): its last drawn box while it is up, else its place with
    /// a typical height (it grows with the route, and is kept on the screen).
    /// </summary>
    public static Box PlanArea(float sw, float sh)
    {
        if (routeUp && Plugin.Now - hudDrawnAt < 0.5) return lastRouteBox;
        float px = PlanPx(sh) * Plugin.Settings.PlanScale;
        PlanPlace(SideLayout.FnbList(sw, sh), sw, sh, px, out float x, out float y, out float w);
        float h = Math.Min(px * 44, sh - px * 2);
        y = Math.Max(px, Math.Min(y, sh - h - px));
        return new Box(x, y, w, h);
    }

    /// <summary>
    /// Puts the Route Plan at rect (fractions of the display: its top-left, and its width for the size), as dragged in a
    /// screen layout (this plugin's settings, or Virtual Displays' HUD tab). Saved at once.
    /// </summary>
    public static void MovePlan(VRageMath.Vector4 rect)
    {
        var full = MyGuiManager.GetFullscreenRectangle();
        float sw = full.Width, sh = full.Height;
        if (sw <= 0 || sh <= 0) return;
        var s = Plugin.Settings;
        s.PlanScale = Math.Max(0.6f, Math.Min(1.5f, rect.Z * sw / (PlanPx(sh) * 32)));
        s.PlanX = Math.Max(0f, Math.Min(0.95f, rect.X));
        s.PlanY = Math.Max(0f, Math.Min(0.95f, rect.Y));
        Plugin.SaveSettings();
    }

    /// <summary>The Route Plan back beside the N list (its size kept).</summary>
    public static void PlanBesideList() { Plugin.Settings.PlanX = Plugin.Settings.PlanY = -1; Plugin.SaveSettings(); }

    /// <summary>The Route Plan's Cues row: off, on, or on and showing the Route Autopilot's flight.</summary>
    private static PlanPanel.CueRow CueState => !Plugin.Settings.FlightCues ? PlanPanel.CueRow.Off
        : PbRoute.Flying ? PlanPanel.CueRow.AutopilotFlying : PlanPanel.CueRow.On;

    private static void ToggleCues() { Plugin.Settings.FlightCues = !Plugin.Settings.FlightCues; Plugin.SaveSettings(); }

    private static void RouteHit(PlanPanel.RouteHit hit)
    {
        if (hit.ToggleCues) ToggleCues();
        if (hit.Changed) nextRoute = 0;
        if (hit.ClearRoute) Notify(ClearRoute(), true);
        else if (hit.Cancel) { routePanel = adding = false; panelDismissed = true; Plugin.SaveSettings(); }
        else if (hit.CopyGps) { Plugin.SaveSettings(); Notify(CopyPlan(out bool ok), ok); }
        else if (hit.View) { Plugin.SaveSettings(); PlanScreen.Open(); }
    }

    /// <summary>The Route Plan over the map plugin's full map (FullMapPanel): the same panel and buttons as beside
    /// the N list; CLOSE is the caller's. note: what a COPY said, for the caller to show (the HUD's notices are under the map).</summary>
    internal static PlanPanel.RouteHit MapRoutePanel(PanelUi u, float x, float y, float w, float sh, float px, out string note)
    {
        note = null;
        var hit = PlanPanel.RoutePanel(u, x, y, w, sh, px, Path, Limits, Snap.MaxSpeed, Snap.MaxAccel, Binds.Copy.Display, CueState, Tracker.LegLimits, Snap);
        if (hit.ToggleCues) ToggleCues();
        if (hit.Changed) nextRoute = 0;
        if (hit.ClearRoute) note = ClearRoute();
        else if (hit.CopyGps) { Plugin.SaveSettings(); note = CopyPlan(out _); }
        else if (hit.View) { Plugin.SaveSettings(); PlanScreen.Open(); }
        else if (hit.Cancel) Plugin.SaveSettings();
        return hit;
    }

    /// <summary>ADD WAYPOINT is on in the route editor: a pick adds a waypoint.</summary>
    public static bool AddingWaypoint => routePanel && adding && Tracker.TargetName != null;


}
