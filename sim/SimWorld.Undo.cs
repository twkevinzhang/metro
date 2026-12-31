namespace OpenCity.Sim;

/// <summary>
/// Taking back what the player did last. Only what that changed is put back as it was: time goes on, whoever moved out stays away,
/// and what was paid is gone.
/// </summary>
public sealed partial class SimWorld
{
    /// <summary>How many steps can be taken back, one after the other.</summary>
    public const int UndoSteps = 20;

    private readonly List<UndoStep> _steps = [];
    /// <summary>What the last step set, if it can be set again in the same step: the vehicles of a line, dragged up and down.</summary>
    private object? _setting;

    /// <summary>The cells taking back the last step would change; null when there is nothing to take back.</summary>
    public IReadOnlyCollection<int>? UndoCells => _steps.Count > 0 ? _steps[^1].Cells : null;
    /// <summary>Goes up whenever <see cref="UndoCells"/> may have changed.</summary>
    public int UndoVersion { get; private set; }

    /// <summary>A line by its stops as cells: ids are given to other buildings once theirs is gone.</summary>
    /// <param name="Rush">See <see cref="BusLine.RushBuses"/>; 0 for trains.</param>
    private readonly record struct Course(int[] Stops, bool Loop, int Vehicles, int Color, int Rush = 0);

    /// <summary>How many coaches a terminal runs, all day and in the rush hours; none for any other building.</summary>
    private readonly record struct Coaching(int AllDay, int Rush);

    private Coaching CoachingOf(int building) => Buses.CoachesOf(building) is { } line ? new(line.Buses, line.RushBuses) : default;

    private readonly record struct Site(Int2 Cell, BuildingKind Kind);

    /// <summary>A building that was torn down, as it was.</summary>
    private readonly record struct Razed(Building Was, Coaching Coaches);

    /// <summary>All that a player may change, before he does.</summary>
    private sealed class Before(SimWorld w)
    {
        public readonly RoadNetwork.Layout Roads = w.Roads.Keep();
        public readonly ZoneType[] Zones = [.. w.Zones];
        public readonly bool[] Low = [.. w.LowDensity];
        public readonly IndustryKind[] Industry = [.. w.Industry];
        public readonly (Building Building, Int2 Cell, Coaching Coaches)[] Buildings = [.. w.Buildings.Where(b => b is not null).Select(b => (b!, b!.Cell, w.CoachingOf(b.Id)))];
        public readonly Transport Transport = new(w);
        public readonly long Money = w.Budget.Money, Credit = w.MetroCredit, TrainsOnCredit = w._trainsOnCredit;
    }

    /// <summary>Stops, lines and crosswalks.</summary>
    private sealed class Transport(SimWorld w)
    {
        public readonly HashSet<int> Stops = [.. w.StopCells];
        public readonly Course[] Buses = [.. w.Transit.Buses.Capture().Select(l => new Course(l.Stops, l.Loop, l.Vehicles, l.Color, l.Rush))];
        public readonly Course[] Metro = [.. w.Transit.Metro.Capture().Select(l => new Course([.. l.Stops.Select(s => Grid.Index(w.Buildings[s]!.Cell))], l.Loop, l.Vehicles, l.Color))];
        public readonly HashSet<int> Crosswalks = [.. w._crossings.Placed], NoCrosswalks = [.. w._crossings.Taken], Bridges = [.. w._crossings.Bridges];

        /// <summary>The cells where it is not the same now.</summary>
        public HashSet<int> Changed(Transport now)
        {
            var cells = new HashSet<int>(Stops);
            cells.SymmetricExceptWith(now.Stops);
            cells.UnionWith(Crosswalks.Except(now.Crosswalks).Concat(now.Crosswalks.Except(Crosswalks)));
            cells.UnionWith(NoCrosswalks.Except(now.NoCrosswalks).Concat(now.NoCrosswalks.Except(NoCrosswalks)));
            cells.UnionWith(Bridges.Except(now.Bridges).Concat(now.Bridges.Except(Bridges)));
            foreach (var (mine, theirs) in new[] { (Buses, now.Buses), (Metro, now.Metro) })
                foreach (var line in Without(mine, theirs).Concat(Without(theirs, mine))) cells.UnionWith(line.Stops);
            return cells;
        }

        private static IEnumerable<Course> Without(Course[] lines, Course[] others) =>
            lines.Where(l => !others.Any(o => o.Color == l.Color && o.Loop == l.Loop && (o.Vehicles, o.Rush) == (l.Vehicles, l.Rush) && o.Stops.SequenceEqual(l.Stops)));
    }

