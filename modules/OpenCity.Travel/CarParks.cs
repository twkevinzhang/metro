namespace OpenCity.Sim;

/// <summary>Spaces a building has for cars, and how many of them its staff may take.</summary>
public readonly record struct Spaces(int All, int Staff);

/// <summary>What the player gets to know of the spaces at a building. The cars that stopped there and the people who could not come for want of a space are yesterday's.</summary>
/// <param name="RodeYesterday">Of the cars that stopped, those with somebody who took a bus or a train on from there.</param>
public readonly record struct ParkingReport(int Spaces, int Taken, int PeakYesterday, int StoppedYesterday, int MissedYesterday, int RodeYesterday = 0);

/// <summary>What has to be saved of the spaces at a building: the most cars there were at a time, those of staff alone, the cars that stopped and the people who found no space, today and yesterday; and the cars that stopped with somebody who rode on.</summary>
public readonly record struct ParkingDays(int Peak, int StaffPeak, int Stopped, int Missed, int PeakYesterday, int StaffPeakYesterday, int StoppedYesterday, int MissedYesterday, int Rode = 0, int RodeYesterday = 0);

/// <summary>
/// Who has parked where. A space is taken when somebody decides to drive, not when they get there, and is free again once everybody
/// who came in the car has left. It knows buildings and people by number only.
/// </summary>
/// <param name="spacesOf">The spaces at a building.</param>
/// <param name="carpool">How many people a car takes.</param>
public sealed class CarParks(Func<int, Spaces> spacesOf, CarpoolSettings carpool)
{
    private const int CarIdWrap = 500_000_000;

    private sealed class Lot
    {
        public int Taken, StaffTaken;
        public ParkingDays Days;
        public readonly HashSet<int> Promised = [];
    }

    private sealed class Car
    {
        public int Place, People;
        public bool Staff, Rode;
    }

    private readonly Dictionary<int, Lot> _lots = [];
    private readonly Dictionary<int, Car> _cars = [];
    /// <summary>The car somebody came in, the building they are to have a space at, and the one they last had one at as staff.</summary>
    private readonly Dictionary<int, int> _carOf = [], _promisedAt = [], _usual = [];
    private int _nextCar;

    private Lot At(int place)
    {
        if (!_lots.TryGetValue(place, out var lot)) _lots[place] = lot = new();
        return lot;
    }

    /// <summary>Whether there is a space at a building right now.</summary>
    /// <param name="staff">For somebody who works, not a customer.</param>
    public bool HasRoom(int place, bool staff)
    {
        var spaces = spacesOf(place);
        if (!_lots.TryGetValue(place, out var lot)) return (staff ? spaces.Staff : spaces.All) > 0;
        return lot.Taken < spaces.All && (!staff || lot.StaffTaken < spaces.Staff);
    }

    /// <summary>
    /// Whether somebody who looks for work may count on a space: by how full it was at its fullest yesterday, or today by now, as
    /// everywhere is empty at night, and by those who have been promised one since.
    /// </summary>
    public bool Expects(int place, bool staff)
    {
        var spaces = spacesOf(place);
        if (!_lots.TryGetValue(place, out var lot)) return (staff ? spaces.Staff : spaces.All) > 0;
        // with them along; the last car may have a seat left
        var promised = (lot.Promised.Count + carpool.Seats) / carpool.Seats;
        // staff are there before the customers they share the spaces of a mall with
        var d = lot.Days;
        return staff && spaces.Staff < spaces.All ? Math.Max(d.StaffPeakYesterday, d.StaffPeak) + promised <= spaces.Staff : Math.Max(d.PeakYesterday, d.Peak) + promised <= spaces.All;
    }

    /// <summary>Takes a space for a car nobody is in yet. Returns the number of the car, -1 when there is no space.</summary>
    public int Take(int place, bool staff)
    {
        if (!HasRoom(place, staff)) return -1;
        var car = _nextCar;
        _nextCar = (_nextCar + 1) % CarIdWrap;
        Park(car, place, staff);
        var days = At(place).Days;
        At(place).Days = days with { Stopped = days.Stopped + 1 };
        return car;
    }

    private void Park(int car, int place, bool staff)
    {
        _cars[car] = new() { Place = place, Staff = staff };
        var lot = At(place);
        lot.Taken++;
        if (staff) lot.StaffTaken++;
        lot.Days = lot.Days with { Peak = Math.Max(lot.Days.Peak, lot.Taken), StaffPeak = Math.Max(lot.Days.StaffPeak, lot.StaffTaken) };
    }

    /// <summary>Whether a car still has its space at a building: that may be gone, or everybody who was coming in it.</summary>
    public bool Holds(int car, int place) => _cars.TryGetValue(car, out var c) && c.Place == place;

