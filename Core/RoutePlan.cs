using System;
using System.Collections.Generic;

namespace SDX2_RoutePlanner;

/// <summary>
/// A straight-line Flip and Burn route from the ship to the destination picked in F&amp;B's navigation list:
/// burn toward it, coast at F&amp;B's speed cap if reached, flip, brake to a stop. Also lists the Nexus sector borders the
/// line crosses (each one is a server transfer) and the worlds it passes close to or through.
/// Game-free: the plugin fills in the ship state, the tests fill in anything they like.
/// </summary>
public sealed class RoutePlan
{
    public const double DefaultMaxSpeed = 50000; // F&B's Settings.MaxSpeed on SDX2

    public sealed class Crossing { public double At; public SystemData.Sector From, To; public V3 Pos; }
    public sealed class Hazard { public SystemData.World World; public double Clearance, At; public bool Blocked; public V3 Closest; }

    // inputs
    public string TargetName;
    public V3 Start, Target, Velocity;
    public double MaxAccel;            // m/s², 0 = unknown (no burn plan, ETA from current speed only)
    /// <summary>Deceleration for the brake burn, m/s²; 0 = same as <see cref="MaxAccel"/>.</summary>
    public double BrakeAccel;
    private double B => BrakeAccel > 0.01 ? BrakeAccel : MaxAccel;
    /// <summary>The deceleration the brake leg uses.</summary>
    public double BrakeUsed => B;
    public double MaxSpeed = DefaultMaxSpeed;
    /// <summary>Wanted clearance above a world's surface; closer passes are hazards.</summary>
    public double Clearance = DefaultClearance;
    public const double DefaultClearance = 100e3;

    // results
    public double Distance, ClosingSpeed, LateralSpeed;
    public bool HasBurnPlan, TooFastToStop;
    public double PeakSpeed, BurnTime, CoastTime, BrakeTime, Eta;
    /// <summary>Seconds the drives burn and brake in all, for the water: BurnTime and BrakeTime, plus on a curved leg the
    /// slowing for each bend and the speeding up after it.</summary>
    public double FuelBurn, FuelBrake;
    public double FlipAt, CoastAt;     // metres along the line where the coast starts and the flip (brake) starts
    public double StopDistance;        // metres needed to stop from the current closing speed
    public V3 Dir;
    public readonly List<Crossing> Crossings = new List<Crossing>();
    public readonly List<Hazard> Hazards = new List<Hazard>();
    public SystemData.Sector StartSector, TargetSector;
    public SystemData.Station StationAtTarget;

    /// <summary>Points the leg curves through (none: a straight leg). See <see cref="RouteCurve"/>.</summary>
    public IList<V3> Through;
    /// <summary>
    /// A curved leg's own limits for each stretch: [k] for the stretch ending at <see cref="Through"/>[k], the last for the
    /// stretch to <see cref="Target"/>. Null: <see cref="MaxAccel"/>, <see cref="BrakeAccel"/> and <see cref="MaxSpeed"/>
    /// all the way.
    /// </summary>
    public IList<LegCaps> SegCaps;
    /// <summary>The limits of stretch k (see <see cref="SegCaps"/>).</summary>
    public LegCaps CapsOf(int k) => SegCaps != null && k >= 0 && k < SegCaps.Count ? SegCaps[k] : new LegCaps(MaxAccel, B, MaxSpeed);
    /// <summary>The turn burn at each of <see cref="Through"/>, in order (empty on a straight leg).</summary>
    public List<RouteCurve.Turn> Turns = new List<RouteCurve.Turn>();
    /// <summary>The curved leg as a polyline from Start to Target (null when straight); <see cref="Distance"/> is its length.</summary>
    public List<V3> Curve;
    private double[] cum;
    public bool Curved => Curve != null;
    /// <summary>The slowest turn burn of the leg (infinite when straight).</summary>
    public double CornerSpeed = double.PositiveInfinity;
    /// <summary>Speed to pass the leg's end at (flip and burn: slow only enough to turn there); 0 = stop.</summary>
    public double EndSpeed;
    /// <summary>The speed it really passes the end at: <see cref="EndSpeed"/>, or less if it can't get that fast.</summary>
    public double ExitSpeed;

