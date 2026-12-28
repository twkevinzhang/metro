using System;
using System.Collections.Generic;
using Godot;
using OpenCity.Sim;
using static OpenCity.Game.ModelShaders;

namespace OpenCity.Game;

/// <summary>The car parks: where the bays are, for the cars that CarParkRenderer puts in them, and a way in from every street.</summary>
public static partial class Models
{
    public const float BayWidth = 2.7f, BayDepth = 5f;
    public const int CarParkBays = 16, GarageBays = 15, GarageFloors = 4;
    private const float FloorHeight = 3.3f;
    /// <summary>Half the lot, where its kerb stands, and half the width of a way in.</summary>
    private const float ParkEdge = 24, ParkKerb = 23.6f, WayHalf = Driveways.Width / 2;
    /// <summary>Rows of bays: where cars drive in, and whether towards the street (1) or away from it (-1).</summary>
    public static readonly (float From, int In)[] CarParkRows = [(-17.6f, -1), (-6.6f, -1), (-6.6f, 1), (9.4f, -1), (9.4f, 1)], GarageRows = [(-15.6f, -1), (-4.6f, -1), (-4.6f, 1), (6.4f, 1)];
    /// <summary>The lanes between the rows, from the back to the front.</summary>
    private static readonly (float From, float To)[] CarParkLanes = [(-17.6f, -11.6f), (-1.6f, 4.4f), (14.4f, 20.6f)], GarageLanes = [(-15.6f, -9.6f), (0.4f, 6.4f), (12.4f, 20)];

    public static float FloorAt(bool garage, int floor) => garage ? 0.12f + floor * FloorHeight : 0.05f;

    /// <summary>The ground that cars drive over between the streets and the nearest lane, as x0, z0, x1, z1: nobody parks there.</summary>
    public static Rect2[] Ways(bool garage, Face[] faces)
    {
        var ways = new List<Rect2>();
        for (var f = 0; f < 4; f++)
        {
            if (faces[f].Kind != FaceKind.Full) continue;
            var at = faces[f].DriveAt;
            if ((f & 1) == 0)
            {
                // at the back it reaches the first lane; at the front a garage has its door in the way
                var x = f == 0 ? garage ? DoorOf(at) : at : -at;
                ways.Add(f == 0 ? Between(x - WayHalf, garage ? 5 : 15, x + WayHalf, ParkEdge) : Between(x - WayHalf, -ParkEdge, x + WayHalf, garage ? -14 : -16));
                if (x != at && f == 0) ways.Add(Between(at - WayHalf, 13, at + WayHalf, ParkEdge));
                continue;
            }
            var z = f == 1 ? -at : at;
            float z0 = z - WayHalf, z1 = z + WayHalf;
            var (from, to) = Nearest(garage ? GarageLanes : CarParkLanes, z);
            (z0, z1) = (Math.Min(z0, to - 3), Math.Max(z1, from + 3));
            var in_ = (garage ? GarageBays : CarParkBays) * BayWidth / 2 - 3 * BayWidth;
            ways.Add(f == 1 ? Between(in_, z0, ParkEdge, z1) : Between(-ParkEdge, z0, -in_, z1));
        }
        return [.. ways];

        static Rect2 Between(float x0, float z0, float x1, float z1) => new(x0, z0, x1 - x0, z1 - z0);
    }

    private static (float From, float To) Nearest((float From, float To)[] lanes, float z)
    {
        var best = lanes[0];
        foreach (var lane in lanes)
            if (Math.Abs((lane.From + lane.To) / 2 - z) < Math.Abs((best.From + best.To) / 2 - z)) best = lane;
        return best;
    }

    /// <summary>Where a garage is open towards the street in front, for a way in at this place.</summary>
    private static float DoorOf(float at) => Math.Clamp(at, -15, 15);

    /// <summary>Whether a bay lies where cars come in.</summary>
    public static bool InTheWay(Rect2[] ways, float x, float from, int dir) => Blocked(ways, x - BayWidth / 2 + 0.05f, Math.Min(from, from + dir * BayDepth), x + BayWidth / 2 - 0.05f, Math.Max(from, from + dir * BayDepth));

    private static bool Blocked(Rect2[] ways, float x0, float z0, float x1, float z1) => Array.Exists(ways, w => w.Intersects(new(x0, z0, x1 - x0, z1 - z0)));

