using System;
using System.Collections.Generic;
using System.Linq;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>Copy of the numbers the HUD shows, taken under the sim lock once per frame.</summary>
public sealed class HudData
{
    public long Money, Income, Expense;
    public double UpkeepFactor = 1;
    public int Population, Jobs, Day, Loans;
    public double Hour;
    /// <summary>How happy the residents are, today and a day before; null until it has been reckoned. Then what commute, health, leisure and utilities came to, 0..1.</summary>
    public float? Happiness, HappinessBefore;
    public readonly float[] HappinessParts = new float[4];
    public Protest? Protest;
    /// <summary>Whom the player listens to, set by the tray that is open, and what they go by.</summary>
    public Adviser? Asked;
    public Advice Advice;
    /// <summary>Why the demands that adviser speaks of are what they are, and what to do about them.</summary>
    public readonly System.Collections.Generic.List<WantNote> Wants = [];
    public WantAdvice Tip;
    public float DemandR, DemandC, DemandCorner;
    public readonly float[] DemandKind = new float[IndustrySpecs.Kinds];
    public long Tick;
    public bool Bankrupt;
    /// <summary>Whether there is a step to take back.</summary>
    public bool CanUndo;
    public int NegativeDays;
    /// <summary>Metro bonds: paid per day, owed in all, and days until the longest one is paid off.</summary>
    public long BondDaily, BondOwed;
    public int BondDays;
    public readonly List<long> History = new();
    /// <summary>What a day has left over and the share of people who got to work (below 0 when nobody was due), going by the last week, and whether that week is whole.</summary>
    public long WeekNet;
    public float WeekAtWork = -1;
    public bool WeekWhole;
    /// <summary>What each stage was used for (<see cref="SimWorld.Chosen"/>).</summary>
    public readonly int[] Chosen = new int[Milestones.Goals.Length];
    public bool MetroOpen;
    public long MetroCredit;
    /// <summary>The day each milestone was reached on, 0 for those still ahead.</summary>
    public readonly int[] Reached = new int[Milestones.Goals.Length];
    public readonly List<SimEvent> Events = new();
    /// <summary>The events to come and those held, the one under way and how many have got in, and the lot it is held on (none for an election).</summary>
    public readonly List<Booking> Booked = new();
    public readonly List<EventReport> Held = new();
    public Booking? EventOn;
    public int EventAdmitted, EventPlanned;
    public (Int2 Cell, int Size)? EventAt;
    /// <summary>What events brought in over the last full day.</summary>
    public long EventTakings;
    /// <summary>Where events are held, if anywhere, and whether there is such a place but no car gets to it.</summary>
    public (BuildingKind Kind, Int2 Cell, int Size)? EventVenue;
    public bool EventVenueCutOff;
    /// <summary>What the player is about to book, set by the tray; <see cref="EventDays"/> then says for each day that could be booked what stands in the way.</summary>
    public (EventKind Kind, EventSize Size)? EventPick;
    /// <summary>The lots of <see cref="Booked"/>, one for each; none for an election at the schools.</summary>
    public readonly List<(Int2 Cell, int Size)?> BookedAt = [];
    public readonly BookRefusal[] EventDays = new BookRefusal[EventPanel.Days];
    public BuildingInfo? Selected;
    public LineInfo? Line;
    /// <summary>Whether the player wants people to need a space for the car in this city.</summary>

    public sealed class LineInfo
    {
        public int Id, Color, Buses, Riders, Waiting;
        /// <summary>Bus lines only: how many run in the rush hours, and the minutes between them then.</summary>
        public int RushBuses;
        public float RushHeadway;
        public long Upkeep;
        public float PeakLoad, AvgLoad, HeadwayMinutes;
        public bool Broken;
        /// <summary>People waiting at each stop, in the line's order.</summary>
        public readonly List<int> Stops = new();
        /// <summary>A metro line (Buses then counts its trains), not a bus line.</summary>
        public bool Metro;
        /// <summary>Metro only: yesterday's fares and full cost, the passengers who paid, and how many would cover the cost.</summary>
        public long Income, Cost;
        public int PaidRiders, BreakEven;
    }

