using System;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>How far the city is on its way to the next milestone, in the panel of money, and the banner when it gets there.</summary>
public partial class Hud
{
    private const double BannerTime = 5;
    private GoalBar _goals = null!;
    private Label _goalNet = null!;
    private PanelContainer _banner = null!;
    private Label _bannerText = null!, _bannerDay = null!;
    /// <summary>The stage to be told of, -1 for none, and how long it is still up.</summary>
    private int _goalTold = -1;
    private double _bannerLeft;

    private void BuildGoals(Control col)
    {
        var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Stop, TooltipText = L10n.Tip("goal") };
        row.AddThemeConstantOverride("separation", 7);
        col.AddChild(row);
        var pale = new Color(0.78f, 0.83f, 0.9f);
        NewIcon(row, "flag", 17, pale);
        var name = NewLabel(row, 14, pale);
        name.Text = L10n.T("goal");
        name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _goalNet = NewLabel(row, 16);
        col.AddChild(_goals = new GoalBar());
    }

    private void ShowGoals(HudData d)
    {
        _goalNet.Text = $"{(d.WeekNet < 0 ? "−" : "")}{Fmt(Math.Abs(d.WeekNet))}";
        _goalNet.AddThemeColorOverride("font_color", d.WeekNet < 0 ? Palette.Bad : d.WeekWhole ? Colors.White : new Color(1, 1, 1, 0.5f));
        _goals.Set(d.WeekNet, d.WeekAtWork, d.WeekWhole, d.Reached);
    }

    private void BuildMilestone(Control root)
    {
        _banner = NewPanel(root, 0.95f);
        _banner.Visible = false;
        var line = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        line.AddThemeConstantOverride("separation", 14);
        _banner.AddChild(line);
        NewIcon(line, "flag", 30, Palette.Good);
        _bannerText = NewLabel(line, 22);
        _bannerDay = NewLabel(line, 16, new Color(0.78f, 0.83f, 0.9f));
        OnTap(_banner, () => _bannerLeft = 0);
    }

    private void RefreshMilestone(HudData d, double delta)
    {
        if (d.Events.Contains(SimEvent.Milestone))
        {
            // several in one night: only the highest is told of
            _goalTold = Array.FindLastIndex(d.Reached, day => day > 0);
            _bannerLeft = 0;
            _banner.Visible = false;
        }
        // another city has been loaded since
        if (_goalTold >= 0 && d.Reached[_goalTold] == 0) (_goalTold, _banner.Visible) = (-1, false);
        if (_goalTold < 0 || Jumping || Covered) return;
        if (!_banner.Visible)
        {
            _bannerText.Text = $"{L10n.T("goal")} ${Fmt(Milestones.Goals[_goalTold])}";
            _bannerDay.Text = L10n.Date(d.Reached[_goalTold]);
            _banner.Visible = true;
            _bannerLeft = BannerTime;
            _main.Cheer();
            return;
        }
        _bannerLeft -= delta;
        if (_bannerLeft <= 0) (_goalTold, _banner.Visible) = (-1, false);
    }

    /// <summary>In the middle below what is always at the top, and below the warning when that is up too.</summary>
    /// <param name="right">How far to the right it may go to leave the panels at the left alone.</param>
    private void PlaceMilestone(float middle, float top, float right)
    {
        _banner.Size = Vector2.Zero;
        if (_warn.Visible) top = Mathf.Max(top, _warn.Position.Y + _warn.Size.Y + 8);
        var left = middle - _banner.Size.X / 2;
        foreach (var p in new[] { _domain, _line, _wants, _jump, _card })
        {
            // on a computer a building's card is wherever the building is
            if (!p.Visible || p == _card && !TouchMode.On || p.Position.Y > top + _banner.Size.Y) continue;
            left = Mathf.Max(left, p.Position.X + p.Size.X + 8);
        }
        _banner.Position = new Vector2(Mathf.Min(left, right - _banner.Size.X), top);
    }

    /// <summary>For the automated tour.</summary>
    internal bool BannerShown => _banner.Visible;
    internal Vector2 BannerPoint => _banner.GetGlobalRect().GetCenter();
}

