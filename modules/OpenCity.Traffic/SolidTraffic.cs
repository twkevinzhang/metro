namespace OpenCity.Sim;

/// <summary>A vehicle on the road. There is no other record of its trip: where it stands, the trip stands.</summary>
public sealed class Car : RigidBody
{
    public int Seed, Owner, Origin, Dest, Lane;
    public byte Kind;
    /// <summary>No road led on any more: it is on its way back to where it came from.</summary>
    public bool TurnedBack;
    /// <summary>Called home while driving away from it: it has yet to turn round.</summary>
    internal bool Homing;
    public double Started;
    /// <summary>The buildings it comes out of and goes into.</summary>
    internal LotEnds Ends = LotEnds.Street;
    /// <summary>Why its trip is lost, once it is.</summary>
    internal TripOutcome Lost;
    /// <summary>Seconds since it last got on.</summary>
    public float Still;
    /// <summary>Seconds it has not moved at all: any getting on, however short, starts them again.</summary>
    internal float Stuck;

    internal Leg Leg = null!;
    internal float Along, Lat, Arrive;
    internal int Want;
    /// <summary>Set once the junction ahead has let it in: the way across, and what follows.</summary>
    internal bool Granted, Crossing;
    /// <summary>That way leads round a small roundabout.</summary>
    internal bool Rounds;
    internal (float x, float y)[] Way = [];
    /// <summary>Length of each piece of <see cref="Way"/>, ending at the point of the same index.</summary>
    internal float[] Pieces = [];
    /// <summary>Between the street and a building, or turning round in the street: <see cref="Way"/> leads there.</summary>
    internal Pull Pull;
    /// <summary>Side of the street it goes in at: 1 right, -1 left, 2 straight ahead where the street ends or bends away, 0 it just stops.</summary>
    internal int Side;
    /// <summary>It crosses the way of the oncoming traffic to get in there.</summary>
    internal bool Cuts;
    /// <summary>Stands at its stop until it is sent on; and the link it then wants to turn round to.</summary>
    internal bool Standing;
    internal int Around = -1;
    internal float WayLength, Walked, Enter;
    /// <summary>Where along its street the way over the junction begins, and how much of that way lies beyond the junction.</summary>
    internal float WayFrom, Tail;
    internal Leg? Then;
    internal int ThenLane;
    internal float NoRoom, Back;
    /// <summary>Seconds it has been first in line to pull out of its lot, into the lane it is to turn left from.</summary>
    internal float Held;
    /// <summary>The speed it eases off to while somebody alongside keeps it out of the lane it has to turn from.</summary>
    internal float Ease = float.PositiveInfinity;
    /// <summary>How it was steering when it fell asleep: what it then sees ahead lies along that curve.</summary>
    internal float SleepBend;
    /// <summary>How far it has come along its way this step; worked out for everybody before anybody's trip moves on.</summary>
    internal float Moved;
    /// <summary>Was seen to move this step: sleepers that would see it wake.</summary>
    internal bool Stirred;
    internal float Left => Leg.Length - Along;
}

internal enum Pull : byte { None, Out, In }

/// <summary>A stretch of road without a choice: from where a vehicle comes onto it to the next junction or dead end.</summary>
internal sealed class Leg
{
    public int[] Links = [];
    public float Length;
    /// <summary>The last link; every leg that runs into the same junction the same way shares it.</summary>
    public int End;
    public int Cell;
    /// <summary>It comes from where lanes part or meet for a ramp, or leads there: its lanes move over, and whoever joins one does so on the way.</summary>
    public bool Drifts;
}

/// <summary>
/// Traffic made of single vehicles and nothing else. Each is driven by somebody who keeps to a lane, brakes for what is ahead
/// and does not enter a junction that cannot be left again. Nothing but their drivers keeps them apart: where two do end up in
/// each other's way they go through one another, and nobody is pushed. Nobody is ever moved, and unless <see cref="GivesUpAfter"/>
/// says so nobody is taken off the road either: a jam stays until it dissolves or the streets are changed.
/// </summary>
public sealed class SolidTraffic
{
    /// <summary>Seconds a step lasts: one step to a tick of the clock. Nobody is held apart from anybody between two steps any more, so nothing needs them shorter.</summary>
    public const float StepSeconds = 1 / 5f;
    private const float Grip = 8f, Brake = 5f, Engine = 4f, Gap = 1.2f, GreenMost = 25f, Patience = 30f;
    /// <summary>Speed round a corner, on the way in or out of a building, and of those who come in from beyond the map; metres a second.</summary>
    private const float CornerSpeed = 7f, LotSpeed = 5f, EntrySpeed = 10f;
    /// <summary>Seconds of standing after which one gets out at the kerb instead of driving in, and after which a junction takes back its leave to cross.</summary>
    private const float KerbAfter = 10f, LeaveLapses = 12f;
    /// <summary>Seconds of standing after which a bus turns round though somebody comes, and after which it drives on instead.</summary>
    private const float TurnBoldly = 20f, TurnNoMore = 40f;
    /// <summary>Seconds after which one who would pull straight out into the lane to turn left from takes the outermost after all, rather than hold up those behind him.</summary>
    private const float OutBoldly = 30f;
    /// <summary>How much of a link's speed is taken from each vehicle at each step, 15% a second, and the least it can be.</summary>
    private const float SpeedWeight = 0.15f * StepSeconds, SpeedLeast = 0.3f;
    /// <summary>How far a road nobody is on gets back to its speed limit at each refresh.</summary>
    internal const float Recovery = 0.5f;

    /// <summary>Steps between two tries to let the next vehicle out of a building, and between two tries of a bus to turn round: a third of a second or so.</summary>
    private const int DepartSteps = (int)(1 / 3f / StepSeconds + 0.5f), TurnSteps = DepartSteps;

    /// <summary>Metres they stay clear of the edge of the road that crosses, and of the middle of the painted line before it.</summary>
    private const float LineSetback = 1.5f, BehindLine = 0.75f;
    /// <summary>A driver asks to be let into a junction this many metres before he would have to brake for it.</summary>
    private const float AskAhead = 6f;
    /// <summary>Metres past his place at the line from which a driver counts as pushed into the junction, and is let through first.</summary>
    private const float PushedOver = 1.5f;
    /// <summary>Seconds of standing in a junction after which those who touch somebody there and wait for him to go may go themselves.</summary>
    private const float HeldUpInside = 10f;

    /// <summary>Metres, and seconds of their driving, that those who come the other way have to be off for somebody to cut across them.</summary>
    private const float OncomingMetres = 3f, OncomingSeconds = 2.5f;
    /// <summary>Seconds of its driving that a bus on the lane beside has to be behind for somebody to turn across that lane.</summary>
    private const float BusLaneSeconds = 2f;

    /// <summary>Share of the grip on the road that a driver uses up in a turn: it sets how fast he takes it.</summary>
    private const float GripInTurns = 0.6f;
    /// <summary>Metres a second for every metre left that a driver rolls up to where he stops, at most.</summary>
    private const float RollUp = 2f;
    /// <summary>Metres, and seconds of his driving, that a driver looks ahead for a bend, and how many radians the road has to turn by there for him to slow down.</summary>
    private const float BendMetres = 4f, BendSeconds = 1.2f, BendTurn = 0.35f;

    /// <summary>Metres a driver leaves to whoever stands before him.</summary>
    private const float StandOff = 0.8f;
    /// <summary>Share of the brakes a driver counts on behind somebody else, and share of the other's speed he keeps to when he is too close already.</summary>
    private const float BrakeShare = 0.8f, TooCloseShare = 0.8f;
    /// <summary>Seconds of standing after which one drives on through somebody who stands across his way, and the metres a second he does that at. Nobody is pushed: vehicles go through one another.</summary>
    private const float NoseAfter = 4f, NoseSpeed = 2f;
    /// <summary>Metres a second at which one backs.</summary>
    private const float BackSpeed = 2f;
    /// <summary>Seconds one backs to get round to what lies beside or behind him.</summary>
    private const float BackToTurn = 1.5f;

    /// <summary>Metres a second above which a vehicle counts as getting on, and how many times as fast as they came up its seconds of standing then go.</summary>
    private const float GetsOn = 0.3f, StandingForgotten = 5f;
    /// <summary>Lanes are changed above this many metres a second, no nearer to the stop line than so many metres, and only into a gap that lasts so many seconds at the speeds of the two.</summary>
    private const float ChangeSpeed = 0.5f, ChangeBefore = 14f, ChangeSeconds = 1.5f;
    /// <summary>Metres short of the stop line within which a driver kept out of the lane he has to turn from eases off for it.
    /// Further back there is time yet, and a whole street of drivers easing off would thin out every jam in town.</summary>
    private const float EaseWithin = 150f;
    /// <summary>Metres to the side for every metre driven while changing lanes.</summary>
    private const float ChangeSlant = 0.2f;
    /// <summary>The same beside a ramp, where the lanes themselves move over.</summary>
    private const float DriftSlant = 0.35f;

    private sealed class Junction
    {
        public int Cell, Approach = -1;
        public float Since;
        public readonly List<Car> Inside = [];
        public readonly List<Car> Heads = [];
    }

    public static float LengthOf(byte kind) => kind switch { VehicleKinds.Bus => 11f, VehicleKinds.Truck or VehicleKinds.Garbage or VehicleKinds.FireEngine => 6.6f, VehicleKinds.Ambulance => 5.4f, _ => 4.4f };
    public static float WidthOf(byte kind) => kind is VehicleKinds.Bus or VehicleKinds.Truck or VehicleKinds.Garbage or VehicleKinds.FireEngine ? 2.5f : 1.8f;

    private readonly RoadNetwork _roads;
    private readonly RigidBodies<Car> _bodies = new();
    private readonly Dictionary<int, Leg> _legs = [], _turningLegs = [];
    private readonly Dictionary<int, List<Car>> _onLeg = [];
    private readonly Dictionary<int, Junction> _junctions = [];
    private readonly Dictionary<int, List<Car>> _leaving = [];
    private readonly Dictionary<int, Car> _standing = [];
    private readonly float[] _speed;
    private readonly Func<byte, Pathfinder> _paths;
    private readonly Arterials _arterials;
    private bool _fixedSignals;
    private int _version = -1, _seeds;
    private long _steps;

    /// <param name="speed">Per link, how fast traffic has lately been there; 0 where nobody was.</param>
    /// <param name="paths">The way each kind of vehicle goes.</param>
    public SolidTraffic(RoadNetwork roads, float[] speed, Func<byte, Pathfinder> paths)
    {
        (_roads, _speed, _paths) = (roads, speed, paths);
        (_drive, _measure, _stir, _rouse) = (Drive, Measure, Stirs, Rouses);
        _arterials = new Arterials(roads);
        roads.SetArterialsCount(false);
    }

    public double Now { get; set; }

    /// <summary>Seconds of a fixed light's round: each street has half of it green, but for those with priority.</summary>
    public double SignalCycle { get; set; } = 20;
    /// <summary>Every junction keeps to a fixed round instead of giving green to whoever waits.</summary>
    public bool FixedSignals
    {
        get => _fixedSignals;
        set => _roads.SetArterialsCount(_fixedSignals = value);
    }
    /// <summary>
    /// Seconds without moving at all after which a driver gives the trip up: the vehicle is gone from the road and the trip is
    /// lost as <see cref="TripOutcome.GaveUp"/>. The same as in a time jump, where traffic is reckoned. 0, and nobody ever does. A bus at its stop is not waiting for the road.
    /// </summary>
    public float GivesUpAfter { get; set; } = 180;
    /// <summary>
    /// Seconds of his own driving that a driver keeps behind whoever is ahead, on top of the room he needs to brake. 0 as the
    /// game has it: the more, the fewer get over a stop line in one green.
    /// </summary>
    public float FollowSeconds { get; set; }
    /// <summary>How many have given up so far, by kind of vehicle.</summary>
    public int[] GaveUp { get; } = new int[VehicleKinds.Ambulance + 1];

    /// <inheritdoc cref="SignalTimetable.GreenAt"/>
    public bool GreenAt(int cell, int dir, double now) => (dir & 1) == _arterials.GreenAxis(cell, now, SignalCycle);

    /// <inheritdoc cref="SignalTimetable.NextGreen"/>
    public double NextGreen(int cell, int dir, double t) => _arterials.NextGreen(cell, dir, t, SignalCycle);

    /// <inheritdoc cref="Arterials.Roads"/>
    public List<(Dir4 Way, IReadOnlyList<int> Road)> ArterialRoads() => _arterials.Roads();

