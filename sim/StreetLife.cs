using System.Diagnostics;

namespace OpenCity.Sim;

/// <summary>Somebody on the street, to be drawn.</summary>
/// <param name="Heading">Which way they face, in radians (0 = east, a quarter turn = south).</param>
/// <param name="Look">The same number for the same person, always.</param>
/// <param name="Gone">Metres walked so far, for the swing of the legs.</param>
/// <param name="Wet">On a bridge.</param>
/// <param name="Up">How far up a footbridge, 0 to 1.</param>
/// <param name="Cart">With a handcart.</param>
public readonly record struct WalkerView(float X, float Z, float Heading, int Look, float Gone, bool Moving, bool Wet, float Up = 0, bool Cart = false);

/// <summary>
/// The people on the pavements: passengers on their way to and from their rides, and residents who stroll to the corner shop or a park nearby.
/// It watches the city and changes nothing in it. Nothing of it is saved: who strolls where and when follows from the day and the person.
/// </summary>
public sealed partial class StreetLife
{
    /// <summary>Metres a physics second.</summary>
    public const float Pace = MetroNetwork.WalkSpeed;
    /// <summary>Nobody hurries more than this many times their usual pace, but for a few steps.</summary>
    private const float MostHurry = 2;
    private const int FewSteps = 4;
    /// <summary>Waiting at a kerb is over when it would take this many times the pace so far to be there in time.</summary>
    private const float Patience = 1.5f;
    /// <summary>Physics seconds between two looks at who is on the way to or from a ride.</summary>
    private const double LookEvery = 2;
    /// <summary>After a jump in time of more than this, in physics seconds, everybody is found afresh.</summary>
    private const double Jump = 120;
    /// <summary>Metres beyond the edge of the view within which people already know their way.</summary>
    private const float Margin = 150;
    /// <summary>Milliseconds that may go into finding ways each time, when many ask, and the first time.</summary>
    private const double Often = 0.4, WhenMany = 3, AtFirst = 30;
    private const int Many = 30;

    public sealed class Walker
    {
        /// <summary>The trip: a resident's token, or a guest's of an event.</summary>
        public int Token { get; internal init; }
        /// <summary>The resident, or -1 for a guest of an event.</summary>
        public int Resident { get; internal init; }
        public Footing From { get; internal init; }
        public Footing To { get; internal init; }
        /// <summary>The way they are going now; null until it matters.</summary>
        public WalkPath? Path { get; internal set; }

        /// <summary>For a stroll: the building it leads to, else -1; where from; and physics seconds spent there.</summary>
        internal int Target = -1, Home = -1;
        internal double Stay;
        internal double Left, Due;
        /// <summary>No way there: nothing to be seen.</summary>
        internal bool Lost;
        internal bool Back, Moving;
        /// <summary>The street ahead is gone: they stand still until they know another way.</summary>
        internal bool Astray;
        /// <summary>For a trip: the buildings at either end, or -1 for a stop.</summary>
        internal int FromId = -1, ToId = -1;
        /// <summary>The street changed on the way out: the way back has to be found anew.</summary>
        internal bool Detour;
        internal float Gone;
        internal int Seen;

        /// <summary>They push goods or garbage.</summary>
        public bool Cart { get; internal init; }

        internal bool Strolls => Target >= 0;
    }

    private readonly Dictionary<int, Walker> _riders = [];
    private readonly List<Walker> _strollers = [];
    private readonly List<OnFoot> _onFoot = [];
    private readonly Dictionary<Handcart, Walker> _carts = [];
    private readonly List<Handcart> _pushed = [];
    private readonly int[] _carOn = new int[Grid.CellCount];
    private readonly List<(float Far, WalkerView View)> _near = [];
    /// <summary>Those near the view who have yet to find their way.</summary>
    private readonly List<(float Far, Walker Walker)> _asking = [];
    /// <summary>Ways found since the streets last changed: neighbours go the same ones.</summary>
    private readonly Dictionary<(Footing, Footing), WalkPath?> _known = [];
    private SimWorld? _world;
    private Footpaths _paths = null!;
    private double _now, _looked;
    private int _laid, _look, _frame;

