using OpenCity.Sim;

/// <summary>What keeps people from work decides what is done about it: more coaches in the rush hours where those are full, buses from the terminals to whoever is too far from one, and two streets driven one way each where the town is jammed.</summary>
internal static partial class Bots
{
    /// <param name="Extra">Coaches and buses that run in the rush hours only.</param>
    /// <param name="Beside">Terminals built beside one that could take no more.</param>
    /// <param name="Lines">Bus lines from a terminal, as they stand; <paramref name="LinesNet"/>, what their fares leave of what they and the depots cost.</param>
    /// <param name="Changed">People from outside who took one of those buses in a day.</param>
    /// <param name="Near">Percentage of the people from outside who work within a walk of a terminal or a stop of those buses.</param>
    /// <param name="Kept">Pairs of one-way streets that stayed, and <paramref name="Undone"/>, those that were opened both ways again.</param>
    /// <param name="IdleResting">Days after the thirtieth without a new block while no works were laid out for the jams, and <paramref name="IdleElse"/>, for anything else.</param>
    private sealed record Causes(int Extra, int Beside, int Lines, long LinesNet, int Changed, int Near, int Kept, int Undone, int IdleResting, int IdleElse);

    private static void TellCauses(Style[] styles, Outcome[] outcomes)
    {
        Console.WriteLine("what was done by its cause, as it stands at the end; net, changed and near: average of the last seven days");
        Console.WriteLine($"{"style",-10} {"rush only",12} {"beside full",12} {"shuttles",10} {"shuttle net",16} {"changed",12} {"near stop %",12} {"pairs kept",11} {"undone",8} {"idle, resting",14} {"idle, else",12}");
        foreach (var s in styles)
        {
            var o = outcomes.Where(x => x.Style == s.Name).Select(x => x.Causes).ToList();
            Console.WriteLine($"{s.Name,-10} {Both(x => x.Extra),12} {Both(x => x.Beside),12} {Both(x => x.Lines),10} {Both(x => x.LinesNet),16} {Both(x => x.Changed),12} {Both(x => x.Near),12} {Both(x => x.Kept),11} {Both(x => x.Undone, true),8} {Both(x => x.IdleResting, true),14} {Both(x => x.IdleElse, true),12}");
            string Both(Func<Causes, long> of, bool high = false) => $"{Median(o.Select(of))} ({(high ? o.Max(of) : o.Min(of))})";
        }
    }

    private sealed partial class Bot
    {
        // Starting points, all of them: none has been measured.

        /// <summary>Minutes after the rush hours in which those who set out in them are still on the way.</summary>
        private const int RushTail = 30;
        /// <summary>Share of the seats taken at the fullest under which rush-hour coaches are too many, and the days in a row after which there are fewer.</summary>
        private const float HalfEmpty = 0.5f;
        private const int SlackDays = 3;
        /// <summary>Days a pair of one-way streets is given to show; the percentage of the jams on and around it that it has to take away; the points at work it may cost; the days a stretch is left alone after it failed; and how many in a row may fail.</summary>
        private const int PairDays = 5, PairAround = 2, PairHelps = 20, PairCosts = 3, PairAgain = 14, PairFails = 2;
        /// <summary>The shortest stretch that is made one-way, and the longest: whoever wants the other way drives around it.</summary>
        private const int ShortestPair = 2 * Lattice, LongestPair = 4 * Lattice;

        // ---- how full they are, and when

        /// <summary>Most people aboard one vehicle of a line, by the line: in the rush hours, and at any other time.</summary>
        private Dictionary<int, int> _inRush = [], _offRush = [], _inRushYesterday = [], _offRushYesterday = [];
        private readonly Dictionary<int, int> _slack = [];
        /// <summary>People from outside who were on a bus of the city today.</summary>
        private readonly HashSet<int> _changed = [];
        private int _changedYesterday;
        private readonly List<RiderAt> _aboard = [];

