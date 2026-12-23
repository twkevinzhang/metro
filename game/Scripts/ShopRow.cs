using System;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>
/// What a shop says on its card: a mall its customers against what it lives off and how they came,
/// every shop the tax it paid yesterday.
/// </summary>
public partial class ShopRow : VBoxContainer
{
    private static readonly string[] Icon = ["car", "bus", "metro"];
    /// <summary>The order on the card: the metro first.</summary>
    private static readonly ShopMode[] Order = [ShopMode.Metro, ShopMode.Bus, ShopMode.Car];

    private HBoxContainer _customers = null!, _modes = null!, _tax = null!, _stock = null!, _sources = null!, _empty = null!;
    private ProgressBar _bar = null!, _stockBar = null!;
    private Label _count = null!, _taxText = null!, _stockText = null!, _outside = null!, _city = null!, _emptyText = null!;
    private readonly Label[] _share = new Label[3];

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeConstantOverride("separation", 8);

        HBoxContainer Row(int gap = 8)
        {
            var r = new HBoxContainer { MouseFilter = MouseFilterEnum.Pass };
            r.AddThemeConstantOverride("separation", gap);
            AddChild(r);
            return r;
        }

        _customers = Row();
        Hud.NewIcon(_customers, "bag", 20);
        _count = Hud.NewLabel(_customers, 17);
        _count.CustomMinimumSize = new Vector2(78, 0);
        _bar = Hud.NewBar(_customers, 96);
        _bar.MaxValue = CommerceSpecs.TopTrade;

        _modes = Row(5);
        foreach (var mode in Order)
        {
            Hud.NewIcon(_modes, Icon[(int)mode], 18, mode switch { ShopMode.Metro => Domains.Look(Domain.Metro).tint, ShopMode.Bus => Palette.Bus, _ => Colors.White });
            _share[(int)mode] = Hud.NewLabel(_modes, 15);
            _share[(int)mode].CustomMinimumSize = new Vector2(42, 0);
        }

        // what is on the shelves, where the goods came from, and who went home with nothing
        _stock = Row();
        Hud.NewIcon(_stock, "box", 20);
        _stockText = Hud.NewLabel(_stock, 17);
        _stockText.CustomMinimumSize = new Vector2(78, 0);
        _stockBar = Hud.NewBar(_stock, 96);
        _sources = Row(5);
        Hud.NewIcon(_sources, "truck", 18);
        _outside = Hud.NewLabel(_sources, 15);
        _outside.CustomMinimumSize = new Vector2(42, 0);
        Hud.NewIcon(_sources, "zoneI", 18);
        _city = Hud.NewLabel(_sources, 15);
        _city.CustomMinimumSize = new Vector2(42, 0);
        _empty = Row();
        Hud.NewIcon(_empty, "empty", 20, Palette.Bad.Lightened(0.3f));
        _emptyText = Hud.NewLabel(_empty, 17, Palette.Bad.Lightened(0.3f));

        _tax = Row();
        Hud.NewIcon(_tax, "coin", 18, new Color(1f, 0.82f, 0.3f));
        _taxText = Hud.NewLabel(_tax, 16, Palette.Good.Lightened(0.25f));
    }

    /// <summary>The share of yesterday's customers per way of travelling, in per cent, by <see cref="ShopMode"/>.</summary>
    public static int[] Shares(int[] arrived)
    {
        var all = Math.Max(1, arrived[0] + arrived[1] + arrived[2]);
        return Array.ConvertAll(arrived, n => Mathf.RoundToInt(n * 100f / all));
    }

    public void Show(HudData.BuildingInfo s)
    {
        Visible = s.Kind == BuildingKind.Zoned && s.Zone == ZoneType.Commercial && !s.Vacant && !s.Abandoned;
        if (!Visible) return;
        _customers.TooltipText = L10n.T("card.customers");
        _modes.TooltipText = L10n.T("card.modes");
        _tax.TooltipText = L10n.T("card.tax");
        _stock.TooltipText = L10n.T(s.Stock == 0 ? "bubble.Unstocked" : "supply.stock");
        _sources.TooltipText = $"{L10n.T("supply.outside")} / {L10n.T("supply.park")}";
        _empty.TooltipText = L10n.T("supply.empty");
        // a mall without a full day behind it has nothing to show yet
        _customers.Visible = s.Mall && s.Customers >= 0;
        if (_customers.Visible)
        {
            _count.Text = $"{s.Customers} / {s.CustomersNeeded}";
            var rate = s.Customers / (float)s.CustomersNeeded;
            _bar.Value = Mathf.Min(rate, CommerceSpecs.TopTrade);
            ((StyleBoxFlat)_bar.GetThemeStylebox("fill")).BgColor = Domains.CustomerTone(rate);
        }
        _modes.Visible = s.Mall && s.ArrivedBy[0] + s.ArrivedBy[1] + s.ArrivedBy[2] > 0;
        if (_modes.Visible)
        {
            var shares = Shares(s.ArrivedBy);
            for (var i = 0; i < shares.Length; i++) _share[i].Text = $"{shares[i]}%";
        }
        _stock.Visible = s.Mall;
        if (_stock.Visible)
        {
            _stockText.Text = $"{s.Stock} / {s.StockCap}";
            var fill = s.StockCap > 0 ? s.Stock / (float)s.StockCap : 0;
            _stockBar.Value = fill;
            var tone = Domains.Grade(Mathf.Clamp(fill / CommerceSpecs.ReorderShare, 0, 1));
            ((StyleBoxFlat)_stockBar.GetThemeStylebox("fill")).BgColor = tone;
            _stockText.AddThemeColorOverride("font_color", s.Stock == 0 ? Palette.Bad.Lightened(0.3f) : Colors.White);
        }
        _sources.Visible = s.Mall && s.HasLoads;
        if (_sources.Visible)
        {
            var outside = Mathf.RoundToInt(s.OutsideShare * 100);
            _outside.Text = $"{outside}%";
            _city.Text = $"{100 - outside}%";
        }
        _empty.Visible = s.Mall && s.EmptyYesterday > 0;
        _emptyText.Text = s.EmptyYesterday.ToString();
        _taxText.Text = "+" + s.Tax.ToString("#,0");
    }
}
