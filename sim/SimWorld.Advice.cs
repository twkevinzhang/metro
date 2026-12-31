namespace OpenCity.Sim;

/// <summary>Who has something to say about a field of the city.</summary>
public enum Adviser : byte { Homes, Shops, Industry, Roads, Power, Water, Sewage, Garbage, Education, Parks, Police, Fire, Health, Metro, Bus, Events, Parking }

public enum AdviceGrade : byte { Fine, Trouble, Awful }

/// <summary>What an adviser goes by; <see cref="None"/> while there is nothing to go by yet.</summary>
public enum AdviceFact : byte { None, Happiness, Protest, CutProtest, Leaving, Commute, Cut, Piles, OutOfReach, StayedIn, Burning, NoLine, Broken, Load, Missed, NoDepot, NoSpaces, NoSpacesNoRoom, Parked, Jam, Late, NoMalls, Outsiders, Unschooled, Stretched, NoPoint, FullPoint }

/// <summary>What the traffic officer would do about the roads. OnlyDoor: everybody from outside comes in through one set of lights on the highway.</summary>
public enum RoadTip : byte { None, OnlyDoor, Interchange, AnotherDoor, Widen, Transit, WidenOrBuses, Buses }

/// <param name="Value">The figure behind it: a share from 0 to 1, minutes for commutes, a count for fires, broken lines, missing spaces and jammed cells of road, dollars lost by a coach terminal, people without schooling, stations missing. Below 0 while there is no figure yet.</param>
public readonly record struct Advice(AdviceGrade Grade, AdviceFact Fact, float Value, RoadTip Tip = RoadTip.None);

/// <summary>How each field of the city is doing, in the eyes of the one who looks after it.</summary>
public sealed partial class SimWorld
{
    private static AdviceGrade Over(float value, float trouble, float awful) => value > awful ? AdviceGrade.Awful : value > trouble ? AdviceGrade.Trouble : AdviceGrade.Fine;

    private const float LongCommute = 25, EndlessCommute = 35, FullLoad = 0.95f;

    public Advice AdviceFrom(Adviser who)
    {
        switch (who)
        {
            case Adviser.Homes:
                if (CityHappiness is not { } happy) return default;
                if (ProtestNow is not null) return new(AdviceGrade.Awful, TooManyCut ? AdviceFact.CutProtest : AdviceFact.Protest, happy);
                return new(happy < Happiness.StartsBelow ? AdviceGrade.Awful : happy < Happiness.EndsAt ? AdviceGrade.Trouble : AdviceGrade.Fine, AdviceFact.Happiness, happy);
            case Adviser.Shops:
                return Share(AdviceFact.Leaving, b => b.Zone == ZoneType.Commercial, b => b.Abandoned || b.BadDays > 0, 0.1f, 0.3f);
            case Adviser.Industry:
                return Share(AdviceFact.Leaving, b => b.Zone == ZoneType.Industrial, b => b.Abandoned || b.BadDays > 0, 0.1f, 0.3f);
            case Adviser.Roads:
                return AdviceOnRoads();
            case Adviser.Power:
                return Share(AdviceFact.Cut, b => !b.Abandoned, b => !b.Powered, 0, 0.1f);
            case Adviser.Water:
                return Share(AdviceFact.Cut, b => !b.Abandoned, b => !b.Watered, 0, 0.1f);
            case Adviser.Sewage:
                return Share(AdviceFact.Cut, b => !b.Abandoned, b => !b.Sewered, 0, 0.1f);
            case Adviser.Garbage:
            {
                var piles = Share(AdviceFact.Piles, b => !b.Abandoned, b => b.TrashPile, 0.05f, 0.2f);
                // no truck and no depot help where only a walkway leads
                return piles.Grade != AdviceGrade.Fine && Unserved(ServiceTrouble.NoPoint) is > 0 and var without && without * 2 > Buildings.Count(b => b is { Abandoned: false, TrashPile: true })
                    ? piles with { Fact = AdviceFact.NoPoint, Value = without } : piles;
            }
            case Adviser.Education:
                return Reach(BuildingKind.ElementarySchool, CivicSpecs.SchoolsFromPopulation);
            case Adviser.Parks:
                // a village does not mind yet
                return NeedsServices ? new(Over(1 - OutShare, 0.2f, 0.5f), AdviceFact.StayedIn, 1 - OutShare) : default;
            case Adviser.Police:
            {
                var reach = Reach(BuildingKind.PoliceStation, CivicSpecs.ServicesFromPopulation);
                // with stations everywhere it is no longer a matter of more of them
                if (reach.Grade != AdviceGrade.Fine || !NeedsServices || CrimeRate <= HighCrime || Unschooled < ManyUnschooled) return reach;
                // residents can be sent to school, the others only watched
                return UnschooledFromOutside * 2 > Unschooled ? new(AdviceGrade.Trouble, AdviceFact.Outsiders, UnschooledFromOutside) : new(AdviceGrade.Trouble, AdviceFact.Unschooled, Unschooled);
            }
            case Adviser.Fire:
                return Fires.Count > 0 ? new(AdviceGrade.Awful, AdviceFact.Burning, Fires.Count) : Reach(BuildingKind.FireStation, CivicSpecs.ServicesFromPopulation);
            case Adviser.Health:
                return Reach(BuildingKind.Clinic, CivicSpecs.ServicesFromPopulation);
            case Adviser.Metro:
            {
                var full = 0f;
                var counted = false;
                foreach (var l in Metro.Lines)
                {
                    full = Math.Max(full, l.AvgLoadToday > 0 ? l.AvgLoadToday : l.AvgLoadYesterday);
                    counted |= l.RanToday;
                }
                return Transit(Metro.Lines.Count, broken: 0, full, counted);
            }
            case Adviser.Bus:
            {
                var full = 0f;
                int broken = 0, ownBroken = 0;
                var counted = false;
                foreach (var l in Buses.Lines.Concat(Buses.Coaches))
                {
                    full = Math.Max(full, l.AvgLoadToday > 0 ? l.AvgLoadToday : l.AvgLoadYesterday);
                    counted |= l.RanToday;
                    if (l.Broken) broken++;
                    if (l.Terminal < 0 && l.Broken) ownBroken++;
                }
                // without a depot no route runs at all, whatever the roads are like
                if (ownBroken > 0 && !Buildings.Exists(b => b is { Kind: BuildingKind.BusDepot })) return new(AdviceGrade.Trouble, AdviceFact.NoDepot, ownBroken);
                var said = Transit(Buses.Lines.Count + Buses.Coaches.Count, broken, full, counted);
                return said.Grade == AdviceGrade.Fine && LostWithoutMalls() is > 0 and var lost ? new(AdviceGrade.Trouble, AdviceFact.NoMalls, lost) : said;
            }
            case Adviser.Events:
                return Bookings.Recent is [{ Planned: > 0 } last, ..] ? new(Over(last.Missed / (float)last.Planned, 0.2f, 0.5f), AdviceFact.Missed, last.Missed / (float)last.Planned) : default;
            case Adviser.Parking:
                return SpacesAdvice();
            default:
                throw new ArgumentOutOfRangeException(nameof(who));
        }

        Advice Reach(BuildingKind service, int from) =>
            Population < from ? default
            : LeftOut(service) is var share && Over(share, 0.1f, 0.3f) is var grade && Over(Unserved(service), 0.1f, 0.3f) is var worse && worse > grade
                ? new(worse, AdviceFact.Stretched, StationsShort(service)) : new(grade, AdviceFact.OutOfReach, share);

        // the worst of it first
        Advice Transit(int lines, int broken, float full, bool counted) =>
            lines == 0 ? AverageCommute is > LongCommute and var minutes ? new(AdviceGrade.Trouble, AdviceFact.NoLine, minutes) : default
            : full > FullLoad ? new(AdviceGrade.Awful, AdviceFact.Load, full)
            : broken > 0 ? new(AdviceGrade.Trouble, AdviceFact.Broken, broken)
            : new(AdviceGrade.Fine, AdviceFact.Load, full > 0 || counted ? full : -1);
    }

