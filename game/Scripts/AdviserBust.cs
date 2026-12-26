using System;
using System.Collections.Generic;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>Head and shoulders of each adviser, modelled like everything else in the city, with a face for every grade.</summary>
public static class AdviserBust
{
    private enum Hair { None, Short, Long, Bun, Curly, Slick }
    private enum Hat { None, HardHat, PoliceCap, FireHelmet, Straw, Cap, Kepi, Beanie }

    /// <param name="Trim">Lapels, straps, stripes: whatever sets the clothes off.</param>
    private sealed record Look(uint Skin, Hair Hair, uint HairColor, Hat Hat, uint HatColor, uint Coat, uint Trim, string[] Extras);

    private static readonly Dictionary<Adviser, Look> Looks = new()
    {
        [Adviser.Homes] = new(0xf0c5a2, Hair.Bun, 0x3a2418, Hat.None, 0, 0x34405c, 0xf4f1ea, ["glasses", "lapels", "scarf"]),
        [Adviser.Shops] = new(0xe2ab82, Hair.Short, 0x5b3a22, Hat.None, 0, 0xf2efe6, 0x2f7a5b, ["apron", "moustache"]),
        [Adviser.Industry] = new(0xc98d62, Hair.Short, 0x1e1713, Hat.HardHat, 0xf2b824, 0x3b5f8a, 0xf07a22, ["vest", "stubble"]),
        [Adviser.Roads] = new(0xeab98f, Hair.Short, 0x241a14, Hat.PoliceCap, 0xf4f4f0, 0x4f86c6, 0xd8f03a, ["vest", "whistle"]),
        [Adviser.Power] = new(0xf0c39b, Hair.Long, 0xb5622a, Hat.HardHat, 0xf4f4f0, 0xe0a21a, 0x2b2b30, ["straps", "goggles"]),
        [Adviser.Water] = new(0xd59a70, Hair.Curly, 0x2a1d16, Hat.Beanie, 0x2f7fd0, 0xe8e4da, 0x2f5fa8, ["straps", "beard"]),
        [Adviser.Sewage] = new(0xe6b48c, Hair.Short, 0x6b6a66, Hat.HardHat, 0x5f8a3a, 0x8a7a4a, 0x4c5a2e, ["straps", "lamp", "stubble"]),
        [Adviser.Garbage] = new(0x9a6240, Hair.Curly, 0x17110e, Hat.Cap, 0xf07a22, 0x3f7a42, 0xf07a22, ["vest"]),
        [Adviser.Education] = new(0xf2cba8, Hair.Long, 0x8a8680, Hat.None, 0, 0x8a4a5e, 0xf4e9d2, ["glasses", "lapels", "beads"]),
        [Adviser.Parks] = new(0xd9a075, Hair.Short, 0xd8d4cb, Hat.Straw, 0xe6c878, 0xc9553a, 0x4f7a3a, ["straps", "beard"]),
        [Adviser.Police] = new(0x8a5638, Hair.Short, 0x17110e, Hat.PoliceCap, 0x1f2c4a, 0x24365e, 0xe8c040, ["tie", "badge", "moustache"]),
        [Adviser.Fire] = new(0xedbb94, Hair.Long, 0x2b1c14, Hat.FireHelmet, 0xd0301f, 0x3a3428, 0xe6e04a, ["bands", "collar"]),
        [Adviser.Health] = new(0xf1c8a6, Hair.Bun, 0x201612, Hat.None, 0, 0x5cc0ae, 0xf4f4f0, ["stethoscope", "vneck"]),
        [Adviser.Metro] = new(0xe9bb96, Hair.Short, 0xb9b6b0, Hat.Kepi, 0x23407a, 0x23407a, 0xe8c040, ["tie", "buttons", "glasses", "moustache"]),
        [Adviser.Bus] = new(0xb47a52, Hair.Slick, 0x1a1310, Hat.None, 0, 0x9cc4ea, 0xe08a1e, ["tie", "shades"]),
        [Adviser.Parking] = new(0xdba57c, Hair.Short, 0x4a3426, Hat.Cap, 0x2d55b8, 0xe9e6dc, 0x2d55b8, ["vest", "glasses"]),
        [Adviser.Events] = new(0xf0c09a, Hair.Slick, 0xe3b23c, Hat.None, 0, 0x8c2f8a, 0xf6f2ea, ["lapels", "bowtie", "mic"]),
    };

