namespace OpenCity.Sim;

public sealed partial class RoadNetwork
{
    /// <summary>The roads, ramps, interchanges and roundabouts as they are at one moment, to be put back later. What is closed for now is no part of it.</summary>
    internal sealed class Layout(RoadNetwork roads)
    {
        private readonly byte[] _lanes = [.. roads.Lanes], _arterial = [.. roads.Arterial], _under = [.. roads._under];
        private readonly sbyte[] _oneWay = [.. roads.OneWay], _levels = [.. roads._levels];
        private readonly bool[] _busLane = [.. roads.BusLane], _highway = [.. roads.Highway], _walkway = [.. roads.Walkway];
        private readonly Round[] _round = [.. roads._round];
        private readonly Meeting[] _meetings = [.. roads._meetings];
        private readonly Ramp[] _ramps = [.. roads._ramps];
        private readonly Interchange[] _interchanges = [.. roads._interchanges];
        private readonly Roundabout[] _roundabouts = [.. roads._roundabouts];

        /// <summary>Cells where the roads are no longer like this, on the ground or above it.</summary>
        public HashSet<int> Changed()
        {
            var cells = new HashSet<int>();
            for (var node = 0; node < NodeCount; node++)
                if (roads.Lanes[node] != _lanes[node] || roads.OneWay[node] != _oneWay[node] || roads.BusLane[node] != _busLane[node] || roads.Highway[node] != _highway[node] || roads.Walkway[node] != _walkway[node]
                    || roads._round[node] != _round[node] || roads._meetings[node] != _meetings[node]) cells.Add(CellOf(node));
            for (var cell = 0; cell < Grid.CellCount; cell++)
                if (roads.Arterial[cell] != _arterial[cell]) cells.Add(cell);
            return cells;
        }

        public void PutBack()
        {
            _lanes.CopyTo(roads.Lanes, 0);
            _arterial.CopyTo(roads.Arterial, 0);
            _under.CopyTo(roads._under, 0);
            _oneWay.CopyTo(roads.OneWay, 0);
            _levels.CopyTo(roads._levels, 0);
            _busLane.CopyTo(roads.BusLane, 0);
            _highway.CopyTo(roads.Highway, 0);
            _walkway.CopyTo(roads.Walkway, 0);
            roads.WalkwayCells = _walkway.Count(w => w);
            _round.CopyTo(roads._round, 0);
            _meetings.CopyTo(roads._meetings, 0);
            Refill(roads._ramps, _ramps);
            Refill(roads._interchanges, _interchanges);
            Refill(roads._roundabouts, _roundabouts);
            roads.RoadCellCount = _lanes.Count(l => l > 0);
            roads.Version++;
            // joins the ramps to their roads again
            roads.Wire();
        }

        private static void Refill<T>(List<T> list, T[] with)
        {
            list.Clear();
            list.AddRange(with);
        }
    }

    internal Layout Keep() => new(this);
}
