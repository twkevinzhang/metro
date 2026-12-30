using OpenCity.Sim;

/// <summary>Spaces for cars: when and where a player builds a car park, and what the city is short of all the same.</summary>
internal static partial class Bots
{
    /// <summary>Spaces and those without one, on one day or the average of several.</summary>
    /// <param name="Full">Of a hundred spaces in car parks, how many were taken at the fullest; -1 without a car park.</param>
    /// <param name="Missed">Staff of firms who did not get to work for want of a space, and <paramref name="MissedShare"/>, how many that is of a thousand who were due.</param>
    /// <param name="Guests">The same at malls, corner shops and parks, where the game does not tell staff from customers.</param>
    /// <param name="Nobody">Open jobs nobody can take for want of a space.</param>
    /// <param name="ByCar">Of a hundred who got to work, how many came that way.</param>
    private sealed record Spots(int Lots, int Garages, int Spaces, int Full, int Missed, int MissedShare, int Guests, int Nobody, long Upkeep, long Fees, int ByCar, int ByBus, int ByMetro, int OnFoot);

    private static void TellSpots(Style[] styles, Outcome[] outcomes)
    {
        Console.WriteLine("parking, average of the last seven days; car parks as they stand at the end");
        Console.WriteLine($"{"style",-10} {"lots",9} {"garages",9} {"spaces",13} {"fullest %",11} {"staff missed",15} {"per 1000 due",13} {"guests missed",15} {"jobs nobody",13} {"upkeep",12} {"fees",15} {"car %",9} {"bus %",9} {"metro %",9} {"on foot %",10}");
        foreach (var s in styles)
        {
            var o = outcomes.Where(x => x.Style == s.Name).Select(x => x.Spots).ToList();
            Console.WriteLine($"{s.Name,-10} {Both(x => x.Lots),9} {Both(x => x.Garages),9} {Both(x => x.Spaces),13} {Full(),11} {Both(x => x.Missed, true),15} {Both(x => x.MissedShare, true),13} {Both(x => x.Guests, true),15} {Both(x => x.Nobody, true),13} {Both(x => x.Upkeep, true),12} {Both(x => x.Fees),15} {Both(x => x.ByCar),9} {Both(x => x.ByBus),9} {Both(x => x.ByMetro),9} {Both(x => x.OnFoot),10}");
            string Both(Func<Spots, long> of, bool high = false) => $"{Median(o.Select(of))} ({(high ? o.Max(of) : o.Min(of))})";
            // only cities that have a car park say anything about how full it is
            string Full() => o.Select(x => (long)x.Full).Where(x => x >= 0).ToList() is { Count: > 0 } any ? $"{Median(any)} ({any.Max()})" : "-";
        }
    }

    private sealed partial class Bot
    {
        /// <summary>Fewer spaces than this are not worth a car park of their own.</summary>
        private const int WorthACarPark = 20;
        /// <summary>Share of the spaces around taken at the fullest from which a player who counts on cars builds more.</summary>
        private const float NearlyFull = 0.9f;
        /// <summary>Car parks built in one morning, at most.</summary>
        private const int CarParksADay = 6;
        /// <summary>Days until it shows what a new car park has done for those it was built for.</summary>
        private const int SpaceDays = 2;

        /// <summary>Days of a want of spaces at one building in which buses and trains get their chance: twice as long as one new line is given to show.</summary>
        private const int RideDays = 2 * RoadDays;

        /// <summary>The first of the days in a row on which a building has been short of spaces, by its number.</summary>
        private readonly Dictionary<int, int> _shortSince = [];
        /// <summary>The day a car park was last built for a building, by its number.</summary>
        private readonly Dictionary<int, int> _spacesFor = [];

        /// <summary>People are kept away for want of a space: a car park where it helps most of them. Who believes in trains tries those first.</summary>
        private Did Park()
        {
            if (!Has(Means.Parking) || !W.NeedsParking) return Did.Nothing;
            var needs = new Dictionary<int, int>();
            foreach (var b in W.Buildings)
                if (b is { Abandoned: false } && W.SpacesShort(b.Id) is > 0 and var few)
                {
                    _shortSince.TryAdd(b.Id, W.Clock.Day);
                    if (!JustHelped(b.Id)) needs[b.Id] = few;
                }
                else if (b is not null) _shortSince.Remove(b.Id);
            if (_style.Transit)
            {
                var tried = needs.Where(n => W.Clock.Day >= _shortSince[n.Key] + RideDays).ToDictionary(n => n.Key, n => n.Value);
                if (Site(tried, true) is { } still) return Build(still);
                if (W.Clock.Day < _roadDay + RoadDays || Site(needs, true) is not { } fresh) return Did.Nothing;
                var ride = Ride();
                if (ride == Did.Nothing) return Build(fresh);
                if (ride == Did.Done) _roadDay = W.Clock.Day;
                return ride == Did.Done ? Did.Rides : ride;
            }
            if (Site(needs, true) is { } site) return Build(site);
            return _style.Highways ? Ahead() : Did.Nothing;

            Did Build(CarParkSite at) => CarPark(at, at.Spaces > Specs.CarParkSpaces ? BuildingKind.ParkingGarage : BuildingKind.CarPark, $"{at.Spaces} spaces short");
        }