    public IReadOnlyList<Car> Cars => _bodies.All;
    /// <summary>Vehicles still in their lots because the street before them is full.</summary>
    public int Waiting { get; private set; }
    public Action<Car>? OnArrive { get; set; }
    /// <summary>Cells where a vehicle that arrives drives on off the map, and one that sets off comes in at speed.</summary>
    public bool[] Exits { get; init; } = new bool[RoadNetwork.NodeCount];
    /// <summary>The number of the building on each cell, -1 where there is none.</summary>
    public int[] Lots { get; } = [.. Enumerable.Repeat(-1, Grid.CellCount)];
    /// <summary>No road leads to the destination, or the road under the vehicle was torn up.</summary>
    public Action<Car>? OnLost { get; set; }

    public float LinkSpeed(int link) => _speed[link] > 0 ? _speed[link] : _roads.SpeedLimit(link);
    public int Overlaps(float scrape) => _bodies.Overlaps(scrape);

    /// <summary>A trip is timed from <paramref name="start"/>; <paramref name="seed"/> keeps the looks of a vehicle already seen.</summary>
    public void Send(int origin, int dest, byte kind, int owner, double start, int seed = 0, LotEnds? ends = null)
    {
        var lots = ends ?? LotEnds.Street;
        if (_standing.Remove(owner, out var there))
        {
            (there.Standing, there.Origin, there.Dest, there.Started, there.TurnedBack, there.Ends) = (false, origin, dest, start, false, lots);
            var on = _paths(kind).NextLink(origin, dest);
            if (on < 0)
            {
                _bodies.All.Remove(there);
                _gone.Add((there.X, there.Y));
                _onLeg[there.Leg.End].Remove(there);
                _bodies.Index();
                Lose(there, TripOutcome.NoRoute);
                return;
            }
            Aim(there);
            (there.Still, there.Stuck) = (0, 0);
            // its way leads back: round the block if that is near, else it turns where it stands
            if (!_roads.IsIntersection(origin) && !_roads.IsBeside(origin) && Turn(LinkOf(there), on) == 2 && (there.Left > RoundTheBlock || Exits[there.Leg.Cell])) (there.Around, there.Arrive) = (on, there.Along);
            return;
        }
        var c = new Car { Seed = seed != 0 ? seed : ++_seeds, Owner = owner, Origin = origin, Dest = dest, Kind = kind, Started = start, Ends = lots };
        c.Shape(LengthOf(kind), WidthOf(kind));
        if (_paths(kind).NextLink(origin, dest) < 0)
        {
            Lose(c, TripOutcome.NoRoute);
            return;
        }
        if (!_leaving.TryGetValue(origin, out var q)) _leaving[origin] = q = [];
        // whoever is on duty does not wait behind parked cars
        if (kind is VehicleKinds.Bus or VehicleKinds.Police or VehicleKinds.FireEngine or VehicleKinds.Ambulance) q.Insert(0, c);
        else q.Add(c);
        Waiting++;
    }

    private void Lose(Car c, TripOutcome why)
    {
        c.Lost = why;
        OnLost?.Invoke(c);
    }

    public void Step()
    {
        Now += StepSeconds;
        _steps++;
        if (_version != _roads.Version) Rebuild();
        if (_steps % DepartSteps == 0) Depart();
        Direct();
        Wake();
        // each driver only looks at where the others are and sets his own controls: who drives on which core changes nothing
        Awake(_drive);
        foreach (var c in _bodies.All) (c.Vx, c.Vy, c.W) = c.Asleep ? (0, 0, 0) : (c.NextVx, c.NextVy, c.NextW);
        _bodies.Step(StepSeconds);
        Awake(_measure);
        var gone = false;
        for (var i = _bodies.All.Count - 1; i >= 0; i--)
        {
            var c = _bodies.All[i];
            Progress(c);
            if (GivesUpAfter > 0 && c.Stuck >= GivesUpAfter && !c.Standing)
            {
                Remove(c, i);
                gone = true;
                GaveUp[c.Kind]++;
                Lose(c, TripOutcome.GaveUp);
                continue;
            }
            if (c.Homing && _steps % TurnSteps == 0) TryTurnBack(c);
            if (c.Pull == Pull.In ? c.Walked < c.WayLength : c.Pull == Pull.Out || c.Standing || c.Crossing || c.Along < c.Arrive - 1.5f) continue;
            // who has just left is not to be looked at any more
            if (gone) _bodies.Index();
            gone = false;
            if (c.Around >= 0)
            {
                if (_steps % TurnSteps == 0) TurnRound(c);
                continue;
            }
            if (c.Kind == VehicleKinds.Bus && c.Side == 0 && !c.Ends.Leaves)
            {
                c.Standing = true;
                _standing[c.Owner] = c;
                OnArrive?.Invoke(c);
                continue;
            }
            // unless the building has gone since it was sent
            if (c.Pull == Pull.None && c.Side != 0 && LotAt(new(c.Dest, c.Ends.ToSide)) == c.Ends.ToLot)
            {
                if (GoesIn(c)) continue;
                // no gap in the oncoming traffic: after a while they get out at the kerb, rather than hold up everybody
                if (c.Still < KerbAfter) continue;
            }
            Remove(c, i);
            gone = true;
            OnArrive?.Invoke(c);
        }
        if (gone) _bodies.Index();
    }

    private void Remove(Car c, int i)
    {
        _gone.Add((c.X, c.Y));
        _bodies.All.RemoveAt(i);
        // who turns off into a building has left the street already, and since the streets changed there may be no list of those on it
        if (c.Pull != Pull.In) _onLeg[c.Leg.End].Remove(c);
        if (c.Standing) _standing.Remove(c.Owner);
        if (c.Granted && _junctions.TryGetValue(c.Leg.Cell, out var j)) j.Inside.Remove(c);
    }

    /// <summary>Roads nobody is on are soon taken for free again.</summary>
    public void Refresh()
    {
        var busy = new HashSet<int>();
        foreach (var c in _bodies.All) busy.Add(LinkOf(c));
        for (var l = 0; l < _speed.Length; l++)
            if (_speed[l] > 0 && !busy.Contains(l)) _speed[l] += (_roads.SpeedLimit(l) - _speed[l]) * Recovery;
    }

    /// <summary>The link a vehicle is on; while it crosses a junction, the one it makes for.</summary>
    public static int LinkOf(Car c) => c.Crossing ? c.Then!.Links[0] : c.Leg.Links[LinkAt(c.Leg, c.Along)];

    /// <summary>The road a vehicle is nearest to the middle of.</summary>
    public int NodeOf(Car c) => !c.Crossing && c.Along % RoadNetwork.LinkLength > RoadNetwork.LinkLength / 2 ? _roads.LinkTo(LinkOf(c)) : RoadNetwork.LinkFrom(LinkOf(c));

    /// <summary>The direction of the street that has its turn at a junction.</summary>
    private int Going(int cell) => _junctions.TryGetValue(cell, out var j) && j.Approach >= 0 ? _roads.Way(j.Approach) : 0;

    /// <summary>Whether whoever comes into a junction in this direction has green: the street whose turn it is, once the other has cleared it.</summary>
    public bool Light(int cell, int dir) => _roads.IsMerge(cell) || AtWalkway(cell) || _roads.IsSmallRoundabout(cell) || (FixedSignals ? GreenAt(cell, dir, Now) :
        ((Going(cell) ^ dir) & 1) == 0 && !(_junctions.TryGetValue(cell, out var j) && j.Inside.Exists(c => ((_roads.Way(c.Leg.End) ^ dir) & 1) == 1)));

    /// <summary>Whether only those who turn into a walkway, or out of one, have a choice here: there are no lights, and whoever finds a gap goes.</summary>
    private bool AtWalkway(int cell) => _roads.WalkwayCells > 0 && (_roads.Walkway[cell] || !_roads.IsIntersection(cell) && _roads.MeetsWalkway(cell));

    /// <summary>How far down a link its traffic light stands where no stop line is painted.</summary>
    public float LightAt(int link) => RoadNetwork.LinkLength - _roads.HalfAcross(_roads.LinkTo(link), _roads.Way(link)) - LineSetback;

    /// <summary>Whether a vehicle that stands at its stop is this owner's.</summary>
    public bool Stands(int owner) => _standing.ContainsKey(owner);

    /// <summary>Vehicles that wait to get on to the road from this cell.</summary>
    public int WaitingAt(int cell) => _leaving.TryGetValue(cell, out var q) ? q.Count : 0;

    /// <summary>Has those still in their lots leave by another door, and those on the road come home by it; null for the one they have.</summary>
    public void MoveOut(Func<Car, Footing?> pick)
    {
        foreach (var c in _bodies.All) Take(c);
        foreach (var q in _leaving.Values.ToArray())
        foreach (var c in q.ToArray())
        {
            if (!Take(c)) continue;
            q.Remove(c);
            if (!_leaving.TryGetValue(c.Origin, out var other)) _leaving[c.Origin] = other = [];
            other.Add(c);
        }

        bool Take(Car c)
        {
            if (pick(c) is not { } door) return false;
            (c.Origin, c.Ends) = (door.Cell, c.Ends with { FromSide = door.Side });
            return true;
        }
    }

    /// <summary>Vehicles still in their lots.</summary>
    public IEnumerable<Car> Parked => _leaving.Values.SelectMany(q => q);

    /// <summary>Takes vehicles off the road, or out of their lots, without telling anyone.</summary>
    public void Remove(Predicate<Car> match)
    {
        for (var i = _bodies.All.Count - 1; i >= 0; i--)
            if (match(_bodies.All[i])) Remove(_bodies.All[i], i);
        foreach (var q in _leaving.Values) Waiting -= q.RemoveAll(match);
        _bodies.Index();
    }

    /// <summary>Vehicles of these owners still in their lots stay there, and those on the road make for where they set out from.</summary>
    /// <param name="wayOut">A gate to leave by, from a cell, when the one come in by cannot be driven out of.</param>
    /// <param name="never">Gets the owners of those that stayed.</param>
    public void CallBack(IReadOnlySet<int> owners, Func<int, int, int> wayOut, List<int> never)
    {
        foreach (var q in _leaving.Values)
            Waiting -= q.RemoveAll(c =>
            {
                if (!owners.Contains(c.Owner)) return false;
                never.Add(c.Owner);
                return true;
            });
        foreach (var c in _bodies.All)
        {
            // one that is turning in where it was going is as good as there
            if (!owners.Contains(c.Owner) || c.Pull == Pull.In || c.Around >= 0) continue;
            var ahead = _roads.LinkTo(LinkOf(c));
            var home = c.Origin;
            if (ahead != home && _paths(c.Kind).NextLink(ahead, home) < 0) home = Exits[c.Origin] ? wayOut(ahead, c.Owner) : -1;
            if (home < 0) continue;
            c.Ends = home == c.Origin ? c.Ends.Back : LotEnds.Street;
            (c.Dest, c.Homing) = (home, true);
            Aim(c);
        }
    }

    /// <summary>Sends vehicles somewhere else from where they are; cell -1 leaves them as they are.</summary>
    public void Redirect(Func<Car, int, Footing> pick)
    {
        foreach (var c in _bodies.All) c.Asleep = false;
        foreach (var c in Parked) GoTo(c, pick(c, c.Origin));
        foreach (var c in _bodies.All) GoTo(c, pick(c, _roads.LinkTo(LinkOf(c))));

        void GoTo(Car c, Footing to)
        {
            if (to.Cell >= 0) (c.Dest, c.Ends) = (to.Cell, c.Ends.Into(to.Side, LotAt(to)));
        }
    }

    /// <summary>The building on a side of a road cell, or -1.</summary>
    public int LotAt(Footing door) => door is { Cell: >= 0 and < Grid.CellCount, Side: >= 0 } && Grid.Neighbor(door.Cell, door.Side) is >= 0 and var at ? Lots[at] : -1;

    /// <summary>Call when the streets have changed: whoever is on one that is gone goes with it, and whoever can no longer get there turns back.</summary>
    public void Rebuild()
    {
        _version = _roads.Version;
        _legs.Clear();
        _turningLegs.Clear();
        _junctions.Clear();
        _onLeg.Clear();
        var lost = new List<Car>();
        foreach (var c in _bodies.All)
        {
            c.Asleep = false;
            if (c.Pull == Pull.In && _roads.LinkExists(LinkOf(c))) continue;
            c.Around = -1;
            // whoever is crossing counts as already on the road beyond
            var link = c.Crossing ? c.Then!.Links[0] : c.Leg.Links[LinkAt(c.Leg, c.Along)];
            c.Lost = TripOutcome.RoadGone;
            if (!_roads.LinkExists(link)) { lost.Add(c); continue; }
            if (KeepsRound(c)) continue;
            c.Lost = TripOutcome.NoRoute;
            var along = c.Crossing ? c.Enter : c.Along - LinkAt(c.Leg, c.Along) * RoadNetwork.LinkLength;
            if (c.Crossing) c.Lane = c.ThenLane;
            (c.Granted, c.Crossing, c.Then) = (false, false, null);
            Join(c, LegFrom(link, c.Kind), along);
            if (c.Standing || Leads(c)) continue;
            (c.Dest, c.TurnedBack, c.Ends) = (c.Origin, true, c.Ends.Back);
            Aim(c);
            if (!Leads(c)) lost.Add(c);
        }
        foreach (var c in lost.ToArray())
            if (_onLeg.TryGetValue(c.Leg.End, out var list)) list.Remove(c);
        foreach (var q in _leaving.Values)
        foreach (var c in q.ToArray())
        {
            if (_paths(c.Kind).NextLink(c.Origin, c.Dest) >= 0) continue;
            q.Remove(c);
            Waiting--;
            c.Lost = TripOutcome.NoRoute;
            lost.Add(c);
        }
        foreach (var c in lost) _bodies.All.Remove(c);
        _bodies.Index();
        foreach (var c in lost)
            // a bus at its stop has no trip to lose
            if (!c.Standing || !_standing.Remove(c.Owner)) OnLost?.Invoke(c);
    }

