using System.Text.Json;
using System.Text.Json.Serialization;

namespace LmuCareer.Core.Content;

public sealed record PackInfo(string Id, string Name)
{
    public Sim Sim { get; init; } = Sim.Lmu;
}

public sealed record TrackInfo(
    string Folder,
    string Name,
    string Location,
    string Country,
    double LengthKm,
    string Pack,
    // Layout file name (without .mas) to a display name for the layout.
    IReadOnlyDictionary<string, string> Layouts)
{
    /// <summary>
    /// Layout file to the name in LMU's layout list (from its getTracksAll, matched on the scene):
    /// "Default" for a track's main layout, "Default (ELMS season)" where the WEC and ELMS seasons
    /// each have their own, otherwise LMU's own name ("Layout 1A-V2"). The app's names are its own
    /// ("ELMS", "Grand Prix"), so the briefing's set-up list uses these.
    /// </summary>
    public IReadOnlyDictionary<string, string>? LmuNames { get; init; }

    public string? LmuName(string layoutFile) => LmuNames?.GetValueOrDefault(layoutFile);

    public Sim Sim { get; init; } = Sim.Lmu;
}

public sealed record CarInfo(
    string Folder,
    string Name,
    string Class,
    // Null when it isn't known which pack, if any, the car comes from.
    string? Pack,
    // How LMU writes the car's model in results files. A car can have several (the Toyota is
    // "GR010" on older season grids and "TR010" on 2026's), or none yet if no race has shown it.
    IReadOnlyList<string> CarTypes)
{
    /// <summary>
    /// The make a driver builds loyalty with, from <see cref="ContentCatalog.Brands"/>: GT3, GTE and
    /// Hypercar cars only. Null on the spec prototypes (LMP2, LMP3), where loyalty is to the team.
    /// </summary>
    public string? Brand { get; init; }

    /// <summary>
    /// The championship seasons LMU's Race Weekend lists the car under ("WEC" or "ELMS" to years),
    /// so the briefing can say where to find it. Null when it isn't known.
    /// </summary>
    public IReadOnlyDictionary<string, IReadOnlyList<int>>? Seasons { get; init; }

    /// <summary>
    /// 1.5.1: the IMSA seasons the real car raced in (GTP, LMP2 or GTD, a one-off included), for a
    /// true-to-life career's guest drives at Daytona, Sebring and Petit Le Mans. Null: never.
    /// </summary>
    public IReadOnlyList<int>? Imsa { get; init; }

    /// <summary>
    /// The sim the car is in. rFactor 2's classes get their own names ("rF2 GT3", "IndyCar"), so a
    /// class never spans two sims and everything that works by class keeps each sim's cars apart.
    /// </summary>
    public Sim Sim { get; init; } = Sim.Lmu;

    /// <summary>
    /// rFactor 2 only: the class names the car's mod writes in results files ("Dallara IR18"), each
    /// mod its own. Null when no race has shown it yet: then any class at the round counts as a near miss.
    /// </summary>
    public IReadOnlyList<string>? ResultClasses { get; init; }

    /// <summary>
    /// The version to pick when the sim lists more than one of the car ("Cup" or "Clubsport" for
    /// rF2's M2); rF2 writes it in results as the car's name, so the briefing names it.
    /// </summary>
    public string? Version { get; init; }
}

/// <summary>A make, or makes under one roof (Chevrolet and Cadillac are both GM).</summary>
public sealed record BrandInfo(string Id, string Name);

public sealed record EventInfo(
    string Id,
    string Name,
    // world, world-base, european, european-base, guest or library: see CalendarBuilder. An rFactor 2
    // event names its calendar instead ("rf2-indycar"), as the series in series.json does.
    string Series,
    int Month,
    string StartTime,
    double Hours,
    string Folder,
    string Layout)
{
    /// <summary>A round of the IMSA season, whatever else it's used for (Daytona is also a guest drive).</summary>
    public bool Imsa { get; init; }

    /// <summary>A round of the 2023 WEC season, GTE's last: the calendar of a GTE Classic career.</summary>
    public bool Classic { get; init; }

    public Sim Sim { get; init; } = Sim.Lmu;

    /// <summary>rFactor 2 only: the race's length in minutes. LMU events are sized from the player's settings.</summary>
    public int? Minutes { get; init; }

    /// <summary>rFactor 2 only: a race run to a lap count (the ovals), not the clock.</summary>
    public int? Laps { get; init; }
}

