using System.Text.Json;
using System.Text.Json.Serialization;

namespace OpenCity.Sim;

/// <summary>JSON save of the city. Vehicles in transit (buses and metro trains too) are not saved: travellers resume from where their trip started.</summary>
public static class SaveGame
{
    public const int FormatVersion = 1;

    public sealed class Data
    {
        public int Version { get; set; } = FormatVersion;
        public long Tick { get; set; }
        public int Seed { get; set; }
        public int OutsideCell { get; set; }
        public byte[] Lanes { get; set; } = [];
        public sbyte[] OneWay { get; set; } = [];
        public byte[] Zones { get; set; } = [];
        public List<BuildingData> Buildings { get; set; } = [];
        public long Money { get; set; }
        public int[] Taxes { get; set; } = [];
        /// <summary>Rate per kind of industry, by <see cref="IndustryKind"/>; null in older saves, where Taxes[2] applies to all.</summary>
        public int[]? IndustryTaxes { get; set; }
        public int Loans { get; set; }
        public int NegativeDays { get; set; }
        public bool Bankrupt { get; set; }
        public List<long> History { get; set; } = [];
        public List<ResidentData> Residents { get; set; } = [];
        /// <summary>Station pairs, from saves made before metro lines had trains; new saves write <see cref="Metro"/>.</summary>
        public List<int[]> MetroLines { get; set; } = [];
        public List<MetroLineData>? Metro { get; set; }
        /// <summary>Bus fields are null in saves made before buses existed.</summary>
        public List<int>? BusStops { get; set; }
        public List<BusLineData>? BusLines { get; set; }
        public List<int>? BusLanes { get; set; }
        /// <summary>Terrain, highway and density are null in saves made before they existed (flat land, one gate, all high density).</summary>
        public byte[]? Water { get; set; }
        public byte[]? LowDensity { get; set; }
        public List<int>? Highway { get; set; }
        public int? OutsideCell2 { get; set; }
        /// <summary>Kind of industry per cell; null in saves made before industry had kinds (every industrial cell is manufacturing).</summary>
        public byte[]? Industry { get; set; }
        /// <summary>Commutes and lorry trips per kind of industry, by <see cref="IndustryKind"/>; null in older saves (an easy day).</summary>
        public IndustryData? IndustryTraffic { get; set; }
        /// <summary>[daily payment, days left] of each bond; null in saves made before bonds existed.</summary>
        public List<long[]>? Bonds { get; set; }
        /// <summary>Yesterday's income sets how much the city may borrow; 0 in older saves until the first midnight.</summary>
        public long LastIncome { get; set; }
        public long LastExpense { get; set; }
        /// <summary>What today's hours have paid in ahead of midnight; 0 in older saves.</summary>
        public long PaidToday { get; set; }
    }

    public sealed class IndustryData
    {
        public float[] CommuteYesterday { get; set; } = [];
        public float[] FreightYesterday { get; set; } = [];
        public float[] CommuteSum { get; set; } = [];
        public int[] CommuteCount { get; set; } = [];
    }

    public sealed class BusLineData
    {
        public int[] Stops { get; set; } = [];
        public bool Loop { get; set; }
        public int Buses { get; set; }
        public int Color { get; set; }
    }

    public sealed class MetroLineData
    {
        /// <summary>Station building ids.</summary>
        public int[] Stations { get; set; } = [];
        public bool Loop { get; set; }
        public int Trains { get; set; }
        public int Color { get; set; }
    }

