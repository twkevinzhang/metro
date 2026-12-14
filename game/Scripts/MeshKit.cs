using System.Collections.Generic;
using Godot;

namespace OpenCity.Game;

/// <summary>Tiny immediate mesh builder: quads and boxes with flat normals and vertex colors.</summary>
public sealed class MeshKit
{
    public readonly List<Vector3> V = new();
    public readonly List<Vector3> N = new();
    public readonly List<Color> C = new();

    public bool IsEmpty => V.Count == 0;

    public void Clear()
    {
        V.Clear();
        N.Clear();
        C.Clear();
    }

    /// <summary>Horizontal rectangle at height y (x0..x1, z0..z1), facing up.</summary>
    public void FlatRect(float x0, float z0, float x1, float z1, float y, Color c)
    {
        if (x1 < x0) (x0, x1) = (x1, x0);
        if (z1 < z0) (z0, z1) = (z1, z0);
        Quad(new(x0, y, z0), new(x1, y, z0), new(x1, y, z1), new(x0, y, z1), Vector3.Up, c);
    }

    /// <summary>Quad a-b-c-d; winding chosen so the face points along n.</summary>
    public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n, Color col)
    {
        var face = (b - a).Cross(c - a);
        if (face.Dot(n) > 0) (b, d) = (d, b);
        V.Add(a); V.Add(b); V.Add(c);
        V.Add(a); V.Add(c); V.Add(d);
        for (var i = 0; i < 6; i++) { N.Add(n); C.Add(col); }
    }

    public void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 n, Color col)
    {
        var face = (b - a).Cross(c - a);
        if (face.Dot(n) > 0) (b, c) = (c, b);
        V.Add(a); V.Add(b); V.Add(c);
        for (var i = 0; i < 3; i++) { N.Add(n); C.Add(col); }
    }

    /// <summary>Axis-aligned box from min to max (bottom face omitted).</summary>
    public void Box(Vector3 min, Vector3 max, Color c, bool bottom = false)
    {
        var (x0, y0, z0) = (min.X, min.Y, min.Z);
        var (x1, y1, z1) = (max.X, max.Y, max.Z);
        Quad(new(x0, y1, z0), new(x1, y1, z0), new(x1, y1, z1), new(x0, y1, z1), Vector3.Up, c);
        Quad(new(x0, y0, z1), new(x1, y0, z1), new(x1, y1, z1), new(x0, y1, z1), Vector3.Back, c);
        Quad(new(x0, y0, z0), new(x1, y0, z0), new(x1, y1, z0), new(x0, y1, z0), Vector3.Forward, c);
        Quad(new(x1, y0, z0), new(x1, y0, z1), new(x1, y1, z1), new(x1, y1, z0), Vector3.Right, c);
        Quad(new(x0, y0, z0), new(x0, y0, z1), new(x0, y1, z1), new(x0, y1, z0), Vector3.Left, c);
        if (bottom) Quad(new(x0, y0, z0), new(x1, y0, z0), new(x1, y0, z1), new(x0, y0, z1), Vector3.Down, c);
    }

    /// <summary>Gable roof over x0..x1 / z0..z1 with ridge along X.</summary>
    public void GableRoof(float x0, float z0, float x1, float z1, float y, float h, Color c)
    {
        var zm = (z0 + z1) / 2;
        var top0 = new Vector3(x0, y + h, zm);
        var top1 = new Vector3(x1, y + h, zm);
        var n1 = new Vector3(0, z1 - z0, -2 * h).Normalized() * -1;
        n1 = new Vector3(0, Mathf.Abs(n1.Y), -Mathf.Abs(n1.Z));
        var n2 = new Vector3(0, n1.Y, -n1.Z);
        Quad(new(x0, y, z0), new(x1, y, z0), top1, top0, n1, c);
        Quad(new(x0, y, z1), new(x1, y, z1), top1, top0, n2, c);
        Tri(new(x0, y, z0), new(x0, y, z1), top0, Vector3.Left, c);
        Tri(new(x1, y, z0), new(x1, y, z1), top1, Vector3.Right, c);
    }

    /// <summary>Vertical prism with n sides (cylinder / cone when r1 != r0).</summary>
    public void Prism(Vector3 baseCenter, float r0, float r1, float h, int sides, Color c, bool cap = true)
    {
        for (var i = 0; i < sides; i++)
        {
            float a0 = Mathf.Tau * i / sides, a1 = Mathf.Tau * (i + 1) / sides;
            var p0 = baseCenter + new Vector3(Mathf.Cos(a0) * r0, 0, Mathf.Sin(a0) * r0);
            var p1 = baseCenter + new Vector3(Mathf.Cos(a1) * r0, 0, Mathf.Sin(a1) * r0);
            var q0 = baseCenter + new Vector3(Mathf.Cos(a0) * r1, h, Mathf.Sin(a0) * r1);
            var q1 = baseCenter + new Vector3(Mathf.Cos(a1) * r1, h, Mathf.Sin(a1) * r1);
            var am = (a0 + a1) / 2;
            var n = new Vector3(Mathf.Cos(am), (r0 - r1) / Mathf.Max(h, 0.01f), Mathf.Sin(am)).Normalized();
            if (r1 > 0.001f) Quad(p0, p1, q1, q0, n, c);
            else Tri(p0, p1, baseCenter + new Vector3(0, h, 0), n, c);
            if (cap && r1 > 0.001f) Tri(q0, q1, baseCenter + new Vector3(0, h, 0), Vector3.Up, c);
        }
    }

    public ArrayMesh ToMesh(Material? material = null, ArrayMesh? into = null)
    {
        var mesh = into ?? new ArrayMesh();
        mesh.ClearSurfaces();
        if (V.Count == 0) return mesh;
        AppendSurface(mesh, material);
        return mesh;
    }

    public void AppendSurface(ArrayMesh mesh, Material? material)
    {
        if (V.Count == 0) return;
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = V.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = N.ToArray();
        arrays[(int)Mesh.ArrayType.Color] = C.ToArray();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        if (material != null) mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, material);
    }
}
