namespace OpenCity.Touch.Tests;

public class GesturesTests
{
    private readonly GestureReader _reader = new(10);
    private readonly List<Gesture> _seen = [];

    private void Down(int finger, float x, float y) => _reader.Down(finger, new(x, y), _seen);
    private void Move(int finger, float x, float y) => _reader.Move(finger, new(x, y), _seen);
    private void Up(int finger, float x, float y) => _reader.Up(finger, new(x, y), _seen);
    private GestureKind[] Kinds => _seen.Select(g => g.Kind).ToArray();

    private void AssertATapWorks()
    {
        _seen.Clear();
        Down(0, 50, 50);
        Up(0, 50, 50);
        Assert.Equal([GestureKind.Tap], Kinds);
    }

    [Fact]
    public void AStillFingerIsATap()
    {
        Down(0, 100, 100);
        Move(0, 106, 100);
        Up(0, 106, 100);
        var tap = Assert.Single(_seen);
        Assert.Equal((GestureKind.Tap, new Point(100, 100)), (tap.Kind, tap.At));
    }

    [Fact]
    public void PastTheSlopItIsADrag()
    {
        Down(0, 100, 100);
        Assert.Null(_reader.Dragging);
        Move(0, 120, 100);
        Assert.Equal(new Point(120, 100), _reader.Dragging);
        Up(0, 140, 100);
        Assert.Equal([GestureKind.DragStart, GestureKind.DragMove, GestureKind.DragEnd], Kinds);
        Assert.Equal([new Point(100, 100), new Point(120, 100), new Point(140, 100)], _seen.Select(g => g.At));
        Assert.Null(_reader.Dragging);
    }

    [Fact]
    public void ADragSaysWhereItWasBefore()
    {
        Down(0, 100, 100);
        Move(0, 120, 100);
        Move(0, 121, 105);
        Assert.Equal((new Point(120, 100), new Point(121, 105)), (_seen[^1].From, _seen[^1].At));
    }

    [Fact]
    public void ASecondFingerCancelsTheDrag()
    {
        Down(0, 100, 100);
        Move(0, 120, 100);
        _seen.Clear();
        Down(1, 200, 100);
        Assert.Equal([GestureKind.DragCancel], Kinds);
        _seen.Clear();
        Move(0, 130, 100);
        Move(1, 210, 100);
        Assert.Equal([GestureKind.View, GestureKind.View], Kinds);
    }

    [Fact]
    public void ASecondFingerBeforeTheSlopLeavesNoTap()
    {
        Down(0, 100, 100);
        Down(1, 200, 100);
        Up(1, 200, 100);
        Up(0, 100, 100);
        Assert.Empty(_seen);
    }

    [Fact]
    public void APinchZoomsByTheSpread()
    {
        Down(0, 100, 100);
        Down(1, 200, 100);
        Move(1, 300, 100);
        Assert.Equal(2, Assert.Single(_seen).Zoom, 0.001);
        Assert.Equal(0, _seen[0].Turn, 0.001);
    }

    [Fact]
    public void ATwistClockwiseTurnsTheRightWay()
    {
        Down(0, 100, 100);
        Down(1, 200, 100);
        Move(1, 100, 200);
        Assert.Equal(MathF.PI / 2, Assert.Single(_seen).Turn, 0.001);
        Assert.Equal(1, _seen[0].Zoom, 0.001);
    }

    [Fact]
    public void ATwistPastHalfATurnDoesNotJump()
    {
        Down(0, 100, 100);
        Down(1, 0, 101);
        Move(1, -20, 101);
        _seen.Clear();
        Move(1, -20, 99);
        Assert.InRange(Assert.Single(_seen).Turn, 0.01f, 0.03f);
    }

