namespace OpenCity.Sim.Tests;

public class TripOwnerTests
{
    /// <summary>Everybody who has a number of their own; those passing through share one.</summary>
    public static TheoryData<TripPurpose, int> Owners()
    {
        var data = new TheoryData<TripPurpose, int>();
        foreach (var p in Enum.GetValues<TripPurpose>())
            if (p != TripPurpose.Passing)
                foreach (var id in new[] { 0, 1, 99_999 }) data.Add(p, id);
        return data;
    }

    [Theory]
    [MemberData(nameof(Owners))]
    public void AnOwner_IsFoundAgainByNumber(TripPurpose purpose, int id)
    {
        var owner = new TripOwner(purpose, id);
        Assert.Equal(owner, TripOwner.Of(owner.Number));
    }

    [Theory]
    [InlineData(TripPurpose.Person, 7, 7)]
    [InlineData(TripPurpose.Passing, 0, -1)]
    [InlineData(TripPurpose.Passing, 5, -1)]
    [InlineData(TripPurpose.Garbage, 5, -1_005)]
    [InlineData(TripPurpose.Wholesale, 5, -200_000_005)]
    [InlineData(TripPurpose.Delivery, 5, -400_000_005)]
    [InlineData(TripPurpose.Freight, 5, -500_000_005)]
    [InlineData(TripPurpose.Patrol, 5, -600_000_005)]
    [InlineData(TripPurpose.Fire, 5, -700_000_005)]
    [InlineData(TripPurpose.Ambulance, 5, -750_000_005)]
    [InlineData(TripPurpose.Visitor, 5, -800_000_005)]
    [InlineData(TripPurpose.Bus, 5, -1_000_000_005)]
    [InlineData(TripPurpose.Party, 5, -1_500_000_005)]
    public void Numbers_AreThoseTheGatesShareTrafficOutBy(TripPurpose purpose, int id, int number) =>
        Assert.Equal(number, new TripOwner(purpose, id).Number);

    [Fact]
    public void NumbersNobodyHas_ArePassingThrough()
    {
        Assert.Equal(new TripOwner(TripPurpose.Person, 7), TripOwner.Of(7));
        foreach (var n in new[] { -1, -2, -999 }) Assert.Equal(new TripOwner(TripPurpose.Passing, 0), TripOwner.Of(n));
        Assert.Equal(TripPurpose.Garbage, TripOwner.Of(-1000).Purpose);
    }

    [Fact]
    public void ATripFails_UnlessItArrives()
    {
        foreach (var o in Enum.GetValues<TripOutcome>())
            Assert.Equal(o != TripOutcome.Arrived, new TripResult(new(TripPurpose.Person, 1), o, 0).Failed);
    }
}
