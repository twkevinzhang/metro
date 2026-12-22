using System.Numerics;
using OpenCity.Sim;

namespace OpenCity.Sim.Tests.Transit;

/// <summary>Tunnels bend gently: a line runs through its stations as one smooth curve.</summary>
public class MetroTrackTests
{
    private static readonly Int2 A = new(10, 10), B = new(30, 10), C = new(30, 30), D = new(12, 30);

    private static MetroLine Line(bool loop, params Int2[] stops)
    {
        var w = SimWorld.CreateEmpty(1);
        w.Budget.Money = 20_000_000;
        foreach (var s in stops)
            if (!w.CanPlacePortal(s)) Assert.True(w.StreetBy(s).PlaceStation(s));
        Assert.True(w.CreateMetroLine(stops, loop));
        return w.Metro.Lines[0];
    }

    private static float Turn(Vector2 a, Vector2 b) => MathF.Abs(MathF.Atan2(a.X * b.Y - a.Y * b.X, Vector2.Dot(a, b)));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARightAngle_BecomesABend_WithNoCornerAnywhere(bool loop)
    {
        var line = Line(loop, A, B, C, D);
        var rounds = loop ? 4 : 6;
        Assert.Equal(rounds, line.Track.Length);
        for (var i = 0; i < rounds; i++)
        {
            var (hop, next) = (line.Track[i], line.Track[(i + 1) % rounds]);
            Assert.True(Vector2.Distance(hop.To, next.From) < 0.01f);
            var turnsBack = !loop && i is 2 or 5 && !loop;
            if (!turnsBack) Assert.True(Turn(hop.Direction(1), next.Direction(0)) < 0.02f, $"corner after hop {i}");
            // never tighter than the radius, and straight in between: at most that of a detour
            for (var k = 0; k < 20; k++)
                Assert.True(Turn(hop.Direction(k / 20f), hop.Direction((k + 1) / 20f)) <= hop.Length / 20 / (4 * Grid.CellMeters) + 0.01f, $"hop {i} bends too hard at {k}");
            Assert.InRange(hop.Length, Vector2.Distance(hop.From, hop.To) - 0.01f, Vector2.Distance(hop.From, hop.To) * 1.12f);
        }
    }
}