    /// <summary>Everybody on foot now, seen or not. Whoever is inside a shop or a park is among them.</summary>
    public IEnumerable<Walker> Walkers => _riders.Values.Concat(_strollers).Concat(_carts.Values);

    /// <summary>Metres from the middle of the view to the last of those shown, when there were too many to show all.</summary>
    public float Reach { get; private set; }

    /// <summary>Moves everybody to where they are now and lists those near a place. To be called under the lock of the city.</summary>
    /// <param name="cars">Everything on the roads, as the city last told.</param>
    /// <param name="most">At most this many, the nearest first.</param>
    /// <param name="only">The trips of those to list, by their tokens: all of them, however far off and however many, and nobody else.</param>
    /// <param name="unhurried">For tests: takes the time to find everybody's way.</param>
    public void Update(SimWorld w, IReadOnlyList<VehicleView> cars, List<WalkerView> into, float x, float z, float reach, int most, bool unhurried = false, IReadOnlySet<int>? only = null)
    {
        into.Clear();
        if (only is not null) (reach, most) = (float.PositiveInfinity, int.MaxValue);
        Reach = reach;
        // nobody drives then either
        if (w.Leaping)
        {
            _world = null;
            return;
        }
        var now = w.Clock.PhysicsSeconds;
        var fresh = _world != w || now < _now || now - _now > Jump;
        if (fresh) Start(w);
        var crossings = w.Crossings;
        if (_laid != crossings.Version)
        {
            _laid = crossings.Version;
            _known.Clear();
            foreach (var p in Walkers) Reconsider(p);
        }
        if (fresh || now - _looked >= LookEvery) LookAtRiders(w, now);
        Stroll(w, now, fresh);

        _frame++;
        foreach (var c in cars)
            if (c.Y < 1 && c.X >= 0 && c.Z >= 0 && (int)(c.X / Grid.CellMeters) is < Grid.Size and var cx && (int)(c.Z / Grid.CellMeters) is < Grid.Size and var cz) _carOn[Grid.Index(cx, cz)] = _frame;

        _near.Clear();
        _asking.Clear();
        foreach (var p in _riders.Values)
            if (only is null || only.Contains(p.Token)) Show(p);
            else Keep(p);
        foreach (var p in _carts.Values)
            if (only is null) Show(p);
            else Keep(p);
        for (var i = _strollers.Count - 1; i >= 0; i--)
        {
            if (Gone(w, _strollers[i])) _strollers.RemoveAt(i);
            else if (only is null) Show(_strollers[i]);
            else Keep(_strollers[i]);
        }
        if (_asking.Count > 0)
        {
            // the nearest first; whoever is left over asks again next time
            _asking.Sort((a, b) => a.Far.CompareTo(b.Far));
            var clock = Stopwatch.StartNew();
            var allowed = unhurried ? double.PositiveInfinity : fresh ? AtFirst : _asking.Count > Many ? WhenMany : Often;
            foreach (var (_, p) in _asking)
            {
                if (clock.Elapsed.TotalMilliseconds > allowed)
                {
                    // whoever lost the way is seen standing there meanwhile
                    if (p.Astray && now >= p.Left && now < p.Due) Draw(p);
                    continue;
                }
                if (p.Astray) FindAnother(p);
                else FindWay(p, now);
                if (!p.Lost) Place(p);
            }
        }
        if (_near.Count > most)
        {
            _near.Sort((a, b) => a.Far.CompareTo(b.Far));
            _near.RemoveRange(most, _near.Count - most);
            if (most > 0) Reach = _near[^1].Far;
        }
        foreach (var (_, view) in _near) into.Add(view);
        _now = now;

        void Show(Walker p)
        {
            if (p.Lost) return;
            if (p.Path is null || p.Astray)
            {
                var (ax, az) = Roughly(p, now);
                if (Distance(ax - x, az - z) is var off && off <= reach + Margin) _asking.Add((off, p));
                return;
            }
            Place(p);
        }

        // those not to be listed walk on, or they would have to catch up once they are
        void Keep(Walker p)
        {
            if (!p.Lost && p.Path is not null && !p.Astray) Move(w, p, now);
        }

        void Place(Walker p)
        {
            if (Move(w, p, now)) Draw(p);
        }

        void Draw(Walker p)
        {
            var (px, pz, heading) = p.Path!.At(p.Gone, Aside(p));
            var far = Distance(px - x, pz - z);
            if (far > reach) return;
            var cell = Grid.Index((int)(px / Grid.CellMeters), (int)(pz / Grid.CellMeters));
            _near.Add((far, new(px, pz, heading, p.Resident >= 0 ? p.Resident : p.Token, p.Gone, p.Moving, w.Water[cell], p.Path!.Up(p.Gone), p.Cart)));
        }
    }

