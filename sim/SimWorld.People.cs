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
            case WantsToShop who: SendShopping(who); break;
            case ReachedMall visit: ArriveAtMall(visit); break;
            case MissedMall missed: _malls.Miss(missed.Mall); break;
            case WantsToVisit who: SendToPark(who); break;
            case ReachedPark visit: ArriveAtPark(visit); break;
            case LeftPark left: _civic.Visitors.Leave(left.Park); break;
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

    /// <summary>Whether anybody who lives in a home has work, in the city or out of town.</summary>
    public bool HasWorkers(Building home)
    {
        for (var r = 0; r < People.Capacity; r++)
            if (People.Alive[r] && People.Home[r] == home.Id && People.Job[r] != Residents.None) return true;
        return false;
    }

    /// <summary>How those who live in a home last got to work, by <see cref="ShopMode"/>.</summary>
    public int[] WaysToWork(Building home)
    {
        var ways = new int[4];
        for (var r = 0; r < People.Capacity; r++)
            if (People.Alive[r] && People.Home[r] == home.Id && People.WorkRide[r] is { } way) ways[(int)way]++;
        return ways;
    }

    /// <summary>For tests: somebody new, who is given working hours of their own.</summary>
    internal int NewResident(int home, int job, bool worker = true) => Life.Add(home, job, worker);

    private void EvictOccupants(Building b) => Life.Evict(b.Id);
}
