using OpenCity.Sim;

namespace OpenCity.Sim.Tests.City;

public sealed class SaveSlotsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "opencity-slots-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    [Fact]
    public void Add_ListsNewestFirst_AndLoadsEach()
    {
        var slots = new SaveSlots(Path.Combine(_dir, "saves"));
        Assert.Empty(slots.List());
        var w = DemoCity.Create(5, size: 20);
        var t = new DateTime(2026, 12, 17, 10, 0, 0);
        var first = slots.Add(w, t);
        for (var i = 0; i < 72000; i++) w.Step();
        var second = slots.Add(w, t.AddMinutes(5), [1, 2, 3]);

        var list = slots.List();
        Assert.Equal([second.Id, first.Id], list.Select(s => s.Id));
        Assert.Equal(1, list[1].Day);
        Assert.Equal(2, list[0].Day);
        Assert.Equal(w.Budget.Money, list[0].Money);
        Assert.NotNull(list[0].Thumbnail);
        Assert.Null(list[1].Thumbnail);
        Assert.Equal(0, slots.Load(first.Id).Clock.Day);
        Assert.Equal(1, slots.Load(second.Id).Clock.Day);
    }

    [Fact]
    public void Add_TwiceInTheSameMoment_KeepsBoth()
    {
        var slots = new SaveSlots(_dir);
        var w = SimWorld.CreateNew(3);
        var t = new DateTime(2026, 12, 17, 10, 0, 0);
        slots.Add(w, t);
        slots.Add(w, t);
        Assert.Equal(2, slots.List().Select(s => s.Id).Distinct().Count());
    }

    [Fact]
    public void Delete_RemovesAllFiles()
    {
        var slots = new SaveSlots(_dir);
        var s = slots.Add(SimWorld.CreateNew(3), DateTime.Now, [1]);
        slots.Delete(s.Id);
        Assert.Empty(slots.List());
        Assert.Empty(Directory.GetFiles(_dir));
    }

    [Fact]
    public void List_SkipsSaveWithoutSummary()
    {
        var slots = new SaveSlots(_dir);
        var s = slots.Add(SimWorld.CreateNew(3), DateTime.Now);
        File.Delete(Path.Combine(_dir, s.Id + ".meta"));
        Assert.Empty(slots.List());
    }

    [Fact]
    public void Adopt_MovesOldSingleSaveIntoList()
    {
        Directory.CreateDirectory(_dir);
        var old = Path.Combine(_dir, "city.json");
        var w = DemoCity.Create(5, size: 20);
        using (var f = File.Create(old)) SaveGame.Save(w, f);
        var slots = new SaveSlots(Path.Combine(_dir, "saves"));
        slots.Adopt(old);
        Assert.False(File.Exists(old));
        var s = Assert.Single(slots.List());
        Assert.Equal(w.Population, s.Population);
        Assert.Equal(w.Roads.RoadCellCount, slots.Load(s.Id).Roads.RoadCellCount);
        slots.Adopt(old); // nothing left to adopt
        Assert.Single(slots.List());
    }

    [Fact]
    public void Adopt_LeavesUnreadableFileAlone()
    {
        Directory.CreateDirectory(_dir);
        var old = Path.Combine(_dir, "city.json");
        File.WriteAllText(old, "{\"Version\":99}");
        var slots = new SaveSlots(Path.Combine(_dir, "saves"));
        slots.Adopt(old);
        Assert.True(File.Exists(old));
        Assert.Empty(slots.List());
    }

    [Fact]
    public void OnlyTheLatestAutosaveIsKept()
    {
        var slots = new SaveSlots(_dir);
        var w = SimWorld.CreateNew(3);
        var t = new DateTime(2026, 12, 17, 10, 0, 0);
        var mine = slots.Add(w, t);
        slots.AddAuto(w, t.AddMinutes(1));
        w.Budget.Money = 4321;
        slots.AddAuto(w, t.AddMinutes(2));

        var list = slots.List();
        Assert.Equal(2, list.Count);
        Assert.Contains(list, s => s.Id == mine.Id && !s.Auto);
        var auto = Assert.Single(list, s => s.Auto);
        Assert.Equal((t.AddMinutes(2), 4321L), (auto.SavedAt, auto.Money));
        Assert.Equal(4321, slots.Load(SaveSlots.AutoId).Budget.Money);
    }

    [Fact]
    public void AnAutosaveCutShortLeavesTheLastOne()
    {
        var slots = new SaveSlots(_dir);
        var w = SimWorld.CreateNew(3);
        w.Budget.Money = 1234;
        slots.AddAuto(w, new DateTime(2026, 12, 17, 10, 0, 0));
        // killed while the next one was being written
        File.WriteAllText(slots.AutoDraft, "{\"Vers");
        Assert.Equal(1234, slots.Load(SaveSlots.AutoId).Budget.Money);
        Assert.Single(slots.List());
    }

    [Fact]
    public void TheAutosaveTakesItsPlaceByTime()
    {
        var slots = new SaveSlots(_dir);
        var w = SimWorld.CreateNew(3);
        var t = new DateTime(2026, 12, 17, 10, 0, 0);
        slots.Add(w, t);
        slots.AddAuto(w, t.AddMinutes(1));
        Assert.True(slots.List()[0].Auto);
        slots.Add(w, t.AddMinutes(2));
        Assert.True(slots.List()[1].Auto);
    }
}
