using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>One coloured piece of a bar: how much of the whole it is, and what it stands for. <paramref name="Key"/> names it and, with ".d", explains it.</summary>
/// <param name="Icon">What is drawn in it; after a # a word instead.</param>
/// <param name="Lost">Money that never came in: drawn as an outline rather than as something the city has.</param>
/// <param name="Row">What <see cref="Domains.Focus"/> calls it: pointed at, the map lights nothing else.</param>
public readonly record struct Slice(string Key, string Icon, Color Color, long Amount, bool Lost = false, int Row = -1);

/// <summary>Yesterday's books, by where the money came from and where it went.</summary>
public sealed record CityBooks(List<Slice> In, List<Slice> Out, long Income, long Expense, double UpkeepBySize, double Inflation)
{
    private static readonly Color Rest = new(0.62f, 0.66f, 0.72f), Debt = new(0.85f, 0.8f, 0.66f), Loss = Domains.Bad;

    public static CityBooks Read(SimWorld w)
    {
        long homes = 0, shops = 0, firms = 0;
        var places = new Dictionary<Domain, long>();
        void Spend(Domain d, long amount) => places[d] = places.GetValueOrDefault(d) + amount;
        // the day that ended was paid at its own prices, and what went up since was not paid for yet
        var factor = w.UpkeepBySize * FinanceSpecs.Inflation(w.Clock.Day);
        foreach (var b in w.Buildings)
        {
            if (b is null) continue;
            if (b.Kind == BuildingKind.Zoned)
            {
                if (b.Zone == ZoneType.Residential) homes += b.TaxPaid;
                else if (b.Zone == ZoneType.Commercial) shops += b.TaxPaid;
                else firms += b.TaxPaid;
            }
            else if (b.HasYesterday(w.Clock.Day)) Spend(Domains.Of(b.Kind), Specs.UtilityUpkeep(b.Kind, factor));
        }
        Spend(Domain.Metro, (long)w.Metro.TotalTrains * MetroNetwork.TrainUpkeep + (long)w.Metro.TunnelCells * MetroNetwork.TunnelUpkeepPerCell);
        Spend(Domain.Bus, w.Buses.Upkeep);

        var budget = w.Budget;
        List<Slice> taken =
        [
            new("stat.taxHomes", "zoneR", Domains.HomeBar, homes),
            new("stat.taxShops", "zoneC", Domains.ShopBar, shops),
            new("stat.taxFirms", "zoneI", Domains.FirmBar, firms),
            new("stat.exports", "truck", Palette.Industry(IndustryKind.Logistics).Darkened(0.2f), budget.LastExports),
            new("stat.parkingFees", "parking", Palette.Parking, budget.LastParking),
            new("stat.fairs", "signature", new Color(0.95f, 0.7f, 0.25f), budget.LastFairs),
            new("stat.nightMarket", "moon", new Color(0.93f, 0.42f, 0.5f), budget.LastNightMarket),
            new("stat.wholesale", "bag", new Color(0.3f, 0.68f, 0.62f), budget.LastWholesale),
            new("stat.rail", "truck", new Color(0.35f, 0.55f, 0.85f), budget.LastRail),
            new("stat.airport", "people", new Color(0.4f, 0.75f, 0.95f), budget.LastAirport),
            new("stat.outsideTrade", "bag", new Color(0.62f, 0.5f, 0.95f), budget.LastOutsideTrade),
        ];
        List<Slice> spent = [.. places.Select(p => new Slice("domain." + p.Key, Domains.Look(p.Key).icon, Domains.CostTint(p.Key), p.Value)).OrderByDescending(s => s.Amount)];
        List<Slice> owed =
        [
            new("books.bonds", "bank", Debt, budget.LastExpense > 0 ? budget.BondDaily : 0),
            new("stat.crimeLoss", "crime", Loss, w.CrimeLossYesterday),
            new("stat.unsavedLoss", "clinic", Loss, w.UnsavedLossYesterday),
        ];
        // what the books do not keep apart: fares and tickets on one side, streets and their like on the other
        taken.Add(new("books.fares", "metro", Rest, budget.LastIncome - taken.Sum(s => s.Amount)));
        spent.Add(new("books.streets", "road4", Rest, budget.LastExpense - spent.Sum(s => s.Amount) - owed.Sum(s => s.Amount)));
        taken.Add(new("stat.protestLoss", "protest", Loss, w.ProtestLossYesterday, Lost: true));
        return new(Worth(taken), Worth([.. spent, .. owed]), budget.LastIncome, budget.LastExpense, w.UpkeepBySize, w.Inflation);

        static List<Slice> Worth(List<Slice> all) => all.FindAll(s => s.Amount > 0);
    }
}

