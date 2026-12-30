// Protogen Systems - Route Autopilot v1 - flies a flight list you put in this block's Custom Data.
// Nothing writes to this block but you: type the list, or paste one you copied (Protogen Systems Map Companion Route Planner's COPY GPS LIST
// makes one in this form). No plugin talks to this script and it reads nothing from one.
//
// SETUP
//  1. Put the script in a programmable block on the ship (SDX2: script access needs a #sigma-support ticket).
//     The Steam Workshop has it ready to load: steamcommunity.com/sharedfiles/filedetails/?id=3857092110
//     This file with its instructions is over the editor's 100,000 characters: paste the short form,
//     "Protogen Systems - Route Autopilot (paste this).cs" (the same code without the comments).
//  2. The ship needs a cockpit or remote control, gyros (RCS Control Computer or braced gyros) and its fusion drives
//     (sdx_drive*) all facing one way, as SDX2 requires anyway. Only the drives push the ship along: it turns them
//     the way it needs to go, and leaves RCS thrusters to the turning and the dampeners.
//  3. Paste the flight list into the block's Custom Data under its Flight List tag (the script puts the tag and
//     a note at the top on its first run; a list above any tag is read too), then run the
//     block with the argument  go  (go 3  starts at the list's third point). The script reads its own Custom
//     Data by itself, each time it changes: there is nothing to load.
//
// TAGS
//  The sections of this block's Custom Data are tagged with the block's own name. A block named  Nav  uses
//     [Nav Flight List]   the flight list (a list at the very top, above any tag, is read too)
//     [Nav Config]        the optional settings (the script puts the wipe settings there, off)
//     [Nav Log]           the turn log, when it is turned on (TurnLog=1)
//     [Nav Status]        four lines the script writes when they change: that it is this script, its state, and
//                         which point of the list it is flying to. Nothing reads it but you, and (if you run it)
//                         the Protogen Systems Map Companion Route Planner plugin, which then shows the list being flown on the map
//  Rename the block and the script renames its tags in Custom Data to match (also tags left by an older version:
//  [Flight List], [SDX2 Autopilot Config], [SDX2 Turn Log]). Square brackets in the block's name are left out.
//
// THE FLIGHT LIST
//     top 20000                 top speed for the whole route, m/s (left out: 50000, or MaxSpeed in the config)
//     burn 60                   share of the drives' thrust for speeding up, % (left out: 100)
//     brake 80                  share for slowing down, % (left out: the same as burn)
//     clear 500                 the most a turn may cut inside a through point, m (left out: the point's reach)
//     GPS:1 through 1850 within 2000 Rally:x:y:z:
//     GPS:2 through within 2000 Gate:x:y:z:
//     GPS:3 stop within 500 Dock:x:y:z:
//  One GPS line per point, flown top to bottom. The point's name starts with how to take it (a number before it
//  is ignored, capitals don't matter):
//     stop             fly to it and come to rest there (under 10 m/s inside its reach), then fly the next leg
//     through          pass it without stopping, already turning for the next point, as fast as the turn allows:
//                      a sideways push of 60% of the thrust has to be able to make the bend
//     through 1850     the same, but no faster than 1850 m/s at the point
//     within 2000      how close to the point counts as reached, in metres (2km works too). Left out: 500 for a
//                      stop, 2000 for a through point. Never under 100
//     cap 800          no faster than 800 m/s on the way to this point, from the point before it (a slow
//                      zone). The point before is passed at no more than that, if it is a through point
//     burn 40          the share of thrust, %, for speeding up on the way to this point, in place of the list's burn
//     brake 60         the same for slowing down (a stop ahead is braked at the lowest brake of the legs up to it)
//     wait 60          on a stop: stay there 60 seconds once at rest (2m works too), then fly the next leg
//     wait go          on a stop: hand the ship back there (dampeners on) so you can dock and do your business. Run  go
//                      to fly on to the next point. State "holding" until then. Undock first: it only flies the ship
//     face next        on a stop: turn the ship's nose (the way the drives push it) toward the next point
//     face ahead       ... the way it was travelling when it came in
//     face back        ... back the way it came
//                      A stop on the way faces before it flies on; the last point faces before it hands back.
//                      face next means nothing on the last point, ahead and back nothing on the first
//  within, cap, wait and face come after stop or through, in any order:
//     GPS:2 stop within 300 cap 800 wait 60 face next Dock:x:y:z:
//  While it waits it holds the ship still with the drives (the dampeners stay off: switching them on is you
//  taking over). wait and face on a through point are ignored.
//  clear: a sharp turn is begun before the point and cuts inside it. A small clear keeps the ship near the
//  point and makes the turn slower; a large one lets it turn faster and wider. Use a small one where the
//  point is there to keep you off something.
//  A GPS line with neither word is a stop. The last point is always a stop, whatever it says. Lines starting with
//  # are notes. The burn and brake caps also cap the drive signature; a low brake cap starts the flip earlier.
//  One exception to the caps: started too fast for the capped brake to stop in the room left, it brakes above the
//  cap, as hard as the stop needs, and says so ("Braking at N%: over the cap to make the stop").
//  Changing the list while it flies starts the new list from its first point.
//  The script does not know where worlds, asteroids or other ships are: the points you give it are the route.
//
// FLYING
//  - It turns the drives toward where it needs to push, burns, flips and brakes. A through point is turned at,
//    slowing to a speed planned to cut no further inside it than its reach (or clear); a strong ship at speed can
//    cut a few km more, so keep points round a world well clear of it. Points close together that bend the path
//    only a little (along an arc) are flown as one curve, aiming a few seconds ahead along it.
//  - Taking over: touch any movement or turn control in a seat and it lets go of thrusters and gyros at once (you
//    fly it). On a route, input shorter than TakeoverAfter (2 s) is a nudge: when you let go, the autopilot takes
//    the ship back and flies on. Held 2 s (or the dampeners switched on) it shuts off there and then: state
//    "manual", the route held, and it doesn't take the ship back. Run  go  to fly on from where you are, or
//    manual  to leave it off. The argument  manual  while flying ends it at once. A hotbar
//    turn or full stop ends on any input. The argument  brake  first turns retrograde and burns the ship down to
//    200 m/s, then lets go of the drives and gyros, switches the dampeners on (they stop the rest) and hands back.
//  - Where it starts:  go  flies on from where the ship is on the list. While you fly by hand the script counts the
//    points you reach and leave (within the point's reach, or a quarter of the shorter leg beside it up to 25 km), and
//    on  go  it also looks which leg the ship is on, for points passed wide or while the block was off. Points are done
//    in order, and a  wait go  stop you flew or docked at yourself (at rest within 5 km of it) is done too; go 1  starts over, go 3  at the third. After it arrives, or with a new list,  go  starts at the first.
//  - Hotbar: drag this PB onto the cockpit's toolbar, pick Run, and type the argument  manual  - one key back to
//    manual control. A second slot with  go  resumes the route already sent.
//  - Hotbar turns (no route needed; they take over from a route being flown):
//      prograde    turn the drives' push along your travel (the ship's forward pointing where you're going) and hold
//      retrograde  turn it against your travel (ready to brake) and hold
//      brake       retrograde full stop: turn retrograde, burn at full thrust until under 200 m/s, then drives and
//                  gyros let go, dampeners on, and the ship is yours. It carries on across a sector border
//    A hold (and approach, match) ends at a sector border or a reload: you have the ship. manual also lets go of drives
//    and gyros left on override.
//    A hold lasts until you touch the controls or run manual; brake also ends when stopped. Running the same
//    argument again turns it off.
//  - Hotbar approach (no route needed): lock a ship in WeaponCore, then run
//      approach        fly to 500 m from the locked ship and stop there
//      approach 300    the same, to 300 m (any distance from 100 m up)
//    It is meant for a disabled ship: one lying still, or drifting with its drives dead. It matches the ship's drift
//    (burn, flip, brake against the ship, not against space), stops about the distance (within some 50 m) clear of its hull (its bounding
//    box, so the HUD's range to its centre reads a little more), and hands back: dampeners on if the ship lies
//    still, left off if it drifts (they would stop you dead while it drifts on). It flies at full thrust (the route
//    panel's caps don't apply) and does not steer round anything in between. The lock is read when you run it: a
//    different or dropped lock afterwards doesn't change where it goes (it flies on along the ship's last drift).
//    Touching the controls, the dampeners, manual, or approach again ends it. It needs WeaponCore to know the
//    grid (a WeaponCore weapon on it) and the ship inside its targeting range.
//  - Hotbar match (no route needed): lock a ship in WeaponCore, then run
//      match           match the locked ship's speed and direction and keep the range you are at, never under 3.5 km
//      match 6000      the same, keeping 6 km (anything under 3500 counts as 3500)
//    It flies in the ship's own frame like approach, but doesn't hand back: it holds until you end it. The range
//    kept is a band 600 m deep that starts at the range asked (so never nearer than that, or than 3.5 km clear of
//    the hull): matched inside the band it lets the drives rest, and burns again when the range leaves the band
//    (on the near side a little before, so it has room to turn) or the ship's speed against yours passes 3 m/s. Nearer than the band when you run it, it backs off first. A ship
//    that burns is followed with a lag (each correction is a turn and a burn of the main drives). Dampeners stay
//    off. The lock, the thrust and what ends it are as for approach.
//  - Hotbar throttle (needs the flight list; you steer, it sets the thrust):
//      throttle    the fusion drives' thrust override follows the burn the Route Planner's flight cues recommend,
//                  while you point the ship with the cues. Drives pointed at the next point (within 15 degrees):
//                  the list's burn %, until top speed or until it's time to flip (then 0: "Flip now"). Drives
//                  pointed against your travel: the brake % that stops you on the point (or slows you to a through
//                  point's speed), up to 100%. Pointed anywhere else: 0 until you line up. Passed points are skipped.
//                  Dampeners go off when it starts. Under 50 m/s within 5 km of the last point it hands back with
//                  the dampeners on. Any movement key, the dampeners, manual, or throttle again turns it off (the
//                  drives back to no override). Turning the ship yourself doesn't.
//    With DriveGroup set (see the settings), only the drives in that block group are used, by this and by the
//    autopilot.
//  - Hotbar wipe: takes the flight list out of Custom Data (its notes and the turn log too) and forgets the route and
//    where the ship was when the list was loaded, so whoever takes the ship can't read where you were going or came
//    from. Works at any time. On a route it hands the ship back as  manual  does: at speed the ship keeps drifting, so
//    brake yourself. The Config section and other scripts' sections stay. It doesn't look in other blocks.
//    WipeOnArrival=1 does the same by itself when the last point of the list is reached.
//  - Arguments: manual (or stop) | go [n] (fly the flight list in Custom Data from where the ship is on it, or from point n) | prograde | retrograde | brake | approach [m] | match [m] | throttle | wipe
//  - Optional settings: the Config section in Custom Data (see TAGS), keys below (defaults shown):
//      TurnRate=3        the most it asks the gyros for, rad/s. It turns as fast as the ship is seen to; lower caps it
//      BrakeMargin=0.8   share of max acceleration planned for stops, bends and corners (the rest is a reserve)
//      MaxSpeed=0        m/s, 0 = the flight list's top
//      SpeedBuffer=0.03  at the cap, this share under or over it counts as at speed (no chasing it, no flip to shed it)
//      FlipBuffer=10     seconds added to the flip time it plans each stop with, so it flips and brakes a little sooner
//      BurnLead=2        seconds the braking burn starts early at speed (fading out slow), so it needs a little less thrust
//      DriveGroup=       the name of a block group of fusion drives: only those push the ship (empty: every drive
//                        on the grid facing the main way)
//      TakeoverAfter=2   seconds of your input on a route before the autopilot turns to manual; shorter is a nudge
//                        and it takes the ship back. 0 = any input turns it to manual at once
//      LowWater=1        0 = off. On a route, when the tanks are down to about what stopping from the ship's speed
//                        burns (learned from what the drives use as they burn), it brakes to rest there and then,
//                        rather than fly on and run dry at speed
//    The three wipe settings are put in the Config section for you, off, with a note over each: change the number in
//    Custom Data and press OK. The block's readout then says which are on. A line taken out comes back as 0 (off).
//      WipeOnArrival=0   1 = when the autopilot (or throttle) finishes the list at its last point, wipe it as  wipe  does.
//                        Not at the stops on the way, nor when you fly the last leg by hand: run  wipe  then
//      WipeOnDamage=0    a percentage, as 25: wipe the list by itself when that share of this grid's blocks with a
//                        terminal page (and at least 3) is destroyed, broken or torn off, against how the ship was
//                        when the list was loaded. 1 = 25%. Armor isn't counted. Like  wipe , it hands the ship back.
//                        It can't work once this block itself is broken or without power. Grinding counts as damage
//      WipeOnDrivesLost=0  1 = wipe the list by itself when every fusion drive (sdx_drive*) this grid had when the list
//                        was loaded is destroyed, broken or torn off. Drives switched off, out of water or without
//                        power don't count, nor does losing only some. The same limits as WipeOnDamage
//      TurnLog=0         1 = on, for a test flight. While flying, a line every 3 s in the Log section of Custom Data (the last
//                        100 kept): clock time, mode, point, speed, which way the drives face against the travel
//                        (+1 along it, -1 braking), the turn rate asked for, what the gyros are set to, the ship's real
//                        turn rate, throttle, gyros working / on override, pilot seated and turn input, dampeners.
//                        Off by default: each write sends all of Custom Data (about 20 KB with a full log) to
//                        every player near the ship. Off, a log left in Custom Data is taken out
//
// SDX2 performance: runs every 10 ticks while flying and every 100 while idle, no block scans per tick.

// the tags of this block's Custom Data sections: made from the block's name (Tags), these until then
static string ListHeader = "[Flight List]", ConfigHeader = "[SDX2 Autopilot Config]", LogHeader = "[SDX2 Turn Log]";
static string StatusHeader = "[Status]";
const string ListEnd = " Flight List]", ConfigEnd = " Config]", LogEnd = " Log]", StatusEnd = " Status]";
string tagName;

// The block's name gives the tags. When it is new (the first run, or the block was renamed) the tags in Custom Data
// that are this script's (by what they end with, or an older version's) are set to the name. Only header lines
// change: the list itself stays the same text, so a route being flown carries on.
void Tags()
{
    string name = (Me.CustomName ?? "").Replace("[", "").Replace("]", "").Replace("\n", " ").Replace("\r", "").Trim();
    if (name.Length == 0) name = "Autopilot";
    if (name == tagName) return;
    tagName = name;
    ListHeader = "[" + name + ListEnd; ConfigHeader = "[" + name + ConfigEnd; LogHeader = "[" + name + LogEnd; StatusHeader = "[" + name + StatusEnd;
    var cd = Me.CustomData ?? "";
    if (cd.IndexOf('[') < 0) { Layout(); return; }
    var sb = new StringBuilder(); bool changed = false;
    var lines = cd.Replace("\r\n", "\n").Split('\n');
    for (int i = 0; i < lines.Length; i++)
    {
        string t = lines[i].Trim(), to = null;
        if (t.StartsWith("[") && t.EndsWith("]"))
        {
            if (t == "[Flight List]" || t.EndsWith(ListEnd)) to = ListHeader;
            else if (t == "[SDX2 Autopilot Config]" || t.EndsWith(ConfigEnd)) to = ConfigHeader;
            else if (t == "[SDX2 Turn Log]" || t.EndsWith(LogEnd)) to = LogHeader;
            else if (t.EndsWith(StatusEnd)) to = StatusHeader;
        }
        if (to != null && to != t) { changed = true; sb.Append(to); } else sb.Append(lines[i]);
        if (i < lines.Length - 1) sb.Append('\n');
    }
    if (changed) Me.CustomData = sb.ToString();
    Layout();
}

// Custom Data set out so the place for the flight list is plain: the Flight List tag first with a note under it,
// then the list, then the other sections as they were, blank lines and all (they can be other scripts'). What an older version left behind ([SDX2 Route],
// [SDX2 Autopilot]) is taken out. Done when the tags are set: the first run, or after the block is renamed.
public const string PasteNote = "# Paste the flight list under this line, then run this block with the argument: go";
void Layout()
{
    var was = Me.CustomData ?? "";
    var cd = Arrange(was, ListHeader);
    if (cd != was) Me.CustomData = cd;
}

