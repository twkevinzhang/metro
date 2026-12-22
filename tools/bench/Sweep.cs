using System.Diagnostics;
using System.Globalization;
using System.Text;
using OpenCity.Sim;

/// <summary>
/// Runs one city under every combination of the given figures, several at a time, and prints a table of how its traffic fares.
/// usage: sweep [--load=latest|FILE | --scenario=NAME] [--days=2] [--seats=3,6] [--lorries=1/1/2,1/3/8] [--pace=1,3] [--signal=auto,40] [--jobs=N] [--csv=FILE]
/// --pace is how many times as often as usual logistics parks send out their own lorries.
/// Days are whole ones: the rest of the day the city starts in only lets the new figures settle. A city that locks up is not driven any further.
/// </summary>
internal static class Sweep
{
    private const int LeftOverHour = 3;
    /// <summary>Share of the day's peak still on the road at three in the morning from which a jam counts as one that does not clear.</summary>
    private const double LockedShare = 0.25;

    /// <param name="Signal">Seconds of a fixed light's round; 0 for lights that answer to whoever waits.</param>
    private sealed record Setting(int Seats, int[] Lorries, double Pace, double Signal)
    {
        public override string ToString() => $"{Seats} 人、{LorriesText} 台、{PaceText} 倍、{SignalText}";
        public string LorriesText => string.Join('/', Lorries);
        public string PaceText => Pace.ToString(CultureInfo.InvariantCulture);
        public string SignalText => Signal > 0 ? $"{Signal:0}秒" : "感應";
    }

    private sealed record DayResult(double Commute, int Peak, int LeftOver, int Population)
    {
        public bool Locked => LeftOver >= Peak * LockedShare;
    }

    public static int Run(string[] args)
    {
        try
        {
            var known = new[] { "load", "scenario", "days", "seats", "lorries", "pace", "signal", "jobs", "csv" };
            if (args.FirstOrDefault(a => !known.Any(k => a.StartsWith($"--{k}=") && a.Length > k.Length + 3)) is { } odd) throw new ArgumentException($"unknown or empty option {odd}");
            string? Option(string name) => args.FirstOrDefault(a => a.StartsWith($"--{name}="))?[(name.Length + 3)..];
            if (Option("load") is not null && Option("scenario") is not null) throw new ArgumentException("give either --load or --scenario");
            var days = Whole(Option("days") ?? "2", 1);
            var now = new Tuning();
            var seats = List(Option("seats") ?? now.CarSeats.ToString(), t => Whole(t, 1));
            var lorries = List(Option("lorries") ?? string.Join('/', now.LogisticsLorries), Fleet);
            var paces = List(Option("pace") ?? now.LogisticsPace.ToString(CultureInfo.InvariantCulture), Times);
            var signals = List(Option("signal") ?? "40", t => t == "auto" ? 0 : Whole(t, 10));
            var settings = (from s in seats from l in lorries from p in paces from g in signals select new Setting(s, l, p, g)).ToList();
            // each run also spreads its own driving over the cores
            var jobs = Math.Min(settings.Count, Whole(Option("jobs") ?? Math.Max(1, Environment.ProcessorCount / 2).ToString(), 1));
            var create = City(Option("load"), Option("scenario"));

            Console.Error.WriteLine($"{settings.Count} 組 × {days} 天，同時跑 {jobs} 組");
            var clock = Stopwatch.StartNew();
            var results = new DayResult[settings.Count][];
            var done = 0;
            Parallel.For(0, settings.Count, new ParallelOptions { MaxDegreeOfParallelism = jobs }, i =>
            {
                results[i] = Drive(create(), settings[i], days);
                Console.Error.WriteLine($"  {Interlocked.Increment(ref done)}/{settings.Count}（{clock.Elapsed.TotalSeconds:F0} 秒）{settings[i]}：{Verdict(results[i][^1])}");
            });

            Console.WriteLine();
            foreach (var line in Table(settings, results)) Console.WriteLine(line);
            if (Option("csv") is { } csv) File.WriteAllText(csv, Csv(settings, results), new UTF8Encoding(true));
            return 0;
        }
        catch (Exception e) when (e is ArgumentException or IOException or InvalidDataException or System.Text.Json.JsonException)
        {
            Console.Error.WriteLine(e.Message);
            return 1;
        }
    }

