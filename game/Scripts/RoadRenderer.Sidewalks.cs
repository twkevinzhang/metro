using System;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>What the land beside a street is zoned for decides how that side of the street is paved and planted.</summary>
public enum Pavement : byte { Plain, Homes, Shops, HighStreet, Works, Depots, Labs, Offices }

public partial class RoadRenderer
{
    private static readonly Color Bed = new(0.2f, 0.4f, 0.19f), HedgeGreen = new(0.17f, 0.36f, 0.19f), Bark = new(0.5f, 0.42f, 0.35f);
    private static readonly Color Pavers = new(0.63f, 0.61f, 0.56f), PaverJoint = new(0.44f, 0.43f, 0.41f);
    private static readonly Color Stone = new(0.71f, 0.67f, 0.58f), StoneBand = new(0.34f, 0.33f, 0.34f), Soil = new(0.2f, 0.15f, 0.11f);
    // brick the colour of clay: red is kept for warnings
    private static readonly Color Brick = new(0.5f, 0.3f, 0.2f), BrickDark = new(0.45f, 0.27f, 0.18f), BrickEdge = new(0.68f, 0.64f, 0.56f);
    private static readonly Color Wood = new(0.45f, 0.32f, 0.2f);
    private static readonly Color[] Flowers = [new(0.95f, 0.75f, 0.2f), new(0.9f, 0.9f, 0.85f), new(0.55f, 0.4f, 0.75f), new(0.86f, 0.55f, 0.66f)];
    private static readonly Color YardConcrete = new(0.47f, 0.47f, 0.46f), ConcreteJoint = new(0.36f, 0.36f, 0.35f), Gravel = new(0.42f, 0.38f, 0.32f), YardRail = new(0.62f, 0.64f, 0.66f);
    private static readonly Color Slab = new(0.58f, 0.58f, 0.56f), Hazard = new(0.95f, 0.75f, 0.2f), Black = new(0.08f, 0.08f, 0.09f);
    private static readonly Color Slate = new(0.6f, 0.63f, 0.66f), SlateJoint = new(0.45f, 0.48f, 0.52f), Cypress = new(0.16f, 0.36f, 0.22f);
    private static readonly Color Granite = new(0.27f, 0.3f, 0.35f), GraniteLine = new(0.72f, 0.72f, 0.7f), Steel = new(0.7f, 0.72f, 0.74f);
    private static readonly Color[] Flags = [new(0.15f, 0.3f, 0.6f), new(0.1f, 0.5f, 0.5f), new(0.85f, 0.65f, 0.15f), new(0.9f, 0.9f, 0.88f)];
    /// <summary>The kerb stone that stays in sight between the road and whatever a style lays beside it.</summary>
    private const float Kerb = 0.3f;

    /// <summary>Trees, hedges and street furniture: lit like the buildings, not like the asphalt.</summary>
    private readonly MeshKit _props = new();
    private MeshInstance3D[]? _propChunks;
    // the side of the street being laid: the middle of its cell, the way the road runs, where its asphalt ends
    private float _sideX, _sideZ, _kerb;
    private int _axis, _side;
    /// <summary>People get on a bus or over the road here, so nothing stands in the way.</summary>
    private bool _stop;
    private static readonly int[] Sides = [0, 1, 2, 3];

    /// <summary>The style a street takes on the side that faces this cell.</summary>
    public static Pavement WalkOf(SimWorld w, int cell)
    {
        if (cell < 0 || w.Roads.Lanes[cell] > 0) return Pavement.Plain;
        return w.Zones[cell] switch
        {
            ZoneType.Residential => Pavement.Homes,
            ZoneType.Commercial => w.LowDensity[cell] ? Pavement.Shops : Pavement.HighStreet,
            ZoneType.Industrial => w.Industry[cell] switch
            {
                IndustryKind.Logistics => Pavement.Depots,
                IndustryKind.Electronics => Pavement.Labs,
                IndustryKind.Headquarters => Pavement.Offices,
                _ => Pavement.Works,
            },
            _ => Pavement.Plain,
        };
    }

    /// <summary>Not where buses leave the map: nobody waits there.</summary>
    private static bool HasBusStop(SimWorld w, int cell) => w.Buses.Stops.ContainsKey(cell) && !w.Buses.IsOutside(cell);

