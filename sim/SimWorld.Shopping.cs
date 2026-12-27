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
        Life.PlanShopping(_malls.Standing, Nearness, fromMinute);

        float[] Nearness(int home, bool carFree)
        {
            var door = CellOf(home);
            carFree &= !NeedsParking;
            var from = (door < 0 ? -1 : BlockOf(door), carFree);
            return known.TryGetValue(from, out var near) ? near : known[from] = _malls.NearnessFrom(door, carFree);
        }
    }

    /// <summary>Somebody would like to go to a mall: keeps them a place there, or at another when it is full.</summary>
    private void SendShopping(WantsToShop who)
    {
        Life.GoShopping(who.Resident, _malls.Admit(who.Mall, CellOf(who.Home), who.CarFree && !NeedsParking, NeedsParking ? Comes : null));

        bool Comes(int mall)
        {
            if (GetsTo(who.Home, mall, KindCar)) return true;
            // only where they wanted to go in the first place
            if (mall == who.Mall) KeptAway(who.Home, mall);
            return false;
        }
    }

    private void ArriveAtMall(ReachedMall visit)
    {
        var found = _malls.Arrive(visit.Mall, visit.By);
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
        b.MallState.Restore(new(d.Stock, d.Empty, d.Loads, d.Recent, d.Today, d.Yesterday, d.OpenAllDay, d.Grace, d.WeakDays, d.Outside, d.OutsideMinutes), b.Level);
}
