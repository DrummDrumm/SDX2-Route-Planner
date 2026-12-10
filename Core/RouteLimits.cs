using System;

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
