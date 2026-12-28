using System.Globalization;
using Godot;

namespace OpenCity.Game;

/// <summary>
/// Swiping and pinching on a trackpad, or swiping over a mouse without a notched wheel. To a browser all of them are turns of
/// the wheel, and the engine takes them for that, so that swiping would zoom. Here they become the gestures they are in the app.
/// </summary>
public partial class WebGestures : Node
{
    /// <summary>What the engine on macOS makes of one point of a swipe.</summary>
    private const float SwipeScale = 0.03f;

    /// <summary>
    /// Keeps to itself what comes in fine steps, and adds it up until it is fetched; a notched wheel is left to the engine.
    /// Browsers report a swipe in points, and next to them the same three times over the other way round.
    /// </summary>
    private const string Listen = """
        (() => {
          const canvas = document.querySelector('canvas'), sum = { x: 0, y: 0, zoom: 0, atX: 0, atY: 0 };
          window.addEventListener('wheel', e => {
            if (e.target !== canvas) return;
            const fine = e.wheelDeltaY || e.wheelDeltaX
              ? e.wheelDeltaY === -3 * e.deltaY && e.wheelDeltaX === -3 * e.deltaX
              : e.deltaMode === 0;
            if (!fine && !e.ctrlKey) return;
            e.preventDefault();
            e.stopImmediatePropagation();
            const box = canvas.getBoundingClientRect();
            sum.atX = (e.clientX - box.x) * canvas.width / box.width;
            sum.atY = (e.clientY - box.y) * canvas.height / box.height;
            if (e.ctrlKey) sum.zoom -= Math.max(-12, Math.min(12, e.deltaY)) / 100;
            else { sum.x += e.deltaX; sum.y += e.deltaY; }
          }, { capture: true, passive: false });
          window.openCityGestures = () => {
            if (!sum.x && !sum.y && !sum.zoom) return '';
            const all = [sum.x, sum.y, sum.zoom, sum.atX, sum.atY].join(' ');
            sum.x = sum.y = sum.zoom = 0;
            return all;
          };
        })()
        """;

    public override void _Ready() => JavaScriptBridge.Eval(Listen, true);

    public override void _Process(double delta)
    {
        if (JavaScriptBridge.Eval("window.openCityGestures()", true).AsString() is not { Length: > 0 } made) return;
        var n = System.Array.ConvertAll(made.Split(' '), s => float.Parse(s, CultureInfo.InvariantCulture));
        var at = new Vector2(n[3], n[4]);
        if (n[0] != 0 || n[1] != 0) Input.ParseInputEvent(new InputEventPanGesture { Position = at, Delta = new Vector2(n[0], n[1]) * SwipeScale });
        if (n[2] != 0) Input.ParseInputEvent(new InputEventMagnifyGesture { Position = at, Factor = Mathf.Exp(n[2]) });
    }
}
