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
            "4. Choose COPY GPS LIST: the plan goes to the clipboard as a list of GPS points. VIEW TEXT shows it first.\n" +
            "This is a read-only planner: it flies nothing and writes to no block. It only runs in worlds with SDX2's Flip and Burn mod. Elsewhere only this window opens."),

        ("THE MAP",
            "The planner has no map of its own. With the SDX2 System Map plugin loaded as well, the planned route is drawn on that map: the line from your ship, your waypoints, the detours, the flip point and the stop.\n" +
            "- The planner hands the map the route about once a second while one is planned. Nothing else passes between the two.\n" +
            "- Without the System Map everything still works: the route is in the Route Plan and in the GPS list."),

        ("PICKING A DESTINATION",
            "- An entry in Flip and Burn's N list. With Keep the N list open on a pick (settings) the list is opened again after the pick.\n" +
            "- A saved GPS point: select it on the terminal's GPS tab and click Send to route planner. " +
            "Such a destination is kept in the planner only: Flip and Burn's own pick and its HUD marker stay as they are.\n" +
            "- Stations: none are built in. A station is known and routed to only when its GPS point, named region.place.STN, is in your own GPS list.\n" +
            "- Waypoints: + ADD WAYPOINT in the Route Plan, then pick the point; the route goes through them in order."),

        ("THE ROUTE PLAN",
            "- Top speed, and thrust caps for the burn and for the brake. A lower brake cap starts the flip earlier.\n" +
            "- Detours round worlds, and Keep out of asteroid fields (Route tab), bend the route round what's in the way.\n" +
            "- Offset: how far short of the destination the route stops.\n" +
            "- COPY GPS LIST and VIEW TEXT: see Copying the plan. " +
            "CLOSE puts the panel away until the list is opened again or the destination changes.\n" +
            "- Esc closes the list and the Route Plan without opening the pause menu."),

        ("COPYING THE PLAN",
            "The planner can put the route on the clipboard as a flight list: plain text you could write by hand. It writes to no block; what you do with the list is up to you.\n" +
            "- COPY GPS LIST (Ctrl+Shift+M): comment lines with the figures, three settings (top = top speed in m/s; burn and brake = share of thrust in %), then one GPS line per point in flight order. Each GPS line pastes into the GPS tab.\n" +
            "- Each point's name starts with how to take it. stop: come to rest there. through 1850: pass it at up to 1850 m/s, already turning for the next point (no number: as fast as the turn allows). within 2000: how close, in metres, counts as reached.\n" +
            "- A curved leg is listed as a few through points (Arc to ...) that keep its shape.\n" +
            "- Terms you can add by hand: cap 800 on a point (no faster than 800 m/s on the way to it); a clear 500 line (the most a turn may cut inside a through point, in metres); on a stop, wait 60 (stay 60 seconds) and face next, face ahead or face back (where the nose points before it flies on).\n" +
            "- VIEW TEXT shows the list in a window, where you can edit it. Apply to route makes the edited list the route (and a map plugin draws it): add, delete or move GPS lines, change top, burn and brake, delete a detour's line to go straight past. " +
            "stop on a waypoint, cap, wait, face and clear are kept and written back. Each point's speed and reach, and the planner's own points (detours, arcs), are written again from the plan.\n" +
            "- The text is the route from where your ship was when you copied. Move far and copy again. The planner does not look for asteroids: Flip and Burn's own warning is the one to watch."),

        ("WATER",
            "- The Route Plan shows the water the route burns against what your tanks hold, and warns when it runs them low or dry.\n" +
            "- The GPS list text carries the route's water figure on its second line."),

        ("CONTROLLER",
            "- LB + Select opens the list and the Route Plan (again closes them).\n" +
            "- D-pad and A work the Route Plan's buttons. B is back, and closes what is up."),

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
            "- Everything runs on your PC. The planner reads your own ship, your GPS list and Flip and Burn's list. It reads no other grid, no chat and nothing from Spectrum.\n" +
            "- Saved on your PC: its settings, and the size and gravity well of each planet your game has loaded (so routes go round them from then on).\n" +
            "- It writes to nothing in the world: no block, no Custom Data, not Flip and Burn's list or selection. It only opens and closes Flip and Burn's N list window, " +
            "and the plan leaves it through your clipboard.\n" +
            "- It hides everything in admin mode and spectator. When you're AFK it is read-only: the route stays current, but no keys, mouse, prompts or copies."),

        ("IF SOMETHING'S WRONG",
            "- No panel, no keys: the world has no Flip and Burn mod, you're in admin mode or spectator, or Only in cockpit is on and you're on foot.\n" +
            "- The route isn't on the System Map: that plugin isn't loaded, or its version doesn't draw planner routes yet.\n" +
            "- A station is missing: add its GPS point, named region.place.STN, to your GPS list.\n" +
            "- A key does something else too: it is also one of the game's controls (it shows (!) on the Keys tab); rebind it.\n" +
            "- The settings file is Storage\\SDX2_RoutePlanner.ini in the game's AppData folder; ships' own settings are in Storage\\SDX2_RoutePlanner_Ships."),
    };
}
