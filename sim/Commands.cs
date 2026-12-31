namespace OpenCity.Sim;

public interface ISimCommand
{
    void Apply(SimWorld w);
}

public enum SimEvent { NotEnoughMoney, Invalid, Built, Bankrupt, EventBooked, EventOver, Milestone }

public sealed record PlaceRoad(Int2 A, Int2 B, byte Lanes) : ISimCommand
{
    public void Apply(SimWorld w) => w.PlaceRoad(A, B, Lanes);
}

/// <summary>The highway a city may take at the last stage, in from the edge of the map.</summary>
public sealed record PlaceHighway(Int2 Edge, Int2 End) : ISimCommand
{
    public void Apply(SimWorld w) => w.PlaceHighway(Edge, End);
}

/// <summary>The metro, taken at the last stage instead of a highway.</summary>
public sealed record ChooseMetro : ISimCommand
{
    public void Apply(SimWorld w) => w.ChooseMetro();
}

/// <summary>An elevated road.</summary>
public sealed record PlaceDeck(Int2 A, Int2 B, byte Lanes) : ISimCommand
{
    public void Apply(SimWorld w) => w.PlaceDeck(A, B, Lanes);
}

/// <summary>From a road to the level above or below, the way it is to be driven.</summary>
public sealed record PlaceRamp(Int2 Start, Dir4 Way, bool Down) : ISimCommand
{
    public void Apply(SimWorld w) => w.PlaceRamp(w.RampFor(Start, Way, Down));
}

/// <summary>In place of the junction of the highway and a street.</summary>
public sealed record PlaceInterchange(Int2 Centre, InterchangeKind Kind, bool Across = false) : ISimCommand
{
    public void Apply(SimWorld w) => w.PlaceInterchange(Centre, Kind, Across);
}

/// <summary>In place of the lights where streets cross.</summary>
public sealed record PlaceRoundabout(Int2 Centre, RoundaboutSize Size) : ISimCommand
{
    public void Apply(SimWorld w) => w.PlaceRoundabout(Centre, Size);
}

public sealed record Bulldoze(Int2 A, Int2 B, Scope? Only = null) : ISimCommand
{
    public void Apply(SimWorld w) => w.Bulldoze(A, B, Only, byHand: true);
}

/// <summary>A one-way road, driven from A to B; at a single cell the road that is there is turned.</summary>
public sealed record PlaceOneWay(Int2 A, Int2 B, bool Raised) : ISimCommand
{
    public void Apply(SimWorld w) => w.PlaceOneWay(A, B, Raised);
}

public sealed record PaintZone(Int2 A, Int2 B, ZoneType Zone, bool Low = false) : ISimCommand
{
    public void Apply(SimWorld w) => w.PaintZone(A, B, Zone, Low);
}

/// <summary>One cell of copied zoning, placed relative to the corner it is pasted at.</summary>
public readonly record struct ZoneCell(Int2 Offset, ZoneType Zone, bool Low, IndustryKind Industry);

public sealed record PasteZones(Int2 At, ZoneCell[] Cells) : ISimCommand
{
    public void Apply(SimWorld w) => w.PasteZones(At, Cells);
}

public sealed record PaintIndustry(Int2 A, Int2 B, IndustryKind Kind) : ISimCommand
{
    public void Apply(SimWorld w) => w.PaintIndustry(A, B, Kind);
}

public sealed record PlaceUtility(Int2 Cell, BuildingKind Kind) : ISimCommand
{
    public void Apply(SimWorld w) => w.PlaceUtility(Cell, Kind);
}

/// <param name="Size">Of no matter for an election.</param>
/// <param name="Day">Of the calendar, as <see cref="SimClock.Day"/> counts them.</param>
public sealed record BookEvent(EventKind Kind, EventSize Size, int Day) : ISimCommand
{
    public void Apply(SimWorld w) => w.BookEvent(Kind, Size, Day);
}

public sealed record RepayLoan : ISimCommand
{
    public void Apply(SimWorld w) => w.RepayLoan();
}

public sealed record PlaceStation(Int2 Cell, bool Bond = false) : ISimCommand
{
    public void Apply(SimWorld w) => w.PlaceStation(Cell, Bond);
}

/// <inheritdoc cref="SimWorld.LinkStation"/>
public sealed record LinkStation(Int2 Cell, int Line, Int2? From = null, bool Bond = false, bool Closes = false) : ISimCommand
{
    public void Apply(SimWorld w) => w.LinkStation(Cell, Line, From, Bond, Closes);
}