    /// <summary>Lines between the bays of a row, but for those that are not there.</summary>
    private static void BayLines(Rect2[] ways, float y, float from, int dir, int bays)
    {
        for (var i = 0; i <= bays; i++)
        {
            var x = (i - bays / 2f) * BayWidth;
            if ((i == 0 || InTheWay(ways, x - BayWidth / 2, from, dir)) && (i == bays || InTheWay(ways, x + BayWidth / 2, from, dir))) continue;
            Box(x - 0.05f, y, Mathf.Min(from, from + dir * BayDepth), x + 0.05f, y + 0.025f, Mathf.Max(from, from + dir * BayDepth), Line);
        }
    }

    /// <summary>Draws something as the front would have it, on one of the four sides.</summary>
    private static void On(int face, float at, Action draw)
    {
        int k = _k.Mark(), g = _g.Mark();
        draw();
        var turn = new Basis(Vector3.Up, face * Mathf.Pi / 2);
        _k.Transform(k, new(turn, turn * V(at, 0, 0)));
        _g.Transform(g, new(turn, turn * V(at, 0, 0)));
    }

    /// <summary>A box along X, left out where cars drive.</summary>
    private static void Along(Rect2[] ways, float x0, float y0, float z0, float x1, float y1, float z1, Color c)
    {
        const float step = 0.5f;
        var start = x0;
        for (var x = x0; x < x1; x += step)
        {
            if (!Blocked(ways, x, z0, Math.Min(x + step, x1), z1)) continue;
            if (x > start) Box(start, y0, z0, x, y1, z1, c);
            start = x + step;
        }
        if (x1 > start) Box(start, y0, z0, x1, y1, z1, c);
    }

    /// <summary>The same along Z.</summary>
    private static void Down(Rect2[] ways, float x0, float y0, float z0, float x1, float y1, float z1, Color c)
    {
        const float step = 0.5f;
        var start = z0;
        for (var z = z0; z < z1; z += step)
        {
            if (!Blocked(ways, x0, z, x1, Math.Min(z + step, z1))) continue;
            if (z > start) Box(x0, y0, start, x1, y1, z, c);
            start = z + step;
        }
        if (z1 > start) Box(x0, y0, start, x1, y1, z1, c);
    }

    private static void ParkGround(Rect2[] ways, Color ground)
    {
        Rect(-ParkEdge, -ParkEdge, ParkEdge, ParkEdge, 0.04f, ground);
        const float k = ParkKerb, t = 0.3f;
        Along(ways, -k, 0, -k, k, 0.16f, -k + t, Conc);
        Along(ways, -k, 0, k - t, k, 0.16f, k, Conc);
        Down(ways, -k, 0, -k + t, -k + t, 0.16f, k - t, Conc);
        Down(ways, k - t, 0, -k + t, k, 0.16f, k - t, Conc);
    }

    /// <summary>The white P on blue, on a mast.</summary>
    /// <param name="size">1 for the tall one by the main way in.</param>
    private static void ParkingSign(float x, float z, float top, float size = 1)
    {
        Color blue = As(C(0x2456b8), Sign), white = As(C(0xffffff), Sign);
        float low = top - 3.4f * size, half = 1.7f * size, deep = 0.25f * size;
        Box(x - 0.2f * size, 0, z - 0.2f * size, x + 0.2f * size, low + 0.4f * size, z + 0.2f * size, Steel);
        Box(x - half, low, z - deep, x + half, top, z + deep, blue, bottom: true);
        foreach (var s in new[] { size, -size })
        {
            float a = z + s * 0.25f, b = z + s * 0.3f;
            void Part(float x0, float y0, float x1, float y1) => Box(x + x0 * s, low + y0 * size, a, x + x1 * s, low + y1 * size, b, white);
            Part(-0.75f, 0.45f, -0.3f, 2.95f);
            Part(-0.3f, 2.5f, 0.55f, 2.95f);
            Part(-0.3f, 1.3f, 0.55f, 1.75f);
            Part(0.4f, 1.5f, 0.85f, 2.75f);
        }
    }

    /// <summary>The pay booth between the way in and the way out, and their barriers, which are up.</summary>
    private static void ParkingGate(float z)
    {
        Color blue = C(0x2456b8, Metal);
        Box(-0.6f, 0, z - 1.6f, 0.6f, 0.2f, z + 1.6f, Conc);
        Box(-0.45f, 0.2f, z - 0.9f, 0.45f, 2.5f, z + 0.9f, C(0xe9e6dc));
        Box(-0.48f, 1.1f, z - 0.6f, 0.48f, 2, z + 0.6f, C(0x9fc6d8, Gloss));
        Box(-0.65f, 2.5f, z - 1.2f, 0.65f, 2.7f, z + 1.2f, blue);
        foreach (var s in new[] { -1, 1 })
        {
            var x = s * (WayHalf + 0.2f);
            Box(x - 0.15f, 0, z - 0.15f, x + 0.15f, 1.1f, z + 0.15f, Yellow);
            for (var i = 0; i < 4; i++) Box(x - 0.06f, 1.1f + i * 0.8f, z - 0.05f, x + 0.06f, 1.9f + i * 0.8f, z + 0.05f, i % 2 == 0 ? blue : White);
        }
    }

