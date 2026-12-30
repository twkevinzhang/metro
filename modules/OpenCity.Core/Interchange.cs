namespace OpenCity.Sim;

/// <summary>
/// Diamond: a ramp in each quarter, and lights where they meet the street. Trumpet: for a street that ends at the highway, with one
/// loop on the far side. Cloverleaf: a ramp and a loop in each quarter. Roundabout: the ramps of a diamond, and the street, end at
/// a ring under the road above that is driven one way round. The last three have no lights at all.
/// </summary>
public enum InterchangeKind : byte { Diamond, Trumpet, Cloverleaf, Roundabout }

/// <summary>Which of the two roads of an interchange is an elevated road, if one is: the one its longer side runs along, or the other.</summary>
public enum Aloft : byte { None, Long, Short }

/// <summary>
/// An interchange, by the cell where two roads cross. One of them, the highway if it is one, rises onto a deck over the other, the
/// street; ramps leave and join it on the right. It runs north–south, or east–west if the interchange lies Across. Turned: half a
/// turn round, for a trumpet whose street comes from the other side. LaidWest and LaidEast: how many cells of the street, from its
/// western or northern end and from the other inwards, were laid with it to reach the ramps. Aloft: one of the two is an elevated
/// road already. Then neither is lifted; the ramps climb from the one to the other, and only trumpets and cloverleaves are built.
/// </summary>
public readonly record struct Interchange(Int2 Centre, InterchangeKind Kind, bool Turned = false, int LaidWest = 0, int LaidEast = 0, bool Across = false, Aloft Aloft = Aloft.None)
{
    /// <summary>Cells from the crossing over which the highway is not on the ground; no ramp meets it nearer than that.</summary>
    public const int Half = 8;
    /// <summary>The same for this one: the loops of a cloverleaf meet the highway a cell nearer, so that it is no longer than a trumpet.</summary>
    public int Raised => Kind switch { InterchangeKind.Cloverleaf => Half - 1, InterchangeKind.Roundabout => Half + 1, _ => Half };
    /// <summary>Cells from the crossing over which the deck is level before it slopes down: over the whole ring of a roundabout.</summary>
    public int Level => Kind == InterchangeKind.Roundabout ? 3 : 1;
    public const byte RampLanes = 2;
    /// <summary>Metres the deck lies above the street, and cells from the crossing over which it is level before it slopes down.</summary>
    public const float DeckHeight = 6.5f;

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
            [(0, -9), (-4, -9), (-4, 0)], [(-4, 0), (-4, 9), (0, 9)],
            [(0, 9), (4, 9), (4, 0)], [(4, 0), (4, -9), (0, -9)],
            [(-2, 0), (-2, -7), (0, -7)], [(0, 7), (-2, 7), (-2, 0)],
            [(2, 0), (2, 7), (0, 7)], [(0, -7), (2, -7), (2, 0)],
        ],
        [
            [(0, -9), (-2, -9), (-2, -2)], [(-2, 2), (-2, 9), (0, 9)],
            [(0, 9), (2, 9), (2, 2)], [(2, -2), (2, -9), (0, -9)],
            // the ring, against the clock, from one place where something meets it to the next
            [(2, -2), (0, -2)], [(0, -2), (-2, -2)], [(-2, -2), (-3, -2), (-3, 0)], [(-3, 0), (-3, 2), (-2, 2)],
            [(-2, 2), (0, 2)], [(0, 2), (2, 2)], [(2, 2), (3, 2), (3, 0)], [(3, 0), (3, -2), (2, -2)],
        ],
    ];

    /// <summary>Where ramps and the street meet the ring of a roundabout, and the way the ring is driven there.</summary>
    private static readonly ((int X, int Y) At, (int X, int Y) Way)[] Joints =
        [((2, -2), (-1, 0)), ((-2, -2), (-1, 0)), ((-3, 0), (0, 1)), ((-2, 2), (1, 0)), ((2, 2), (1, 0)), ((3, 0), (0, -1))];

    /// <summary>The cloverleaf while its ramps and its loops lay a cell further out on both sides.</summary>
    private static readonly (int X, int Y)[][] Wider =
        [.. Ways[(int)InterchangeKind.Cloverleaf].Select(way => way.Select(p => (p.X + Math.Sign(p.X), p.Y)).ToArray())];
    /// <summary>The shapes it had, the oldest first; before it was that wide it was a cell longer at both ends too. Saves from then still have its ramps as roads.</summary>
    private static readonly (int X, int Y)[][][] Former =
        [[.. Wider.Select(way => way.Select(p => (p.X, p.Y + Math.Sign(p.Y))).ToArray())], Wider];
    /// <summary>How many shapes the cloverleaf has had: what a save says of one that has the present shape.</summary>
    public const int Shapes = 3;

    /// <summary>A place given as if the road above ran north–south and nothing were turned.</summary>
    public Int2 At((int X, int Y) p)
    {
        if (Turned) p = (-p.X, -p.Y);
        return Centre + (Across ? new Int2(-p.Y, p.X) : new Int2(p.X, p.Y));
    }

    /// <summary>The way the road above runs, and the street under it.</summary>
    public Dir4 Above => Across ? Dir4.E : Dir4.S;
    public Dir4 Below => Across ? Dir4.S : Dir4.E;
    public bool IsAbove(Int2 c) => Across ? c.Y == Centre.Y : c.X == Centre.X;
    public bool IsBelow(Int2 c) => Across ? c.X == Centre.X : c.Y == Centre.Y;
    /// <summary>The road a cell of the one or the other is, on the level that one runs on; and that of a ramp, which hangs from the deck where there is one.</summary>
    public int AboveNode(Int2 c) => Aloft == Aloft.Long ? RoadNetwork.Deck(Grid.Index(c)) : Grid.Index(c);
    public int BelowNode(Int2 c) => Aloft == Aloft.Short ? RoadNetwork.Deck(Grid.Index(c)) : Grid.Index(c);
    public int RampNode(Int2 c) => Aloft != Aloft.None ? RoadNetwork.Deck(Grid.Index(c)) : Grid.Index(c);
    /// <summary>The road a ramp meets where it ends.</summary>
    public int JointNode(Int2 c) => IsAbove(c) ? AboveNode(c) : BelowNode(c);
    /// <summary>Cells from the crossing along the road above; along the street.</summary>
    public int Up(Int2 c) => Across ? c.X - Centre.X : c.Y - Centre.Y;
    public int Out(Int2 c) => Across ? c.Y - Centre.Y : c.X - Centre.X;
    /// <summary>The cell so far along the road above; along the street.</summary>
    public Int2 OnAbove(int k) => Centre + new Int2(Dirs.Offsets[(int)Above].X * k, Dirs.Offsets[(int)Above].Y * k);
    public Int2 OnBelow(int k) => Centre + new Int2(Dirs.Offsets[(int)Below].X * k, Dirs.Offsets[(int)Below].Y * k);

    /// <summary>How far each kind reaches from the crossing, before it is turned.</summary>
    private static readonly (int West, int North, int East, int South)[] Reach =
        [.. Ways.Select(ways => ways.SelectMany(w => w)).Select(at => (at.Min(p => p.X), at.Min(p => p.Y), at.Max(p => p.X), at.Max(p => p.Y)))];

    /// <summary>The corners of the rectangle it takes up.</summary>
    public Int2 Low => Corners is var (a, b) ? new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y)) : default;
    public Int2 High => Corners is var (a, b) ? new(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y)) : default;
    private (Int2, Int2) Corners => Reach[(int)Kind] is var r ? (At((r.West, r.North)), At((r.East, r.South))) : default;
    /// <summary>How far it reaches along the road above, to the lower numbers and to the higher.</summary>
    public (int Low, int High) Span => (Up(Low), Up(High));

    public bool Covers(Int2 cell) => Low is var lo && High is var hi && cell.X >= lo.X && cell.X <= hi.X && cell.Y >= lo.Y && cell.Y <= hi.Y;

    /// <summary>Where ramps meet the highway or the street.</summary>
    public IEnumerable<Int2> Meetings()
    {
        var i = this;
        return Ways[(int)Kind].SelectMany(w => new[] { i.At(w[0]), i.At(w[^1]) }).Distinct();
    }

    /// <summary>The ends of the street between its outermost ramps, in cells from the crossing.</summary>
    public (int West, int East) Street
    {
        get
        {
            var i = this;
            var on = Meetings().Where(i.IsBelow).Select(i.Out).ToArray();
            return (on.Min(), on.Max());
        }
    }

    /// <summary>The cells of the ramps, each with the way one leaves it.</summary>
    public IEnumerable<(Int2 Cell, Dir4 Way)> Ramps()
    {
        foreach (var r in Along(Ways[(int)Kind])) yield return r;
        if (Kind != InterchangeKind.Roundabout) yield break;
        foreach (var (at, way) in Joints)
            yield return (At(at), Toward(At(at), At((at.X + way.X, at.Y + way.Y))));
    }

    /// <summary>Where the road above passes over what lies below: the street, or twice the ring of a roundabout.</summary>
    public IEnumerable<Int2> Overs() => Kind == InterchangeKind.Roundabout ? [At((0, -2)), At((0, 2))] : [Centre];

    /// <summary>Cells of the street from the crossing that a roundabout does without: it ends at the ring. 0 for the others.</summary>
    public int Hollow => Kind == InterchangeKind.Roundabout ? 2 : 0;

    internal static Dir4 Toward(Int2 c, Int2 to) => to.X > c.X ? Dir4.E : to.X < c.X ? Dir4.W : to.Y > c.Y ? Dir4.S : Dir4.N;

    /// <summary>The cells its ramps took up in a save from when the cloverleaf had an older shape, and no longer do.</summary>
    public IEnumerable<Int2> FormerRamps(int shape) =>
        Kind == InterchangeKind.Cloverleaf && shape < Former.Length ? Along(Former[shape]).Select(r => r.Cell).Except(Ramps().Select(r => r.Cell)) : [];

    /// <summary>Each ramp cell by cell, from the road it leaves to the one it joins, both included.</summary>
    public IEnumerable<Int2[]> Paths()
    {
        foreach (var way in Ways[(int)Kind])
        {
            List<Int2> cells = [At(way[0])];
            for (var k = 1; k < way.Length; k++)
                while (cells[^1] != At(way[k]))
                    cells.Add(cells[^1] + new Int2(Math.Sign(At(way[k]).X - cells[^1].X), Math.Sign(At(way[k]).Y - cells[^1].Y)));
            yield return [.. cells];
        }
    }

    /// <summary>The cells of its ramps where they climb from a street to an elevated road, or come down; none where one road is lifted.</summary>
    public IEnumerable<Slope> Slopes()
    {
        if (Aloft == Aloft.None) yield break;
        foreach (var path in Paths())
        {
            var up = RoadNetwork.IsDeck(JointNode(path[^1]));
            for (var k = 1; k < path.Length - 1; k++) yield return new(path[k], Toward(path[k - 1], path[k]), Toward(path[k], path[k + 1]), k, path.Length - 1, up);
        }
    }

    private IEnumerable<(Int2 Cell, Dir4 Way)> Along((int X, int Y)[][] ways)
    {
        foreach (var way in ways)
        {
            var c = At(way[0]);
            for (var k = 1; k < way.Length; k++)
            {
                var to = At(way[k]);
                var d = Toward(c, to);
                for (; c != to; c += Dirs.Offsets[(int)d])
                    if (k > 1 || c != At(way[0])) yield return (c, d);
            }
        }
    }

    /// <summary>Height of the highway so many metres from the crossing.</summary>
    public static float Height(float metres, int raised = Half, int level = 1)
    {
        // it is down again a cell before the ramps
        var t = Math.Clamp((Math.Abs(metres) / Grid.CellMeters - level) / (raised - 1 - level), 0, 1);
        return DeckHeight * (1 - t * t * (3 - 2 * t));
    }
}

