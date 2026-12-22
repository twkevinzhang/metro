namespace OpenCity.Sim.Tests;

public class RosterTests
{
    [Fact]
    public void ReusedSlot_IgnoresPreviousOwnersArrival()
    {
        var p = new Residents();
        var r = p.Add(0, -1, 400, 1000);
        var oldToken = p.Token(r);
        p.Remove(r);
        var r2 = p.Add(1, -1, 400, 1000);
        Assert.Equal(r, r2);
        Assert.False(p.TryResolve(oldToken, out _));
        Assert.True(p.TryResolve(p.Token(r2), out var back));
        Assert.Equal(r2, back);
    }

    /// <summary>Who has no car goes by the slot, so slots have to be given out in the same order every time.</summary>
    [Fact]
    public void TheSlotLeftLast_IsTakenFirst()
    {
        var p = new Residents();
        for (var i = 0; i < 5; i++) Assert.Equal(i, p.Add(0, -1, 400, 1000));
        p.Remove(1);
        p.Remove(3);
        p.Remove(3); // gone already
        Assert.Equal(3, p.AliveCount);
        Assert.Equal([3, 1, 5], new[] { p.Add(0, -1, 400, 1000), p.Add(0, -1, 400, 1000), p.Add(0, -1, 400, 1000) });
    }

    [Fact]
    public void ThreeInTen_HaveNoCar() =>
        Assert.InRange(Enumerable.Range(0, 10_000).Count(Residents.CarFree), 2_900, 3_100);

    [Fact]
    public void Save_PutsTravellersBackWhereTheySetOut()
    {
        var t = new Town();
        int home = t.AddHome(30), firm = t.AddFirm(60);
        ResidentState[] states = [ResidentState.Home, ResidentState.ToWork, ResidentState.Work, ResidentState.ToHome, ResidentState.ToShop, ResidentState.Shop, ResidentState.FromShop];
        foreach (var s in states)
        {
            var r = t.Life.Add(home, firm);
            t.People.State[r] = s;
            t.People.LastDrive[r] = 12.5f;
        }
        var saved = t.Life.Capture().ToList();
        Assert.Equal([ResidentState.Home, ResidentState.Home, ResidentState.Work, ResidentState.Work, ResidentState.Home, ResidentState.Home, ResidentState.Home], saved.Select(s => s.State));
        Assert.Equal(new Dictionary<int, int> { [firm] = 1 }, t.Life.OnTheWayToWork());

        var loaded = new Town();
        loaded.AddHome(30);
        loaded.AddFirm(60);
        foreach (var s in saved) loaded.Life.Restore(s);
        Assert.Equal(saved, loaded.Life.Capture());
        Assert.Equal((7, 7), (loaded.StaffOf(home).Occupants, loaded.StaffOf(firm).Occupants));
        // they keep their hours: the five at home set out in the morning
        loaded.CommuteDay();
        Assert.Equal(5, loaded.Told.OfType<SetsOut>().Count(s => s.To == firm));
        Assert.Equal(7, loaded.Life.Today(firm).Due);
    }
}
