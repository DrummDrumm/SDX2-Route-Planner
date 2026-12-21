using System;
using Sandbox.Graphics.GUI;
using VRage.Utils;

namespace SDX2_RoutePlanner;

/// <summary>The settings window's Discord button: opens the Protogen Systems server's invite.</summary>
internal static class DiscordLink
{
    private const string Url = "https://discord.gg/7385kKGj8T";
    public const string Tip = "Opens the Protogen Systems Discord, for bugs, questions and feature requests.\ndiscord.gg/7385kKGj8T";

    /// <summary>In the Steam overlay, or the web browser (the game asks first) when the overlay is off.</summary>
    public static void Open()
    {
        try { MyGuiSandbox.OpenUrl(Url, UrlOpenMode.SteamOrExternalWithConfirm); }
        catch (Exception e) { MyLog.Default?.WriteLineAndConsole("SDX2_RoutePlanner: can't open the Discord link: " + e.Message); }
    }
}

/// <summary>The Help page's Autopilot script button: opens the Route Autopilot script's Steam Workshop page.</summary>
internal static class WorkshopLink
{
    private const string Url = "https://steamcommunity.com/sharedfiles/filedetails/?id=3857092110";
    public const string Tip = "Opens the Route Autopilot script on the Steam Workshop: subscribe, then pick it in a programmable block's Edit > Browse Scripts.";

    /// <summary>In the Steam overlay, or the web browser (the game asks first) when the overlay is off.</summary>
    public static void Open()
    {
        try { MyGuiSandbox.OpenUrl(Url, UrlOpenMode.SteamOrExternalWithConfirm); }
        catch (Exception e) { MyLog.Default?.WriteLineAndConsole("SDX2_RoutePlanner: can't open the Workshop link: " + e.Message); }
    }
}