    public sealed class BuildingInfo
    {
        public int Id;
        public ZoneType Zone;
        public BuildingKind Kind;
        public int Level, Occupants, Capacity;
        /// <summary>Share of its staff who came over the last 24 hours, below 0 when nobody was due.</summary>
        public float Attendance = -1;
        public bool Powered, Watered, Sewered, TrashPile, Abandoned;
        /// <summary>Derelict: good days in a row so far, on which what drove everybody out was mended.</summary>
        public int MendedDays;
        public IndustryKind Industry;
        /// <summary>What it still lacks for its next level.</summary>
        public UpgradeNeed Needs;
        /// <summary>People who came to work or shop around it over the last 24 hours, and how many the third level takes.</summary>
        public int Bustle, BustleNeeded;
        /// <summary>How happy the people of a home have to be to do without that; above 1 when nothing makes up for it.</summary>
        public float GladNeeded = 2;
        /// <summary>The central park: people in it now, and the apartments at the last level next to it.</summary>
        public (int Now, int Room, int Towers)? Landmark;
        /// <summary>The convention center: the last fair, the next one (the day as shown), the one under way, and how far it is from outside.</summary>
        public (FairDay? Last, int Next, (int In, int Of)? On, float Minutes)? Fair;
        /// <summary>The night market: people in it now, those of last night, by the way they came, and those who found it closed or full.</summary>
        public (int Now, int Last, int[] Ways, int Missed, bool Open)? Night;
        /// <summary>The wholesale market: loads that got to a mall in time last night and too late, and what the city gets for them.</summary>
        public (int InTime, int Late, long Income)? Wholesale;
        /// <summary>The freight station: places taken today, lorries that brought goods to it yesterday and that took some into town, and what the city got for it.</summary>
        public (int Taken, int Out, int In, long Income)? Rail;
        /// <summary>The airport: who landed yesterday, how they went on, and what they spent.</summary>
        public (int Landed, int[] Ways, long Income)? Flights;
        /// <summary>Good days still to come before the building may grow, 0 = any night now; -1 when it cannot grow at all.</summary>
        public int GoodDaysToGo = -1;
        public ExitReason Exit;
        /// <summary>What the map of this building can show; empty for land and public buildings.</summary>
        public TripView[] Views = [];
        /// <summary>Derelict: the bad days that led up to it, the oldest first; empty when none were kept.</summary>
        public PastDay[] Past = [];
        /// <summary>How much longer than on empty streets its lorries took over the last 24 hours, below 0 when none went out.</summary>
        public float FreightRatio = -1;
        /// <summary>Over the last 24 hours it was nobody taking its goods that held it up, more than the roads.</summary>
        public bool Unshipped;
        /// <summary>Top-left cell and side of the lot.</summary>
        public Int2 Cell;
        public int Size, Upkeep;
        /// <summary>A small building on low-density land.</summary>
        public bool Low;
        /// <summary>Average commute over the last 24 hours in game minutes; schooling reaching this home per stage (0..1); park lift.</summary>
        public float Commute, Elementary, HighSchool, University, Park;
        /// <summary>Homes: share of its people who got out yesterday, and how much they have been getting out lately (0..1). Parks: people sent away yesterday because it was full.</summary>
        public float OutShare = 1, Leisure = 1;
        public int TurnedAway;
        /// <summary>Homes: how happy the people are, below 0 when it has not been reckoned.</summary>
        public float Happiness = -1;
        /// <summary>People block the road at the door, so no tax is paid.</summary>
        public bool InProtest;
        /// <summary>Police, fire and health cover at the lot (0..1); NeedsServices = the city is big enough to miss them.</summary>
        public float Police, Fire, Clinic;
        public bool NeedsServices;
        /// <summary>Hand-placed buildings: how much of their capacity is in use (may pass 1), or -1 when that means nothing.</summary>
        public float Use = -1;
        /// <summary>Shops: the tax paid yesterday. Homes: a corner shop in business is near.</summary>
        public long Tax;
        public bool ShopNear;
        /// <summary>Malls: yesterday's customers (-1 before the first full day), how many it needs, and how they came, by <see cref="ShopMode"/>.</summary>
        public bool Mall;
        public int Customers = -1, CustomersNeeded;
        /// <summary>Malls: people from outside the map who bought something, besides those.</summary>
        public int Outsiders;
        /// <summary>People without schooling, who bring trouble with them; see <see cref="SimWorld.UnschooledAt"/>.</summary>
        public int Unschooled;
        public int[] ArrivedBy = [0, 0, 0, 0];
        /// <summary>Workplaces: how yesterday's staff came in, by <see cref="ShopMode"/>. Homes: how those who live there last got to work.</summary>
        public int[] CameBy = new int[ShopModes.ToWork];
        /// <summary>The staff who live in the city, and those who live off the map; null where nobody works.</summary>
        public int[]? StaffFrom;
        /// <summary>Schools: their stage in the whole city.</summary>
        public SchoolCount? School;
        /// <summary>Homes: how many of those who live there have got how far at school, by <see cref="Schooling"/>.</summary>
        public int[]? Schooled;
        /// <summary>Firms that ask for schooling: what they ask for, and how many posts stand open for want of it.</summary>
        public Schooling Wanted;
        public int Short;
        /// <summary>Such a firm with a university nearby.</summary>
        public bool Campus;
        /// <summary>Customers over the last days against what it needs, and the days until it may shrink or close; -1 when it is in no danger.</summary>
        public float CustomerRate = 1;
        public int DaysToShrink = -1;
        /// <summary>Malls: shares on the shelves and the most they hold, the part of the last three days' lorries that came from outside the map (0..1; 0 with none), and yesterday's customers sent home empty-handed.</summary>
        public int Stock, StockCap, LeftEmpty;
        public float OutsideShare;
        /// <summary>Whether any lorry arrived over the last three days, so the shares above mean something.</summary>
        public bool HasLoads;
        /// <summary>Malls: why people find the shelves empty, when they do; and how many found something, a first day that is not over included.</summary>
        public StockTrouble StockTrouble;
        public int Served;
        /// <summary>See <see cref="Building.HasYesterday"/> and <see cref="Building.HasFullDay"/>.</summary>
        public bool HasYesterday, HasFullDay;
        /// <summary>Logistics parks: loads waiting to go out of town and the most there is room for, lorries busy and in all, how many malls they went to today, and loads that left town yesterday.</summary>
        public int Waiting, WaitingCap, LorriesBusy, Lorries, ServedMalls, Exports;
        /// <summary>Coach terminals: how their coaches do.</summary>
        public CoachReport? Coaches;
        /// <summary>The spaces for cars at a building; null where there are none, and in a city that does not look for them, but for a car park.</summary>
        public ParkingReport? Parking;
        /// <summary>Free spaces at the car parks one can walk from; null where there is no car park.</summary>
        public int? SpacesNear;
        /// <summary>At a car park: cars of people who live on walkways around. At a home on one: how many who live there have a car at a car park.</summary>
        public int HomeCars;
        public bool OnWalkway;
        /// <summary>A car park with a stop or a station in walking reach that something runs from.</summary>
        public bool HasRides;
        /// <summary>Open jobs nobody takes for want of a space.</summary>
        public int NobodyCanTake;
        /// <summary>Buildings that only a walkway leads to: what keeps goods from them; null for the rest. And the loads a mall got by handcart today.</summary>
        public ServiceTrouble? Service;
        public int ServiceLoads;
        /// <summary>Service points: loads today, garbage waiting for the truck, and the buildings it is there for.</summary>
        public (int Loads, int Garbage, int Serves)? Point;
        /// <summary>Car parks: whether people need spaces, or will from the next midnight on; and that no car gets in from the street.</summary>
        public bool NeedsParking, NoDoor;
    }

