using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>How happy the residents are: a face beside the population, and a panel under it with what makes them so.</summary>
public partial class Hud
{
    private PanelContainer _mood = null!;
    private TextureRect _moodFace = null!, _moodArrow = null!;
    private Label _moodNow = null!, _moodGoal = null!;
    private HBoxContainer _moodCrowd = null!;
    private MoodBar _moodRise = null!;
    private static readonly (string icon, string key, float weight)[] MoodRows =
    [
        ("clock", "mood.commute", Happiness.CommuteWeight), ("clinic", "mood.health", Happiness.HealthWeight),
        ("parkL", "mood.leisure", Happiness.LeisureWeight), ("power", "mood.utilities", Happiness.UtilitiesWeight),
    ];
    private readonly MoodBar[] _moodBars = new MoodBar[MoodRows.Length];
    private readonly Label[] _moodMarks = new Label[MoodRows.Length];

    /// <summary>The face that goes with a happiness: sour where people take to the streets, glad where they go home again.</summary>
    internal static string Face(float happiness) => happiness < Happiness.StartsBelow ? "frown" : happiness < Happiness.EndsAt ? "meh" : "smile";

    /// <summary>In steps: every shade of an icon is a picture that is kept.</summary>
    internal static Color MoodTone(float happiness) => Domains.Grade(Mathf.Round(happiness * 10) / 10).Lightened(0.15f);

    private void BuildMoodDoor(Control row)
    {
        var door = Door(row, "open.happiness", ToggleMood);
        _moodFace = NewIcon(door, "smile", 22);
        _moodNow = NewLabel(door, 17);
        _moodArrow = NewIcon(door, "arrowUp", 12, Palette.Good);
        foreach (var c in new Control[] { _moodFace, _moodNow, _moodArrow })
        {
            c.MouseFilter = Control.MouseFilterEnum.Pass;
            Tip(c, "happiness");
        }
    }

    private void BuildMood(Control root)
    {
        _mood = NewPanel(root, 0.92f);
        _mood.Visible = false;
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 6);
        _mood.AddChild(col);

        var head = new HBoxContainer();
        col.AddChild(head);
        var title = NewLabel(head, 17);
        title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        Localized(() => title.Text = L10n.T("happiness"));
        Tip(title, "happiness");
        var close = NewButton(head, "cross", null, 14);
        close.Pressed += () => _mood.Visible = false;

        // while people are on the street: how far it is to where they go home
        _moodCrowd = new HBoxContainer();
        _moodCrowd.AddThemeConstantOverride("separation", 10);
        col.AddChild(_moodCrowd);
        NewIcon(_moodCrowd, "protest", 20, Palette.Bad.Lightened(0.3f));
        _moodCrowd.AddChild(_moodRise = new MoodBar { Mark = Happiness.EndsAt, CustomMinimumSize = new Vector2(120, 14), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter });
        _moodGoal = NewLabel(_moodCrowd, 15);
        Tip(_moodCrowd, "mood.protest");
        _moodCrowd.MouseFilter = Control.MouseFilterEnum.Stop;

        var table = new GridContainer { Columns = 4 };
        table.AddThemeConstantOverride("h_separation", 10);
        table.AddThemeConstantOverride("v_separation", 8);
        col.AddChild(table);
        for (var i = 0; i < MoodRows.Length; i++)
        {
            var (icon, key, weight) = MoodRows[i];
            var picture = NewIcon(table, icon, 18);
            var name = NewLabel(table, 15);
            Localized(() => name.Text = L10n.T(key));
            // as long as it counts, so the bars together show what the whole is made of
            var hold = new Control { CustomMinimumSize = new Vector2(150, 14), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, MouseFilter = Control.MouseFilterEnum.Ignore };
            table.AddChild(hold);
            hold.AddChild(_moodBars[i] = new MoodBar { Size = new Vector2(150 * weight / Happiness.CommuteWeight, 14) });
            _moodMarks[i] = NewLabel(table, 15);
            _moodMarks[i].CustomMinimumSize = new Vector2(62, 0);
            _moodMarks[i].HorizontalAlignment = HorizontalAlignment.Right;
            foreach (var c in new Control[] { picture, name, hold, _moodMarks[i] }) Tip(c, key);
        }
    }

    /// <summary>Happiness as it is written: never rounded up, or it would seem to have reached what ends a protest.</summary>
    internal static int MoodPercent(float happiness) => Mathf.FloorToInt(happiness * 100 + 0.001f);

    private void ToggleMood()
    {
        _mood.Visible = !_mood.Visible;
        // all three open in the same place
        if (_mood.Visible) _wants.Visible = _jump.Visible = false;
    }

    private void RefreshMood(HudData d)
    {
        var known = d.Happiness is not null;
        var now = d.Happiness ?? 0;
        _moodFace.Texture = Icons.Texture(known ? Face(now) : "meh", 44, known ? MoodTone(now) : new Color(1, 1, 1, 0.5f));
        _moodNow.Text = known ? $"{MoodPercent(now)}%" : "—";
        var change = known && d.HappinessBefore is { } before ? MoodPercent(now) - MoodPercent(before) : 0;
        _moodArrow.Visible = change != 0;
        if (change != 0) _moodArrow.Texture = Icons.Texture(change > 0 ? "arrowUp" : "arrowDown", 28, change > 0 ? Palette.Good : Palette.Bad);
        if (!_mood.Visible) return;
        _moodCrowd.Visible = d.Protest is not null;
        _moodRise.Set(now, MoodTone(now));
        _moodGoal.Text = $"{MoodPercent(now)}% / {Happiness.EndsAt * 100:0}%";
        for (var i = 0; i < MoodRows.Length; i++)
        {
            var part = d.HappinessParts[i];
            _moodBars[i].Set(known ? part : 0, MoodTone(part));
            _moodMarks[i].Text = known ? $"{part * MoodRows[i].weight * 100:0} / {MoodRows[i].weight * 100:0}" : "—";
        }
    }

    /// <summary>For the automated playtest.</summary>
    internal bool MoodOpen => _mood.Visible;

    /// <summary>A share from 0 to 1, with a line across it where something happens.</summary>
    private sealed partial class MoodBar : Control
    {
        public float Mark = -1;
        private float _value;
        private Color _color;

        public MoodBar() => MouseFilter = MouseFilterEnum.Ignore;

        public void Set(float value, Color color)
        {
            if (_value == value && _color == color) return;
            (_value, _color) = (Mathf.Clamp(value, 0, 1), color);
            QueueRedraw();
        }

        public override void _Draw()
        {
            DrawRect(new Rect2(Vector2.Zero, Size), new Color(1, 1, 1, 0.12f));
            DrawRect(new Rect2(0, 0, Size.X * _value, Size.Y), _color);
            if (Mark >= 0) DrawLine(new Vector2(Size.X * Mark, -2), new Vector2(Size.X * Mark, Size.Y + 2), Colors.White, 2);
        }
    }
}
