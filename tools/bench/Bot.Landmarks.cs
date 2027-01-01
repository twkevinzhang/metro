using OpenCity.Sim;

/// <summary>A city on its way to a metro: work and shops among the homes and no more of them than are of use, lanes for the buses, and what a city earns the right to build on the way there.</summary>
internal static partial class Bots
{
    private sealed partial class Bot
    {
        /// <summary>Guests a day under which a convention center, or an airport, does not earn its keep with something to spare.</summary>
        private const int FairWorth = 1_500, FlightsWorth = 1_350;
        /// <summary>Days after which a landmark that had no good place is looked at again.</summary>
        private const int LandmarkDays = 3;
        /// <summary>Cells from a night market in which its guests count for how high a building may grow, or nearly.</summary>
        private const int MarketReach = 8;
        private static readonly BuildingKind[] Landmarks = [BuildingKind.NightMarket, BuildingKind.ConventionCenter, BuildingKind.Airport];

        private readonly int[] _landmarkDay = new int[Landmarks.Length];

        // ---- the buses' way through

        /// <summary>A lane for buses alone wherever most of them drive and there are two each way.</summary>
        private Did LanesForBuses()
        {
            if (!Has(Means.BusLanes) || W.Buses.Lines.Count == 0) return Did.Nothing;
            var busy = new Dictionary<int, int>();
            var way = new List<int>();
            foreach (var l in W.Buses.Lines)
            {
                way.Clear();
                W.BusRoutePath(l, way);
                foreach (var c in way.Where(c => c >= 0 && c < Grid.CellCount).Distinct()) busy[c] = busy.GetValueOrDefault(c) + l.Buses;
            }
            const int Most = 20;
            var cells = busy.Where(b => b.Value >= Most && W.Roads.Lanes[b.Key] >= 4 && !W.Roads.BusLane[b.Key] && !W.Roads.Highway[b.Key] && !W.Roads.IsRing(b.Key) && !W.Roads.Walkway[b.Key]).Select(b => Grid.FromIndex(b.Key)).ToList();
            if (cells.Count < Lattice) return Did.Nothing;
            if (!Pay((long)cells.Count * BusNetwork.LaneCostPerCell, () => { foreach (var c in cells) W.PaintBusLane(c, c, true); return true; })) return Did.Waits;
            Say($"bus lanes on {cells.Count} cells: {Came}% at work, {Commute} minutes");
            return Did.Done;
        }

        // ---- work where people live

        /// <summary>Cells between two places that count as the same part of town, and the share of the people there who work.</summary>
        private const int PartOfTown = 12;
        private const float WhoWork = 0.5f;
        /// <summary>Blocks laid out the way every town begins before the parts of it are looked at.</summary>
        private const int BlocksAtFirst = 6;
        /// <summary>Staff of malls for every person living near, and what every place further down the list of blocks, the nearest to the middle of town first, takes off: a town grows from the middle.</summary>
        private const float ShopStaffAPerson = 0.05f;
        private const double FarCosts = 25;

        /// <summary>
        /// Works and malls go where most people live who have none near, so that they walk or take a short ride; homes where there is work and nobody near.
        /// Logistics parks stay by the highway: lorries are all they have. Null before there is a town.
        /// </summary>
        private Int2? AmongHomes(ZoneType zone, IndustryKind kind)
        {
            if (!Has(Means.Mixed) || Blocks < BlocksAtFirst || kind == IndustryKind.Logistics) return null;
            var near = new List<(Int2 Cell, double Worth)>();
            foreach (var b in W.Buildings)
            {
                if (b is not { Kind: BuildingKind.Zoned, Abandoned: false }) continue;
                var homes = b.Zone == ZoneType.Residential;
                // malls are looked at against malls, works against all there is to work at
                if (zone == ZoneType.Commercial && !homes && !b.IsMall) continue;
                var people = homes ? b.Capacity * (zone == ZoneType.Commercial ? ShopStaffAPerson : WhoWork) : -b.Capacity;
                near.Add((b.Cell, zone == ZoneType.Residential ? -people : people));
            }
            // who lives by the highway is in the way of the lorries
            var free = FreeBlocks(zone != ZoneType.Residential);
            return free.Count == 0 ? null : free.Select((b, far) => (Block: b, Far: far, Worth: near.Where(n => Math.Abs(n.Cell.X - b.X - 2) + Math.Abs(n.Cell.Y - b.Y - 2) <= PartOfTown).Sum(n => n.Worth)))
                .OrderByDescending(x => x.Worth - x.Far * FarCosts).First().Block;
        }

        // ---- no more than is of use

        /// <summary>People for every block of malls after the first: more of them send more cars through town and no more goods over the counter.</summary>
        private const int PeopleABlockOfShops = 9_000;

