using System;
using Godot;
using static OpenCity.Game.ModelShaders;

namespace OpenCity.Game;

/// <summary>The freight station and the airport, and what moves there.</summary>
public static partial class Models
{
    // ---------------------------------------------------------------- freight station

    private static readonly uint[] Boxes = [0xc8452e, 0x2f6fb0, 0x3c8f5a, 0xe0932a, 0xd9dcdb, 0x5a6f82, 0x8a3f4f, 0x2a9a94];
    /// <summary>Where the tracks lie, two to each of these; they leave the lot at the back.</summary>
    private static readonly float[] TrackPairs = [-46, -34];
    internal const float TracksMiddle = -40, TracksWide = 22;
    private const float BoxLong = 12, BoxWide = 2.5f, BoxHigh = 2.7f, StationHalf = 71.6f;

    private static void FreightBox(float x, float y, float z, bool alongZ, uint paint)
    {
        var c = C(paint, Metal);
        float dx = (alongZ ? BoxWide : BoxLong) / 2, dz = (alongZ ? BoxLong : BoxWide) / 2;
        Box(x - dx, y, z - dz, x + dx, y + BoxHigh, z + dz, c, bottom: true);
        // the ribs of its sides
        for (var t = -5f; t <= 5; t += 2.5f)
            if (alongZ) Box(x - dx - 0.05f, y + 0.25f, z + t - 0.3f, x + dx + 0.05f, y + BoxHigh - 0.25f, z + t + 0.3f, Mul(c, 0.84f), bottom: true);
            else Box(x + t - 0.3f, y + 0.25f, z - dz - 0.05f, x + t + 0.3f, y + BoxHigh - 0.25f, z + dz + 0.05f, Mul(c, 0.84f), bottom: true);
    }

    private static void Locomotive(float x, float z, uint paint)
    {
        var c = C(paint, Gloss);
        Box(x - 1.4f, 0.7f, z - 8, x + 1.4f, 1.3f, z + 8, DarkSteel, bottom: true);
        Box(x - 1.1f, 1.3f, z - 7.4f, x + 1.1f, 3.6f, z + 3.4f, c);
        Box(x - 1.45f, 1.3f, z + 3.4f, x + 1.45f, 4.3f, z + 7, c);
        Box(x - 1.55f, 4.3f, z + 3.2f, x + 1.55f, 4.5f, z + 7.2f, White);
        Box(x - 1.47f, 2.9f, z + 3.9f, x + 1.47f, 3.8f, z + 6.6f, C(0x1c242d, Gloss));
        Box(x - 1.12f, 2.9f, z + 6.98f, x + 1.12f, 3.8f, z + 7.04f, C(0x1c242d, Gloss));
        Box(x - 1.13f, 1.8f, z - 7.42f, x + 1.13f, 2.3f, z + 3.4f, Yellow, bottom: true);
        for (var i = 0; i < 3; i++) RoofVent(x, z - 5.6f + i * 3, 3.6f, 0.5f);
        foreach (var s in new[] { -0.8f, 0.8f }) Box(x + s - 0.2f, 1.9f, z + 7, x + s + 0.2f, 2.25f, z + 7.08f, LampWarm);
        foreach (var w in new[] { -6f, -4, 4, 6 }) Box(x - 1, 0.28f, z + w - 0.5f, x + 1, 1.1f, z + w + 0.5f, Tyre);
    }

    private static void Wagon(float x, float z, uint? load)
    {
        Box(x - 1.3f, 0.95f, z - 6.6f, x + 1.3f, 1.25f, z + 6.6f, C(0x5b4a3e, Metal), bottom: true);
        foreach (var w in new[] { -5f, 5 }) Box(x - 1, 0.28f, z + w - 1, x + 1, 0.95f, z + w + 1, Tyre);
        if (load is { } paint) FreightBox(x, 1.25f, z, true, paint);
    }

