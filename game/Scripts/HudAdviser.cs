using System;
using System.Collections.Generic;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>Whoever looks after the field whose tray is open: stands beside it, says a word about how it goes, and leaves with it.</summary>
public partial class Hud
{
    private HBoxContainer _adviser = null!;
    private TextureRect _adviserFace = null!;
    private Label _adviserRole = null!, _adviserLine = null!, _adviserFigure = null!;
    private PanelContainer _adviserTray = null!;
    private Adviser? _adviserOn;
    /// <summary>The set of lines spoken from, and how often each has been: they take turns.</summary>
    private string _adviserSet = "";
    private readonly Dictionary<string, int> _adviserTurns = new();
    private Tween? _adviserMove;
    private static readonly Vector2 FaceSize = new(150, 169);

    private void BuildAdviser(Control root)
    {
        _adviser = new HBoxContainer { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        _adviser.AddThemeConstantOverride("separation", 0);
        root.AddChild(_adviser);
        // the picture moves about inside its place
        var place = new Control { CustomMinimumSize = FaceSize, MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsVertical = Control.SizeFlags.ShrinkEnd };
        _adviser.AddChild(place);
        place.AddChild(_adviserFace = new TextureRect { Size = FaceSize, PivotOffset = new Vector2(FaceSize.X / 2, FaceSize.Y), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = Control.MouseFilterEnum.Ignore });
        var bubble = NewPanel(_adviser, 0.92f);
        bubble.SizeFlagsVertical = Control.SizeFlags.ShrinkEnd;
        var col = new VBoxContainer { CustomMinimumSize = new Vector2(290, 0) };
        col.AddThemeConstantOverride("separation", 4);
        bubble.AddChild(col);
        _adviserRole = NewLabel(col, 13, new Color(1, 1, 1, 0.55f));
        _adviserLine = NewLabel(col, 17);
        _adviserFigure = NewLabel(col, 14);
        Tip(_adviserRole, "adviser");
        Tip(_adviserLine, "adviser");
        Tip(_adviserFigure, "adviser.figure");
        foreach (var l in new[] { _adviserLine, _adviserFigure })
        {
            l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            l.CustomMinimumSize = new Vector2(290, 0);
            // before it is laid out it would wrap at every letter and stand a screen tall for a moment
            l.Size = new Vector2(290, 0);
        }
        Localized(() => _adviserSet = "");
    }

    private Adviser? Wanted()
    {
        foreach (var (_, panel) in _flyouts)
            if (panel.Visible && Enum.TryParse<Adviser>(_trayDomains[panel].ToString(), out var who))
            {
                _adviserTray = panel;
                return who;
            }
        return null;
    }

    private readonly Dictionary<PanelContainer, Domain> _trayDomains = new();

    private void RefreshAdviser(HudData d)
    {
        var who = Wanted();
        var asked = d.Asked;
        d.Asked = who;
        if (who is null)
        {
            _adviser.Visible = false;
            _adviserOn = null;
            return;
        }
        // the answer is read from the city on the next frame
        if (asked != who) return;
        var set = AdviserLines.SetOf(who.Value, d.Advice);
        var came = _adviserOn != who;
        if (came || set != _adviserSet)
        {
            // another language is not another turn
            var again = !came && _adviserSet == "";
            var turn = _adviserTurns.GetValueOrDefault(set) - (again ? 1 : 0);
            (_adviserOn, _adviserSet) = (who, set);
            _adviserTurns[set] = turn + 1;
            _adviserRole.Text = L10n.T("advice." + who);
            _adviserLine.Text = AdviserLines.Say(set, Math.Max(0, turn));
            _adviserFace.Texture = AdviserBust.Picture(_main, who.Value, d.Advice.Grade);
            _adviserFigure.AddThemeColorOverride("font_color", d.Advice.Grade switch { AdviceGrade.Fine => Palette.Good.Lightened(0.25f), AdviceGrade.Trouble => Palette.Power, _ => Palette.Bad.Lightened(0.3f) });
            if (!again) Greet(d.Advice.Grade, came);
        }
        _adviserFigure.Text = AdviserLines.Figure(who.Value, d.Advice);
        _adviserFigure.Visible = _adviserFigure.Text != "";
        _adviser.Visible = true;
    }

    /// <summary>Pops up from below; whoever is beside themselves shakes with it.</summary>
    private void Greet(AdviceGrade grade, bool came)
    {
        _adviserMove?.Kill();
        (_adviserFace.Position, _adviserFace.Scale) = (Vector2.Zero, Vector2.One);
        _adviserMove = _adviserFace.CreateTween();
        if (came)
        {
            _adviserFace.Position = new Vector2(0, 26);
            _adviserMove.TweenProperty(_adviserFace, "position", Vector2.Zero, 0.28).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        }
        else
        {
            _adviserFace.Scale = new Vector2(1.05f, 0.93f);
            _adviserMove.TweenProperty(_adviserFace, "scale", Vector2.One, 0.25).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        }
        if (grade != AdviceGrade.Awful) return;
        for (var i = 0; i < 6; i++) _adviserMove.TweenProperty(_adviserFace, "position", new Vector2(i % 2 == 0 ? 4 : -4, 0), 0.045);
        _adviserMove.TweenProperty(_adviserFace, "position", Vector2.Zero, 0.05);
    }

    /// <summary>To the left of the tray, which makes room where there is none.</summary>
    private void PlaceAdviser(Vector2 screen, float margin)
    {
        if (!_adviser.Visible) return;
        _adviser.Size = Vector2.Zero;
        var x = _adviserTray.Position.X - _adviser.Size.X - 8;
        if (x < margin)
        {
            x = margin;
            _adviserTray.Position = new Vector2(Mathf.Min(x + _adviser.Size.X + 8, screen.X - _adviserTray.Size.X - margin), _adviserTray.Position.Y);
        }
        _adviser.Position = new Vector2(x, _adviserTray.Position.Y + _adviserTray.Size.Y - _adviser.Size.Y);
    }

    /// <summary>How tall the bubble gets with the longest thing anybody says (development checks).</summary>
    internal (float height, string set) TallestAdvice()
    {
        var bubble = (Control)_adviserLine.GetParent().GetParent();
        (float, string) most = default;
        foreach (var (set, count) in AdviserLines.All)
            for (var i = 0; i < count; i++)
            {
                _adviserLine.Text = AdviserLines.Say(set, i);
                _adviserFigure.Text = L10n.T("leftOut.ElementarySchool");
                _adviserFigure.Visible = true;
                // wrapped text knows its height only at its width
                _adviserLine.Size = _adviserFigure.Size = new Vector2(290, 0);
                most = Max(most, (bubble.GetCombinedMinimumSize().Y, set));
            }
        _adviserSet = "";
        return most;
        static (float, string) Max((float, string) a, (float, string) b) => a.Item1 >= b.Item1 ? a : b;
    }

    /// <summary>For the automated playtest.</summary>
    internal (Rect2 adviser, Rect2 tray) AdviserPlace => (_adviser.GetGlobalRect(), _adviserTray.GetGlobalRect());
    internal string AdviserSays => _adviser.Visible ? $"{_adviserSet}: {_adviserLine.Text} | {_adviserFigure.Text}" : "";
}
