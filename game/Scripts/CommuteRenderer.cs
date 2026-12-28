using System.Collections.Generic;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>The ways the people, goods or customers of the selected building go, as bands over the streets, and a bubble over everybody who is on the way to work or back right now.</summary>
public partial class CommuteRenderer : Node3D
{
    /// <summary>By <see cref="ShopMode"/>. No red: that is for what needs attention.</summary>
    public static readonly Color[] Tint = [new(0.58f, 0.26f, 0.82f), new(0.95f, 0.55f, 0.05f), new(0.1f, 0.45f, 0.95f), new(0.1f, 0.6f, 0.3f), new(0.05f, 0.68f, 0.72f)];
    /// <summary>A building at either end of the ways, by what it is, as on the toolbar; the selected one is darker.</summary>
    public static Color BuildingTint(ZoneType zone, bool selected)
    {
        var c = zone switch { ZoneType.Residential => Palette.ZoneR, ZoneType.Commercial => Palette.ZoneC, _ => Palette.ZoneI };
        return selected ? c.Darkened(0.3f) : c;
    }
    public static readonly string[] Icon = ["car", "bus", "metro", "walk", "parkRide"];
    /// <summary>The order on every legend: those on foot first, those who drive last.</summary>
    public static readonly ShopMode[] Order = [ShopMode.Walk, ShopMode.Metro, ShopMode.Bus, ShopMode.ParkRide, ShopMode.Car];
    /// <summary>The ways a band or a mark can stand for: those who park and ride are in a car, on foot or on a ride at any one time.</summary>
    private const int Kinds = 4;

    /// <summary>From how many people on a band is how many metres wide.</summary>
    private static readonly (int People, float Width)[] Widths = [(60, 8), (20, 5.5f), (5, 3.5f), (0, 2)];
    /// <summary>Metres beside the middle of the road, so that cars and buses along the same one both show.</summary>
    private static readonly float[] Aside = [-1, 1, 0, 0];
    private const float BubbleSize = 0.7f;
    /// <summary>From here on a jam gets a stripe along the band, in the colours of the traffic map.</summary>
    public const float ShownJam = 0.35f;

    private readonly MeshKit _kit = new();
    private readonly ArrayMesh _bands = new();
    private readonly MultiMesh[] _bubbles = new MultiMesh[Kinds];
    private readonly List<Vector3>[] _at = [[], [], [], []];
    private (int, int) _version = (-1, -1);

    public CommuteWatch Watch { get; } = new();
    public BuildingWatch Building { get; } = new();

