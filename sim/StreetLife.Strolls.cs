namespace OpenCity.Sim;

/// <summary>Who strolls to the corner shop or to a park nearby today, and when.</summary>
public sealed partial class StreetLife
{
    /// <summary>Minutes spent in a corner shop, and in a park.</summary>
    private const int ShopMinutes = 10, ParkMinutes = 60;
    /// <summary>When people walk to a park on a working day.</summary>
    private const int ParkFrom = 8 * 60, ParkTo = 20 * 60;
    /// <summary>No stroll takes longer than this many minutes: those begun earlier need not be looked for.</summary>
    private const int Longest = 150;
    private const double PerMinute = 60 / SimClock.CalendarPerPhysics;

    private readonly List<(int Resident, int Target)>[] _begins = [.. Enumerable.Range(0, 1440).Select(_ => new List<(int, int)>())];
    private int _planned = -1, _minute;

    private void Stroll(SimWorld w, double now, bool fresh)
    {
        var minute = w.Clock.MinuteOfDay;
        if (_planned != w.Clock.Day)
        {
            Plan(w);
            _planned = w.Clock.Day;
            _minute = fresh ? Math.Max(-1, minute - Longest) : -1;
        }
        if (_minute >= minute) return;
        var midnight = now - w.Clock.CalendarSeconds % 86400 / SimClock.CalendarPerPhysics;
        while (_minute < minute)
        {
            _minute++;
            foreach (var (r, target) in _begins[_minute]) SetOut(w, r, target, midnight + (_minute + Turns.Of(r)) * PerMinute);
        }
    }

    private void SetOut(SimWorld w, int r, int target, double at)
    {
        if (!w.People.Alive[r] || w.People.State[r] != ResidentState.Home || w.Life.IsSick(r)) return;
        var home = w.People.Home[r];
        if (w.NearestDoors(w.DoorsOf(home), w.DoorsOf(target)) is not ({ Cell: >= 0 } door, { Cell: >= 0 } there)) return;
        var park = Specs.IsPark(w.Buildings[target]!.Kind);
        if (!park && !ShopRules.IsOpen(w.View, target)) return;
        var p = new Walker { Token = w.People.Token(r), Resident = r, From = door, To = there, Target = target, Home = home, Stay = (park ? ParkMinutes : ShopMinutes) * PerMinute, Left = at };
        // until the way is known
        p.Due = at + (Cells(p) + 1) * Grid.CellMeters / Pace;
        _strollers.Add(p);
    }

    /// <summary>Whether a stroll is over, or cut short: the city sent them somewhere, or the home or the place they went to is no more.</summary>
    private bool Gone(SimWorld w, Walker p)
    {
        if (p.Lost || !w.People.TryResolve(p.Token, out var r) || w.People.State[r] != ResidentState.Home || w.People.Home[r] != p.Home) return true;
        if (!HasDoor(w, p.Home, p.From) || !p.Back && !HasDoor(w, p.Target, p.To)) return true;
        // one whose way was never looked for may be out for as long as the farthest there is takes
        return p.Path is null ? _now >= p.Left + p.Stay + 2 * Farthest(p) / Pace : p.Back && _now >= p.Due;
    }

    /// <summary>Cells between the two doors that are nearest to each other.</summary>
    private static int Apart(Doorway[] a, Doorway[] b)
    {
        var least = int.MaxValue;
        foreach (var x in a)
        foreach (var y in b) least = Math.Min(least, Grid.FromIndex(x.Cell).ManhattanTo(Grid.FromIndex(y.Cell)));
        return least;
    }

    /// <summary>
    /// Everybody gets out once a day at most: to a mall or on an outing if the city says so, else to a park, as many as the parks count,
    /// else to the nearest corner shop there is.
    /// </summary>
    private void Plan(SimWorld w)
    {
        foreach (var b in _begins) b.Clear();
        var (day, weekday, people) = (w.Clock.Day, w.Clock.Weekday, w.People);
        foreach (var (r, (minute, park)) in w.Life.OutingsToday)
            // the others travel there, and the city sees to that
            if (people.Alive[r] && Home(r) is { } home && w.Buildings[park] is { } lot && !w.HoldsEvent(park) && Sim.Reach.Covers(lot.Cell, lot.Size, home.Cell, Specs.ParkRadius(lot.Kind)))
                _begins[minute].Add((r, park));

        List<Building> shops = [], parks = [];
        foreach (var b in w.Buildings)
        {
            if (b is not { AccessCell: >= 0 }) continue;
            if (b.IsCornerShop && ShopRules.IsOpen(w.View, b.Id)) shops.Add(b);
            else if (weekday < ResidentSpecs.WeekendFrom && Specs.IsPark(b.Kind) && !w.HoldsEvent(b.Id)) parks.Add(b);
        }
        var shopOf = new int[w.Buildings.Count];
        var parksOf = new List<Building>?[w.Buildings.Count];
        foreach (var b in w.Buildings)
        {
            if (b is null) continue;
            shopOf[b.Id] = -1;
            if (b is not { Zone: ZoneType.Residential, Abandoned: false, AccessCell: >= 0 }) continue;
            var nearest = int.MaxValue;
            foreach (var s in shops)
                if (Sim.Reach.Covers(s.Cell, s.Size, b.Cell, ShopSpecs.CornerShopRadius) && Apart(s.Doors, b.Doors) is var far && far < nearest)
                    (nearest, shopOf[b.Id]) = (far, s.Id);
            foreach (var p in parks)
                if (Sim.Reach.Covers(p.Cell, p.Size, b.Cell, Specs.ParkRadius(p.Kind))) (parksOf[b.Id] ??= []).Add(p);
        }

        // the parks count a share of all who live around; it is made up by those with time to go
        var free = new int[w.Buildings.Count];
        for (var r = 0; r < people.Capacity; r++)
            if (Home(r) is { } home && parksOf[home.Id] is not null && ParkTime(r) is not null) free[home.Id]++;
        for (var r = 0; r < people.Capacity; r++)
        {
            if (Home(r) is not { } home || w.Life.ShopsToday(r) || w.Life.OutingsToday.ContainsKey(r)) continue;
            var turn = ResidentLife.TurnOf(r, day);
            if (parksOf[home.Id] is { } near && ParkTime(r) is { } from)
            {
                var going = near.Sum(p => CivicSpecs.WalkInPermille(p.Kind)) / 1000.0 * home.Occupants / free[home.Id];
                if (Turns.Of(turn) is var place && place < going)
                {
                    _begins[from + (int)((ParkTo - from) * Turns.Third(turn))].Add((r, near[(int)(place / going * near.Count)].Id));
                    continue;
                }
            }
            if (shopOf[home.Id] < 0) continue;
            var works = people.Job[r] != Residents.None;
            int start = works ? Math.Max(Shared.ShopFromMinute, people.HomeMinute[r] + ResidentSpecs.RestMinutes) : Shared.ShopFromMinute, end = works ? Shared.ShopToMinute : ResidentSpecs.HomebodyToMinute;
            if (start < end) _begins[ResidentLife.BusyMinute(start, end, weekday, Turns.Third(turn))].Add((r, shopOf[home.Id]));
        }

        Building? Home(int r) => people.Alive[r] && people.Home[r] >= 0 ? w.Buildings[people.Home[r]] : null;
        // after work, or at any time of the day
        int? ParkTime(int r)
        {
            if (w.Life.ShopsToday(r)) return null;
            var from = people.Job[r] != Residents.None ? Math.Max(ParkFrom, people.HomeMinute[r] + ResidentSpecs.RestMinutes) : ParkFrom;
            return from < ParkTo ? from : null;
        }
    }
}
