using System;
using System.Collections.Generic;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>Draws the people on the pavements via MultiMesh buffers: one model from near by, and a plainer one from afar.</summary>
public partial class PedestrianRenderer : Node3D
{
    /// <summary>By picture quality: metres from the middle of the view to the last person drawn, and how many at most.</summary>
    private static readonly (float Reach, int Most)[] Limits = [(200, 500), (300, 1000), (500, 2000)];

    /// <summary>Beyond this distance from the camera arms are thinner than a pixel.</summary>
    private const float Near = 110;
    /// <summary>With the camera farther off than this nobody is more than a speck.</summary>
    private const float TooFar = 900;
    /// <summary>People come into view over this many metres.</summary>
    private const float Fade = 40;
    /// <summary>Metres walked in two steps. Longer than in life, for time runs faster than in life too.</summary>
    private const float Stride = 3.5f;
    private const int Floats = 20;

    /// <summary>No bright red: that is for what needs attention.</summary>
    private static readonly Color[] Coats =
    [
        new(0.1f, 0.18f, 0.4f), new(0.42f, 0.13f, 0.16f), new(0.1f, 0.3f, 0.17f), new(0.7f, 0.5f, 0.18f), new(0.16f, 0.16f, 0.19f), new(0.36f, 0.2f, 0.42f),
        new(0.75f, 0.74f, 0.7f), new(0.12f, 0.4f, 0.45f), new(0.5f, 0.42f, 0.33f), new(0.55f, 0.65f, 0.75f),
    ];

    private readonly StreetLife _life = new();
    private bool _kept;
    private readonly List<WalkerView> _views = new();
    private readonly MultiMesh[] _people = new MultiMesh[2];
    private readonly float[][] _buf = [[], []];
    private readonly int[] _count = new int[2];
    private Vector3 _middle;
    private bool _paused;
    private readonly MultiMesh _carts = new() { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D };
    private readonly List<Transform3D> _pushed = [];

    public StreetLife Life => _life;
    public int Shown => _views.Count;

    public override void _Ready()
    {
        _carts.Mesh = Handcart().ToMesh(Shaders.VertexColor());
        AddChild(new MultiMeshInstance3D { Multimesh = _carts });
        for (var far = 0; far < 2; far++)
        {
            _people[far] = Multi(far == 1);
            AddChild(new MultiMeshInstance3D { Multimesh = _people[far], CastShadow = far == 0 ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off });
        }
    }

    /// <summary>A flat cart with boxes on it, pushed the way +X.</summary>
    private static MeshKit Handcart()
    {
        var k = new MeshKit();
        Color steel = new(0.3f, 0.33f, 0.36f), card = new(0.62f, 0.46f, 0.29f), tape = new(0.8f, 0.72f, 0.55f), blue = new(0.2f, 0.42f, 0.6f);
        k.Box(new(-0.75f, 0.28f, -0.45f), new(0.75f, 0.38f, 0.45f), blue, bottom: true);
        foreach (var x in new[] { -0.55f, 0.55f })
            foreach (var z in new[] { -0.4f, 0.4f }) k.Box(new(x - 0.12f, 0.02f, z - 0.05f), new(x + 0.12f, 0.28f, z + 0.05f), new(0.08f, 0.08f, 0.09f));
        foreach (var z in new[] { -0.38f, 0.38f }) k.Box(new(-0.75f, 0.38f, z - 0.03f), new(-0.69f, 1.1f, z + 0.03f), steel);
        k.Box(new(-0.76f, 1.05f, -0.41f), new(-0.68f, 1.12f, 0.41f), steel, bottom: true);
        k.Box(new(-0.6f, 0.38f, -0.4f), new(0.1f, 0.95f, 0.36f), card);
        k.Box(new(0.14f, 0.38f, -0.34f), new(0.7f, 0.8f, 0.34f), card);
        k.Box(new(-0.61f, 0.6f, -0.41f), new(0.11f, 0.66f, 0.37f), tape);
        k.Box(new(-0.5f, 0.95f, -0.25f), new(-0.02f, 1.3f, 0.22f), card);
        return k;
    }

    /// <summary>An empty crowd. A person faces +X; the colour is the coat's, the custom data is what <see cref="Dress"/> gives.</summary>
    public static MultiMesh Multi(bool far) =>
        new() { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, UseCustomData = true, Mesh = Person(far).ToMesh(Shaders.Make(Shaders.Clay(Shaders.Person))) };

    /// <summary>The coat and the height somebody always has, and what else the shader wants to know.</summary>
    public static (Color Coat, float Size, Color Custom) Dress(int look, float phase, float swing, float seen)
    {
        var pick = (uint)look * 2654435761u >> 8;
        return (Coats[pick % Coats.Length], 0.92f + pick / 16 % 16 / 15f * 0.16f, new Color(phase, swing, seen, pick / 256 % 256 / 256f));
    }