    public V3 PointAt(double along)
    {
        along = Math.Max(0, Math.Min(Distance, along));
        if (Curve == null) return Start + Dir * along;
        int lo = 0, hi = cum.Length - 1;
        while (hi - lo > 1) { int m = (lo + hi) / 2; if (cum[m] <= along) lo = m; else hi = m; }
        double seg = cum[hi] - cum[lo];
        return seg < 1e-9 ? Curve[lo] : V3.Lerp(Curve[lo], Curve[hi], (along - cum[lo]) / seg);
    }

    /// <summary>The point of the leg nearest p: distance, and how far along the leg.</summary>
    public double Nearest(V3 p, out double along)
    {
        if (Curve == null) { double d0 = V3.SegmentDistance(Start, Target, p, out var t0); along = t0 * Distance; return d0; }
        double best = double.MaxValue; along = 0;
        for (int i = 0; i + 1 < Curve.Count; i++)
        {
            double d = V3.SegmentDistance(Curve[i], Curve[i + 1], p, out var t);
            if (d < best) { best = d; along = cum[i] + t * (cum[i + 1] - cum[i]); }
        }
        return best;
    }
    /// <summary>This leg ending at <paramref name="stop"/> instead (a copy; the plan's burn times are not redone).</summary>
    public RoutePlan EndingAt(V3 stop) { var p = (RoutePlan)MemberwiseClone(); p.Target = stop; return p; }

    public V3 FlipPoint => PointAt(FlipAt);
    public V3 CoastPoint => PointAt(CoastAt);

    public static RoutePlan Make(string name, V3 start, V3 target, V3 velocity, double maxAccel, double maxSpeed = DefaultMaxSpeed, double clearance = DefaultClearance, double brakeAccel = 0, IList<V3> through = null, double endSpeed = 0, IList<LegCaps> segCaps = null, bool cue = false)
    {
        var p = new RoutePlan { forCue = cue, TargetName = name, Start = start, Target = target, Velocity = velocity, MaxAccel = maxAccel, BrakeAccel = brakeAccel, MaxSpeed = maxSpeed > 0 ? maxSpeed : DefaultMaxSpeed, Clearance = clearance, Through = through, EndSpeed = endSpeed };
        if (segCaps != null && through != null && segCaps.Count == through.Count + 1)
        {
            bool same = true;
            for (int i = 1; i < segCaps.Count; i++) same &= segCaps[i].SameAs(segCaps[0]);
            if (!same) p.SegCaps = segCaps;
            else { p.MaxAccel = segCaps[0].Accel; p.BrakeAccel = segCaps[0].Brake; p.MaxSpeed = segCaps[0].Top > 0 ? segCaps[0].Top : p.MaxSpeed; }
        }
        p.Solve();
        return p;
    }

    /// <summary>Made every frame for the flight cues: borders and worlds in the way aren't looked for (the cues show neither).</summary>
    private bool forCue;

