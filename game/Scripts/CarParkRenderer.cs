using System;
using System.Collections.Generic;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>
/// The cars that stand in car parks, as many as there really are, and the lots people walk to from the car park in hand or picked,
/// and the stations and bus stops they can ride on from.
/// In a garage only the bays one can see into are drawn.
/// </summary>
public partial class CarParkRenderer : Node3D
{
    /// <summary>How far off a parked car is too small to matter.</summary>
    private const float Farthest = 1100;

    private sealed class Lot
    {
        public required MultiMeshInstance3D[] Cars;
        /// <summary>By how many cars there are: how many of them are of each model.</summary>
        public required int[][] Shown;
        public int Taken = -1;
    }

    private static readonly Color[] Paints =
    [
        new(0.9f, 0.9f, 0.88f), new(0.62f, 0.65f, 0.69f), new(0.07f, 0.075f, 0.09f), new(0.66f, 0.06f, 0.05f),
        new(0.06f, 0.17f, 0.45f), new(0.08f, 0.36f, 0.38f), new(0.26f, 0.28f, 0.31f), new(0.93f, 0.93f, 0.92f),
    ];

    private readonly Dictionary<(int Id, int Cell, int Access, Sides Faces), Lot> _lots = [];
    private readonly HashSet<(int, int, int, Sides)> _gone = [];
    private Mesh[] _models = [];
    private MultiMesh _pads = null!, _rides = null!;
    private readonly List<int> _stations = [], _stops = [];
    private MultiMeshInstance3D _padsShown = null!;
    private readonly HashSet<int> _served = [];
    private (int Id, Int2 At, int Door, int City, int Bus, int Metro) _servedBy = Nothing;
    private static readonly (int, Int2, int, int, int, int) Nothing = (-1, default, -1, -1, -1, -1);

    /// <summary>The buildings people walk to from the car park in hand or picked; empty without one.</summary>
    public IReadOnlySet<int> Served => _served;
    /// <summary>Changes with <see cref="Served"/>.</summary>
    public int ServedVersion { get; private set; }
    /// <summary>Whether the lots are marked on the ground; on the map they have a colour of their own.</summary>
    public bool Marks { set => _padsShown.Visible = value; }

