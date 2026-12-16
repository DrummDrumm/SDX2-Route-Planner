using System;
using System.Collections.Generic;
using System.Globalization;

namespace SDX2_RoutePlanner;

/// <summary>
/// How hard the plan flies, set in the route panel: a top speed, and thrust caps as a share of the drives' thrust,
/// one for burning toward a point and one for braking.
/// </summary>
public sealed class RouteLimits
{
    public const double MinThrustPct = 5;
    /// <summary>Top speed, m/s; 0 = Flip and Burn's cap.</summary>
    public double MaxSpeed;
    /// <summary>Thrust caps, % of the drives' thrust: burning toward a point, and braking.</summary>
    public double ThrustPct = 100, BrakePct = 100;
    /// <summary>Route legs: true = parabolic (curve through each direction change without stopping), false = flip and burn (slow to turn at each).</summary>
    public bool Parabolic;

    public RouteLimits Clone() => (RouteLimits)MemberwiseClone();
    /// <summary>The same limits as o (every field).</summary>
    public bool SameAs(RouteLimits o) => o != null && MaxSpeed == o.MaxSpeed && ThrustPct == o.ThrustPct && BrakePct == o.BrakePct && Parabolic == o.Parabolic;

    /// <summary>The share of the drives' thrust the plan uses burning toward a point.</summary>
    public double ThrustFraction() => Clamp(ThrustPct / 100, MinThrustPct / 100, 1);
    /// <summary>The share of the drives' thrust the plan uses braking.</summary>
    public double BrakeFraction() => Clamp(BrakePct / 100, MinThrustPct / 100, 1);

    /// <summary>The speed cap to plan with: the lower of ours and Flip and Burn's.</summary>
    public double SpeedCap(double fnbCap) => MaxSpeed > 0 && (fnbCap <= 0 || MaxSpeed < fnbCap) ? MaxSpeed : fnbCap;

    private static double Clamp(double v, double lo, double hi) => double.IsNaN(v) ? hi : Math.Max(lo, Math.Min(hi, v));
}

/// <summary>
/// One leg's own limits, set in the route panel or by cap / burn / brake on its point's line in the flight list: the
/// leg is the stretch that ends at that point. 0 in a field = the route's own setting.
/// </summary>
public sealed class LegLimit
{
    /// <summary>Top speed on the leg, m/s (0: the route's).</summary>
    public double MaxSpeed;
    /// <summary>Thrust caps on the leg, % of the drives' thrust (0: the route's).</summary>
    public double ThrustPct, BrakePct;
    /// <summary>Nothing set: the route's limits.</summary>
    public bool Empty => MaxSpeed <= 0 && ThrustPct <= 0 && BrakePct <= 0;
    public LegLimit Clone() => (LegLimit)MemberwiseClone();
    public bool SameAs(LegLimit o) => o != null && MaxSpeed == o.MaxSpeed && ThrustPct == o.ThrustPct && BrakePct == o.BrakePct;

    /// <summary>The leg's terms for its point's line in the flight list: "cap 800 burn 40 brake 60" ("" when none).</summary>
    public string Terms()
    {
        var t = new List<string>();
        if (MaxSpeed > 0) t.Add("cap " + Math.Floor(MaxSpeed).ToString("0", CultureInfo.InvariantCulture));
        if (ThrustPct > 0) t.Add("burn " + Math.Round(ThrustPct).ToString("0", CultureInfo.InvariantCulture));
        if (BrakePct > 0) t.Add("brake " + Math.Round(BrakePct).ToString("0", CultureInfo.InvariantCulture));
        return string.Join(" ", t);
    }

    /// <summary>
    /// Takes cap, burn and brake out of a point's terms ("stop cap 800 burn 40 wait 60") into a leg's limits, and gives
    /// back the rest ("stop wait 60"). Null limits: the terms have none of the three.
    /// </summary>
    public static LegLimit Take(string terms, out string rest)
    {
        var t = (terms ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        var keep = new List<string>(); LegLimit l = null;
        for (int i = 0; i < t.Length; i++)
        {
            string k = t[i].ToLowerInvariant();
            if ((k == "cap" || k == "burn" || k == "brake") && i + 1 < t.Length
                && double.TryParse(t[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && v > 0)
            {
                l ??= new LegLimit();
                if (k == "cap") l.MaxSpeed = v; else if (k == "burn") l.ThrustPct = Math.Max(RouteLimits.MinThrustPct, Math.Min(100, v)); else l.BrakePct = Math.Max(RouteLimits.MinThrustPct, Math.Min(100, v));
                i++;
                continue;
            }
            keep.Add(t[i]);
        }
        rest = string.Join(" ", keep);
        return l;
    }
}

/// <summary>What a leg is planned with: acceleration burning and braking (m/s²) and its top speed (m/s).</summary>
public struct LegCaps
{
    public double Accel, Brake, Top;
    public LegCaps(double accel, double brake, double top) { Accel = accel; Brake = brake; Top = top; }
    public bool SameAs(LegCaps o) => Math.Abs(Accel - o.Accel) < 1e-9 && Math.Abs(Brake - o.Brake) < 1e-9 && Math.Abs(Top - o.Top) < 1e-6;
}
