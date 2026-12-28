namespace OpenCity.Sim;

/// <summary>
/// The map of one building: the ways of its lorries or customers over the last 24 hours, or for a derelict one what each of its
/// last bad days was like. How the people of a building in use get to work right now is for <see cref="CommuteWatch"/> to show.
/// It watches the city and changes nothing in it.
/// </summary>
public sealed class BuildingWatch
{
    public const int Nobody = -1;

    private readonly HashSet<int> _ends = [];
    private (int Building, bool Derelict, TripView View, int Day, int Hour, int LastDay) _shown = (Nobody, false, default, 0, 0, 0);
    private SimWorld? _world;

    /// <summary>The building being watched, or <see cref="Nobody"/> when there is nothing to show of it here.</summary>
    public int Centre { get; private set; } = Nobody;
    public TripView View { get; private set; }
    /// <summary>The days on record, the oldest first; none unless the building is derelict.</summary>
    public PastDay[] Days { get; private set; } = [];
    /// <summary>Which of <see cref="Days"/> the player looks at.</summary>
    public int Index { get; set; }
    /// <summary>The day being shown, null for the last 24 hours.</summary>
    public PastDay? Day => Days.Length > 0 ? Days[Math.Clamp(Index, 0, Days.Length - 1)] : null;
    public BuildingTrips? Trips { get; private set; }
    public IReadOnlyList<CommuteStretch> Stretches => Trips?.Ways(View).Stretches ?? [];
    /// <summary>The first cells of the buildings at the other end.</summary>
    public IReadOnlySet<int> Ends => _ends;
    /// <summary>Bumped whenever there is something else to show.</summary>
    public int Version { get; private set; }

    /// <summary>Watches a building, or nothing. To be called under the lock of the city.</summary>
    public void Follow(SimWorld w, int building, TripView view)
    {
        var b = building >= 0 && building < w.Buildings.Count ? w.Buildings[building] : null;
        if (b is null || !SimWorld.ViewsOf(b).Contains(view) || (b.Abandoned ? b.Past.Count == 0 : view == TripView.Commute))
        {
            if (Centre != Nobody) Version++;
            (Centre, Trips, Days, _world) = (Nobody, null, [], null);
            _ends.Clear();
            _shown = (Nobody, false, default, 0, 0, 0);
            return;
        }
        // another building starts with its first day, when most of its people were still there
        if (_world != w || _shown.Building != building || _shown.Derelict != b.Abandoned) Index = 0;
        var now = (building, b.Abandoned, view, b.Abandoned ? Index : w.Clock.Day, b.Abandoned ? 0 : (int)w.Clock.HourOfDay, b.Abandoned ? b.Past[^1].Day : 0);
        if (_world == w && now == _shown) return;
        (_world, _shown, Centre, View) = (w, now, building, view);
        // the city goes on changing its list, but not the days on it
        Days = b.Abandoned ? [.. w.PastDaysOf(b)] : [];
        Trips = Day?.Trips ?? w.LastTripsOf(b, view);
        _ends.Clear();
        _ends.UnionWith(Trips.Ways(view).Ends);
        Version++;
    }
}
