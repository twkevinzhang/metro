using System;
using System.Collections.Generic;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>The ways into a zoned building from every street it stands at, added to whichever design it has, and something to look at on the walls without one.</summary>
internal sealed partial class ZonedLot
{
    /// <summary>Half the lot, and the farthest from its edge that the mouth of a driveway stands. </summary>
    private const float Edge = 12, MouthBack = 4;
    /// <summary>How far in a driveway is roofed over, and how high it is; lorries are longer and higher.</summary>
    private float HouseBack => _lorries ? 12.8f : 10.8f;
    private float MouthHigh => _lorries ? 4.6f : 3.4f;

    private Face[] _faces = Faces.None;
    /// <summary>The ground that has to stay clear for whoever goes in or out.</summary>
    private readonly List<(float X0, float Z0, float X1, float Z1)> _ways = [];
    private readonly Dictionary<(float X, float Z), (float X, float Z)> _moved = [];
    /// <summary>The boxes the building is made of, and whether they are bare walls without a window.</summary>
    private readonly List<(float X0, float Z0, float X1, float Z1, float Y0, float Y1, bool Bare)> _walls = [];
    private bool _adding, _lorries;

    /// <summary>From how a side sees it, to the right and out towards it, to the frame of the model.</summary>
    private static (float X, float Z) At(int face, float right, float out_) => face switch { 0 => (right, out_), 1 => (out_, -right), 2 => (-right, -out_), _ => (-out_, right) };

    private void KeepClear()
    {
        _walls.Clear();
        _ways.Clear();
        _moved.Clear();
        for (var f = 0; f < 4; f++)
        {
            if (_faces[f].Kind != FaceKind.Full) continue;
            const float half = Driveways.Width / 2 + 0.4f;
            Clear(f, _faces[f].DriveAt, half);
        }
        for (var f = 1; f < 4; f++) if (_faces[f].Kind != FaceKind.Blind) Clear(f, _faces[f].DoorAt, 1.4f);
        if (_faces[0] is { Kind: FaceKind.Full, DriveAt: 0 }) Clear(0, _faces[0].DoorAt, 1.4f);

        void Clear(int f, float at, float half)
        {
            var (a, b) = (At(f, at - half, Edge - HouseBack), At(f, at + half, Edge + 1));
            _ways.Add((Math.Min(a.X, b.X), Math.Min(a.Z, b.Z), Math.Max(a.X, b.X), Math.Max(a.Z, b.Z)));
        }
    }

    /// <summary>Whether something small on the ground would stand where people or cars go in.</summary>
    private bool InTheWay(float x, float y, float z, float w, float h, float d, float yaw)
    {
        if (_adding || _ways.Count == 0 || y > 3.3f || h < 0.12f) return false;
        if (yaw != 0) w = d = Math.Max(w, d) * (Math.Abs(Mathf.Sin(yaw)) is > 0.1f and < 0.9f ? 0.8f : 1);
        foreach (var r in _ways)
            if (x + w / 2 > r.X0 && x - w / 2 < r.X1 && z + d / 2 > r.Z0 && z - d / 2 < r.Z1) return true;
        return false;
    }

    /// <summary>Where a chimney or a tank stands that was to stand where people or cars go in: just beside, on the side that is nearer and has room.</summary>
    private (float X, float Z) BesideWays(float x, float z, float wide)
    {
        if (_ways.Count == 0) return (x, z);
        // what stands on it goes along
        if (_moved.TryGetValue((x, z), out var known)) return known;
        var from = (x, z);
        // a big one may reach over the drive a little rather than off the lot
        foreach (var clear in new[] { Math.Max(2.4f, wide / 2 + 0.3f), 2.4f })
        {
            var room = Edge - Math.Max(1.6f, wide / 2);
            (x, z) = from;
            for (var pass = 0; pass < 3; pass++)
                foreach (var r in _ways)
                {
                    if (!Within(r, x, z, clear)) continue;
                    var to = (X: x, Z: z);
                    var least = float.MaxValue;
                    foreach (var (a, b) in new[] { (r.X0 - clear, z), (r.X1 + clear, z), (x, r.Z0 - clear), (x, r.Z1 + clear) })
                        if (Math.Abs(a) <= room && Math.Abs(b) <= room && Math.Abs(a - x) + Math.Abs(b - z) < least) (to, least) = ((a, b), Math.Abs(a - x) + Math.Abs(b - z));
                    (x, z) = to;
                }
            if (!_ways.Exists(r => Within(r, x, z, clear))) break;
        }
        return _moved[from] = (x, z);

        static bool Within((float X0, float Z0, float X1, float Z1) r, float x, float z, float clear)
            => x > r.X0 - clear + 0.01f && x < r.X1 + clear - 0.01f && z > r.Z0 - clear + 0.01f && z < r.Z1 + clear - 0.01f;
    }