    private static readonly Dictionary<(Adviser, AdviceGrade), Texture2D> Pictures = new();
    private static MeshKit _k = new();

    /// <summary>A picture, made the first time it is asked for.</summary>
    public static Texture2D Picture(Node host, Adviser who, AdviceGrade grade)
    {
        if (Pictures.TryGetValue((who, grade), out var done)) return done;
        var vp = new SubViewport { Size = new Vector2I(320, 360), OwnWorld3D = true, TransparentBg = true, Msaa3D = Viewport.Msaa.Msaa4X, RenderTargetUpdateMode = SubViewport.UpdateMode.Once };
        host.AddChild(vp);
        vp.AddChild(new MeshInstance3D { Mesh = Build(who, grade), Rotation = new Vector3(0, Mathf.DegToRad(16), 0) });
        var cam = new Camera3D { Fov = 21, Near = 1, Far = 60 };
        vp.AddChild(cam);
        cam.LookAtFromPosition(new Vector3(0, 3.2f, 14.6f), new Vector3(0, 2.36f, 0), Vector3.Up);
        var sun = new DirectionalLight3D { LightEnergy = 1.1f, ShadowEnabled = true, ShadowOpacity = 0.6f };
        vp.AddChild(sun);
        sun.LookAtFromPosition(new Vector3(-0.7f, 0.9f, 1.1f) * 20, Vector3.Zero, Vector3.Up);
        vp.AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.ClearColor,
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color(0.8f, 0.85f, 0.95f),
                AmbientLightEnergy = 0.7f,
                TonemapMode = Godot.Environment.ToneMapper.Filmic,
            },
        });
        return Pictures[(who, grade)] = vp.GetTexture();
    }

    private static readonly Vector3 Head = new(0, 3, 0);
    private const float Tall = 1.12f, Deep = 0.95f;

    /// <summary>A point of the face, this far out of the skin.</summary>
    private static Vector3 Face(float x, float y, float off = 0) =>
        new(x, y, Deep * Mathf.Sqrt(Mathf.Max(0, 1 - x * x - (y - Head.Y) * (y - Head.Y) / (Tall * Tall))) + off);

    /// <summary>A point of the chest, this far out of the cloth.</summary>
    private static Vector3 Chest(float x, float y, float off = 0)
    {
        var r = y < 0.6f ? Mathf.Lerp(1.5f, 1.58f, y / 0.6f) : y < 1.1f ? Mathf.Lerp(1.58f, 1.36f, (y - 0.6f) / 0.5f) : y < 1.5f ? Mathf.Lerp(1.36f, 0.86f, (y - 1.1f) / 0.4f) : 0.86f;
        return new(x, y, 0.62f * Mathf.Sqrt(Mathf.Max(0, r * r - x * x)) + off);
    }

    private static ArrayMesh Build(Adviser who, AdviceGrade grade)
    {
        _k = new MeshKit();
        var look = Looks[who];
        Color skin = Color.Color8((byte)(look.Skin >> 16), (byte)(look.Skin >> 8), (byte)look.Skin), hair = Of(look.HairColor), coat = Of(look.Coat), trim = Of(look.Trim);
        // the blood rises
        if (grade == AdviceGrade.Awful) skin = skin.Lerp(new Color(0.86f, 0.26f, 0.18f), 0.22f);
        Body(skin, coat);
        foreach (var x in look.Extras) Wear(x, coat, trim, hair);
        _k.Sphere(Head, 1, 28, 18, skin, sy: Tall, sz: Deep);
        foreach (var s in new[] { -1, 1 }) _k.Sphere(new(s * 1.0f, 2.98f, 0), 0.2f, 10, 8, skin.Darkened(0.06f), sy: 1.3f, sx: 0.6f);
        Expression(grade, skin, hair, look.Extras);
        Top(look, hair);
        foreach (var x in look.Extras) Put(x, hair, skin);
        var paint = new StandardMaterial3D { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = 0.75f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
        return _k.ToMesh(paint);
    }

    private static Color Of(uint rgb) => new(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f);
    private static readonly Color Ink = new(0.1f, 0.08f, 0.09f), White = new(0.96f, 0.96f, 0.95f), Gold = new(0.93f, 0.74f, 0.25f), Steel = new(0.72f, 0.75f, 0.8f);

    private static void Body(Color skin, Color coat)
    {
        _k.Lathe(Vector3.Zero, [(1.5f, 0), (1.58f, 0.6f), (1.36f, 1.1f), (0.86f, 1.5f), (0.4f, 1.72f)], 28, coat, capBottom: true, sz: 0.62f);
        _k.Lathe(Vector3.Zero, [(0.42f, 1.5f), (0.4f, 2.2f)], 16, skin.Darkened(0.08f));
        foreach (var s in new[] { -1, 1 })
        {
            _k.Sphere(new(s * 1.36f, 0.92f, 0), 0.46f, 14, 10, coat);
            _k.Tube(new(s * 1.42f, 0.9f, 0), new(s * 1.62f, 0, 0.05f), 0.42f, 14, coat.Darkened(0.04f), 0.4f);
        }
    }

    private static void Line(Color c, float r, params Vector3[] at)
    {
        for (var i = 1; i < at.Length; i++) _k.Tube(at[i - 1], at[i], r, 7, c);
        foreach (var p in at) _k.Sphere(p, r, 7, 5, c);
    }

    private static void Expression(AdviceGrade grade, Color skin, Color hair, string[] extras)
    {
        var brow = hair.Darkened(0.15f);
        var covered = Array.IndexOf(extras, "shades") >= 0;
        foreach (var s in new[] { -1, 1 })
        {
            // eyes: wide open, one narrowed, both glaring
            var open = grade switch { AdviceGrade.Fine => 1.15f, AdviceGrade.Trouble => s < 0 ? 1f : 0.62f, _ => 1.05f };
            if (!covered)
            {
                _k.Sphere(Face(s * 0.36f, 3.12f, -0.06f), 0.19f, 14, 10, White, sy: open, sz: 0.7f);
                _k.Sphere(Face(s * 0.36f - s * (grade == AdviceGrade.Awful ? 0.05f : 0), 3.1f, 0.05f), 0.095f, 12, 8, Ink, sy: Mathf.Min(1, open), sz: 0.6f);
                _k.Sphere(Face(s * 0.36f + 0.03f, 3.15f, 0.1f), 0.028f, 6, 5, White);
            }
            var (inner, outer) = grade switch { AdviceGrade.Fine => (3.46f, 3.44f), AdviceGrade.Trouble => s < 0 ? (3.58f, 3.62f) : (3.32f, 3.42f), _ => (3.27f, 3.55f) };
            Line(brow, 0.055f, Face(s * 0.16f, inner, 0.05f), Face(s * 0.38f, (inner + outer) / 2 + (grade == AdviceGrade.Awful ? 0.02f : 0.07f), 0.05f), Face(s * 0.58f, outer, 0.04f));
        }
        _k.Sphere(Face(0, 2.88f, 0.05f), 0.13f, 12, 8, skin.Darkened(0.07f), sy: 1.1f);
        var lip = new Color(0.55f, 0.2f, 0.18f);
        switch (grade)
        {
            case AdviceGrade.Fine:
                Line(lip, 0.04f, Face(-0.36f, 2.58f, 0.02f), Face(-0.2f, 2.46f, 0.02f), Face(0, 2.42f, 0.02f), Face(0.2f, 2.46f, 0.02f), Face(0.36f, 2.58f, 0.02f));
                break;
            case AdviceGrade.Trouble:
                Line(lip, 0.04f, Face(-0.26f, 2.42f, 0.02f), Face(0, 2.46f, 0.02f), Face(0.28f, 2.56f, 0.02f));
                break;
            default:
                _k.Sphere(Face(0, 2.4f, -0.08f), 0.26f, 16, 10, new Color(0.3f, 0.06f, 0.07f), sy: 0.72f, sx: 1.25f, sz: 0.6f);
                _k.OBox(Face(0, 2.52f, 0.04f), new(0.4f, 0.09f, 0.08f), 0, White);
                Line(lip, 0.035f, Face(-0.36f, 2.32f, 0.03f), Face(-0.22f, 2.55f, 0.03f), Face(0, 2.6f, 0.03f), Face(0.22f, 2.55f, 0.03f), Face(0.36f, 2.32f, 0.03f));
                break;
        }
    }

    private static void Top(Look look, Color hair)
    {
        void Crown(float r = 1.06f) => _k.Sphere(new(0, 3.18f, -0.13f), r, 24, 14, hair, sy: 1.1f, sz: 0.97f);
        switch (look.Hair)
        {
            case Hair.Short: Crown(1.05f); break;
            case Hair.Slick:
                Crown();
                _k.Sphere(new(0.12f, 4.05f, 0.42f), 0.62f, 16, 10, hair, sy: 0.55f, sx: 1.2f);
                break;
            case Hair.Bun:
                Crown(1.07f);
                if (look.Hat == Hat.None) _k.Sphere(new(0, 4.45f, -0.35f), 0.44f, 16, 10, hair);
                break;
            case Hair.Long:
                Crown(1.09f);
                foreach (var s in new[] { -1, 1 }) _k.Lathe(new(s * 0.88f, 0, -0.18f), [(0.2f, 1.62f), (0.36f, 1.9f), (0.36f, 2.9f), (0.2f, 3.5f)], 14, hair, capBottom: true, sx: 0.75f);
                _k.Sphere(new(0, 2.4f, -0.5f), 0.95f, 18, 10, hair, sy: 0.9f, sz: 0.6f);
                break;
            case Hair.Curly:
                Crown(1.04f);
                for (var i = 0; i < 18; i++)
                {
                    var a = i * 2.4f;
                    var h = 3.35f + i % 6 * 0.15f;
                    var r = 1.02f * Mathf.Sqrt(Mathf.Max(0.05f, 1 - (h - 3.1f) * (h - 3.1f) / 1.3f));
                    if (Mathf.Sin(a) > 0.55f && h < 3.7f) continue;
                    _k.Sphere(new(Mathf.Cos(a) * r, h, Mathf.Sin(a) * r * 0.95f - 0.1f), 0.27f, 9, 6, hair);
                }
                break;
        }
        var c = Of(look.HatColor);
        var at = new Vector3(0, 3.55f, -0.06f);
        void Visor(Color v, float y = 0.02f, float reach = 0.62f) => _k.Sphere(at + new Vector3(0, y, 0.72f), 0.82f, 18, 6, v, sy: 0.09f, sz: 1 + reach * 0.4f);
        switch (look.Hat)
        {
            case Hat.HardHat:
                _k.Lathe(at, [(1.3f, 0), (1.33f, 0.06f), (1.13f, 0.12f), (1.08f, 0.45f), (0.85f, 0.85f), (0.45f, 1.06f), (0, 1.12f)], 28, c, capBottom: true);
                _k.Beam(at + new Vector3(0, 0.98f, -0.75f), at + new Vector3(0, 1.0f, 0.75f), 0.26f, 0.32f, c.Darkened(0.08f));
                Visor(c);
                break;
            case Hat.PoliceCap:
                _k.Lathe(at, [(1.1f, 0), (1.1f, 0.34f)], 28, Ink);
                _k.Lathe(at, [(1.1f, 0.34f), (1.42f, 0.66f), (1.36f, 0.8f), (0, 0.92f)], 28, c);
                Visor(Ink);
                _k.Sphere(at + new Vector3(0, 0.44f, 1.14f), 0.19f, 10, 7, Gold, sz: 0.5f);
                break;
            case Hat.FireHelmet:
                _k.Lathe(at, [(1.5f, -0.06f), (1.52f, 0), (1.14f, 0.12f), (1.05f, 0.55f), (0.75f, 0.95f), (0, 1.16f)], 28, c, capBottom: true, sz: 1.08f);
                _k.Beam(at + new Vector3(0, 0.95f, -0.9f), at + new Vector3(0, 1.05f, 0.8f), 0.16f, 0.4f, c.Darkened(0.15f));
                _k.Sphere(at + new Vector3(0, 0.5f, 1.1f), 0.3f, 12, 8, Gold, sy: 1.25f, sz: 0.4f);
                break;
            case Hat.Straw:
                _k.Lathe(at, [(1.95f, -0.1f), (1.95f, -0.04f), (1.12f, 0.1f), (1.05f, 0.62f), (0.8f, 0.8f), (0, 0.84f)], 28, c, capBottom: true);
                _k.Lathe(at, [(1.13f, 0.1f), (1.1f, 0.32f)], 28, new Color(0.45f, 0.25f, 0.16f));
                break;
            case Hat.Cap:
                _k.Lathe(at, [(1.1f, 0), (1.1f, 0.35f), (0.85f, 0.78f), (0, 0.98f)], 28, c);
                Visor(c.Darkened(0.12f), reach: 1.1f);
                break;
            case Hat.Kepi:
                _k.Lathe(at, [(1.08f, 0), (1.08f, 0.2f)], 28, Gold);
                _k.Lathe(at, [(1.08f, 0.2f), (1.02f, 0.86f), (0.9f, 0.92f), (0, 0.92f)], 28, c);
                Visor(Ink);
                break;
            case Hat.Beanie:
                _k.Lathe(at, [(1.12f, -0.02f), (1.15f, 0.06f), (1.15f, 0.3f), (1.1f, 0.34f)], 28, c.Darkened(0.2f));
                _k.Lathe(at, [(1.09f, 0.3f), (1.0f, 0.65f), (0.6f, 1.0f), (0, 1.1f)], 28, c);
                break;
        }
    }

    /// <summary>What is worn on the body.</summary>
    private static void Wear(string what, Color coat, Color trim, Color hair)
    {
        void Both(Action<int> side) { side(-1); side(1); }
        switch (what)
        {
            case "lapels":
                _k.Tri(Chest(-0.42f, 1.6f, 0.04f), Chest(0.42f, 1.6f, 0.04f), Chest(0, 0.35f, 0.06f), Vector3.Back, trim);
                Both(s => Line(coat.Darkened(0.25f), 0.07f, Chest(s * 0.46f, 1.6f, 0.05f), Chest(s * 0.3f, 1.0f, 0.06f), Chest(0, 0.3f, 0.06f)));
                break;
            case "vneck": Both(s => Line(trim, 0.06f, Chest(s * 0.4f, 1.62f, 0.05f), Chest(0, 1.05f, 0.05f))); break;
            case "scarf":
                Line(new Color(0.85f, 0.3f, 0.35f), 0.13f, Chest(-0.36f, 1.66f, 0.08f), Chest(0, 1.5f, 0.12f), Chest(0.36f, 1.66f, 0.08f));
                break;
            case "beads":
                for (var i = -4; i <= 4; i++) _k.Sphere(Chest(i * 0.12f, 1.28f + i * i * 0.022f, 0.09f), 0.075f, 8, 6, new Color(0.9f, 0.82f, 0.5f));
                break;
            case "apron":
                for (var i = 0; i < 6; i++)
                {
                    float a = -0.75f + i * 0.25f;
                    _k.Quad(Chest(a, 0, 0.05f), Chest(a + 0.25f, 0, 0.05f), Chest(a + 0.25f, 1.05f, 0.07f), Chest(a, 1.05f, 0.07f), Vector3.Back, trim);
                }
                Both(s => Line(trim.Darkened(0.12f), 0.07f, Chest(s * 0.7f, 1.03f, 0.05f), Chest(s * 0.5f, 1.5f, 0.05f)));
                break;
            case "vest":
                Both(s =>
                {
                    for (var i = 0; i < 4; i++)
                    {
                        float a = s * (0.28f + i * 0.22f), b = s * (0.28f + (i + 1) * 0.22f);
                        _k.Quad(Chest(a, 0, 0.05f), Chest(b, 0, 0.05f), Chest(b, 1.12f, 0.06f), Chest(a, 1.12f, 0.06f), Vector3.Back, trim);
                    }
                    Line(new Color(0.88f, 0.9f, 0.88f), 0.07f, Chest(s * 0.3f, 0.5f, 0.07f), Chest(s * 0.7f, 0.5f, 0.07f), Chest(s * 1.12f, 0.5f, 0.06f));
                    Line(new Color(0.88f, 0.9f, 0.88f), 0.07f, Chest(s * 0.62f, 0, 0.08f), Chest(s * 0.62f, 1.2f, 0.08f));
                });
                break;
            case "straps":
                Both(s => Line(trim, 0.12f, Chest(s * 0.62f, 0.6f, 0.04f), Chest(s * 0.6f, 1.15f, 0.04f), Chest(s * 0.52f, 1.52f, 0.02f)));
                for (var i = 0; i < 6; i++)
                {
                    float a = -0.75f + i * 0.25f;
                    _k.Quad(Chest(a, 0, 0.06f), Chest(a + 0.25f, 0, 0.06f), Chest(a + 0.25f, 0.68f, 0.07f), Chest(a, 0.68f, 0.07f), Vector3.Back, trim);
                }
                Both(s => _k.Sphere(Chest(s * 0.62f, 0.6f, 0.17f), 0.09f, 8, 6, Gold, sz: 0.5f));
                break;
            case "tie":
                _k.Tri(Chest(-0.36f, 1.66f, 0.03f), Chest(0.36f, 1.66f, 0.03f), Chest(0, 1.2f, 0.05f), Vector3.Back, White);
                Line(coat.Luminance > 0.5f ? trim : Ink, 0.1f, Chest(0, 1.5f, 0.08f), Chest(0, 0.9f, 0.08f), Chest(0, 0.25f, 0.08f));
                break;
            case "bowtie":
                Both(s => _k.Tri(Chest(0, 1.5f, 0.16f), Chest(s * 0.42f, 1.72f, 0.2f), Chest(s * 0.42f, 1.3f, 0.2f), Vector3.Back, Ink));
                _k.Sphere(Chest(0, 1.5f, 0.17f), 0.1f, 8, 6, Ink);
                break;
            case "badge": _k.Sphere(Chest(0.72f, 0.95f, 0.05f), 0.2f, 6, 6, Gold, sz: 0.4f); break;
            case "buttons": foreach (var y in new[] { 0.3f, 0.65f, 1.0f }) Both(s => _k.Sphere(Chest(s * 0.42f, y, 0.05f), 0.09f, 8, 6, trim, sz: 0.5f)); break;
            case "bands":
                foreach (var y in new[] { 0.3f, 0.85f })
                    for (var i = 0; i < 10; i++)
                    {
                        float a = -1.25f + i * 0.25f;
                        _k.Quad(Chest(a, y - 0.1f, 0.04f), Chest(a + 0.25f, y - 0.1f, 0.04f), Chest(a + 0.25f, y + 0.1f, 0.04f), Chest(a, y + 0.1f, 0.04f), Vector3.Back, trim);
                    }
                break;
            case "collar": _k.Lathe(Vector3.Zero, [(0.66f, 1.5f), (0.62f, 2.0f)], 20, coat.Darkened(0.2f), sz: 0.85f); break;
            case "whistle":
                Line(Ink, 0.03f, Chest(-0.4f, 1.62f, 0.05f), Chest(0.05f, 0.9f, 0.1f), Chest(0.42f, 1.62f, 0.05f));
                _k.Sphere(Chest(0.05f, 0.82f, 0.14f), 0.15f, 10, 7, Steel);
                break;
            case "stethoscope":
                Line(Ink, 0.06f, Chest(-0.5f, 1.6f, 0.06f), Chest(-0.42f, 1.0f, 0.1f), Chest(0, 0.72f, 0.12f), Chest(0.42f, 1.0f, 0.1f), Chest(0.5f, 1.6f, 0.06f));
                Line(Ink, 0.06f, Chest(0, 0.72f, 0.12f), Chest(0.05f, 0.4f, 0.12f));
                _k.Sphere(Chest(0.05f, 0.34f, 0.12f), 0.16f, 12, 8, Steel, sz: 0.5f);
                break;
            case "mic":
                Line(Ink, 0.09f, new(-0.95f, 0.1f, 1.15f), new(-0.62f, 1.5f, 1.25f));
                _k.Sphere(new(-0.58f, 1.68f, 1.26f), 0.24f, 14, 10, Steel);
                break;
        }
    }

    /// <summary>What is worn on the face and the hat.</summary>
    private static void Put(string what, Color hair, Color skin)
    {
        void Ring(float x, float y, float r, Color c, float thick)
        {
            var p = new Vector3[15];
            for (var i = 0; i < p.Length; i++) p[i] = new Vector3(x + Mathf.Cos(Mathf.Tau * i / 14) * r, y + Mathf.Sin(Mathf.Tau * i / 14) * r, Face(x, y, 0.16f).Z);
            Line(c, thick, p);
        }
        switch (what)
        {
            case "glasses":
                foreach (var s in new[] { -1, 1 })
                {
                    Ring(s * 0.38f, 3.1f, 0.27f, Ink, 0.028f);
                    Line(Ink, 0.028f, new(s * 0.65f, 3.12f, Face(0.38f, 3.1f, 0.16f).Z), new(s * 1.0f, 3.1f, 0.1f));
                }
                Line(Ink, 0.028f, new(-0.12f, 3.12f, Face(0.38f, 3.1f, 0.16f).Z), new(0.12f, 3.12f, Face(0.38f, 3.1f, 0.16f).Z));
                break;
            case "shades":
                foreach (var s in new[] { -1, 1 })
                {
                    _k.Sphere(Face(s * 0.38f, 3.12f, 0.04f), 0.29f, 16, 8, Ink, sy: 0.75f, sz: 0.35f);
                    Line(Ink, 0.035f, new(s * 0.62f, 3.2f, Face(0.38f, 3.1f, 0.1f).Z), new(s * 1.0f, 3.14f, 0.1f));
                }
                Line(Ink, 0.04f, Face(-0.14f, 3.18f, 0.08f), Face(0.14f, 3.18f, 0.08f));
                break;
            case "goggles":
                foreach (var s in new[] { -1, 1 })
                {
                    _k.Sphere(new(s * 0.36f, 3.98f, 1.1f), 0.27f, 14, 8, Ink, sy: 0.8f, sz: 0.4f);
                    _k.Sphere(new(s * 0.36f, 3.98f, 1.16f), 0.2f, 14, 8, new Color(0.45f, 0.8f, 0.95f), sy: 0.8f, sz: 0.4f);
                }
                break;
            case "lamp":
                _k.Sphere(new(0, 4.02f, 1.12f), 0.26f, 14, 8, Ink, sz: 0.6f);
                _k.Sphere(new(0, 4.02f, 1.2f), 0.19f, 14, 8, new Color(1f, 0.95f, 0.65f), sz: 0.6f);
                break;
            case "moustache":
                foreach (var s in new[] { -1, 1 }) Line(hair.Darkened(0.05f), 0.095f, Face(s * 0.06f, 2.7f, 0.07f), Face(s * 0.24f, 2.68f, 0.06f), Face(s * 0.42f, 2.6f, 0.03f));
                break;
            case "beard":
                for (var i = -5; i <= 5; i++)
                {
                    var x = i * 0.17f;
                    var y = 2.12f + x * x * 0.85f;
                    _k.Sphere(Face(x * 0.96f, y + 0.02f, 0), 0.23f, 9, 6, hair);
                }
                foreach (var s in new[] { -1, 1 }) Line(hair, 0.08f, Face(s * 0.06f, 2.7f, 0.06f), Face(s * 0.42f, 2.62f, 0.03f));
                break;
            case "stubble":
                for (var i = -4; i <= 4; i++)
                {
                    var x = i * 0.18f;
                    _k.Sphere(Face(x, 2.2f + x * x * 0.7f, -0.13f), 0.2f, 9, 6, skin.Lerp(hair, 0.32f));
                }
                break;
        }
    }
}
