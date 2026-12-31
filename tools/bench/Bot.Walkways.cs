using OpenCity.Sim;

/// <summary>Streets for people on foot: which ones a player closes to cars, and what became of those who live and work there.</summary>
internal static partial class Bots
{
    /// <param name="Streets">Closed to cars so far; <paramref name="Points"/>, service points.</param>
    /// <param name="OnFoot">Buildings no car gets to, and <paramref name="Derelict"/>, how many of them stand empty for good.</param>
    /// <param name="Left">Of those that opened onto a street when it was closed, how many of a hundred are still there and in use; <paramref name="Homes"/>, of the homes among them.</param>
    /// <param name="Cars">Of a hundred people who live on foot, how many have a car standing at a car park.</param>
    /// <param name="Loads">Lorries that unloaded at the service points in a day.</param>
    /// <param name="Unserved">Buildings on foot that goods and garbage do not get to or from.</param>
    private sealed record Strolls(int Streets, int Points, int OnFoot, int Derelict, int Left, int Homes, int Cars, int Loads, int Unserved);

    private static void TellStrolls(Style[] styles, Outcome[] outcomes)
    {
        if (outcomes.All(o => o.Strolls.Streets == 0)) return;
        Console.WriteLine("walking streets, as they stand at the end");
        Console.WriteLine($"{"style",-10} {"streets",10} {"points",10} {"on foot",12} {"derelict",10} {"still there %",14} {"homes %",12} {"with a car %",13} {"loads a day",12} {"unserved",10}");
        foreach (var s in styles)
        {
            var o = outcomes.Where(x => x.Style == s.Name).Select(x => x.Strolls).ToList();
            Console.WriteLine($"{s.Name,-10} {Both(x => x.Streets),10} {Both(x => x.Points),10} {Both(x => x.OnFoot),12} {Both(x => x.Derelict, true),10} {Both(x => x.Left),14} {Both(x => x.Homes),12} {Both(x => x.Cars),13} {Both(x => x.Loads),12} {Both(x => x.Unserved, true),10}");
            string Both(Func<Strolls, long> of, bool high = false) => $"{Median(o.Select(of))} ({(high ? o.Max(of) : o.Min(of))})";
        }
    }

    private sealed partial class Bot
    {
        /// <summary>People living or working in the city for every street closed to cars, the days between two of them, and what has to open onto one for it to be worth it.
        /// Starting points: none of them has been measured.</summary>
        private const int PeopleAStreet = 3_000, StreetDays = 3, WorthAStreet = 2;

        private readonly List<Building[]> _strolls = [];
        private readonly HashSet<Int2> _noRoomBeside = [];
        private int _strollDay = -StreetDays, _loads;

        /// <summary>
        /// Closes one side of a block to cars where most of those behind it can be got to without one: by a station or a stop, or from a
        /// car park. The service point goes on a corner, where lorries still get to.
        /// </summary>
        private void Stroll()
        {
            if (!Has(Means.Walkways) || W.Clock.Day < _strollDay + StreetDays || W.Population + W.ExternalWorkers < (_strolls.Count + 1) * PeopleAStreet) return;
            if (W.Budget.Money < Reserve + Specs.UtilityCost(BuildingKind.ServicePoint) + 2_000 + (Has(Means.StreetParks) ? Specs.CarParkCost : 0)) return;
            Int2[] stations = [.. W.Buildings.Where(b => b is { Kind: BuildingKind.MetroStation }).Select(b => b!.Cell)];
            Int2[] stops = [.. W.Buses.Stops.Keys.Where(s => !W.Buses.IsOutside(s)).Select(Grid.FromIndex)];
            var parked = new HashSet<int>();
            var one = new HashSet<int>();
            foreach (var lot in W.Buildings.Where(b => b is not null && Specs.IsCarPark(b.Kind)))
            {
                one.Clear();
                W.ServedBy(lot!.Id, one);
                parked.UnionWith(one);
            }
            var best = (Gain: 0, A: default(Int2), B: default(Int2), Corner: default(Int2), Plan: (WalkwayPlan?)null);
            for (var x = X0; x + Lattice < Grid.Size; x += Lattice)
                for (var j = 0; j <= Rows; j++)
                    foreach (var along in new[] { new Int2(1, 0), new Int2(0, 1) })
                    {
                        // from one junction to the next, neither of them included: the streets across stay open
                        Int2 from = new(x, FirstRow + j * Lattice), a = from + along, b = from + new Int2(along.X * (Lattice - 1), along.Y * (Lattice - 1));
                        if (Lanes(a.X, a.Y) != 2 || Lanes(b.X, b.Y) != 2 || W.Roads.Walkway[Grid.Index(a)] || _noRoomBeside.Contains(a) || _kept.Contains(a)) continue;
                        if (Corner(a, b, along) is not { } corner) continue;
                        var plan = W.PlanWalkway(a, b);
                        if (plan.Why != Obstacle.None || plan.CutOff.Count > 0 || plan.OnFoot.Count < WorthAStreet) continue;
                        var gain = plan.OnFoot.Sum(id => Reached(W.Buildings[id]!) ? W.Buildings[id]!.Occupants : -W.Buildings[id]!.Occupants);
                        if (gain > best.Gain) best = (gain, a, b, corner, plan);
                    }
            if (best.Plan is not { } it || !W.PlaceWalkway(best.A, best.B)) return;
            _strollDay = W.Clock.Day;
            var made = W.BuildingOn(best.Corner)?.Id;
            if (Has(Means.StreetParks) && !SpacesBeside([.. it.OnFoot.Where(id => id != made)], [.. it.OnFoot, .. made is { } corner_ ? new[] { corner_ } : []], best.Corner))
            {
                // nobody is to live there without a car: open again
                W.PlaceRoad(best.A, best.B, 2);
                _noRoomBeside.Add(best.A);
                Say($"no walking street {best.A.X},{best.A.Y} to {best.B.X},{best.B.Y}: no car park beside it");
                return;
            }
            // the one that makes room for the point is the player's doing, not the street's
            _strolls.Add([.. it.OnFoot.Where(id => id != made).Select(id => W.Buildings[id]!)]);
            var point = Put(best.Corner, BuildingKind.ServicePoint);
            Say($"walking street {best.A.X},{best.A.Y} to {best.B.X},{best.B.Y}, {it.OnFoot.Count} buildings on foot, service point {(point ? $"at {best.Corner.X},{best.Corner.Y}" : $"NOT built: {W.WhyNoLot(best.Corner, BuildingKind.ServicePoint)}")}");

            bool Reached(Building b) =>
                stations.Any(s => s.ManhattanTo(b.Cell) <= MetroNetwork.WalkRadiusCells) || stops.Any(s => s.ManhattanTo(b.Cell) <= BusNetwork.WalkRadiusCells)
                || parked.Contains(b.Id);

            // beside the first or the last cell, with the street across on its other side; whatever is smallest there makes room
            Int2? Corner(Int2 a, Int2 b, Int2 along)
            {
                Int2? spot = null;
                var least = int.MaxValue;
                foreach (var end in new[] { a, b })
                    foreach (var side in new[] { new Int2(along.Y, along.X), new Int2(-along.Y, -along.X) })
                    {
                        var c = end + side;
                        if (!Grid.InBounds(c) || W.Roads.IsRoad(c) || W.Water[Grid.Index(c)]) continue;
                        var there = W.BuildingOn(c);
                        if (there is { Kind: not BuildingKind.Zoned }) continue;
                        // the street across, beyond the junction, has to be there for lorries
                        var across = c + (end == a ? new Int2(-along.X, -along.Y) : along);
                        if (Lanes(across.X, across.Y) == 0 || W.Roads.Walkway[Grid.Index(across)]) continue;
                        var gone = there?.Occupants ?? 0;
                        if (gone < least) (spot, least) = (c, gone);
                    }
                return spot;
            }
        }