    public override void _Ready()
    {
        // what a building hides shines through it faintly
        StandardMaterial3D Band(bool through) => new()
        {
            VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, AlbedoColor = new Color(1, 1, 1, through ? 0.4f : 1),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled, NoDepthTest = through, RenderPriority = through ? 1 : 2,
        };
        foreach (var through in new[] { true, false })
            AddChild(new MeshInstance3D { Mesh = _bands, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, MaterialOverride = Band(through) });
        for (var m = 0; m < Kinds; m++)
        {
            var mat = Shaders.Make(Fx.Bubble);
            mat.SetShaderParameter("tex", Icons.Bubble(Icon[m], Tint[m], true));
            mat.RenderPriority = 22;
            _bubbles[m] = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseCustomData = true, Mesh = new QuadMesh { Size = Vector2.One, Material = mat } };
            AddChild(new MultiMeshInstance3D
            {
                Multimesh = _bubbles[m], CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                CustomAabb = new Aabb(-1000, -10, -1000, Grid.Size * Grid.CellMeters + 2000, 400, Grid.Size * Grid.CellMeters + 2000),
            });
        }
    }

    /// <summary>Call under the sim lock, after both have been told whom to follow.</summary>
    public void Sync(SimWorld w, IReadOnlyList<VehicleView> cars, StreetLife life)
    {
        Visible = Watch.Centre != CommuteWatch.Nobody || Building.Centre != BuildingWatch.Nobody;
        if (_version != (Watch.Version, Building.Version))
        {
            _version = (Watch.Version, Building.Version);
            _kit.Clear();
            foreach (var s in Watch.Stretches) Band(s);
            foreach (var s in Building.Stretches) Band(s);
            _kit.ToMesh(null, _bands);
        }
        if (!Visible) return;
        Watch.Locate(w, cars, life);
        foreach (var list in _at) list.Clear();
        foreach (var m in Watch.Marks) _at[(int)m.Mode].Add(new Vector3(m.At.X, m.At.Y + (m.Kind == CommuteMarkKind.Walker ? 2.2f : 4), m.At.Z));
        for (var m = 0; m < Kinds; m++)
        {
            var mm = _bubbles[m];
            if (mm.InstanceCount < _at[m].Count) mm.InstanceCount = _at[m].Count * 2;
            mm.VisibleInstanceCount = _at[m].Count;
            for (var i = 0; i < _at[m].Count; i++)
            {
                mm.SetInstanceTransform(i, new Transform3D(Basis.Identity, _at[m][i]));
                mm.SetInstanceCustomData(i, new Color(BubbleSize, 0, 0, 0));
            }
        }
    }

    private void Band(CommuteStretch s)
    {
        var width = 0f;
        foreach (var (people, metres) in Widths)
            if (s.People >= people)
            {
                width = metres;
                break;
            }
        var mode = (int)s.Mode;
        // each a little above the last, or they would flicker where they cross
        var up = new Vector3(0, 0.35f + 0.06f * mode, 0);
        Vector3 a = new Vector3(s.A.X, s.A.Y, s.A.Z) + up, b = new Vector3(s.B.X, s.B.Y, s.B.Z) + up;
        var dir = (b - a).Normalized();
        var side = new Vector3(-dir.Z, 0, dir.X).Normalized();
        var middle = side * (Aside[mode] * (width / 2 + 0.3f));
        // a little too long, so that corners close up
        var over = dir * (Mathf.Abs(Aside[mode]) * (width / 2 + 0.3f) + (s.Mode == ShopMode.Walk ? width / 2 : 0.4f));
        side *= width / 2;
        (a, b) = (a + middle - over, b + middle + over);
        _kit.Quad(a - side, a + side, b + side, b - side, Vector3.Up, Tint[mode]);
        if (s.Jam <= ShownJam) return;
        side *= 0.55f;
        up = new Vector3(0, 0.3f, 0);
        _kit.Quad(a - side + up, a + side + up, b + side + up, b - side + up, Vector3.Up, Domains.Grade(1 - s.Jam));
    }
}

/// <summary>What the bands mean: how many come which way, how many are on the way now, how many there is no way for, and at a home how many have no work.</summary>
public partial class CommutePanel : VBoxContainer
{
    private readonly Label[] _count = new Label[ShopModes.ToWork];
    private readonly Label _underWay, _lost, _jobless;
    private readonly Control _lostRow, _joblessRow;

    public CommutePanel()
    {
        AddThemeConstantOverride("separation", 4);
        foreach (var mode in CommuteRenderer.Order)
        {
            var tint = CommuteRenderer.Tint[(int)mode];
            var row = Row(CommuteRenderer.Icon[(int)mode], tint.Lightened(0.25f), "commute." + mode, out _count[(int)mode]);
            var band = new ColorRect { MouseFilter = MouseFilterEnum.Ignore, Color = tint, CustomMinimumSize = new Vector2(22, 6), SizeFlagsVertical = SizeFlags.ShrinkCenter };
            row.AddChild(band);
            row.MoveChild(band, 0);
        }
        AddChild(new HSeparator());
        Row("clock", new Color(0.8f, 0.85f, 0.92f), "commute.now", out _underWay);
        _lostRow = Row("cross", Palette.Bad.Lightened(0.3f), "commute.lost", out _lost);
        _joblessRow = Row("people", new Color(0.8f, 0.85f, 0.92f), "commute.jobless", out _jobless);
    }

    private HBoxContainer Row(string icon, Color tint, string key, out Label value)
    {
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Stop, TooltipText = L10n.Tip(key) };
        row.AddThemeConstantOverride("separation", 8);
        AddChild(row);
        Hud.NewIcon(row, icon, 18, tint);
        var name = Hud.NewLabel(row, 14, new Color(0.8f, 0.85f, 0.92f));
        name.Text = L10n.T(key);
        name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        value = Hud.NewLabel(row, 16);
        return row;
    }

    public void Show(CommuteWatch w)
    {
        for (var m = 0; m < _count.Length; m++) _count[m].Text = w.ByMode[m].ToString();
        _underWay.Text = w.UnderWay.ToString();
        _lost.Text = w.Unreachable.ToString();
        _lostRow.Visible = w.Unreachable > 0;
        _jobless.Text = w.Jobless.ToString();
        _joblessRow.Visible = w.FromHome;
    }
}
