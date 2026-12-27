using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>
/// Speech bubbles over buildings that have a problem. Up close every building gets its own; further out
/// neighbours with the same problem share one, so the city never drowns in icons.
/// </summary>
public partial class Bubbles : Node3D
{
    public enum Problem { Abandoned, Power, Water, Sewage, Trash, Unstaffed, Stranded, Jam, Empty, Quiet, Theft, Fire, IdleLand, CutOff, Unschooled, Remote, Cheap, Roadless, Unvisited, Unstocked, Protest, Coaches, Parking, Count }

    public static (string icon, Color tint) Look(Problem p) => p switch
    {
        Problem.Abandoned => ("abandoned", new Color(0.45f, 0.45f, 0.48f)),
        Problem.Power => ("power", new Color(0.95f, 0.68f, 0.05f)),
        Problem.Water => ("water", new Color(0.2f, 0.55f, 0.95f)),
        Problem.Sewage => ("sewage", new Color(0.6f, 0.4f, 0.2f)),
        Problem.Trash => ("garbage", new Color(0.35f, 0.6f, 0.2f)),
        // a firm on its way out: red, with what drives it away
        Problem.Unstaffed => ("empty", new Color(0.86f, 0.16f, 0.16f)),
        Problem.Stranded => ("truck", new Color(0.86f, 0.16f, 0.16f)),
        Problem.CutOff => ("power", new Color(0.86f, 0.16f, 0.16f)),
        Problem.IdleLand => ("idleLand", new Color(0.35f, 0.42f, 0.52f)),
        // empty land nobody can move onto, with what is missing
        Problem.Unschooled => ("university", new Color(0.5f, 0.35f, 0.8f)),
        Problem.Remote => ("truck", new Color(0.85f, 0.45f, 0.1f)),
        Problem.Cheap => ("coin", new Color(0.75f, 0.55f, 0.05f)),
        Problem.Roadless => ("road2", new Color(0.35f, 0.42f, 0.52f)),
        Problem.Unvisited => ("bag", new Color(0.35f, 0.42f, 0.52f)),
        Problem.Jam => ("jam", new Color(0.9f, 0.3f, 0.25f)),
        Problem.Empty => ("empty", new Color(0.85f, 0.35f, 0.55f)),
        // a mall that is about to shrink for want of customers, or closed for it
        Problem.Quiet => ("bag", new Color(0.86f, 0.16f, 0.16f)),
        Problem.Unstocked => ("box", new Color(0.86f, 0.16f, 0.16f)),
        Problem.Theft => ("crime", new Color(0.2f, 0.4f, 0.85f)),
        Problem.Fire => ("fire", new Color(0.95f, 0.25f, 0.05f)),
        Problem.Protest => ("protest", new Color(0.86f, 0.16f, 0.16f)),
        Problem.Coaches => ("bus", new Color(0.86f, 0.16f, 0.16f)),
        Problem.Parking => ("parking", new Color(0.86f, 0.16f, 0.16f)),
        _ => throw new ArgumentOutOfRangeException(nameof(p)),
    };

    /// <summary>Every problem a building has right now, as a bit set indexed by <see cref="Problem"/>.</summary>
    public static int ProblemsOf(SimWorld w, Building b)
    {
        if (b.Kind == BuildingKind.CoachTerminal && w.CoachesOf(b.Id) is { Trouble: not CoachTrouble.None }) return 1 << (int)Problem.Coaches;
        // people or staff who find no space for the car, or a car park no car gets into
        var parking = w.NeedsParking && !b.Abandoned && (Specs.IsCarPark(b.Kind) ? b.AccessCell < 0 : w.SpacesShort(b.Id) > 0) ? 1 << (int)Problem.Parking : 0;
        if (b.Kind != BuildingKind.Zoned) return !UtilitySpecs.StopsWithout(b.Kind) ? parking : (b.Powered ? 0 : 1 << (int)Problem.Power) | (b.Watered ? 0 : 1 << (int)Problem.Water) | parking;
        if (b.Abandoned) return 1 << (int)(b.Exit == ExitReason.Customers ? Problem.Quiet : Problem.Abandoned);
        var m = parking;
        if (!b.Powered) m |= 1 << (int)Problem.Power;
        if (!b.Watered) m |= 1 << (int)Problem.Water;
        if (!b.Sewered) m |= 1 << (int)Problem.Sewage;
        if (b.TrashPile) m |= 1 << (int)Problem.Trash;
        if (b.WeakDays >= 2) m |= 1 << (int)Problem.Quiet;
        if (b.IsMall && b.Stock == 0) m |= 1 << (int)Problem.Unstocked;
        if (b.Zone == ZoneType.Residential)
        {
            if (b.LastDay.Commute > MoveOut.HomeCommuteMinutes) m |= 1 << (int)Problem.Jam;
        }
        else if (b.Industry != IndustryKind.None && b.BadDays > 0 && b.Exit != ExitReason.None && (b.Exit != ExitReason.Utilities || !b.HasUtilities))
            m |= 1 << (int)(b.Exit switch { ExitReason.Attendance => Problem.Unstaffed, ExitReason.Freight => Problem.Stranded, _ => Problem.CutOff });
        else if (b.Occupants > 0 && b.LastDay.Attendance < MoveOut.ShopAttendance) m |= 1 << (int)Problem.Empty;
        return m;
    }

