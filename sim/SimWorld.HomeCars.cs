namespace OpenCity.Sim;

/// <summary>
/// The cars of those who live where only a walkway leads to: they stand at a car park one can walk to, always the same one. People walk there
/// to drive off, and walk home from it. By night there is room for them where the staff around park by day, so the two are not counted together.
/// </summary>
public sealed partial class SimWorld
{
    private readonly Dictionary<int, (int Home, int Lot)> _homeCars = [];
    /// <summary>People, not cars: by the car park they keep them at, and by the home they live in.</summary>
    private readonly Dictionary<int, int> _keptAt = [], _keptFrom = [];

    /// <summary>The car parks people can walk to from each home on a walkway, until the city changes.</summary>
    private readonly Dictionary<int, Space[]> _parksNearHome = [];
    private (int City, int Crossings) _parksNearAt = (-1, -1);

    /// <summary>Whether no car gets to a building, so that people who come to it or live there leave theirs at a car park.</summary>
    public static bool UsesCarParks(Building b) => !b.Abandoned && (b.Kind == BuildingKind.Zoned || Specs.IsPark(b.Kind)) && Doors.OnlyOnFoot(b.Doors);

    private bool KeepsCarsAway(int home) => Roads.WalkwayCells > 0 && home >= 0 && home < Buildings.Count && Buildings[home] is { Kind: BuildingKind.Zoned, Zone: ZoneType.Residential } b && UsesCarParks(b);

    private static int SeatsOver(int people, int seats) => (people + seats - 1) / seats;
    private bool TakesHomeCar(int lot) => _keptAt.GetValueOrDefault(lot) < SpacesOf(lot).All * Tuning.Carpool.Seats;

    /// <summary>Cars at a car park that belong to people who live on walkways around it.</summary>
    public int HomeCarsAt(int carPark) => SeatsOver(_keptAt.GetValueOrDefault(carPark), Tuning.Carpool.Seats);
    /// <summary>Of those who live in a building on a walkway, how many have a car standing at a car park.</summary>
    public int HaveCarsNear(int home) => Math.Min(_keptFrom.GetValueOrDefault(home), Buildings[home]?.Occupants ?? 0);

    /// <summary>After people moved in or out or the city changed: whoever has a place keeps it, and the others get what is left.</summary>
    private void KeepHomeCars()
    {
        if (Roads.WalkwayCells == 0 && _homeCars.Count == 0) return;
        foreach (var token in _homeCars.Keys.ToList())
            if (!People.TryResolve(token, out var r) || HomeSpace(r, People.Home[r]) is not { } space || _homeCars[token] != (People.Home[r], space.Place)) _homeCars.Remove(token);
        CountHomeCars();
        for (var r = 0; r < People.Capacity; r++)
        {
            if (!People.Alive[r] || !KeepsCarsAway(People.Home[r]) || _homeCars.ContainsKey(People.Token(r)) || HomeSpace(r, People.Home[r]) is not { } space) continue;
            _homeCars[People.Token(r)] = (People.Home[r], space.Place);
            _keptAt[space.Place] = _keptAt.GetValueOrDefault(space.Place) + 1;
            _keptFrom[People.Home[r]] = _keptFrom.GetValueOrDefault(People.Home[r]) + 1;
        }
    }

    private void CountHomeCars()
    {
        _keptAt.Clear();
        _keptFrom.Clear();
        foreach (var (home, lot) in _homeCars.Values)
        {
            _keptAt[lot] = _keptAt.GetValueOrDefault(lot) + 1;
            _keptFrom[home] = _keptFrom.GetValueOrDefault(home) + 1;
        }
    }