/// <summary>The people of the city: where they are, what they do, and how they get to work.</summary>
/// <param name="Minutes">Residents by how long they last took to work, <see cref="Step"/> minutes to a place; the last one takes all beyond.</param>
public sealed record CityFolk(List<Slice> Now, List<Slice> Lives, int Population, int[] Minutes, float Average, List<Slice> Ways, int Open, int Jobless, int MetroRiders, int BusRiders)
{
    public const int Step = 5, Places = 12;

    public static CityFolk Read(SimWorld w)
    {
        int homes = 0, shops = 0, firms = 0, parks = 0, away = 0;
        var minutes = new int[Places];
        var ways = new int[ShopModes.ToWork];
        var people = w.People;
        for (var r = 0; r < people.Capacity; r++)
        {
            if (!people.Alive[r]) continue;
            var at = people.State[r] switch
            {
                ResidentState.Home => people.Home[r],
                ResidentState.Work => people.Job[r],
                ResidentState.Shop => people.ShopAt[r],
                ResidentState.Park => people.ParkAt[r],
                _ => Residents.None,
            };
            if (people.State[r] is not (ResidentState.Home or ResidentState.Work or ResidentState.Shop or ResidentState.Park)) away++;
            else if (at >= 0 && at < w.Buildings.Count && w.Buildings[at] is { } b)
                _ = b.Kind != BuildingKind.Zoned ? parks++ : b.Zone switch { ZoneType.Residential => homes++, ZoneType.Commercial => shops++, _ => firms++ };
            if (people.Home[r] < 0 || people.Job[r] == Residents.None) continue;
            if (people.WorkRide[r] is { } way) ways[(int)way]++;
            if (people.LastCommute[r] <= 0) continue;
            minutes[Math.Min(Places - 1, (int)(people.LastCommute[r] / Step))]++;
        }
        var open = 0;
        foreach (var b in w.Buildings)
            if (b is { Kind: BuildingKind.Zoned, Abandoned: false } && b.Zone != ZoneType.Residential) open += b.Capacity - b.Occupants;

        List<Slice> now =
        [
            new("folk.homes", "zoneR", Domains.HomeBar, homes),
            new("folk.shops", "zoneC", Domains.ShopBar, shops),
            new("folk.firms", "zoneI", Domains.FirmBar, firms),
            new("folk.parks", "parkL", Domains.CostTint(Domain.Parks), parks),
            new("folk.away", "walk", new Color(0.62f, 0.66f, 0.72f), away),
        ];
        List<Slice> lives =
        [
            new("stat.employed", "job", Domains.HomeBar, w.Employed),
            new("stat.jobless", "idleLand", Domains.IdleBar, w.Unemployed),
            new("folk.others", "people", Domains.HomeBar.Lerp(Colors.White, 0.55f), w.Population - w.Employed - w.Unemployed),
        ];
        List<Slice> by = [.. CommuteRenderer.Order.Select(m => new Slice("folk." + m, CommuteRenderer.Icon[(int)m], CommuteRenderer.Tint[(int)m].Lightened(0.25f), ways[(int)m]))];
        return new(now.FindAll(s => s.Amount > 0), lives.FindAll(s => s.Amount > 0), w.Population, minutes, w.AverageCommute,
            by.FindAll(s => s.Amount > 0), open, w.Unemployed, w.Metro.RidersToday, w.Buses.RidersToday);
    }
}

