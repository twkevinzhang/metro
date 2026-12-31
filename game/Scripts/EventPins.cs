using System.Collections.Generic;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>Over the map: a pin on each place where something is booked, with what it is and how soon.</summary>
public partial class EventPins : Control
{
    private const float Height = 60;
    private static readonly Color Dark = new(0.07f, 0.09f, 0.12f, 0.92f);

    private sealed class Pin
    {
        public PanelContainer Box = null!;
        public Label Text = null!;
        public TextureRect Icon = null!;
        public Booking? Of;
    }

    private readonly List<Pin> _pins = [];
    private readonly Dictionary<int, float> _stacked = [];
    private Booking? _new;

    public EventPins()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.FullRect);
    }

    /// <summary>This one was booked just now: its pin jumps up.</summary>
    public void Welcome(Booking b) => _new = b;

    public void Show(HudData d, Camera3D cam)
    {
        var used = 0;
        _stacked.Clear();
        // the count of who has got in stands over the venue of the event under way
        if (d.EventOn is { Venue: >= 0 } on) _stacked[on.Venue] = 44;
        for (var i = 0; i < d.Booked.Count; i++)
        {
            var b = d.Booked[i];
            if (b == d.EventOn || d.BookedAt[i] is not { } lot) continue;
            if (used == _pins.Count) _pins.Add(NewPin());
            Put(_pins[used++], b, d.Day, CivicRenderer.Center(lot.Cell, lot.Size) + Vector3.Up * Height, cam);
        }
        for (; used < _pins.Count; used++) _pins[used].Box.Visible = false;
    }

    private void Put(Pin pin, Booking b, int today, Vector3 world, Camera3D cam)
    {
        var box = pin.Box;
        box.Visible = !cam.IsPositionBehind(world);
        if (pin.Of != b) (pin.Of, box.Scale) = (b, Vector2.One);
        pin.Icon.Texture = Icons.Texture(EventPanel.Icon(b.Kind), 44, EventPanel.Tint);
        pin.Text.Text = $"{EventPanel.Name(b.Kind, b.Size)}  {EventPanel.Until(b, today)}";
        box.Size = Vector2.Zero;
        var up = _stacked.GetValueOrDefault(b.Venue);
        _stacked[b.Venue] = up + box.Size.Y + 6;
        box.PivotOffset = new Vector2(box.Size.X / 2, box.Size.Y);
        box.Position = cam.UnprojectPosition(world) - box.PivotOffset - new Vector2(0, up);
        if (b != _new) return;
        _new = null;
        box.Scale = Vector2.One * 0.2f;
        box.CreateTween().TweenProperty(box, "scale", Vector2.One, 0.7f).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
    }

    private Pin NewPin()
    {
        var pin = new Pin { Box = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore } };
        pin.Box.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = Dark,
            CornerRadiusTopLeft = 16, CornerRadiusTopRight = 16, CornerRadiusBottomLeft = 16, CornerRadiusBottomRight = 16,
            BorderWidthLeft = 2, BorderWidthRight = 2, BorderWidthTop = 2, BorderWidthBottom = 2, BorderColor = EventPanel.Tint,
            ContentMarginLeft = 11, ContentMarginRight = 11, ContentMarginTop = 7, ContentMarginBottom = 7,
            ShadowColor = new Color(0, 0, 0, 0.35f), ShadowSize = 6, AntiAliasing = true,
        });
        AddChild(pin.Box);
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 6);
        pin.Box.AddChild(row);
        pin.Icon = Hud.NewIcon(row, "music", 22);
        pin.Text = Hud.NewLabel(row, 15);
        return pin;
    }
}
