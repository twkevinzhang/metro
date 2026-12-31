using OpenCity.Sim;

/// <summary>A city led by its metro: more lines once one is not enough, works on them before anybody is late, and new blocks where the trains stop.</summary>
internal static partial class Bots
{
    /// <param name="FirstFull">The first day on which a train was full; 0: never.</param>
    /// <param name="Homes">Of a hundred people, how many live within a walk of a station with trains; <paramref name="Staff"/>, how many of those who work.</param>
    private sealed record Tracks(int Lines, int Stations, int Trains, int FirstFull, int Homes, int Staff);

    private static void TellTracks(Style[] styles, Outcome[] outcomes)
    {
        if (outcomes.All(o => o.Tracks.Lines == 0)) return;
        Console.WriteLine("the metro, as it stands at the end");
        Console.WriteLine($"{"style",-10} {"lines",10} {"stations",10} {"trains",10} {"first full, day",16} {"homes near %",14} {"staff near %",14}");
        foreach (var s in styles)
        {
            var o = outcomes.Where(x => x.Style == s.Name).Select(x => x.Tracks).ToList();
            Console.WriteLine($"{s.Name,-10} {Both(x => x.Lines),10} {Both(x => x.Stations),10} {Both(x => x.Trains),10} {Both(x => x.FirstFull),16} {Both(x => x.Homes),14} {Both(x => x.Staff),14}");
            string Both(Func<Tracks, long> of) => $"{Median(o.Select(of))} ({o.Min(of)})";
        }
    }

    private sealed partial class Bot
    {
        /// <summary>Blocks still to be built on that a station at the edge of town has to have within a walk to be built ahead of them.</summary>
        private const int BlocksForAStation = 4;

        private bool _noMoreLines;
        private int _newestLost, _firstFull, _edgeDay = -RoadDays;

        private static bool IsFull(MetroLine l) => l.PeakLoadYesterday >= Full;
        /// <summary>As many trains as may run, and still full: nothing helps but another line.</summary>
        private static bool Exhausted(MetroLine l) => IsFull(l) && l.Trains >= MetroNetwork.MaxTrains;

        /// <summary>Once a day: whether the newest line was worth it. One that goes on losing money when it is long enough is the last.</summary>
        private void LookAtLines()
        {
            if (_firstFull == 0 && W.Metro.Lines.Any(IsFull)) _firstFull = W.Clock.Day;
            if (!Has(Means.MoreLines) || _noMoreLines || W.Metro.Lines.Count < 2) return;
            var newest = W.Metro.Lines[^1];
            _newestLost = Unfinished(newest) || Pays(newest) ? 0 : _newestLost + 1;
            if (_newestLost < LossDays) return;
            _noMoreLines = true;
            Say($"metro line {newest.Id} loses money: no more lines");
        }

        /// <summary>Whether it is time for another line: one can take no more, and the last to be opened is long enough and pays.</summary>
        private bool LineWanted =>
            Has(Means.MoreLines) && !_noMoreLines && W.Metro.Lines.Count is > 0 and < MetroNetwork.MaxLines && W.Metro.Lines.Any(l => Exhausted(l) && Pays(l)) && !Unfinished(W.Metro.Lines[^1]) && Pays(W.Metro.Lines[^1]);

        /// <summary>The line the next station goes on, if any is to have one.</summary>
        private MetroLine? ToExtend()
        {
            if (!Has(Means.MoreLines)) return W.Metro.Lines[^1] is var last && !Unfinished(last) && !Pays(last) ? null : last;
            return W.Metro.Lines.FirstOrDefault(Unfinished) ?? W.Metro.Lines.Where(l => Pays(l) && !Exhausted(l)).MaxBy(l => l.PeakLoadYesterday);
        }

        /// <summary>A line of its own from the busiest station of the fullest line, where people change, to where most are without one.</summary>
        private bool OpenLine(Func<Int2, int> people)
        {
            var full = W.Metro.Lines.Where(l => Exhausted(l) && Pays(l)).MaxBy(l => l.RidersYesterday)!;
            var from = full.Stations.Select(id => W.Buildings[id]!).Where(b => b.Kind == BuildingKind.MetroStation).MaxBy(b => b.BoardedYesterday)!.Cell;
            if (Best(Cells.Where(W.CanPlaceStation), people) is not { } to || W.QuoteLinkStation(to, -1, from) is not { Why: Obstacle.None } on) return false;
            var before = W.Metro.Lines.Count;
            if (!Pay(W.MetroBill(on.Cost), () => W.LinkStation(to, -1, from))) return false;
            if (W.Metro.Lines.Count > before) Say($"metro line {W.Metro.Lines[^1].Id} from {from.X},{from.Y} to {to.X},{to.Y}, line {full.Id} is full: {Came}% at work, {Commute} minutes");
            else Say($"metro station at {to.X},{to.Y} on a line close by: {Came}% at work, {Commute} minutes");
            return true;
        }

