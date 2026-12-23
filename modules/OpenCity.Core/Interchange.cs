namespace OpenCity.Sim;

/// <summary>
/// Diamond: a ramp in each quarter, and lights where they meet the street. Trumpet: for a street that ends at the highway, with one
/// loop on the far side. Cloverleaf: a ramp and a loop in each quarter. The last two have no lights at all.
/// </summary>
public enum InterchangeKind : byte { Diamond, Trumpet, Cloverleaf }

/// <summary>
/// An interchange, by the cell where a north–south highway and a street cross. The highway rises onto a deck over the street;
/// ramps leave and join it on the right. Turned: half a turn round, for a trumpet whose street comes from the west. LaidWest and
/// LaidEast: how many cells of the street, from its ends inwards, were laid with it to reach the ramps.
/// </summary>
public readonly record struct Interchange(Int2 Centre, InterchangeKind Kind, bool Turned = false, int LaidWest = 0, int LaidEast = 0)
{
    /// <summary>Cells from the crossing over which the highway is not on the ground; no ramp meets it nearer than that.</summary>
    public const int Half = 8;
    /// <summary>The same for this one: the loops of a cloverleaf meet the highway a cell nearer, so that it is no longer than a trumpet.</summary>
    public int Raised => Kind == InterchangeKind.Cloverleaf ? Half - 1 : Half;
    public const byte RampLanes = 2;
    /// <summary>Metres the deck lies above the street, and cells from the crossing over which it is level before it slopes down.</summary>
    public const float DeckHeight = 6.5f;
    private const float LevelCells = 1;

    /// <summary>The ramps of each kind the way they are driven, from road to road by the corners between, in cells from the crossing.</summary>
    private static readonly (int X, int Y)[][][] Ways =
    [
        [
            [(0, -8), (-2, -8), (-2, 0)], [(-2, 0), (-2, 8), (0, 8)],
            [(0, 8), (2, 8), (2, 0)], [(2, 0), (2, -8), (0, -8)],
        ],
        [
            [(0, -10), (-5, -10), (-5, 0), (-3, 0)], [(-3, 0), (-3, -8), (0, -8)],
            [(0, 8), (2, 8), (2, 0)], [(2, 0), (2, -8), (0, -8)],
        ],
        [
            [(0, -9), (-5, -9), (-5, 0)], [(-5, 0), (-5, 9), (0, 9)],
            [(0, 9), (5, 9), (5, 0)], [(5, 0), (5, -9), (0, -9)],
            [(-3, 0), (-3, -7), (0, -7)], [(0, 7), (-3, 7), (-3, 0)],
            [(3, 0), (3, 7), (0, 7)], [(0, -7), (3, -7), (3, 0)],
        ],
    ];

    /// <summary>The cloverleaf while it was a cell longer at both ends: saves from then still have its ramps as roads.</summary>
    private static readonly (int X, int Y)[][] Longer =
        [.. Ways[(int)InterchangeKind.Cloverleaf].Select(way => way.Select(p => (p.X, p.Y + Math.Sign(p.Y))).ToArray())];

    private Int2 At((int X, int Y) p) => Centre + (Turned ? new Int2(-p.X, -p.Y) : new Int2(p.X, p.Y));

    /// <summary>How far each kind reaches from the crossing, before it is turned.</summary>
    private static readonly (int West, int North, int East, int South)[] Reach =
        [.. Ways.Select(ways => ways.SelectMany(w => w)).Select(at => (at.Min(p => p.X), at.Min(p => p.Y), at.Max(p => p.X), at.Max(p => p.Y)))];

    /// <summary>The corners of the rectangle it takes up.</summary>
    public Int2 Low => Reach[(int)Kind] is var r && Turned ? At((r.East, r.South)) : At((r.West, r.North));
    public Int2 High => Reach[(int)Kind] is var r && Turned ? At((r.West, r.North)) : At((r.East, r.South));

    public bool Covers(Int2 cell) => Low is var lo && High is var hi && cell.X >= lo.X && cell.X <= hi.X && cell.Y >= lo.Y && cell.Y <= hi.Y;

    /// <summary>Where ramps meet the highway or the street.</summary>
    public IEnumerable<Int2> Meetings()
    {
        var i = this;
        return Ways[(int)Kind].SelectMany(w => new[] { i.At(w[0]), i.At(w[^1]) }).Distinct();
    }

    /// <summary>The ends of the street between its outermost ramps.</summary>
    public (int West, int East) Street
    {
        get
        {
            var y = Centre.Y;
            var on = Meetings().Where(c => c.Y == y).ToArray();
            return (on.Min(c => c.X), on.Max(c => c.X));
        }
    }

    /// <summary>The cells of the ramps, each with the way one leaves it.</summary>
    public IEnumerable<(Int2 Cell, Dir4 Way)> Ramps() => Along(Ways[(int)Kind]);

    /// <summary>The cells its ramps took up in a save from before the cloverleaf was shortened, and no longer do.</summary>
    public IEnumerable<Int2> FormerRamps() =>
        Kind == InterchangeKind.Cloverleaf ? Along(Longer).Select(r => r.Cell).Except(Ramps().Select(r => r.Cell)) : [];

    private IEnumerable<(Int2 Cell, Dir4 Way)> Along((int X, int Y)[][] ways)
    {
        foreach (var way in ways)
        {
            var c = At(way[0]);
            for (var k = 1; k < way.Length; k++)
            {
                var to = At(way[k]);
                var d = to.X > c.X ? Dir4.E : to.X < c.X ? Dir4.W : to.Y > c.Y ? Dir4.S : Dir4.N;
                for (; c != to; c += Dirs.Offsets[(int)d])
                    if (k > 1 || c != At(way[0])) yield return (c, d);
            }
        }
    }

    /// <summary>Height of the highway so many metres from the crossing.</summary>
    public static float Height(float metres, int raised = Half)
    {
        // it is down again a cell before the ramps
        var t = Math.Clamp((Math.Abs(metres) / Grid.CellMeters - LevelCells) / (raised - 1 - LevelCells), 0, 1);
        return DeckHeight * (1 - t * t * (3 - 2 * t));
    }
}