    /// <summary>How far out from the middle of the lot the building stands on one side, between two places along it; 0 for nothing there.</summary>
    private float Reach(int face, float from, float to, float low = 0.5f, float high = 2.4f) => Reach(face, from, to, low, high, out _);

    /// <summary>A box as one side sees it: from where to where along it, how far out, how low and how high.</summary>
    private static (float From, float To, float Out, float Low, float High) Seen(int face, (float X0, float Z0, float X1, float Z1, float Y0, float Y1, bool Bare) r) => face switch
    {
        0 => (r.X0, r.X1, r.Z1, r.Y0, r.Y1), 1 => (-r.Z1, -r.Z0, r.X1, r.Y0, r.Y1), 2 => (-r.X1, -r.X0, -r.Z0, r.Y0, r.Y1), _ => (r.Z0, r.Z1, -r.X0, r.Y0, r.Y1),
    };

    /// <param name="bare">Whether that is a wall without a window.</param>
    private float Reach(int face, float from, float to, float low, float high, out bool bare)
    {
        var most = 0f;
        bare = false;
        foreach (var r in _walls)
        {
            var (a, b, c, _, _) = Seen(face, r);
            if (b > from && a < to && r.Y0 <= low && r.Y1 >= high && c > most) (most, bare) = (c, r.Bare);
        }
        return most;
    }

    /// <param name="accent">What the building has its awnings and signs in.</param>
    private void Entrances(Color wall, Color accent, bool shop)
    {
        var front = _basis;
        // red is kept for warnings
        if (accent.LinearToSrgb().H is < 0.04f or > 0.9f) accent = Lin(0.20f, 0.40f, 0.68f);
        _adding = true;
        for (var f = 0; f < 4; f++)
        {
            _basis = front * new Basis(Vector3.Up, f * Mathf.Pi / 2);
            var face = _faces[f];
            if (face.Kind == FaceKind.Full) Driveway(f, face.DriveAt, wall, accent);
            if (face.Kind != FaceKind.Blind && (f > 0 || face is { Kind: FaceKind.Full, DriveAt: 0 })) Entrance(f, face.DoorAt, accent, shop);
            if (f > 0) Relief(f, face, wall);
        }
        _basis = front;
        _adding = false;
    }

    /// <summary>The mouth of a garage: a lintel over a dark opening with a lane in and a lane out, and the house around it where the building stands further back.</summary>
    private void Driveway(int f, float at, Color wall, Color accent)
    {
        const float w = Driveways.Width;
        var high = MouthHigh;
        var stands = Reach(f, at - w / 2, at + w / 2);
        var z = Math.Clamp(stands + 0.12f, Edge - MouthBack, Edge - 0.35f);
        var back = Edge - HouseBack;
        if (stands < z - 1) B(at, 0, (z + back) / 2, w + 1.2f, high + 0.5f, z - back, wall, StPlain, MConcrete);
        // the dark inside stands a little out of the wall, the frame out of that
        B(at, 0, z, w, high, 0.16f, Dark.Darkened(0.55f), StPlain, MFlat);
        B(at, high - 0.15f, z + 0.2f, w + 1.2f, 0.7f, 0.5f, accent, StPlain, MPaint);
        foreach (var x in new[] { -w / 2 - 0.3f, w / 2 + 0.3f }) B(at + x, 0, z + 0.15f, 0.6f, high, 0.42f, wall.Darkened(0.15f), StPlain, MConcrete);
        D(at, 0, z + 0.2f, 0.3f, 1f, 0.6f, Yellow, StPlain, MPaint);
        D(at, high - 0.45f, z + 0.14f, w - 1.4f, 0.16f, 0.14f, White, StLamp);
        D(at, 0.04f, (z + Edge) / 2, w, 0.05f, Edge - z + 0.3f, Asphalt, StPlain, MFlat);
        D(at, 0.06f, (z + Edge) / 2, 0.14f, 0.05f, Edge - z, White, StPlain, MFlat);
    }