    /// <summary>A crane that straddles the tracks and the first stacks.</summary>
    private static void PortalCrane(float z, float trolley, uint? load)
    {
        const float x0 = -54, x1 = -3, high = 17;
        Color paint = C(0xe2a21f, Gloss), dark = Mul(paint, 0.8f);
        foreach (var x in new[] { x0, x1 })
        {
            foreach (var s in new[] { -1, 1 })
            {
                _k.Beam(V(x, 0.9f, z + s * 5.4f), V(x, high, z + s * 2), 0.9f, 0.9f, paint);
                Box(x - 0.6f, 0.1f, z + s * 5.4f - 1.3f, x + 0.6f, 1, z + s * 5.4f + 1.3f, Tyre);
            }
            _k.Beam(V(x, 6.5f, z - 4), V(x, 6.5f, z + 4), 0.5f, 0.5f, dark);
        }
        foreach (var s in new[] { -1, 1 })
        {
            Box(x0 - 3, high, z + s * 2 - 0.55f, x1 + 7, high + 1.7f, z + s * 2 + 0.55f, paint, bottom: true);
            for (var x = x0; x < x1 + 5; x += 5) _k.Beam(V(x, high + 1.7f, z + s * 2), V(x + 2.5f, high + 3, z + s * 2), 0.2f, 0.2f, dark);
        }
        Box(trolley - 2.2f, high + 1.7f, z - 2.7f, trolley + 2.2f, high + 3.6f, z + 2.7f, White);
        // the driver's cab under the beam
        Box(trolley + 2.6f, high - 2.4f, z - 1.2f, trolley + 5, high, z + 1.2f, C(0x9fd4e8, Curtain), bottom: true);
        var hook = load is null ? 11f : 8.2f;
        foreach (var s in new[] { -1, 1 })
            foreach (var t in new[] { -1, 1 }) _k.Beam(V(trolley + s * 0.9f, hook, z + t * 1.8f), V(trolley + s * 0.9f, high, z + t * 1.8f), 0.07f, 0.07f, DarkSteel);
        Box(trolley - 1.3f, hook - 0.3f, z - 5.8f, trolley + 1.3f, hook, z + 5.8f, Red, bottom: true);
        if (load is { } box) FreightBox(trolley, hook - 0.3f - BoxHigh, z, true, box);
        _k.Sphere(V(x1 + 6, high + 2.1f, z), 0.3f, 6, 4, RedLight);
    }