    /// <summary>Whoever is driving round a small roundabout goes on round it, instead of making straight for his street across the island.</summary>
    private bool KeepsRound(Car c)
    {
        if (!c.Crossing || !c.Rounds || !_roads.IsSmallRoundabout(c.Leg.Cell) || !_roads.LinkExists(c.Leg.End)) return false;
        var on = LegFrom(c.Then!.Links[0], c.Kind);
        if (!on.Links.Any(l => _roads.LinkTo(l) == c.Dest) && _paths(c.Kind).NextAfter(on.End, c.Dest) < 0) return false;
        (c.Leg, c.Then) = (LegFrom(c.Leg.End, c.Kind), on);
        if (!_onLeg.TryGetValue(c.Leg.End, out var list)) _onLeg[c.Leg.End] = list = [];
        list.Add(c);
        if (!_junctions.TryGetValue(c.Leg.Cell, out var j)) _junctions[c.Leg.Cell] = j = new Junction { Cell = c.Leg.Cell };
        j.Inside.Add(c);
        return true;
    }

    private bool Leads(Car c) => c.Arrive < float.PositiveInfinity || _paths(c.Kind).NextAfter(c.Leg.End, c.Dest) >= 0;

    // ---- the way ----

    private static int LinkAt(Leg l, float along) => Math.Clamp((int)(along / RoadNetwork.LinkLength), 0, l.Links.Length - 1);

    /// <summary>The leg that begins with a link. Whoever may drive on walkways, or comes out of one, has a choice wherever one joins the road; for all others the road just runs on there.</summary>
    private Leg LegFrom(int link, byte kind)
    {
        var turns = _roads.WalkwayCells > 0 && (VehicleKinds.OnDuty(kind) || _roads.Walkway[RoadNetwork.LinkFrom(link)] || _roads.Walkway[_roads.LinkTo(link)]);
        var legs = turns ? _turningLegs : _legs;
        if (legs.TryGetValue(link, out var leg)) return leg;
        var links = new List<int> { link };
        var at = link;
        while (!_roads.IsIntersection(_roads.LinkTo(at)) && !(turns && _roads.MeetsWalkway(_roads.LinkTo(at))) && links.Count < RoadNetwork.NodeCount)
        {
            var on = _roads.Onward(at);
            if (on < 0 || on == link) break;
            links.Add(at = on);
        }
        return legs[link] = new Leg { Links = [.. links], Length = links.Count * RoadNetwork.LinkLength, End = at, Cell = _roads.LinkTo(at), Drifts = _roads.Parts(RoadNetwork.LinkFrom(link)) || _roads.Drifts(link) };
    }

    /// <summary>Metres from the middle of a crosswalk between junctions to where cars wait before it.</summary>
    private const float BeforeCrosswalk = 2.5f;
    /// <summary>Metres a second lost each second at which one still stops for somebody on foot; who is nearer drives on.</summary>
    private const float StopsInTime = 8f;
    /// <summary>The square of the speed left over that does not count: whoever has nearly stopped does not start again.</summary>
    private const float NearlyStopped = 12;

    /// <summary>Those on foot who have the crosswalks between junctions.</summary>
    internal Crosswalks Crosswalks { get; } = new();

    /// <summary>Metres to the first crosswalk ahead with people on it, before which there is still time to stop.</summary>
    private float ToCrosswalk(Car c, float forward)
    {
        var first = LinkAt(c.Leg, c.Along);
        for (var k = first; k < Math.Min(first + 2, c.Leg.Links.Length); k++)
        {
            if (_roads.LinkTo(c.Leg.Links[k]) is not (< Grid.CellCount and var cell) || !Crosswalks.Held(cell)) continue;
            var left = (k + 1) * RoadNetwork.LinkLength - BeforeCrosswalk - c.HalfL - c.Along;
            // who stands a little over the line still waits
            if (left > -1 && forward * forward <= 2 * StopsInTime * Math.Max(0, left) + NearlyStopped) return Math.Max(0, left);
        }
        return float.PositiveInfinity;
    }

    /// <summary>Where the middle of a vehicle comes to rest before the junction ahead: its front behind the painted line, and clear of the road that crosses.</summary>
    private float StopAt(Leg leg, float halfL) =>
        leg.Length - Math.Max(_roads.HalfAcross(leg.Cell, _roads.Way(leg.End)) + LineSetback, _roads.PaintedStopLine(leg.Cell, (_roads.Way(leg.End) + 2) & 3) is { } line ? line + BehindLine : 0) - halfL;

    private void Join(Car c, Leg leg, float along)
    {
        (c.Leg, c.Along, c.NoRoom, c.Granted, c.Crossing) = (leg, along, 0, false, false);
        if (!_onLeg.TryGetValue(leg.End, out var list)) _onLeg[leg.End] = list = [];
        list.Add(c);
        c.Planes = _roads.Planes(LinkOf(c));
        Aim(c);
    }

    /// <summary>Where on this leg it arrives, if at all, and the lane it needs.</summary>
    private void Aim(Car c)
    {
        var leg = c.Leg;
        c.Asleep = false;
        c.Arrive = float.PositiveInfinity;
        for (var i = LinkAt(leg, c.Along); i < leg.Links.Length; i++)
            if (_roads.LinkTo(leg.Links[i]) == c.Dest)
            {
                var dir = _roads.Way(leg.Links[i]);
                c.Side = SideOf(new(c.Dest, c.Ends.ToSide), c.Ends.ToLot, dir);
                var middle = (i + 1) * RoadNetwork.LinkLength;
                var turns = c.Side == 0 ? -1 : AfterBend(c.Dest, dir);
                c.Cuts = turns >= 0 ? turns == ((dir + 1) & 3) : c.Side == -1;
                c.Arrive = c.Side == 0 ? Math.Min(middle, StopAt(leg, c.HalfL)) : turns >= 0 || c.Side == StraightIn ? middle - LotEdge - 2 : middle + DriveAt(c, c.Dest, dir, c.Side, leaving: false) - Swing(c);
                break;
            }
        if (c.Arrive < float.PositiveInfinity) c.Want = Kerb(leg.End, c.Kind);
        else if (_roads.Parts(leg.Cell)) c.Want = LaneTo(c, leg.End, RouteFrom(c));
        else c.Want = _roads.AllTurn(leg.End) ? Emptier(leg, c) : LaneFor(c, leg.End, Turn(leg.End, RouteFrom(c)));
    }

    /// <summary>0 straight on, 1 right, 2 back, 3 left.</summary>
    private int Turn(int from, int to) => to < 0 ? 0 : (_roads.Way(to) - _roads.Way(from)) & 3;

    /// <summary>The outermost lane a vehicle may use: the bus lane is for buses, and they keep to it.</summary>
    private int Kerb(int link, byte kind) => _roads.LanesForward(link) - (kind != VehicleKinds.Bus && _roads.BusLaneActive(link) ? 2 : 1);

    private int LaneFor(Car c, int link, int turn)
    {
        var kerb = Kerb(link, c.Kind);
        return turn == 1 || c.Kind == VehicleKinds.Bus && _roads.BusLaneActive(link) ? kerb : turn == 3 ? 0 : Math.Min(c.Lane, kerb);
    }

    /// <summary>Where lanes part or meet for a ramp: the lane that leads straight on into the next road, or else comes nearest to it.</summary>
    private int LaneTo(Car c, int link, int next)
    {
        var kerb = Kerb(link, c.Kind);
        if (next < 0 || Turn(link, next) != 0) return Math.Min(c.Lane, kerb);
        int best = 0;
        var least = float.PositiveInfinity;
        for (var lane = 0; lane <= kerb; lane++)
        {
            // as many lanes over as it has to, the shorter way
            var off = 100 * Off(link, lane, next, LaneAfter(link, lane, next, c.Kind)) + Math.Abs(lane - c.Lane);
            if (off < least) (least, best) = (off, lane);
        }
        return best;
    }

    /// <summary>The lane of the next road that lies straight ahead of one, or nearest to that.</summary>
    private int LaneAfter(int link, int lane, int next, byte kind)
    {
        var best = 0;
        for (var to = 1; to <= Kerb(next, kind); to++)
            if (Off(link, lane, next, to) < Off(link, lane, next, best)) best = to;
        return best;
    }

    /// <summary>Metres to the side from the end of a lane to the beginning of another.</summary>
    private float Off(int link, int lane, int next, int to) => Math.Abs(_roads.Lateral(next, to, 0) - _roads.Lateral(link, lane, RoadNetwork.LinkLength));

    /// <summary>The lane that fewest are bound for, the one it is in if there is no difference.</summary>
    private int Emptier(Leg leg, Car c)
    {
        var best = Math.Min(c.Lane, Kerb(leg.End, c.Kind));
        var least = Bound(best);
        for (var lane = 0; lane <= Kerb(leg.End, c.Kind); lane++)
            if (Bound(lane) is var n && n < least) (best, least) = (lane, n);
        return best;

        int Bound(int lane) => _onLeg.TryGetValue(leg.End, out var list) ? list.Count(o => o != c && !o.Crossing && o.Want == lane) : 0;
    }

    private int RouteFrom(Car c)
    {
        var next = _paths(c.Kind).NextAfter(c.Leg.End, c.Dest);
        return next >= 0 && Turn(c.Leg.End, next) == 2 && !_roads.IsSmallRoundabout(c.Leg.Cell) ? Other(c, -1) : next;
    }

    /// <summary>The best way on that is neither back nor the one ruled out; back only from a dead end.</summary>
    private int Other(Car c, int not)
    {
        var link = c.Leg.End;
        var paths = _paths(c.Kind);
        var cell = _roads.LinkTo(link);
        var best = -1;
        var least = float.PositiveInfinity;
        for (var d = 0; d < 4; d++)
        {
            var on = RoadNetwork.LinkId(cell, d);
            if (on == not || Turn(link, on) == 2 && !_roads.IsSmallRoundabout(cell) || !_roads.LinkExists(on) || !_roads.MayTurn(link, on)) continue;
            var t = paths.LinkCost(on) + paths.SecondsAfter(on, c.Dest);
            if (t < least) (least, best) = (t, on);
        }
        if (best >= 0 || not >= 0) return best;
        var back = RoadNetwork.LinkId(cell, (_roads.Way(link) + 2) & 3);
        return _roads.LinkExists(back) ? back : -1;
    }

    // ---- in and out of the buildings ----

    /// <summary>A bus whose way leads back drives on to the next junction if it is no further than this.</summary>
    private const float RoundTheBlock = 150;
    private const float LotEdge = RoadNetwork.LinkLength / 2;
    /// <summary>For <see cref="Car.Side"/>: the lot lies straight ahead, where the street ends or bends away.</summary>
    private const int StraightIn = 2;

    /// <summary>Where in the street before a building one turns in or out: metres on from the middle of the cell the way he drives, on his side of the driveway.</summary>
    private float DriveAt(Car c, int cell, int dir, int side, bool leaving)
    {
        var buses = c.Kind == VehicleKinds.Bus;
        float middle = Driveways.Offset(_roads, cell, (dir + (side > 0 ? 1 : 3)) & 3, buses), lane = LaneOf(c);
        return -side * middle + (leaving == side > 0 ? lane : -lane);
    }

    /// <summary>Share of the room he usually takes to turn in that a driver who is late for it makes do with.</summary>
    private const float TightTurn = 0.5f;

    /// <summary>His side of a driveway that lies straight ahead or behind, metres to the right of its middle.</summary>
    private static float LaneOf(Car c) => c.Kind == VehicleKinds.Bus ? Driveways.BusLaneAt : Driveways.LaneAt;

    /// <summary>Metres that one may turn off later than <see cref="DriveAt"/>, or out sooner, and still be all within the driveway.</summary>
    private static float Leeway(Car c, int side)
    {
        var width = c.Kind == VehicleKinds.Bus ? Driveways.BusWidth : Driveways.Width;
        return width / 2 - c.HalfW + side * LaneOf(c);
    }