        private bool JustHelped(int building) => _spacesFor.TryGetValue(building, out var day) && W.Clock.Day < day + SpaceDays;

        /// <summary>A second car park where the first is nearly full, before anybody has to stay away.</summary>
        private Did Ahead()
        {
            var lots = W.Buildings.Where(b => b is { Kind: BuildingKind.CarPark or BuildingKind.ParkingGarage }).Select(b => b!).ToList();
            var serves = lots.ToDictionary(l => l.Id, l => { var to = new HashSet<int>(); W.ServedBy(l.Id, to); return to; });
            foreach (var lot in lots)
            {
                // those around it share its cars, the one built yesterday too
                var around = lots.Where(l => serves[l.Id].Overlaps(serves[lot.Id])).Select(l => W.ParkingOf(l.Id)).ToList();
                if (around.Sum(r => r.PeakYesterday) < around.Sum(r => r.Spaces) * NearlyFull || serves[lot.Id].Any(JustHelped)) continue;
                var staff = serves[lot.Id].Where(id => W.Buildings[id]!.Occupants > 0).ToDictionary(id => id, id => W.Buildings[id]!.Occupants);
                if (Site(staff, false) is { } site) return CarPark(site, lot.Kind, "nearly full");
            }
            return Did.Nothing;
        }

        /// <param name="Spaces">What those it serves are worth together: the spaces they are short of, or their staff.</param>
        /// <param name="Down">Buildings that have to go for it.</param>
        private sealed record CarParkSite(Int2 At, int Spaces, int Down, HashSet<int> Serves);

        /// <param name="spare">Buildings that are not to make room for it, and <paramref name="kept"/>, a cell that is wanted for something else.</param>
        /// <summary>The lot that serves most of what is needed: open land if there is any, else, where that is allowed, where fewer people lose their place than gain one.</summary>
        private CarParkSite? Site(Dictionary<int, int> needs, bool mayClear, IReadOnlyCollection<int>? spare = null, Int2? kept = null)
        {
            if (needs.Values.Sum() < WorthACarPark) return null;
            const int Walk = WalkingDistance.MaxCells;
            var doors = needs.Where(n => W.Buildings[n.Key]!.AccessCell >= 0).Select(n => (Door: Grid.FromIndex(W.Buildings[n.Key]!.AccessCell), Short: n.Value)).ToList();
            var open = new List<(Int2 At, int Door, int Most, int Gone, int Down)>();
            var built = new List<(Int2 At, int Door, int Most, int Gone, int Down)>();
            foreach (var c in Cells)
            {
                // inside a block of the lattice, so that its streets stay free
                if (c.X < X0 || (c.X - X0) % Lattice is 0 or Lattice - 1 || ((c.Y - FirstRow) % Lattice + Lattice) % Lattice is 0 or Lattice - 1) continue;
                if (W.WhyNoLot(c, BuildingKind.CarPark) != Obstacle.None || W.AccessFor(c, BuildingKind.CarPark) is not (>= 0 and var road)) continue;
                var door = Grid.FromIndex(road);
                var most = doors.Where(d => d.Door.ManhattanTo(door) <= Walk).Sum(d => d.Short);
                if (most < WorthACarPark) continue;
                var there = new[] { c, new(c.X + 1, c.Y), new(c.X, c.Y + 1), new(c.X + 1, c.Y + 1) }.Select(x => W.BuildingAt[Grid.Index(x)]).Where(id => id >= 0).Distinct().ToList();
                if (spare is not null && there.Any(spare.Contains) || kept is { } k && k.X >= c.X && k.X <= c.X + 1 && k.Y >= c.Y && k.Y <= c.Y + 1) continue;
                (there.Count == 0 ? open : built).Add((c, road, most, there.Sum(id => W.Buildings[id]!.Occupants), there.Count));
            }
            return Best(open) ?? (mayClear ? Best(built) : null);

            CarParkSite? Best(List<(Int2 At, int Door, int Most, int Gone, int Down)> lots)
            {
                CarParkSite? best = null;
                var gain = 0;
                // the nearest way there is never longer than the walk itself: what a lot may be worth at most is known before anybody walks
                foreach (var l in lots.OrderByDescending(l => l.Most * W.Tuning.CarSeats - l.Gone).ThenBy(l => Grid.Index(l.At)))
                {
                    if (l.Most * W.Tuning.CarSeats - l.Gone <= gain) break;
                    var serves = new HashSet<int>();
                    W.ServedFrom(l.At, serves);
                    var spaces = needs.Where(n => serves.Contains(n.Key)).Sum(n => n.Value);
                    if (spaces < WorthACarPark || spaces * W.Tuning.CarSeats - l.Gone <= gain) continue;
                    (best, gain) = (new(l.At, spaces, l.Down, serves), spaces * W.Tuning.CarSeats - l.Gone);
                }
                return best;
            }
        }

