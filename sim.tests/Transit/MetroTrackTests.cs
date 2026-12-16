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

    [Fact]
    public void TwoStations_AreJoinedStraight()
    {
        var hop = Line(false, A, B).Track[0];
        Assert.Equal(hop.From.Y, hop.At(0.3f).Y, 2);
        Assert.Equal(20 * Grid.CellMeters, hop.Length, 1);
    }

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

    [Fact]
    public void TheWayBack_RunsThroughTheSameTunnel()
    {
        var line = Line(false, A, B, C);
        Assert.True(Vector2.Distance(line.Track[0].At(0.25f), line.Track[3].At(0.75f)) < 0.01f);
        Assert.True(Vector2.Distance(line.Track[1].At(0.25f), line.Track[2].At(0.75f)) < 0.01f);
    }

    [Fact]
    public void ShortHopsAndTurningBack_StillJoinUp()
    {
        var line = Line(true, new(40, 40), new(43, 40), new(52, 40), new(40, 43));
        for (var i = 0; i < 4; i++)
        {
            var (hop, next) = (line.Track[i], line.Track[(i + 1) % 4]);
            Assert.True(Vector2.Distance(hop.At(1), hop.To) < 0.05f && Vector2.Distance(hop.At(0), hop.From) < 0.05f);
            Assert.True(Turn(hop.Direction(1), next.Direction(0)) < 0.02f);
            Assert.True(hop.Length < 2 * Vector2.Distance(hop.From, hop.To), $"hop {i}");
            for (var k = 0; k < 50; k++) Assert.True(Vector2.Distance(hop.At(k / 50f), hop.At((k + 1) / 50f)) < hop.Length / 50 + 0.05f);
        }
    }

    [Fact]
    public void ALineOutside_CrossesTheEdgeSquarely()
    {
        var w = SimWorld.CreateEmpty(1);
        var edge = Enumerable.Range(20, 60).Select(y => new Int2(0, y)).First(w.CanPlacePortal);
        var line = Line(false, edge, edge + new Int2(15, 15));
        Assert.True(Turn(line.Track[0].Direction(0), new Vector2(1, 0)) < 0.02f);
    }
}
