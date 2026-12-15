using System;
using System.Collections.Generic;
using Godot;

namespace OpenCity.Game;

/// <summary>People waiting at each stop of one line: a bar per stop in the line's order, red where one vehicle cannot take them all.</summary>
public partial class StopBars : Control
{
    private const float NumberRoom = 14;
    private readonly List<int> _waiting = new();
    private int _capacity = 1;
    private Color _tint;

    public void Set(List<int> waiting, int capacity, Color tint)
    {
        _waiting.Clear();
        _waiting.AddRange(waiting);
        _capacity = capacity;
        _tint = tint;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_waiting.Count == 0) return;
        // a handful of people must not look like a crowd: the scale starts at half a vehicle
        var top = Math.Max(_capacity / 2, 1);
        foreach (var n in _waiting) top = Math.Max(top, n);
        var slot = Size.X / _waiting.Count;
        var wide = Mathf.Clamp(slot * 0.7f, 2, 26);
        var room = Size.Y - NumberRoom;
        var font = GetThemeDefaultFont();
        if (top >= _capacity)
        {
            var y = Size.Y - room * _capacity / top;
            DrawDashedLine(new Vector2(0, y), new Vector2(Size.X, y), new Color(1, 1, 1, 0.35f), 1, 4);
        }
        for (var i = 0; i < _waiting.Count; i++)
        {
            var n = _waiting[i];
            var x = (i + 0.5f) * slot;
            var tall = Mathf.Max(2, room * n / top);
            var c = n == 0 ? new Color(1, 1, 1, 0.2f) : n > _capacity ? Palette.Bad : _tint;
            DrawRect(new Rect2(x - wide / 2, Size.Y - tall, wide, tall), c);
            if (n == 0) continue;
            var text = n.ToString();
            var w = font.GetStringSize(text, HorizontalAlignment.Left, -1, 12).X;
            if (w <= slot) DrawString(font, new Vector2(x - w / 2, Size.Y - tall - 3), text, HorizontalAlignment.Left, -1, 12);
        }
    }
}
