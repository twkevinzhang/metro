using System;
using Godot;

namespace OpenCity.Game;

/// <summary>What a browser needs that a computer or a phone does not.</summary>
public static class Web
{
    public static bool On { get; } = OperatingSystem.IsBrowser();

    /// <summary>Put there by scripts/export-web.sh: a browser lends no font of its own.</summary>
    private const string FontPath = "res://assets/web-font.ttf";

    public static Font? Cjk() => On ? GD.Load<Font>(FontPath) : null;

    /// <summary>The time on the player's clock, which .NET in a browser takes for UTC.</summary>
    public static DateTime Now => On ? DateTime.UtcNow.AddMinutes(Time.GetTimeZoneFromSystem()["bias"].AsInt32()) : DateTime.Now;

    /// <summary>Files written by .NET stay in memory until the engine closes one of its own; then all of them last. Call after a save is written or deleted.</summary>
    public static void KeepFiles()
    {
        if (!On) return;
        using var f = FileAccess.Open("user://.kept", FileAccess.ModeFlags.Write);
        f?.Store8(1);
    }
}