public static string Arrange(string cd, string header) // public: the sim checks call it
{
    var list = new StringBuilder(); var rest = new List<string>();
    int sec = 0; // 0 the list (the top, or under its tag), 1 taken out, 2 another section
    foreach (var raw in cd.Replace("\r\n", "\n").Split('\n'))
    {
        string t = raw.Trim();
        if (t.StartsWith("[") && t.EndsWith("]"))
        {
            sec = t == header ? 0 : t == "[SDX2 Route]" || t == "[SDX2 Autopilot]" ? 1 : 2;
            if (sec == 2) rest.Add(raw);
            continue;
        }
        if (sec == 2) rest.Add(raw);
        else if (sec == 0 && t.Length > 0 && t != PasteNote) list.Append(raw).Append('\n');
    }
    return header + "\n" + PasteNote + "\n" + list + (rest.Count > 0 ? "\n" + string.Join("\n", rest) : "");
}

// Custom Data with the wipe settings in its Config section, off, each under a note, so they are there to edit. Those
// already there stay as they are; the section is added at the end when there is none.
static readonly string[] WipeKeys = { "WipeOnArrival", "WipeOnDamage", "WipeOnDrivesLost" };
static readonly string[] WipeNotes = {
    "# 1 = wipe the flight list when the autopilot reaches its last point, 0 = off",
    "# wipe it when this % of the ship's blocks is lost: 5 to 95, 0 = off",
    "# 1 = wipe it when every main drive is lost, 0 = off" };
public static string WipeLines(string cd, string header) // public: the sim checks call it
{
    var lines = new List<string>(cd.Replace("\r\n", "\n").Split('\n'));
    var has = new bool[WipeKeys.Length]; bool inside = false; int first = 0, end = -1; // first: the first Config section is being read; end: its last line with text
    for (int i = 0; i < lines.Count; i++)
    {
        var t = lines[i].Trim();
        if (t.StartsWith("[")) { inside = t == header; if (inside) first++; }
        if (!inside || t.Length == 0) continue;
        if (first == 1) end = i;
        int eq = t.IndexOf('='), k = eq < 1 ? -1 : Array.IndexOf(WipeKeys, t.Substring(0, eq).Trim());
        if (k >= 0) has[k] = true;
    }
    var add = new List<string>();
    for (int k = 0; k < has.Length; k++) if (!has[k]) { add.Add(WipeNotes[k]); add.Add(WipeKeys[k] + "=0"); }
    if (add.Count == 0) return cd;
    if (end < 0) return Merge(cd, header + "\n" + string.Join("\n", add), header);
    lines.InsertRange(end + 1, add);
    return string.Join("\n", lines);
}

// why there is no flight list to fly: nothing there, or a list made for another script
string NoList(string cd)
{
    return cd.IndexOf(" true GPS:") >= 0 || cd.IndexOf(" false GPS:") >= 0
        ? "That is a NAVOS Journey list: copy the route with Copy for Autopilot instead"
        : "No flight list: paste one under " + ListHeader + " in Custom Data";
}

readonly List<IMyShipController> controllers = new List<IMyShipController>();
readonly List<IMyGyro> gyros = new List<IMyGyro>();
readonly List<IMyThrust> thrusters = new List<IMyThrust>(), drives = new List<IMyThrust>();
readonly List<Nav.Wp> route = new List<Nav.Wp>();
readonly Nav.VelocityEstimator velocity = new Nav.VelocityEstimator();
// low water: the drives' tanks, what the drives burn (learned as they burn), and when it was last looked at
readonly List<IMyGasTank> tanks = new List<IMyGasTank>();
readonly Nav.WaterMeter water = new Nav.WaterMeter();
double waterAt, flownAt; float lastThr;
readonly Nav.Settings settings = new Nav.Settings();
string target = "", lastCd, state = "idle", msg = "", lastStatus, listSig = "";
bool wasOver, lowWater = true, wipeOnArrival;
double wipeOnDamage; // share of the blocks lost that wipes the list, % (0 = off)
// WipeOnDamage: the grid's working blocks when the list was loaded, the next one to look at, those found lost this round
readonly List<IMyTerminalBlock> hull = new List<IMyTerminalBlock>();
int hullAt, hullLost;
bool wipeOnDrives, hullListed; // WipeOnDrivesLost; the lists below and above are made for this flight list
readonly List<IMyThrust> mains = new List<IMyThrust>();
int idx, runs;
// where on the list the ship is while the pilot flies it (Watch, Nav.ByHand, Nav.Resync): where it was when the list
// was loaded (or last flown to its end), the last look, the nearest it came to point nearIdx
Vector3D legStart, handPos; double handAt = -1, near = double.MaxValue; int nearIdx = -1;
bool done; // the list was flown to its end: the next go flies it again from its first point
double time, routeMax = 50000, startedAt, thrustCap = 1, brakeCap = 1;
// the end of a route (and a wait go stop) hands over to the dampeners below this speed (m/s)
const double DampenBelow = 50;
// the hotbar brake (and the stop at low water) hands the ship back, dampeners on, below this one
const double BrakeTo = 200;
int turnTicks; // runs in a row with turn input (a lone mouse jump, as when a menu opens, isn't a takeover)
// the pilot's hands on a route: when the input began (-1: none) and was last seen; held TakeoverAfter s, it pauses
double handStart = -1, lastInput, takeoverAfter = 2, noDrv = -1;
const double InputGap = 0.5; // s without input that still counts as one go (between key taps)
bool flying;
bool throttling; // hotbar throttle: the drives' thrust follows the recommended burn, the pilot steers
float thrSet = -1; // the override last set by the throttle (0..1)
string driveGroup = "";
bool paused; // a route the pilot took over from: let go, but held until manual control is confirmed (or it resumes)
string mode = "route"; // what Fly() does: route | prograde | retrograde | brake | approach | match
// approach: the ship locked in WeaponCore when the command ran (its id), where it was last seen and how it drifts
Func<long, int, MyDetectedEntityInfo> wcFocus;
long apId; Vector3D apPos, apVel; double apSeen, apKeep, apRadius; string apName = ""; bool apLost;
readonly Nav.VelocityEstimator apTrack = new Nav.VelocityEstimator();
readonly List<Nav.Wp> apRoute = new List<Nav.Wp>();
const double ApproachTo = 500; // m clear of the ship's hull, when the argument gives no distance
const double MatchFloor = 3500; // match: never nearer than this clear of the ship's hull
bool apKeeping; // match: matched and inside the band (drives resting)
Nav.Cmd last;
// turn log (TurnLog=1, off by default): what the gyros were asked for against what the ship really did, kept in Custom Data
readonly List<string> turnLog = new List<string>();
bool logOn;
int logRuns;

public Program()
{
    Tags();
    // the turn log so far (it carries on across a reload)
    bool inLog = false;
    foreach (var raw in Me.CustomData.Split('\n'))
    {
        var line = raw.Trim();
        if (line.StartsWith("[")) { inLog = line == LogHeader; continue; }
        if (inLog && line.Length > 0) turnLog.Add(line);
    }
    while (turnLog.Count > LogLines) turnLog.RemoveAt(0);
    // resume after a reload or a Nexus sector transfer
    var s = (Storage ?? "").Split('|');
    if (s.Length >= 3)
    {
        int.TryParse(s[2], out idx);
        legStart = s.Length >= 6 ? new Vector3D(Nav.D(s[3]), Nav.D(s[4]), Nav.D(s[5])) : Me.CubeGrid.WorldVolume.Center;
        ReadSettings(Me.CustomData); // (DriveGroup: which drives to look up)
        if (s[1] == "0") { if (s[0] == Nav.Sum(ListText(Me.CustomData))) ReadRoute(Me.CustomData, false); } // not flying: the same list as then is still at the point the ship had got to
        else { resume = s[1]; Resume(); }
    }
    Runtime.UpdateFrequency = flying || throttling || resume != null ? UpdateFrequency.Update10 : UpdateFrequency.Update100;
}

// What was going on when the script was stopped by a reload or a Nexus sector transfer: 1 a route, 2 a route the pilot
// took over, 3 throttle, 4 brake, 5 another hotbar turn, approach or match. The drives and gyros come back with the
// overrides they had, so it is either carried on (1, 3, 4) or they are let go (5, or a list that can't be read any
// more). Tried again for 20 s while the ship's blocks aren't there yet.
string resume;
void Resume()
{
    string how = resume;
    bool list = ReadRoute(Me.CustomData, false);
    if (how == "2") { resume = null; if (list) { paused = true; state = "manual"; msg = "Pilot took the controls"; } return; }
    if (!Blocks())
    {
        if (time < 20) { state = "waiting"; msg = "Reloaded, looking for the ship's blocks: " + msg; return; }
        resume = null; Release("error", msg, false); return;
    }
    resume = null; state = "idle";
    if (how == "4") { Turn("brake"); if (flying) msg = "Resumed: retrograde full stop"; }
    else if (how == "1" && list) { mode = "route"; flying = true; state = "flying"; msg = "Resumed"; startedAt = -10; }
    else if (how == "3" && list) { throttling = true; state = "throttle"; msg = "Resumed: matching the recommended burn"; startedAt = -10; }
    else Release("override", "Ended by a reload or sector change: you have the ship", false);
}

/// <summary>Not flying anything, and manual or stop is run: gyros and drives left on override (by an older version of this script,
/// say) are let go too.</summary>
void LetGo()
{
    string was = msg;
    Blocks();
    bool on = false;
    foreach (var gy in gyros) on |= gy.GyroOverride;
    foreach (var t in drives) on |= t.ThrustOverridePercentage > 0;
    msg = was;
    if (on) Release("override", "Overrides let go: you have the ship", false);
}

public void Save()
{
    Storage = Nav.Sum(listSig) + "|" + (resume ?? (flying ? mode == "route" ? "1" : mode == "brake" ? "4" : "5" : paused ? "2" : throttling ? "3" : "0")) + "|" + (done ? 0 : idx)
        + "|" + N(legStart.X, "0") + "|" + N(legStart.Y, "0") + "|" + N(legStart.Z, "0");
}

/// <summary>The pilot has the ship: points of the list it reaches and leaves are counted as flown.</summary>
void Watch()
{
    if (route.Count == 0 || done || throttling || flying && mode == "route") { handAt = -1; return; }
    var p = Me.CubeGrid.WorldVolume.Center;
    if (nearIdx != idx) { nearIdx = idx; near = double.MaxValue; }
    if (handAt >= 0 && time - handAt < 0.1) return;
    int was = idx;
    idx = nearIdx = Nav.ByHand(route, legStart, idx, handAt >= 0 ? handPos : p, p, ref near);
    handPos = p; handAt = time;
    if (idx == was) return;
    if (!flying) msg = "Flown by hand past " + route[idx - 1].Name + ": go flies on to " + route[idx].Name;
    Log("by hand: point " + (idx + 1) + " of " + route.Count + " is next", true);
    lastStatus = null;
}

double statusAt = -10, echoAt = -10;
string echoState, echoMsg, echoText = "";

public void Main(string arg, UpdateType source)
{
    time += Runtime.TimeSinceLastRun.TotalSeconds;
    runs++;
    Tags(); // (a string compare unless the block was renamed)
    Watch();
    arg = (arg ?? "").Trim().ToLowerInvariant();
    if (resume != null)
    {
        if (arg.Length > 0) { resume = null; Blocks(); Release("override", "", false); } // a command comes before what was going on
        else Resume();
    }
    if (arg == "throttle") { if (throttling) Release("override", "Throttle off", false); else ThrottleOn(); }
    else if (arg.Length > 0 && throttling) Release("override", "Throttle off", false); // any other command takes over from it
    if (arg == "throttle") { } // done above
    else if (arg == "manual") { if (flying || paused) Release("override", paused ? "Manual control confirmed" : "Manual control from the hotbar", false); else LetGo(); }
    else if (arg == "wipe") Wipe("Wiped");
    else if (arg == "stop" || arg == "off") { if (!flying && !paused) LetGo(); Release("stopped", "Stopped by command", false); }
    else if (arg == "go" || arg == "engage" || arg.StartsWith("go "))
    {
        // go: fly on from where the ship is on the list (its first point when none is behind it). go 3: start at point 3
        int from = arg.Length > 3 ? (int)Nav.D(arg.Substring(3).Trim()) : 0;
        if (ListText(Me.CustomData) != listSig) ReadRoute(Me.CustomData, true); // pasted since the last run
        if (done || from > 0) { idx = 0; legStart = Me.CubeGrid.WorldVolume.Center; }
        done = false;
        if (from > 0) idx = Math.Max(0, Math.Min(from - 1, route.Count - 1));
        Engage(from <= 0);
    }
    else if (arg == "prograde" || arg == "retrograde" || arg == "brake" || arg == "fullstop" || arg == "full stop")
    {
        var m = arg == "prograde" || arg == "retrograde" ? arg : "brake";
        if (flying && mode == m) Release("override", "Turned off from the hotbar", false); // same key again: off
        else Turn(m);
    }
    else if (arg == "approach" || arg.StartsWith("approach "))
    {
        if (flying && mode == "approach") Release("override", "Approach turned off from the hotbar", false); // same key again: off
        else Approach("approach", arg.Length > 9 ? Nav.D(arg.Substring(9).Trim()) : 0);
    }
    else if (arg == "match" || arg.StartsWith("match "))
    {
        if (flying && mode == "match") Release("override", "Match turned off from the hotbar", false); // same key again: off
        else Approach("match", arg.Length > 6 ? Nav.D(arg.Substring(6).Trim()) : 0);
    }

    var cd = Me.CustomData;
    if (!ReferenceEquals(cd, lastCd) && cd != lastCd)
    {
        var with = WipeLines(cd, ConfigHeader);
        if (with != cd) { Me.CustomData = with; cd = with; }
        lastCd = cd; ReadSettings(cd); Orders(cd);
        // the turn log off: a log left in Custom Data is taken out (every write sends all of Custom Data to players near the ship)
        if (!logOn)
        {
            turnLog.Clear();
            var cut = Drop(Me.CustomData, LogHeader);
            if (cut != null) { Me.CustomData = cut; lastCd = cut; }
        }
    }

    if (flying) Fly();
    else if (throttling) Throttle();
    Damage();
    // status about every 1.7 s in flight, whatever the run rate (a long coast runs at Update100)
    if (time - statusAt >= 1.6 || lastStatus == null) { statusAt = time; WriteStatus(); }
    // the terminal readout. The game clears a PB's text on every run that doesn't echo, so the same text is echoed on
    // every run (a run without it showed blank, or Build Info's copy of the last text, in turn: the readout flickered).
    // Its figures are worked out again every 2 s (steady enough to read), at once on a command or a new state or message
    if (arg != "" || time - echoAt >= 2 || state != echoState || msg != echoMsg)
    {
        echoAt = time; echoState = state; echoMsg = msg;
        echoText = Readout();
    }
    Echo(echoText);
}

string Readout()
{
    return ("Protogen Systems - Route Autopilot\n" + state.ToUpperInvariant() + ((mode == "approach" || mode == "match") && flying ? " - " + apName : target != "" ? " - " + target : "") + "\n" + msg
         + (flying && mode == "route" ? "\nPoint " + (idx + 1) + " of " + route.Count + "\n" + Nav.Km(last.Dist) + "  " + Nav.Speed(last.SpeedNow) : "")
         + (throttling ? "\nPoint " + (idx + 1) + " of " + route.Count + "\n" + Nav.Km(last.Dist) + "  " + Nav.Speed(last.SpeedNow) + "  thrust " + (Math.Max(0, thrSet) * 100).ToString("0") + "%" : "")
         + (flying && mode == "approach" ? "\n" + Nav.Km(last.Dist) + " to go  closing " + Nav.Speed(last.SpeedNow) : "")
         + (flying && mode == "match" ? "\nRange " + Nav.Km(last.Dist) + "  speed against it " + Nav.Speed(last.SpeedNow) : "")
         + (flying && mode != "route" && mode != "approach" && mode != "match" ? "\n" + Nav.Speed(last.SpeedNow) : "")
         + (thrustCap < 0.995 || brakeCap < 0.995 ? "\nThrust cap " + (thrustCap * 100).ToString("0") + "% burn, " + (brakeCap * 100).ToString("0") + "% brake" : "")
         + (wipeOnArrival || wipeOnDamage > 0 || wipeOnDrives ? "\nWipes the list:" + (wipeOnArrival ? " on arrival" : "")
            + (wipeOnDamage > 0 ? (wipeOnArrival ? "," : "") + " at " + wipeOnDamage.ToString("0") + "% damage" : "")
            + (wipeOnDrives ? (wipeOnArrival || wipeOnDamage > 0 ? "," : "") + " with the main drives lost" : "") : "")
         + "\n\nRun: manual | go | prograde | retrograde | brake | approach | match | wipe\nLast run " + Runtime.LastRunTimeMs.ToString("0.000") + " ms");
}