public sealed partial class RoadNetwork
{
    private enum Meeting : byte { Junction, Over, Merge, StreetMerge }

    private readonly Meeting[] _meetings = new Meeting[NodeCount];
    private readonly sbyte[] _levels = new sbyte[LinkCount];
    private readonly List<Interchange> _interchanges = [];

    /// <summary>Speed limit on the ramps, in metres per second.</summary>
    public const float RampSpeed = 14f;

    public IReadOnlyList<Interchange> Interchanges => _interchanges;

    /// <summary>Whether the highway passes over a street here: nobody can turn from one to the other.</summary>
    public bool IsOverpass(int cell) => _meetings[cell] == Meeting.Over;

    /// <summary>Whether ramps meet the highway or a street here without lights: nobody crosses it.</summary>
    public bool IsMerge(int cell) => Parts(cell) || _meetings[cell] is Meeting.Merge or Meeting.StreetMerge;

    /// <summary>Whether traffic lights, or whoever's turn it is, decide who goes here.</summary>
    public bool HasLights(int cell) => IsIntersection(cell) && !IsMerge(cell);

    /// <summary>Whether traffic turns from every lane at the end of a link: off a ramp into a street, and where a street ends in a ramp.</summary>
    public bool AllTurn(int link)
    {
        if (LinkTo(link) is not (>= 0 and var to) || Lanes[to] == 0 || Highway[to]) return false;
        if (Highway[link >> 2]) return OneWay[link >> 2] >= 0 && !(IsMerge(to) && Straight());
        return IsMerge(to) && !Straight();

        bool Straight() => LinkId(to, LinkDir(link)) is var on && LinkExists(on) && MayTurn(link, on);
    }

    /// <summary>
    /// The cells where it depends on where one comes from which ways lead on: at the interchanges themselves, and along the highway
    /// and the street from there to the next junction. Nobody turns back there, though that would be shorter than a loop.
    /// </summary>
    internal void FindBound(bool[] bound)
    {
        Array.Clear(bound);
        foreach (var i in _interchanges)
        {
            var (west, east) = i.Street;
            for (var x = west; x <= east; x++) bound[Grid.Index(x, i.Centre.Y)] = true;
            for (var y = i.Low.Y; y <= i.High.Y; y++) bound[Grid.Index(i.Centre.X, y)] = true;
            Along(new(west, i.Centre.Y), Dir4.W);
            Along(new(east, i.Centre.Y), Dir4.E);
            Along(new(i.Centre.X, i.Low.Y), Dir4.N);
            Along(new(i.Centre.X, i.High.Y), Dir4.S);
        }
        foreach (var r in _ramps)
        {
            if (!r.Side) continue;
            foreach (var c in r.Cells)
                for (var node = Grid.Index(c); node < NodeCount; node += Grid.CellCount)
                    if (IsBeside(node) || IsAside(node) && Lanes[node] > 0) bound[node] = true;
        }
        foreach (var r in _ramps)
        {
            if (!r.Side) continue;
            for (var node = Grid.Index(r.Start); node < 2 * Grid.CellCount; node += Grid.CellCount) Follow(LinkId(node, (int)r.Way.Opposite()));
            for (var node = Grid.Index(r.End); node < 2 * Grid.CellCount; node += Grid.CellCount) Follow(LinkId(node, (int)r.Way));
        }

        void Along(Int2 from, Dir4 way) => Follow(LinkId(Grid.Index(from), (int)way));

        void Follow(int link)
        {
            if (!LinkExists(link)) return;
            for (; link >= 0 && !bound[LinkTo(link)]; link = Onward(link))
            {
                bound[LinkTo(link)] = true;
                if (IsIntersection(LinkTo(link))) return;
            }
        }
    }

