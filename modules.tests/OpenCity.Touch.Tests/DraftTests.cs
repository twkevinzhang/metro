using OpenCity.Sim;

namespace OpenCity.Touch.Tests;

public class DraftTests
{
    private readonly Draft _draft = new();

    private Act Drag(Int2? from, Int2? to)
    {
        _draft.DragStart(from);
        _draft.DragMove(to);
        return _draft.DragEnd();
    }

    private void AssertDraft(Int2? start, Int2? end) => Assert.Equal((start, end), (_draft.Start, _draft.End));

    [Fact]
    public void ASpanStaysAfterTheFingerLifts()
    {
        _draft.Take(Way.Span);
        Assert.Equal(Act.None, Drag(new(1, 1), new(5, 1)));
        AssertDraft(new(1, 1), new(5, 1));
        Assert.Equal(Act.Commit, _draft.Confirm(0));
    }

    [Fact]
    public void ATapOnASpanToolIsOneCell()
    {
        _draft.Take(Way.Span);
        Assert.Equal(Act.None, _draft.Tap(new(3, 4)));
        AssertDraft(new(3, 4), new(3, 4));
    }

    [Fact]
    public void ATapOffTheMapKeepsTheDraft()
    {
        _draft.Take(Way.Spot);
        _draft.Tap(new(3, 4));
        _draft.Tap(null);
        AssertDraft(null, new(3, 4));
    }

    [Fact]
    public void ANewDragReplacesTheDraft()
    {
        _draft.Take(Way.Span);
        Drag(new(1, 1), new(5, 1));
        Drag(new(2, 2), new(2, 6));
        AssertDraft(new(2, 2), new(2, 6));
    }

    [Fact]
    public void ACancelledDragBringsTheOldDraftBack()
    {
        _draft.Take(Way.Span);
        Drag(new(1, 1), new(5, 1));
        _draft.DragStart(new(2, 2));
        _draft.DragMove(new(2, 6));
        _draft.DragCancel();
        AssertDraft(new(1, 1), new(5, 1));
    }

    [Fact]
    public void ADragStartedOffTheMapWaitsForTheFirstCell()
    {
        _draft.Take(Way.Span);
        _draft.DragStart(null);
        Assert.Null(_draft.End);
        _draft.DragMove(new(3, 3));
        _draft.DragMove(new(6, 3));
        _draft.DragMove(null);
        _draft.DragEnd();
        AssertDraft(new(3, 3), new(6, 3));
    }

    [Fact]
    public void ADragWhollyOffTheMapKeepsTheOldDraft()
    {
        _draft.Take(Way.Span);
        Drag(new(1, 1), new(5, 1));
        Drag(null, null);
        AssertDraft(new(1, 1), new(5, 1));
    }

    [Fact]
    public void ASpotFollowsTheFinger()
    {
        _draft.Take(Way.Spot);
        _draft.DragStart(new(1, 1));
        AssertDraft(null, new(1, 1));
        _draft.DragMove(new(4, 4));
        AssertDraft(null, new(4, 4));
        Assert.Equal(Act.None, _draft.DragEnd());
        Assert.Equal(Act.Commit, _draft.Confirm(0));
    }

    [Fact]
    public void WithNothingLaidOutThereIsNothingToConfirm()
    {
        _draft.Take(Way.Span);
        Assert.Equal(Act.None, _draft.Confirm(0));
        _draft.Take(Way.Spot);
        Assert.Equal(Act.None, _draft.Confirm(0));
    }

    [Fact]
    public void StopsGoInAtOnce()
    {
        _draft.Take(Way.Stops);
        Assert.Equal(Act.AddStop, _draft.Tap(new(1, 1)));
        Assert.Equal(new Int2(1, 1), _draft.End);
        Assert.Equal(Act.None, _draft.Confirm(1));
        Assert.Equal(Act.FinishLine, _draft.Confirm(2));
        Assert.Equal(Act.DropStop, _draft.Cancel(2, false));
        Assert.Equal(Act.PutDown, _draft.Cancel(0, false));
    }