// ------------------------------------------------------------------ the flight list (typed or pasted by the pilot)

// Custom Data changed: a different flight list is loaded (and, while a route is flown, flown from its first point)
void Orders(string cd)
{
    if (ListText(cd) == listSig) return;
    bool onRoute = flying && mode == "route";
    if (!ReadRoute(cd, true))
    {
        if (onRoute) msg = "The flight list can't be read: flying on with the old one";
        else if (ListText(cd).Length > 0) msg = NoList(cd);
        return;
    }
    if (onRoute) msg = "Flight list changed: flying it from its first point";
    else { paused = false; state = flying ? state : "idle"; msg = "Flight list to " + target + " loaded (" + route.Count + " points): run 'go'"; }
}

/// <summary>The flight list's own lines in Custom Data: what is at the top or under the Flight List tag, notes left out.</summary>
static string ListText(string cd)
{
    var sb = new StringBuilder(); bool inside = true;
    foreach (var raw in cd.Split('\n'))
    {
        var line = raw.Trim();
        if (line.StartsWith("[")) { inside = line == ListHeader; continue; }
        if (inside && line.Length > 0 && line[0] != '#') sb.Append(line).Append('\n');
    }
    return sb.ToString();
}

bool ReadRoute(string cd, bool reset)
{
    string text = ListText(cd);
    var pts = new List<Nav.Wp>(); double top, burn, brake;
    if (!Nav.ReadList(text, pts, out top, out burn, out brake)) return false;
    Nav.Shape(pts, Me.CubeGrid.WorldVolume.Center);
    listSig = text;
    route.Clear(); route.AddRange(pts);
    target = pts[pts.Count - 1].Name; routeMax = top > 0 ? top : 50000;
    thrustCap = burn > 0 ? Math.Min(1, Math.Max(0.01, burn / 100)) : 1;
    brakeCap = brake > 0 ? Math.Min(1, Math.Max(0.01, brake / 100)) : thrustCap;
    if (reset) { hullListed = false; idx = 0; nearIdx = -1; done = false; legStart = Me.CubeGrid.WorldVolume.Center; }
    idx = Math.Min(idx, route.Count - 1);
    return true;
}

// a setting's figure: "25", "25%", "on", or with a note after it ("1   brakes to rest when ...")
static double Setting(string s)
{
    s = s.Trim().ToLowerInvariant();
    int sp = s.IndexOfAny(new[] { ' ', '\t' });
    if (sp > 0) s = s.Substring(0, sp);
    return s == "on" || s == "yes" || s == "true" ? 1 : Nav.D(s.TrimEnd('%'));
}

void ReadSettings(string cd)
{
    bool inside = false;
    logOn = wipeOnArrival = wipeOnDrives = false; wipeOnDamage = 0; // on only while their lines are there
    foreach (var raw in cd.Split('\n'))
    {
        var line = raw.Trim();
        if (line.StartsWith("[")) { inside = line == ConfigHeader; continue; }
        int eq = line.IndexOf('=');
        if (!inside || eq < 1) continue;
        string k = line.Substring(0, eq).Trim(); double v = Setting(line.Substring(eq + 1));
        if (k == "DriveGroup") { driveGroup = line.Substring(eq + 1).Trim(); continue; }
        if (k == "TurnRate" && v > 0.05) settings.TurnRate = Math.Min(v, 3);
        else if (k == "BrakeMargin" && v > 0.2) settings.BrakeMargin = Math.Min(v, 0.95);
        else if (k == "MaxSpeed") settings.MaxSpeed = Math.Max(0, v);
        else if (k == "SpeedBuffer") settings.SpeedBuffer = Math.Max(0, Math.Min(v, 0.2));
        else if (k == "FlipBuffer") settings.FlipBuffer = Math.Max(0, Math.Min(v, 120));
        else if (k == "TakeoverAfter") settings.Reserve = takeoverAfter = Math.Max(0, Math.Min(v, 60));
        else if (k == "BurnLead") settings.BurnLead = Math.Max(0, Math.Min(v, 30));
        else if (k == "TurnLog") logOn = v != 0;
        else if (k == "LowWater") lowWater = v != 0;
        else if (k == "WipeOnArrival") wipeOnArrival = v != 0;
        else if (k == "WipeOnDrivesLost") wipeOnDrives = v != 0;
        else if (k == "WipeOnDamage") wipeOnDamage = v <= 0 ? 0 : v == 1 ? 25 : Math.Max(5, Math.Min(95, v));
    }
}

// ------------------------------------------------------------------ flying

bool Blocks()
{
    // the thrusters it was burning with are let go before they are looked up again: one may no longer be a drive.
    // No other thruster's override is touched: the pilot or another script may have set it
    foreach (var t in drives) if (t.ThrustOverridePercentage > 0) t.ThrustOverridePercentage = 0f;
    controllers.Clear(); gyros.Clear(); thrusters.Clear(); drives.Clear(); tanks.Clear();
    // the drives' water: SDX2's water tanks and vanilla hydrogen tanks
    GridTerminalSystem.GetBlocksOfType(tanks, b => b.IsSameConstructAs(Me) && b.IsFunctional && (b.BlockDefinition.SubtypeId.Contains("Water") || b.BlockDefinition.SubtypeId.Contains("Hydrogen")));
    GridTerminalSystem.GetBlocksOfType(controllers, b => b.IsSameConstructAs(Me) && b.IsFunctional && b.CanControlShip);
    GridTerminalSystem.GetBlocksOfType(gyros, b => b.IsSameConstructAs(Me) && b.IsFunctional);
    GridTerminalSystem.GetBlocksOfType(thrusters, b => b.IsSameConstructAs(Me) && b.IsFunctional);
    if (driveGroup.Length > 0)
    {
        // DriveGroup: the drives are that group's (RCS and other thrusters stay out of it)
        var grp = GridTerminalSystem.GetBlockGroupWithName(driveGroup);
        if (grp == null) { msg = "No block group named " + driveGroup + " (DriveGroup)"; return false; }
        var inGroup = new List<IMyThrust>();
        grp.GetBlocksOfType(inGroup, b => b.IsSameConstructAs(Me) && b.IsFunctional);
        if (inGroup.Count == 0) { msg = "No working thrusters in the group " + driveGroup; return false; }
        thrusters.Clear(); thrusters.AddRange(inGroup);
    }
    if (controllers.Count == 0) { msg = "No cockpit or remote control"; return false; }
    if (gyros.Count == 0) { msg = "No gyros"; return false; }
    // the drive direction: the way the fusion drives (sdx_drive*) push, else the strongest thruster group
    var sum = new Dictionary<Base6Directions.Direction, double>(); bool anyDrive = false;
    foreach (var t in thrusters) if (t.BlockDefinition.SubtypeId.StartsWith("sdx_drive")) anyDrive = true;
    foreach (var t in thrusters)
    {
        if (anyDrive && !t.BlockDefinition.SubtypeId.StartsWith("sdx_drive")) continue;
        double s; sum.TryGetValue(t.Orientation.Forward, out s);
        sum[t.Orientation.Forward] = s + t.MaxThrust;
    }
    if (sum.Count == 0) { msg = "No thrusters"; return false; }
    var best = Base6Directions.Direction.Forward; double bestThrust = -1;
    foreach (var kv in sum) if (kv.Value > bestThrust) { bestThrust = kv.Value; best = kv.Key; }
    // fusion drives alone push the ship (RCS stays free); with none, every thruster the strongest way
    foreach (var t in thrusters)
        if (t.Orientation.Forward == best && (!anyDrive || t.BlockDefinition.SubtypeId.StartsWith("sdx_drive"))) drives.Add(t);
    // hull size along the drives and across them: which way it should flip faster, until it has seen both
    var o = drives[0].Orientation; var ext = Me.CubeGrid.Max - Me.CubeGrid.Min + Vector3I.One;
    settings.SizeFwd = Size(ext, o.Forward); settings.SizeUp = Size(ext, o.Up); settings.SizeLeft = Size(ext, o.Left);
    return true;
}

double Size(Vector3I ext, Base6Directions.Direction d)
{
    var u = Base6Directions.GetIntVector(d);
    return Math.Abs(ext.X * u.X + ext.Y * u.Y + ext.Z * u.Z) * Me.CubeGrid.GridSize;
}

IMyShipController Controller()
{
    foreach (var c in controllers) if (c.IsUnderControl && c.IsFunctional) return c;
    foreach (var c in controllers) if (c.IsFunctional) return c;
    return null;
}

void Engage(bool resync)
{
    if (route.Count == 0 && !ReadRoute(Me.CustomData, true)) { Release("error", NoList(Me.CustomData), true); return; }
    if (!Blocks()) { Release("error", msg, true); return; }
    var c = Controller();
    c.DampenersOverride = false; // dampeners on = the pilot taking over
    // legs flown by hand that Watch didn't see (the block was off, or a point was passed wide) are found by where the ship is
    if (resync && !(flying && mode == "route"))
    {
        idx = Nav.Resync(route, legStart, idx, c.CenterOfMass, c.GetShipVelocities().LinearVelocity);
        if (Nav.AtHold(route, idx, c.CenterOfMass, c.GetShipVelocities().LinearVelocity)) idx++; // docked at it by hand
    }
    mode = "route";
    flying = true; paused = false; handStart = -1; state = "flying"; msg = Heading(route[idx]) + (resync && idx > 0 ? " (point " + (idx + 1) + ": the ones before it are done)" : ""); startedAt = time;
    velocity.Reset(); water.Reset(); waterAt = flownAt = time; lastThr = 0;
    settings.Observed = 0; settings.Stuck = 0; settings.HoldIdx = -1;
    Runtime.UpdateFrequency = UpdateFrequency.Update10;
    Log("engage route to " + target + ", point " + (idx + 1) + " of " + route.Count, true);
}

/// <summary>prograde / retrograde hold, or brake (retrograde full stop). Takes over from a route being flown.</summary>
void Turn(string m)
{
    if (flying || paused) Release("override", "", false);
    if (!Blocks()) { Release("error", msg, true); return; }
    var c = Controller();
    if (m == "brake") c.DampenersOverride = false; // the drives do the braking; dampeners come back on when stopped
    mode = m; flying = true; handStart = -1; startedAt = time;
    state = m == "brake" ? "braking" : m;
    msg = m == "brake" ? "Retrograde full stop" : "Holding " + m;
    velocity.Reset();
    settings.Holding = false;
    Runtime.UpdateFrequency = UpdateFrequency.Update10;
    Log("turn " + m, true);
    WriteStatus();
}

/// <summary>The ship locked in WeaponCore from this grid (WeaponCore's programmable block API). False: no lock, the
/// ship is out of WeaponCore's targeting range, or (wcFocus still null) WeaponCore isn't answering.</summary>
bool Focus(out MyDetectedEntityInfo info)
{
    info = new MyDetectedEntityInfo();
    try
    {
        if (wcFocus == null)
        {
            var prop = Me.GetProperty("WcPbAPI");
            var api = prop == null ? null : prop.As<IReadOnlyDictionary<string, Delegate>>().GetValue(Me);
            Delegate d;
            if (api != null && api.TryGetValue("GetAiFocus", out d)) wcFocus = d as Func<long, int, MyDetectedEntityInfo>;
        }
        if (wcFocus == null) return false;
        info = wcFocus(Me.CubeGrid.EntityId, 0);
    }
    catch { return false; }
    return !info.IsEmpty() && info.EntityId != Me.CubeGrid.EntityId;
}

/// <summary>approach [m]: fly to that far (500 m) clear of the ship locked in WeaponCore and stop there, matched to
/// its drift. match [m]: match its speed and direction and keep the range (the one asked, else the one now; never
/// under MatchFloor) until ended. Takes over from a route being flown; with nothing locked it changes nothing.</summary>
void Approach(string m, double keep)
{
    MyDetectedEntityInfo t;
    string what = m == "match" ? "Match" : "Approach";
    if (!Focus(out t))
    {
        msg = wcFocus == null ? what + ": WeaponCore isn't answering (it needs a WeaponCore weapon on this grid)"
            : what + ": no ship locked in WeaponCore (lock it first, inside targeting range)";
        lastStatus = null; WriteStatus();
        return;
    }
    Turn(m);
    if (!flying) return;
    Controller().DampenersOverride = false; // the drives do the stopping; dampeners would brake against space, not the ship
    apId = t.EntityId; apName = t.Name ?? "ship"; apPos = t.Position; apVel = t.Velocity; apSeen = time; apLost = false;
    apRadius = (t.BoundingBox.Max - t.BoundingBox.Min).Length() / 2;
    apKeep = Math.Max(100, keep > 0 ? keep : ApproachTo);
    if (m == "match")
    {
        // the near edge of the band: the range asked, else the range now (less half the band, so it holds where it
        // is), never under the floor
        double now = Vector3D.Distance(Controller().CenterOfMass, apPos) - apRadius;
        apKeep = Math.Max(MatchFloor, keep > 0 ? keep : now - Nav.MatchBand);
    }
    apKeeping = false; settings.Keeping = false;
    apTrack.Reset(); apTrack.Update(apPos, t.Velocity, time);
    settings.Observed = 0; settings.Stuck = 0;
    msg = ApMsg();
    Log(m + " " + apName + " at " + apKeep.ToString("0") + " m, drifting " + apVel.Length().ToString("0") + " m/s", true);
    WriteStatus();
}

// ------------------------------------------------------------------ helpers

static string N(double d, string f) { return d.ToString(f, System.Globalization.CultureInfo.InvariantCulture); }

string ApMsg()
{
    if (mode == "match") return apKeeping ? "Matched with " + apName + ": holding " + Nav.Km(apKeep) + " or more" : "Matching " + apName + ", range " + Nav.Km(apKeep) + " or more";
    return "Closing to " + apKeep.ToString("0") + " m from " + apName;
}

