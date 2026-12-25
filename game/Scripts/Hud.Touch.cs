using System;
using System.Collections.Generic;
using System.Linq;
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

    // ---------- buttons for what the mouse and its other buttons do ----------
    private Button _ok = null!, _back = null!, _turnIt = null!, _level = null!;
    private Control _root = null!;

    private void BuildTouch(Control root)
    {
        _root = root;
        Button Round(string icon, Color? tint, float size, int px)
        {
            var b = NewButton(root, icon, tint, px);
            b.CustomMinimumSize = new Vector2(size, size);
            b.AddThemeStyleboxOverride("normal", Panel());
            b.AddThemeStyleboxOverride("hover", Panel());
            return b;
        }
        const float side = 72;
        _turnIt = Round("turn", null, side, 30);
        _back = Round("cross", null, side, 30);
        _ok = Round("check", Palette.Good, side, 34);
        _level = Round("level", null, TouchMode.Finger, 26);
        Tip(_turnIt, "Turn");
        _turnIt.Pressed += () => _main.Tools.Turn();
        _back.Pressed += () => _main.Tools.CancelDraft();
        _ok.Pressed += () => _main.Tools.ConfirmDraft();
        _why = new PanelContainer { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore, ThemeTypeVariation = "TooltipPanel", ZIndex = 100 };
        root.AddChild(_why);
        _whyText = new Label { ThemeTypeVariation = "TooltipLabel", MouseFilter = Control.MouseFilterEnum.Ignore };
        _why.AddChild(_whyText);
        // a tap levels the view, a pull up or down tilts it
        var pulled = 0f;
        _level.ButtonDown += () => pulled = 0;
        _level.GuiInput += e =>
        {
            if (e is not InputEventMouseMotion { ButtonMask: MouseButtonMask.Left } m) return;
            pulled += Math.Abs(m.Relative.Y);
            if (pulled > TouchMode.Slop) _main.Rig.TiltBy(m.Relative.Y);
        };
        _level.Pressed += () =>
        {
            if (pulled <= TouchMode.Slop) _main.Rig.Level();
        };
    }

    /// <summary>Does something when a control that is no button is clicked, or tapped: then only when the finger is lifted where it came down.</summary>
    internal static void OnTap(Control c, Action act)
    {
        if (!TouchMode.On)
        {
            c.GuiInput += e =>
            {
                if (e is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) return;
                act();
                c.AcceptEvent();
            };
            return;
        }
        // a list has to hear of the finger too, to scroll
        c.MouseFilter = Control.MouseFilterEnum.Pass;
        Vector2? down = null;
        c.GuiInput += e =>
        {
            if (e is not InputEventMouse m) return;
            var at = m.GlobalPosition;
            if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left } b)
            {
                // the phone took the finger away, for a call or a gesture of its own
                if (b.IsCanceled())
                {
                    down = null;
                    return;
                }
                var tapped = down is not null && !b.Pressed && !_told;
                // the buttons on it are pressed for themselves
                down = b.Pressed && !c.FindChildren("*", nameof(BaseButton), true, false).Any(n => ((Control)n).IsVisibleInTree() && ((Control)n).GetGlobalRect().HasPoint(at)) ? at : null;
                if (tapped) act();
            }
            else if (down is { } from && from.DistanceTo(at) > TouchMode.Slop) down = null;
        };
    }

    // ---------- holding a finger still says what is under it ----------
    private PanelContainer _why = null!;
    private Label _whyText = null!;
    /// <summary>The finger on the screen has been told something; lifting it presses nothing.</summary>
    private static bool _told;

    /// <summary>A finger came down: whatever was said is over.</summary>
    internal void Unexplain(bool pressed)
    {
        _why.Visible = false;
        if (pressed) _told = false;
    }

    internal void Explain(Vector2 at)
    {
        BaseButton? button = null;
        var text = "";
        for (var c = GetViewport().GuiGetHoveredControl(); c is not null && text == ""; c = c.GetParentControl())
        {
            button ??= c as BaseButton;
            text = c.TooltipText;
        }
        if (text == "") return;
        _told = true;
        // the button takes this for the start of a scroll and forgets that it was pressed
        button?.Notification((int)Control.NotificationScrollBegin);
        _whyText.Text = text;
        _why.Visible = true;
        _why.ResetSize();
        var free = TouchMode.Safe(GetWindow(), GetViewport().GetVisibleRect().Size);
        var above = at - new Vector2(_why.Size.X / 2, _why.Size.Y + 50);
        if (above.Y < free.Position.Y) above.Y = at.Y + 50;
        _why.Position = above.Clamp(free.Position, (free.End - _why.Size).Max(free.Position));
    }

    /// <summary>A panel or a button is at this point of the screen.</summary>
    public bool Covers(Vector2 at)
    {
        foreach (var n in _root.GetChildren())
            if (n is Control { Visible: true } c && (c == _card || c.MouseFilter != Control.MouseFilterEnum.Ignore) && c.GetGlobalRect().HasPoint(at)) return true;
        return false;
    }

    /// <summary>From the one that must be dealt with first to the one that can wait: only the first of them is on screen.</summary>
    private IEnumerable<Control> ByUrgency()
    {
        foreach (var p in new Control[] { _ask, _pay, _bankrupt, _start, _saves, _settings, _jump }) yield return p;
        yield return _eventTray;
        yield return _card;
        yield return _line;
        foreach (var (_, panel) in _flyouts) yield return panel;
        yield return _domain;
    }

    /// <summary>The panel that is on screen.</summary>
    private Control? _front;

    private void LayoutTouch(Rect2 free, float bottom)
    {
        _front = null;
        foreach (var p in ByUrgency())
        {
            if (!p.Visible || p == _front) continue;
            // the others are open still, only out of sight, and come back when it is closed
            if (_front is null && !(p == _eventTray && _events.Searching)) _front = p;
            else p.Position = new Vector2(-10_000, 0);
        }
        if (_front != _card) _leader.Visible = false;

        var tools = _main.Tools;
        var clear = _front is null || _front == _domain || _front == _card || _front == _line || _front == _eventTray;
        _ok.Visible = clear && tools.Confirmable;
        _back.Visible = clear && tools.Cancellable;
        _turnIt.Visible = clear && tools.CanTurn;
        _ok.Modulate = new Color(1, 1, 1, tools.Fits ? 1 : 0.45f);
        var y = bottom;
        foreach (var b in new[] { _ok, _back, _turnIt })
        {
            b.Size = b.CustomMinimumSize;
            y -= b.Size.Y;
            b.Position = new Vector2(free.End.X - b.Size.X, y);
            if (_front is not null && _front.GetGlobalRect().Intersects(b.GetGlobalRect())) b.Visible = false;
            y -= 8;
        }
        _level.Size = _level.CustomMinimumSize;
        _level.Position = new Vector2(_topRight.Position.X - 8 - _level.Size.X, free.Position.Y + (_topRight.Size.Y - _level.Size.Y) / 2);
    }

    /// <summary>One step back, as the phone's own back gesture asks for: from what lies on top to the plain city. False when there is nothing left to leave.</summary>
    public bool Back()
    {
        if (_main.Host.SkipProgress is not null) _main.Host.StopSkip();
        else if (_ask.Visible) Answer(false);
        else if (_pay.Visible) AnswerPay(false);
        // these want a choice
        else if (_bankrupt.Visible || _start.Visible) return false;
        else if (_saves.Visible)
        {
            if (_newWarn.Visible) ShowSaveList();
            else CloseSaves();
        }
        else if (_settings.Visible) _gear.ButtonPressed = false;
        else if (_jump.Visible) _jump.Visible = false;
        else if (_card.Visible || _line.Visible) _main.ClearSelection();
        else if (_main.Tools.Cancellable) _main.Tools.CancelDraft();
        else return false;
        return true;
    }

    /// <summary>The price and the reason stay above what is laid out on the map.</summary>
    private void RefreshTouch()
    {
        if (!_cost.Visible || _main.Tools.Hover is not { } h) return;
        _cost.ResetSize();
        var cam = _main.Rig.Camera;
        var world = new Vector3((h.X + 0.5f) * Sim.Grid.CellMeters, 0, (h.Y + 0.5f) * Sim.Grid.CellMeters);
        var free = TouchMode.Safe(GetWindow(), GetViewport().GetVisibleRect().Size);
        var at = cam.IsPositionBehind(world) ? free.GetCenter() : cam.UnprojectPosition(world);
        var low = new Vector2(free.Position.X, _time.Position.Y + _time.Size.Y + 8);
        var high = new Vector2(free.End.X, _toolbar.Position.Y - 8) - _cost.Size;
        _cost.Position = (at - new Vector2(_cost.Size.X / 2, _cost.Size.Y + 40)).Clamp(low, high.Max(low));
    }

    internal Vector2 OkPoint => _ok.GetGlobalRect().GetCenter();
    internal Vector2 BackPoint => _back.GetGlobalRect().GetCenter();
    internal Vector2 TurnItPoint => _turnIt.GetGlobalRect().GetCenter();
    internal Vector2 LevelPoint => _level.GetGlobalRect().GetCenter();
    internal void PickEvent(Sim.EventKind kind) => _events.Take(kind);
    internal bool EventsShown => _front == _eventTray;
    internal int EventVenue => _events.Venue;
    internal Vector2 SpeedPoint(Sim.GameSpeed s) => _speed[(int)s].GetGlobalRect().GetCenter();
    internal Vector2 SaveListed => ((Control)_saveRows.GetChild(0)).GlobalPosition;
    internal bool SavesOpen => _saves.Visible;
    internal bool SettingsOpen => _settings.Visible;
    internal bool SettingsShown => _front == _settings;
    internal bool CardShown => _front == _card;
    internal string? Explained => _why.Visible ? _whyText.Text : null;
    internal Vector2 GearPoint => _gear.GetGlobalRect().GetCenter();
    internal Control? ZoneRow()
    {
        var row = _domainBody.FindChildren("*", nameof(VBoxContainer), true, false).OfType<ZoneTable>().FirstOrDefault()?.GetChild<Control>(0);
        for (var p = row?.GetParentControl(); p is not null; p = p.GetParentControl())
            if (p is ScrollContainer scroll) scroll.EnsureControlVisible(row);
        return row;
    }
    internal bool OkShown => _ok.Visible;
}
