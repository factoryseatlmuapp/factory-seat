using LmuCareer.Core.Results;

namespace LmuCareer.Core.Sims;

/// <summary>
/// RaceRoom Racing Experience. Its reports are JSON under Documents, not in the install, and name
/// cars, classes and teams by id, so the install is still needed for the names.
/// </summary>
public sealed class RaceRoomAdapter : SimAdapter
{
    public static readonly RaceRoomAdapter Instance = new();

    private RaceRoomAdapter() { }

    private R3eData _names = R3eData.Empty;
    private string? _namesFrom;

    public override Sim Sim => Sim.RaceRoom;
    public override string SteamAppId => "211500";
    protected override string DefaultInstallDir => "raceroom racing experience";

    public override bool LooksLikeInstall(string root) =>
        File.Exists(Path.Combine(root, "Game", "RRRE64.exe")) || File.Exists(Path.Combine(root, "Game", "RRRE.exe"));

    /// <summary>The player's Documents folder, which RaceRoom writes to whatever drive the game is on. Tests point it elsewhere.</summary>
    public string? DocumentsFolder { get; set; }

    public override string ResultsFolder(string root) => Path.Combine(
        DocumentsFolder
            ?? (OperatingSystem.IsWindows() ? null : ProtonDocuments(root))
            ?? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        "My Games", "SimBin", "RaceRoom Racing Experience", "UserData", "Player1", "SessionReports");

    /// <summary>
    /// Under Proton a game's Documents are in its own Windows prefix, in the same Steam library as the
    /// install. Null when the install isn't a Steam one.
    /// </summary>
    internal static string? ProtonDocuments(string root) =>
        Directory.GetParent(Path.TrimEndingDirectorySeparator(root)) is { Name: "common", Parent: { Name: "steamapps" } steamapps }
            ? Path.Combine(steamapps.FullName, "compatdata", Instance.SteamAppId, "pfx", "drive_c", "users", "steamuser", "Documents")
            : null;
    public override string ResultsPattern => "*.json";

    public override SessionResult Read(string path) => RaceRoomReports.Load(path, _names);

    public R3eData Names => _names;

    /// <summary>Loads the install's id list once per install; a missing or unreadable list leaves ids in place of names.</summary>
    public void UseInstall(string? root)
    {
        if (root is null || root == _namesFrom) return;
        try
        {
            _names = R3eData.Load(root);
            _namesFrom = root;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            _names = R3eData.Empty;
            _namesFrom = null;
        }
    }
}