    /// <summary>Metres a vehicle needs to turn off the road.</summary>
    private static float Swing(Car c) => 4 + c.HalfL;
    /// <summary>From the middle of the road to where it is out of sight in the building.</summary>
    private static float Inside(Car c) => LotEdge + c.HalfL + 6;

    /// <summary>Which side to turn off to for a building's door: 1 right, -1 left across the oncoming traffic, <see cref="StraightIn"/>; 0 when one cannot, or the building is there no longer.</summary>
    /// <param name="dir">The way it comes, or goes when it is <paramref name="leaving"/>: then the lot may lie behind it.</param>
    private int SideOf(Footing door, int lot, int dir, bool leaving = false)
    {
        var (cell, side) = door;
        if (side < 0 || lot < 0 || RoadNetwork.IsDeck(cell) || _roads.IsBeside(cell) || Exits[cell] || _roads.IsIntersection(cell) || LotAt(door) != lot) return 0;
        return side == ((dir + 1) & 3) ? 1 : side == ((dir + 3) & 3) ? -1 : side == (leaving ? (dir + 2) & 3 : dir) ? StraightIn : 0;
    }

    /// <summary>The way a street goes on from its bend for those who come into it in a direction, -1 where it does not bend.</summary>
    private int AfterBend(int cell, int dir) => !_roads.IsBend(cell, out var a, out var b) ? -1 : a == ((dir + 2) & 3) ? b : a;

    /// <summary>Whether nobody who drives round a bend and out of it this way is in it, or near enough to be in the way.</summary>
    private bool BendClear(Car c, int cell, int outWay)
    {
        var link = RoadNetwork.LinkId(cell, outWay);
        var (x, y) = From(cell, 0, 0, 0);
        foreach (var o in _bodies.Near(x, y, 60))
        {
            if (ReferenceEquals(o, c) || o.Off || o.Apart(c) || o.Crossing || o.Pull != Pull.None) continue;
            var i = Array.IndexOf(o.Leg.Links, link);
            if (i < 0) continue;
            var ahead = i * RoadNetwork.LinkLength - o.Along;
            var close = LotEdge + o.HalfL + OncomingMetres;
            var speed = Math.Max(0, o.Forward);
            if (ahead > -close && ahead < close + Math.Max(speed * OncomingSeconds, speed * speed / (2 * Brake))) return false;
        }
        return true;
    }

    /// <summary>In at a building where the street ends, or on the outside of its bend.</summary>
    private bool GoesInAtTheEnd(Car c, int cell, int link, int dir, float middle)
    {
        if (c.Cuts ? !BendClear(c, cell, (dir + 2) & 3) : c.Side == 1 && Beside(c)) return false;
        var pos = c.Along - middle + RoadNetwork.LinkLength;
        List<(float x, float y)> way = [On(pos - 1), On(pos)];
        while (pos < LotEdge) way.Add(On(pos = Math.Min(LotEdge, pos + 1)));
        if (c.Side == StraightIn)
        {
            Over(way, cell, dir, pos - RoadNetwork.LinkLength, c.Lat, LotEdge, LaneOf(c));
            way.Add(From(cell, dir, Inside(c), LaneOf(c)));
        }
        else
        {
            // straight on from the edge of the cell up to the driveway, whichever way the street itself bends
            float r = Swing(c), at = Math.Max(DriveAt(c, cell, dir, c.Side, leaving: false), r - LotEdge);
            Curve(way, From(cell, dir, at - r, c.Lat), From(cell, dir, at, c.Lat), From(cell, dir, at, c.Lat + c.Side * r));
            way.Add(From(cell, dir, at, c.Side * Inside(c)));
        }
        TurnIn(c, way);
        return true;

        (float x, float y) On(float at)
        {
            _roads.Place(link, at, c.Lat, out var x, out var y, out _);
            return (x, y);
        }
    }

    private void TurnIn(Car c, List<(float x, float y)> way)
    {
        Follow(c, way);
        (c.Pull, c.Asleep) = (Pull.In, false);
        c.Walked = 1;
        _onLeg[c.Leg.End].Remove(c);
    }

    /// <summary>The point so far on from the middle of a cell in a direction, and so far to the right.</summary>
    private static (float x, float y) From(int cell, int dir, float on, float right)
    {
        Int2 c = Grid.FromIndex(cell), u = Dirs.Offsets[dir];
        return ((c.X + 0.5f) * Grid.CellMeters + u.X * on - u.Y * right, (c.Y + 0.5f) * Grid.CellMeters + u.Y * on + u.X * right);
    }

    /// <summary>Straight on and over to the side at once: from so far on and so far to the right to there.</summary>
    private static void Over(List<(float x, float y)> way, int cell, int dir, float a, float right, float b, float then)
    {
        for (var i = 0; i <= 10; i++)
        {
            var t = i / 10f;
            way.Add(From(cell, dir, a + (b - a) * t, right + (then - right) * t * t * (3 - 2 * t)));
        }
    }

    private static void Curve(List<(float x, float y)> way, (float x, float y) a, (float x, float y) m, (float x, float y) b)
    {
        for (var i = 0; i <= 10; i++)
        {
            var t = i / 10f;
            way.Add(((1 - t) * (1 - t) * a.x + 2 * t * (1 - t) * m.x + t * t * b.x, (1 - t) * (1 - t) * a.y + 2 * t * (1 - t) * m.y + t * t * b.y));
        }
    }

    private static void Follow(Car c, List<(float x, float y)> way)
    {
        c.Way = [.. way];
        c.Pieces = new float[c.Way.Length];
        c.WayLength = 0;
        for (var i = 1; i < c.Way.Length; i++) c.WayLength += c.Pieces[i] = Far(c.Way[i - 1], c.Way[i]);
        c.Walked = 0;
    }

    /// <summary>Turns off into the building; false while somebody comes the other way.</summary>
    private bool GoesIn(Car c)
    {
        int cell = c.Dest, link = c.Leg.Links[LinkAt(c.Leg, c.Arrive)], dir = _roads.Way(link);
        var middle = (LinkAt(c.Leg, c.Arrive) + 1) * RoadNetwork.LinkLength;
        if (c.Side == StraightIn || _roads.IsBend(cell, out _, out _)) return GoesInAtTheEnd(c, cell, link, dir, middle);
        var r = Swing(c);
        // somebody who only came on to the road after the place turns off a bit later, but not beside the driveway: then he gets out at the kerb
        float lane = DriveAt(c, cell, dir, c.Side, leaving: false), from = c.Along - middle, at = Math.Clamp(from + r, lane, lane + Leeway(c, c.Side));
        if (at - from < r * TightTurn) return false;
        from = Math.Max(from, at - r);
        if (c.Side < 0 ? !Clear(c, cell, dir, at) : Beside(c)) return false;
        List<(float x, float y)> way = [From(cell, dir, from - 1, c.Lat)];
        Curve(way, From(cell, dir, from, c.Lat), From(cell, dir, at, c.Lat), From(cell, dir, at, c.Lat + c.Side * r));
        way.Add(From(cell, dir, at, c.Side * Inside(c)));
        TurnIn(c, way);
        return true;
    }

    /// <summary>Whether nobody who comes the other way is at a place in the street, or about to be.</summary>
    private bool Clear(Car c, int cell, int dir, float on)
    {
        var (x, y) = From(cell, dir, on, 0);
        Int2 u = Dirs.Offsets[dir];
        var wide = _roads.Lanes[cell] * RoadNetwork.LaneWidth / 2 + 1;
        foreach (var o in _bodies.Near(x, y, 60))
        {
            if (o.Off || o.Apart(c) || o.C * u.X + o.S * u.Y > -0.5f) continue;
            float dx = x - o.X, dy = y - o.Y, off = Math.Abs(-dx * u.Y + dy * u.X), ahead = -(dx * u.X + dy * u.Y);
            if (off < wide && ahead > -o.HalfL - OncomingMetres && ahead < o.HalfL + OncomingMetres + Math.Max(0, o.Forward) * OncomingSeconds) return false;
        }
        return true;
    }

    /// <summary>Whether a bus on the lane between a vehicle and the kerb is in its way, or about to be.</summary>
    private bool Beside(Car c)
    {
        if (!_roads.BusLaneActive(LinkOf(c))) return false;
        foreach (var o in _bodies.Near(c.X, c.Y, 40))
        {
            if (ReferenceEquals(o, c) || o.Off || o.Apart(c) || o.C * c.C + o.S * c.S < 0.5f) continue;
            float dx = o.X - c.X, dy = o.Y - c.Y, along = dx * c.C + dy * c.S, right = -dx * c.S + dy * c.C;
            if (right > 1.5f && right < 6 && along < o.HalfL + 2 * c.HalfL + 4 && along > -o.HalfL - c.HalfL - 1 - Math.Max(0, o.Forward) * BusLaneSeconds) return true;
        }
        return false;
    }

    /// <summary>A vehicle called home that is driving away from it turns round in the street, at the first place where it can.</summary>
    private void TryTurnBack(Car c)
    {
        if (c.Pull != Pull.None || c.Crossing || c.Granted || c.Around >= 0 || c.Arrive < float.PositiveInfinity) return;
        var link = LinkOf(c);
        var cell = _roads.LinkTo(link);
        var on = _paths(c.Kind).NextLink(cell, c.Dest);
        if (on < 0 || Turn(link, on) != 2)
        {
            c.Homing = false;
            return;
        }
        // not at a junction nor beside a ramp: further on, past it
        if (_roads.IsIntersection(cell) || _roads.IsBeside(cell)) return;
        (c.Homing, c.Around, c.Arrive, c.Still, c.Asleep) = (false, on, c.Along, 0, false);
    }

    /// <summary>A vehicle whose way leads back swings round in the street when nobody comes.</summary>
    private void TurnRound(Car c)
    {
        int link = c.Around, cell = RoadNetwork.LinkFrom(link), dir = _roads.Way(LinkOf(c));
        // those behind it may be what keeps the other side full: it must not wait for ever
        if (c.Still > TurnNoMore && !Exits[c.Leg.Cell])
        {
            c.Around = -1;
            Aim(c);
            return;
        }
        if (c.Still < TurnBoldly && !Clear(c, cell, dir, 5)) return;
        var lane = Kerb(link, c.Kind);
        var leg = LegFrom(link, c.Kind);
        if (!RoomFor(c, leg, lane, true)) return;
        var on = c.Along - (LinkAt(c.Leg, c.Along) + 1) * RoadNetwork.LinkLength;
        float lat = _roads.Lateral(link, lane), r = Math.Max(7.5f, Math.Max(lat, c.Lat));
        List<(float x, float y)> way = [From(cell, dir, on - 1, c.Lat), From(cell, dir, on + 2, c.Lat), From(cell, dir, on + 9, r)];
        for (var i = 1; i < 10; i++) way.Add(From(cell, dir, on + 9 + r * MathF.Sin(i * MathF.PI / 10), r * MathF.Cos(i * MathF.PI / 10)));
        way.Add(From(cell, dir, on + 9, -r));
        way.Add(From(cell, dir, on + 1, -lat));
        // at least as far as the new road begins
        var end = Math.Min(on - 6, -2);
        way.Add(From(cell, dir, end, -lat));
        Follow(c, way);
        c.Walked = 1;
        c.Around = -1;
        _onLeg[c.Leg.End].Remove(c);
        (c.Lane, c.Lat, c.Enter, c.Pull) = (lane, lat, -end, Pull.Out);
        Join(c, leg, c.Enter);
    }

    private void Depart()
    {
        foreach (var (origin, q) in _leaving)
        {
            if (q.Count == 0) continue;
            var c = q[0];
            var link = _paths(c.Kind).NextLink(origin, c.Dest);
            if (link < 0) continue;
            var leg = LegFrom(link, c.Kind);
            var along = _roads.IsIntersection(origin) ? _roads.HalfAcross(origin, _roads.Way(link)) + 1 + c.HalfL : 1;
            // from outside they come in on every lane, out of a lot only into the outermost, or the one to turn left from where there is no way left to change
            var last = Kerb(link, c.Kind);
            var first = Exits[origin] ? 0 : last;
            if (!Exits[origin] && last > 0 && c.Held < OutBoldly && LeftAtOnce(c, leg))
            {
                c.Held += DepartSteps * StepSeconds;
                first = last = 0;
            }
            for (var lane = last; lane >= first; lane--)
            {
                if (!Enter(c, leg, lane, along, Exits[origin] ? EntrySpeed : 0)) continue;
                q.RemoveAt(0);
                Waiting--;
                break;
            }
        }
    }

