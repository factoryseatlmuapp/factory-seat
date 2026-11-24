using LmuCareer.Core.Content;

namespace LmuCareer.Core.Careers;

/// <summary>
/// 1.5.1 (carbdaymau's season notes): who can call the player. Picked per career, changeable any
/// time; offers already made stay as they are.
/// </summary>
public enum Lineups
{
    /// <summary>Any team on LMU's grids, in any car LMU has for it, whatever the year. As before.</summary>
    Open,

    /// <summary>Only teams and cars on the real grid of the career's year; guest drives at IMSA races in cars that ran in IMSA.</summary>
    TrueToLife,
}

public static class RealLineups
{
    /// <summary>
    /// The year a true-to-life career's grid is: LMU's newest season, or 2023 for GTE Classic.
    /// Bump with LMU's next season's grid.
    /// </summary>
    public const int CurrentYear = 2026;

    public static int Year(Career career) => career.GteClassic ? 2023 : CurrentYear;

    /// <summary>True to life is a career's: Championship Only has no offers to filter.</summary>
    public static bool On(Career career) => career.Lineups == Lineups.TrueToLife && !career.ChampionshipOnly;

    /// <summary>Whether a car raced the career's year, in either championship. Always, in an open career.</summary>
    public static bool CarFits(CarInfo car, Career career) =>
        !On(career) || car.Seasons is null || car.Seasons.Values.Any(years => years.Contains(Year(career)));

    /// <summary>Whether a team ran the career's year. A team without its own years follows its car's.</summary>
    public static bool TeamFits(TeamInfo team, Career career) =>
        !On(career) || team.Years is null || team.Years.Contains(Year(career));

    /// <summary>The teams that can call: all of them in an open career, only that year's grid in a true-to-life one.</summary>
    public static IEnumerable<TeamInfo> Teams(ContentCatalog catalog, Career career) =>
        catalog.Teams.Where(t => TeamFits(t, career));

    /// <summary>
    /// Whether a car can be offered for a guest race: at an IMSA race in a true-to-life career, only
    /// a car that ran in IMSA that year (no Ferrari 499P at Daytona).
    /// </summary>
    public static bool GuestCarFits(CarInfo car, EventInfo race, Career career) =>
        !On(career) || !race.Imsa || car.Imsa?.Contains(Year(career)) == true;
}
