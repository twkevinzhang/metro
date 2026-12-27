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
        return _commutes.MayDriveTo(building) || HasStopNear(building) ? 0 : b.Capacity - b.Occupants;
    }

    private bool HasStopNear(int building)
    {
        if (CellOf(building) is not (>= 0 and var cell)) return false;
        var door = Door(building, cell);
        foreach (var stop in Buses.Stops.Keys)
            if (float.IsFinite(_onFootTo.AllTheWay(stop, door))) return true;
        LookAround();
        foreach (var id in _stations)
            if (CellOf(id) is >= 0 and var at && float.IsFinite(_onFootTo.AllTheWay(Door(id, at), door))) return true;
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
        if (CellOf(carPark) is >= 0 and var cell) Serve(Door(carPark, cell), into);
    }

    /// <summary>The same for a car park that does not stand yet, or not here.</summary>
    /// <param name="door">The road cell it would open onto.</param>
    public void ServedFrom(Int2 at, int door, HashSet<int> into)
    {
        into.Clear();
        if (door < 0) return;
        var size = Specs.Size(BuildingKind.CarPark);
        for (var d = 0; d < 4; d++)
            if (Grid.Neighbor(door, d) is >= 0 and var next && Grid.FromIndex(next) is var c && c.X >= at.X && c.X < at.X + size && c.Y >= at.Y && c.Y < at.Y + size)
                Serve(new(door, d), into);
    }

    private void Serve(Footing door, HashSet<int> into)
    {
        foreach (var b in Buildings)
            if (b is { Abandoned: false } && !Specs.IsCarPark(b.Kind) && SpacesOf(b.Id).All > 0 && CellOf(b.Id) is >= 0 and var at && float.IsFinite(_onFootTo.AllTheWay(door, Door(b.Id, at))))
                into.Add(b.Id);
    }

    /// <summary>What the city is short of, and whether there is land for a car park where it is short of most.</summary>
    private Advice SpacesAdvice()
    {
        if (!NeedsParking) return WantsParking ? default : new(AdviceGrade.Fine, AdviceFact.NotNeeded, 0);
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
        var (door, centre) = (Door(near, cell), Grid.FromIndex(cell));
        const int reach = WalkingDistance.MaxCells + 2;
        for (var y = centre.Y - reach; y <= centre.Y + reach; y++)
        for (var x = centre.X - reach; x <= centre.X + reach; x++)
        {
            var at = new Int2(x, y);
            if (WhyNoLot(at, BuildingKind.CarPark) == Obstacle.None && Lot(at, Specs.Size(BuildingKind.CarPark)).All(c => BuildingAt[Grid.Index(c)] < 0) && float.IsFinite(_onFootTo.AllTheWay(AccessFor(at, BuildingKind.CarPark), door))) return true;
        }
        return false;
    }
}
