namespace OpenCity.Sim;

/// <summary>Where a passenger's walk begins or ends: at the building on a street cell, at a bus stop, or at a metro station by its building number.</summary>
public enum WalkEndKind : byte { Door, Stop, Station }

public readonly record struct WalkEnd(WalkEndKind Kind, int At);

/// <summary>A passenger on the way to, from or between rides, and when they set off and will be there. Only for those who watch: the trip itself does not go by it.</summary>
public readonly record struct OnFoot(int Token, WalkEnd From, WalkEnd To, double Left, double Due);

/// <summary>The last stretch of a trip, from the stop to the door.</summary>
internal readonly record struct WalkHome(int Token, float Travel, WalkEnd From, int To, double Left);

public sealed partial class BusService
{
    /// <summary>Adds everybody who walks to or from a bus stop right now.</summary>
    internal void Walkers(List<OnFoot> into)
    {
        foreach (var (r, due) in _walkToStop.UnorderedItems) into.Add(new(r.Token, r.FootFrom, new(WalkEndKind.Stop, r.Line), r.FootLeft, due));
        foreach (var (w, due) in _walkFromStop.UnorderedItems) into.Add(new(w.Token, w.From, new(WalkEndKind.Door, w.To), w.Left, due));
    }
}

public sealed partial class MetroService
{
    /// <summary>Adds everybody who walks to or from a station right now.</summary>
    internal void Walkers(List<OnFoot> into)
    {
        foreach (var (r, due) in _walkToStation.UnorderedItems)
            into.Add(new(r.Token, new(r.FromStop ? WalkEndKind.Stop : WalkEndKind.Door, r.From), new(WalkEndKind.Station, r.Line), r.FootLeft, due));
        foreach (var (w, due) in Network.InTransit.UnorderedItems) into.Add(new(w.Token, w.From, new(WalkEndKind.Door, w.To), w.Left, due));
    }
}