    private sealed class Cluster
    {
        public readonly List<Vector3>[] At = new List<Vector3>[(int)Problem.Count];

        public Cluster()
        {
            for (var p = 0; p < At.Length; p++) At[p] = [];
        }

        /// <summary>The spot nearest the middle of all that have this problem. The middle itself may well be out on a street.</summary>
        public Vector3 Spot(int p)
        {
            var mid = Vector3.Zero;
            foreach (var at in At[p]) mid += at / At[p].Count;
            return At[p].MinBy(at => new Vector2(at.X - mid.X, at.Z - mid.Z).LengthSquared());
        }
    }

    private readonly MultiMesh[] _mm = new MultiMesh[(int)Problem.Count];
    private readonly MultiMeshInstance3D[] _shown = new MultiMeshInstance3D[(int)Problem.Count];
    private readonly List<(Vector3 at, Color data)>[] _lists = new List<(Vector3, Color)>[(int)Problem.Count];
    private readonly Dictionary<int, Cluster> _clusters = new();
    private readonly Stack<Cluster> _pool = new();
    private int _version = -1, _grain = -1, _wanted = -1, _events;

    public override void _Ready()
    {
        for (var i = 0; i < _mm.Length; i++)
        {
            var (icon, tint) = Look((Problem)i);
            var mat = Shaders.Make(Fx.Bubble);
            mat.SetShaderParameter("tex", Icons.Bubble(icon, tint));
            mat.RenderPriority = (Problem)i is Problem.Fire or Problem.Protest ? 21 : 20;
            _mm[i] = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseCustomData = true,
                Mesh = new QuadMesh { Size = Vector2.One, Material = mat },
            };
            _lists[i] = new List<(Vector3, Color)>();
            AddChild(_shown[i] = new MultiMeshInstance3D
            {
                Multimesh = _mm[i],
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                // the shader moves bubbles on screen, so the instances' own boxes say nothing useful
                CustomAabb = new Aabb(0, -10, 0, Grid.Size * Grid.CellMeters, 400, Grid.Size * Grid.CellMeters),
            });
        }
    }

    /// <summary>Whether a point of the screen is on the bubble of the protest, and where that stands.</summary>
    public Vector3? ProtestUnder(Vector2 screen, Camera3D camera)
    {
        if (!_shown[(int)Problem.Protest].Visible || _lists[(int)Problem.Protest] is not [var (at, data)] || camera.IsPositionBehind(at)) return null;
        // the shader draws in pixels of the window, which are not those the interface is laid out in
        var px = 40 * data.R / camera.GetViewport().GetFinalTransform().Scale.Y;
        return camera.UnprojectPosition(at).DistanceTo(screen + new Vector2(0, px / 2)) < px * 0.55f ? at : null;
    }

    public void Invalidate() => _version = -1;

    /// <summary>Which kinds of bubble are drawn: a domain map keeps only its own.</summary>
    public void Show(Func<Problem, bool> wanted)
    {
        var mask = 0;
        for (var i = 0; i < _shown.Length; i++)
            if (_shown[i].Visible = wanted((Problem)i)) mask |= 1 << i;
        if (mask == _wanted) return;
        _wanted = mask;
        Invalidate();
    }

    /// <summary>Rebuild when the city changed or the camera moved to another zoom band. Call under the sim lock.</summary>
    public void Sync(SimWorld w, float cameraDistance, Func<Building, Vector3> top)
    {
        var grain = cameraDistance < 280 ? 1 : cameraDistance < 650 ? 4 : cameraDistance < 1300 ? 9 : 16;
        var events = new HashCode();
        foreach (var f in w.Fires) events.Add(f.Cell);
        foreach (var e in w.Crimes) events.Add(e);
        foreach (var line in w.Buses.Coaches) if (w.CoachesOf(line.Terminal) is { Trouble: not CoachTrouble.None and var trouble }) events.Add((line.Id, trouble));
        var now = events.ToHashCode();
        if (_version == w.CityVersion && grain == _grain && now == _events) return;
        _events = now;
        _version = w.CityVersion;
        _grain = grain;
        foreach (var c in _clusters.Values)
        {
            foreach (var at in c.At) at.Clear();
            _pool.Push(c);
        }
        _clusters.Clear();
        foreach (var l in _lists) l.Clear();

        void Note(Int2 cell, int mask, Vector3 at)
        {
            if (mask == 0) return;
            var key = cell.Y / grain * Grid.Size + cell.X / grain;
            if (!_clusters.TryGetValue(key, out var c)) _clusters[key] = c = _pool.Count > 0 ? _pool.Pop() : new Cluster();
            for (var p = 0; p < (int)Problem.Count; p++)
            {
                if ((mask & 1 << p) != 0) c.At[p].Add(at);
            }
        }

        static Vector3 Ground(Int2 c) => BuildingRenderer.Center(c) + new Vector3(0, 1, 0);
        foreach (var b in w.Buildings)
        {
            if (b is null) continue;
            var mask = ProblemsOf(w, b);
            if (mask != 0) Note(b.Cell, mask, top(b) + new Vector3(0, 1, 0));
        }
        // only where something is lost by it: shops and firms
        foreach (var e in w.Crimes)
            if (e.Steals && w.BuildingOn(e.Cell) is { Zone: ZoneType.Commercial or ZoneType.Industrial } robbed) Note(e.Cell, 1 << (int)Problem.Theft, top(robbed) + new Vector3(0, 1, 0));
        foreach (var c in w.IdleIndustryBlocks()) Note(c, 1 << (int)Problem.IdleLand, Ground(c));
        foreach (var (c, why) in w.BlockedLand())
        {
            // homes that have a shop already are no problem
            if (why == IndustryBlock.ShopNearby) continue;
            Note(c, 1 << (int)(why switch { IndustryBlock.Education => Problem.Unschooled, IndustryBlock.Highway => Problem.Remote, IndustryBlock.LandValue => Problem.Cheap, IndustryBlock.Customers => Problem.Unvisited, _ => Problem.Roadless }), Ground(c));
        }
        // zoned land that stays empty because power or water does not reach its street, or there is none to spare
        for (var i = 0; i < Grid.CellCount; i++)
        {
            if (w.Zones[i] == ZoneType.None || w.BuildingAt[i] >= 0) continue;
            for (var d = 0; d < 4; d++)
            {
                var n = Grid.Neighbor(i, d);
                if (n < 0 || w.Roads.Lanes[n] == 0) continue;
                var load = w.Industry[i] == IndustryKind.None ? 1 : IndustrySpecs.LoadPerLevel(w.Industry[i]);
                var mask = (w.PowerReaches(n) && w.PowerSpare >= load ? 0 : 1 << (int)Problem.Power) | (w.WaterReaches(n) && w.WaterSpare >= load ? 0 : 1 << (int)Problem.Water);
                Note(Grid.FromIndex(i), mask, Ground(Grid.FromIndex(i)));
                break;
            }
        }

        Span<int> shown = stackalloc int[3];
        foreach (var (key, c) in _clusters)
        {
            // from far away each district names only its two most pressing problems
            var count = 0;
            var most = grain >= 9 ? 2 : shown.Length;
            for (var p = 0; p < (int)Problem.Count && count < most; p++)
                if (c.At[p].Count > 0 && (_wanted & 1 << p) != 0) shown[count++] = p;
            for (var k = 0; k < count; k++)
            {
                var p = shown[k];
                var scale = 1 + MathF.Min(0.45f, MathF.Log2(c.At[p].Count) * 0.11f);
                _lists[p].Add((c.Spot(p), new Color(scale, (key * 0.618f) % 1f, (k - (count - 1) / 2f) * 0.92f, 0)));
            }
        }
        // a fire is never left out nor counted among its neighbours' troubles: one bubble each, however far away, the larger the more buildings burn
        foreach (var blaze in w.Blazes)
        {
            var at = Vector3.Zero;
            foreach (var c in blaze) at += w.BuildingOn(c) is { } b ? top(b) + new Vector3(0, 1, 0) : Ground(c);
            _lists[(int)Problem.Fire].Add((at / blaze.Count, new Color(1.3f + 0.2f * (blaze.Count - 1), 0, 0, 0)));
        }
        if (w.ProtestNow is { Cells: { Length: > 0 } held })
        {
            var c = Grid.FromIndex(held[held.Length / 2]);
            _lists[(int)Problem.Protest].Add((BuildingRenderer.Center(c) + new Vector3(0, 7, 0), new Color(1.5f, 0, 0, 0)));
        }
        for (var p = 0; p < _mm.Length; p++)
        {
            _mm[p].InstanceCount = _lists[p].Count;
            for (var i = 0; i < _lists[p].Count; i++)
            {
                _mm[p].SetInstanceTransform(i, new Transform3D(Basis.Identity, _lists[p][i].at));
                _mm[p].SetInstanceCustomData(i, _lists[p][i].data);
            }
        }
    }
}
