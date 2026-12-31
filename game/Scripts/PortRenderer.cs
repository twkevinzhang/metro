using System;
using System.Collections.Generic;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>What moves at the airport, and the tracks that lead away from the freight station. Planes come as people do: so many of them to a plane.</summary>
public partial class PortRenderer : Node3D
{
    /// <summary>How many of those who land come by one plane.</summary>
    private const int PerPlane = 250;
    private const int Most = 6;
    private const float Beyond = 900;
    /// <summary>Game minutes: how long a plane takes from sight to its stand at most and stays there, and from there to the runway.</summary>
    private const double Stays = 37, ToRunway = 17;
    private MeshInstance3D _tracks = null!;
    private readonly MeshInstance3D[] _planes = new MeshInstance3D[Most];
    private (int Id, BuildingKind Kind, Int2 Cell, int Access) _at = (-1, default, default, -1);
    private Transform3D _place;

    internal int Flying { get; private set; }

    public override void _Ready()
    {
        AddChild(_tracks = new MeshInstance3D { Visible = false, VisibilityRangeEnd = 3_000 });
        for (var i = 0; i < Most; i++) AddChild(_planes[i] = new MeshInstance3D { Visible = false });
    }

    private static Transform3D PlaceOf(Building b) =>
        new(new Basis(Vector3.Up, CivicRenderer.Facing(b.Cell, b.Size, b.AccessCell)), CivicRenderer.Center(b.Cell, b.Size));

    /// <summary>Which cells outside the map the tracks of the freight station run over; null in a city without one.</summary>
    public static Func<int, int, bool>? TracksBeyond(SimWorld w)
    {
        if (w.LandmarkOf(2) is not { Kind: BuildingKind.FreightStation } station) return null;
        var home = PlaceOf(station).AffineInverse();
        return (x, y) => home * new Vector3((x + 0.5f) * Grid.CellMeters, 0, (y + 0.5f) * Grid.CellMeters) is { Z: < 0 } at && Math.Abs(at.X - Models.TracksMiddle) < Models.TracksWide / 2 + Grid.CellMeters / 2f;
    }

    /// <summary>Call under the sim lock.</summary>
    public void Sync(SimWorld w)
    {
        var port = w.LandmarkOf(2);
        _tracks.Visible = port?.Kind == BuildingKind.FreightStation;
        var shown = 0;
        if (port is not null && _at != (port.Id, port.Kind, port.Cell, port.AccessCell))
        {
            _at = (port.Id, port.Kind, port.Cell, port.AccessCell);
            _place = PlaceOf(port);
            if (_tracks.Visible) (_tracks.Mesh, _tracks.Transform) = (_tracks.Mesh ?? Models.TracksOut(Beyond), _place);
            else foreach (var plane in _planes) plane.Mesh ??= Models.Plane();
        }
        if (port is { Kind: BuildingKind.Airport, HasUtilities: true })
        {
            var people = Math.Max(w.Flights.LandedYesterday, w.Flights.Landed + w.Outsiders.StillToLand);
            var flights = (people + PerPlane - 1) / PerPlane;
            var now = w.Clock.Tick % SimClock.TicksPerDay / (double)SimClock.TicksPerGameMinute + SimClock.StartCalendarSeconds / 60;
            if (now >= 1440) now -= 1440;
            const int open = PortSpecs.LandsTo - PortSpecs.LandsFrom;
            for (var i = 0; i < flights && shown < Most; i++)
            {
                var apart = open / (double)flights;
                var since = now - (PortSpecs.LandsFrom + (i + 0.5) * apart);
                // it takes off half way between two that land
                var off = apart >= 90 ? 60 : 20 + apart * Math.Ceiling((Stays + ToRunway - 20) / apart);
                if (since < 0 || Where(since, off, Models.FreeStands[i % Models.FreeStands.Length]) is not { } at) continue;
                (_planes[shown].Transform, _planes[shown].Visible) = (_place * at, true);
                shown++;
            }
        }
        Flying = shown;
        for (var i = shown; i < Most; i++) _planes[i].Visible = false;
    }

    /// <summary>A moment of the way: when, where, which way the nose points and how far up, and how the speed changes on the way there (below 1 it slows down).</summary>
    private readonly record struct Key(double At, Vector3 Pos, float Yaw, float Pitch = 0, float Pace = 1);

    private static readonly List<Key> Way = [];

    /// <summary>Where a plane is so many minutes after it came in sight; null once it is gone again.</summary>
    /// <param name="off">When it starts to roll for take-off.</param>
    private static Transform3D? Where(double t, double off, float stand)
    {
        const float r = Models.Runway, x = Models.Taxiway, turn = 104;
        const float speed = 16;
        Way.Clear();
        Way.Add(new(0, new(-1_250, 120, r), 0, -4));
        Way.Add(new(10, new(-96, 0, r), 0, 3));
        Way.Add(new(17, new(turn - 8, 0, r), 0, 0, 0.55f));
        Way.Add(new(18.5, new(turn, 0, r + 9), -90));
        Way.Add(new(19.5, new(turn, 0, x - 8), -90));
        Way.Add(new(20.8, new(turn - 9, 0, x), -180));
        var at = 20.8 + (turn - 9 - stand - 9) / speed;
        Way.Add(new(at, new(stand + 9, 0, x), -180));
        Way.Add(new(at + 1.4, new(stand, 0, x + 9), -90));
        Way.Add(new(at + 5, new(stand, 0, Models.StandAt), -90, 0, 0.7f));
        // pushed back, and off along the taxiway
        var taxi = (stand - 11 + turn - 9) / speed;
        var leaves = off - 1 - 1.6 - 1 - 1.6 - taxi - 6;
        Way.Add(new(leaves, new(stand, 0, Models.StandAt), -90));
        Way.Add(new(leaves + 4, new(stand, 0, x + 8), -90));
        Way.Add(new(leaves + 6, new(stand - 11, 0, x), -180));
        Way.Add(new(leaves + 6 + taxi, new(-turn + 9, 0, x), -180));
        Way.Add(new(off - 3.6, new(-turn, 0, x - 9), -270));
        Way.Add(new(off - 2.6, new(-turn, 0, r + 9), -270));
        Way.Add(new(off - 1, new(-turn + 9, 0, r), -360));
        Way.Add(new(off, new(-turn + 9, 0, r), -360));
        Way.Add(new(off + 6, new(62, 0, r), -360, 0, 1.8f));
        Way.Add(new(off + 7.4, new(150, 9, r), -360, 13));
        Way.Add(new(off + 19, new(1_350, 230, r), -360, 11));
        for (var i = 1; i < Way.Count; i++)
        {
            var (a, b) = (Way[i - 1], Way[i]);
            if (t >= b.At) continue;
            var part = b.At > a.At ? (float)((t - a.At) / (b.At - a.At)) : 1;
            var gone = b.Pace == 1 ? part : b.Pace > 1 ? Mathf.Pow(part, b.Pace) : 1 - Mathf.Pow(1 - part, 1 / b.Pace);
            var nose = new Basis(Vector3.Up, Mathf.DegToRad(Mathf.Lerp(a.Yaw, b.Yaw, part))) * new Basis(Vector3.Back, Mathf.DegToRad(Mathf.Lerp(a.Pitch, b.Pitch, part)));
            return new(nose, a.Pos.Lerp(b.Pos, gone));
        }
        return null;
    }
}
