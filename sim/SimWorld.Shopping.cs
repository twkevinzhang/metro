namespace OpenCity.Sim;

/// <summary>Brings shoppers and <see cref="Malls"/> together, and carries out what a mall's day makes of it.</summary>
public sealed partial class SimWorld
{
    private readonly Malls _malls;

    /// <inheritdoc cref="ResidentLife.PlanShopping"/>
    private void PlanShopping(int fromMinute = 0)
    {
        // everybody in a block takes as long to the malls
        var known = new Dictionary<(int Block, bool CarFree), float[]>();
        var onFoot = new Dictionary<int, float[]>();
        // no further to the night market than to a mall
        var night = OpenNightMarket;
        var there = night is null ? -1 : BlockOf(night.AccessCell);
        Life.PlanShopping(_malls.Standing, Nearness, fromMinute, night?.Id ?? Residents.None, (home, carFree) => night is not null && IsNear(home, there, carFree));

        float[] Nearness(int home, bool carFree)
        {
            // whoever came to work without a car has none here
            if (carFree && HasSpaces(home)) return onFoot.TryGetValue(home, out var walks) ? walks : onFoot[home] = NearnessWithoutCar(home);
            var door = CellOf(home);
            carFree &= !NeedsParking;
            var from = (door < 0 ? -1 : BlockOf(door), carFree);
            return known.TryGetValue(from, out var near) ? near : known[from] = _malls.NearnessFrom(door, carFree);
        }
    }

    /// <summary>How near each mall is to a workplace for those who came without a car: by a ride, or on foot.</summary>
    private float[] NearnessWithoutCar(int firm)
    {
        var near = _malls.NearnessFrom(CellOf(firm), carFree: true);
        var doors = DoorsOf(firm);
        for (var i = 0; i < near.Length; i++)
            if (doors.Length > 0 && DoorsOf(_malls.Standing[i]) is { Length: > 0 } goal)
                near[i] = Math.Max(near[i], ShopSpecs.Nearness(CalendarMinutes(_onFootTo.AllTheWay(doors, goal))));
        return near;
    }

    private static float CalendarMinutes(float seconds) => seconds * (float)SimClock.CalendarPerPhysics / 60;

    /// <summary>
    /// Somebody from outside has finished work and would like to go by a mall: keeps them a place at one they get to before it closes and
    /// can go home from. Whoever came by car goes on in it, and whoever did not goes on foot or by a ride.
    /// </summary>
    private void SendAfterWork(WantsToShopAfterWork who)
    {
        if (!NeedsParking) return;
        var token = People.Token(who.Resident);
        var drove = _parks.PlaceOf(token) >= 0;
        Life.GoShopping(who.Resident, _malls.AdmitAfterWork(who.Mall, Comes));

        bool Comes(int mall)
        {
            if (mall == who.Firm) return false;
            var o = Weigh(new(who.Resident, token, who.Firm, mall, KindCommuter, Commute: false, Residents.CarFree(who.Resident), RememberedDrive: 0), Traffic.Paths, live: true);
            if (o.NoWayOut || CalendarMinutes(o.Trip.Seconds) is var minutes && (minutes > ShopSpecs.MaxTripMinutes || Clock.MinuteOfDay + minutes >= Shared.ShopToMinute)) return false;
            if (drove) return o is { Trip.Mode: ShopMode.Car, Parked: not null, Space: not null };
            var home = RideBetween(o.End, OffMap);
            return o.Trip.Mode != ShopMode.Car && float.IsFinite(Math.Min(Math.Min(home.Metro, home.Bus), home.Both));
        }
    }

    /// <summary>Somebody would like to go to a mall: keeps them a place there, or at another when it is full.</summary>
    private void SendShopping(WantsToShop who)
    {
        Life.GoShopping(who.Resident, _malls.Admit(who.Mall, CellOf(who.Home), who.CarFree && !NeedsParking, NeedsParking ? Comes : null));

        bool Comes(int mall)
        {
            if (GetsTo(who.Resident, who.Home, mall, KindCar)) return true;
            // only where they wanted to go in the first place
            if (mall == who.Mall) KeptAway(who.Resident, who.Home, mall);
            return false;
        }
    }

    private void ArriveAtMall(ReachedMall visit)
    {
        var found = People.Home[visit.Resident] == Residents.Outside ? _malls.ArriveAfterWork(visit.Mall, visit.By) : _malls.Arrive(visit.Mall, visit.By);
        if (found != MallVisit.Gone) NoteVisit(visit.Resident, visit.Mall, visit.By, found == MallVisit.Served ? VisitEnd.Served : VisitEnd.Empty);
        if (found == MallVisit.Served) Life.StayAtMall(visit.Resident);
        else Life.LeaveMall(visit.Resident);
    }

    /// <inheritdoc cref="Malls.CustomerRate"/>
    public static float CustomerRate(Building mall) => Malls.CustomerRate(mall.MallState, mall.Level);

    /// <summary>Too few customers for days: the mall gives up a level and the staff it no longer needs, and the smallest one closes.</summary>
    private void ReviewMall(Building mall)
    {
        var verdict = _malls.Review(mall.Id, Rng);
        // a day with too few customers is kept like any other bad one
        if (verdict != MallVerdict.Keep || mall.WeakDays > 0) KeepDay(mall, ExitReason.Customers);
        else if (mall.BadDays == 0) mall.Past.Clear();
        switch (verdict)
        {
            case MallVerdict.Close:
                mall.Exit = ExitReason.Customers;
                Abandon(mall);
                break;
            case MallVerdict.Shrink:
                mall.Level--;
                _malls.Shrunk(mall.Id);
                Life.LayOff(mall.Id, keep: mall.Capacity);
                CityVersion++;
                break;
        }
    }

    private static void RestoreMall(Building b, SaveGame.MallData d) =>
        b.MallState.Restore(new(d.Stock, d.Empty, d.Loads, d.Recent, d.Today, d.Yesterday, d.OpenAllDay, d.Grace, d.WeakDays, d.Outside, d.OutsideMinutes, d.AfterWork, d.Flown, d.FlightMinutes), b.Level);
}
