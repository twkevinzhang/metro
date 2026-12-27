using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>
/// The player does one thing at a time, and one panel serves it: a map with its tools, the card of a line, or one of those opened here.
/// Only what is about the map in hand keeps it company, such as the card of a building or the tray of tools.
/// </summary>
public partial class Hud
{
    private PanelContainer[] Panels => [_wants, _jump, _settings];

    /// <summary>Opens a panel of its own: the map, the tool and whatever else was open make way.</summary>
    private void Open(PanelContainer panel)
    {
        // on the start screen and among the saves there is nothing to put down
        if (!Covered) _main.Tools.SetTool(Tool.Inspect);
        foreach (var other in Panels)
            if (other != panel) Shut(other);
        panel.Visible = true;
        if (panel == _settings) _gear.SetPressedNoSignal(true);
    }

    private void Shut(PanelContainer panel)
    {
        panel.Visible = false;
        if (panel == _settings) _gear.SetPressedNoSignal(false);
    }

    private void OpenOrShut(PanelContainer panel)
    {
        if (panel.Visible) Shut(panel);
        else Open(panel);
    }

    /// <summary>Puts away whatever <see cref="Open"/> has opened, for a map, a tool or a building; false when there was nothing.</summary>
    public bool ShutPanels()
    {
        var any = false;
        foreach (var p in Panels)
        {
            any |= p.Visible;
            Shut(p);
        }
        return any;
    }

    /// <summary>For the automated tour: every panel on screen that is a situation of its own.</summary>
    internal string PanelsOpen()
    {
        var open = new System.Collections.Generic.List<string>();
        foreach (var (p, name) in new[] { (_domain, "map"), (_line, "line"), (_wants, "demand"), (_jump, "jump"), (_settings, "settings") })
            if (p.IsVisibleInTree()) open.Add(name);
        return open.Count == 0 ? "-" : string.Join('+', open);
    }

    /// <summary>For the automated tour: by how much the open tray or its adviser covers the panel beside it, in pixels of height; 0 when neither is in the other's way.</summary>
    internal float TrayOverPanel()
    {
        foreach (var (_, tray) in _flyouts)
            if (tray.IsVisibleInTree() && _domain.IsVisibleInTree())
                return Mathf.Max(0, _domain.GetGlobalRect().End.Y - Mathf.Min(tray.GetGlobalRect().Position.Y, _adviser.Visible ? _adviser.Position.Y : float.MaxValue));
        return 0;
    }
}
