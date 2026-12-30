// Protogen Systems - Route Autopilot v1 - flies a flight list you put in this block's Custom Data.
// This is the short form for pasting into the block (the game's editor takes 100,000 characters).
// Instructions: the Steam Workshop page, or the full script with comments, "Protogen Systems - Route Autopilot.cs",
// at github.com/DrummDrumm/SDX2-Route-Planner (PB Autopilot folder). Quick start: put a flight list in this
// block's Custom Data under its Flight List tag and run the block with the argument  go
static string ListHeader = "[Flight List]", ConfigHeader = "[SDX2 Autopilot Config]", LogHeader = "[SDX2 Turn Log]";
static string StatusHeader = "[Status]";
const string ListEnd = " Flight List]", ConfigEnd = " Config]", LogEnd = " Log]", StatusEnd = " Status]";
string tagName;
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
readonly List<IMyGasTank> tanks = new List<IMyGasTank>();
readonly Nav.WaterMeter water = new Nav.WaterMeter();
double waterAt, flownAt; float lastThr;
readonly Nav.Settings settings = new Nav.Settings();
string target = "", lastCd, state = "idle", msg = "", lastStatus, listSig = "";
bool wasOver, lowWater = true, wipeOnArrival;
double wipeOnDamage; // share of the blocks lost that wipes the list, % (0 = off)
readonly List<IMyTerminalBlock> hull = new List<IMyTerminalBlock>();
int hullAt, hullLost;
bool wipeOnDrives, hullListed; // WipeOnDrivesLost; the lists below and above are made for this flight list
readonly List<IMyThrust> mains = new List<IMyThrust>();
int idx, runs;
Vector3D legStart, handPos; double handAt = -1, near = double.MaxValue; int nearIdx = -1;
bool done; // the list was flown to its end: the next go flies it again from its first point
double time, routeMax = 50000, startedAt, thrustCap = 1, brakeCap = 1;
const double DampenBelow = 50;
const double BrakeTo = 200;
int turnTicks; // runs in a row with turn input (a lone mouse jump, as when a menu opens, isn't a takeover)
double handStart = -1, lastInput, takeoverAfter = 2, noDrv = -1;
const double InputGap = 0.5; // s without input that still counts as one go (between key taps)
bool flying;
bool throttling; // hotbar throttle: the drives' thrust follows the recommended burn, the pilot steers
float thrSet = -1; // the override last set by the throttle (0..1)
string driveGroup = "";
bool paused; // a route the pilot took over from: let go, but held until manual control is confirmed (or it resumes)
string mode = "route"; // what Fly() does: route | prograde | retrograde | brake | approach | match
Func<long, int, MyDetectedEntityInfo> wcFocus;
long apId; Vector3D apPos, apVel; double apSeen, apKeep, apRadius; string apName = ""; bool apLost;
readonly Nav.VelocityEstimator apTrack = new Nav.VelocityEstimator();
readonly List<Nav.Wp> apRoute = new List<Nav.Wp>();
const double ApproachTo = 500; // m clear of the ship's hull, when the argument gives no distance
const double MatchFloor = 3500; // match: never nearer than this clear of the ship's hull
bool apKeeping; // match: matched and inside the band (drives resting)
Nav.Cmd last;
readonly List<string> turnLog = new List<string>();
bool logOn;
int logRuns;
public Program()
{
Tags();
bool inLog = false;
foreach (var raw in Me.CustomData.Split('\n'))
{
var line = raw.Trim();
if (line.StartsWith("[")) { inLog = line == LogHeader; continue; }
if (inLog && line.Length > 0) turnLog.Add(line);
}
while (turnLog.Count > LogLines) turnLog.RemoveAt(0);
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
if (time - statusAt >= 1.6 || lastStatus == null) { statusAt = time; WriteStatus(); }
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
bool Blocks()
{
foreach (var t in drives) if (t.ThrustOverridePercentage > 0) t.ThrustOverridePercentage = 0f;
controllers.Clear(); gyros.Clear(); thrusters.Clear(); drives.Clear(); tanks.Clear();
GridTerminalSystem.GetBlocksOfType(tanks, b => b.IsSameConstructAs(Me) && b.IsFunctional && (b.BlockDefinition.SubtypeId.Contains("Water") || b.BlockDefinition.SubtypeId.Contains("Hydrogen")));
GridTerminalSystem.GetBlocksOfType(controllers, b => b.IsSameConstructAs(Me) && b.IsFunctional && b.CanControlShip);
GridTerminalSystem.GetBlocksOfType(gyros, b => b.IsSameConstructAs(Me) && b.IsFunctional);
GridTerminalSystem.GetBlocksOfType(thrusters, b => b.IsSameConstructAs(Me) && b.IsFunctional);
if (driveGroup.Length > 0)
{
var grp = GridTerminalSystem.GetBlockGroupWithName(driveGroup);
if (grp == null) { msg = "No block group named " + driveGroup + " (DriveGroup)"; return false; }
var inGroup = new List<IMyThrust>();
grp.GetBlocksOfType(inGroup, b => b.IsSameConstructAs(Me) && b.IsFunctional);
if (inGroup.Count == 0) { msg = "No working thrusters in the group " + driveGroup; return false; }
thrusters.Clear(); thrusters.AddRange(inGroup);
}
if (controllers.Count == 0) { msg = "No cockpit or remote control"; return false; }
if (gyros.Count == 0) { msg = "No gyros"; return false; }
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
foreach (var t in thrusters)
if (t.Orientation.Forward == best && (!anyDrive || t.BlockDefinition.SubtypeId.StartsWith("sdx_drive"))) drives.Add(t);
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
input |= turnTicks >= 2 || turning && (handStart >= 0 || Runtime.UpdateFrequency == UpdateFrequency.Update100);
}
else turnTicks = 0;
bool damp = c.DampenersOverride && time - startedAt > 0.5 && mode != "prograde" && mode != "retrograde";
if (input && mode != "route") { turnTicks = 0; Release("override", "Pilot took the controls", false); return; }
if (damp && mode != "route") { Release("override", "Dampeners switched on: pilot has the controls", false); return; }
if (damp || input && takeoverAfter <= 0) { turnTicks = 0; TakeOver(damp ? "Dampeners switched on: pilot has the controls" : "Pilot took the controls"); return; }
if (input || damp || handStart >= 0) Pace(false);
if (input || damp)
{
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
if (noDrv < 0) noDrv = time;
if (time - noDrv < 20) { Blocks(); msg = "Waiting for the drives"; return; }
Release("error", "No working drives", true); return;
}
noDrv = -1;
double aFull = thrust / mass; // the flight list's caps are shares of this (burn, brake)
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
if (last.W.Length() >= 0.59 && !settings.Kicking)
settings.Observed = Math.Max(settings.Observed, c.GetShipVelocities().AngularVelocity.Length());
settings.AxisUp = drives[0].WorldMatrix.Up; settings.AxisLeft = drives[0].WorldMatrix.Left;
settings.Learn(last.W, c.GetShipVelocities().AngularVelocity, time);
if (mode == "approach" || mode == "match")
{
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
bool still = apVel.Length() < 2;
Release("arrived", (Vector3D.Distance(p, tp) - apRadius).ToString("0") + " m from " + apName
+ (still ? ": dampeners on" : ", matched to its " + Nav.Speed(apVel.Length()) + " drift: dampeners off"), still);
return;
}
}
else if (mode != "route")
{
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
bool over = last.Over > 0;
if (over)
{
string m = last.Over > 0.995 ? "Too fast to stop in time: braking at 100%, will overshoot" : "Braking at " + Math.Ceiling(last.Over * 20) * 5 + "%: over the " + (brakeCap * 100).ToString("0") + "% cap to make the stop";
if (m != msg) { if (!wasOver || m.StartsWith("Too") != msg.StartsWith("Too")) Log("over cap: " + m + " at " + v.Length().ToString("0") + " m/s", true); msg = m; }
}
else if (wasOver) { msg = idx < route.Count ? Heading(route[idx]) : ""; Log("back within the brake cap at " + v.Length().ToString("0") + " m/s", true); }
wasOver = over;
}
last.W = settings.Unstick(last.W, c.GetShipVelocities().AngularVelocity, drive, drives[0].WorldMatrix.Up);
if (settings.Stuck == 15) { msg = "Not turning: gyros too weak for Flip and Burn's turn clamp. Add gyros, or turn it by hand"; Log(msg, true); }
if (settings.Kicking && settings.Stuck == 3) Log("stuck: asked " + last.W.Length().ToString("0.00") + " rad/s, not turning; kick " + "RUL"[settings.Kicks % 3], true);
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
Pace(mode == "route" && thr == 0 && last.W == Vector3D.Zero && !settings.Kicking
&& last.Quiet > CoastQuiet && g.LengthSquared() < 1e-6);
}
const double CoastQuiet = 30; // s: back to Update10 this long before the flip, a bend or the next point
void Pace(bool slow)
{
var f = slow ? UpdateFrequency.Update100 : UpdateFrequency.Update10;
if (Runtime.UpdateFrequency == f) return;
Runtime.UpdateFrequency = f;
Log(slow ? "coast: Update100, " + last.Quiet.ToString("0") + " s clear" : "coast over: Update10", false);
}
const int LogLines = 100, LogEvery = 18; // 18 runs at Update10 = 3 s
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
const double GroundClear = 1500;
string Heading(Nav.Wp w) { return w.Kind == "curve" ? w.Name : "Flying to " + w.Name; }
void TakeOver(string why)
{
if (mode != "route") { Release("override", why, false); return; }
Release("manual", why, false);
paused = true;
Save();
}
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
while (idx < route.Count - 1)
{
var w = route[idx];
if (w.Hold && Vector3D.Distance(p, w.Pos) < 5000) break; // left when it hands back there
bool near = Vector3D.Distance(p, w.Pos) < Math.Max(w.Arrive, 1000);
bool past = idx > 0 && Vector3D.Dot(p - w.Pos, w.Pos - route[idx - 1].Pos) > 0;
if (!near && !past) break;
idx++;
}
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
double need = dist > 1 && closing > end ? (closing * closing - end * end) / (2 * dist) : 0;
share = need / aFull;
m = share > 1 ? "Brake 100%: overshoots even at full thrust" : need <= 0 ? "Nothing to brake" : "Brake " + Math.Ceiling(share * 100).ToString("0") + "% stops you on " + at.Name;
}
else if (dist > 1 && Vector3D.Dot(push, Vector3D.Normalize(route[idx].Pos - p)) > ThrottleCone)
{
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
static bool Lost(IMyTerminalBlock b, IMyCubeGrid grid) { return b.Closed || !b.IsFunctional || b.CubeGrid != grid; }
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
void Put(string cd)
{
bool seen = Me.CustomData == lastCd;
Me.CustomData = cd;
if (seen) lastCd = Me.CustomData;
}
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
public static class Nav
{
public class Settings
{
public double TurnRate = 3, BrakeMargin = 0.8, MaxSpeed;
public double SpeedBuffer = 0.03;
public double FlipBuffer = 10; // s added to the planned flip time at each stop (flip and brake a little sooner)
public double BurnLead = 2, Reserve = 5;
public double PhysMax;
public bool Burning;    // correcting now (the dead band is narrower until it's done, so it doesn't stutter)
public double Observed; // fastest turn seen while asking for 0.6 rad/s or more (0 = not yet; flips are planned at 0.6 until then)
public bool Holding;    // a hotbar turn has had a direction to hold
public double Clock, HoldSince; public int HoldIdx = -1;
public double ArriveSpeed = 10; // m/s: inside the last point's reach and under this, it has arrived
public bool Keeping;    // match: matched and inside the band, the drives resting
public const double FbDamping = 0.5;
public double FlipRate
{
get
{
double r = Math.Min(TurnRate, Observed > 0.02 ? Observed : 0.6);
return Math.Min(r, TurnAccel / FbDamping);
}
}
public int Stuck, Kicks;
public bool Kicking;    // this run's turn is a kick (not learnt from: it's another axis)
public const double KickFrom = 0.1; // rad/s asked: below this, no kicks
public Vector3D Unstick(Vector3D w, Vector3D wNow, Vector3D roll, Vector3D up)
{
bool still = Math.Abs(wNow.X) < 0.0015 && Math.Abs(wNow.Y) < 0.0015 && Math.Abs(wNow.Z) < 0.0015;
Kicking = false;
if (!still || w.Length() < KickFrom) { Stuck = 0; return w; }
if (++Stuck < 3) return w;
if (Stuck > 3 && Stuck % 2 == 1) Kicks++;
Kicking = true;
int k = Kicks % 3;
var axis = k == 0 ? roll : k == 1 ? up : Vector3D.Cross(roll, up);
return Vector3D.Normalize(axis) * 0.6;
}
public double Accel;
public double TurnAccel { get { return Accel > 0 ? Accel : 0.15; } }
Vector3D wPrev; double tPrev = -1;
static double Fold(double was, double seen)
{
seen = Math.Min(5, seen);
if (was <= 0) return seen;
return seen > was * 3 ? was + (seen - was) / 3 : Math.Max(was, seen);
}
public void Learn(Vector3D asked, Vector3D wNow, double time)
{
if (Kicking) { tPrev = -1; return; }
double dt = time - tPrev;
if (tPrev >= 0 && dt > 0.05 && dt < 1 && (asked - wPrev).Length() > 0.1
&& asked.Length() > wPrev.Length() && Vector3D.Dot(asked, wPrev) >= 0)
{
var ask = Vector3D.Normalize(asked - wPrev);
double seen = Vector3D.Dot(wNow - wPrev, ask) / dt;
if (seen > 0.01)
{
Accel = Fold(Accel, seen);
if (Math.Abs(Vector3D.Dot(ask, AxisUp)) > 0.9) AccelUp = Fold(AccelUp, seen);
else if (Math.Abs(Vector3D.Dot(ask, AxisLeft)) > 0.9) AccelLeft = Fold(AccelLeft, seen);
}
}
wPrev = wNow; tPrev = time;
}
public Vector3D AxisUp, AxisLeft;
public double AccelUp, AccelLeft, SizeFwd, SizeUp, SizeLeft;
const double FlipFrom = 2.7; // rad (155 deg): past this the turn is a flip and takes the faster axis
public int FastAxis()
{
if (AccelUp > 0 && AccelLeft > 0) return AccelUp > AccelLeft * 1.1 ? 1 : AccelLeft > AccelUp * 1.1 ? -1 : 0;
double iUp = SizeFwd * SizeFwd + SizeLeft * SizeLeft, iLeft = SizeFwd * SizeFwd + SizeUp * SizeUp;
if (iUp <= 0 || iLeft <= 0) return 0;
return iUp < iLeft * 0.9 ? 1 : iLeft < iUp * 0.9 ? -1 : 0;
}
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
public double TurnCmd(double angle)
{
return Math.Min(TurnRate, Math.Min(angle * 1.5, Math.Sqrt(TurnAccel * angle)));
}
}
public static float Throttle(double t) { return (float)(Math.Floor(MathHelper.Clamp(t, 0, 1) * 100 + 1e-6) / 100); }
public static float Rate(double w) { return (float)(Math.Round(w * 100) / 100); }
public struct Wp { public bool Hold; public Vector3D Pos; public double Arrive, Speed, Cap, Clear, Wait, Burn, Brake; public string Kind, Name, Face; }
public const double FaceFor = 60;
public const double FaceTol = 0.05;
static Vector3D? FaceDir(List<Wp> route, int j)
{
var w = route[j]; Vector3D d;
if (w.Face == "next" && j + 1 < route.Count) d = route[j + 1].Pos - w.Pos;
else if (w.Face == "ahead" && j > 0) d = w.Pos - route[j - 1].Pos;
else if (w.Face == "back" && j > 0) d = route[j - 1].Pos - w.Pos;
else return null;
return d.LengthSquared() > 1 ? Vector3D.Normalize(d) : (Vector3D?)null;
}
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
public static double Cut(Wp w) { return w.Clear > 0 ? w.Clear : w.Arrive; }
public const double StopReach = 500, ThroughReach = 2000, MinReach = 100;
public const double CurveCos = 0.906;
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
if (i + 1 < pts.Count && pts[i + 1].Cap > 0 && w2.Kind != "stop") w2.Speed = w2.Speed > 0 ? Math.Min(w2.Speed, pts[i + 1].Cap) : pts[i + 1].Cap;
pts[i] = w2;
}
var end = pts[pts.Count - 1];
if (end.Kind != "stop") end.Arrive = Math.Min(end.Arrive, StopReach); // a through point that ends the list is a stop
end.Kind = "target"; end.Speed = 0; end.Wait = 0; end.Hold = false;
pts[pts.Count - 1] = end;
return true;
}
static double Num(string t)
{
t = t.Trim().TrimStart('=').Trim().ToLowerInvariant();
int n = 0; while (n < t.Length && (char.IsDigit(t[n]) || t[n] == '.' || t[n] == '-')) n++;
double v = D(t.Substring(0, n));
return t.Substring(n).Trim().StartsWith("km") ? v * 1000 : v;
}
static double Time(string t)
{
int n = 0; while (n < t.Length && (char.IsDigit(t[n]) || t[n] == '.')) n++;
double v = D(t.Substring(0, n));
return t.Substring(n).StartsWith("m") ? v * 60 : v;
}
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
public static string Sum(string text)
{
uint h = 2166136261;
foreach (char ch in text) h = unchecked((h ^ ch) * 16777619);
return h.ToString();
}
static double HandReach(List<Wp> route, Vector3D start, int i)
{
double leg = Vector3D.Distance(i > 0 ? route[i - 1].Pos : start, route[i].Pos);
if (i + 1 < route.Count) leg = Math.Min(leg, Vector3D.Distance(route[i].Pos, route[i + 1].Pos));
return Math.Max(route[i].Arrive, Math.Min(25e3, leg / 4));
}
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
static double OffLine(Vector3D a, Vector3D b, Vector3D p, out bool on)
{
var d = b - a; double l2 = d.LengthSquared(), t = l2 > 1 ? Vector3D.Dot(p - a, d) / l2 : 1;
on = t >= 0 && t < 1;
return Vector3D.Distance(p, a + d * MathHelper.Clamp(t, 0, 1));
}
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
public static Cmd Steer(Vector3D p, Vector3D v, Vector3D g, Vector3D drive, double aMax, List<Wp> route, int idx, double cap, Settings s)
{
return Steer(p, v, g, drive, aMax, 1, 1, route, idx, cap, s);
}
public const double OverAt = 1.03; // this far over the speed the capped brake can stop from, it brakes above the cap
public static Cmd Steer(Vector3D p, Vector3D v, Vector3D g, Vector3D drive, double aFull, double burnCap, double brakeCap, List<Wp> route, int idx, double cap, Settings s)
{
double aMax = aFull * burnCap, aBrake = aFull * brakeCap;
double aPlan = aMax * s.BrakeMargin;
var cmd = new Cmd { Idx = idx, SpeedNow = v.Length() };
while (cmd.Idx < route.Count - 1)
{
var w = route[cmd.Idx];
double dw = Vector3D.Distance(p, w.Pos);
var outDir = Vector3D.Normalize(route[cmd.Idx + 1].Pos - w.Pos);
bool beyond = Vector3D.Dot(p - w.Pos, outDir) > 0 && Vector3D.Dot(p - w.Pos, v) > 0;
bool through = w.Kind == "pass" || w.Kind == "curve";
double lead = 0;
if (Corner(w))
{
var prev = Before(route, cmd.Idx, p);
double sh = SinHalf(prev, w.Pos, route[cmd.Idx + 1].Pos), sp = cmd.SpeedNow;
double aT = aFull * Math.Min(w.Burn > 0 ? w.Burn : burnCap, route[cmd.Idx + 1].Burn > 0 ? route[cmd.Idx + 1].Burn : burnCap);
double vT = TurnSpeed(prev, w.Pos, route[cmd.Idx + 1].Pos, aT * s.BrakeMargin, Cut(w), cap);
if (w.Speed > 0) vT = Math.Min(vT, w.Speed);
sp = Math.Min(sp, vT * 1.2);
lead = sp * sp * sh / aT + sp * TurnLag(sh, s);
}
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
double stopDist = d; int k = cmd.Idx;
while ((route[k].Kind == "pass" || route[k].Kind == "curve" || Corner(route[k])) && k < route.Count - 1) { stopDist += Vector3D.Distance(route[k].Pos, route[k + 1].Pos); k++; }
var stopWp = route[k];
if (wp.Burn > 0) burnCap = wp.Burn;
for (int j = cmd.Idx; j <= k; j++) if (route[j].Brake > 0) brakeCap = j == cmd.Idx ? route[j].Brake : Math.Min(brakeCap, route[j].Brake);
aMax = aFull * burnCap; aBrake = aFull * brakeCap; aPlan = aMax * s.BrakeMargin;
double remaining = stopDist;
for (int i = k; i < route.Count - 1; i++) remaining += Vector3D.Distance(route[i].Pos, route[i + 1].Pos);
cmd.Remaining = remaining;
bool last = cmd.Idx == route.Count - 1;
if (last && (s.HoldIdx == cmd.Idx || d < wp.Arrive && cmd.SpeedNow < s.ArriveSpeed))
{
var fd = FaceDir(route, cmd.Idx);
if (fd == null) { cmd.Arrived = true; return cmd; }
if (s.HoldIdx != cmd.Idx) { s.HoldIdx = cmd.Idx; s.HoldSince = s.Clock; }
if (Hold(ref cmd, v, drive, aFull, fd, s) || s.Clock - s.HoldSince >= FaceFor) { s.HoldIdx = -1; cmd.Waiting = false; cmd.Throttle = 0; cmd.W = Vector3D.Zero; cmd.Arrived = true; }
return cmd;
}
double a = aBrake * s.BrakeMargin - Math.Max(0, Vector3D.Dot(g, dir));
a = Math.Max(a, aBrake * 0.1);
double vIn = Math.Max(0, Vector3D.Dot(v, dir)), vAcross = Vector3D.Reject(v, dir).Length();
double aStop = vIn > 1 && vAcross > 1 ? a * Math.Max(0.3, vIn / Math.Sqrt(vIn * vIn + vAcross * vAcross)) : a;
double back = Math.Acos(Math.Max(-1, Math.Min(1, -Vector3D.Dot(drive, dir))));
double early = s.BurnLead * Math.Min(1, cmd.SpeedNow / 1000);
double tFull = Math.PI / s.FlipRate + 3 + s.FlipBuffer + s.Reserve + early;
double tFlip = back / s.FlipRate + 2 + early + Math.Min(1, back / 0.5) * (1 + s.FlipBuffer + s.Reserve);
double sAvail = Math.Max(0, stopDist - stopWp.Arrive * 0.4);
double vStop = aStop * (-tFlip + Math.Sqrt(tFlip * tFlip + 2 * sAvail / aStop));
double vFlipped = aStop * (-tFull + Math.Sqrt(tFull * tFull + 2 * sAvail / aStop)); // after turning round to face ahead
double speed = Math.Min(cap, vStop);
double quiet = vIn > 1 ? Math.Min(d / cmd.SpeedNow, (sAvail - vIn * tFlip - vIn * vIn / (2 * aStop)) / vIn) : 0;
double brakeNow = brakeCap;
if (brakeCap < 1 && vIn > vStop * OverAt && vIn > 100)
{
double room = sAvail - vIn * tFlip;
double need = room > 1 ? vIn * vIn / (2 * room) / aStop : 1e9; // against the planned slowing
if (need > 1) { brakeNow = Math.Min(1, brakeCap * need); cmd.Over = brakeNow; }
}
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
double lat = Vector3D.Reject(to, v / cmd.SpeedNow).Length();
double tNeed = Math.Sqrt(2 * lat / (aPlan * 0.7)) + Math.PI / 2 / s.FlipRate + 2;
double along = Math.Max(1, Vector3D.Dot(v, dir));
if (d / along < tNeed * 1.5) speed = Math.Min(speed, along);
}
if (stopWp.Kind != "pass" && stopWp.Kind != "curve" && stopDist < stopWp.Arrive * 0.4) speed = 0;
var aimDir = wp.Kind == "curve" ? LookAhead(route, cmd.Idx, k, p, Math.Max(cmd.SpeedNow * LookTime, wp.Arrive * 4)) : dir;
double vAlong = Vector3D.Dot(v, aimDir), speedSet = speed;
if (speed >= cap * 0.999 && vAlong > cap * (1 - s.SpeedBuffer) && vAlong < cap * (1 + s.SpeedBuffer)) speedSet = vAlong;
else if (speed > vAlong && vAlong > 1 && Vector3D.Dot(drive, aimDir) < 0)
{
double lim = Math.Min(speed, vFlipped);
if (s.PhysMax > 1 && stopDist < FbZone) lim = Math.Min(lim, s.PhysMax);
bool atLimit = s.PhysMax > 1 && stopDist < FbZone && vAlong > s.PhysMax * 0.85;
double flip = Math.PI / s.FlipRate + 3;
double tSlow = stopDist / vAlong + vAlong / (2 * a);
double D2 = Math.Max(0, stopDist - vAlong * 2 * flip);
double vp = Math.Min(lim, Math.Sqrt((2 * aPlan * a * D2 + a * vAlong * vAlong) / (aPlan + a)));
double tFast = 2 * flip + (vp > vAlong
? (vp - vAlong) / aPlan + vp / a + Math.Max(0, D2 - (vp * vp - vAlong * vAlong) / (2 * aPlan) - vp * vp / (2 * a)) / vp
: D2 / vAlong + vAlong / a);
if (atLimit || vFlipped < vAlong * 1.2 || tFast > tSlow - Math.Max(10, tSlow * 0.2)) speedSet = vAlong;
}
var vWant = aimDir * speedSet;
var acc = (vWant - v) / 3.0 - g;
double am = acc.Length();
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
double aim = angle < 0.05 ? 1 : angle < AimFade ? (AimFade - angle) / (AimFade - 0.05) : 0;
cmd.Throttle = MathHelper.Clamp(am / aFull, 0, capNow) * aim * Math.Max(0, cos);
}
double u = Math.Max(0, Vector3D.Dot(v, dir)), eta = 0;
double stopping = u * u / (2 * a);
eta += u > 1 && stopDist > stopping ? (stopDist - stopping) / Math.Max(u, Math.Min(cap, vStop)) + u / a : Trapezoid(stopDist, aMax * s.BrakeMargin, a, cap);
for (int i = k; i < route.Count - 1; i++) eta += Trapezoid(Vector3D.Distance(route[i].Pos, route[i + 1].Pos), aMax * s.BrakeMargin, a, cap) + tFlip;
cmd.Eta = eta;
return cmd;
}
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
public static Cmd Approach(Vector3D p, Vector3D v, Vector3D g, Vector3D drive, double aFull, Vector3D tp, Vector3D tv, double keep, double cap, List<Wp> one, Settings s)
{
var off = p - tp; double d = off.Length();
var dir = d > 1 ? off / d : -drive;
one.Clear();
one.Add(new Wp { Pos = tp + dir * keep, Arrive = ApproachReach, Kind = "target", Name = "" });
s.ArriveSpeed = ApproachSpeed;
var cmd = Steer(p, v - tv, g, drive, aFull, 1, 1, one, 0, Math.Max(100, cap - tv.Length()), s);
s.ArriveSpeed = 10;
return cmd;
}
public const double ApproachReach = 100, ApproachSpeed = 1;
public static Cmd Match(Vector3D p, Vector3D v, Vector3D g, Vector3D drive, double aFull, Vector3D tp, Vector3D tv, double near, double cap, List<Wp> one, Settings s)
{
double mid = near + MatchBand, range = Vector3D.Distance(p, tp), rel = (v - tv).Length();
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
public const double LookTime = 15;
public const double AimFade = 0.6;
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
static bool Corner(Wp w) { return w.Kind == "detour" || w.Kind == "waypoint"; }
static Vector3D Before(List<Wp> route, int j, Vector3D p)
{
if (j > 0) return route[j - 1].Pos;
var w = route[j].Pos; var back = p - w;
double far = j + 1 < route.Count ? Vector3D.Distance(w, route[j + 1].Pos) : 1;
return back.LengthSquared() < 1 ? p : w + Vector3D.Normalize(back) * Math.Max(back.Length(), far);
}
public static double SinHalf(Vector3D a, Vector3D b, Vector3D c)
{
var u = b - a; var w = c - b;
if (u.LengthSquared() < 1e-6 || w.LengthSquared() < 1e-6) return 1;
return Math.Sqrt(Math.Max(0, (1 - Vector3D.Dot(Vector3D.Normalize(u), Vector3D.Normalize(w))) / 2));
}
public static double TurnSpeed(Vector3D a, Vector3D b, Vector3D c, double acc, double tol, double cap)
{
if (acc <= 0) return 0;
double sh = SinHalf(a, b, c);
if (sh < 1e-6) return cap;
double room = Math.Min(Vector3D.Distance(a, b), Vector3D.Distance(b, c)) / 2;
return Math.Min(cap, Math.Min(Math.Sqrt(2 * acc * tol) / sh, Math.Sqrt(acc * room / sh)));
}
static double TurnLag(double sh, Settings s) { return (Math.PI / 2 - Math.Asin(Math.Min(1, sh))) / s.FlipRate + 1; }
public const double TurnShare = 0.6;
public const double FbZone = 8000;
public static double Radius(Vector3D a, Vector3D b, Vector3D c)
{
var u = b - a; var w = c - b;
double cross = Vector3D.Cross(u, w).Length();
return cross < 1e-9 * Math.Max(1, u.Length() * w.Length()) ? 1e12 : u.Length() * w.Length() * (c - a).Length() / (2 * cross);
}
static double Trapezoid(double dist, double a, double b, double vmax)
{
if (a <= 0 || b <= 0) return 0;
double vp = Math.Sqrt(2 * dist * a * b / (a + b));
return vp <= vmax ? vp / a + vp / b : dist / vmax + vmax / (2 * a) + vmax / (2 * b);
}
public static string Litres(double l) { return l >= 1000 ? (l / 1000).ToString("0.0") + " kL" : l.ToString("0") + " L"; }
public static string Kms(double v) { return v >= 1000 ? (v / 1000).ToString("0.0") + " km/s" : v.ToString("0") + " m/s"; }
public class WaterMeter
{
public const double Reserve = 1.1;
public const double MinSeconds = 5, MinLitres = 1;
public const double MinSpeed = 100;
double last = -1, pending, secs, used;
public double Rate { get { return secs >= MinSeconds && used >= MinLitres ? used / secs : 0; } }
public void Reset() { last = -1; pending = secs = used = 0; }
public void Burnt(double throttle, double dt) { if (throttle > 0 && dt > 0 && dt < 5) pending += throttle * dt; }
public bool Low(double litres, double speed, double aFull)
{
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
