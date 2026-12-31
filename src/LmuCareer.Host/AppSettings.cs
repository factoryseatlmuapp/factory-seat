using System.IO;
using System.Text.Json;
using LmuCareer.Core.Careers;
using LmuCareer.Core.Content;

namespace LmuCareer.Host;

/// <summary>App-wide preferences, kept next to the career saves.</summary>
public sealed class AppSettings
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public string? LmuRoot { get; set; }

    /// <summary>2.0: the rFactor 2 folder the player chose; null to find it through Steam.</summary>
    public string? Rf2Root { get; set; }

    /// <summary>2.0: the RaceRoom folder the player chose; null to find it through Steam.</summary>
    public string? RaceRoomRoot { get; set; }

    /// <summary>"system", "dark" or "light".</summary>
    public string Theme { get; set; } = "system";

    /// <summary>A language code ("de", "pt-BR"), or "auto" for the language LMU runs in.</summary>
    public string Language { get; set; } = "auto";

    /// <summary>Click and hover sound volume, 0 to 1.</summary>
    public double SoundVolume { get; set; } = 0.6;

    public bool Muted { get; set; }

    /// <summary>
    /// The slow sweep of light across the Preferred garage carbon (dark theme). Off by default since 1.5.1:
    /// it repaints the whole window every frame and makes every frosted panel re-blur (issue #34).
    /// </summary>
    public bool GarageSweep { get; set; }

    /// <summary>The Preferred garage perk's premium look on a career's screens. Off: the standard UI; the perk still counts (#34).</summary>
    public bool GarageLook { get; set; } = true;

    /// <summary>
    /// Ask GitHub for a newer release when the app starts, and for its highlights for the update
    /// card. The app's only network calls.
    /// </summary>
    public bool CheckForUpdates { get; set; } = true;

    /// <summary>Interview answers show what they'll do before you pick. Off: you find out after.</summary>
    public bool ShowAnswerOutcomes { get; set; }

    /// <summary>Interview answers land one of their possible outcomes by chance, not always the usual one.</summary>
    public bool RollAnswers { get; set; } = true;

    /// <summary>The newest version the update card has been shown for: it opens once per version.</summary>
    public string? UpdateCardSeen { get; set; }

    /// <summary>The "what's new" tour that's been shown ("1.2"); null to show it again on the next career with mail.</summary>
    public string? TourSeen { get; set; }

    /// <summary>2.0's tours that have been shown: "home" (new in 2.0) and "first" (a career's first race).</summary>
    public List<string> ToursSeen { get; set; } = [];

    /// <summary>Sponsors whose livery the player has built, by sponsor id: those sponsors call more often.</summary>
    public List<string> BuiltLiveries { get; set; } = [];

    /// <summary>Brands the player added themselves, for liveries of their own design.</summary>
    public List<OwnSponsor> CustomSponsors { get; set; } = [];

    public static string FilePath => Path.Combine(CareerStore.DefaultRoot, "settings.json");

    public static AppSettings Load()
    {
        try
        {
            return File.Exists(FilePath)
                ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), Json) ?? new()
                : new();
        }
        catch (JsonException)
        {
            return new();
        }
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json));
    }
}

/// <summary>A sponsor the player made up: a brand they built (or mean to build) a livery for.</summary>
public sealed class OwnSponsor
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Region { get; set; } = "";

    /// <summary>Car folders the livery suits; empty for any car.</summary>
    public List<string> Cars { get; set; } = [];

    public SponsorInfo ToSponsor() => new(Id, Name, "mashup", 0, Cars, Region);
}
