using System;
using System.Collections.Generic;

namespace SDX2_RoutePlanner;

/// <summary>
/// A controller binding: the game's button names (J01..J16, JDLeft/JDRight/JDUp/JDDown for the D-pad), modifier
/// buttons first and the one pressed last at the end, joined by '+': "J05+J07" is LB held, then View. "None": unbound.
/// The same text as the 3D Star Map's, so the plugins read alike. Game-free (the plugin maps names to the game's
/// MyJoystickButtonsEnum by name).
/// </summary>
public sealed class PadCombo : IEquatable<PadCombo>
{
    public static readonly PadCombo None = new PadCombo(new string[0]);
    /// <summary>All the buttons, modifiers first, the pressed one last; empty when unbound.</summary>
    public readonly string[] Buttons;
    public bool IsNone => Buttons.Length == 0;
    public string Last => IsNone ? null : Buttons[Buttons.Length - 1];

    public PadCombo(IList<string> buttons)
    {
        var l = new List<string>();
        foreach (var b in buttons) { var n = Norm(b); if (n != null && !l.Contains(n)) l.Add(n); }
        Buttons = l.ToArray();
    }

    private static readonly string[] Known = { "JDLeft", "JDRight", "JDUp", "JDDown", "J01", "J02", "J03", "J04", "J05", "J06", "J07", "J08", "J09", "J10", "J11", "J12", "J13", "J14", "J15", "J16" };

    /// <summary>The game's name for a button, or null if it isn't one.</summary>
    public static string Norm(string b)
    {
        if (string.IsNullOrWhiteSpace(b)) return null;
        b = b.Trim();
        foreach (var k in Known) if (string.Equals(k, b, StringComparison.OrdinalIgnoreCase)) return k;
        foreach (var kv in Names) if (string.Equals(kv.Value, b, StringComparison.OrdinalIgnoreCase)) return kv.Key;
        return null;
    }

    /// <summary>Reads "J05+J07" (Xbox names work too); anything it can't read is unbound.</summary>
    public static PadCombo Parse(string text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Trim().Equals("None", StringComparison.OrdinalIgnoreCase)) return None;
        var parts = text.Split('+');
        foreach (var p in parts) if (Norm(p) == null) return None;
        return new PadCombo(parts);
    }

    public override string ToString() => IsNone ? "None" : string.Join("+", Buttons);

    private static readonly Dictionary<string, string> Names = new Dictionary<string, string>
    {
        { "J01", "A" }, { "J02", "B" }, { "J03", "X" }, { "J04", "Y" }, { "J05", "LB" }, { "J06", "RB" }, { "J07", "View" }, { "J08", "Menu" },
        { "J09", "L3" }, { "J10", "R3" }, { "JDLeft", "D-pad Left" }, { "JDRight", "D-pad Right" }, { "JDUp", "D-pad Up" }, { "JDDown", "D-pad Down" },
    };

    /// <summary>An Xbox controller's name for a button ("LB"), else the game's ("J11").</summary>
    public static string Name(string b) => b != null && Names.TryGetValue(b, out var n) ? n : b;

    /// <summary>"LB+View", or "None".</summary>
    public string Display => IsNone ? "None" : string.Join("+", Array.ConvertAll(Buttons, Name));

    public bool Equals(PadCombo o) => o != null && ToString() == o.ToString();
    public override bool Equals(object o) => Equals(o as PadCombo);
    public override int GetHashCode() => ToString().GetHashCode();
}