    /// <summary>Whether the very next cell is a junction where it has to turn left, and only from the innermost lane.</summary>
    private bool LeftAtOnce(Car c, Leg leg)
    {
        if (leg.Links.Length > 1 || leg.Cell == c.Dest || c.Kind == VehicleKinds.Bus) return false;
        if (!_roads.IsIntersection(leg.Cell) || _roads.Parts(leg.Cell) || _roads.IsSmallRoundabout(leg.Cell) || _roads.AllTurn(leg.End)) return false;
        var next = _paths(c.Kind).NextAfter(leg.End, c.Dest);
        return next >= 0 && Turn(leg.End, next) == 3;
    }

    private bool Enter(Car c, Leg leg, int lane, float along, float speed)
    {
        var link = leg.Links[0];
        var dir = _roads.Way(link);
        var side = speed > 0 ? 0 : SideOf(new(c.Origin, c.Ends.FromSide), c.Ends.FromLot, dir, leaving: true);
        // the other arm of the bend it comes out at, or -1
        var arm = side == 0 ? -1 : AfterBend(c.Origin, (dir + 2) & 3);
        var end = arm >= 0 || side == StraightIn;
        var r = Swing(c);
        var drive = side is 0 or StraightIn ? 0 : DriveAt(c, c.Origin, dir, side, leaving: true);
        var at = drive;
        var start = (x: 0f, y: 0f);
        if (side != 0)
        {
            // round a bend the lane is only reached at the edge of the cell; and still short of the line at the next junction, as far as the driveway allows
            var by = end ? Math.Min(LotEdge, StopAt(leg, c.HalfL)) : StopAt(leg, c.HalfL);
            if (side != StraightIn) at = Math.Clamp(by - r, drive - Leeway(c, side), drive);
            along = end ? by : at + r;
            // round a bend they come from the other street, and those who turn left there cross the way out
            if (arm >= 0 ? !BendClear(c, c.Origin, dir) || arm == ((dir + 1) & 3) && !BendClear(c, c.Origin, arm) : side < 0 && !Clear(c, c.Origin, dir, at)) return false;
            // one at a time, whichever way the last one went
            start = side == StraightIn ? From(c.Origin, dir, -Inside(c), LaneOf(c)) : From(c.Origin, dir, at, side * Inside(c));
            foreach (var o in _bodies.Near(start.x, start.y, 30))
                if (o.Pull == Pull.Out && o.Origin == c.Origin && o.Ends.FromSide == c.Ends.FromSide && o.Walked < o.HalfL + c.HalfL + 2) return false;
        }
        c.Lane = lane;
        c.Lat = _roads.Lateral(link, lane, along);
        _roads.Place(link, along, c.Lat, out var x, out var y, out var h);
        c.Stand(x, y, h);
        c.Planes = _roads.Planes(link);
        (c.HalfL, c.HalfW) = (c.HalfL + 0.5f, c.HalfW + 0.2f);
        var free = _bodies.Free(c) && RoomFor(c, leg, lane, true);
        (c.HalfL, c.HalfW) = (c.HalfL - 0.5f, c.HalfW - 0.2f);
        if (!free) return false;
        var wide = _roads.Lanes[c.Origin] * RoadNetwork.LaneWidth / 2;
        foreach (var o in _bodies.Near(x, y, 30))
        {
            if ((o.Planes & c.Planes) == 0) continue;
            // nobody is about to run into it from behind, neither in its lane nor in those it crosses on the way there
            float dx = x - o.X, dy = y - o.Y, ahead = dx * o.C + dy * o.S, right = -dx * o.S + dy * o.C;
            if (ahead > (side == 0 ? 0 : -o.HalfL - c.HalfL) && ahead < o.HalfL + c.HalfL + 1 + o.Forward * o.Forward / (2 * Brake)
                && right > (side > 0 ? -wide : -2) && right < (side < 0 ? wide : 2) && !o.Off && o.C * c.C + o.S * c.S > 0.5f) return false;
            // and it does not run into anybody
            var before = -(dx * c.C + dy * c.S);
            if (before > 0 && before < 25 && Math.Abs(dx * c.S - dy * c.C) < 2.5f) speed = Math.Min(speed, o.Forward);
        }
        if (side != 0)
        {
            var behind = side == StraightIn;
            List<(float x, float y)> way = [start];
            if (behind) Over(way, c.Origin, dir, -LotEdge, LaneOf(c), along, c.Lat);
            else Curve(way, From(c.Origin, dir, at, c.Lat + side * r), From(c.Origin, dir, at, c.Lat), From(c.Origin, dir, Math.Min(at + r, along), c.Lat));
            if (end) way.Add((x, y));
            Follow(c, way);
            (c.Pull, c.Enter, c.Off) = (Pull.Out, along, true);
            c.Stand(way[0].x, way[0].y, (dir + (behind ? 0 : side > 0 ? 3 : 1)) * MathF.PI / 2);
        }
        (c.Vx, c.Vy) = (c.C * speed, c.S * speed);
        _bodies.Add(c);
        Join(c, leg, along);
        return true;
    }

    // ---- junctions ----

    private readonly Action<Car> _drive, _measure, _stir, _rouse;
    private readonly Car?[] _firsts = new Car?[RoadNetwork.MaxLanes];

    private void Direct()
    {
        foreach (var j in _junctions.Values) j.Heads.Clear();
        foreach (var (end, list) in _onLeg)
        {
            if (list.Count == 0) continue;
            Array.Clear(_firsts);
            foreach (var c in list)
                // who is still coming out of a building gives way, so it does not count yet
                if (c.Lane is >= 0 and < RoadNetwork.MaxLanes && !c.Granted && c.Pull == Pull.None && (_firsts[c.Lane] is not { } f || c.Left < f.Left)) _firsts[c.Lane] = c;
            for (var l = 0; l < RoadNetwork.MaxLanes; l++)
            {
                var first = _firsts[l];
                if (first is null || first.Arrive < float.PositiveInfinity) continue;
                // nobody who is still half in this lane may stand before it
                if (list.Exists(o => o != first && !o.Crossing && o.Pull == Pull.None && o.Left < first.Left && Math.Abs(o.Lat - first.Lat) < o.HalfW + first.HalfW && !o.Granted)) continue;
                var ahead = StopAt(first.Leg, first.HalfL) - first.Along;
                if (ahead > first.Forward * first.Forward / (2 * Brake) + AskAhead) continue;
                var cell = first.Leg.Cell;
                if (!_junctions.TryGetValue(cell, out var j)) _junctions[cell] = j = new Junction { Cell = cell };
                j.Heads.Add(first);
            }
        }
        foreach (var j in _junctions.Values)
        {
            j.Since += StepSeconds;
            // let in, but held up before the line: the turn passes to somebody else
            for (var i = j.Inside.Count - 1; i >= 0; i--)
                if (j.Inside[i] is { Crossing: false, Still: > LeaveLapses } late)
                {
                    late.Granted = false;
                    j.Inside.RemoveAt(i);
                }
            j.Heads.Sort((a, b) => a.Left.CompareTo(b.Left));
            for (var i = j.Heads.Count - 1; i >= 0; i--)
                if (!Choose(j, j.Heads[i])) j.Heads.RemoveAt(i);
            if (_roads.IsSmallRoundabout(j.Cell))
            {
                foreach (var h in j.Heads)
                    if (RingClear(j, h) && RoomFor(h, h.Then!, h.ThenLane)) Grant(j, h);
                continue;
            }
            if (_roads.IsRingJoint(j.Cell))
            {
                // those on the ring first, then whoever finds a gap between them
                foreach (var h in j.Heads)
                    if (!_roads.ComesToRoundabout(h.Leg.End) && !j.Inside.Exists(o => SameWay(o, h)) && RoomFor(h, h.Then!, h.ThenLane)) Grant(j, h);
                foreach (var h in j.Heads)
                    if (_roads.ComesToRoundabout(h.Leg.End) && !j.Inside.Exists(o => SameWay(o, h)) && GapInRing(h) && RoomFor(h, h.Then!, h.ThenLane, spare: RingSpare)) Grant(j, h);
                continue;
            }
            // whoever has been pushed over the line stands in everybody's way until he is gone
            for (var i = j.Heads.Count - 1; i >= 0; i--)
                if (j.Heads[i] is var over && over.Along > StopAt(over.Leg, over.HalfL) + PushedOver && !j.Inside.Exists(o => InWay(o, over)) && RoomFor(over, over.Then!, over.ThenLane))
                {
                    Grant(j, over);
                    j.Heads.RemoveAt(i);
                }
            // somebody inside is held up by one who waits for him to be gone; neither goes where the other is going
            for (var i = j.Heads.Count - 1; i >= 0; i--)
                if (j.Heads[i] is var by && j.Inside.Exists(o => o.Crossing && o.Still > HeldUpInside && Touching(o, by)) && !j.Inside.Exists(o => InWay(o, by)) && RoomFor(by, by.Then!, by.ThenLane))
                {
                    Grant(j, by);
                    j.Heads.RemoveAt(i);
                }
            if (_roads.IsMerge(j.Cell) || AtWalkway(j.Cell))
            {
                // no turns to wait for: whoever finds a gap goes
                foreach (var h in j.Heads)
                    if (!j.Inside.Exists(o => SameWay(o, h)) && RoomFor(h, h.Then!, h.ThenLane)) Grant(j, h);
                continue;
            }
            if (FixedSignals)
            {
                // red: whoever was let in but can still stop before the line waits for the next green
                var axis = _arterials.GreenAxis(j.Cell, Now, SignalCycle);
                for (var i = j.Inside.Count - 1; i >= 0; i--)
                    if (j.Inside[i] is { Crossing: false } held && (_roads.Way(held.Leg.End) & 1) != axis && StopAt(held.Leg, held.HalfL) - 0.5f - held.Along > held.Forward * held.Forward / (2 * Brake))
                    {
                        held.Granted = false;
                        j.Inside.RemoveAt(i);
                    }
                j.Heads.RemoveAll(h => (_roads.Way(h.Leg.End) & 1) != axis);
                if (j.Heads.Count == 0) continue;
                if (!j.Heads.Exists(h => h.Leg.End == j.Approach)) (j.Approach, j.Since) = (j.Heads[0].Leg.End, 0);
            }
            if (j.Heads.Count == 0) continue;
            var others = j.Heads.Exists(h => h.Leg.End != j.Approach);
            if (!FixedSignals && (!j.Heads.Exists(h => h.Leg.End == j.Approach) || others && j.Since > GreenMost))
            {
                // the next approach round the clock that has somebody who can go
                for (var k = 1; k <= 4; k++)
                {
                    var d = ((j.Approach < 0 ? 0 : _roads.Way(j.Approach)) + k) & 3;
                    if (j.Heads.Find(h => _roads.Way(h.Leg.End) == d) is not { } next) continue;
                    (j.Approach, j.Since) = (next.Leg.End, 0);
                    break;
                }
            }
            foreach (var h in j.Heads)
                if (h.Leg.End == j.Approach && !j.Inside.Exists(o => InWay(o, h)) && RoomFor(h, h.Then!, h.ThenLane)) Grant(j, h);
            // those who come the other way go too, unless that keeps anybody here waiting
            foreach (var h in j.Heads)
                if (Facing(h.Leg.End, j.Approach) && !j.Heads.Exists(o => o.Leg.End == j.Approach && Cuts(o, h)) && !j.Inside.Exists(o => InWay(o, h)) && RoomFor(h, h.Then!, h.ThenLane)) Grant(j, h);
        }
    }

    private static bool Touching(Car a, Car b)
    {
        float dx = b.X - a.X, dy = b.Y - a.Y, cos = Math.Abs(a.C * b.C + a.S * b.S), sin = Math.Abs(a.C * b.S - a.S * b.C);
        return Math.Abs(dx * a.C + dy * a.S) < a.HalfL + cos * b.HalfL + sin * b.HalfW + 1 && Math.Abs(-dx * a.S + dy * a.C) < a.HalfW + sin * b.HalfL + cos * b.HalfW + 0.4f;
    }

    /// <summary>Whether somebody let in earlier is in the way of one about to go: not if he was knocked back behind it.</summary>
    private bool InWay(Car inside, Car c) => Cuts(inside, c) && (inside.X - c.X) * c.C + (inside.Y - c.Y) * c.S > -c.HalfL;

    /// <summary>
    /// Whether two who meet at a ramp get in each other's way: off the same road where one turns across the other, and from two where
    /// the one from the ramp makes for the other's lane or for one beyond it.
    /// </summary>
    private bool SameWay(Car inside, Car c)
    {
        if (_roads.Parts(c.Leg.Cell)) return inside.Leg.End == c.Leg.End ? InWay(inside, c) : Cuts(inside, c);
        if (inside.Leg.End == c.Leg.End) return InWay(inside, c);
        if (inside.Then != c.Then) return false;
        var (joins, stays) = Turn(c.Leg.End, c.Then!.Links[0]) == 0 ? (inside, c) : (c, inside);
        return joins.ThenLane <= stays.ThenLane;
    }

