using LmuCareer.Core.Content;

namespace LmuCareer.Core.Careers;

/// <summary>
/// 1.5.1: the #30 fix (<see cref="ContentCatalog.ForEvent"/>) only picked the right championship's car for
/// test days and guest drives made after it. One accepted under 1.4 kept the WEC Oreca for an ELMS layout,
/// so the briefing named the WEC season, LMU put the car on the wrong layout and the laps never counted.
/// On opening a career this swaps the car on every test day and guest drive still to come, and on the
/// offers still open, for the one listed under the venue's championship.
/// </summary>
public static class VenueCars
{
    /// <returns>True when anything changed, so the career needs saving.</returns>
    public static bool Fix(Career career, ContentCatalog catalog)
    {
        var changed = false;
        var season = career.CurrentSeason;

        foreach (var round in season.Rounds)
        {
            if (round.State == RoundState.Completed || !round.Guest || round.GuestCar is not { Folder.Length: > 0 } guest) continue;
            if (catalog.Car(guest.Folder) is not { } car) continue;
            if (Better(catalog, car, Venues(catalog, round)) is not { } fixedCar) continue;
            round.GuestCar = guest with
            {
                CarType = fixedCar.CarTypes.FirstOrDefault() ?? guest.CarType,
                OtherCarTypes = fixedCar.CarTypes.Skip(1).ToList(),
                Folder = fixedCar.Folder,
            };
            changed = true;
        }

        foreach (var offer in season.TestOffers ?? [])
            changed |= FixOffer(catalog, offer.CarFolder, offer.VenueEventId, f => offer.CarFolder = f);
        foreach (var offer in season.GuestOffers ?? [])
            changed |= FixOffer(catalog, offer.CarFolder, offer.EventId, f => offer.CarFolder = f);

        return changed;
    }

    private static bool FixOffer(ContentCatalog catalog, string folder, string eventId, Action<string> set)
    {
        if (catalog.Car(folder) is not { } car || catalog.Event(eventId) is not { } e) return false;
        if (Better(catalog, car, [e]) is not { } fixedCar) return false;
        set(fixedCar.Folder);
        return true;
    }

    /// <summary>
    /// The events a round is held at. A guest drive keeps its event's id; a test day doesn't, so it's
    /// every event on the same layout (Monza's is in both the WEC and ELMS calendars).
    /// </summary>
    private static List<EventInfo> Venues(ContentCatalog catalog, Round round) =>
        catalog.Event(round.EventId) is { } e ? [e]
        : catalog.Events.Where(v => v.Folder.Equals(round.TrackFolder, StringComparison.OrdinalIgnoreCase)
            && v.Layout.Equals(round.LayoutFile, StringComparison.OrdinalIgnoreCase)).ToList();

    /// <summary>The car to swap in, or null when the current one already fits one of the venues (or none is known).</summary>
    private static CarInfo? Better(ContentCatalog catalog, CarInfo car, IReadOnlyList<EventInfo> venues)
    {
        if (venues.Count == 0 || venues.Any(v => catalog.ForEvent(car, v) == car)) return null;
        var swapped = catalog.ForEvent(car, venues[0]);
        return swapped == car ? null : swapped;
    }
}
