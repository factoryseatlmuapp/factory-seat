using LmuCareer.Core.Content;
using LmuCareer.Core.Results;

namespace LmuCareer.Core.Sims;

/// <summary>
/// rFactor 2. Same isiMotor engine as LMU, so the install has the same Installed\Locations and
/// Installed\Vehicles layout and the results the same XML. Unlike LMU, rF2 only installs what the
/// player owns or subscribed to, so the installed folders are the ownership list.
/// </summary>
public sealed class Rf2Adapter : SimAdapter
{
    public static readonly Rf2Adapter Instance = new();

    private Rf2Adapter() { }

    public override Sim Sim => Sim.Rf2;
    public override string SteamAppId => "365960";
    protected override string DefaultInstallDir => "rFactor 2";

    // The exe tells it apart from an LMU folder, which has the same two subfolders.
    public override bool LooksLikeInstall(string root) =>
        LmuInstall.LooksLikeInstall(root) && File.Exists(Path.Combine(root, "Bin64", "rFactor2.exe"));

    public override string ResultsFolder(string root) => Path.Combine(root, "UserData", "Log", "Results");
    public override string ResultsPattern => "*.xml";
    public override SessionResult Read(string path)
    {
        // rF2 liveries pad the number ("07" on the #7 car); LMU's "007" is a real number, so only here.
        var session = ResultsParser.Load(path);
        return session with { Entries = [.. session.Entries.Select(e => e with { CarNumber = Unpadded(e.CarNumber) })] };
    }

    internal static string Unpadded(string number) =>
        number.Length > 1 && number.All(char.IsAsciiDigit) ? number.TrimStart('0') is { Length: > 0 } n ? n : "0" : number;

    /// <summary>
    /// Every installed track and car folder, for <see cref="Careers.Career.Rf2Content"/>. Older ISI
    /// tracks don't name their layouts like LMU's do, so these are the folders, not a layout scan.
    /// </summary>
    public static List<string> Content(string root)
    {
        var installed = Path.Combine(root, "Installed");
        return [.. new[] { "Locations", "Vehicles" }
            .Select(d => Path.Combine(installed, d))
            .Where(Directory.Exists)
            .SelectMany(Directory.EnumerateDirectories)
            .Select(Path.GetFileName)
            .OfType<string>()
            .Order(StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>
    /// A track installed in rF2 that the catalog doesn't list (a Workshop track, or one released
    /// since), named from its folder ("ISI_LostValley_2014" is "Lost Valley"). With no layouts on
    /// file its rounds match any layout at the track.
    /// </summary>
    public static TrackInfo UnlistedTrack(string folder)
    {
        var name = System.Text.RegularExpressions.Regex.Replace(folder, @"^(ISI|3PA|KS)_|_\d{4}$", "");
        name = System.Text.RegularExpressions.Regex.Replace(name.Replace('_', ' '), "(?<=[a-z])(?=[A-Z])", " ").Trim();
        return new TrackInfo(folder, name.Length > 0 ? name : folder, "", "", 0, "rf2-base", new Dictionary<string, string>()) { Sim = Sim.Rf2 };
    }

    /// <summary>The installed track folders the catalog doesn't list, as <see cref="UnlistedTrack"/>s.</summary>
    public static List<TrackInfo> UnlistedTracks(string root, ContentCatalog catalog)
    {
        var locations = Path.Combine(root, "Installed", "Locations");
        if (!Directory.Exists(locations)) return [];
        return [.. Directory.EnumerateDirectories(locations)
            .Select(Path.GetFileName).OfType<string>()
            .Where(f => catalog.Track(f) is null && !catalog.IsNotRacing(f))
            .Order(StringComparer.OrdinalIgnoreCase)
            .Select(UnlistedTrack)];
    }

    /// <summary>
    /// The session with the player's class under the career's name for it. rF2's class names come
    /// from each car's mod ("Dallara IR18"), so the player's class mates are put in the career
    /// class and standings, rivals and the grid check work as they do in LMU. A class the catalog
    /// knows the car doesn't write is left alone, and the race shows as another car's.
    /// </summary>
    public static SessionResult InCareerClass(SessionResult session, Careers.CareerCar car, ContentCatalog catalog)
    {
        if (session.Player is not { } player || player.CarClass.Equals(car.CarClass, StringComparison.OrdinalIgnoreCase)) return session;
        var known = (catalog.Car(car.Folder) ?? catalog.CarByType(car.CarType))?.ResultClasses;
        if (known is not null && !known.Contains(player.CarClass, StringComparer.OrdinalIgnoreCase)) return session;
        var raw = player.CarClass;
        return session with
        {
            Entries = [.. session.Entries.Select(e => e.CarClass.Equals(raw, StringComparison.OrdinalIgnoreCase) ? e with { CarClass = car.CarClass } : e)],
        };
    }

    /// <summary>The installed tracks and cars, read the same way as an LMU install.</summary>
    public static LmuInstall Scan(string root) => Instance.LooksLikeInstall(root)
        ? LmuInstall.Scan(root)
        : throw new DirectoryNotFoundException($"'{root}' doesn't look like an rFactor 2 install.");
}