    /// <summary>All of a cell that the pavements beside it are drawn from.</summary>
    private static ulong WalkCode(SimWorld w, int cell) => w.Roads.Lanes[cell] > 0 ? HasBusStop(w, cell) ? 8UL : 0 : (ulong)WalkOf(w, cell);

    /// <summary>What a paved style lays under the pavement of a junction, out to the edge of the cell.</summary>
    private static Color? Under(Pavement p) => p switch
    {
        Pavement.HighStreet => Stone,
        Pavement.Shops => Brick,
        Pavement.Works => Gravel,
        Pavement.Depots => Slab,
        Pavement.Offices => Granite,
        _ => null,
    };

    /// <summary>The pavements of a street on the ground, each side after the land it faces.</summary>
    private void BuildWalk(SimWorld w, int x, int y, int i)
    {
        var r = w.Roads;
        // the traffic map is for the colours on the road
        if (Overlay || r.Lanes[i] == 0 || r.Highway[i] || w.Water[i] || r.IsOverpass(i) || r.IsMerge(i) || r.IsCovered(i) || w.IsGate(i)) return;
        var conn = new bool[4];
        var n = 0;
        for (var d = 0; d < 4; d++)
        {
            if (r.Level(RoadNetwork.LinkId(i, d)) != 0) return;
            conn[d] = r.IsRoad(r.Neighbor(i, d));
            if (conn[d]) n++;
        }
        float cx = (x + 0.5f) * Grid.CellMeters, cz = (y + 0.5f) * Grid.CellMeters;
        // where a lane more takes the place of the pavement there is no room to plant
        var straight = n == 2 && conn[0] == conn[2] && !r.IsIntersection(i) && !r.IsWidened(i);
        if (!straight)
        {
            // junctions, bends and ends keep their own pavement
            foreach (var (sx, sz) in new[] { (1, 1), (1, -1), (-1, 1), (-1, -1) })
            {
                int dx = sx > 0 ? (int)Dir4.E : (int)Dir4.W, dz = sz > 0 ? (int)Dir4.S : (int)Dir4.N;
                var beside = conn[dx] && conn[dz] ? Grid.Neighbor(Grid.Neighbor(i, dx), dz) : Grid.Neighbor(i, conn[dz] ? dx : dz);
                if (Under(WalkOf(w, beside)) is { } ground) _kit.FlatRect(cx, cz, cx + sx * H, cz + sz * H, 0.012f, ground);
            }
            return;
        }
        (_sideX, _sideZ, _axis, _kerb, _stop) = (cx, cz, conn[0] ? 0 : 1, r.Lanes[i] * 3.5f / 2, HasBusStop(w, i) || w.Crossings.Midway(i) || Array.Exists(Sides, d => w.Crossings.LeadsToRoundabout(i, d)));
        var room = H - _kerb;
        var odd = (x + y) % 2 != 0;
        foreach (var side in new[] { 1, -1 })
        {
            _side = side;
            var seed = x * 7349 + y * 911 + side;
            switch (WalkOf(w, Grid.Neighbor(i, (_axis + (side > 0 ? 1 : 3)) & 3)))
            {
                case Pavement.Homes: Homes(room, seed); break;
                case Pavement.Shops: Shops(room, seed, odd); break;
                case Pavement.HighStreet: HighStreet(room, odd); break;
                case Pavement.Works: Works(room); break;
                case Pavement.Depots: Depots(room); break;
                case Pavement.Labs: Labs(room); break;
                case Pavement.Offices: Offices(room, seed, odd); break;
            }
        }
    }

    // Each style is given the metres from the kerb to the edge of the cell: 8.5 beside two lanes, 5 beside four, 1.5 beside
    // six, where there is only room to pave what was pavement already. Lamp posts stand 1.2 out in the middle of every
    // other cell and the wooden poles 3.2 out in the others, so what is planted keeps clear of the middle.