    [Fact]
    public void TwoFingersTogetherSlide()
    {
        Down(0, 100, 100);
        Down(1, 200, 100);
        Move(0, 130, 100);
        Move(1, 230, 100);
        Assert.Equal((150f, 100f), (_seen[0].From.X, _seen[0].From.Y));
        Assert.Equal((180f, 100f), (_seen[^1].At.X, _seen[^1].At.Y));
        Assert.Equal(_seen[0].At, _seen[1].From);
        Assert.Equal(1, _seen[0].Zoom * _seen[1].Zoom, 0.001);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void TwoFingersUpOrDownSideBySideTilt(int way)
    {
        Down(0, 100, 300);
        Down(1, 200, 310);
        for (var n = 1; n <= 10; n++)
        {
            Move(0, 100 + n % 2, 300 + way * 6 * n);
            Move(1, 200, 310 + way * 5 * n);
        }
        Assert.All(_seen, g => Assert.Equal(GestureKind.Tilt, g.Kind));
        Assert.Equal(way * 55, _seen.Sum(g => g.At.Y - g.From.Y), 0.01);
    }

    [Fact]
    public void WhatTwoFingersBeganTheyGoOnWith()
    {
        Down(0, 100, 300);
        Down(1, 200, 300);
        Move(0, 100, 320);
        Move(1, 200, 320);
        Move(1, 300, 320);
        Assert.All(_seen, g => Assert.Equal(GestureKind.Tilt, g.Kind));
        Up(0, 100, 320);
        Up(1, 300, 320);
        _seen.Clear();
        Down(0, 100, 300);
        Down(1, 200, 300);
        Move(1, 230, 300);
        Move(0, 100, 340);
        Move(1, 230, 340);
        Assert.All(_seen, g => Assert.Equal(GestureKind.View, g.Kind));
    }

    [Fact]
    public void FingersThatPartUpAndDownZoom()
    {
        Down(0, 100, 200);
        Down(1, 100, 300);
        Move(0, 100, 150);
        Move(1, 100, 350);
        Assert.All(_seen, g => Assert.Equal(GestureKind.View, g.Kind));
        Assert.Equal(2, _seen.Aggregate(1f, (z, g) => z * g.Zoom), 0.001);
    }

    [Fact]
    public void TwoFingersThatHardlyMoveDoNothing()
    {
        Down(0, 100, 100);
        Down(1, 200, 100);
        Move(0, 103, 104);
        Move(1, 198, 105);
        Up(0, 103, 104);
        Up(1, 198, 105);
        Assert.Empty(_seen);
        AssertATapWorks();
    }

    [Fact]
    public void TwoFingersOnOneSpotDoNotBlowUp()
    {
        Down(0, 100, 100);
        Down(1, 100, 100);
        Move(1, 140, 100);
        Assert.Equal(1, Assert.Single(_seen).Zoom);
    }

    [Fact]
    public void TheFingerLeftBehindDoesNothing()
    {
        Down(0, 100, 100);
        Down(1, 200, 100);
        Up(1, 200, 100);
        Move(0, 300, 300);
        Down(2, 20, 20);
        Move(2, 90, 90);
        Up(2, 90, 90);
        Up(0, 300, 300);
        Assert.Empty(_seen);
        AssertATapWorks();
    }

    [Fact]
    public void AThirdFingerIsIgnored()
    {
        Down(0, 100, 100);
        Down(1, 200, 100);
        Down(2, 300, 300);
        Move(2, 400, 400);
        Assert.Empty(_seen);
        Move(0, 110, 100);
        Assert.Equal([GestureKind.View], Kinds);
    }

    [Fact]
    public void UnknownFingersAreIgnored()
    {
        Move(3, 100, 100);
        Up(3, 100, 100);
        Assert.Empty(_seen);
        AssertATapWorks();
    }

    [Fact]
    public void ResetForgetsLostFingers()
    {
        Down(0, 100, 100);
        Move(0, 150, 100);
        _seen.Clear();
        _reader.Reset(_seen);
        Assert.Equal([GestureKind.DragCancel], Kinds);
        Assert.Null(_reader.Dragging);
        AssertATapWorks();
    }

    [Fact]
    public void AFingerWhoseReleaseWasLostStartsAnew()
    {
        Down(0, 100, 100);
        Move(0, 150, 100);
        _seen.Clear();
        Down(0, 50, 50);
        Up(0, 50, 50);
        Assert.Equal([GestureKind.DragCancel, GestureKind.Tap], Kinds);
    }
}
