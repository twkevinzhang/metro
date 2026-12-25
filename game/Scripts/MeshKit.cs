using System.Collections.Generic;
using Godot;

namespace OpenCity.Game;

/// <summary>Tiny immediate mesh builder: quads and boxes with flat normals and vertex colors.</summary>
public sealed class MeshKit
{
    public readonly List<Vector3> V = new();
    public readonly List<Vector3> N = new();
    public readonly List<Color> C = new();

    /// <summary>Texture coordinates by position, for the few meshes whose shader wants any.</summary>
    public System.Func<Vector3, Vector2>? Map;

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

    // ---------- model-kit helpers (smooth shapes, oriented parts, roofs, flat shapes) ----------

    /// <summary>Index of the next vertex: pass it to <see cref="Transform"/> to move everything added since.</summary>
    public int Mark() => V.Count;

    /// <summary>Apply a rigid transform to every vertex added since <paramref name="from"/>.</summary>
    public void Transform(int from, Transform3D t)
    {
        var b = t.Basis;
        for (var i = from; i < V.Count; i++) { V[i] = t * V[i]; N[i] = (b * N[i]).Normalized(); }
    }

    /// <summary>Rotate what was added since <paramref name="from"/> about Y (degrees) and move it to <paramref name="at"/>.</summary>
    public void Place(int from, Vector3 at, float yawDeg = 0) =>
        Transform(from, new Transform3D(new Basis(Vector3.Up, Mathf.DegToRad(yawDeg)), at));

