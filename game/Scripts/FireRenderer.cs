using System;
using System.Collections.Generic;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>Burning buildings: flames out of the windows, smoke over them, and by night their light on the street.</summary>
public partial class FireRenderer : Node3D
{
    private const int Flames = 44, Puffs = 16, Columns = 3, Lights = 6;
    /// <summary>Of its full strength, how a fire starts, and how little is left when it is put out.</summary>
    private const float Start = 0.32f, End = 0.05f;

    private sealed class Blaze
    {
        /// <summary>From where it broke out to where it gets last.</summary>
        public readonly List<Vector3> Flames = [];
        public readonly List<Vector3> Smoke = [];
        public Vector3 Heart;
        /// <summary>Off the wall it comes out of, or that wall would be all the light falls on.</summary>
        public Vector3 Lamp;
        public byte Level;
        public float Seed;
        /// <summary>When an engine got there, and how hard it burned then.</summary>
        public int? Fought;
        public float Peak, Strength, Out;
    }

    private readonly Dictionary<(Int2 Cell, int Start), Blaze> _blazes = [];
    private readonly List<(Int2, int)> _over = [];
    private readonly OmniLight3D[] _lights = new OmniLight3D[Lights];
    private MultiMesh _mFlames = null!, _mSmoke = null!;

    /// <summary>For the automated tour: how hard each fire burns.</summary>
    internal IEnumerable<float> Strengths
    {
        get
        {
            foreach (var b in _blazes.Values) yield return b.Strength;
        }
    }

    public override void _Ready()
    {
        // flames over the smoke, or a roof on fire would only smoke
        _mSmoke = Multi(Fx.FireSmoke, 0);
        _mFlames = Multi(Fx.Flame, 1);
        for (var i = 0; i < Lights; i++) AddChild(_lights[i] = new OmniLight3D { Visible = false, LightColor = new Color(1f, 0.45f, 0.12f), OmniRange = 75, OmniAttenuation = 1.1f });
    }

