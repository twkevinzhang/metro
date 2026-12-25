namespace OpenCity.Sim;

/// <summary>How happy the city is, and what its people do about it.</summary>
public sealed partial class SimWorld
{
    /// <summary>Average happiness of the residents at the last midnight; null when no home has been reckoned.</summary>
    public float? CityHappiness { get; private set; }
    /// <summary>The same a day earlier.</summary>
    public float? CityHappinessBefore { get; private set; }
    /// <summary>What each part of happiness came to on average, 0..1.</summary>
    public (float Commute, float Health, float Leisure, float Utilities) HappinessParts { get; private set; }

    /// <summary>What the homes come to while midnight goes through them.</summary>
    private (double People, double Happy, double Commute, double Health, double Leisure, double Utilities) _mood;

    private void CloseHappiness(Building home)
    {
        if (home.Occupants == 0)
        {
            home.Happiness.Value = -1;
            return;
        }
        var day = new Wellbeing(home.CommuteYesterday, home.Health, home.Leisure, home.HasUtilities);
        home.Happiness.Value = Happiness.Of(day);
        var n = home.Occupants;
        _mood = (_mood.People + n, _mood.Happy + n * home.Happiness.Value, _mood.Commute + n * Happiness.CommuteMark(day.Commute),
            _mood.Health + n * day.Health, _mood.Leisure + n * day.Leisure, _mood.Utilities + (day.Utilities ? n : 0));
    }

    private void HappinessDaily()
    {
        CityHappinessBefore = CityHappiness;
        var m = _mood;
        _mood = default;
        CityHappiness = m.People > 0 ? (float)(m.Happy / m.People) : null;
        HappinessParts = m.People > 0 ? ((float)(m.Commute / m.People), (float)(m.Health / m.People), (float)(m.Leisure / m.People), (float)(m.Utilities / m.People)) : default;
    }
}