        private void LookAtLoads()
        {
            if (!Has(Means.RushCoaches) && !Has(Means.Shuttle) || W.Buses.Coaches.Count == 0) return;
            W.Transit.Riders(_aboard);
            var minute = W.Clock.MinuteOfDay;
            var rush = BusNetwork.IsRush(minute);
            foreach (var bus in _aboard.Where(r => r is { Mode: ShopMode.Bus, Vehicle: >= 0 }).GroupBy(r => r.Vehicle))
            {
                var line = W.Transit.Buses.LineOf(bus.Key);
                if (line < 0) continue;
                if (rush || !BusNetwork.IsRush(minute - RushTail))
                {
                    var most = rush ? _inRush : _offRush;
                    most[line] = Math.Max(most.GetValueOrDefault(line), bus.Count());
                }
                if (!W.Buses.Lines.Any(l => l.Id == line)) continue;
                foreach (var at in bus)
                    if (at.Token >= 0 && W.People.TryResolve(at.Token, out var p) && W.People.Home[p] == Residents.Outside) _changed.Add(p);
            }
        }

        private void LoadsOfYesterday()
        {
            (_inRushYesterday, _offRushYesterday, _inRush, _offRush) = (_inRush, _offRush, [], []);
            _changedYesterday = _changed.Count;
            _changed.Clear();
        }

        /// <summary>More of a line that was full: all day if it was so all day, else in the rush hours only; and fewer of those once they run half empty.</summary>
        private void Tend(BusLine line, string name, bool pays, Func<int, bool> allDay, Func<int, bool> inRush)
        {
            int all = line.Buses, rush = line.RushBuses;
            if (line.PeakLoadYesterday >= Full)
            {
                _slack.Remove(line.Id);
                if (!pays || W.Budget.Money < Reserve) return;
                var off = !Has(Means.RushCoaches) || _offRushYesterday.GetValueOrDefault(line.Id) >= Full * BusNetwork.Capacity;
                if (off && all < BusNetwork.MaxBuses && allDay(all + 2))
                {
                    if (rush > all) inRush(rush + 2);
                    Say($"{name}: {Runs()}, full all day");
                }
                else if (!off && rush < BusNetwork.MaxBuses && inRush(rush + 2)) Say($"{name}: {Runs()}, full in the rush hours");
                return;
            }
            if (rush <= all || _inRushYesterday.GetValueOrDefault(line.Id) >= HalfEmpty * BusNetwork.Capacity)
            {
                _slack.Remove(line.Id);
                return;
            }
            if ((_slack[line.Id] = _slack.GetValueOrDefault(line.Id) + 1) < SlackDays) return;
            _slack.Remove(line.Id);
            if (inRush(Math.Max(all, rush - 2))) Say($"{name}: {Runs()}, half empty in the rush hours");

            string Runs() => $"{line.Buses} all day, {line.RushBuses} in the rush hours";
        }

        /// <summary>Money from which it lies idle: more is laid out at a time, and roads need not wait their turn.</summary>
        private const long Idle = 500_000;
        private bool Rich(Means habit) => Has(habit) && W.Budget.Money >= Idle;

        private int _feederDay = -RoadDays;

        /// <summary>Whether people do not get to work, or take too long, for any other reason than that there is no space to park.</summary>
        private bool Late => Came + KeptByParking < FewAtWork * 100 || Commute > LongCommute;

        /// <summary>What brings more people to the coaches, at a pace of its own: it costs little, and must not take the turn of a road. Nor is it saved up for.</summary>
        private void Feed()
        {
            if (!Late || W.Clock.Day < _feederDay + RoadDays) return;
            if (Beside() == Did.Done || Shuttle() == Did.Done) _feederDay = W.Clock.Day;
        }

        // ---- a terminal beside a full one

        /// <summary>Terminals that got another beside them, and which.</summary>
        private readonly Dictionary<int, int> _besides = [];

        /// <summary>Another terminal for those who have one, where that runs all the coaches it may and is still full. Not while one that was built so does not pay.</summary>
        private Did Beside()
        {
            if (!Has(Means.RushCoaches) || _besides.Values.Any(id => W.Buildings[id] is { Kind: BuildingKind.CoachTerminal } b && !PaysCoaches(b))) return Did.Nothing;
            foreach (var t in Terminals)
            {
                if (_besides.ContainsKey(t.Id) || !PaysCoaches(t) || W.Buses.CoachesOf(t.Id) is not { } line || line.RushBuses < BusNetwork.MaxBuses || line.PeakLoadYesterday < Full) continue;
                var doors = line.Doors.Select(Grid.FromIndex).ToList();
                var people = FromOutside().Where(x => doors.Any(d => d.ManhattanTo(x.Door) <= BusNetwork.WalkRadiusCells)).ToList();
                if (TerminalSite(people) is not var (at, most)) continue;
                if (!Put(at, BuildingKind.CoachTerminal)) return Did.Waits;
                _besides[t.Id] = W.BuildingOn(at)!.Id;
                Say($"coach terminal at {at.X},{at.Y} beside {t.Id}, which is full with {line.RushBuses}, for {most} from outside: {Came}% at work, {Commute} minutes");
                return Did.Done;
            }
            return Did.Nothing;
        }