    /// <summary>Where on the pavement somebody is who is on the way, or null when they are not to be seen.</summary>
    internal (float X, float Z)? Where(int token)
    {
        if (_world is null || !_riders.TryGetValue(token, out var p) || p.Lost || p.Path is not { } path || _now < p.Left || _now >= p.Due) return null;
        var (x, z, _) = path.At(p.Gone, Aside(p));
        return (x, z);
    }

    private static float Distance(float x, float z) => MathF.Sqrt(x * x + z * z);

    private void Start(SimWorld w)
    {
        _world = w;
        _riders.Clear();
        _carts.Clear();
        _strollers.Clear();
        _known.Clear();
        _planned = -1;
        _laid = -1;
        Array.Clear(_carOn);
        _frame = 0;
        _paths = new Footpaths(w.Roads, w.Crossings, (cell, side) => OutFrom(w, cell, side));
    }

    /// <summary>Metres from the kerb to where people walk: clear of what is planted there, and on what is paved (see RoadRenderer.Sidewalks).</summary>
    public static float OutFrom(SimWorld w, int cell, int side)
    {
        // between the lamp posts, 1.2 out, and the edge of what is paved; and short of the wooden poles, 3.2 out
        const float narrow = 1.8f, paved = 2.6f, beyondTrees = 4.3f;
        var lanes = w.Roads.Lanes[cell];
        // on a walkway clear of the trees in the middle
        if (w.Roads.Walkway[cell] || w.Water[cell] || w.Roads.IsCovered(cell)) return narrow;
        if (lanes >= 6) return 0.65f;
        var land = Grid.Neighbor(cell, side);
        if (land < 0 || w.Zones[land] == ZoneType.None) return narrow;
        // before works only a strip of concrete, with a rail behind it
        if (w.Zones[land] == ZoneType.Industrial && w.Industry[land] is not (IndustryKind.Logistics or IndustryKind.Electronics or IndustryKind.Headquarters)) return lanes >= 4 ? narrow : 2.1f;
        return w.Zones[land] == ZoneType.Residential && lanes < 4 ? beyondTrees : paved;
    }

    /// <summary>Everybody keeps to the right, some more than others.</summary>
    private static float Aside(Walker p) => 0.1f + 0.3f * (float)Turns.Other(p.Token);

    // ---- to and from rides ----

    private void LookAtRiders(SimWorld w, double now)
    {
        _looked = now;
        _look++;
        w.OnFoot(_onFoot);
        foreach (var f in _onFoot)
        {
            if (f.From.At < 0 || f.To.At < 0 || f.Due <= f.Left) continue;
            if (!_riders.TryGetValue(f.Token, out var p) || p.Left != f.Left)
            {
                var who = f.Token >= 0 && w.People.TryResolve(f.Token, out var r) ? r : -1;
                // whoever has left the city meanwhile
                if (f.Token >= 0 && who < 0) continue;
                if (End(w, f.From) is not var (from, fromId) || End(w, f.To) is not var (to, toId)) continue;
                _riders[f.Token] = p = new Walker { Token = f.Token, Resident = who, From = from, To = to, FromId = fromId, ToId = toId, Left = f.Left, Due = f.Due };
            }
            // whoever moved away, or whose way leads to what is no longer there
            else if (p.Resident >= 0 && !w.People.TryResolve(p.Token, out _) || !(p.ToId >= 0 ? HasDoor(w, p.ToId, p.To) : w.Buses.Stops.ContainsKey(p.To.Cell))) p.Lost = true;
            p.Seen = _look;
        }
        foreach (var (token, p) in _riders)
            if (p.Seen != _look) _riders.Remove(token);
        LookAtCarts(w);
    }