/// <summary>What a day leaves over against the marks of the milestones, and below it the share of people who get to work against what it takes.</summary>
public sealed partial class GoalBar() : Chart(High)
{
    private const float Thick = 14, Marks = 18, Thin = 6, Gap = 10, High = Thick + Marks + Gap + 10;
    private static readonly Color Way = new(0.35f, 0.65f, 1f), Short = new(0.98f, 0.62f, 0.2f);
    private long _net;
    private float _atWork = -1;
    private bool _whole;
    private int[] _reached = new int[Milestones.Goals.Length];

    public void Set(long net, float atWork, bool whole, int[] reached)
    {
        if (net == _net && atWork == _atWork && whole == _whole && reached.AsSpan().SequenceEqual(_reached)) return;
        (_net, _atWork, _whole, _reached) = (net, atWork, whole, [.. reached]);
        QueueRedraw();
    }

    private float At(long goal) => goal / (float)Milestones.Goals[^1] * Size.X;

    /// <summary>In thousands, or as they are counted here in tens of thousands.</summary>
    internal static string Said(long goal) => Settings.Language == 0 ? $"{goal / 10_000.0:0.#} 萬" : $"{goal / 1000}k";

    private static string Percent(float share) => share < 0 ? "–" : $"{Mathf.Floor(share * 100):0}%";

    protected override string? At(Vector2 at)
    {
        if (at.Y > Thick + Marks) return $"{L10n.T("goal.work")}  {Percent(_atWork)}\n{string.Format(L10n.T("goal.work.d"), Milestones.Attendance * 100)}";
        for (var i = 0; i < _reached.Length; i++)
            if (_reached[i] > 0 && Mathf.Abs(at.X - At(Milestones.Goals[i])) < 22) return $"${Milestones.Goals[i]:#,0}\n{string.Format(L10n.T("goal.reached"), _reached[i])}";
        return L10n.Tip("goal");
    }

    public override void _Draw()
    {
        var faint = _whole ? 1f : 0.4f;
        DrawRect(new Rect2(0, 0, Size.X, Thick), new Color(1, 1, 1, 0.07f));
        var all = Array.TrueForAll(_reached, day => day > 0);
        var wide = Mathf.Clamp(_net / (float)Milestones.Goals[^1], 0, 1) * Size.X;
        if (wide > 0) DrawRect(new Rect2(0, 0, wide, Thick), (all ? Palette.Good : Way) with { A = faint });
        for (var i = 0; i < Milestones.Goals.Length; i++)
        {
            var got = _reached[i] > 0;
            var tone = got ? Palette.Good : Pale with { A = 0.8f };
            var x = Mathf.Min(At(Milestones.Goals[i]), Size.X - 1);
            DrawLine(new Vector2(x, 0), new Vector2(x, Thick + 3), got ? tone : new Color(1, 1, 1, 0.75f), 2);
            var text = Said(Milestones.Goals[i]);
            var w = WidthOf(text) + (got ? 14 : 0);
            var left = Mathf.Clamp(x - w / 2, 0, Size.X - w);
            if (got) DrawTextureRect(Icons.Texture("check", 24, tone), new Rect2(left, Thick + 5, 12, 12), false);
            Write(text, left + (got ? 14 : 0), Thick + 16, tone);
        }
        var top = Thick + Marks + Gap;
        var enough = _atWork >= Milestones.Attendance;
        DrawTextureRect(Icons.Texture("job", 28, Pale), new Rect2(0, top - 4, 14, 14), false);
        float from = 20, span = Size.X - from - 42;
        DrawRect(new Rect2(from, top, span, Thin), new Color(1, 1, 1, 0.07f));
        if (_atWork > 0) DrawRect(new Rect2(from, top, span * _atWork, Thin), (enough ? Palette.Good : Short) with { A = faint });
        var line = from + span * (float)Milestones.Attendance;
        DrawLine(new Vector2(line, top - 3), new Vector2(line, top + Thin + 3), Colors.White, 2);
        var share = Percent(_atWork);
        Write(share, Size.X - WidthOf(share), top + 8, _atWork < 0 || enough ? Pale : Short);
    }
}