    /// <summary>Where the car of somebody stands who lives on a walkway, or would for somebody who has just moved in. Null when there is none, and for all others, who drive from their door.</summary>
    internal Space? HomeSpace(int resident, int home)
    {
        if (!KeepsCarsAway(home)) return null;
        var kept = _homeCars.TryGetValue(People.Token(resident), out var at) && at.Home == home ? at.Lot : -1;
        Space? best = null;
        if (_parksNearAt != (CityVersion, Crossings.Version)) _parksNearHome.Clear();
        _parksNearAt = (CityVersion, Crossings.Version);
        if (!_parksNearHome.TryGetValue(home, out var parks)) _parksNearHome[home] = parks = [.. CarParksNear(home)];
        foreach (var near in parks)
        {
            if (SpacesOf(near.Place).All == 0) continue;
            if (near.Place == kept) return near;
            if ((best is null || near.Walk < best.Value.Walk) && TakesHomeCar(near.Place)) best = near;
        }
        return best;
    }

    /// <summary>The doors somebody drives off from who is at home.</summary>
    private Doorway[] CarsLeave(int resident, int home) => CarDoors(HomeSpace(resident, home) is { } space ? space.Place : home);

    /// <summary>Where a car is to go that takes somebody home, and the building they walk on to from there; -1 when it takes them all the way.</summary>
    private (int Cell, int Lot, int Goal) DriveHome(int token, int home) =>
        token >= 0 && People.TryResolve(token, out var r) && HomeSpace(r, home) is { } space ? (CellOf(space.Place), space.Place, home) : (CellOf(home), home, -1);

    /// <summary>People who live in a building and have nowhere to leave a car, though nothing else takes them anywhere either.</summary>
    private int HomesWithoutSpaces(int home) => KeepsCarsAway(home) && !HasStopNear(home) ? Math.Max(0, Buildings[home]!.Occupants - HaveCarsNear(home)) : 0;

    // ---- on the way ----

    /// <summary>Somebody leaves home on foot for their car.</summary>
    private void WalkFromHome(int token, in Space car, int home, int destination, byte kind)
    {
        var at = WalkThere(token, DoorsOf(home), DoorsOf(car.Place)).Cell;
        _toTheCar[token] = (car.Place, at, destination, kind, FromHome: true);
    }

    /// <summary>They are at the car: off to where there is a space now, or home again when there is none left.</summary>
    /// <param name="seconds">Physics seconds since they left home.</param>
    private void DriveFromHome(int token, int r, int lot, int at, byte kind, float seconds)
    {
        var goal = BoundFor(token);
        if (goal < 0)
        {
            PersonTripEnded(token, false, seconds);
            return;
        }
        var work = Life.IsOnTheWayToWork(token);
        if (CellOf(lot) < 0)
        {
            // it is gone with the car park
            if (!work || !GoOn(token, at, goal, seconds, parked: false)) NoSpaceAt(goal, token);
        }
        else if (Life.ParksAndRides(token))
        {
            if (BestRideLot(new(r, token, People.Home[r], goal, kind, Commute: true, CarFree: false, RememberedDrive: 0), null, Traffic.Paths, _ridesOn ??= new(this), live: true, rode: false) is { } on)
                DriveAndPark(token, on.Lot, on.From, goal, kind, comesIn: false, staff: true, seconds, home: lot, rides: true);
            else if (!GoOn(token, at, goal, seconds, parked: false)) NoSpaceAt(goal, token);
        }
        else if (FindSpace(goal, Doors.Street(at), kind, comesIn: false, work) is { } space) DriveAndPark(token, space, at, goal, kind, comesIn: false, work, seconds, home: lot);
        else NoSpaceAt(goal, token);
    }

    /// <summary>The car stands where it is kept: on foot from there.</summary>
    private void WalkHome(int token, int at, int home, float seconds)
    {
        Doorsteps from = at, door = DoorsOf(home);
        if (door.Cell >= 0 && float.IsFinite(_onFootTo.AllTheWay(from, door))) WalkThere(token, from, door, seconds);
        else PersonTripEnded(token, false, seconds);
    }

    // ---- saves ----

    internal int? HomeCarToKeep(int token) => _homeCars.TryGetValue(token, out var at) ? at.Lot : null;
}
