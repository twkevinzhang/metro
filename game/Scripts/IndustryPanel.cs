using System;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>How one kind of industry is doing, read under the sim lock.</summary>
public struct IndustryFigures
{
    public const int MarketDays = 30;

    public int Jobs, Staff, Tax;
    public IndustryBlock Block;
    /// <summary>How much firms want to come, -1..1.</summary>
    public float Demand;
    public float Commute, Freight;
    /// <summary>The kind's market over the last days, oldest first, today last (0.6..1).</summary>
    public float[] Market;

    public static void Read(SimWorld w, IndustryFigures[] into)
    {
        foreach (var k in IndustrySpecs.All)
        {
            ref var f = ref into[(int)k];
            f.Jobs = f.Staff = 0;
            f.Tax = w.Budget.Tax(k);
            f.Block = w.KindBlock(k);
            f.Demand = w.IndustryDemand(k);
            f.Commute = w.CommuteMinutes(k);
            f.Freight = w.FreightRatio(k);
            f.Market ??= new float[MarketDays];
            for (var d = 0; d < MarketDays; d++) f.Market[d] = w.Market(k, w.Clock.Day - MarketDays + 1 + d);
        }
        foreach (var b in w.Buildings)
        {
            if (b is null || b.Abandoned || b.Industry == IndustryKind.None) continue;
            into[(int)b.Industry].Jobs += b.Capacity;
            into[(int)b.Industry].Staff += b.Occupants;
        }
    }
}

/// <summary>The industry map's table: a row per kind with its market, jobs, vacancies and tax, then the city's worst commute and freight.</summary>
public partial class IndustryPanel : VBoxContainer
{
    private sealed class Row
    {
        public Control Figures = null!, Closed = null!;
        public MarketLine Market = null!;
        public Label Demand = null!, Jobs = null!, Open = null!, Tax = null!, Why = null!;
        public TextureRect Arrow = null!;
        public HSlider Slider = null!;
        public double Held;
    }

    private static readonly Color Soft = new(0.8f, 0.85f, 0.92f);
    private readonly Row[] _rows = new Row[IndustrySpecs.Kinds];
    private readonly Action<IndustryKind, int> _setTax;
    private readonly TextureRect _commuteFace, _freightFace;
    private readonly Label _commute, _freight;
    private bool _syncing;

    public IndustryPanel(Action<IndustryKind, int> setTax)
    {
        _setTax = setTax;
        AddThemeConstantOverride("separation", 6);
        foreach (var k in IndustrySpecs.All) _rows[(int)k] = NewRow(k);

        var foot = new HBoxContainer();
        foot.AddThemeConstantOverride("separation", 22);
        AddChild(foot);
        (_commuteFace, _commute) = Worst(foot, "car", "ind.commute");
        (_freightFace, _freight) = Worst(foot, "truck", "ind.freight");
    }

    private static T Hint<T>(T c, string key) where T : Control
    {
        c.MouseFilter = MouseFilterEnum.Pass;
        c.TooltipText = L10n.Tip(key);
        return c;
    }

    private static HBoxContainer Pair(Control parent, string icon, string tip, float width, out Label label)
    {
        var box = Hint(new HBoxContainer { CustomMinimumSize = new Vector2(width, 0) }, tip);
        box.AddThemeConstantOverride("separation", 5);
        parent.AddChild(box);
        Hud.NewIcon(box, icon, 16, Soft);
        label = Hud.NewLabel(box, 15);
        return box;
    }

    private static (TextureRect face, Label value) Worst(Control parent, string icon, string tip)
    {
        var box = Pair(parent, icon, tip, 0, out var value);
        var face = Hud.NewIcon(box, "faceGood", 20);
        box.MoveChild(face, 1);
        return (face, value);
    }