        /// <summary>Works on a full metro that pays, before anybody is late for it.</summary>
        private bool AheadOfTime() => Has(Means.EarlyMetro) && W.Metro.Lines.Any(l => IsFull(l) && Pays(l)) && Metro();

        // ---- blocks where the trains stop

        private static bool WithinAWalk(Int2 block, Int2 station) => Math.Abs(block.X + 2.5 - station.X) + Math.Abs(block.Y + 2.5 - station.Y) <= MetroNetwork.WalkRadiusCells;

        private List<Int2> Stops() => [.. W.Metro.Lines.SelectMany(l => l.Stations).Distinct().Select(id => W.Buildings[id]).Where(b => b is { Kind: BuildingKind.MetroStation }).Select(b => b!.Cell)];

        /// <summary>Free blocks, those nearest the middle of town first; with <paramref name="reached"/>, only where a street gets to. The side of the highway is kept for works, and is no place for homes or shops.</summary>
        private List<Int2> FreeBlocks(bool works, bool reached = true)
        {
            var free = new List<Int2>();
            for (var x = works ? X0 : X0 + 3 * Lattice; x + Lattice < Grid.Size; x += Lattice)
                for (var j = 0; j < Rows; j++)
                    if (reached ? Free(x, FirstRow + j * Lattice) : Unplanned(x, FirstRow + j * Lattice)) free.Add(new(x, FirstRow + j * Lattice));
            return [.. free.OrderBy(b => (b.X + 2.5 - 48) * (b.X + 2.5 - 48) + (b.Y + 2.5 - Entry) * (b.Y + 2.5 - Entry)).ThenBy(Grid.Index)];
        }

        /// <summary>A block for those who come and go by train: beside a station, one built for it if need be. Null without a metro, or where there is no room; it then goes where it always did.</summary>
        private Int2? ByStation(ZoneType zone, IndustryKind kind)
        {
            if (!Has(Means.Stationside) || zone == ZoneType.Industrial && kind != IndustryKind.Headquarters || Stops() is not { Count: > 0 } stops) return null;
            var free = FreeBlocks(zone == ZoneType.Industrial);
            return Beside(stops) ?? (AtTheEdge() ? Beside(Stops()) : null);

            Int2? Beside(List<Int2> stations) => free.Where(b => Free(b.X, b.Y) && stations.Any(s => WithinAWalk(b, s))).Cast<Int2?>().FirstOrDefault();
        }

        /// <summary>One station where most free blocks are, before there is anybody to use it. Not waited for.</summary>
        private bool AtTheEdge()
        {
            // a pace of its own: buses and roads take every turn of theirs; but not on the morning of one of those
            if (W.Clock.Day == _roadDay || W.Clock.Day < _edgeDay + RoadDays || ToExtend() is not { } line) return false;
            // streets come with the blocks: what lies behind the first row counts too
            var free = FreeBlocks(false, reached: false);
            if (free.Count < BlocksForAStation) return false;
            var spots = new List<(Int2 At, int Blocks, int Far)>();
            foreach (var c in Cells)
            {
                // inside a block of the lattice, so that its streets stay free
                if (c.X < X0 || (c.X - X0) % Lattice == 0 || ((c.Y - FirstRow) % Lattice + Lattice) % Lattice == 0) continue;
                // the block it stands in is no longer free
                var blocks = free.Count(b => WithinAWalk(b, c) && !(c.X > b.X && c.X < b.X + Lattice && c.Y > b.Y && c.Y < b.Y + Lattice));
                if (blocks >= BlocksForAStation && W.CanPlaceStation(c)) spots.Add((c, blocks, c.ManhattanTo(new(48, Entry))));
            }
            foreach (var (at, blocks, _) in spots.OrderByDescending(s => s.Blocks).ThenBy(s => s.Far).ThenBy(s => Grid.Index(s.At)))
            {
                if (W.QuoteLinkStation(at, line.Id, null) is not { Why: Obstacle.None } on) continue;
                if (!Pay(W.MetroBill(on.Cost), () => W.LinkStation(at, line.Id))) return false;
                _edgeDay = W.Clock.Day;
                Say($"metro line {line.Id} ahead to {at.X},{at.Y}, {blocks} free blocks there");
                return true;
            }
            return false;
        }

        public Tracks TracksNow
        {
            get
            {
                var stops = Stops();
                int Share(bool homes)
                {
                    var of = W.Buildings.Where(b => b is { Kind: BuildingKind.Zoned, Abandoned: false } && b.Zone == ZoneType.Residential == homes).Select(b => b!).ToList();
                    return (int)(of.Where(b => stops.Any(s => s.ManhattanTo(b.Cell) <= MetroNetwork.WalkRadiusCells)).Sum(b => (long)b.Occupants) * 100 / Math.Max(1, of.Sum(b => (long)b.Occupants)));
                }
                return new(W.Metro.Lines.Count, stops.Count, W.Metro.Lines.Sum(l => l.Trains), _firstFull, Share(true), Share(false));
            }
        }
    }
}
