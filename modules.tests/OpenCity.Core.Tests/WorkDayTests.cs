namespace OpenCity.Sim.Tests;

public class WorkDayTests
{
    [Theory]
    [InlineData(10, 4, 0.4f)]
    [InlineData(0, 0, 1f)] // nobody was due, so nobody is missing
    [InlineData(2, 3, 1f)]
    public void Attendance_IsTheShareOfThoseDueWhoCame(int due, int arrived, float expected) =>
        Assert.Equal(expected, new WorkDay(due, arrived, 0, 0).Attendance);
}
