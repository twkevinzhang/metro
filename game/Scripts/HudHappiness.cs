using System;
using System.Linq;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>How happy the residents are: a face beside the population, and the charts of what makes them so, each the switch for its map.</summary>
public partial class Hud
{
    private TextureRect _moodFace = null!, _moodArrow = null!, _moodHead = null!;
    private Label _moodNow = null!, _moodNote = null!;
    private MoodScale _moodScale = null!;
    /// <summary>What happiness is made of; each has a colour of its own for what it takes away.</summary>
    internal static readonly (string Icon, string Key, float Weight, Color Tint)[] MoodRows =
    [
        ("clock", "mood.commute", Happiness.CommuteWeight, new(0.45f, 0.66f, 1f)), ("clinic", "mood.health", Happiness.HealthWeight, new(0.4f, 0.85f, 0.75f)),
        ("parkL", "mood.leisure", Happiness.LeisureWeight, new(0.5f, 0.85f, 0.45f)), ("job", "mood.work", Happiness.WorkWeight, new(1f, 0.72f, 0.35f)),
    ];
    private readonly Label[] _moodLost = new Label[MoodRows.Length], _moodTodo = new Label[MoodRows.Length];
    private readonly SliceBar[] _moodStand = new SliceBar[MoodRows.Length];

    /// <summary>The face that goes with a happiness: sour where people take to the streets, glad where they go home again.</summary>
    internal static string Face(float happiness) => happiness < Happiness.StartsBelow ? "frown" : happiness < Happiness.EndsAt ? "meh" : "smile";

    /// <summary>In steps: every shade of an icon is a picture that is kept.</summary>
    internal static Color MoodTone(float happiness) => Domains.Grade(Mathf.Round(happiness * 10) / 10).Lightened(0.15f);

    /// <summary>What a part takes away, and how that is reckoned.</summary>
    internal static string MoodTip(int part, int lost) => $"{L10n.T(MoodRows[part].Key)}  −{lost}%\n{L10n.T(MoodRows[part].Key + ".d")}";

    private void BuildMoodDoor(Control row)
    {
        var door = Door(row, "open.happiness", () => Toggle(Domain.Mood), () => Shows(Domain.Mood));
        _moodFace = NewIcon(door, "smile", TouchMode.On ? 18 : 20);
        _moodNow = NewLabel(door, TouchMode.On ? 16 : 17);
        _moodArrow = NewIcon(door, "arrowUp", 12, Palette.Good);
        foreach (var c in new Control[] { _moodFace, _moodNow, _moodArrow })
        {
            c.MouseFilter = Control.MouseFilterEnum.Pass;
            Tip(c, "happiness");
        }
    }

    private void FillMood(Control head)
    {
        _moodHead = (TextureRect)head.GetChild(0);
        Headline(head, "happiness");
        Label Line(MapChart chart)
        {
            var line = NewLabel(chart.Body, 14);
            (line.AutowrapMode, line.CustomMinimumSize, line.Visible) = (TextServer.AutowrapMode.WordSmart, new Vector2(FiguresWide - 22, 0), false);
            return line;
        }
        var all = NewChart("mood.all");
        all.TooltipText = L10n.Tip("happiness");
        _moodScale = In(all, new MoodScale());
        _moodNote = Line(all);
        for (var i = 0; i < MoodRows.Length; i++)
        {
            var part = NewChart(MoodRows[i].Key);
            part.TooltipText = L10n.Tip(MoodRows[i].Key);
            _moodLost[i] = part.Head(MoodRows[i].Icon, MoodRows[i].Key, MoodRows[i].Tint);
            _moodStand[i] = In(part, new SliceBar(20, shares: true));
            _moodTodo[i] = Line(part);
        }
    }

