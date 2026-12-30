using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Remoting.Messaging;
using System.Runtime.Remoting.Proxies;
using System.Runtime.Serialization;
using Sandbox.ModAPI.Ingame;
using VRage.Game;
using VRage.Game.ModAPI.Ingame;
using VRageMath;

namespace PbCheck
{
    /// <summary>
    /// The whole script, run as the game runs it (constructor, Main, Save, a reload with its Storage) on stand-in blocks:
    /// what the wipe command and WipeOnArrival leave behind on the block.
    /// </summary>
    public static class WipeSim
    {
        /// <summary>A stand-in for a game interface: properties keep what is set, methods answer from the table, else default.</summary>
        class Fake : RealProxy
        {
            public readonly Dictionary<string, object> Vals = new Dictionary<string, object>();
            public Func<MethodBase, object[], object> Call;
            public readonly Type Of;
            public Fake(Type t) : base(t) { Of = t; }
            public override IMessage Invoke(IMessage m)
            {
                var c = (IMethodCallMessage)m; var mi = (MethodInfo)c.MethodBase; var name = mi.Name;
                object r = null;
                if (name.StartsWith("set_")) Vals[name.Substring(4)] = c.Args[0];
                else if (name == "GetType") r = Of;
                else if (name == "GetHashCode") r = 1;
                else if (!Vals.TryGetValue(name.StartsWith("get_") ? name.Substring(4) : name, out r) && Call != null) r = Call(mi, c.Args);
                if (r == null && mi.ReturnType.IsValueType && mi.ReturnType != typeof(void)) r = Activator.CreateInstance(mi.ReturnType);
                return new ReturnMessage(r, null, 0, c.LogicalCallContext, c);
            }
        }

        class Ship
        {
            public readonly Fake Me = new Fake(typeof(IMyProgrammableBlock)), Grid = new Fake(typeof(IMyCubeGrid)), Seat = new Fake(typeof(IMyShipController)),
                Gyro = new Fake(typeof(IMyGyro)), Drive = new Fake(typeof(IMyThrust)), Time = new Fake(typeof(IMyGridProgramRuntimeInfo)), Blocks = new Fake(typeof(IMyGridTerminalSystem));
            public readonly List<Fake> All = new List<Fake>(); public int Scans;
            public string Storage = "", Text = "";
            Sandbox.ModAPI.IMyGridProgram pb;

            public string Data { get { return (string)Me.Vals["CustomData"]; } set { Me.Vals["CustomData"] = value; } }
            public bool Override { get { return (bool)Gyro.Vals["GyroOverride"]; } }

            public Ship(string data, int more = 0, int drives = 1)
            {
                All.AddRange(new[] { Seat, Gyro, Drive }); for (int i = 0; i < more; i++) All.Add(new Fake(typeof(IMyCargoContainer)));
                for (int i = 1; i < drives; i++) All.Add(new Fake(typeof(IMyThrust)));
                Me.Vals["CustomName"] = "Nav"; Data = data;
                Me.Vals["CubeGrid"] = Grid.GetTransparentProxy(); Grid.Vals["GridSize"] = 2.5f; Grid.Vals["Max"] = Vector3I.One;
                foreach (var b in All)
                {
                    b.Vals["CubeGrid"] = Grid.GetTransparentProxy(); b.Vals["Closed"] = false;
                    b.Vals["IsSameConstructAs"] = b.Vals["IsFunctional"] = b.Vals["IsWorking"] = b.Vals["CanControlShip"] = true;
                    b.Vals["WorldMatrix"] = MatrixD.Identity; b.Vals["Orientation"] = new MyBlockOrientation(Base6Directions.Direction.Forward, Base6Directions.Direction.Up);
                }
                Gyro.Vals["GyroOverride"] = false;
                var id = new VRage.ObjectBuilders.SerializableDefinitionId(); id.SubtypeName = "sdx_driveCivilian3x3";
                foreach (var b in All) if (b.Of == typeof(IMyThrust)) { b.Vals["BlockDefinition"] = id; b.Vals["MaxThrust"] = b.Vals["MaxEffectiveThrust"] = 2e6f; }
                Seat.Vals["CalculateShipMass"] = new MyShipMass(1e5f, 1e5f, 1e5f);
                Time.Vals["TimeSinceLastRun"] = TimeSpan.FromSeconds(1 / 6.0);
                Blocks.Call = (m, a) =>
                {
                    if (m.Name != "GetBlocksOfType") return null;
                    var t = a[0].GetType().GetGenericArguments()[0]; var l = (IList)a[0]; l.Clear(); // (the method's own T isn't given here)
                    var pass = (Delegate)a[1]; Scans++;
                    foreach (var b in All) { var o = b.GetTransparentProxy(); if (!(bool)b.Vals["Closed"] && t.IsAssignableFrom(b.Of) && (bool)pass.DynamicInvoke(o)) l.Add(o); }
                    return null;
                };
                At(Vector3D.Zero, Vector3D.Zero);
                Load();
            }

