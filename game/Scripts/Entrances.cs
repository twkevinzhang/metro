using System;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>Where the buildings beside a road cell have their driveways, for whatever stands along the street to keep clear of.</summary>
public static class Entrances
{
    /// <summary>Metres across that the driveways of a kind of building are, 0 for one that nobody drives into.</summary>
    public static float WidthOf(BuildingKind kind) => kind switch
    {
        BuildingKind.MetroStation or BuildingKind.MetroPortal => 0,
        BuildingKind.BusDepot or BuildingKind.CoachTerminal => Driveways.BusWidth,
        _ => Driveways.Width,
    };

    /// <summary>
    /// The driveway across the pavement on one side of a road cell: how far its middle is from that of the cell, counted the way
    /// <c>(side + 1) &amp; 3</c>, and half its width. A half of 0 where there is none.
    /// </summary>
    public static (float At, float Half) On(SimWorld w, int cell, int side)
    {
        if (Grid.Neighbor(cell, side) is not (>= 0 and var lot) || w.BuildingAt[lot] is not (>= 0 and var id) || w.Buildings[id] is not { } b) return default;
        var width = WidthOf(b.Kind);
        if (width == 0 || !Array.Exists(b.Doors, d => d.Cell == cell && d.Side == side && d.Cars)) return default;
        return (Driveways.Offset(w.Roads, cell, side, width > Driveways.Width), width / 2);
    }

    /// <summary>What to look at to see whether any of the driveways at a road cell has changed.</summary>
    public static ulong CodeOf(SimWorld w, int cell)
    {
        if (w.Roads.Lanes[cell] == 0) return 0;
        var code = 0UL;
        for (var side = 0; side < 4; side++) code = code << 2 | On(w, cell, side).Half switch { 0 => 0UL, > Driveways.Width / 2 => 2UL, _ => 1UL };
        return code;
    }

    /// <summary>
    /// Where something so wide stands beside the street that would rather stand at <paramref name="want"/>: there, or just beside
    /// the driveway that is in the way. Counted the way <paramref name="along"/>, which runs along that side.
    /// </summary>
    public static float Beside(SimWorld w, int cell, int side, int along, float want, float half)
    {
        var (at, wide) = On(w, cell, side);
        if (wide == 0) return want;
        if (along != ((side + 1) & 3)) at = -at;
        var off = wide + half;
        if (Math.Abs(want - at) >= off) return want;
        float a = at - off, b = at + off, most = Grid.CellMeters / 2 - half;
        var (near, far) = Math.Abs(a - want) <= Math.Abs(b - want) ? (a, b) : (b, a);
        return Math.Abs(near) <= most ? near : Math.Abs(far) <= most ? far : want;
    }
}

/// <summary>What a side of a building has: nothing, a door for those on foot, or that and a driveway.</summary>
public enum FaceKind : byte { Blind, Walk, Full }

/// <summary>One side of a building as its model is drawn: how far right of its middle, seen as the model sees it, people and cars go in.</summary>
public readonly record struct Face(FaceKind Kind, float DoorAt, float DriveAt);

/// <summary>Four faces to look up by. Their values themselves, as the hash of a face is that of its mirror image.</summary>
public readonly record struct Sides(Face Front, Face Right, Face Back, Face Left);

/// <summary>The four sides of a building in the directions of its model: the front, which looks at the main door, then those a quarter turn further each.</summary>
public static class Faces
{
    /// <summary>How far beside a driveway in the middle people go in, and how far they keep to the other side of one that is not.</summary>
    private const float Beside = 7.4f, Off = 1.5f;

    /// <summary>For one that has no street: the front alone, as it always was.</summary>
    public static readonly Face[] None = [new(FaceKind.Walk, 0, 0), default, default, default];

    public static Face[] Of(SimWorld w, Building b) => Of(w.Roads, b.Cell, b.Kind, b.Doors);

    public static Face[] Of(RoadNetwork roads, Int2 cell, BuildingKind kind, Doorway[] doors)
    {
        if (doors.Length == 0) return None;
        var faces = new Face[4];
        // the front of a portal looks off the map, whatever streets it has
        var front = kind == BuildingKind.MetroPortal ? ((int)SimWorld.GateSide(Grid.Index(cell)) + 2) & 3 : doors[0].Side;
        var size = Specs.Size(kind);
        var width = Entrances.WidthOf(kind);
        foreach (var d in doors)
        {
            var v = Dirs.Offsets[(d.Side + 1) & 3];
            var c = Grid.FromIndex(d.Cell);
            var middle = ((c.X - cell.X) * v.X + (c.Y - cell.Y) * v.Y - (size - 1) / 2f * (v.X + v.Y)) * Grid.CellMeters;
            var aside = d.Cars && width > 0 ? Driveways.Offset(roads, d.Cell, d.Side, width > Driveways.Width) : 0;
            var walk = !d.Cars || width == 0;
            faces[(front - d.Side) & 3] = new(walk ? FaceKind.Walk : FaceKind.Full, middle + (walk ? 0 : aside == 0 ? Beside : -Math.Sign(aside) * Off), middle + aside);
        }
        return faces;
    }

    /// <summary>What tells two sets of faces apart; the default for none.</summary>
    public static Sides CodeOf(Face[]? faces) => faces is null ? default : new(faces[0], faces[1], faces[2], faces[3]);
}
