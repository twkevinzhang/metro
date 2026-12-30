namespace OpenCity.Sim;

/// <summary>
/// How a building did over the last 24 hours, brought up to date on the hour. It only reads the counts of the day, so that
/// what is settled at midnight goes by the day alone, as if nobody had looked.
/// </summary>
public sealed class LastDay
{
    private const int Hours = 24;
    private const int Due = 0, Arrived = 1, CommuteSum = 2, Commutes = 3, CameBy = 4, Ways = 4, FreightFree = 8, FreightTook = 9, FreightTrips = 10,
        Idle = 11, IdleSteps = 12, Customers = 13, Empty = 14, ArrivedBy = 15, ShopWays = 4, Outsiders = 19, ParkRode = 20, Figures = 21;
    /// <summary>Figures in the oldest saves: from before staff parked and rode, before that from before shoppers came from outside, and before that from before customers walked. What is missing are the last ones.</summary>
    private const int FormerFigures = 18;

    /// <summary>What each hour of the clock added; an hour is written over a day later.</summary>
    private readonly float[] _hours = new float[Hours * Figures];
    /// <summary>The counts of the day when they were last read.</summary>
    private readonly float[] _read = new float[Figures];
    private readonly float[] _sum = new float[Figures];

    /// <summary>Share of those due who came to work; null when nobody was.</summary>
    public float? Attendance => _sum[Due] >= 0.5f ? Math.Min(1, _sum[Arrived] / _sum[Due]) : null;
    /// <summary>How many were due at work, and how many of them came.</summary>
    public (float Due, float Came) Staff => (_sum[Due], Math.Min(_sum[Due], _sum[Arrived]));
    /// <summary>Average commute of those who work or live here, in game minutes; 0 when there was none.</summary>
    public float Commute => _sum[Commutes] >= 0.5f ? _sum[CommuteSum] / _sum[Commutes] : 0;
    /// <summary>How much longer than on empty streets its lorries took; null when none went out and no goods were stuck.</summary>
    public float? FreightRatio { get; private set; }
    /// <summary>For how much of the time, 0..1, a factory's goods had nowhere to go.</summary>
    public float Stranded => _sum[IdleSteps] > 0 ? Math.Min(1, _sum[Idle] / _sum[IdleSteps]) : 0;
    /// <summary>Whether it was held up more by nobody taking its goods than by the roads its lorries were on.</summary>
    public bool Unshipped => HeldUp is var (roads, yard) && yard > roads;
    /// <summary>What the roads and the goods nobody took each add to <see cref="FreightRatio"/>, which is 1 without either.</summary>
    public (float Roads, float Yard) HeldUp
    {
        get
        {
            var ratio = _sum[FreightFree] > 0 ? _sum[FreightTook] / _sum[FreightFree] : 1f;
            return (Math.Max(0, ratio - 1), FreightRatio is { } all ? all - ratio : 0);
        }
    }
    public int CustomersServed => Round(Customers);
    /// <summary>People from outside the map who bought something; they are not among <see cref="CustomersServed"/>.</summary>
    public int OutsidersServed => Round(Outsiders);
    public int LeftEmpty => Round(Empty);
    /// <summary>Staff, by the way they came; see <see cref="ShopMode"/>.</summary>
    public int[] StaffBy() => [.. Enumerable.Range(CameBy, Ways).Select(Round), Round(ParkRode)];
    /// <summary>Customers, those from outside included, by the way they came.</summary>
    public int[] CustomersBy() => [.. Enumerable.Range(ArrivedBy, ShopWays).Select(Round)];

    /// <summary>Staff and customers together, however they came, those from outside the map included.</summary>
    public int Came => StaffBy().Sum() + CustomersBy().Sum();

    private int Round(int figure) => (int)MathF.Round(_sum[figure]);

    /// <summary>Books what the day has added since the last time under the hour that ends now.</summary>
    /// <param name="hour">0 to 23.</param>
    /// <param name="dayEnds">Whoever was due and has not been heard of by now did not come.</param>
    public void Read(Building b, int hour, bool dayEnds = false)
    {
        var into = _hours.AsSpan(hour * Figures, Figures);
        into.Clear();
        Span<float> now = stackalloc float[Figures];
        Count(b, now);
        // until then, only those count as due of whom it is known whether they came
        now[Due] = dayEnds ? Math.Max(b.DueToday, _read[Due]) : Math.Min(b.DueToday, b.CommuteCountToday);
        var trips = Math.Max(0, now[FreightTrips] - _read[FreightTrips]);
        for (var i = 0; i < Figures; i++) into[i] = Math.Max(0, now[i] - _read[i]);
        into[FreightFree] = trips * b.FreightMean;
        now.CopyTo(_read);
        Add();
    }

