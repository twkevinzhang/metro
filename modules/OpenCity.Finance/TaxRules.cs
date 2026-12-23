namespace OpenCity.Sim;

/// <summary>What a tax rate does to those who pay it, and what a building's tax is made of.</summary>
public static class TaxRules
{
    /// <summary>The rate nobody minds: above it demand falls, below it demand rises.</summary>
    public const int NeutralRate = 9;
    public const int MaxRate = 20;
    /// <summary>Demand lost for every percent above <see cref="NeutralRate"/>.</summary>
    public const float PressurePerPoint = 0.04f;

    /// <summary>What one resident, and one member of staff who came to work, pays a day for each percent.</summary>
    public const double PerResident = 0.25, PerStaff = 0.35;
    /// <summary>Small buildings hold fewer, better-off households and shops: each pays more tax.</summary>
    public const float LowDensityFactor = 1.4f;
    /// <summary>Tax of a building on land worth $, $$ and $$$: its level says how many people it holds, its land what each of them is worth.</summary>
    public static readonly float[] LandTax = [0.7f, 1f, 1.3f];
    /// <summary>Fully schooled residents pay this much more tax; workplaces gain <see cref="EducationJobTax"/> from the city average.</summary>
    public const float EducationHomeTax = 0.3f, EducationJobTax = 0.2f;
    /// <summary>What firms that want graduates pay with a university nearby, against what they pay without. However many universities there are, it counts once.</summary>
    public const float CampusTax = 1.2f;
    /// <summary>Whether a kind gains from a university nearby: those that ask their staff for schooling.</summary>
    public static bool OnCampus(IndustryKind k) => k is IndustryKind.Electronics or IndustryKind.Headquarters;

    /// <summary>How much a rate takes off the demand of those who pay it; less than nothing below <see cref="NeutralRate"/>.</summary>
    public static float Pressure(int rate) => (rate - NeutralRate) * PressurePerPoint;
}

/// <summary>What there is to tax about a building at the end of a day.</summary>
/// <param name="Arrivals">Staff who came to work today; of no matter for a home.</param>
/// <param name="LandTier">Class of its land value, 1 to 3.</param>
/// <param name="Education">Of its residents for a home, of the whole city for a workplace (0..1).</param>
/// <param name="JobFactor">What a job in this kind of industry pays, against a factory job.</param>
/// <param name="Trade">A mall's customers against those it needs; 1 for everything else.</param>
/// <param name="Campus">Whether a university stands nearby; see <see cref="TaxRules.OnCampus"/> for whom that matters.</param>
public readonly record struct TaxBase(ZoneType Zone, IndustryKind Industry, bool Low, int Occupants, int Arrivals, int LandTier, float Education, float JobFactor, float Trade, bool Campus);
