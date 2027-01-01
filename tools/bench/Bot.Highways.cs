using OpenCity.Sim;

/// <summary>The highway: how a player who believes in it brings people and goods in and out, and what it does for everybody's city.</summary>
internal static partial class Bots
{
    /// <summary>What a player has besides wider streets: lights that favour the main street, coach terminals, an elevated road off the highway, car parks, and streets for people on foot; more metro lines, built before they are missed, and blocks beside their stations; landmarks as they are earned, lanes for buses, no more shops and logistics parks than are of use, and work among the homes. <see cref="Means.All"/> is all there is for who has no metro.</summary>
    [Flags]
    public enum Means { None, Priority = 1, Coaches = 2, Deck = 4, Parking = 8, Walkways = 16, Pause = 32, MoreDecks = 64, StreetParks = 128, Roundabouts = 256, MoreLines = 512, EarlyMetro = 1024, Stationside = 2048, RushCoaches = 4096, Shuttle = 8192, OneWay = 16384, Junction = 32768, EdgeRoads = 65536, Spend = 131072, Haste = 262144, Hold = 524288, Landmarks = 1048576, BusLanes = 2097152, Measure = 4194304, Mixed = 8388608, All = Priority | Coaches | Deck | Parking | Walkways | StreetParks | Pause | MoreDecks | Roundabouts | Shuttle | Junction | EdgeRoads | Spend | Haste }

    /// <summary>What the highway does for a city in one day, or the average of several.</summary>
    /// <param name="Exports">Lorries of the logistics parks that left the map.</param>
    /// <param name="Outsiders">Of a hundred jobs, how many are held by people from outside; <paramref name="Limit"/>, how many may be.</param>
    /// <param name="ByCoach">Of a hundred who got to work, how many would have come by coach if everybody rode it both ways.</param>
    /// <param name="CoachNet">What the fares leave of the cost of coaches and terminals.</param>
    /// <param name="NearCoach">Percentage of the people from outside who work within a walk of a coach terminal.</param>
    /// <param name="Decks">Interchanges between the highway and an elevated road.</param>
    /// <param name="Priority">Junctions whose lights favour one street.</param>
    /// <param name="Shoppers">People from outside who bought something at a mall; <paramref name="ShoppersByCoach"/>, how many of a hundred of them came by coach.</param>
    private sealed record Haul(int Exports, long Pay, int Outsiders, int Limit, int ByCoach, long CoachRiders, long CoachNet, int NearCoach, int Decks, int Priority, int Shoppers, int ShoppersByCoach);

    private static void TellHaul(Style[] styles, Outcome[] outcomes)
    {
        Console.WriteLine("the highway, average of the last seven days; decks and priority lights as they stand at the end");
        Console.WriteLine($"{"style",-10} {"exports",12} {"paid for them",16} {"outsiders %",12} {"limit %",10} {"by coach %",11} {"coach riders",16} {"coach net",16} {"near coach %",13} {"decks",8} {"priority",10} {"shoppers",12} {"by coach %",11}");
        foreach (var s in styles)
        {
            var o = outcomes.Where(x => x.Style == s.Name).Select(x => x.Haul).ToList();
            Console.WriteLine($"{s.Name,-10} {Both(x => x.Exports),12} {Both(x => x.Pay),16} {Both(x => x.Outsiders),12} {Both(x => x.Limit),10} {Both(x => x.ByCoach),11} {Both(x => x.CoachRiders),16} {Both(x => x.CoachNet),16} {Both(x => x.NearCoach),13} {Both(x => x.Decks),8} {Both(x => x.Priority),10} {Both(x => x.Shoppers),12} {Both(x => x.ShoppersByCoach),11}");
            string Both(Func<Haul, long> of) => $"{Median(o.Select(of))} ({o.Min(of)})";
        }
    }

    /// <summary>How far apart the city of trains and the city of highways may end up. A first guess: the player has not settled it.</summary>
    private const int EvenPercent = 15;

