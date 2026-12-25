namespace OpenCity.Sim;

/// <summary>A zoned building at the end of a day, as far as the wish to stay in it goes.</summary>
/// <param name="Staff">People who work there; of no matter to a home.</param>
/// <param name="Attendance">Share of those due who came to work; see <see cref="WorkDay.Attendance"/>.</param>
/// <param name="FreightRatio">How much longer than on empty streets its lorries took; only industry sends any.</param>
/// <param name="Commute">Homes: average commute of those who live there, in game minutes; 0 when nobody commuted.</param>
public readonly record struct DayAt(ZoneType Zone, IndustryKind Industry, bool HasUtilities, int Staff, float Attendance, float FreightRatio, float Commute);

/// <summary>
/// When whoever is in a building would rather move, said here and nowhere else. A day on which they would is that building's bad day, and no other
/// day is one; after <see cref="Days"/> of them in a row it is given up, and stands derelict until the player has it pulled down.
/// </summary>
public static class MoveOut
{
    /// <summary>Residents who travel longer than this to work on average want to move (game minutes).</summary>
    public const float HomeCommuteMinutes = 30f;
    /// <summary>A shop wants to move when fewer of its staff than this get to work; a firm, which cannot do with as few, sooner.</summary>
    public const float ShopAttendance = 0.5f, FirmAttendance = 0.7f;
    /// <summary>So many days in a row of wanting to move and they go.</summary>
    public const int Days = 4;

    /// <summary>Why they would rather move, the gravest reason first; None when they would stay.</summary>
    /// <param name="firmAttendance">In place of <see cref="FirmAttendance"/>, for a city that is tried under another figure.</param>
    public static ExitReason ReasonOf(in DayAt day, float firmAttendance = FirmAttendance) =>
        !day.HasUtilities ? ExitReason.Utilities
        : day.Zone == ZoneType.Residential ? (day.Commute > HomeCommuteMinutes ? ExitReason.Commute : ExitReason.None)
        : day.Staff > 0 && day.Attendance < (day.Industry == IndustryKind.None ? ShopAttendance : firmAttendance) ? ExitReason.Attendance
        : day.Industry != IndustryKind.None && day.FreightRatio >= Shared.FreightAwful ? ExitReason.Freight
        : ExitReason.None;
}
