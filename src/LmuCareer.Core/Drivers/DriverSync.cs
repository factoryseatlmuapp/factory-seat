using LmuCareer.Core.Careers;
using LmuCareer.Core.Content;

namespace LmuCareer.Core.Drivers;

/// <summary>Keeps a driver's file in step with the careers they race, which stay the source of truth.</summary>
public static class DriverSync
{
    /// <summary>The year a career's season is raced in: the shared calendar starts the year the career did.</summary>
    public static int YearOf(Career career, int season) => career.CreatedAt.Year + season - 1;

    /// <summary>The record line for a counted round, or null for one that isn't a race the player was in (a test, a skip).</summary>
    public static RecordLine? LineFor(Career career, Season season, Round round, TierLadder ladder, ContentCatalog catalog)
    {
        if (round.State != RoundState.Completed || round.Result is not { } result || round.Test is not null) return null;
        var me = result.Entries.FirstOrDefault(e => e.Entry.IsPlayer);
        if (me is null) return null;
        var series = FactorySeatRules.SeriesOf(season, round, ladder, catalog);
        return new RecordLine
        {
            Year = YearOf(career, season.Number),
            Sim = round.Sim,
            SeriesId = round.Guest ? "" : series?.Id ?? "",
            Tier = series?.Tier ?? Tier.Junior,
            Discipline = series?.Discipline ?? Discipline.SportsGt,
            EventId = round.EventId,
            EventName = round.EventName,
            CareerId = career.Id,
            Season = season.Number,
            Round = round.Number,
            Position = me.Classified ? me.Entry.Position : null,
            ClassPosition = me.Classified ? me.ClassRank : null,
            Source = ResultSource.File,
        };
    }

    /// <summary>
    /// Brings the driver up to date with a career: every counted round's line, the reputation earned
    /// in the season's discipline, and the year. Safe to run after every save.
    /// </summary>
    public static void Update(Driver driver, Career career, TierLadder ladder, ContentCatalog catalog)
    {
        driver.Record.RemoveAll(l => l.CareerId == career.Id);
        foreach (var season in career.PastSeasons.Append(career.CurrentSeason))
            foreach (var round in season.Rounds)
                if (LineFor(career, season, round, ladder, catalog) is { } line) driver.Write(line);

        var discipline = FactorySeatRules.Current(career.CurrentSeason, ladder, catalog)?.Discipline ?? Discipline.Prototype;
        driver.Reputation[discipline] = career.Reputation;
        driver.Rating = career.Rating;
        driver.Year = YearOf(career, career.CurrentSeason.Number);
    }

    /// <summary>
    /// A new Factory Seat driver from an LMU career, once, as a copy: the name, nationality and the
    /// reputation earned there come along, in the discipline the career was racing. The LMU career
    /// itself is never changed.
    /// </summary>
    public static Driver CarryOver(Career lmu, TierLadder ladder, ContentCatalog catalog, DateTimeOffset now)
    {
        if (lmu.Kind != CareerKind.LmuCareer) throw new PlayerError("Only an LMU career's driver can be carried over.");
        if (lmu.ChampionshipOnly) throw new PlayerError("A championship-only career has no reputation to carry over.");
        var discipline = FactorySeatRules.SeriesOf(lmu.CurrentSeason, ladder, catalog)?.Discipline ?? Discipline.SportsGt;
        return new Driver
        {
            Name = lmu.DriverName,
            Nationality = lmu.Nationality,
            Year = now.Year,
            Rating = lmu.Rating,
            Reputation = new() { [discipline] = lmu.Reputation },
            CreatedAt = now,
            CarriedFrom = lmu.Id,
        };
    }
}
