namespace OpenCity.Sim;

/// <summary>What the traffic officer goes by: the jams there are now, who did not get to work, and how long the way takes those who did.</summary>
public sealed partial class SimWorld
{
    /// <summary>A road is jammed when its cars go at less than half the speed they may.</summary>
    private const float Jammed = 0.5f;
    private const int LongJam = 20, EndlessJam = 60;
    private const float ManyLate = 0.1f, MostLate = 0.3f;

    /// <summary>The worst of the three. Commutes speak for residents only, and for yesterday.</summary>
    private Advice AdviceOnRoads()
    {
        var (highway, streets) = JamsNow();
        var jam = highway + streets;
        var late = LateShare;
        var minutes = AverageCommute;
        var worst = minutes > 0 ? new Advice(Over(minutes, LongCommute, EndlessCommute), AdviceFact.Commute, minutes) : default;
        if (Over(late, ManyLate, MostLate) is var lateness and > AdviceGrade.Fine && lateness >= worst.Grade) worst = new(lateness, AdviceFact.Late, late);
        if (Over(jam, LongJam, EndlessJam) is var jams and > AdviceGrade.Fine && jams >= worst.Grade) worst = new(jams, AdviceFact.Jam, jam);
        if (worst.Grade == AdviceGrade.Fine) return worst;
        // people were late on roads that may have cleared since
        return worst with { Tip = TipOnRoads(worst.Fact == AdviceFact.Jam ? (highway, streets) : JamsOfLastDay()) };
    }

    private RoadTip TipOnRoads((int Highway, int Streets) jams)
    {
        if (jams is (0, 0)) return MetroOpen ? RoadTip.Transit : RoadTip.Buses;
        if (jams.Highway <= jams.Streets) return MetroOpen ? RoadTip.Widen : RoadTip.WidenOrBuses;
        int lights = 0, doors = 0;
        for (var cell = 0; cell < Grid.CellCount; cell++)
            if (Roads.Highway[cell] && Roads.HasLights(cell)) lights++;
        foreach (var i in Roads.Interchanges)
            if (Roads.Highway[Grid.Index(i.Centre)]) doors++;
        return lights == 0 ? RoadTip.AnotherDoor : lights == 1 && doors == 0 ? RoadTip.OnlyDoor : RoadTip.Interchange;
    }

    /// <summary>Cells of road that are jammed in at least one direction.</summary>
    private (int Highway, int Streets) JamsNow()
    {
        int highway = 0, streets = 0;
        for (var cell = 0; cell < RoadNetwork.NodeCount; cell++)
        {
            if (Roads.Lanes[cell] == 0) continue;
            var jammed = false;
            for (var d = 0; d < 4 && !jammed; d++) jammed = Traffic.Congestion(RoadNetwork.LinkId(cell, d)) >= Jammed;
            if (!jammed) continue;
            if (Roads.Highway[cell]) highway++;
            else streets++;
        }
        return (highway, streets);
    }

    /// <summary>The jams of the last 24 full hours, added up: a cell counts for each hour and direction it was jammed.</summary>
    private (int Highway, int Streets) JamsOfLastDay()
    {
        int highway = 0, streets = 0;
        for (var hour = 0; hour < JamDay.Hours; hour++)
        {
            var (links, jams) = (hour < Trips.Hour ? Jams.Today : Jams.Yesterday).At[hour];
            for (var i = 0; i < links.Length; i++)
            {
                if (jams[i] < Jammed * 255 || Roads.Lanes[links[i] >> 2] == 0) continue;
                if (Roads.Highway[links[i] >> 2]) highway++;
                else streets++;
            }
        }
        return (highway, streets);
    }

    /// <summary>The share of all who were due at work in the last 24 hours, those from outside included, that did not get there in time.</summary>
    private float LateShare
    {
        get
        {
            float due = 0, came = 0;
            foreach (var b in Buildings)
                if (b is { Kind: BuildingKind.Zoned, Abandoned: false } && b.Zone != ZoneType.Residential)
                    (due, came) = (due + b.LastDay.Staff.Due, came + b.LastDay.Staff.Came);
            return due > 0 ? (due - came) / due : 0;
        }
    }
}