    /// <summary>The shader tells the parts of the body by where they are, see there.</summary>
    private static MeshKit Person(bool far)
    {
        var k = new MeshKit();
        var white = Colors.White;
        k.Box(new(-0.13f, 0.82f, -0.21f), new(0.13f, 1.42f, 0.21f), white);
        foreach (var side in new[] { -1, 1 })
        {
            k.Box(new(-0.09f, 0, side * 0.11f - 0.085f), new(0.09f, 0.84f, side * 0.11f + 0.085f), white);
            if (!far) k.Box(new(-0.06f, 0.78f, side * 0.28f - 0.055f), new(0.06f, 1.4f, side * 0.28f + 0.055f), white, bottom: true);
        }
        if (far) k.Box(new(-0.12f, 1.44f, -0.1f), new(0.12f, 1.72f, 0.1f), white);
        else k.Prism(new(0, 1.43f, 0), 0.115f, 0.125f, 0.3f, 6, white);
        return k;
    }

    /// <summary>Call under the sim lock.</summary>
    /// <param name="only">The trips of those to show, in their own colours on a pale map: all of them wherever they are, and nobody else.</param>
    public void Sync(SimWorld w, IReadOnlyList<VehicleView> cars, Vector3 middle, float distance, bool paused, IReadOnlySet<int>? only = null)
    {
        if (_kept != only is not null)
        {
            _kept = !_kept;
            foreach (var mm in _people) (mm.Mesh.SurfaceGetMaterial(0) as ShaderMaterial)?.SetShaderParameter("clay_keep", _kept ? 1f : 0f);
        }
        _paused = paused;
        _middle = middle;
        if (!Visible || only is null && distance > TooFar) _views.Clear();
        else
        {
            var (reach, most) = Limits[Settings.Quality];
            _life.Update(w, cars, _views, middle.X, middle.Z, reach, most, only: only);
        }
    }

    public void Draw()
    {
        var eye = GetViewport().GetCamera3D()?.GlobalPosition ?? Vector3.Zero;
        _count[0] = _count[1] = 0;
        _pushed.Clear();
        foreach (var v in _views)
        {
            float dx = v.X - eye.X, dz = v.Z - eye.Z, mx = v.X - _middle.X, mz = v.Z - _middle.Z;
            var far = dx * dx + dz * dz + eye.Y * eye.Y > Near * Near ? 1 : 0;
            var seen = Mathf.Clamp((_life.Reach - Mathf.Sqrt(mx * mx + mz * mz)) / Fade, 0, 1);
            var (coat, size, custom) = Dress(v.Look, v.Gone / Stride % 1, v.Moving && !_paused ? 1 : 0, seen);
            var o = _count[far]++ * Floats;
            if (_buf[far].Length < o + Floats) Array.Resize(ref _buf[far], Math.Max(64 * Floats, _buf[far].Length * 2));
            var buf = _buf[far];
            float s = Mathf.Sin(v.Heading) * size, c = Mathf.Cos(v.Heading) * size;
            buf[o] = c; buf[o + 1] = 0; buf[o + 2] = -s; buf[o + 3] = v.X;
            buf[o + 4] = 0; buf[o + 5] = size; buf[o + 6] = 0; buf[o + 7] = 0.08f + (v.Wet ? RoadRenderer.BridgeLift : 0) + v.Up * RoadRenderer.FootbridgeHeight;
            buf[o + 8] = s; buf[o + 9] = 0; buf[o + 10] = c; buf[o + 11] = v.Z;
            buf[o + 12] = coat.R; buf[o + 13] = coat.G; buf[o + 14] = coat.B; buf[o + 15] = 1;
            if (v.Cart) _pushed.Add(new Transform3D(new Basis(Vector3.Up, -v.Heading), new Vector3(v.X + Mathf.Cos(v.Heading) * 1.15f, buf[o + 7], v.Z + Mathf.Sin(v.Heading) * 1.15f)));
            buf[o + 16] = custom.R; buf[o + 17] = custom.G; buf[o + 18] = custom.B; buf[o + 19] = custom.A;
        }
        if (_carts.InstanceCount < _pushed.Count) _carts.InstanceCount = _pushed.Count + 16;
        for (var i = 0; i < _pushed.Count; i++) _carts.SetInstanceTransform(i, _pushed[i]);
        _carts.VisibleInstanceCount = _pushed.Count;
        for (var i = 0; i < 2; i++)
        {
            var mm = _people[i];
            if (mm.InstanceCount * Floats != _buf[i].Length) mm.InstanceCount = _buf[i].Length / Floats;
            mm.VisibleInstanceCount = _count[i];
            if (_count[i] > 0) RenderingServer.MultimeshSetBuffer(mm.GetRid(), _buf[i]);
        }
    }
}
