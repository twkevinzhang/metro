using OpenCity.Sim;

/// <summary>Roads before works: a player who has seen people stuck stops adding to the jam, and goes on building ways in for as long as they help.</summary>
internal static partial class Bots
{
    /// <param name="Rested">Days on which no new works were laid out because people did not get there.</param>
    /// <param name="PulledDown">Derelict buildings pulled down since the city began.</param>
    /// <param name="LastRoad">The last day on which a road was built to relieve the others; 0: never.</param>
    /// <param name="More">Elevated roads after the first.</param>
    private sealed record RoadWork(int Rested, int PulledDown, int LastRoad, int More, long JamsAtDoors, long JamsInTown);

    private static void TellRoadWork(Style[] styles, Outcome[] outcomes)
    {
        Console.WriteLine("roads before works, over the whole game; jams are hours a stretch of road was jammed, a day over the last seven, only of who builds more elevated roads");
        Console.WriteLine($"{"style",-10} {"days without works",20} {"pulled down",14} {"last road, day",16} {"more decks",12} {"jams on the way in",20} {"jams in town",16}");
        foreach (var s in styles)
        {
            var o = outcomes.Where(x => x.Style == s.Name).Select(x => x.Work).ToList();
            Console.WriteLine($"{s.Name,-10} {Both(x => x.Rested, true),20} {Both(x => x.PulledDown, true),14} {Both(x => x.LastRoad),16} {Both(x => x.More),12} {Both(x => x.JamsAtDoors, true),20} {Both(x => x.JamsInTown, true),16}");
            string Both(Func<RoadWork, long> of, bool high = false) => $"{Median(o.Select(of))} ({(high ? o.Max(of) : o.Min(of))})";
        }
    }

    private sealed partial class Bot
    {
        /// <summary>Percent at work, over the last few days, under which no more works are laid out, and from which they are again.</summary>
        private const int RestBelow = 80, RestUntil = 85, LookBack = 3;
        /// <summary>Days a new elevated road is given to show; what it has to add to those at work; and how many in a row may fail to.</summary>
        private const int DeckDays = 5, DeckHelps = 3, DeckFails = 2;
        /// <summary>Rows between two interchanges on the highway, and between one and a street that ends there.</summary>
        private const int DeckApart = 20, DeckFromStreet = 11;
        /// <summary>A road is jammed when its cars go at less than half the speed they may, as the traffic officer sees it.</summary>
        private const float Jammed = 0.5f;

        /// <summary>Percent at work each day, those not counted whom the want of a parking space kept away: that is not the roads' doing.</summary>
        private readonly List<int> _byRoad = [];
        private bool _resting, _noMoreDecks, _toldTown;
        private int _rested, _pulledDown, _more, _failed;
        private (int Day, int Row, int Came, int Commute)? _judged;
        /// <summary>Rows where one was begun and did not meet the highway: what stands there is in the way of any other close by.</summary>
        private readonly List<int> _botched = [];
        private Dictionary<int, int> _jamsAt = [], _jamsAtYesterday = [];
        private int _jamsInTown, _jamsInTownYesterday;
        private readonly List<(int Doors, int Town)> _jamsByDay = [];
        /// <summary>Jams in town since the last morning, by cell.</summary>
        private readonly Dictionary<int, int> _townAt = [];

        private int CameByRoad => _byRoad.Count == 0 ? 100 : (int)Math.Round(_byRoad.TakeLast(LookBack).Average());

        /// <summary>Whether to lay out no more works today.</summary>
        private void Rest()
        {
            if (!Has(Means.Pause)) return;
            var resting = _byRoad.Count >= LookBack && CameByRoad < (_resting ? RestUntil : RestBelow);
            if (resting != _resting) Say(resting ? $"no more works for now: {CameByRoad}% at work" : $"works again: {CameByRoad}% at work");
            _resting = resting;
            if (_resting) _rested++;
        }

        /// <summary>Rows at which one gets from the highway into town.</summary>
        private List<int> Doors() =>
            [.. Enumerable.Range(0, Grid.Size).Where(y => Lanes(SimWorld.HighwayX + 1, y) > 0 && Lanes(SimWorld.HighwayX + 2, y) > 0)
                .Concat(W.Roads.Interchanges.Where(i => W.Roads.Highway[Grid.Index(i.Centre)]).Select(i => i.Centre.Y)).Distinct().Order()];

        /// <summary>At the end of an hour: what is jammed on each way in, and in town.</summary>
        private void CountJams()
        {
            var doors = Doors();
            for (var cell = 0; cell < RoadNetwork.NodeCount; cell++)
            {
                if (W.Roads.Lanes[cell] == 0) continue;
                for (var d = 0; d < 4; d++)
                {
                    if (W.Traffic.Congestion(RoadNetwork.LinkId(cell, d)) < Jammed) continue;
                    var at = Grid.FromIndex(cell % Grid.CellCount);
                    if (at.X >= X0 && cell < Grid.CellCount && Has(Means.OneWay)) _linkJams[RoadNetwork.LinkId(cell, d)] = _linkJams.GetValueOrDefault(RoadNetwork.LinkId(cell, d)) + 1;
                    if (at.X >= X0) (_jamsInTown, _townAt[cell % Grid.CellCount]) = (_jamsInTown + 1, _townAt.GetValueOrDefault(cell % Grid.CellCount) + 1);
                    else if (doors.Count > 0 && doors.MinBy(y => Math.Abs(y - at.Y)) is var door) _jamsAt[door] = _jamsAt.GetValueOrDefault(door) + 1;
                }
            }
        }

