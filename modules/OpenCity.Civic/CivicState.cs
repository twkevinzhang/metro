namespace OpenCity.Sim;

/// <summary>What public services make of life in a building.</summary>
public sealed class CivicState
{
    /// <summary>Homes: schooling its residents get, 0..1.</summary>
    public float Education;
    /// <summary>Parks: people who came today so far, and over the last full day.</summary>
    public int VisitorsToday, VisitorsYesterday;
    /// <summary>Parks: people inside right now who take up a place, and those sent away because it was full, today so far and over the last full day.</summary>
    public int VisitorsNow, TurnedAwayToday, TurnedAwayYesterday;
    /// <summary>Zoned buildings: how crime-ridden the place is, 0..1.</summary>
    public float Crime;
    /// <summary>Lasting mark of recent crimes here: up for each one that got away, down for each one caught.</summary>
    public float CrimeHeat;
    /// <summary>Shops and firms: thefts and burglaries today that nobody stopped.</summary>
    public int Thefts;
    /// <summary>Shops and firms: people taken ill there today whom no ambulance reached in time.</summary>
    public int Unsaved;
    /// <summary>Zoned buildings: how likely a fire is here, 0..1.</summary>
    public float FireRisk;
    /// <summary>Homes: how healthy life is here, 0..1.</summary>
    public float Health = 1f;
    /// <summary>Homes: how much its people have been getting out lately, 0..1, and the share of them who did over the last full day.</summary>
    public float Leisure = 1f, OutShareYesterday = 1f;
}
