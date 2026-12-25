namespace OpenCity.Sim;

/// <summary>The quickest ride of each kind between two places, in physics seconds door to door; +inf where there is none.</summary>
public readonly record struct RideQuote(float Metro, RidePlan ByMetro, float Bus, RidePlan ByBus, float Both, RidePlan ByBoth);

/// <summary>What a trip would take: physics seconds at the wheel, +inf where no road leads, and the rides there are instead.</summary>
public readonly record struct TripQuote(float Drive, RideQuote Ride);

/// <summary>A way to make a trip. Ride means nothing by car or on foot.</summary>
public readonly record struct TripChoice(ShopMode Mode, float Seconds, RidePlan Ride = default);

/// <summary>How somebody gets from one place to another: by car, by whichever ride is quicker, or on foot.</summary>
public static class TripChooser
{
    /// <summary>Physics seconds to park at home or at work, and near the shops, where finding a space takes longer. Without that the empty midday roads would make the car quickest everywhere.</summary>
    public const float ParkingSeconds = 60f, ShopParkingSeconds = 3 * ParkingSeconds;
    /// <summary>People without a car take a ride unless it takes this many times as long as the car would, and so many seconds more.</summary>
    public const float CarFreePatience = 2, CarFreeExtraSeconds = 120;
    /// <summary>A trip longer than this many cells is worth so many extra seconds on a train per cell to a driver, up to a limit.</summary>
    public const int SlackFromCells = 12;
    public const float SlackPerCell = 10f, SlackMax = 90f;

    /// <summary>Extra physics seconds a car owner accepts from the metro over driving: nothing on short hops, up to 90 on trips across town.</summary>
    public static float DriverSlack(int cells) => Math.Clamp((cells - SlackFromCells) * SlackPerCell, 0f, SlackMax);

    /// <summary>Whichever is fastest door to door right now: car, metro, bus, bus and metro together, or on foot. An unreachable place is a car trip of endless length.</summary>
    /// <param name="walk">Physics seconds on foot, +inf where nobody would walk. It has to beat every other way there is.</param>
    /// <param name="from">The road cell a car would start at, -1 for nowhere. Likewise <paramref name="to"/>.</param>
    public static TripChoice Choose(in RideQuote o, int from, int to, bool carFree, float drive, float parking, float walk = float.PositiveInfinity)
    {
        var car = drive + parking;
        // people without a car ride whenever transit is not absurdly slower; drivers only when it is faster
        var limit = carFree ? car * CarFreePatience + CarFreeExtraSeconds : car;
        if (walk < limit && walk < o.Bus && walk < o.Metro && walk < o.Both) return new(ShopMode.Walk, walk);
        // on a long trip a train is worth a little extra time to a driver: no traffic, no parking
        var railLimit = carFree || from < 0 || to < 0 ? limit : car + DriverSlack(Grid.FromIndex(from).ManhattanTo(Grid.FromIndex(to)));
        if (o.Both < railLimit && o.Both < o.Bus && o.Both < o.Metro) return new(ShopMode.Metro, o.Both, o.ByBoth);
        if (o.Bus < limit && o.Bus <= o.Metro) return new(ShopMode.Bus, o.Bus, o.ByBus);
        return o.Metro < railLimit ? new(ShopMode.Metro, o.Metro, o.ByMetro) : new(ShopMode.Car, car);
    }
}