    private bool Facing(int a, int b) => ((_roads.Way(a) ^ 2) & 3) == _roads.Way(b);

    /// <summary>
    /// Whether the ways of two vehicles over a junction cross. Side by side: one lies further left but turns further right.
    /// Face to face: one of them turns left. From the side: always.
    /// </summary>
    private bool Cuts(Car a, Car b)
    {
        if (_roads.Parts(a.Leg.Cell)) return Crosses(a, b);
        int Aim(Car c) => Turn(c.Leg.End, c.Then!.Links[0]) switch { 1 => 2, 0 => 1, _ => 0 };
        if (a.Then == b.Then && a.ThenLane == b.ThenLane && (a.Leg.End != b.Leg.End || a.Lane != b.Lane)) return true;
        if (a.Leg.End == b.Leg.End) return a.Lane != b.Lane && Math.Sign(a.Lane - b.Lane) * (Aim(a) - Aim(b)) < 0;
        return !Facing(a.Leg.End, b.Leg.End) || Aim(a) == 0 || Aim(b) == 0;
    }

    /// <summary>The same where lanes part or meet for a ramp: those who go the same way may not change sides, nor end up in one lane.</summary>
    private bool Crosses(Car a, Car b)
    {
        if (Turn(a.Leg.End, a.Then!.Links[0]) != 0 || Turn(b.Leg.End, b.Then!.Links[0]) != 0) return true;
        if (Facing(a.Leg.End, b.Leg.End) || a.Leg.End == b.Leg.End && a.Lane == b.Lane) return false;
        if (a.Then == b.Then && a.ThenLane == b.ThenLane) return true;
        float from = _roads.Lateral(a.Leg.End, a.Lane, RoadNetwork.LinkLength) - _roads.Lateral(b.Leg.End, b.Lane, RoadNetwork.LinkLength);
        return from * (_roads.Lateral(a.Then.Links[0], a.ThenLane, 0) - _roads.Lateral(b.Then.Links[0], b.ThenLane, 0)) <= 0;
    }

    /// <summary>Picks the way on for the first vehicle of a lane; false while there is no room on it.</summary>
    private bool Choose(Junction j, Car c)
    {
        var next = RouteFrom(c);
        var kerb = Kerb(c.Leg.End, c.Kind);
        // in the wrong lane at the line: go where the lane goes and find the way from there
        var turn = Turn(c.Leg.End, next);
        if (c.Kind != VehicleKinds.Bus && !AtWalkway(j.Cell) && !_roads.Parts(j.Cell) && !_roads.IsSmallRoundabout(j.Cell) && !_roads.AllTurn(c.Leg.End) && (turn == 1 && c.Lane < kerb - (_roads.HasSlipLane(c.Leg.End) ? 1 : 0) || turn == 3 && c.Lane > 0))
        {
            var straight = RoadNetwork.LinkId(j.Cell, _roads.Way(c.Leg.End));
            if (_roads.LinkExists(straight) && _roads.MayTurn(c.Leg.End, straight) && _paths(c.Kind).LinkCost(straight) + _paths(c.Kind).SecondsAfter(straight, c.Dest) < float.PositiveInfinity) next = straight;
        }
        if (next < 0) return false;
        if (Fits(c, next)) { c.NoRoom = 0; return true; }
        c.NoRoom += StepSeconds;
        // a bus has its route
        if (c.NoRoom < Patience || c.Kind == VehicleKinds.Bus) return false;
        var other = Other(c, next);
        return other >= 0 && Fits(c, other);
    }

    private bool Fits(Car c, int next)
    {
        var turn = Turn(c.Leg.End, next);
        c.ThenLane = turn == 0 && _roads.Parts(c.Leg.Cell) ? LaneAfter(c.Leg.End, c.Lane, next, c.Kind) : LaneFor(c, next, turn);
        // side by side off a ramp, and side by side into the street
        if (turn == 1 && _roads.AllTurn(c.Leg.End)) c.ThenLane = Math.Max(0, c.ThenLane - (_roads.LanesForward(c.Leg.End) - 1 - c.Lane));
        else if (turn == 3 && _roads.AllTurn(c.Leg.End)) c.ThenLane = Math.Min(c.Lane, Kerb(next, c.Kind));
        c.Then = LegFrom(next, c.Kind);
        return RoomFor(c, c.Then, c.ThenLane);
    }

    /// <summary>Whether a lane has room for one more, and some to spare, even if everybody on it, and whoever is on the way to it, has to stop.</summary>
    private bool RoomFor(Car c, Leg leg, int lane, bool fromLot = false, float spare = 0)
    {
        var link = leg.Links[0];
        var enter = _roads.HalfAcross(RoadNetwork.LinkFrom(link), _roads.Way(link)) + 0.5f;
        var room = StopAt(leg, 0) - enter;
        float taken = 0, behind = enter + 2 * c.HalfL + 1;
        if (_junctions.TryGetValue(RoadNetwork.LinkFrom(link), out var j))
            foreach (var o in j.Inside)
                if (o != c && o.Then == leg && o.ThenLane == lane)
                {
                    taken += 2 * o.HalfL + Gap;
                    behind += 2 * o.HalfL + Gap;
                }
        if (_onLeg.TryGetValue(leg.End, out var list))
            foreach (var o in list)
            {
                if (o == c || o.Crossing || o.Lane != lane && o.Want != lane) continue;
                var rear = leg.Length - o.Left - o.HalfL;
                if (rear < -5) continue;
                taken += 2 * o.HalfL + Gap;
                // somebody who drives off will have made room by then
                if (!fromLot && rear + o.Forward < behind) return false;
            }
        // a lorry longer than the street may still use it when it is empty
        return taken == 0 || taken + 2 * c.HalfL + spare <= room;
    }

    private void Grant(Junction j, Car c)
    {
        if (_roads.IsSmallRoundabout(j.Cell))
        {
            GoRound(j, c);
            return;
        }
        var link = c.Then!.Links[0];
        int from = c.Leg.End, d0 = _roads.Way(from), d1 = _roads.Way(link);
        c.Enter = _roads.HalfAcross(j.Cell, d1) + 0.5f + c.HalfL;
        float start = StopAt(c.Leg, 0) + 0.5f, end = Math.Max(2, c.Enter - c.HalfL);
        _roads.Place(from, RoadNetwork.LinkLength - (c.Leg.Length - start), c.Lat, out var ax, out var ay, out _);
        // on to a ramp or past it, or off it: straight on, and over from there
        var straight = _roads.Parts(j.Cell) && d0 == d1;
        _roads.Place(link, end, straight ? c.Lat : _roads.Lateral(link, c.ThenLane, end), out var bx, out var by, out _);
        Int2 u = Dirs.Offsets[d0], v = Dirs.Offsets[d1];
        float mx, my;
        // the corner where the two lanes would meet
        if (((d0 ^ d1) & 1) == 1) (mx, my) = u.X != 0 ? (bx, ay) : (ax, by);
        else (mx, my) = ((ax + bx) / 2, (ay + by) / 2);
        if (((d0 + 2) & 3) == d1) (mx, my) = (mx + u.X * 8, my + u.Y * 8);
        (c.WayFrom, c.Tail) = (StopAt(c.Leg, c.HalfL) - 0.5f, 0);
        if (((d0 ^ d1) & 1) == 1)
        {
            // a corner it can steer round: from where it stands at the line, and as far again beyond the corner
            float near = Far((ax, ay), (mx, my)), after = Far((mx, my), (bx, by));
            var arm = Math.Clamp(Arm * Turning(c) + 0.3f, near, near + 0.5f + c.HalfL);
            var beyond = Math.Max(after, arm);
            (ax, ay, bx, by) = (mx - u.X * arm, my - u.Y * arm, mx + v.X * beyond, my + v.Y * beyond);
            c.WayFrom -= arm - near;
            c.Tail = beyond - after;
            c.Enter += c.Tail;
        }
        var way = new List<(float x, float y)> { (ax - u.X * (c.HalfL + 1), ay - u.Y * (c.HalfL + 1)) };
        Curve(way, (ax, ay), (mx, my), (bx, by));
        way.Add((bx + v.X * c.HalfL, by + v.Y * c.HalfL));
        Follow(c, way);
        (c.Granted, c.Rounds, c.Asleep) = (true, false, false);
        c.Walked = Math.Max(0, c.Along - c.WayFrom);
        j.Inside.Add(c);
    }

    // ---- roundabouts ----

    /// <summary>Metres of each lane of the ring that whoever comes in leaves free: a ring that is full from end to end would never move again.</summary>
    private static readonly float RingSpare = LengthOf(VehicleKinds.Bus) + Gap;

    /// <summary>Whether nobody on the ring of a large roundabout is about to come past in the lane a driver wants to turn into, or in one he has to cross.</summary>
    private bool GapInRing(Car c)
    {
        for (var d = 0; d < 4; d++)
            if (_roads.Neighbor(c.Leg.Cell, d) is >= 0 and var before && _roads.IsRing(before) && _onLeg.TryGetValue(RoadNetwork.LinkId(before, (d + 2) & 3), out var list))
                foreach (var o in list)
                    if (!o.Crossing && Math.Max(o.Lane, o.Want) >= c.ThenLane && o.Left < o.HalfL + OncomingMetres + Math.Max(o.Forward, LotSpeed) * OncomingSeconds) return false;
        return true;
    }

    /// <summary>How far to the side of its street somebody comes into the circle or leaves it, as an angle; and from where to where he drives on the circle itself.</summary>
    private static readonly float RingGate = MathF.Asin(RoadNetwork.LaneWidth / 2 / Roundabout.PathRadius);
    private const float RingJoin = MathF.PI / 4;
    /// <summary>Metres from the middle of a cell to its edge, where a street may begin to bend.</summary>
    private const float CellEdge = RoadNetwork.LinkLength / 2;

    /// <summary>Angles are measured the way the circle is driven, from the east against the clock.</summary>
    private static float Sweep(float at, float to) => (to - at) is var a && a < 0 ? a + MathF.Tau : a % MathF.Tau;
    private float EntryAngle(Car c) => ((6 - _roads.Way(c.Leg.End)) & 3) * MathF.PI / 2 + RingGate;
    private float ExitAngle(Car c) => ((4 - _roads.Way(c.Then!.Links[0])) & 3) * MathF.PI / 2 - RingGate;

    /// <summary>Where on the circle somebody let in is: where he comes in until he is in it, and where he leaves it from then on.</summary>
    private float AngleOf(Car c)
    {
        float from = EntryAngle(c), to = ExitAngle(c);
        if (!c.Crossing) return from;
        var middle = From(c.Leg.Cell, 0, 0, 0);
        var at = MathF.Atan2(middle.y - c.Y, c.X - middle.x);
        return Sweep(from, at) <= Sweep(from, to) ? at : c.Walked < c.WayLength / 2 ? from : to;
    }

    /// <summary>Whether nobody in a small roundabout is about to come past a driver who wants in, or has only just done so.</summary>
    private bool RingClear(Junction j, Car c)
    {
        var mine = EntryAngle(c);
        foreach (var o in j.Inside)
        {
            float at = AngleOf(o), ahead = Sweep(at, mine);
            if (ahead <= Sweep(at, ExitAngle(o)) && ahead * Roundabout.PathRadius < o.HalfL + OncomingMetres + Math.Max(o.Forward, LotSpeed) * OncomingSeconds) return false;
            if (Sweep(mine, at) * Roundabout.PathRadius < o.HalfL + c.HalfL + Gap) return false;
        }
        return true;
    }

