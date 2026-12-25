using System.Collections.Generic;
using System.Linq;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>
/// The end of the metro and bus trays: which line the next stop goes on, or, while a line is drawn by hand,
/// how far it has got and the buttons that open it.
/// </summary>
public partial class LinkRow : HBoxContainer
{
    private const int PerRow = 4;
    private readonly ToolController _tools;
    private readonly bool _bus;
    private readonly GridContainer _lines = new() { Columns = PerRow, SizeFlagsVertical = SizeFlags.ShrinkCenter };
    private readonly HBoxContainer _drawn = new() { SizeFlagsVertical = SizeFlags.ShrinkCenter };
    private readonly Label _count;
    private readonly Button _open, _loop, _drop;
    private readonly List<(int Id, int Color, int Stops)> _shown = [];
    private readonly Dictionary<int, Button> _chips = [];
    private bool _full;
    private int _language = -1;

    internal LinkRow(ToolController tools, bool bus)
    {
        (_tools, _bus) = (tools, bus);
        AddThemeConstantOverride("separation", 10);
        AddChild(new VSeparator());
        _lines.AddThemeConstantOverride("h_separation", 6);
        _lines.AddThemeConstantOverride("v_separation", 6);
        AddChild(_lines);
        _drawn.AddThemeConstantOverride("separation", 8);
        AddChild(_drawn);
        _count = Hud.NewLabel(_drawn, 16);
        _count.CustomMinimumSize = new Vector2(52, 0);
        _open = Act("transfer", new Color(0.55f, 0.85f, 0.55f), () => _tools.OpenDrawn(false));
        _loop = Act("restart", new Color(0.55f, 0.8f, 1f), () => _tools.OpenDrawn(true));
        _drop = Act("cross", null, _tools.DropDrawn);
        Visible = false;
    }

    private Button Act(string icon, Color? tint, System.Action does)
    {
        var b = Hud.NewButton(_drawn, icon, tint, 24);
        b.ExpandIcon = false;
        b.IconAlignment = HorizontalAlignment.Left;
        b.AddThemeConstantOverride("icon_max_width", 24);
        b.AddThemeFontSizeOverride("font_size", 15);
        b.CustomMinimumSize = new Vector2(0, 44);
        b.Pressed += does;
        return b;
    }

    internal Vector2 OpenPoint => _open.GetGlobalRect().GetCenter();
    internal Vector2 LoopPoint => _loop.GetGlobalRect().GetCenter();
    internal Vector2 ChipPoint(int line) => _chips[line].GetGlobalRect().GetCenter();

    internal void Refresh()
    {
        var tool = _tools.Tool;
        var linking = ToolController.Links(tool) && tool == (_bus ? Tool.BusStop : Tool.Station);
        var drawing = tool == (_bus ? Tool.BusLine : Tool.MetroLine);
        Visible = linking || drawing;
        _lines.Visible = linking;
        _drawn.Visible = drawing;
        if (linking) RefreshLines();
        if (!drawing) return;
        _count.Text = string.Format(L10n.T("link.stops"), _tools.Drawn);
        var extends = _tools.Extending >= 0;
        Say(_open, extends ? "link.extend" : "link.open", _tools.Ready.Open);
        Say(_loop, "link.loop", _tools.Ready.Loop);
        _drop.TooltipText = L10n.T("link.drop");
        _drop.Disabled = _tools.Drawn == 0;
        _drop.Modulate = new Color(1, 1, 1, _drop.Disabled ? 0.35f : 1);
    }

    private static void Say(Button b, string key, bool ready)
    {
        b.Text = L10n.T(key);
        b.TooltipText = L10n.Tip(key);
        b.Disabled = !ready;
        b.Modulate = new Color(1, 1, 1, ready ? 1 : 0.35f);
    }

    private void RefreshLines()
    {
        if (_chips.Count == 0 || _full != _tools.LinesFull || _language != Settings.Language || !_shown.SequenceEqual(_tools.LinkLines))
        {
            (_full, _language) = (_tools.LinesFull, Settings.Language);
            _shown.Clear();
            _shown.AddRange(_tools.LinkLines);
            _chips.Clear();
            foreach (var c in _lines.GetChildren())
            {
                _lines.RemoveChild(c);
                c.QueueFree();
            }
            foreach (var (id, color, stops) in _shown)
            {
                var chip = Chip(id, "choiceOn", _bus ? Palette.BusLine(color) : Palette.MetroLine(color), stops.ToString());
                chip.TooltipText = string.Format(L10n.T("link.to"), stops);
            }
            var fresh = Chip(-1, "plus", null, L10n.T("link.new"));
            fresh.TooltipText = _full ? string.Format(L10n.T("link.full"), _bus ? BusNetwork.MaxLines : MetroNetwork.MaxLines) : L10n.Tip("link.new");
            fresh.Disabled = _full;
            fresh.Modulate = new Color(1, 1, 1, _full ? 0.35f : 1);
        }
        foreach (var (id, chip) in _chips) chip.SetPressedNoSignal(id == _tools.LinkTo);
    }

    private Button Chip(int id, string icon, Color? tint, string text)
    {
        var b = Hud.NewButton(_lines, icon, tint, 20, toggle: true);
        b.ExpandIcon = false;
        b.IconAlignment = HorizontalAlignment.Left;
        b.AddThemeConstantOverride("icon_max_width", 20);
        b.AddThemeFontSizeOverride("font_size", 15);
        b.Text = text;
        b.CustomMinimumSize = new Vector2(62, 36);
        b.Pressed += () =>
        {
            _tools.PickLink(id);
            foreach (var (other, chip) in _chips) chip.SetPressedNoSignal(other == id);
        };
        _chips[id] = b;
        return b;
    }
}