/// <inheritdoc cref="SimWorld.PullMetroLine"/>
public sealed record PullMetroLine(int Line, int Hop, Int2 Station, bool Bond = false) : ISimCommand
{
    public void Apply(SimWorld w) => w.PullMetroLine(Line, Hop, Station, Bond);
}

/// <inheritdoc cref="SimWorld.LinkStop"/>
public sealed record LinkStop(Int2 Cell, int Line, Int2? From = null, bool Closes = false) : ISimCommand
{
    public void Apply(SimWorld w) => w.LinkStop(Cell, Line, From, Closes);
}

public sealed record CreateMetroLine(Int2[] Stations, bool Loop, bool Bond = false) : ISimCommand
{
    public void Apply(SimWorld w) => w.CreateMetroLine(Stations, Loop, Bond);
}

public sealed record ExtendMetroLine(int Line, Int2[] Way, bool Bond = false) : ISimCommand
{
    public void Apply(SimWorld w) => w.ExtendMetroLine(Line, Way, Bond);
}

public sealed record SetMetroTrains(int Line, int Trains, bool Bond = false) : ISimCommand
{
    public void Apply(SimWorld w) => w.SetMetroTrains(Line, Trains, Bond);
}

public sealed record DeleteMetroLine(int Line) : ISimCommand
{
    public void Apply(SimWorld w) => w.DeleteMetroLine(Line);
}

public sealed record ToggleBusStop(Int2 Cell) : ISimCommand
{
    public void Apply(SimWorld w) => w.ToggleBusStop(Cell);
}

/// <inheritdoc cref="SimWorld.PlaceWalkway"/>
public sealed record PlaceWalkway(Int2 A, Int2 B) : ISimCommand
{
    public void Apply(SimWorld w) => w.PlaceWalkway(A, B);
}

/// <inheritdoc cref="SimWorld.ToggleFootbridge"/>
public sealed record ToggleFootbridge(Int2 Cell) : ISimCommand
{
    public void Apply(SimWorld w) => w.ToggleFootbridge(Cell);
}

public sealed record ToggleCrosswalk(Int2 Cell) : ISimCommand
{
    public void Apply(SimWorld w) => w.ToggleCrosswalk(Cell);
}

public sealed record CreateBusLine(Int2[] Stops, bool Loop) : ISimCommand
{
    public void Apply(SimWorld w) => w.CreateBusLine(Stops, Loop);
}

public sealed record SetLineBuses(int Line, int Buses) : ISimCommand
{
    public void Apply(SimWorld w) => w.SetLineBuses(Line, Buses);
}

/// <inheritdoc cref="SimWorld.SetLineRushBuses"/>
public sealed record SetLineRushBuses(int Line, int Buses) : ISimCommand
{
    public void Apply(SimWorld w) => w.SetLineRushBuses(Line, Buses);
}

/// <inheritdoc cref="SimWorld.SetRushCoaches"/>
public sealed record SetRushCoaches(int Terminal, int Count) : ISimCommand
{
    public void Apply(SimWorld w) => w.SetRushCoaches(Terminal, Count);
}

/// <inheritdoc cref="SimWorld.SetCoaches"/>
public sealed record SetCoaches(int Terminal, int Count) : ISimCommand
{
    public void Apply(SimWorld w) => w.SetCoaches(Terminal, Count);
}

public sealed record DeleteBusLine(int Line) : ISimCommand
{
    public void Apply(SimWorld w) => w.DeleteBusLine(Line);
}

public sealed record PaintBusLane(Int2 A, Int2 B, bool On) : ISimCommand
{
    public void Apply(SimWorld w) => w.PaintBusLane(A, B, On);
}

/// <inheritdoc cref="SimWorld.SetArterial"/>
public sealed record SetArterial(Int2 A, Int2 B) : ISimCommand
{
    public void Apply(SimWorld w) => w.SetArterial(A, B);
}

public sealed record MoveBuilding(int Id, Int2 To, bool Bond = false) : ISimCommand
{
    public void Apply(SimWorld w) => w.MoveBuilding(Id, To, Bond);
}

/// <summary>Orders that came from one gesture of the player, so that they are taken back as one.</summary>
public sealed record Together(params ISimCommand[] All) : ISimCommand
{
    public void Apply(SimWorld w)
    {
        foreach (var c in All) c.Apply(w);
    }
}

/// <inheritdoc cref="SimWorld.Undo"/>
public sealed record Undo : ISimCommand
{
    public void Apply(SimWorld w) => w.Undo();
}
