namespace OpenCity.Sim;

/// <summary>The day of everybody: to work and back, to the shops and back, and what those trips do to them.</summary>
public sealed partial class ResidentLife
{
    // ---- setting out ----

    /// <summary>Whoever starts or ends work this minute sets out, one after the other.</summary>
    public void CommuteMinute(int minute)
    {
        _departWork[minute].RemoveAll(r => !people.Alive[r] || people.WorkMinute[r] != minute);
        _departHome[minute].RemoveAll(r => !people.Alive[r] || people.HomeMinute[r] != minute);
        foreach (var r in _departWork[minute])
        {
            if (!people.Alive[r] || people.WorkMinute[r] != minute || people.Job[r] == Residents.None) continue;
            // whoever is still on last night's way home is due as well
            if (people.Job[r] >= 0) staff[people.Job[r]]!.DueToday++;
            if (people.State[r] != ResidentState.Home) continue;
            SetOut(r, ResidentState.ToWork, people.Home[r], people.Job[r], CarOf(r));
        }
        foreach (var r in _departHome[minute])
        {
            if (!people.Alive[r] || people.HomeMinute[r] != minute || people.State[r] != ResidentState.Work) continue;
            SetOut(r, ResidentState.ToHome, people.Job[r], people.Home[r], CarOf(r));
        }
    }

    private byte CarOf(int r) => people.Home[r] == Residents.Outside ? VehicleKinds.Commuter : VehicleKinds.Car;

    /// <summary>The trip may be over before this returns, so the state has to say by now what it is.</summary>
    private void SetOut(int r, ResidentState on, int from, int to, byte kind)
    {
        people.State[r] = on;
        var commute = on is ResidentState.ToWork or ResidentState.ToHome;
        report(new SetsOut(r, people.Token(r), from, to, kind, commute, Residents.CarFree(r), commute ? people.LastDrive[r] * 60 / (float)SimClock.CalendarPerPhysics : 0));
    }

    // ---- how they travel ----

    /// <summary>They found no way out of the door: nobody drove, so there is nothing to remember.</summary>
    public void NoWayOut(int r) => people.Drives[r] = false;

    /// <param name="road">False when they would drive but no road leads there.</param>
    public void GoesByCar(int r, bool road)
    {
        people.Ride[r] = ShopMode.Car;
        people.Drives[r] = road;
    }

    /// <summary>To be told before the ride begins: it may be over, or given up for a car, the moment it does.</summary>
    public void GoesByTransit(int r, ShopMode mode) => people.Ride[r] = mode;

    /// <summary>To be told once the ride has begun. A drive remembered from an earlier commute fades a little.</summary>
    public void Boarded(int r, bool commute)
    {
        people.Drives[r] = false;
        if (commute) people.LastDrive[r] *= ResidentSpecs.DriveMemory;
    }

    /// <summary>A passenger drives the rest of the way.</summary>
    public void ChangedToCar(int token)
    {
        if (token >= 0 && people.TryResolve(token, out var r)) people.Ride[r] = ShopMode.Car;
    }

    // ---- getting there ----

    /// <summary>A resident or commuter got where they were going, or failed to. A trip of somebody who has left meanwhile is ignored.</summary>
    /// <param name="seconds">Physics seconds from door to door.</param>
    public void TripEnded(int token, bool failed, float seconds)
    {
        if (token < 0 || !people.TryResolve(token, out var r)) return;
        var minutes = failed ? Shared.CommuteFailMinutes : seconds * (float)SimClock.CalendarPerPhysics / 60f;
        if (people.Drives[r] && people.State[r] is ResidentState.ToWork or ResidentState.ToHome) people.LastDrive[r] = Math.Min(minutes, Shared.CommuteFailMinutes);
        switch (people.State[r])
        {
            case ResidentState.ToWork:
                people.State[r] = ResidentState.Work;
                people.LastCommute[r] = minutes;
                CountCommute(r, minutes, failed || minutes > Shared.CommuteFailMinutes);
                break;
            case ResidentState.ToHome:
                people.State[r] = ResidentState.Home;
                if (people.Home[r] == Residents.Outside && people.Job[r] == Residents.None) Remove(r);
                break;
            case ResidentState.ToShop when failed:
                people.State[r] = ResidentState.Home;
                report(new MissedMall(people.ShopAt[r]));
                break;
            case ResidentState.ToShop:
                report(new ReachedMall(r, people.ShopAt[r], people.Ride[r]));
                break;
            case ResidentState.FromShop:
                people.State[r] = ResidentState.Home;
                break;
        }
    }