    /// <summary>A door for people on a side that is not the front: glass under a canopy, and a walk to the street.</summary>
    private void Entrance(int f, float at, Color accent, bool shop)
    {
        var w = shop ? 3.4f : 2.2f;
        var z = Reach(f, at - w / 2, at + w / 2);
        if (z <= 0) return;
        D(at, 0, z + 0.08f, w + 0.5f, 3f, 0.16f, Stone, StPlain, MConcrete);
        D(at, 0.05f, z + 0.14f, w, 2.6f, 0.16f, GlassDark, StPlain, MPaint);
        D(at, 0.05f, z + 0.23f, 0.08f, 2.6f, 0.04f, Steel, StPlain, MSteel);
        D(at + w / 2 + 0.55f, 2.3f, z + 0.12f, 0.24f, 0.34f, 0.22f, White, StLamp);
        var deep = Math.Min(1.8f, Edge + 0.6f - z);
        D(at, 3.05f, z + deep / 2, w + 1.4f, 0.24f, deep, accent, StPlain, MPaint);
        if (shop) Glow(false, at, 3.4f, z + 0.3f, w + 0.6f, 0.8f, 0.2f, accent, 0.4f);
        if (z < Edge - 0.4f) D(at, 0.03f, (z + Edge) / 2, w, 0.06f, Edge - z, Paving, StPlain, MFlat);
    }

    /// <summary>What breaks a bare wall that is not the front: pilasters and louvres at the foot of it, rows of windows further up.</summary>
    private void Relief(int f, Face face, Color wall)
    {
        for (var x = -8f; x <= 8f; x += 4)
        {
            if (!Busy(x, 0.5f) && Bare(x - 0.2f, x + 0.2f, 0.5f, 2.4f, out var z)) D(x, 0, z + 0.1f, 0.45f, 4.1f, 0.24f, wall.Darkened(0.12f), StPlain, MConcrete);
            if (x < 8 && !Busy(x + 2, 1.2f) && Bare(x + 0.8f, x + 3.2f, 0.5f, 2.4f, out z)) D(x + 2, 1.2f, z + 0.06f, 2.3f, 1.8f, 0.14f, Dark.Lerp(wall, 0.35f), StPlain, MCorr);
        }
        for (var i = 0; i < _walls.Count; i++)
        {
            if (!_walls[i].Bare) continue;
            var (from, to, out_, low, high) = Seen(f, _walls[i]);
            float mid = (from + to) / 2, wide = Math.Min(7.2f, (to - from) / 2 - 2.4f);
            if (wide < 4) continue;
            for (var y = Math.Max(low + 1.4f, 6.6f); y + 3 < high; y += 5.2f)
                foreach (var x in new[] { mid - (to - from) / 4, mid + (to - from) / 4 })
                    if (Bare(x - wide / 2, x + wide / 2, y, y + 2.8f, out var z) && z == out_) B(x, y, z + 0.05f, wide, 2.4f, 0.2f, Lin(0.40f, 0.62f, 0.74f), StCurtain, MConcrete);
        }

        bool Bare(float from, float to, float low, float high, out float z)
        {
            z = Reach(f, from, to, low, high, out var bare);
            return bare && z > 5;
        }
        bool Busy(float x, float half) => face.Kind == FaceKind.Full && Math.Abs(x - face.DriveAt) < Driveways.Width / 2 + 0.8f + half || face.Kind != FaceKind.Blind && Math.Abs(x - face.DoorAt) < 2.4f + half;
    }
}