    /// <summary>With more crime than this, which is where buildings begin to be robbed, and so many people without schooling, they are a good part of the reason.</summary>
    private const float HighCrime = CivicSpecs.CrimeQuiet;
    private const int ManyUnschooled = 500;

    /// <summary>So many malls by a coach terminal bring it about the riders from outside it takes to pay for itself.</summary>
    private const int MallsForATerminal = 3;

    /// <summary>The most a coach terminal lost yesterday that has too few malls in walking reach, in dollars; 0 when there is none.</summary>
    private long LostWithoutMalls()
    {
        var most = 0L;
        foreach (var line in Buses.Coaches)
            if (Buildings[line.Terminal]!.HasFullDay(Clock.Day) && CoachesOf(line.Terminal) is { Trouble: CoachTrouble.None, Balance: < 0 and var balance } && -balance > most && line.Stops.Count > 0 && MallsByCoachStop(line.Doors).Count() < MallsForATerminal) most = -balance;
        return most;
    }

    /// <summary>The malls in business that people walk to from the stops of a coach terminal.</summary>
    public IEnumerable<Building> MallsByCoachStop(IReadOnlyList<int> stops)
    {
        foreach (var b in Buildings)
            if (b is { IsMall: true, Abandoned: false } && Array.Exists(b.Doors, d => stops.Any(s => _onFootTo.Within(d.Foot, s, BusNetwork.WalkRadiusCells)))) yield return b;
    }

    /// <summary>Minutes the residents' commutes took on average over the last full day; 0 when nobody commuted.</summary>
    public float AverageCommute
    {
        get
        {
            float minutes = 0, commuters = 0;
            foreach (var b in Buildings)
                if (b is { Kind: BuildingKind.Zoned, Abandoned: false, Zone: ZoneType.Residential, CommuteYesterday: > 0 })
                    (minutes, commuters) = (minutes + b.CommuteYesterday * b.Occupants, commuters + b.Occupants);
            return commuters > 0 ? minutes / commuters : 0;
        }
    }

    /// <summary>The share of some buildings in zones that something is the matter with.</summary>
    private Advice Share(AdviceFact fact, Func<Building, bool> counts, Func<Building, bool> ails, float trouble, float awful)
    {
        int all = 0, some = 0;
        foreach (var b in Buildings)
        {
            if (b is not { Kind: BuildingKind.Zoned } || !counts(b)) continue;
            all++;
            if (ails(b)) some++;
        }
        return all == 0 ? default : new(Over(some / (float)all, trouble, awful), fact, some / (float)all);
    }
}
