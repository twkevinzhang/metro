namespace OpenCity.Sim;

/// <summary>A handcart on its way along a walkway: from which building to which, and when it left and will be there.</summary>
public readonly record struct Handcart(int From, int To, double Left, double Due);

/// <summary>How goods and garbage get to and from the buildings that only a walkway leads to.</summary>
public sealed partial class SimWorld
{
    private readonly ServicePoints _points;
    /// <summary>Loads on handcarts, by the second they are at the mall.</summary>
    private readonly PriorityQueue<(Handcart Cart, Action There), double> _carts = new();
    /// <summary>Handcarts with garbage; nobody waits for them.</summary>
    private readonly List<Handcart> _dustcarts = [];

    private ServicePoints NewServicePoints() => new(View, new StateView<ServiceState>(Buildings, b => b.ServiceState), Roads, id => Buildings[id]!.HasUtilities, () => CityVersion);

    /// <summary>Whether goods and garbage of a building go by handcart: it is one that people live, work or shop in, and only a walkway leads to it.</summary>
    public static bool ByHandcart(Building b) => b.Kind == BuildingKind.Zoned && Doors.OnlyOnFoot(b.Doors);

    /// <summary>What keeps goods from a building that they come to by handcart.</summary>
    public ServiceTrouble ServiceTroubleOf(Building b) => _points.TroubleOf(b.Id);

    /// <summary>How many buildings on the walkways lack a service point, or have none with room for the goods of a mall.</summary>
    private int Unserved(ServiceTrouble trouble) =>
        Roads.WalkwayCells == 0 ? 0 : Buildings.Count(b => b is { Abandoned: false } && ByHandcart(b) && (trouble != ServiceTrouble.Full || b.IsMall) && ServiceTroubleOf(b) == trouble);

    /// <summary>The nearest service point of a building, or -1.</summary>
    public int ServicePointOf(Building b) => _points.Near(b.Id) is [var nearest, ..] ? nearest.Point : -1;

    /// <summary>The buildings a service point is the nearest one to.</summary>
    public IEnumerable<int> ServedBy(int point) => _points.Serves(point);

    /// <summary>The cells of walkway a service point would reach from a cell, by how far they are.</summary>
    public Dictionary<int, int> ServiceReachFrom(Int2 cell) => ServicePoints.Steps(RoadsAround(cell, 1).Where(r => Roads.Walkway[r]), i => Roads.Walkway[i]);

    /// <summary>Loads on their way by handcart, and garbage.</summary>
    public void Handcarts(List<Handcart> into)
    {
        into.Clear();
        foreach (var ((cart, _), _) in _carts.UnorderedItems) into.Add(cart);
        _dustcarts.RemoveAll(c => c.Due <= Clock.PhysicsSeconds);
        into.AddRange(_dustcarts);
    }

    /// <summary>Where lorries unload for a mall: at its own doors, or at the nearest service point with room. None when there is no such point.</summary>
    private (int Lot, Doorway[] Doors) UnloadsAt(Building mall)
    {
        if (!Doors.OnlyOnFoot(mall.Doors)) return (mall.Id, Doors.ForCars(mall.Doors));
        return _points.ForGoods(mall.Id) is >= 0 and var point ? (point, Doors.ForCars(Buildings[point]!.Doors)) : (-1, []);
    }

    /// <summary>The service point whose door for lorries this is, or -1.</summary>
    private int PointAt(int cell)
    {
        foreach (var id in _points.All)
            if (Buildings[id] is { } b && Doors.ForCars(b.Doors).At(cell)) return id;
        return -1;
    }

    /// <summary>A lorry has unloaded for a mall. Tells it at once, or when the handcart is there.</summary>
    /// <param name="at">The road cell the lorry went to.</param>
    private void Unloaded(int mall, int at, bool failed, Action<bool> there)
    {
        if (failed || Buildings.ElementAtOrDefault(mall) is not { } b || !Doors.OnlyOnFoot(b.Doors))
        {
            there(failed);
            return;
        }
        // the point may have been pulled down while the lorry was on its way
        if (PointAt(at) is not (>= 0 and var point))
        {
            there(true);
            return;
        }
        var cart = CartFrom(point, mall);
        if (!double.IsFinite(cart.Due)) there(true);
        else _carts.Enqueue((cart, () => there(false)), cart.Due);
    }

    private Handcart CartFrom(int from, int to)
    {
        var now = Clock.PhysicsSeconds;
        return new(from, to, now, now + _onFootTo.Seconds(OnWalkway(from), OnWalkway(to)));

        Doorsteps OnWalkway(int id) => Array.FindAll(DoorsOf(id), d => d.OnFoot);
    }

    /// <summary>How long it takes on foot from any of these doors to any of those, +inf without a way.</summary>
    internal float SecondsOnFoot(Doorway[] from, Doorway[] to) => _onFootTo.Seconds(from, to);

    private void StepHandcarts()
    {
        while (_carts.TryPeek(out _, out var due) && due <= Clock.PhysicsSeconds) _carts.Dequeue().There();
    }

    /// <summary>In the morning the garbage of the buildings on the walkways is brought to the service points, where the trucks come for it.</summary>
    private void ServiceMinute(int minute)
    {
        if (minute != ServiceSpecs.GarbageMinute || _points.All.Count == 0) return;
        var changed = false;
        _points.BringGarbage(id => Buildings[id]!.Garbage, (from, point, amount) =>
        {
            Buildings[point]!.Garbage += amount;
            changed |= _garbage.Take(from, amount);
            if (CartFrom(from, point) is var cart && double.IsFinite(cart.Due)) _dustcarts.Add(cart);
        });
        if (changed) CityVersion++;
    }
}
