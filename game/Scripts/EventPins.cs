using System;
using System.Collections.Generic;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>Over the map: a pin on every place the event in hand can be held at, to be clicked, and over each venue what is booked there and how soon.</summary>
public partial class EventPins : Control
{
    private const float Height = 60;
    private static readonly Color Dark = new(0.07f, 0.09f, 0.12f, 0.92f), Plain = new(1, 1, 1, 0.92f);

    private sealed class Pin
    {
        public Button Button = null!;
        public Label Text = null!;
        public TextureRect Icon = null!;
        public StyleBoxFlat Face = null!;
        public (int Venue, Booking? Booked) Of;
        public bool Lit;
    }

    private readonly List<Pin> _pins = [];
    private readonly Action<int> _picked;
    private readonly Dictionary<int, float> _stacked = [];
    private Booking? _new;
    private int _used;
    private Rect2 _tray;
    private readonly List<Rect2> _taken = [];

    /// <param name="picked">A place was clicked to hold the event at.</param>
    public EventPins(Action<int> picked)
    {
        _picked = picked;
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.FullRect);
    }

    /// <summary>This one was booked just now: its pin jumps up.</summary>
    public void Welcome(Booking b) => _new = b;

    /// <summary>Where a venue's pin stands on the screen (for the automated playtest).</summary>
    internal Vector2? PointOf(int venue)
    {
        for (var i = 0; i < _used; i++)
            if (_pins[i].Button.Visible && _pins[i].Of == (venue, null)) return _pins[i].Button.GetGlobalRect().GetCenter();
        return null;
    }

    /// <param name="tray">What hides the map while a place is being picked: no pin to click is left under it, nor out of the picture.</param>
    public void Show(HudData d, EventKind? inHand, int chosen, Camera3D cam, Rect2 tray)
    {
        _tray = tray;
        _used = 0;
        _stacked.Clear();
        _taken.Clear();
        // the count of who has got in stands over the venue of the event under way
        if (d.EventOn is { Venue: >= 0 } on) _stacked[on.Venue] = 44;
        if (inHand is { } kind)
        {
            var number = 0;
            var many = d.EventPlaces.FindAll(p => p.Kind == kind).Count > 1;
            foreach (var p in d.EventPlaces)
            {
                if (p.Kind != kind) continue;
                number++;
                var picked = p.Id == chosen;
                Put((p.Id, null), kind, many ? number.ToString() : "", picked ? EventPanel.Tint : Plain, picked ? Dark : EventPanel.Tint.Darkened(0.35f), picked ? Dark : new Color(0.15f, 0.17f, 0.2f), CivicRenderer.Center(p.Cell, p.Size), cam);
            }
        }
        foreach (var b in d.Booked)
        {
            if (b == d.EventOn || b.Venue < 0) continue;
            var at = d.EventPlaces.FindIndex(p => p.Id == b.Venue && p.Kind == b.Kind);
            if (at < 0) continue;
            var (_, _, cell, size) = d.EventPlaces[at];
            Put((b.Venue, b), b.Kind, $"{EventPanel.Name(b.Kind, b.Size)}  {EventPanel.Until(b, d.Day)}", Dark, EventPanel.Tint, Colors.White, CivicRenderer.Center(cell, size), cam);
        }
        for (var i = _used; i < _pins.Count; i++) _pins[i].Button.Visible = false;
    }

    private void Put((int Venue, Booking? Booked) of, EventKind kind, string text, Color face, Color icon, Color ink, Vector3 ground, Camera3D cam)
    {
        if (_used == _pins.Count) _pins.Add(NewPin());
        var pin = _pins[_used++];
        var world = ground + Vector3.Up * Height;
        pin.Button.Visible = !cam.IsPositionBehind(world);
        if (pin.Of != of) (pin.Of, pin.Lit, pin.Button.Scale) = (of, false, Vector2.One);
        pin.Button.MouseFilter = of.Booked is null ? MouseFilterEnum.Stop : MouseFilterEnum.Ignore;
        pin.Face.BgColor = pin.Lit && face == Plain ? Colors.White : face;
        pin.Icon.Texture = Icons.Texture(EventPanel.Icon(kind), 44, icon);
        pin.Text.Text = text;
        pin.Text.Visible = text.Length > 0;
        pin.Text.AddThemeColorOverride("font_color", ink);
        var row = pin.Text.GetParent<Control>();
        pin.Button.Size = pin.Button.CustomMinimumSize = row.GetCombinedMinimumSize() + new Vector2(22, 14);
        row.Position = new Vector2(11, 7);
        row.Size = row.GetCombinedMinimumSize();
        var up = _stacked.GetValueOrDefault(of.Venue);
        _stacked[of.Venue] = up + pin.Button.Size.Y + 6;
        pin.Button.PivotOffset = new Vector2(pin.Button.Size.X / 2, pin.Button.Size.Y);
        pin.Button.Position = cam.UnprojectPosition(world) - pin.Button.PivotOffset - new Vector2(0, up);
        if (of.Booked is null)
        {
            var at = new Rect2(Reachable(pin.Button.Position, pin.Button.Size), pin.Button.Size);
            // side by side with those already there, or one would hide the other
            for (var i = 0; i < _taken.Count; i++)
                if (_taken[i].Intersects(at)) (at.Position, i) = (new Vector2(_taken[i].End.X + 4, at.Position.Y), -1);
            _taken.Add(at);
            pin.Button.Position = at.Position;
            // it grows under the mouse
            pin.Button.Scale = Vector2.One * (pin.Lit ? 1.25f : 1);
        }
        else if (of.Booked == _new)
        {
            _new = null;
            pin.Button.Scale = Vector2.One * 0.2f;
            pin.Button.CreateTween().TweenProperty(pin.Button, "scale", Vector2.One, 0.7f).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        }
    }

    /// <summary>Where a pin can be clicked: where it belongs, or else at the nearest edge of what is in sight above the tray.</summary>
    private Vector2 Reachable(Vector2 at, Vector2 size)
    {
        const float left = 240, top = 120, margin = 24;
        var inSight = new Rect2(left, top, Size.X - left - margin, Size.Y - top - 90);
        var pin = new Rect2(at, size);
        if (inSight.Encloses(pin) && !_tray.Intersects(pin)) return at;
        return at.Clamp(new Vector2(left, top), new Vector2(Size.X - margin - size.X, Mathf.Max(top, _tray.Position.Y - size.Y - margin)));
    }

    private Pin NewPin()
    {
        var pin = new Pin { Of = (-1, null) };
        var b = pin.Button = new Button { FocusMode = FocusModeEnum.None, MouseDefaultCursorShape = CursorShape.PointingHand };
        pin.Face = new StyleBoxFlat
        {
            CornerRadiusTopLeft = 16, CornerRadiusTopRight = 16, CornerRadiusBottomLeft = 16, CornerRadiusBottomRight = 16,
            BorderWidthLeft = 2, BorderWidthRight = 2, BorderWidthTop = 2, BorderWidthBottom = 2, BorderColor = EventPanel.Tint,
            ShadowColor = new Color(0, 0, 0, 0.35f), ShadowSize = 6, AntiAliasing = true,
        };
        foreach (var state in new[] { "normal", "hover", "pressed" }) b.AddThemeStyleboxOverride(state, pin.Face);
        AddChild(b);
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 6);
        b.AddChild(row);
        pin.Icon = Hud.NewIcon(row, "music", 22);
        pin.Text = Hud.NewLabel(row, 15);
        b.MouseEntered += () => pin.Lit = true;
        b.MouseExited += () => pin.Lit = false;
        b.Pressed += () =>
        {
            if (pin.Of.Booked is null) _picked(pin.Of.Venue);
        };
        return pin;
    }
}