void Fly()
{
    var c = Controller();
    if (c == null || drives.Count == 0) { Release("error", "Lost the cockpit or the drives", true); return; }
    // manual override: movement or roll input in a seat, turn input on two runs in a row (a lone mouse jump, as when
    // a menu opens, isn't one; once the pilot has the ship, any), or the dampeners switched on
    bool input = false;
    if (time - startedAt > 0.5)
    {
        bool turning = false;
        foreach (var s in controllers)
        {
            if (!s.IsUnderControl) continue;
            if (s.MoveIndicator.LengthSquared() > 0.01 || Math.Abs(s.RollIndicator) > 0.01) input = true;
            if (s.RotationIndicator.LengthSquared() > 0.01) turning = true;
        }
        turnTicks = turning ? turnTicks + 1 : 0;
        // on a slow coast the runs are 1.7 s apart: turn input seen once is the pilot's
        input |= turnTicks >= 2 || turning && (handStart >= 0 || Runtime.UpdateFrequency == UpdateFrequency.Update100);
    }
    else turnTicks = 0;
    bool damp = c.DampenersOverride && time - startedAt > 0.5 && mode != "prograde" && mode != "retrograde";
    if (input && mode != "route") { turnTicks = 0; Release("override", "Pilot took the controls", false); return; }
    if (damp && mode != "route") { Release("override", "Dampeners switched on: pilot has the controls", false); return; }
    // the dampeners switched on, or TakeoverAfter 0: on a route that's a takeover at once; the autopilot lets go and stays off
    if (damp || input && takeoverAfter <= 0) { turnTicks = 0; TakeOver(damp ? "Dampeners switched on: pilot has the controls" : "Pilot took the controls"); return; }
    if (input || damp || handStart >= 0) Pace(false);
    if (input || damp)
    {
        // a route: let go while the pilot flies (a nudge). Held TakeoverAfter s (2) it's a takeover: the autopilot
        // shuts off there and then (state "manual", the route held) and doesn't take the ship back
        if (input || handStart < 0) lastInput = time;
        if (handStart < 0)
        {
            handStart = time;
            foreach (var t in drives) t.ThrustOverridePercentage = 0f;
            foreach (var gy in gyros) { gy.Pitch = 0; gy.Yaw = 0; gy.Roll = 0; gy.GyroOverride = false; }
            msg = "Pilot flying: the autopilot takes back when you let go";
            Log("pilot input: let go", true);
            WriteStatus();
        }
        if (time - handStart >= takeoverAfter)
        {
            handStart = -1; turnTicks = 0;
            Log("pilot input held " + takeoverAfter.ToString("0.#") + " s: manual", true);
            TakeOver("Pilot took the controls");
            return;
        }
        if (input) return;
    }
    if (handStart >= 0)
    {
        if (time - lastInput < InputGap) return; // between key taps or moves: still the pilot's
        Log("pilot input ended after " + (lastInput - handStart).ToString("0.0") + " s: autopilot back", true);
        handStart = -1;
        velocity.Reset();
        msg = "Back on the route";
    }

    var p = c.CenterOfMass;
    var v = velocity.Update(p, c.GetShipVelocities().LinearVelocity, time);
    settings.PhysMax = Math.Max(settings.PhysMax, c.GetShipVelocities().LinearVelocity.Length());
    var g = c.GetNaturalGravity();
    double mass = c.CalculateShipMass().PhysicalMass, thrust = 0;
    foreach (var t in drives) if (t.IsWorking) thrust += t.MaxEffectiveThrust;
    if (mass <= 0 || thrust <= 0)
    {
        // the drives can be off just after a sector change
        if (noDrv < 0) noDrv = time;
        if (time - noDrv < 20) { Blocks(); msg = "Waiting for the drives"; return; }
        Release("error", "No working drives", true); return;
    }
    noDrv = -1;
    double aFull = thrust / mass; // the flight list's caps are shares of this (burn, brake)
    // low water (a route only; LowWater=0 turns it off): every 2 s, what the tanks hold against what stopping from this
    // speed burns. Down to that with a little over, it brakes to rest now, while it still can
    water.Burnt(lastThr, time - flownAt); flownAt = time;
    if (mode == "route" && lowWater && tanks.Count > 0 && time - waterAt >= 2)
    {
        waterAt = time;
        double litres = 0;
        foreach (var k in tanks) litres += k.FilledRatio * k.Capacity;
        if (water.Low(litres, v.Length(), aFull))
        {
            string why = "Low water: " + Nav.Litres(litres) + " left, about what stopping from " + Nav.Kms(v.Length()) + " burns. Braking to a stop";
            Turn("brake");
            if (flying) { msg = why; Log(why, true); lastStatus = null; WriteStatus(); }
            return;
        }
    }
    var drive = drives[0].WorldMatrix.Backward; // thrusters push the grid along their Backward
    // learn how fast the ship really turns (weak RCS gyros), so it flips early enough
    if (last.W.Length() >= 0.59 && !settings.Kicking)
        settings.Observed = Math.Max(settings.Observed, c.GetShipVelocities().AngularVelocity.Length());
    settings.AxisUp = drives[0].WorldMatrix.Up; settings.AxisLeft = drives[0].WorldMatrix.Left;
    settings.Learn(last.W, c.GetShipVelocities().AngularVelocity, time);

    if (mode == "approach" || mode == "match")
    {
        // where the ship is now: as WeaponCore sees it while the lock holds, else along its last drift
        MyDetectedEntityInfo t;
        bool seen = Focus(out t) && t.EntityId == apId;
        if (seen)
        {
            apPos = t.Position; apVel = apTrack.Update(apPos, t.Velocity, time); apSeen = time;
            apRadius = (t.BoundingBox.Max - t.BoundingBox.Min).Length() / 2;
        }
        if (seen == apLost)
        {
            apLost = !seen;
            msg = seen ? ApMsg() : "Lock on " + apName + " lost: flying on along its last drift";
            Log(msg, true);
        }
        var tp = seen ? apPos : apPos + apVel * (time - apSeen);
        double cap = settings.MaxSpeed > 0 ? Math.Min(settings.MaxSpeed, routeMax) : routeMax;
        if (mode == "match")
        {
            last = Nav.Match(p, v, g, drive, aFull, tp, apVel, apKeep + apRadius, cap * 0.98, apRoute, settings);
            last.Dist = Vector3D.Distance(p, tp) - apRadius; // shown: the range to its hull
            if (settings.Keeping != apKeeping) { apKeeping = settings.Keeping; if (!apLost) msg = ApMsg(); Log(apKeeping ? "matched at " + last.Dist.ToString("0") + " m" : "correcting at " + last.Dist.ToString("0") + " m, " + last.SpeedNow.ToString("0.0") + " m/s against it", true); }
        }
        else last = Nav.Approach(p, v, g, drive, aFull, tp, apVel, apKeep + apRadius, cap * 0.98, apRoute, settings);
        if (last.Arrived)
        {
            // a ship lying still: dampeners hold you there. One drifting: they'd stop you dead while it drifts on
            bool still = apVel.Length() < 2;
            Release("arrived", (Vector3D.Distance(p, tp) - apRadius).ToString("0") + " m from " + apName
                + (still ? ": dampeners on" : ", matched to its " + Nav.Speed(apVel.Length()) + " drift: dampeners off"), still);
            return;
        }
    }
    else if (mode != "route")
    {
        // brake: under BrakeTo the dampeners finish the stop (drives off, dampeners on, pilot has the ship)
        if (mode == "brake" && velocity.Under(BrakeTo, c.GetShipVelocities().LinearVelocity)) { Release("stopped", "Under " + BrakeTo.ToString("0") + " m/s: dampeners on, you have the ship", true); return; }
        last = Nav.Face(mode, v, g, drive, aFull, settings);
        if (last.Arrived) { Release("stopped", mode == "brake" ? "Stopped: dampeners on" : "Too slow to tell " + mode + " (under 1 m/s)", mode == "brake"); return; }
    }
    else
    {
        double cap = settings.MaxSpeed > 0 ? Math.Min(settings.MaxSpeed, routeMax) : routeMax;
        KeepOffGround(c, g);
        double burnCap = thrustCap, stopCap = brakeCap;
        settings.Clock = time;
        last = Nav.Steer(p, v, g, drive, aFull, burnCap, stopCap, route, idx, cap * 0.98, settings);
        if (last.Idx != idx) { idx = last.Idx; msg = idx < route.Count ? Heading(route[idx]) : ""; Log("point " + (idx + 1) + " of " + route.Count + ": " + msg, false); }
        if (last.Waiting)
        {
            double left = route[idx].Wait - (time - settings.HoldSince);
            string m = left > 0 ? "Waiting at " + route[idx].Name + ": " + Math.Ceiling(left / 5) * 5 + " s" : "Turning to face at " + route[idx].Name;
            if (m != msg) { if (!msg.StartsWith("Waiting") && !msg.StartsWith("Turning to face")) Log("holding at " + route[idx].Name, true); msg = m; }
        }
        else if (msg.StartsWith("Waiting at ") || msg.StartsWith("Turning to face")) msg = idx < route.Count ? Heading(route[idx]) : "";
        if (last.Arrived) { done = true; Release("arrived", "Arrived at " + target, true); if (wipeOnArrival) Wipe("Arrived and wiped"); return; }
        if (last.Held) { HandBack(); return; }
        // braking above the cap to make the stop: say so while it lasts (and when even all of it won't do)
        bool over = last.Over > 0;
        if (over)
        {
            string m = last.Over > 0.995 ? "Too fast to stop in time: braking at 100%, will overshoot" : "Braking at " + Math.Ceiling(last.Over * 20) * 5 + "%: over the " + (brakeCap * 100).ToString("0") + "% cap to make the stop";
            if (m != msg) { if (!wasOver || m.StartsWith("Too") != msg.StartsWith("Too")) Log("over cap: " + m + " at " + v.Length().ToString("0") + " m/s", true); msg = m; }
        }
        else if (wasOver) { msg = idx < route.Count ? Heading(route[idx]) : ""; Log("back within the brake cap at " + v.Length().ToString("0") + " m/s", true); }
        wasOver = over;
    }

    // stuck under Flip and Burn's turn clamp: kick it (Settings.Unstick)
    last.W = settings.Unstick(last.W, c.GetShipVelocities().AngularVelocity, drive, drives[0].WorldMatrix.Up);
    // every axis tried twice, still dead: no gyro override can turn it at this speed
    if (settings.Stuck == 15) { msg = "Not turning: gyros too weak for Flip and Burn's turn clamp. Add gyros, or turn it by hand"; Log(msg, true); }
    if (settings.Kicking && settings.Stuck == 3) Log("stuck: asked " + last.W.Length().ToString("0.00") + " rad/s, not turning; kick " + "RUL"[settings.Kicks % 3], true);

    // Rounded (Nav.Throttle, Nav.Rate) so the values only change, and get synced to every client, when the guidance
    // really changes: unrounded, nearly every run sent one update per drive and per gyro.
    float thr = Nav.Throttle(last.Throttle);
    foreach (var t in drives) t.ThrustOverridePercentage = thr;
    lastThr = thr;
    foreach (var gy in gyros)
    {
        var local = Vector3D.TransformNormal(last.W, MatrixD.Transpose(gy.WorldMatrix));
        gy.GyroOverride = true; gy.GyroPower = 1f;
        gy.Pitch = -Nav.Rate(local.X); gy.Yaw = -Nav.Rate(local.Y); gy.Roll = -Nav.Rate(local.Z);
    }
    if (++logRuns >= LogEvery) { logRuns = 0; Sample(c, v, drive, thr); }
    // a long coast on a route: nothing to steer or burn and nothing due for CoastQuiet s, so run at Update100 until
    // then. Not in gravity
    Pace(mode == "route" && thr == 0 && last.W == Vector3D.Zero && !settings.Kicking
        && last.Quiet > CoastQuiet && g.LengthSquared() < 1e-6);
}

const double CoastQuiet = 30; // s: back to Update10 this long before the flip, a bend or the next point

/// <summary>Flying: every 100 ticks on a long coast (slow), else every 10.</summary>
void Pace(bool slow)
{
    var f = slow ? UpdateFrequency.Update100 : UpdateFrequency.Update10;
    if (Runtime.UpdateFrequency == f) return;
    Runtime.UpdateFrequency = f;
    Log(slow ? "coast: Update100, " + last.Quiet.ToString("0") + " s clear" : "coast over: Update10", false);
}

// ------------------------------------------------------------------ turn log

const int LogLines = 100, LogEvery = 18; // 18 runs at Update10 = 3 s

/// <summary>One line of the turn log: what was asked of the gyros against what the ship really did.</summary>
void Sample(IMyShipController c, Vector3D v, Vector3D drive, float thr)
{
    if (!logOn) return;
    var w = c.GetShipVelocities().AngularVelocity;
    int working = 0, over = 0; double set = 0;
    foreach (var gy in gyros) { if (gy.IsWorking) working++; if (gy.GyroOverride) over++; }
    if (gyros.Count > 0) { var g0 = gyros[0]; set = Math.Sqrt(g0.Pitch * g0.Pitch + g0.Yaw * g0.Yaw + g0.Roll * g0.Roll); }
    bool seated = false; double rot = 0;
    foreach (var s in controllers) if (s.IsUnderControl) { seated = true; rot = Math.Max(rot, s.RotationIndicator.Length()); }
    double sp = v.Length();
    Log(mode + " pt=" + (idx + 1) + " v=" + sp.ToString("0")
        + " face=" + (sp > 1 ? Vector3D.Dot(drive, v / sp).ToString("+0.00;-0.00") : "-")
        + " ask=" + last.W.Length().ToString("0.00") + " set=" + set.ToString("0.00") + " turn=" + w.Length().ToString("0.0000")
        + " thr=" + thr.ToString("0.00") + " gyros=" + working + "/" + gyros.Count + " ov=" + over
        + " seat=" + (seated ? "y" : "n") + " rot=" + rot.ToString("0.00") + " damp=" + (c.DampenersOverride ? "on" : "off")
        + " obs=" + settings.Observed.ToString("0.000") + " acc=" + settings.Accel.ToString("0.000") + " up=" + settings.AccelUp.ToString("0.000") + " left=" + settings.AccelLeft.ToString("0.000") + " fast=" + "L-U"[settings.FastAxis() + 1] + " stuck=" + settings.Stuck + " ms=" + Runtime.LastRunTimeMs.ToString("0.00"), true);
}

/// <summary>Adds a log line (clock time first); if write, saves the log to Custom Data.</summary>
void Log(string line, bool write)
{
    if (!logOn) return;
    turnLog.Add(DateTime.Now.ToString("HH:mm:ss") + " " + line);
    while (turnLog.Count > LogLines) turnLog.RemoveAt(0);
    if (!write) return;
    var sb = new StringBuilder(LogHeader).Append('\n');
    foreach (var l in turnLog) sb.Append(l).Append('\n');
    Put(Merge(Me.CustomData, sb.ToString(), LogHeader));
}

/// <summary>Lets go of everything; dampeners back on when it stopped by itself (arrived or an error).</summary>
// what the PB says it's doing ("Curving to X" for a curve point, else "Flying to X")
/// <summary>
/// In a gravity well: the stop at the end of the route kept GroundClear over the ground (its height from the ship's own
/// surface reading), lifted straight up when it's lower. Only ever raised. A route that stopped on a station in a
/// world's hills (an older plugin's, or a GPS) flew a hauler into Pallas's ground on 2026-11-19.
/// </summary>
void KeepOffGround(IMyShipController c, Vector3D g)
{
    if (route.Count == 0 || g.LengthSquared() < 0.0025) return;
    var end = route[route.Count - 1];
    Vector3D centre; double elev;
    if (!c.TryGetPlanetPosition(out centre) || !c.TryGetPlanetElevation(MyPlanetElevation.Surface, out elev)) return;
    double ground = Vector3D.Distance(c.CenterOfMass, centre) - elev, at = Vector3D.Distance(end.Pos, centre);
    if (ground <= 0 || at >= ground + GroundClear - 100) return; // (100 m of play: not a log line each run as the ground under the ship changes)
    var up = Vector3D.Normalize(end.Pos - centre);
    end.Pos = centre + up * (ground + GroundClear);
    route[route.Count - 1] = end;
    Log("stop raised " + (ground + GroundClear - at).ToString("0") + " m: it was " + (at - ground).ToString("0") + " m over the ground", true);
}

/// <summary>Least height of the route's stop over a world's ground (m).</summary>
const double GroundClear = 1500;

string Heading(Nav.Wp w) { return w.Kind == "curve" ? w.Name : "Flying to " + w.Name; }

/// <summary>The pilot's input: a route pauses (let go, route held until manual control is confirmed or it resumes),
/// a hotbar turn or full stop ends.</summary>
void TakeOver(string why)
{
    if (mode != "route") { Release("override", why, false); return; }
    Release("manual", why, false);
    paused = true;
    Save();
}

// ------------------------------------------------------------------ hotbar throttle (the pilot steers, this sets the thrust)

const double ThrottleCone = 0.966; // cos 15 degrees: the drives count as pointed within this

void ThrottleOn()
{
    if (route.Count == 0 && !ReadRoute(Me.CustomData, true)) { Release("error", NoList(Me.CustomData), false); return; }
    int keep = idx;
    if (flying || paused) Release("override", "", false);
    idx = keep;
    if (!Blocks()) { Release("error", msg, false); return; }
    Controller().DampenersOverride = false; // dampeners on would fight the burn (and switching them on ends it)
    var tc = Controller();
    if (Nav.AtHold(route, idx, tc.CenterOfMass, tc.GetShipVelocities().LinearVelocity)) idx++; // at that stop already
    throttling = true; state = "throttle"; startedAt = time; thrSet = -1;
    msg = "Matching the recommended burn: steer with the cues";
    velocity.Reset();
    Runtime.UpdateFrequency = UpdateFrequency.Update10;
    Log("throttle on at point " + (idx + 1) + " of " + route.Count, true);
    WriteStatus();
}

void SetThrust(double share)
{
    float f = (float)Math.Max(0, Math.Min(1, share));
    if (Math.Abs(f - thrSet) < 0.005f) return; // unchanged: nothing sent
    thrSet = f;
    foreach (var t in drives) t.ThrustOverridePercentage = f;
}