    private MultiMesh Multi(string shader, int priority)
    {
        var mat = Shaders.Make(shader);
        mat.RenderPriority = priority;
        var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseCustomData = true, Mesh = new QuadMesh { Size = Vector2.One, Material = mat } };
        var all = Grid.Size * Grid.CellMeters;
        // the shaders move the corners about
        AddChild(new MultiMeshInstance3D { Multimesh = mm, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, CustomAabb = new Aabb(new Vector3(-50, 0, -50), new Vector3(all + 100, 400, all + 100)) });
        return mm;
    }

    /// <summary>Follows the fires. Call under the sim lock.</summary>
    public void Sync(SimWorld w, Func<Building, Vector3> top)
    {
        if (w.Fires.Count == 0 && _blazes.Count == 0) return;
        _over.Clear();
        _over.AddRange(_blazes.Keys);
        var moved = false;
        var now = (int)w.Clock.Tick;
        foreach (var f in w.Fires)
        {
            if (w.BuildingOn(f.Cell) is not { } b) continue;
            var key = (f.Cell, f.StartTick);
            _over.Remove(key);
            if (!_blazes.TryGetValue(key, out var at) || at.Level != b.Level)
            {
                _blazes[key] = at = Lay(w, b, top(b), at);
                moved = true;
            }
            var age = (now - f.StartTick) / (float)(CivicSpecs.FireSpreadMinutes * SimClock.TicksPerGameMinute);
            if (f.Attended)
            {
                if (at.Fought is null) (at.Fought, at.Peak) = (now, Mathf.Max(at.Strength, Start));
                at.Out = Mathf.Clamp((now - at.Fought.Value) / (float)(CivicSpecs.FireFightMinutes * SimClock.TicksPerGameMinute), 0, 1);
                at.Strength = Mathf.Lerp(at.Peak, End, at.Out);
            }
            else
            {
                // the engine may have been called back
                (at.Fought, at.Out) = (null, 0);
                at.Strength = Mathf.Lerp(Start, 1, Mathf.Sqrt(Mathf.Clamp(age, 0, 1)));
            }
        }
        foreach (var key in _over) _blazes.Remove(key);
        if (moved || _over.Count > 0) Place();
        Burn();
    }

    private static Blaze Lay(SimWorld w, Building b, Vector3 roof, Blaze? was)
    {
        var at = new Blaze { Level = b.Level, Seed = BuildingRenderer.Rand(b.Seed, 77), Fought = was?.Fought, Peak = was?.Peak ?? 0, Strength = was?.Strength ?? 0 };
        var places = BuildingRenderer.Openings(w, b, 260);
        if (places.Count == 0) places.Add((BuildingRenderer.Center(b.Cell) + new Vector3(0, 3, 0), Vector3.Up));
        // it breaks out on one storey, not too low to be seen, and goes from there up and down
        var height = 0f;
        foreach (var (p, _) in places) height = Mathf.Max(height, p.Y);
        var storey = height * (0.45f + 0.3f * at.Seed);
        places.Sort((p, q) => Mathf.Abs(p.At.Y - storey).CompareTo(Mathf.Abs(q.At.Y - storey)));
        // out of every side in turn, so that it is seen from wherever the player looks
        var sides = new List<(Vector3 At, Vector3 Out)>[5];
        for (var i = 0; i < sides.Length; i++) sides[i] = [];
        foreach (var p in places) sides[p.Out.Y > 0.7f ? 4 : Mathf.Abs(p.Out.X) > Mathf.Abs(p.Out.Z) ? p.Out.X > 0 ? 0 : 1 : p.Out.Z > 0 ? 2 : 3].Add(p);
        var lamp = places[0].Out;
        for (var k = 0; k < places.Count && at.Flames.Count < Flames; k++)
            foreach (var side in sides)
            {
                if (k >= side.Count || at.Flames.Count == Flames) continue;
                var spot = side[k].At + side[k].Out * 0.3f;
                if (at.Flames.Exists(o => o.DistanceSquaredTo(spot) < 3.2f * 3.2f)) continue;
                at.Flames.Add(spot);
                // smoke starts clear of the wall
                if (at.Smoke.Count < Columns - 1) at.Smoke.Add(spot + side[k].Out * 3);
                if (at.Flames.Count == 1) lamp = side[k].Out;
            }
        at.Heart = at.Flames[0];
        at.Lamp = at.Heart + lamp * 9;
        while (at.Smoke.Count < Columns) at.Smoke.Insert(0, roof);
        return at;
    }

    private void Place()
    {
        var flames = 0;
        foreach (var b in _blazes.Values) flames += b.Flames.Count;
        _mFlames.InstanceCount = flames;
        _mSmoke.InstanceCount = _blazes.Count * Columns * Puffs;
        int f = 0, s = 0;
        foreach (var b in _blazes.Values)
        {
            foreach (var p in b.Flames) _mFlames.SetInstanceTransform(f++, new Transform3D(Basis.Identity, p));
            foreach (var p in b.Smoke)
                for (var i = 0; i < Puffs; i++) _mSmoke.SetInstanceTransform(s++, new Transform3D(Basis.Identity, p));
        }
    }

    private void Burn()
    {
        int f = 0, s = 0;
        foreach (var b in _blazes.Values)
        {
            for (var i = 0; i < b.Flames.Count; i++)
            {
                // each catches when the fire has got that far, and grows from there
                var caught = i / (float)b.Flames.Count * 0.85f;
                _mFlames.SetInstanceCustomData(f++, new Color(Mathf.SmoothStep(caught, caught + 0.4f, b.Strength + 0.06f), (b.Seed + i * 0.618f) % 1f, 0, 0));
            }
            for (var k = 0; k < Columns; k++)
            {
                var thick = Mathf.Clamp(b.Strength * 1.3f - k * 0.25f, 0, 1);
                // steam goes on rising while the last flames are put out
                thick = Mathf.Max(thick, k == 0 ? b.Out * 0.5f : 0);
                for (var i = 0; i < Puffs; i++) _mSmoke.SetInstanceCustomData(s++, new Color((i + k * 0.33f) / Puffs, (b.Seed + k * 0.37f + i * 0.11f) % 1f, thick, b.Out));
            }
        }
    }

    /// <summary>The light the nearest fires throw, brighter by night.</summary>
    /// <param name="shown">Not on a map, which is read by its colours alone.</param>
    public void Glow(bool shown, float night, Vector3 target)
    {
        Visible = shown;
        if (!shown) return;
        var near = new List<Blaze>(_blazes.Values);
        near.Sort((a, b) => a.Heart.DistanceSquaredTo(target).CompareTo(b.Heart.DistanceSquaredTo(target)));
        var time = Time.GetTicksMsec() / 1000f;
        for (var i = 0; i < Lights; i++)
        {
            var on = i < near.Count && night > 0.05f;
            _lights[i].Visible = on;
            if (!on) continue;
            var b = near[i];
            var flicker = 0.86f + 0.09f * Mathf.Sin(time * 11 + b.Seed * 40) + 0.05f * Mathf.Sin(time * 23 + b.Seed * 90);
            _lights[i].Position = b.Lamp;
            _lights[i].LightEnergy = 16f * b.Strength * night * flicker;
        }
    }
}