    /// <summary>The counts have started afresh at midnight.</summary>
    public void DayBegins(Building b) => Count(b, _read);

    /// <summary>Forgets everything: whoever was here is gone.</summary>
    public void Clear()
    {
        Array.Clear(_hours);
        Add();
    }

    private static void Count(Building b, Span<float> into)
    {
        into.Clear();
        (into[Arrived], into[CommuteSum], into[Commutes]) = (b.ArrivalsToday, b.CommuteSumToday, b.CommuteCountToday);
        for (var i = 0; i < Ways; i++) into[CameBy + i] = b.CameBy[i];
        into[ParkRode] = b.CameBy[(int)ShopMode.ParkRide];
        (into[FreightTook], into[FreightTrips]) = (b.FreightActualToday, b.FreightTripsToday);
        (into[Idle], into[IdleSteps]) = (b.FirmState.StrandedSteps, b.FirmState.FreightSteps);
        (into[Customers], into[Empty]) = (b.CustomersToday, b.EmptyToday);
        for (var i = 0; i < ShopWays; i++) into[ArrivedBy + i] = b.ArrivedBy[i] + b.MallState.OutsideBy[i];
        into[Outsiders] = b.MallState.OutsideBy.Sum();
    }

    private void Add()
    {
        Array.Clear(_sum);
        for (var i = 0; i < _hours.Length; i++) _sum[i % Figures] += _hours[i];
        FreightRatio = _sum[FreightFree] <= 0 && _sum[Idle] <= 0 ? null
            : FirmTraffic.RatioOf(_sum[FreightTook], _sum[FreightFree], _sum[Idle], _sum[IdleSteps]);
    }

    // ---- saves ----

    /// <summary>The counts last read, then every figure that is not zero, each after its place.</summary>
    public (float[] Read, float[] Hours) Capture()
    {
        var kept = new List<float>();
        for (var i = 0; i < _hours.Length; i++)
            if (_hours[i] != 0) kept.AddRange([i, _hours[i]]);
        return ([.. _read], [.. kept]);
    }

    public void Restore(float[] read, float[] hours)
    {
        var width = read.Length;
        if (width is < FormerFigures or > Figures) return;
        read.CopyTo(_read, 0);
        for (var i = 0; i + 1 < hours.Length; i += 2)
            if (hours[i] >= 0 && (int)hours[i] is var at && at < Hours * width) _hours[at / width * Figures + at % width] = hours[i + 1];
        Add();
    }

    /// <summary>For a save from before the hours were kept: yesterday's figures, as if people had come at eight and lorries and customers through the day.</summary>
    /// <param name="hour">The hour it is; what yesterday had before that is more than a day ago.</param>
    public void Reckon(Building b, int hour)
    {
        const int morning = 8, opens = 10, closes = 22;
        if (b is { Kind: BuildingKind.Zoned, Abandoned: false })
        {
            var came = b.CameByYesterday.Sum();
            if (morning >= hour && (b.CommuteYesterday > 0 || came > 0 || b.Attendance < 1))
            {
                var staff = b.Zone != ZoneType.Residential;
                var people = Math.Max(1, Math.Max(came, b.Occupants));
                Put(morning, Commutes, people);
                Put(morning, CommuteSum, people * b.CommuteYesterday);
                if (staff) Put(morning, Due, people);
                if (staff) Put(morning, Arrived, people * b.Attendance);
                for (var i = 0; i < Ways; i++) Put(morning, CameBy + i, b.CameByYesterday[i]);
                Put(morning, ParkRode, b.CameByYesterday[(int)ShopMode.ParkRide]);
            }
            for (var h = hour; h < Hours; h++)
            {
                if (IndustrySpecs.RunsLorries(b.Industry) && b.FreightMean > 0)
                {
                    Put(h, FreightFree, b.FreightMean / Hours);
                    Put(h, FreightTook, b.FreightMean / Hours * b.FreightRatio);
                }
                if (h is < opens or >= closes) continue;
                const float share = 1f / (closes - opens);
                var outside = b.MallState.OutsideByYesterday;
                if (b.RecentCustomers.Length > 0) Put(h, Customers, Math.Max(0, b.RecentCustomers[0] - outside.Sum()) * share);
                Put(h, Outsiders, outside.Sum() * share);
                Put(h, Empty, b.EmptyYesterday * share);
                for (var i = 0; i < ShopWays; i++) Put(h, ArrivedBy + i, (b.ArrivedByYesterday[i] + outside[i]) * share);
            }
        }
        // the day so far is put down to the hour before
        if (hour > 0) Read(b, hour - 1);
        else Add();

        void Put(int h, int figure, float value) => _hours[h * Figures + figure] = value;
    }
}