    public void Solve()
    {
        var d = Target - Start;
        Distance = d.Length;
        Dir = Distance > 1e-6 ? d / Distance : new V3(0, 0, 1);
        Curve = null; CornerSpeed = double.PositiveInfinity; Turns = new List<RouteCurve.Turn>();
        if (Through != null && Through.Count > 0 && Distance > 1)
        {
            // no turn planned faster than the ship could get up to over the whole leg
            double rough = 0; var q = Start;
            foreach (var t in Through) { rough += V3.Distance(q, t); q = t; }
            rough += V3.Distance(q, Target);
            double top = MaxAccel > 0.01 ? Math.Min(MaxSpeed, Math.Sqrt(MaxAccel * rough)) : MaxSpeed;
            // legs with their own limits: each turn on the lower of the two legs it joins
            double[] ta = null, tt = null;
            if (SegCaps != null)
            {
                ta = new double[Through.Count]; tt = new double[Through.Count];
                for (int i = 0; i < Through.Count; i++)
                {
                    var c0 = CapsOf(i); var c1 = CapsOf(i + 1);
                    ta[i] = Math.Min(c0.Accel, c1.Accel);
                    tt[i] = Math.Min(Math.Min(c0.Top, c1.Top), ta[i] > 0.01 ? Math.Sqrt(ta[i] * rough) : double.PositiveInfinity);
                }
            }
            Curve = RouteCurve.Build(Start, Through, Target, MaxAccel, top, out Turns, 24, ta, tt);
            foreach (var t in Turns) if (t.Lead > 1) CornerSpeed = Math.Min(CornerSpeed, t.Speed);
            cum = new double[Curve.Count];
            for (int i = 1; i < Curve.Count; i++) cum[i] = cum[i - 1] + V3.Distance(Curve[i - 1], Curve[i]);
            Distance = cum[cum.Length - 1];
            Dir = (Curve[1] - Curve[0]).Normalized;
            if (Dir.LengthSq < 0.5) Dir = d.Normalized;
        }
        ClosingSpeed = Velocity.Dot(Dir);
        LateralSpeed = (Velocity - Dir * ClosingSpeed).Length;
        StartSector = SystemData.SectorAt(Start);
        TargetSector = SystemData.SectorAt(Target);
        StationAtTarget = SystemData.StationNear(Target, 200e3);
        SolveBurn();
        crossingsFound = false; Crossings.Clear();
        if (forCue) return;
        FindCrossings();
        FindHazards();
    }

    /// <summary>
    /// Burn / coast / brake times along the line from the current closing speed u, burning at a and braking at b.
    /// Moving away first costs a stop (u²/2a further to go). Peak speed vp solves (vp² − u²)/2a + vp²/2b = d, capped at
    /// MaxSpeed with a coast between.
    /// </summary>
    private void SolveBurn()
    {
        vAt = tAt = vPk = null; nodeAt = null; lead = 0; turnFuel = 0;
        if (Curve != null && MaxAccel > 0.01) LimitCorners();
        double a = MaxAccel, b = B, u = ClosingSpeed, dist = Distance;
        double w = Math.Max(0, Math.Min(EndSpeed, MaxSpeed));
        HasBurnPlan = a > 0.01 && dist > 1;
        TooFastToStop = false;
        StopDistance = b > 0.01 && u > w ? (u * u - w * w) / (2 * b) : 0;
        ExitSpeed = w;
        if (dist <= 1)
        {
            // already there (a list with two points at one place): no time, and no unknown time for the whole route
            ExitSpeed = PeakSpeed = Math.Min(w, Velocity.Length);
            Eta = 0; FlipAt = CoastAt = dist;
            return;
        }
        if (!HasBurnPlan)
        {
            ExitSpeed = Math.Max(0, u);
            PeakSpeed = Math.Max(0, u);
            Eta = u > 0.5 ? dist / u : double.NaN;
            FlipAt = CoastAt = dist;
            return;
        }

        double extra = 0, turnTime = 0;
        if (u < 0) { turnTime = -u / a; extra = u * u / (2 * a); u = 0; }

        if (StopDistance >= dist)
        {
            // already too fast: brake now and overshoot
            TooFastToStop = true;
            PeakSpeed = u; BurnTime = 0; CoastTime = 0; BrakeTime = (u - w) / b;
            FlipAt = CoastAt = 0;
            Eta = BrakeTime;
            return;
        }

        double total = dist + extra;
        double reach = Math.Sqrt(u * u + 2 * a * total);
        if (w > 0 && reach <= w)
        {
            // can't get up to the turn speed: burn the whole leg
            PeakSpeed = ExitSpeed = reach;
            BurnTime = (reach - u) / a + turnTime;
            CoastTime = BrakeTime = 0;
            CoastAt = FlipAt = dist;
            Eta = BurnTime;
            return;
        }
        double vp = Math.Sqrt((total + u * u / (2 * a) + w * w / (2 * b)) / (1 / (2 * a) + 1 / (2 * b)));
        if (vp <= MaxSpeed)
        {
            PeakSpeed = vp;
            BurnTime = (vp - u) / a + turnTime;
            CoastTime = 0;
            BrakeTime = (vp - w) / b;
            CoastAt = FlipAt = Math.Max(0, (vp * vp - u * u) / (2 * a) - extra);
        }
        else
        {
            vp = MaxSpeed;
            PeakSpeed = vp;
            double accD = (vp * vp - u * u) / (2 * a), brkD = (vp * vp - w * w) / (2 * b);
            BurnTime = (vp - u) / a + turnTime;
            BrakeTime = (vp - w) / b;
            CoastTime = (total - accD - brkD) / vp;
            CoastAt = Math.Max(0, accD - extra);
            FlipAt = Math.Max(CoastAt, dist - brkD);
        }
        Eta = BurnTime + CoastTime + BrakeTime;
        FuelBurn = BurnTime + turnFuel; FuelBrake = BrakeTime;
        if (vAt == null) return;
        // a curved leg: the time by the speed each bend allows, where that is longer than the plain burn. The burn and
        // the brake are the plain ones; the time held down for bends counts as coasting.
        lead = turnTime;
        double bent = tAt[tAt.Length - 1] + turnTime;
        if (bent <= Eta && SegCaps == null) { vAt = tAt = vPk = null; nodeAt = null; return; }
        Eta = bent;
        PeakSpeed = 0;
        for (int i = 1; i < vPk.Length; i++) PeakSpeed = Math.Max(PeakSpeed, vPk[i]);
        BurnTime = Math.Min(BurnTime, Eta); BrakeTime = Math.Min(BrakeTime, Eta - BurnTime);
        CoastTime = Eta - BurnTime - BrakeTime;
        // the water counts every speeding up and slowing down along the bends, not only the first burn and the last brake
        FuelBurn = turnTime + turnFuel; FuelBrake = 0;
        for (int i = 1; i < vPk.Length; i++) { FuelBurn += (vPk[i] - vAt[i - 1]) / MaxAccel; FuelBrake += (vPk[i] - vAt[i]) / B; }
    }

