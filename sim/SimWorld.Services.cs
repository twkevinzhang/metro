namespace OpenCity.Sim;

/// <summary>Garbage trucks on the city's roads, and what missing sewers and trash cost a building; <see cref="GarbageTrucks"/> does the collecting.</summary>
public sealed partial class SimWorld
{
    private readonly GarbageTrucks _garbage;

    private GarbageTrucks NewGarbageTrucks() => new(View, new StateView<GarbageState>(Buildings, b => b.GarbageState), _components, Clock, Carry);

    private void Carry(GarbageOrder order)
    {
        switch (order)
        {
            case GarbageOrder.Go go: Dispatch(go.Trip); break;
            case GarbageOrder.Recall recall: Recall(recall.Owners); break;
        }
    }

    public int GarbageTrucksOut => _garbage.Out;

    internal static float ServicePenalty(Building b) =>
        (b.Sewered ? 0 : Specs.NoSewerPenalty) + (b.TrashPile ? Specs.TrashPenalty : 0);

    private void DailyGarbage(Building b)
    {
        if (_garbage.CloseDay(b.Id)) CityVersion++;
    }

    private void DispatchGarbageTrucks() => _garbage.SendOut();

    private void OnGarbageTruckArrive(int id, bool failed)
    {
        if (_garbage.Arrived(id, failed)) CityVersion++;
    }

    private void RecallTrucks(int dumpId) => _garbage.Recall(dumpId);
}