/// <summary>How happy the city was at the last midnight, what each part took away, and how the residents stand with each.</summary>
/// <param name="Now">0..1, or null while nobody has been reckoned.</param>
/// <param name="Parts">How well each part did on average, in the order of <see cref="Happiness"/>'s weights.</param>
/// <param name="Stand">For each part the residents it leaves content, so-so and unhappy.</param>
/// <param name="Idle">Whether firms stand still without power or water.</param>
/// <param name="Cut">Whether so many are without that it alone keeps people on the streets.</param>
public sealed record CityMood(float? Now, float[] Parts, List<Slice>[] Stand, bool Protest, int Population, bool Idle, bool Cut)
{
    /// <summary>From here on a part has nothing to complain about, and below the other it is what people complain about.</summary>
    internal const float Content = 0.8f, Sour = 0.4f;

    /// <summary>How a home lived when its happiness was reckoned; null when it has not been.</summary>
    public static Wellbeing? DayOf(Building home, bool protest)
    {
        var kept = home.Happiness;
        if (home.Occupants == 0 || kept.Value < 0) return null;
        return protest && kept.Before is { } before ? Happiness.Better(before, kept.Day) : kept.Day;
    }

    public static float[] Marks(in Wellbeing day) => [Happiness.CommuteMark(day.Commute), day.Health, day.Leisure, Happiness.WorkMark(day.AtWork)];

    public static CityMood Read(SimWorld w)
    {
        var (commute, health, leisure, work) = w.HappinessParts;
        var protest = w.ProtestNow is not null;
        var count = new int[4, 3];
        foreach (var b in w.Buildings)
        {
            if (b is not { Kind: BuildingKind.Zoned, Zone: ZoneType.Residential, Abandoned: false } || DayOf(b, protest) is not { } day) continue;
            var marks = Marks(day);
            for (var part = 0; part < 4; part++) count[part, marks[part] >= Content ? 0 : marks[part] >= Sour ? 1 : 2] += b.Occupants;
        }
        List<Slice> Of(int part) => new List<Slice>
        {
            new("mood.good", "smile", Domains.Good, count[part, 0]),
            new("mood.soso", "meh", Domains.Mid, count[part, 1]),
            new("mood.bad", "frown", Domains.Bad, count[part, 2]),
        }.FindAll(s => s.Amount > 0);
        return new(w.CityHappiness, [commute, health, leisure, work], [Of(0), Of(1), Of(2), Of(3)], protest, w.Population,
            Array.Exists([.. w.Buildings], b => b is { Kind: BuildingKind.Zoned, Zone: not ZoneType.Residential, Abandoned: false, Occupants: > 0, HasUtilities: false }), w.TooManyCut);
    }
}

/// <summary>How the city stands with its police, its fire brigade or its clinics.</summary>
/// <param name="Score">Average crime or fire risk, where less is better, or health, 0..1.</param>
/// <param name="Stand">People by how safe or healthy the place they live or work in is.</param>
/// <param name="Reach">People by whether the service gets to them and has the staff for them.</param>
/// <param name="Patrol">People by how lately a patrol car came by; police only.</param>
/// <param name="Cases">How the day's calls ended, or yesterday's while there has been none today.</param>
/// <param name="Minutes">People by how long help takes to get to them, <see cref="Step"/> minutes to a place; the last one takes all beyond.</param>
public sealed record CityCare(Domain Service, float Score, List<Slice> Stand, List<Slice> Reach, List<Slice> Patrol, List<Slice> Cases, bool Today, int[] Minutes, float Average, float Response, int Out, int Unschooled, bool Needed)
{
    public const int Step = 3, Places = 11;