            /// <summary>Pastes a list where the note says to.</summary>
            public void Paste(string list) { Data = Data.Replace(Program.PasteNote + "\n", Program.PasteNote + "\n" + list); }

            public void At(Vector3D p, Vector3D v)
            {
                Seat.Vals["CenterOfMass"] = p; Seat.Vals["GetShipVelocities"] = new MyShipVelocities(v, Vector3D.Zero);
                Grid.Vals["WorldVolume"] = new BoundingSphereD(p, 20);
            }

            /// <summary>Compiles it anew, as the game does after a reload or Recompile: only Custom Data and Storage carry over.</summary>
            public void Load()
            {
                pb = (Sandbox.ModAPI.IMyGridProgram)FormatterServices.GetUninitializedObject(typeof(Program));
                pb.Me = (IMyProgrammableBlock)Me.GetTransparentProxy(); pb.Runtime = (IMyGridProgramRuntimeInfo)Time.GetTransparentProxy();
                pb.GridTerminalSystem = (IMyGridTerminalSystem)Blocks.GetTransparentProxy(); pb.Storage = Storage; pb.Echo = s => Text = s;
                typeof(Program).GetConstructor(Type.EmptyTypes).Invoke(pb, null);
            }

            public void Run(string arg = "", int times = 1) { for (int i = 0; i < times; i++) pb.Main(i == 0 ? arg : "", UpdateType.Update10); Storage = pb.Storage; }
            public void Save() { pb.Save(); Storage = pb.Storage; }
            /// <summary>Anything of the route left on the block: the points' names or places, or where the ship was (777xxx).</summary>
            public bool Clean { get { Save(); foreach (var s in new[] { Data, Storage, Text }) foreach (var k in new[] { "Alpha", "Omega", "Secret", "GPS:", "900000", "777" }) if (s.Contains(k)) return false; return true; } }
        }

        const string List = "# from Secret\ntop 5000\nburn 80\nbrake 20\nGPS:1 through within 2000 Alpha:900000:0:0:\nGPS:2 stop within 500 Omega:900000:900000:0:\n";
        const string Other = "[Radar]\nrange=5\n\n\n  note=a\n";
        static readonly Vector3D Home = new Vector3D(777123, 777456, 777789);