    /// <summary>Lets a vehicle into a small roundabout: from where it stands at the line on to the circle, round it, and off into its street.</summary>
    private void GoRound(Junction j, Car c)
    {
        int from = c.Leg.End, link = c.Then!.Links[0];
        c.WayFrom = StopAt(c.Leg, c.HalfL) - 0.5f;
        c.Tail = 0;
        c.Enter = _roads.HalfAcross(j.Cell, _roads.Way(link)) + 0.5f + c.HalfL;
        var middle = From(j.Cell, 0, 0, 0);
        List<(float x, float y)> way = [];
        // where the street bends right before it they drive round that bend first
        var start = c.Leg.Length - c.WayFrom;
        if (_roads.IsBend(RoadNetwork.LinkFrom(from), out _, out _))
            for (; start > CellEdge; start = Math.Max(CellEdge, start - 1)) way.Add(On(from, RoadNetwork.LinkLength - start, c.Lat));
        float on = EntryAngle(c) - RingGate + RingJoin, round = Sweep(on, ExitAngle(c) + RingGate - RingJoin);
        // to the right the two are one place, and what is left of a full turn there is an error in the last digit
        if (round > MathF.Tau - 0.01f) round = 0;
        Curve(way, On(from, RoadNetwork.LinkLength - start, c.Lat), Corner(_roads.Way(from), c.Lat, on), At(on));
        var steps = (int)(round / (MathF.PI / 18));
        for (var i = 1; i < steps; i++) way.Add(At(on + round * i / steps));
        var lat = _roads.Lateral(link, c.ThenLane, c.Enter);
        var bends = _roads.IsBend(_roads.LinkTo(link), out _, out _);
        var end = bends ? Math.Min(c.Enter, CellEdge) : c.Enter;
        Curve(way, At(on + round), Corner(_roads.Way(link), lat, on + round), On(link, end, lat));
        while (end < c.Enter) way.Add(On(link, end = Math.Min(c.Enter, end + 1), lat));
        Follow(c, way);
        (c.Granted, c.Rounds, c.Asleep) = (true, true, false);
        c.Walked = Math.Max(0, c.Along - c.WayFrom);
        j.Inside.Add(c);

        (float x, float y) At(float angle) => (middle.x + MathF.Cos(angle) * Roundabout.PathRadius, middle.y - MathF.Sin(angle) * Roundabout.PathRadius);

        (float x, float y) On(int l, float pos, float lateral)
        {
            _roads.Place(l, pos, lateral, out var x, out var y, out _);
            return (x, y);
        }

        // where a lane of a street meets the line that touches the circle at an angle
        (float x, float y) Corner(int dir, float lateral, float angle)
        {
            Int2 u = Dirs.Offsets[dir];
            float nx = MathF.Cos(angle), ny = -MathF.Sin(angle);
            var along = (Roundabout.PathRadius - lateral * (-u.Y * nx + u.X * ny)) / (u.X * nx + u.Y * ny);
            return (middle.x + u.X * along - u.Y * lateral, middle.y + u.Y * along + u.X * lateral);
        }
    }

    /// <summary>The tightest circle a vehicle can drive round.</summary>
    private static float Turning(Car c) => c.HalfL * 1.2f + 1f;
    /// <summary>
    /// A corner drawn by <see cref="Curve"/> with both arms this many turning circles long, and a little more, is no tighter
    /// than the vehicle can steer; a tighter one swings it wide into whoever waits on the street it turns into.
    /// </summary>
    private const float Arm = 1.42f;

    private static float Far((float x, float y) a, (float x, float y) b) => MathF.Sqrt((a.x - b.x) * (a.x - b.x) + (a.y - b.y) * (a.y - b.y));

    // ---- driving ----

    /// <summary>A point of the way <paramref name="on"/> metres ahead of where the vehicle is along it.</summary>
    private void Point(Car c, float on, out float x, out float y, out float h)
    {
        if (c.Crossing || c.Pull != Pull.None)
        {
            var at = c.Walked + on;
            if (at < c.WayLength)
            {
                for (var i = 1; i < c.Way.Length; i++)
                {
                    var l = c.Pieces[i];
                    if (at > l) { at -= l; continue; }
                    var t = l > 0 ? at / l : 0;
                    (x, y) = (c.Way[i - 1].x + (c.Way[i].x - c.Way[i - 1].x) * t, c.Way[i - 1].y + (c.Way[i].y - c.Way[i - 1].y) * t);
                    h = MathF.Atan2(c.Way[i].y - c.Way[i - 1].y, c.Way[i].x - c.Way[i - 1].x);
                    return;
                }
            }
            if (c.Pull == Pull.In)
            {
                var (a, b) = (c.Way[^2], c.Way[^1]);
                h = MathF.Atan2(b.y - a.y, b.x - a.x);
                (x, y) = (b.x + MathF.Cos(h) * (at - c.WayLength), b.y + MathF.Sin(h) * (at - c.WayLength));
                return;
            }
            if (c.Pull == Pull.Out)
            {
                Spot(c.Leg, c.Enter + at - c.WayLength, c.Lat, c.Lane, out x, out y, out h);
                return;
            }
            var beyond = c.Enter + at - (at >= c.WayLength ? c.WayLength : 0);
            Spot(c.Then!, beyond, c.Then!.Drifts && Turn(c.Leg.End, c.Then.Links[0]) == 0 ? Over(c.Then, beyond, c.ThenLane, c.Lat, beyond - c.Enter) : float.NaN, c.ThenLane, out x, out y, out h);
            return;
        }
        Spot(c.Leg, c.Along + on, c.Leg.Drifts ? Over(c.Leg, c.Along + on, c.Lane, c.Lat, on) : c.Lat, c.Lane, out x, out y, out h);
    }

    /// <summary>How far to the right one will be who makes for a lane that moves over, so many metres further on.</summary>
    private float Over(Leg leg, float along, int lane, float lat, float on)
    {
        var i = LinkAt(leg, along);
        var aim = _roads.Lateral(leg.Links[i], lane, along - i * RoadNetwork.LinkLength);
        return lat + Math.Clamp(aim - lat, -DriftSlant * Math.Max(0, on), DriftSlant * Math.Max(0, on));
    }

    private void Spot(Leg leg, float along, float lat, int lane, out float x, out float y, out float h)
    {
        var i = LinkAt(leg, along);
        var link = leg.Links[i];
        var pos = along - i * RoadNetwork.LinkLength;
        if (float.IsNaN(lat)) lat = _roads.Lateral(link, lane, pos);
        _roads.Place(link, Math.Clamp(pos, 0, RoadNetwork.LinkLength), lat, out x, out y, out h);
        // the road ends here: straight on
        var over = pos - Math.Clamp(pos, 0, RoadNetwork.LinkLength);
        x += MathF.Cos(h) * over;
        y += MathF.Sin(h) * over;
    }

    /// <summary>Where along its way the body has come to: it depends on nothing but the vehicle itself.</summary>
    private void Measure(Car c)
    {
        Point(c, 0, out var x, out var y, out var h);
        var on = Math.Clamp((c.X - x) * MathF.Cos(h) + (c.Y - y) * MathF.Sin(h), -2, Math.Max(0, c.Forward) * StepSeconds * 1.5f + 0.02f);
        // knocked off its way: pick it up again where that is nearest
        var off = Far((x + MathF.Cos(h) * on, y + MathF.Sin(h) * on), (c.X, c.Y));
        if (off > 1.5f)
            for (var t = -3f; t <= 6; t += 0.5f)
            {
                Point(c, t, out x, out y, out _);
                var d = Far((x, y), (c.X, c.Y));
                if (d < off - 0.05f) (off, on) = (d, t);
            }
        c.Moved = on;
    }

    /// <summary>Runs over everybody awake, shared out over the cores when there are many.</summary>
    private void Awake(Action<Car> act)
    {
        var all = _bodies.All;
        if (all.Count < RigidBodies<Car>.Parallel || OperatingSystem.IsBrowser())
        {
            foreach (var c in all)
                if (!c.Asleep) act(c);
            return;
        }
        Parallel.For(0, (all.Count + 127) / 128, k =>
        {
            for (var i = k * 128; i < Math.Min(all.Count, k * 128 + 128); i++)
                if (!all[i].Asleep) act(all[i]);
        });
    }

    /// <summary>Brings the place along the way up to date with where the body has come to.</summary>
    private void Progress(Car c)
    {
        if (c.Asleep)
        {
            c.Still += StepSeconds;
            c.Stuck += StepSeconds;
            var at = c.Leg.Links[LinkAt(c.Leg, c.Along)];
            _speed[at] = LinkSpeed(at) + (SpeedLeast - LinkSpeed(at)) * SpeedWeight;
            return;
        }
        var on = c.Moved;
        c.Still = c.Forward > GetsOn ? Math.Max(0, c.Still - StandingForgotten * StepSeconds) : c.Still + StepSeconds;
        c.Stuck = c.Forward > GetsOn ? 0 : c.Stuck + StepSeconds;
        if (c.Pull != Pull.None)
        {
            c.Walked = Math.Max(0, c.Walked + on);
            var deep = Inside(c) - LotEdge;
            if (c.Pull == Pull.In) c.Off = c.Walked > c.WayLength - deep;
            else
            {
                c.Off &= c.Walked < deep;
                if (c.Walked < c.WayLength) return;
                (c.Pull, c.Off) = (Pull.None, false);
                c.Along = c.Enter + c.Walked - c.WayLength;
            }
            return;
        }
        c.Ease = float.PositiveInfinity;
        if (c.Standing) return;
        if (c.Crossing)
        {
            c.Walked = Math.Max(0, c.Walked + on);
            // out of the junction once all of it is: the rest of a wide corner it drives on the street
            if (c.Walked < c.WayLength - c.Tail) return;
            _junctions[c.Leg.Cell].Inside.Remove(c);
            _onLeg[c.Leg.End].Remove(c);
            c.Lane = c.ThenLane;
            if (!_roads.Parts(c.Leg.Cell) || Turn(c.Leg.End, c.Then!.Links[0]) != 0) c.Lat = _roads.Lateral(c.Then!.Links[0], c.Lane, c.Enter);
            Join(c, c.Then!, c.Enter + c.Walked - c.WayLength);
            return;
        }
        c.Along += on;
        if (c.Along < -RoadNetwork.LinkLength / 2 && !c.Granted && Here(c) is >= 0 and var here)
        {
            // shoved back out of the street it had come into: it goes on from the one it is in
            _onLeg[c.Leg.End].Remove(c);
            c.Lane = Math.Min(c.Lane, Kerb(here, c.Kind));
            c.Lat = _roads.Lateral(here, c.Lane, OnLink(c, here));
            Join(c, LegFrom(here, c.Kind), OnLink(c, here));
            return;
        }
        var link = c.Leg.Links[LinkAt(c.Leg, c.Along)];
        c.Planes = _roads.Planes(link);
        _speed[link] = LinkSpeed(link) + (Math.Max(SpeedLeast, c.Forward) - LinkSpeed(link)) * SpeedWeight;
        if (c.Granted && c.Along >= c.WayFrom)
        {
            c.Crossing = true;
            c.Walked = c.Along - c.WayFrom;
            c.Planes = _roads.Planes(LinkOf(c));
            return;
        }
        // change lanes one at a time, when there is a gap
        c.Lane = Math.Min(c.Lane, Kerb(link, c.Kind));
        if (!c.Granted && c.Lane != c.Want && c.Forward > ChangeSpeed && StopAt(c.Leg, c.HalfL) - c.Along > ChangeBefore && Math.Min(c.Want, Kerb(link, c.Kind)) != c.Lane)
        {
            var to = c.Lane + Math.Sign(c.Want - c.Lane);
            var clear = true;
            foreach (var o in _onLeg[c.Leg.End])
            {
                if (o == c || o.Lane != to) continue;
                var gap = o.Left - c.Left;
                var room = o.HalfL + c.HalfL + 1 + Math.Max(0, gap > 0 ? o.Forward - c.Forward : c.Forward - o.Forward) * ChangeSeconds;
                if (Math.Abs(gap) >= room) continue;
                clear = false;
                // two that run side by side at the same speed would never part, so before a turn he drops back; of two who want
                // each other's lane, only the one that is not ahead does
                var swaps = o.Want != o.Lane && Math.Sign(o.Want - o.Lane) == Math.Sign(c.Lane - o.Lane) && (gap > 0 || gap == 0 && c.Seed < o.Seed);
                if (!swaps && StopAt(c.Leg, c.HalfL) - c.Along < EaseWithin && o.Forward > ChangeSpeed && c.Arrive == float.PositiveInfinity && !_roads.Parts(c.Leg.Cell) && !_roads.AllTurn(c.Leg.End))
                    c.Ease = Math.Min(c.Ease, Math.Max(2 * ChangeSpeed, o.Forward * TooCloseShare));
            }
            if (clear) c.Lane = to;
        }
        var aim = _roads.Lateral(link, c.Lane, c.Along % RoadNetwork.LinkLength);
        c.Lat += Math.Clamp(aim - c.Lat, -1, 1) * Math.Min(1, (c.Leg.Drifts ? DriftSlant : ChangeSlant) * Math.Max(0, c.Forward) * StepSeconds / Math.Max(0.01f, Math.Min(1, Math.Abs(aim - c.Lat))));
    }

    /// <summary>The link a vehicle stands on and looks along, or -1.</summary>
    private int Here(Car c)
    {
        int x = (int)(c.X / Grid.CellMeters), y = (int)(c.Y / Grid.CellMeters);
        if (!Grid.InBounds(new Int2(x, y))) return -1;
        var cell = Grid.Index(x, y);
        // on the level it was on; a ramp has nothing below it
        if (_roads.RampOn(LinkOf(c)) is not null) return -1;
        if (RoadNetwork.IsDeck(RoadNetwork.LinkFrom(LinkOf(c))) || _roads.IsRamp(RoadNetwork.Deck(cell)) || _roads.SlopeAt(RoadNetwork.Deck(cell)) is not null) cell = RoadNetwork.Deck(cell);
        if (_roads.Lanes[cell] == 0) return -1;
        var dir = (int)MathF.Round(c.H / (MathF.PI / 2)) & 3;
        // links run from middle to middle
        if (OnLink(c, RoadNetwork.LinkId(cell, dir)) < 0) cell = _roads.Neighbor(cell, (dir + 2) & 3);
        return cell >= 0 && RoadNetwork.LinkId(cell, dir) is var link && _roads.LinkExists(link) ? link : -1;
    }