void Throttle()
{
    var c = Controller();
    if (c == null || drives.Count == 0) { Release("error", "Lost the cockpit or the drives", false); return; }
    if (time - startedAt > 0.5)
    {
        foreach (var sc in controllers)
            if (sc.IsUnderControl && sc.MoveIndicator.LengthSquared() > 0.01) { Release("override", "Pilot took the throttle", false); return; }
        if (c.DampenersOverride) { Release("override", "Dampeners switched on: throttle off", false); return; }
    }
    var p = c.CenterOfMass;
    var v = velocity.Update(p, c.GetShipVelocities().LinearVelocity, time);
    double mass = c.CalculateShipMass().PhysicalMass, thrust = 0;
    foreach (var t in drives) if (t.IsWorking) thrust += t.MaxEffectiveThrust;
    if (mass <= 0 || thrust <= 0) { SetThrust(0); msg = "No working drives"; return; }
    double aFull = thrust / mass;
    // passed points are skipped: within reach of one, or beyond it along its leg
    while (idx < route.Count - 1)
    {
        var w = route[idx];
        if (w.Hold && Vector3D.Distance(p, w.Pos) < 5000) break; // left when it hands back there
        bool near = Vector3D.Distance(p, w.Pos) < Math.Max(w.Arrive, 1000);
        bool past = idx > 0 && Vector3D.Dot(p - w.Pos, w.Pos - route[idx - 1].Pos) > 0;
        if (!near && !past) break;
        idx++;
    }
    // where it has to slow: the next stop, or a through point with a speed
    int j = idx;
    while (j < route.Count - 1 && route[j].Kind != "stop" && !(route[j].Speed > 0)) j++;
    var at = route[j];
    double end = at.Kind == "stop" || j == route.Count - 1 ? 0 : at.Speed;
    var to = at.Pos - p; double dist = to.Length();
    var u = dist > 1 ? to / dist : Vector3D.Zero;
    double closing = Vector3D.Dot(v, u), speed = v.Length();
    last.Dist = dist; last.SpeedNow = speed;
    if (j == route.Count - 1 && speed < DampenBelow && dist < 5000) { done = true; Release("arrived", "At " + at.Name + ": dampeners on", true); if (wipeOnArrival) Wipe("Arrived and wiped"); return; }
    if (at.Hold && j < route.Count - 1 && speed < DampenBelow && dist < 5000) { idx = j + 1; HandBack(); return; }
    var push = drives[0].WorldMatrix.Backward; // thrusters push the grid along their Backward
    double cap = settings.MaxSpeed > 0 ? Math.Min(settings.MaxSpeed, routeMax) : routeMax;
    double share; string m;
    if (speed > 1 && Vector3D.Dot(push, v) < -ThrottleCone * speed)
    {
        // pointed against the travel: what stops the ship on the point (or slows it to the point's speed)
        double need = dist > 1 && closing > end ? (closing * closing - end * end) / (2 * dist) : 0;
        share = need / aFull;
        m = share > 1 ? "Brake 100%: overshoots even at full thrust" : need <= 0 ? "Nothing to brake" : "Brake " + Math.Ceiling(share * 100).ToString("0") + "% stops you on " + at.Name;
    }
    else if (dist > 1 && Vector3D.Dot(push, Vector3D.Normalize(route[idx].Pos - p)) > ThrottleCone)
    {
        // pointed at the next point (the cue's marker): the list's burn, until top speed or time to flip (turn and brake at the list's brake cap)
        double turn = Math.PI / Math.Max(0.1, settings.Observed > 0 ? settings.Observed : 0.6) + 5;
        double stopAt = closing > end ? (closing * closing - end * end) / (2 * aFull * brakeCap) + Math.Max(0, closing) * turn : 0;
        if (stopAt >= dist) { share = 0; m = "Flip now: turn the drives against your travel"; }
        else if (closing >= cap * 0.98) { share = 0; m = "At top speed: coast"; }
        else { share = thrustCap; m = "Burn " + (thrustCap * 100).ToString("0") + "% toward " + at.Name; }
    }
    else { share = 0; m = "Point the drives at the marker"; }
    SetThrust(share);
    msg = m;
}

/// <summary>wipe, WipeOnArrival, WipeOnDamage and WipeOnDrivesLost: nothing on the block says where the ship was going or came from any more. The list
/// and the turn log leave Custom Data, the route is forgotten, and Storage is written again without the start place.
/// On a route the pilot has the ship (dampeners as they were); a hotbar turn, approach or match carries on.</summary>
void Wipe(string what)
{
    bool had = flying && mode == "route" || paused;
    if (had) Release("override", "", false);
    if (!flying && state != "arrived") state = "idle";
    route.Clear(); turnLog.Clear(); hullListed = false;
    listSig = target = ""; idx = 0; nearIdx = -1; near = double.MaxValue; handAt = -1; done = false;
    legStart = handPos = Vector3D.Zero; thrustCap = brakeCap = 1; routeMax = 50000;
    var was = Me.CustomData ?? "";
    var cd = Wiped(was, ListHeader, LogHeader);
    if (cd != was) Me.CustomData = cd; // (lastCd stays: Main reads the settings again if they were new too)
    Save();
    lastStatus = null; // the status written again
    msg = what + ": the flight list and where the ship came from are gone" + (had ? ". You have the ship" : "")
        + (cd.IndexOf("GPS:", StringComparison.OrdinalIgnoreCase) >= 0 ? ". GPS lines are left in another section of Custom Data" : "");
}

/// <summary>WipeOnDamage and WipeOnDrivesLost: a few blocks looked at each run (no grid scan: the blocks are listed once per flight list).
/// Docked ships and subgrids aren't counted, so undocking isn't damage.</summary>
void Damage()
{
    if (wipeOnDamage <= 0 && !wipeOnDrives || route.Count == 0) { hullListed = false; return; }
    var grid = Me.CubeGrid;
    if (!hullListed)
    {
        GridTerminalSystem.GetBlocksOfType(hull, b => b.CubeGrid == grid && b.IsFunctional);
        mains.Clear();
        foreach (var b in hull) { var t = b as IMyThrust; if (t != null && t.BlockDefinition.SubtypeId.StartsWith("sdx_drive")) mains.Add(t); }
        hullAt = hullLost = 0; hullListed = true;
        return;
    }
    if (wipeOnDrives && mains.Count > 0)
    {
        bool left = false;
        foreach (var t in mains) if (!Lost(t, grid)) { left = true; break; }
        if (!left) { Wipe("Main drives lost, wiped"); return; }
    }
    if (wipeOnDamage <= 0 || hull.Count == 0) return;
    int need = Math.Max(3, (int)Math.Ceiling(hull.Count * wipeOnDamage / 100));
    for (int n = Runtime.UpdateFrequency == UpdateFrequency.Update10 ? 20 : 100; n > 0; n--)
    {
        var b = hull[hullAt];
        if (Lost(b, grid) && ++hullLost >= need) { Wipe("Heavy damage, wiped"); return; }
        if (++hullAt >= hull.Count) { hullAt = hullLost = 0; return; }
    }
}

// destroyed, broken or torn off (not: switched off, without water or power)
static bool Lost(IMyTerminalBlock b, IMyCubeGrid grid) { return b.Closed || !b.IsFunctional || b.CubeGrid != grid; }

// Custom Data without the flight list, its notes and the turn log: the list's tag and note stay, ready for the next
// one, and the other sections keep every line
public static string Wiped(string cd, string list, string log) // public: the sim checks call it
{
    var keep = new List<string>(); bool ours = true; // the top, above any tag, is the list's
    foreach (var line in cd.Replace("\r\n", "\n").Split('\n'))
    {
        var t = line.Trim();
        if (t.StartsWith("[") && t.EndsWith("]")) ours = t == list || t == log || t.EndsWith(ListEnd) || t == "[Flight List]";
        if (!ours) keep.Add(line);
    }
    return Arrange(string.Join("\n", keep), list);
}

/// <summary>At a "wait go" stop, idx already at the point after it: the pilot has the ship, and go flies on.</summary>
void HandBack()
{
    Release("holding", "Stopped at " + route[idx - 1].Name + ": run 'go' to fly on to " + route[idx].Name, true);
    Save();
}

void Release(string newState, string why, bool dampeners)
{
    bool was = flying || paused || throttling;
    flying = false; paused = false; throttling = false; thrSet = -1; handStart = -1; state = newState; msg = why; wasOver = false;
    foreach (var t in drives) t.ThrustOverridePercentage = 0f;
    foreach (var gy in gyros) { gy.Pitch = 0; gy.Yaw = 0; gy.Roll = 0; gy.GyroOverride = false; }
    if (dampeners && was) { var c = Controller(); if (c != null) c.DampenersOverride = true; }
    Runtime.UpdateFrequency = UpdateFrequency.Update100;
    if (was) Log(newState + ": " + why, true);
    WriteStatus();
}

// The Status section of Custom Data: that this is the Route Autopilot, its state and the point it is flying to.
// Written only when one of those changes (a state change or a point passed), never on a timer.
string statusWas;
void WriteStatus()
{
    lastStatus = "";
    bool onRoute = flying && mode == "route";
    string st = "script=Route Autopilot\nstate=" + (onRoute ? "flying" : paused ? "manual" : flying ? mode : state)
        + "\npoint=" + (route.Count > 0 ? idx + 1 : 0) + "\npoints=" + route.Count;
    if (st == statusWas) return;
    statusWas = st;
    Put(Merge(Me.CustomData, StatusHeader + "\n" + st, StatusHeader));
}

// Writes Custom Data. An edit of the pilot's not read yet (made since the last run) still counts as new after it
void Put(string cd)
{
    bool seen = Me.CustomData == lastCd;
    Me.CustomData = cd;
    if (seen) lastCd = Me.CustomData;
}

// Custom Data without the section under header (its tag line and every line to the next tag); null when it has none
public static string Drop(string cd, string header) // public: the sim checks call it
{
    if (cd.IndexOf(header) < 0) return null;
    var keep = new List<string>(); bool inside = false, found = false;
    foreach (var line in cd.Replace("\r\n", "\n").Split('\n'))
    {
        var t = line.Trim();
        if (t.StartsWith("[") && t.EndsWith("]")) { inside = t == header; found |= inside; }
        if (!inside) keep.Add(line);
    }
    if (!found) return null;
    return string.Join("\n", keep) + (inside && keep.Count > 0 ? "\n" : ""); // inside: it was the last section
}

// Custom Data with the section under header set to section (added at the end when it has none). The other sections
// keep every line, blank ones too: they can be other scripts'
public static string Merge(string cd, string section, string header) // public: the sim checks call it
{
    section = section.TrimEnd('\n');
    var keep = new List<string>(); bool inside = false, written = false;
    foreach (var line in cd.Replace("\r\n", "\n").Split('\n'))
    {
        var t = line.Trim();
        if (t.StartsWith("[") && t.EndsWith("]"))
        {
            if (inside) keep.Add(""); // a blank line between this section and the next
            inside = t == header;
            if (inside) { keep.Add(section); written = true; continue; }
        }
        if (!inside) keep.Add(line);
    }
    var res = string.Join("\n", keep);
    if (written) return inside ? res + "\n" : res;
    if (res.Length > 0) res += res.EndsWith("\n\n") ? "" : res.EndsWith("\n") ? "\n" : "\n\n";
    return res + section + "\n";
}

// ------------------------------------------------------------------ guidance (no game calls: tested off-line)

public static class Nav
{
    public class Settings
    {
        public double TurnRate = 3, BrakeMargin = 0.8, MaxSpeed;
        // at the speed cap, this share under (or over) it counts as at speed: no burn to chase the last bit (the game
        // doesn't always let a ship reach its set speed) and no flip to shed a few m/s over it
        public double SpeedBuffer = 0.03;
        public double FlipBuffer = 10; // s added to the planned flip time at each stop (flip and brake a little sooner)
        // s the braking burn starts early at speed; s held back before each flip for a short takeover (TakeoverAfter)
        public double BurnLead = 2, Reserve = 5;
        // the game's own top speed (m/s, 0 = not seen yet): the fastest physics speed seen, which Flip and Burn holds
        // the physics at while it moves the ship faster itself
        public double PhysMax;
        public bool Burning;    // correcting now (the dead band is narrower until it's done, so it doesn't stutter)
        public double Observed; // fastest turn seen while asking for 0.6 rad/s or more (0 = not yet; flips are planned at 0.6 until then)
        public bool Holding;    // a hotbar turn has had a direction to hold
        // a stop being held (wait / face): the flying clock now (set by the caller each run), the point held (-1:
        // none) and when the ship came to rest there
        public double Clock, HoldSince; public int HoldIdx = -1;
        public double ArriveSpeed = 10; // m/s: inside the last point's reach and under this, it has arrived
        public bool Keeping;    // match: matched and inside the band, the drives resting
        // Flip and Burn, above physics speed with nobody turning the ship from a seat, damps any turn (angular damping
        // 0.5, so a turn tops out at Accel / 0.5) and zeroes a turn under 0.001 rad/s every tick
        public const double FbDamping = 0.5;
        public double FlipRate
        {
            get
            {
                double r = Math.Min(TurnRate, Observed > 0.02 ? Observed : 0.6);
                return Math.Min(r, TurnAccel / FbDamping);
            }
        }
        // That zeroing traps a heavy ship whose gyros can't add 0.001 rad/s in one tick about the axis asked (under
        // about 0.06 rad/s²): asked to turn, it never starts. Stuck counts runs asking for a turn with the ship dead
        // still; Unstick then kicks it about one axis at a time, two runs each (roll first: a long ship turns fastest
        // about its length, the gyros' torque being the same whichever way), and once it's turning at all the turn
        // asked for takes over. Kicks stays on the axis that worked last.
        public int Stuck, Kicks;
        public bool Kicking;    // this run's turn is a kick (not learnt from: it's another axis)
        public const double KickFrom = 0.1; // rad/s asked: below this, no kicks
        public Vector3D Unstick(Vector3D w, Vector3D wNow, Vector3D roll, Vector3D up)
        {
            bool still = Math.Abs(wNow.X) < 0.0015 && Math.Abs(wNow.Y) < 0.0015 && Math.Abs(wNow.Z) < 0.0015;
            Kicking = false;
            // only a real turn (a flip, a new leg): a small aim correction (under ~5 deg, asking under 0.1 rad/s)
            // that Flip and Burn zeroes costs next to nothing, and kicking for it rolled the ship every few seconds
            // while lined up and braking (2026-11-18 19:15 Andromeda log)
            if (!still || w.Length() < KickFrom) { Stuck = 0; return w; }
            if (++Stuck < 3) return w;
            if (Stuck > 3 && Stuck % 2 == 1) Kicks++;
            Kicking = true;
            int k = Kicks % 3;
            var axis = k == 0 ? roll : k == 1 ? up : Vector3D.Cross(roll, up);
            return Vector3D.Normalize(axis) * 0.6;
        }
        // how fast the gyros really speed up / slow the turn (rad/s², 0 = not seen yet), learnt while they're
        // still short of the asked rate; until then a guess on the weak side (RCS gyros)
        public double Accel;
        public double TurnAccel { get { return Accel > 0 ? Accel : 0.15; } }
        Vector3D wPrev; double tPrev = -1;
        /// <summary>A new reading into a learnt acceleration: the highest seen, but one over 3 times what's been
        /// seen so far only moves it a third of the way (a glitch doesn't take over).</summary>
        static double Fold(double was, double seen)
        {
            seen = Math.Min(5, seen);
            if (was <= 0) return seen;
            return seen > was * 3 ? was + (seen - was) / 3 : Math.Max(was, seen);
        }
        /// <summary>Learn the gyros' angular acceleration from the rate asked last run (asked) and the rate now.</summary>
        public void Learn(Vector3D asked, Vector3D wNow, double time)
        {
            if (Kicking) { tPrev = -1; return; }
            double dt = time - tPrev;
            // speeding a turn up only: slowing one, Flip and Burn's damping and zeroing help the gyros
            if (tPrev >= 0 && dt > 0.05 && dt < 1 && (asked - wPrev).Length() > 0.1
                && asked.Length() > wPrev.Length() && Vector3D.Dot(asked, wPrev) >= 0)
            {
                // only the change toward the rate asked: Flip and Burn zeroing or damping a turn is a fast change too,
                // and once read as the gyros' speed it made every turn and flip plan far too quick (0.52 rad/s² seen
                // on a hauler that turns at 0.06-0.10)
                var ask = Vector3D.Normalize(asked - wPrev);
                double seen = Vector3D.Dot(wNow - wPrev, ask) / dt;
                if (seen > 0.01)
                {
                    Accel = Fold(Accel, seen);
                    // a turn about (nearly) one of the flip axes: that axis's own speed
                    if (Math.Abs(Vector3D.Dot(ask, AxisUp)) > 0.9) AccelUp = Fold(AccelUp, seen);
                    else if (Math.Abs(Vector3D.Dot(ask, AxisLeft)) > 0.9) AccelLeft = Fold(AccelLeft, seen);
                }
            }
            wPrev = wNow; tPrev = time;
        }
        // A flip (the drives a long way round, as from prograde to retrograde) can go about any axis across the drives,
        // and a ship turns faster about one than the other (the gyros' torque is the same, the hull's inertia isn't):
        // AxisUp / AxisLeft are the drives' Up and Left (world, set each run), AccelUp / AccelLeft how fast it's been
        // seen to turn about each (0 = not yet), and until both are seen the hull's size says which should be faster
        // (about Up it swings its length and width, about Left its length and height).
        public Vector3D AxisUp, AxisLeft;
        public double AccelUp, AccelLeft, SizeFwd, SizeUp, SizeLeft;
        const double FlipFrom = 2.7; // rad (155 deg): past this the turn is a flip and takes the faster axis
        /// <summary>+1 Up is the faster flip axis, -1 Left, 0 no telling.</summary>
        public int FastAxis()
        {
            if (AccelUp > 0 && AccelLeft > 0) return AccelUp > AccelLeft * 1.1 ? 1 : AccelLeft > AccelUp * 1.1 ? -1 : 0;
            double iUp = SizeFwd * SizeFwd + SizeLeft * SizeLeft, iLeft = SizeFwd * SizeFwd + SizeUp * SizeUp;
            if (iUp <= 0 || iLeft <= 0) return 0;
            return iUp < iLeft * 0.9 ? 1 : iLeft < iUp * 0.9 ? -1 : 0;
        }
        /// <summary>The axis to turn the drives from drive toward want (angle apart) about: the shortest way, or for
        /// a flip the faster axis, turned the way that brings them round toward want.</summary>
        public Vector3D TurnAxis(Vector3D drive, Vector3D want, double angle)
        {
            int fast = angle > FlipFrom && AxisUp.LengthSquared() > 0.5 ? FastAxis() : 0;
            if (fast != 0)
            {
                var a = fast > 0 ? AxisUp : AxisLeft;
                a -= drive * Vector3D.Dot(a, drive);
                if (a.LengthSquared() > 0.25)
                {
                    a = Vector3D.Normalize(a);
                    return Vector3D.Dot(Vector3D.Cross(a, drive), want) >= 0 ? a : -a;
                }
            }
            var axis = Vector3D.Cross(drive, want);
            if (axis.LengthSquared() < 1e-10) axis = Vector3D.CalculatePerpendicularVector(drive);
            return Vector3D.Normalize(axis);
        }
        /// <summary>
        /// The turn rate to ask for, angle (rad) off: never faster than the gyros can still slow it to nothing by the
        /// time it's lined up (with half their acceleration to spare), so the turn doesn't swing past and back.
        /// </summary>
        public double TurnCmd(double angle)
        {
            return Math.Min(TurnRate, Math.Min(angle * 1.5, Math.Sqrt(TurnAccel * angle)));
        }
    }

