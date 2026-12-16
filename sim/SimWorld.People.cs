namespace OpenCity.Sim;

public sealed partial class SimWorld
{
    /// <summary>
    /// Per building id: how many people are inside right now, and how many who live there look for work.
    /// People on the road are nowhere.
    /// </summary>
    public void CountPeople(ref int[] inside, ref int[] jobless)
    {
        if (inside.Length < Buildings.Count) inside = new int[Buildings.Count];
        if (jobless.Length < Buildings.Count) jobless = new int[Buildings.Count];
        Array.Clear(inside);
        Array.Clear(jobless);
        var p = People;
        for (var r = 0; r < p.Capacity; r++)
        {
            if (!p.Alive[r]) continue;
            if (p.Home[r] >= 0 && p.Worker[r] && p.Job[r] == Residents.None) jobless[p.Home[r]]++;
            var at = p.State[r] switch
            {
                ResidentState.Home => p.Home[r],
                ResidentState.Work => p.Job[r],
                ResidentState.Shop => p.ShopAt[r],
                _ => -1,
            };
            if (at >= 0) inside[at]++;
        }
    }
}
