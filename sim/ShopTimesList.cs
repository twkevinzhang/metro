using System.Collections;

namespace OpenCity.Sim;

/// <summary><see cref="ShopTimes"/> in the order that <see cref="ShopMap"/> reads them in. Nothing is copied: the table is far too large, and rows change all day.</summary>
internal sealed class ShopTimesList(ShopTimes times) : IReadOnlyList<float>
{
    private const int Blocks = ShopTimes.BlockCount, Row = Blocks * 2;

    public int Count => Blocks * Row;
    public float this[int i] => times.Minutes(i % Blocks, i / Row, carFree: i % Row >= Blocks);

    public IEnumerator<float> GetEnumerator()
    {
        for (var i = 0; i < Count; i++) yield return this[i];
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