    /// <summary>Throttle as written to the drives: whole percent, rounded down (never over a cap).</summary>
    public static float Throttle(double t) { return (float)(Math.Floor(MathHelper.Clamp(t, 0, 1) * 100 + 1e-6) / 100); }
    /// <summary>A gyro rate as written to the gyros: to 0.01 rad/s.</summary>
    public static float Rate(double w) { return (float)(Math.Round(w * 100) / 100); }

    // Kind: "stop" (come to rest, then fly on), "target" (the last point), "waypoint" (a through point turned at),
    // "curve" (a through point on an arc). Speed: the most speed at a through point, m/s (0 = as the turn allows).
    // Cap: the most speed on the way to the point, m/s (0 = none). Clear: the most a turn may cut inside it, m
    // Wait: seconds to stay at a stop once at rest. Face: where the nose points there ("next", "ahead", "back", or null)
    // Burn / Brake: the leg to this point's own thrust shares (0..1, 0 = the list's burn / brake)
    // Hold: at rest there the ship is handed back, and go flies on ("wait go")
    public struct Wp { public bool Hold; public Vector3D Pos; public double Arrive, Speed, Cap, Clear, Wait, Burn, Brake; public string Kind, Name, Face; }
    /// <summary>Longest a stop is held for the turn to face (after its wait), s: then it goes on as it is.</summary>
    public const double FaceFor = 60;
    /// <summary>Facing within this of the direction asked counts (rad).</summary>
    public const double FaceTol = 0.05;

    /// <summary>Where the nose should point at stop j (null: nowhere asked, or no such direction there).</summary>
    static Vector3D? FaceDir(List<Wp> route, int j)
    {
        var w = route[j]; Vector3D d;
        if (w.Face == "next" && j + 1 < route.Count) d = route[j + 1].Pos - w.Pos;
        else if (w.Face == "ahead" && j > 0) d = w.Pos - route[j - 1].Pos;
        else if (w.Face == "back" && j > 0) d = route[j - 1].Pos - w.Pos;
        else return null;
        return d.LengthSquared() > 1 ? Vector3D.Normalize(d) : (Vector3D?)null;
    }

    /// <summary>Held at a stop: burn off what speed is left, then turn the nose to <paramref name="face"/>. True once
    /// it is at rest and facing (or there is nothing to face).</summary>
    static bool Hold(ref Cmd cmd, Vector3D v, Vector3D drive, double aFull, Vector3D? face, Settings s)
    {
        double sp = v.Length();
        cmd.Throttle = 0; cmd.W = Vector3D.Zero; cmd.Quiet = 0; cmd.Waiting = true;
        if (sp > 1)
        {
            var want = -v / sp;
            double cos = MathHelper.Clamp(Vector3D.Dot(drive, want), -1, 1), angle = Math.Acos(cos);
            cmd.W = s.TurnAxis(drive, want, angle) * s.TurnCmd(angle);
            if (angle < 0.2) cmd.Throttle = MathHelper.Clamp(sp / 3 / aFull, 0.01, 1);
            return false;
        }
        if (face == null) return true;
        double fc = MathHelper.Clamp(Vector3D.Dot(drive, face.Value), -1, 1), fa = Math.Acos(fc);
        if (fa < FaceTol) return true;
        cmd.W = s.TurnAxis(drive, face.Value, fa) * s.TurnCmd(fa);
        return false;
    }
    /// <summary>How far a turn at the point may cut inside it: its clear, else its reach.</summary>
    public static double Cut(Wp w) { return w.Clear > 0 ? w.Clear : w.Arrive; }

    public const double StopReach = 500, ThroughReach = 2000, MinReach = 100;
    /// <summary>Through points that bend the path less than this (cosine of 25 degrees) are flown as a curve.</summary>
    public const double CurveCos = 0.906;

