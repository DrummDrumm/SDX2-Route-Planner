<p align="center"><img src="Docs/images/protogen-systems-logo.png" alt="Protogen Systems" width="720"></p>

# Protogen Systems Map Companion Route Planner

A standalone Pulsar client plugin: a **read-only** route planner for the Sigma Draconis Expanse 2 system. It plots
routes to the destinations in **Flip and Burn's N list** and to your **saved GPS points**, and can put the plan on
the clipboard as a plain GPS list, each point marked stop or through. It flies nothing and writes to no block.

It is the companion to [3D Star Map](https://github.com/DrummDrumm/3d-Star-Map-SDX2): the map is the 3D view, this
is the planning. Each works without the other; with both loaded, the route planned here is drawn on the map.

## Summary

- **What it is:** a client-side Pulsar plugin for SDX2. Beside Flip and Burn's N list it shows a Route Plan panel
  for the ship you fly: burn, coast and brake legs, the flip point, the ETA from Flip and Burn's own acceleration,
  water use, Nexus sector borders crossed, and detours round planets, moons, the territories hostile to you
  and (optionally) the asteroid fields and sectors you neither start nor end in.
- **Flight info:** the route being flown in figures (destination and ETA, next point, flip, sector border, speed,
  water), on the HUD and on the 3D Star Map's full map, there laid out like the Route Plan. With a controller, the
  map's cursor works these panels too: right stick to move it, A to press. The map's **FLIGHT INFO** and **SHOW ON HUD** buttons switch it.
- **Second screen (Windows only, off by default):** the Route Plan and the flight info can each have a window on another monitor,
  with mouse and touch, from the settings' **2nd Screen** tab. They need a second monitor: with only one, no window opens.
  Each has its own **Monitor** setting, so they can stand on different monitors; the one the game is on is never used.
  The windows never take focus from the game. A row of buttons across
  the top shows or hides each window; other Protogen plugins' second screens share the same monitor and row, and
  **Edit layout** moves and sizes them. The layout is kept in `Storage\Protogen\SecondScreenLayout.txt` in the game's AppData folder.
- **No map of its own:** the panel and the GPS list are the whole plugin. 3D Star Map, when loaded, draws the
  planned route (see "With 3D Star Map" below).
- **Read-only:** it reads your own ship, your GPS list, Flip and Burn's list and the points of interest you have
  discovered (and, while the Route Autopilot script flies a list on your ship, that block's Custom Data, to show the
  list on the map). It never writes to a programmable block, to any Custom Data, or to Flip and Burn's list or selection. The only things it does outside its own
  windows are opening and closing Flip and Burn's N list window and, when you ask, putting text on your clipboard.
- **No stations built in:** a station is known and routed to only when its GPS point, named `region.place.STN`,
  is in your own GPS list, or it is among the points of interest you have discovered in game.
- **Server rules:** everything runs on your PC and shows nothing the game does not already give you. It hides
  itself in admin mode and spectator, and is view-only while you are AFK.
- **Needs** the SDX2 Flip and Burn mod. In worlds without it the plugin stays off (only its settings window opens).

## Inside the server's rules

Built to sit inside SDX2's client-plugin rules and PluginHub's review points:

- **Read-only.** No write to any block, Custom Data, grid or mod state, and no simulated input. The copied list is
  plain text a pilot could write by hand.
- **Only what your own game shows you.** Your ship, your GPS list, Flip and Burn's N list, discovered points of
  interest and the hostile territories Flip and Burn marks on its own HUD. No other grid is read (not even your own or your faction's), nothing is read from Spectrum, and no chat
  is read or posted.
- **Asteroids:** not looked for at all. Flip and Burn's own warning is untouched.
- **Gravity:** only where your ship is.
- **Saved to disk:** your settings, and the size and gravity well of each planet your game has loaded, so routes
  go round them from then on. A ship's own settings file not used for 30 days (counted back from the ship you used
  last) is removed. Nothing else; the game's own log gets only short status and error lines.
- **Off in admin mode and spectator; view-only when AFK.**
- **No network calls, no bundled binaries, no changes to game or mod files.**

Not in this plugin: any writing to or running of a programmable block, LCD scripts, a drive-signature cap, routing round your
own and your faction's bases, a gravity check along the route, and any asteroid scan, warning or dodge.

## In game

1. Sit in a cockpit and press **Ctrl+M** (or **N**). Flip and Burn's list opens with the Route Plan beside it.
2. Pick a destination: an entry in the list, or a saved GPS point (**Send to route planner** on the terminal's GPS
   tab). A destination sent from the GPS tab is kept in the planner only; Flip and Burn's own pick and HUD marker
   stay as they are.
3. Add waypoints on the 3D Star Map (Shift+right-click; drag to move them), and in the Route Plan set the top speed and the thrust caps for the burn and the brake. They
   apply to the whole route, or, with the **Set for** row's `<` `>` arrows, to one leg (the stretch that ends at a
   point): for example 30 % thrust and 800 m/s on the last leg into a station. A leg with its own settings is marked
   "(own)"; **ROUTE'S** puts it back on the route's settings.