        // ---- buses on from a terminal

        /// <summary>
        /// A bus line from the door of a terminal to where most of those from outside have no stop. It is for when another terminal will not do: from the one that
        /// loses most, to bring it riders, else from the nearest. One line at a time has to show that it pays.
        /// </summary>
        private Did Shuttle()
        {
            if (!Has(Means.Shuttle) || W.Buses.Lines.Count >= BusNetwork.MaxLines || !W.Buses.Lines.All(Pays)) return Did.Nothing;
            var terminals = Terminals.Where(t => W.Buses.CoachesOf(t.Id) is { Doors.Length: > 0 }).ToList();
            // nobody knows yet how one does that has not seen a midnight
            if (terminals.Count == 0 || terminals.Any(t => W.CoachesOf(t.Id) is not { Balance: not null })) return Did.Nothing;
            _closed.RemoveAll(c => W.Clock.Day >= c.Day + ClosedDays);
            var served = Served().Concat(_closed.SelectMany(c => c.Stops)).ToList();
            const int Walk = BusNetwork.WalkRadiusCells;
            var people = FromOutside().Where(x => !served.Any(s => s.ManhattanTo(x.Door) <= Walk)).ToList();
            if (people.Sum(x => x.People) < WorthAStop) return Did.Nothing;
            var streets = Cells.Where(c => W.Roads.IsRoad(c) && W.WhyNoBusStop(c) == Obstacle.None && !served.Any(s => s.ManhattanTo(c) <= Walk));
            if (Best(streets, c => people.Where(x => x.Door.ManhattanTo(c) <= Walk).Sum(x => x.People)) is not { } to) return Did.Nothing;
            Int2 DoorOf(Building t) => Grid.FromIndex(W.Buses.CoachesOf(t.Id)!.Doors[0]);
            var worst = terminals.MinBy(t => W.CoachesOf(t.Id)!.Value.Balance)!;
            var loses = W.CoachesOf(worst.Id)!.Value.Balance < 0;
            var by = loses ? worst : terminals.MinBy(t => DoorOf(t).ManhattanTo(to))!;
            var from = DoorOf(by);
            if (!W.Buildings.Any(b => b is { Kind: BuildingKind.BusDepot }) && Build(BuildingKind.BusDepot, null) is var depot and not Did.Done) return depot;
            if (!Pay(BusNetwork.StopCost, () => W.ToggleBusStop(to))) return Did.Waits;
            if (!W.CreateBusLine([from, to], false))
            {
                W.ToggleBusStop(to);
                return Did.Nothing;
            }
            var line = W.Buses.Lines[^1];
            StopsAlong(line, from, to);
            var reached = people.Where(x => line.Stops.Any(s => Grid.FromIndex(s).ManhattanTo(x.Door) <= Walk)).Sum(x => x.People);
            Say($"shuttle {line.Id} from terminal {by.Id}{(loses ? $", which loses {-W.CoachesOf(by.Id)!.Value.Balance} a day," : "")} to {to.X},{to.Y}, {line.Stops.Count} stops, for {reached} from outside: {Came}% at work, {Commute} minutes");
            return Did.Done;
        }

        /// <summary>Where one gets on a coach, or on a bus that goes to one.</summary>
        private List<Int2> Served() => [.. W.Buses.Coaches.SelectMany(l => l.Doors).Concat(W.Buses.Lines.SelectMany(l => l.Stops)).Distinct().Select(Grid.FromIndex)];

        // ---- the main street's way in

        private bool _junctionTried;