    private void LookAtCarts(SimWorld w)
    {
        w.Handcarts(_pushed);
        foreach (var c in _pushed)
        {
            if (!_carts.TryGetValue(c, out var p))
            {
                if (Ends(w, c.From, c.To) is not var (from, to)) continue;
                _carts[c] = p = new Walker { Token = HashCode.Combine(c.From, c.To, (int)c.Left), Resident = -1, From = from, To = to, Left = c.Left, Due = c.Due, Cart = true };
            }
            p.Seen = _look;
        }
        foreach (var (cart, p) in _carts)
            if (p.Seen != _look) _carts.Remove(cart);
    }

    /// <summary>The doors onto the walkways that two buildings have nearest to each other.</summary>
    private static (Footing From, Footing To)? Ends(SimWorld w, int from, int to)
    {
        (Footing, Footing)? best = null;
        var least = int.MaxValue;
        foreach (var a in w.DoorsOf(from))
            foreach (var b in w.DoorsOf(to))
                if (a.OnFoot && b.OnFoot && Grid.FromIndex(a.Cell).ManhattanTo(Grid.FromIndex(b.Cell)) is var far && far < least) (best, least) = ((a.Foot, b.Foot), far);
        return best;
    }

    private static (Footing At, int Building)? End(SimWorld w, WalkEnd end)
    {
        if (end.Kind == WalkEndKind.Stop) return (new(end.At), -1);
        if (end.Kind == WalkEndKind.Station)
        {
            foreach (var d in w.DoorsOf(end.At))
                if (d.Side == end.Side) return (d.Foot, end.At);
            return null;
        }
        return end.Side >= 0 && Grid.Neighbor(end.At, end.Side) is >= 0 and var lot && w.BuildingAt[lot] is >= 0 and var id ? (new(end.At, end.Side), id) : null;
    }

    /// <summary>Whether a building still has this door.</summary>
    private static bool HasDoor(SimWorld w, int id, Footing door) => Array.Exists(w.DoorsOf(id), d => d.Foot == door);

    // ---- on the way ----

    /// <summary>Where somebody is who has no way yet: as the crow flies.</summary>
    private static (float X, float Z) Roughly(Walker p, double now)
    {
        var (a, b) = (Grid.FromIndex(p.From.Cell), Grid.FromIndex(p.To.Cell));
        var t = p.Strolls ? 0.5f : (float)Math.Clamp((now - p.Left) / (p.Due - p.Left), 0, 1);
        return ((a.X + (b.X - a.X) * t + 0.5f) * Grid.CellMeters, (a.Y + (b.Y - a.Y) * t + 0.5f) * Grid.CellMeters);
    }

    private static int Cells(Walker p) => Grid.FromIndex(p.From.Cell).ManhattanTo(Grid.FromIndex(p.To.Cell));

    /// <summary>Metres of way that a stroll is worth.</summary>
    private static float Farthest(Walker p) => Farthest(Cells(p));

    internal static float Farthest(int cells) => (cells + FewSteps) * Grid.CellMeters * 4;

    private WalkPath? Way(Walker p, Footing from, Footing to)
    {
        if (_known.TryGetValue((from, to), out var path)) return path;
        path = _known.TryGetValue((to, from), out var back) ? back?.Reversed() : _paths.Route(from, to, Farthest(p));
        return _known[(from, to)] = path;
    }

