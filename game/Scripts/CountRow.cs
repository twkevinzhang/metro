using Godot;

namespace OpenCity.Game;

/// <summary>A strip of small icons with a number beside each; what the numbers are is left to the tip.</summary>
public partial class CountRow : HBoxContainer
{
    private readonly Label[] _count;

    public CountRow(params (string Icon, Color Tint)[] cells)
    {
        MouseFilter = MouseFilterEnum.Pass;
        AddThemeConstantOverride("separation", 5);
        _count = new Label[cells.Length];
        for (var i = 0; i < cells.Length; i++)
        {
            Hud.NewIcon(this, cells[i].Icon, 18, cells[i].Tint);
            _count[i] = Hud.NewLabel(this, 15);
            _count[i].CustomMinimumSize = new Vector2(34, 0);
        }
    }

    /// <summary>Hidden when there is nothing to count.</summary>
    public void Show(int[]? counts, string tip)
    {
        Visible = counts is not null;
        if (!Visible) return;
        TooltipText = L10n.T(tip);
        for (var i = 0; i < _count.Length; i++) _count[i].Text = counts![i].ToString("#,0");
    }
}
