namespace OpenCity.Sim;

/// <summary>What putting a stop on a line comes to: the stop when it is still to be built, and whatever joins it to the line.</summary>
/// <param name="Stops">The whole line as it would be, as cells in the order they are called at.</param>
/// <param name="Builds">Whether the stop itself is still to be built.</param>
public sealed record LinkQuote(Obstacle Why, bool Builds, IReadOnlyList<int> Stops, bool Loop, long Cost, long Daily, int BreakEven);

/// <summary>Stations and stops that go on a line as they are built.</summary>
public sealed partial class SimWorld
{
    private static Obstacle Said(LinkRefusal why) => why switch
    {
        LinkRefusal.None => Obstacle.None,
        LinkRefusal.LinesFull => Obstacle.LinesFull,
        LinkRefusal.NoWay => Obstacle.NoWay,
        _ => Obstacle.OnThisLine,
    };

    private static LinkQuote No(Obstacle why) => new(why, false, [], false, 0, 0, 0);

    private int StationAt(Int2 cell) => BuildingOn(cell) is { Kind: BuildingKind.MetroStation } s ? s.Id : -1;

    private StopPlan PlanStation(Int2 cell, int line, Int2? from) =>
        Transit.Metro.PlanStop(line, from is { } f ? StationAt(f) : -1, cell, StationAt(cell));

    /// <summary>What <see cref="LinkStation"/> would do and cost, or why it cannot.</summary>
    public LinkQuote QuoteLinkStation(Int2 cell, int line, Int2? from)
    {
        if (!Grid.InBounds(cell)) return No(Obstacle.Edge);
        var builds = StationAt(cell) < 0;
        if (builds && !CanPlaceStation(cell)) return No(WhyNoLot(cell, BuildingKind.MetroStation) is var why and not Obstacle.None ? why : Obstacle.Building);
        var plan = PlanStation(cell, line, from);
        if (plan.Why != LinkRefusal.None) return No(Said(plan.Why));
        return new(Obstacle.None, builds, plan.Stops, plan.Loop, plan.Works.Cost + (builds ? MetroNetwork.StationCost : 0),
            plan.Works.Daily + (builds ? MetroNetwork.StationUpkeep : 0), plan.Works.BreakEven);
    }

    /// <summary>Puts a station on a line, building it when there is none at the cell. All of it is paid at once, or nothing is built.</summary>
    /// <param name="line">The line it goes on, or -1 for a new one.</param>
    /// <param name="from">The station a new line begins at; without one this is its first and just stands there.</param>
    /// <param name="closes">Whether it may close the line to a loop: not when that is not what was shown, as with a click that came twice.</param>
    public bool LinkStation(Int2 cell, int line, Int2? from = null, bool bond = false, bool closes = true)
    {
        var quote = QuoteLinkStation(cell, line, from);
        if (quote.Why != Obstacle.None)
        {
            Emit(SimEvent.Invalid);
            return false;
        }
        if (quote is { Loop: true, Builds: false } && !closes) return false;
        var plan = PlanStation(cell, line, from);
        if (!Pay(quote.Cost, bond)) return false;
        if (quote.Builds) Transit.Metro.AddStation(PutStop(cell, BuildingKind.MetroStation).Id, Clock.PhysicsSeconds);
        Transit.Metro.Link(line, plan, i => BuildingAt[i], Clock.PhysicsSeconds);
        Emit(SimEvent.Built);
        return true;
    }

    private StopPlan PlanStop(Int2 cell, int line, Int2? from) => Transit.Buses.PlanStop(line, from is { } f ? Grid.Index(f) : -1, Grid.Index(cell));

    /// <summary>What <see cref="LinkStop"/> would do and cost, or why it cannot.</summary>
    public LinkQuote QuoteLinkStop(Int2 cell, int line, Int2? from)
    {
        if (!Grid.InBounds(cell)) return No(Obstacle.Edge);
        var builds = !Buses.Stops.ContainsKey(Grid.Index(cell));
        if (builds && WhyNoBusStop(cell) is var why and not Obstacle.None) return No(why);
        var plan = PlanStop(cell, line, from);
        return plan.Why != LinkRefusal.None ? No(Said(plan.Why))
            : new(Obstacle.None, builds, plan.Stops, plan.Loop, builds ? BusNetwork.StopCost : 0, plan.Works.Daily, 0);
    }

    /// <summary>Puts a bus stop on a line, building it when there is none at the cell. Joining costs nothing.</summary>
    /// <inheritdoc cref="LinkStation"/>
    public bool LinkStop(Int2 cell, int line, Int2? from = null, bool closes = true)
    {
        var quote = QuoteLinkStop(cell, line, from);
        if (quote.Why != Obstacle.None)
        {
            Emit(SimEvent.Invalid);
            return false;
        }
        if (quote is { Loop: true, Builds: false } && !closes) return false;
        var plan = PlanStop(cell, line, from);
        if (!Budget.TrySpend(quote.Cost))
        {
            Emit(SimEvent.NotEnoughMoney);
            return false;
        }
        if (quote.Builds) Transit.Buses.AddStop(Grid.Index(cell), Clock.PhysicsSeconds);
        Transit.Buses.Link(line, plan, Clock.PhysicsSeconds);
        Emit(SimEvent.Built);
        return true;
    }

    /// <summary>The roads a line would drive once a stop is on it, for drawing.</summary>
    public void LinkPath(LinkQuote quote, List<int> cells) =>
        Transit.Buses.PlannedPath(new(LinkRefusal.None, quote.Stops, quote.Loop, new(0, 0, 0)), cells);
}
