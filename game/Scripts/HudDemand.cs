using Godot;

namespace OpenCity.Game;

/// <summary>The panel under the demand bars: who wants to come, a row each.</summary>
public partial class Hud
{
    private PanelContainer _wants = null!;
    private readonly DemandLine[] _wantLines = new DemandLine[DemandRows.Length];
    private readonly Label[] _wantValues = new Label[DemandRows.Length];

    private void BuildWants(Control root)
    {
        _wants = NewPanel(root, 0.92f);
        _wants.Visible = false;
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 4);
        _wants.AddChild(col);

        var head = new HBoxContainer();
        col.AddChild(head);
        var title = NewLabel(head, 17);
        title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        Localized(() => title.Text = L10n.T("demand.title"));
        Tip(title, "demand.title");
        var close = NewButton(head, "cross", null, 14);
        close.Pressed += () => _wants.Visible = false;
        Tip(close, "close");

        var table = new GridContainer { Columns = 3 };
        table.AddThemeConstantOverride("h_separation", 12);
        table.AddThemeConstantOverride("v_separation", 8);
        col.AddChild(table);
        for (var i = 0; i < DemandRows.Length; i++)
        {
            var (key, color) = DemandRows[i];
            var name = NewLabel(table, 15);
            Localized(() => name.Text = L10n.T(key));
            _wantLines[i] = new DemandLine(color) { CustomMinimumSize = new Vector2(120, 14), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
            table.AddChild(_wantLines[i]);
            _wantValues[i] = NewLabel(table, 15);
            _wantValues[i].CustomMinimumSize = new Vector2(52, 0);
            _wantValues[i].HorizontalAlignment = HorizontalAlignment.Right;
            var why = i switch { 0 => "demand.homes.d", 1 => "demand.corner.d", 2 => "demand.malls.d", _ => "demand.firms.d" };
            foreach (var c in new Control[] { name, _wantLines[i], _wantValues[i] })
            {
                c.MouseFilter = Control.MouseFilterEnum.Stop;
                Localized(() => c.TooltipText = $"{L10n.T(key)}\n{L10n.T(why)}");
            }
        }
    }

    private void ToggleWants()
    {
        _wants.Visible = !_wants.Visible;
        // both open beside the clock
        if (_wants.Visible) _jump.Visible = _mood.Visible = false;
    }

    private void ShowWants()
    {
        for (var i = 0; i < DemandRows.Length; i++)
        {
            _wantLines[i].Set(_demandNow[i]);
            _wantValues[i].Text = Percent(_demandNow[i]);
        }
    }

    /// <summary>For the automated playtest.</summary>
    internal bool WantsOpen => _wants.Visible;

    private static string Percent(float v) => $"{v * 100:+0;-0;0}%";

    /// <summary>One demand from -1 to 1: to the right of the middle they are keen, to the left staying away.</summary>
    private sealed partial class DemandLine(Color color) : Control
    {
        private float _value;

        public void Set(float value)
        {
            _value = Mathf.Clamp(value, -1, 1);
            QueueRedraw();
        }

        public override void _Draw()
        {
            var mid = Mathf.Round(Size.X / 2);
            DrawRect(new Rect2(Vector2.Zero, Size), new Color(1, 1, 1, 0.05f));
            var w = _value * mid;
            DrawRect(new Rect2(w < 0 ? mid + w : mid, 0, Mathf.Abs(w), Size.Y), w < 0 ? color.Darkened(0.35f) : color);
            DrawLine(new Vector2(mid, 0), new Vector2(mid, Size.Y), new Color(1, 1, 1, 0.5f), 1);
        }
    }
}