    /// <summary>Reads a flight list: top / burn / brake lines and GPS lines. False when it has no point.</summary>
    public static bool ReadList(string text, List<Wp> pts, out double top, out double burn, out double brake)
    {
        top = burn = brake = 0; double clear = 0;
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            Wp w;
            if (line.Length > 4 && line.Substring(0, 4).ToUpperInvariant() == "GPS:") { if (ReadPoint(line, out w)) pts.Add(w); continue; }
            int sp = line.IndexOfAny(new[] { ' ', '=', '\t' });
            if (sp < 1) continue;
            string k = line.Substring(0, sp).ToLowerInvariant(); double v = Num(line.Substring(sp + 1));
            if (k == "top") top = v; else if (k == "burn") burn = v; else if (k == "brake") brake = v; else if (k == "clear") clear = v;
        }
        if (pts.Count == 0) return false;
        for (int i = 0; i < pts.Count; i++)
        {
            var w2 = pts[i];
            if (clear > 0) w2.Clear = Math.Max(10, clear);
            // a capped leg is entered no faster than its cap
            if (i + 1 < pts.Count && pts[i + 1].Cap > 0 && w2.Kind != "stop") w2.Speed = w2.Speed > 0 ? Math.Min(w2.Speed, pts[i + 1].Cap) : pts[i + 1].Cap;
            pts[i] = w2;
        }
        var end = pts[pts.Count - 1];
        if (end.Kind != "stop") end.Arrive = Math.Min(end.Arrive, StopReach); // a through point that ends the list is a stop
        end.Kind = "target"; end.Speed = 0; end.Wait = 0; end.Hold = false;
        pts[pts.Count - 1] = end;
        return true;
    }

    // a number with its unit: "2000", "2km", "60 %", "1850 m/s"
    static double Num(string t)
    {
        t = t.Trim().TrimStart('=').Trim().ToLowerInvariant();
        int n = 0; while (n < t.Length && (char.IsDigit(t[n]) || t[n] == '.' || t[n] == '-')) n++;
        double v = D(t.Substring(0, n));
        return t.Substring(n).Trim().StartsWith("km") ? v * 1000 : v;
    }

    // a time: "60", "60s", "2m", "2min"
    static double Time(string t)
    {
        int n = 0; while (n < t.Length && (char.IsDigit(t[n]) || t[n] == '.')) n++;
        double v = D(t.Substring(0, n));
        return t.Substring(n).StartsWith("m") ? v * 60 : v;
    }

    /// <summary>One GPS line: GPS:[n] [stop | through [speed]] [within reach] [cap speed] [burn %] [brake %] [wait time] [face way] name:x:y:z:
    /// (cap, burn and brake: the leg to this point's own top speed and thrust shares)</summary>
    public static bool ReadPoint(string line, out Wp w)
    {
        w = new Wp { Kind = "stop", Name = "" };
        var f = line.Split(':');
        if (f.Length < 5) return false;
        double x, y, z; var inv = System.Globalization.CultureInfo.InvariantCulture; var num = System.Globalization.NumberStyles.Float;
        if (!double.TryParse(f[2].Trim(), num, inv, out x) || !double.TryParse(f[3].Trim(), num, inv, out y) || !double.TryParse(f[4].Trim(), num, inv, out z)) return false;
        w.Pos = new Vector3D(x, y, z);
        var t = f[1].Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        int i = 0, skip; double reach = 0;
        if (i < t.Length && int.TryParse(t[i], out skip)) i++; // the point's number
        if (i < t.Length && t[i].ToLowerInvariant() == "stop") i++;
        else if (i < t.Length && t[i].ToLowerInvariant() == "through")
        {
            w.Kind = "waypoint"; i++;
            if (i < t.Length && t[i].ToLowerInvariant() == "max") i++;
            else if (i < t.Length && t[i].Length > 0 && char.IsDigit(t[i][0])) { w.Speed = Math.Max(0, Num(t[i])); i++; }
        }
        bool timed = false;
        for (int n = 0; n < 6 && i + 1 < t.Length; n++)
        {
            string word = t[i].ToLowerInvariant(), val = t[i + 1].ToLowerInvariant();
            if (word == "within" && reach == 0) { reach = Num(t[i + 1]); i += 2; }
            else if (word == "wait" && !timed && val.Length > 0 && char.IsDigit(val[0])) { timed = true; w.Wait = Math.Max(0, Math.Min(3600, Time(val))); i += 2; }
            else if (word == "wait" && !timed && val == "go") { timed = true; w.Hold = true; i += 2; }
            else if (word == "face" && w.Face == null && (val == "next" || val == "ahead" || val == "back")) { w.Face = val; i += 2; }
            else if (word == "cap" && w.Cap == 0 && t[i + 1].Length > 0 && char.IsDigit(t[i + 1][0])) { w.Cap = Math.Max(0, Num(t[i + 1])); i += 2; }
            else if ((word == "burn" && w.Burn == 0 || word == "brake" && w.Brake == 0) && val.Length > 0 && char.IsDigit(val[0]))
            {
                double share = Math.Min(1, Math.Max(0.01, Num(val) / 100));
                if (word == "burn") w.Burn = share; else w.Brake = share;
                i += 2;
            }
            else break;
        }
        if (w.Kind != "stop") { w.Wait = 0; w.Hold = false; w.Face = null; } // only a stop waits or faces
        w.Arrive = Math.Max(MinReach, reach > 0 ? reach : w.Kind == "stop" ? StopReach : ThroughReach);
        w.Name = string.Join(" ", t, i, t.Length - i);
        if (w.Name == "") w.Name = "Point";
        return true;
    }

    /// <summary>Sorts the through points: one that bends the path only a little is part of a curve (flown aiming
    /// ahead along it), a sharper one is a corner (turned at). <paramref name="start"/>: where the ship is.
    /// Aiming ahead cuts inside the point, so it is only for a point where that stays within its cut (or one of an arc
    /// the planner drew): a 20 degree bend round Mercury between long legs was cut by 6 km, into the ground (2026-12-23).</summary>
    public static void Shape(List<Wp> pts, Vector3D start)
    {
        for (int i = 0; i < pts.Count - 1; i++)
        {
            var w = pts[i];
            if (w.Kind != "waypoint" && w.Kind != "curve") continue;
            var a = w.Pos - (i > 0 ? pts[i - 1].Pos : start); var b = pts[i + 1].Pos - w.Pos;
            double la = a.Length(), lb = b.Length();
            double cos = la > 1 && lb > 1 ? Vector3D.Dot(a, b) / (la * lb) : -1;
            bool within = Math.Min(la, lb) * Math.Sqrt(Math.Max(0, (1 - cos) / 2)) <= Cut(w); // the most aiming ahead can cut
            w.Kind = cos > CurveCos && (within || w.Name != null && w.Name.StartsWith("Arc to ")) ? "curve" : "waypoint";
            pts[i] = w;
        }
    }

    /// <summary>A text's check number, the same in every game session (Storage tells an unchanged list by it).</summary>
    public static string Sum(string text)
    {
        uint h = 2166136261;
        foreach (char ch in text) h = unchecked((h ^ ch) * 16777619);
        return h.ToString();
    }

    /// <summary>How near the pilot has to take the ship to point i for it to count: its reach, or a quarter of the
    /// shorter leg beside it up to 25 km (the route planner's own measure).</summary>
    static double HandReach(List<Wp> route, Vector3D start, int i)
    {
        double leg = Vector3D.Distance(i > 0 ? route[i - 1].Pos : start, route[i].Pos);
        if (i + 1 < route.Count) leg = Math.Min(leg, Vector3D.Distance(route[i].Pos, route[i + 1].Pos));
        return Math.Max(route[i].Arrive, Math.Min(25e3, leg / 4));
    }

    /// <summary>
    /// The pilot flew from q to p: the point the ship is on its way to now, from point idx. One is done once the ship
    /// has been inside its reach and left it, or came within HandReach and is twice as far off again (so a stop still
    /// being flown to isn't skipped). In order, and never past the last. near: the nearest it has been to point idx.
    /// </summary>
    public static int ByHand(List<Wp> route, Vector3D start, int idx, Vector3D q, Vector3D p, ref double near)
    {
        while (idx < route.Count - 1)
        {
            var w = route[idx]; var d = p - q; double l2 = d.LengthSquared(), dw = Vector3D.Distance(p, w.Pos);
            double t = l2 > 1e-6 ? MathHelper.Clamp(Vector3D.Dot(w.Pos - q, d) / l2, 0, 1) : 1;
            near = Math.Min(near, Vector3D.Distance(q + d * t, w.Pos));
            if (dw <= w.Arrive || !(near <= w.Arrive || near < HandReach(route, start, idx) && dw > near * 2)) break;
            idx++; near = double.MaxValue;
        }
        return idx;
    }

    /// <summary>How far p is from the line a to b; on: beside it, not off either end.</summary>
    static double OffLine(Vector3D a, Vector3D b, Vector3D p, out bool on)
    {
        var d = b - a; double l2 = d.LengthSquared(), t = l2 > 1 ? Vector3D.Dot(p - a, d) / l2 : 1;
        on = t >= 0 && t < 1;
        return Vector3D.Distance(p, a + d * MathHelper.Clamp(t, 0, 1));
    }

    /// <summary>
    /// The point to fly to from p, going by where the ship is: idx, or a later one when the ship is on a later leg
    /// (beside it, off it by less than a tenth of its length, and not at its end: a round trip ends where it
    /// starts). Under way (v) it has to be travelling along that leg and not along the one to idx; at rest it has to be
    /// well off the leg to idx. The nearest such leg, the earlier when two are alike. Never back.
    /// </summary>
    public static int Resync(List<Wp> route, Vector3D start, int idx, Vector3D p, Vector3D v)
    {
        if (idx >= route.Count - 1 || Vector3D.Distance(p, route[idx].Pos) < route[idx].Arrive) return idx;
        bool moving = v.Length() > 50, on;
        var a = idx > 0 ? route[idx - 1].Pos : start;
        double now = OffLine(a, route[idx].Pos, p, out on), best = double.MaxValue; int to = idx;
        if (on && now < Vector3D.Distance(a, route[idx].Pos) / 10 && (!moving || Along(v, a, route[idx].Pos))) return idx;
        for (int j = idx + 1; j < route.Count; j++)
        {
            Vector3D from = route[j - 1].Pos, end = route[j].Pos;
            double len = Vector3D.Distance(from, end), off = OffLine(from, end, p, out on);
            if (!on || off > len / 10 || Vector3D.Distance(p, end) < Math.Min(25e3, len / 20)) continue;
            if (moving ? !Along(v, from, end) : off > now / 2) continue;
            if (off < best - 1) { best = off; to = j; }
        }
        return to;
    }
    /// <summary>At rest within 5 km of a "wait go" stop: it was flown to by hand (docked there), so go flies on from it.</summary>
    public static bool AtHold(List<Wp> route, int idx, Vector3D p, Vector3D v)
    {
        return idx < route.Count - 1 && route[idx].Hold && v.Length() < 5 && Vector3D.Distance(p, route[idx].Pos) < Math.Max(5000, route[idx].Arrive);
    }
    static bool Along(Vector3D v, Vector3D a, Vector3D b) { return Vector3D.Dot(v, b - a) > 0.8 * v.Length() * Vector3D.Distance(a, b); }

    public struct Cmd
    {
        public Vector3D W;      // wanted world angular velocity (rad/s)
        public double Throttle; // 0..1 on the drives
        public int Idx;         // waypoint being flown to
        public bool Arrived;
        public double Dist, Remaining, SpeedNow, Eta;
        public bool Waiting;    // held at a stop: waiting out its time, or turning to face
        public bool Held;       // at rest at a "wait go" stop: hand back (Idx is the point after it)
        public double Quiet;    // coasting with nothing to do: seconds until the flip, a bend or the next point is due (0 = busy)
        public double Over;     // braking above the route's brake cap to make the stop: the share in use (0 = within the cap)
    }

    /// <summary>
    /// One guidance step. Wanted velocity = toward the waypoint at the most speed that still lets the ship flip and
    /// stop at the next stopping point (detour or target); pass points are flown by. The wanted acceleration
    /// (velocity error over 3 s, plus gravity) sets where the drives point and how hard they burn: no burn until
    /// they point within 15 degrees of it.
    /// </summary>
    public static Cmd Steer(Vector3D p, Vector3D v, Vector3D g, Vector3D drive, double aMax, List<Wp> route, int idx, double cap, Settings s)
    {
        return Steer(p, v, g, drive, aMax, 1, 1, route, idx, cap, s);
    }

    // aFull = the drives' whole acceleration; burnCap / brakeCap = the shares of it allowed when speeding up / slowing
    // down. Throttle comes out as a share of the whole thrust, never above the cap for what it's doing, but for a
    // stop the capped brake can't make (Cmd.Over).
    public const double OverAt = 1.03; // this far over the speed the capped brake can stop from, it brakes above the cap
    public static Cmd Steer(Vector3D p, Vector3D v, Vector3D g, Vector3D drive, double aFull, double burnCap, double brakeCap, List<Wp> route, int idx, double cap, Settings s)
    {
        double aMax = aFull * burnCap, aBrake = aFull * brakeCap;
        // planning share: every stop, bend and corner is planned on BrakeMargin of the thrust, so the rest is kept back
        // to catch up when the ship runs ahead of the plan (the throttle itself can still use all of it)
        double aPlan = aMax * s.BrakeMargin;
        var cmd = new Cmd { Idx = idx, SpeedNow = v.Length() };
        // move on from points reached or gone by
        while (cmd.Idx < route.Count - 1)
        {
            var w = route[cmd.Idx];
            double dw = Vector3D.Distance(p, w.Pos);
            var outDir = Vector3D.Normalize(route[cmd.Idx + 1].Pos - w.Pos);
            // gone by: past it toward the next point, and moving away from it (so not where you start, e.g. undocking)
            bool beyond = Vector3D.Dot(p - w.Pos, outDir) > 0 && Vector3D.Dot(p - w.Pos, v) > 0;
            bool through = w.Kind == "pass" || w.Kind == "curve";
            // a corner: start turning for the next leg early enough to swing the drives round and burn the
            // velocity change, centred on the point
            double lead = 0;
            if (Corner(w))
            {
                var prev = Before(route, cmd.Idx, p);
                double sh = SinHalf(prev, w.Pos, route[cmd.Idx + 1].Pos), sp = cmd.SpeedNow;
                // the turn is begun for the speed it is planned at, not a cruise speed still to be braked off (with a
                // brake cap above the burn cap the cruise speed's lead reached the ship mid-leg, and it cut the corner)
                // on the lower burn of the two legs it joins (a leg can have its own)
                double aT = aFull * Math.Min(w.Burn > 0 ? w.Burn : burnCap, route[cmd.Idx + 1].Burn > 0 ? route[cmd.Idx + 1].Burn : burnCap);
                double vT = TurnSpeed(prev, w.Pos, route[cmd.Idx + 1].Pos, aT * s.BrakeMargin, Cut(w), cap);
                if (w.Speed > 0) vT = Math.Min(vT, w.Speed);
                sp = Math.Min(sp, vT * 1.2);
                lead = sp * sp * sh / aT + sp * TurnLag(sh, s);
            }
            // a stop on the way is left only once the ship is at rest inside its reach, has waited there as long
            // as asked and faces the way asked
            if (w.Kind == "stop")
            {
                if (s.HoldIdx != cmd.Idx)
                {
                    if (!(dw < w.Arrive && cmd.SpeedNow < Math.Max(1, s.ArriveSpeed))) break;
                    if (w.Wait <= 0 && w.Face == null) { cmd.Idx++; if (w.Hold) { cmd.Held = true; return cmd; } continue; }
                    s.HoldIdx = cmd.Idx; s.HoldSince = s.Clock;
                }
                double held = s.Clock - s.HoldSince;
                bool set = Hold(ref cmd, v, drive, aFull, FaceDir(route, cmd.Idx), s);
                if (held >= w.Wait && (set || held >= w.Wait + FaceFor)) { s.HoldIdx = -1; cmd.Waiting = false; cmd.Idx++; if (w.Hold) { cmd.Held = true; cmd.Throttle = 0; cmd.W = Vector3D.Zero; return cmd; } continue; }
                cmd.Dist = dw; cmd.Remaining = dw;
                for (int i = cmd.Idx; i < route.Count - 1; i++) cmd.Remaining += Vector3D.Distance(route[i].Pos, route[i + 1].Pos);
                cmd.Quiet = set ? Math.Max(0, Math.Min(w.Wait - held, 5)) : 0;
                return cmd;
            }
            if (dw < w.Arrive || dw < lead || through && beyond || !through && beyond && dw < w.Arrive * 10) cmd.Idx++;
            else break;
        }
        var wp = route[cmd.Idx];
        if (wp.Cap > 0) cap = Math.Min(cap, wp.Cap); // "cap N": no faster than N on the way to this point
        var to = wp.Pos - p;
        double d = to.Length();
        var dir = d > 1e-3 ? to / d : Vector3D.Zero;
        cmd.Dist = d;

        // distance to the next point we must stop at, through pass points
        double stopDist = d; int k = cmd.Idx;
        while ((route[k].Kind == "pass" || route[k].Kind == "curve" || Corner(route[k])) && k < route.Count - 1) { stopDist += Vector3D.Distance(route[k].Pos, route[k + 1].Pos); k++; }
        var stopWp = route[k];
        // the leg's own thrust shares: its burn, and for the stop ahead the lowest brake of the legs up to it
        if (wp.Burn > 0) burnCap = wp.Burn;
        for (int j = cmd.Idx; j <= k; j++) if (route[j].Brake > 0) brakeCap = j == cmd.Idx ? route[j].Brake : Math.Min(brakeCap, route[j].Brake);
        aMax = aFull * burnCap; aBrake = aFull * brakeCap; aPlan = aMax * s.BrakeMargin;
        double remaining = stopDist;
        for (int i = k; i < route.Count - 1; i++) remaining += Vector3D.Distance(route[i].Pos, route[i + 1].Pos);
        cmd.Remaining = remaining;

        bool last = cmd.Idx == route.Count - 1;
        if (last && (s.HoldIdx == cmd.Idx || d < wp.Arrive && cmd.SpeedNow < s.ArriveSpeed))
        {
            // the last point faces the way asked before it hands back (the dampeners take the rest)
            var fd = FaceDir(route, cmd.Idx);
            if (fd == null) { cmd.Arrived = true; return cmd; }
            if (s.HoldIdx != cmd.Idx) { s.HoldIdx = cmd.Idx; s.HoldSince = s.Clock; }
            if (Hold(ref cmd, v, drive, aFull, fd, s) || s.Clock - s.HoldSince >= FaceFor) { s.HoldIdx = -1; cmd.Waiting = false; cmd.Throttle = 0; cmd.W = Vector3D.Zero; cmd.Arrived = true; }
            return cmd;
        }

        // speed we can still stop from: v*tFlip + v^2/(2a) = s
        double a = aBrake * s.BrakeMargin - Math.Max(0, Vector3D.Dot(g, dir));
        a = Math.Max(a, aBrake * 0.1);
        // speed across the line has to go too: braking it all at once takes |v| / a, and only the along share of the
        // thrust slows the ship toward the stop, so the stop is planned on that share (a route changed at speed left
        // 8 km/s across the line at 21 km/s on the 2026-11-19 Pallas approach, and it stopped 94 km past)
        double vIn = Math.Max(0, Vector3D.Dot(v, dir)), vAcross = Vector3D.Reject(v, dir).Length();
        double aStop = vIn > 1 && vAcross > 1 ? a * Math.Max(0.3, vIn / Math.Sqrt(vIn * vIn + vAcross * vAcross)) : a;
        // the time to turn the drives from where they point now to braking (against dir) and start the burn: a whole
        // flip plus FlipBuffer when facing ahead, next to nothing once already facing back. Kept at a whole flip
        // after the flip, it held the speed at about distance / flip time, so it crept in, losing the same share
        // of its speed every second (the 2026-11-18 17:50 Hygeia approach: 894 to 79 m/s over 5 minutes)
        double back = Math.Acos(Math.Max(-1, Math.Min(1, -Vector3D.Dot(drive, dir))));
        // before the flip, room for a short takeover too (Reserve: the pilot can hold the controls that long before it
        // pauses) so a few seconds by hand don't eat into the stop. The burn starts BurnLead s early at speed, fading
        // to nothing slow (a lead held to the end makes it creep in), so the stop needs a little less than the plan
        double early = s.BurnLead * Math.Min(1, cmd.SpeedNow / 1000);
        double tFull = Math.PI / s.FlipRate + 3 + s.FlipBuffer + s.Reserve + early;
        double tFlip = back / s.FlipRate + 2 + early + Math.Min(1, back / 0.5) * (1 + s.FlipBuffer + s.Reserve);
        double sAvail = Math.Max(0, stopDist - stopWp.Arrive * 0.4);
        double vStop = aStop * (-tFlip + Math.Sqrt(tFlip * tFlip + 2 * sAvail / aStop));
        double vFlipped = aStop * (-tFull + Math.Sqrt(tFull * tFull + 2 * sAvail / aStop)); // after turning round to face ahead
        double speed = Math.Min(cap, vStop);
        // how long a coast at this speed stays one: to the next point, to where the stop's flip is due
        double quiet = vIn > 1 ? Math.Min(d / cmd.SpeedNow, (sAvail - vIn * tFlip - vIn * vIn / (2 * aStop)) / vIn) : 0;
        // Faster than the capped brake can stop from (engaged at speed, or the route changed): brake above the cap,
        // as hard as the stop needs and no harder, and back under it once the speed is down to the plan. Kept to the
        // cap, a route engaged at 24.7 km/s 2,700 km from Deimos braked at 54%, and went 230 km past (2026-11-19).
        double brakeNow = brakeCap;
        if (brakeCap < 1 && vIn > vStop * OverAt && vIn > 100)
        {
            double room = sAvail - vIn * tFlip;
            double need = room > 1 ? vIn * vIn / (2 * room) / aStop : 1e9; // against the planned slowing
            if (need > 1) { brakeNow = Math.Min(1, brakeCap * need); cmd.Over = brakeNow; }
        }
        // a curved leg: no faster at each bend ahead than a sideways burn of TurnShare of the thrust can turn it
        // (v^2 / r), and slowing for one only as much as it needs (flip and brake only when it's a sharp one)
        double along2 = d;
        for (int j = cmd.Idx; j < k && j < cmd.Idx + 60; j++)
        {
            if (j > cmd.Idx) along2 += Vector3D.Distance(route[j - 1].Pos, route[j].Pos);
            bool corner = Corner(route[j]);
            if (route[j].Kind != "curve" && !corner) continue;
            var q = j > 0 ? route[j - 1].Pos : p;
            double vL, D = along2;
            if (corner) q = Before(route, j, p);
            if (corner)
            {
                // flip and burn: slow only enough to turn onto the next leg within the point's reach radius, by
                // the time the turn starts
                double sh = SinHalf(q, route[j].Pos, route[j + 1].Pos);
                vL = TurnSpeed(q, route[j].Pos, route[j + 1].Pos, aPlan, Cut(route[j]), cap);
                if (route[j].Speed > 0) vL = Math.Min(vL, route[j].Speed); // "through N": no faster than N there
                D = Math.Max(0, along2 - (vL * vL * sh / aMax + vL * TurnLag(sh, s)));
            }
            else
            {
                vL = Math.Sqrt(TurnShare * aPlan * Radius(q, route[j].Pos, route[j + 1].Pos));
                if (route[j].Speed > 0) vL = Math.Min(vL, route[j].Speed);
            }
            double allow = Math.Max(vL, a * (-tFlip + Math.Sqrt(tFlip * tFlip + (2 * D + vL * vL / a) / a)));
            speed = Math.Min(speed, allow);
            if (vIn > 1) quiet = Math.Min(quiet, (D - vIn * tFlip - Math.Max(0, vIn * vIn - vL * vL) / (2 * a)) / vIn); // to slowing or turning for it
        }
        if (wp.Kind == "pass" && cmd.SpeedNow > 1)
        {
            // short of time for the sideways move to the pass point: don't speed up or brake, put all thrust sideways
            double lat = Vector3D.Reject(to, v / cmd.SpeedNow).Length();
            double tNeed = Math.Sqrt(2 * lat / (aPlan * 0.7)) + Math.PI / 2 / s.FlipRate + 2;
            double along = Math.Max(1, Vector3D.Dot(v, dir));
            if (d / along < tNeed * 1.5) speed = Math.Min(speed, along);
        }
        if (stopWp.Kind != "pass" && stopWp.Kind != "curve" && stopDist < stopWp.Arrive * 0.4) speed = 0;
        // on a curve: aim at a point some seconds ahead along it, not at the next point (aiming at a point close by
        // swings the heading as it's reached, and jumps it when the next one takes over)
        var aimDir = wp.Kind == "curve" ? LookAhead(route, cmd.Idx, k, p, Math.Max(cmd.SpeedNow * LookTime, wp.Arrive * 4)) : dir;
        double vAlong = Vector3D.Dot(v, aimDir), speedSet = speed;
        // cruising at the cap: anywhere in the buffer round it is at speed (no chasing it, no flip to shed a few m/s)
        if (speed >= cap * 0.999 && vAlong > cap * (1 - s.SpeedBuffer) && vAlong < cap * (1 + s.SpeedBuffer)) speedSet = vAlong;
        // facing back (braking) and slower than the plan, as when Flip and Burn drops the speed to the game's own
        // limit near a stop: turn round to speed up only if that saves more time than the two flips it costs
        // (round and back again to brake), else coast on at this speed and brake when the plan comes down to it
        else if (speed > vAlong && vAlong > 1 && Vector3D.Dot(drive, aimDir) < 0)
        {
            // Flip and Burn won't go over the game's own top speed (PhysMax) within 5 km of a station or any other
            // static grid, and a stop at a station is 3 km short of it: near a stop, that's as fast as it can go
            // once turned round, the plan holds a whole flip back again: no faster than vFlipped
            double lim = Math.Min(speed, vFlipped);
            if (s.PhysMax > 1 && stopDist < FbZone) lim = Math.Min(lim, s.PhysMax);
            bool atLimit = s.PhysMax > 1 && stopDist < FbZone && vAlong > s.PhysMax * 0.85;
            double flip = Math.PI / s.FlipRate + 3;
            // coasting on, then braking at the end, against two flips (coasting through them) and a burn up and back
            double tSlow = stopDist / vAlong + vAlong / (2 * a);
            double D2 = Math.Max(0, stopDist - vAlong * 2 * flip);
            double vp = Math.Min(lim, Math.Sqrt((2 * aPlan * a * D2 + a * vAlong * vAlong) / (aPlan + a)));
            double tFast = 2 * flip + (vp > vAlong
                ? (vp - vAlong) / aPlan + vp / a + Math.Max(0, D2 - (vp * vp - vAlong * vAlong) / (2 * aPlan) - vp * vp / (2 * a)) / vp
                : D2 / vAlong + vAlong / a);
            // worth it only for a clear gain (the flip times are estimates); already near the game's top speed inside
            // the zone, never (the 2026-11-18 17:25 approach turned round at 86 m/s for the last few m/s)
            if (atLimit || vFlipped < vAlong * 1.2 || tFast > tSlow - Math.Max(10, tSlow * 0.2)) speedSet = vAlong;
        }
        var vWant = aimDir * speedSet;
        var acc = (vWant - v) / 3.0 - g;
        double am = acc.Length();

        // where the drives should point: along acc; hold still when there's nothing to do. Fast, small errors
        // (under 0.4 % of the speed) are left until they grow, and a correction runs on until it's a third of that
        bool braking = cmd.SpeedNow > 1 && Vector3D.Dot(acc, v) < 0;
        double capNow = braking ? brakeNow : burnCap;
        double band = Math.Max(aFull * capNow * 0.01, cmd.SpeedNow * 0.004 / 3.0) * (s.Burning ? 0.33 : 1);
        if (am < band) { cmd.W = Vector3D.Zero; cmd.Throttle = 0; s.Burning = false; cmd.Quiet = Math.Max(0, quiet); }
        else
        {
            s.Burning = true;
            var want = acc / am;
            double cos = MathHelper.Clamp(Vector3D.Dot(drive, want), -1, 1), angle = Math.Acos(cos);
            cmd.W = s.TurnAxis(drive, want, angle) * s.TurnCmd(angle);
            // burn while the drives swing onto a new direction, fading out by about 35 degrees off: cutting at 15 lost
            // 12 s of braking at 21 km/s as the push swung from sideways to back (2026-11-19 Pallas, 94 km over)
            double aim = angle < 0.05 ? 1 : angle < AimFade ? (AimFade - angle) / (AimFade - 0.05) : 0;
            cmd.Throttle = MathHelper.Clamp(am / aFull, 0, capNow) * aim * Math.Max(0, cos);
        }

        // ETA: this stretch from the present speed, the rest from rest
        double u = Math.Max(0, Vector3D.Dot(v, dir)), eta = 0;
        double stopping = u * u / (2 * a);
        eta += u > 1 && stopDist > stopping ? (stopDist - stopping) / Math.Max(u, Math.Min(cap, vStop)) + u / a : Trapezoid(stopDist, aMax * s.BrakeMargin, a, cap);
        for (int i = k; i < route.Count - 1; i++) eta += Trapezoid(Vector3D.Distance(route[i].Pos, route[i + 1].Pos), aMax * s.BrakeMargin, a, cap) + tFlip;
        cmd.Eta = eta;
        return cmd;
    }

    /// <summary>
    /// Hotbar turns. prograde / retrograde: point the drives' push along / against the velocity and hold (no thrust).
    /// brake: push to cancel the velocity in about a second, plus hold against gravity (so in space it points straight
    /// retrograde, and near a planet it doesn't settle into a fall at g m/s): full thrust once lined up, easing off over
    /// the last second's worth of speed so it doesn't overshoot; Arrived under 2 m/s (the dampeners take the rest).
    /// A hold reports Arrived only if there's no travel direction at the start (under 1 m/s); later it keeps its
    /// attitude below that.
    /// </summary>
    public static Cmd Face(string mode, Vector3D v, Vector3D g, Vector3D drive, double aFull, Settings s)
    {
        var cmd = new Cmd { SpeedNow = v.Length() };
        bool brake = mode == "brake";
        aFull = Math.Max(aFull, 0.01);
        if (brake ? cmd.SpeedNow < 2 : cmd.SpeedNow < 1) { cmd.Arrived = brake || !s.Holding; return cmd; }
        s.Holding = true;
        var want = (mode == "prograde" ? v : -v) / cmd.SpeedNow;
        var acc = -v - g; // brake: lose the speed in about 1 s and hold against gravity
        if (brake) want = Vector3D.Normalize(acc);
        double cos = MathHelper.Clamp(Vector3D.Dot(drive, want), -1, 1), angle = Math.Acos(cos);
        cmd.W = angle < 0.002 ? Vector3D.Zero : s.TurnAxis(drive, want, angle) * s.TurnCmd(angle);
        if (brake)
        {
            double aim = angle < 0.05 ? 1 : angle < 0.26 ? (0.26 - angle) / 0.21 : 0;
            cmd.Throttle = MathHelper.Clamp(acc.Length() / aFull, 0, 1) * aim * Math.Max(0, cos);
            cmd.Remaining = cmd.SpeedNow * cmd.SpeedNow / (2 * aFull);
            cmd.Eta = cmd.SpeedNow / aFull + angle / s.FlipRate;
        }
        return cmd;
    }

    /// <summary>
    /// approach: one guidance step toward a ship at tp drifting at tv, to stop keep metres from its centre on the side
    /// the ship comes from. It is Steer flown in the target's own frame (the velocity against the target's), so the
    /// flip and the braking burn end at rest beside it, whatever it drifts at. Arrived within the reach of that
    /// point and under ApproachSpeed against the target: slow enough to hand back without drifting into it.
    /// SpeedNow is the closing speed. one: a list kept by the caller for the single point.
    /// </summary>
    public static Cmd Approach(Vector3D p, Vector3D v, Vector3D g, Vector3D drive, double aFull, Vector3D tp, Vector3D tv, double keep, double cap, List<Wp> one, Settings s)
    {
        var off = p - tp; double d = off.Length();
        var dir = d > 1 ? off / d : -drive;
        // Steer plans its stop 0.4 of the reach short of the point and runs on a few tens of metres past that plan
        // as it sheds the last of its speed: with the point at keep, it ends within about 50 m of keep either way
        one.Clear();
        one.Add(new Wp { Pos = tp + dir * keep, Arrive = ApproachReach, Kind = "target", Name = "" });
        s.ArriveSpeed = ApproachSpeed;
        var cmd = Steer(p, v - tv, g, drive, aFull, 1, 1, one, 0, Math.Max(100, cap - tv.Length()), s);
        s.ArriveSpeed = 10;
        return cmd;
    }
    public const double ApproachReach = 100, ApproachSpeed = 1;

    /// <summary>
    /// match: keep station on a ship at tp moving at tv, in a band of ranges from near (from its centre) to near +
    /// 2 x MatchBand. It is Approach to the middle of the band, never done: once at rest against the ship there
    /// (Keeping) the drives rest, until the range is out of the band or the speed against the ship passes MatchLoose,
    /// and then it flies to the middle again. Never Arrived. SpeedNow is the speed against the ship.
    /// </summary>
    public static Cmd Match(Vector3D p, Vector3D v, Vector3D g, Vector3D drive, double aFull, Vector3D tp, Vector3D tv, double near, double cap, List<Wp> one, Settings s)
    {
        double mid = near + MatchBand, range = Vector3D.Distance(p, tp), rel = (v - tv).Length();
        // the near edge is a floor: it corrects while there is still room to turn and burn before reaching it
        // (50 m and half a minute of the closing speed)
        double closing = range > 1 ? Vector3D.Dot(v - tv, (tp - p) / range) : 0;
        if (s.Keeping && (range - mid > MatchBand || range - near < 50 + Math.Max(0, closing) * 30 || rel > MatchLoose)) s.Keeping = false;
        if (!s.Keeping)
        {
            var cmd = Approach(p, v, g, drive, aFull, tp, tv, mid, cap, one, s);
            if (!cmd.Arrived) return cmd;
            s.Keeping = true; s.Burning = false;
        }
        return new Cmd { SpeedNow = rel, Dist = range, Remaining = Math.Abs(range - mid) };
    }
    public const double MatchBand = 300, MatchLoose = 3;


    /// <summary>Seconds ahead along a curve the ship aims.</summary>
    public const double LookTime = 15;
    /// <summary>The drives' angle off the wanted push (rad) where the throttle has faded to nothing.</summary>
    public const double AimFade = 0.6;

    /// <summary>
    /// The direction to a point L metres ahead along the route from the ship's place on the leg to route[idx], no
    /// further than route[stop] (the next point it must stop or turn at).
    /// </summary>
    static Vector3D LookAhead(List<Wp> route, int idx, int stop, Vector3D p, double L)
    {
        var a = idx > 0 ? route[idx - 1].Pos : p;
        var b = route[idx].Pos;
        var seg = b - a; double len = seg.Length();
        double s0 = len > 1 ? MathHelper.Clamp(Vector3D.Dot(p - a, seg / len), 0, len) : len;
        var look = b; double left = L - (len - s0);
        if (left <= 0) look = a + seg / Math.Max(len, 1e-9) * (s0 + L);
        else
        {
            for (int j = idx; j < stop && left > 0; j++)
            {
                var u = route[j + 1].Pos - route[j].Pos; double ul = u.Length();
                if (ul >= left) { look = route[j].Pos + u / ul * left; left = 0; }
                else { left -= ul; look = route[j + 1].Pos; }
            }
        }
        var to = look - p;
        return to.LengthSquared() > 1 ? Vector3D.Normalize(to) : Vector3D.Normalize(b - p + new Vector3D(1e-9, 0, 0));
    }

    /// <summary>A detour or waypoint: flown as a turn onto the next leg (the last point is the stop).</summary>
    static bool Corner(Wp w) { return w.Kind == "detour" || w.Kind == "waypoint"; }

    /// <summary>
    /// The point before route[j]: the one before it, or for the first, a point back toward the ship as far out as the
    /// next (so the turn's room doesn't shrink as the ship closes in).
    /// </summary>
    static Vector3D Before(List<Wp> route, int j, Vector3D p)
    {
        if (j > 0) return route[j - 1].Pos;
        var w = route[j].Pos; var back = p - w;
        double far = j + 1 < route.Count ? Vector3D.Distance(w, route[j + 1].Pos) : 1;
        return back.LengthSquared() < 1 ? p : w + Vector3D.Normalize(back) * Math.Max(back.Length(), far);
    }

    /// <summary>sin of half the turn at b, going a → b → c.</summary>
    public static double SinHalf(Vector3D a, Vector3D b, Vector3D c)
    {
        var u = b - a; var w = c - b;
        if (u.LengthSquared() < 1e-6 || w.LengthSquared() < 1e-6) return 1;
        return Math.Sqrt(Math.Max(0, (1 - Vector3D.Dot(Vector3D.Normalize(u), Vector3D.Normalize(w))) / 2));
    }

    /// <summary>
    /// The fastest a turn at b can be flown: burning the velocity change at full thrust cuts the corner by
    /// v^2 sin^2(t/2) / 2a, kept within tol (the point's reach radius), and starts v^2 sin(t/2) / a before the point,
    /// kept within half the shorter leg.
    /// </summary>
    public static double TurnSpeed(Vector3D a, Vector3D b, Vector3D c, double acc, double tol, double cap)
    {
        if (acc <= 0) return 0;
        double sh = SinHalf(a, b, c);
        if (sh < 1e-6) return cap;
        double room = Math.Min(Vector3D.Distance(a, b), Vector3D.Distance(b, c)) / 2;
        return Math.Min(cap, Math.Min(Math.Sqrt(2 * acc * tol) / sh, Math.Sqrt(acc * room / sh)));
    }

    /// <summary>Seconds to swing the drives from braking to the turn's push, plus a second.</summary>
    static double TurnLag(double sh, Settings s) { return (Math.PI / 2 - Math.Asin(Math.Min(1, sh))) / s.FlipRate + 1; }

    /// <summary>Share of the thrust a bend may take sideways .</summary>
    public const double TurnShare = 0.6;
    // within this far of a stop (Flip and Burn's 5 km round a static grid + the 3 km a station stop is short of it)
    // the ship can't go over the game's own top speed
    public const double FbZone = 8000;

    /// <summary>Radius of the circle through three points (very large when they're in a line).</summary>
    public static double Radius(Vector3D a, Vector3D b, Vector3D c)
    {
        var u = b - a; var w = c - b;
        double cross = Vector3D.Cross(u, w).Length();
        return cross < 1e-9 * Math.Max(1, u.Length() * w.Length()) ? 1e12 : u.Length() * w.Length() * (c - a).Length() / (2 * cross);
    }

    // time to go dist from rest to rest: speed up at a, slow down at b, no faster than vmax
    static double Trapezoid(double dist, double a, double b, double vmax)
    {
        if (a <= 0 || b <= 0) return 0;
        double vp = Math.Sqrt(2 * dist * a * b / (a + b));
        return vp <= vmax ? vp / a + vp / b : dist / vmax + vmax / (2 * a) + vmax / (2 * b);
    }

    /// <summary>
    /// True speed: above the vanilla limit Flip and Burn moves the grid itself (physics velocity stays capped), so it
    /// comes from position over the last ~2 s; below it, from physics.
    /// </summary>
    public static string Litres(double l) { return l >= 1000 ? (l / 1000).ToString("0.0") + " kL" : l.ToString("0") + " L"; }
    public static string Kms(double v) { return v >= 1000 ? (v / 1000).ToString("0.0") + " km/s" : v.ToString("0") + " m/s"; }

    /// <summary>
    /// What the drives burn, learned in flight: the litres the tanks lose against the seconds of full thrust flown
    /// (Burnt each run, Low every couple of seconds with the tanks' litres). A m/s of speed costs Rate / aFull litres,
    /// so stopping from v takes v / aFull * Rate. Low: the tanks hold no more than that and Reserve over.
    /// </summary>
    public class WaterMeter
    {
        /// <summary>Kept over what the stop needs (the flip burns nothing, but the stop is never exact).</summary>
        public const double Reserve = 1.1;
        /// <summary>Seconds of full thrust, and litres, seen before the rate is trusted.</summary>
        public const double MinSeconds = 5, MinLitres = 1;
        /// <summary>Slower than this (m/s) it never brakes for water: the dampeners can stop that.</summary>
        public const double MinSpeed = 100;
        double last = -1, pending, secs, used;
        /// <summary>Litres a second at full thrust (0 = not known yet).</summary>
        public double Rate { get { return secs >= MinSeconds && used >= MinLitres ? used / secs : 0; } }
        public void Reset() { last = -1; pending = secs = used = 0; }
        /// <summary>The drives ran at this throttle (0..1) for dt seconds.</summary>
        public void Burnt(double throttle, double dt) { if (throttle > 0 && dt > 0 && dt < 5) pending += throttle * dt; }
        /// <summary>The tanks hold this now; whether that is down to what stopping from speed burns.</summary>
        public bool Low(double litres, double speed, double aFull)
        {
            // tanks filled since (docked, or a transfer): that stretch says nothing about the drives
            if (last >= 0 && litres <= last) { secs += pending; used += last - litres; }
            pending = 0; last = litres;
            double rate = Rate;
            if (rate <= 0 || aFull <= 0 || speed < MinSpeed) return false;
            return litres <= speed / aFull * rate * Reserve;
        }
    }

    public class VelocityEstimator
    {
        readonly List<Vector3D> pos = new List<Vector3D>();
        readonly List<double> at = new List<double>();
        public void Reset() { pos.Clear(); at.Clear(); }
        /// <summary>Really slower than limit: the game's own speed says so, and how far the ship moved since the last run
        /// bears it out (Flip and Burn moves a ship faster than the game's speed shows). Update's speed is an average
        /// over 2 s, well behind on a ship that brakes hard.</summary>
        public bool Under(double limit, Vector3D physics)
        {
            double sp = physics.Length(); int n = at.Count;
            if (sp >= limit) return false;
            if (sp < 50) return true;
            double dt = n > 1 ? at[n - 1] - at[n - 2] : 0;
            return dt > 0.01 && (pos[n - 1] - pos[n - 2]).Length() / dt < limit * 1.25;
        }
        public Vector3D Update(Vector3D p, Vector3D physics, double t)
        {
            pos.Add(p); at.Add(t);
            // (the next one must span 0.4 s too: runs 1.7 s apart on a coast, then 0.17 s)
            while (at.Count > 2 && t - at[0] > 2.0 && t - at[1] >= 0.4) { pos.RemoveAt(0); at.RemoveAt(0); }
            double dt = t - at[0];
            if (physics.Length() < 90 || dt < 0.4) return physics;
            var fromPos = (p - pos[0]) / dt;
            return fromPos.Length() > physics.Length() ? fromPos : physics;
        }
    }

    public static double D(string s) { double d; return double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out d) ? d : 0; }
    public static string Km(double m) { return m < 10000 ? m.ToString("0") + " m" : (m / 1000).ToString("#,0") + " km"; }
    public static string Speed(double ms) { return ms < 1000 ? ms.ToString("0") + " m/s" : (ms / 1000).ToString("0.0") + " km/s"; }
}