    /// <summary>A planted strip with trees by the kerb, a walk of pale pavers, lawn and a low hedge along the gardens.</summary>
    private void Homes(float room, int seed)
    {
        if (room < 4)
        {
            Pad(-H, H, Kerb, SidewalkWidth, 0.075f, Pavers);
            return;
        }
        var wide = room >= 8;
        float bed = wide ? 3f : 2f, walk = bed + (wide ? 3f : 2.2f);
        Pad(-H, H, Kerb, Math.Max(bed, SidewalkWidth), 0.075f, Bed);
        Pad(-H, H, bed, walk, 0.085f, Pavers);
        Joints(bed, walk, 3, 0.04f, PaverJoint);
        if (_stop) return;
        foreach (var a in new[] { -6f, 6f })
        {
            var k = seed * 31 + (a > 0 ? 17 : 0);
            var g = 0.85f + Rand(k) * 0.3f;
            var leaf = Rand(k + 1) > 0.9f ? new Color(0.86f, 0.55f, 0.66f) : new Color(0.35f * g, 0.55f * g, 0.25f * g);
            Tree(Spot(a, Kerb + (bed - Kerb) / 2), (wide ? 0.62f : 0.5f) * (0.9f + Rand(k + 2) * 0.2f), 2.6f, leaf);
        }
        // the hedge leaves the way to the door open
        float h0 = wide ? room - 0.9f : walk + 0.2f, h1 = h0 + (wide ? 0.6f : 0.45f);
        Block(-H + 0.5f, -2f, h0, h1, 0, 0.7f, HedgeGreen);
        Block(2f, H - 0.5f, h0, h1, 0, 0.7f, HedgeGreen);
    }

    /// <summary>A broad walk of clay brick, flower boxes by the kerb and a bench now and then.</summary>
    private void Shops(float room, int seed, bool odd)
    {
        var wide = room >= 8;
        var edge = room < 4 ? SidewalkWidth : wide ? 5.5f : room;
        var course = 0;
        for (var a = -H; a < H; a += 1.5f) Pad(a, a + 1.5f, Kerb, edge, 0.075f, course++ % 2 == 0 ? Brick : BrickDark);
        Pad(-H, H, Kerb, Kerb + 0.3f, 0.085f, BrickEdge);
        if (room < 4) return;
        Pad(-H, H, edge - 0.3f, edge, 0.085f, BrickEdge);
        if (_stop) return;
        foreach (var a in new[] { -6f, 6f })
        {
            Block(a - 1.5f, a + 1.5f, 0.9f, 1.9f, 0, 0.45f, BrickEdge);
            Block(a - 1.35f, a + 1.35f, 1.05f, 1.75f, 0, 0.6f, Palette.Pick(Flowers, (int)(Rand(seed * 31 + (a > 0 ? 17 : 0)) * 997)));
            Globe(Spot(a, 1.4f) + new Vector3(0, 0.5f, 0), 0.5f, HedgeGreen);
        }
        if (!wide || odd) return;
        // the bench has its back to the shops
        Block(-0.9f, 0.9f, 4.4f, 4.85f, 0.36f, 0.46f, Wood);
        Block(-0.9f, 0.9f, 4.85f, 4.92f, 0.46f, 0.9f, Wood);
        foreach (var a in new[] { -0.85f, 0.75f }) Block(a, a + 0.1f, 4.4f, 4.9f, 0, 0.36f, StoneBand);
    }

    /// <summary>Pale stone from the kerb to the shop fronts, dark courses along both edges, trees in pits and planters.</summary>
    private void HighStreet(float room, bool odd)
    {
        Pad(-H, H, Kerb, room < 4 ? SidewalkWidth : room, 0.075f, Stone);
        Pad(-H, H, Kerb, Kerb + 0.4f, 0.085f, StoneBand);
        if (room < 4) return;
        Pad(-H, H, room - 0.4f, room, 0.085f, StoneBand);
        Joints(Kerb + 0.4f, room - 0.4f, 4, 0.05f, StoneBand);
        if (_stop) return;
        foreach (var a in new[] { -6f, 6f })
        {
            Pit(a, StoneBand);
            Tree(Spot(a, 2f), 0.52f, 3.4f, new Color(0.3f, 0.52f, 0.24f));
        }
        if (room < 8 || !odd) return;
        // a planter between the trees, out of the way of the lamp post and of the doors
        Block(-1.6f, 1.6f, 4.6f, 5.6f, 0, 0.55f, StoneBand);
        Block(-1.45f, 1.45f, 4.75f, 5.45f, 0, 0.95f, HedgeGreen);
    }

