using System.Collections.Generic;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>Draws every simulated vehicle via MultiMesh buffers (cars and trucks).</summary>
public partial class VehicleRenderer : Node3D
{
    private static readonly Color[] CarColors =
    {
        new(0.92f, 0.92f, 0.9f), new(0.75f, 0.77f, 0.8f), new(0.12f, 0.12f, 0.14f), new(0.72f, 0.12f, 0.1f),
        new(0.15f, 0.3f, 0.62f), new(0.2f, 0.52f, 0.55f), new(0.9f, 0.72f, 0.2f), new(0.45f, 0.47f, 0.5f),
        new(0.95f, 0.95f, 0.95f), new(0.55f, 0.1f, 0.25f),
    };

    private MultiMesh _cars = null!, _trucks = null!, _buses = null!;
    private float[] _carBuf = [], _truckBuf = [], _busBuf = [];

    public override void _Ready()
    {
        var mat = Shaders.Make(Shaders.Clay(Shaders.Car, tone: 0.8f, tint: 0f, keep: "1.0 - COLOR.a"));
        var car = new MeshKit();
        car.Box(new Vector3(-2.2f, 0.28f, -0.9f), new Vector3(2.2f, 1.06f, 0.9f), Colors.White);
        car.Box(new Vector3(-1.3f, 1.06f, -0.78f), new Vector3(0.9f, 1.6f, 0.78f), Colors.White);
        var carMesh = car.ToMesh(mat);
        AddBeam(carMesh, 2.2f);
        _cars = NewMulti(carMesh);

        var truck = new MeshKit();
        truck.Box(new Vector3(1.4f, 0.35f, -1.15f), new Vector3(3.2f, 2.6f, 1.15f), Colors.White); // cab
        truck.Box(new Vector3(-4.2f, 0.45f, -1.25f), new Vector3(1.2f, 3.4f, 1.25f), new Color(0.95f, 0.95f, 0.92f));
        var truckMesh = truck.ToMesh(mat);
        AddBeam(truckMesh, 3.2f);
        _trucks = NewMulti(truckMesh);

        var bus = new MeshKit();
        bus.Box(new Vector3(-5.5f, 0.4f, -1.25f), new Vector3(5.5f, 3.1f, 1.25f), Colors.White);
        var busMesh = bus.ToMesh(Shaders.Make(Shaders.Clay(Shaders.Bus, tone: 0.8f, tint: 0f, keep: "1.0 - COLOR.a")));
        AddBeam(busMesh, 5.5f);
        _buses = NewMulti(busMesh);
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

    public void Draw(List<VehicleView> views)
    {
        int nc = 0, nt = 0, nb = 0;
        foreach (var v in views)
            if (v.Kind == SimWorld.KindBus) nb++;
            else if (v.Kind is SimWorld.KindTruck or SimWorld.KindGarbage or Domains.KindFireEngine) nt++;
            else nc++;
        Ensure(_cars, ref _carBuf, nc);
        Ensure(_trucks, ref _truckBuf, nt);
        Ensure(_buses, ref _busBuf, nb);
        int ic = 0, it = 0, ib = 0;
        foreach (var v in views)
        {
            var truck = v.Kind is SimWorld.KindTruck or SimWorld.KindGarbage or Domains.KindFireEngine;
            var bus = v.Kind == SimWorld.KindBus;
            var buf = bus ? _busBuf : truck ? _truckBuf : _carBuf;
            var o = (bus ? ib++ : truck ? it++ : ic++) * 16;
            float s = -Mathf.Sin(v.Heading), c = Mathf.Cos(v.Heading);
            buf[o + 0] = c; buf[o + 1] = 0; buf[o + 2] = s; buf[o + 3] = v.X;
            buf[o + 4] = 0; buf[o + 5] = 1; buf[o + 6] = 0; buf[o + 7] = 0;
            buf[o + 8] = -s; buf[o + 9] = 0; buf[o + 10] = c; buf[o + 11] = v.Z;
            var col = v.Kind == SimWorld.KindGarbage ? new Color(0.3f, 0.6f, 0.25f) : truck ? TruckColor(v.Seed) : CarColors[(v.Seed * 7919 & 0x7fffffff) % CarColors.Length];
            if (v.Kind == SimWorld.KindCommuter) col = col.Lerp(new Color(0.85f, 0.85f, 0.88f), 0.3f);
            if (bus) col = Palette.BusLine3D(v.Tag);
            if (v.Kind == Domains.KindPolice) col = new Color(0.12f, 0.25f, 0.8f);
            if (v.Kind == Domains.KindFireEngine) col = new Color(0.85f, 0.1f, 0.08f);
            if (v.Kind == Domains.KindAmbulance) col = new Color(0.96f, 0.97f, 0.98f);
            buf[o + 12] = col.R; buf[o + 13] = col.G; buf[o + 14] = col.B; buf[o + 15] = v.Kind == Highlight ? 0 : 1;
        }
        Commit(_cars, _carBuf, nc);
        Commit(_trucks, _truckBuf, nt);
        Commit(_buses, _busBuf, nb);
    }

    private static Color TruckColor(int seed) => (seed % 3) switch
    {
        0 => new Color(0.85f, 0.35f, 0.12f),
        1 => new Color(0.2f, 0.4f, 0.7f),
        _ => new Color(0.95f, 0.95f, 0.95f),
    };

    private static void Ensure(MultiMesh mm, ref float[] buf, int n)
    {
        if (mm.InstanceCount >= n && buf.Length == mm.InstanceCount * 16) return;
        var cap = Mathf.Max(256, Mathf.NearestPo2(n));
        mm.InstanceCount = cap;
        buf = new float[cap * 16];
    }

    private static void Commit(MultiMesh mm, float[] buf, int n)
    {
        mm.VisibleInstanceCount = n;
        if (n > 0) RenderingServer.MultimeshSetBuffer(mm.GetRid(), buf);
    }
}
