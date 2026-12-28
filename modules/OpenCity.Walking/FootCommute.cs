namespace OpenCity.Sim;

/// <summary>People who walk all the way. They get there when they said they would, whatever happens on the roads.</summary>
/// <param name="arrived">Told of everybody who gets there, by the token of their trip, with the physics seconds it took.</param>
public sealed class FootCommute(Action<int, float> arrived)
{
    private readonly record struct Trip(int Token, Footing From, Footing To, double Left, float Seconds, float Before);

    private readonly PriorityQueue<Trip, double> _onTheWay = new();

    public int Count => _onTheWay.Count;

    /// <param name="from">The door they come out of. Likewise <paramref name="to"/>.</param>
    /// <param name="before">Seconds they have been on the way already, which count too.</param>
    public void SetOut(int token, Footing from, Footing to, float seconds, double now, float before = 0) => _onTheWay.Enqueue(new(token, from, to, now, seconds, before), now + seconds);

    public void Step(double now)
    {
        while (_onTheWay.TryPeek(out var trip, out var due) && due <= now)
        {
            _onTheWay.Dequeue();
            arrived(trip.Token, trip.Before + trip.Seconds);
        }
    }

    /// <summary>Adds everybody who is on the way right now.</summary>
    public void Walkers(List<OnFoot> into)
    {
        foreach (var (t, due) in _onTheWay.UnorderedItems) into.Add(new(t.Token, new(WalkEndKind.Door, t.From.Cell, t.From.Side), new(WalkEndKind.Door, t.To.Cell, t.To.Side), t.Left, due));
    }
}
