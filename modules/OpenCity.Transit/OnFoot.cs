namespace OpenCity.Sim;

/// <summary>The last stretch of a trip, from the stop to the door.</summary>
internal readonly record struct WalkHome(int Token, float Travel, WalkEnd From, WalkEnd To, double Left);

public sealed partial class BusService
{
    /// <summary>Adds everybody who walks to or from a bus stop right now.</summary>
    internal void Walkers(List<OnFoot> into)
    {
        foreach (var (r, due) in _walkToStop.UnorderedItems) into.Add(new(r.Token, r.FootFrom, new(WalkEndKind.Stop, r.Line), r.FootLeft, due));
        foreach (var (w, due) in _walkFromStop.UnorderedItems) into.Add(new(w.Token, w.From, w.To, w.Left, due));
    }
}

public sealed partial class MetroService
{
    /// <summary>Adds everybody who walks to or from a station right now.</summary>
    internal void Walkers(List<OnFoot> into)
    {
        foreach (var (r, due) in _walkToStation.UnorderedItems) into.Add(new(r.Token, r.FootFrom, r.FootTo, r.FootLeft, due));
        foreach (var (w, due) in Network.InTransit.UnorderedItems) into.Add(new(w.Token, w.From, w.To, w.Left, due));
    }
}
