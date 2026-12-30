namespace OpenCity.Sim;

/// <summary>The doors of the buildings, and which of them a vehicle goes in and out by.</summary>
public sealed partial class SimWorld
{
    private readonly Dictionary<Footing, Doorway[]> _doorsGone = [];

    /// <summary>All doors of a building, none when there is no such building or no street at it.</summary>
    internal Doorway[] DoorsOf(int place) => place >= 0 && place < Buildings.Count && Buildings[place] is { } b ? b.Doors : [];

    /// <summary>Those of them that cars go in and out by.</summary>
    internal Doorway[] CarDoors(int place) => Doors.ForCars(DoorsOf(place));

    /// <summary>The doors to go from and to that make for the quickest trip for somebody who sets out now, with what it takes to get out on to the street. Of two alike it is the one that comes first.</summary>
    internal (Doorway From, Doorway To, float Seconds) QuickestDrive(Doorway[] from, Doorway[] to, Pathfinder by) => by.Quickest(from, to, Traffic.WaitToLeave);

    /// <summary>Fills in where a trip really starts and ends: at the doors of the buildings it goes between.</summary>
    internal TripRequest AtDoors(in TripRequest trip)
    {
        var kind = trip.Kind;
        // a lorry for a building on a walkway unloads at the service point it was sent to
        if (kind == VehicleKinds.Truck && trip.ToLot >= 0 && Doors.OnlyOnFoot(DoorsOf(trip.ToLot)) && PointAt(trip.To) is >= 0 and var point) return AtDoors(trip with { ToLot = point });
        Doorway[] from = Ends(trip.FromLot, trip.From, trip.FromSide), to = Ends(trip.ToLot, trip.To, trip.ToSide);
        // nothing to choose: nobody is to be asked for the way, since asking settles it
        var (a, b) = from.Length == 1 && to.Length == 1 ? (from[0], to[0]) : QuickestDrive(from, to, Traffic.PathsFor(trip.Kind)) is var best ? (best.From, best.To) : default;
        return trip with { From = a.Cell, FromSide = a.Side, To = b.Cell, ToSide = b.Side };

        Doorway[] Ends(int lot, int cell, int side) => VehicleKinds.DoorsFor(kind, DoorsOf(lot)) is { Length: > 0 } doors ? doors : [new(cell, side, true)];
    }

    /// <summary>After the streets changed: opens and closes the doors of every building. Returns those that cars no longer get in by, with the ones the same building has now.</summary>
    private Dictionary<Footing, Doorway[]> MoveDoors()
    {
        _doorsGone.Clear();
        foreach (var b in Buildings)
        {
            if (b is null) continue;
            var had = b.Doors;
            OpenDoors(b);
            if (ReferenceEquals(had, b.Doors)) continue;
            var now = Doors.ForCars(b.Doors);
            // nobody drives up to it any more: the cars there are gone, as when it is pulled down
            if (Doors.OnlyOnFoot(b.Doors) && !Doors.OnlyOnFoot(had)) _parks.Close(b.Id);
            foreach (var d in Doors.ForDuty(had))
                if (d.Side >= 0 && Array.IndexOf(now, d) < 0) _doorsGone[d.Foot] = b.Doors;
        }
        return _doorsGone;
    }

    /// <summary>The doors for cars on streets that are about to be closed, with those the same building has elsewhere.</summary>
    private Dictionary<Footing, Doorway[]> DoorsShut(int[] cells)
    {
        _doorsGone.Clear();
        foreach (var b in Buildings)
        {
            if (b is null) continue;
            var cars = Doors.ForCars(b.Doors);
            var open = Array.FindAll(cars, d => Array.IndexOf(cells, d.Cell) < 0);
            if (open.Length == 0 || open.Length == cars.Length) continue;
            foreach (var d in cars)
                if (Array.IndexOf(cells, d.Cell) >= 0) _doorsGone[d.Foot] = open;
        }
        return _doorsGone;
    }
}