    /// <summary>
    /// A curved leg's speeds: straight burns, coasts and brakes between the turns, and each turn flown at one steady
    /// speed (its turn burn changes only the direction). The speed at each turn is what the turn allows
    /// (<see cref="RouteCurve.Turn.Speed"/>), lowered to what the burn can reach from the node before and the brake can
    /// shed before the node after; the time is summed between the nodes. The ship slows only for the turn it's at.
    /// </summary>
    private void LimitCorners()
    {
        double u = Math.Max(0, ClosingSpeed);
        // the nodes: the start, each turn's start and end (a point flown straight on is one node), the end. seg[i]: the
        // stretch (SegCaps index) the straight run ending at node i belongs to; -1 for a turn's end (the turn itself)
        var at = new List<double> { 0 }; var vs = new List<double> { u }; var turning = new List<bool> { false }; var seg = new List<int> { -1 };
        var design = new List<RouteCurve.Turn>(); var designAt = new List<int>();
        for (int k = 0; k < Turns.Count; k++)
        {
            var tn = Turns[k];
            if (tn.Lead <= 1)
            {
                at.Add(cum[tn.EntryIndex]); turning.Add(false); seg.Add(k);
                vs.Add(Math.Min(CapsOf(k).Top, CapsOf(k + 1).Top));
                continue;
            }
            at.Add(cum[tn.EntryIndex]); vs.Add(tn.Speed); turning.Add(false); seg.Add(k);
            at.Add(cum[tn.ExitIndex]); vs.Add(tn.Speed); turning.Add(true); seg.Add(-1);
            design.Add(tn); designAt.Add(at.Count - 1);
        }
        if (design.Count == 0 && SegCaps == null) return; // no turn, the same limits all the way: the plain burn plan
        at.Add(Distance); vs.Add(Math.Max(0, Math.Min(EndSpeed, CapsOf(Turns.Count).Top))); turning.Add(false); seg.Add(Turns.Count);

        int n = at.Count;
        var A = new double[n]; var Bk = new double[n]; var top = new double[n];
        for (int i = 1; i < n; i++)
        {
            if (turning[i]) continue;
            var c = CapsOf(seg[i]);
            A[i] = c.Accel > 0.01 ? c.Accel : MaxAccel; Bk[i] = c.Brake > 0.01 ? c.Brake : A[i]; top[i] = c.Top > 0 ? c.Top : MaxSpeed;
            if (i == 1) top[i] = Math.Max(top[i], u);
        }
        var v = vs.ToArray();
        for (int i = 1; i < n - 1; i++) v[i] = Math.Max(1, v[i]);
        for (int i = 1; i < n; i++) v[i] = Math.Min(v[i], turning[i] ? v[i - 1] : Math.Sqrt(v[i - 1] * v[i - 1] + 2 * A[i] * (at[i] - at[i - 1])));
        for (int i = n - 2; i >= 0; i--) v[i] = Math.Min(v[i], turning[i + 1] ? v[i + 1] : Math.Sqrt(v[i + 1] * v[i + 1] + 2 * Bk[i + 1] * (at[i + 1] - at[i])));
        if (v[0] < u - 0.5) return; // already too fast for the first turn: the plain plan's overshoot
        var t = new double[n]; var pk = new double[n];
        int d = 0;
        for (int i = 1; i < n; i++)
        {
            double ds = at[i] - at[i - 1], v0 = v[i - 1], v1 = v[i];
            if (turning[i])
            {
                // the turn: one heading, the same speed in and out. The burn swings the velocity through the change
                // of direction at a steady push, so it takes twice the lead over the speed (2v·sin(θ/2)/a at full
                // thrust), whatever the length of the curve
                var tn = design[d++];
                pk[i] = v0;
                t[i] = t[i - 1] + (v0 > 0.01 ? 2 * tn.Lead / v0 : 0);
                turnFuel += 2 * v0 * tn.SinHalf / MaxAccel; // water goes with the change of velocity
                continue;
            }
            double a = A[i], b = Bk[i];
            double vp = Math.Min(top[i], Math.Sqrt((2 * a * b * ds + b * v0 * v0 + a * v1 * v1) / (a + b)));
            vp = Math.Max(vp, Math.Max(v0, v1));
            double rest = Math.Max(0, ds - (vp * vp - v0 * v0) / (2 * a) - (vp * vp - v1 * v1) / (2 * b));
            pk[i] = vp;
            t[i] = t[i - 1] + (vp - v0) / a + (vp - v1) / b + (vp > 0.01 ? rest / vp : 0);
        }
        vAt = v; tAt = t; vPk = pk; nodeAt = at.ToArray(); turnAt = turning.ToArray(); segA = A; segB = Bk;
    }

