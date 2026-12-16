using System;
using System.Collections.Generic;

namespace SDX2_RoutePlanner;

/// <summary>
/// Curved legs, flown as one turn burn at each point. Between the points the ship flies straight. At a point it holds
/// one heading and burns at full thrust for a set time: that swings its velocity from the leg before onto the leg
/// after without changing its speed, and the path it takes is a parabola. The parabola's tip is the point itself,
/// so the route still passes through every point. Game-free so it can be tested.
/// <para>
/// The numbers, for a turn of angle θ at speed v with acceleration a: the heading is the change of direction
/// (out − in), the burn lasts 2·v·sin(θ/2)/a, it starts and ends v²·sin(θ/2)/a (the lead) from the corner the two
/// straight lines meet at, and it cuts inside that corner by half the lead times sin(θ/2). The corner sits that far
/// outside the point, so the tip of the parabola is on the point.
/// </para>
/// </summary>
public static class RouteCurve
{
    /// <summary>One turn burn: where it starts and ends, which way the drives point, how long and how fast.</summary>
    public struct Turn
    {
        /// <summary>The route's point: the tip of the parabola, flown through.</summary>
        public V3 Point;
        /// <summary>Where the straight lines before and after meet (outside the point by <see cref="Cut"/>).</summary>
        public V3 Corner;
        /// <summary>Where the burn starts and ends (on the straight lines, <see cref="Lead"/> from the corner).</summary>
        public V3 Entry, Exit;
        /// <summary>Directions of travel before and after the turn.</summary>
        public V3 In, Out;
        /// <summary>The one direction the drives push in for the whole turn (zero when there's no turn).</summary>
        public V3 Heading;
        /// <summary>The speed the turn is planned at (m/s), the burn's length (s), the lead and the cut (m), sin(θ/2).</summary>
        public double Speed, BurnTime, Lead, Cut, SinHalf;
        /// <summary>The acceleration the turn is planned on (m/s²).</summary>
        public double Accel;
        /// <summary>Indexes of <see cref="Entry"/> and <see cref="Exit"/> in the leg's polyline.</summary>
        public int EntryIndex, ExitIndex;
        /// <summary>The turn in degrees.</summary>
        public double Degrees => 2 * Math.Asin(Math.Min(1, SinHalf)) * 180 / Math.PI;
    }

    /// <summary>
    /// The turn burn at <paramref name="at"/> going prev → at → next, at no more than <paramref name="maxSpeed"/>: as fast
    /// as fits in half the shorter straight either side (so the turns of neighbouring points never overlap).
    /// accel: m/s² (0 = not known: the turn is drawn using all that room, at <paramref name="maxSpeed"/>).
    /// fromRest / toRest: the ship starts at rest at prev / stops at next, so the turn is no faster than it can get up
    /// to (or down from) on the straight between: v² sin(θ/2)/a of it is the turn's lead, v²/2a the burn (or brake).
    /// </summary>
    public static Turn MakeTurn(V3 prev, V3 at, V3 next, double accel, double maxSpeed, bool fromRest = false, bool toRest = false)
    {
        var t = new Turn { Point = at, Corner = at, Entry = at, Exit = at, Speed = maxSpeed };
        var corner = at;
        for (int k = 0; k < 12; k++)
        {
            var u1 = (corner - prev).Normalized; var u2 = (next - corner).Normalized;
            if (u1.LengthSq < 0.5 || u2.LengthSq < 0.5) return t;
            double sh = Math.Sqrt(Math.Max(0, (1 - u1.Dot(u2)) / 2));
            t.In = u1; t.Out = u2; t.SinHalf = sh;
            if (sh < 1e-4)
            {
                t.Corner = t.Entry = t.Exit = at; t.Lead = t.Cut = t.BurnTime = 0; t.Heading = V3.Zero; t.Speed = maxSpeed;
                return t;
            }
            double room = Math.Min(V3.Distance(prev, corner), V3.Distance(corner, next)) / 2;
            double v, lead;
            if (accel > 0.01)
            {
                v = Math.Min(maxSpeed, Math.Sqrt(accel * room / sh));
                if (fromRest) v = Math.Min(v, Math.Sqrt(accel * V3.Distance(prev, corner) / (sh + 0.5)));
                if (toRest) v = Math.Min(v, Math.Sqrt(accel * V3.Distance(corner, next) / (sh + 0.5)));
                lead = v * v * sh / accel;
            }
            else { v = maxSpeed; lead = room; }
            t.Speed = v; t.Lead = lead; t.Cut = lead * sh / 2;
            t.Heading = (u2 - u1).Normalized;
            t.BurnTime = accel > 0.01 ? 2 * v * sh / accel : 0;
            corner = at - t.Heading * t.Cut; // outside the point, so the tip of the parabola lands on it
            t.Corner = corner;
        }
        t.Entry = t.Corner - t.In * t.Lead;
        t.Exit = t.Corner + t.Out * t.Lead;
        return t;
    }