    public sealed class BuildingData
    {
        public int Id { get; set; }
        public int X { get; set; }
        public int Y { get; set; }
        public int Size { get; set; }
        public byte Kind { get; set; }
        public byte Zone { get; set; }
        public byte Level { get; set; }
        public float LandValue { get; set; }
        public float? OwnValue { get; set; }
        public int BadDays { get; set; }
        public bool Abandoned { get; set; }
        public int AbandonedDays { get; set; }
        public int Seed { get; set; }
        public int Garbage { get; set; }
        /// <summary>Null in saves made before garbage existed: they get a fresh grace period.</summary>
        public int? LastCollectedDay { get; set; }
        public bool TrashPile { get; set; }
        // yesterday's traffic and today's so far: without them every load would be a day without congestion
        public float Attendance { get; set; } = 1f;
        public float FreightRatio { get; set; } = 1f;
        public byte Exit { get; set; }
        public float CommuteYesterday { get; set; }
        public long TaxPaid { get; set; }
        public int Arrivals { get; set; }
        public int Due { get; set; }
        public float CommuteSum { get; set; }
        public int CommuteCount { get; set; }
        public float FreightMean { get; set; }
        public float FreightActual { get; set; }
        public int FreightTrips { get; set; }
        /// <summary>Malls only; null elsewhere and in saves made before malls counted their customers.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public MallData? Mall { get; set; }
        /// <summary>Null in saves made before buildings knew their density: what stands on low-density land and is still small was built that way.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? Low { get; set; }
        /// <summary>Logistics parks: restocking lorries sent today, and how much longer than on empty streets the last one took.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public int Deliveries { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public float? DeliveryRatio { get; set; }
    }

    public sealed class MallData
    {
        /// <summary>Shares on the shelves; null in saves made before malls were supplied: such a mall loads full. Lorries on their way are not saved.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? Stock { get; set; }
        /// <summary>Customers sent home empty-handed: today so far, yesterday.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int[]? Empty { get; set; }
        /// <summary>Lorries that arrived: from outside today, from parks today, from outside over the last 3 days, from parks over the last 3 days. Omitted when all zero.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int[]? Loads { get; set; }
        /// <summary>Customers on the last full days, newest first.</summary>
        public int[] Recent { get; set; } = [];
        /// <summary>Customers by <see cref="ShopMode"/>, today so far and yesterday.</summary>
        public int[] Today { get; set; } = [];
        public int[] Yesterday { get; set; } = [];
        public bool OpenAllDay { get; set; }
        public int Grace { get; set; }
        public int WeakDays { get; set; }
    }

    public sealed class ResidentData
    {
        public int Home { get; set; }
        public int Job { get; set; }
        public short WorkMinute { get; set; }
        public short HomeMinute { get; set; }
        public bool Worker { get; set; }
        public byte State { get; set; }
        /// <summary>How long the last drive to work took, in whole game minutes.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public byte Drive { get; set; }
    }

    public static void Save(SimWorld w, Stream s) => JsonSerializer.Serialize(s, Capture(w));

    public static SimWorld Load(Stream s)
    {
        var d = JsonSerializer.Deserialize<Data>(s) ?? throw new InvalidDataException("empty save");
        if (d.Version != FormatVersion) throw new InvalidDataException($"save version {d.Version}");
        return SimWorld.Restore(d);
    }

    private static int[]? SaveLoads(Building b)
    {
        int[] loads = [b.OutsideLoadsToday, b.ParkLoadsToday, .. Pad3(b.RecentOutsideLoads), .. Pad3(b.RecentParkLoads)];
        return loads.All(n => n == 0) ? null : loads;
    }

    private static IEnumerable<int> Pad3(int[] recent) => recent.Take(3).Concat(Enumerable.Repeat(0, 3)).Take(3);

