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

    private HBoxContainer _customers = null!, _modes = null!, _tax = null!;
    private ProgressBar _bar = null!;
    private Label _count = null!, _taxText = null!;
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
        _bar.MaxValue = CommerceSpecs.FullRate;

        _modes = Row(5);
        foreach (var mode in Order)
        {
            Hud.NewIcon(_modes, Icon[(int)mode], 18, mode switch { ShopMode.Metro => Domains.Look(Domain.Metro).tint, ShopMode.Bus => Palette.Bus, _ => Colors.White });
            _share[(int)mode] = Hud.NewLabel(_modes, 15);
            _share[(int)mode].CustomMinimumSize = new Vector2(42, 0);
        }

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
        // a mall without a full day behind it has nothing to show yet
        _customers.Visible = s.Mall && s.Customers >= 0;
        if (_customers.Visible)
        {
            _count.Text = $"{s.Customers} / {s.CustomersNeeded}";
            var rate = s.Customers / (float)s.CustomersNeeded;
            _bar.Value = Mathf.Min(rate, CommerceSpecs.FullRate);
            ((StyleBoxFlat)_bar.GetThemeStylebox("fill")).BgColor = Domains.Grade((rate - CommerceSpecs.WeakRate) / (1 - CommerceSpecs.WeakRate));
        }
        _modes.Visible = s.Mall && s.ArrivedBy[0] + s.ArrivedBy[1] + s.ArrivedBy[2] > 0;
        if (_modes.Visible)
        {
            var shares = Shares(s.ArrivedBy);
            for (var i = 0; i < shares.Length; i++) _share[i].Text = $"{shares[i]}%";
        }
        _taxText.Text = "+" + s.Tax.ToString("#,0");
    }
}