    private static void FreightStation()
    {
        const float half = StationHalf;
        Lot(half, Asph, Conc);
        Rect(-56, -half, -2, 54, 0.06f, C(0x9b958a, Concrete));
        foreach (var at in TrackPairs)
        {
            var m = _k.Mark();
            MetroTracks(_k, -half, 50);
            foreach (var x in new[] { -2.4f, 2.4f })
            {
                Box(x - 1.3f, 0.1f, 50, x + 1.3f, 1.5f, 50.8f, Red);
                Box(x - 1.3f, 0.9f, 49.9f, x + 1.3f, 1.2f, 50.9f, White);
            }
            _k.Place(m, V(at, 0, 0));
        }
        // a train that is ready to go, one half unloaded, and wagons left behind
        Locomotive(-48.4f, 38, 0x1f5fa8);
        for (var i = 0; i < 7; i++) Wagon(-48.4f, 22.5f - i * 13.8f, Boxes[i * 5 % Boxes.Length]);
        Locomotive(-36.4f, 38, 0xc23a2a);
        for (var i = 0; i < 7; i++) Wagon(-36.4f, 22.5f - i * 13.8f, i is 1 or 2 or 5 ? null : Boxes[(i * 3 + 2) % Boxes.Length]);
        for (var i = 0; i < 3; i++) Wagon(-31.6f, -34 - i * 13.8f, i == 1 ? null : Boxes[i + 4]);
        // rails of the cranes
        foreach (var x in new[] { -54f, -3 }) Box(x - 0.15f, 0.06f, -68, x + 0.15f, 0.2f, 48, Steel);
        PortalCrane(18, -36.4f, 0x2f6fb0);
        PortalCrane(-36, -14, null);
        // the stacks: beside the tracks along them, further off across
        var n = 0;
        foreach (var x in new[] { -22f, -18.8f, -15.6f, -12.4f })
            for (var z = -58f; z <= 40; z += 13.4f)
                for (var y = 0; y < 1 + n * 7 % 3; y++) FreightBox(x, 0.08f + y * (BoxHigh + 0.02f), z, true, Boxes[(n++ * 3 + y) % Boxes.Length]);
        for (var row = 0; row < 4; row++)
            foreach (var x in new[] { 22f, 35.4f, 48.8f, 62.2f })
                for (var k = 0; k < 3; k++)
                {
                    var high = 1 + (n * 5 + row) % 4;
                    for (var y = 0; y < high; y++) FreightBox(x, 0.08f + y * (BoxHigh + 0.02f), -62 + row * 20 + k * 2.8f, false, Boxes[(n * 5 + y * 3) % Boxes.Length]);
                    n++;
                }
        // lanes between them, and lorries under way
        for (var row = 0; row < 4; row++)
            for (var x = 14f; x < 66; x += 6) Rect(x, -49.4f + row * 20, x + 3, -49.2f + row * 20, 0.07f, Line);
        for (var z = -62f; z < 60; z += 6) Rect(5.4f, z, 5.6f, z + 3, 0.07f, Line);
        BoxLorry(1.6f, 24, 90, 0xf0f0ec, 0xc8452e);
        BoxLorry(1.6f, -8, 90, 0xf0f0ec, null);
        BoxLorry(9.4f, -34, -90, 0x2f6fb0, 0x3c8f5a);
        BoxLorry(40, -47, 0, 0xf0f0ec, 0xe0932a);
        BoxLorry(28, -7.5f, 180, 0xd94a3a, null);
        // the office and its name
        Box(26, 0, 26, 62, 8.4f, 42, C(0xdfe3e4));
        Wins(26, 26, 62, 42, 1.2f, 1.8f, 1.6f, 2.8f, 15, White);
        Wins(26, 26, 62, 42, 5, 1.8f, 1.6f, 2.8f, 15, White);
        Parapet(26, 26, 62, 42, 8.4f, 0.8f, 0.3f, C(0x2f6fb0, Metal));
        Box(32, 9.2f, 41.4f, 56, 12.2f, 42, C(0x1f5fa8, Sign));
        for (var i = 0; i < 4; i++) Box(34.4f + i * 5, 9.9f, 42, 38 + i * 5, 11.5f, 42.12f, C(0xffffff, Sign));
        AcUnit(32, 31, 8.4f);
        AcUnit(45, 34, 8.4f, 90);
        Door(V(42, 0.1f, 42), Vector3.Right, Vector3.Back, 3, 2.8f, C(0x3a6b8c));
        ParkingRow(26, 50, 13, 1, 0.75f);
        // round the edge
        foreach (var x in new[] { -62f, 14, 68 })
            foreach (var z in new[] { -52f, -12, 24 }) Floodlight(x, z, x > 0 && x < 20 ? 0 : x < 0 ? 0 : 180, 19);
        Fence(-half + 1, -half + 1, -half + 1, 60, DarkSteel);
        Fence(half - 1, -half + 1, half - 1, 60, DarkSteel);
        for (var i = 0; i < 9; i++) Tree(-65, -56 + i * 13, 0.95f, i % 3);
        for (var i = 0; i < 5; i++)
        {
            Tree(-62 + i * 11, 66, 1, 0);
            Tree(20 + i * 11, 66, 1, 0);
        }
    }