    private sealed class UndoStep
    {
        /// <summary>Null where the step changed no road.</summary>
        public RoadNetwork.Layout? Roads;
        public List<(int Cell, ZoneType Zone, bool Low, IndustryKind Industry)> Zones = [];
        public List<Site> Built = [];
        public List<(Site Now, Int2 From)> Moved = [];
        public List<Razed> Razed = [];
        /// <summary>How many coaches terminals ran that are still there.</summary>
        public List<(Int2 Cell, Coaching Coaches)> Coaches = [];
        /// <summary>Null where the step changed none of it.</summary>
        public Transport? Transport;
        /// <summary>What it brought in, to be paid back.</summary>
        public long Income;
        /// <summary>The same for what it added to the credit for the metro, and what trains on credit were worth before.</summary>
        public long Credit, TrainsOnCredit;
        public HashSet<int> Cells = [];
    }

    /// <summary>Does what the player orders, and keeps what it takes to undo it.</summary>
    public void Obey(ISimCommand c)
    {
        if (c is Sim.Undo or Sim.BookEvent or Sim.RepayLoan)
        {
            c.Apply(this);
            return;
        }
        var before = new Before(this);
        var chosen = ChoicesMade;
        c.Apply(this);
        if (ChoicesMade > chosen)
        {
            // chosen for good, and a street that was cleared for it would come back underneath
            _steps.Clear();
            _setting = null;
            UndoVersion++;
            return;
        }
        object? setting = c switch
        {
            Sim.SetLineBuses s => (nameof(SetLineBuses), s.Line), Sim.SetLineRushBuses s => (nameof(SetLineRushBuses), s.Line),
            Sim.SetCoaches s => (nameof(SetCoaches), s.Terminal), Sim.SetRushCoaches s => (nameof(SetRushCoaches), s.Terminal), _ => null,
        };
        if (StepSince(before) is not { } step) return;
        // the first of them remembers how it was
        if (setting is null || !setting.Equals(_setting)) _steps.Add(step);
        _setting = setting;
        if (_steps.Count > UndoSteps) _steps.RemoveAt(0);
        UndoVersion++;
    }

    /// <summary>What has changed since, or null when nothing has.</summary>
    private UndoStep? StepSince(Before was)
    {
        var step = new UndoStep { Income = Math.Max(0, Budget.Money - was.Money), Credit = Math.Max(0, MetroCredit - was.Credit), TrainsOnCredit = was.TrainsOnCredit };
        if (was.Roads.Changed() is { Count: > 0 } roads)
        {
            step.Roads = was.Roads;
            step.Cells.UnionWith(roads);
        }
        for (var i = 0; i < Grid.CellCount; i++)
        {
            if (Zones[i] == was.Zones[i] && LowDensity[i] == was.Low[i] && Industry[i] == was.Industry[i]) continue;
            step.Zones.Add((i, was.Zones[i], was.Low[i], was.Industry[i]));
            step.Cells.Add(i);
        }
        var stood = new HashSet<Building>();
        foreach (var (b, cell, coaches) in was.Buildings)
        {
            stood.Add(b);
            if (Buildings[b.Id] != b) step.Razed.Add(new(b, coaches));
            else if (b.Cell != cell) step.Moved.Add((new(b.Cell, b.Kind), cell));
            else if (CoachingOf(b.Id) != coaches) step.Coaches.Add((cell, coaches));
            else continue;
            Mark(cell, b.Size);
            Mark(b.Cell, b.Size);
        }
        foreach (var b in Buildings)
        {
            if (b is null || stood.Contains(b)) continue;
            step.Built.Add(new(b.Cell, b.Kind));
            Mark(b.Cell, b.Size);
        }
        if (was.Transport.Changed(new(this)) is { Count: > 0 } stops)
        {
            step.Transport = was.Transport;
            step.Cells.UnionWith(stops);
        }
        return step.Cells.Count > 0 ? step : null;

        void Mark(Int2 cell, int size) => step.Cells.UnionWith(Lot(cell, size).Select(Grid.Index));
    }