        /// <summary>Ramps instead of lights where the main street meets the highway, once that is the way in that is jammed most.</summary>
        private Did Junction()
        {
            if (!Has(Means.Junction) || _junctionTried || _jamsAtYesterday.Count == 0 || _jamsAtYesterday.MaxBy(x => x.Value).Key != Entry) return Did.Nothing;
            Int2 at = new(SimWorld.HighwayX, Entry);
            var why = W.WhyNoInterchange(at, InterchangeKind.Trumpet);
            if (why == Obstacle.None)
            {
                var cost = W.QuoteInterchange(at, InterchangeKind.Trumpet);
                if (!Pay(cost, () => W.PlaceInterchange(at, InterchangeKind.Trumpet))) return Did.Waits;
                Say($"interchange at the main street for {cost}, {_jamsAtYesterday[Entry]} jams there: {CameByRoad}% at work, {Commute} minutes");
                _roadDay = W.Clock.Day;
            }
            else Say($"no interchange at the main street: {why}");
            _junctionTried = true;
            return why == Obstacle.None ? Did.Done : Did.Nothing;
        }

        // ---- ways in that are not the highway

        /// <summary>Columns between two roads to the same edge of the map.</summary>
        private const int EdgeApart = 2 * Lattice;
        private readonly List<(int X, bool North)> _edges = [];

        /// <summary>A street of the town carried on to the edge of the map, so that people come in without the highway: where most of those from outside work who have none near yet.</summary>
        private Did EdgeRoad()
        {
            if (!Has(Means.EdgeRoads) || _jamsAtYesterday.Count == 0) return Did.Nothing;
            var people = FromOutside();
            var best = (X: 0, North: false, To: 0, People: ManyFromOutside - 1);
            for (var x = X0; x < Grid.Size - 1; x += Lattice)
                foreach (var north in new[] { true, false })
                {
                    if (_edges.Any(e => e.North == north && Math.Abs(e.X - x) < EdgeApart)) continue;
                    var side = people.Where(p => p.Door.Y < Entry == north).ToList();
                    var near = side.Where(p => Math.Abs(p.Door.X - x) <= EdgeApart && !_edges.Any(e => e.North == north && Math.Abs(e.X - p.Door.X) <= EdgeApart)).Sum(p => p.People);
                    if (near <= best.People) continue;
                    int step = north ? 1 : -1, y = north ? 0 : Grid.Size - 1;
                    while (y != Entry && !W.Roads.IsRoad(new Int2(x, y))) y += step;
                    if (y == Entry || y == 0 || y == Grid.Size - 1 || W.WhyNoRoad(new(x, north ? 0 : Grid.Size - 1), new(x, y), 6) != Obstacle.None) continue;
                    best = (x, north, y, near);
                }
            if (best.To == 0) return Did.Nothing;
            Int2 edge = new(best.X, best.North ? 0 : Grid.Size - 1), street = new(best.X, best.To), main = new(best.X, Entry + (best.North ? -1 : 1));
            // on through town as wide as the street can be
            var on = W.WhyNoRoad(street, main, 4) == Obstacle.None && Between(street, main).All(c => W.Roads.IsRoad(c) && !W.Roads.Walkway[Grid.Index(c)] && Lanes(c.X, c.Y) <= 4);
            var cost = W.QuoteRoad(edge, street, 6) + (on ? W.QuoteRoad(street, main, 4) : 0);
            if (!Pay(cost, () => W.PlaceRoad(edge, street, 6) && (!on || W.PlaceRoad(street, main, 4)))) return Did.Waits;
            _edges.Add((best.X, best.North));
            _roadDay = W.Clock.Day;
            Say($"edge road {(best.North ? "north" : "south")} at column {best.X} for {cost}, {best.People} from outside work near it: {CameByRoad}% at work, {Commute} minutes");
            return Did.Done;
        }

        // ---- two streets, one way each

        /// <param name="A">Where the jammed street is driven from, and <paramref name="B"/>, to; the street beside it goes from <paramref name="C"/> to <paramref name="D"/>.</param>
        private sealed record Pair(Int2 A, Int2 B, Int2 C, Int2 D);

