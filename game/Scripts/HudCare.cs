using System;
using System.Linq;
using Godot;

namespace OpenCity.Game;

/// <summary>The panels of police, fire brigade and clinics: how the city stands with each, whom it looks after, how the day went and how long it takes to come.</summary>
public partial class Hud
{
    private Label _careServed = null!, _careOut = null!, _careResponse = null!, _careUnschooled = null!, _careMinutes = null!, _careCases = null!, _careScore = null!;
    private SliceBar _careStand = null!, _careReach = null!, _carePatrol = null!, _careToday = null!;
    private MinutesCurve _careCurve = null!;

    /// <summary>A small icon with a figure, for what a chart cannot show.</summary>
    private static Label Chip(Container row, string icon, string key)
    {
        var pale = new Color(0.78f, 0.83f, 0.9f);
        var chip = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Pass, TooltipText = L10n.Tip(key) };
        chip.AddThemeConstantOverride("separation", 5);
        row.AddChild(chip);
        NewIcon(chip, icon, 15, pale);
        return NewLabel(chip, 14, pale);
    }

    private static HBoxContainer Chips(MapChart chart)
    {
        var row = In(chart, new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Pass });
        row.AddThemeConstantOverride("separation", 16);
        return row;
    }

    private void FillCare()
    {
        _charts.Clear();
        var service = _main.Domains.Current;
        var (prefix, icon) = service switch { Domain.Police => ("police.", "police"), Domain.Fire => ("fire.", "fire"), _ => ("health.", "clinic") };
        var level = prefix + (service switch { Domain.Police => "crime", Domain.Fire => "risk", _ => "level" });

        var stand = NewChart(level);
        _careScore = stand.Head(service == Domain.Police ? "crime" : icon, "view." + level);
        _careStand = In(stand, new SliceBar(20, shares: true));

        var reach = NewChart(prefix + "reach");
        _careServed = reach.Head("pin", $"view.{prefix}reach");
        _careReach = In(reach, new SliceBar(20, shares: true));
        // they take the most looking after
        _careUnschooled = Chip(Chips(reach), "school1", "stat.unschooled");

        if (service == Domain.Police)
        {
            var patrol = NewChart("police.patrol");
            patrol.Head("car", "view.police.patrol");
            _carePatrol = In(patrol, new SliceBar(20, shares: true));
            _careOut = Chip(Chips(patrol), "police", "stat.patrols");
        }

        var live = NewChart(prefix + "live");
        _careCases = live.Head(icon, "care.today." + service);
        _careToday = In(live, new SliceBar(20));
        if (service == Domain.Police) return;
        var row = Chips(live);
        _careOut = Chip(row, "car", service == Domain.Fire ? "stat.engines" : "stat.ambulances");
        _careResponse = Chip(row, "clock", "stat.response");

        var minutes = NewChart(prefix + "minutes");
        _careMinutes = minutes.Head("clock", $"view.{prefix}minutes");
        _careCurve = In(minutes, new MinutesCurve(CityCare.Step, 6, Domains.ResponseTone));
    }

    private void ShowCare(CityCare care)
    {
        var anybody = care.Stand.Sum(s => s.Amount);
        _careScore.Text = anybody > 0 ? $"{care.Score * 100:0}%" : "–";
        _careStand.Set(care.Stand, anybody);
        var people = care.Reach.Sum(s => s.Amount);
        _careServed.Text = care.Needed && people > 0 ? $"{care.Reach.Where(s => s.Key == "reach.served").Sum(s => s.Amount) * 100.0 / people:0}%" : "";
        _careReach.Set(care.Reach, people);
        _careUnschooled.Text = Fmt(care.Unschooled);
        _careUnschooled.GetParent<Control>().GetParent<Control>().Visible = care.Needed;
        _careOut.Text = care.Out.ToString();
        var cases = care.Cases.Sum(s => s.Amount);
        _careCases.Text = Fmt(cases);
        // the evening before still tells more than an empty morning
        var title = _careCases.GetParent().GetChild<Label>(1);
        title.Text = L10n.T((care.Today ? "care.today." : "care.yesterday.") + care.Service);
        _careToday.Set(care.Cases, cases);
        if (care.Service == Domain.Police)
        {
            _carePatrol.Set(care.Patrol, care.Patrol.Sum(s => s.Amount));
            return;
        }
        _careResponse.Text = care.Response > 0 ? string.Format(L10n.T("care.minutes"), care.Response.ToString("0")) : "–";
        _careMinutes.Text = care.Average > 0 ? string.Format(L10n.T("care.average"), care.Average.ToString("0")) : "–";
        _careCurve.Set(care.Minutes, care.Average);
    }
}