        private Did CarPark(CarParkSite site, BuildingKind kind, string why)
        {
            if (!Put(site.At, kind)) return Did.Waits;
            foreach (var id in site.Serves) _spacesFor[id] = W.Clock.Day;
            Say($"{(kind == BuildingKind.ParkingGarage ? "garage" : "car park")} at {site.At.X},{site.At.Y}, {why}{(site.Down > 0 ? $", {site.Down} buildings pulled down" : "")}: {Came}% at work, {Commute} minutes");
            return Did.Done;
        }

        /// <summary>Of a hundred due yesterday, those whom no street would have brought to work: they had no space.</summary>
        private int KeptByParking => _due == 0 ? 0 : Firms.Sum(b => W.ParkingOf(b.Id).MissedYesterday) * 100 / _due;

        private IEnumerable<Building> Firms => W.Buildings.Where(b => b is { Zone: ZoneType.Industrial, Abandoned: false }).Select(b => b!);

        // ---- what there is

        private readonly List<Spots> _spots = [];

        private void CountSpots()
        {
            var all = W.Buildings.Where(b => b is not null).Select(b => b!).ToList();
            var parks = all.Where(b => Specs.IsCarPark(b.Kind)).ToList();
            var reports = parks.Select(b => W.ParkingOf(b.Id)).ToList();
            int spaces = reports.Sum(r => r.Spaces), missed = Firms.Sum(b => W.ParkingOf(b.Id).MissedYesterday);
            var came = Enumerable.Range(0, ShopModes.ToWork).Select(i => all.Where(b => b.Kind == BuildingKind.Zoned).Sum(b => (long)b.CameByYesterday[i])).ToArray();
            int By(ShopMode m) => (int)(came[(int)m] * 100 / Math.Max(1, came.Sum()));
            _spots.Add(new(parks.Count(b => b.Kind == BuildingKind.CarPark), parks.Count(b => b.Kind == BuildingKind.ParkingGarage), spaces, spaces == 0 ? -1 : reports.Sum(r => r.PeakYesterday) * 100 / spaces,
                missed, missed * 1000 / Math.Max(1, Firms.Sum(b => b.DueToday)), all.Where(b => b.Zone != ZoneType.Industrial && !Specs.IsCarPark(b.Kind)).Sum(b => W.ParkingOf(b.Id).MissedYesterday),
                Firms.Sum(b => W.NobodyCanTake(b.Id)) + all.Where(b => b.Zone == ZoneType.Commercial).Sum(b => W.NobodyCanTake(b.Id)), parks.Sum(b => (long)Specs.UtilityUpkeep(b.Kind)), W.Budget.LastParking,
                By(ShopMode.Car), By(ShopMode.Bus), By(ShopMode.Metro), By(ShopMode.Walk)));
        }

        public Spots SpotsLately
        {
            get
            {
                var last = _spots.TakeLast(7).ToList();
                if (last.Count == 0) return new(0, 0, 0, -1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
                int Mean(Func<Spots, long> of) => (int)Math.Round(last.Average(of));
                var full = last.Where(x => x.Full >= 0).ToList();
                return new(last[^1].Lots, last[^1].Garages, last[^1].Spaces, full.Count == 0 ? -1 : (int)Math.Round(full.Average(x => x.Full)), Mean(x => x.Missed), Mean(x => x.MissedShare), Mean(x => x.Guests), Mean(x => x.Nobody),
                    Mean(x => x.Upkeep), Mean(x => x.Fees), Mean(x => x.ByCar), Mean(x => x.ByBus), Mean(x => x.ByMetro), Mean(x => x.OnFoot));
            }
        }

        private string SpotsToday => !W.NeedsParking || _spots.Count == 0 ? ""
            : $", yesterday {_spots[^1].Spaces} spaces in {_spots[^1].Lots + _spots[^1].Garages} car parks (fullest {_spots[^1].Full}%), without one {_spots[^1].Missed} staff {_spots[^1].Guests} guests {_spots[^1].Nobody} jobs, came by car {_spots[^1].ByCar}% on foot {_spots[^1].OnFoot}%";
    }
}
