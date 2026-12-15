using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>
/// The key to the two zoning maps, with figures: what each colour stands for and how many cells it covers, or how many
/// buildings of each sort stand at each level. The row under the mouse is the only one that stays lit on the map.
/// </summary>
public partial class ZoneTable : VBoxContainer
{
    private static readonly string[] Names = ["ZoneR.high", "ZoneR.low", "ZoneC.high", "ZoneC.low", "IndM", "IndL", "IndE", "IndH"];
    private static readonly string[] Classes = ["ZoneR.high", "ZoneR.low", "ZoneC.high", "ZoneC.low", "Industry"];

    private readonly Domains _maps;
    private readonly bool _levels;
    private readonly Label[,] _figures;

    public ZoneTable(Domains maps, bool levels)
    {
        _maps = maps;
        _levels = levels;
        AddThemeConstantOverride("separation", 2);
        var names = levels ? Classes : Names;
        var columns = levels ? 3 : 1;
        _figures = new Label[names.Length, columns];
        if (levels)
        {
            var head = new HBoxContainer();
            head.AddThemeConstantOverride("separation", 6);
            AddChild(head);
            head.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
            for (var l = 1; l <= 3; l++)
            {
                var cell = new VBoxContainer { CustomMinimumSize = new Vector2(ColumnWidth, 0) };
                cell.AddThemeConstantOverride("separation", 1);
                head.AddChild(cell);
                var n = Hud.NewLabel(cell, 13);
                n.Text = l.ToString();
                n.HorizontalAlignment = HorizontalAlignment.Center;
                cell.AddChild(new Swatch(Palette.Level(l), false) { CustomMinimumSize = new Vector2(0, 10) });
            }
        }
        for (var r = 0; r < names.Length; r++)
        {
            var index = r;
            var lit = new StyleBoxFlat { BgColor = new Color(1, 1, 1, 0.12f), CornerRadiusTopLeft = 5, CornerRadiusTopRight = 5, CornerRadiusBottomLeft = 5, CornerRadiusBottomRight = 5 };
            var box = new PanelContainer { MouseFilter = MouseFilterEnum.Stop };
            box.AddThemeStyleboxOverride("panel", new StyleBoxEmpty());
            box.MouseEntered += () => { _maps.Focus = index; box.AddThemeStyleboxOverride("panel", lit); };
            box.MouseExited += () => { if (_maps.Focus == index) _maps.Focus = -1; box.AddThemeStyleboxOverride("panel", new StyleBoxEmpty()); };
            AddChild(box);
            var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(0, 24) };
            row.AddThemeConstantOverride("separation", 6);
            box.AddChild(row);
            var low = r is 1 or 3;
            if (!levels) row.AddChild(new Swatch(Palette.Use(r), low) { CustomMinimumSize = new Vector2(22, 16), SizeFlagsVertical = SizeFlags.ShrinkCenter });
            else if (r < 4) row.AddChild(new Swatch(new Color(0.8f, 0.84f, 0.9f), low) { CustomMinimumSize = new Vector2(14, 14), SizeFlagsVertical = SizeFlags.ShrinkCenter });
            else row.AddChild(new Control { CustomMinimumSize = new Vector2(14, 0) });
            var name = Hud.NewLabel(row, 14, new Color(0.86f, 0.9f, 0.95f));
            name.Text = L10n.T(names[r]);
            name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            for (var c = 0; c < columns; c++)
            {
                var v = _figures[r, c] = Hud.NewLabel(row, 15);
                v.CustomMinimumSize = new Vector2(levels ? ColumnWidth : 44, 0);
                v.HorizontalAlignment = levels ? HorizontalAlignment.Center : HorizontalAlignment.Right;
            }
        }
        Refresh();
    }

    private const float ColumnWidth = 36;

    public void Refresh()
    {
        for (var r = 0; r < _figures.GetLength(0); r++)
        for (var c = 0; c < _figures.GetLength(1); c++)
            _figures[r, c].Text = (_levels ? _maps.LevelCounts[r, c] : _maps.UseCells[r]).ToString("#,0");
    }

    /// <summary>A patch of map colour, striped as low density is on the map.</summary>
    private sealed partial class Swatch(Color color, bool striped) : Control
    {
        public override void _Ready()
        {
            MouseFilter = MouseFilterEnum.Ignore;
            ClipContents = true;
        }

        public override void _Draw()
        {
            DrawRect(new Rect2(Vector2.Zero, Size), color);
            if (!striped) return;
            for (var x = -Size.Y; x < Size.X; x += 7)
                DrawLine(new Vector2(x, Size.Y), new Vector2(x + Size.Y, 0), new Color(0.95f, 0.96f, 0.98f), 2.4f);
        }
    }
}
