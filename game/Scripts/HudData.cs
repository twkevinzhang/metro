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

    public sealed class BuildingInfo
    {
        public ZoneType Zone;
        public BuildingKind Kind;
        public int Level, Occupants, Capacity;
        public float LandValue, Attendance;
        public bool Powered, Watered, Sewered, TrashPile, Abandoned;
    }

    public void Capture(SimWorld w, Int2? selected)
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
