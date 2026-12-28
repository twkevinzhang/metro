namespace OpenCity.Sim;

/// <summary>The quickest ride of each kind between two places, in physics seconds door to door; +inf where there is none.</summary>
public readonly record struct RideQuote(float Metro, RidePlan ByMetro, float Bus, RidePlan ByBus, float Both, RidePlan ByBoth)
{
    /// <summary>What the fares come to, in dollars.</summary>
    public float MetroFares { get; init; }
    public float BusFares { get; init; }
    public float BothFares { get; init; }
}

/// <summary>What a trip would take: physics seconds at the wheel, +inf where no road leads, and the rides there are instead.</summary>
public readonly record struct TripQuote(float Drive, RideQuote Ride);

/// <summary>A way to make a trip. Ride means nothing by car or on foot.</summary>
/// <param name="Money">What it costs besides, in physics seconds: see <see cref="TripPrices"/>.</param>
public readonly record struct TripChoice(ShopMode Mode, float Seconds, RidePlan Ride = default, float Money = 0);

/// <summary>How somebody gets from one place to another: by car, by whichever ride is better, or on foot. Time and money both count.</summary>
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

    /// <summary>Whichever costs least door to door right now, in time and money: car, metro, bus, bus and metro together, or on foot. An unreachable place is a car trip of endless length.</summary>
    /// <param name="drive">Physics seconds at the wheel.</param>
    /// <param name="parking">Physics seconds to park, and to walk on from there.</param>
    /// <param name="fee">Dollars to pay for the space.</param>
    /// <param name="walk">Physics seconds on foot, +inf where nobody would walk. It has to beat every other way there is.</param>
    /// <param name="from">The road cell a car would start at, -1 for nowhere. Likewise <paramref name="to"/>.</param>
    public static TripChoice Choose(in RideQuote o, int from, int to, bool carFree, float drive, float parking, float walk = float.PositiveInfinity, TripPrices prices = default, float fee = 0)
    {
        float carMoney = prices.Drive(drive, fee), metroMoney = prices.Worth(o.MetroFares), busMoney = prices.Worth(o.BusFares), bothMoney = prices.Worth(o.BothFares);
        float car = drive + parking + carMoney, metro = o.Metro + metroMoney, bus = o.Bus + busMoney, both = o.Both + bothMoney;
        // people without a car ride whenever transit is not absurdly slower; drivers only when it is faster
        var limit = carFree ? car * CarFreePatience + CarFreeExtraSeconds : car;
        if (walk < limit && walk < bus && walk < metro && walk < both) return new(ShopMode.Walk, walk);
        // on a long trip a train is worth a little extra time to a driver: no traffic, no parking
        var railLimit = carFree || from < 0 || to < 0 ? limit : car + DriverSlack(Grid.FromIndex(from).ManhattanTo(Grid.FromIndex(to)));
        if (both < railLimit && both < bus && both < metro) return new(ShopMode.Metro, o.Both, o.ByBoth, bothMoney);
        if (bus < limit && bus <= metro) return new(ShopMode.Bus, o.Bus, o.ByBus, busMoney);
        return metro < railLimit ? new(ShopMode.Metro, o.Metro, o.ByMetro, metroMoney) : new(ShopMode.Car, drive + parking, Money: carMoney);
    }

    /// <summary>The ride that costs least where there is no car; a car trip of endless length when there is none.</summary>
    public static TripChoice BestRide(in RideQuote o, TripPrices prices) => Choose(o, -1, -1, carFree: false, float.PositiveInfinity, 0, prices: prices);

    /// <summary>What it costs to leave the car at a car park and take a ride on from there; endless when there is none.</summary>
    /// <param name="drive">Physics seconds at the wheel to the car park.</param>
    /// <param name="rest">The best ride on from there, see <see cref="BestRide"/>.</param>
    /// <param name="remembered">Physics seconds it took door to door last time, parking apart; 0 when there is nothing to remember.</param>
    public static TripChoice ParkRide(float drive, float remembered, in TripChoice rest, float fee, TripPrices prices) =>
        rest.Mode == ShopMode.Car || !float.IsFinite(drive) ? new(ShopMode.ParkRide, float.PositiveInfinity)
            : new(ShopMode.ParkRide, Math.Max(drive + rest.Seconds, remembered) + ParkingSeconds, rest.Ride, prices.Drive(drive, fee) + rest.Money);

    /// <summary>Whether somebody would rather go this way than the one they would take otherwise: only when it costs less.</summary>
    public static bool Beats(this in TripChoice other, in TripChoice usual) => other.Seconds + other.Money < usual.Seconds + usual.Money;
}
