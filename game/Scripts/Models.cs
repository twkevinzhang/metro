using System.Collections.Generic;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>
/// Meshes of everything the player places by hand: plants, stations, schools, parks. Each is centred on its lot
/// (origin = middle of the lot at ground level) and fits inside it: a lot is Specs.Size(kind) cells of 24 m.
/// </summary>
public static class Models
{
    private static readonly Dictionary<BuildingKind, ArrayMesh> Cache = new();

    public static ArrayMesh Build(BuildingKind kind)
    {
        if (Cache.TryGetValue(kind, out var m)) return m;
        return Cache[kind] = kind switch
        {
            BuildingKind.PowerPlant => PlantMesh(),
            BuildingKind.WaterPump => PumpMesh(),
            BuildingKind.SewagePlant => SewageMesh(),
            BuildingKind.GarbageDump => DumpMesh(),
            BuildingKind.MetroStation => StationMesh(),
            _ => Placeholder(kind),
        };
    }

    /// <summary>Chimney mouths that give off smoke, in the model's own space.</summary>
    public static IReadOnlyList<Vector3> Smoke(BuildingKind kind) => kind switch
    {
        BuildingKind.PowerPlant => [new Vector3(-14, 44, 10)],
        _ => [],
    };

    private static ArrayMesh Placeholder(BuildingKind kind)
    {
        var k = new MeshKit();
        var half = Specs.Size(kind) * Grid.CellMeters / 2f - 1;
        var park = kind is BuildingKind.SmallPark or BuildingKind.LargePark;
        k.Box(new Vector3(-half, 0, -half), new Vector3(half, park ? 0.4f : 9, half), park ? new Color(0.3f, 0.55f, 0.25f) : new Color(0.8f, 0.6f, 0.45f));
        return k.ToMesh(Shaders.TexturedMaterial("concrete", 4f, 0.35f, 0.4f));
    }

    private static ArrayMesh PlantMesh()
    {
        var k = new MeshKit();
        var wall = new Color(0.72f, 0.7f, 0.66f);
        k.Box(new Vector3(-20, 0, -8), new Vector3(4, 14, 14), wall);
        k.Box(new Vector3(-18, 14, -6), new Vector3(-4, 18, 6), new Color(0.5f, 0.52f, 0.55f));
        k.Prism(new Vector3(13, 0, -9), 8, 5.5f, 30, 20, new Color(0.85f, 0.84f, 0.8f), cap: false);
        k.Prism(new Vector3(13, 0, 11), 8, 5.5f, 30, 20, new Color(0.85f, 0.84f, 0.8f), cap: false);
        k.Prism(new Vector3(-14, 18, 10), 1.2f, 1.0f, 26, 10, new Color(0.6f, 0.25f, 0.2f));
        return k.ToMesh(Shaders.TexturedMaterial("concrete", 4f, 0.35f, 0.4f));
    }

    private static ArrayMesh SewageMesh()
    {
        var k = new MeshKit();
        var concrete = new Color(0.74f, 0.73f, 0.7f);
        var water = new Color(0.42f, 0.5f, 0.36f);
        foreach (var (x, z) in new[] { (-10f, -10f), (10f, -10f), (-10f, 10f) })
        {
            k.Prism(new Vector3(x, 0, z), 8.5f, 8.5f, 2.6f, 28, concrete);
            k.Prism(new Vector3(x, 2.6f, z), 7.6f, 7.6f, 0.05f, 28, water);
            k.Box(new Vector3(x - 7.6f, 2.8f, z - 0.3f), new Vector3(x + 7.6f, 3.2f, z + 0.3f), new Color(0.45f, 0.47f, 0.5f));
        }
        k.Box(new Vector3(4, 0, 4), new Vector3(20, 7, 18), new Color(0.82f, 0.78f, 0.7f));
        k.Box(new Vector3(3.5f, 7, 3.5f), new Vector3(20.5f, 7.6f, 18.5f), new Color(0.55f, 0.42f, 0.3f));
        return k.ToMesh(Shaders.TexturedMaterial("concrete", 4f, 0.35f, 0.4f));
    }

    private static ArrayMesh DumpMesh()
    {
        var k = new MeshKit();
        var fence = new Color(0.45f, 0.5f, 0.42f);
        k.Box(new Vector3(-22, 0, -22), new Vector3(22, 2.2f, -21.4f), fence);
        k.Box(new Vector3(-22, 0, 21.4f), new Vector3(22, 2.2f, 22), fence);
        k.Box(new Vector3(-22, 0, -22), new Vector3(-21.4f, 2.2f, 22), fence);
        k.Prism(new Vector3(-6, 0, -4), 15, 4, 7, 9, new Color(0.5f, 0.46f, 0.38f));
        k.Prism(new Vector3(-9, 6.5f, -6), 3, 1, 2, 7, new Color(0.38f, 0.55f, 0.3f));
        k.Box(new Vector3(8, 0, 6), new Vector3(20, 6, 20), new Color(0.35f, 0.55f, 0.32f));
        k.Box(new Vector3(7.5f, 6, 5.5f), new Vector3(20.5f, 6.5f, 20.5f), new Color(0.82f, 0.82f, 0.78f));
        for (var i = 0; i < 4; i++)
            k.Box(new Vector3(9 + i * 2.8f, 0, 1.5f), new Vector3(11 + i * 2.8f, 2.2f, 4.5f), new Color(0.3f, 0.6f, 0.25f));
        return k.ToMesh(Shaders.TexturedMaterial("concrete", 4f, 0.35f, 0.4f));
    }

    private static ArrayMesh StationMesh()
    {
        var k = new MeshKit();
        var blue = new Color(0.25f, 0.55f, 0.95f);
        k.Box(new Vector3(-9, 0, -7), new Vector3(9, 0.6f, 7), new Color(0.75f, 0.76f, 0.78f));
        k.Box(new Vector3(-6, 0.6f, -4), new Vector3(6, 4.2f, 4), new Color(0.55f, 0.72f, 0.85f));
        k.Box(new Vector3(-8, 4.2f, -6), new Vector3(8, 5.0f, 6), blue);
        k.Box(new Vector3(7, 0.6f, 4.5f), new Vector3(8, 8, 5.5f), blue);
        k.Box(new Vector3(6.4f, 7, 3.9f), new Vector3(8.6f, 9.2f, 6.1f), new Color(0.95f, 0.95f, 1f));
        return k.ToMesh(Shaders.TexturedMaterial("concrete", 4f, 0.35f, 0.4f));
    }

    private static ArrayMesh PumpMesh()
    {
        var k = new MeshKit();
        k.Prism(new Vector3(-8, 0, -6), 9, 9, 12, 24, new Color(0.45f, 0.65f, 0.85f));
        k.Prism(new Vector3(-8, 12, -6), 9, 0.5f, 3, 24, new Color(0.35f, 0.5f, 0.65f));
        k.Box(new Vector3(4, 0, -4), new Vector3(20, 8, 18), new Color(0.8f, 0.82f, 0.84f));
        k.Prism(new Vector3(12, 8, 7), 4, 4, 3, 16, new Color(0.3f, 0.55f, 0.8f));
        return k.ToMesh(Shaders.TexturedMaterial("concrete", 4f, 0.35f, 0.4f));
    }
}