    /// <summary>Whether the two ways to build a city do about as well as one another. It is told, not judged.</summary>
    private static void TellEven(Outcome[] outcomes)
    {
        List<Outcome> Of(string style) => [.. outcomes.Where(o => o.Style == style)];
        List<Outcome> eve = Of("Eve"), frank = Of("Frank"), aaron = Of("Aaron");
        if (eve.Count == 0 || frank.Count == 0 || aaron.Count == 0) return;
        foreach (var (name, of) in new (string, Func<Outcome, long>)[] { ("people", o => o.Population), ("net a day", o => o.Net) })
        {
            long e = Median(eve.Select(of)), f = Median(frank.Select(of)), a = Median(aaron.Select(of));
            Tell(Math.Abs(e - f) * 100 <= Math.Max(Math.Abs(e), Math.Abs(f)) * EvenPercent, $"Eve and Frank within {EvenPercent}% of each other, {name}: {e} and {f}");
            Tell(e >= a && f >= a, $"neither of them below Aaron, {name}: {e} and {f} against {a}");
        }
        Tell(!eve.Concat(frank).Any(o => o.Bankrupt > 0), "neither of them goes bankrupt");
        static void Tell(bool met, string what) => Console.WriteLine($"{(met ? "reached" : "NOT reached")}  {what}");
    }

    private sealed partial class Bot
    {
        /// <summary>With fewer people from outside than that the highway needs no elevated road.</summary>
        private const int ManyFromOutside = 500;
        /// <summary>People who have to come and go by coach every day for a new terminal to pay for itself and the coaches it starts with.</summary>
        private const int PayForATerminal = (BusNetwork.DefaultBuses * BusNetwork.BusUpkeep + Specs.CoachTerminalUpkeep) / (2 * BusNetwork.Fare);
        /// <summary>Share of those allowed in from which nobody else is counted on: people come and go every day.</summary>
        private const float NearLimit = 0.95f;
        /// <summary>Share of the last day a factory had nowhere to send its goods.</summary>
        private const float GoodsLost = 0.25f;
        /// <summary>Where the elevated road leaves the highway, and the cells an interchange there takes up beside it, one more to be sure.</summary>
        private const int DeckRow = 60, DeckRoom = 11;
        /// <summary>The last cell of it before the ramp, which comes down on the first street of the lattice; and where the street it leads to ends.</summary>
        private const int DeckEnd = X0 - Ramp.Length - 1, DeckTown = X0 + 3 * Lattice;

        /// <summary>Cells a trumpet carries the elevated road on beyond the highway, to its loop.</summary>
        private const int DeckBeyond = 3;

        private bool _deckTried;
        private bool Has(Means m) => (_style.Means & m) != 0;

        /// <summary>Whether a way to the highway would be where the elevated road is to go. The land there stays empty without it too, so that the city is otherwise the same.</summary>
        private static bool KeptForDeck(int row) => Math.Abs(row - DeckRow) < DeckRoom;

        private bool NoMoreFromOutside => W.ExternalWorkers >= W.OutsiderLimit * NearLimit;

        private bool NeedsPark() =>
            W.Buildings.Any(b => b is { Kind: BuildingKind.Zoned, Abandoned: false, Industry: IndustryKind.Manufacturing } && b.LastDay.Stranded >= GoodsLost)
            && !Enumerable.Range(0, Grid.CellCount).Any(c => W.Industry[c] == IndustryKind.Logistics && W.BuildingAt[c] < 0 && W.LandBlockAt(c) == IndustryBlock.None);

        // ---- what a player does about it

        private List<Building> Terminals => [.. W.Buildings.Where(b => b is { Kind: BuildingKind.CoachTerminal }).Select(b => b!)];
        private bool PaysCoaches(Building terminal) => W.CoachesOf(terminal.Id) is { Balance: >= 0 };