    private float OnLink(Car c, int link)
    {
        Int2 from = Grid.FromIndex(RoadNetwork.LinkFrom(link)), u = Dirs.Offsets[_roads.Way(link)];
        return (c.X - (from.X + 0.5f) * Grid.CellMeters) * u.X + (c.Y - (from.Y + 0.5f) * Grid.CellMeters) * u.Y;
    }

    private void Drive(Car c)
    {
        float forward = c.Forward, side = -c.Vx * c.S + c.Vy * c.C;
        var look = Math.Clamp(2.5f + 0.35f * forward, 3f, 8f);
        Point(c, look, out var px, out var py, out _);
        float dx = px - c.X, dy = py - c.Y, d2 = Math.Max(1, dx * dx + dy * dy);
        // the tightest circle a vehicle of this length can turn; a car can just turn back in a street
        var tightest = 1 / Turning(c);
        var bend = Math.Clamp(2 * (-dx * c.S + dy * c.C) / d2, -tightest, tightest);
        if (dx * c.C + dy * c.S < 0)
        {
            bend = bend < 0 ? -tightest : tightest;
            // what lies beside or behind within the turning circle can only be reached by backing
            if (c.Back <= 0 && d2 < 4 / (tightest * tightest) && forward < 3) c.Back = BackToTurn;
        }

        var want = _roads.SpeedLimit(c.Crossing ? c.Then!.Links[0] : c.Leg.Links[LinkAt(c.Leg, c.Along)]);
        if (c.Standing || c.Around >= 0) want = 0;
        else if (c.Pull != Pull.None) want = Math.Min(want, LotSpeed);
        // the building is right behind the junction: slow enough for its driveway once he is there
        else if (c.Crossing) want = Math.Min(want, SpeedIntoLot(c));
        else
        {
            var left = float.PositiveInfinity;
            // in at a building without stopping, if nobody comes the other way
            if (c.Arrive < float.PositiveInfinity) left = Exits[c.Dest] ? float.PositiveInfinity : c.Arrive - c.Along + (c.Side != 0 && !c.Cuts ? 4 : 2);
            else if (!c.Granted) left = StopAt(c.Leg, c.HalfL) - c.Along;
            left = Math.Max(0, left);
            if (Crosswalks.Any && c.Kind is not (VehicleKinds.FireEngine or VehicleKinds.Ambulance)) left = Math.Min(left, ToCrosswalk(c, forward));
            want = Math.Min(want, Math.Min(left * RollUp, MathF.Sqrt(2 * Brake * left)));
        }
        // slow down in time for a bend of the road
        Point(c, BendMetres + forward * BendSeconds, out _, out _, out var later);
        if (c.Pull == Pull.None && Math.Abs(MathF.IEEERemainder(later - c.H, MathF.Tau)) > BendTurn) want = Math.Min(want, CornerSpeed);
        // and for the turn itself
        want = Math.Min(want, MathF.Sqrt(Grip * GripInTurns / Math.Max(0.001f, Math.Abs(bend))));
        if (c.Granted && (Turn(c.Leg.End, c.Then!.Links[0]) != 0 || _roads.IsSmallRoundabout(c.Leg.Cell))) want = Math.Min(want, c.Crossing ? CornerSpeed : MathF.Sqrt(CornerSpeed * CornerSpeed + 2 * Brake * Math.Max(0, StopAt(c.Leg, c.HalfL) - c.Along)));
        want = Math.Min(want, c.Ease);
        want = Math.Min(want, Ahead(c, forward, bend, out var wedged));
        if (c.Back > 0) c.Back -= StepSeconds;
        if (c.Back > 0 && Behind(c)) (want, bend) = (-BackSpeed, -bend);
        // stands, is held where it stands, and nothing about it changes until something moves near it
        if (want < Settled && Math.Abs(forward) < Settled && Math.Abs(side) < Settled && Math.Abs(c.W) < Settled && !wedged && c.Back <= 0
            && c is { Pull: Pull.None, Crossing: false, Granted: false, Standing: false, Around: < 0 })
        {
            (c.Asleep, c.Stirred, c.SleepBend, c.NextVx, c.NextVy, c.NextW) = (true, false, bend, 0, 0, 0);
            return;
        }

        var push = Math.Clamp(want - forward, -Grip * StepSeconds, Engine * StepSeconds);
        var slide = Math.Clamp(-side, -Grip * StepSeconds, Grip * StepSeconds);
        c.NextVx = c.Vx + c.C * push - c.S * slide;
        c.NextVy = c.Vy + c.S * push + c.C * slide;
        c.NextW = c.W + Math.Clamp(forward * bend - c.W, -8 * StepSeconds, 8 * StepSeconds);
    }

    /// <summary>How fast one may still be in a junction who turns off into a building on the very next cell.</summary>
    private float SpeedIntoLot(Car c)
    {
        var link = c.Then!.Links[0];
        if (_roads.LinkTo(link) != c.Dest || c.Ends.ToSide < 0 || Exits[c.Dest] || SideOf(new(c.Dest, c.Ends.ToSide), c.Ends.ToLot, _roads.Way(link)) is var side && side is not (1 or -1)) return float.PositiveInfinity;
        var left = c.WayLength - c.Walked + RoadNetwork.LinkLength - c.Enter + DriveAt(c, c.Dest, _roads.Way(link), side, leaving: false) - Swing(c);
        return MathF.Sqrt(LotSpeed * LotSpeed + 2 * Brake * Math.Max(0, left));
    }

    /// <summary>Below this a vehicle that wants to go no faster stands, and may sleep.</summary>
    private const float Settled = 0.02f;
    private readonly List<(float x, float y)> _gone = [];

    /// <summary>Sleepers wake when anybody moves, or is put down, or goes, where they would have looked ahead.</summary>
    private void Wake()
    {
        foreach (var (x, y) in _gone)
            foreach (var o in _bodies.Near(x, y, Sight))
                o.Asleep = false;
        _gone.Clear();
        // what held a sleeper may have gone without being seen to go: now and then it looks again
        var asleep = false;
        foreach (var b in _bodies.All)
        {
            if (b.Asleep && (_steps + (uint)b.Seed) % LookAgain == 0) b.Asleep = false;
            asleep |= b.Asleep;
        }
        // first who moves, then whom they wake: waking only ever sets, so the order it happens in changes nothing
        Awake(_stir);
        // most of the time nobody sleeps, and then there is nobody to look round for
        if (asleep) Awake(_rouse);
    }

    private void Stirs(Car b)
    {
        // a nudge does not count; a creep does, once it adds up
        float mx = b.X - b.SeenX, my = b.Y - b.SeenY;
        b.Stirred = b.Fresh || b.Vx * b.Vx + b.Vy * b.Vy >= Stir * Stir || Math.Abs(b.W) >= Stir || mx * mx + my * my >= Stir * Stir;
        if (b.Stirred) (b.SeenX, b.SeenY, b.Fresh) = (b.X, b.Y, false);
    }

    private void Rouses(Car b)
    {
        if (!b.Stirred) return;
        foreach (var o in _bodies.Near(b.X, b.Y, Sight))
            if (o.Asleep && Sees(o, b)) o.Asleep = false;
    }

    /// <summary>Steps between two looks of a sleeper, whatever happens round it: two seconds.</summary>
    private const int LookAgain = (int)(2 / StepSeconds + 0.5f);
    /// <summary>Further than any sleeper looks ahead: half a bus, nine metres, and half a bus beyond.</summary>
    private const float Sight = 21;
    /// <summary>Metres a second, or metres since it was last seen to move, from which somebody awake is seen to move.</summary>
    private const float Stir = 0.05f;

    /// <summary>Whether a sleeper would find somebody in its way, if it looked again: as <see cref="Ahead"/> does, standing.</summary>
    private static bool Sees(Car c, Car o)
    {
        if (o.Apart(c)) return false;
        float dx = o.X - c.X, dy = o.Y - c.Y, along = dx * c.C + dy * c.S;
        if (along <= 0 || along > c.HalfL + 9 + o.HalfL) return false;
        float ac = Math.Abs(c.C * o.C + c.S * o.S), sin = Math.Abs(c.C * o.S - c.S * o.C);
        return Math.Abs(-dx * c.S + dy * c.C - c.SleepBend * along * along / 2) <= c.HalfW + sin * o.HalfL + ac * o.HalfW + 0.15f;
    }

    /// <summary>Whether there is room to back off.</summary>
    private bool Behind(Car c)
    {
        foreach (var o in _bodies.Near(c.X, c.Y, c.HalfL + 9))
        {
            if (ReferenceEquals(o, c) || o.Apart(c)) continue;
            float dx = o.X - c.X, dy = o.Y - c.Y, along = -(dx * c.C + dy * c.S);
            float ac = Math.Abs(c.C * o.C + c.S * o.S), sin = Math.Abs(c.C * o.S - c.S * o.C);
            if (along > 0 && Math.Abs(-dx * c.S + dy * c.C) < c.HalfW + sin * o.HalfL + ac * o.HalfW && along - c.HalfL - ac * o.HalfL - sin * o.HalfW < 0.6f) return false;
        }
        return true;
    }

    /// <summary>Whether somebody further on is still moving over into the lane one is in, or coming out of a lot into it.</summary>
    private static bool Joining(Car c, Car o)
    {
        var (leg, lane) = c.Crossing ? (c.Then!, c.ThenLane) : (c.Leg, c.Lane);
        // seen only once it is in the lane, it leaves whoever follows no room to brake for it;
        // legs that begin at different places along a road end at the same link
        if (o.Pull == Pull.Out && !c.Crossing && c.Pull == Pull.None && o.Leg.End == leg.End && o.Lane == lane && o.Left < c.Left) return true;
        return leg.Drifts && !o.Crossing && o.Leg == leg && o.Lane == lane && (c.Crossing || o.Along > c.Along);
    }

    /// <summary>The speed from which one still stops in the gap after driving on for <see cref="FollowSeconds"/> first.</summary>
    private float Keeping(float away, float gap)
    {
        var slow = Brake * BrakeShare * FollowSeconds;
        return MathF.Sqrt(slow * slow + away * away + 2 * Brake * BrakeShare * gap) - slow;
    }

    /// <summary>The speed at which the vehicle can still stop behind whatever is in its way.</summary>
    private float Ahead(Car c, float forward, float bend, out bool wedged)
    {
        wedged = false;
        var limit = float.PositiveInfinity;
        var reach = forward * forward / (2 * Brake) + c.HalfL + 9;
        // only what lies before it: at speed that is a long way, and most roads are straight
        var aside = Math.Min(reach, 12 + Math.Abs(bend) * reach * reach / 2);
        var far = reach + 12;
        foreach (var o in _bodies.Along(c.X, c.Y, c.X + c.C * far, c.Y + c.S * far, aside))
        {
            if (ReferenceEquals(o, c) || o.Apart(c)) continue;
            float dx = o.X - c.X, dy = o.Y - c.Y, along = dx * c.C + dy * c.S;
            if (along <= 0 || along > reach + o.HalfL) continue;
            float cos = c.C * o.C + c.S * o.S, ac = Math.Abs(cos), sin = Math.Abs(c.C * o.S - c.S * o.C);
            var across = -dx * c.S + dy * c.C - bend * along * along / 2;
            if (Math.Abs(across) > c.HalfW + sin * o.HalfL + ac * o.HalfW + 0.15f && !Joining(c, o)) continue;
            // each sees the other ahead: who is further on goes first
            var its = -(dx * o.C + dy * o.S);
            if (its > 0 && (its > along + 0.05f || its > along - 0.05f && c.Seed < o.Seed)) continue;
            // two that block each other's way: whoever has waited a while drives on through the other
            if (cos < 0.9f && along < c.HalfL + o.HalfL + 2) wedged = true;
            if (c.Still > NoseAfter && cos < 0.85f)
            {
                limit = Math.Min(limit, NoseSpeed);
                continue;
            }
            var gap = along - c.HalfL - ac * o.HalfL - sin * o.HalfW - StandOff;
            var away = Math.Max(0, o.Vx * c.C + o.Vy * c.S);
            limit = Math.Min(limit, gap <= 0 ? away * TooCloseShare : FollowSeconds <= 0 ? MathF.Sqrt(away * away + 2 * Brake * BrakeShare * gap) : Keeping(away, gap));
        }
        return limit;
    }
}
