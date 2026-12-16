namespace OpenCity.Sim;

/// <summary>How somebody travels; a bus combined with the metro counts as metro.</summary>
public enum ShopMode : byte { Car, Bus, Metro }

public static class CommerceSpecs
{
    /// <summary>Side of the square blocks that travel times to the shops are kept for.</summary>
    public const int BlockCells = 5;
    /// <summary>Finding a space near the shops takes longer than at work. Without it the empty midday roads would make the car quickest everywhere.</summary>
    public const float ShopParkingSeconds = 3 * MetroNetwork.ParkingSeconds;
    /// <summary>Nobody goes shopping further away than this (game minutes, one way).</summary>
    public const float MaxTripMinutes = 45f;
    /// <summary>People go out to shop between these minutes of the day.</summary>
    public const int ShopFromMinute = 600, ShopToMinute = 1200;
}
