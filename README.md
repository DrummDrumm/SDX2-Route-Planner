<p align="center"><img src="Docs/images/protogen-systems-logo.png" alt="Protogen Systems" width="720"></p>

# Protogen Systems Map Companion Route Planner

A standalone Pulsar client plugin: a **read-only** route planner for the Sigma Draconis Expanse 2 system. It plots
routes to the destinations in **Flip and Burn's N list** and to your **saved GPS points**, and can put the plan on
the clipboard as a plain GPS list, each point marked stop or through. It flies nothing and writes to no block.

It is the companion to [SDX2 System Map](https://github.com/DrummDrumm/SDX2_SystemMap): the map is the 3D view, this
is the planning. Each works without the other; with both loaded, the route planned here is drawn on the map.

## Summary

- **What it is:** a client-side Pulsar plugin for SDX2. Beside Flip and Burn's N list it shows a Route Plan panel
  for the ship you fly: burn, coast and brake legs, the flip point, the ETA from Flip and Burn's own acceleration,
  water use, Nexus sector borders crossed, and detours round planets, moons and (optionally) the asteroid fields.
- **No map of its own:** the panel and the GPS list are the whole plugin. SDX2 System Map, when loaded, draws the
  planned route (see "With SDX2 System Map" below).
- **Read-only:** it reads your own ship, your GPS list and Flip and Burn's list. It never writes to a programmable
  block, to any Custom Data, or to Flip and Burn's list or selection. The only things it does outside its own
  windows are opening and closing Flip and Burn's N list window and, when you ask, putting text on your clipboard.
- **No stations built in:** a station is known and routed to only when its GPS point, named `region.place.STN`,
  is in your own GPS list.
- **Server rules:** everything runs on your PC and shows nothing the game does not already give you. It hides
  itself in admin mode and spectator, and is view-only while you are AFK.
- **Needs** the SDX2 Flip and Burn mod. In worlds without it the plugin stays off (only its settings window opens).

## Inside the server's rules

Built to sit inside SDX2's client-plugin rules and PluginHub's review points:

- **Read-only.** No write to any block, Custom Data, grid or mod state, and no simulated input. The copied list is
  plain text a pilot could write by hand.
- **Only what your own game shows you.** Your ship, your GPS list, Flip and Burn's N list and discovered points of
  interest. No other grid is read (not even your own or your faction's), nothing is read from Spectrum, and no chat
  is read or posted.
- **Asteroids:** not looked for at all. Flip and Burn's own warning is untouched.
- **Gravity:** only where your ship is.
- **Saved to disk:** your settings, and the size and gravity well of each planet your game has loaded, so routes
  go round them from then on. Nothing else, and nothing is logged.
- **Off in admin mode and spectator; view-only when AFK.**
- **No network calls, no bundled binaries, no changes to game or mod files.**

Not in this plugin: any writing to or running of a programmable block, a burn guide, LCD scripts, a drive-signature cap, routing round your
own and your faction's bases, a gravity check along the route, and any asteroid scan, warning or dodge.

## In game

1. Sit in a cockpit and press **Ctrl+M** (or **N**). Flip and Burn's list opens with the Route Plan beside it.
2. Pick a destination: an entry in the list, or a saved GPS point (**Send to route planner** on the terminal's GPS
   tab). A destination sent from the GPS tab is kept in the planner only; Flip and Burn's own pick and HUD marker
   stay as they are.
3. Add waypoints in the Route Plan, and set the top speed and the thrust caps for the burn and the brake.
4. Copy the plan as a GPS list (below).

| Key (default) | What it does |
|---|---|
| Ctrl+M | N list with the Route Plan |
| Ctrl+Shift+M | Copy the route plan as a GPS list |
| Ctrl+Alt+/ | The plugin settings list |

M alone stays the game's symmetry key. Every key can be changed on the settings window's Keys tab, and the Help tab
there has the full instructions.

Also here: a route-figures app for the Virtual Displays plugin's cockpit screens, the shared HUD areas, themes for
the panels, per-ship settings, and `RouteApi` for other plugins (type `SDX2_RoutePlanner.RouteApi`).

## With SDX2 System Map

The planner has no map. While a route is planned it publishes that route, about once a second, for the System Map
to draw: the line from your ship through each point to the stop, and the points themselves (waypoints, detours, flip
points, bend points, the stop). It is published inside the game process only, under the name `Protogen.SystemMap.Route`;
nothing is written to a file, a block or the network. The route is withdrawn when it is cleared, when the world is
left, and while the planner is paused (admin mode, spectator).

Other plugins reach the planner through `SDX2_RoutePlanner.RouteApi` (static, found by type name, game thread
only). A map uses it for picks made on the map:

| Member | What it does |
|---|---|
| `Version` (3), `Ready` | The API's version; whether there is a ship to plan for |
| `Plan(title, stops, names, out warning)` | Sets the route (last stop = destination, the others waypoints) and opens the N list with the Route Plan |
| `Set(title, stops, names, out warning)` | The same without opening anything |
| `Stops(out stops, out names)` | The route's waypoints and destination as they are now |
| `Clear()` | Clears the planner's route |
| `NextWaypointName()` | The name for the next unnamed waypoint ("Waypoint n") |
| `RemoveDetour(at, out warning)`, `RestoreDetours(out warning)` | Go straight past the world whose detour point is nearest; plan round them all again |
| `Bend(legPoint, to, out warning)`, `Straighten(bendPoint, out warning)` | Curve the leg whose flip or bend point is nearest through a point; make it straight again |
| `Estimate(stops, extraMassKg, out etaS, out waterL, out distanceM, out warning)` | Figures for a trip, changing nothing |
| `Ship(out massKg, out accel, out waterL, out waterCapL, out waterRate)` | The ship as the planner reads it |

`stops` is a `Vector3D[]`, `names` a `string[]`. None of these touches a block, Flip and Burn's own pick, or the
server.

## Copying the plan

The Route Plan has **COPY GPS LIST** and **VIEW TEXT** (a window showing the list, with its own copy button).
Ctrl+Shift+M copies it too. Nothing is written anywhere but your clipboard.

**Copy route as** (settings, Route tab) picks what goes on the clipboard:

- **Flight list** (the default): the planner's own list, with stop and through, speeds and thrust. The Route Autopilot
  script below flies it, and it reads well by hand.
- **NAVOS Journey**: one line per point for the NAVOS script's Journey, `<speed> true GPS:name:x:y:z: [thrust]`.
  Paste the lines between a route's Start and End lines (`[Journey1 Start]` ... `[Journey1 End]`) in the NAVOS
  block's Custom Data, then run `journey load Journey1` and `journey start`. Every point is a stop, the speed is the
  route's top speed (or a point's cap), and the thrust figure is the route's burn share. NAVOS adds its own side
  offset to the last point.
- **GPS lines**: the points alone, one `GPS:name:x:y:z:` per line, for the GPS tab or any other script.

The list in the VIEW TEXT window can be edited. **Apply to route** makes the edited list the planner's route, and
the System Map then draws it:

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
| `clear N` | A setting line: the most a turn may cut inside a through point, metres. Left out: the point's reach |
| `wait N` | On a stop: stay there N seconds once at rest (`2m` works too), then fly on |
| `face next` / `ahead` / `back` | On a stop: turn the nose toward the next point, the way it was travelling, or back the way it came, before flying on or handing back |

The planner does not come up with `cap`, `clear`, `wait` or `face` itself: add them in the VIEW TEXT window (it keeps
them) or by hand afterwards (the route autopilot script reads them).

A curved leg is listed as a few `through` points (named "Arc to ...") that keep its shape to within a tenth of the
clearance kept above worlds. The list also explains its own terms in three comment lines, left out above.

(The places in the example are made up.)

The route is planned from where your ship was when you copied, so copy again after moving far. The planner does not
look for asteroids; Flip and Burn's own warning is the one to watch.

## The route autopilot script (optional)

`PB Autopilot/Protogen Systems - Route Autopilot.cs` is a programmable-block script that flies a flight list in the
form above. With its instructions it is longer than the 100,000 characters a block's editor takes, so paste
`Protogen Systems - Route Autopilot (paste this).cs` into the block: the same code without the comments
(`python make-paste.py` in that folder makes it again after a change). The plugin never writes to it or runs it. While the script flies a list on the ship you control, the plugin reads that block's Custom Data (the list and the script's Status section) and shows the list being flown on the System Map. You put the list
in the block's Custom Data yourself, typed or pasted, and run the block with the argument `go`. The script reads
its own Custom Data by itself whenever it changes.

- `stop` points are flown to and rested at; `through` points are passed without stopping, slowed only as far as the
  turn needs or to the speed you gave; points that bend the path under 25 degrees are flown as one curve.
- `go` starts at the first point (or carries on after you took the controls), `go 3` starts at the third point,
  `manual` hands the ship back. The script's header lists the rest.
- The sections of its Custom Data are tagged with the block's own name: a block named `Nav` uses `[Nav Flight List]`,
  `[Nav Config]` and `[Nav Log]`. Rename the block and the script renames its tags to match. A list at the very
  top, above any tag, is read too.
- The script knows nothing about worlds, asteroids or other ships. The points are the route.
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

## Disclaimer

Protogen Systems is an unofficial fan project. I made these plugins for my own personal use on the Sigma Draconis
Expanse 2 server; they are free, and anyone is welcome to use and enjoy them. The name is a nod to *The Expanse*.
This project is not affiliated with, endorsed by or sponsored by the creators or rights holders of *The Expanse*,
Keen Software House (Space Engineers), or the Sigma Draconis server. All trademarks belong to their respective owners.