    /// <summary>
    /// Puts back what the player changed last. Nothing that was paid is returned, and what it brought in has to be paid back: otherwise
    /// trains could be sold over and over.
    /// </summary>
    public bool Undo()
    {
        if (_steps.Count == 0)
        {
            Emit(SimEvent.Invalid);
            return false;
        }
        var step = _steps[^1];
        if (step.Credit > MetroCredit || step.Income > 0 && !Budget.TrySpend(step.Income))
        {
            Emit(SimEvent.NotEnoughMoney);
            return false;
        }
        MetroCredit -= step.Credit;
        _trainsOnCredit = step.TrainsOnCredit;
        _steps.RemoveAt(_steps.Count - 1);
        _setting = null;
        UndoVersion++;

        foreach (var site in step.Built)
            if (StandingAt(site) is { } b) Demolish(b.Id);
        if (step.Roads is { } roads)
        {
            roads.PutBack();
            for (var i = 0; i < Grid.CellCount; i++)
                if (BuildingAt[i] >= 0 && (Roads.Lanes[i] > 0 || Roads.IsCovered(i))) Demolish(BuildingAt[i]);
        }
        foreach (var (now, from) in step.Moved)
            if (StandingAt(now) is { } b) Shift(b, from);
        foreach (var (cell, zone, low, industry) in step.Zones)
        {
            if (BuildingAt[cell] is >= 0 and var id && Buildings[id] is { Kind: BuildingKind.Zoned } grown && (GivesWayTo(grown, zone, low) || grown.Industry != industry)) Demolish(id);
            (_land.Zones[cell], _land.Low[cell], _land.Industry[cell]) = (zone, low, industry);
        }
        var terminals = step.Coaches;
        foreach (var (was, coaches) in step.Razed)
        {
            PutUp(was);
            if (coaches.AllDay > 0) terminals.Add((was.Cell, coaches));
        }

        if (step.Roads is not null) AfterRoadsChanged();
        RecomputeUtilities();
        RecomputeCivic();
        foreach (var (cell, coaches) in terminals)
        {
            if (BuildingOn(cell) is not { Kind: BuildingKind.CoachTerminal } b) continue;
            SetCoaches(b.Id, coaches.AllDay);
            SetRushCoaches(b.Id, coaches.Rush);
        }
        if (step.Transport is { } transport) PutBack(transport);
        CityVersion++;
        Emit(SimEvent.Built);
        return true;
    }

    /// <summary>The building the player put there, unless it has gone since.</summary>
    private Building? StandingAt(Site site) => BuildingOn(site.Cell) is { } b && b.Kind == site.Kind && b.Cell == site.Cell ? b : null;

    /// <summary>A building that was torn down stands again as it was, without the people.</summary>
    private void PutUp(Building was)
    {
        foreach (var c in Lot(was.Cell, was.Size))
            if (BuildingAt[Grid.Index(c)] is >= 0 and var id) Demolish(id);
        var b = NewBuilding(was.Cell, was.Kind, was.Zone, was.Size);
        (b.Seed, b.Look, b.Industry, b.Low) = (was.Seed, was.Look, was.Industry, was.Low);
        b.Level = was.Level;
        (b.Garbage, b.TrashPile) = (was.Garbage, was.TrashPile);
        if (was.Abandoned)
        {
            (b.Abandoned, b.Exit, b.BadDays) = (true, was.Exit, was.BadDays);
            b.LandState.MendedDays = was.LandState.MendedDays;
        }
        (b.Packed, b.LoadsWaiting) = (was.Packed, was.LoadsWaiting);
        b.Stock = was.Stock;
        foreach (var c in Lot(b.Cell, b.Size)) Occupy(Grid.Index(c), b.Id);
        b.Doors = DoorsAt(b.Cell, b.Kind, was.AccessCell);
        if (b.Kind is BuildingKind.MetroStation or BuildingKind.MetroPortal)
        {
            Transit.Metro.CountBoardings(b.Id, b.BoardingState);
            Transit.Metro.AddStation(b.Id, Clock.PhysicsSeconds);
        }
        if (b.Kind == BuildingKind.CoachTerminal) OpenTerminal(b);
    }

    private void PutBack(Transport was)
    {
        Transit.Metro.Become(was.Metro.Select(l => new SavedLine([.. l.Stops.Select(c => BuildingAt[c]).Where(IsStation)], l.Loop, l.Vehicles, l.Color)).Where(l => l.Stops.Length > 1), Clock.PhysicsSeconds);
        Transit.Buses.Become(was.Stops, was.Buses.Select(l => new SavedLine(l.Stops, l.Loop, l.Vehicles, l.Color, l.Rush)), Clock.PhysicsSeconds);
        _crossings.Remember(was.Crosswalks, was.NoCrosswalks, was.Bridges);
        ForgetCrosswalks();
        LayCrossings();

        bool IsStation(int id) => id >= 0 && Buildings[id] is { Kind: BuildingKind.MetroStation or BuildingKind.MetroPortal };
    }
}