        /// <summary>brake's end, and what a reload or a sector transfer does to a hotbar command under way.</summary>
        static void Brake(Action<bool, string> check)
        {
            Func<Ship, bool> free = x => !x.Override && !(x.Drive.Vals.ContainsKey("ThrustOverridePercentage") && (float)x.Drive.Vals["ThrustOverridePercentage"] > 0);
            Func<Ship, bool> burning = x => x.Override && (float)x.Drive.Vals["ThrustOverridePercentage"] > 0;
            // the drives push along +Z, so a ship going along -Z is lined up to brake. real: how fast it moves, shown: what the game says
            var p = Vector3D.Zero;
            Action<Ship, double, double, int> go = (x, real, shown, n) => { for (int i = 0; i < n; i++) { p += new Vector3D(0, 0, -real / 6); x.At(p, new Vector3D(0, 0, -shown)); x.Run(); } };

            var s = new Ship(""); go(s, 1000, 1000, 6); s.Run("brake"); go(s, 1000, 1000, 6);
            check(burning(s) && !(bool)s.Seat.Vals["DampenersOverride"], "brake: burning at 1 km/s, dampeners off");
            for (double v = 960; v > 205; v -= 43) go(s, v, v, 1);
            bool on = burning(s); go(s, 190, 190, 1);
            check(on && free(s) && (bool)s.Seat.Vals["DampenersOverride"] && s.Data.Contains("state=stopped"), "brake at 26 g: on until 200 m/s, then drives and gyros let go, dampeners on, the ship handed back");
            go(s, 100, 100, 20); check(free(s), "brake: and it stays off");
            s = new Ship(""); go(s, 5000, 100, 6); s.Run("brake"); go(s, 5000, 100, 20);
            check(burning(s), "brake: 5 km/s that the game shows as 100 m/s isn't slow: it burns on");

            // a sector border on the way
            s = new Ship(""); go(s, 3000, 1000, 6); s.Run("brake"); go(s, 3000, 1000, 6); s.Save(); s.Load(); go(s, 2900, 1000, 6);
            check(burning(s) && s.Data.Contains("state=brake"), "brake across a sector border: carries on");
            go(s, 180, 180, 3); check(free(s) && (bool)s.Seat.Vals["DampenersOverride"], "brake across a sector border: ends under 200 m/s, nothing left on");
            s = new Ship(""); go(s, 3000, 1000, 6); s.Run("brake"); go(s, 3000, 1000, 6); s.Save();
            s.Drive.Vals["IsFunctional"] = false; s.Load(); go(s, 3000, 1000, 10); s.Save(); s.Load(); go(s, 3000, 1000, 10); s.Drive.Vals["IsFunctional"] = true; go(s, 3000, 1000, 6);
            check(burning(s), "brake across a border, the drives there only after a while: carries on then");
            s.Save(); s.Drive.Vals["IsFunctional"] = false; s.Load(); go(s, 3000, 1000, 5); s.Drive.Vals["IsFunctional"] = true; s.Run("manual"); go(s, 3000, 1000, 6);
            check(free(s), "manual while it looks for the blocks: let go, and it doesn't start again");
            s = new Ship(""); go(s, 900, 900, 6); s.Run("retrograde"); go(s, 900, 900, 6); on = s.Override; s.Save(); s.Load(); go(s, 900, 900, 6);
            check(on && free(s), "retrograde across a sector border: the gyros are let go");
            s = new Ship(List); s.Run("", 2); s.Run("go", 20); on = s.Override; s.Save(); s.Load(); s.Run("", 6);
            check(on && s.Override && s.Data.Contains("state=flying"), "a route across a sector border: carries on");
            s.Save(); s.Data = ""; s.Load(); s.Run("", 6); check(free(s), "a route whose list is gone after a reload: let go");

            // left on by an older version, which forgot a brake at the border
            s = new Ship(""); s.Storage = "0|0|0|0|0|0"; s.Gyro.Vals["GyroOverride"] = true; s.Drive.Vals["ThrustOverridePercentage"] = 1f; s.Load(); go(s, 900, 900, 6);
            bool left = burning(s); s.Run("manual"); check(left && free(s), "overrides left on: not touched by themselves, let go by manual");
        }

