namespace OpenCity.Sim;

/// <summary>What one whole day counts for: what it left over, and how many were due at work and got there.</summary>
public readonly record struct MilestoneDay(long Net, int Due, int Came);

/// <summary>
/// The goals a city grows towards: what it earns a day, going by a week, while its people get to work. They earn nothing and hold nothing
/// back but the landmark; and each begins a new age of buildings, which is only for the eye (see <c>Looks</c>).
/// </summary>
public sealed class Milestones
{
    /// <summary>What a city earns a day at each stage, from the first to the last.</summary>
    public static readonly long[] Goals = [30_000, 50_000, 75_000, 100_000];
    /// <summary>The share of those due that has to get to work, so that nobody gets there with a city that stands still.</summary>
    public const double Attendance = 0.8;
    public const int Days = 7;

    private readonly List<MilestoneDay> _week = [];
    /// <summary>The last whole days, at most <see cref="Days"/> of them.</summary>
    public IReadOnlyList<MilestoneDay> Week => _week;
    /// <summary>By stage, the day of the calendar it was reached on, the first being 1; 0 for one still ahead. What is reached stays reached.</summary>
    public readonly int[] Reached = new int[Goals.Length];

    /// <summary>Whether there are days enough to go by.</summary>
    public bool Counts => _week.Count == Days;
    /// <summary>What a day has left over, on average.</summary>
    public long Net => _week.Count == 0 ? 0 : (long)Math.Round(_week.Average(d => d.Net));
    /// <summary>The share of all who were due that came; null when nobody was.</summary>
    public double? AtWork => _week.Sum(d => (long)d.Due) is > 0 and var due ? _week.Sum(d => (long)d.Came) / (double)due : null;

    /// <summary>Adds the day that has just ended.</summary>
    /// <param name="today">The day that begins.</param>
    /// <returns>Whether the city has got to a stage it had not reached.</returns>
    public bool Close(MilestoneDay day, int today)
    {
        _week.Add(day);
        if (_week.Count > Days) _week.RemoveAt(0);
        if (!Counts || AtWork is not >= Attendance) return false;
        var further = false;
        for (var i = 0; i < Goals.Length; i++)
        {
            if (Reached[i] > 0 || Net < Goals[i]) continue;
            Reached[i] = today;
            further = true;
        }
        return further;
    }

    public void Restore(IEnumerable<MilestoneDay> week, IReadOnlyList<int> reached)
    {
        _week.Clear();
        _week.AddRange(week.TakeLast(Days));
        for (var i = 0; i < Reached.Length; i++) Reached[i] = i < reached.Count ? reached[i] : 0;
    }
}
