using System;
using System.Linq;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>How people came to a building, on its card: the share on foot, by metro, by bus and by car.</summary>
public partial class ModeRow : HBoxContainer
{
    private static readonly string[] Icon = ["car", "bus", "metro", "walk"];
    /// <summary>The order on the card: those on foot first.</summary>
    private static readonly ShopMode[] Order = [ShopMode.Walk, ShopMode.Metro, ShopMode.Bus, ShopMode.Car];

    private readonly Label[] _share = new Label[4];

    public ModeRow() : this(false) { }

    /// <param name="walkers">Whether some of them come all the way on foot.</param>
    public ModeRow(bool walkers)
    {
        MouseFilter = MouseFilterEnum.Pass;
        AddThemeConstantOverride("separation", 5);
        foreach (var mode in Order)
        {
            if (mode == ShopMode.Walk && !walkers) continue;
            Hud.NewIcon(this, Icon[(int)mode], 18, mode switch { ShopMode.Metro => Domains.Look(Domain.Metro).tint, ShopMode.Bus => Palette.Bus, ShopMode.Walk => Domains.Look(Domain.Parks).tint, _ => Colors.White });
            _share[(int)mode] = Hud.NewLabel(this, 15);
            _share[(int)mode].CustomMinimumSize = new Vector2(42, 0);
        }
    }

    /// <summary>The share per way of travelling, in per cent, by <see cref="ShopMode"/>: always a hundred in all, unless nobody came.</summary>
    public static int[] Shares(int[] came)
    {
        var all = Math.Max(1, came.Sum());
        var shares = Array.ConvertAll(came, n => n * 100 / all);
        // what is left goes to those who lost most by rounding down
        foreach (var i in Enumerable.Range(0, came.Length).OrderByDescending(i => came[i] * 100 % all).Take(came.Sum() > 0 ? 100 - shares.Sum() : 0)) shares[i]++;
        return shares;
    }

    /// <summary>Shows the shares of those who came, with what they are of as a tooltip; nothing where nobody did.</summary>
    public void Show(int[]? came, string tip)
    {
        Visible = came is not null && came.Sum() > 0;
        if (!Visible) return;
        TooltipText = L10n.T(tip);
        var shares = Shares(came!);
        for (var i = 0; i < shares.Length; i++) _share[i].Text = $"{shares[i]}%";
    }
}
