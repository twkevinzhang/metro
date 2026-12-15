using System;
using System.Collections.Generic;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>Copy of the numbers the HUD shows, taken under the sim lock once per frame.</summary>
public sealed class HudData
{
    public long Money, Income, Expense;
    public int Population, Jobs, Employed, Cars, Day, Loans;
    public double Hour;
    public float DemandR, DemandC, DemandI;
    public int TaxR, TaxC, TaxI;
    public bool Bankrupt;
    public int Riders;
    public bool HasMetro;
    public readonly List<long> History = new();
    public readonly List<SimEvent> Events = new();
    public BuildingInfo? Selected;
    public int BusRiders;
    public bool HasBus;
    public LineInfo? Line;

    public sealed class LineInfo
    {
        public int Id, Color, Buses, Riders, Waiting, Upkeep;
        public float PeakLoad, AvgLoad, HeadwayMinutes;
        public bool Broken;
    }

    public sealed class BuildingInfo
    {
        public ZoneType Zone;
        public BuildingKind Kind;
        public int Level, Occupants, Capacity;
        public float LandValue, Attendance;
        public bool Powered, Watered, Sewered, TrashPile, Abandoned;
    }

    public void Capture(SimWorld w, Int2? selected, int selectedLine)
    {
        Money = w.Budget.Money;
        Income = w.Budget.LastIncome;
        Expense = w.Budget.LastExpense;
        Population = w.Population;
        Jobs = w.Jobs;
        Employed = w.Employed;
        Cars = w.Traffic.Count;
        Day = w.Clock.Day + 1;
        Hour = w.Clock.HourOfDay;
        DemandR = w.DemandR;
        DemandC = w.DemandC;
        DemandI = w.DemandI;
        TaxR = w.Budget.TaxR;
        TaxC = w.Budget.TaxC;
        TaxI = w.Budget.TaxI;
        Loans = w.Budget.Loans;
        Bankrupt = w.Budget.Bankrupt;
        Riders = w.Metro.RidersToday;
        HasMetro = w.Metro.Lines.Count > 0;
        History.Clear();
        History.AddRange(w.Budget.DailyHistory);
        Events.Clear();
        Events.AddRange(w.Events);
        w.Events.Clear();
        BusRiders = w.Buses.RidersToday;
        HasBus = w.Buses.Lines.Count > 0;
        Line = null;
        if (selectedLine >= 0 && w.Buses.Line(selectedLine) is { } line)
        {
            var waiting = 0;
            foreach (var stopCell in line.Stops)
                if (w.Buses.Stops.TryGetValue(stopCell, out var stop)) waiting += stop.Waiting;
            Line = new LineInfo
            {
                Id = line.Id, Color = line.Color, Buses = line.Buses, Waiting = waiting, Broken = line.Broken,
                Riders = Math.Max(line.RidersToday, line.RidersYesterday),
                PeakLoad = Math.Max(line.PeakLoadToday, line.PeakLoadYesterday),
                AvgLoad = line.AvgLoadToday > 0 ? line.AvgLoadToday : line.AvgLoadYesterday,
                HeadwayMinutes = w.BusHeadwayMinutes(line), Upkeep = line.Buses * BusNetwork.BusUpkeep,
            };
        }
        Selected = null;
        if (selected is { } c && w.BuildingOn(c) is { } b)
        {
            Selected = new BuildingInfo
            {
                Zone = b.Zone, Kind = b.Kind, Level = b.Level, Occupants = b.Occupants, Capacity = b.Capacity,
                LandValue = b.LandValue, Attendance = b.Attendance, Powered = b.Powered, Watered = b.Watered, Sewered = b.Sewered, TrashPile = b.TrashPile, Abandoned = b.Abandoned,
            };
        }
    }
}