    private void FindWay(Walker p, double now)
    {
        var (from, to) = p.Back ? (p.To, p.From) : (p.From, p.To);
        var path = Way(p, from, to);
        if (path is null || !p.Strolls && path.Length > (p.Due - p.Left) * Pace * MostHurry && Cells(p) > FewSteps)
        {
            p.Lost = true;
            return;
        }
        p.Path = path;
        if (p.Strolls) p.Due = p.Left + path.Length / Pace;
        p.Gone = path.Length * (float)Math.Clamp((now - p.Left) / (p.Due - p.Left), 0, 1);
    }

    /// <summary>Takes somebody along to where they are now; false when they are not out on the street.</summary>
    private bool Move(SimWorld w, Walker p, double now)
    {
        if (p.Strolls && !p.Back && now >= p.Due + p.Stay)
        {
            if ((p.Detour ? Way(p, p.To, p.From) : p.Path!.Reversed()) is not { } home)
            {
                p.Lost = true;
                return false;
            }
            var walk = home.Length / Pace;
            (p.Back, p.Path, p.Left) = (true, home, p.Due + p.Stay);
            p.Due = p.Left + walk;
            p.Gone = p.Path.Length * (float)Math.Clamp((now - p.Left) / walk, 0, 1);
        }
        if (now < p.Left || now >= p.Due) return false;
        var (path, passed) = (p.Path!, now - _now);
        if (passed <= 0 || passed > Jump) return true;
        p.Moving = false;
        var left = path.Length - p.Gone;
        var pace = left / (float)Math.Max(p.Due - now + passed, 0.01);
        var usual = path.Length / (float)(p.Due - p.Left);
        var step = pace * (float)Math.Min(passed, now - p.Left);
        p.Moving = true;
        if (pace <= usual * Patience)
            foreach (var c in path.Crossings)
            {
                // a little back from the kerb, not all in one spot
                var stop = Math.Max(0, c.From - 0.2f - 1.5f * (float)Turns.Third(p.Token));
                if (p.Gone > stop) continue;
                if (p.Gone + step <= stop) break;
                if (!Blocked(w, c)) break;
                p.Gone = stop;
                p.Moving = false;
                return true;
            }
        p.Gone = Math.Min(path.Length, p.Gone + step);
        return true;
    }

    /// <summary>Whether cars have the crossing: those along the arm have green, or without lights one is coming and does not wait for people on foot.</summary>
    private bool Blocked(SimWorld w, Crossing c) => !c.Bridge && (w.Roads.HasLights(c.Cell) ? w.Traffic.IsGreen(c.Cell, c.Arm) : _carOn[c.Cell] == _frame && !(c.Midway && w.Traffic.LetsAcross(c.Cell, (c.To - c.From) / Pace)));

    /// <summary>Streets have changed: whoever finds the way ahead gone has to look for another.</summary>
    private void Reconsider(Walker p)
    {
        if (p.Path is not { } path || _paths.StillThere(path)) return;
        p.Detour = true;
        if (_now < p.Left)
        {
            p.Path = null;
            return;
        }
        // inside, until it is time to go home
        if (p.Strolls && !p.Back && _now >= p.Due) return;
        p.Astray = true;
        p.Moving = false;
    }

    /// <summary>Another way from where somebody stands.</summary>
    private void FindAnother(Walker p)
    {
        p.Astray = false;
        var path = p.Path!;
        var (x, z, _) = path.At(p.Gone);
        p.Path = _paths.Route(x, z, p.Back ? p.From : p.To, Math.Max(path.Length, FewSteps * Grid.CellMeters) * MostHurry);
        if (p.Path is null)
        {
            p.Lost = true;
            return;
        }
        p.Gone = 0;
        // what is left of the way is walked in the time that is left for it
        p.Left = Math.Max(p.Left, _now);
        if (p.Strolls) p.Due = p.Left + p.Path.Length / Pace;
        else if (p.Path.Length > (p.Due - p.Left) * Pace * MostHurry && p.Path.Length > FewSteps * Grid.CellMeters) p.Lost = true;
    }
}