    // a curved leg: the speed at each node (the start, each turn's entry and exit, the end), the time to it, the top
    // speed between it and the node before, and how far along the leg it is; lead is the time spent turning round
    // first; turnFuel the seconds the turn burns take
    private double[] vAt, tAt, vPk, nodeAt, segA, segB;
    private bool[] turnAt;
    private double lead, turnFuel;

    private double BentAlong(double time)
    {
        time -= lead;
        if (time <= 0) return 0;
        int n = tAt.Length;
        if (time >= tAt[n - 1]) return Distance;
        int i = 1;
        while (i < n - 1 && tAt[i] < time) i++;
        double a = segA[i], b = segB[i], v0 = vAt[i - 1], v1 = vAt[i], vp = vPk[i], ds = nodeAt[i] - nodeAt[i - 1];
        if (turnAt[i]) return nodeAt[i - 1] + ds * Math.Min(1, (time - tAt[i - 1]) / Math.Max(1e-9, tAt[i] - tAt[i - 1]));
        double x = time - tAt[i - 1], t1 = (vp - v0) / a, d1 = (vp * vp - v0 * v0) / (2 * a), d3 = (vp * vp - v1 * v1) / (2 * b);
        double dc = Math.Max(0, ds - d1 - d3), tc = vp > 0.01 ? dc / vp : 0, s;
        if (x <= t1) s = v0 * x + a * x * x / 2;
        else if (x <= t1 + tc) s = d1 + vp * (x - t1);
        else { x -= t1 + tc; s = d1 + dc + vp * x - b * x * x / 2; }
        return nodeAt[i - 1] + Math.Max(0, Math.Min(ds, s));
    }

