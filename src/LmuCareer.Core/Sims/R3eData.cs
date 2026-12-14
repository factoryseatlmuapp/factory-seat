using System.Text.Json;

namespace LmuCareer.Core.Sims;

/// <summary>
/// RaceRoom's names for the ids its session reports use. The game ships the list itself
/// (Game\GameData\General\r3e-data.json) and updates it with every content drop, so it's read from
/// the install rather than kept in the app.
/// </summary>
public sealed class R3eData
{
    public sealed record Car(int Id, string Name, int ClassId);
    public sealed record Layout(int Id, string Name, int TrackId, int MaxCars);
    public sealed record Track(int Id, string Name, IReadOnlyList<Layout> Layouts);
    public sealed record Livery(int Id, string Name, string TeamName, int CarId);

    public IReadOnlyDictionary<int, Car> Cars { get; }
    public IReadOnlyDictionary<int, string> Classes { get; }
    public IReadOnlyDictionary<int, Track> Tracks { get; }
    public IReadOnlyDictionary<int, Livery> Liveries { get; }
    public IReadOnlyDictionary<int, string> Teams { get; }
    public IReadOnlyDictionary<int, string> Makers { get; }

    private R3eData(Dictionary<int, Car> cars, Dictionary<int, string> classes, Dictionary<int, Track> tracks,
        Dictionary<int, Livery> liveries, Dictionary<int, string> teams, Dictionary<int, string> makers)
    {
        Cars = cars;
        Classes = classes;
        Tracks = tracks;
        Liveries = liveries;
        Teams = teams;
        Makers = makers;
    }

    public static string PathIn(string root) => System.IO.Path.Combine(root, "Game", "GameData", "General", "r3e-data.json");

    public static R3eData Load(string root) => Parse(File.ReadAllText(PathIn(root)));

    public static R3eData Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var r = doc.RootElement;

        IEnumerable<JsonElement> All(string section) =>
            r.TryGetProperty(section, out var s) && s.ValueKind == JsonValueKind.Object
                ? s.EnumerateObject().Select(p => p.Value)
                : [];
        static string Str(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
        static int Num(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : 0;

        var cars = All("cars").Select(c => new Car(Num(c, "Id"), Str(c, "Name"), Num(c, "Class"))).ToDictionary(c => c.Id);
        var classes = All("classes").ToDictionary(c => Num(c, "Id"), c => Str(c, "Name"));
        var tracks = All("tracks").Select(t => new Track(Num(t, "Id"), Str(t, "Name"),
                t.TryGetProperty("layouts", out var ls) && ls.ValueKind == JsonValueKind.Array
                    ? ls.EnumerateArray().Select(l => new Layout(Num(l, "Id"), Str(l, "Name"), Num(l, "Track"), Num(l, "MaxNumberOfVehicles"))).ToList()
                    : []))
            .ToDictionary(t => t.Id);
        var liveries = All("liveries").Select(l => new Livery(Num(l, "Id"), Str(l, "Name"), Str(l, "TeamName"), Num(l, "Car"))).ToDictionary(l => l.Id);
        var teams = All("teams").ToDictionary(t => Num(t, "Id"), t => Str(t, "Name"));
        var makers = All("manufacturers").ToDictionary(m => Num(m, "Id"), m => Str(m, "Name"));
        return new R3eData(cars, classes, tracks, liveries, teams, makers);
    }

    public static readonly R3eData Empty = Parse("{}");

    // Without the list (no install found) a report still reads; the ids stand in for the names.
    /// <summary>A car's liveries: a grid bigger than this makes RaceRoom repeat AI names and liveries.</summary>
    public int LiveriesOf(int carId) => Liveries.Values.Count(l => l.CarId == carId);

    /// <summary>The most cars a layout takes, or 0 when the list doesn't say.</summary>
    public int MaxCars(int layoutId) => Tracks.Values.SelectMany(t => t.Layouts).FirstOrDefault(l => l.Id == layoutId)?.MaxCars ?? 0;

    public string CarName(int id) => Cars.TryGetValue(id, out var c) && c.Name.Length > 0 ? c.Name : $"Car {id}";
    public string ClassName(int id) => Classes.TryGetValue(id, out var c) && c.Length > 0 ? c : $"Class {id}";
    public string TeamName(int id) => Teams.TryGetValue(id, out var t) ? t : "";
}
