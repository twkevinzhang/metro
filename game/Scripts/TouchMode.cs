using System;
using System.Linq;
using Godot;

namespace OpenCity.Game;

/// <summary>Whether the game is played with fingers, and the sizes that go with it. One unit of the interface is then 0.8 dp.</summary>
public static class TouchMode
{
    /// <summary>On a phone, in a phone's browser, or with --touch for a look at it on a computer.</summary>
    public static bool On { get; } = OS.HasFeature("android") || OS.HasFeature("web_android") || OS.GetCmdlineUserArgs().Contains("--touch");

    /// <summary>The least side of anything that can be pressed: 48 dp.</summary>
    public const float Finger = 60;
    /// <summary>How far a finger strays and still taps: 8 dp.</summary>
    public const float Slop = 10;
    /// <summary>How near the border of the screen a drag moves the map along: 48 dp.</summary>
    public const float Edge = 60;

    private const float DpPerUnit = 0.8f;
    /// <summary>The short side of a Pixel 10a, which --touch pretends to be.</summary>
    private const float PretendDp = 411;
    /// <summary>The short side of the interface as it is laid out for a mouse.</summary>
    private const float Plain = 900;

    private static bool Phone => OS.HasFeature("mobile") || OS.HasFeature("web_android");

    public static void Apply(Window window)
    {
        if (!On) return;
        var dp = Phone ? Math.Min(window.Size.X, window.Size.Y) * 160f / DisplayServer.ScreenGetDpi() : PretendDp;
        window.ContentScaleFactor = Plain / (dp / DpPerUnit);
        // a mouse stands in for a finger, and lists scroll as they do on a touch screen
        if (!Phone) Input.EmulateTouchFromMouse = true;
    }

    /// <summary>The size asked for, made large enough for a finger.</summary>
    public static Vector2 AtLeast(float w, float h) => On ? new Vector2(Math.Max(w, Finger), Math.Max(h, Finger)) : new Vector2(w, h);

    /// <summary>Makes a control of its size, or a finger's; a drag that begins on it scrolls the list it is in.</summary>
    public static T Fit<T>(T c) where T : Control
    {
        if (!On) return c;
        c.CustomMinimumSize = AtLeast(c.CustomMinimumSize.X, c.CustomMinimumSize.Y);
        if (c is BaseButton) c.MouseFilter = Control.MouseFilterEnum.Pass;
        return c;
    }

    /// <summary>The part of the screen panels may use, clear of the camera hole and the rounded corners.</summary>
    public static Rect2 Safe(Window window, Vector2 view)
    {
        const float m = 16;
        var free = new Rect2(m, m, view.X - 2 * m, view.Y - 2 * m);
        if (!On || !Phone) return free;
        Rect2 safe = DisplayServer.GetDisplaySafeArea();
        if (!safe.HasArea()) return free;
        var scale = view / window.Size;
        return free.Intersection(new Rect2(safe.Position * scale, safe.Size * scale));
    }
}