    /// <summary>A trip in counts at the workplace and at home. After too many bad ones in a row the job is given up.</summary>
    private void CountCommute(int r, float minutes, bool bad)
    {
        var counted = Math.Min(minutes, Shared.CommuteFailMinutes);
        if (people.Job[r] >= 0)
        {
            var job = staff[people.Job[r]]!;
            if (!bad) job.ArrivalsToday++;
            job.CommuteSumToday += counted;
            job.CommuteCountToday++;
            report(new Commuted(people.Job[r], counted));
        }
        if (people.Home[r] >= 0 && staff[people.Home[r]] is { } home)
        {
            home.CommuteSumToday += counted;
            home.CommuteCountToday++;
        }
        people.FailDays[r] = bad ? (byte)(people.FailDays[r] + 1) : (byte)0;
        if (people.FailDays[r] >= ResidentSpecs.FailsToQuit) Quit(r);
    }

    // ---- shopping ----

    /// <summary>At midnight: decides who goes shopping today and when. After loading a save, only from the current minute on.</summary>
    public void PlanShopping(int fromMinute = 0)
    {
        for (var r = 0; r < people.Capacity; r++)
        {
            if (!people.Alive[r] || people.Home[r] < 0) continue;
            var works = people.Job[r] != Residents.None;
            if (rng.NextDouble() >= (works ? ResidentSpecs.WorkerShopChance : ResidentSpecs.HomebodyShopChance)) continue;
            int from = works ? people.HomeMinute[r] + ResidentSpecs.RestMinutes : Shared.ShopFromMinute, to = works ? Shared.ShopToMinute : ResidentSpecs.HomebodyToMinute;
            if (from >= to) continue;
            var minute = rng.Next(from, to);
            if (minute >= fromMinute) _shop[minute].Add(r);
        }
    }

    /// <summary>Whoever planned to go shopping this minute, or has been in a shop for long enough, sets out, one after the other.</summary>
    public void ShoppingMinute(int minute)
    {
        var shop = _shop[minute];
        foreach (var r in shop)
        {
            if (!people.Alive[r] || people.Home[r] < 0) continue;
            if (people.State[r] == ResidentState.Shop) LeaveMall(r);
            else if (people.State[r] == ResidentState.Home) report(new WantsToShop(r, people.Home[r], Residents.CarFree(r)));
            // late home from work: later, then
            else if (people.State[r] is ResidentState.Work or ResidentState.ToHome && minute + ResidentSpecs.RetryMinutes < Shared.ShopToMinute)
                _shop[minute + ResidentSpecs.RetryMinutes].Add(r);
        }
        shop.Clear();
    }

    /// <summary>Answers <see cref="WantsToShop"/>: off to this mall, or not at all today when it is -1.</summary>
    public void GoShopping(int resident, int mall)
    {
        if (mall < 0) return;
        people.ShopAt[resident] = mall;
        SetOut(resident, ResidentState.ToShop, people.Home[resident], mall, VehicleKinds.Car);
    }

    /// <summary>Answers <see cref="ReachedMall"/>: there is something to buy.</summary>
    public void StayAtMall(int resident)
    {
        people.State[resident] = ResidentState.Shop;
        _shop[(clock.MinuteOfDay + ResidentSpecs.ShopStayMinutes) % MinutesPerDay].Add(resident);
    }

    /// <summary>Home again; the answer to <see cref="ReachedMall"/> when there is nothing to buy.</summary>
    public void LeaveMall(int resident) => SetOut(resident, ResidentState.FromShop, people.ShopAt[resident], people.Home[resident], VehicleKinds.Car);

    /// <summary>A demolished mall: its number may go to another building, which is no business of the people still on their way.</summary>
    public void ForgetMall(int id)
    {
        for (var r = 0; r < people.Capacity; r++)
            if (people.ShopAt[r] == id) people.ShopAt[r] = Residents.None;
    }

    // ---- midnight ----

    /// <summary>The building's day so far.</summary>
    public WorkDay Today(int id)
    {
        var s = staff[id]!;
        return new(s.DueToday, s.ArrivalsToday, s.CommuteSumToday, s.CommuteCountToday);
    }

    /// <summary>Ends the building's day: what it came to, and the next one starts from nothing.</summary>
    public WorkDay Close(int id)
    {
        var day = Today(id);
        var s = staff[id]!;
        (s.DueToday, s.ArrivalsToday, s.CommuteSumToday, s.CommuteCountToday) = (0, 0, 0, 0);
        return day;
    }

    /// <summary>Another midnight without a job: whoever has had enough of it leaves the city.</summary>
    public void JoblessLeave()
    {
        for (var r = 0; r < people.Capacity; r++)
        {
            if (!people.Alive[r] || people.Home[r] < 0) continue;
            if (people.Worker[r] && people.Job[r] == Residents.None && ++people.UnemployedDays[r] >= ResidentSpecs.JoblessDays) Remove(r);
        }
    }
}
