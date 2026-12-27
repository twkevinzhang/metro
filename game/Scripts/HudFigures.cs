using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>The panels of money and of people; those of happiness are in HudHappiness, of police, fire brigade and clinics in HudCare, and all the others in HudFields: charts to be read at a glance, each the switch for its own map of the city.</summary>
public partial class Hud
{
    internal const float FiguresWide = 340;

    private Label _figure = null!;
    private Label _income = null!, _expense = null!, _upkeepBy = null!, _inflation = null!;
    private SliceBar _in = null!, _out = null!;
    private Label _average = null!;
    private SliceBar _now = null!, _lives = null!, _ways = null!;
    private MinutesCurve _curve = null!;
    private WorkScale _work = null!;

    /// <summary>The one figure of the panel, between its name and the cross.</summary>
    private void Headline(Control head, string key)
    {
        _figure = NewLabel(head, 20);
        (_figure.MouseFilter, _figure.TooltipText) = (Control.MouseFilterEnum.Stop, L10n.Tip(key));
        head.MoveChild(_figure, head.GetChildCount() - 2);
    }

    private MapChart NewChart(string view)
    {
        var chart = new MapChart(_main.Domains, view) { CustomMinimumSize = new Vector2(FiguresWide, 0) };
        _domainBody.AddChild(chart);
        _charts[view] = chart;
        return chart;
    }

    private readonly Dictionary<string, MapChart> _charts = new();

    private static T In<T>(MapChart chart, T what) where T : Control
    {
        chart.Body.AddChild(what);
        return what;
    }

    private void FillBooks(Control head)
    {
        _charts.Clear();
        Headline(head, "delta");
        var taken = NewChart("money.tax");
        _income = taken.Head("arrowUp", null, Palette.Good);
        (_income.MouseFilter, _income.TooltipText) = (Control.MouseFilterEnum.Pass, L10n.Tip("money.in"));
        _in = In(taken, new SliceBar());
        var spent = NewChart("money.cost");
        _expense = spent.Head("arrowDown", null, Palette.Bad);
        (_expense.MouseFilter, _expense.TooltipText) = (Control.MouseFilterEnum.Pass, L10n.Tip("money.out"));
        _out = In(spent, new SliceBar());
        // why the same buildings cost more than they used to
        var why = Chips(spent);
        _upkeepBy = Chip(why, "people", "stat.upkeepFactor");
        _inflation = Chip(why, "clock", "stat.inflation");
        FillBudget(_domainBody);
    }

    private void FillFolk(Control head)
    {
        _charts.Clear();
        Headline(head, "stat.people");
        var now = NewChart("people.now");
        now.Head("pin", "folk.now");
        _now = In(now, new SliceBar());
        var lives = NewChart("people.homes");
        lives.Head("people", "folk.lives");
        _lives = In(lives, new SliceBar());
        var commute = NewChart("people.commute");
        _average = commute.Head("clock", "folk.commute");
        _curve = In(commute, new MinutesCurve(CityFolk.Step, 15, Domains.CommuteTone));
        _ways = In(commute, new SliceBar(20, shares: true));
        var work = NewChart("people.work");
        work.Head("job", "folk.work");
        _work = In(work, new WorkScale());
    }

