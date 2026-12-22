namespace OpenCity.Sim;

/// <summary>The blocks the city is divided into, and how long people take from one to the shops of another. It is kept up to date elsewhere; what is read here is always what holds now.</summary>
/// <param name="blocks">How many blocks there are.</param>
/// <param name="blockOf">By cell: the block it lies in.</param>
/// <param name="minutes">Game minutes from door to door, +inf where there is no way or none is known yet. For each block with the shop: from every block for people with a car, then for people without.</param>
public sealed class ShopMap(int blocks, IReadOnlyList<int> blockOf, IReadOnlyList<float> minutes)
{
    public int Blocks => blocks;

    public int BlockOf(int cell) => blockOf[cell];

    public float Minutes(int homeBlock, int shopBlock, bool carFree) => minutes[(shopBlock * 2 + (carFree ? 1 : 0)) * blocks + homeBlock];
}
