namespace OpenCity.Sim.Tests;

public class CarParksTests
{
    private const int Firm = 3, Mall = 4;

    private readonly CarParks _parks = new(place => place == Mall ? new(30, 20) : new(20, 20), new CarpoolSettings());

    private void Fill(int place, int cars, bool staff = true, int from = 0)
    {
        for (var i = from; i < from + cars; i++)
        {
            var car = _parks.Take(place, staff);
            Assert.True(car >= 0);
            _parks.Board(car, i);
        }
    }

    [Fact] public void ASpaceIsFree_OnlyOnceEverybodyHasLeft()
    {
        var car = _parks.Take(Firm, true);
        for (var who = 0; who < 4; who++) _parks.Board(car, who);
        Assert.Equal(Firm, _parks.PlaceOf(3));
        for (var who = 0; who < 3; who++) _parks.Leave(who);
        Assert.Equal(1, _parks.Report(Firm).Taken);
        _parks.Leave(3);
        _parks.Leave(3);
        Assert.Equal((0, -1, Firm), (_parks.Report(Firm).Taken, _parks.PlaceOf(3), _parks.UsualPlace(3)));
    }

    [Fact] public void StaffLeaveRoomForCustomers()
    {
        Fill(Mall, 20);
        Assert.Equal((false, true), (_parks.HasRoom(Mall, staff: true), _parks.HasRoom(Mall, staff: false)));
        Assert.Equal(-1, _parks.Take(Mall, staff: true));
        Fill(Mall, 10, staff: false, from: 20);
        Assert.False(_parks.HasRoom(Mall, staff: false));
    }

    [Fact] public void YesterdaysPeakCounts_NotTonight()
    {
        Fill(Firm, 20);
        for (var who = 0; who < 20; who++) _parks.Leave(who);
        _parks.Missed(Firm);
        _parks.DayEnds();
        Assert.Equal((true, false), (_parks.HasRoom(Firm, true), _parks.Expects(Firm, true)));
        Assert.Equal(new ParkingReport(20, 0, 20, 20, 1), _parks.Report(Firm));
        _parks.DayEnds();
        Assert.True(_parks.Expects(Firm, true));
    }

    [Fact] public void CustomersInTheEvening_LeaveTheStaffTheirSpaces()
    {
        Fill(Mall, 30, staff: false);
        _parks.DayEnds();
        Assert.Equal((true, false), (_parks.Expects(Mall, staff: true), _parks.Expects(Mall, staff: false)));
    }

    [Fact] public void FourPromisesTakeOneSpace()
    {
        for (var who = 0; who < 79; who++) _parks.Promise(Firm, who);
        Assert.True(_parks.Expects(Firm, true));
        _parks.Promise(Firm, 79);
        Assert.False(_parks.Expects(Firm, true));
        _parks.Promise(Mall, 0);
        for (var who = 1; who < 4; who++) _parks.Fulfil(who);
        Assert.True(_parks.Expects(Firm, true));
    }

    [Fact] public void AClosedPlaceForgetsItsCars()
    {
        Fill(Firm, 3);
        _parks.Promise(Firm, 9);
        _parks.Close(Firm);
        Assert.Equal((-1, -1, -1), (_parks.PlaceOf(0), _parks.UsualPlace(0), _parks.PromisedAt(9)));
        Assert.Equal(new ParkingReport(20, 0, 0, 0, 0), _parks.Report(Firm));
        _parks.Leave(0);
        Assert.Equal(0, _parks.Report(Firm).Taken);
    }

    [Fact] public void ACarOfThoseWhoRideOn_CountsOnce()
    {
        var (rides, walks) = (_parks.Take(Firm, true), _parks.Take(Firm, true));
        for (var who = 0; who < 3; who++) _parks.Board(rides, who, rides: who > 0);
        _parks.Board(walks, 3);
        _parks.DayEnds();
        Assert.Equal(new ParkingReport(20, 2, 2, 2, 0, RodeYesterday: 1), _parks.Report(Firm));
        _parks.DayEnds();
        Assert.Equal(0, _parks.Report(Firm).RodeYesterday);
    }
}