    /// <summary>What was last counted among all residents for the selected building, and for which state of the city: counting them again every frame would be a waste.</summary>
    private (int Building, long City) _counted = (-1, -1);
    private SchoolCount? _school;
    private int[]? _schooled;
    private int[] _waysToWork = [];
    private readonly List<int> _stations = [], _stops = [];

    private void CountResidentsFor(SimWorld w, Building b)
    {
        if (_counted == (b.Id, w.CityVersion)) return;
        _counted = (b.Id, w.CityVersion);
        _school = b.Kind switch
        {
            BuildingKind.ElementarySchool => w.SchoolCount(Schooling.Elementary),
            BuildingKind.HighSchool => w.SchoolCount(Schooling.HighSchool),
            BuildingKind.University => w.SchoolCount(Schooling.University),
            _ => null,
        };
        _schooled = b is { Kind: BuildingKind.Zoned, Zone: ZoneType.Residential, Abandoned: false } ? w.SchoolingOf(b) : null;
        _waysToWork = _schooled is not null ? w.WaysToWork(b) : [];
    }

    private static float UseOf(SimWorld w, Building b, SchoolCount? school)
    {
        int Count(BuildingKind k)
        {
            var n = 0;
            foreach (var x in w.Buildings) if (x is not null && x.Kind == k) n++;
            return n;
        }
        float Plants(int spare) => 1 - spare / (float)(Count(b.Kind) * Specs.UtilityCapacity);
        float Pupils() => school is { Seats: > 0 } s ? s.Studying / (float)s.Seats : 0;
        float Served(int serves) => w.ServiceLoad / (float)(Count(b.Kind) * serves);
        return b.Kind switch
        {
            BuildingKind.PowerPlant => Plants(w.PowerSpare),
            BuildingKind.WaterPump => Plants(w.WaterSpare),
            BuildingKind.SewagePlant => Plants(w.SewerSpare),
            BuildingKind.GarbageDump => b.CollectedToday / (float)Specs.DumpDailyCapacity,
            BuildingKind.ElementarySchool or BuildingKind.HighSchool or BuildingKind.University => Pupils(),
            BuildingKind.PoliceStation => Served(Specs.PoliceServes),
            BuildingKind.FireStation => Served(Specs.FireStationServes),
            BuildingKind.Clinic => Served(Specs.ClinicServes),
            var k when Specs.IsPark(k) => b.VisitorsNow / (float)Specs.ParkCapacity(k),
            _ => -1,
        };
    }