4. Copy the plan as a GPS list (below).

| Key (default) | What it does |
|---|---|
| Ctrl+M | N list with the Route Plan |
| Ctrl+Shift+M | Copy the route plan as a GPS list |
| Ctrl+Alt+/ | The plugin settings list |

M alone stays the game's symmetry key. Every key can be changed on the settings window's Keys tab, and the Help tab
there has the full instructions.

The Route Plan sits beside the N list, on the side away from the 3D Star Map's map window (left if that plugin isn't
loaded); **Route Plan side** on the Panel tab can fix it to the left or right instead. The Panel tab's screen layout shows
the whole screen. Drag the Route Plan there to put it anywhere, use the wheel over it
to size it, and right-click it to put it back beside the N list. The other plugins' HUD panels that allow it (the System
Map's map window and pinned map, for example) drag and size there too.

Also here: a route-figures app for the Virtual Displays plugin's cockpit screens, the shared HUD areas, themes for
the panels, per-ship settings, and `RouteApi` for other plugins (type `SDX2_RoutePlanner.RouteApi`).

## With 3D Star Map

The planner has no map. While a route is planned it publishes that route, about once a second, for the 3D Star Map
to draw: the line from your ship through each point to the stop, and the points themselves (waypoints, detours, flip
points, bend points, sector border crossings labelled like "Border DX6 > DX1", the stop). It is published inside the game process only, under the name `Protogen.SystemMap.Route`;
nothing is written to a file, a block or the network. The route is withdrawn when it is cleared, when the world is
left, and while the planner is paused (admin mode, spectator).

Other plugins reach the planner through `SDX2_RoutePlanner.RouteApi` (static, found by type name, game thread
only). A map uses it for picks made on the map:

| Member | What it does |
|---|---|
| `Version` (5), `Ready` | The API's version; whether there is a ship to plan for |
| `Plan(title, stops, names, out warning)` | Sets the route (last stop = destination, the others waypoints) and brings up the Route Plan; the N list stays closed |
| `PlanStops(title, stops, names, out warning)` | As `Plan`, for a run with something to do at every stop: the route rests short of each one, listed as `stop wait go`, so the autopilot hands back there and `go` flies on. A place may come again later in the list |
| `Set(title, stops, names, out warning)` | The same without bringing up the Route Plan. Called while the map plugin's full map is in front, the Route Plan comes up on that map |
| `Stops(out stops, out names)` | The route's waypoints and destination as they are now |
| `Clear()` | Clears the planner's route |
| `NextWaypointName()` | The name for the next unnamed waypoint ("Waypoint n") |
| `RemoveDetour(at, out warning)`, `RestoreDetours(out warning)` | Go straight past the world whose detour point is nearest; plan round them all again |
| `Bend(legPoint, to, out warning)`, `Straighten(bendPoint, out warning)` | Curve the leg whose flip or bend point is nearest through a point; make it straight again |
| `Estimate(stops, extraMassKg, out etaS, out waterL, out distanceM, out warning)` | Figures for a trip, changing nothing |
| `EstimateStops(...)` | As `Estimate`, coming to rest at every stop |
| `Ship(out massKg, out accel, out waterL, out waterCapL, out waterRate)` | The ship as the planner reads it |

`stops` is a `Vector3D[]`, `names` a `string[]`. None of these touches a block, Flip and Burn's own pick, or the
server.

## Copying the plan

Under its settings, the Route Plan's route info shows four big figures (distance, ETA, top speed and the **water
left** on arrival), the burn / coast / brake timeline, then one row per subject: where it goes and stops, the waypoints
and detours and what they avoid, how it flies, burn / coast / brake times, the flip, acceleration, **water** (litres,
now → on arrival, at the highest thrust the route uses), closing speed and drift, and the sector borders crossed.
Warnings (overshoot, low water, gravity, a hostile zone, a world in the way) are in the warning colour. On a short screen the last
rows are left out. Closing the N list leaves the Route Plan up (hold the cursor key to click it); CLOSE, Esc or the
plan key puts it away. **CANCEL ROUTE** drops the planned route (destination, waypoints, bends and leg
settings); Flip and Burn's own pick and anything already copied to the autopilot block stay as they are.

