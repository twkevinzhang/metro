using OpenCity.Sim;

/// <summary>How money sets the pace: whether there is still something to save up for, and whether a grown city goes on earning. It is told, not judged:
/// the player has not said yet what would be right.</summary>
internal static partial class Bots
{
    /// <summary>The days it is looked at, besides the last one.</summary>
    private static readonly int[] PaceDays = [10, 20, 30, 40, 50];
    private const int Week = 7;
    /// <summary>What everybody is measured by, whether he builds it or not: two stations so many cells apart and the trains a line starts with.</summary>
    private const int YardstickCells = 30;
    private const long Yardstick = 2L * MetroNetwork.StationCost + YardstickCells * MetroNetwork.LineCostPerCell + MetroNetwork.DefaultTrains * MetroNetwork.TrainCost;

    /// <summary>The treasury on one day, and what the day before brought in and cost.</summary>
    public readonly record struct Purse(long Money, long Income, long Expense);

    /// <summary>Tenths of days, on each of <see cref="PaceDays"/> and the last day, going by the week up to then; null for a day the city did not live to see.</summary>
    /// <param name="Save">How long it takes to earn the yardstick; <see cref="long.MaxValue"/> when the city earns nothing.</param>
    /// <param name="Cover">How long the money in hand would pay the expenses.</param>
    /// <param name="Fall">By how many percent the last week's earnings are below those of the best week; over a hundred when the city loses money, null when it never earned any.</param>
    public sealed record Pace(long?[] Save, long?[] Cover, long? Fall)
    {
        /// <param name="days">Every day from the first on.</param>
        public static Pace Of(IReadOnlyList<Purse> days)
        {
            IEnumerable<Purse> UpTo(int day) => days.Skip(day + 1 - Week).Take(Week);
            double Net(int day) => UpTo(day).Average(d => d.Income - d.Expense);
            int last = days.Count - 1;
            long?[] At(Func<int, long> of) => [.. PaceDays.Append(last).Select(day => day >= Week - 1 && day <= last ? of(day) : (long?)null)];
            var weeks = Enumerable.Range(Week - 1, Math.Max(0, days.Count - Week + 1)).Select(Net).ToList();
            var best = weeks.DefaultIfEmpty().Max();
            return new(
                At(day => Net(day) is > 0 and var net ? (long)Math.Round(Yardstick * 10 / net) : long.MaxValue),
                At(day => (long)Math.Round(days[day].Money * 10 / Math.Max(1, UpTo(day).Average(d => d.Expense)))),
                best > 0 ? (long)Math.Round((best - weeks[^1]) * 100 / best) : null);
        }
    }

    /// <summary>The day each stage was reached on, over the cities that got there, and how many did.</summary>
    private static void TellStages(Style[] styles, Outcome[] outcomes)
    {
        Console.WriteLine($"milestones: the day a week's earnings and people at work were enough; median, the first and the last, and how many cities; not judged");
        Console.WriteLine($"{"style",-10} {string.Concat(Milestones.Goals.Select(g => $"{$"${g} a day",24}"))}");
        foreach (var s in styles)
        {
            var o = outcomes.Where(x => x.Style == s.Name).ToList();
            Console.WriteLine($"{s.Name,-10} {string.Concat(Enumerable.Range(0, Milestones.Goals.Length).Select(i => $"{Said(o.Select(x => (long)x.Stages[i]).Where(d => d > 0).ToList(), o.Count),24}"))}");
        }
        static string Said(List<long> on, int all) => on.Count == 0 ? $"- 0/{all}" : $"{Median(on)} ({on.Min()}-{on.Max()}) {on.Count}/{all}";
    }

    private static void TellPace(Style[] styles, Outcome[] outcomes)
    {
        Console.WriteLine($"the pace of money, going by the week up to each day; median, and the least and the most of all cities; not judged");
        Table($"days of earnings a first metro line takes (${Yardstick})", p => p.Save);
        Table("days of expenses the money in hand covers", p => p.Cover);
        Console.WriteLine("last week's earnings below the best week's, %");
        foreach (var s in styles) Console.WriteLine($"{s.Name,-10} {Range(Of(s).Select(p => p.Fall).OfType<long>(), x => $"{x}")}");

        IEnumerable<Pace> Of(Style s) => outcomes.Where(o => o.Style == s.Name).Select(o => o.Pace);
        void Table(string what, Func<Pace, long?[]> of)
        {
            Console.WriteLine(what);
            Console.WriteLine($"{"style",-10} {string.Concat(PaceDays.Select(d => $"day {d}").Append("last day").Select(d => $"{d,22}"))}");
            foreach (var s in styles)
                Console.WriteLine($"{s.Name,-10} {string.Concat(Enumerable.Range(0, PaceDays.Length + 1).Select(i => $"{Range(Of(s).Select(p => of(p)[i]).OfType<long>(), Tenths),22}"))}");
        }
        static string Tenths(long x) => x == long.MaxValue ? "never" : (x / 10.0).ToString("F1", Inv);
        static string Range(IEnumerable<long> of, Func<long, string> say) => of.ToList() is { Count: > 0 } any ? $"{say(Median(any))} ({say(any.Min())}-{say(any.Max())})" : "-";
    }
}
