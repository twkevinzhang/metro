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
    /// <summary>The figure for those who speak of demand: beside their name, as the rows below need the room.</summary>
    private Label _adviserAside = null!;
    private PanelContainer _adviserTray = null!;
    private Adviser? _adviserOn;
    /// <summary>The set of lines spoken from, and how often each has been: they take turns.</summary>
    private string _adviserSet = "";
    private readonly Dictionary<string, int> _adviserTurns = new();
    private Tween? _adviserMove;
    private static readonly Vector2 FaceSize = new(150, 169);
    /// <summary>What the city wants, a row each: its name, the figure, how it moved and why.</summary>
    private GridContainer _adviserWants = null!;
    private Label _adviserTip = null!, _adviserSince = null!;
    private readonly (Label Name, Label Now, Label Change, Label Why)[] _adviserRows = new (Label, Label, Label, Label)[4];
    private const float BubbleWidth = 290, WantsWidth = 400;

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
        var name = new HBoxContainer();
        name.AddThemeConstantOverride("separation", 10);
        col.AddChild(name);
        _adviserRole = NewLabel(name, 13, new Color(1, 1, 1, 0.55f));
        _adviserAside = NewLabel(name, 13);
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
        _adviserWants = new GridContainer { Columns = 4, Visible = false };
        _adviserWants.AddThemeConstantOverride("h_separation", 10);
        _adviserWants.AddThemeConstantOverride("v_separation", 3);
        col.AddChild(_adviserWants);
        var faint = new Color(1, 1, 1, 0.55f);
        for (var i = 0; i < 4; i++)
        {
            var head = NewLabel(_adviserWants, 12, faint);
            if (i == 2) _adviserSince = head;
        }
        for (var i = 0; i < _adviserRows.Length; i++)
        {
            var row = _adviserRows[i] = (NewLabel(_adviserWants, 14), NewLabel(_adviserWants, 14), NewLabel(_adviserWants, 14, new Color(1, 1, 1, 0.75f)), NewLabel(_adviserWants, 14));
            row.Now.HorizontalAlignment = row.Change.HorizontalAlignment = HorizontalAlignment.Right;
        }
        _adviserSince.HorizontalAlignment = HorizontalAlignment.Right;
        _adviserTip = NewLabel(col, 14, Palette.Power);
        _adviserTip.AutowrapMode = TextServer.AutowrapMode.WordSmart;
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
        var set = AdviserLines.SetOf(who.Value, d.Advice, d.Tip, d.Wants);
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
            foreach (var l in new[] { _adviserFigure, _adviserAside }) l.AddThemeColorOverride("font_color", d.Advice.Grade switch { AdviceGrade.Fine => Palette.Good.Lightened(0.25f), AdviceGrade.Trouble => Palette.Power, _ => Palette.Bad.Lightened(0.3f) });
            if (!again) Greet(d.Advice.Grade, came);
        }
        var figure = AdviserLines.Figure(who.Value, d.Advice);
        (_adviserFigure.Text, _adviserAside.Text) = d.Wants.Count > 0 ? ("", figure) : (figure, "");
        _adviserFigure.Visible = _adviserFigure.Text != "";
        ShowDemand(who.Value, d.Wants, d.Tip);
        ShowRoadTip(d.Advice.Tip);
        _adviser.Visible = true;
    }

    /// <summary>Under what they say: every demand they look after, why it is what it is, and what to do.</summary>
    private void ShowDemand(Adviser who, IReadOnlyList<WantNote> wants, WantAdvice tip)
    {
        _adviserWants.Visible = _adviserTip.Visible = wants.Count > 0;
        var width = wants.Count > 0 ? WantsWidth : BubbleWidth;
        foreach (var l in new[] { _adviserLine, _adviserFigure, _adviserTip }) l.CustomMinimumSize = new Vector2(width, 0);
        // yesterday is not known on the first day, nor on the first after loading
        var known = false;
        foreach (var n in wants) known |= n.Change is not null;
        _adviserSince.Text = known ? L10n.T("want.since") : "";
        for (var i = 0; i < _adviserRows.Length; i++)
        {
            var row = _adviserRows[i];
            var shown = i < wants.Count;
            row.Name.Visible = row.Now.Visible = row.Change.Visible = row.Why.Visible = shown;
            if (!shown) continue;
            var n = wants[i];
            row.Name.Text = L10n.T(AdviserLines.NameOf(n.Of));
            row.Now.Text = Percent(n.Now);
            row.Change.Text = n.Change switch { null => "", 0 => "–", > 0 and var up => $"▲{up}", var down => $"▼{-down}" };
            row.Why.Text = AdviserLines.Why(n);
        }
        _adviserTip.Text = wants.Count > 0 ? "→ " + AdviserLines.Tip(who, tip) : "";
    }

    /// <summary>The traffic officer has no demand to explain, only something to do.</summary>
    private void ShowRoadTip(RoadTip tip)
    {
        if (tip == RoadTip.None) return;
        _adviserTip.Text = "→ " + AdviserLines.Tip(tip);
        _adviserTip.Visible = true;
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

    /// <summary>Every reason for a demand and every tip, in words, with how wide its row gets (development checks).</summary>
    internal IEnumerable<string> EveryWant()
    {
        var advisers = new[] { (Adviser.Homes, Want.Homes), (Adviser.Shops, Want.Shops), (Adviser.Industry, Want.Headquarters) };
        foreach (var cause in Enum.GetValues<WantCause>())
            foreach (var turn in Enum.GetValues<WantTurn>())
            {
                if (!L10n.Has($"want.{cause}.{turn}")) continue;
                ShowDemand(Adviser.Industry, [new(Want.Manufacturing, -1, -100, cause, turn, cause is WantCause.Vacancies ? 0.42f : cause is WantCause.Freight ? 2.4f : 12_345)], new(WantTip.Zone, Want.Homes));
                yield return $"{cause}.{turn}: {_adviserRows[0].Why.Text} | {_adviserWants.GetCombinedMinimumSize().X:0}{(_adviserWants.GetCombinedMinimumSize().X > WantsWidth ? "  WIDE" : "")}";
            }
        foreach (var (who, about) in advisers)
            foreach (var tip in Enum.GetValues<WantTip>())
                if (tip != WantTip.None && AdviserLines.Has($"{who}.{tip}".ToLowerInvariant()))
                    yield return $"{who}.{tip}: {AdviserLines.Tip(who, new(tip, about, 1_234))}";
        _adviserSet = "";
    }

    /// <summary>For the automated playtest.</summary>
    internal (Rect2 adviser, Rect2 tray) AdviserPlace => (_adviser.GetGlobalRect(), _adviserTray.GetGlobalRect());
    internal string AdviserSays => _adviser.Visible ? $"{_adviserSet}: {_adviserLine.Text} | {_adviserFigure.Text}{_adviserAside.Text}{(_adviserTip.Visible && !_adviserWants.Visible ? $" | {_adviserTip.Text}" : "")}{DemandSaid()}" : "";

    private string DemandSaid()
    {
        var said = "";
        if (!_adviserWants.Visible) return said;
        foreach (var r in _adviserRows)
            if (r.Name.Visible) said += $"\n    {r.Name.Text} {r.Now.Text} {r.Change.Text} {r.Why.Text}";
        return said + $"\n    {_adviserTip.Text}";
    }
}