The Route Plan has **COPY GPS LIST** and **EDIT TEXT**. EDIT TEXT opens a window with the list, where you can
change it and copy it with **Copy for Autopilot** (the flight list, for the Route Autopilot script) or **Copy for
NAVOS** (Journey steps). Ctrl+Shift+M copies the plan too. Nothing is written anywhere but your clipboard.

With the 3D Star Map plugin loaded, a destination picked on its full-screen map (Shift+click) brings the Route Plan
up on the map itself; CLOSE puts it away until you pick another destination or open the map again. While it is
away, a ROUTE PLAN button in its place brings it back (with no route yet, it says how to pick a destination). On the
map, the panel and its button are drawn in the map's own theme, and follow it when you switch themes there.

The Route Plan's **Cues** row turns the manual flight cues on (MANUAL) or off: the HUD line naming the next point
and the destination, and the nose and burn markers. While the Route Autopilot flies the ship the same cues show
what it is doing: the line is headed AUTOPILOT, and the points, speeds and thrust are those of the flight list in its block
(also when that is not the route in the planner). Its flip is worked out from the script's default settings, so the
countdown can be some seconds off. They go back to your own route when you take the controls.
The line adds **BRAKE** while it is time to brake, and while the script runs its own brake command (a full stop).
**Top panel** on the settings' Route tab turns the line off and leaves the markers.

On a parabolic route (or a leg you bent) the cues fly it in stretches: straight to where the next turn starts,
arriving at the turn's speed, then **TURN**: point the nose at the turn's mark and hold it there at the thrust shown
while the burn counts down ("TURN 45 s, then on to ..."). The mark stays put for the whole turn, because a turn burn is
one heading. Before the turn, NEXT TURN shows where the mark will be.

**Copy route as** (settings, Route tab) picks what COPY GPS LIST and Ctrl+Shift+M put on the clipboard:

- **Flight list** (the default): the planner's own list, with stop and through, speeds and thrust. The Route Autopilot
  script below flies it, and it reads well by hand.
- **NAVOS Journey**: one line per point for the NAVOS script's Journey, `<speed> true GPS:name:x:y:z: [thrust]`.
  Paste the lines between a route's Start and End lines (`[Journey1 Start]` ... `[Journey1 End]`) in the NAVOS
  block's Custom Data, then run `journey load Journey1` and `journey start`. Every point is a stop, the speed is the
  route's top speed (or a point's cap), and the thrust figure is the route's burn share. NAVOS adds its own side
  offset to the last point.
- **GPS lines**: the points alone, one `GPS:name:x:y:z:` per line, for the GPS tab or any other script.

The list in the EDIT TEXT window can be edited. **Apply to route** makes the edited list the planner's route, and
the 3D Star Map then draws it:

- add, delete or move GPS lines (a new last line is a new destination, any other new line a waypoint);
- change `top`, `burn` and `brake`;
- delete a detour's line to go straight past that world;
- `stop` on a waypoint, `cap`, `wait`, `face` and a `clear` line are kept and written back in the list.

Each point's speed and reach, the stop short of the destination, and the planner's own points (detours and the
points of a curved leg) are written again from the plan, so editing those does nothing. Only the planner's route
changes; nothing is written to any block.

The list is plain text you could write by hand: comment lines with the route's figures, three settings, then one
GPS line per point in flight order. Each GPS line pastes into the game's GPS tab.

```
# Protogen Systems Map Companion Route Planner: route to Dock  Alpha
# 6,843 km   ETA 37 m 28 s   water 125.0 kL   accel 0.90 g
# Planned from -5986680.5, -460089.5, 6039109.5
# The stop is short of the point
# Sector border DX6 > DX1 at -5128070.39, 37904.36, 6142142.71
top 20000
burn 60
brake 80
GPS:1 through 391 within 2000 Rally point:-3486680.5:989910.5:6339109.5:
GPS:2 stop within 500 Dock  Alpha:10652.5:-808717.9:6439033.3:
```