    /// <summary>Somebody comes in this car.</summary>
    /// <param name="rides">They take a bus or a train on from there.</param>
    public void Board(int car, int who, bool rides = false)
    {
        Leave(who);
        if (!_cars.TryGetValue(car, out var c)) return;
        c.People++;
        _carOf[who] = car;
        if (c.Staff) _usual[who] = c.Place;
        if (!rides || c.Rode) return;
        c.Rode = true;
        var lot = At(c.Place);
        lot.Days = lot.Days with { Rode = lot.Days.Rode + 1 };
    }

    /// <summary>Somebody has left, or is not coming after all. The last one of a car takes it along.</summary>
    public void Leave(int who)
    {
        if (!_carOf.Remove(who, out var id) || !_cars.TryGetValue(id, out var car) || --car.People > 0) return;
        _cars.Remove(id);
        var lot = At(car.Place);
        lot.Taken--;
        if (car.Staff) lot.StaffTaken--;
    }

    /// <summary>The building somebody has a space at, -1 for those who did not drive.</summary>
    public int PlaceOf(int who) => _carOf.TryGetValue(who, out var car) ? _cars[car].Place : -1;
    public int CarOf(int who) => _carOf.GetValueOrDefault(who, -1);
    /// <summary>The building somebody last had a space at when they went to work, -1 when that is not known.</summary>
    public int UsualPlace(int who) => _usual.GetValueOrDefault(who, -1);

    public void RestoreUsual(int place, int who) => _usual[who] = place;

    /// <summary>A building is gone, given up or somewhere else now: the cars there are nobody's any more.</summary>
    public void Close(int place)
    {
        if (!_lots.Remove(place, out var lot)) return;
        foreach (var who in lot.Promised) _promisedAt.Remove(who);
        foreach (var (id, _) in _cars.Where(c => c.Value.Place == place).ToList()) _cars.Remove(id);
        foreach (var (who, _) in _carOf.Where(w => !_cars.ContainsKey(w.Value)).ToList()) _carOf.Remove(who);
        foreach (var (who, _) in _usual.Where(w => w.Value == place).ToList()) _usual.Remove(who);
    }

    /// <summary>Somebody has found work and is going to park there: they are counted until they come for the first time.</summary>
    public void Promise(int place, int who)
    {
        Fulfil(who);
        At(place).Promised.Add(who);
        _promisedAt[who] = place;
    }

    public void Fulfil(int who)
    {
        if (_promisedAt.Remove(who, out var place)) At(place).Promised.Remove(who);
    }

    /// <summary>Those who are not going to come after all are promised nothing any more.</summary>
    public void Release(Predicate<int> stays)
    {
        foreach (var who in _promisedAt.Keys.Where(who => !stays(who)).ToList()) Fulfil(who);
    }

    /// <summary>The building somebody has been promised a space at, or -1.</summary>
    public int PromisedAt(int who) => _promisedAt.GetValueOrDefault(who, -1);

    /// <summary>Somebody is never coming again.</summary>
    public void Forget(int who)
    {
        Leave(who);
        Fulfil(who);
        _usual.Remove(who);
    }

    /// <summary>Somebody did not get to a building for want of a space.</summary>
    public void Missed(int building)
    {
        var lot = At(building);
        lot.Days = lot.Days with { Missed = lot.Days.Missed + 1 };
    }

    public ParkingReport Report(int place)
    {
        var lot = _lots.GetValueOrDefault(place);
        return new(spacesOf(place).All, lot?.Taken ?? 0, lot?.Days.PeakYesterday ?? 0, lot?.Days.StoppedYesterday ?? 0, lot?.Days.MissedYesterday ?? 0, lot?.Days.RodeYesterday ?? 0);
    }

    /// <summary>Midnight. Whoever is still parked counts for the new day too.</summary>
    public void DayEnds()
    {
        foreach (var lot in _lots.Values)
            lot.Days = new(lot.Taken, lot.StaffTaken, 0, 0, lot.Days.Peak, lot.Days.StaffPeak, lot.Days.Stopped, lot.Days.Missed, 0, lot.Days.Rode);
    }

    /// <summary>Everything is empty, as in a city that has never looked for spaces.</summary>
    public void Clear()
    {
        _lots.Clear();
        _cars.Clear();
        _carOf.Clear();
        _promisedAt.Clear();
        _usual.Clear();
    }

    /// <summary>What to save of the days at a building; null when there is nothing.</summary>
    public ParkingDays? DaysOf(int place) => _lots.TryGetValue(place, out var lot) && lot.Days != default ? lot.Days : null;

    public void RestoreDays(int place, ParkingDays days) => At(place).Days = days;

    /// <summary>Puts somebody back into the car they came in, however full the building is by now. To be done before <see cref="RestoreDays"/>.</summary>
    public void Restore(int car, int place, bool staff, int who)
    {
        if (!_cars.ContainsKey(car)) Park(car, place, staff);
        _nextCar = Math.Max(_nextCar, (car + 1) % CarIdWrap);
        Board(car, who);
    }
}
