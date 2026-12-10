using System;

namespace SDX2_RoutePlanner;

/// <summary>Names as the panels show them.</summary>
public static class Names
{
    /// <summary>
    /// A destination's short name for labels, panels and the route card: "Tycho Station" → "Tycho", "Belt.Tycho.STN" → "Tycho" (a GPS name's
    /// middle part, without its region and STN), anything else as it is.
    /// </summary>
    public static string Short(string name)
    {
        if (string.IsNullOrEmpty(name)) return name;
        string s = name.Trim();
        var parts = s.Split('.');
        if (parts.Length == 3 && parts[2].Trim().Equals("STN", StringComparison.OrdinalIgnoreCase) && parts[1].Trim().Length > 0) s = parts[1].Trim();
        foreach (var tail in new[] { " Station", " Stn", " STN" })
            if (s.Length > tail.Length && s.EndsWith(tail, StringComparison.OrdinalIgnoreCase)) { s = s.Substring(0, s.Length - tail.Length).TrimEnd(); break; }
        return s.Length > 0 ? s : name;
    }
}
