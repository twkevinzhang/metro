namespace OpenCity.Sim;

/// <summary>Where people on foot get across the streets. Nothing in the city depends on it: it is only there to be seen.</summary>
public sealed partial class SimWorld
{
    private Crossings? _crossings;
    private (int Roads, int Stops) _crossingsOf;

    /// <summary>The crossings as the roads and bus stops are now.</summary>
    public Crossings Crossings
    {
        get
        {
            _crossings ??= new Crossings(Roads);
            if (_crossingsOf != (Roads.Version, Buses.StopsVersion) || _crossings.Version == 0)
            {
                _crossingsOf = (Roads.Version, Buses.StopsVersion);
                _crossings.Lay(Buses.Stops.Keys);
            }
            return _crossings;
        }
    }
}