    [Fact]
    public void ZonesPulledOutAreLiftedWithoutConfirming()
    {
        _draft.Take(Way.Lift);
        Assert.Equal(Act.None, _draft.Tap(new(1, 1)));
        Assert.Equal(Act.LiftZones, _draft.Confirm(0));
        Assert.Equal(Act.LiftZones, Drag(new(1, 1), new(4, 4)));
        AssertDraft(new(1, 1), new(4, 4));
        _draft.Take(Way.Spot);
        AssertDraft(null, null);
    }

    [Fact]
    public void ALiftOffTheMapTakesNothing()
    {
        _draft.Take(Way.Lift);
        Assert.Equal(Act.None, Drag(null, null));
    }

    [Fact]
    public void CancelGoesOneStepBack()
    {
        _draft.Take(Way.Spot);
        _draft.Tap(new(2, 2));
        Assert.Equal(Act.None, _draft.Cancel(0, true));
        Assert.Null(_draft.End);
        Assert.Equal(Act.DropZones, _draft.Cancel(0, true));
        Assert.Equal(Act.PutDown, _draft.Cancel(0, false));
    }

    [Fact]
    public void LookAndVenueNeedNoConfirm()
    {
        _draft.Take(Way.Look);
        Assert.Equal(Act.Look, _draft.Tap(new(1, 1)));
        Assert.Equal(Act.None, _draft.Confirm(0));
        _draft.Take(Way.Venue);
        Assert.Equal(Act.PickVenue, _draft.Tap(new(1, 1)));
        Assert.Equal(Act.None, _draft.Confirm(0));
    }

    [Theory]
    [InlineData(Way.Look, true)]
    [InlineData(Way.Stops, true)]
    [InlineData(Way.Venue, true)]
    [InlineData(Way.Span, false)]
    [InlineData(Way.Spot, false)]
    [InlineData(Way.Lift, false)]
    public void WhereTapsDoItAllEveryDragMovesTheMap(Way way, bool map)
    {
        _draft.Take(way);
        _draft.DragStart(new(1, 1));
        Assert.Equal(!map, _draft.Held);
    }

    private void Drag(Grip grip, Int2 from, Int2 to)
    {
        _draft.DragStart(from, grip);
        _draft.DragMove(to);
        _draft.DragEnd();
    }

    [Fact]
    public void DraggingTheMapLeavesWhatIsLaidOut()
    {
        _draft.Take(Way.Spot);
        _draft.Tap(new(3, 4));
        Drag(Grip.Map, new(20, 20), new(25, 20));
        AssertDraft(null, new(3, 4));
        _draft.DragStart(new(20, 20), Grip.Map);
        _draft.DragCancel();
        AssertDraft(null, new(3, 4));
    }

    [Fact]
    public void ABuildingDoesNotJumpToTheFingerThatTakesIt()
    {
        _draft.Take(Way.Spot);
        _draft.Tap(new(10, 10));
        Drag(Grip.End, new(12, 11), new(15, 11));
        AssertDraft(null, new(13, 10));
    }

    [Fact]
    public void ARangeIsPulledByEitherEnd()
    {
        _draft.Take(Way.Span);
        _draft.Tap(new(10, 10));
        Drag(Grip.End, new(10, 10), new(20, 10));
        AssertDraft(new(10, 10), new(20, 10));
        Drag(Grip.End, new(21, 10), new(25, 10));
        AssertDraft(new(10, 10), new(24, 10));
        Drag(Grip.Start, new(10, 10), new(5, 10));
        AssertDraft(new(24, 10), new(5, 10));
    }

    [Fact]
    public void WhatIsHeldStaysOnTheMap()
    {
        _draft.Take(Way.Spot);
        _draft.Tap(new(1, 1));
        Drag(Grip.End, new(3, 3), new(0, 0));
        AssertDraft(null, new(0, 0));
    }
}