    /// <summary>Bare concrete, a steel rail open at the gate, and gravel up to the yard.</summary>
    private void Works(float room)
    {
        var walk = room >= 8 ? 3f : SidewalkWidth;
        Pad(-H, H, Kerb, walk, 0.075f, YardConcrete);
        Joints(Kerb, walk, 6, 0.04f, ConcreteJoint);
        if (room < 4) return;
        Pad(-H, H, walk, room, 0.03f, Gravel);
        var at = walk + 0.2f;
        foreach (var from in new[] { -H, 3.5f })
        {
            Block(from, from + H - 3.5f, at, at + 0.12f, 0.45f, 0.62f, YardRail);
            for (var a = from + 1.5f; a < from + H - 3.5f; a += 3) Block(a - 0.07f, a + 0.07f, at - 0.02f, at + 0.14f, 0, 0.7f, YardRail);
        }
    }

    /// <summary>YardConcrete right across, a black and yellow edge and bollards to keep the lorries off it, nothing planted.</summary>
    private void Depots(float room)
    {
        Pad(-H, H, Kerb, room < 4 ? SidewalkWidth : room, 0.075f, Slab);
        for (var k = 0; k < 24; k++) Pad(-H + k, -H + k + 1, Kerb, Kerb + 0.6f, 0.085f, k % 2 == 0 ? Hazard : Black);
        if (room < 4) return;
        Pad(-H, H, 2.3f, 2.42f, 0.085f, White);
        Joints(2.42f, room, 6, 0.04f, ConcreteJoint);
        if (_stop) return;
        foreach (var a in new[] { -10f, -6f, -2f, 2f, 6f, 10f })
        {
            Block(a - 0.12f, a + 0.12f, 1f, 1.24f, 0, 0.85f, Hazard);
            Block(a - 0.12f, a + 0.12f, 1f, 1.24f, 0.85f, 0.95f, Black);
        }
    }

    /// <summary>Clipped shrubs by the kerb, a walk of cool grey setts, a trim hedge and a line of cypresses.</summary>
    private void Labs(float room)
    {
        if (room < 4)
        {
            Pad(-H, H, Kerb, SidewalkWidth, 0.075f, Slate);
            return;
        }
        var wide = room >= 8;
        float bed = 1.8f, walk = bed + (wide ? 2.8f : 2.2f);
        Pad(-H, H, Kerb, SidewalkWidth, 0.075f, Bed);
        Pad(-H, H, bed, walk, 0.085f, Slate);
        Joints(bed, walk, 2, 0.03f, SlateJoint);
        Pad(-H, H, (bed + walk) / 2 - 0.03f, (bed + walk) / 2 + 0.03f, 0.09f, SlateJoint);
        Block(-H, -2.5f, walk + 0.25f, walk + 0.95f, 0, 1f, HedgeGreen);
        Block(2.5f, H, walk + 0.25f, walk + 0.95f, 0, 1f, HedgeGreen);
        if (_stop) return;
        foreach (var a in new[] { -10f, -6f, -2f, 2f, 6f, 10f }) Globe(Spot(a, 1.05f), 0.55f, HedgeGreen);
        if (!wide) return;
        foreach (var a in new[] { -6f, 6f })
        {
            var at = Spot(a, room - 1.3f);
            _props.Prism(at, 0.15f, 0.15f, 1f, 5, Bark, cap: false);
            _props.Prism(at + new Vector3(0, 0.8f, 0), 0.5f, 0.95f, 1.6f, 6, Cypress, cap: false);
            _props.Prism(at + new Vector3(0, 2.4f, 0), 0.95f, 0.15f, 4.2f, 6, Cypress);
        }
    }