        public static void Run(Action<bool, string> check)
        {
            Brake(check);
            const string tag = "[Nav Flight List]", log = "[Nav Log]";
            string empty = tag + "\n" + Program.PasteNote + "\n";
            check(Program.Wiped(empty + List + "\n[Nav Config]\nTurnLog=1\n\n" + log + "\npt=1 Alpha\n" + Other, tag, log) == empty + "\n[Nav Config]\nTurnLog=1\n\n" + Other,
                "wipe: the list, its notes and the turn log go; the settings and other scripts' sections keep every line");
            check(Program.Wiped(List, tag, log) == empty + "" && Program.Wiped(empty, tag, log) == empty, "wipe: a list with no tag goes too; nothing there, nothing changes");
            check(!Program.Wiped("[Flight List]\n" + List, tag, log).Contains("GPS:") && !Program.Wiped((empty + List).Replace("\n", "\r\n"), tag, log).Contains("GPS:"), "wipe: an unnamed list tag and Windows line ends");

            // the settings put in Custom Data, there to edit
            const string cfg = "[Nav Config]"; string full = Program.WipeLines(empty + List, cfg);
            check(full.StartsWith(empty + List) && full.Contains("\n[Nav Config]\n#") && full.Contains("\nWipeOnArrival=0\n") && full.Contains("\nWipeOnDamage=0\n") && full.Contains("\nWipeOnDrivesLost=0\n"), "wipe settings: put in a new Config section, off, the list untouched");
            check(Program.WipeLines(full, cfg) == full && Program.WipeLines(full.Replace("Damage=0", "Damage=40"), cfg) == full.Replace("Damage=0", "Damage=40"), "wipe settings: once there they are left alone");
            string some = Program.WipeLines("[Nav Config]\nWipeOnDamage=30\nMaxSpeed=9\n\n" + Other, cfg);
            check(some.StartsWith("[Nav Config]\nWipeOnDamage=30\nMaxSpeed=9\n#") && some.EndsWith("WipeOnDrivesLost=0\n\n" + Other) && !some.Contains("WipeOnDamage=0"), "wipe settings: only the missing ones are added to a section that is there; other sections keep every line");
            var e = new Ship(""); e.At(Home, Vector3D.Zero); e.Run("", 2);
            check(e.Data.Contains("WipeOnArrival=0") && !e.Text.Contains("Wipes the list"), "wipe settings: there after the first run, all off");
            e.Paste(List); e.Run("", 2);
            e.Data = e.Data.Replace("WipeOnArrival=0", "WipeOnArrival=on").Replace("WipeOnDamage=0", "WipeOnDamage=40 %").Replace("WipeOnDrivesLost=0", "WipeOnDrivesLost=1   note"); e.Run("go", 13);
            check(e.Text.Contains("Wipes the list: on arrival, at 40% damage, with the main drives lost"), "wipe settings: edited just before go, the readout says so");
            e.Run("wipe", 3); check(e.Clean && e.Data.Contains("WipeOnDamage=40 %") && e.Data.Contains("WipeOnArrival=on"), "wipe settings: they stay as set after a wipe");
            e.Load(); e.Run("", 13); check(e.Text.Contains("at 40% damage"), "wipe settings: and after a reload");
            e.Me.Vals["CustomName"] = "Helm"; e.Run("", 13); check(e.Text.Contains("at 40% damage") && e.Data.Split(new[] { "WipeOnDamage" }, StringSplitOptions.None).Length == 2, "wipe settings: and after the block is renamed");
            e.Data = List; e.Run("", 13); check(e.Data.Contains("Omega") && e.Data.Contains("WipeOnDamage=0") && !e.Text.Contains("Wipes the list"), "wipe settings: pasted over, they come back off");
            e = new Ship(List); e.At(Home, Vector3D.Zero); e.Run("", 2); e.Run("go", 20); e.Data = e.Data.Replace("WipeOnArrival=0", "WipeOnArrival=1"); e.Run("manual", 13);
            check(e.Text.Contains("Wipes the list: on arrival"), "wipe settings: an edit right before a command that writes the status isn't missed");

            // flying it
            var s = new Ship(""); s.At(Home, Vector3D.Zero); s.Run();
            s.Paste(List); s.Data += "\n[Nav Config]\nBrakeMargin=0.7\nTurnLog=1\n" + Other; s.Run("", 3); s.Save();
            check(s.Storage.Contains("777123") && s.Data.Contains("Omega"), "wipe: before it, the block does hold the route and the start place");
            s.Run("go"); s.Run("", 60);
            check(s.Override && s.Data.Contains("state=flying"), "wipe: the stand-in ship flies the list");
            s.Run("wipe");
            check(s.Clean, "wipe under way: no name, place or start left in Custom Data, Storage or the readout");
            check(!s.Override && (float)s.Drive.Vals["ThrustOverridePercentage"] == 0 && !(bool)s.Seat.Vals["DampenersOverride"], "wipe under way: gyros and drives let go, dampeners left as they were");
            check(s.Data.Contains("BrakeMargin=0.7") && s.Data.Contains(Other.TrimEnd('\n')) && s.Data.Contains("state=idle\npoint=0\npoints=0"), "wipe under way: settings and other sections kept, status says idle with no points");
            s.Run("", 30); check(s.Clean, "wipe: nothing comes back on later runs (the turn log is on)");
            s.Run("go"); check(!s.Override && s.Text.Contains("No flight list"), "wipe: go finds nothing to fly");
            s.Load(); s.Run("", 3); s.Run("go"); check(!s.Override && s.Clean, "wipe: nor after a recompile");
            s.Run("wipe", 2); check(s.Clean, "wipe: run twice, no harm");
            s.At(Vector3D.Zero, Vector3D.Zero); s.Paste(List); s.Run("", 2); s.Run("go", 15);
            check(s.Override && s.Data.Contains("state=flying"), "wipe: a new list pasted afterwards flies");

            // the pilot has the ship (manual), and before the script has read anything (first run after a load)
            s = new Ship(""); s.At(Home, Vector3D.Zero); s.Paste(List); s.Run("", 2); s.Run("go", 10);
            s.Seat.Vals["IsUnderControl"] = true; s.Seat.Vals["MoveIndicator"] = new Vector3(0, 0, -1); s.Run("", 30);
            check(s.Data.Contains("state=manual"), "wipe: the pilot took the ship"); s.Run("wipe"); check(s.Clean, "wipe with the pilot flying: clean");
            s = new Ship(List + "[Nav Config]\nWipeOnArrival=1\n"); s.Run("wipe"); check(s.Clean, "wipe as the first run after a load: clean");
            s.At(new Vector3D(900000, 900000, 0), Vector3D.Zero); s.Paste(List); s.Run(); s.Run("go 2", 30);
            check(s.Clean, "wipe as the first run: the settings are read all the same");
            s = new Ship(List); s.Run("", 2); s.At(Home, new Vector3D(0, 90, 0)); s.Run("prograde", 6); s.Run("wipe", 3);
            check(s.Override && s.Clean, "wipe during a hotbar hold: the hold carries on");

            // on arrival, off and on
            foreach (bool on in new[] { false, true })
            {
                s = new Ship(List + "[Nav Config]\nTurnLog=1\n" + (on ? "WipeOnArrival=1\n" : "")); s.At(Home, Vector3D.Zero); s.Run("", 2);
                s.At(new Vector3D(900000, 900000, 0), Vector3D.Zero); s.Run("go 2", 30);
                bool there = s.Data.Contains("state=arrived") && !s.Override && (bool)s.Seat.Vals["DampenersOverride"];
                check(there && s.Clean == on, on ? "WipeOnArrival=1: arrived, dampeners on, and clean" : "WipeOnArrival off: arrived, the list stays");
                if (on) { s.Run("go"); check(!s.Override, "WipeOnArrival=1: go doesn't fly it again"); }
            }
            s = new Ship(List.Replace("GPS:1 through", "GPS:1 stop wait go") + "[Nav Config]\nWipeOnArrival=1\n"); s.Run("", 2);
            s.At(new Vector3D(900000, 0, 0), Vector3D.Zero); s.Run("go 1", 30);
            check(s.Data.Contains("state=holding") && s.Data.Contains("Omega"), "WipeOnArrival=1: a wait go stop on the way isn't the end, the list stays");

            // damage: 97 cargo containers and the seat, gyro and drive make 100 blocks
            foreach (int how in new[] { 0, 1, 2 })
            {
                var name = new[] { "destroyed", "broken", "torn off" }[how];
                s = new Ship(List + "[Nav Config]\nWipeOnDamage=20\n", 97); s.At(Home, Vector3D.Zero); s.Run("", 6);
                Action<int, int> hurt = (from, to) =>
                {
                    for (int i = from; i < to; i++) { var b = s.All[3 + i]; if (how == 0) b.Vals["Closed"] = true; else if (how == 1) b.Vals["IsFunctional"] = false; else b.Vals["CubeGrid"] = new Fake(typeof(IMyCubeGrid)).GetTransparentProxy(); }
                };
                hurt(0, 19); s.Run("", 40); bool kept = !s.Clean;
                hurt(19, 20); s.Run("", 4);
                check(kept && s.Clean && s.Text.Contains("Heavy damage"), "WipeOnDamage=20: 19 of 100 blocks " + name + " keeps the list, 20 wipes it, with no one flying");
            }
            s = new Ship(List + "[Nav Config]\nWipeOnDamage=1\n", 297); s.At(Home, Vector3D.Zero); s.Run("", 2); s.Run("go", 30);
            int scans = s.Scans; for (int i = 0; i < 74; i++) s.All[3 + i].Vals["Closed"] = true;
            s.Run("", 40); check(s.Override && s.Data.Contains("Omega"), "WipeOnDamage=1 (25%): 74 of 300 lost, it flies on");
            s.All[200].Vals["Closed"] = true; s.Run("", 40);
            check(!s.Override && s.Clean && s.Scans == scans, "WipeOnDamage=1: the 75th wipes it on the route and hands the ship back; no scan of the grid on the way");
            s = new Ship(List + "[Nav Config]\nWipeOnDamage=5\n", 2); s.Run("", 3); s.All[3].Vals["Closed"] = s.All[4].Vals["Closed"] = true; s.Run("", 9);
            check(!s.Clean, "WipeOnDamage: two blocks lost of a small ship's five isn't heavy damage");
            s = new Ship(List, 97); s.Run("", 3); foreach (var b in s.All.GetRange(3, 90)) b.Vals["Closed"] = true; s.Run("", 9);
            check(!s.Clean && s.Scans == 0, "WipeOnDamage off: damage changes nothing and nothing is looked up");
            s.Data += "\n[Nav Config]\nWipeOnDamage=20\n"; s.Run("", 9); check(!s.Clean, "WipeOnDamage turned on on a ship already damaged: counted from how it is now");

            // the main drives: three of them, and 20 containers
            foreach (int how in new[] { 0, 1, 2 })
            {
                s = new Ship(List + "[Nav Config]\nWipeOnDrivesLost=1\n", 20, 3); s.At(Home, Vector3D.Zero); s.Run("", 6);
                if (how == 1) s.Run("go", 20);
                var dr = s.All.FindAll(b => b.Of == typeof(IMyThrust)); bool kept = dr.Count == 3;
                foreach (var b in dr) { b.Vals["Enabled"] = b.Vals["IsWorking"] = false; b.Vals["MaxEffectiveThrust"] = 0f; }
                s.Run("", 12); kept &= s.Data.Contains("Omega"); // switched off or out of water
                for (int i = 0; i < 3; i++)
                {
                    if (how == 0) dr[i].Vals["Closed"] = true; else if (how == 1) dr[i].Vals["IsFunctional"] = false; else dr[i].Vals["CubeGrid"] = new Fake(typeof(IMyCubeGrid)).GetTransparentProxy();
                    s.Run("", 3); if (i < 2) kept &= s.Data.Contains("Omega");
                }
                check(kept && s.Clean && s.Text.Contains("Main drives lost") && !s.Override, "WipeOnDrivesLost: off or dry, or two of three " + new[] { "destroyed", "broken", "torn off" }[how] + ", keeps the list; all three wipes it" + (how == 1 ? " (flying the route)" : ""));
            }
            s = new Ship(List + "[Nav Config]\nWipeOnDrivesLost=1\n", 20); s.Run("", 4); foreach (var b in s.All.GetRange(3, 20)) b.Vals["Closed"] = true; s.Run("", 9);
            check(!s.Clean, "WipeOnDrivesLost alone: other blocks lost don't count");
            s = new Ship(List + "[Nav Config]\nWipeOnDamage=50\n", 20); s.Run("", 4); s.Drive.Vals["Closed"] = true; s.Run("", 9);
            check(!s.Clean, "WipeOnDrivesLost off: losing the drive alone keeps the list");
            s = new Ship(List + "[Nav Config]\nWipeOnDrivesLost=1\n", 20); s.Drive.Vals["IsFunctional"] = false; s.Run("", 9); check(!s.Clean, "WipeOnDrivesLost: a list loaded with no working drive isn't wiped");
        }
    }
}
