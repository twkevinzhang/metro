namespace OpenCity.Sim;

/// <summary>
/// Shoppers from outside the map on their way there and back; how many come when is up to <see cref="OutsideShoppers"/>.
/// They choose their way like everybody else, need a space for the car like everybody else, and pay the city for what they buy.
/// </summary>
public sealed partial class SimWorld
{
    /// <summary>Their trips go by numbers below zero, beyond those of the guests of an event and of the visitors of a park.</summary>
    private const int OutsiderBit = 1 << 29;
    /// <summary>How long the way to each mall takes is looked at from this minute of the day on, a few malls a minute.</summary>
    private const int LooksFromMinute = 720, LooksForMinutes = 30;

    public OutsideShoppers Outsiders { get; }

    private static int OutsiderToken(int shopper) => ~(shopper | OutsiderBit);
    private static bool IsOutsider(int token) => token < 0 && (~token & OutsiderBit) != 0;
    private static int OutsiderOf(int token) => ~token & ~OutsiderBit;

    /// <summary>The building somebody is on the way to, a resident or a shopper from outside, that is not their home; or a number below 0.</summary>
    private int BoundFor(int token) => IsOutsider(token) ? Outsiders.BoundFor(OutsiderOf(token)) : Life.BoundFor(token);

    private void ChangedToCar(int token)
    {
        if (IsOutsider(token)) Outsiders.GoesBy(OutsiderOf(token), ShopMode.Car);
        else Life.ChangedToCar(token);
    }

    private void OutsidersMinute(int minute)
    {
        if (minute is >= LooksFromMinute and < LooksFromMinute + LooksForMinutes)
            for (var i = minute - LooksFromMinute; i < _malls.Standing.Count; i += LooksForMinutes)
                if (_malls.Standing[i] is var mall && Buildings[mall] is { IsMall: true }) Outsiders.Measured(mall, MinutesFromOutside(mall));
        Outsiders.Minute(minute);
    }

    /// <summary>Game minutes from outside to the door of a mall, the way somebody would choose who sets out now; endless when they could not come.</summary>
    internal float MinutesFromOutside(int mall)
    {
        if (!ShopRules.IsOpen(View, mall)) return float.PositiveInfinity;
        var o = Weigh(FromOutside(mall, mall, 0) with { CarFree = false }, Traffic.Paths, live: true);
        return o.NoWayOut ? float.PositiveInfinity : (float)(o.Trip.Seconds * SimClock.CalendarPerPhysics / 60);
    }

    private static SetsOut FromOutside(int mall, int who, int token) => new(who, token, Residents.Outside, mall, KindCommuter, Commute: false, CarFree: OpenCity.Sim.Turns.Other(who) * 100 < Residents.CarFreePercent, RememberedDrive: 0);

    private void OnOutsider(OutsideShopperEvent e)
    {
        switch (e)
        {
            case OutsiderSetsOut { Home: false } s: StartTrip(FromOutside(s.Mall, s.Shopper, OutsiderToken(s.Shopper))); break;
            case OutsiderSetsOut s: StartTrip(FromOutside(s.Mall, s.Shopper, OutsiderToken(s.Shopper)) with { From = s.Mall, To = Residents.Outside }); break;
            case OutsiderCame c:
                Trips.Visited(c.Shopper, Residents.Outside, c.Mall, c.By, c.Found switch { MallVisit.Served => VisitEnd.Served, MallVisit.Empty => VisitEnd.Empty, _ => VisitEnd.Missed });
                break;
        }
    }

    private void OutsiderTripEnded(int token, bool failed)
    {
        var shopper = OutsiderOf(token);
        Outsiders.TripEnded(shopper, failed);
        // whoever has not got there leaves no car behind
        if (!Outsiders.IsAbout(shopper)) _parks.Leave(token);
    }
}