    /// <summary>Dark stone ruled with pale lines, a formal row of trees and flags before the door.</summary>
    private void Offices(float room, int seed, bool odd)
    {
        Pad(-H, H, Kerb, room < 4 ? SidewalkWidth : room, 0.075f, Granite);
        Pad(-H, H, Kerb, Kerb + 0.25f, 0.085f, GraniteLine);
        if (room < 4) return;
        Joints(Kerb + 0.25f, room, 3, 0.03f, GraniteLine);
        Pad(-H, H, 3.6f, 3.75f, 0.085f, GraniteLine);
        if (_stop) return;
        foreach (var a in new[] { -6f, 6f })
        {
            Pit(a, GraniteLine);
            Tree(Spot(a, 2f), 0.5f, 3.8f, new Color(0.2f, 0.42f, 0.24f));
        }
        if (room < 8 || odd) return;
        var flag = Palette.Pick(Flags, (int)(Rand(seed) * 997));
        foreach (var a in new[] { -2.5f, 2.5f })
        {
            _props.Prism(Spot(a, 6.5f), 0.07f, 0.05f, 7f, 5, Steel);
            Block(a, a + 1.3f, 6.47f, 6.53f, 5.9f, 6.8f, flag);
        }
    }

    /// <summary>A place beside the road: so far along it from the middle of the cell, so far out from the kerb.</summary>
    private Vector3 Spot(float along, float outFrom)
    {
        var off = Dirs.Offsets[_axis];
        var l = (_kerb + outFrom) * _side;
        return new Vector3(_sideX + off.X * along - off.Y * l, 0, _sideZ + off.Y * along + off.X * l);
    }

    private void Pad(float a0, float a1, float l0, float l1, float y, Color c)
    {
        Vector3 p = Spot(a0, l0), q = Spot(a1, l1);
        _kit.FlatRect(p.X, p.Z, q.X, q.Z, y, c);
    }

    /// <summary>Lines across the pavement, so far apart.</summary>
    private void Joints(float l0, float l1, float apart, float half, Color c)
    {
        for (var a = -H; a < H; a += apart) Pad(a - half, a + half, l0, l1, 0.09f, c);
    }

    private void Block(float a0, float a1, float l0, float l1, float y0, float y1, Color c)
    {
        Vector3 p = Spot(a0, l0), q = Spot(a1, l1);
        _props.Box(new Vector3(Math.Min(p.X, q.X), y0, Math.Min(p.Z, q.Z)), new Vector3(Math.Max(p.X, q.X), y1, Math.Max(p.Z, q.Z)), c, bottom: y0 > 0);
    }

    /// <summary>A square of earth for a tree, two metres out, framed.</summary>
    private void Pit(float along, Color frame)
    {
        Pad(along - 1f, along + 1f, 1f, 3f, 0.09f, frame);
        Pad(along - 0.8f, along + 0.8f, 1.2f, 2.8f, 0.095f, Soil);
    }

    /// <summary>The broadleaf of the countryside, smaller and on a stem that clears the people under it.</summary>
    private void Tree(Vector3 at, float s, float stem, Color leaf)
    {
        _props.Prism(at, 0.3f * s, 0.22f * s, stem, 5, Bark, cap: false);
        _props.Prism(at + new Vector3(0, stem, 0), 2.2f * s, 3.6f * s, 2.2f * s, 7, leaf, cap: false);
        _props.Prism(at + new Vector3(0, stem + 2.2f * s, 0), 3.6f * s, 1.2f * s, 3.2f * s, 7, leaf);
    }

    /// <summary>A shrub clipped round.</summary>
    private void Globe(Vector3 at, float r, Color c)
    {
        _props.Prism(at, r * 0.6f, r, r * 0.7f, 6, c, cap: false);
        _props.Prism(at + new Vector3(0, r * 0.7f, 0), r, r * 0.35f, r * 0.75f, 6, c);
    }

    private static float Rand(int k)
    {
        var h = (uint)k * 2654435761u;
        h ^= h >> 15;
        h *= 2246822519u;
        h ^= h >> 13;
        return (h & 0xffff) / 65535f;
    }

    /// <summary>Shows what the styles of a chunk planted.</summary>
    private void ShowProps(int cx, int cy)
    {
        if (_propChunks is null)
        {
            _propChunks = new MeshInstance3D[Chunks * Chunks];
            var mat = Shaders.VertexColor(0.9f);
            for (var k = 0; k < _propChunks.Length; k++)
            {
                _propChunks[k] = new MeshInstance3D { Mesh = new ArrayMesh(), MaterialOverride = mat };
                AddChild(_propChunks[k]);
            }
        }
        _props.ToMesh(null, (ArrayMesh)_propChunks[cy * Chunks + cx].Mesh);
        _props.Clear();
    }
}