        /// <summary>More coaches where yesterday's were full and paid their way, and the lights of what has been added to the main street.</summary>
        private void Upkeep()
        {
            LoadsOfYesterday();
            if (Has(Means.Shuttle))
            {
                CutLosses();
                foreach (var l in W.Buses.Lines.ToList()) Tend(l, $"shuttle {l.Id}", Pays(l), n => W.SetLineBuses(l.Id, n), n => W.SetLineRushBuses(l.Id, n));
            }
            foreach (var t in Terminals)
                if (Has(Means.RushCoaches))
                {
                    if (W.Buses.CoachesOf(t.Id) is { } coaches) Tend(coaches, $"coach terminal {t.Id}", PaysCoaches(t), n => W.SetCoaches(t.Id, n), n => W.SetRushCoaches(t.Id, n));
                }
                else if (W.Buses.CoachesOf(t.Id) is { } line && line.PeakLoadYesterday >= Full && PaysCoaches(t) && line.Buses < BusNetwork.MaxBuses && W.Budget.Money >= Reserve && W.SetCoaches(t.Id, line.Buses + 2))
                    Say($"coach terminal {t.Id}: {line.Buses} coaches");
            if (Has(Means.Priority) && W.Roads.Arterial.Any(a => a != 0)) Lights();
        }

        /// <summary>People do not get to work: whatever costs least first.</summary>
        private Did Haulage()
        {
            if (Has(Means.Priority) && Lights() is var lights and not Did.Nothing) return lights;
            if (Has(Means.Coaches) && Coaches() is var coaches and not Did.Nothing) return coaches;
            return Elevated();
        }

        /// <summary>The main street gets longer green lights, all the way but for the highway itself.</summary>
        private Did Lights()
        {
            var end = SimWorld.HighwayX + 1;
            while (Lanes(end + 1, Entry) > 0) end++;
            var first = SimWorld.HighwayX + 1;
            // from one that has priority already it would be taken away
            while (first < end && !(W.Roads.HasLights(Grid.Index(first, Entry)) && (W.Roads.Arterial[Grid.Index(first, Entry)] & 1) == 0)) first++;
            if (first == end) return Did.Nothing;
            Int2 a = new(first, Entry), b = new(end, Entry);
            if (W.PlanArterial(a, b) is not { Why: Obstacle.None, On: true } plan) return Did.Nothing;
            if (!Pay(plan.Cost, () => W.SetArterial(a, b))) return Did.Waits;
            Say($"priority at {plan.Junctions.Count} junctions of the main street: {Came}% at work, {Commute} minutes");
            return Did.Done;
        }

        /// <summary>A terminal where most of those from outside work or would come to shop who have none yet, as long as the ones there are pay.</summary>
        private Did Coaches()
        {
            const int Walk = BusNetwork.WalkRadiusCells;
            var there = Terminals;
            if (!there.All(PaysCoaches)) return Did.Nothing;
            var doors = there.Select(t => Grid.FromIndex(t.AccessCell)).ToList();
            if (TerminalSite([.. FromOutside().Where(x => !doors.Any(d => d.ManhattanTo(x.Door) <= Walk))]) is not var (at, most)) return Did.Nothing;
            if (!Put(at, BuildingKind.CoachTerminal)) return Did.Waits;
            Say($"coach terminal at {at.X},{at.Y} for {most} from outside, {W.MallsByCoachStop(W.Buses.CoachesOf(W.BuildingOn(at)!.Id)!.Doors).Count()} malls by it: {Came}% at work, {Commute} minutes");
            return Did.Done;
        }

        /// <summary>Those from outside who work or may come to shop somewhere, by the door they go to.</summary>
        private List<(Int2 Door, int People)> FromOutside()
        {
            var from = new Dictionary<int, int>();
            for (var p = 0; p < W.People.Capacity; p++)
                if (W.People.Alive[p] && W.People.Home[p] == Residents.Outside && W.People.Job[p] is >= 0 and var job) from[job] = from.GetValueOrDefault(job) + 1;
            // a mall counts for as many shoppers as may come to it from outside
            foreach (var mall in W.Buildings)
                if (mall is { IsMall: true, Abandoned: false }) from[mall.Id] = from.GetValueOrDefault(mall.Id) + CommerceSpecs.CustomersNeeded(mall.Level);
            return [.. from.Where(x => W.Buildings[x.Key] is { AccessCell: >= 0 }).Select(x => (Grid.FromIndex(W.Buildings[x.Key]!.AccessCell), x.Value))];
        }

