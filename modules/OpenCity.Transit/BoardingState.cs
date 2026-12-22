namespace OpenCity.Sim;

/// <summary>How busy a metro station is.</summary>
public sealed class BoardingState
{
    /// <summary>Metro stations: people who boarded a train here (transfers included), today so far and over the last full day.</summary>
    public int BoardedToday, BoardedYesterday;
}