    /// <summary>One arrow in and one out, on the ground.</summary>
    private static void ParkingArrows(float z)
    {
        foreach (var s in new[] { -1, 1 })
        {
            var x = s * Driveways.LaneAt;
            Box(x - 0.1f, 0.05f, z - 1.1f, x + 0.1f, 0.08f, z + 1.1f, Line);
            for (var i = 0; i < 3; i++) Box(x - 0.6f + i * 0.2f, 0.05f, z - s * (1.1f - i * 0.25f), x + 0.6f - i * 0.2f, 0.08f, z - s * (0.85f - i * 0.25f), Line);
        }
    }

    /// <summary>The gates of every way in, the tall sign by the main one and small ones by the others.</summary>
    private static void ParkingGates(Face[] faces, Rect2[] ways, float front, float tall)
    {
        for (var f = 0; f < 4; f++)
        {
            if (faces[f].Kind != FaceKind.Full) continue;
            var at = faces[f].DriveAt;
            var z = f == 0 ? front : 21.6f;
            On(f, at, () => ParkingGate(z));
            On(f, at, () => ParkingArrows(z - 3.6f));
            if (f == 0) continue;
            // towards the middle of the side, where there is always room
            var beside = at + (at > 0 ? -1 : 1) * (WayHalf + 1.4f);
            On(f, beside, () => ParkingSign(0, 22.6f, 4.4f, 0.5f));
        }
        var main = faces[0].DriveAt;
        foreach (var x in new[] { -21.2f, 21.2f, main + 5.8f, main - 5.8f })
        {
            if (Math.Abs(x) > 21.5f || Blocked(ways, x - 0.6f, 21.6f, x + 0.6f, 22.8f)) continue;
            ParkingSign(x, 22.2f, tall);
            break;
        }
    }

    private static void CarPark(Face[] faces)
    {
        var ways = Ways(false, faces);
        ParkGround(ways, Asph);
        const float side = CarParkBays * BayWidth / 2;
        foreach (var (from, dir) in CarParkRows) BayLines(ways, 0.045f, from, dir, CarParkBays);
        // a kerb where two rows meet nose to nose
        foreach (var z in new[] { -6.6f, 9.4f }) Along(ways, -side, 0, z - 0.12f, side, 0.14f, z + 0.12f, Conc);
        // the lamps stand between the rows
        foreach (var x in new[] { -12.4f, 0, 12.4f })
            foreach (var z in new[] { -6.6f, 9.4f })
            {
                Box(x - 0.12f, 0, z - 0.12f, x + 0.12f, 6.6f, z + 0.12f, Steel);
                Box(x - 0.25f, 6.45f, z - 1.6f, x + 0.25f, 6.65f, z + 1.6f, LampCool, bottom: true);
                _g.Fan(V(x, 0.09f, z), 9f, 12, new Color(0.42f, 0.45f, 0.48f), Colors.Black, 1.2f, 0.8f);
            }
        Along(ways, -23, 0, 21.4f, 23, 0.3f, 23.2f, Soil);
        Along(ways, -19.6f, 0.3f, 21.7f, 19.6f, 1.1f, 22.9f, C(0x4f8f45, Grass));
        if (!Blocked(ways, 20.6f, 20.8f, 22.6f, 22.8f)) Tree(21.6f, 21.8f, 0.7f);
        ParkingGates(faces, ways, 21.6f, 8.4f);
    }

