using System.Text.Json;
using System.Text.Json.Serialization;

namespace OpenCity.Sim;

/// <summary>JSON save of the city. Vehicles in transit (buses and metro trains too) are not saved: travellers resume from where their trip started.</summary>
public static class SaveGame
{
    public const int FormatVersion = 1;
    /// <summary>How many numbers told what an interchange is while the cloverleaf was a cell longer at both ends.</summary>
    internal const int Shortened = 4;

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
        /// <summary>Rates of homes, shops and industry from when they could be set. Written at the one rate there is; not taken up on loading.</summary>
        public int[] Taxes { get; set; } = [];
        /// <summary>Likewise the rate per kind of industry, by <see cref="IndustryKind"/>; null in older saves.</summary>
        public int[]? IndustryTaxes { get; set; }
        public int Loans { get; set; }
        public int NegativeDays { get; set; }
        public bool Bankrupt { get; set; }
        public List<long> History { get; set; } = [];
        /// <summary>What each of the last whole days left over, how many were due at work and how many got there; and by stage the day it was reached on. Null in saves from before there were milestones.</summary>
        public List<long[]>? MilestoneWeek { get; set; }
        public int[]? MilestonesReached { get; set; }
        public List<ResidentData> Residents { get; set; } = [];
        /// <summary>Station pairs, from saves made before metro lines had trains; new saves write <see cref="Metro"/>.</summary>
        public List<int[]> MetroLines { get; set; } = [];
        public List<MetroLineData>? Metro { get; set; }
        /// <summary>Bus fields are null in saves made before buses existed.</summary>
        public List<int>? BusStops { get; set; }
        public List<BusLineData>? BusLines { get; set; }
        public List<int>? BusLanes { get; set; }
        /// <summary>Junctions where a street has priority: four times the cell, and 1 for the street from east to west, 2 for the one from north to south, 3 for both. Null where there are none.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<int>? Arterials { get; set; }
        /// <summary>Cells where the player laid a crosswalk, and where one that came by itself was taken away.</summary>
        public List<int>? Crosswalks { get; set; }
        public List<int>? NoCrosswalks { get; set; }
        /// <summary>Cells of walkway, and those with a footbridge over them. Null where there are none.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<int>? Walkways { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<int>? Footbridges { get; set; }
        /// <summary>Terrain, highway and density are null in saves made before they existed (flat land, one gate, all high density).</summary>
        public byte[]? Water { get; set; }
        public byte[]? LowDensity { get; set; }
        public List<int>? Highway { get; set; }
        public int? OutsideCell2 { get; set; }
        /// <summary>What was chosen at the last stage; null in saves from before there was a choice.</summary>
        public bool? MetroChosen { get; set; }
        public long MetroCredit { get; set; }
        public long TrainsOnCredit { get; set; }
        public int? OwnHighwayEnd { get; set; }
        /// <summary>The cells where the highway passes over a street; null in saves made before there were interchanges.</summary>
        public List<int>? Interchanges { get; set; }
        /// <summary>What each of them is: kind, whether it is turned, cells of street laid with it to the west and to the east, which of its shapes a cloverleaf has (0 if it is not said), and whether it lies across. Null if they are all diamonds.</summary>
        public List<int[]>? InterchangeKinds { get; set; }
        /// <summary>The middle cell and the size of each roundabout, and of a large one the lanes of the four roads that ran where its ring is; null in saves made before there were any.</summary>
        public List<int[]>? Roundabouts { get; set; }
        /// <summary>Elevated roads: cell, lanes and, if it is one-way, the direction. Null in saves made before there were any.</summary>
        public List<int[]>? Decks { get; set; }
        /// <summary>Ramps up to them: the cell each begins at, its direction, whether it leads down, 2 if it is at the side (1: on ground of its own there, as they used to be), lanes.</summary>
        public List<int[]>? Ramps { get; set; }
        /// <summary>Kind of industry per cell; null in saves made before industry had kinds (every industrial cell is manufacturing).</summary>
        public byte[]? Industry { get; set; }
        /// <summary>Commutes and lorry trips per kind of industry, by <see cref="IndustryKind"/>; null in older saves (an easy day).</summary>
        public IndustryData? IndustryTraffic { get; set; }
        /// <summary>[daily payment, days left] of each bond; null in saves made before bonds existed.</summary>
        public List<long[]>? Bonds { get; set; }
        /// <summary>Yesterday's income sets how much the city may borrow; 0 in older saves until the first midnight.</summary>
        public long LastIncome { get; set; }
        public long LastExpense { get; set; }
        /// <summary>Tax lost to thieves yesterday; 0 in older saves.</summary>
        public long TheftLoss { get; set; }
        /// <summary>Loads that left town since midnight, and what those of the last full day brought in; 0 in saves made before they paid.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public int ExportsToday { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public long LastExports { get; set; }
        /// <summary>What cars at car parks paid over the last full day; 0 in saves made before they did.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public long LastParking { get; set; }
        /// <summary>What shoppers from outside brought in over the last full day; 0 in saves made before there were any.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public long LastOutsideTrade { get; set; }
        /// <summary>What today's hours have paid in ahead of midnight; 0 in older saves.</summary>
        public long PaidToday { get; set; }
        /// <summary>What events have brought in since midnight and over the last full day; 0 in saves made before there were events.</summary>
        public long EventsToday { get; set; }
        public long LastEvents { get; set; }
        /// <summary>The events booked and held; null in saves made before there were any.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public SavedEvents? Events { get; set; }
        /// <summary>The takings of the event under way. Its guests on the road or inside are not saved: they are taken not to have come.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public SavedCrowd? Crowd { get; set; }
        /// <summary>The convention center; null in a city without one.</summary>
        public SavedFair? Fair { get; set; }
        /// <summary>The wholesale market; null in a city without one. Then what it and the night market brought in over the last full day.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public SavedWholesale? Wholesale { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public long LastWholesale { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public long LastNightMarket { get; set; }
        /// <summary>The freight station and the airport; null in a city without them. Then what they brought in over the last full day.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public SavedRail? Rail { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public SavedAirport? Airport { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public long LastRail { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public long LastAirport { get; set; }
        /// <summary>How happy the city is, and the protest under way; null before the first midnight with people, and in saves made before there was happiness.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public MoodData? Mood { get; set; }
        /// <summary>How the trips of today and yesterday ended, see <see cref="TripLog"/>, and the traffic they met, see <see cref="JamLog"/>. Null in saves made before that was kept.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public byte[]? Trips { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public byte[]? Jams { get; set; }
        /// <summary>See <see cref="SimWorld.NeedsParking"/>; not so in saves from before there were car parks, or with them turned off.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool Parking { get; set; }
    }

    public sealed class MoodData
    {
        /// <summary>At the last midnight and the one before.</summary>
        public float? Now { get; set; }
        public float? Before { get; set; }
        /// <summary>What commutes, health, leisure and utilities came to, 0..1.</summary>
        public float[] Parts { get; set; } = [];
        /// <summary>The closed road; null while nobody protests.</summary>
        public int[]? Cells { get; set; }
        public int Since { get; set; }
        /// <summary>A protest begins or ends the coming morning.</summary>
        public bool Turns { get; set; }
        /// <summary>Commute, health and leisure of the average home before the protest.</summary>
        public float[] Usual { get; set; } = [];
        /// <summary>The share of the residents or the staff without power or water at the last midnight.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public float Cut { get; set; }
        public long Loss { get; set; }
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
        /// <summary>How many run in the rush hours. Null where that is the same number, as in saves from before there were two.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? RushBuses { get; set; }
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
        public int BadDays { get; set; }
        /// <summary>See <see cref="LandState.GoodDays"/>; older saves start counting afresh.</summary>
        public int GoodDays { get; set; }
        public bool Abandoned { get; set; }
        /// <summary>See <see cref="LandState.MendedDays"/>; older saves start counting afresh.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public int MendedDays { get; set; }
        public int Seed { get; set; }
        public int Garbage { get; set; }
        /// <summary>Null in saves made before garbage existed: they get a fresh grace period.</summary>
        public int? LastCollectedDay { get; set; }
        public bool TrashPile { get; set; }
        /// <summary>See <see cref="PastDay.Capture"/>; null where there are none and in saves made before they were kept.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public byte[]? Past { get; set; }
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
        /// <summary>How the staff came in today and yesterday, by <see cref="ShopMode"/>. Null where nobody did, and in saves made before that was counted.</summary>
        public int[]? CameBy { get; set; }
        public int[]? CameByYesterday { get; set; }
        public float FreightMean { get; set; }
        public float FreightActual { get; set; }
        public int FreightTrips { get; set; }
        /// <summary>See <see cref="LastDay.Capture"/>; null in saves made before the hours were kept.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public float[]? HoursRead { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public float[]? Hours { get; set; }
        /// <summary>Malls, and the guests of the night market; null elsewhere and in saves made before malls counted their customers.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public MallData? Mall { get; set; }
        /// <summary>Null in saves made before buildings knew their density: what stands on low-density land and is still small was built that way.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? Low { get; set; }
        /// <summary>Logistics parks: restocking lorries sent today, and how much longer than on empty streets the last one took.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public int Deliveries { get; set; }
        /// <summary>Logistics parks: loads that left town today and yesterday.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public int Exports { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public int ExportsYesterday { get; set; }
        /// <summary>Shops and firms: thefts today that nobody stopped.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public int Thefts { get; set; }
        /// <summary>Shops and firms: people taken ill there today whom no ambulance reached.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public int Unsaved { get; set; }
        /// <summary>See <see cref="Building.Look"/>; null for what is not zoned, and in saves made before blocks had one.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? Look { get; set; }
        /// <summary>See <see cref="Building.OpenedDay"/>; null once it has a full day behind it, and in saves made before this was noted.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? OpenedDay { get; set; }
        /// <summary>Homes: see <see cref="CivicState.Leisure"/>. Null elsewhere, where it is full, and in saves made before people went on outings.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public float? Leisure { get; set; }
        /// <summary>Homes: see <see cref="HappinessState.Value"/>. Null where it has not been reckoned.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public float? Happiness { get; set; }
        /// <summary>Homes during a protest: commute, health, leisure and whether there were utilities (1) on the last day before it.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? Idle { get; set; }
        public float[]? HappyBefore { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public float? DeliveryRatio { get; set; }
        /// <summary>Factories: how much of the next lorry load is packed. Null before a firm has started, and in saves made before goods were counted.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public float? Packed { get; set; }
        /// <summary>Logistics parks: lorry loads waiting to go out of town, those just on their way there included, as lorries on the road are not saved.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public int Waiting { get; set; }
        /// <summary>See <see cref="ParkingDays"/>, in its order. Null where nobody has parked or tried to.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int[]? Parking { get; set; }
        /// <summary>Coach terminals: how many coaches it runs. Theirs and car parks: the road cell its stop is on, or where cars turn in. Null elsewhere.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? Coaches { get; set; }
        /// <inheritdoc cref="BusLineData.RushBuses"/>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? RushCoaches { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? Door { get; set; }
        /// <summary>Service points: loads that came by way of it since midnight.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? ServiceLoads { get; set; }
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
        /// <summary>People from outside the map, see <see cref="SavedMall"/>; null in saves made before any came. Those on the road or inside are not saved.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int[]? Outside { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public float? OutsideMinutes { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int[]? AfterWork { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int[]? Flown { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public float? FlightMinutes { get; set; }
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
        /// <summary>How long they last took to get to work, in game minutes, and by what, as <see cref="ShopMode"/>; left out in older saves.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public float Commute { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public byte? By { get; set; }
        /// <summary>The last stage of school finished, as <see cref="Schooling"/>; saves from before schooling have none.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public byte Schooled { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public byte StudyDays { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool Enrolled { get; set; }
        /// <summary>The day they began to wait for a seat; left out for whoever does not wait.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? Waiting { get; set; }
        /// <summary>At work: the building their car is parked at. At home: the one they have been promised a space at for their new job.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? Space { get; set; }
        /// <summary>The car they came in, shared by those with the same number; null for whoever was on the way home in it, and with <see cref="Space"/>.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? Car { get; set; }
        /// <summary>The building they last parked at to go to work, unless it is <see cref="Space"/>; null in older saves.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? Usual { get; set; }
        /// <summary>The car park they keep their car at who live on a walkway.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? HomeCar { get; set; }
    }

    public static void Save(SimWorld w, Stream s) => Save(Capture(w), s);

    internal static void Save(Data d, Stream s) => JsonSerializer.Serialize(s, d);

    public static SimWorld Load(Stream s)
    {
        var d = JsonSerializer.Deserialize<Data>(s) ?? throw new InvalidDataException("empty save");
        if (d.Version != FormatVersion) throw new InvalidDataException($"save version {d.Version}");
        return SimWorld.Restore(d);
    }

    /// <summary>All of it copied, so that it can be written while the city goes on.</summary>
    internal static Data Capture(SimWorld w)
    {
        w.LayAll();
        var d = new Data
        {
            Tick = w.Clock.Tick,
            Seed = w.Seed,
            OutsideCell = w.OutsideCell,
            Lanes = w.Roads.Lanes[..Grid.CellCount],
            OneWay = w.Roads.OneWay[..Grid.CellCount],
            Zones = w.Zones.Select(z => (byte)z).ToArray(),
            Money = w.Budget.Money,
            // nobody reads these any more; a game from before taxes were fixed still can
            Taxes = [TaxRules.Rate, TaxRules.Rate, TaxRules.Rate],
            IndustryTaxes = [.. Enumerable.Repeat(TaxRules.Rate, IndustrySpecs.Kinds)],
            Loans = w.Budget.Loans,
            NegativeDays = w.Budget.NegativeDays,
            Bankrupt = w.Budget.Bankrupt,
            History = [.. w.Budget.DailyHistory],
            MilestoneWeek = [.. w.Milestones.Week.Select(d => new[] { d.Net, d.Due, d.Came })],
            MilestonesReached = [.. w.Milestones.Reached],
            Metro = w.Transit.Metro.Capture().Select(l => new MetroLineData { Stations = l.Stops, Loop = l.Loop, Trains = l.Vehicles, Color = l.Color }).ToList(),
            BusStops = [.. w.Buses.Stops.Keys.Where(c => !w.Buses.IsOutside(c))],
            BusLines = w.Transit.Buses.Capture().Select(l => new BusLineData { Stops = l.Stops, Loop = l.Loop, Buses = l.Vehicles, RushBuses = l.Rush == l.Vehicles ? null : l.Rush, Color = l.Color }).ToList(),
            Crosswalks = [.. w.Crossings.Placed.Order()],
            NoCrosswalks = [.. w.Crossings.Taken.Order()],
            Walkways = w.Roads.WalkwayCells > 0 ? Enumerable.Range(0, Grid.CellCount).Where(i => w.Roads.Walkway[i]).ToList() : null,
            Footbridges = w.Crossings.Bridges.Count > 0 ? [.. w.Crossings.Bridges.Order()] : null,
            BusLanes = Enumerable.Range(0, Grid.CellCount).Where(i => w.Roads.BusLane[i]).ToList(),
            Arterials = w.CaptureArterials(),
            Water = w.HasWater ? w.Water.Select(b => (byte)(b ? 1 : 0)).ToArray() : null,
            LowDensity = w.LowDensity.Select(b => (byte)(b ? 1 : 0)).ToArray(),
            Highway = Enumerable.Range(0, Grid.CellCount).Where(i => w.Roads.Highway[i]).ToList(),
            OutsideCell2 = w.OutsideCell2,
            Interchanges = [.. w.Roads.Interchanges.Select(i => Grid.Index(i.Centre))],
            InterchangeKinds = [.. w.Roads.Interchanges.Select(i => new[] { (int)i.Kind, i.Turned ? 1 : 0, i.LaidWest, i.LaidEast, Interchange.Shapes - 1, i.Across ? 1 : 0, (int)i.Aloft })],
            Roundabouts = [.. w.Roads.Roundabouts.Select(r => (int[])[Grid.Index(r.Centre), (int)r.Size, .. r.Size == RoundaboutSize.Large ? w.Roads.Under(r) : []])],
            Decks = [.. Enumerable.Range(0, Grid.CellCount).Where(i => w.Roads.IsCovered(i) && !w.Roads.IsRamp(RoadNetwork.Deck(i)) && w.Roads.SlopeAt(RoadNetwork.Deck(i)) is null).Select(i => (Cell: i, Lanes: (int)w.Roads.Lanes[RoadNetwork.Deck(i)], Way: (int)w.Roads.OneWay[RoadNetwork.Deck(i)])).Select(k => k.Way < 0 ? new[] { k.Cell, k.Lanes } : [k.Cell, k.Lanes, k.Way])],
            Ramps = [.. w.Roads.Ramps.Select(r => new[] { Grid.Index(r.Start), (int)r.Way, r.Down ? 1 : 0, r.Side ? 2 : 0, r.Lanes })],
            Industry = w.Industry.Select(k => (byte)k).ToArray(),
            Bonds = w.Budget.Bonds.Select(b => new[] { b.Daily, b.DaysLeft }).ToList(),
            IndustryTraffic = w.CaptureIndustry(),
            LastIncome = w.Budget.LastIncome,
            LastExpense = w.Budget.LastExpense,
            TheftLoss = w.CrimeLossYesterday,
            ExportsToday = w.ExportsToday,
            LastExports = w.Budget.LastExports,
            LastParking = w.Budget.LastParking,
            LastOutsideTrade = w.Budget.LastOutsideTrade,
            PaidToday = w.Budget.PaidToday,
            EventsToday = w.Budget.EventsToday,
            LastEvents = w.Budget.LastEvents,
            Events = w.Bookings.Capture(),
            Crowd = w.Crowd.Capture(),
            Fair = w.CaptureFair(),
            Mood = w.CaptureMood(),
            Trips = w.Trips.Capture(),
            Jams = w.Jams.Capture(),
            Parking = w.NeedsParking,
        };
        w.CaptureLastStage(d);
        w.CaptureMarkets(d);
        w.CapturePorts(d);
        var travelling = w.Life.OnTheWayToWork();
        foreach (var b in w.Buildings)
        {
            if (b is null) continue;
            var (hoursRead, hours) = b.Kind is BuildingKind.Zoned or BuildingKind.NightMarket ? b.LastDay.Capture() : (null!, null!);
            d.Buildings.Add(new BuildingData
            {
                HoursRead = hoursRead, Hours = hours, Past = PastDay.Capture(b.Past),
                Id = b.Id, X = b.Cell.X, Y = b.Cell.Y, Size = b.Size, Kind = (byte)b.Kind, Zone = (byte)b.Zone, Level = b.Level,
                BadDays = b.BadDays, GoodDays = b.GoodDays, Abandoned = b.Abandoned, MendedDays = b.LandState.MendedDays, Seed = b.Seed,
                Garbage = b.Garbage, LastCollectedDay = b.LastCollectedDay, TrashPile = b.TrashPile,
                Attendance = b.Attendance, FreightRatio = b.FreightRatio, Exit = (byte)b.Exit, CommuteYesterday = b.CommuteYesterday, TaxPaid = b.TaxPaid,
                Arrivals = b.ArrivalsToday, Due = Math.Max(0, b.DueToday - travelling.GetValueOrDefault(b.Id)), Idle = b.IdleToday > 0 ? b.IdleToday : null, CommuteSum = b.CommuteSumToday, CommuteCount = b.CommuteCountToday,
                CameBy = b.CameBy.Any(n => n > 0) ? [.. b.CameBy] : null, CameByYesterday = b.CameByYesterday.Any(n => n > 0) ? [.. b.CameByYesterday] : null,
                FreightMean = b.FreightMean, FreightActual = b.FreightActualToday, FreightTrips = b.FreightTripsToday,
                Low = b.Zone == ZoneType.Commercial ? b.Low : null,
                Deliveries = b.DeliveriesToday,
                Coaches = w.Buses.CoachesOf(b.Id)?.Buses, RushCoaches = w.Buses.CoachesOf(b.Id) is { } coaches && coaches.RushBuses != coaches.Buses ? coaches.RushBuses : null, Door = b.Kind == BuildingKind.CoachTerminal || Specs.IsCarPark(b.Kind) ? b.AccessCell : null,
                Parking = w.CaptureParking(b.Id),
                ServiceLoads = b.ServiceState.LoadsToday > 0 ? b.ServiceState.LoadsToday : null,
                Exports = b.ExportsToday, ExportsYesterday = b.ExportsYesterday,
                Thefts = b.CivicState.GotAway,
                Unsaved = b.CivicState.Unsaved,
                Look = b.Look < 0 ? null : b.Look,
                OpenedDay = b.HasFullDay(w.Clock.Day) ? null : b.OpenedDay,
                Leisure = b.CivicState.Leisure == 1f ? null : b.CivicState.Leisure,
                Happiness = b.Happiness.Value < 0 ? null : b.Happiness.Value,
                HappyBefore = b.Happiness.Before is { } day ? [day.Commute, day.Health, day.Leisure, day.AtWork] : null,
                Packed = b.Packed < 0 ? null : b.Packed,
                Waiting = b.FirmState.Waiting + b.FirmState.Leaving,
                DeliveryRatio = b.LastDeliveryRatio == 1f ? null : b.LastDeliveryRatio,
                Mall = (b.IsMall || b.Kind == BuildingKind.NightMarket) && b.MallState.Capture() is var m ? new() { Stock = m.Stock, Empty = m.Empty, Loads = m.Loads, Recent = m.Recent, Today = m.Today, Yesterday = m.Yesterday, OpenAllDay = m.OpenAllDay, Grace = m.Grace, WeakDays = m.WeakDays, Outside = m.Outside, OutsideMinutes = m.OutsideMinutes, AfterWork = m.AfterWork, Flown = m.Flown, FlightMinutes = m.FlightMinutes } : null,
            });
        }
        foreach (var r in w.Life.Capture())
        {
            var (space, car) = w.SpaceToKeep(r);
            d.Residents.Add(new ResidentData
            {
                Space = space, Car = car, Usual = w.UsualSpaceToKeep(r) is var usual && usual == space ? null : usual, HomeCar = w.HomeCarToKeep(r.Token),
                Home = r.Home, Job = r.Job, WorkMinute = r.WorkMinute, HomeMinute = r.HomeMinute, Worker = r.Worker, State = (byte)r.State, Drive = (byte)MathF.Round(r.Drive), Commute = MathF.Round(r.Commute, 1), By = (byte?)r.WorkRide,
                Schooled = (byte)r.Schooled, StudyDays = r.StudyDays, Enrolled = r.Enrolled, Waiting = r.WaitingSince < 0 ? null : r.WaitingSince,
            });
        }
        return d;
    }
}
