using System;
using System.Collections.Generic;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>Draws every simulated vehicle via MultiMesh buffers: one per model, and one more for its plain twin seen from afar.</summary>
public partial class VehicleRenderer : Node3D
{
    private static readonly Color[] CarColors =
    {
        new(0.9f, 0.9f, 0.88f), new(0.62f, 0.65f, 0.69f), new(0.07f, 0.075f, 0.09f), new(0.66f, 0.06f, 0.05f),
        new(0.06f, 0.17f, 0.45f), new(0.08f, 0.36f, 0.38f), new(0.86f, 0.58f, 0.09f), new(0.26f, 0.28f, 0.31f),
        new(0.93f, 0.93f, 0.92f), new(0.36f, 0.05f, 0.13f),
    };
    private static readonly Color[] TruckColors =
    {
        new(0.78f, 0.22f, 0.05f), new(0.06f, 0.2f, 0.5f), new(0.07f, 0.36f, 0.24f), new(0.6f, 0.07f, 0.06f), new(0.82f, 0.55f, 0.08f), new(0.32f, 0.36f, 0.4f),
    };

    /// <summary>Beyond this distance from the camera the bolts and handles are smaller than a pixel.</summary>
    private const float Near = 230;

    private sealed class Fleet
    {
        public required MultiMesh Mesh;
        public float[] Buf = [];
        public int Count;
    }

    private enum Model { Sedan, Hatch, Suv, Police, Ambulance, Box, Container, Tanker, Garbage, Fire, Bus }

    private readonly Fleet[] _fleets = new Fleet[Enum.GetValues<Model>().Length * 2];

    public override void _Ready()
    {
        var paint = Shaders.Make(Shaders.Clay(Shaders.Vehicle, tone: 0.8f, tint: 0f, keep: "1.0 - COLOR.a"));
        void Add(Model m, Action build, float front)
        {
            for (var far = 0; far < 2; far++)
            {
                var mesh = VehicleModels.Build(build, far == 1, paint);
                AddBeam(mesh, front);
                _fleets[(int)m * 2 + far] = new Fleet { Mesh = NewMulti(mesh) };
            }
        }
        Add(Model.Sedan, VehicleModels.Sedan, 2.2f);
        Add(Model.Hatch, VehicleModels.Hatch, 2.2f);
        Add(Model.Suv, VehicleModels.Suv, 2.2f);
        Add(Model.Police, VehicleModels.Police, 2.2f);
        Add(Model.Ambulance, VehicleModels.Ambulance, 2.7f);
        Add(Model.Box, VehicleModels.BoxTruck, 3.3f);
        Add(Model.Container, VehicleModels.ContainerTruck, 3.3f);
        Add(Model.Tanker, VehicleModels.Tanker, 3.3f);
        Add(Model.Garbage, VehicleModels.GarbageTruck, 3.3f);
        Add(Model.Fire, VehicleModels.FireEngine, 3.3f);
        Add(Model.Bus, VehicleModels.Bus, 5.5f);
    }

    /// <summary>Headlight beam on the road ahead, drawn as an extra surface so it shares the car's instance transform.</summary>
    private static void AddBeam(ArrayMesh mesh, float front)
    {
        var plane = new PlaneMesh { Size = new Vector2(16, 6) };
        var arrays = plane.GetMeshArrays();
        var verts = (Vector3[])arrays[(int)Mesh.ArrayType.Vertex];
        for (var i = 0; i < verts.Length; i++) verts[i] += new Vector3(front + 8, 0.12f, 0);
        arrays[(int)Mesh.ArrayType.Vertex] = verts;
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, Shaders.Make(Shaders.Beam));
    }

    private MultiMesh NewMulti(Mesh mesh)
    {
        var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = mesh };
        AddChild(new MultiMeshInstance3D { Multimesh = mm, CastShadow = GeometryInstance3D.ShadowCastingSetting.On });
        return mm;
    }

    /// <summary>The kind of vehicle a domain map is about: it keeps its colour while the rest of the city goes pale.</summary>
    public byte Highlight = 255;

    /// <summary>What a vehicle looks like follows from its kind and seed, so it stays the same all the way.</summary>
    private static (Model model, Color color) Looks(in VehicleView v)
    {
        var pick = (uint)v.Seed * 2654435761u >> 8;
        switch (v.Kind)
        {
            case SimWorld.KindBus: return (Model.Bus, Palette.BusLine3D(v.Tag));
            case SimWorld.KindGarbage: return (Model.Garbage, new Color(0.1f, 0.42f, 0.14f));
            case SimWorld.KindFireEngine: return (Model.Fire, new Color(0.72f, 0.04f, 0.03f));
            case SimWorld.KindPolice: return (Model.Police, new Color(0.04f, 0.1f, 0.38f));
            case SimWorld.KindAmbulance: return (Model.Ambulance, new Color(0.94f, 0.95f, 0.95f));
            case SimWorld.KindTruck:
                return ((pick % 7) switch { < 3 => Model.Box, < 6 => Model.Container, _ => Model.Tanker }, TruckColors[pick / 7 % TruckColors.Length]);
            default:
                return ((pick % 9) switch { < 4 => Model.Sedan, < 7 => Model.Hatch, _ => Model.Suv }, CarColors[pick / 9 % CarColors.Length]);
        }
    }

    public void Draw(List<VehicleView> views)
    {
        var eye = GetViewport().GetCamera3D()?.GlobalPosition ?? Vector3.Zero;
        foreach (var f in _fleets) f.Count = 0;
        foreach (var v in views)
        {
            var (model, col) = Looks(v);
            float dx = v.X - eye.X, dz = v.Z - eye.Z;
            var fleet = _fleets[(int)model * 2 + (dx * dx + dz * dz + eye.Y * eye.Y > Near * Near ? 1 : 0)];
            var o = fleet.Count++ * 16;
            if (fleet.Buf.Length < o + 16) Array.Resize(ref fleet.Buf, Math.Max(64 * 16, fleet.Buf.Length * 2));
            var buf = fleet.Buf;
            float s = -Mathf.Sin(v.Heading), c = Mathf.Cos(v.Heading), up = Mathf.Sin(v.Pitch), on = Mathf.Cos(v.Pitch);
            buf[o + 0] = c * on; buf[o + 1] = -c * up; buf[o + 2] = s; buf[o + 3] = v.X;
            buf[o + 4] = up; buf[o + 5] = on; buf[o + 6] = 0; buf[o + 7] = v.Y;
            buf[o + 8] = -s * on; buf[o + 9] = s * up; buf[o + 10] = c; buf[o + 11] = v.Z;
            buf[o + 12] = col.R; buf[o + 13] = col.G; buf[o + 14] = col.B; buf[o + 15] = v.Kind == Highlight ? 0 : 1;
        }
        foreach (var f in _fleets)
        {
            if (f.Mesh.InstanceCount * 16 != f.Buf.Length) f.Mesh.InstanceCount = f.Buf.Length / 16;
            f.Mesh.VisibleInstanceCount = f.Count;
            if (f.Count > 0) RenderingServer.MultimeshSetBuffer(f.Mesh.GetRid(), f.Buf);
        }
    }
}