    /// <summary>Of those services: how many more stations it takes, where it is only their staff that does not go round.</summary>
    public readonly Dictionary<BuildingKind, int> Short = [];
    /// <summary>The services the toolbar has a button for, with the share of the people each fails.</summary>
    public readonly Dictionary<BuildingKind, float> LeftOut = new() { [BuildingKind.PoliceStation] = 0, [BuildingKind.FireStation] = 0, [BuildingKind.Clinic] = 0, [BuildingKind.ElementarySchool] = 0 };

    public void Capture(SimWorld w, Int2? selected, int selectedLine, int selectedMetro = -1)
    {
        Money = w.Budget.Money;
        Income = w.Budget.LastIncome;
        Expense = w.Budget.LastExpense;
        UpkeepFactor = w.UpkeepFactor;
        Population = w.Population;
        Jobs = w.Jobs;
        (Happiness, HappinessBefore, Protest) = (w.CityHappiness, w.CityHappinessBefore, w.ProtestNow);
        (HappinessParts[0], HappinessParts[1], HappinessParts[2], HappinessParts[3]) = w.HappinessParts;
        foreach (var k in LeftOut.Keys) (LeftOut[k], Short[k]) = (w.Unserved(k), w.LeftOut(k) > CivicSpecs.LeftOutTolerated ? 0 : w.StationsShort(k));
        Day = w.Clock.Day + 1;
        Hour = w.Clock.HourOfDay;
        DemandR = w.DemandR;
        DemandC = w.DemandC;
        DemandCorner = w.DemandCorner;
        foreach (var k in IndustrySpecs.All) DemandKind[(int)k] = w.IndustryDemand(k);
        Tick = w.Clock.Tick;
        if (Asked is { } who)
        {
            Advice = w.AdviceFrom(who);
            Tip = w.TipFrom(who);
            Wants.Clear();
            foreach (var want in SimWorld.WantsOf(who)) Wants.Add(w.Explain(want));
        }
        Loans = w.Budget.Loans;
        Bankrupt = w.Budget.Bankrupt;
        CanUndo = w.UndoCells is not null;
        NegativeDays = w.Budget.NegativeDays;
        BondDaily = w.Budget.BondDaily;
        BondOwed = w.Budget.BondOutstanding;
        BondDays = 0;
        foreach (var bond in w.Budget.Bonds) BondDays = Math.Max(BondDays, bond.DaysLeft);
        History.Clear();
        History.AddRange(w.Budget.DailyHistory);
        (WeekNet, WeekAtWork, WeekWhole) = (w.Milestones.Net, (float)(w.Milestones.AtWork ?? -1), w.Milestones.Counts);
        w.Milestones.Reached.CopyTo(Reached, 0);
        for (var i = 0; i < Chosen.Length; i++) Chosen[i] = w.Chosen(i);
        (MetroOpen, MetroCredit) = (w.MetroOpen, w.MetroCredit);
        Events.Clear();
        Events.AddRange(w.Events);
        w.Events.Clear();
        Booked.Clear();
        Booked.AddRange(w.Bookings.Booked);
        Held.Clear();
        Held.AddRange(w.Bookings.Recent);
        EventOn = w.Crowd.Running;
        (EventAdmitted, EventPlanned) = (w.Crowd.Admitted, w.Crowd.Planned);
        BookedAt.Clear();
        foreach (var booked in Booked) BookedAt.Add(LotOf(booked));
        EventAt = EventOn is { } on ? LotOf(on) : null;
        EventTakings = w.Budget.LastEvents;

        (Int2, int)? LotOf(in Booking on) => on.Venue >= 0 && on.Venue < w.Buildings.Count && w.Buildings[on.Venue] is { } lot ? (lot.Cell, lot.Size) : null;

        EventVenue = w.EventVenue is { } hall ? (hall.Kind, hall.Cell, hall.Size) : null;
        EventVenueCutOff = EventVenue is null && w.Signature is not null;
        if (EventPick is { } pick)
            for (var i = 0; i < EventDays.Length; i++) EventDays[i] = w.CanBook(pick.Kind, pick.Size, w.Clock.Day + EventSpecs.BookFromDays + i);
        Line = null;
        if (selectedLine >= 0 && w.Buses.Line(selectedLine) is { } line)
        {
            var waiting = 0;
            foreach (var stopCell in line.Stops)
                if (w.Buses.Stops.TryGetValue(stopCell, out var stop)) waiting += stop.Waiting;
            Line = new LineInfo
            {
                Id = line.Id, Color = line.Color, Buses = line.Buses, RushBuses = line.RushBuses, Waiting = waiting, Broken = line.Broken,
                Riders = Math.Max(line.RidersToday, line.RidersYesterday),
                PeakLoad = Math.Max(line.PeakLoadToday, line.PeakLoadYesterday),
                AvgLoad = line.AvgLoadToday > 0 ? line.AvgLoadToday : line.AvgLoadYesterday,
                HeadwayMinutes = w.BusHeadwayMinutes(line), RushHeadway = w.BusHeadwayMinutes(line, atRush: true), Upkeep = line.Upkeep,
            };
            foreach (var stopCell in line.Stops) Line.Stops.Add(w.Buses.Stops.TryGetValue(stopCell, out var stop) ? stop.Waiting : 0);
        }
        if (Line is null && selectedMetro >= 0 && w.Metro.Line(selectedMetro) is { } rail)
        {
            Line = new LineInfo
            {
                Metro = true, Id = rail.Id, Color = rail.Color, Buses = rail.Trains, Waiting = rail.Waiting,
                Riders = Math.Max(rail.RidersToday, rail.RidersYesterday),
                PeakLoad = Math.Max(rail.PeakLoadToday, rail.PeakLoadYesterday),
                AvgLoad = rail.AvgLoadToday > 0 ? rail.AvgLoadToday : rail.AvgLoadYesterday,
                HeadwayMinutes = w.Metro.HeadwayMinutes(rail), Upkeep = rail.Trains * MetroNetwork.TrainUpkeep,
                Income = rail.IncomeYesterday, Cost = rail.CostYesterday, PaidRiders = (int)(rail.IncomeYesterday / MetroNetwork.Fare), BreakEven = rail.BreakEvenRiders,
            };
            foreach (var station in rail.Stations) Line.Stops.Add(w.Metro.Waiting(station, rail.Id));
        }
        Selected = null;
        if (selected is { } c && w.BuildingOn(c) is { } b)
        {
            CountResidentsFor(w, b);
            Selected = new BuildingInfo
            {
                HasYesterday = b.HasYesterday(w.Clock.Day), HasFullDay = b.HasFullDay(w.Clock.Day),
                Id = b.Id, Zone = b.Zone, Kind = b.Kind, Industry = b.Industry, Low = b.Low, Exit = b.Exit, FreightRatio = b.LastDay.FreightRatio ?? -1, Unshipped = b.LastDay.Unshipped, Level = b.Level, Needs = w.UpgradeNeeds(b), Bustle = w.BustleAt(b.Cell), BustleNeeded = w.Tuning.BustleNeeded, GladNeeded = b.Zone == ZoneType.Residential ? w.Tuning.HappyEnough : 2, GoodDaysToGo = w.CanGrow(b) ? GrowthClock.DaysToGo(b.LandState) : -1, Occupants = b.Occupants, Capacity = b.Capacity,
                Attendance = b.LastDay.Attendance ?? -1, Powered = b.Powered, Watered = b.Watered, Sewered = b.Sewered, TrashPile = b.TrashPile, Abandoned = b.Abandoned, MendedDays = b.LandState.MendedDays,
                Views = SimWorld.ViewsOf(b), Past = b.Abandoned ? [.. b.Past] : [],
                Cell = b.Cell, Size = b.Size, Commute = b.LastDay.Commute, Park = w.ParkBonusAt(b.Cell),
                Elementary = w.ElementaryNear(b.Cell) ? 1 : 0, HighSchool = w.HighSchoolNear(b.Cell) ? 1 : 0, University = w.SchoolSeats(Schooling.University) > 0 ? 1 : 0,
                Upkeep = b.Kind == BuildingKind.Zoned ? 0 : (int)Specs.UtilityUpkeep(b.Kind, w.UpkeepFactor),
                Use = UseOf(w, b, _school), Police = w.PoliceAt(b.Cell), Fire = w.FireAt(b.Cell), Clinic = w.ClinicAt(b.Cell), NeedsServices = w.NeedsServices,
                Tax = b.TaxPaid, ShopNear = w.ShopNear(b.Cell), CameBy = _schooled is not null ? _waysToWork : b.LastDay.StaffBy(),
                OutShare = b.OutShareYesterday, Leisure = b.Leisure, TurnedAway = b.TurnedAwayYesterday, Happiness = b.Happiness.Value, InProtest = w.InProtest(b),
                School = _school,
                Schooled = _schooled,
                Wanted = Shared.SchoolingNeeded(b.Industry), Coaches = w.CoachesOf(b.Id),
            };
            if (b.Kind == BuildingKind.CentralPark) Selected.Landmark = (b.VisitorsNow, Specs.ParkCapacity(b.Kind), w.TowersByCentralPark);
            if (b.Kind == BuildingKind.ConventionCenter)
                Selected.Fair = (w.LastFair, w.NextFairDay() + 1, w.Fair.Running is not null ? (w.Fair.Admitted, w.Fair.Planned) : null, w.FairMinutes);
            if (b.Kind == BuildingKind.NightMarket)
                Selected.Night = (w.NightGuestsNow, (int)(w.Budget.LastNightMarket / MarketSpecs.PerGuest), [.. b.ArrivedByYesterday], b.EmptyYesterday, w.Clock.MinuteOfDay >= MarketSpecs.NightFrom);
            if (b.Kind == BuildingKind.FreightStation) Selected.Rail = (w.Rail.Taken, w.Rail.OutYesterday, w.Rail.InYesterday, w.Budget.LastRail);
            if (b.Kind == BuildingKind.Airport) Selected.Flights = (w.Flights.LandedYesterday, [.. w.Flights.WaysYesterday], w.Budget.LastAirport);
            if (b.Kind == BuildingKind.WholesaleMarket)
                Selected.Wholesale = (w.WholesaleGoods.InTime, w.WholesaleGoods.Late, (long)w.WholesaleGoods.SharesInTime * MarketSpecs.CentsPerShare / 100);
            var carPark = Specs.IsCarPark(b.Kind);
            if (carPark || w.NeedsParking && (w.SpacesOf(b.Id).All > 0 || SimWorld.UsesCarParks(b))) (Selected.Parking, Selected.OnWalkway) = (w.ParkingOf(b.Id), SimWorld.UsesCarParks(b));
            if (Selected.Parking is not null) Selected.HomeCars = carPark ? w.HomeCarsAt(b.Id) : w.HaveCarsNear(b.Id);
            if (carPark)
            {
                (Selected.NeedsParking, Selected.NoDoor) = (w.NeedsParking, b.AccessCell < 0);
                w.RidesBy(b.Id, _stations, _stops);
                Selected.HasRides = _stations.Count + _stops.Count > 0;
            }
            else if (Selected.Parking is not null) (Selected.SpacesNear, Selected.NobodyCanTake) = (w.FreeNear(b.Id), w.NobodyCanTake(b.Id));
            if (b.Kind == BuildingKind.ServicePoint) Selected.Point = (b.ServiceState.LoadsToday, (int)b.Garbage, w.ServedBy(b.Id).Count());
            else if (!b.Abandoned && SimWorld.ByHandcart(b)) (Selected.Service, Selected.ServiceLoads) = (w.ServiceTroubleOf(b), b.MallState.ParkLoadsToday + b.MallState.OutsideLoadsToday);
            // an empty building draws nothing and so is given nothing: what counts is whether it could get it
            if (b.Abandoned) (Selected.Powered, Selected.Watered, Selected.Sewered) = w.SuppliesAt(b.Cell);
            if (b is { Kind: BuildingKind.Zoned, Abandoned: false }) Selected.Unschooled = w.UnschooledAt(b);
            if (b is { Kind: BuildingKind.Zoned, Zone: not ZoneType.Residential, Abandoned: false })
            {
                var (local, outside) = w.StaffOf(b);
                if (local + outside > 0) Selected.StaffFrom = [local, outside];
            }
            if (Selected.Wanted != Schooling.None && !b.Abandoned)
            {
                Selected.Short = Math.Max(0, b.Capacity - b.Occupants);
                Selected.Campus = w.CampusNear(b);
            }
            if (b.Industry == IndustryKind.Logistics)
            {
                Selected.Waiting = b.LoadsWaiting;
                Selected.WaitingCap = b.Level * IndustrySpecs.LoadsPerLevel;
                (Selected.LorriesBusy, Selected.Lorries) = w.FleetOf(b);
                Selected.ServedMalls = b.ServedMalls.Count;
                Selected.Exports = b.ExportsYesterday;
            }
            if (b.IsMall)
            {
                var rate = SimWorld.CustomerRate(b);
                Selected.Mall = true;
                Selected.Customers = b.RecentCustomers.Length > 0 ? b.LastDay.CustomersServed : -1;
                Selected.Outsiders = b.LastDay.OutsidersServed;
                Selected.CustomersNeeded = CommerceSpecs.CustomersNeeded(b.Level);
                Selected.ArrivedBy = b.LastDay.CustomersBy();
                Selected.Stock = b.Stock;
                Selected.StockCap = w.StockCapOf(b);
                Selected.LeftEmpty = b.LastDay.LeftEmpty;
                Selected.Served = b.LastDay.CustomersServed;
                if (Selected.LeftEmpty > 0) Selected.StockTrouble = w.StockTroubleOf(b);
                var outside = b.OutsideLoadsToday + b.RecentOutsideLoads.Sum();
                var loads = outside + b.ParkLoadsToday + b.RecentParkLoads.Sum();
                Selected.HasLoads = loads > 0;
                Selected.OutsideShare = loads > 0 ? outside / (float)loads : 0;
                Selected.CustomerRate = rate;
                if (rate < CommerceSpecs.WeakRate) Selected.DaysToShrink = b.Grace + Math.Max(1, CommerceSpecs.WeakDaysToShrink - b.WeakDays);
            }
        }
    }
}