    public override void _Ready()
    {
        var paint = Shaders.Make(Shaders.Clay(Shaders.Vehicle, tone: 0.8f, tint: 0f));
        _models = [VehicleModels.BuildParked(VehicleModels.Sedan, paint), VehicleModels.BuildParked(VehicleModels.Hatch, paint), VehicleModels.BuildParked(VehicleModels.Suv, paint)];
        var pad = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, VertexColorUseAsAlbedo = true, Transparency = BaseMaterial3D.TransparencyEnum.Alpha };
        MultiMesh Pads() => new() { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = new BoxMesh { Size = new Vector3(1, 1, 1), Material = pad } };
        (_pads, _rides) = (Pads(), Pads());
        AddChild(new MultiMeshInstance3D { Multimesh = _rides, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        AddChild(_padsShown = new MultiMeshInstance3D { Multimesh = _pads, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    public void Invalidate()
    {
        foreach (var lot in _lots.Values) Free(lot);
        _lots.Clear();
        _servedBy = Nothing;
        _served.Clear();
        _pads.InstanceCount = _rides.InstanceCount = 0;
        ServedVersion++;
    }

    /// <param name="picked">The building that is picked, -1 for none.</param>
    /// <param name="hand">Where the car park in hand is held, and the road cell it would open onto; null without one.</param>
    public void Sync(SimWorld w, int picked, (Int2 At, int Door)? hand)
    {
        _gone.Clear();
        foreach (var key in _lots.Keys) _gone.Add(key);
        foreach (var b in w.Buildings)
        {
            if (b is null || !Specs.IsCarPark(b.Kind)) continue;
            var faces = Faces.Of(w, b);
            var key = (b.Id, Grid.Index(b.Cell), b.AccessCell, Faces.CodeOf(faces));
            if (!_gone.Remove(key)) _lots[key] = New(b, faces);
            var lot = _lots[key];
            var taken = Math.Min(w.ParkingOf(b.Id).Taken, lot.Shown.Length - 1);
            if (taken == lot.Taken) continue;
            lot.Taken = taken;
            for (var m = 0; m < _models.Length; m++) lot.Cars[m].Multimesh.VisibleInstanceCount = lot.Shown[taken][m];
        }
        foreach (var key in _gone)
        {
            Free(_lots[key]);
            _lots.Remove(key);
        }
        Mark(w, picked, hand);
    }

    private static void Free(Lot lot)
    {
        foreach (var cars in lot.Cars) cars.QueueFree();
    }

    private Lot New(Building b, Face[] faces)
    {
        var bays = Bays(b.Kind, faces);
        // everybody parks where they like: the same bays fill up first every day, but not in a row
        var random = new Random(b.Seed * 31 + 7);
        random.Shuffle(bays);
        if (b.Kind == BuildingKind.ParkingGarage) Array.Sort(bays, (x, y) => x.Floor.CompareTo(y.Floor));
        var at = new Transform3D(new Basis(Vector3.Up, CivicRenderer.Facing(b.Cell, b.Size, b.AccessCell)), CivicRenderer.Center(b.Cell, b.Size));
        var cars = new List<(Transform3D At, Color Paint)>[_models.Length];
        for (var m = 0; m < cars.Length; m++) cars[m] = [];
        var shown = new int[bays.Length + 1][];
        shown[0] = new int[_models.Length];
        for (var i = 0; i < bays.Length; i++)
        {
            var bay = bays[i];
            if (bay.Seen)
            {
                var turn = new Basis(Vector3.Up, Mathf.DegToRad((bay.In > 0 ? -90 : 90) + (random.Next(2) == 0 ? 180 : 0)));
                cars[random.Next(_models.Length)].Add((at * new Transform3D(turn, bay.At + new Vector3(random.NextSingle() * 0.3f - 0.15f, 0, random.NextSingle() * 0.5f - 0.25f)), Paints[random.Next(Paints.Length)]));
            }
            shown[i + 1] = Array.ConvertAll(cars, c => c.Count);
        }
        var nodes = new MultiMeshInstance3D[_models.Length];
        for (var m = 0; m < nodes.Length; m++)
        {
            var mesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = _models[m], InstanceCount = cars[m].Count, VisibleInstanceCount = 0 };
            for (var i = 0; i < cars[m].Count; i++)
            {
                mesh.SetInstanceTransform(i, cars[m][i].At);
                mesh.SetInstanceColor(i, cars[m][i].Paint);
            }
            AddChild(nodes[m] = new MultiMeshInstance3D { Multimesh = mesh, VisibilityRangeEnd = Farthest, CustomAabb = new Aabb(at.Origin - new Vector3(24, 1, 24), new Vector3(48, 16, 48)) });
        }
        return new() { Cars = nodes, Shown = shown };
    }

    /// <summary>A bay as it lies in the model: its middle, which way a car drives in, the floor, and whether one can see it from outside.</summary>
    private readonly record struct Bay(Vector3 At, int In, int Floor, bool Seen);

    private static Bay[] Bays(BuildingKind kind, Face[] faces)
    {
        var bays = new List<Bay>();
        var garage = kind == BuildingKind.ParkingGarage;
        var rows = garage ? Models.GarageRows : Models.CarParkRows;
        var (across, floors) = garage ? (Models.GarageBays, Models.GarageFloors) : (Models.CarParkBays, 1);
        var ways = Models.Ways(garage, faces);
        for (var floor = 0; floor < floors; floor++)
        for (var r = 0; r < rows.Length; r++)
        for (var i = 0; i < across; i++)
        {
            if (floor == 0 && Models.InTheWay(ways, (i + 0.5f - across / 2f) * Models.BayWidth, rows[r].From, rows[r].In)) continue;
            var edge = r == 0 || r == rows.Length - 1 || i == 0 || i == across - 1;
            bays.Add(new(new Vector3((i + 0.5f - across / 2f) * Models.BayWidth, Models.FloorAt(garage, floor), rows[r].From + rows[r].In * Models.BayDepth / 2), rows[r].In, floor, !garage || floor == floors - 1 || edge));
        }
        return [.. bays];
    }

    private void Mark(SimWorld w, int picked, (Int2 At, int Door)? hand)
    {
        if (hand is null && (picked < 0 || w.Buildings[picked] is not { } one || !Specs.IsCarPark(one.Kind))) picked = -1;
        var now = hand is var (at, door) ? (-2, at, door, w.CityVersion, w.Buses.StopsVersion, w.Metro.StopsVersion)
            : picked >= 0 ? (picked, default(Int2), -1, w.CityVersion, w.Buses.StopsVersion, w.Metro.StopsVersion) : Nothing;
        if (now == _servedBy) return;
        _servedBy = now;
        ServedVersion++;
        if (hand is { } held) w.ServedFrom(held.At, _served);
        else if (picked >= 0) w.ServedBy(picked, _served);
        else _served.Clear();
        _pads.InstanceCount = _served.Count;
        var i = 0;
        foreach (var id in _served) Pad(_pads, i++, w.Buildings[id]!.Cell, w.Buildings[id]!.Size, 1.4f, Domains.SpacesTone(w.SpacesShort(id)));
        _stations.Clear();
        _stops.Clear();
        if (hand is { } there) w.RidesAt(there.At, _stations, _stops);
        else if (picked >= 0) w.RidesBy(picked, _stations, _stops);
        _rides.InstanceCount = _stations.Count + _stops.Count;
        i = 0;
        foreach (var id in _stations) Pad(_rides, i++, w.Buildings[id]!.Cell, w.Buildings[id]!.Size, 1.4f, CommuteRenderer.Tint[(int)ShopMode.Metro]);
        // on the street, flat enough for the cars to be seen
        foreach (var stop in _stops) Pad(_rides, i++, Grid.FromIndex(stop), 1, 0.5f, CommuteRenderer.Tint[(int)ShopMode.Bus]);
    }

    private static void Pad(MultiMesh pads, int i, Int2 cell, int size, float height, Color tint)
    {
        var side = size * Grid.CellMeters - 1;
        pads.SetInstanceTransform(i, new Transform3D(Basis.Identity.Scaled(new Vector3(side, height, side)), CivicRenderer.Center(cell, size) + new Vector3(0, 0.05f + height / 2, 0)));
        pads.SetInstanceColor(i, tint with { A = 0.55f });
    }
}
