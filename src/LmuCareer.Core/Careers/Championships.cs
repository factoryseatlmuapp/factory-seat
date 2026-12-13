using LmuCareer.Core.Content;

namespace LmuCareer.Core.Careers;

/// <summary>
/// 1.5.1: which of LMU's championships (WEC or ELMS) a round is raced in. LMU's Race Weekend lists
/// each championship's season with its own layouts and its own grid, so a calendar that mixes WEC
/// and ELMS rounds is raced from both seasons, and a car's number on one grid isn't on the other:
/// the WEC Ferraris are #21 and #54, numbers the ELMS grid doesn't have.
/// </summary>
public static class Championships
{
    public const string Wec = "WEC";
    public const string Elms = "ELMS";

    /// <summary>
    /// The championship an event's layout belongs to, or null when it isn't one or the other (a layout
    /// both seasons share, like Le Mans in a custom event, or an IMSA or classic event).
    /// </summary>
    public static string? Of(EventInfo e, ContentCatalog catalog) => Of(e.Series, e.Folder, e.Layout, catalog);

    /// <summary>The championship a round is raced in: its event's, or its layout's for a custom event.</summary>
    public static string? Of(Round round, ContentCatalog catalog) =>
        catalog.Event(round.EventId) is { } e ? Of(e, catalog) : Of("custom", round.TrackFolder, round.LayoutFile, catalog);

    private static string? Of(string series, string folder, string layout, ContentCatalog catalog)
    {
        var lmuName = catalog.Track(folder)?.LmuName(layout) ?? "";
        if (layout.Contains(Elms, StringComparison.OrdinalIgnoreCase) || lmuName.Contains("(ELMS season)", StringComparison.OrdinalIgnoreCase)
            || series.StartsWith("european", StringComparison.Ordinal))
            return Elms;
        if (series.StartsWith("world", StringComparison.Ordinal) || lmuName.Contains("(WEC season)", StringComparison.OrdinalIgnoreCase))
            return Wec;
        return null;
    }

    /// <summary>
    /// The championship whose grid the car's number is from: where the number was learned, or for a
    /// car from before 1.5.1, the championship of the earliest round it has counted in this season.
    /// Before any race, the class's own grid, where the contract's numbers are from: the ELMS for
    /// LMP3 and LMP2 (unless the season has no ELMS round, a full WEC LMP2 season), else the WEC.
    /// </summary>
    public static string? NumberHome(Season season, CareerCar car, ContentCatalog catalog)
    {
        if (car.NumberChampionship is { Length: > 0 } known) return known;
        var own = season.Rounds.Where(r => !r.Guest && ReferenceEquals(season.CarFor(r), car)).OrderBy(r => r.Number).ToList();
        var counted = own.Where(r => r.State == RoundState.Completed).Select(r => Of(r, catalog)).FirstOrDefault(c => c is not null);
        if (counted is not null) return counted;

        if (car.CarClass.Equals(LmuLadder.Lmp3, StringComparison.OrdinalIgnoreCase)) return Elms;
        if (car.CarClass.Equals(LmuLadder.Lmp2, StringComparison.OrdinalIgnoreCase))
            return own.Any(r => Of(r, catalog) == Elms) ? Elms : Wec;
        return Wec;
    }

    /// <summary>
    /// True when a season round is raced in the other championship than the car's number is from:
    /// the number isn't on that grid, so any livery of the car counts there, and the race doesn't
    /// change the season's number.
    /// </summary>
    public static bool AnyLivery(Season season, Round round, ContentCatalog catalog)
    {
        if (round.Guest) return false;
        var car = season.CarFor(round);
        if (car.CustomTeam) return false;
        return Of(round, catalog) is { } here && NumberHome(season, car, catalog) is { } home && here != home;
    }
}