    /// <summary>Whether a link leads on from another without turning back; back only from a dead end.</summary>
    internal bool GoesOn(int link, int on)
    {
        if (!MayTurn(link, on)) return false;
        if (Way(on) != ((Way(link) + 2) & 3)) return true;
        for (var d = 0; d < 4; d++)
            if (LinkId(LinkFrom(on), d) is var other && other != on && LinkExists(other) && MayTurn(link, other)) return false;
        return true;
    }

    /// <summary>Whether one may go on from a link to another that begins where it ends.</summary>
    public bool MayTurn(int link, int on)
    {
        int from = Way(link), to = Way(on), at = LinkFrom(on);
        // on a ramp at the side whoever comes the other way is on another one
        if (IsAside(at)) return from == to;
        if (Parts(at)) return ((from ^ to) & 1) == 0;
        return _meetings[at] switch
        {
            Meeting.Over => from == to,
            // along the road, or on or off it to the right
            Meeting.Merge => from == to ? !((Dir4)from).IsHorizontal() : to == ((from + 1) & 3),
            Meeting.StreetMerge => from == to ? ((Dir4)from).IsHorizontal() : to == ((from + 1) & 3),
            _ => true,
        };
    }

    /// <summary>1 on the highway at an interchange, -1 on the street under it, else 0: the two never touch.</summary>
    public int Level(int link) => _levels[link];

    /// <summary>Height above the ground on a link, at a place along the highway.</summary>
    public float Height(int link, float z)
    {
        if (_levels[link] <= 0) return 0;
        foreach (var i in _interchanges)
        {
            var at = i.Centre;
            if (at.X == Grid.FromIndex(LinkFrom(link)).X && Math.Abs(at.Y - Grid.FromIndex(LinkFrom(link)).Y) <= i.Raised)
                return Interchange.Height(z - (at.Y + 0.5f) * Grid.CellMeters, i.Raised);
        }
        return 0;
    }

    /// <summary>Lifts the highway over the street that crosses it, and lays the ramps. The street has to reach the outermost of them.</summary>
    internal void AddInterchange(Interchange i)
    {
        foreach (var (c, way) in i.Ramps())
        {
            var cell = Grid.Index(c);
            Set(cell, Interchange.RampLanes);
            (OneWay[cell], Highway[cell]) = ((sbyte)way, true);
        }
        _interchanges.Add(i);
        Mark(i, true);
    }

    /// <summary>Takes the ramps of the interchange at a crossing away; highway and street cross at a junction again.</summary>
    internal void RemoveInterchange(int cell)
    {
        var at = _interchanges.FindIndex(i => Grid.Index(i.Centre) == cell);
        if (at < 0) return;
        var gone = _interchanges[at];
        _interchanges.RemoveAt(at);
        foreach (var (c, _) in gone.Ramps()) Set(Grid.Index(c), 0);
        Mark(gone, false);
    }

    private void Mark(Interchange i, bool there)
    {
        var centre = i.Centre;
        foreach (var c in i.Meetings())
            _meetings[Grid.Index(c)] = !there ? Meeting.Junction : c.X == centre.X ? Meeting.Merge : i.Kind == InterchangeKind.Diamond ? Meeting.Junction : Meeting.StreetMerge;
        _meetings[Grid.Index(centre)] = there ? Meeting.Over : Meeting.Junction;
        for (var k = -i.Raised; k < i.Raised; k++) Both(centre + new Int2(0, k), Dir4.S, 1);
        var (west, east) = i.Street;
        for (var x = west; x < east; x++) Both(new Int2(x, centre.Y), Dir4.E, -1);
        Version++;

        void Both(Int2 from, Dir4 way, sbyte level)
        {
            if (!there) level = 0;
            _levels[LinkId(Grid.Index(from), (int)way)] = level;
            _levels[LinkId(Grid.Index(from + Dirs.Offsets[(int)way]), (int)way.Opposite())] = level;
        }
    }
}