        private void JamsOfYesterday()
        {
            if (!Has(Means.MoreDecks) && !Has(Means.OneWay)) return;
            (_linkJamsYesterday, _linkJams) = (_linkJams, []);
            _linkJamsByDay.Add(_linkJamsYesterday);
            _jamsByDay.Add((_jamsAt.Values.Sum(), _jamsInTown));
            (_jamsAtYesterday, _jamsInTownYesterday, _jamsAt, _jamsInTown) = (_jamsAt, _jamsInTown, [], 0);
        }

        /// <summary>
        /// A roundabout a day, at the lit junction in town with the most jams on and right beside it that has room for one. An elevated
        /// road comes down onto a street as far in as <see cref="DeckTown"/>: up to there none is laid while more of them may be built.
        /// </summary>
        private void Ring()
        {
            if (!Has(Means.Roundabouts)) return;
            var at = _townAt.ToDictionary();
            _townAt.Clear();
            // what a pair of one-way streets does is not to be seen while the junctions change too
            if (_trial is not null) return;
            var found = Enumerable.Range(0, Grid.CellCount).Where(W.Roads.HasLights).Select(Grid.FromIndex)
                .Where(c => c.X >= X0 && (_noMoreDecks || c.X > DeckTown + 2))
                .Select(c => (Cell: c, Jams: at.Where(j => Grid.FromIndex(j.Key).ManhattanTo(c) <= 2).Sum(j => j.Value)))
                .Where(x => x.Jams >= RingFrom).OrderByDescending(x => x.Jams);
            foreach (var (cell, jams) in found)
                foreach (var size in new[] { RoundaboutSize.Large, RoundaboutSize.Small })
                {
                    if (W.WhyNoRoundabout(cell, size) != Obstacle.None) continue;
                    if (Pay(W.QuoteRoundabout(cell, size), () => W.PlaceRoundabout(cell, size))) Say($"roundabout at {cell.X},{cell.Y}: {jams} jams");
                    return;
                }
        }

        /// <summary>Jams around a junction in a day from which it is worth turning round.</summary>
        private const int RingFrom = 6;

        /// <summary>Another elevated road, near the way in that was jammed most yesterday, until two in a row have been no help.</summary>
        private Did Another()
        {
            if (!Has(Means.MoreDecks) || _noMoreDecks || _judged is not null || _trial is not null) return Did.Nothing;
            if (_jamsAtYesterday.Count == 0)
            {
                if (!_toldTown) Say($"no way in is jammed, {_jamsInTownYesterday} in town: no more elevated roads for that");
                _toldTown = true;
                return Did.Nothing;
            }
            _toldTown = false;
            var worst = _jamsAtYesterday.OrderByDescending(x => x.Value).ThenBy(x => x.Key).First();
            var decks = W.Roads.Interchanges.Where(i => W.Roads.Highway[Grid.Index(i.Centre)]).Select(i => i.Centre.Y).ToList();
            var streets = Doors().Except(decks).ToList();
            // along the streets of the lattice, for it to come down on one
            foreach (var row in Enumerable.Range(3, 27).Select(k => k * Lattice).OrderBy(y => Math.Abs(y - worst.Key)).ThenBy(y => y))
            {
                if (decks.Concat(_botched).Any(y => Math.Abs(y - row) < DeckApart) || streets.Any(y => Math.Abs(y - row) < DeckFromStreet) || WhyNoWay(row) is not null) continue;
                var did = Raise(row, out var cost, out var why);
                if (did == Did.Waits) return did;
                if (did == Did.Nothing) { _botched.Add(row); Say($"no elevated road at {row}, {why}"); continue; }
                _more++;
                _roadDay = W.Clock.Day;
                _judged = (W.Clock.Day, row, CameByRoad, Commute);
                Say($"another elevated road at {row} for {cost}, {worst.Value} jams at {worst.Key} and {_jamsInTownYesterday} in town: {CameByRoad}% at work, {Commute} minutes");
                return did;
            }
            _noMoreDecks = true;
            Say("no room for another elevated road");
            return Did.Nothing;
        }

        /// <summary>What the last of them did for those on their way to work.</summary>
        private void Settle()
        {
            if (_judged is not { } then || W.Clock.Day < then.Day + DeckDays) return;
            _judged = null;
            var helped = CameByRoad >= then.Came + DeckHelps;
            _failed = helped ? 0 : _failed + 1;
            _noMoreDecks = _failed >= DeckFails;
            Say($"elevated road at {then.Row} after {DeckDays} days: {then.Came}% to {CameByRoad}% at work, {then.Commute} to {Commute} minutes{(_noMoreDecks ? ", no more of them" : "")}");
        }

        public RoadWork WorkNow => new(_rested, _pulledDown, Math.Max(0, _roadDay), _more,
            _jamsByDay.Count == 0 ? 0 : (long)_jamsByDay.TakeLast(7).Average(x => x.Doors), _jamsByDay.Count == 0 ? 0 : (long)_jamsByDay.TakeLast(7).Average(x => x.Town));
    }
}