        private bool ShopsEnough => W.Buildings.Count(b => b is { IsMall: true, Abandoned: false }) + Waiting(ZoneType.Commercial) >= (Lattice - 1) * (Lattice - 1) * (1 + W.Population / PeopleABlockOfShops);

        // ---- what a city earns the right to

        /// <summary>The night market, the convention center and the airport, each as soon as it is earned, paid for and has a place where it earns its keep. Growing does not wait for the money: a block costs little.</summary>
        private void Landmark()
        {
            if (!Has(Means.Landmarks)) return;
            for (var stage = 0; stage < Landmarks.Length; stage++)
            {
                var kind = Landmarks[stage];
                if (!W.MayChoose(stage) || W.Clock.Day < _landmarkDay[stage] || W.Budget.Money < Specs.UtilityCost(kind) + Reserve) continue;
                // its guests come by the way in that is jammed
                if (_holding && kind == BuildingKind.ConventionCenter) continue;
                _landmarkDay[stage] = W.Clock.Day + LandmarkDays;
                var site = kind switch { BuildingKind.NightMarket => MarketSite(), BuildingKind.ConventionCenter => FairSite(), _ => AirportSite() };
                if (site is not var (at, guests))
                {
                    Say($"no place for {kind} yet");
                    continue;
                }
                if (Put(at, kind)) Say($"{kind} at {at.X},{at.Y} for {guests} guests: {Came}% at work, {Commute} minutes");
                else Say($"{kind} NOT built at {at.X},{at.Y}: {W.WhyNoLot(at, kind)}");
            }
        }

        private static Int2 Within(Int2 block) => new(block.X + 1, block.Y + 1);

        /// <summary>The free block with most people living close by: they get there on foot, and the houses around grow for it.</summary>
        private (Int2 At, int Guests)? MarketSite()
        {
            var homes = W.Buildings.Where(b => b is { Kind: BuildingKind.Zoned, Zone: ZoneType.Residential, Abandoned: false }).Select(b => b!).ToList();
            int People(Int2 b) => homes.Where(h => Math.Abs(h.Cell.X - b.X - 2) <= MarketReach && Math.Abs(h.Cell.Y - b.Y - 2) <= MarketReach).Sum(h => h.Occupants);
            if (FreeBlocks(false).OrderByDescending(People).ThenBy(Grid.Index).Cast<Int2?>().FirstOrDefault() is not { } block) return null;
            if (!Pay(StreetsCost(block) + Specs.UtilityCost(BuildingKind.NightMarket), () => { Streets(block); return true; })) return null;
            return (Within(block), W.NightGuestsAt(Within(block)));
        }

        /// <summary>The free block that is quickest to get to from outside.</summary>
        private (Int2 At, int Guests)? FairSite()
        {
            (Int2 At, int Guests)? best = null;
            foreach (var b in FreeBlocks(true).OrderBy(b => b.ManhattanTo(new(SimWorld.HighwayX, Entry))).Where(b => W.CanPlace(Within(b), BuildingKind.ConventionCenter) && W.AccessFor(Within(b), BuildingKind.ConventionCenter) >= 0).Take(12))
                if (SimWorld.FairVisitors(W.FairMinutesAt(Within(b))) is var guests && guests >= FairWorth && guests > (best?.Guests ?? 0)) best = (Within(b), guests);
            return best;
        }

        /// <summary>Open land by a street, away from homes, from which most people get to the malls.</summary>
        private (Int2 At, int Guests)? AirportSite()
        {
            const int Apart = 5, Looks = 30;
            var size = Specs.Size(BuildingKind.Airport);
            var seen = new List<Int2>();
            (Int2 At, int Guests)? best = null;
            foreach (var c in Cells.Where(c => c.X > SimWorld.HighwayX + 2 && c.X + size < Grid.Size && c.Y + size < Grid.Size).OrderBy(c => c.ManhattanTo(new(48 - size / 2, Entry - size / 2))).ThenBy(Grid.Index))
            {
                if (seen.Any(s => Math.Abs(s.X - c.X) + Math.Abs(s.Y - c.Y) < Apart) || !Empty(c) || !W.CanPlace(c, BuildingKind.Airport) || W.AccessFor(c, BuildingKind.Airport) < 0 || W.DirtiedByAirport(c).Count > 0) continue;
                seen.Add(c);
                if (W.FlightGuestsAt(c) is var guests && guests >= FlightsWorth && guests > (best?.Guests ?? 0)) best = (c, guests);
                if (seen.Count == Looks) break;
            }
            return best;

            bool Empty(Int2 c)
            {
                for (var x = 0; x < size; x++) for (var y = 0; y < size; y++) if (!Open(c.X + x, c.Y + y)) return false;
                return true;
            }
        }
    }
}
