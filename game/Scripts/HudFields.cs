using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>The panels of streets, land, supplies, schools, parks and transit: all put together from what <see cref="FieldFigures"/> says, a chart for each map.</summary>
public partial class Hud
{
    private readonly Dictionary<string, FieldChart> _fields = new();

    private void FillField()
    {
        _charts.Clear();
        _fields.Clear();
        var maps = _main.Domains;
        foreach (var view in Domains.Views[maps.Current])
            if (view.Clay) _fields[view.Key] = new(NewChart(view.Key), maps, view.Key);
    }

    private void ShowField(FieldFigures field)
    {
        var maps = _main.Domains;
        foreach (var figures in field.Views)
        {
            // with a building picked the map shows its people's ways, and so does the chart
            var watched = maps.ShowsCommutes && figures.View == maps.Active!.Key && maps.Commute is { Centre: >= 0 } watch ? WaysOf(watch, figures.View) : null;
            _fields[figures.View].Show(watched ?? figures);
        }
    }

    private static ViewFigures WaysOf(CommuteWatch watch, string view)
    {
        var order = new[] { ShopMode.Walk, ShopMode.Metro, ShopMode.Bus, ShopMode.Car };
        List<Slice> ways = [.. order.Select(m => new Slice("commute." + m, CommuteRenderer.Icon[(int)m], CommuteRenderer.Tint[(int)m].Lightened(0.15f), watch.ByMode[(int)m]))];
        var chips = new List<(string, string, string)> { ("clock", "commute.now", watch.UnderWay.ToString()) };
        if (watch.Unreachable > 0) chips.Add(("cross", "commute.lost", watch.Unreachable.ToString()));
        if (watch.FromHome) chips.Add(("people", "commute.jobless", watch.Jobless.ToString()));
        return new(view, "clock", ways.Sum(s => s.Amount).ToString("#,0"), "commute.all") { Bars = [new(ways.FindAll(s => s.Amount > 0), "unit.people")], Chips = [.. chips] };
    }

    /// <summary>One chart with whatever its figures call for; put together anew only when they call for something else.</summary>
    private sealed class FieldChart(MapChart chart, Domains maps, string view)
    {
        private string? _made;
        private Label _value = null!;
        private PressureGauge? _gauge;
        private SliceBar[] _bars = [];
        private MinutesCurve? _curve;
        private PillarRow? _pillars;
        private IndustryPanel? _firms;
        private Label[] _chips = [];

        public void Show(ViewFigures f)
        {
            var made = $"{f.ValueKey} {f.Load is not null} {f.Bars.Length} {f.Minutes is not null} {f.Pillars is not null} {f.Firms is not null} {string.Join(' ', f.Chips.Select(c => c.Key))}";
            if (made != _made) Make(f);
            _made = made;
            _value.Text = f.Value;
            if (f.Load is { } load) _gauge!.Show(load);
            for (var i = 0; i < _bars.Length; i++)
            {
                var (slices, unit) = f.Bars[i];
                _bars[i].Visible = slices.Count > 0;
                _bars[i].Set(slices, slices.Sum(s => s.Amount), unit: unit);
            }
            _curve?.Set(f.Minutes!, f.Average);
            if (_curve is not null) _curve.Visible = f.Average > 0;
            _pillars?.Set(f.Pillars!, f.Limit);
            if (_pillars is not null) _pillars.Visible = f.Pillars!.Count > 0;
            _firms?.Set(f.Firms!);
            for (var i = 0; i < _chips.Length; i++) _chips[i].Text = f.Chips[i].Text;
        }

        private void Make(ViewFigures f)
        {
            foreach (var c in chart.Body.GetChildren())
            {
                chart.Body.RemoveChild(c);
                c.QueueFree();
            }
            _value = chart.Head(f.Icon, "view." + view);
            if (f.ValueKey is { } key) (_value.MouseFilter, _value.TooltipText) = (Control.MouseFilterEnum.Pass, L10n.Tip(key));
            _gauge = f.Load is null ? null : In(chart, new PressureGauge());
            _bars = [.. f.Bars.Select(_ => In(chart, new SliceBar(20, shares: true) { Pointed = Point }))];
            _curve = f.Minutes is null ? null : In(chart, new MinutesCurve(CityFolk.Step, 15, Domains.MinutesTone(view)));
            _pillars = f.Pillars is null ? null : In(chart, new PillarRow());
            _firms = f.Firms is null ? null : In(chart, new IndustryPanel());
            if (f.Chips.Length == 0)
            {
                _chips = [];
                return;
            }
            var row = Chips(chart);
            _chips = [.. f.Chips.Select(c => Chip(row, c.Icon, c.Key))];
        }

        /// <summary>What is pointed at in the chart of the open map is all that stays lit on it.</summary>
        private void Point(int row)
        {
            if (maps.Active?.Key == view) maps.Focus = row;
        }
    }
}
