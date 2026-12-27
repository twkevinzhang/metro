namespace OpenCity.Sim;

/// <summary>
/// Schools and parks, police, fire brigade and clinics, and the people who visit the parks. The four know nothing of each
/// other; what one needs of another is handed on here.
/// </summary>
public sealed class CivicServices
{
    /// <param name="states">What the services keep about each building, by its number.</param>
    /// <param name="buildingAt">By cell: the number of the building on it, or -1.</param>
    /// <param name="streets">Dice of crimes, patrols and park visitors, who take turns at them.</param>
    /// <param name="emergencies">Dice of fires and calls.</param>
    /// <param name="send">Told of everything the services want done.</param>
    /// <param name="parking">Where visitors leave their cars; without it at the gate.</param>
    public CivicServices(IBuildings buildings, IReadOnlyList<CivicState?> states, int[] buildingAt, RoadNetwork roads, RoadComponents components,
        ITravelTimes drives, SimClock clock, Random streets, Random emergencies, Action<ServiceOrder> send, VisitorParking? parking = null)
    {
        var map = new CityMap(buildings, buildingAt, roads, components);
        Coverage = new Coverage(map, states);
        Safety = new Safety(map, states, clock, streets, send);
        Emergency = new Emergency(map, states, drives, clock, emergencies, send);
        Visitors = new Visitors(map, states, clock, streets, send, parking);
    }

    public Coverage Coverage { get; }
    public Safety Safety { get; }
    public Emergency Emergency { get; }
    public Visitors Visitors { get; }

    /// <summary>Whether a city is big enough to miss its police, fire brigade and clinics.</summary>
    public static bool IsTown(int population) => population >= CivicSpecs.ServicesFromPopulation;

    /// <summary>First half of looking the services over: where they reach and what they do to the land. The land has to be valued by it before <see cref="Assess"/>.</summary>
    public void Survey(int heads) => Coverage.Survey(heads);

    /// <summary>Second half: schooling, crime, fire risk and health of every building.</summary>
    /// <param name="conditions">By building number.</param>
    /// <param name="homeEducation">By building number: how schooled the people of a home are, 0..1.</param>
    public void Assess(in Headcount people, ReadOnlySpan<Conditions> conditions, ReadOnlySpan<float> homeEducation)
    {
        Coverage.Educate(homeEducation);
        Safety.Assess(people, conditions, Coverage.Police);
        AssessEmergency(people.Population, conditions);
    }

    /// <summary>Fire risk and health alone, due every <see cref="Emergency.AssessMinutes"/>.</summary>
    public void AssessEmergency(int population, ReadOnlySpan<Conditions> conditions) =>
        Emergency.Assess(IsTown(population), conditions, Safety.Blight, Coverage.ParkBonus, Coverage.Fire, Coverage.Clinic);

    /// <summary>Park visitors' minute; the other services have their own.</summary>
    /// <param name="closed">A park that takes no visitors today, or -1.</param>
    public void VisitorsMinute(int minute, int closed = -1) => Visitors.Minute(minute, Coverage.Parks, closed);

    /// <summary>Closes a home's day out: its people have been to a mall or a park, or have a park next door to walk to.</summary>
    /// <param name="wentOut">How many of them got to a mall or a park today.</param>
    /// <param name="town">A village does not miss its outings: there <see cref="CivicState.Leisure"/> only ever recovers, or the day it becomes a town health would fall all at once.</param>
    public static void CloseOutings(CivicState home, bool parkNear, int wentOut, int occupants, bool town = true)
    {
        home.OutShareYesterday = parkNear || occupants <= 0 ? 1 : Math.Min(1f, wentOut / (float)occupants);
        var next = home.Leisure + (home.OutShareYesterday - home.Leisure) * CivicSpecs.LeisureStep;
        if (town || next > home.Leisure) home.Leisure = next;
    }

    /// <summary>Share of a home's workers that is off sick on a day.</summary>
    public static float SickLeave(CivicState state) => Math.Clamp((1 - state.Health) * CivicSpecs.SickPerHealth, 0, CivicSpecs.SickMax);

    /// <summary>Share of its tax that thieves have left a building short of today.</summary>
    public static float TheftLoss(CivicState state) => Math.Min(CivicSpecs.TheftLossMax, state.Thefts * CivicSpecs.TheftLoss);

    /// <summary>Share of its tax that a building is short of today for people no ambulance reached.</summary>
    public static float UnsavedLoss(CivicState state) => Math.Min(CivicSpecs.UnsavedLossMax, state.Unsaved * CivicSpecs.UnsavedLoss);

    /// <summary>Land value a building of a town loses to crime, fire risk and (homes only) poor health.</summary>
    public static float LandGap(CivicState state, ZoneType zone)
    {
        var gap = state.Crime * CivicSpecs.CrimeLandValue + state.FireRisk * CivicSpecs.FireLandValue;
        if (zone == ZoneType.Residential) gap += (1 - state.Health) * CivicSpecs.HealthLandValue;
        return gap;
    }
}