| Term | Meaning |
|---|---|
| `top N` | Top speed for the whole route, m/s |
| `burn N` | Share of thrust for speeding up, % |
| `brake N` | Share of thrust for slowing down, % |
| `stop` | Come to rest at the point |
| `through N` | Pass the point at up to N m/s, already turning for the next point. No number: as fast as the turn allows |
| `within N` | How close to the point counts as reached, metres |
| `cap N` | On a point: no faster than N m/s on the way to it, from the point before. For slow zones |
| `burn N` / `brake N` | On a point: the share of thrust, %, for speeding up / slowing down on the leg to it, in place of the route's |
| `clear N` | A setting line: the most a turn may cut inside a through point, metres. Left out: the point's reach |
| `wait N` | On a stop: stay there N seconds once at rest (`2m` works too), then fly on |
| `wait go` | On a stop: the autopilot hands the ship back there, dampeners on, so you can dock. Run it with `go` to fly on to the next point |
| `face next` / `ahead` / `back` | On a stop: turn the nose toward the next point, the way it was travelling, or back the way it came, before flying on or handing back |

The planner does not come up with `cap`, `clear`, `wait` or `face` itself: add them in the EDIT TEXT window (it keeps
them) or by hand afterwards (the route autopilot script reads them).

A parabolic route flies straight between its points and makes one turn burn at each: the drives hold one heading
(the change of direction) at full thrust for a set time, which swings the velocity from the leg before onto the leg
after at the same speed. The path through the turn is a parabola whose tip is the point. Each turn is one `through`
point in the list, placed at the corner the straight lines meet at (just outside the point), with `within` set to
how far the parabola cuts inside that corner, so the autopilot plans the same turn at the same speed. The list also explains its own terms in three comment lines, left out above.

(The places in the example are made up.)

The route is planned from where your ship was when you copied, so copy again after moving far. The planner does not
look for asteroids; Flip and Burn's own warning is the one to watch.

## The route autopilot script (optional)