        private (Pair Pair, int Day, int Around, int Town, int Came)? _trial;
        /// <summary>The same for each of the last few days.</summary>
        private readonly List<Dictionary<int, int>> _linkJamsByDay = [];
        /// <summary>Streets of such pairs, and those that lead from one to the other: nothing else is to be made of them.</summary>
        private readonly HashSet<Int2> _kept = [];
        /// <summary>Stretches not to be tried before a day.</summary>
        private readonly Dictionary<(Int2, Int2), int> _notBefore = [];
        /// <summary>Hours each stretch of road in town was jammed, by its link.</summary>
        private Dictionary<int, int> _linkJams = [], _linkJamsYesterday = [];
        private int _pairsKept, _pairsUndone, _pairsFailed;
        private bool _toldStreets;

        private int TownLately => _jamsByDay.Count == 0 ? 0 : (int)Math.Round(_jamsByDay.TakeLast(LookBack).Average(x => x.Town));

        /// <summary>Hours of jams over the last few days on both streets of a pair and close by.</summary>
        private int Around(Pair pair)
        {
            List<Int2> streets = [.. Between(pair.A, pair.B), .. Between(pair.C, pair.D)];
            return _linkJamsByDay.TakeLast(LookBack).Sum(day => day.Where(x => Grid.FromIndex(RoadNetwork.LinkFrom(x.Key)) is var at && streets.Any(s => s.ManhattanTo(at) <= PairAround)).Sum(x => x.Value));
        }

        private static List<Int2> Between(Int2 a, Int2 b)
        {
            Int2 step = new(Math.Sign(b.X - a.X), Math.Sign(b.Y - a.Y));
            var cells = new List<Int2> { a };
            for (var c = a; c != b;) cells.Add(c = new(c.X + step.X, c.Y + step.Y));
            return cells;
        }

        /// <summary>Hours of jams along a stretch for those who drive it from a to b.</summary>
        private int JamsAlong(Int2 a, Int2 b)
        {
            var d = b.X > a.X ? Dir4.E : b.X < a.X ? Dir4.W : b.Y > a.Y ? Dir4.S : Dir4.N;
            return Between(a, b).SkipLast(1).Sum(c => _linkJamsYesterday.GetValueOrDefault(RoadNetwork.LinkId(Grid.Index(c), (int)d)));
        }

        /// <summary>An open street driven both ways that nothing special is on, with streets across at both its ends.</summary>
        private bool Plain(Int2 a, Int2 b)
        {
            foreach (var c in Between(a, b))
            {
                if (!Grid.InBounds(c) || _kept.Contains(c)) return false;
                var i = Grid.Index(c);
                var end = c == a || c == b;
                if (!W.Roads.IsRoad(c) || W.Roads.Walkway[i] || W.Roads.Highway[i] || W.Roads.IsRamp(i) || W.Roads.IsBeside(i) || W.Roads.OneWay[i] >= 0 || end != (end && W.Roads.IsIntersection(i)) || !end && W.Roads.RoundaboutAt(c) is not null) return false;
            }
            return W.WhyNoOneWay(a, b, false) == Obstacle.None && W.WhyNoOneWay(b, a, false) == Obstacle.None;
        }

        /// <summary>Whether roads may still be laid over a stretch of this street, which would open it both ways: the main street until it is wide, the first streets of the lattice while elevated roads may come down there.</summary>
        private bool MayChange(Int2 a, Int2 b)
        {
            if (a.X == b.X) return a.X == X0;
            if (a.Y == Entry) return !_widened;
            return !_noMoreDecks && Math.Min(a.X, b.X) < DeckTown && Math.Abs(a.Y - Entry) >= DeckFromStreet;
        }

