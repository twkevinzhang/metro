using System;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>How people came to a building, on its card: the share by metro, by bus and by car.</summary>
public partial class ModeRow : HBoxContainer
{
    private static readonly string[] Icon = ["car", "bus", "metro"];
    /// <summary>The order on the card: the metro first.</summary>
    private static readonly ShopMode[] Order = [ShopMode.Metro, ShopMode.Bus, ShopMode.Car];

    private readonly Label[] _share = new Label[3];

    public ModeRow()
    {
        MouseFilter = MouseFilterEnum.Pass;
        AddThemeConstantOverride("separation", 5);
        foreach (var mode in Order)
        {
            Hud.NewIcon(this, Icon[(int)mode], 18, mode switch { ShopMode.Metro => Domains.Look(Domain.Metro).tint, ShopMode.Bus => Palette.Bus, _ => Colors.White });
            _share[(int)mode] = Hud.NewLabel(this, 15);
            _share[(int)mode].CustomMinimumSize = new Vector2(42, 0);
        }
    }

    /// <summary>The share per way of travelling, in per cent, by <see cref="ShopMode"/>.</summary>
    public static int[] Shares(int[] came)
    {
        var all = Math.Max(1, came[0] + came[1] + came[2]);
        return Array.ConvertAll(came, n => Mathf.RoundToInt(n * 100f / all));
    }

    /// <summary>Shows the shares of those who came, with what they are of as a tooltip; nothing where nobody did.</summary>
    public void Show(int[]? came, string tip)
    {
        Visible = came is not null && came[0] + came[1] + came[2] > 0;
        if (!Visible) return;
        TooltipText = L10n.T(tip);
        var shares = Shares(came!);
        for (var i = 0; i < shares.Length; i++) _share[i].Text = $"{shares[i]}%";
    }
}
