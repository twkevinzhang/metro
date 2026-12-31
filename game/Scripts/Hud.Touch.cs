using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OpenCity.Sim;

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

    /// <summary>How high a panel is with all of its content in sight.</summary>
    private float WholeHeight(PanelContainer panel) =>
        _folds.TryGetValue(panel, out var fold) ? fold.Body.GetCombinedMinimumSize().Y + panel.GetThemeStylebox("panel").GetMinimumSize().Y : panel.GetCombinedMinimumSize().Y;

    /// <summary>Keeps something that fills the screen clear of the camera hole and the corners.</summary>
    private static void Inset(Control c, Rect2 free, Vector2 view) =>
        (c.OffsetLeft, c.OffsetTop, c.OffsetRight, c.OffsetBottom) = (free.Position.X, free.Position.Y, free.End.X - view.X, free.End.Y - view.Y);

    /// <summary>The start screen and the saves, made to fit the room beside the buttons in the corner.</summary>
    private void FitWall(Rect2 free)
    {
        var view = GetViewport().GetVisibleRect().Size;
        if (_start.Visible)
        {
            var left = new Rect2(free.Position, free.Size - new Vector2(_topRight.Size.X + 8, 0));
            Inset(_startMiddle, left, view);
            _startCards.CustomMinimumSize = new Vector2(Mathf.Min(1120, left.Size.X), 0);
            var high = Mathf.Min(580, left.Size.Y - Between);
            foreach (var (row, share) in new[] { (0, 0.57f), (1, 0.43f) })
                foreach (var card in _startCards.GetChild(row).GetChildren()) ((Control)card).CustomMinimumSize = new Vector2(0, high * share);
        }
        if (!_saves.Visible) return;
        Inset(_saveMiddle, free, view);
        (_saveCorner.OffsetRight, _saveCorner.OffsetTop) = (free.End.X - view.X, free.Position.Y);
    }

    /// <summary>Three saves beside each other as wide as there is room; returns the size of the wall for rows this high.</summary>
    private Vector2 FitSaves(float high)
    {
        var free = TouchMode.Safe(GetWindow(), GetViewport().GetVisibleRect().Size).Size;
        // the cross in the corner is on one side only, but the wall stands in the middle
        var wide = Mathf.Min(1144, free.X - 2 * (_saveCorner.GetCombinedMinimumSize().X + 8));
        _saveWide = Mathf.Min(362, (wide - (SavesAcross - 1) * Between) / SavesAcross);
        var others = _otherCities.Visible ? _otherCities.GetCombinedMinimumSize().Y + 28 : 0;
        return new Vector2(wide, Mathf.Clamp(high, 0, free.Y - others));
    }

    // ---------- buttons for what the mouse and its other buttons do ----------
    private const int ToolsAcross = 3;
    /// <summary>How far the ground of the strip at the top is drawn inside what a finger can press of it.</summary>
    private const float StripInset = 12, TimeInset = 8, CornerInset = 10;

    private Button _ok = null!, _back = null!, _turnIt = null!, _level = null!, _build = null!, _look = null!, _mute = null!;
    private Label _date = null!;
    /// <summary>The tools are on screen though no kind of them is chosen yet.</summary>
    private bool _toolsOpen;
    /// <summary>The figures of the map are read while its tools wait.</summary>
    private bool _looking;
    /// <summary>The tool in hand: its picture, its name and what it is about to cost. A press leads back to the choices beside it.</summary>
    private Button _chip = null!;
    private TextureRect _chipFace = null!;
    private Label _chipCost = null!, _chipName = null!, _chipRun = null!;
    private readonly Dictionary<(Tool, bool Variant), (Texture2D Face, string Key)> _faces = [];
    private Control _root = null!;
    /// <summary>Which line a new station or stop goes on. With a mouse that is in the tray, which is folded away here once its tool is in hand.</summary>
    private HBoxContainer? _lineChoice;
    private PanelContainer _lineChoices = null!;

    private static GridContainer Columns(int across, int apart)
    {
        var g = new GridContainer { Columns = across };
        g.AddThemeConstantOverride("h_separation", apart);
        g.AddThemeConstantOverride("v_separation", apart);
        return g;
    }

    private static Vector2 CardSize(bool small) => TouchMode.On ? small ? new Vector2(104, 94) : new Vector2(112, 108) : small ? new Vector2(124, 128) : new Vector2(164, 186);

    private static Vector2 PictureSize(bool small) => TouchMode.On ? small ? new Vector2(32, 32) : new Vector2(96, 48) : small ? new Vector2(56, 56) : new Vector2(148, 108);

    /// <summary>What parts two things in a strip: only room.</summary>
    private static Control Divider() => new() { CustomMinimumSize = new Vector2(4, 0), MouseFilter = Control.MouseFilterEnum.Ignore };

    /// <summary>The ground of a strip for a mouse.</summary>
    private static StyleBoxFlat Strip()
    {
        var face = Panel();
        (face.ContentMarginLeft, face.ContentMarginRight, face.ContentMarginTop, face.ContentMarginBottom) = (8, 8, 4, 4);
        return Rounded(face, 10);
    }

    /// <summary>The figures in one low strip that is still as high as a finger to press. The jobs are told by the panel of the residents.</summary>
    private void ThinStrip(Control town)
    {
        _stats.AddThemeStyleboxOverride("panel", Low(StripInset, 6));
        _jobs.Visible = false;
        ((Control)town.GetChild(_jobs.GetIndex() - 1)).Visible = false;
    }

    /// <summary>The ground of a strip, drawn lower than what a finger can press of it.</summary>
    private static StyleBoxFlat Low(float inset, float beside)
    {
        var face = Panel();
        (face.ContentMarginLeft, face.ContentMarginRight, face.ContentMarginTop, face.ContentMarginBottom) = (beside, beside, 0, 0);
        face.ExpandMarginTop = face.ExpandMarginBottom = -inset;
        return Rounded(face, 10);
    }

    /// <summary>A round ground this much smaller all round than what a finger can press.</summary>
    private static StyleBoxFlat Disc(float inset, int radius)
    {
        var face = Panel();
        face.SetContentMarginAll(0);
        face.SetExpandMarginAll(-inset);
        return Rounded(face, radius);
    }

    /// <summary>The ground of buttons that keep their own distance.</summary>
    private static StyleBoxFlat Tight()
    {
        var face = Panel();
        face.SetContentMarginAll(4);
        return Rounded(face, 14);
    }

    private static StyleBoxFlat Rounded(StyleBoxFlat face, int radius)
    {
        face.SetCornerRadiusAll(radius);
        return face;
    }

    /// <summary>Only the picture is seen of a button until it is chosen or the mouse is on it; on a phone its ground is smaller than a finger.</summary>
    private static void Lighten(Button b, int px)
    {
        if (!TouchMode.On)
        {
            ((StyleBoxFlat)b.GetThemeStylebox("normal")).BgColor = new Color(1, 1, 1, 0);
            return;
        }
        b.AddThemeConstantOverride("icon_max_width", px);
        foreach (var state in new[] { "normal", "hover" }) b.AddThemeStyleboxOverride(state, new StyleBoxEmpty());
        Shrink(b, 8, 8);
    }

    private static void Shrink(Button b, float beside, float above, int radius = 9)
    {
        var face = Rounded(new StyleBoxFlat { BgColor = Chosen }, radius);
        face.ExpandMarginLeft = face.ExpandMarginRight = -beside;
        face.ExpandMarginTop = face.ExpandMarginBottom = -above;
        foreach (var state in new[] { "pressed", "hover_pressed" }) b.AddThemeStyleboxOverride(state, face);
    }

    private void ClockInOneLine(Control watch)
    {
        _clock = NewLabel(watch, 17);
        _date = NewLabel(watch, 13, new Color(0.8f, 0.85f, 0.92f));
        _date.MouseFilter = Control.MouseFilterEnum.Pass;
        // also between the two
        Tip(watch, "clock");
    }

    /// <summary>The button of the running speed goes one faster when the city runs at it already, and from the fastest back to the first.</summary>
    private GameSpeed NextSpeed(GameSpeed pressed) => pressed == GameSpeed.Paused || _main.Host.Speed != pressed ? pressed : pressed == GameSpeed.Fastest ? GameSpeed.Normal : pressed + 1;

    private void ShowSpeed(GameSpeed s)
    {
        if (s == GameSpeed.Paused) return;
        for (var i = 1; i < _speed.Length; i++) _speed[i].Visible = i == (int)s;
    }

    /// <summary>What a mouse finds in the corner, above the settings.</summary>
    private void SettingsButtons(Container col)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);
        col.AddChild(row);
        foreach (var b in new[] { _mute, _saveButton, _loadButton })
        {
            b.Reparent(row, false);
            b.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        }
    }

    private void BuildTouch(Control root)
    {
        _root = root;
        _lineChoices = NewPanel(_city, 0.85f);
        _lineChoice = new HBoxContainer();
        _lineChoices.AddChild(_lineChoice);
        Fold(_lineChoices);
        // all are as large as a finger; the lesser ones are drawn smaller
        Button Round(string icon, Color? tint, int px, float inset = 0)
        {
            var b = NewButton(_city, icon, tint, px);
            b.CustomMinimumSize = new Vector2(TouchMode.Finger, TouchMode.Finger);
            var radius = (int)(TouchMode.Finger / 2 - inset);
            foreach (var state in new[] { "normal", "hover" }) b.AddThemeStyleboxOverride(state, Disc(inset, radius));
            Shrink(b, inset, inset, radius);
            return b;
        }
        _build = Round("plus", null, 30);
        _turnIt = Round("turn", null, 24, 6);
        _back = Round("cross", null, 28);
        _look = Round("chart", null, 21, CornerInset);
        _ok = Round("check", Palette.Good, 34);
        _level = Round("level", null, 22, CornerInset);
        var yes = Disc(0, 30);
        yes.BgColor = new Color(0.12f, 0.32f, 0.21f, 0.92f);
        foreach (var state in new[] { "normal", "hover" }) _ok.AddThemeStyleboxOverride(state, yes);
        Tip(_turnIt, "Turn");
        _build.Pressed += OpenTools;
        _look.Pressed += () => _looking = true;
        _turnIt.Pressed += () => _main.Tools.Turn();
        _back.Pressed += StepOut;
        _ok.Pressed += () => _main.Tools.ConfirmDraft();
        BuildChip();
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

    private void BuildChip()
    {
        _chip = new Button { FocusMode = Control.FocusModeEnum.None, MouseFilter = Control.MouseFilterEnum.Pass };
        foreach (var state in new[] { "normal", "hover", "pressed" }) _chip.AddThemeStyleboxOverride(state, Rounded(Panel(), 14));
        _chip.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        _city.AddChild(_chip);
        var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        row.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect, margin: 8);
        row.AddThemeConstantOverride("separation", 10);
        _chip.AddChild(row);
        var tile = new PanelContainer { CustomMinimumSize = new Vector2(44, 44), MouseFilter = Control.MouseFilterEnum.Ignore };
        tile.AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = new Color(0.3f, 0.6f, 1f, 0.45f), CornerRadiusTopLeft = 9, CornerRadiusTopRight = 9, CornerRadiusBottomLeft = 9, CornerRadiusBottomRight = 9, ContentMarginLeft = 7, ContentMarginRight = 7, ContentMarginTop = 7, ContentMarginBottom = 7 });
        row.AddChild(tile);
        tile.AddChild(_chipFace = new TextureRect { ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = Control.MouseFilterEnum.Ignore });
        var words = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        words.AddThemeConstantOverride("separation", 0);
        row.AddChild(words);
        _chipName = NewLabel(words, 15);
        var sums = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        sums.AddThemeConstantOverride("separation", 8);
        words.AddChild(sums);
        _chipCost = NewLabel(sums, 17);
        _chipRun = NewLabel(sums, 13, new Color(0.8f, 0.85f, 0.92f));
        _chip.Pressed += () =>
        {
            var tools = _main.Tools;
            // the kinds of tool that are a choice of one have no tray to go back to
            if (_cards.ContainsKey((tools.Tool, tools.Variant)) || tools.Tool == Tool.Event) _toolButtons[(tools.Tool, tools.Variant)].EmitSignal(BaseButton.SignalName.Pressed);
            else OpenTools();
        };
    }

    private void OpenTools()
    {
        var tools = _main.Tools;
        _looking = false;
        _main.ClearSelection();
        ShutPanels();
        // the choices that were open are still there; any other map makes way
        if (!tools.Choosing || tools.Tool != Tool.Inspect) tools.SetTool(Tool.Inspect);
        _toolsOpen = true;
    }

    /// <summary>The cross: what is laid out, then the tool, then the choices.</summary>
    private void StepOut()
    {
        _toolsOpen = false;
        if (_main.Tools.Cancellable) _main.Tools.CancelDraft();
    }

    private void FollowTool(Tool t)
    {
        _looking = false;
        if (t != Tool.Inspect) _toolsOpen = false;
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
            // a chart says what it shows just there
            text = c.GetTooltip(c.GetGlobalTransformWithCanvas().AffineInverse() * at).Trim();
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
        if (Covered) return true;
        foreach (var n in _root.GetChildren().Concat(_city.GetChildren()))
            if (n is Control { Visible: true } c && (c == _card || c == _adviser || c.MouseFilter != Control.MouseFilterEnum.Ignore) && c.GetGlobalRect().HasPoint(at)) return true;
        return false;
    }

    /// <summary>From the one that must be dealt with first to the one that can wait: only the first of them is on screen.</summary>
    private IEnumerable<Control> ByUrgency() => [_ask, _pay, _bankrupt, _settings, _jump, _wants, _card, _line];

    /// <summary>The panel that is on screen.</summary>
    private Control? _front;

    private static void Away(Control c) => c.Position = new Vector2(-10_000, 0);

    /// <summary>What is read is at the left, what is pressed under the right thumb, and the city between them.</summary>
    private void LayoutTouch()
    {
        const float gap = 8;
        var view = GetViewport().GetVisibleRect().Size;
        var free = TouchMode.Safe(GetWindow(), view);
        float l = free.Position.X, t = free.Position.Y, r = free.End.X, b = free.End.Y;
        var center = free.GetCenter();
        var tools = _main.Tools;
        foreach (var p in new[] { _stats, _time, _topRight, _eventsSoon, _warn }) p.Size = Vector2.Zero;
        _stats.Position = new Vector2(l, t - StripInset);
        _time.Position = new Vector2(l, b - _time.Size.Y + TimeInset);
        _topRight.Position = new Vector2(r - _topRight.Size.X + CornerInset, t - CornerInset);
        float under = _stats.Position.Y + _stats.Size.Y - StripInset + gap, over = _time.Position.Y + TimeInset - gap, corner = _topRight.Position.Y + _topRight.Size.Y - CornerInset + gap;
        _eventsSoon.Position = new Vector2(r - _eventsSoon.Size.X, corner);
        _warn.Position = new Vector2(center.X - _warn.Size.X / 2, under);
        PlaceMilestone(center.X, under, r);
        var left = new Vector2(free.Size.X, over - under);

        foreach (var p in new[] { _card, _line, _wants, _jump }) FitFold(p, left);
        FitFold(_settings, new Vector2(free.Size.X, b - corner));
        foreach (var p in new[] { _ask, _pay }) FitFold(p, free.Size);
        foreach (var p in new[] { _card, _line, _wants, _jump, _settings, _bankrupt, _ask, _pay }) p.Size = Vector2.Zero;
        foreach (var p in new[] { _card, _line, _wants }) p.Position = new Vector2(l, under);
        _jump.Position = new Vector2(l, over - _jump.Size.Y);
        _settings.Position = new Vector2(r - _settings.Size.X, corner);
        foreach (var p in new[] { _bankrupt, _ask, _pay }) p.Position = center - p.Size / 2;
        _front = null;
        foreach (var p in ByUrgency())
        {
            if (!p.Visible) continue;
            // the others are open still, only out of sight, and come back when it is closed; a building's card also waits for the tool in hand
            if (_front is null && !(p == _card && tools.Tool != Tool.Inspect)) _front = p;
            else Away(p);
        }

        // the tools, the choices beside them, and in the corner the way out
        PanelContainer? tray = null;
        foreach (var (_, panel) in _flyouts)
            if (panel.Visible && _front is null && !_looking && !(panel == _eventTray && _events.Searching)) tray = panel;
            else Away(panel);
        var held = tools.Tool != Tool.Inspect;
        var choosing = _front is null && !_looking && (tray is not null || !held && (_toolsOpen || tools.Choosing));
        var grid = choosing && tray != _eventTray;
        FitFold(_toolbar, free.Size);
        _toolbar.Size = Vector2.Zero;
        // the way out takes the corner of the button that led in, and the tools stand beside it
        var beside = r - TouchMode.Finger - gap;
        if (grid) _toolbar.Position = new Vector2(beside - _toolbar.Size.X, b - _toolbar.Size.Y);
        else Away(_toolbar);
        var edge = grid ? _toolbar.Position.X - gap : r;
        _topRight.Visible = !_saves.Visible && !choosing;
        if (choosing) Away(_eventsSoon);

        foreach (var button in new[] { _ok, _back, _turnIt, _look, _build, _level }) button.Size = button.CustomMinimumSize;
        var inHand = held && _front is null && tray is null;
        _back.Visible = choosing || inHand;
        _look.Visible = choosing && tools.Choosing && _domain.Visible && tray != _eventTray;
        _ok.Visible = inHand && tools.Confirmable;
        _ok.Modulate = new Color(1, 1, 1, tools.Fitting ? 1 : 0.45f);
        _turnIt.Visible = inHand && tools.CanTurn;
        _build.Visible = !held && !choosing && (_front is null || _front == _card || _front == _line || _front == _wants || _front == _jump);
        // there is nothing to put straight in the view a city starts with; a pull that passes through it goes on
        _level.Visible = _build.Visible && (!_main.Rig.IsLevel || _level.ButtonPressed);
        _ok.Position = new Vector2(r - _ok.Size.X, b - _ok.Size.Y);
        // the cross stays where it is, whether or not there is something to say yes to
        _back.Position = new Vector2((choosing ? r : _ok.Position.X - gap) - _back.Size.X, b - _back.Size.Y);
        _look.Position = new Vector2(r - _look.Size.X, _back.Position.Y - gap - _look.Size.Y);
        _turnIt.Position = new Vector2(r - _turnIt.Size.X, _ok.Position.Y - gap - _turnIt.Size.Y);
        _build.Position = new Vector2(r - _build.Size.X, b - _build.Size.Y);
        _level.Position = new Vector2(r - _level.Size.X, _build.Position.Y - gap - _level.Size.Y);
        PlaceChip(inHand, gap);

        if (tray is not null)
        {
            var foot = grid ? b : _back.Position.Y - gap;
            FitFold(tray, new Vector2(edge - l, foot - t));
            tray.Size = Vector2.Zero;
            // nor does it reach over the clock
            if (grid && edge - tray.Size.X < _time.Position.X + _time.Size.X + gap)
            {
                foot = over;
                FitFold(tray, new Vector2(edge - l, foot - t));
                tray.Size = Vector2.Zero;
            }
            // one that would reach over the figures at the top stays below them
            if (edge - tray.Size.X < _stats.Position.X + _stats.Size.X + gap)
            {
                FitFold(tray, new Vector2(edge - l, foot - under));
                tray.Size = Vector2.Zero;
            }
            tray.Position = new Vector2(edge - tray.Size.X, foot - tray.Size.Y);
        }
        _adviser.Size = Vector2.Zero;
        if (_adviser.Visible && tray == _adviserTray && tray is not null)
        {
            // choices as wide as those of the events leave room only above them
            var foot = l + _adviser.Size.X + gap > tray.Position.X ? Mathf.Min(over, tray.Position.Y - gap) : over;
            _adviser.Position = new Vector2(l, foot - _adviser.Size.Y);
            if (_adviser.Position.Y < under) Away(_adviser);
        }
        else Away(_adviser);

        if (_domain.Visible && _front is null && !choosing && !held)
        {
            MapChart.Fit([.. _charts.Values], WholeHeight(_domain), left.Y);
            FitFold(_domain, left);
            _domain.Size = Vector2.Zero;
            _domain.Position = new Vector2(l, under);
        }
        else Away(_domain);
        PlaceLineChoice(free, inHand, under, gap);
        PointFromCard(view);
        FitWall(free);
    }

    /// <summary>A line from the card to its building, unless that is behind the card.</summary>
    private void PointFromCard(Vector2 view)
    {
        _leader.Visible = _front == _card && _selected is not null;
        if (!_leader.Visible) return;
        var world = _main.TopOf(_selected!);
        var cam = _main.Rig.Camera;
        var at = cam.IsPositionBehind(world) ? view / 2 : cam.UnprojectPosition(world);
        var side = _card.Position.X + _card.Size.X;
        _leader.Visible = at.X > side + 12;
        _leader.Set(at, new Vector2(side, Mathf.Clamp(at.Y, _card.Position.Y + 14, Mathf.Max(_card.Position.Y + 14, _card.Position.Y + _card.Size.Y - 14))));
    }

    private void PlaceChip(bool inHand, float gap)
    {
        var tools = _main.Tools;
        _chip.Visible = inHand && _faces.ContainsKey((tools.Tool, tools.Variant));
        if (!_chip.Visible) return;
        var (face, key) = _faces[(tools.Tool, tools.Variant)];
        _chipFace.Texture = face;
        _chipName.Text = L10n.T(key);
        _chipCost.Visible = tools.PreviewCost > 0;
        _chipCost.Text = "$" + Fmt(tools.PreviewCost);
        _chipRun.Text = _runTexts.TryGetValue((tools.Tool, tools.Variant), out var run) ? run.Text.Trim() : "";
        _chipRun.Visible = _chipRun.Text != "";
        _chipCost.AddThemeColorOverride("font_color", tools.PreviewAffordable ? new Color(1f, 0.86f, 0.5f) : Palette.Bad);
        _chip.Size = new Vector2(_chip.GetChild<Control>(0).GetCombinedMinimumSize().X + 26, _back.Size.Y);
        _chip.Position = new Vector2(_back.Position.X - gap - _chip.Size.X, _back.Position.Y);
    }

    /// <summary>Above the station or the stop in hand, up to the figures at the top.</summary>
    private void PlaceLineChoice(Rect2 free, bool inHand, float under, float gap)
    {
        _lineChoices.Visible = inHand && (_metroLink.Visible || _busLink.Visible);
        if (!_lineChoices.Visible) return;
        var foot = _back.Position.Y - gap;
        FitFold(_lineChoices, new Vector2(free.Size.X, foot - under));
        _lineChoices.Size = Vector2.Zero;
        _lineChoices.Position = new Vector2(_ok.Position.X - gap - _lineChoices.Size.X, foot - _lineChoices.Size.Y);
    }

    /// <summary>One step back, as the phone's own back gesture asks for: from what lies on top to the plain city. False when there is nothing left to leave.</summary>
    public bool Back()
    {
        if (_main.Host.SkipProgress is not null) _main.Host.StopSkip();
        else if (_ask.Visible) Answer(false);
        else if (_pay.Visible) AnswerPay(false);
        // this wants a choice
        else if (_city.Visible && _bankrupt.Visible) return false;
        else if (ShutPanels()) return true;
        else if (_saves.Visible) LeaveSaves();
        else if (_start.Visible) return false;
        else if (_card.Visible || _line.Visible) _main.ClearSelection();
        else if (_toolsOpen || _main.Tools.Cancellable) StepOut();
        else return false;
        return true;
    }

    /// <summary>What there is to say about what is laid out stays above it; the price alone is told beside the tool.</summary>
    private void RefreshTouch()
    {
        var tools = _main.Tools;
        if (tools.PreviewWhy == Sim.Obstacle.None && tools.PreviewCost > 0 && _cost.Text == "-" + Fmt(tools.PreviewCost)) _cost.Visible = false;
        if (!_cost.Visible || tools.Hover is not { } h) return;
        _cost.ResetSize();
        var cam = _main.Rig.Camera;
        var world = new Vector3((h.X + 0.5f) * Sim.Grid.CellMeters, 0, (h.Y + 0.5f) * Sim.Grid.CellMeters);
        var free = TouchMode.Safe(GetWindow(), GetViewport().GetVisibleRect().Size);
        var at = cam.IsPositionBehind(world) ? free.GetCenter() : cam.UnprojectPosition(world);
        var low = new Vector2(free.Position.X, _stats.Position.Y + _stats.Size.Y + 8);
        var high = new Vector2(free.End.X, _ok.Position.Y - 8) - _cost.Size;
        _cost.Position = (at - new Vector2(_cost.Size.X / 2, _cost.Size.Y + 40)).Clamp(low, high.Max(low));
    }

    internal Vector2 OkPoint => _ok.GetGlobalRect().GetCenter();
    internal Vector2 BuildPoint => _build.GetGlobalRect().GetCenter();
    internal Vector2 ChipPoint => _chip.GetGlobalRect().GetCenter();
    internal Vector2 LookPoint => _look.GetGlobalRect().GetCenter();
    internal bool ToolsShown => _toolbar.Position.X > 0 && _toolbar.IsVisibleInTree();
    internal bool MapShown => _domain.Visible && _domain.Position.X > 0;
    internal bool DoorLit(string name) => _lights[name].Lit;
    internal Vector2 BackPoint => _back.GetGlobalRect().GetCenter();
    internal Vector2 TurnItPoint => _turnIt.GetGlobalRect().GetCenter();
    internal Vector2 LevelPoint => _level.GetGlobalRect().GetCenter();
    internal void PickEvent(Sim.EventKind kind) => _events.Take(kind);
    internal bool EventsShown => _eventTray.IsVisibleInTree() && _eventTray.Position.X > 0;
    internal int EventVenue => _events.Venue;
    internal Vector2 SpeedPoint(Sim.GameSpeed s) => _speed[(int)s].GetGlobalRect().GetCenter();
    internal Vector2 SaveListed => ((Control)_saveCards.GetChild(0)).GlobalPosition;
    internal bool SavesOpen => _saves.Visible;
    internal bool SettingsOpen => _settings.Visible;
    internal bool SettingsShown => _front == _settings;
    internal bool CardShown => _front == _card;
    internal string? Explained => _why.Visible ? _whyText.Text : null;
    /// <summary>A chart that is not the one of the open map, scrolled into sight.</summary>
    internal Control? OtherChart()
    {
        var chart = _charts.Values.FirstOrDefault(c => !c.Chosen);
        if (chart is not null && _folds.TryGetValue(_domain, out var fold)) fold.Scroll.EnsureControlVisible(chart);
        return chart;
    }
    internal bool OkShown => _ok.Visible;
}