`PB Autopilot/Protogen Systems - Route Autopilot.cs` is a programmable-block script that flies a flight list in the
form above. With its instructions it is longer than the 100,000 characters a block's editor takes, so paste
`Protogen Systems - Route Autopilot (paste this).cs` into the block: the same code without the comments
(`python make-paste.py` in that folder makes it again after a change). The same short form is on the [Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3857092110): subscribe, then pick it in the block's Edit → Browse Scripts. The plugin never writes to it or runs it. While the script flies a list on the ship you control, the plugin reads that block's Custom Data (the list and the script's Status section) and shows the list being flown on the 3D Star Map. You put the list
in the block's Custom Data yourself, typed or pasted, and run the block with the argument `go`. The script reads
its own Custom Data by itself whenever it changes.

- `stop` points are flown to and rested at; `through` points are passed without stopping, slowed only as far as the
  turn needs or to the speed you gave; points close together along an arc are flown as one curve.
- At a `stop wait go` point it hands the ship back (state `holding`). Dock, trade, undock, then `go` flies on to the next
  point, stop by stop to the end. If you fly the last bit and dock there yourself, `go` counts that stop as made. It only
  flies the ship, so undock before `go`.
- Any movement or turn input in a seat lets go of the thrusters and gyros at once. Under 2 seconds it is a nudge: when
  you let go, the autopilot takes the ship back and flies on. Held 2 seconds, or with the dampeners switched on, it
  turns to manual and stays off, the route held (`TakeoverAfter` in its Config section changes the 2 seconds).
- `go` flies on from where the ship is on the list. While you fly by hand the script counts the points you reach and
  leave, and on `go` it also looks which leg the ship is on (for a point passed wide, or while the block was off). The
  planner moves its own route to the same point. `go 1` starts over, `go 3` starts at the third point. After it
  arrives, or with a new list, `go` starts at the first point. `manual` hands the ship back. The script's header lists the rest.
- `throttle` (a hotbar slot) is for flying the route yourself: you point the ship with the flight cues, and the script
  sets the fusion drives' thrust override to the recommended burn. Pointed at the next point it burns at the list's
  burn %, then drops to 0 at top speed or when it's time to flip. Pointed against your travel it brakes at the % that
  stops you on the point. Pointed anywhere else it holds 0. A movement key, the dampeners, `manual` or `throttle` again
  turns it off. `DriveGroup=<group name>` in the Config section limits the script to the drives in that block group.
- The sections of its Custom Data are tagged with the block's own name: a block named `Nav` uses `[Nav Flight List]`,
  `[Nav Config]` and `[Nav Log]`. Rename the block and the script renames its tags to match. A list at the very
  top, above any tag, is read too.
- Anyone who can open the block can read the list in it. `wipe` (a hotbar slot) takes the list, its notes and the turn
  log out of Custom Data and forgets the route and the place where the list was loaded, which the script otherwise keeps
  in its storage. Settings and other scripts' sections stay. During a route it hands the ship back as it is, so at speed
  you have to brake yourself. Three settings do it for you. The script puts them in the Config section of its Custom
  Data, off (0), each under a note: change the number there and press OK. The block's readout then says which are on.
  They stay when the list is wiped, but pasting over everything in Custom Data puts them back to 0.
  - `WipeOnArrival=1`: when the autopilot (or `throttle`) reaches the list's last point. Not at stops on the way, nor
    when you fly the last leg by hand.
  - `WipeOnDamage=25`: when 25 % of the blocks with a terminal page on the block's own grid (and at least 3) are
    destroyed, broken or torn off, against how the ship was when the list was loaded. Armor isn't counted, and grinding
    blocks down counts as damage. Any figure from 5 to 95; 1 means 25.
  - `WipeOnDrivesLost=1`: when every fusion drive the block's own grid had when the list was loaded is destroyed, broken
    or torn off. Drives that are switched off, out of water or without power don't count, nor does losing only some.

  None of this works once the programmable block itself is broken, off or without power, and it can't reach your GPS
  list, other blocks or other scripts.
- The turn log is off by default. `TurnLog=1` in the Config section turns it on for a test flight. While it's on, the
  script rewrites Custom Data every 3 s, and each write sends all of it (about 20 KB with a full log) to every player
  near the ship. With it off, the script takes any log left in Custom Data out.
- On its first run the script sets its Custom Data out with the Flight List tag at the top and a note under it
  saying where to paste. Paste the list there (COPY GPS LIST with "Copy route as: Flight list", or Copy for
  Autopilot in the EDIT TEXT window). A NAVOS Journey list pasted there is not flown; the script says so.
- The script knows nothing about worlds, asteroids, hostile zones or other ships. The points are the route.
- SDX2: script access needs a support ticket, and all your PBs together must stay under 0.5 ms per cycle.

`PB Autopilot/Check` compiles the paste form the way the game does and flies it in a simulation (`dotnet run -c Release`
there), including the two example lists the planner's tests write to `previews/`.

## Build, test, deploy

- `Core` is plain C# with no game references: the route maths, the Route Plan panel and the plan text. `ClientPlugin` is the
  Pulsar plugin (net48 for Pulsar Legacy, net10.0 for Pulsar Interim) and compiles `Core` in.
- Build: `dotnet build ClientPlugin/SDX2_RoutePlanner.csproj -c Release`. The game folder is found from Steam, or
  set `Bin64` in a `Directory.Build.props.user` (see `Directory.Build.props`).
- Tests: `dotnet run -c Release --project Tests`. They check `Core` and write pictures of the Route Plan and an example
  GPS list to `previews/`. The stations they use are made-up points.
- Local deploy: `.\Deploy-LocalDev.ps1` (or `-Edition Legacy`) builds and copies the plugin to Pulsar's
  `Local\SDX2_RoutePlanner` folder. Close the game first, then select Protogen Systems Map Companion Route Planner in Pulsar.

## Installing, bugs and questions

- **Plugin:** in Pulsar's plugin list (PluginHub), "Protogen Systems Map Companion Route Planner". Enable it and
  restart the game. It runs beside 3D Star Map, which draws the route.
- **Route Autopilot script:** on the Steam Workshop as [Protogen Systems - Route Autopilot](https://steamcommunity.com/sharedfiles/filedetails/?id=3857092110), or paste
  `PB Autopilot/Protogen Systems - Route Autopilot (paste this).cs` into a programmable block yourself. On SDX2,
  scripts need script access from the server's support first.
- **Bugs, questions and feature requests:** join the [Protogen Systems Discord](https://discord.gg/7385kKGj8T), or open an
  [issue on GitHub](https://github.com/DrummDrumm/SDX2-Route-Planner/issues). For a bug, say what you did and what you saw, and add the game's log
  if you can (`%AppData%\SpaceEngineers\SpaceEngineers_*.log`, the lines starting with `SDX2_RoutePlanner:`).

## Disclaimer

Protogen Systems is an unofficial fan project. I made these plugins for my own personal use on the Sigma Draconis
Expanse 2 server; they are free, and anyone is welcome to use and enjoy them. The name is a nod to *The Expanse*.
This project is not affiliated with, endorsed by or sponsored by the creators or rights holders of *The Expanse*,
Keen Software House (Space Engineers), or the Sigma Draconis server. All trademarks belong to their respective owners.