/// <summary>A cell of a ramp that climbs from a street to an elevated road or comes down from it, by where it lies along the ramp.</summary>
/// <param name="In">The way it is driven into, and <paramref name="Out"/> out of.</param>
/// <param name="K">Cells from the road the ramp leaves, of <paramref name="Links"/> to the one it joins.</param>
public sealed record Slope(Int2 Cell, Dir4 In, Dir4 Out, int K, int Links, bool Up)
{
    /// <summary>Height above the ground at a place in the cell. Up to the edge of the roads at its ends it is level with them.</summary>
    public float Height(float x, float z)
    {
        const float half = Grid.CellMeters / 2f;
        Int2 i = Dirs.Offsets[(int)In], o = Dirs.Offsets[(int)Out];
        float dx = x - (Cell.X + 0.5f) * Grid.CellMeters, dz = z - (Cell.Y + 0.5f) * Grid.CellMeters, along;
        if (In == Out) along = dx * i.X + dz * i.Y;
        else
        {
            // round the corner between the side driven in through and the one driven out through
            float vx = dx - (o.X - i.X) * half, vz = dz - (o.Y - i.Y) * half;
            along = Math.Clamp(MathF.Atan2(vx * i.X + vz * i.Y, -vx * o.X - vz * o.Y) / (MathF.PI / 2), 0, 1) * Grid.CellMeters - half;
        }
        var t = Math.Clamp((K * Grid.CellMeters + along - half) / ((Links - 1) * Grid.CellMeters), 0, 1);
        if (!Up) t = 1 - t;
        return Interchange.DeckHeight * t * t * (3 - 2 * t);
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
    public bool HasLights(int cell) => IsIntersection(cell) && !IsMerge(cell) && !IsSmallRoundabout(cell) && !Walkway[cell];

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
            var (low, high) = i.Span;
            for (var x = west; x <= east; x++) bound[i.BelowNode(i.OnBelow(x))] = true;
            for (var y = low; y <= high; y++) bound[i.AboveNode(i.OnAbove(y))] = true;
            // round the ring it depends on where one comes from at every joint
            if (i.Hollow > 0)
                foreach (var (c, _) in i.Ramps()) bound[Grid.Index(c)] = true;
            Along(i.BelowNode(i.OnBelow(west)), i.Below.Opposite());
            Along(i.BelowNode(i.OnBelow(east)), i.Below);
            Along(i.AboveNode(i.OnAbove(low)), i.Above.Opposite());
            Along(i.AboveNode(i.OnAbove(high)), i.Above);
        }
        foreach (var r in _roundabouts)
        {
            // one may turn back at a small one, but only round the ring of a large one
            foreach (var (c, _) in r.Ring()) bound[Grid.Index(c)] = true;
            for (var side = 0; side < 4 && r.Size == RoundaboutSize.Large; side++) Along(Grid.Index(r.Joint(side)), (Dir4)side);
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

        void Along(int from, Dir4 way) => Follow(LinkId(from, (int)way));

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

    /// <summary>The way a link leaves a cell on which the road is lifted over another, or is on its way up; -1 on the ground.</summary>
    public int Climbs(int cell)
    {
        foreach (var d in (ReadOnlySpan<int>)[(int)Dir4.S, (int)Dir4.N, (int)Dir4.E, (int)Dir4.W])
            if (_levels[LinkId(cell, d)] > 0) return d;
        return -1;
    }

    /// <summary>Whether a cell of a street lies under a deck or between the ramps that come down to it.</summary>
    public bool IsUnder(int cell) => _levels[LinkId(cell, (int)Dir4.E)] < 0 || _levels[LinkId(cell, (int)Dir4.W)] < 0 || _levels[LinkId(cell, (int)Dir4.S)] < 0 || _levels[LinkId(cell, (int)Dir4.N)] < 0;

    /// <summary>Height above the ground on a link, at a place along the road that rises there.</summary>
    public float Height(int link, float along) => Lifted(link, along, along);

    /// <summary>The interchange whose deck a link is on.</summary>
    public Interchange? Lifting(int link)
    {
        if (_levels[link] <= 0) return null;
        var from = Grid.FromIndex(LinkFrom(link));
        foreach (var i in _interchanges)
            if (i.IsAbove(from) && Math.Abs(i.Up(from)) <= i.Raised) return i;
        return null;
    }

    private float Lifted(int link, float x, float z) =>
        Lifting(link) is { } i ? Interchange.Height(i.Across ? x - (i.Centre.X + 0.5f) * Grid.CellMeters : z - (i.Centre.Y + 0.5f) * Grid.CellMeters, i.Raised, i.Level) : 0;

    /// <summary>Lifts the highway over the street that crosses it, and lays the ramps. The street has to reach the outermost of them.</summary>
    internal void AddInterchange(Interchange i)
    {
        foreach (var (c, way) in i.Ramps())
        {
            var cell = i.RampNode(c);
            Set(cell, Interchange.RampLanes);
            (OneWay[cell], Highway[cell]) = ((sbyte)way, true);
        }
        _interchanges.Add(i);
        Mark(i, true);
        Wire();
    }

    /// <summary>Takes the ramps of the interchange at a crossing away; highway and street cross at a junction again.</summary>
    internal void RemoveInterchange(int cell)
    {
        var at = _interchanges.FindIndex(i => Grid.Index(i.Centre) == cell);
        if (at < 0) return;
        var gone = _interchanges[at];
        _interchanges.RemoveAt(at);
        foreach (var (c, _) in gone.Ramps()) Set(gone.RampNode(c), 0);
        Mark(gone, false);
        Wire();
    }

    /// <summary>Links an extra lane runs along before a ramp leaves a road to the right, and after one has joined it.</summary>
    public const int SlipLinks = 4;
    /// <summary>A ramp that leaves no more links than this after one has joined: the extra lane runs through from one to the other.</summary>
    private const int WeaveLinks = 16;
    private readonly bool[] _slip = new bool[LinkCount];

    /// <summary>Whether a link has a lane more on its right than its road has, for those who leave it or have just come on to it.</summary>
    public bool HasSlipLane(int link) => _slip[link];

    /// <summary>Whether a road is a lane wider somewhere in a cell.</summary>
    public bool IsWidened(int cell)
    {
        if (IsAside(cell)) return false;
        for (var d = 0; d < 4; d++)
            if (_slip[LinkId(cell, d)] || Neighbor(cell, d) is >= 0 and var from && _slip[LinkId(from, d ^ 2)]) return true;
        return false;
    }

    /// <summary>Whether a cell has such a lane on one of its sides, or lies near enough to an interchange to get or lose one.</summary>
    private bool NearSlip(int cell)
    {
        var c = Grid.FromIndex(cell);
        var deck = IsDeck(cell);
        return _interchanges.Exists(i => (!deck || i.Aloft != Aloft.None) && Math.Abs(c.X - i.Centre.X) + Math.Abs(c.Y - i.Centre.Y) <= Interchange.Half + 3 + SlipLinks + WeaveLinks);
    }

    /// <summary>
    /// Gives the roads an extra lane where ramps leave them and join them without lights: nobody has to stop on the ramp for a gap,
    /// and whoever waits to get off does not stand in the way of those who go on. Beside six lanes it lies half on the verge.
    /// </summary>
    private void Widen()
    {
        Array.Clear(_slip);
        HashSet<int> leaves = [], joins = [], marked = [];
        foreach (var i in _interchanges)
        foreach (var path in i.Paths())
        {
            // off to the right, and on from the right
            Joint(i, path[0], ((int)Interchange.Toward(path[0], path[1]) + 3) & 3, leaves);
            Joint(i, path[^1], ((int)Interchange.Toward(path[^2], path[^1]) + 1) & 3, joins);
        }
        foreach (var joint in leaves)
        {
            var way = joint & 3;
            var c = Grid.FromIndex(joint >> 2) + Dirs.Offsets[way ^ 2];
            for (var k = 0; k < SlipLinks && Grid.InBounds(c) && !IsIntersection(Level(joint, c)) && Free(LinkId(Level(joint, c), way)); k++, c += Dirs.Offsets[way ^ 2])
                marked.Add(LinkId(Level(joint, c), way));
        }
        foreach (var joint in joins)
        {
            var way = joint & 3;
            List<int> run = [];
            var through = false;
            for (var c = Grid.FromIndex(joint >> 2); run.Count < SlipLinks + WeaveLinks && Grid.InBounds(c); c += Dirs.Offsets[way])
            {
                var link = LinkId(Level(joint, c), way);
                through = run.Count > 0 && leaves.Contains(link);
                if (through || !Free(link) || run.Count > 0 && IsIntersection(Level(joint, c))) break;
                run.Add(link);
            }
            if (!through)
            {
                if (run.Count > SlipLinks) run.RemoveRange(SlipLinks, run.Count - SlipLinks);
                // it is gone before the next junction
                while (run.Count > 0 && IsIntersection(LinkTo(run[^1]))) run.RemoveAt(run.Count - 1);
            }
            marked.UnionWith(run);
        }
        foreach (var link in marked)
        {
            var lanes = LanesForward(link);
            var tracks = new (float, float)[lanes + 1];
            for (var lane = 0; lane < lanes; lane++) tracks[lane] = (Lateral(link, lane), Lateral(link, lane));
            float inner = Lateral(link, lanes - 1), outer = inner + LaneWidth;
            // it opens out of the outer lane and closes into it, but for where a ramp begins or ends it
            var opens = !joins.Contains(link) && !marked.Contains(LinkId(Level(link, Grid.FromIndex(link >> 2) + Dirs.Offsets[(link & 3) ^ 2]), link & 3));
            var closes = !leaves.Contains(LinkId(LinkTo(link), link & 3)) && !marked.Contains(LinkId(LinkTo(link), link & 3));
            tracks[lanes] = (opens ? inner : outer, closes ? inner : outer);
            _tracks[link] = tracks;
            _slip[link] = true;
        }

        void Joint(Interchange i, Int2 cell, int way, HashSet<int> to)
        {
            var link = LinkId(i.JointNode(cell), way);
            if (!i.IsAbove(cell) && !i.IsBelow(cell) || _meetings[link >> 2] is not (Meeting.Merge or Meeting.StreetMerge)) return;
            // only where the road goes on past the ramp
            if (Grid.InBounds(cell + Dirs.Offsets[way ^ 2]) && LinkExists(link) && LinkExists(LinkId(Level(link, cell + Dirs.Offsets[way ^ 2]), way))) to.Add(link);
        }

        // the road over or on a cell, on the level of a link
        static int Level(int link, Int2 c) => IsDeck(link >> 2) ? Deck(Grid.Index(c)) : Grid.Index(c);

        bool Free(int link) => LinkExists(link) && _tracks[link] is null && (!Highway[link >> 2] || OneWay[link >> 2] < 0) && LanesForward(link) <= MaxLanes / 2;
    }

    /// <summary>Closes the ramps of the interchanges off from whatever lies beside them: a street may run right past one. Those that climb are joined to the road on the ground.</summary>
    private void WallRamps()
    {
        Array.Clear(_slopes);
        foreach (var i in _interchanges)
        foreach (var slope in i.Slopes()) _slopes[i.RampNode(slope.Cell)] = slope;
        foreach (var i in _interchanges)
        foreach (var path in i.Paths())
        {
            for (var k = 1; k < path.Length - 1; k++)
                for (var d = 0; d < 4; d++)
                    if (path[k] + Dirs.Offsets[d] is var beside && beside != path[k - 1] && beside != path[k + 1]) Close(i.RampNode(path[k]), d);
            if (i.Aloft == Aloft.None) continue;
            // at one of its ends it comes down to the road on the ground
            Meet(i.JointNode(path[0]), path[0], path[1]);
            Meet(i.JointNode(path[^1]), path[^1], path[^2]);
        }

        void Meet(int road, Int2 at, Int2 ramp)
        {
            var d = (int)Interchange.Toward(at, ramp);
            _wired[LinkId(road, d)] = Deck(Grid.Index(ramp)) + 1;
            _wired[LinkId(Deck(Grid.Index(ramp)), d ^ 2)] = road + 1;
        }
    }

    private readonly Slope?[] _slopes = new Slope?[NodeCount];

    /// <summary>The piece of a ramp between a street and an elevated road that a road is; null for all others.</summary>
    public Slope? SlopeAt(int node) => node >= 0 ? _slopes[node] : null;

    private void Mark(Interchange i, bool there)
    {
        var centre = i.Centre;
        var overs = i.Overs().ToHashSet();
        foreach (var c in i.Meetings())
            _meetings[i.JointNode(c)] = !there ? Meeting.Junction
                : overs.Contains(c) ? Meeting.Over
                : i.IsAbove(c) ? i.Across ? Meeting.StreetMerge : Meeting.Merge
                : i.Kind == InterchangeKind.Diamond ? Meeting.Junction
                // the ring runs along the road above where the street meets it, and along the street where the ramps do
                : i.Across != (i.Kind == InterchangeKind.Roundabout && i.IsBelow(c)) ? Meeting.Merge : Meeting.StreetMerge;
        if (i.Aloft != Aloft.None)
        {
            // the one passes over the other as elevated roads do anywhere
            Version++;
            return;
        }
        foreach (var c in overs) _meetings[Grid.Index(c)] = there ? Meeting.Over : Meeting.Junction;
        for (var k = -i.Raised; k < i.Raised; k++) Both(i.OnAbove(k), i.Above, 1);
        if (i.Hollow > 0)
            foreach (var c in overs)
            {
                Both(c, i.Below, -1);
                Both(c, i.Below.Opposite(), -1);
            }
        else
        {
            var (west, east) = i.Street;
            for (var x = west; x < east; x++) Both(i.OnBelow(x), i.Below, -1);
        }
        Version++;

        void Both(Int2 from, Dir4 way, sbyte level)
        {
            if (!there) level = 0;
            _levels[LinkId(Grid.Index(from), (int)way)] = level;
            _levels[LinkId(Grid.Index(from + Dirs.Offsets[(int)way]), (int)way.Opposite())] = level;
        }
    }
}