    private static void BoxLorry(float x, float z, float yaw, uint cab, uint? load)
    {
        var m = _k.Mark();
        Box(-7.6f, 0.75f, -1.2f, 5, 1.1f, 1.2f, DarkSteel, bottom: true);
        Box(5.2f, 0.5f, -1.25f, 7.9f, 3.3f, 1.25f, C(cab, Gloss), bottom: true);
        Box(7.2f, 1.9f, -1.15f, 7.95f, 2.9f, 1.15f, C(0x1c242d, Gloss));
        foreach (var w in new[] { -6.4f, -5, 3.6f, 6.6f }) Box(w - 0.5f, 0, -1.3f, w + 0.5f, 1, 1.3f, Tyre);
        foreach (var s in new[] { -0.9f, 0.9f }) Box(7.95f, 0.8f, s - 0.2f, 8, 1.1f, s + 0.2f, LampWarm);
        if (load is { } paint) FreightBox(-1.4f, 1.1f, 0, false, paint);
        _k.Place(m, V(x, 0, z), yaw);
    }

    /// <summary>The tracks on their way from the back of the freight station out of the map, in the model's own space.</summary>
    public static ArrayMesh TracksOut(float to)
    {
        _k = new MeshKit();
        foreach (var at in TrackPairs)
        {
            var m = _k.Mark();
            MetroTracks(_k, -to, -StationHalf);
            _k.Place(m, V(at, 0, 0));
        }
        return _k.ToMesh(KitMaterial());
    }

    // ---------------------------------------------------------------- airport

    /// <summary>The runway and the taxiway run along X at these places; planes stand with their noses to the terminal, wings side by side.</summary>
    internal const float Runway = -103, Taxiway = -71.5f, StandAt = -15, AirportHalf = 119.6f;
    /// <summary>Stands that are kept free for the planes that come and go; at the others one always stands.</summary>
    internal static readonly float[] FreeStands = [-54, 18, 54];
    private static readonly float[] TakenStands = [-90, -18, 90];

    private static void Aeroplane(uint paint)
    {
        Color body = C(0xf3f5f6, Gloss), c = C(paint, Gloss), wing = C(0xcfd6da, Metal);
        // nose to +X
        _k.Tube(V(-9, 3.1f, 0), V(10.5f, 3.1f, 0), 1.9f, 14, body);
        _k.Sphere(V(10.5f, 3.1f, 0), 1.9f, 14, 8, body, 1, 1.9f);
        _k.Tube(V(-9, 3.1f, 0), V(-16.5f, 4.1f, 0), 1.9f, 14, c, 0.5f);
        Box(11.6f, 3.5f, -1.15f, 12.7f, 4.2f, 1.15f, C(0x1c242d, Gloss));
        foreach (var s in new[] { -1, 1 })
        {
            for (var x = -8f; x <= 9; x += 1.15f) Box(x, 3.45f, s * 1.8f - 0.08f, x + 0.5f, 4, s * 1.8f + 0.08f, C(0x26323e, Gloss));
            // wings swept back, and what hangs under them
            _k.QuadAuto(V(4, 2.5f, s * 1.5f), V(-3.4f, 2.5f, s * 1.5f), V(-6.6f, 3.4f, s * 15), V(-4.4f, 3.4f, s * 15), Vector3.Up, wing);
            _k.QuadAuto(V(4, 2.2f, s * 1.5f), V(-3.4f, 2.2f, s * 1.5f), V(-6.6f, 3.25f, s * 15), V(-4.4f, 3.25f, s * 15), Vector3.Down, Mul(wing, 0.8f));
            _k.QuadAuto(V(4, 2.5f, s * 1.5f), V(-4.4f, 3.4f, s * 15), V(-4.4f, 3.25f, s * 15), V(4, 2.2f, s * 1.5f), Vector3.Right, wing);
            Box(-7, 3.3f, s * 15 - 0.1f, -4.6f, 4.9f, s * 15 + 0.1f, c, bottom: true);
            _k.Tube(V(-1.4f, 1.55f, s * 5.6f), V(2.6f, 1.55f, s * 5.6f), 0.95f, 10, c, 1.05f);
            _k.Tube(V(2.6f, 1.55f, s * 5.6f), V(2.7f, 1.55f, s * 5.6f), 0.8f, 10, Tyre);
            // the tail
            _k.QuadAuto(V(-12.4f, 4.2f, s * 0.6f), V(-15.6f, 4.3f, s * 0.6f), V(-17.2f, 4.7f, s * 5.6f), V(-15.6f, 4.7f, s * 5.6f), Vector3.Up, wing);
            _k.QuadAuto(V(-12.4f, 4.1f, s * 0.6f), V(-15.6f, 4.2f, s * 0.6f), V(-17.2f, 4.6f, s * 5.6f), V(-15.6f, 4.6f, s * 5.6f), Vector3.Down, Mul(wing, 0.8f));
            foreach (var z in new[] { -0.18f, 0.18f }) _k.QuadAuto(V(-10.6f, 4.6f, z), V(-15.8f, 4.4f, z), V(-17.8f, 9.6f, z), V(-15.6f, 9.6f, z), V(0, 0, z), c);
            Box(-2.4f, 0, s * 2.4f - 0.3f, -1.2f, 1.2f, s * 2.4f + 0.3f, Tyre);
            _k.Sphere(V(-5.4f, 3.5f, s * 15.1f), 0.22f, 6, 4, s > 0 ? C(0x3dff6a, Beacon) : RedLight);
        }
        Box(-17.8f, 9.5f, -0.18f, -15.6f, 9.65f, 0.18f, c);
        Box(9, 0, -0.25f, 9.9f, 1.4f, 0.25f, Tyre);
    }