    /// <summary>Quad with a normal per corner (smooth shading); winding follows the normals.</summary>
    public void SQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 na, Vector3 nb, Vector3 nc, Vector3 nd, Color col)
    {
        var face = (b - a).Cross(c - a) + (c - a).Cross(d - a);
        if (face.Dot(na + nb + nc + nd) > 0) { (b, d) = (d, b); (nb, nd) = (nd, nb); }
        if ((b - a).LengthSquared() > 1e-10f && (c - b).LengthSquared() > 1e-10f)
        {
            V.Add(a); V.Add(b); V.Add(c); N.Add(na); N.Add(nb); N.Add(nc);
            C.Add(col); C.Add(col); C.Add(col);
        }
        if ((d - c).LengthSquared() > 1e-10f && (d - a).LengthSquared() > 1e-10f)
        {
            V.Add(a); V.Add(c); V.Add(d); N.Add(na); N.Add(nc); N.Add(nd);
            C.Add(col); C.Add(col); C.Add(col);
        }
    }

    /// <summary>Quad whose normal is taken from its corners, flipped to agree with <paramref name="toward"/>.</summary>
    public void QuadAuto(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 toward, Color col)
    {
        var n = ((b - a).Cross(c - a) + (c - a).Cross(d - a)).Normalized();
        if (n.Dot(toward) < 0) n = -n;
        if ((c - d).LengthSquared() < 1e-10f) Tri(a, b, c, n, col);
        else if ((a - b).LengthSquared() < 1e-10f) Tri(a, c, d, n, col);
        else Quad(a, b, c, d, n, col);
    }

    /// <summary>
    /// Surface of revolution about the vertical through <paramref name="c"/>: profile points (radius, height) from bottom to top.
    /// Smooth where the profile bends gently, creased where it turns sharply. <paramref name="bands"/> colours each profile segment.
    /// </summary>
    public void Lathe(Vector3 c, (float r, float y)[] p, int sides, Color col, Color[]? bands = null, bool inside = false,
        bool capTop = false, bool capBottom = false, float sx = 1, float sz = 1, float phase = 0, bool facet = false)
    {
        var segs = p.Length - 1;
        var sn = new Vector2[segs];
        for (var j = 0; j < segs; j++)
        {
            var d = new Vector2(p[j + 1].r - p[j].r, p[j + 1].y - p[j].y);
            sn[j] = d.LengthSquared() < 1e-9f ? new Vector2(1, 0) : new Vector2(d.Y, -d.X).Normalized();
        }
        Vector2 RingN(int j, int k)
        {
            if (k < 0 || k >= segs) return sn[j];
            return sn[j].Dot(sn[k]) > 0.7f ? (sn[j] + sn[k]).Normalized() : sn[j];
        }
        var sign = inside ? -1f : 1f;
        Vector3 P(float a, (float r, float y) q) => c + new Vector3(Mathf.Cos(a) * q.r * sx, q.y, Mathf.Sin(a) * q.r * sz);
        Vector3 Nn(float a, Vector2 n) => new Vector3(Mathf.Cos(a) * n.X * sz, n.Y * (sx + sz) * 0.5f, Mathf.Sin(a) * n.X * sx).Normalized() * sign;
        for (var j = 0; j < segs; j++)
        {
            var n0 = RingN(j, j - 1);
            var n1 = RingN(j, j + 1);
            var cj = bands != null && j < bands.Length ? bands[j] : col;
            for (var i = 0; i < sides; i++)
            {
                float a0 = phase + Mathf.Tau * i / sides, a1 = phase + Mathf.Tau * (i + 1) / sides;
                float m0 = facet ? (a0 + a1) / 2 : a0, m1 = facet ? (a0 + a1) / 2 : a1;
                SQuad(P(a0, p[j]), P(a1, p[j]), P(a1, p[j + 1]), P(a0, p[j + 1]), Nn(m0, n0), Nn(m1, n0), Nn(m1, n1), Nn(m0, n1), cj);
            }
        }
        if (capTop) Disc(c + new Vector3(0, p[^1].y, 0), p[^1].r, sides, bands != null ? bands[^1] : col, sx, sz, phase);
        if (capBottom)
            for (var i = 0; i < sides; i++)
            {
                float a0 = phase + Mathf.Tau * i / sides, a1 = phase + Mathf.Tau * (i + 1) / sides;
                Tri(P(a0, p[0]), P(a1, p[0]), c + new Vector3(0, p[0].y, 0), Vector3.Down, col);
            }
    }

    /// <summary>Ball (or ellipsoid with <paramref name="sy"/>) centred on <paramref name="c"/>.</summary>
    public void Sphere(Vector3 c, float r, int sides, int rings, Color col, float sy = 1, float sx = 1, float sz = 1)
    {
        var p = new (float, float)[rings + 1];
        for (var i = 0; i <= rings; i++)
        {
            var a = -Mathf.Pi / 2 + Mathf.Pi * i / rings;
            p[i] = (Mathf.Max(0, Mathf.Cos(a)) * r, Mathf.Sin(a) * r * sy);
        }
        p[0].Item1 = 0; p[rings].Item1 = 0;
        Lathe(c, p, sides, col, sx: sx, sz: sz);
    }

    /// <summary>Round bar from a to b (radius r0 at a, r1 at b), smooth shaded.</summary>
    public void Tube(Vector3 a, Vector3 b, float r0, int sides, Color col, float r1 = -1, bool caps = true)
    {
        if (r1 < 0) r1 = r0;
        var d = b - a;
        var len = d.Length();
        if (len < 1e-5f) return;
        d /= len;
        var u = Mathf.Abs(d.Y) > 0.99f ? Vector3.Right : d.Cross(Vector3.Up).Normalized();
        var w = u.Cross(d).Normalized();
        var slope = (r0 - r1) / len;
        for (var i = 0; i < sides; i++)
        {
            float a0 = Mathf.Tau * i / sides, a1 = Mathf.Tau * (i + 1) / sides;
            var e0 = u * Mathf.Cos(a0) + w * Mathf.Sin(a0);
            var e1 = u * Mathf.Cos(a1) + w * Mathf.Sin(a1);
            var n0 = (e0 + d * slope).Normalized();
            var n1 = (e1 + d * slope).Normalized();
            SQuad(a + e0 * r0, a + e1 * r0, b + e1 * r1, b + e0 * r1, n0, n1, n1, n0, col);
            if (caps)
            {
                if (r1 > 0.001f) Tri(b + e0 * r1, b + e1 * r1, b, d, col);
                if (r0 > 0.001f) Tri(a + e0 * r0, a + e1 * r0, a, -d, col);
            }
        }
    }

    /// <summary>Rectangular bar from a to b: w across (horizontal), h in the other cross direction, centred on the line.</summary>
    public void Beam(Vector3 a, Vector3 b, float w, float h, Color col)
    {
        var d = b - a;
        var len = d.Length();
        if (len < 1e-5f) return;
        d /= len;
        var side = Mathf.Abs(d.Y) > 0.999f ? Vector3.Right : d.Cross(Vector3.Up).Normalized();
        var up = side.Cross(d).Normalized();
        var s = side * (w / 2);
        var u = up * (h / 2);
        Quad(a + s + u, b + s + u, b - s + u, a - s + u, up, col);
        Quad(a + s - u, b + s - u, b - s - u, a - s - u, -up, col);
        Quad(a + s - u, b + s - u, b + s + u, a + s + u, side, col);
        Quad(a - s - u, b - s - u, b - s + u, a - s + u, -side, col);
        Quad(a - s - u, a + s - u, a + s + u, a - s + u, -d, col);
        Quad(b - s - u, b + s - u, b + s + u, b - s + u, d, col);
    }

    /// <summary>Box of the given size, turned about Y and centred on <paramref name="center"/> (its base at center.Y).</summary>
    public void OBox(Vector3 center, Vector3 size, float yawDeg, Color col)
    {
        var m = Mark();
        Box(new Vector3(-size.X / 2, 0, -size.Z / 2), new Vector3(size.X / 2, size.Y, size.Z / 2), col, bottom: true);
        Place(m, center, yawDeg);
    }

    /// <summary>Gable roof; ridge along X, or along Z when <paramref name="alongZ"/>. Gable ends may take another colour.</summary>
    public void Gable(float x0, float z0, float x1, float z1, float y, float h, Color c, bool alongZ = false, Color? ends = null)
    {
        var e = ends ?? c;
        if (!alongZ)
        {
            var zm = (z0 + z1) / 2;
            Vector3 t0 = new(x0, y + h, zm), t1 = new(x1, y + h, zm);
            QuadAuto(new(x0, y, z0), new(x1, y, z0), t1, t0, Vector3.Up, c);
            QuadAuto(new(x0, y, z1), new(x1, y, z1), t1, t0, Vector3.Up, c);
            Tri(new(x0, y, z0), new(x0, y, z1), t0, Vector3.Left, e);
            Tri(new(x1, y, z0), new(x1, y, z1), t1, Vector3.Right, e);
        }
        else
        {
            var xm = (x0 + x1) / 2;
            Vector3 t0 = new(xm, y + h, z0), t1 = new(xm, y + h, z1);
            QuadAuto(new(x0, y, z0), new(x0, y, z1), t1, t0, Vector3.Up, c);
            QuadAuto(new(x1, y, z0), new(x1, y, z1), t1, t0, Vector3.Up, c);
            Tri(new(x0, y, z0), new(x1, y, z0), t0, Vector3.Forward, e);
            Tri(new(x0, y, z1), new(x1, y, z1), t1, Vector3.Back, e);
        }
    }

    /// <summary>Hip roof: ridge along the longer side, all four faces sloping (a pyramid on a square).</summary>
    public void HipRoof(float x0, float z0, float x1, float z1, float y, float h, Color c)
    {
        float w = x1 - x0, d = z1 - z0;
        var r = Mathf.Min(w, d) / 2;
        Vector3 t0, t1;
        if (w >= d) { t0 = new(x0 + r, y + h, (z0 + z1) / 2); t1 = new(x1 - r, y + h, (z0 + z1) / 2); }
        else { t0 = new((x0 + x1) / 2, y + h, z0 + r); t1 = new((x0 + x1) / 2, y + h, z1 - r); }
        Vector3 a = new(x0, y, z0), b = new(x1, y, z0), cc = new(x1, y, z1), dd = new(x0, y, z1);
        if (w >= d)
        {
            QuadAuto(a, b, t1, t0, Vector3.Up, c);
            QuadAuto(dd, cc, t1, t0, Vector3.Up, c);
            QuadAuto(a, dd, t0, t0, Vector3.Up, c);
            QuadAuto(b, cc, t1, t1, Vector3.Up, c);
        }
        else
        {
            QuadAuto(a, dd, t1, t0, Vector3.Up, c);
            QuadAuto(b, cc, t1, t0, Vector3.Up, c);
            QuadAuto(a, b, t0, t0, Vector3.Up, c);
            QuadAuto(dd, cc, t1, t1, Vector3.Up, c);
        }
    }

    /// <summary>Barrel vault over the rectangle: an arc rising h, running along X (or Z). End walls take <paramref name="ends"/>.</summary>
    public void Vault(float x0, float z0, float x1, float z1, float y, float h, int segs, Color c, bool alongZ = false, Color? ends = null)
    {
        var e = ends ?? c;
        float span = alongZ ? x1 - x0 : z1 - z0, mid = alongZ ? (x0 + x1) / 2 : (z0 + z1) / 2;
        Vector3 At(float t, float along)
        {
            var a = Mathf.Pi * t;
            float off = -Mathf.Cos(a) * span / 2, up = Mathf.Sin(a) * h;
            return alongZ ? new Vector3(mid + off, y + up, along) : new Vector3(along, y + up, mid + off);
        }
        Vector3 Nrm(float t)
        {
            var a = Mathf.Pi * t;
            float off = -Mathf.Cos(a) * h, up = Mathf.Sin(a) * span / 2;
            return (alongZ ? new Vector3(off, up, 0) : new Vector3(0, up, off)).Normalized();
        }
        float l0 = alongZ ? z0 : x0, l1 = alongZ ? z1 : x1;
        var c0 = alongZ ? new Vector3(mid, y, l0) : new Vector3(l0, y, mid);
        var c1 = alongZ ? new Vector3(mid, y, l1) : new Vector3(l1, y, mid);
        var back = alongZ ? Vector3.Forward : Vector3.Left;
        for (var i = 0; i < segs; i++)
        {
            float t0 = i / (float)segs, t1 = (i + 1) / (float)segs;
            SQuad(At(t0, l0), At(t0, l1), At(t1, l1), At(t1, l0), Nrm(t0), Nrm(t0), Nrm(t1), Nrm(t1), c);
            Tri(At(t0, l0), At(t1, l0), c0, back, e);
            Tri(At(t0, l1), At(t1, l1), c1, -back, e);
        }
    }

    /// <summary>Flat disc (ellipse with sx/sz) facing up.</summary>
    public void Disc(Vector3 c, float r, int sides, Color col, float sx = 1, float sz = 1, float phase = 0)
    {
        for (var i = 0; i < sides; i++)
        {
            float a0 = phase + Mathf.Tau * i / sides, a1 = phase + Mathf.Tau * (i + 1) / sides;
            Tri(c + new Vector3(Mathf.Cos(a0) * r * sx, 0, Mathf.Sin(a0) * r * sz), c + new Vector3(Mathf.Cos(a1) * r * sx, 0, Mathf.Sin(a1) * r * sz), c, Vector3.Up, col);
        }
    }

    /// <summary>Disc whose colour runs from the centre to the rim (light pools, soft blobs).</summary>
    public void Fan(Vector3 c, float r, int sides, Color center, Color rim, float sx = 1, float sz = 1)
    {
        for (var i = 0; i < sides; i++)
        {
            float a0 = Mathf.Tau * i / sides, a1 = Mathf.Tau * (i + 1) / sides;
            V.Add(c); V.Add(c + new Vector3(Mathf.Cos(a1) * r * sx, 0, Mathf.Sin(a1) * r * sz)); V.Add(c + new Vector3(Mathf.Cos(a0) * r * sx, 0, Mathf.Sin(a0) * r * sz));
            N.Add(Vector3.Up); N.Add(Vector3.Up); N.Add(Vector3.Up);
            C.Add(center); C.Add(rim); C.Add(rim);
        }
    }

    /// <summary>Flat ring sector facing up, between radii r0 and r1 and angles a0..a1 (radians).</summary>
    public void Arc(Vector3 c, float r0, float r1, float a0, float a1, int segs, Color col, float sx = 1, float sz = 1)
    {
        for (var i = 0; i < segs; i++)
        {
            float b0 = Mathf.Lerp(a0, a1, i / (float)segs), b1 = Mathf.Lerp(a0, a1, (i + 1) / (float)segs);
            Vector3 d0 = new(Mathf.Cos(b0) * sx, 0, Mathf.Sin(b0) * sz), d1 = new(Mathf.Cos(b1) * sx, 0, Mathf.Sin(b1) * sz);
            if (r0 < 1e-4f) Tri(c + d0 * r1, c + d1 * r1, c, Vector3.Up, col);
            else Quad(c + d0 * r0, c + d1 * r0, c + d1 * r1, c + d0 * r1, Vector3.Up, col);
        }
    }

    /// <summary>Flat ribbon of the given width through the points (x, z) at height y, with rounded joints.</summary>
    public void Strip(Vector2[] pts, float width, float y, Color col)
    {
        for (var i = 0; i + 1 < pts.Length; i++)
        {
            Vector2 a = pts[i], b = pts[i + 1];
            var d = (b - a).Normalized();
            var s = new Vector2(-d.Y, d.X) * (width / 2);
            Quad(new(a.X + s.X, y, a.Y + s.Y), new(b.X + s.X, y, b.Y + s.Y), new(b.X - s.X, y, b.Y - s.Y), new(a.X - s.X, y, a.Y - s.Y), Vector3.Up, col);
            if (i > 0) Disc(new Vector3(a.X, y, a.Y), width / 2, 10, col);
        }
    }

    /// <summary>Flat irregular shape facing up: radius as a function of angle around the centre.</summary>
    public void Blob(Vector3 c, System.Func<float, float> radius, int sides, Color col)
    {
        for (var i = 0; i < sides; i++)
        {
            float a0 = Mathf.Tau * i / sides, a1 = Mathf.Tau * (i + 1) / sides;
            float r0 = radius(a0), r1 = radius(i + 1 == sides ? 0 : a1);
            Tri(c + new Vector3(Mathf.Cos(a0) * r0, 0, Mathf.Sin(a0) * r0), c + new Vector3(Mathf.Cos(a1) * r1, 0, Mathf.Sin(a1) * r1), c, Vector3.Up, col);
        }
    }

    public int Triangles => V.Count / 3;

    /// <summary>
    /// A copy without the loose parts too small to tell from afar. A part is the triangles that hang together by shared corners
    /// (a box, a pole, a whole lathe); how big it looks is the second longest side of the box around it, so a long thin rail counts as thin.
    /// </summary>
    public MeshKit Without(float size)
    {
        var count = V.Count / 3;
        var group = new int[count];
        for (var t = 0; t < count; t++) group[t] = t;
        int Root(int t)
        {
            while (group[t] != t) t = group[t] = group[group[t]];
            return t;
        }
        var corners = new Dictionary<Vector3I, int>();
        for (var i = 0; i < count * 3; i++)
        {
            var key = (Vector3I)(V[i] * 1000).Round();
            if (corners.TryGetValue(key, out var other)) group[Root(i / 3)] = Root(other);
            else corners[key] = i / 3;
        }
        var min = new Vector3[count];
        var max = new Vector3[count];
        for (var t = 0; t < count; t++) (min[t], max[t]) = (Vector3.Inf, -Vector3.Inf);
        for (var i = 0; i < count * 3; i++)
        {
            var r = Root(i / 3);
            (min[r], max[r]) = (min[r].Min(V[i]), max[r].Max(V[i]));
        }
        var kit = new MeshKit { Map = Map };
        for (var i = 0; i < count * 3; i++)
        {
            var r = Root(i / 3);
            var d = max[r] - min[r];
            var second = d.X + d.Y + d.Z - Mathf.Max(d.X, Mathf.Max(d.Y, d.Z)) - Mathf.Min(d.X, Mathf.Min(d.Y, d.Z));
            if (second < size) continue;
            kit.V.Add(V[i]);
            kit.N.Add(N[i]);
            kit.C.Add(C[i]);
        }
        return kit;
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
        if (Map is { } map)
        {
            var uv = new Vector2[V.Count];
            for (var i = 0; i < uv.Length; i++) uv[i] = map(V[i]);
            arrays[(int)Mesh.ArrayType.TexUV] = uv;
        }
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        if (material != null) mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, material);
    }
}
