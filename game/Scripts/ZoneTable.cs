using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>
/// The key to the zoning maps, with figures: what each colour stands for, and how many cells or
/// buildings have it. The row under the mouse is the only one that stays lit on the map.
/// </summary>
public partial class ZoneTable : VBoxContainer
{
    private static readonly string[] Names = ["ZoneR.high", "ZoneR.low", "ZoneC.high", "ZoneC.low", "IndM", "IndL", "IndE", "IndH"];

    private readonly int[] _values;
    private readonly Label[] _figures;
    /// <summary>Which of the values each row of the table shows.</summary>
    private readonly int[] _rows;

    public ZoneTable(Domains maps, string view)
    {
        var use = view.EndsWith(".use");
        _values = use ? maps.UseCells : view.EndsWith(".level") ? maps.LevelCounts : maps.FootfallCells;
        _rows = use ? Domains.UseRows(view) : [.. System.Linq.Enumerable.Range(0, _values.Length)];
        _figures = new Label[_rows.Length];
        AddThemeConstantOverride("separation", 2);
        for (var r = 0; r < _figures.Length; r++)
        {
            var index = _rows[r];
            var lit = new StyleBoxFlat { BgColor = new Color(1, 1, 1, 0.12f), CornerRadiusTopLeft = 5, CornerRadiusTopRight = 5, CornerRadiusBottomLeft = 5, CornerRadiusBottomRight = 5 };
            var box = new PanelContainer { MouseFilter = MouseFilterEnum.Stop };
            box.AddThemeStyleboxOverride("panel", new StyleBoxEmpty());
            if (TouchMode.On) Hud.OnTap(box, () =>
            {
                maps.Focus = maps.Focus == index ? -1 : index;
                foreach (var other in GetChildren()) ((Control)other).AddThemeStyleboxOverride("panel", other == box && maps.Focus == index ? lit : new StyleBoxEmpty());
            });
            else
            {
                box.MouseEntered += () => { maps.Focus = index; box.AddThemeStyleboxOverride("panel", lit); };
                box.MouseExited += () => { if (maps.Focus == index) maps.Focus = -1; box.AddThemeStyleboxOverride("panel", new StyleBoxEmpty()); };
            }
            AddChild(TouchMode.Fit(box));
            var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(0, 24) };
            row.AddThemeConstantOverride("separation", 6);
            box.AddChild(row);
            row.AddChild(new ColorRect { Color = use ? Palette.Use(index) : r < 3 ? Palette.Level(r + 1) : Domains.Bad, MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(22, 16), SizeFlagsVertical = SizeFlags.ShrinkCenter });
            var name = Hud.NewLabel(row, 14, new Color(0.86f, 0.9f, 0.95f));
            name.Text = use ? L10n.T(Names[index]) : r < 3 ? string.Format(L10n.T("level"), r + 1) : L10n.T("block." + IndustryBlock.Customers);
            name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            var v = _figures[r] = Hud.NewLabel(row, 15);
            v.CustomMinimumSize = new Vector2(44, 0);
            v.HorizontalAlignment = HorizontalAlignment.Right;
        }
        Refresh();
    }

    public void Refresh()
    {
        for (var r = 0; r < _figures.Length; r++) _figures[r].Text = _values[_rows[r]].ToString("#,0");
    }
}
