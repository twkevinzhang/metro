using System;
using System.Collections.Generic;
using Godot;
using OpenCity.Sim;
using static OpenCity.Game.ModelShaders;

namespace OpenCity.Game;

/// <summary>What facilities and stations have on every side with a street: an opening in the fence, a drive and somewhere for it to go.</summary>
public static partial class Models
{
    /// <summary>How far in cars and buses are gone from sight.</summary>
    private const float HouseBack = 10.8f, BusWay = 14;

    /// <summary>Whether cars or buses drive in on the open floor of the model, so that nothing has to be built around the drive.</summary>
    private static bool OpenFloor(BuildingKind kind, int face) => kind == BuildingKind.CoachTerminal && face != 2 || kind == BuildingKind.BusDepot && face == 0;

    private static void Entrances(BuildingKind kind, Face[] faces)
    {
        if (kind == BuildingKind.MetroPortal)
        {
            for (var f = 1; f < 4; f++) if (faces[f].Kind != FaceKind.Blind) On(f, 0, PortalFront);
            return;
        }
        var edge = Specs.Size(kind) * Grid.CellMeters / 2f;
        var bus = kind is BuildingKind.BusDepot or BuildingKind.CoachTerminal;
        var half = (bus ? Driveways.BusWidth : Driveways.Width) / 2;
        var parts = _k.Parts();
        var stands = new float[4];
        var drives = new List<Rect2>();
        var walks = new List<Rect2>();
        for (var f = 0; f < 4; f++)
        {
            var face = faces[f];
            if (face.Kind == FaceKind.Full)
            {
                var deep = DeepOf(kind);
                stands[f] = OpenFloor(kind, f) ? 0 : Reach(parts, f, face.DriveAt - half, face.DriveAt + half, edge - deep);
                drives.Add(Seen(f, face.DriveAt - half - 0.4f, Math.Max(stands[f] + 0.15f, edge - deep), face.DriveAt + half + 0.4f, edge));
            }
            if (f > 0 && face.Kind != FaceKind.Blind && !bus && kind != BuildingKind.MetroStation)
                walks.Add(Seen(f, face.DoorAt - 1.5f, Math.Max(Reach(parts, f, face.DoorAt - 1.5f, face.DoorAt + 1.5f, edge - 6) + 0.15f, edge - 6), face.DoorAt + 1.5f, edge));
            if (f > 0 && face.Kind != FaceKind.Blind && kind == BuildingKind.MetroStation) walks.Add(Seen(f, -1.9f, 7, 1.9f, edge));
        }
        Rect2[] open = [.. drives, .. walks];
        if (open.Length == 0) return;
        _k = _k.Without(open);
        _g = _g.Without(open);
        for (var f = 0; f < 4; f++)
        {
            var face = faces[f];
            if (face.Kind == FaceKind.Full)
            {
                var at = stands[f];
                On(f, face.DriveAt, () => Drive(kind, half, edge, at, f == 0));
            }
            if (f == 0 || face.Kind == FaceKind.Blind || bus) continue;
            if (kind == BuildingKind.MetroStation) On(f, 0, StairsDown);
            else On(f, face.DoorAt, () => Gate(1.3f, edge, edge - 6, Paver));
        }

        static Rect2 Seen(int f, float right0, float out0, float right1, float out1)
        {
            var turn = new Basis(Vector3.Up, f * Mathf.Pi / 2);
            Vector3 a = turn * V(right0, 0, out0), b = turn * V(right1, 0, out1);
            return new Rect2(a.X, a.Z, b.X - a.X, b.Z - a.Z).Abs();
        }
    }

    /// <summary>How far out from the middle a building of the model stands on one side, between two places along it; 0 when that is further back than asked.</summary>
    private static float Reach(List<Aabb> parts, int f, float from, float to, float least)
    {
        var most = 0f;
        foreach (var p in parts)
        {
            // walls, not fences, lamps, trees or buses
            var (wide, deep) = (Math.Max(p.Size.X, p.Size.Z), Math.Min(p.Size.X, p.Size.Z));
            if (p.Position.Y > 0.7f || p.End.Y < 3 || wide < 5 || wide < 14 && deep < 3) continue;
            var (a, b, c) = f switch { 0 => (p.Position.X, p.End.X, p.End.Z), 1 => (-p.End.Z, -p.Position.Z, p.End.X), 2 => (-p.End.X, -p.Position.X, -p.Position.Z), _ => (p.Position.Z, p.End.Z, -p.Position.X) };
            if (b > from + 0.3f && a < to - 0.3f) most = Math.Max(most, c);
        }
        return most > least ? most : 0;
    }

    /// <summary>The gate posts where a fence is left open and the ground up to <paramref name="inner"/>.</summary>
    private static void Gate(float half, float edge, float inner, Color ground)
    {
        Rect(-half, inner, half, edge, 0.19f, ground);
        foreach (var s in new[] { -1, 1 })
        {
            var x = s * (half + 0.35f);
            Box(x - 0.3f, 0, edge - 0.95f, x + 0.3f, 1.5f, edge - 0.35f, Conc);
            Box(x - 0.18f, 1.5f, edge - 0.83f, x + 0.18f, 1.85f, edge - 0.47f, LampWarm);
        }
    }

    private static bool IsGreen(BuildingKind kind) => kind is BuildingKind.SmallPark or BuildingKind.LargePark or BuildingKind.Playground or BuildingKind.SportsPark or BuildingKind.AmusementPark or BuildingKind.CentralPark;

