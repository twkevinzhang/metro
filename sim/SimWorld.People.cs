namespace OpenCity.Sim;

/// <summary>What the people of the city ask of the rest of it; what they do and why is up to <see cref="ResidentLife"/>.</summary>
public sealed partial class SimWorld
{
    internal ResidentLife Life { get; }

    private ResidentLife NewResidentLife() => new(People, View, new StateView<StaffState>(Buildings, b => b.StaffState), _components, Clock, _commutes = new Commutes(this), OnResident);

    private void OnResident(ResidentEvent e)
    {
        switch (e)
        {
            case SetsOut trip: StartTrip(trip); break;
            case WantsToShop who when IsNightMarket(who.Mall): SendToNightMarket(who); break;
            case WantsToShop who: SendShopping(who); break;
            case WantsToShopAfterWork who: SendAfterWork(who); break;
            case ReachedMall visit when IsNightMarket(visit.Mall): ArriveAtNightMarket(visit); break;
            case MissedMall missed when IsNightMarket(missed.Mall): break;
            case ReachedMall visit: ArriveAtMall(visit); break;
            case MissedMall missed:
                if (People.Home[missed.Resident] == Residents.Outside) _malls.MissAfterWork(missed.Mall);
                else _malls.Miss(missed.Mall);
                NoteVisit(missed.Resident, missed.Mall, missed.By, VisitEnd.Missed);
                break;
            case WentToWork trip: Trips.WentToWork(trip); break;
            case WantsToVisit who: SendToPark(who); break;
            case ReachedPark visit: ArriveAtPark(visit); break;
            case LeftPark left: _civic.Visitors.Leave(left.Park); break;
            case LeftCity who: _parks.Forget(who.Token); break;
            case Commuted trip: CountJobCommute(Buildings[trip.Job]!, trip.Minutes); break;
        }
    }

    /// <inheritdoc cref="ResidentLife.CountByBuilding"/>
    public void CountPeople(ref int[] inside, ref int[] jobless) => Life.CountByBuilding(ref inside, ref jobless);

    /// <summary>Who works in a building now: how many live in the city, and how many off the map.</summary>
    public (int Local, int Outside) StaffOf(Building firm)
    {
        var (local, outside) = (0, 0);
        for (var r = 0; r < People.Capacity; r++)
        {
            if (!People.Alive[r] || People.Job[r] != firm.Id) continue;
            if (People.Home[r] == Residents.Outside) outside++;
            else local++;
        }
        return (local, outside);
    }

    /// <summary>How many of those who live in a home have got how far at school, by <see cref="Schooling"/>.</summary>
    public int[] SchoolingOf(Building home)
    {
        var counts = new int[4];
        for (var r = 0; r < People.Capacity; r++)
            if (People.Alive[r] && People.Home[r] == home.Id) counts[(int)People.Schooled[r]]++;
        return counts;
    }

    /// <summary>How those who live in a home last got to work, by <see cref="ShopMode"/>.</summary>
    public int[] WaysToWork(Building home)
    {
        var ways = new int[ShopModes.ToWork];
        for (var r = 0; r < People.Capacity; r++)
            if (People.Alive[r] && People.Home[r] == home.Id && People.WorkRide[r] is { } way) ways[(int)way]++;
        return ways;
    }

    /// <summary>For tests: somebody new, who is given working hours of their own.</summary>
    internal int NewResident(int home, int job, bool worker = true) => Life.Add(home, job, worker);

    private void EvictOccupants(Building b) => Life.Evict(b.Id);
}
