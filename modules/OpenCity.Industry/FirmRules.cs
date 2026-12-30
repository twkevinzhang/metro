namespace OpenCity.Sim;

/// <summary>What brings a firm to a place; what drives it out again is said in <see cref="MoveOut"/>.</summary>
public static class FirmRules
{
    /// <summary>1 while a commute is bearable, falling to 0 where nobody would take the job.</summary>
    public static float CommuteScore(float minutes) => Math.Clamp(1 - (minutes - FirmSpecs.CommuteGood) / (FirmSpecs.CommuteAwful - FirmSpecs.CommuteGood), 0f, 1f);
    public static float FreightScore(float ratio) => Math.Clamp(1 - (ratio - FirmSpecs.FreightGood) / (Shared.FreightAwful - FirmSpecs.FreightGood), 0f, 1f);

    /// <summary>What keeps firms of a kind off a cell set aside for them, or None when they would come.</summary>
    /// <param name="hireable">People schooled enough for this kind whom no post of it is waiting for yet.</param>
    public static IndustryBlock BlockOf(IndustryKind kind, int hireable) => kind switch
    {
        IndustryKind.None => IndustryBlock.NotIndustry,
        var k when hireable < FirmSpecs.TalentNeeded(k) => IndustryBlock.Education,
        _ => IndustryBlock.None,
    };
}
