namespace OpenCity.Sim;

/// <summary>A firm at the end of a day.</summary>
/// <param name="TaxRate">What its kind pays, in percent.</param>
/// <param name="Attendance">Share of those due who came to work; see <see cref="WorkDay.Attendance"/>.</param>
/// <param name="FreightRatio">How much longer than on empty streets its lorries took.</param>
public readonly record struct FirmDay(IndustryKind Kind, bool HasUtilities, int TaxRate, int Staff, float Attendance, float FreightRatio);

/// <summary>What brings a firm to a place, and what drives it out again.</summary>
public static class FirmRules
{
    /// <summary>1 while a commute is bearable, falling to 0 where nobody would take the job.</summary>
    public static float CommuteScore(float minutes) => Math.Clamp(1 - (minutes - FirmSpecs.CommuteGood) / (FirmSpecs.CommuteAwful - FirmSpecs.CommuteGood), 0f, 1f);
    public static float FreightScore(float ratio) => Math.Clamp(1 - (ratio - FirmSpecs.FreightGood) / (Shared.FreightAwful - FirmSpecs.FreightGood), 0f, 1f);

    /// <summary>What keeps firms of a kind off a cell set aside for them, or None when they would come.</summary>
    /// <param name="highwayDistance">In cells; only logistics cares.</param>
    /// <param name="hireable">People schooled enough for this kind whom no post of it is waiting for yet.</param>
    /// <param name="landValue">Counts only where <see cref="JudgesLand"/> says so.</param>
    public static IndustryBlock BlockOf(IndustryKind kind, int highwayDistance, int hireable, float landValue) => kind switch
    {
        IndustryKind.None => IndustryBlock.NotIndustry,
        IndustryKind.Logistics when highwayDistance > FirmSpecs.LogisticsHighwayCells => IndustryBlock.Highway,
        var k when hireable < FirmSpecs.TalentNeeded(k) => IndustryBlock.Education,
        IndustryKind.Headquarters when landValue < FirmSpecs.HeadquartersLandValue => IndustryBlock.LandValue,
        _ => IndustryBlock.None,
    };

    /// <summary>Whether it comes down to what the land is worth, which takes a while to work out.</summary>
    public static bool JudgesLand(IndustryKind kind, int hireable) => kind == IndustryKind.Headquarters && hireable >= FirmSpecs.TalentNeeded(kind);

    /// <summary>Why a firm would rather leave, the gravest reason first.</summary>
    public static ExitReason ExitReasonOf(in FirmDay day) =>
        !day.HasUtilities ? ExitReason.Utilities
        : day.TaxRate > FirmSpecs.TaxTolerance(day.Kind) ? ExitReason.Tax
        : day.Staff > 0 && day.Attendance < FirmSpecs.ExitAttendance ? ExitReason.Attendance
        : day.FreightRatio >= Shared.FreightAwful ? ExitReason.Freight
        : ExitReason.None;
}