    /// <summary>Three storeys and the roof, open on all sides behind white fins, with a stair tower at the front.</summary>
    private static void ParkingGarage(Face[] faces)
    {
        var ways = Ways(true, faces);
        ParkGround(ways, C(0xb0ab9e, Concrete));
        const float side = GarageBays * BayWidth / 2, x0 = -side - 0.6f, x1 = side + 0.6f, z0 = -21.4f, z1 = 12.2f;
        var slab = C(0xcfcbc0, Concrete);
        var blue = C(0x2456b8, Metal);
        foreach (var w in ways) Rect(w.Position.X, w.Position.Y, w.End.X, w.End.Y, 0.07f, Asph);
        // where the way in and the door are not in line, cars cross the yard between them
        float at = faces[0].DriveAt, door = DoorOf(at);
        if (at != door) Rect(Math.Min(at, door) - WayHalf, 12, Math.Max(at, door) + WayHalf, 18, 0.07f, Asph);
        for (var floor = 0; floor < GarageFloors; floor++)
        {
            var y = FloorAt(true, floor);
            // the ways in are on the ground
            Rect2[] open = floor == 0 ? ways : [];
            if (floor > 0) Box(x0, y - 0.45f, z0, x1, y - 0.02f, z1, slab, bottom: true);
            Rect(x0 + 0.2f, z0 + 0.2f, x1 - 0.2f, z1 - 0.2f, y, C(0x74777a, Concrete));
            foreach (var (from, dir) in GarageRows) BayLines(open, y, from, dir, GarageBays);
            // a low wall all round
            const float wall = 0.95f;
            Along(open, x0, y, z0, x1, y + wall, z0 + 0.25f, slab);
            Along(open, x0, y, z1 - 0.25f, x1, y + wall, z1, slab);
            Down(open, x0, y, z0, x0 + 0.25f, y + wall, z1, slab);
            Down(open, x1 - 0.25f, y, z0, x1, y + wall, z1, slab);
            if (floor > 0) Box(x0 - 0.05f, y - 0.45f, z1, x1 + 0.05f, y - 0.1f, z1 + 0.12f, blue);
            if (floor == GarageFloors - 1) break;
            foreach (var x in new[] { -13.5f, 0, 13.5f }) Box(x - 0.15f, y + FloorHeight - 0.62f, -13, x + 0.15f, y + FloorHeight - 0.5f, 4, LampCool, bottom: true);
            for (var i = 0; i <= 5; i++)
                foreach (var z in new[] { z0 + 0.3f, -10.1f, 0.9f, z1 - 0.8f })
                {
                    var x = -side + i * 8.1f;
                    if (!Blocked(open, x - 0.25f, z, x + 0.25f, z + 0.5f)) Box(x - 0.25f, y, z, x + 0.25f, y + FloorHeight, z + 0.5f, slab);
                }
        }
        // white fins on both sides
        var top = FloorAt(true, GarageFloors - 1) + 0.6f;
        for (var i = 0; i < 12; i++)
            foreach (var x in new[] { x0 - 0.35f, x1 + 0.05f }) Box(x, 3, z0 + 1.2f + i * 2.8f, x + 0.3f, top, z0 + 1.6f + i * 2.8f, White);
        // the roof has lamps of its own
        var roof = FloorAt(true, GarageFloors - 1);
        foreach (var x in new[] { -10f, 10f })
        {
            Box(x - 0.12f, roof, -4.7f, x + 0.12f, roof + 5, -4.5f, Steel);
            Box(x - 0.25f, roof + 4.9f, -6.2f, x + 0.25f, roof + 5.1f, -3, LampCool, bottom: true);
        }
        // the stairs, glass towards the street, on whichever side of the way in there is room
        foreach (var x in new[] { 15.4f, -21, -2.8f, -9, 3.4f })
        {
            if (Blocked(ways, x, 12.2f, x + 5.6f, 17.4f) || at != door && x + 5.6f > Math.Min(at, door) - WayHalf && x < Math.Max(at, door) + WayHalf) continue;
            Box(x, 0, 12.2f, x + 5.6f, roof + 3.4f, 17.4f, C(0xe6e3da, Concrete));
            for (var i = 0; i < GarageFloors; i++) Box(x + 0.6f, 0.5f + i * FloorHeight, 17.4f, x + 5, 3 + i * FloorHeight, 17.5f, C(0x9fc6d8, Gloss));
            Box(x - 0.2f, roof + 3.4f, 12, x + 5.8f, roof + 3.8f, 17.6f, blue);
            ways = [.. ways, new(x, 12, 5.6f, 6)];
            break;
        }
        Along(ways, -22.8f, 0, 20.6f, 22.8f, 0.7f, 22.9f, C(0x4f8f45, Grass));
        foreach (var (x, z, s) in new[] { (-12f, 17f, 0.9f), (-19.5f, 16.5f, 0.8f), (11f, 17.5f, 0.75f) })
            if (!Blocked(ways, x - 1.6f, z - 1.6f, x + 1.6f, z + 1.6f)) Tree(x, z, s);
        ParkingGates(faces, ways, 21.6f, 9.5f);
    }
}