        /// <summary>The lot for a terminal that most of these people walk to, and how many they are; null when there is none, or they are too few.</summary>
        private (Int2 At, int People)? TerminalSite(List<(Int2 Door, int People)> work)
        {
            const int Walk = BusNetwork.WalkRadiusCells;
            if (work.Sum(x => x.People) < PayForATerminal) return null;
            Int2? best = null;
            var most = 0;
            foreach (var c in Cells)
            {
                if (W.WhyNoLot(c, BuildingKind.CoachTerminal) != Obstacle.None || W.AccessFor(c, BuildingKind.CoachTerminal) is not (>= 0 and var road)) continue;
                var door = Grid.FromIndex(road);
                var walk = work.Where(x => x.Door.ManhattanTo(door) <= Walk).Sum(x => x.People);
                if (walk <= most) continue;
                // whoever works on the lot itself loses the job
                var gone = new[] { c, new(c.X + 1, c.Y), new(c.X, c.Y + 1), new(c.X + 1, c.Y + 1) }.Select(x => W.BuildingAt[Grid.Index(x)]).Where(id => id >= 0).Distinct().Sum(id => W.Buildings[id]!.Occupants);
                if (walk - gone > most && W.CoachPath([road]).Count > 0) (best, most) = (c, walk - gone);
            }
            return best is { } at && most >= PayForATerminal ? (at, most) : null;
        }

        /// <summary>A road from the highway over everything into town, all of it at once: half of one is of no use, and is saved up for.</summary>
        private Did Elevated()
        {
            if (!Has(Means.Deck) || _deckTried || W.ExternalWorkers < ManyFromOutside) return Did.Nothing;
            var did = Raise(DeckRow, out var cost, out var why);
            _deckTried = did != Did.Waits;
            if (did == Did.Nothing) Say($"no elevated road, {why}");
            if (did == Did.Done) Say($"elevated road from the highway for {cost}: {Came}% at work, {Commute} minutes, {W.ExternalWorkers} of {W.OutsiderLimit} from outside");
            return did;
        }

        /// <summary>Whether an elevated road could go from the highway into town along this row, as far as can be told before any of it is there.</summary>
        private string? WhyNoWay(int row)
        {
            Int2 highway = new(SimWorld.HighwayX, row), top = new(DeckEnd, row), foot = new(X0, row), down = new(X0, Entry), town = new(DeckTown, row);
            if (W.WhyNoDeck(highway, top, 4) is var deck and not Obstacle.None) return $"deck: {deck}";
            if (W.WhyNoRoad(foot, down, 4) is var street and not Obstacle.None) return $"street down: {street}";
            if (W.WhyNoRoad(foot, town, 4) is var on and not Obstacle.None) return $"street on: {on}";
            return null;
        }

        /// <summary>Builds one along this row: the deck, the streets it leads to, the ramp down to them and the interchange.</summary>
        private Did Raise(int row, out long cost, out string? why)
        {
            Int2 highway = new(SimWorld.HighwayX, row), top = new(DeckEnd, row), foot = new(X0, row), down = new(X0, Entry), town = new(DeckTown, row);
            cost = 0;
            why = WhyNoWay(row);
            if (why is not null) return Did.Nothing;
            cost = W.QuoteDeck(highway, top, 4) + W.QuoteRoad(foot, down, 4) + W.QuoteRoad(foot, town, 4) + Ramp.Length * SimWorld.RoadCost(4) * SimWorld.DeckCostFactor
                + Specs.InterchangeCost(InterchangeKind.Trumpet, Aloft.Short) + DeckBeyond * SimWorld.RoadCost(4) * SimWorld.DeckCostFactor;
            if (W.Budget.Money < cost + Reserve) return Did.Waits;
            var had = W.Budget.Money;
            var ramp = new Ramp(top, Dir4.E, true, false, 4);
            if (!W.PlaceDeck(highway, top, 4) || !W.PlaceRoad(foot, down, 4) || !W.PlaceRoad(foot, town, 4)) why = "roads";
            else if (W.WhyNoRamp(ramp) is var slope and not Obstacle.None || !W.PlaceRamp(ramp)) why = $"ramp: {W.WhyNoRamp(ramp)}";
            else if (W.WhyNoInterchange(highway, InterchangeKind.Trumpet) is var meets and not Obstacle.None || !W.PlaceInterchange(highway, InterchangeKind.Trumpet)) why = $"interchange: {W.WhyNoInterchange(highway, InterchangeKind.Trumpet)}";
            cost = had - W.Budget.Money;
            return why is null ? Did.Done : Did.Nothing;
        }

