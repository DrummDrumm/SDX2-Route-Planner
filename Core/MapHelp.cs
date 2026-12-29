namespace SDX2_RoutePlanner;

/// <summary>The settings window's Help tab: short instructions and explanations, as (heading, text) pairs. Keys named
/// here are the defaults; the Keys tab shows and changes them.</summary>
public static class MapHelp
{
    public static readonly (string Heading, string Text)[] Topics =
    {
        ("GETTING STARTED",
            "1. Sit in a cockpit and press Ctrl+M (or N). Flip and Burn's list opens with the Route Plan beside it.\n" +
            "2. Pick a destination: an entry in the list, or one of your saved GPS points (Send to route planner on the terminal's GPS tab).\n" +
            "3. The Route Plan shows the route's figures: distance, ETA, top speed, water use, detours and sector borders.\n" +
            "4. Choose COPY GPS LIST: the plan goes to the clipboard as a list of GPS points. EDIT TEXT shows it first.\n" +
            "5. To have it flown, paste the list into a programmable block running the Route Autopilot script and run go. The script is on the Steam Workshop: Autopilot script button below, or steamcommunity.com/sharedfiles/filedetails/?id=3857092110 (on SDX2, ask for script access first).\n" +
            "This is a read-only planner: it flies nothing and writes to no block. It only runs in worlds with SDX2's Flip and Burn mod. Elsewhere only this window opens."),

        ("THE MAP",
            "The planner has no map of its own. With the 3D Star Map plugin loaded as well, the planned route is drawn on that map: the line from your ship, your waypoints, the detours, the flip point and the stop.\n" +
            "- The planner hands the map the route about once a second while one is planned. Nothing else passes between the two.\n" +
            "- Without the 3D Star Map everything still works: the route is in the Route Plan and in the GPS list."),

        ("PICKING A DESTINATION",
            "- An entry in Flip and Burn's N list. With Keep the N list open on a pick (settings) the list is opened again after the pick.\n" +
            "- A saved GPS point: select it on the terminal's GPS tab and click Send to route planner. " +
            "Such a destination is kept in the planner only: Flip and Burn's own pick and its HUD marker stay as they are.\n" +
            "- Stations: none are built in. A station is known and routed to only when its GPS point, named region.place.STN, is in your own GPS list, or it is among the points of interest you have discovered.\n" +
            "- Waypoints: add, drag and remove them on the 3D Star Map (Shift+right-click); the route goes through them in order."),

        ("THE ROUTE PLAN",
            "- Top speed, and thrust caps for the burn and for the brake. A lower brake cap starts the flip earlier.\n" +
            "- Set for: < > picks what those three set, the whole route or one leg (the stretch ending at a point), e.g. a lower thrust on the last leg. A leg with its own settings shows (own); ROUTE'S puts it back on the route's. They go in the GPS list as cap, burn and brake on that point's line.\n" +
            "- Cues: MANUAL shows the flight cues while you fly the route yourself (the line naming the next point, and the nose and burn markers); OFF hides them. While the Route Autopilot flies the ship they show what it is doing, for the list in its block, and the button says AUTOPILOT. Run go after flying by hand and the script flies on from where the ship is on its list; the plan here moves to the same point. The panel at the top adds BRAKE while it is time to brake, and during the script's own brake command; Top panel in the settings (Route tab) turns that panel off and leaves the markers.\n" +
            "- Flight info: the route being flown in figures (destination and ETA, next point, flip, sector border, speed, water). On the 3D Star Map's full map, FLIGHT INFO shows it there and SHOW ON HUD puts it on your screen; the HUD one is also in the settings, and is dragged into place in the screen layout.\n" +
            "- On a parabolic route the cues say TURN at each point: hold the nose on the turn's mark (it doesn't move) at the thrust shown until the countdown ends, then fly on straight.\n" +
            "- Detours round worlds, Keep out of asteroid fields and Avoid extra sector changes (Route tab) bend the route round what's in the way: worlds, the Belt, the Trojans and Greeks, and sectors (each another server) you neither start nor end in.\n" +
            "- Avoid hostile zones (Route tab) goes round the territories Flip and Burn lists as hostile to you, where it can hold your ship to normal speed. Starting inside one, the route leaves it the short way. A HOSTILE row says when the route has to go into one (your destination is in it, or you are): the time spent slowed there isn't in the ETA. Only the zones the server you are on has sent are known; the route is planned again when that changes.\n" +
            "- Route info: the big figures (distance, ETA, top speed, water left on arrival), the burn / coast / brake timeline, then where it goes and stops, how it flies, the burn, flip, water, closing speed and the sector borders it crosses.\n" +
            "- Offset: how far short of the destination the route stops.\n" +
            "- COPY GPS LIST and EDIT TEXT: see Copying the plan. " +
            "CANCEL ROUTE drops the planned route (destination, waypoints, bends and leg settings); Flip and Burn's own pick and the autopilot block are left as they are. CLOSE puts the panel away until the list is opened again or the destination changes. Closing the N list leaves it up (hold the cursor key to click it); Esc or the plan key puts it away. On the 3D Star Map's full map, the ROUTE PLAN button brings it back.\n" +
            "- Esc closes the list and the Route Plan without opening the pause menu."),

        ("COPYING THE PLAN",
            "The planner can put the route on the clipboard as a flight list: plain text you could write by hand. It writes to no block; what you do with the list is up to you.\n" +
            "- COPY GPS LIST (Ctrl+Shift+M): comment lines with the figures, three settings (top = top speed in m/s; burn and brake = share of thrust in %), then one GPS line per point in flight order. Each GPS line pastes into the GPS tab.\n" +
            "- Each point's name starts with how to take it. stop: come to rest there. through 1850: pass it at up to 1850 m/s, already turning for the next point (no number: as fast as the turn allows). within 2000: how close, in metres, counts as reached.\n" +
            "- Parabolic routes fly straight between the points and make one turn burn at each: the drives hold one heading for a set time, which swings the ship's path round in a curve through the point. Each turn is one through point, listed at the corner the straight lines meet at, with within set to how far the curve cuts inside it.\n" +
            "- Terms you can add by hand: cap 800 on a point (no faster than 800 m/s on the way to it); burn 40 and brake 60 on a point (that leg's share of thrust, %); a clear 500 line (the most a turn may cut inside a through point, in metres); on a stop, wait 60 (stay 60 seconds) or wait go (the autopilot hands back there; run go to fly on to the next point), and face next, face ahead or face back (where the nose points before it flies on).\n" +
            "- EDIT TEXT shows the list in a window, where you can edit it and copy it for the Route Autopilot script or as NAVOS Journey steps. Apply to route makes the edited list the route (and a map plugin draws it): add, delete or move GPS lines, change top, burn and brake, delete a detour's line to go straight past. " +
            "stop on a waypoint, cap, wait, face and clear are kept and written back. Each point's speed and reach, and the planner's own points (detours, turns), are written again from the plan.\n" +
            "- The text is the route from where your ship was when you copied. Move far and copy again. The planner does not look for asteroids: Flip and Burn's own warning is the one to watch."),

        ("WATER",
            "- The Route Plan's figures show the water like the 3D Star Map does: \"Water  now 64 % → 47 % @ Ceres, max 60 % thrust\", in the warning colour when the route leaves under 10 % (or runs the tanks dry).\n" +
            "- The GPS list text carries the route's water figure on its second line."),

        ("CONTROLLER",
            "- LB + View opens the list and the Route Plan (again closes them). The controller buttons for it, Copy route plan and the settings list are set on the Keys tab (Copy and settings unbound at first).\n" +
            "- D-pad and A work the Route Plan's buttons. B is back, and closes what is up."),

        ("ON A SECOND SCREEN",
            "- 2nd Screen tab: the Route Plan and the flight info can each have a window on another monitor, by mouse or touch. They never take focus from the game. EDIT TEXT opens in the game.\n" +
            "- With another Protogen plugin's second screen on too, they share the monitor: a row of buttons across the top shows or hides each window, and Edit layout moves and sizes them.\n" +
            "- CLOSE, or closing a window, hides it; its button in the row brings it back. They need a second monitor: with one, no window opens, and they come back by themselves once there is a second.\n" +
            "- Each window has its own Monitor setting, so they can stand on different monitors, each with its own row of buttons. Auto puts a window with the others. The monitor the game is on is never used."),

        ("THE LOOK",
            "- Six themes for the panels: Classic, Tachi, UNN, Belter, Protogen, OPA. The Look tab changes the theme and its colours."),

        ("SETTINGS PER SHIP",
            "Settings for (bottom left of this window) picks whose settings you are changing:\n" +
            "- Each ship: every ship you sit in keeps its own settings, keys and colours, saved under its name. A ship seen for the first time starts from the set for all ships.\n" +
            "- All ships: one set everywhere. Each ship's own are kept on disk and come back when you switch again.\n" +
            "Ships are told apart by name, so two ships with the same name share their settings."),

        ("KEYS (DEFAULTS)",
            "Ctrl+M: the N list with the Route Plan.   Ctrl+Shift+M: copy the route plan.\n" +
            "Ctrl+Alt (hold): mouse cursor.   Ctrl+Alt+/: the plugin settings list.\n" +
            "Change them on the Keys tab: click a key and press the new keys (Esc cancels, Backspace unbinds). A key shared with one of the game's controls shows (!)."),

        ("SERVERS, RULES AND PAUSES",
            "- Everything runs on your PC. The planner reads your own ship, your GPS list, Flip and Burn's list and the points of interest you have discovered. It reads no other grid, no chat and nothing from Spectrum.\n" +
            "- Saved on your PC: its settings, and the size and gravity well of each planet your game has loaded (so routes go round them from then on).\n" +
            "- It writes to nothing in the world: no block, no Custom Data, not Flip and Burn's list or selection. It only opens and closes Flip and Burn's N list window, " +
            "and the plan leaves it through your clipboard.\n" +
            "- It hides everything in admin mode and spectator. When you're AFK it is read-only: the route and the autopilot's cues stay current, but no keys, mouse, prompts or copies."),

        ("IF SOMETHING'S WRONG",
            "- No panel, no keys: the world has no Flip and Burn mod, you're in admin mode or spectator, or Only in cockpit is on and you're on foot.\n" +
            "- The route isn't on the 3D Star Map: that plugin isn't loaded, or its version doesn't draw planner routes yet.\n" +
            "- A station is missing: discover it in game, or add its GPS point, named region.place.STN, to your GPS list.\n" +
            "- A key does something else too: it is also one of the game's controls (it shows (!) on the Keys tab); rebind it.\n" +
            "- The settings file is Storage\\SDX2_RoutePlanner.ini in the game's AppData folder; ships' own settings are in Storage\\SDX2_RoutePlanner_Ships. One not used for 30 days is removed (counted back from the ship you used last); that ship then starts from the set for all ships."),

        ("BUGS, QUESTIONS AND REQUESTS",
            "- Join the Protogen Systems Discord with the Discord button below, or at discord.gg/7385kKGj8T.\n" +
            "- For a bug, say what you were doing and what happened. A screenshot or your game log helps; check the log for personal details before you post it."),
    };
}
