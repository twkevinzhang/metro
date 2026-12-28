namespace OpenCity.Sim;

/// <summary>The figures of <see cref="FirmTraffic"/> as a save keeps them, each by <see cref="IndustryKind"/>.</summary>
public sealed record SavedFirmTraffic(float[] CommuteYesterday, float[] FreightYesterday, float[] CommuteSum, int[] CommuteCount);

/// <summary>How staff and lorries of each kind of industry got through, day by day.</summary>
public sealed class FirmTraffic
{
    private readonly float[] _commuteSum = new float[FirmSpecs.Kinds], _commuteYesterday = new float[FirmSpecs.Kinds], _freightYesterday = [1, 1, 1, 1, 1];
    private readonly int[] _commuteCount = new int[FirmSpecs.Kinds];

    /// <summary>Average commute to this kind's workplaces over the last full day, in game minutes (0 = nobody commuted).</summary>
    public float CommuteMinutes(IndustryKind k) => _commuteYesterday[(int)k];
    /// <summary>How much longer than on empty streets this kind's lorries took over the last full day (1 = none went out).</summary>
    public float FreightRatio(IndustryKind k) => _freightYesterday[(int)k];

    /// <summary>A worker's trip in. Workplaces other than industry are not counted.</summary>
    public void CountCommute(IndustryKind kind, float minutes)
    {
        if (kind == IndustryKind.None) return;
        _commuteSum[(int)kind] += minutes;
        _commuteCount[(int)kind]++;
    }

    /// <summary>Turns the day's lorry trips and commutes into yesterday's figures, for every firm and for every kind.</summary>
    /// <param name="firms">By building number.</param>
    public void CloseDay(IBuildings buildings, IReadOnlyList<FirmState?> firms)
    {
        Span<float> actual = stackalloc float[FirmSpecs.Kinds], free = stackalloc float[FirmSpecs.Kinds];
        for (var id = 0; id < buildings.Count; id++)
        {
            if (!buildings.Exists(id) || buildings.Lot(id).Industry is var kind && kind == IndustryKind.None) continue;
            var firm = firms[id]!;
            var expected = firm.FreightTripsToday * firm.FreightMean;
            firm.FreightRatio = RatioOf(firm.FreightActualToday, expected, firm.StrandedSteps, firm.FreightSteps);
            if (firm.StrandedSteps > 0)
            {
                if (expected <= 0) expected = Math.Max(firm.FreightMean, 1f);
                firm.FreightActualToday = expected * firm.FreightRatio;
            }
            actual[(int)kind] += firm.FreightActualToday;
            free[(int)kind] += expected;
            firm.FreightActualToday = 0;
            firm.FreightTripsToday = 0;
            firm.FreightSteps = firm.StrandedSteps = 0;
        }
        for (var k = 0; k < FirmSpecs.Kinds; k++)
        {
            _freightYesterday[k] = free[k] > 0 ? actual[k] / free[k] : 1f;
            _commuteYesterday[k] = _commuteCount[k] > 0 ? _commuteSum[k] / _commuteCount[k] : 0;
            _commuteSum[k] = 0;
            _commuteCount[k] = 0;
        }
    }

    /// <summary>How much longer than on empty streets lorries took, 1 when none went out. Goods nobody takes are as bad as lorries that never get there, for as much of the time as that went on.</summary>
    /// <param name="stranded">Of <paramref name="steps"/> at work, those on which the goods had nowhere to go.</param>
    public static float RatioOf(float took, float free, float stranded, float steps)
    {
        var ratio = free > 0 ? took / free : 1f;
        return stranded > 0 ? ratio + Math.Max(0, Shared.FreightAwful - ratio) * Math.Min(1f, stranded / Math.Max(1, steps)) : ratio;
    }

    public SavedFirmTraffic Capture() => new([.. _commuteYesterday], [.. _freightYesterday], [.. _commuteSum], [.. _commuteCount]);

    /// <summary>Takes up where a save left off; one made for other kinds of industry changes nothing.</summary>
    public void Restore(SavedFirmTraffic d)
    {
        if (d is not { CommuteYesterday.Length: FirmSpecs.Kinds, FreightYesterday.Length: FirmSpecs.Kinds, CommuteSum.Length: FirmSpecs.Kinds, CommuteCount.Length: FirmSpecs.Kinds }) return;
        d.CommuteYesterday.CopyTo(_commuteYesterday, 0);
        d.FreightYesterday.CopyTo(_freightYesterday, 0);
        d.CommuteSum.CopyTo(_commuteSum, 0);
        d.CommuteCount.CopyTo(_commuteCount, 0);
    }
}
