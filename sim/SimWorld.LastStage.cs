namespace OpenCity.Sim;

/// <summary>What a city takes at the last stage: the metro, or a highway of its own. It is one of the two, for good.</summary>
public sealed partial class SimWorld
{
    private const int LastStage = 3;
    /// <summary>What either of them costs.</summary>
    public const long LastStageCost = 1_000_000;

    /// <summary>For tests and measurements of the metro itself: cities made from now on may build it from the first day.</summary>
    public static bool MetroFromTheStart { get; set; }
    private bool _metroFree = MetroFromTheStart;

    /// <summary>For tests: whether this city may build the metro without having chosen it.</summary>
    internal void FreeMetroForTests(bool free) => _metroFree = free;

    /// <summary>Whether the city chose the metro. A save from when anybody could build one counts as such if it has a station.</summary>
    public bool MetroChosen { get; private set; }

    /// <summary>Whether stations, lines and trains can be ordered.</summary>
    public bool MetroOpen => MetroChosen || _metroFree;

    /// <summary>Whether the city has earned the last choice and is yet to make it.</summary>
    public bool MayChooseLast => MayChoose(LastStage);

    /// <summary>What is left of the price of the metro for building it.</summary>
    public long MetroCredit { get; private set; }

    /// <summary>What the trains that run were bought for out of <see cref="MetroCredit"/>: sold, they do not turn into cash.</summary>
    private long _trainsOnCredit;

    /// <summary>Takes the metro: its price is there to build it with.</summary>
    public bool ChooseMetro()
    {
        if (!MayChooseLast)
        {
            Emit(SimEvent.Invalid);
            return false;
        }
        if (!Budget.TrySpend(LastStageCost))
        {
            Emit(SimEvent.NotEnoughMoney);
            return false;
        }
        (MetroChosen, MetroCredit) = (true, LastStageCost);
        CityVersion++;
        Emit(SimEvent.Built);
        return true;
    }

    /// <summary>What a stage was used for: the first of its two, the second, or -1 while neither is taken.</summary>
    public int Chosen(int stage) => stage switch
    {
        LastStage => MetroChosen ? 0 : HasOwnHighway ? 1 : -1,
        _ => LandmarkOf(stage) is { } b ? Specs.LandmarksOf(stage).IndexOf(b.Kind) : -1,
    };

    /// <summary>The milestone that opens a stage. The last opens along with the third: a city meant to live on its metro hardly earns more than that before it has one.</summary>
    public static int OpensWith(int stage) => Math.Min(stage, LastStage - 1);

    /// <summary>Whether a stage has been earned and is yet to be used.</summary>
    public bool MayChoose(int stage) => Milestones.Reached[OpensWith(stage)] > 0 && Chosen(stage) < 0;

    /// <summary>What metro works still cost once the credit is used up.</summary>
    public long MetroBill(long cost) => Math.Max(0, cost - MetroCredit);

    /// <summary>Pays for metro works and has them done: with the credit first, the rest in cash or with a bond.</summary>
    private bool BuildMetro(long cost, bool bond, Action build)
    {
        var credit = Math.Clamp(cost, 0, MetroCredit);
        if (!Pay(cost - credit, bond)) return false;
        var trains = Metro.TotalTrains;
        TrimTrainCredit();
        build();
        MetroCredit -= credit;
        _trainsOnCredit += Math.Min(credit, Math.Max(0, Metro.TotalTrains - trains) * (long)MetroNetwork.TrainCost);
        return true;
    }

    /// <summary>How much of what trains are sold for goes back to the credit.</summary>
    public long CreditBack(int count) =>
        Math.Min(Math.Min(_trainsOnCredit, Metro.TotalTrains * (long)MetroNetwork.TrainCost), count * (long)MetroNetwork.TrainCost) * MetroNetwork.TrainResale / MetroNetwork.TrainCost;

    /// <summary>Takes back trains: what was paid with the credit goes back to it.</summary>
    private void SellTrains(int count)
    {
        TrimTrainCredit();
        var back = CreditBack(count);
        _trainsOnCredit -= Math.Min(_trainsOnCredit, count * (long)MetroNetwork.TrainCost);
        MetroCredit += back;
        Budget.Money += count * (long)MetroNetwork.TrainResale - back;
    }

    /// <summary>Trains also go with their line.</summary>
    private void TrimTrainCredit() => _trainsOnCredit = Math.Min(_trainsOnCredit, Metro.TotalTrains * (long)MetroNetwork.TrainCost);

    private void RestoreLastStage(SaveGame.Data d)
    {
        MetroChosen = d.MetroChosen == true || Buildings.Exists(b => b is { Kind: BuildingKind.MetroStation or BuildingKind.MetroPortal });
        (MetroCredit, _trainsOnCredit) = (d.MetroCredit, d.TrainsOnCredit);
    }

    internal void CaptureLastStage(SaveGame.Data d)
    {
        (d.MetroChosen, d.MetroCredit, d.TrainsOnCredit) = (MetroChosen, MetroCredit, _trainsOnCredit);
        d.OwnHighwayEnd = OwnHighwayEnd;
    }
}
