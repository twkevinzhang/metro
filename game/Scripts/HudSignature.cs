using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>What the city makes of its milestones: two things to choose from at each, one of them for good. A button on the toolbar until all are chosen.</summary>
public partial class Hud
{
    private static readonly Color SignatureTint = new(1f, 0.84f, 0.45f);

    /// <summary>The two of a stage, each by the tool that takes it, its picture where it is no building, and what it costs then.</summary>
    private sealed record Stage(int At, Pick First, Pick Second)
    {
        public Pick this[int which] => which == 0 ? First : Second;
    }

    private static readonly Stage[] Stages =
    [
        new(0, new(Tool.NightMarket, "NightMarket"), new(Tool.WholesaleMarket, "WholesaleMarket")),
        new(1, new(Tool.CentralPark, "CentralPark"), new(Tool.ConventionCenter, "ConventionCenter")),
        new(2, new(Tool.FreightStation, "FreightStation"), new(Tool.Airport, "Airport")),
        new(3, new(Tool.TakeMetro, "TakeMetro", "metro", (int)SimWorld.LastStageCost), new(Tool.OwnHighway, "OwnHighway", "road6", (int)SimWorld.LastStageCost)),
    ];

    /// <summary>A stage in the tray: one line, or its two cards while they can be taken.</summary>
    private sealed class StageRow
    {
        public Button Line = null!;
        public TextureRect Mark = null!;
        public Label[] Names = null!;
        public Container Cards = null!;
        public int Chosen = -2;
        public bool Earned;
    }

    private Button _signature = null!, _metroButton = null!;
    private Panel _signatureDot = null!;
    private Container _metroTray = null!;
    private readonly StageRow[] _stages = [.. Stages.Select(_ => new StageRow())];
    /// <summary>The stage whose cards are open, -1 for none.</summary>
    private int _stageOpen = -1;
    private readonly Dictionary<Tool, Label> _signatureBest = [];
    private Label _creditLeft = null!;
    private Control _creditRow = null!;

