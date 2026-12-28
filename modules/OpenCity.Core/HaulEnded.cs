namespace OpenCity.Sim;

/// <summary>A lorry with goods has ended its trip, or has been out for so long that it counts as lost.</summary>
/// <param name="From">The number of the building the goods come from, <see cref="Outside"/> for beyond the edge of the map.</param>
/// <param name="To">Likewise where they go.</param>
/// <param name="FromCell">The road cell the lorry set out from.</param>
/// <param name="Free">Seconds the trip takes on empty streets.</param>
/// <param name="Took">Seconds it took.</param>
public readonly record struct HaulEnded(int From, int To, int FromCell, int ToCell, float Free, float Took, bool Failed)
{
    public const int Outside = -2;
}
