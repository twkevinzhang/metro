namespace OpenCity.Sim.Tests.City;

public class MilestoneTests
{
    [Fact]
    public void Midnight_AddsTheDaysBalance_AndWhoGotToWork_AndASaveKeepsThem()
    {
        var w = MallTown.Create(homes: 8, factories: 4);
        var due = w.Buildings.Where(b => b is { Kind: BuildingKind.Zoned, Abandoned: false } && b.Zone != ZoneType.Residential).ToList();
        foreach (var b in due) (b!.DueToday, b.ArrivalsToday) = (10, 9);
        w.Milestones.Restore(Enumerable.Repeat(new MilestoneDay(1_000_000, 100, 90), 6), [3]);
        w.Clock.Tick = SimClock.TicksPerDay * 9L - 1;
        w.Events.Clear();
        w.Step();
        Assert.Equal(new(w.Budget.LastIncome - w.Budget.LastExpense, due.Count * 10, due.Count * 9), w.Milestones.Week[^1]);
        // nothing is said twice about the first stage
        Assert.Equal([3, 10, 10, 10], w.Milestones.Reached);
        Assert.Contains(SimEvent.Milestone, w.Events);

        var r = SimWorld.Restore(SaveGame.Capture(w)).Milestones;
        Assert.Equal(w.Milestones.Week, r.Week);
        Assert.Equal(w.Milestones.Reached, r.Reached);
    }

    [Fact]
    public void ASaveFromBefore_StartsCountingWhenItIsLoaded()
    {
        var d = SaveGame.Capture(MallTown.Create(homes: 8, factories: 4));
        (d.MilestoneWeek, d.MilestonesReached) = (null, null);
        var m = SimWorld.Restore(d).Milestones;
        Assert.Empty(m.Week);
        Assert.Equal([0, 0, 0, 0], m.Reached);
    }
}