    public static CityCare Read(SimWorld w, Domain service)
    {
        var health = service == Domain.Health;
        var police = service == Domain.Police;
        var kind = police ? BuildingKind.PoliceStation : health ? BuildingKind.Clinic : BuildingKind.FireStation;
        var stand = new int[3];
        var patrol = new int[3];
        var minutes = new int[Places];
        double risk = 0, sum = 0;
        int people = 0, timed = 0;
        foreach (var b in w.Buildings)
        {
            // clinics are there for homes, the others for whoever is in a building
            if (b is not { Kind: BuildingKind.Zoned, Abandoned: false, Occupants: > 0 } || health && b.Zone != ZoneType.Residential) continue;
            var n = b.Occupants;
            people += n;
            risk += n * (double)b.FireRisk;
            // as the map grades them
            var mark = health ? b.Health : police ? 1 - b.Crime * 1.7f : 1 - b.FireRisk * 1.6f;
            stand[mark >= CityMood.Content ? 0 : mark >= CityMood.Sour ? 1 : 2] += n;
            if (police)
            {
                var seen = w.PatrolAt(b.Cell);
                patrol[seen > 0.5f ? 0 : seen > 0.02f ? 1 : 2] += n;
                continue;
            }
            var takes = health ? w.AmbulanceMinutesAt(b.Cell) : w.FireMinutesAt(b.Cell);
            minutes[float.IsFinite(takes) ? Math.Clamp((int)(takes / Step), 0, Places - 1) : Places - 1] += n;
            if (!float.IsFinite(takes)) continue;
            sum += n * (double)takes;
            timed += n;
        }

        var tint = Domains.Boon.Lightened(0.15f);
        var left = w.LeftOut(kind);
        var cover = police ? w.PoliceCover : health ? w.ClinicCover : w.FireCover;
        var outside = (long)Math.Round(people * (double)left);
        var served = (long)Math.Round((people - outside) * (double)Math.Clamp(cover, 0, 1));
        List<Slice> reach = w.NeedsServices
            ? [new("reach.served", Domains.Look(service).icon, tint, served), new("reach.stretched", "people", Domains.Mid, people - outside - served), new("reach.outside", "cross", Domains.Bad, outside)]
            : [new("reach.notyet", "tickOn", new Color(0.62f, 0.66f, 0.72f), people)];

        (int good, int bad, int now) = service switch
        {
            Domain.Police => (w.CaughtToday, w.CrimesToday - w.CaughtToday - w.Crimes.Count, w.Crimes.Count),
            Domain.Fire => (w.FiresOutToday, w.BurnedToday, w.Fires.Count),
            _ => (w.TreatedToday, w.MissedToday, w.Calls.Count),
        };
        var today = good > 0 || bad > 0 || now > 0;
        if (!today)
            (good, bad) = service switch
            {
                Domain.Police => (w.CaughtYesterday, w.CrimesYesterday - w.CaughtYesterday),
                Domain.Fire => (w.FiresOutYesterday, w.BurnedYesterday),
                _ => (w.TreatedYesterday, w.MissedYesterday),
            };
        today |= good <= 0 && bad <= 0;
        List<Slice> cases =
        [
            new("case.good." + service, "tickOn", Domains.Good, good),
            new("case.now." + service, "clock", Domains.Mid, now),
            new("case.bad." + service, "cross", Domains.Bad, bad),
        ];
        var word = health ? "care.health." : "care.risk.";
        List<Slice> graded = [new(word + "good", "smile", Domains.Good, stand[0]), new(word + "soso", "meh", Domains.Mid, stand[1]), new(word + "bad", "frown", Domains.Bad, stand[2])];
        List<Slice> seenBy = [new("patrol.fresh", "police", tint, patrol[0]), new("patrol.old", "clock", tint.Lerp(Colors.White, 0.5f), patrol[1]), new("patrol.none", "moon", new Color(0.45f, 0.5f, 0.57f), patrol[2])];
        static List<Slice> Worth(List<Slice> all) => all.FindAll(s => s.Amount > 0);
        return new(service, health ? w.HealthRate : police ? w.CrimeRate : people > 0 ? (float)(risk / people) : 0,
            Worth(graded), Worth(reach), Worth(seenBy), Worth(cases), today, minutes, timed > 0 ? (float)(sum / timed) : 0,
            police ? 0 : health ? w.AmbulanceResponseToday > 0 ? w.AmbulanceResponseToday : w.AmbulanceResponseYesterday : w.FireResponseToday > 0 ? w.FireResponseToday : w.FireResponseYesterday,
            police ? w.PatrolCarsOut : health ? w.AmbulancesOut : w.FireEnginesOut, w.Unschooled, w.NeedsServices);
    }
}
