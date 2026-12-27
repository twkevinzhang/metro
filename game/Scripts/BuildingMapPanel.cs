using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>
/// What the bands on the map of one building mean and how its trips ended: over the last 24 hours, or on one of the
/// last bad days of a derelict building, which can be picked here.
/// </summary>
public partial class BuildingMapPanel : VBoxContainer
{
    private static readonly Color Soft = new(0.8f, 0.85f, 0.92f);
    private static readonly ShopMode[] Order = [ShopMode.Walk, ShopMode.Metro, ShopMode.Bus, ShopMode.Car];

    private readonly BuildingWatch _watch;
    private int _version = -1;

    public BuildingMapPanel(BuildingWatch watch)
    {
        _watch = watch;
        AddThemeConstantOverride("separation", 4);
    }

    /// <summary>Makes the panel anew when there is something else to show.</summary>
    public void Refresh()
    {
        Visible = _watch.Centre != BuildingWatch.Nobody;
        if (_version == _watch.Version) return;
        _version = _watch.Version;
        foreach (var c in GetChildren())
        {
            RemoveChild(c);
            c.QueueFree();
        }
        if (_watch.Trips is not { } trips) return;
        if (_watch.Days.Length > 0) PickDay();
        var ways = trips.Ways(_watch.View);
        if (_watch.View == TripView.Freight) Band(Row("truck", CommuteRenderer.Tint[(int)ShopMode.Car].Lightened(0.25f), "past.lorries", trips.Delivered + trips.Undelivered), CommuteRenderer.Tint[(int)ShopMode.Car]);
        else
            foreach (var mode in Order)
            {
                // nobody goes to a mall by some of them
                if (ways.ByMode[(int)mode] == 0) continue;
                var tint = CommuteRenderer.Tint[(int)mode];
                Band(Row(CommuteRenderer.Icon[(int)mode], tint.Lightened(0.25f), "commute." + mode, ways.ByMode[(int)mode], "past.mode.d"), tint);
            }
        if (ways.Stretches.Any(s => s.Jam > CommuteRenderer.ShownJam)) Jam();
        AddChild(new HSeparator());
        switch (_watch.View)
        {
            case TripView.Commute:
                Row("tickOn", Palette.Good, "past.arrived", trips.Arrived);
                Row("clock", Soft, "past.late", trips.Late);
                if (_watch.Day is { NeverLeft: > 0 } day) Row("zoneR", Soft, "past.neverLeft", day.NeverLeft);
                break;
            case TripView.Freight:
                Row("tickOn", Palette.Good, "past.delivered", trips.Delivered);
                Row("jam", Soft, "past.undelivered", trips.Undelivered);
                if (trips.HaulRatio > 0) Row("clock", Soft, "past.ratio", trips.HaulRatio < 1.15f ? L10n.T("freight.clear") : string.Format(L10n.T("freight.slow"), trips.HaulRatio.ToString("0.0")));
                if (_watch.Day is { Stranded: >= 0.01f } stuck) Row("box", Soft, "past.stranded", $"{stuck.Stranded * 100:0}%");
                break;
            default:
                Row("bag", Palette.Good, "past.served", trips.Served);
                if (trips.Outside > 0) Row("people", Soft, "past.outsiders", trips.Outside);
                Row("box", Soft, "past.empty", trips.LeftEmpty);
                Row("jam", Soft, "past.missed", trips.Missed);
                if (_watch.Day is { Needed: > 0 } mall) Row("people", Soft, "past.needed", mall.Needed);
                break;
        }
    }

    private void PickDay()
    {
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Stop, TooltipText = L10n.Tip("past.day") };
        row.AddThemeConstantOverride("separation", 4);
        AddChild(row);
        var name = Hud.NewLabel(row, 14, Soft);
        name.Text = L10n.T("past.day");
        name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var group = new ButtonGroup();
        for (var i = 0; i < _watch.Days.Length; i++)
        {
            var index = i;
            var b = new Button { Text = (_watch.Days[i].Day + 1).ToString(), ToggleMode = true, ButtonGroup = group, ButtonPressed = _watch.Days[i] == _watch.Day, FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(38, 28), TooltipText = string.Format(L10n.T("past.day.n"), _watch.Days[i].Day + 1) };
            b.AddThemeFontSizeOverride("font_size", 14);
            foreach (var (state, alpha) in new[] { ("normal", 0.08f), ("hover", 0.18f), ("pressed", 0f), ("hover_pressed", 0f) })
                b.AddThemeStyleboxOverride(state, new StyleBoxFlat { BgColor = alpha > 0 ? new Color(1, 1, 1, alpha) : new Color(0.3f, 0.6f, 1f, 0.55f), CornerRadiusTopLeft = 6, CornerRadiusTopRight = 6, CornerRadiusBottomLeft = 6, CornerRadiusBottomRight = 6 });
            b.Pressed += () => _watch.Index = index;
            row.AddChild(b);
        }
    }

    /// <summary>What the stripe along a band says.</summary>
    private void Jam()
    {
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Stop, TooltipText = L10n.Tip("past.jam") };
        row.AddThemeConstantOverride("separation", 8);
        AddChild(row);
        var ramp = new Gradient { Offsets = [0f, 1f], Colors = [Domains.Mid, Domains.Bad] };
        row.AddChild(new TextureRect { MouseFilter = MouseFilterEnum.Ignore, Texture = new GradientTexture1D { Gradient = ramp, Width = 32 }, CustomMinimumSize = new Vector2(22, 6), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.Scale, SizeFlagsVertical = SizeFlags.ShrinkCenter });
        Hud.NewIcon(row, "jam", 18, Domains.Mid);
        Hud.NewLabel(row, 14, Soft).Text = L10n.T("past.jam");
    }

    private HBoxContainer Row(string icon, Color tint, string key, int count, string? about = null) => Row(icon, tint, key, count.ToString("#,0"), about);

    private HBoxContainer Row(string icon, Color tint, string key, string value, string? about = null)
    {
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Stop, TooltipText = about is null ? L10n.Tip(key) : $"{L10n.T(key)}\n{L10n.T(about)}" };
        row.AddThemeConstantOverride("separation", 8);
        AddChild(row);
        Hud.NewIcon(row, icon, 18, tint);
        var name = Hud.NewLabel(row, 14, Soft);
        name.Text = L10n.T(key);
        name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        Hud.NewLabel(row, 16).Text = value;
        return row;
    }

    private static void Band(HBoxContainer row, Color tint)
    {
        var band = new ColorRect { MouseFilter = MouseFilterEnum.Ignore, Color = tint, CustomMinimumSize = new Vector2(22, 6), SizeFlagsVertical = SizeFlags.ShrinkCenter };
        row.AddChild(band);
        row.MoveChild(band, 0);
    }
}
