using Xunit;

namespace OpenCity.Sim.Tests;

public class FrontierTests
{
    /// <summary>Which of two equally quick ways cars take depends on the order of equals: another one would play every saved city differently.</summary>
    [Fact]
    public void HandsOutEqualsInTheOrderOfPriorityQueue()
    {
        var rng = new Random(7);
        var ours = new Frontier();
        var theirs = new PriorityQueue<int, float>();
        for (var i = 0; i < 20_000; i++)
        {
            // few different distances, so that most have equals
            if (rng.Next(100) < 55 || theirs.Count == 0)
            {
                float dist = rng.Next(12);
                ours.Add(i, dist);
                theirs.Enqueue(i, dist);
                continue;
            }
            Assert.True(ours.TryTake(out var node, out var at));
            theirs.TryDequeue(out var expected, out var due);
            Assert.Equal((expected, due), (node, at));
        }
        while (theirs.TryDequeue(out var expected, out _))
        {
            Assert.True(ours.TryTake(out var node, out _));
            Assert.Equal(expected, node);
        }
        Assert.False(ours.TryTake(out _, out _));
    }
}