    private static DayResult[] Drive(SimWorld w, Setting s, int days)
    {
        w.Tuning.CarSeats = s.Seats;
        w.Tuning.LogisticsLorries = s.Lorries;
        w.Tuning.LogisticsPace = s.Pace;
        w.Traffic.FixedSignals = s.Signal > 0;
        if (s.Signal > 0) w.Traffic.SignalCycle = s.Signal;
        var first = w.Clock.Day + 1;
        var peaks = new int[days];
        var results = new List<DayResult>();
        var commute = 0.0;
        var population = 0;
        // a day's commute is booked at its midnight, and what is left of its traffic is counted a few hours later
        while (true)
        {
            var before = w.Clock.Day;
            w.Step();
            var day = w.Clock.Day - first;
            if (day >= 0 && day < days) peaks[day] = Math.Max(peaks[day], w.Traffic.Count);
            if (w.Clock.Day != before) (commute, population) = (Commute(w), w.Population);
            if (day < 1 || w.Clock.MinuteOfDay != LeftOverHour * 60 || results.Count == day) continue;
            results.Add(new(commute, peaks[day - 1], w.Traffic.Count, population));
            if (day == days || results[^1].Locked) return [.. results];
        }
    }

    /// <summary>Mean minutes to work yesterday over all workplaces, by the people in them.</summary>
    private static double Commute(SimWorld w)
    {
        double sum = 0;
        var people = 0;
        foreach (var b in w.Buildings)
        {
            if (b is not { Abandoned: false, CommuteYesterday: > 0 } || b.Zone == ZoneType.Residential) continue;
            sum += b.CommuteYesterday * b.Occupants;
            people += b.Occupants;
        }
        return people > 0 ? sum / people : 0;
    }

    private static string Verdict(DayResult last) =>
        last.Locked ? "死結，半夜不散"
        : last.Commute > IndustrySpecs.CommuteGood ? "塞，半夜會散"
        : "順";

    private static IEnumerable<string> Table(List<Setting> settings, DayResult[][] results)
    {
        var rows = new List<string[]> { new[] { "每車人數", "物流台數", "出車頻率", "紅綠燈", "通勤(分)", "尖峰車數", "凌晨3點車數", "人口", "最後一天" } };
        for (var i = 0; i < settings.Count; i++)
        {
            var (s, r) = (settings[i], results[i]);
            string Days(Func<DayResult, string> of) => string.Join(" → ", r.Select(of));
            rows.Add([s.Seats.ToString(), s.LorriesText, s.PaceText + "倍", s.SignalText, Days(d => $"{d.Commute:F0}"), Days(d => $"{d.Peak}"), Days(d => $"{d.LeftOver}"), $"{r[^1].Population}", Verdict(r[^1])]);
        }
        var widths = Enumerable.Range(0, rows[0].Length).Select(c => rows.Max(r => Width(r[c]))).ToArray();
        foreach (var r in rows) yield return string.Join("  ", r.Select((t, c) => t + new string(' ', widths[c] - Width(t)))).TrimEnd();
    }

    /// <summary>Columns a text takes in a terminal, where Chinese characters are two wide.</summary>
    private static int Width(string s) => s.Sum(c => c is >= '\u2e80' and <= '\uffef' ? 2 : 1);

    private static string Csv(List<Setting> settings, DayResult[][] results)
    {
        var text = new StringBuilder("每車人數,物流1級台數,物流2級台數,物流3級台數,出車頻率倍數,紅綠燈,第幾天,通勤分鐘,尖峰車數,凌晨3點車數,人口\n");
        for (var i = 0; i < settings.Count; i++)
        for (var d = 0; d < results[i].Length; d++)
        {
            var (s, r) = (settings[i], results[i][d]);
            // a column each: a spreadsheet would read 1/1/2 as a date
            text.Append(CultureInfo.InvariantCulture, $"{s.Seats},{string.Join(',', s.Lorries)},{s.PaceText},{s.SignalText},{d + 1},{r.Commute:F1},{r.Peak},{r.LeftOver},{r.Population}\n");
        }
        return text.ToString();
    }

    /// <summary>Makes the city afresh for every run: from a save, or from one of the bench's scenarios.</summary>
    private static Func<SimWorld> City(string? load, string? scenario)
    {
        if (load is null) return () => Scenarios.Create(scenario ?? "boom-half", 40);
        if (load == "latest")
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Godot", "app_userdata", "opencity", "saves");
            var newest = new SaveSlots(dir).List().FirstOrDefault() ?? throw new ArgumentException($"no saves in {dir}");
            Console.Error.WriteLine($"存檔 {newest.Id}：第 {newest.Day} 天，{newest.Population} 人");
            load = Path.Combine(dir, newest.Id + ".json");
        }
        var bytes = File.ReadAllBytes(load);
        return () => SaveGame.Load(new MemoryStream(bytes));
    }

    private static List<T> List<T>(string text, Func<string, T> read) => text.Split(',').Select(read).ToList();

    private static int Whole(string text, int least) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n >= least ? n : throw new ArgumentException($"'{text}' is not a whole number from {least} up");

    private static double Times(string text) =>
        double.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var n) ? n : throw new ArgumentException($"'{text}' is not a number of times, like 0.5 or 3");

    private static int[] Fleet(string text) =>
        text.Split('/').Select(t => Whole(t, 0)).ToArray() is { Length: 3 } fleet ? fleet : throw new ArgumentException($"'{text}': give lorries for levels 1, 2 and 3, like 1/3/8");
}