    /// <summary>Sector changes along the line, sampled every ~1/600 of its length (and at least every 25 km).</summary>
    /// <summary>
    /// The sector borders the leg crosses: <see cref="Crossings"/>, worked out the first time they are asked for on a leg
    /// made for the cues (which skips them). Flight Info lists these, so its border distances are the Route Plan's.
    /// </summary>
    public List<Crossing> BordersCrossed()
    {
        if (!crossingsFound) FindCrossings();
        return Crossings;
    }
    private bool crossingsFound;

    private void FindCrossings()
    {
        crossingsFound = true;
        Crossings.Clear();
        if (Distance < 1) return;
        int n = (int)Math.Min(4000, Math.Max(600, Distance / 25e3));
        var last = StartSector;
        for (int i = 1; i <= n; i++)
        {
            double along = Distance * i / n;
            var s = SystemData.SectorAt(PointAt(along));
            if (s == last) continue;
            // refine the border by bisection
            double lo = Distance * (i - 1) / n, hi = along;
            for (int k = 0; k < 20; k++)
            {
                double mid = (lo + hi) / 2;
                if (SystemData.SectorAt(PointAt(mid)) == last) lo = mid; else hi = mid;
            }
            Crossings.Add(new Crossing { At = hi, From = last, To = s, Pos = PointAt(hi) });
            last = s;
        }
    }

    /// <summary>Worlds whose surface the line passes within Clearance (100 km) of (or through). The destination's own world is skipped.</summary>
    private void FindHazards()
    {
        Hazards.Clear();
        foreach (var w in SystemData.RouteWorlds)
        {
            if (w.IsObstacle)
            {
                // Sol's no-fly sphere: a warning when the line goes into it (not from or to inside it)
                double cz = Nearest(w.Pos, out var az);
                if (cz < w.Radius && V3.Distance(Start, w.Pos) > w.Radius && V3.Distance(Target, w.Pos) > w.Radius)
                    Hazards.Add(new Hazard { World = w, Clearance = cz - w.Radius, At = az, Blocked = true, Closest = PointAt(az) });
                continue;
            }
            if (DetourPlanner.IsCore(w, Start) || DetourPlanner.IsCore(w, Target)) continue; // flying to / from the world itself
            double c = Nearest(w.Pos, out var at);
            double clear = c - w.Radius;
            double low = Math.Min(V3.Distance(Start, w.Pos), V3.Distance(Target, w.Pos));
            bool blocked = c < Math.Min(w.Radius, low * 0.99); // through it (not just down to a point on its ground)
            double floor = DetourPlanner.Floor(w, Start, Target, Clearance);
            if (!blocked && (double.IsNaN(floor) || c >= floor)) continue;
            Hazards.Add(new Hazard { World = w, Clearance = clear, At = at, Blocked = blocked, Closest = PointAt(at) });
        }
        Hazards.Sort((x, y) => x.At.CompareTo(y.At));
    }

    /// <summary>The time from now to reach a distance along the leg, by the burn plan (the inverse of <see cref="AlongAt"/>).</summary>
    public double TimeAt(double along)
    {
        if (double.IsNaN(Eta) || Eta <= 0) return double.NaN;
        if (along <= 0) return 0;
        double lo = 0, hi = Eta;
        for (int i = 0; i < 40; i++) { double m = (lo + hi) / 2; if (AlongAt(m) < along) lo = m; else hi = m; }
        return hi;
    }

    /// <summary>Position along the route at time t from now (for T+ marks), by the burn plan.</summary>
    public double AlongAt(double t)
    {
        if (!HasBurnPlan) return Math.Min(Distance, Math.Max(0, ClosingSpeed) * t);
        double a = MaxAccel, b = B, u = Math.Max(0, ClosingSpeed);
        if (TooFastToStop) return Math.Min(Distance, u * t - b * t * t / 2);
        if (vAt != null) return BentAlong(t);
        if (t <= BurnTime) return Math.Min(FlipAt, u * t + a * t * t / 2);
        t -= BurnTime;
        if (t <= CoastTime) return Math.Min(FlipAt, CoastAt + PeakSpeed * t);
        t -= CoastTime;
        t = Math.Min(t, BrakeTime);
        return Math.Min(Distance, FlipAt + PeakSpeed * t - b * t * t / 2);
    }
}
