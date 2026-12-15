namespace OpenCity.Sim;

/// <summary>The fixed parts of a map: the river, and the highway that links the city to the outside world.</summary>
public sealed partial class SimWorld
{
    /// <summary>Column of the north–south highway near the west edge.</summary>
    public const int HighwayX = 10;
    /// <summary>Where the street that leads into the city from the highway stops on a new map.</summary>
    public const int StreetEndX = 13;
    public const int BridgeCostFactor = 5;
    public const int BridgeUpkeepFactor = 3;
    public const int WaterViewRadius = 3;
    public const float WaterViewBonus = 0.08f;
    public const float LowDensityTaxFactor = 1.4f;

    public bool[] Water { get; } = new bool[Grid.CellCount];
    /// <summary>Zoned cells limited to small buildings (level 1).</summary>
    public bool[] LowDensity { get; } = new bool[Grid.CellCount];
    /// <summary>Kind of industry each industrial cell is prepared for; None elsewhere.</summary>
    public IndustryKind[] Industry { get; } = new IndustryKind[Grid.CellCount];
    public bool HasWater { get; private set; }
    /// <summary>Second gate to the outside world (the highway's far end), or -1.</summary>
    public int OutsideCell2 { get; private set; } = -1;
    /// <summary>Vehicles that only pass through on the highway, counted as they enter today.</summary>
    public int ThroughToday { get; private set; }

    private readonly bool[] _waterView = new bool[Grid.CellCount];
    private readonly Random _throughRng = new(12345);

    public bool IsWater(Int2 c) => Grid.InBounds(c) && Water[Grid.Index(c)];
    /// <summary>Within sight of the river: homes and shops there are worth more.</summary>
    public bool HasWaterView(Int2 c) => Grid.InBounds(c) && _waterView[Grid.Index(c)];

    /// <summary>A river meandering north to south across the east half of the map, 3–5 cells wide.</summary>
    private void GenerateRiver(int seed)
    {
        var rng = new Random(seed * 7919 + 13);
        double p1 = rng.NextDouble() * Math.Tau, p2 = rng.NextDouble() * Math.Tau, p3 = rng.NextDouble() * Math.Tau;
        var center = 84 + rng.Next(0, 5);
        for (var y = 0; y < Grid.Size; y++)
        {
            var cx = center + 7 * Math.Sin(y * 0.045 + p1) + 3 * Math.Sin(y * 0.11 + p2);
            var half = 2.0 + 0.6 * Math.Sin(y * 0.07 + p3);
            for (var x = (int)Math.Round(cx - half); x <= (int)Math.Round(cx + half); x++)
                if (x > HighwayX + 2 && x < Grid.Size) Water[Grid.Index(x, y)] = true;
        }
        AfterWaterChanged();
    }

    private void AfterWaterChanged()
    {
        Array.Clear(_waterView);
        HasWater = false;
        for (var i = 0; i < Grid.CellCount; i++)
        {
            if (!Water[i]) continue;
            HasWater = true;
            var c = Grid.FromIndex(i);
            for (var dy = -WaterViewRadius; dy <= WaterViewRadius; dy++)
            for (var dx = -WaterViewRadius; dx <= WaterViewRadius; dx++)
            {
                var n = new Int2(c.X + dx, c.Y + dy);
                if (Grid.InBounds(n)) _waterView[Grid.Index(n)] = true;
            }
        }
    }

    /// <summary>The highway runs the full height of the map; both ends lead outside. A city street meets it half way.</summary>
    private void BuildHighway()
    {
        for (var y = 0; y < Grid.Size; y++)
        {
            var i = Grid.Index(HighwayX, y);
            Roads.Set(i, 6);
            Roads.Highway[i] = true;
        }
        for (var x = HighwayX + 1; x <= StreetEndX; x++) Roads.Set(Grid.Index(x, Grid.Size / 2), 4);
        OutsideCell = Grid.Index(HighwayX, 0);
        OutsideCell2 = Grid.Index(HighwayX, Grid.Size - 1);
    }

    /// <summary>Which gate an off-map person or lorry uses: split evenly between the highway's two ends.</summary>
    private int Gate(int who) => OutsideCell2 >= 0 && (who & 1) == 1 ? OutsideCell2 : OutsideCell;

    private bool IsGate(int cell) => cell >= 0 && (cell == OutsideCell || cell == OutsideCell2);

    /// <summary>Cars and lorries that drive the highway end to end without stopping: busy by day, thin at night.</summary>
    private void ThroughTraffic(int minute, double now)
    {
        if (OutsideCell < 0 || OutsideCell2 < 0) return;
        var hour = minute / 60f;
        var rate = hour is >= 6 and < 21 ? (hour is >= 7 and < 9 or >= 17 and < 19 ? 3f : 2f) : 0.5f;
        for (var dir = 0; dir < 2; dir++)
        {
            var n = (int)rate + (_throughRng.NextDouble() < rate - (int)rate ? 1 : 0);
            for (var k = 0; k < n; k++)
            {
                var (from, to) = dir == 0 ? (OutsideCell, OutsideCell2) : (OutsideCell2, OutsideCell);
                Traffic.Spawn(from, to, -1, _throughRng.NextDouble() < 0.35 ? KindTruck : KindCar, now);
                ThroughToday++;
            }
        }
    }
}