    private void BuildStages(Action<Func<Pick, Container>, Container, Pick[]> tray)
    {
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 4);
        for (var i = 0; i < Stages.Length; i++)
        {
            var (stage, row, at) = (Stages[i], _stages[i], i);
            var line = row.Line = NewButton(col, "lock", null, 18);
            // its own parts stand in it instead
            line.Icon = null;
            line.CustomMinimumSize = new Vector2(TouchMode.On ? 224 : 380, 30);
            line.Pressed += () => OpenStage(at);
            var parts = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            parts.AddThemeConstantOverride("separation", TouchMode.On ? 5 : 8);
            line.AddChild(parts);
            parts.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect, margin: 6);
            row.Mark = NewIcon(parts, "check", 16, Palette.Good);
            var goal = NewLabel(parts, 15, new Color(0.78f, 0.83f, 0.9f));
            goal.CustomMinimumSize = new Vector2(TouchMode.On ? 42 : 60, 0);
            row.Names = [NewLabel(parts, TouchMode.On ? 12 : 15), NewLabel(parts, TouchMode.On ? 12 : 15)];
            foreach (var name in row.Names)
            {
                name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                name.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
                // on a phone the names of some take two lines
                if (TouchMode.On) (name.AutowrapMode, name.MaxLinesVisible, name.SizeFlagsVertical, name.VerticalAlignment) = (TextServer.AutowrapMode.WordSmart, 2, Control.SizeFlags.Fill, VerticalAlignment.Center);
                else name.ClipText = true;
            }
            Container cards = TouchMode.On ? Columns(2, 0) : new HBoxContainer();
            if (!TouchMode.On) cards.AddThemeConstantOverride("separation", 8);
            cards.Visible = false;
            col.AddChild(row.Cards = cards);
            Localized(() =>
            {
                goal.Text = GoalBar.Said(Milestones.Goals[SimWorld.OpensWith(stage.At)]);
                for (var k = 0; k < 2; k++) row.Names[k].Text = L10n.T(stage[k].Key);
                line.TooltipText = $"{L10n.Tip(stage.First.Key)}\n\n{L10n.Tip(stage.Second.Key)}";
            });
        }
        var picks = Stages.SelectMany(s => new[] { s.First, s.Second }).ToArray();
        tray(pick => _stages[Array.FindIndex(Stages, s => s.First == pick || s.Second == pick)].Cards, col, picks);
        _signature = _toolButtons[(picks[0].Tool, false)];
        _signature.Pressed += CountSignatures;
        _signatureDot = NewDot(_signature);
        // the button gives way once everything is chosen, and a stage opens as soon as the figures say so
        foreach (var row in _stages) row.Chosen = -2;
    }

    private void OpenStage(int which)
    {
        if (which >= 0 && !(_stages[which].Earned && _stages[which].Chosen < 0)) return;
        _stageOpen = which;
        for (var i = 0; i < _stages.Length; i++)
        {
            _stages[i].Cards.Visible = i == which;
            // the cards say the names themselves
            foreach (var name in _stages[i].Names) name.Visible = i != which;
        }
    }

    /// <summary>What sets one of them apart on its card: the ground it takes, and what it could bring at the best place there is.</summary>
    private static void SignatureLine(Control col, string icon, Color tint, out Label text)
    {
        var line = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        line.AddThemeConstantOverride("separation", 4);
        col.AddChild(line);
        NewIcon(line, icon, 16, tint);
        text = NewLabel(line, 15);
    }

    /// <summary>For the automated tour.</summary>
    internal bool SignatureShown => _signature.Visible;
    internal Vector2 StagePoint(int which) => _stages[which].Line.GetGlobalRect().GetCenter();

    private void SignatureCard(Control col, Tool tool, Control before)
    {
        // two lines more than other cards have
        ((Control)col.GetParent()).CustomMinimumSize += new Vector2(0, 42);
        var ground = NewLabel(col, 12, new Color(0.72f, 0.76f, 0.82f));
        ground.HorizontalAlignment = HorizontalAlignment.Center;
        var edge = tool == Tool.FreightStation;
        var size = ToolController.Placed(tool) is { } kind ? Specs.Size(kind) : 0;
        Localized(() => ground.Text = size > 0 ? $"{size}×{size}" + (edge ? "　" + L10n.T("signature.edge") : "") : L10n.T($"{tool}.ground"));
        col.MoveChild(ground, before.GetIndex());
        SignatureLine(col, tool switch { Tool.CentralPark => "levelUp", Tool.TakeMetro => "coin", Tool.OwnHighway => "car", Tool.WholesaleMarket => "bag", Tool.FreightStation => "truck", _ => "people" }, Palette.Good.Lightened(0.15f), out var best);
        col.MoveChild(best.GetParent(), before.GetIndex());
        _signatureBest[tool] = best;
        Localized(() => best.Text = tool switch
        {
            Tool.TakeMetro or Tool.OwnHighway => L10n.T($"{tool}.brings"),
            Tool.FreightStation => string.Format(L10n.T("signature.lorries"), Fmt(PortSpecs.Lorries)),
            Tool.Airport => string.Format(L10n.T("signature.seats"), Fmt(PortSpecs.Seats)),
            _ => "—",
        });
    }

    private void CountSignatures()
    {
        if (!TrayOpen) return;
        var open = Array.FindIndex(_stages, s => s.Earned && s.Chosen < 0);
        OpenStage(_stageOpen >= 0 && _stages[_stageOpen] is { Earned: true, Chosen: < 0 } ? _stageOpen : open);
        if (IsOpen(0))
        {
            int people = 0, malls = 0;
            _main.Host.ReadLocked(w => (people, malls) = (w.MostNightGuests, w.MallsInUse));
            _signatureBest[Tool.NightMarket].Text = string.Format(L10n.T("signature.night"), Fmt(people));
            _signatureBest[Tool.WholesaleMarket].Text = string.Format(L10n.T("signature.malls"), Fmt(malls));
        }
        if (!IsOpen(1)) return;
        int homes = 0, guests = 0;
        _main.Host.ReadLocked(w => (homes, guests) = (w.MostLiftedByPark(), w.MostFairVisitors()));
        _signatureBest[Tool.CentralPark].Text = string.Format(L10n.T("signature.homes"), Fmt(homes));
        _signatureBest[Tool.ConventionCenter].Text = string.Format(L10n.T("signature.guests"), Fmt(guests));

        // whether the two of a milestone can be taken now
        bool IsOpen(int milestone) => _stages[Array.FindIndex(Stages, s => s.At == milestone)] is { Earned: true, Chosen: < 0 };
    }

    private void RefreshSignature(HudData d)
    {
        var changed = false;
        for (var i = 0; i < _stages.Length; i++)
        {
            var (row, chosen, earned) = (_stages[i], d.Chosen[Stages[i].At], d.Reached[SimWorld.OpensWith(Stages[i].At)] > 0);
            if (row.Chosen == chosen && row.Earned == earned) continue;
            (row.Chosen, row.Earned, changed) = (chosen, earned, true);
            row.Mark.Texture = Icons.Texture(chosen >= 0 ? "check" : earned ? "signature" : "lock", 32, chosen >= 0 ? Palette.Good : earned ? SignatureTint : new Color(0.7f, 0.74f, 0.8f));
            // only what can be opened has to be as big as a finger
            row.Line.CustomMinimumSize = row.Line.CustomMinimumSize with { Y = TouchMode.On && earned && chosen < 0 ? TouchMode.Finger : TouchMode.On ? 42 : 30 };
            for (var k = 0; k < 2; k++) row.Names[k].Modulate = new Color(1, 1, 1, chosen == k || chosen < 0 && earned ? 1 : chosen >= 0 ? 0.3f : 0.6f);
        }
        _signature.Visible = !d.Bankrupt && _stages.Any(s => s.Chosen < 0);
        // the banner speaks first
        _signatureDot.Visible = _goalTold < 0 && _stages.Any(s => s.Earned && s.Chosen < 0);
        RefreshMetro(d);
        if (!changed) return;
        var tools = _main.Tools;
        // built, or another city has been loaded: nothing is left in hand of it
        var held = Array.FindIndex(Stages, s => s.First.Tool == tools.Tool || s.Second.Tool == tools.Tool);
        if (held >= 0 && _stages[held] is not { Earned: true, Chosen: < 0 }) tools.SetTool(Tool.Inspect);
        else if (!_signature.Visible && _flyouts.Exists(f => f.button == _signature && f.panel.Visible)) tools.PutAway();
        if (_stageOpen >= 0 && _stages[_stageOpen] is not { Earned: true, Chosen: < 0 }) OpenStage(Array.FindIndex(_stages, s => s.Earned && s.Chosen < 0));
    }

    /// <summary>The metro is grey until the last stage, and gone once the city took the highway instead.</summary>
    private void RefreshMetro(HudData d)
    {
        _metroButton.Visible = d.MetroOpen || d.Chosen[^1] != 1;
        if (_metroButton.Disabled == d.MetroOpen)
        {
            _metroButton.Disabled = !d.MetroOpen;
            _metroButton.Modulate = new Color(1, 1, 1, d.MetroOpen ? 1 : 0.35f);
            _metroButton.TooltipText = MetroTip();
            if (!d.MetroOpen && _main.Tools.Tool is Tool.Station or Tool.MetroLine) _main.Tools.SetTool(Tool.Inspect);
            else if (!d.MetroOpen && _metroTray.IsVisibleInTree()) _main.Tools.PutAway();
        }
        _creditRow.Visible = d.MetroCredit > 0;
        if (_creditRow.Visible) _creditLeft.Text = Fmt(d.MetroCredit);
    }

    private string MetroTip() => _metroButton.Disabled ? $"{L10n.T("Metro")}\n{string.Format(L10n.T("Metro.locked"), Fmt(Milestones.Goals[SimWorld.OpensWith(Stages[^1].At)]))}" : L10n.Tip("Metro");

    /// <summary>What is left of the price of the metro, before its tools.</summary>
    private void BuildCredit(Container tray)
    {
        var col = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = Control.MouseFilterEnum.Stop, Visible = false };
        tray.AddChild(_creditRow = col);
        tray.MoveChild(col, 0);
        NewIcon(col, "coin", 24, Palette.Good).SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        _creditLeft = NewLabel(col, 18, Palette.Good.Lightened(0.25f));
        _creditLeft.HorizontalAlignment = HorizontalAlignment.Center;
        var name = NewLabel(col, 12, new Color(0.72f, 0.76f, 0.82f));
        name.HorizontalAlignment = HorizontalAlignment.Center;
        Localized(() => (name.Text, col.TooltipText, _metroButton.TooltipText) = (L10n.T("pay.credit"), L10n.Tip("pay.credit"), MetroTip()));
    }

    /// <summary>What the landmark in hand would bring where it is held; null without one.</summary>
    private static string? SignatureWord(ToolController tools)
    {
        if (tools.PreviewGuests is { } guests)
            return string.Format(L10n.T("signature.night"), Fmt(guests)) + (tools.PreviewLifted is > 0 and var grow ? "\n" + string.Format(L10n.T("signature.lifts"), grow) : "");
        if (tools.PreviewMalls is { } malls)
            return malls.Count > 0 ? string.Format(L10n.T("signature.serves"), Fmt(malls.Count), Mathf.RoundToInt(malls.Minutes)) : L10n.T("signature.noMalls");
        if (tools.PreviewParks is { } parks)
            return parks.Count > 0 ? string.Format(L10n.T("signature.parks"), Fmt(parks.Count), Mathf.RoundToInt(parks.Minutes)) + "\n" + string.Format(L10n.T("signature.sooner"), Fmt(parks.Sooner)) : L10n.T("signature.noParks");
        if (tools.PreviewFlights is { } flights)
            return string.Format(L10n.T("signature.flies"), Fmt(flights.Guests)) + (flights.Homes > 0 ? "\n" + string.Format(L10n.T("signature.ill"), flights.Homes) : "");
        if (tools.PreviewLifted is { } homes) return string.Format(L10n.T("signature.lifts"), homes);
        if (tools.PreviewMinutes is not { } minutes) return null;
        return float.IsFinite(minutes) ? string.Format(L10n.T("signature.draws"), Mathf.RoundToInt(minutes), Fmt(SimWorld.FairVisitors(minutes))) : L10n.T("signature.noWay");
    }
}