    private Row NewRow(IndustryKind k)
    {
        var row = new Row();
        var line = new HBoxContainer { CustomMinimumSize = new Vector2(0, 30) };
        line.AddThemeConstantOverride("separation", 10);
        AddChild(line);
        var swatch = Hint(new HBoxContainer { CustomMinimumSize = new Vector2(138, 0) }, KeyOf(k));
        swatch.AddThemeConstantOverride("separation", 6);
        line.AddChild(swatch);
        Hud.NewIcon(swatch, "zoneI", 20, Palette.Industry(k));
        Hud.NewLabel(swatch, 15).Text = L10n.T(KeyOf(k));

        var figures = new HBoxContainer();
        figures.AddThemeConstantOverride("separation", 10);
        line.AddChild(figures);
        row.Figures = figures;
        row.Market = Hint(new MarketLine { CustomMinimumSize = new Vector2(64, 24), SizeFlagsVertical = SizeFlags.ShrinkCenter }, "ind.market");
        figures.AddChild(row.Market);
        var demand = Hint(new HBoxContainer { CustomMinimumSize = new Vector2(62, 0) }, "ind.demand");
        demand.AddThemeConstantOverride("separation", 4);
        figures.AddChild(demand);
        row.Arrow = Hud.NewIcon(demand, "arrowUp", 14);
        row.Demand = Hud.NewLabel(demand, 15);
        Pair(figures, "job", "ind.jobs", 74, out row.Jobs);
        Pair(figures, "empty", "ind.open", 60, out row.Open);
        row.Slider = Hint(new HSlider { MinValue = 0, MaxValue = 20, Step = 1, CustomMinimumSize = new Vector2(110, 24), SizeFlagsVertical = SizeFlags.ShrinkCenter, FocusMode = FocusModeEnum.None }, "ind.tax");
        row.Slider.MouseFilter = MouseFilterEnum.Stop;
        figures.AddChild(row.Slider);
        row.Tax = Hud.NewLabel(figures, 15);
        row.Tax.CustomMinimumSize = new Vector2(34, 0);
        row.Slider.ValueChanged += v =>
        {
            if (_syncing) return;
            row.Held = 1;
            row.Tax.Text = $"{v:0}%";
            _setTax(k, (int)v);
        };

        var closed = Hint(new HBoxContainer { Visible = false }, "ind.closed");
        closed.AddThemeConstantOverride("separation", 6);
        line.AddChild(closed);
        row.Closed = closed;
        Hud.NewIcon(closed, "cross", 18);
        row.Why = Hud.NewLabel(closed, 15, Soft);
        return row;
    }

    /// <summary>The text key a kind shares with its tool.</summary>
    public static string KeyOf(IndustryKind k) => k switch { IndustryKind.Logistics => "IndL", IndustryKind.Electronics => "IndE", IndustryKind.Headquarters => "IndH", _ => "IndM" };

    public static (string icon, Color tint) Face(float score) =>
        (score >= 0.67f ? "faceGood" : score >= 0.34f ? "faceMid" : "faceBad", Domains.Grade(score).Lightened(0.15f));

    // a slider the player has just moved keeps its value until the figures have caught up
    public override void _Process(double delta)
    {
        foreach (var row in _rows)
            if (row is not null) row.Held = Math.Max(0, row.Held - delta);
    }

    public void Show(IndustryFigures[] all)
    {
        float commute = 0, freight = 1;
        _syncing = true;
        foreach (var k in IndustrySpecs.All)
        {
            var f = all[(int)k];
            var row = _rows[(int)k];
            commute = Math.Max(commute, f.Commute);
            freight = Math.Max(freight, f.Freight);
            // firms that are already here keep their figures and their tax even when no more would come
            var closed = f.Block != IndustryBlock.None && f.Jobs == 0;
            row.Closed.Visible = closed;
            row.Figures.Visible = !closed;
            row.Why.Text = closed ? L10n.T("block." + f.Block) : "";
            row.Market.Set(f.Market);
            var growing = f.Demand > 0;
            row.Arrow.Texture = Icons.Texture(growing ? "arrowUp" : "arrowDown", 28, growing ? Palette.Good : Palette.Bad.Lightened(0.2f));
            row.Demand.Text = $"{f.Demand * 100:0}%";
            row.Jobs.Text = f.Jobs.ToString("#,0");
            row.Open.Text = f.Jobs > 0 ? $"{(f.Jobs - f.Staff) * 100f / f.Jobs:0}%" : "–";
            if (row.Held > 0) continue;
            row.Slider.Value = f.Tax;
            row.Tax.Text = f.Tax + "%";
            row.Tax.AddThemeColorOverride("font_color", f.Tax > IndustrySpecs.TaxTolerance(k) ? Palette.Bad.Lightened(0.2f) : Colors.White);
        }
        _syncing = false;
        Put(_commuteFace, _commute, SimWorld.CommuteScoreOf(commute), commute > 0 ? $"{commute:0} {L10n.T("minutes")}" : "–");
        Put(_freightFace, _freight, SimWorld.FreightScoreOf(freight), $"{freight:0.0}×");
    }

    private static void Put(TextureRect face, Label label, float score, string text)
    {
        var (icon, tint) = Face(score);
        face.Texture = Icons.Texture(icon, 40, tint);
        label.Text = text;
    }

    /// <summary>A small line of the market over the last month, today's end marked.</summary>
    private sealed partial class MarketLine : Control
    {
        private float[] _values = [];

        public void Set(float[] values)
        {
            _values = values;
            QueueRedraw();
        }

        public override void _Draw()
        {
            DrawRect(new Rect2(Vector2.Zero, Size), new Color(1, 1, 1, 0.05f));
            if (_values.Length < 2) return;
            Vector2 At(int i) => new(3 + i * (Size.X - 6) / (_values.Length - 1), Size.Y - 3 - Mathf.Clamp((_values[i] - 0.6f) / 0.4f, 0, 1) * (Size.Y - 6));
            var c = Domains.Grade((_values[^1] - 0.6f) / 0.4f);
            for (var i = 1; i < _values.Length; i++) DrawLine(At(i - 1), At(i), c, 2, true);
            DrawCircle(At(_values.Length - 1), 2.6f, Colors.White);
        }
    }
}