    /// <summary>Writes the last figures read into the charts.</summary>
    private void ShowFigures()
    {
        var maps = _main.Domains;
        if (maps.Current == Domain.Money && maps.Books is { } books)
        {
            var net = books.Income - books.Expense;
            _figure.Text = $"{(net < 0 ? "−" : net > 0 ? "+" : "")}{Fmt(Math.Abs(net))}";
            _figure.AddThemeColorOverride("font_color", net < 0 ? Palette.Bad : net > 0 ? Palette.Good : Colors.White);
            _income.Text = Fmt(books.Income);
            _expense.Text = Fmt(books.Expense);
            var full = Math.Max(books.In.Sum(s => s.Amount), books.Out.Sum(s => s.Amount));
            _in.Set(books.In, full, Math.Min(0, net));
            _out.Set(books.Out, full, Math.Max(0, net));
            _upkeepBy.Text = $"×{books.UpkeepBySize:0.0}";
            _inflation.Text = $"+{(books.Inflation - 1) * 100:0}%";
        }
        if (maps.Current == Domain.People && maps.Folk is { } folk)
        {
            _figure.Text = Fmt(folk.Population);
            _now.Set(folk.Now, folk.Now.Sum(s => s.Amount));
            _lives.Set(folk.Lives, folk.Lives.Sum(s => s.Amount));
            _average.Text = folk.Average > 0 ? string.Format(L10n.T("folk.average"), folk.Average.ToString("0")) : "–";
            _curve.Set(folk.Minutes, folk.Average);
            _curve.Visible = folk.Average > 0;
            _ways.Set(folk.Ways, folk.Ways.Sum(s => s.Amount), more: new()
            {
                ["folk.Metro"] = string.Format(L10n.T("folk.riders"), Fmt(folk.MetroRiders)),
                ["folk.Bus"] = string.Format(L10n.T("folk.riders"), Fmt(folk.BusRiders)),
            });
            _ways.Visible = folk.Ways.Count > 0;
            _work.Set(folk.Open, folk.Jobless);
        }
        if (maps.Current == Domain.Mood && maps.Mood is { } mood) ShowMood(mood);
        if (maps.Care is { } care && care.Service == maps.Current) ShowCare(care);
        if (maps.Field is { } field && field.Field == maps.Current) ShowField(field);
    }

    /// <summary>How the purse has fared, and below it only what there is: events, bonds, debts.</summary>
    private void FillBudget(Control parent)
    {
        static void Hint(Control c, string key)
        {
            c.MouseFilter = Control.MouseFilterEnum.Stop;
            c.TooltipText = L10n.Tip(key);
        }
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 8);
        parent.AddChild(col);

        _graph = new MoneyGraph { CustomMinimumSize = new Vector2(FiguresWide, 64) };
        col.AddChild(_graph);
        Hint(_graph, "money.graph");

        _eventRow = new HBoxContainer();
        _eventRow.AddThemeConstantOverride("separation", 8);
        col.AddChild(_eventRow);
        Hint(NewIcon(_eventRow, "event", 18, EventPanel.Tint), "event.takings");
        _eventRow.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        _eventTakings = NewLabel(_eventRow, 18, Palette.Good);
        Hint(_eventTakings, "event.takings");

        _bonds = new HBoxContainer();
        _bonds.AddThemeConstantOverride("separation", 10);
        col.AddChild(_bonds);
        NewIcon(_bonds, "metro", 22, new Color(0.45f, 0.75f, 1f));
        _bondDaily = NewLabel(_bonds, 18, Palette.Bad);
        Hint(_bondDaily, "bond.daily");
        _bonds.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        _bondLeft = NewLabel(_bonds, 16);
        Hint(_bondLeft, "bond.left");

        _broke = new HBoxContainer();
        _broke.AddThemeConstantOverride("separation", 10);
        col.AddChild(_broke);
        NewIcon(_broke, "broken", 22, Palette.Bad);
        _brokeDays = NewLabel(_broke, 18, Palette.Bad);
        Hint(_broke, "broke.days");

        // only a city loaded with loans from before they were done away with has this row
        var loans = _loans = new HBoxContainer { Visible = false };
        loans.AddThemeConstantOverride("separation", 10);
        col.AddChild(loans);
        Hint(NewIcon(loans, "bank", 22), "loans");
        _loanPips = new HBoxContainer();
        loans.AddChild(_loanPips);
        for (var i = 0; i < OldLoansAtMost; i++)
            _loanPips.AddChild(new ColorRect { CustomMinimumSize = new Vector2(18, 18), Color = new Color(1, 1, 1, 0.15f) });
        loans.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        var repay = NewButton(loans, "minus", px: 18);
        repay.TooltipText = L10n.Tip("loan.repay");
        repay.Pressed += () => _main.Host.Enqueue(new RepayLoan());
    }

    /// <summary>For the automated tour: the middle of a chart, by the map it opens.</summary>
    internal Vector2 ChartPoint(string view) => _charts[view].GetGlobalRect().GetCenter();
    internal string[] ChartNames() => [.. _charts.Keys];
    internal Rect2 DomainRect => _domain.GetGlobalRect();
}
