namespace OpenCity.Sim;

/// <summary>What came of a day at the fair.</summary>
public readonly record struct FairDay(int Day, int Planned, int Admitted, long Income)
{
    public int Missed => Planned - Admitted;
}

/// <summary>What a save keeps of the convention center: how long the way there takes, the fair under way and the last one that is over.</summary>
public sealed record SavedFair(float? Minutes, int Planned, SavedCrowd? Crowd, int[]? Last, long LastIncome, long LastFairs);

/// <summary>
/// The fairs of the convention center, on the same days of every week. All visitors come from outside, make real trips like the guests
/// of an event, and pay when they get in on time. The longer the way there took the day before, the fewer come.
/// </summary>
public sealed partial class SimWorld
{
    /// <summary>Trips to and from a fair have numbers of their own beside those of the guests of an event, see <see cref="GuestBits"/>.</summary>
    private const int FairBit = 1 << 27;
    private const int FairLooksAt = 12 * 60;

    /// <summary>The visitors of the fair under way.</summary>
    public Crowd Fair { get; }
    /// <summary>The last fair that is over, or null.</summary>
    public FairDay? LastFair { get; private set; }
    /// <summary>Game minutes it takes from outside to the convention center, as of last noon; endless when nobody gets there.</summary>
    public float FairMinutes { get; private set; } = float.PositiveInfinity;
    private int _fairPlanned;

    private static bool IsFairGuest(int token) => token < 0 && !IsOutsider(token) && (~token & FairBit) != 0;
    private int FairToken(int guest, bool home) => ~(guest | FairBit | Clock.Day % GuestDays << GuestBits | (home ? GuestGoingHome : 0));

    /// <summary>People who come to a day of the fair when the way there takes so long.</summary>
    public static int FairVisitors(float minutes) => (int)MathF.Round(EventSpecs.FairAudience * ShopSpecs.Nearness(minutes));

    /// <summary>The day the next fair is held, today's included until its doors open.</summary>
    public int NextFairDay()
    {
        var day = Clock.Day;
        if (Fair.Running is null || Clock.MinuteOfDay >= EventSpecs.Doors(EventKind.Fair).From) day++;
        while (!EventSpecs.IsFairDay(day)) day++;
        return day;
    }

    /// <summary>Game minutes from outside to a building with these doors, the way somebody would choose who sets out now; endless when nobody gets there.</summary>
    internal float MinutesFromOutside(Doorway[] doors) => Doors.ForCars(doors) is { Length: > 0 } to ? MinutesBetween(Doors.Street(GateFor(to, 0, inbound: true)), doors, OffMap) : float.PositiveInfinity;

    /// <summary>The same from other doors.</summary>
    /// <param name="start">Where a ride would start, if not at those doors.</param>
    private float MinutesBetween(Doorway[] from, Doorway[] doors, Doorsteps? start = null)
    {
        var to = Doors.ForCars(doors);
        if (to.Length == 0) return float.PositiveInfinity;
        var way = Traffic.Paths.Quickest(from, to);
        var road = from.Length > 0 && way.From.Cell >= 0;
        var trip = ChooseTrip(start ?? from, doors, way.From.Cell, way.To.Cell, carFree: false, road ? way.Seconds : float.PositiveInfinity, TripChooser.ShopParkingSeconds);
        return trip.Mode == ShopMode.Car && !road ? float.PositiveInfinity : (float)(trip.Seconds * SimClock.CalendarPerPhysics / 60);
    }

    /// <summary>The same for a convention center that would stand here.</summary>
    public float FairMinutesAt(Int2 lot) => MinutesFromOutside(DoorsAt(lot, BuildingKind.ConventionCenter));

    /// <summary>Takes the time from outside at a convention center: every noon, and when it has just been put where it stands.</summary>
    private void LookAtTheWayToTheFair(Building b)
    {
        if (b.Kind == BuildingKind.ConventionCenter) FairMinutes = MinutesFromOutside(b.Doors);
    }

    private void FairMinute(int minute)
    {
        if (Signature is not { Kind: BuildingKind.ConventionCenter } hall) return;
        if (minute == FairLooksAt) LookAtTheWayToTheFair(hall);
        // the lights are out: whoever is inside goes home, and nobody else gets in today
        if (Fair.Running is not null && !hall.HasUtilities) Fair.VenueGone(hall.Id);
        Fair.Minute(minute);
    }

    private void OnFair(EventEvent e)
    {
        switch (e)
        {
            case LatecomersTurnBack:
                if (Fair.Running is { } on) TurnBack(Fair, token => IsFairGuest(token) && (~token & GuestGoingHome) == 0 && (~token & ~FairBit) >> GuestBits == on.Day % GuestDays);
                break;
            case GuestSetsOut g: SendGuest(FairToken(g.Guest, home: false), HomeEnd(g.Home), new(DoorsOf(g.Venue), g.Venue), g.CarFree); break;
            case GuestGoesHome g: SendGuest(FairToken(g.Guest, home: true), new(DoorsOf(g.Venue), g.Venue), HomeEnd(g.Home), g.CarFree); break;
        }
    }

    private void FairTripEnded(int guest, bool failed)
    {
        if ((guest & GuestGoingHome) != 0 || Fair.Running is not { } on || guest >> GuestBits != on.Day % GuestDays) return;
        Fair.Arrived(guest & ((1 << GuestBits) - 1), failed);
    }

    /// <summary>Midnight: yesterday's fair goes into the books, and today's visitors are told when to set out.</summary>
    /// <returns>What yesterday's paid.</returns>
    private long FairDaily()
    {
        var paid = 0L;
        if (Fair.Running is { } was)
        {
            var report = Fair.Close();
            LastFair = new(was.Day, report.Planned, report.Admitted, report.Income);
            paid = report.Income;
        }
        _fairPlanned = Signature is { Kind: BuildingKind.ConventionCenter, HasUtilities: true, AccessCell: >= 0 } && EventSpecs.IsFairDay(Clock.Day) ? FairVisitors(FairMinutes) : 0;
        if (_fairPlanned > 0) Fair.Open(FairOn(Clock.Day), [], asked: _fairPlanned);
        return paid;
    }

    private Booking FairOn(int day) => new(EventKind.Fair, EventSize.Large, Signature!.Id, day);

    internal SavedFair? CaptureFair() => Signature is not { Kind: BuildingKind.ConventionCenter } ? null
        : new(float.IsFinite(FairMinutes) ? FairMinutes : null, _fairPlanned, Fair.Capture(), LastFair is { } l ? [l.Day, l.Planned, l.Admitted] : null, LastFair?.Income ?? 0, Budget.LastFairs);

    private void RestoreFair(SaveGame.Data d)
    {
        if (d.Fair is not { } f || Signature is not { Kind: BuildingKind.ConventionCenter }) return;
        FairMinutes = f.Minutes ?? float.PositiveInfinity;
        Budget.LastFairs = f.LastFairs;
        if (f.Last is [var day, var planned, var admitted]) LastFair = new(day, planned, admitted, f.LastIncome);
        _fairPlanned = f.Planned;
        if (f.Crowd is { } crowd && f.Planned > 0) Fair.Restore(crowd, FairOn(Clock.Day), [], f.Planned);
    }
}
