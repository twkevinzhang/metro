using System;
using System.Collections.Generic;
using Godot;

namespace OpenCity.Game;

/// <summary>What the interface has more of, or does otherwise, when it is played with fingers.</summary>
public partial class Hud
{
    /// <summary>A panel whose content scrolls when there is no room for all of it.</summary>
    private readonly Dictionary<PanelContainer, (ScrollContainer Scroll, Control Body)> _folds = [];

    /// <summary>Puts what is in a panel into a scrolling box; with a mouse there is room enough and the panel stays as it is.</summary>
    private void Fold(PanelContainer panel)
    {
        if (!TouchMode.On) return;
        var body = panel.GetChild<Control>(0);
        panel.RemoveChild(body);
        var scroll = new ScrollContainer
        {
            HorizontalScrollMode = ScrollContainer.ScrollMode.ShowNever,
            VerticalScrollMode = ScrollContainer.ScrollMode.ShowNever,
            ScrollDeadzone = (int)TouchMode.Slop,
            ScrollHintMode = ScrollContainer.ScrollHintModeEnum.All,
            MouseFilter = Control.MouseFilterEnum.Pass,
        };
        body.SizeFlagsHorizontal = body.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        panel.AddChild(scroll);
        scroll.AddChild(body);
        _folds[panel] = (scroll, body);
    }

    /// <summary>Gives a panel the size of its content, or of the room there is.</summary>
    private void FitFold(PanelContainer panel, Vector2 room)
    {
        if (!_folds.TryGetValue(panel, out var fold)) return;
        room -= panel.GetThemeStylebox("panel").GetMinimumSize();
        fold.Scroll.CustomMinimumSize = fold.Body.GetCombinedMinimumSize().Min(room.Max(Vector2.Zero));
    }

    /// <summary>The toolbar button to scroll to, once everything stands where the last scroll put it.</summary>
    private Control? _reveal;

    private void Reveal()
    {
        if (_reveal is null || !_folds.TryGetValue(_toolbar, out var fold)) return;
        fold.Scroll.EnsureControlVisible(_reveal);
        _reveal = null;
    }
}
