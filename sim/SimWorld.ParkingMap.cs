namespace OpenCity.Sim;

/// <summary>What the player is told about spaces for cars.</summary>
public sealed partial class SimWorld
{
    private (long City, int Day) _spacesSaid = (-1, -1);
    private Advice _spacesAdvice;

    /// <summary>Spaces that are missing at a building, going by the people who could not come yesterday for want of one, and by the staff it cannot find for that.
    /// One that sees several cars a day, as at a mall, makes up for as many.</summary>
    public int SpacesShort(int building)
    {
        if (!NeedsParking) return 0;
        var seats = Tuning.Carpool.Seats;
        var lot = _parks.Report(building);
        if (Buildings[building]!.Zone == ZoneType.Residential && Buildings[building]!.Kind == BuildingKind.Zoned) return SeatsOver(HomesWithoutSpaces(building), seats);
        var carsToASpace = lot.Spaces > 0 ? Math.Max(1, lot.StoppedYesterday / (float)lot.Spaces) : 1;
        return Math.Max((int)MathF.Ceiling(lot.MissedYesterday / (seats * carsToASpace)), (NobodyCanTake(building) + seats - 1) / seats);
    }

    /// <summary>
    /// The open jobs at a firm that nobody takes as there is no space left to count on, nor a station or a bus stop near: whoever did not
    /// get there has quit by now, and is missed no more. 0 where that is not what is wrong.
    /// </summary>
    public int NobodyCanTake(int building)
    {
        if (!NeedsParking || Buildings[building] is not { Kind: BuildingKind.Zoned, Abandoned: false } b || b.Zone == ZoneType.Residential || b.Occupants >= b.Capacity) return 0;
        return SpaceNear(building) || HasStopNear(building) ? 0 : b.Capacity - b.Occupants;
    }

    /// <summary>Whether somebody new on the staff could count on a space at a building or within a walk of it.</summary>
    private bool SpaceNear(int building) => _parks.Expects(building, staff: true) || CarParksNear(building).Any(s => _parks.Expects(s.Place, staff: true));

    private bool HasStopNear(int building)
    {
        var doors = DoorsOf(building);
        if (doors.Length == 0) return false;
        foreach (var stop in Buses.Stops.Keys)
            if (float.IsFinite(_onFootTo.AllTheWay(stop, doors))) return true;
        LookAround();
        foreach (var id in _stations)
            if (float.IsFinite(_onFootTo.AllTheWay(DoorsOf(id), doors))) return true;
        return false;
    }

    /// <summary>Spaces that are free at the car parks near a building; null where there is no car park.</summary>
    public int? FreeNear(int building)
    {
        int? free = null;
        foreach (var near in CarParksNear(building))
            if (_parks.Report(near.Place) is var lot) free = (free ?? 0) + lot.Spaces - lot.Taken;
        return free;
    }

    /// <summary>The buildings people would walk to from a car park.</summary>
    public void ServedBy(int carPark, HashSet<int> into)
    {
        into.Clear();
        Serve(DoorsOf(carPark), into);
    }

    /// <summary>The same for a car park that does not stand yet, or not here.</summary>
    public void ServedFrom(Int2 at, HashSet<int> into)
    {
        into.Clear();
        Serve(DoorsAt(at, BuildingKind.CarPark), into);
    }

    /// <summary>The stations and the bus stops that people who leave their cars at a car park could ride on from.</summary>
    public void RidesBy(int carPark, List<int> stations, List<int> stops) => Transit.StopsNear(DoorsOf(carPark), stations, stops);

    /// <summary>The same for a car park that does not stand yet, or not here.</summary>
    public void RidesAt(Int2 at, List<int> stations, List<int> stops) => Transit.StopsNear(DoorsAt(at, BuildingKind.CarPark), stations, stops);

    private void Serve(Doorway[] doors, HashSet<int> into)
    {
        foreach (var b in Buildings)
            if (b is { Abandoned: false } && !Specs.IsCarPark(b.Kind) && (SpacesOf(b.Id).All > 0 || UsesCarParks(b)) && float.IsFinite(_onFootTo.AllTheWay(doors, b.Doors)))
                into.Add(b.Id);
    }

    /// <summary>What the city is short of, and whether there is land for a car park where it is short of most.</summary>
    private Advice SpacesAdvice()
    {
        // without goods it does not matter who finds a space
        if (Unserved(ServiceTrouble.NoPoint) is > 0 and var without) return new(Over(without, 0, 20), AdviceFact.NoPoint, without);
        if (Unserved(ServiceTrouble.Full) is > 0 and var late) return new(AdviceGrade.Trouble, AdviceFact.FullPoint, late);
        if (!NeedsParking) return default;
        if (_spacesSaid == (CityVersion, Clock.Day)) return _spacesAdvice;
        _spacesSaid = (CityVersion, Clock.Day);
        int all = 0, worst = -1, most = 0, spaces = 0, peak = 0;
        var any = false;
        foreach (var b in Buildings)
        {
            if (b is null) continue;
            // one that was not there yesterday had nobody in it
            if (Specs.IsCarPark(b.Kind)) any = true;
            if (Specs.IsCarPark(b.Kind) && b.HasYesterday(Clock.Day)) (spaces, peak) = (spaces + SpacesOf(b.Id).All, peak + _parks.Report(b.Id).PeakYesterday);
            var missing = SpacesShort(b.Id);
            all += missing;
            if (missing > most) (worst, most) = (b.Id, missing);
        }
        return _spacesAdvice = all > 0 ? new(Over(all, 0, 100), HasLandForACarPark(worst) ? AdviceFact.NoSpaces : AdviceFact.NoSpacesNoRoom, all)
            : any ? new(AdviceGrade.Fine, AdviceFact.Parked, spaces > 0 ? Math.Min(1, peak / (float)spaces) : -1) : default;
    }

    /// <summary>Only open land counts: homes and shops would have to go for the rest.</summary>
    private bool HasLandForACarPark(int near)
    {
        if (CellOf(near) is not (>= 0 and var cell)) return false;
        var (doors, centre) = (DoorsOf(near), Grid.FromIndex(cell));
        var reach = _onFootTo.Most(WalkingDistance.MaxCells) + 2;
        for (var y = centre.Y - reach; y <= centre.Y + reach; y++)
        for (var x = centre.X - reach; x <= centre.X + reach; x++)
        {
            var at = new Int2(x, y);
            if (WhyNoLot(at, BuildingKind.CarPark) == Obstacle.None && Lot(at, Specs.Size(BuildingKind.CarPark)).All(c => BuildingAt[Grid.Index(c)] < 0) && float.IsFinite(_onFootTo.AllTheWay(DoorsAt(at, BuildingKind.CarPark), doors))) return true;
        }
        return false;
    }
}