public sealed record TeamInfo(
    string Name,
    string Class,
    // Car folders the team runs, best first; empty for a team that runs whichever car in its class the player owns.
    IReadOnlyList<string> Cars,
    // 1 = front-running or factory, 2 = midfield, 3 = back of the grid.
    int Tier,
    // The team's numbers on LMU's grid, so the briefing can point at the right livery; empty when unknown.
    IReadOnlyList<string> Numbers)
{
    /// <summary>
    /// The racing outfit behind the entry, the same across classes and entry names (DKR Engineering
    /// in LMP3 and LMP2; AO by TF and TF Sport). Null when the team only races under its own name.
    /// </summary>
    public string? Outfit { get; init; }

    /// <summary>
    /// 1.5.1: the seasons the team raced this entry in, for a true-to-life career. Null when it
    /// follows its car's (most teams: they ran it every year the car raced).
    /// </summary>
    public IReadOnlyList<int>? Years { get; init; }

    /// <summary>The outfit, or the team's name for a team that races under its own name only.</summary>
    public string OutfitId => Outfit ?? ContentCatalog.Slug(Name);

    public Sim Sim { get; init; } = Sim.Lmu;
}

public sealed record SponsorInfo(
    string Id,
    string Name,
    // "backer": a real sports car sponsor, open to any car. "mashup": a brand with little racing
    // history, matched to the cars from its home region (a livery idea). "local": an independently
    // owned regional brand that backs drivers from its own country (1.2).
    string Kind,
    // Reputation the sponsor looks for before calling; prestige brands want an established name.
    int MinReputation,
    // Mashups only: the car folders it suits (none: any car). Spec prototype classes (LMP2, LMP3) suit any sponsor.
    IReadOnlyList<string> Cars,
    string Region)
{
    /// <summary>For a local brand: its country, as an ISO code ("US", "GB", "KR").</summary>
    public string Country { get; init; } = "";

    /// <summary>The name in its own script, for players in that language (성심당 for Sungsimdang).</summary>
    public string? LocalName { get; init; }
}

