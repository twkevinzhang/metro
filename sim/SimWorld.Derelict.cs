namespace OpenCity.Sim;

/// <summary>What becomes of a building that was given up: people come back to it, or it is pulled down.</summary>
public sealed partial class SimWorld
{
    /// <summary>The player has those that are past saving pulled down each midnight, at the usual price.</summary>
    public bool ClearDerelicts { get; set; }

    /// <summary>Midnight, once everybody else has closed the day.</summary>
    private void DerelictsDaily(List<Building> derelicts)
    {
        foreach (var b in derelicts)
        {
            DerelictClock.CloseEmptyDay(b.LandState, IsMended(b));
            if (DerelictClock.ComesBack(b.LandState)) Reopen(b);
            else if (ClearDerelicts && DerelictClock.IsLost(b.LandState) && Budget.TrySpend(Specs.BulldozeCost)) Demolish(b.Id);
        }
    }

    private void Reopen(Building b)
    {
        DerelictClock.Reopen(b.LandState);
        b.Past.Clear();
        b.OpenedDay = Clock.Day;
        _grid.Reserve(b.UtilityLoad);
        if (b.IsMall) _malls.Reopened(b.Id);
        CityVersion++;
    }

    /// <summary>Whether what drove everybody out of a derelict building would do so no longer. The plants must have room for it as well: while it is empty it takes nothing.</summary>
    private bool IsMended(Building b)
    {
        if (!_grid.CanServe(b.AccessCell, b.Level * b.LoadPerLevel)) return false;
        if (b.Exit == ExitReason.Customers) return ExpectedCustomers(Grid.Index(b.Cell)) >= CommerceSpecs.CustomersNeeded(b.Level) * CommerceSpecs.WeakRate;
        if (b.Exit is not (ExitReason.Commute or ExitReason.Attendance or ExitReason.Freight)) return true;
        // with nobody anywhere to go by, they give it a try
        return (AverageNear(b) ?? AverageOf(b, Buildings)) is not { } figure || MoveOut.Mended(b.Exit, new DayAt(b.Zone, b.Industry, HasUtilities: true, Staff: 1, figure, figure, figure), Tuning.ExitAttendance);
    }

    private float? AverageNear(Building b)
    {
        var r = new Int2(MoveOut.NearCells, MoveOut.NearCells);
        return AverageOf(b, Rect(new(b.Cell.X - r.X, b.Cell.Y - r.Y), new(b.Cell.X + r.X, b.Cell.Y + r.Y)).Select(c => BuildingOn(c) is { } on && on.Cell == c ? on : null));
    }

    /// <summary>Yesterday's average of what drove everybody out of <paramref name="b"/>, over the buildings of its zone that are in use; null when there are none.</summary>
    private static float? AverageOf(Building b, IEnumerable<Building?> among)
    {
        var (sum, n) = (0f, 0);
        foreach (var o in among)
        {
            if (o is not { Kind: BuildingKind.Zoned, Abandoned: false, Occupants: > 0 } || o.Zone != b.Zone) continue;
            var figure = b.Exit switch
            {
                ExitReason.Commute => o.CommuteYesterday > 0 ? o.CommuteYesterday : -1,
                ExitReason.Freight => IndustrySpecs.RunsLorries(o.Industry) ? o.FreightRatio : -1,
                _ => o.Attendance,
            };
            if (figure < 0) continue;
            sum += figure;
            n++;
        }
        return n > 0 ? sum / n : null;
    }
}