    private void ShowMood(CityMood mood)
    {
        var known = mood.Now is not null;
        var now = MoodPercent(mood.Now ?? 0);
        int[] lost = known ? MoodLosses(mood.Parts, 100 - now) : [0, 0, 0, 0];
        _moodHead.Texture = Icons.Texture(known ? Face(mood.Now!.Value) : "meh", 48, known ? MoodTone(mood.Now!.Value) : new Color(1, 1, 1, 0.5f));
        _figure.Text = known ? $"{now}%" : "—";
        _figure.AddThemeColorOverride("font_color", known ? MoodTone(mood.Now!.Value) : Colors.White);
        _moodScale.Set(known ? now : -1, lost, mood.Protest, known ? Math.Max(0, now - MoodPercent(WithoutPark(mood.Parts))) : 0);
        _moodNote.Visible = !known || mood.Protest;
        _moodNote.Text = known ? mood.Cut ? L10n.T("mood.crowd.cut") : string.Format(L10n.T("mood.crowd"), $"{Happiness.EndsAt * 100:0}%") : L10n.T(mood.Population > 0 ? "mood.tomorrow" : "mood.nobody");
        _moodNote.AddThemeColorOverride("font_color", known ? Palette.Bad.Lightened(0.25f) : Colors.White);
        var worst = Array.IndexOf(lost, lost.Max());
        for (var i = 0; i < MoodRows.Length; i++)
        {
            _charts[MoodRows[i].Key].Visible = known;
            _moodLost[i].Text = lost[i] > 0 ? $"−{lost[i]}%" : "";
            _moodStand[i].Set(mood.Stand[i], mood.Stand[i].Sum(s => s.Amount));
            // what to do stands with what costs most, unless so little is missing that nothing needs doing
            _moodTodo[i].Visible = i == worst && now < 90;
            _moodTodo[i].Text = L10n.T(MoodRows[i].Key + (mood.Idle && MoodRows[i].Key is ("mood.commute" or "mood.work") ? ".idle" : ".todo"));
        }
    }

    /// <summary>Happiness as it is written: never rounded up, or it would seem to have reached what ends a protest.</summary>
    internal static int MoodPercent(float happiness) => Mathf.FloorToInt(happiness * 100 + 0.001f);

    /// <summary>The face beside the population.</summary>
    private void RefreshMood(HudData d)
    {
        var known = d.Happiness is not null;
        var now = d.Happiness ?? 0;
        _moodFace.Texture = Icons.Texture(known ? Face(now) : "meh", 44, known ? MoodTone(now) : new Color(1, 1, 1, 0.5f));
        _moodNow.Text = known ? $"{MoodPercent(now)}%" : "—";
        var change = known && d.HappinessBefore is { } before ? MoodPercent(now) - MoodPercent(before) : 0;
        _moodArrow.Visible = change != 0;
        if (change != 0) _moodArrow.Texture = Icons.Texture(change > 0 ? "arrowUp" : "arrowDown", 28, change > 0 ? Palette.Good : Palette.Bad);
    }

    /// <summary>The part of happiness that costs the city most; null while nothing is known or missing.</summary>
    private static string? WorstForMood(HudData d)
    {
        if (d.Happiness is not { } now) return null;
        var lost = MoodLosses(d.HappinessParts, 100 - MoodPercent(now));
        return lost.Max() > 0 ? MoodRows[Array.IndexOf(lost, lost.Max())].Key : null;
    }

    /// <summary>What the four parts come to by themselves: the rest is what the central park adds.</summary>
    private static float WithoutPark(float[] parts)
    {
        var sum = 0f;
        for (var i = 0; i < parts.Length; i++) sum += parts[i] * MoodRows[i].Weight;
        return sum;
    }

    /// <summary>How many of the hundred each part takes away, in whole numbers that come to <paramref name="all"/> together.</summary>
    internal static int[] MoodLosses(float[] parts, int all)
    {
        var exact = new float[parts.Length];
        for (var i = 0; i < parts.Length; i++) exact[i] = (1 - Mathf.Clamp(parts[i], 0, 1)) * MoodRows[i].Weight * 100;
        // the central park has made up for a part of it
        if (System.Linq.Enumerable.Sum(exact) is var sum && sum > all + 1) exact = System.Array.ConvertAll(exact, x => x * all / sum);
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
}