    /// <summary>
    /// Where a turn's burn has the ship <paramref name="s"/> (0..1) of the way through it: a quadratic Bézier with the
    /// corner as its control point, which is exactly constant acceleration along <see cref="Turn.Heading"/>.
    /// </summary>
    public static V3 Along(V3 entry, V3 corner, V3 exit, double s) => entry * ((1 - s) * (1 - s)) + corner * (2 * s * (1 - s)) + exit * (s * s);
    public static V3 Along(Turn t, double s) => t.Entry * ((1 - s) * (1 - s)) + t.Corner * (2 * s * (1 - s)) + t.Exit * (s * s);

    /// <summary>
    /// The leg from a through the points to b as a polyline: straight between the turns, each turn's parabola sampled
    /// <paramref name="perTurn"/> times. <paramref name="turns"/> gets one turn per through point, in order.
    /// <paramref name="turnAccel"/> / <paramref name="turnTop"/>: each turn's own acceleration and top speed (the
    /// lower of the two legs it joins), when the legs have their own limits; null: accel and maxSpeed for all.
    /// </summary>
    public static List<V3> Build(V3 a, IList<V3> through, V3 b, double accel, double maxSpeed, out List<Turn> turns, int perTurn = 24,
        IList<double> turnAccel = null, IList<double> turnTop = null)
    {
        turns = new List<Turn>();
        var res = new List<V3> { a };
        for (int i = 0; i < through.Count; i++)
        {
            var prev = i > 0 ? through[i - 1] : a;
            var next = i + 1 < through.Count ? through[i + 1] : b;
            var t = MakeTurn(prev, through[i], next, turnAccel != null ? turnAccel[i] : accel, turnTop != null ? turnTop[i] : maxSpeed, i == 0, i == through.Count - 1);
            t.Accel = turnAccel != null ? turnAccel[i] : accel;
            t.EntryIndex = res.Count;
            if (t.Lead <= 1) res.Add(through[i]);
            else for (int k = 0; k <= perTurn; k++) res.Add(Along(t, k / (double)perTurn));
            t.ExitIndex = res.Count - 1;
            turns.Add(t);
        }
        res.Add(b);
        return res;
    }

    /// <summary>
    /// Flip and burn: the fastest the ship can pass corner b of a → b → c and still turn onto the new course fairly
    /// accurately. Swinging the velocity round by burning the change at full thrust cuts the corner by v²·sin²(θ/2)/2a
    /// (θ the turn), which must stay within <paramref name="tol"/> (the point's reach radius), and the turn, starting
    /// v²·sin(θ/2)/a before the point, must fit in half the shorter leg. A straight-on point: no limit.
    /// </summary>
    public static double TurnSpeed(V3 a, V3 b, V3 c, double accel, double tol, double maxSpeed)
    {
        if (accel <= 0) return 0;
        double sh = Trajectory.SinHalfTurn(a, b, c);
        if (sh < 1e-6) return maxSpeed;
        double room = Math.Min(V3.Distance(a, b), V3.Distance(b, c)) / 2;
        return Math.Min(maxSpeed, Math.Min(Math.Sqrt(2 * accel * tol) / sh, Math.Sqrt(accel * room / sh)));
    }
}
