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
    /// <summary>As many as fill the height of the cards beside them, and when they are squeezed to fit in two columns.</summary>
    private const int Roomy = 5, Tight = 7;
    private readonly ToolController _tools;
    private readonly bool _bus;
    private readonly System.Action<int> _delete;
    private readonly HBoxContainer _lines = new();
    private readonly HBoxContainer _drawn = new() { SizeFlagsVertical = SizeFlags.ShrinkCenter };
    private readonly Label _count;
    private readonly Button _open, _loop, _drop;
    private readonly List<(int Id, int Color, int Stops, bool Loop)> _shown = [];
    private readonly Dictionary<int, LineStrip> _strips = [];
    private bool _full;
    private int _language = -1;

    internal LinkRow(ToolController tools, bool bus, System.Action<int> delete)
    {
        (_tools, _bus, _delete) = (tools, bus, delete);
        AddThemeConstantOverride("separation", 10);
        AddChild(new VSeparator());
        _lines.AddThemeConstantOverride("separation", 6);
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
    internal Vector2 StripPoint(int line) => _strips[line].GetGlobalRect().GetCenter();

    internal Vector2 BinPoint(int line) => _strips[line].BinPoint;

    internal void Refresh()
    {
        var tool = _tools.Tool;
        var linking = ToolController.Links(tool) && tool == (_bus ? Tool.BusStop : Tool.Station);
        var drawing = tool == (_bus ? Tool.BusLine : Tool.MetroLine);
        Visible = linking || drawing;
        _lines.Visible = linking;
        _drawn.Visible = drawing;
        if (linking) RefreshLines();
        // the line pointed at in the tray stands out on the map
        var lit = -1;
        if (linking)
            foreach (var (id, strip) in _strips)
                if (strip.Pointed() && id >= 0) lit = id;
        if (tool == (_bus ? Tool.BusStop : Tool.Station)) _tools.Lit = lit;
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
        if (_strips.Count == 0 || _full != _tools.LinesFull || _language != Settings.Language || !_shown.SequenceEqual(_tools.LinkLines))
        {
            (_full, _language) = (_tools.LinesFull, Settings.Language);
            _shown.Clear();
            _shown.AddRange(_tools.LinkLines);
            _strips.Clear();
            foreach (var c in _lines.GetChildren())
            {
                _lines.RemoveChild(c);
                c.QueueFree();
            }
            foreach (var (id, color, stops, loop) in _shown)
            {
                var strip = Put(id, LineStrip.Of(_bus ? Palette.BusLine(color) : Palette.MetroLine(color), stops, loop));
                strip.TooltipText = string.Format(L10n.T("link.to"), stops);
                strip.Removable(twice: _bus, () => _delete(id));
            }
            var fresh = Put(-1, LineStrip.Fresh());
            fresh.TooltipText = _full ? string.Format(L10n.T("link.full"), _bus ? BusNetwork.MaxLines : MetroNetwork.MaxLines) : L10n.Tip("link.new");
            fresh.Disabled = _full;
            fresh.Modulate = new Color(1, 1, 1, _full ? 0.35f : 1);
        }
        _strips[-1].Begin(_bus ? Palette.BusLine(_tools.NextColor) : Palette.MetroLine(_tools.NextColor), _tools.LineBegun);
        foreach (var (id, strip) in _strips) strip.SetPressedNoSignal(id == _tools.LinkTo);
    }

    private LineStrip Put(int id, LineStrip strip)
    {
        var many = _shown.Count + 1 > Roomy;
        if (many) strip.Squeeze();
        if (_strips.Count % (many ? Tight : Roomy) == 0)
        {
            var next = new VBoxContainer { Alignment = AlignmentMode.Center };
            next.AddThemeConstantOverride("separation", many ? 2 : 4);
            _lines.AddChild(next);
        }
        _lines.GetChild(-1).AddChild(strip);
        strip.Pressed += () =>
        {
            _tools.PickLink(id);
            foreach (var (other, s) in _strips) s.SetPressedNoSignal(other == id);
        };
        return _strips[id] = strip;
    }
}