        /// <summary>The most jammed street in town driven one way only, the way that was jammed, and the street beside it the other way. On trial: see <see cref="SettlePair"/>.</summary>
        private Did OneWays()
        {
            if (!Has(Means.OneWay) || _pairsFailed >= PairFails || _trial is not null || _judged is not null) return Did.Nothing;
            var doors = _jamsAtYesterday.Values.DefaultIfEmpty().Max();
            if (_jamsInTownYesterday <= doors) return Did.Nothing;
            var found = new List<(Int2 A, Int2 B, int Jams)>();
            foreach (var along in new[] { new Int2(1, 0), new Int2(0, 1) })
                for (var x = X0; x < Grid.Size; x += Lattice)
                    for (var j = 0; j <= Rows; j++)
                        for (var far = ShortestPair; far <= LongestPair; far += Lattice)
                        {
                            Int2 a = new(x, FirstRow + j * Lattice), b = new(a.X + along.X * far, a.Y + along.Y * far);
                            if (!Grid.InBounds(b)) break;
                            if (JamsAlong(a, b) + JamsAlong(b, a) is var jams && jams < RingFrom || MayChange(a, b) || _notBefore.GetValueOrDefault((a, b)) > W.Clock.Day || !Plain(a, b)) continue;
                            found.Add((a, b, jams));
                        }
            foreach (var (a, b, jams) in found.OrderByDescending(f => f.Jams).ThenBy(f => f.A.ManhattanTo(f.B)).ThenBy(f => Grid.Index(f.A)).ThenBy(f => Grid.Index(f.B)))
            {
                var across = a.X == b.X ? new Int2(1, 0) : new Int2(0, 1);
                var beside = new[] { -1, 1, -2, 2 }.Select(k => (C: new Int2(a.X + across.X * k * Lattice, a.Y + across.Y * k * Lattice), D: new Int2(b.X + across.X * k * Lattice, b.Y + across.Y * k * Lattice), Far: Math.Abs(k)))
                    .Where(s => Grid.InBounds(s.C) && Grid.InBounds(s.D) && !MayChange(s.C, s.D) && Plain(s.C, s.D) && Leads(a, s.C) && Leads(b, s.D))
                    .OrderBy(s => Math.Abs(WidthOf(a, b) - WidthOf(s.C, s.D))).ThenBy(s => s.Far).ToList();
                if (beside.Count == 0) continue;
                var (c, d, _) = beside[0];
                // who was jammed stays, the others go round
                var pair = JamsAlong(a, b) >= JamsAlong(b, a) ? new Pair(a, b, d, c) : new Pair(b, a, c, d);
                var ran = Running();
                if (!W.PlaceOneWay(pair.A, pair.B, false)) continue;
                if (!W.PlaceOneWay(pair.C, pair.D, false))
                {
                    W.PlaceOneWay(pair.A, pair.B, false);
                    continue;
                }
                if (Running() < ran)
                {
                    Undo(pair);
                    _notBefore[(a, b)] = int.MaxValue;
                    Say($"no one-way streets from {pair.A.X},{pair.A.Y} to {pair.B.X},{pair.B.Y}: buses or coaches could not run");
                    continue;
                }
                foreach (var street in new[] { (a, b), (c, d), (a, c), (b, d) }) _kept.UnionWith(Between(street.Item1, street.Item2));
                _trial = (pair, W.Clock.Day, Around(pair), TownLately, CameByRoad);
                _toldStreets = false;
                Say($"one way from {pair.A.X},{pair.A.Y} to {pair.B.X},{pair.B.Y} and back from {pair.C.X},{pair.C.Y} to {pair.D.X},{pair.D.Y}, {jams} jams there, {_jamsInTownYesterday} in town and {doors} at the worst way in: {CameByRoad}% at work, {Commute} minutes");
                return Did.Done;
            }
            if (!_toldStreets) Say($"no two streets to drive one way each: {_jamsInTownYesterday} jams in town and {doors} at the worst way in, {found.Count} jammed stretches with none beside them");
            _toldStreets = true;
            return Did.Nothing;

            int WidthOf(Int2 from, Int2 to) => Lanes(Between(from, to)[1].X, Between(from, to)[1].Y);
            bool Leads(Int2 from, Int2 to) => Between(from, to).All(x => W.Roads.IsRoad(x) && Grid.Index(x) is var i && !W.Roads.Walkway[i] && !W.Roads.Highway[i] && W.Roads.OneWay[i] < 0);
        }

        /// <summary>Lines, of buses and of coaches, that can be driven from end to end.</summary>
        private int Running()
        {
            var way = new List<int>();
            return Terminals.Count(t => W.CoachesOf(t.Id) is { Trouble: CoachTrouble.None }) + W.Buses.Lines.Count(l =>
            {
                W.BusRoutePath(l, way);
                // a leg no road leads along ends where it began
                var leg = 0;
                foreach (var c in way)
                {
                    if (c >= 0) { leg++; continue; }
                    if (leg < 2) return false;
                    leg = 0;
                }
                return true;
            });
        }