    private static float DeepOf(BuildingKind kind) => kind is BuildingKind.BusDepot or BuildingKind.CoachTerminal ? BusWay : Specs.Size(kind) == 1 ? 8 : HouseBack;

    /// <summary>A drive in from the street, into the building where that stands near and else on to the yard.</summary>
    private static void Drive(BuildingKind kind, float half, float edge, float stands, bool front)
    {
        var bus = half > WayHalf;
        var accent = C(kind switch
        {
            BuildingKind.CoachTerminal => 0x1b6272,
            BuildingKind.BusDepot or BuildingKind.PoliceStation => 0x2f6fb0,
            _ when IsGreen(kind) => 0x3f7a4a,
            _ => 0x4a5a66,
        }, Metal);
        var inner = stands > 0 ? stands : edge - DeepOf(kind);
        Gate(half, edge, inner, IsGreen(kind) ? Paver : Asph);
        if (!IsGreen(kind)) Rect(-0.07f, Math.Max(inner, edge - 9), 0.07f, edge - 0.4f, 0.21f, Line);
        var high = bus ? 5f : 3.6f;
        if (bus && !front && stands == 0)
        {
            // coaches stop under the roof there is; this carries it on to the street
            Box(-half - 0.6f, high, edge - 5, half + 0.6f, high + 0.5f, edge - 0.5f, accent, bottom: true);
            foreach (var s in new[] { -1, 1 }) Box(s * (half + 0.35f) - 0.2f, 0, edge - 4.6f, s * (half + 0.35f) + 0.2f, high, edge - 4.2f, White);
            return;
        }
        if (stands == 0) return;
        var z = Math.Min(stands + 0.05f, edge - 0.35f);
        var wall = C(0xd5cfc1, Concrete);
        // where the building is narrower than the drive, this closes the rest
        Box(-half - 0.6f, 0, Math.Min(edge - HouseBack, z - 1), half + 0.6f, high + 0.5f, z, wall);
        Box(-half, 0, z, half, high, z + 0.08f, C(0x0d0e10));
        foreach (var s in new[] { -1, 1 }) Box(s * (half + 0.3f) - 0.3f, 0, z, s * (half + 0.3f) + 0.3f, high, z + 0.35f, wall);
        Box(-half - 0.6f, high - 0.1f, z, half + 0.6f, high + 0.6f, z + 0.5f, accent, bottom: true);
        Box(-half + 0.7f, high - 0.35f, z + 0.1f, half - 0.7f, high - 0.18f, z + 0.25f, LampCool);
    }

    /// <summary>A way down to the platforms under a glass roof.</summary>
    private static void StairsDown()
    {
        Color line = C(0x1f6fd0, Gloss), glass = C(0x8fc4d6, Curtain);
        const float z0 = 7.2f, z1 = 11.2f, w = 1.7f, h = 3.1f;
        Box(-w, 0, z0, w, h, z0 + 0.2f, C(0xb7b2a6, Concrete));
        foreach (var s in new[] { -1, 1 })
        {
            Box(s * w - 0.08f, 0, z0, s * w + 0.08f, h - 0.4f, z1, glass);
            Box(s * w - 0.12f, 0, z1 - 0.24f, s * w + 0.12f, h, z1, line);
        }
        // the steps go under before they reach the back
        for (var i = 0; i < 6; i++) Box(-w + 0.1f, 0, z0 + 0.2f, w - 0.1f, 0.75f - i * 0.1f, z1 - 0.3f - (5 - i) * 0.35f, Mul(C(0x9a958a, Concrete), 0.35f + i * 0.12f));
        Box(-w + 0.1f, 0.75f, z0 + 0.2f, w - 0.1f, h - 0.2f, z0 + 0.9f, C(0x0d0e10));
        Box(-w - 0.25f, h, z0 - 0.2f, w + 0.25f, h + 0.18f, z1 + 0.4f, line, bottom: true);
        Box(-w, h + 0.18f, z1 - 0.2f, w, h + 1.05f, z1 + 0.1f, C(0x1f6fd0, Sign));
        foreach (var y in new[] { 0.48f, 0.78f })
            foreach (var s in new[] { -1, 1 }) _k.Beam(V(s * 0.5f, h + y + 0.12f, z1 + 0.12f), V(0, h + y - 0.12f, z1 + 0.12f), 0.05f, 0.14f, C(0xffffff, Sign));
        Box(-0.9f, h - 0.15f, z1 - 1.6f, 0.9f, h - 0.02f, z1 - 1.3f, LampCool, bottom: true);
    }

    /// <summary>The front of a station where the line leaves the city: nobody goes in from the street.</summary>
    private static void PortalFront()
    {
        const float z0 = 10.1f, z1 = 11.2f, w = 9.4f, h = 5.6f;
        Box(-w, 0, z0, w, h, z1, C(0xd9d3c4, Concrete));
        Box(-w - 0.2f, h, z0 - 0.2f, w + 0.2f, h + 0.9f, z1 + 0.3f, C(0x1f6fd0, Gloss));
        Box(-w, 0, z1, w, 0.7f, z1 + 0.12f, C(0x8f8a7f, Concrete));
        for (var i = 0; i < 6; i++)
        {
            var x = -w + 1.65f + i * 3.02f;
            Box(x - 1.1f, 1.3f, z1, x + 1.1f, 4.6f, z1 + 0.08f, C(0x9fc6d8, Gloss));
            Box(x - 0.05f, 1.3f, z1 + 0.08f, x + 0.05f, 4.6f, z1 + 0.12f, White);
        }
    }
}