    internal static Data Capture(SimWorld w)
    {
        var d = new Data
        {
            Tick = w.Clock.Tick,
            Seed = w.Seed,
            OutsideCell = w.OutsideCell,
            Lanes = (byte[])w.Roads.Lanes.Clone(),
            OneWay = (sbyte[])w.Roads.OneWay.Clone(),
            Zones = w.Zones.Select(z => (byte)z).ToArray(),
            Money = w.Budget.Money,
            Taxes = [w.Budget.TaxR, w.Budget.TaxC, w.Budget.TaxI],
            IndustryTaxes = [.. w.Budget.IndustryTax],
            Loans = w.Budget.Loans,
            NegativeDays = w.Budget.NegativeDays,
            Bankrupt = w.Budget.Bankrupt,
            History = [.. w.Budget.DailyHistory],
            Metro = w.Transit.Metro.Capture().Select(l => new MetroLineData { Stations = l.Stops, Loop = l.Loop, Trains = l.Vehicles, Color = l.Color }).ToList(),
            BusStops = [.. w.Buses.Stops.Keys],
            BusLines = w.Transit.Buses.Capture().Select(l => new BusLineData { Stops = l.Stops, Loop = l.Loop, Buses = l.Vehicles, Color = l.Color }).ToList(),
            BusLanes = Enumerable.Range(0, Grid.CellCount).Where(i => w.Roads.BusLane[i]).ToList(),
            Water = w.HasWater ? w.Water.Select(b => (byte)(b ? 1 : 0)).ToArray() : null,
            LowDensity = w.LowDensity.Select(b => (byte)(b ? 1 : 0)).ToArray(),
            Highway = Enumerable.Range(0, Grid.CellCount).Where(i => w.Roads.Highway[i]).ToList(),
            OutsideCell2 = w.OutsideCell2,
            Industry = w.Industry.Select(k => (byte)k).ToArray(),
            Bonds = w.Budget.Bonds.Select(b => new[] { b.Daily, b.DaysLeft }).ToList(),
            IndustryTraffic = w.CaptureIndustry(),
            LastIncome = w.Budget.LastIncome,
            LastExpense = w.Budget.LastExpense,
            PaidToday = w.Budget.PaidToday,
        };
        var p = w.People;
        // people on their way to work resume at home and do not set out again today, so nobody is waiting for them
        var travelling = new Dictionary<int, int>();
        for (var r = 0; r < p.Capacity; r++)
            if (p.Alive[r] && p.State[r] == ResidentState.ToWork && p.Job[r] >= 0) travelling[p.Job[r]] = travelling.GetValueOrDefault(p.Job[r]) + 1;
        foreach (var b in w.Buildings)
        {
            if (b is null) continue;
            d.Buildings.Add(new BuildingData
            {
                Id = b.Id, X = b.Cell.X, Y = b.Cell.Y, Size = b.Size, Kind = (byte)b.Kind, Zone = (byte)b.Zone, Level = b.Level,
                LandValue = b.LandValue, OwnValue = b.OwnValue, BadDays = b.BadDays, Abandoned = b.Abandoned, AbandonedDays = b.AbandonedDays, Seed = b.Seed,
                Garbage = b.Garbage, LastCollectedDay = b.LastCollectedDay, TrashPile = b.TrashPile,
                Attendance = b.Attendance, FreightRatio = b.FreightRatio, Exit = (byte)b.Exit, CommuteYesterday = b.CommuteYesterday, TaxPaid = b.TaxPaid,
                Arrivals = b.ArrivalsToday, Due = Math.Max(0, b.DueToday - travelling.GetValueOrDefault(b.Id)), CommuteSum = b.CommuteSumToday, CommuteCount = b.CommuteCountToday,
                FreightMean = b.FreightMean, FreightActual = b.FreightActualToday, FreightTrips = b.FreightTripsToday,
                Low = b.Zone is ZoneType.Residential or ZoneType.Commercial ? b.Low : null,
                Deliveries = b.DeliveriesToday,
                DeliveryRatio = b.LastDeliveryRatio == 1f ? null : b.LastDeliveryRatio,
                Mall = b.IsMall ? new() { Stock = b.Stock, Empty = [b.EmptyToday, b.EmptyYesterday], Loads = SaveLoads(b), Recent = [.. b.RecentCustomers], Today = [.. b.ArrivedBy], Yesterday = [.. b.ArrivedByYesterday], OpenAllDay = b.OpenAllDay, Grace = b.Grace, WeakDays = b.WeakDays } : null,
            });
        }
        for (var r = 0; r < p.Capacity; r++)
        {
            if (!p.Alive[r]) continue;
            // travellers are saved as being at their trip's origin
            var st = p.State[r] switch
            {
                ResidentState.ToWork => ResidentState.Home,
                ResidentState.ToHome => ResidentState.Work,
                ResidentState.ToShop or ResidentState.Shop or ResidentState.FromShop => ResidentState.Home,
                var x => x,
            };
            d.Residents.Add(new ResidentData
            {
                Home = p.Home[r], Job = p.Job[r], WorkMinute = p.WorkMinute[r], HomeMinute = p.HomeMinute[r], Worker = p.Worker[r], State = (byte)st, Drive = (byte)MathF.Round(p.LastDrive[r]),
            });
        }
        return d;
    }
}
