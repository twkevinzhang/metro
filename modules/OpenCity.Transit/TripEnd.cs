namespace OpenCity.Sim;

/// <summary>One way between a station and an end of a trip; stops are -1 on foot.</summary>
internal readonly record struct Access(int Station, float Seconds, int StopA, int StopB);

/// <summary>The stations and bus stops one can walk to from one end of a trip, and how long that takes: looked up once for every kind of ride.</summary>
internal sealed class TripEnd
{
    public readonly List<(int Id, float Walk)> Stations = [];
    /// <summary>With the number each stop goes by in <see cref="BusNetwork.TimesTo"/>.</summary>
    public readonly List<(int Stop, int Number, float Walk)> Stops = [];
    /// <summary>The ways to the stations, a bus included, and those from them; by the usual buses and by those of the rush hours. Null until somebody asks.</summary>
    private readonly List<Access>?[] _access = new List<Access>?[4];

    public ref List<Access>? AccessFor(bool outbound, bool atRush) => ref _access[(outbound ? 1 : 0) + (atRush ? 2 : 0)];

    public void Clear()
    {
        Stations.Clear();
        Stops.Clear();
        Array.Clear(_access);
    }
}

public sealed partial class TransitSystem
{
    private readonly TripEnd _from = new(), _to = new();
    private readonly List<int> _near = [];
    /// <summary>The ends asked about during <see cref="AtOnce"/>, by the doors of the building; null at any other time.</summary>
    private Dictionary<Doorway[], TripEnd>? _ends;
    private TripEnd? _offMap;
    private (int, int, int) _endsAt;

    /// <summary>
    /// Has many people ask at one moment, among them many about the same buildings: what there is around each is looked up
    /// but once. Nothing may be built or pulled down meanwhile, nor the power fail.
    /// </summary>
    public void AtOnce(Action ask)
    {
        _ends = [];
        try
        {
            ask();
        }
        finally
        {
            (_ends, _offMap) = (null, null);
        }
    }

    private TripEnd EndOf(Doorsteps at, TripEnd spare)
    {
        if (_ends is null) return LookAround(at, spare);
        var now = (Metro.Network.StopsVersion, Buses.Network.Version, Buses.Network.Epoch);
        if (now != _endsAt)
        {
            _endsAt = now;
            _ends.Clear();
            _offMap = null;
        }
        if (at.Cell == RidePlan.OffMap) return _offMap ??= LookAround(at, new());
        if (at.Building is not { } doors) return LookAround(at, spare);
        return _ends.TryGetValue(doors, out var known) ? known : _ends[doors] = LookAround(at, new());
    }

    private TripEnd LookAround(Doorsteps at, TripEnd end)
    {
        end.Clear();
        if (Metro.Network.Lines.Count > 0)
            foreach (var id in Metro.Network.Served)
                if (_stations.OnFoot(at, id)) end.Stations.Add((id, _onFoot.Seconds(at, _stations.Stop(id)!.Value)));
        if (Buses.Network.Lines.Count + Buses.Network.Coaches.Count == 0) return end;
        Buses.Network.StopsNear(at, _near);
        foreach (var stop in _near) end.Stops.Add((stop, Buses.Network.NumberOf(stop), _onFoot.Seconds(at, stop)));
        return end;
    }
}