/// <summary>What the app knows about LMU's (and rFactor 2's) tracks, cars, DLC packs, teams, sponsors and real-world events.</summary>
public sealed record ContentCatalog(
    IReadOnlyList<PackInfo> Packs,
    IReadOnlyList<TrackInfo> Tracks,
    IReadOnlyList<CarInfo> Cars,
    IReadOnlyList<EventInfo> Events)
{
    public const string BasePack = "base";

    /// <summary>Installed track and car folders that aren't career content (showrooms, one-make cup cars).</summary>
    public IReadOnlyList<string> NotRacing { get; init; } = [];

    public bool IsNotRacing(string folder) => NotRacing.Contains(folder, StringComparer.OrdinalIgnoreCase);

    /// <summary>Teams on LMU's grids, who make the player offers between seasons.</summary>
    public IReadOnlyList<TeamInfo> Teams { get; init; } = [];

    /// <summary>Personal sponsors, who offer deals at the start of each season.</summary>
    public IReadOnlyList<SponsorInfo> Sponsors { get; init; } = [];

    /// <summary>The makes cars belong to, for brand loyalty.</summary>
    public IReadOnlyList<BrandInfo> Brands { get; init; } = [];

    /// <summary>Pairs of makes with a real-world rivalry: joining one burns loyalty with the other.</summary>
    public IReadOnlyList<IReadOnlyList<string>> BrandRivals { get; init; } = [];

    public CarInfo? Car(string folder) =>
        Cars.FirstOrDefault(c => c.Folder.Equals(folder, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The car to run at an event. LMU's Race Weekend only offers a car the layouts of the championship
    /// it's listed under (the WEC Oreca can't pick Silverstone's ELMS layout, issue #30), so when the car
    /// isn't listed under the event's championship this swaps in its twin of the same class and model that is.
    /// </summary>
    public CarInfo ForEvent(CarInfo car, EventInfo e)
    {
        var championship = Careers.Championships.Of(e, this);
        if (championship is null || car.Seasons is null || car.Seasons.ContainsKey(championship)) return car;
        return Cars.FirstOrDefault(c => c.Class == car.Class && c.Seasons?.ContainsKey(championship) == true
            && c.CarTypes.Intersect(car.CarTypes).Any()) ?? car;
    }

    public BrandInfo? Brand(string id) => Brands.FirstOrDefault(b => b.Id == id);

    public bool AreRivalBrands(string a, string b) =>
        BrandRivals.Any(pair => pair.Count == 2 && (pair[0] == a && pair[1] == b || pair[0] == b && pair[1] == a));

    /// <summary>A team on the grid by its name in a class, as offers and contracts name it.</summary>
    public TeamInfo? Team(string name, string carClass) =>
        Teams.FirstOrDefault(t => t.Class == carClass && t.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>A lower-case id from a name: "DKR Engineering" is dkr-engineering, "Racing Spirit of Léman" racing-spirit-of-leman.</summary>
    public static string Slug(string name)
    {
        var plain = new string(name.Normalize(System.Text.NormalizationForm.FormD)
            .Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark)
            .ToArray());
        var words = System.Text.RegularExpressions.Regex.Split(plain.ToLowerInvariant(), "[^a-z0-9]+").Where(w => w.Length > 0);
        return string.Join('-', words);
    }

    private static readonly Lazy<ContentCatalog> Embedded = new(LoadEmbedded);

    /// <summary>The catalog shipped inside the app.</summary>
    public static ContentCatalog Default => Embedded.Value;

    public TrackInfo? Track(string folder) =>
        Tracks.FirstOrDefault(t => t.Folder.Equals(folder, StringComparison.OrdinalIgnoreCase));

    public EventInfo? Event(string id) => Events.FirstOrDefault(e => e.Id == id);

    /// <summary>A career's car: by folder when the career has one, since rF2's result name is only the car's version ("Cup").</summary>
    public CarInfo? CarOf(Careers.CareerCar car) =>
        (car.Folder.Length > 0 ? Car(car.Folder) : null) ?? CarByType(car.CarType);

    public CarInfo? CarByType(string carType) =>
        Cars.FirstOrDefault(c => c.CarTypes.Contains(carType, StringComparer.OrdinalIgnoreCase));

    /// <summary>Whether a pack's content is available to a player who owns <paramref name="ownedPacks"/>.</summary>
    public static bool IsOwned(string? pack, IReadOnlyCollection<string> ownedPacks) =>
        pack is null or BasePack || ownedPacks.Contains(pack, StringComparer.OrdinalIgnoreCase);

    public static ContentCatalog Parse(string json) =>
        JsonSerializer.Deserialize<ContentCatalog>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } })
            ?? throw new InvalidDataException("Empty catalog.");

    /// <summary>This catalog with another sim's content added: its makes too, but sponsors and rivalries stay this one's.</summary>
    public ContentCatalog With(ContentCatalog other) =>
        this with
        {
            Packs = [.. Packs, .. other.Packs],
            Tracks = [.. Tracks, .. other.Tracks],
            Cars = [.. Cars, .. other.Cars],
            Events = [.. Events, .. other.Events],
            Teams = [.. Teams, .. other.Teams],
            Brands = [.. Brands, .. other.Brands.Where(b => Brand(b.Id) is null)],
            NotRacing = [.. NotRacing, .. other.NotRacing],
        };

    /// <summary>Only the content of one sim, for screens that list LMU's tracks and cars.</summary>
    public ContentCatalog Only(Sim sim) =>
        this with
        {
            Packs = Packs.Where(p => p.Sim == sim).ToList(),
            Tracks = Tracks.Where(t => t.Sim == sim).ToList(),
            Cars = Cars.Where(c => c.Sim == sim).ToList(),
            Events = Events.Where(e => e.Sim == sim).ToList(),
            Teams = Teams.Where(t => t.Sim == sim).ToList(),
        };

    private static ContentCatalog LoadEmbedded() =>
        Parse(ReadResource("LmuCareer.Core.Content.catalog.json"))
            .With(Parse(ReadResource("LmuCareer.Core.Content.catalog.rf2.json")))
            .With(Parse(ReadResource("LmuCareer.Core.Content.catalog.r3e.json")));

    private static string ReadResource(string name)
    {
        using var stream = typeof(ContentCatalog).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"{name} isn't embedded in the app.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