        // ---- what it does

        private readonly List<Haul> _haul = [];

        private void CountHaul()
        {
            var came = W.Buildings.Where(b => b is { Kind: BuildingKind.Zoned }).Sum(b => (long)b!.CameByYesterday.Sum());
            var pay = W.Budget.LastExports;
            var shoppers = W.Buildings.Where(b => b is { IsMall: true }).Select(b => b!.MallState.OutsideByYesterday).ToList();
            int all = shoppers.Sum(b => b.Sum()), byCoach = shoppers.Sum(b => b[(int)ShopMode.Bus]);
            _haul.Add(new((int)(pay / FirmSpecs.ExportPay), pay, W.ExternalWorkers * 100 / Math.Max(1, W.Jobs), W.OutsiderLimit * 100 / Math.Max(1, W.Jobs),
                (int)(W.Buses.Coaches.Sum(l => (long)l.RidersYesterday) * 50 / Math.Max(1, came)), W.Buses.Coaches.Sum(l => (long)l.RidersYesterday), Terminals.Sum(t => W.CoachesOf(t.Id)?.Balance ?? 0), NearCoach(),
                W.Roads.Interchanges.Count(i => i.Aloft != Aloft.None && W.Roads.Highway[Grid.Index(i.Centre)]), W.Roads.Arterial.Count(a => a != 0), all, byCoach * 100 / Math.Max(1, all)));
        }

        private int NearCoach()
        {
            var doors = Terminals.Select(t => Grid.FromIndex(t.AccessCell)).ToList();
            int all = 0, near = 0;
            foreach (var b in W.Buildings)
            {
                if (b is not { Kind: BuildingKind.Zoned, AccessCell: >= 0 } || b.Zone == ZoneType.Residential) continue;
                var outside = W.StaffOf(b).Outside;
                all += outside;
                if (doors.Any(d => d.ManhattanTo(Grid.FromIndex(b.AccessCell)) <= BusNetwork.WalkRadiusCells)) near += outside;
            }
            return near * 100 / Math.Max(1, all);
        }

        public Haul HaulLately
        {
            get
            {
                var last = _haul.TakeLast(7).ToList();
                if (last.Count == 0) return new(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
                int Mean(Func<Haul, long> of) => (int)Math.Round(last.Average(of));
                return new(Mean(x => x.Exports), Mean(x => x.Pay), Mean(x => x.Outsiders), Mean(x => x.Limit), Mean(x => x.ByCoach), Mean(x => x.CoachRiders), Mean(x => x.CoachNet), Mean(x => x.NearCoach), last[^1].Decks, last[^1].Priority, Mean(x => x.Shoppers), Mean(x => x.ShoppersByCoach));
            }
        }

        /// <summary>What there is to lose, and what was lost yesterday.</summary>
        private string TroubleToday =>
            $", {W.Buildings.Count(b => b is { Kind: BuildingKind.Zoned, Zone: ZoneType.Residential, Abandoned: false })} homes {W.Buildings.Count(b => b is { Kind: BuildingKind.PoliceStation })} police {W.Buildings.Count(b => b is { Kind: BuildingKind.FireStation })} fire stations {W.Buildings.Count(b => b is { Kind: BuildingKind.Clinic })} clinics, yesterday {W.CrimesYesterday} crimes {W.CaughtYesterday} caught ${W.CrimeLossYesterday} crime cost {W.FiresYesterday} fires {W.BurnedYesterday} burned {W.CallsYesterday} calls {W.MissedYesterday} missed, {W.Unschooled} unschooled {W.UnschooledFromOutside} of them outsiders";

        private string HaulToday => !_style.Highways || _haul.Count == 0 ? ""
            : $", yesterday {_haul[^1].Exports} exports, outsiders {_haul[^1].Outsiders}% of {_haul[^1].Limit}%, coaches {_haul[^1].ByCoach}% of staff net {_haul[^1].CoachNet}, {_haul[^1].CoachRiders} riders, {_haul[^1].NearCoach}% of outsiders by a terminal, {_haul[^1].Shoppers} shoppers from outside {_haul[^1].ShoppersByCoach}% by coach";
    }
}
