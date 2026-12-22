using System.Collections;

namespace OpenCity.Sim;

/// <summary>What one module keeps about each building, by its number; null where there is none. The module gets the very objects, and always those of this moment.</summary>
internal sealed class StateView<T>(List<Building?> buildings, Func<Building, T> state) : IReadOnlyList<T?> where T : class
{
    public int Count => buildings.Count;
    public T? this[int id] => buildings[id] is { } b ? state(b) : null;

    public IEnumerator<T?> GetEnumerator()
    {
        for (var id = 0; id < Count; id++) yield return this[id];
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