        /// <summary>Sees to it that whoever lives on a street that has just been closed has a space within a walk. False when there is no room for a car park, or no money.</summary>
        private bool SpacesBeside(List<int> onFoot, List<int> spare, Int2 kept)
        {
            var seats = W.Tuning.CarSeats;
            var homes = onFoot.Where(id => W.Buildings[id] is { Zone: ZoneType.Residential, Kind: BuildingKind.Zoned }).ToList();
            // two at most: one that is there may have room for some of them only
            for (var built = 0; ; built++)
            {
                var needs = homes.ToDictionary(id => id, id => (W.Buildings[id]!.Capacity + seats - 1) / seats);
                foreach (var lot in W.Buildings.Where(b => b is not null && Specs.IsCarPark(b.Kind)))
                {
                    var serves = new HashSet<int>();
                    W.ServedBy(lot!.Id, serves);
                    var room = W.SpacesOf(lot.Id).All - W.HomeCarsAt(lot.Id);
                    foreach (var id in homes.Where(serves.Contains))
                    {
                        var takes = Math.Clamp(needs[id], 0, Math.Max(0, room));
                        (needs[id], room) = (needs[id] - takes, room - takes);
                    }
                }
                foreach (var id in homes.Where(id => needs[id] == 0)) needs.Remove(id);
                // a few who go without are not worth a car park
                if (needs.Values.Sum() < WorthACarPark) return true;
                if (built == 2 || Site(needs, true, spare, kept) is not { } site) return false;
                if (CarPark(site, site.Spaces > Specs.CarParkSpaces && W.Budget.Money >= Reserve + Specs.ParkingGarageCost ? BuildingKind.ParkingGarage : BuildingKind.CarPark, "beside a walking street") != Did.Done) return false;
            }
        }

        private void CountStrolls() => _loads = W.Buildings.Where(b => b is { Kind: BuildingKind.ServicePoint }).Sum(b => b!.ServiceState.LoadsToday);

        public Strolls StrollsNow
        {
            get
            {
                var points = W.Buildings.Where(b => b is { Kind: BuildingKind.ServicePoint }).ToList();
                var onFoot = W.Buildings.Where(b => b is not null && SimWorld.ByHandcart(b)).Select(b => b!).ToList();
                var were = _strolls.SelectMany(s => s).ToList();
                var homes = were.Where(b => b.Zone == ZoneType.Residential).ToList();
                // by the building itself: its number goes to another once it is pulled down
                bool Stands(Building b) => W.Buildings[b.Id] == b && b is { Abandoned: false, Occupants: > 0 } && SimWorld.ByHandcart(b);
                int Share(int some, int all, int none) => all == 0 ? none : some * 100 / all;
                var live = onFoot.Where(b => b is { Zone: ZoneType.Residential, Abandoned: false }).ToList();
                return new(_strolls.Count, points.Count, onFoot.Count, onFoot.Count(b => b.Abandoned), Share(were.Count(Stands), were.Count, 100), Share(homes.Count(Stands), homes.Count, 100), Share(live.Sum(b => W.HaveCarsNear(b.Id)), live.Sum(b => b.Occupants), 0), _loads, onFoot.Count(b => !b.Abandoned && W.ServiceTroubleOf(b) != ServiceTrouble.Fine));
            }
        }
    }
}