        /// <summary>Laid once more the same way, a one-way street is open both ways.</summary>
        private void Undo(Pair pair)
        {
            foreach (var (a, b) in new[] { (pair.A, pair.B), (pair.C, pair.D) })
            {
                if (W.RunsOneWay(a, b, false)) W.PlaceOneWay(a, b, false);
                if (Between(a, b).Any(c => W.Roads.OneWay[Grid.Index(c)] >= 0)) Say($"still one way from {a.X},{a.Y} to {b.X},{b.Y}");
            }
        }

        /// <summary>What the last pair did for the jams in town; one that did nothing is opened both ways again.</summary>
        private void SettlePair()
        {
            if (_trial is not { } then || W.Clock.Day < then.Day + PairDays) return;
            _trial = null;
            var pair = then.Pair;
            var around = Around(pair);
            var helped = around * 100 <= then.Around * (100 - PairHelps) && TownLately <= then.Town && CameByRoad > then.Came - PairCosts;
            if (helped) (_pairsKept, _pairsFailed) = (_pairsKept + 1, 0);
            else
            {
                Undo(pair);
                foreach (var street in new[] { (pair.A, pair.B), (pair.C, pair.D), (pair.A, pair.D), (pair.B, pair.C) }) _kept.ExceptWith(Between(street.Item1, street.Item2));
                _notBefore[(pair.A, pair.B)] = _notBefore[(pair.B, pair.A)] = W.Clock.Day + PairAgain;
                (_pairsUndone, _pairsFailed) = (_pairsUndone + 1, _pairsFailed + 1);
            }
            Say($"one way from {pair.A.X},{pair.A.Y} after {PairDays} days: {then.Around} to {around} jams there in {LookBack} days, {then.Town} to {TownLately} jams in town, {then.Came}% to {CameByRoad}% at work{(helped ? "" : ", both ways again")}{(_pairsFailed >= PairFails ? ", no more of them" : "")}");
        }

        // ---- what it does

        private int _blocksBefore, _idleResting, _idleElse;
        private readonly List<(long Net, int Changed, int Near)> _byCause = [];

        /// <summary>In the morning, before anything is done: whether yesterday brought a new block.</summary>
        private void CountIdle()
        {
            if (W.Clock.Day > 30 && Blocks == _blocksBefore)
            {
                if (_resting) _idleResting++;
                else _idleElse++;
            }
            _blocksBefore = Blocks;
        }

        private void CountCauses()
        {
            if (!_style.Highways) return;
            var served = Served();
            int all = 0, near = 0;
            foreach (var b in W.Buildings)
            {
                if (b is not { Kind: BuildingKind.Zoned, AccessCell: >= 0 } || b.Zone == ZoneType.Residential) continue;
                var outside = W.StaffOf(b).Outside;
                all += outside;
                if (served.Any(d => d.ManhattanTo(Grid.FromIndex(b.AccessCell)) <= BusNetwork.WalkRadiusCells)) near += outside;
            }
            var net = W.Buses.Lines.Sum(l => (long)l.RidersYesterday * BusNetwork.Fare - l.Upkeep) - W.Buildings.Count(b => b is { Kind: BuildingKind.BusDepot }) * (long)Specs.BusDepotUpkeep;
            _byCause.Add((net, _changedYesterday, near * 100 / Math.Max(1, all)));
        }

        public Causes CausesNow
        {
            get
            {
                var last = _byCause.TakeLast(7).ToList();
                long Mean(Func<(long Net, int Changed, int Near), long> of) => last.Count == 0 ? 0 : (long)Math.Round(last.Average(of));
                return new(W.Buses.Coaches.Concat(W.Buses.Lines).Sum(l => l.RushBuses - l.Buses), _besides.Count, _style.Highways ? W.Buses.Lines.Count : 0, Mean(x => x.Net), (int)Mean(x => x.Changed), (int)Mean(x => x.Near), _pairsKept, _pairsUndone, _idleResting, _idleElse);
            }
        }

        private string CausesToday => !_style.Highways || W.Buses.Lines.Count == 0 ? "" : $", {W.Buses.Lines.Count} shuttles net {_byCause[^1].Net}, {_changedYesterday} from outside on them, {_byCause[^1].Near}% of outsiders by a stop";
    }
}