    private static void ParkedPlane(float x, float z, uint paint)
    {
        var m = _k.Mark();
        Aeroplane(paint);
        _k.Place(m, V(x, 0, z), -90);
    }

    /// <summary>A plane of the kind that comes and goes, nose to +X.</summary>
    public static ArrayMesh Plane()
    {
        _k = new MeshKit();
        Aeroplane(0x1f6fb8);
        return _k.ToMesh(KitMaterial(allNight: true));
    }

    private static void Airport()
    {
        const float half = AirportHalf;
        Lot(half, Lawn, Conc);
        Color tarmac = C(0x43464b, Asphalt), apron = C(0xaaa79e, Concrete), glass = C(0x7fc0dc, Curtain), shell = C(0xeef1f2, Gloss);
        // --- the runway with its markings and lights
        Rect(-118, Runway - 10, 118, Runway + 10, 0.06f, tarmac);
        foreach (var s in new[] { -1, 1 })
        {
            Rect(-117, Runway + s * 9.3f - 0.2f, 117, Runway + s * 9.3f + 0.2f, 0.08f, Line);
            for (var i = 0; i < 6; i++) Rect(s * 113, Runway - 7.6f + i * 2.7f, s * 101, Runway - 6 + i * 2.7f, 0.08f, Line);
            foreach (var z in new[] { -4.5f, 3 }) Rect(s * 76, Runway + z, s * 64, Runway + z + 1.6f, 0.08f, Line);
            for (var x = -114f; x <= 114; x += 12) Box(x - 0.2f, 0, Runway + s * 11 - 0.2f, x + 0.2f, 0.5f, Runway + s * 11 + 0.2f, LampWarm);
        }
        for (var x = -92f; x < 90; x += 14) Rect(x, Runway - 0.4f, x + 8, Runway + 0.4f, 0.08f, Line);
        // --- the taxiway, and the ways on and off the runway
        Rect(-114, Taxiway - 6, 114, Taxiway + 6, 0.06f, tarmac);
        foreach (var x in new[] { -104f, 0, 104 }) Rect(x - 7, Runway + 10, x + 7, Taxiway - 6, 0.06f, tarmac);
        Rect(-114, Taxiway - 0.15f, 114, Taxiway + 0.15f, 0.08f, Yellow);
        foreach (var x in new[] { -104f, 104 }) Rect(x - 0.15f, Runway + 10, x + 0.15f, Taxiway, 0.08f, Yellow);
        for (var x = -108f; x <= 108; x += 18) Box(x - 0.2f, 0, Taxiway - 7.2f, x + 0.2f, 0.45f, Taxiway - 6.8f, C(0x4d7dff, Lamp));
        // --- the apron and its stands
        Rect(-114, Taxiway + 6, 114, 12, 0.06f, apron);
        for (var x = -114f; x < 114; x += 12) Rect(x, Taxiway + 6, x + 0.2f, 12, 0.07f, Mul(apron, 0.85f));
        uint[] tails = [0xc23a2a, 0x2a9a7a, 0xe0932a];
        for (var i = 0; i < 3; i++) ParkedPlane(TakenStands[i], StandAt, tails[i]);
        foreach (var x in new[] { -90f, -54, -18, 18, 54, 90 })
        {
            Rect(x - 0.15f, Taxiway, x + 0.15f, StandAt + 12, 0.08f, Yellow);
            // the bridge to the door of the plane
            Box(x + 5.4f, 3.4f, 1.5f, x + 8.2f, 6.2f, 16, C(0xd5dadd, Metal), bottom: true);
            Box(x + 5.35f, 4.3f, 2, x + 8.25f, 5.5f, 15.5f, glass);
            Box(x + 2.2f, 3.4f, -1.6f, x + 8.2f, 6.2f, 1.5f, C(0xd5dadd, Metal), bottom: true);
            Box(x + 6.2f, 0, 0, x + 7.4f, 3.4f, 1, DarkSteel);
            // tugs and trolleys
            Box(x - 11, 0.3f, -6, x - 8.6f, 1.6f, -4.4f, Yellow, bottom: true);
            for (var i = 0; i < 3; i++) Box(x - 14.4f - i * 2.8f, 0.4f, -6, x - 12.2f - i * 2.8f, 1.7f, -4.4f, C(i % 2 == 0 ? 0x3a6ea5u : 0x8a8f96u), bottom: true);
        }
        // --- the terminal: a long wave of a roof over glass
        const float x0 = -106, x1 = 76, back = 14, front = 44;
        Box(x0, 0, back, x1, 9, front - 1, C(0xdfe3e4, Metal));
        Box(x0 + 0.6f, 0.4f, front - 1, x1 - 0.6f, 9, front - 0.4f, glass);
        Box(x0 + 0.6f, 3.2f, back - 0.5f, x1 - 0.6f, 9, back, glass);
        for (var x = x0; x <= x1 + 0.1f; x += 6.5f)
            foreach (var z in new[] { back - 0.6f, front - 0.4f }) Box(x - 0.2f, 0, z, x + 0.2f, 9, z + 0.35f, White);
        for (var i = 0; i < 7; i++)
        {
            var (a, b) = (x0 + i * 26f, x0 + (i + 1) * 26f);
            _k.Vault(a, back - 5, b, front + 7, 9, 5, 14, shell, alongZ: true, ends: glass);
            Box((a + b) / 2 - 1.4f, 13.9f, back, (a + b) / 2 + 1.4f, 14.4f, front, C(0x9fd4e8, Curtain));
            foreach (var z in new[] { back - 4.4f, front + 6.4f })
                if (i > 0) _k.Tube(V(a, 0, z), V(a, 9, z), 0.45f, 8, White);
        }
        Box(-34, 9.2f, front + 7.2f, 4, 13, front + 7.8f, C(0x1f6fd0, Sign));
        for (var i = 0; i < 7; i++) Box(-31.4f + i * 4.8f, 10, front + 7.8f, -28.4f + i * 4.8f, 12.2f, front + 7.95f, C(0xffffff, Sign));
        for (var i = 0; i < 8; i++) Box(-96 + i * 22, 0.4f, front - 0.4f, -90 + i * 22, 3.4f, front - 0.2f, new Color(1, 0.1f, 0, Alpha(Glass)));
        // --- the tower
        var tower = V(97, 0, 30);
        Box(84, 0, 20, 110, 5.4f, 40, C(0xdfe3e4));
        Wins(84, 20, 110, 40, 1.4f, 1.8f, 1.8f, 3, 15, White);
        _k.Prism(tower, 4.2f, 3, 34, 12, C(0xe6e2d8, Concrete));
        _k.Prism(tower + Up * 34, 3.4f, 7, 3, 12, White);
        _k.Prism(tower + Up * 37, 6.6f, 7.6f, 4.2f, 12, new Color(1, 0.5f, 0, Alpha(Glass)));
        _k.Prism(tower + Up * 41.2f, 8.2f, 7.4f, 1.2f, 12, C(0x2f6fb0, Metal));
        _k.Tube(tower + Up * 42.4f, tower + Up * 50, 0.22f, 6, White, 0.08f);
        _k.Sphere(tower + Up * 50.2f, 0.45f, 8, 5, RedLight);
        for (var i = 0; i < 4; i++) Box(94.6f, 6 + i * 7, 33.6f, 99.4f, 7.6f + i * 7, 34.4f, C(0x7fc0dc, Curtain));
        // --- the drive before the doors, car parks to either side of the way in
        Rect(-114, 54, 114, 64, 0.08f, C(0x44474c, Asphalt));
        for (var x = -112f; x < 112; x += 7) Rect(x, 58.9f, x + 3.6f, 59.1f, 0.1f, White);
        for (var i = 0; i < 9; i++) Car(-88 + i * 17.5f, 56.4f, 0, i % 3 == 0 ? 0xf2c230u : 0);
        Bus(-60, 61.6f, 180, 0x2f8fd0);
        Bus(32, 61.6f, 180, 0x2f8fd0);
        // the way in runs along the front, wherever the gate is
        Rect(-114, 106.5f, 114, 112, 0.075f, Asph);
        Rect(-6, 64, 6, 106.5f, 0.075f, Asph);
        foreach (var s in new[] { -1, 1 }) Rect(s * 113, 64, s * 107, 106.5f, 0.075f, Asph);
        for (var x = -110f; x < 110; x += 7) Rect(x, 109.1f, x + 3.6f, 109.3f, 0.09f, White);
        foreach (var s in new[] { -1, 1 })
        {
            var from = s < 0 ? -110f : 20;
            Rect(from, 70, from + 90, 106.5f, 0.07f, Asph);
            foreach (var (z, way) in new[] { (75.5f, -1), (82f, 1), (93.5f, -1), (100f, 1) }) ParkingRow(from + 2, z, 32, way, 0.72f);
            for (var i = 0; i < 9; i++) Tree(from + 5 + i * 10, 115.6f, 0.95f, i % 3);
            for (var i = 0; i < 4; i++) StreetLamp(from + 12 + i * 22, 88, 90, 9, cool: true);
            for (var i = 0; i < 6; i++) StreetLamp(s * (14 + i * 18), 65.6f, 90, 8, cool: true);
            for (var i = 0; i < 4; i++) Tree(s * 13, 72 + i * 9.5f, 0.95f, 1);
        }
        for (var i = 0; i < 5; i++) Flagpole(-8 + i * 4, 67, CarPaints[i], 11);
        foreach (var x in new[] { -72f, -36, 0, 36, 72 }) Floodlight(x, 10, 90, 17);
        // --- a fence round the field, and a windsock
        Fence(-half + 0.8f, -half + 0.8f, half - 0.8f, -half + 0.8f, DarkSteel, footing: false);
        foreach (var s in new[] { -1, 1 }) Fence(s * (half - 0.8f), -half + 0.8f, s * (half - 0.8f), 48, DarkSteel, footing: false);
        _k.Tube(V(-52, 0, -87), V(-52, 7, -87), 0.12f, 6, White);
        _k.Tube(V(-52, 6.7f, -87), V(-48.6f, 6.2f, -87), 0.6f, 8, C(0xf07a2c), 0.25f);
    }
}
