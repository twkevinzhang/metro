using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>How happy the residents are: a face beside the population, and a panel under it with what makes them so.</summary>
public partial class Hud
{
    private PanelContainer _mood = null!;
    private const float MoodWide = 320, MoodSide = 14;
    private TextureRect _moodFace = null!, _moodArrow = null!;
    private Label _moodNow = null!, _moodTotal = null!, _moodSay = null!, _moodTodo = null!;
    private MoodScale _moodScale = null!;
    private readonly StyleBoxFlat _moodBand = new() { ContentMarginLeft = MoodSide, ContentMarginRight = MoodSide, ContentMarginTop = 7, ContentMarginBottom = 8 };
    /// <summary>What happiness is made of; each has a colour of its own for what it takes away.</summary>
    private static readonly (string Icon, string Key, float Weight, Color Tint)[] MoodRows =
    [
        ("clock", "mood.commute", Happiness.CommuteWeight, new(0.45f, 0.66f, 1f)), ("clinic", "mood.health", Happiness.HealthWeight, new(0.4f, 0.85f, 0.75f)),
        ("parkL", "mood.leisure", Happiness.LeisureWeight, new(0.5f, 0.85f, 0.45f)), ("power", "mood.utilities", Happiness.UtilitiesWeight, Palette.Power),
    ];
    private static readonly Color MoodFull = new(0.49f, 0.53f, 0.6f);
    private readonly TextureRect[] _moodIcons = new TextureRect[MoodRows.Length];
    private readonly Label[] _moodLost = new Label[MoodRows.Length];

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
        _mood.CustomMinimumSize = new Vector2(MoodWide, 0);
        // the band runs from edge to edge, so the sides are left to what is inside
        var panel = Panel(0.92f);
        (panel.ContentMarginLeft, panel.ContentMarginRight, panel.ContentMarginTop, panel.ContentMarginBottom) = (0, 0, 8, 12);
        _mood.AddThemeStyleboxOverride("panel", panel);
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 8);
        _mood.AddChild(col);

        VBoxContainer Inset()
        {
            var m = new MarginContainer();
            m.AddThemeConstantOverride("margin_left", (int)MoodSide);
            m.AddThemeConstantOverride("margin_right", (int)MoodSide);
            col.AddChild(m);
            var box = new VBoxContainer();
            box.AddThemeConstantOverride("separation", 5);
            m.AddChild(box);
            return box;
        }

        var head = new HBoxContainer();
        head.AddThemeConstantOverride("separation", 10);
        Inset().AddChild(head);
        var title = NewLabel(head, 18);
        Localized(() => title.Text = L10n.T("happiness"));
        Tip(title, "happiness");
        _moodTotal = NewLabel(head, 22);
        _moodTotal.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        Tip(_moodTotal, "happiness");
        var close = NewButton(head, "cross", null, 14);
        close.Pressed += () => _mood.Visible = false;
        Tip(close, "close");

        var band = new PanelContainer();
        band.AddThemeStyleboxOverride("panel", _moodBand);
        col.AddChild(band);
        Tip(band, "mood.band");
        var news = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        news.AddThemeConstantOverride("separation", 0);
        band.AddChild(news);
        _moodSay = NewLabel(news, 17);
        _moodTodo = NewLabel(news, 14, new Color(0.89f, 0.91f, 0.94f));

        var body = Inset();
        body.AddChild(_moodScale = new MoodScale());
        Tip(_moodScale, "happiness");
        for (var i = 0; i < MoodRows.Length; i++)
        {
            var row = new HBoxContainer { CustomMinimumSize = new Vector2(0, 24) };
            row.AddThemeConstantOverride("separation", 9);
            body.AddChild(row);
            _moodIcons[i] = NewIcon(row, MoodRows[i].Icon, 18);
            var name = NewLabel(row, 15);
            var key = MoodRows[i].Key;
            Localized(() => name.Text = L10n.T(key));
            name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            _moodLost[i] = NewLabel(row, 16);
            Tip(row, key);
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
        var tone = known ? MoodTone(now) : new Color(0.68f, 0.72f, 0.78f);
        int[] lost = known ? MoodLosses(d.HappinessParts, 100 - MoodPercent(now)) : [0, 0, 0, 0];
        var worst = System.Array.IndexOf(lost, System.Linq.Enumerable.Max(lost));
        var protest = d.Protest is not null;
        if (protest) tone = Palette.Bad.Lightened(0.25f);
        var cause = L10n.T(MoodRows[worst].Key);
        (_moodSay.Text, _moodTodo.Text) = !known ? d.Population > 0 ? (L10n.T("mood.tomorrow"), L10n.T("mood.midnight")) : (L10n.T("mood.nobody"), L10n.T("mood.nobody.todo"))
            : protest ? (L10n.T("mood.crowd"), string.Format(L10n.T("mood.crowd.todo"), $"{Happiness.EndsAt * 100:0}%"))
            // so little is missing that nothing needs doing
            : MoodPercent(now) >= 90 ? (L10n.T("mood.fine"), L10n.T("mood.fine.todo"))
            : (string.Format(L10n.T("mood.worst"), cause), L10n.T(MoodRows[worst].Key + ".todo"));
        _moodSay.AddThemeColorOverride("font_color", tone);
        _moodBand.BgColor = tone with { A = 0.17f };
        _moodTotal.Text = known ? $"{MoodPercent(now)}%" : "";
        _moodTotal.AddThemeColorOverride("font_color", tone);
        _moodScale.Set(known ? MoodPercent(now) : -1, lost, known ? Face(now) : "meh", tone, protest);
        for (var i = 0; i < MoodRows.Length; i++)
        {
            _moodIcons[i].Texture = Icons.Texture(MoodRows[i].Icon, 36, lost[i] > 0 ? MoodRows[i].Tint : MoodFull);
            _moodLost[i].Text = !known ? "" : lost[i] > 0 ? $"−{lost[i]}%" : L10n.T("mood.full");
            _moodLost[i].AddThemeColorOverride("font_color", lost[i] > 0 ? Colors.White : MoodFull);
        }
    }

    /// <summary>How many of the hundred each part takes away, in whole numbers that come to <paramref name="all"/> together.</summary>
    internal static int[] MoodLosses(float[] parts, int all)
    {
        var exact = new float[parts.Length];
        for (var i = 0; i < parts.Length; i++) exact[i] = (1 - Mathf.Clamp(parts[i], 0, 1)) * MoodRows[i].Weight * 100;
        var lost = System.Array.ConvertAll(exact, x => Mathf.FloorToInt(x + 0.001f));
        // what rounding left over goes to whoever lost most by it
        for (var left = all - System.Linq.Enumerable.Sum(lost); left > 0; left--)
        {
            var next = 0;
            for (var i = 1; i < lost.Length; i++)
                if (exact[i] - lost[i] > exact[next] - lost[next]) next = i;
            lost[next]++;
        }
        return lost;
    }

    /// <summary>For the automated playtest.</summary>
    internal bool MoodOpen => _mood.Visible;

    /// <summary>One bar for the whole hundred: white is what the city has, with its face at the end of it, and then what each part takes away, in its colour.</summary>
    private sealed partial class MoodScale : Control
    {
        private const float FaceSize = 30, Top = 36, Thick = 14, Gap = 2;
        private const int TextSize = 12;
        private int _now = -1;
        private int[] _lost = [];
        private string _face = "meh";
        private Color _tone;
        private bool _protest;

        public MoodScale() => CustomMinimumSize = new Vector2(MoodWide - MoodSide * 2, Top + Thick + 28);

        /// <param name="now">The happiness in per cent, below 0 when it is not known.</param>
        public void Set(int now, int[] lost, string face, Color tone, bool protest)
        {
            if (now == _now && face == _face && tone == _tone && protest == _protest && System.Linq.Enumerable.SequenceEqual(lost, _lost)) return;
            (_now, _lost, _face, _tone, _protest) = (now, lost, face, tone, protest);
            QueueRedraw();
        }

        public override void _Notification(int what)
        {
            // the words under the lines may be in another language now
            if (what == NotificationVisibilityChanged) QueueRedraw();
        }

        private float X(float percent) => Size.X * percent / 100;

        public override void _Draw()
        {
            if (_now < 0) DrawRect(new Rect2(0, Top, Size.X, Thick), new Color(1, 1, 1, 0.12f));
            else
            {
                float from = _now;
                if (_now > 0) DrawRect(new Rect2(0, Top, X(_now), Thick), new Color(0.91f, 0.93f, 0.96f));
                for (var i = 0; i < _lost.Length; i++)
                {
                    if (_lost[i] == 0) continue;
                    DrawRect(new Rect2(X(from) + Gap, Top, Mathf.Max(1, X(_lost[i]) - Gap), Thick), MoodRows[i].Tint with { A = 0.85f });
                    from += _lost[i];
                }
                var left = Mathf.Clamp(X(_now) - FaceSize / 2, 0, Size.X - FaceSize);
                DrawTextureRect(Icons.Texture(_face, 60, _tone), new Rect2(left, 0, FaceSize, FaceSize), false);
            }
            Line(Happiness.StartsBelow, "mood.starts", Palette.Bad.Lightened(0.15f), _protest ? -1 : 0);
            if (_protest) Line(Happiness.EndsAt, "mood.ends", Colors.White, 1);
        }

        /// <param name="side">Which way the word goes from the line: -1 left, 0 under it, 1 right.</param>
        private void Line(float share, string key, Color color, int side)
        {
            var x = X(share * 100);
            // dark on both sides, for the line crosses white as well as colours
            DrawRect(new Rect2(x - 2, Top - 4, 4, Thick + 8), new Color(0.07f, 0.09f, 0.12f, 0.8f));
            DrawRect(new Rect2(x - 1, Top - 4, 2, Thick + 8), color);
            var font = GetThemeDefaultFont();
            var text = L10n.T(key);
            var wide = font.GetStringSize(text, fontSize: TextSize).X;
            DrawString(font, new Vector2(side switch { -1 => x + 4 - wide, 1 => x - 4, _ => x - wide / 2 }, Top + Thick + 19), text, fontSize: TextSize, modulate: color);
        }
    }
}
