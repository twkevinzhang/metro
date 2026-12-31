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
            if (people.State[r] != ResidentState.Home || IsSick(r)) continue;
            if (people.Job[r] >= 0 && !buildings.HasUtilities(people.Job[r])) StandsIdle(r);
            else SetOut(r, ResidentState.ToWork, people.Home[r], people.Job[r], CarOf(r));
        }
        foreach (var r in _departHome[minute])
        {
            if (!people.Alive[r] || people.HomeMinute[r] != minute || people.State[r] != ResidentState.Work) continue;
            if (_afterWork.Remove(people.Token(r), out var mall) && people.Job[r] >= 0 && people.WorkRide[r] != ShopMode.ParkRide)
            {
                report(new WantsToShopAfterWork(r, people.Job[r], mall));
                if (people.State[r] != ResidentState.Work) continue;
            }
            SetOut(r, ResidentState.ToHome, people.Job[r], people.Home[r], CarOf(r));
        }
    }

    /// <summary>Without power or water nobody works there today, so they need not go. After too many such days in a row they give up the job.</summary>
    private void StandsIdle(int r)
    {
        if (people.Home[r] >= 0) staff[people.Home[r]]!.IdleToday++;
        people.LooksAround[r] = true;
        if (++people.FailDays[r] >= ResidentSpecs.FailsToQuit) Quit(r);
    }

    /// <summary>Whether somebody stays in bed today: people take turns, as many at a time as their home makes sick.</summary>
    public bool IsSick(int r) =>
        people.Home[r] >= 0 && people.Job[r] != Residents.None && staff[people.Home[r]] is { SickShare: > 0 and var share } && Turns.Falls(Turns.Third(r), share, clock.Day);

    private byte CarOf(int r) => people.Home[r] == Residents.Outside ? VehicleKinds.Commuter : VehicleKinds.Car;

    /// <summary>The trip may be over before this returns, so the state has to say by now what it is.</summary>
    private void SetOut(int r, ResidentState on, int from, int to, byte kind)
    {
        people.State[r] = on;
        report(Trip(r, from, to, kind, commute: on is ResidentState.ToWork or ResidentState.ToHome));
    }

    private SetsOut Trip(int r, int from, int to, byte kind, bool commute) =>
        new(r, people.Token(r), from, to, kind, commute, Residents.CarFree(r), commute ? people.LastDrive[r] * 60 / (float)SimClock.CalendarPerPhysics : 0,
            commute && people.WorkRide[r] == ShopMode.ParkRide ? people.LastCommute[r] * 60 / (float)SimClock.CalendarPerPhysics : 0);

    /// <summary>The trip that somebody who has a job would set out on in the morning.</summary>
    public SetsOut TripToWork(int r) => Trip(r, people.Home[r], people.Job[r], CarOf(r), commute: true);

    // ---- how they travel ----

    /// <summary>They found no way out of the door: nobody drove, so there is nothing to remember.</summary>
    public void NoWayOut(int r) => people.Drives[r] = false;

    /// <param name="road">False when they would drive but no road leads there.</param>
    public void GoesByCar(int r, bool road)
    {
        people.Ride[r] = ShopMode.Car;
        people.Drives[r] = road;
    }

    /// <summary>To be told before the ride or the walk begins: it may be over, or given up for a car, the moment it does.</summary>
    public void GoesWithoutCar(int r, ShopMode mode) => people.Ride[r] = mode;

    /// <summary>To be told once the ride or the walk has begun. A drive remembered from an earlier commute fades a little.</summary>
    public void SetOff(int r, bool commute)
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

    /// <summary>The building somebody is on the way to that is not their home, or a number below 0.</summary>
    public int BoundFor(int token) => token >= 0 && people.TryResolve(token, out var r) ? people.State[r] switch
    {
        ResidentState.ToWork => people.Job[r],
        ResidentState.ToShop => people.ShopAt[r],
        ResidentState.ToPark => people.ParkAt[r],
        _ => Residents.None,
    } : Residents.None;

    public bool IsOnTheWayToWork(int token) => people.TryResolve(token, out var r) && people.State[r] == ResidentState.ToWork;

    /// <summary>Whether somebody is on the way to work who leaves the car at a car park and rides on from there.</summary>
    public bool ParksAndRides(int token) => IsOnTheWayToWork(token) && people.TryResolve(token, out var r) && people.Ride[r] == ShopMode.ParkRide;

    /// <summary>Somebody who set out for work is at home after all, as there was no way to get there: a day missed, and no way back in the evening.</summary>
    public void StaysHome(int token) => GivesUp(token, ResidentState.Home);

    /// <summary>The same for somebody who is on the way already, and has to drive home first.</summary>
    public void TurnsBack(int token) => GivesUp(token, ResidentState.ToHome);

    private void GivesUp(int token, ResidentState now)
    {
        if (!people.TryResolve(token, out var r) || people.State[r] != ResidentState.ToWork) return;
        people.State[r] = now;
        (people.Ride[r], people.Drives[r]) = (ShopMode.Car, false);
        people.LastCommute[r] = Shared.CommuteFailMinutes;
        people.LooksAround[r] = true;
        CountCommute(r, Shared.CommuteFailMinutes, bad: true);
    }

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
                // however late: whoever got there came by something
                if (!failed && people.Job[r] >= 0)
                {
                    staff[people.Job[r]]!.CameBy[(int)people.Ride[r]]++;
                    people.WorkRide[r] = people.Ride[r];
                }
                CountCommute(r, minutes, failed || minutes > Shared.CommuteFailMinutes);
                break;
            case ResidentState.ToHome:
                BackFromWork(r);
                break;
            case ResidentState.ToShop when failed:
                people.State[r] = ResidentState.Home;
                report(new MissedMall(r, people.ShopAt[r], people.Ride[r]));
                if (people.Home[r] == Residents.Outside) BackFromWork(r);
                break;
            case ResidentState.ToShop:
                report(new ReachedMall(r, people.ShopAt[r], people.Ride[r]));
                break;
            case ResidentState.FromShop when people.Home[r] == Residents.Outside:
                BackFromWork(r);
                break;
            case ResidentState.FromShop:
                people.State[r] = ResidentState.Home;
                break;
            case ResidentState.ToPark when failed:
                people.State[r] = ResidentState.Home;
                break;
            case ResidentState.ToPark:
                report(new ReachedPark(r, people.ParkAt[r]));
                break;
            case ResidentState.FromPark:
                people.State[r] = ResidentState.Home;
                break;
        }
    }

    /// <summary>Somebody is home after work, those from outside maybe by way of a mall.</summary>
    private void BackFromWork(int r)
    {
        people.State[r] = ResidentState.Home;
        if (people.Home[r] == Residents.Outside && people.Job[r] == Residents.None) Remove(r);
        else people.LooksAround[r] = people.LastCommute[r] > ResidentSpecs.LongCommute || r % ResidentSpecs.DaysBetweenLooks == clock.Day % ResidentSpecs.DaysBetweenLooks;
    }

    /// <summary>A trip in counts at the workplace and at home. After too many bad ones in a row the job is given up.</summary>
    private void CountCommute(int r, float minutes, bool bad)
    {
        var counted = Math.Min(minutes, Shared.CommuteFailMinutes);
        report(new WentToWork(r, people.Home[r], people.Job[r], people.Ride[r], bad));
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

    /// <summary>Who did not get to the shops yesterday before they closed, and the mall they were going to.</summary>
    private readonly Dictionary<int, int> _late = [];
    /// <summary>Who lives outside and means to go shopping after work today, by token, and at which mall.</summary>
    private readonly Dictionary<int, int> _afterWork = [];
    /// <summary>The night market as of the last midnight, or <see cref="Residents.None"/>.</summary>
    private int _nightMarket = Residents.None;

    /// <summary>Whether it is somebody's turn to go to the night market: once a week, on another day each week.</summary>
    private static bool NightTurn(int r, int day) => (r + (long)day + day / ResidentSpecs.NightTurnDays) % ResidentSpecs.NightTurnDays == 0;

    /// <summary>
    /// At midnight: decides who goes shopping today, to which mall and when. Nobody goes more than once a day; day by day everybody takes turns with the malls in reach, the near ones coming up more often.
    /// Whoever works here and lives outside takes turns in the same way, going by the way from work, and shops before going home.
    /// After loading a save, only from the current minute on.
    /// </summary>
    /// <param name="nearness">For a home or a workplace and whether its people have no car: how near each of the malls is, 1 = next door, 0 = out of reach.</param>
    /// <param name="nightMarket">Open tonight, or <see cref="Residents.None"/>. Whoever's turn it is goes there and nowhere else today.</param>
    /// <param name="near">Whether the night market is near enough to a home, like <paramref name="nearness"/>.</param>
    public void PlanShopping(IReadOnlyList<int> malls, Func<int, bool, float[]> nearness, int fromMinute = 0, int nightMarket = Residents.None, Func<int, bool, bool>? near = null)
    {
        _nightMarket = nightMarket;
        var day = clock.Day;
        _shopsToday.Clear();
        _afterWork.Clear();
        for (var r = 0; r < people.Capacity; r++)
        {
            if (!people.Alive[r]) continue;
            if (people.Home[r] == Residents.Outside)
            {
                // whoever left the car at a car park on the way in goes straight back to it
                if (people.Job[r] >= 0 && people.HomeMinute[r] >= fromMinute && people.WorkRide[r] != ShopMode.ParkRide
                    && MallOfTheDay(r, people.Job[r], carFree: people.WorkRide[r] is not (null or ShopMode.Car)) is >= 0 and var onTheWay) _afterWork[people.Token(r)] = onTheWay;
                continue;
            }
            if (people.Home[r] < 0) continue;
            if (nightMarket != Residents.None && NightTurn(r, day) && near!(people.Home[r], Residents.CarFree(r)) && PlanNight(r, day, fromMinute)) continue;
            if (_late.TryGetValue(r, out var missed))
            {
                Plan(r, missed, day, fromMinute);
                continue;
            }
            if (MallOfTheDay(r, people.Home[r], Residents.CarFree(r)) is >= 0 and var mall) Plan(r, mall, day, fromMinute);
        }
        _late.Clear();

        // the mall whose turn it is, or -1 when it is not their day
        int MallOfTheDay(int r, int from, bool carFree)
        {
            var near = nearness(from, carFree);
            double all = 0;
            for (var m = 0; m < near.Length; m++) all += Near(m);
            var often = Math.Min(1, all * (people.Job[r] != Residents.None ? Shared.WorkerShopRate : Shared.HomebodyShopRate));
            if (often <= 0 || !Turns.Falls(Turns.Of(r), often, day)) return -1;
            var turn = Turns.Other(TurnOf(r, day)) * all;
            var i = 0;
            while (i < near.Length - 1 && (turn -= Near(i)) >= 0) i++;
            while (Near(i) <= 0) i--; // rounding took it past the last one in reach
            return malls[i];

            // nobody goes shopping where they work
            float Near(int m) => malls[m] == from ? 0 : near[m];
        }
    }

    public static long TurnOf(int r, int day) => r + day * 7919L;

    private void Plan(int r, int mall, int day, int fromMinute)
    {
        var works = people.Job[r] != Residents.None;
        int from = works ? people.HomeMinute[r] + ResidentSpecs.RestMinutes : Shared.ShopFromMinute, to = works ? Shared.ShopToMinute : ResidentSpecs.HomebodyToMinute;
        if (from >= to) return;
        var minute = BusyMinute(from, to, clock.Weekday, Turns.Third(TurnOf(r, day)));
        _shopsToday.Add(r);
        if (minute >= fromMinute) _shop[minute].Add((r, mall));
    }

    /// <returns>False when they are home from work too late for it: then it is a day like any other.</returns>
    private bool PlanNight(int r, int day, int fromMinute)
    {
        var from = people.Job[r] != Residents.None ? Math.Max(ResidentSpecs.NightFromMinute, people.HomeMinute[r] + ResidentSpecs.RestMinutes) : ResidentSpecs.NightFromMinute;
        if (from >= ResidentSpecs.NightToMinute) return false;
        var minute = from + (int)(Turns.Third(TurnOf(r, day)) * (ResidentSpecs.NightToMinute - from));
        _shopsToday.Add(r);
        if (minute >= fromMinute) _shop[minute].Add((r, _nightMarket));
        return true;
    }

    /// <summary>The minute by which this share of the people between two minutes has set out, going by <see cref="ResidentSpecs.ShopHours"/>.</summary>
    public static int BusyMinute(int from, int to, int weekday, double share)
    {
        var hours = ResidentSpecs.ShopHours[weekday];
        int HourOf(int minute) => (minute - Shared.ShopFromMinute) / 60;
        int EndOf(int minute) => Math.Min(to, Shared.ShopFromMinute + (HourOf(minute) + 1) * 60);
        long all = 0;
        for (var m = from; m < to; m = EndOf(m)) all += (long)hours[HourOf(m)] * (EndOf(m) - m);
        var left = share * all;
        for (var m = from; m < to; m = EndOf(m))
        {
            var busy = hours[HourOf(m)];
            var hour = (long)busy * (EndOf(m) - m);
            if (left >= hour)
            {
                left -= hour;
                continue;
            }
            while ((left -= busy) >= 0) m++;
            return m;
        }
        return to - 1;
    }

    /// <summary>Whoever planned to go shopping this minute, or has been in a shop for long enough, sets out, one after the other.</summary>
    public void ShoppingMinute(int minute)
    {
        var shop = _shop[minute];
        foreach (var (r, mall) in shop)
        {
            if (!people.Alive[r] || people.Home[r] < 0 && mall != Residents.None) continue;
            if (mall == Residents.None)
            {
                if (people.State[r] == ResidentState.Shop) LeaveMall(r);
            }
            else if (IsSick(r)) continue;
            else if (people.State[r] == ResidentState.Home) report(new WantsToShop(r, people.Home[r], mall, Residents.CarFree(r)));
            else if (mall == _nightMarket)
            {
                // still at work or out: later, or not at all this week
                if (minute + ResidentSpecs.RetryMinutes < ResidentSpecs.NightToMinute) _shop[minute + ResidentSpecs.RetryMinutes].Add((r, mall));
            }
            // still at work: later, then, or tomorrow
            else if (minute + ResidentSpecs.RetryMinutes < Shared.ShopToMinute) _shop[minute + ResidentSpecs.RetryMinutes].Add((r, mall));
            else _late[r] = mall;
        }
        shop.Clear();
    }

    /// <summary>Answers <see cref="WantsToShop"/> and <see cref="WantsToShopAfterWork"/>: off to this mall, or not at all today when it is -1.</summary>
    public void GoShopping(int resident, int mall)
    {
        if (mall < 0) return;
        people.ShopAt[resident] = mall;
        SetOut(resident, ResidentState.ToShop, people.Home[resident] == Residents.Outside ? people.Job[resident] : people.Home[resident], mall, CarOf(resident));
    }

    /// <summary>Somebody on the way to a mall has their car, but there is no space for it there any more: they drive home.</summary>
    public void TurnsBackFromMall(int token)
    {
        if (!people.TryResolve(token, out var r) || people.State[r] != ResidentState.ToShop) return;
        people.State[r] = ResidentState.FromShop;
        report(new MissedMall(r, people.ShopAt[r], people.Ride[r]));
    }

    /// <summary>Answers <see cref="ReachedMall"/>: there is something to buy, or they are let in to the night market.</summary>
    public void StayAtMall(int resident, int minutes = ResidentSpecs.ShopStayMinutes)
    {
        people.State[resident] = ResidentState.Shop;
        WentOut(resident);
        _shop[(clock.MinuteOfDay + minutes) % MinutesPerDay].Add((resident, Residents.None));
    }

    /// <summary>Home again; the answer to <see cref="ReachedMall"/> when there is nothing to buy.</summary>
    public void LeaveMall(int resident) => SetOut(resident, ResidentState.FromShop, people.ShopAt[resident], people.Home[resident], CarOf(resident));

    /// <summary>How many are in a mall or the night market right now.</summary>
    public int ShoppersIn(int mall)
    {
        var n = 0;
        for (var r = 0; r < people.Capacity; r++)
            if (people.Alive[r] && people.State[r] == ResidentState.Shop && people.ShopAt[r] == mall) n++;
        return n;
    }

    /// <summary>It has closed all of a sudden: everybody in there goes home.</summary>
    public void LeaveMalls(int mall)
    {
        for (var r = 0; r < people.Capacity; r++)
            if (people.Alive[r] && people.State[r] == ResidentState.Shop && people.ShopAt[r] == mall) LeaveMall(r);
    }

    /// <summary>A demolished mall: its number may go to another building, which is no business of the people still on their way.</summary>
    public void ForgetMall(int id)
    {
        for (var r = 0; r < people.Capacity; r++)
            if (people.ShopAt[r] == id) people.ShopAt[r] = Residents.None;
    }

    // ---- outings ----

    /// <summary>Who has plans to go shopping today: they do not go on an outing as well.</summary>
    private readonly HashSet<int> _shopsToday = [];
    /// <summary>The same for outings: when, and to which park.</summary>
    private readonly Dictionary<int, (int Minute, int Park)> _outToday = [];

    /// <summary>Whether somebody has plans to go to a mall today.</summary>
    public bool ShopsToday(int r) => _shopsToday.Contains(r);
    /// <summary>Everybody whose turn it is to go to a park today, whether or not they have been.</summary>
    public IReadOnlyDictionary<int, (int Minute, int Park)> OutingsToday => _outToday;

    /// <summary>By minute of the day: who sets out for which park, or with <see cref="Residents.None"/> has been in one for long enough.</summary>
    private readonly List<(int Resident, int Park)>[] _outing = NewBuckets<(int, int)>();

    /// <summary>
    /// At the midnight of a weekend day, after <see cref="PlanShopping"/>: decides who goes on an outing today, to which park and when. Everybody goes on one of the
    /// two days, the other one the week after; week by week they take turns with the parks in reach, the near ones coming up more often. Whoever goes shopping today stays in.
    /// After loading a save, only from the current minute on.
    /// </summary>
    /// <param name="nearness">For a home and whether its people have no car: how near each of the parks is, 1 = next door, 0 = out of reach.</param>
    public void PlanOutings(IReadOnlyList<int> parks, Func<int, bool, float[]> nearness, int fromMinute = 0)
    {
        _outToday.Clear();
        if (clock.Weekday < ResidentSpecs.WeekendFrom || parks.Count == 0) return;
        int day = clock.Day, week = day / 7;
        for (var r = 0; r < people.Capacity; r++)
        {
            if (!people.Alive[r] || people.Home[r] < 0 || _shopsToday.Contains(r)) continue;
            if ((r + week) % 2 != clock.Weekday - ResidentSpecs.WeekendFrom) continue;
            var near = nearness(people.Home[r], Residents.CarFree(r));
            double all = 0;
            foreach (var n in near) all += n;
            if (all <= 0) continue;
            var turn = Turns.Other(r + week * 7919L) * all;
            var i = 0;
            while (i < near.Length - 1 && (turn -= near[i]) >= 0) i++;
            while (near[i] <= 0) i--; // rounding took it past the last one in reach
            var from = people.Job[r] != Residents.None ? Math.Max(people.HomeMinute[r] + ResidentSpecs.RestMinutes, ResidentSpecs.OutingFromMinute) : ResidentSpecs.OutingFromMinute;
            if (from >= ResidentSpecs.OutingToMinute) continue;
            var minute = BusyMinute(from, ResidentSpecs.OutingToMinute, clock.Weekday, Turns.Third(TurnOf(r, day)));
            _outToday[r] = (minute, parks[i]);
            if (minute >= fromMinute) _outing[minute].Add((r, parks[i]));
        }
    }

    /// <summary>Whoever planned an outing for this minute, or has been in a park for long enough, sets out, one after the other.</summary>
    public void OutingMinute(int minute)
    {
        var outing = _outing[minute];
        foreach (var (r, park) in outing)
        {
            if (!people.Alive[r] || people.Home[r] < 0) continue;
            if (park == Residents.None)
            {
                if (people.State[r] == ResidentState.Park) LeavePark(r);
            }
            else if (IsSick(r)) continue;
            else if (people.State[r] == ResidentState.Home) report(new WantsToVisit(r, people.Home[r], park, Residents.CarFree(r)));
            // still at work: later, then, or not at all this week
            else if (minute + ResidentSpecs.RetryMinutes < ResidentSpecs.OutingToMinute) _outing[minute + ResidentSpecs.RetryMinutes].Add((r, park));
        }
        outing.Clear();
    }

    /// <summary>Answers <see cref="WantsToVisit"/>: off to this park, or not at all today when it is -1.</summary>
    public void GoToPark(int resident, int park)
    {
        if (park < 0) return;
        people.ParkAt[resident] = park;
        SetOut(resident, ResidentState.ToPark, people.Home[resident], park, VehicleKinds.Visitor);
    }

    /// <summary>Answers <see cref="ReachedPark"/>: they were let in.</summary>
    public void StayAtPark(int resident)
    {
        people.State[resident] = ResidentState.Park;
        WentOut(resident);
        _outing[(clock.MinuteOfDay + ResidentSpecs.ParkStayMinutes) % MinutesPerDay].Add((resident, Residents.None));
    }

    /// <summary>Home again; the answer to <see cref="ReachedPark"/> when the park is full or gone.</summary>
    public void LeavePark(int resident)
    {
        if (people.State[resident] == ResidentState.Park) report(new LeftPark(people.ParkAt[resident]));
        SetOut(resident, ResidentState.FromPark, people.ParkAt[resident], people.Home[resident], VehicleKinds.Visitor);
    }

    /// <summary>A demolished park: its number may go to another building, which is no business of the people still on their way.</summary>
    public void ForgetPark(int id)
    {
        for (var r = 0; r < people.Capacity; r++)
            if (people.ParkAt[r] == id) people.ParkAt[r] = Residents.None;
    }

    /// <summary>Somebody got to a mall or a park today, or strolled into the park next door.</summary>
    public void WentOut(int resident) => people.OutToday[resident] = true;

    /// <summary>At midnight: how many of each home's people got out today, by building number. Tomorrow starts from nothing.</summary>
    public void CountOutings(ref int[] wentOut)
    {
        if (wentOut.Length < buildings.Count) wentOut = new int[buildings.Count];
        Array.Clear(wentOut);
        for (var r = 0; r < people.Capacity; r++)
        {
            if (!people.OutToday[r]) continue;
            people.OutToday[r] = false;
            if (people.Alive[r] && people.Home[r] >= 0) wentOut[people.Home[r]]++;
        }
    }

    // ---- midnight ----

    /// <summary>Per building number: the share of those who live there and want to work that have a job; 1 when nobody does.</summary>
    public void ShareAtWork(ref float[] atWork)
    {
        if (atWork.Length < buildings.Count) atWork = new float[buildings.Count];
        Span<int> workers = new int[buildings.Count], jobless = new int[buildings.Count];
        for (var r = 0; r < people.Capacity; r++)
        {
            if (!people.Alive[r] || people.Home[r] < 0 || !people.Worker[r]) continue;
            workers[people.Home[r]]++;
            if (people.Job[r] == Residents.None) jobless[people.Home[r]]++;
        }
        for (var id = 0; id < workers.Length; id++) atWork[id] = workers[id] > 0 ? 1 - jobless[id] / (float)workers[id] : 1;
    }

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
        s.IdleToday = 0;
        (s.CameBy, s.CameByYesterday) = (s.CameByYesterday, s.CameBy);
        Array.Clear(s.CameBy);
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
