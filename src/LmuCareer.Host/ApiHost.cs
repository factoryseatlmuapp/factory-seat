using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using LmuCareer.Core;
using LmuCareer.Core.Careers;
using LmuCareer.Core.Content;
using LmuCareer.Core.Drivers;
using LmuCareer.Core.Sims;
using Microsoft.Win32;

namespace LmuCareer.Host;

/// <summary>
/// What the page can ask the app to do. The page posts <c>{ id, method, args }</c>; the reply is
/// <c>{ id, ok, result }</c> or <c>{ id, ok: false, error }</c>.
/// </summary>
public sealed class ApiHost
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    private FileFilter CareerSave => new(T("Career save"), "*.career.json");

    private readonly IAppWindow _window;
    private readonly AppSettings _settings = AppSettings.Load();
    private readonly Locales _locales = Locales.Load();
    private readonly CareerStore _store = new(CareerStore.DefaultRoot);
    private readonly HallOfFame _hall = new(CareerStore.DefaultRoot);
    private readonly ContentCatalog _catalog = ContentCatalog.Default;
    // Made on first use: an LMU-only player never gets a drivers folder.
    private DriverStore? _drivers;
    private DriverStore Drivers => _drivers ??= new(CareerStore.DefaultRoot);
    private readonly ResultsWatcher _watcher;
    // 1.5: a companion app asking, by file, to start the race weekend (see OnStartRequested).
    private readonly ResultsWatcher _requests;
    private LmuInstall? _install;

    // 2.0: rFactor 2, for Factory Seat's rF2 seasons. Its results are watched beside LMU's.
    private readonly ResultsWatcher _rf2Watcher;
    private string? _rf2Root;

    // 2.0: RaceRoom, whose reports land under Documents whatever drive the game is on.
    private readonly ResultsWatcher _raceRoomWatcher;
    private string? _raceRoomRoot;

    // The career whose screen is open: only it listens for new results.
    private Guid? _watchedCareer;
    private string? _lastPosted;

    public ApiHost(IAppWindow window)
    {
        _window = window;
        _watcher = new ResultsWatcher(window.Invoke);
        _watcher.Settled += OnResultsSettled;
        if (_settings.LmuRoot is { } root && LmuInstall.LooksLikeInstall(root)) UseInstall(root);
        _rf2Watcher = new ResultsWatcher(window.Invoke);
        _rf2Watcher.Settled += OnResultsSettled;
        UseRf2(_settings.Rf2Root is { } rf2 && Rf2Adapter.Instance.LooksLikeInstall(rf2) ? rf2 : DetectRf2());
        _raceRoomWatcher = new ResultsWatcher(window.Invoke);
        _raceRoomWatcher.Settled += OnResultsSettled;
        UseRaceRoom(_settings.RaceRoomRoot is { } r3e && RaceRoomAdapter.Instance.LooksLikeInstall(r3e) ? r3e : DetectRaceRoom());

        // A request left from an earlier run is stale: it must never start a weekend later.
        try { File.Delete(StartRequestPath); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        _requests = new ResultsWatcher(window.Invoke);
        _requests.Settled += OnStartRequested;
        try
        {
            Directory.CreateDirectory(CareerStore.DefaultRoot);
            _requests.Watch(CareerStore.DefaultRoot, StartRequestFile);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Log($"Start requests not watched: {ex.Message}");
        }
    }

    /// <summary>
    /// The file a companion app (an in-game overlay, say) writes next to briefing.json to press
    /// "Start race weekend" for the player: its text is the career id from briefing.json. It's a
    /// file, not a server, so the app stays off the network.
    /// </summary>
    public const string StartRequestFile = "start-weekend.request";
    private static string StartRequestPath => Path.Combine(CareerStore.DefaultRoot, StartRequestFile);

    /// <summary>A request older than this is stale (written, say, while the app was busy or closing) and is dropped.</summary>
    private static readonly TimeSpan StartRequestMaxAge = TimeSpan.FromMinutes(1);

    /// <summary>
    /// A companion asked to start the race weekend. Honoured only for the career open on screen
    /// (the one briefing.json describes while "open"), and only when its next round is waiting to
    /// start; the file is removed either way, so a request is used once.
    /// </summary>
    private void OnStartRequested()
    {
        string text;
        bool stale;
        try
        {
            if (!File.Exists(StartRequestPath)) return;
            stale = DateTime.UtcNow - File.GetLastWriteTimeUtc(StartRequestPath) > StartRequestMaxAge;
            text = File.ReadAllText(StartRequestPath).Trim();
            File.Delete(StartRequestPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return; // Still being written: the next change brings it back here.
        }

        if (stale || !Guid.TryParse(text, out var id) || id != _watchedCareer) return;
        try
        {
            var career = _store.Load(id).Career;
            if (career.RetiredAt is not null || career.CurrentSeason.ArmedRound is not null || career.CurrentSeason.NextRound is null) return;
            Arm(career);
            career.LastPlayedAt = DateTimeOffset.Now;
            _store.Save(career);
            WriteBriefing(career);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or JsonException or InvalidDataException)
        {
            Log($"Start request not honoured: {ex.Message}");
            return;
        }
        _window.PostEvent(JsonSerializer.Serialize(new { @event = "weekendStarted", careerId = id }, Json));
    }

    private void UseInstall(string root)
    {
        _install = LmuInstall.Scan(root);
        _watcher.Watch(_install.ResultsFolder);
    }

    private void UseRf2(string? root)
    {
        _rf2Root = root;
        _rf2Watcher.Watch(root is null ? null : Rf2Adapter.Instance.ResultsFolder(root));
    }

    private void UseRaceRoom(string? root)
    {
        _raceRoomRoot = root;
        RaceRoomAdapter.Instance.UseInstall(root);
        _raceRoomWatcher.Watch(root is null ? null : RaceRoomAdapter.Instance.ResultsFolder(root), RaceRoomAdapter.Instance.ResultsPattern);
    }

    /// <summary>The rFactor 2 folders installed, or null without rF2.</summary>
    private List<string>? Rf2Content() => _rf2Root is null ? null : Rf2Adapter.Content(_rf2Root);

    /// <summary>rF2's catalog, plus the installed tracks it doesn't list so a custom event can still use them.</summary>
    private ContentCatalog Rf2Catalog()
    {
        var rf2 = _catalog.Only(Sim.Rf2);
        return _rf2Root is null ? rf2 : rf2 with { Tracks = [.. rf2.Tracks, .. Rf2Adapter.UnlistedTracks(_rf2Root, _catalog)] };
    }

    /// <summary>A Factory Seat career's rF2 content as installed now: rF2 adds and removes content as the player subscribes.</summary>
    private bool RefreshRf2(Career career)
    {
        if (career.Kind != CareerKind.FactorySeat) return false;
        var now = Rf2Content();
        if (now is null ? career.Rf2Content is null : career.Rf2Content?.SequenceEqual(now, StringComparer.OrdinalIgnoreCase) == true) return false;
        career.Rf2Content = now;
        return true;
    }

    /// <summary>Whether a Factory Seat career has RaceRoom as found now: a player can install or remove it between seasons.</summary>
    private bool RefreshRaceRoom(Career career)
    {
        if (career.Kind != CareerKind.FactorySeat || career.RaceRoom == (_raceRoomRoot is not null)) return false;
        career.RaceRoom = _raceRoomRoot is not null;
        return true;
    }

    private bool RefreshSims(Career career) => RefreshRf2(career) | RefreshRaceRoom(career);

    /// <summary>
    /// New results files have settled: re-check the open career's armed round and tell the page
    /// when something it should show has changed (a race to count, or a qualifying session).
    /// </summary>
    private void OnResultsSettled()
    {
        if (_watchedCareer is not Guid id) return;

        Career career;
        try
        {
            career = _store.Load(id).Career;
            career.NoLmu = _install is null;
        }
        catch (FileNotFoundException)
        {
            return;
        }
        if (career.CurrentSeason.ArmedRound is not { } armed || ResultsFolderFor(armed) is not { } folder) return;

        var evaluation = CareerActions.CheckArmedRound(_store, career, folder, SavesFolderFor(armed));
        // New practice: the briefing's pace advice changed, so the page redraws it.
        if (evaluation.PracticeChanged)
            _window.PostEvent(JsonSerializer.Serialize(new { @event = "practiceRead", careerId = id }, Json));
        var wrongCar = CareerActions.WrongCarRace(evaluation);
        if (evaluation.Status == RoundStatus.Waiting && evaluation.Qualifying is null && wrongCar is null
            && evaluation.RacedBeforeStart is null) return;

        var signature = $"{id}|{evaluation.Status}|{evaluation.Race?.FileName}|{evaluation.Qualifying?.FileName}|{wrongCar?.FileName}|{evaluation.RacedBeforeStart?.FileName}";
        if (signature == _lastPosted) return;
        _lastPosted = signature;

        // A race saved to finish later isn't news worth flashing for.
        if (evaluation.Status is not (RoundStatus.Waiting or RoundStatus.SavedToResume) || wrongCar is not null) _window.FlashIfInBackground();
        _window.PostEvent(JsonSerializer.Serialize(new
        {
            @event = "roundUpdate",
            careerId = id,
            evaluation = EvaluationView(evaluation),
        }, Json));
    }

    public string Handle(string message)
    {
        JsonElement id = default;
        try
        {
            using var doc = JsonDocument.Parse(message);
            id = doc.RootElement.GetProperty("id").Clone();
            var method = doc.RootElement.GetProperty("method").GetString() ?? "";
            var args = doc.RootElement.TryGetProperty("args", out var a) ? a.Clone() : default;

            var result = Dispatch(method, args);
            return JsonSerializer.Serialize(new { id, ok = true, result }, Json);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or JsonException
            or KeyNotFoundException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        {
            // A problem the player can fix comes with its message as a phrase, for the page to translate.
            return JsonSerializer.Serialize(new { id, ok = false, error = ex.Message, phrase = (ex as PlayerError)?.Phrase }, Json);
        }
        catch (Exception ex)
        {
            // A bug: logged for bug reports, and answered, so the page doesn't wait forever.
            Log($"App error: {ex}");
            return JsonSerializer.Serialize(new { id, ok = false, error = ex.Message, phrase = (Phrase?)null }, Json);
        }
    }

    private object? Dispatch(string method, JsonElement args) => method switch
    {
        "init" => Init(),
        "log" => Log(Str(args, "message")),
        "watchCareer" => WatchCareer(Str(args, "id")),
        "checkForUpdate" => CheckForUpdate(),
        "updateCardSeen" => UpdateCardSeen(Str(args, "version")),
        "browseLmu" => BrowseLmu(),
        "setLmuRoot" => SetLmuRoot(Str(args, "path")),
        "browseRf2" => BrowseRf2(),
        "setRf2Root" => SetRf2Root(Str(args, "path")),
        "rf2Catalog" => CatalogView(Rf2Catalog()),
        "browseRaceRoom" => BrowseRaceRoom(),
        "setRaceRoomRoot" => SetRaceRoomRoot(Str(args, "path")),
        "raceRoomCatalog" => CatalogView(_catalog.Only(Sim.RaceRoom)),
        "raceRoomSeries" => TierLadder.Default.Series.Where(s => s.Sim == Sim.RaceRoom)
            .Select(s => new { s.Id, s.Name, s.CarClass, s.Tier, s.Discipline }),
        "factorySeatStarts" => FactorySeatRules.StartSeries(
            new Career { Kind = CareerKind.FactorySeat, OwnedContent = Strings(args, "ownedPacks").ToList(), Rf2Content = Rf2Content(), RaceRoom = _raceRoomRoot is not null },
            TierLadder.Default, _catalog).Select(s => new { s.Id, s.Name, s.Sim, s.CarClass, s.Championship, s.Discipline }),
        "setPrefs" => SetPrefs(args),
        "openLocales" => OpenLocales(),
        "setUpOverlay" => SetUpOverlay(),
        "setTitleBar" => SetTitleBar(args.GetProperty("dark").GetBoolean()),
        "catalog" => CatalogView(),
        "defaultSeason" => CalendarBuilder.DefaultSeason(_catalog, Str(args, "carClass"), DriverRating.Silver,
            Strings(args, "ownedPacks"), _install, fullWec: args.TryGetProperty("fullWec", out var fullWec) && fullWec.GetBoolean(),
            championship: args.TryGetProperty("championship", out var championship) && championship.ValueKind == JsonValueKind.String ? championship.GetString() : null,
            rf2Content: Rf2Content()),
        "roundFor" => RoundFor(args),
        "createCareer" => CreateCareer(args),
        "listCareers" => _store.List(),
        "getCareer" => GetCareer(args),
        "renameCareer" => Change(args, c => c.Name = Str(args, "name").Trim()),
        "deleteCareer" => DeleteCareer(args),
        "exportCareer" => ExportCareer(args),
        "importCareer" => ImportCareer(),
        "armRound" => Change(args, c => Arm(StillRacing(c))),
        "retireCareer" => RetireCareer(args),
        "carryOverChoices" => CarryOverChoices(),
        "hallOfFame" => new { entries = _hall.Entries(), headStarts = HeadStarts.Unlocked(_hall.Entries()) },
        "disarmRound" => Change(args, c =>
        {
            var round = c.CurrentSeason.ArmedRound ?? throw new InvalidOperationException("No round is armed.");
            RoundFlow.Disarm(round);
            RoundEvents.Disarmed(_store.Root, c, round, DateTimeOffset.Now);
        }),
        "setRoundLength" => Change(args, c => RoundFlow.SetLength(c.CurrentSeason, OptInt(args, "minutes"), OptInt(args, "fuel"))),
        // 1.5: the pit plans the next round offers at a length, for the Race length window.
        "pitPlans" => PitPlans(Load(args), OptInt(args, "minutes")),
        "skipRound" => Change(args, c =>
        {
            var round = c.CurrentSeason.NextRound ?? throw new InvalidOperationException("No rounds left.");
            RoundFlow.Skip(round);
            RoundEvents.Skipped(_store.Root, c, round, DateTimeOffset.Now);
            RookieTryouts.Settle(c, DateTimeOffset.Now);
        }),
        "checkRound" => CheckRound(Load(args)),
        "seeAchievements" => See(args),
        "trophyRoom" => TrophyRooms(),
        "seasonRecap" => SeasonRecap.For(Load(args), args.GetProperty("season").GetInt32(), TrophyRooms()),
        "saveImage" => SaveImage(args),
        "countRaceBeforeStart" => Change(args, c => CareerActions.CountRaceBeforeStart(
            c.CurrentSeason.ArmedRound ?? throw new InvalidOperationException("No round is armed."),
            CareerActions.CheckArmedRound(_store, c, ArmedResultsFolder(c), ArmedSavesFolder(c)))),
        "acceptRound" => AcceptRound(args),
        "endSeason" => EndSeason(args),
        "setOwnedContent" => Change(args, c => c.OwnedContent = Strings(args, "ownedPacks")
            .Where(p => _catalog.Packs.Any(k => k.Id == p && k.Sim is Sim.Lmu or Sim.RaceRoom) && p != ContentCatalog.BasePack).Distinct().ToList()),
        "acceptGuest" => Change(args, c => GuestDrives.Accept(c, Str(args, "offerId"),
            args.TryGetProperty("minutes", out var guestMinutes) && guestMinutes.ValueKind == JsonValueKind.Number ? guestMinutes.GetInt32() : null, _catalog)),
        "withdrawGuest" => Change(args, c => GuestDrives.Withdraw(c, Str(args, "offerId"))),
        "acceptTest" => Change(args, c => TestDays.Accept(c, Str(args, "offerId"), _catalog)),
        "counterOffer" => Change(args, c => Negotiation.Counter(StillRacing(c), Str(args, "offerId"),
            args.GetProperty("gain").GetDecimal(), args.GetProperty("loss").GetDecimal(),
            Strings(args, "perks").Select(Enum.Parse<Perk>).ToList(), _catalog, _install)),
        "answerTeamOffer" => Change(args, c =>
        {
            if (args.TryGetProperty("sign", out var signEarly) && signEarly.GetBoolean()) MidSeason.Sign(StillRacing(c), Str(args, "offerId"), DateTimeOffset.Now);
            else MidSeason.Decline(StillRacing(c), Str(args, "offerId"));
        }),
        "retireNoSeat" => RetireNoSeat(args),
        "choosePath" => Change(args, c => Progression.ChoosePath(c, Str(args, "path") == "prototype" ? CareerPath.Prototype : CareerPath.Gt, _catalog, _install)),
        "withdrawTest" => Change(args, c => TestDays.Withdraw(c, Str(args, "offerId"))),
        "readMessage" => ReadMessage(args),
        "roundAnalysis" => RoundAnalysis(args),
        "seasonStandings" => SeasonStandings(args),
        "answerInterview" => Change(args, c => Paddock.Answer(c, Str(args, "messageId"),
            Enum.Parse<InterviewTone>(Str(args, "tone")), _settings.RollAnswers ? Random.Shared : null)),
        "answerApproach" => Change(args, c => Sponsorship.AnswerApproach(c, Str(args, "messageId"),
            args.TryGetProperty("sign", out var sign) && sign.GetBoolean())),
        "setWeather" => Change(args, c => Weather.SetMode(c, WeatherModeOf(Str(args, "weather")))),
        "setLineups" => Change(args, c => c.Lineups = LineupsOf(Str(args, "lineups"))),
        "nameTeam" => Change(args, c => CareerActions.NameTeam(c.CurrentSeason, Str(args, "name"))),
        "setNationality" => Change(args, c => c.Nationality = Nationality(Str(args, "nationality"))),
        "signSponsor" => Change(args, c => Sponsorship.Sign(c.CurrentSeason, Str(args, "sponsorId"))),
        "dropSponsor" => Change(args, c => Sponsorship.Drop(c.CurrentSeason, Str(args, "sponsorId"))),
        "sponsorLivery" => Change(args, c => Sponsorship.SetLivery(c.CurrentSeason, Str(args, "sponsorId"),
            args.TryGetProperty("running", out var running) && running.GetBoolean())),
        "startNextSeason" => StartNextSeason(args),
        "startFreeSeason" => StartFreeSeason(args),
        "changeCar" => Change(args, c => CareerActions.ChangeCar(c,
            _catalog.Cars.FirstOrDefault(car => car.Folder == Str(args, "carFolder"))
                ?? throw new KeyNotFoundException($"No car \"{Str(args, "carFolder")}\"."))),
        _ => throw new InvalidOperationException($"Unknown request \"{method}\"."),
    };

    /// <summary>
    /// Looks for a newer release in the background and tells the page if there is one. Nothing is
    /// sent but the request itself; a failure (offline, rate limited) is silently ignored.
    /// </summary>
    private object? CheckForUpdate()
    {
        if (!_settings.CheckForUpdates) return null;
        _ = Task.Run(async () =>
        {
            if (await Updates.LatestRelease() is not { } latest || !Updates.IsNewer(latest.Version)) return;
            var version = latest.Version.ToString(3);
            _window.Invoke(() => _window.PostEvent(JsonSerializer.Serialize(new
            {
                @event = "updateAvailable",
                version,
                url = latest.Url,
                highlights = latest.HighlightsIn(Language),
                // The card opens once per version; after that the top bar button is the reminder.
                card = _settings.UpdateCardSeen != version,
            }, Json)));
        });
        return null;
    }

    private object? UpdateCardSeen(string version)
    {
        _settings.UpdateCardSeen = version;
        _settings.Save();
        return null;
    }

    private string ResultsFolder => _install?.ResultsFolder
        ?? throw new PlayerError("Choose your Le Mans Ultimate folder in Settings first.");

    private string? ResultsFolderFor(Round round) => round.Sim switch
    {
        Sim.Rf2 => _rf2Root is null ? null : Rf2Adapter.Instance.ResultsFolder(_rf2Root),
        Sim.RaceRoom => _raceRoomRoot is null ? null : RaceRoomAdapter.Instance.ResultsFolder(_raceRoomRoot),
        _ => _install?.ResultsFolder,
    };

    /// <summary>The results folder of the sim the armed round is raced in.</summary>
    private string ArmedResultsFolder(Career career) =>
        career.CurrentSeason.ArmedRound switch
        {
            { Sim: Sim.Rf2 } round => ResultsFolderFor(round) ?? throw new PlayerError("Choose your rFactor 2 folder in Settings first."),
            { Sim: Sim.RaceRoom } round => ResultsFolderFor(round) ?? throw new PlayerError("Choose your RaceRoom folder in Settings first."),
            _ => ResultsFolder,
        };

    // Only LMU saves race weekends to resume.
    private string? SavesFolderFor(Round round) => round.Sim == Sim.Lmu ? _install?.RaceSavesFolder : null;

    private object CheckRound(Career career) =>
        EvaluationView(CareerActions.CheckArmedRound(_store, career, ArmedResultsFolder(career), ArmedSavesFolder(career)));

    private string? ArmedSavesFolder(Career career) => career.CurrentSeason.ArmedRound is { } round ? SavesFolderFor(round) : _install?.RaceSavesFolder;

    private object? WatchCareer(string id)
    {
        _watchedCareer = Guid.TryParse(id, out var guid) ? guid : null;
        if (_watchedCareer is null) Closing();
        _lastPosted = null;
        return null;
    }

    /// <summary>Page errors go to page-errors.log next to the saves, for bug reports.</summary>
    private static object? Log(string message)
    {
        var file = Path.Combine(CareerStore.DefaultRoot, "page-errors.log");
        File.AppendAllText(file, $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss} {message}{Environment.NewLine}");
        return null;
    }

    /// <summary>A country the app knows (an ISO code from <see cref="Countries"/>), or null.</summary>
    private static string? Nationality(string code) =>
        Countries.Contains(code.Trim(), StringComparer.OrdinalIgnoreCase) ? code.Trim().ToUpperInvariant() : null;

    /// <summary>Every country Windows has a region for, as ISO codes; the page names them in the app's language.</summary>
    private static readonly IReadOnlyList<string> Countries = System.Globalization.CultureInfo.GetCultures(System.Globalization.CultureTypes.SpecificCultures)
        .Select(c => { try { return new System.Globalization.RegionInfo(c.Name).TwoLetterISORegionName; } catch (ArgumentException) { return ""; } })
        .Where(c => c.Length == 2 && char.IsLetter(c[0]) && char.IsLetter(c[1]))
        .Distinct().Order().ToList();

    /// <summary>The nationality a new career starts with: the Windows region, read on this PC only.</summary>
    private static string? DefaultNationality()
    {
        try { return Nationality(System.Globalization.RegionInfo.CurrentRegion.TwoLetterISORegionName); }
        catch (ArgumentException) { return null; }
    }

    private object Init() => new
    {
        countries = Countries,
        defaultNationality = DefaultNationality(),
        settings = _settings,
        lmu = LmuView(_settings.LmuRoot),
        detectedLmu = _install is null ? DetectLmu() : null,
        rf2 = new { root = _rf2Root, chosen = _settings.Rf2Root is not null },
        raceRoom = new { root = _raceRoomRoot, chosen = _settings.RaceRoomRoot is not null },
        careers = _store.List(),
        features = new { aiDriverSwaps = Features.AiDriverSwaps },
        version = Updates.CurrentLabel,
        locale = LocaleView(),
    };

    private string Language => _locales.Resolve(_settings.Language, _settings.LmuRoot);

    /// <summary>The language to show and its translations, and the languages to choose from in Settings.</summary>
    private object LocaleView()
    {
        var language = Language;
        var steam = Locales.SteamCode(_settings.LmuRoot);
        return new
        {
            language,
            choice = _settings.Language,
            // LMU in English follows Windows for US or UK spelling, so name the one in use.
            lmuLanguage = steam == Locales.English ? _locales.Resolve("auto", _settings.LmuRoot) : steam,
            available = _locales.Available().Select(l => new { code = l.Code, name = l.Name }),
            strings = _locales.Strings(language),
            problems = _locales.Problems,
        };
    }

    /// <summary>
    /// Opens the folder players put translation files in, with a note on where to start the first
    /// time: the template and instructions are on GitHub.
    /// </summary>
    private object? OpenLocales()
    {
        Directory.CreateDirectory(Locales.OwnFolder);
        var readme = Path.Combine(Locales.OwnFolder, "README.txt");
        if (!File.Exists(readme))
        {
            File.WriteAllText(readme,
                "Translations for Factory Seat. Each language is one file here, named for its code (de.json, pt-BR.json).\r\n" +
                "A file for a language the app already has only needs the strings you want to change.\r\n\r\n" +
                "The template with every string, and how to translate it:\r\n" +
                "https://github.com/factoryseatlmuapp/factory-seat/tree/main/src/LmuCareer.App/locales\r\n\r\n" +
                "Restart the app (or pick the language again in Settings) to see your changes.\r\n");
        }
        _window.OpenFolder(Locales.OwnFolder);
        return null;
    }

    /// <summary>Puts a fresh copy of the OBS overlay next to briefing.json and opens the folder.</summary>
    private object? SetUpOverlay()
    {
        StreamOverlay.Write(CareerStore.DefaultRoot);
        _window.OpenFolder(CareerStore.DefaultRoot);
        return null;
    }

    /// <summary>No career is open any more (the player left it, or the app is closing): briefing.json says so.</summary>
    public static void Closing()
    {
        try { BriefingFile.MarkClosed(CareerStore.DefaultRoot); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Text the app shows itself, outside the page.</summary>
    private string T(string text) => _locales.Text(Language, text);

    private static object LmuView(string? root) => new
    {
        root,
        valid = root is not null && LmuInstall.LooksLikeInstall(root),
    };

    private static string? DetectLmu() =>
        SteamRoots().Where(Directory.Exists).Select(LmuInstall.FindViaSteam).FirstOrDefault(r => r is not null);

    /// <summary>Where Steam may be: the registry's answer on Windows; the native, Flatpak and Snap installs on Linux.</summary>
    private static IEnumerable<string> SteamRoots()
    {
        if (OperatingSystem.IsWindows())
        {
            var steam = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
            return new[] { steam?.Replace('/', '\\'), @"C:\Program Files (x86)\Steam", @"C:\Program Files\Steam" }.OfType<string>();
        }
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return
        [
            Path.Combine(home, ".local", "share", "Steam"),
            Path.Combine(home, ".steam", "steam"),
            Path.Combine(home, ".var", "app", "com.valvesoftware.Steam", ".local", "share", "Steam"),
            Path.Combine(home, "snap", "steam", "common", ".local", "share", "Steam"),
        ];
    }

    private object BrowseLmu()
    {
        if (_window.PickFolder(T("Choose your Le Mans Ultimate folder")) is not { } folder) return new { path = (string?)null, valid = false };
        return new { path = folder, valid = LmuInstall.LooksLikeInstall(folder) };
    }

    private object BrowseRf2()
    {
        if (_window.PickFolder(T("Choose your rFactor 2 folder")) is not { } folder) return new { path = (string?)null, valid = false };
        return new { path = folder, valid = Rf2Adapter.Instance.LooksLikeInstall(folder) };
    }

    private object SetRf2Root(string path)
    {
        if (!Rf2Adapter.Instance.LooksLikeInstall(path))
            throw new PlayerError("That folder doesn't look like an rFactor 2 install. It should contain Installed, UserData and Bin64 folders.");
        UseRf2(path);
        _settings.Rf2Root = path;
        _settings.Save();
        return new { root = path, chosen = true };
    }

    private object BrowseRaceRoom()
    {
        if (_window.PickFolder(T("Choose your RaceRoom folder")) is not { } folder) return new { path = (string?)null, valid = false };
        return new { path = folder, valid = RaceRoomAdapter.Instance.LooksLikeInstall(folder) };
    }

    private object SetRaceRoomRoot(string path)
    {
        if (!RaceRoomAdapter.Instance.LooksLikeInstall(path))
            throw new PlayerError("That folder doesn't look like a RaceRoom install. It should contain a Game folder with RRRE64.exe in it.");
        UseRaceRoom(path);
        _settings.RaceRoomRoot = path;
        _settings.Save();
        return new { root = path, chosen = true };
    }

    private static string? DetectRaceRoom() =>
        SteamRoots().Where(Directory.Exists).Select(RaceRoomAdapter.Instance.FindViaSteam).FirstOrDefault(r => r is not null);

    private static string? DetectRf2() =>
        SteamRoots().Where(Directory.Exists).Select(Rf2Adapter.Instance.FindViaSteam).FirstOrDefault(r => r is not null);

    private object SetLmuRoot(string path)
    {
        if (!LmuInstall.LooksLikeInstall(path))
            throw new PlayerError("That folder doesn't look like a Le Mans Ultimate install. It should contain Installed and UserData folders.");
        UseInstall(path);
        _settings.LmuRoot = path;
        _settings.Save();
        return LmuView(path);
    }

    private AppSettings SetPrefs(JsonElement args)
    {
        if (args.TryGetProperty("theme", out var theme)) _settings.Theme = theme.GetString() ?? "system";
        if (args.TryGetProperty("language", out var language)) _settings.Language = language.GetString() is { Length: > 0 } code ? code : "auto";
        if (args.TryGetProperty("soundVolume", out var volume)) _settings.SoundVolume = Math.Clamp(volume.GetDouble(), 0, 1);
        if (args.TryGetProperty("muted", out var muted)) _settings.Muted = muted.GetBoolean();
        if (args.TryGetProperty("garageSweep", out var sweep)) _settings.GarageSweep = sweep.GetBoolean();
        if (args.TryGetProperty("garageLook", out var look)) _settings.GarageLook = look.GetBoolean();
        if (args.TryGetProperty("checkForUpdates", out var updates)) _settings.CheckForUpdates = updates.GetBoolean();
        if (args.TryGetProperty("showAnswerOutcomes", out var showOutcomes)) _settings.ShowAnswerOutcomes = showOutcomes.GetBoolean();
        if (args.TryGetProperty("rollAnswers", out var roll)) _settings.RollAnswers = roll.GetBoolean();
        if (args.TryGetProperty("tourSeen", out var tour)) _settings.TourSeen = tour.ValueKind == JsonValueKind.String ? tour.GetString() : null;
        if (args.TryGetProperty("toursSeen", out var tours))
            _settings.ToursSeen = tours.EnumerateArray().Select(x => x.GetString() ?? "").Where(x => x.Length > 0).Distinct().ToList();
        if (args.TryGetProperty("customSponsors", out var own))
            _settings.CustomSponsors = (JsonSerializer.Deserialize<List<OwnSponsor>>(own.GetRawText(), Json) ?? [])
                .Where(s => s.Id.StartsWith("own-", StringComparison.Ordinal) && s.Name.Trim().Length > 0)
                .Select(s => { s.Name = s.Name.Trim(); s.Region = s.Region.Trim(); return s; })
                .ToList();
        if (args.TryGetProperty("builtLiveries", out var built))
            _settings.BuiltLiveries = built.EnumerateArray().Select(x => x.GetString() ?? "").Where(x => x.Length > 0).Distinct().ToList();
        _settings.Save();
        return _settings;
    }

    private object? SetTitleBar(bool dark)
    {
        _window.SetDarkTitleBar(dark);
        return null;
    }

    /// <summary>LMU's catalog, with each track, layout and car marked as installed or not.</summary>
    private object CatalogView() => CatalogView(_catalog.Only(Sim.Lmu));

    private object CatalogView(ContentCatalog catalog)
    {
        var rf2 = new HashSet<string>(Rf2Content() ?? [], StringComparer.OrdinalIgnoreCase);
        // LMU installs every pack; rFactor 2 installs only what the player owns.
        bool Installed(Sim sim, string folder) => sim != Sim.Rf2 || rf2.Contains(folder);
        return CatalogView(catalog, Installed);
    }

    private object CatalogView(ContentCatalog catalog, Func<Sim, string, bool> Installed) => new
    {
        packs = catalog.Packs,
        tracks = catalog.Tracks.Select(t => new
        {
            t.Folder, t.Name, t.Location, t.Country, t.LengthKm, t.Pack, t.Sim,
            installed = Installed(t.Sim, t.Folder),
            layouts = t.Layouts.Select(l => new
            {
                file = l.Key, name = l.Value, lmuName = t.LmuName(l.Key),
                installed = t.Sim == Sim.Lmu ? _install?.HasLayout(t.Folder, l.Key) ?? true : Installed(t.Sim, t.Folder),
                maxCars = t.Sim == Sim.RaceRoom && int.TryParse(l.Key, out var layoutId) ? RaceRoomAdapter.Instance.Names.MaxCars(layoutId) : 0,
            }),
        }),
        cars = catalog.Cars.Select(c => new
        {
            c.Folder, c.Name, c.Class, c.Pack, c.CarTypes, c.Seasons, c.Sim, c.Version,
            installed = c.Sim == Sim.Lmu ? _install?.CarFolders.Contains(c.Folder, StringComparer.OrdinalIgnoreCase) ?? true : Installed(c.Sim, c.Folder),
            liveries = c.Sim == Sim.RaceRoom && int.TryParse(c.Folder, out var carId) ? RaceRoomAdapter.Instance.Names.LiveriesOf(carId) : 0,
        }),
        events = catalog.Events,
        sponsors = catalog.Sponsors,
    };

    private Round RoundFor(JsonElement args)
    {
        var carClass = Str(args, "carClass");
        int? minutes = args.TryGetProperty("minutes", out var m) && m.ValueKind == JsonValueKind.Number ? m.GetInt32() : null;

        if (args.TryGetProperty("eventId", out var eventId) && eventId.GetString() is { Length: > 0 } idValue)
        {
            var e = _catalog.Event(idValue) ?? throw new KeyNotFoundException($"No event \"{idValue}\".");
            return CalendarBuilder.RoundFor(_catalog, e, carClass, DriverRating.Silver, minutes);
        }

        // A custom event on any layout, in the sim the track is in.
        var custom = args.GetProperty("custom");
        var folder = Str(custom, "folder");
        var track = _catalog.Track(folder) ?? Rf2Catalog().Track(folder);
        var sim = track?.Sim ?? Sim.Lmu;
        var customEvent = new EventInfo(
            Id: "",
            Name: Str(custom, "name"),
            Series: "custom",
            Month: custom.TryGetProperty("month", out var month) ? month.GetInt32() : 0,
            StartTime: custom.TryGetProperty("startTime", out var start) ? start.GetString() ?? "12:00" : "12:00",
            // Another sim's races are sprints set by their minutes, with no real-world length to scale from.
            Hours: sim == Sim.Lmu ? custom.GetProperty("hours").GetDouble() : 0,
            Folder: folder,
            Layout: Str(custom, "layout"))
        {
            Sim = sim,
            Minutes = sim == Sim.Lmu ? null : 20,
        };
        if (customEvent.Name.Trim().Length == 0) throw new PlayerError("Give the custom event a name.");
        var round = CalendarBuilder.RoundFor(_catalog, customEvent, carClass, DriverRating.Silver, minutes);
        if (track is not null) round.TrackCourse = track.Name;
        return round;
    }

    private object CreateCareer(JsonElement args)
    {
        var carClass = Str(args, "carClass");
        var carFolder = Str(args, "carFolder");
        var car = _catalog.Cars.FirstOrDefault(c => c.Folder == carFolder) ?? throw new KeyNotFoundException($"No car \"{carFolder}\".");
        var name = Str(args, "name").Trim();
        if (name.Length == 0) throw new PlayerError("Give the career a name.");

        var rounds = args.GetProperty("rounds").EnumerateArray().Select(r => RoundFor(Merge(r, carClass))).ToList();

        var now = DateTimeOffset.Now;
        var career = new Career
        {
            Name = name,
            CreatedAt = now,
            LastPlayedAt = now,
            DriverName = Str(args, "driverName").Trim(),
            Nationality = Nationality(args.TryGetProperty("nationality", out var nationality) ? nationality.GetString() ?? "" : ""),
            ChampionshipOnly = args.TryGetProperty("championshipOnly", out var championshipOnly) && championshipOnly.GetBoolean(),
            GteClassic = carClass == LmuLadder.Gte && args.TryGetProperty("gteClassic", out var gteClassic) && gteClassic.GetBoolean(),
            Weather = args.TryGetProperty("weather", out var weather) && weather.ValueKind == JsonValueKind.String ? WeatherModeOf(weather.GetString() ?? "") : WeatherMode.Off,
            Lineups = args.TryGetProperty("lineups", out var lineups) && lineups.ValueKind == JsonValueKind.String ? LineupsOf(lineups.GetString() ?? "") : Lineups.Open,
            Path = args.TryGetProperty("path", out var path) ? path.GetString() switch
            {
                "gt" => CareerPath.Gt,
                "prototype" => CareerPath.Prototype,
                _ => null,
            } : null,
            OwnedContent = Strings(args, "ownedPacks").ToList(),
            CurrentSeason = new Season
            {
                Number = 1,
                Car = new CareerCar(car.CarTypes.FirstOrDefault() ?? "", carClass, Str(args, "carNumber").Trim(), Str(args, "teamName").Trim())
                {
                    Folder = car.Folder,
                    OtherCarTypes = car.CarTypes.Skip(1).ToList(),
                    TeamNamed = args.TryGetProperty("teamNamed", out var teamNamed) && teamNamed.GetBoolean() && Str(args, "teamName").Trim().Length > 0,
                },
                Contract = new Contract
                {
                    TeamName = Str(args, "teamName").Trim(),
                    Tier = 2,
                    TargetPosition = Progression.DefaultTarget,
                },
                Rounds = CalendarBuilder.Number(rounds),
                ReputationRules = Progression.CurrentReputationRules,
            },
        };
        if (career.CurrentSeason.Rounds.Count == 0) throw new PlayerError("The season needs at least one round.");
        var driver = args.TryGetProperty("kind", out var kind) && kind.GetString() == "factorySeat" ? StartFactorySeat(career, args, now) : null;
        career.CurrentSeason.ReputationRules = Progression.ReputationRulesFor(career);
        if (driver is null && args.TryGetProperty("newGamePlus", out var ngp) && ngp.ValueKind == JsonValueKind.Object) StartNewGamePlus(career, ngp);
        // A class with too few teams to try out for keeps the team the player picked.
        var carriedOver = args.TryGetProperty("carryFrom", out var carried) && carried.ValueKind == JsonValueKind.String && carried.GetString() is { Length: > 0 };
        if (RookieTryouts.Required(driver is not null, carriedOver, carClass)
            || args.TryGetProperty("tryouts", out var tryouts) && tryouts.ValueKind == JsonValueKind.True)
        {
            if (LmuLadder.IsOtherSim(carClass)) throw new PlayerError("Tryouts are held in LMU.");
            RookieTryouts.Plan(career, _catalog, _install);
        }

        // The driver's file first: saving the career fills in its record.
        if (driver is not null) Drivers.Save(driver);
        _store.Save(career);
        return new { id = career.Id };
    }

    /// <summary>
    /// Makes the new career a Factory Seat one: a new driver, or a copy of an LMU career's driver
    /// (once per LMU career). It's a full career with the tier ladder for a road.
    /// </summary>
    private Driver StartFactorySeat(Career career, JsonElement args, DateTimeOffset now)
    {
        if (career.ChampionshipOnly || career.GteClassic) throw new PlayerError("A Factory Seat career is a full career.");
        Driver driver;
        if (args.TryGetProperty("carryFrom", out var from) && Guid.TryParse(from.GetString(), out var lmuId))
        {
            if (Drivers.List().Any(d => d.CarriedFrom == lmuId)) throw new PlayerError("That career's driver has already been carried over.");
            driver = DriverSync.CarryOver(_store.Load(lmuId).Career, TierLadder.Default, _catalog, now);
        }
        else
        {
            driver = new Driver { Name = career.DriverName, Nationality = career.Nationality, Year = now.Year, CreatedAt = now };
        }
        driver.Pace = args.TryGetProperty("pace", out var pace) && Enum.TryParse<Pace>(pace.GetString(), out var p) ? p : Pace.ProperCareer;
        career.Path = null;
        career.Kind = CareerKind.FactorySeat;
        RefreshSims(career);
        FactorySeatRules.Begin(career, driver, TierLadder.Default, _catalog);
        return driver;
    }

    /// <summary>The LMU careers whose driver can still start a Factory Seat career.</summary>
    private object CarryOverChoices()
    {
        var carried = Drivers.List().Select(d => d.CarriedFrom).OfType<Guid>().ToHashSet();
        return _store.List()
            .Where(c => c.Kind == CareerKind.LmuCareer && !c.ChampionshipOnly && !carried.Contains(c.Id))
            .Select(c => new { c.Id, c.Name, c.CarClass, c.Reputation })
            .ToList();
    }

    /// <summary>
    /// Makes a new career New Game+, with the head starts picked (only ones the Hall of Fame has
    /// unlocked count). Needs a retired career; championship-only careers have no ladder to replay.
    /// </summary>
    private void StartNewGamePlus(Career career, JsonElement ngp)
    {
        var hall = _hall.Entries();
        if (hall.Count == 0) throw new PlayerError("New Game+ opens once a career has retired.");
        if (career.ChampionshipOnly) throw new PlayerError("New Game+ is a career: it can't be championship only.");
        var unlocked = HeadStarts.Unlocked(hall);
        var picked = Strings(ngp, "headStarts").Where(unlocked.Contains).Distinct().ToList();
        var legacy = ngp.TryGetProperty("legacy", out var l) && Guid.TryParse(l.GetString(), out var id)
            ? hall.FirstOrDefault(e => e.CareerId == id) : null;
        legacy ??= hall.OrderByDescending(e => e.RetiredAt).First();

        career.NewGamePlus = new NewGamePlusState { HeadStarts = picked, Legacy = legacy.CareerId, OldRival = legacy.Rival };
        career.Reputation = HeadStarts.StartingReputation(picked);
        if (picked.Contains(HeadStarts.FrontRunner) && career.CurrentSeason.Contract is { } contract)
        {
            contract.Tier = 1;
            contract.TargetPosition = Progression.TargetFor(1);
        }
    }

    /// <summary>A round spec from the season builder, with the career's class added.</summary>
    private static JsonElement Merge(JsonElement round, string carClass)
    {
        var dict = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(round.GetRawText()) ?? [];
        dict["carClass"] = JsonSerializer.SerializeToElement(carClass);
        return JsonSerializer.SerializeToElement(dict);
    }

    private Career Load(JsonElement args)
    {
        var loaded = _store.Load(Guid.Parse(Str(args, "id")));
        loaded.Career.NoLmu = _install is null;
        return loaded.Career;
    }

    /// <summary>A counted round's lap analysis: the debrief's figures, the player's laps and the AI's class bests.</summary>
    private object? RoundAnalysis(JsonElement args)
    {
        var career = Load(args);
        var seasonNumber = args.GetProperty("season").GetInt32();
        var roundNumber = args.GetProperty("round").GetInt32();
        var round = career.PastSeasons.Append(career.CurrentSeason).FirstOrDefault(s => s.Number == seasonNumber)?
            .Rounds.FirstOrDefault(r => r.Number == roundNumber)
            ?? throw new KeyNotFoundException("No such round.");
        var me = round.Result?.Entries.FirstOrDefault(e => e.Entry.IsPlayer)?.Entry;
        if (me is null) return null;
        return new
        {
            eventName = round.EventName,
            report = DebriefReport.For(round),
            laps = me.LapRecords,
            classBest = round.Result!.Debrief?.ClassBests.FirstOrDefault(b => b.CarClass == me.CarClass),
        };
    }

    /// <summary>A finished season's final standings, for the Career tab's season list.</summary>
    private object SeasonStandings(JsonElement args)
    {
        var career = Load(args);
        var seasonNumber = args.GetProperty("season").GetInt32();
        var season = career.PastSeasons.Append(career.CurrentSeason).FirstOrDefault(s => s.Number == seasonNumber)
            ?? throw new KeyNotFoundException("No such season.");
        return new
        {
            season = season.Number,
            carClass = season.Car.CarClass,
            teamName = season.Car.TeamName,
            rounds = season.ChampionshipRounds.Where(r => r.State == RoundState.Completed)
                .Select(r => new { number = season.RaceNumber(r), eventName = r.EventName }),
            standings = season.Standings(),
        };
    }

    /// <summary>Marks a message read (or all, with no messageId). Reading mail isn't playing: the career keeps its place in the list.</summary>
    private object ReadMessage(JsonElement args)
    {
        var career = Load(args);
        Inbox.MarkRead(career, args.TryGetProperty("messageId", out var message) ? message.GetString() : null);
        _store.Save(career);
        return CareerViewData(career);
    }

    /// <summary>Every career's wins and titles, for the trophy room (it shows one career or all of them). A save that won't load is left out.</summary>
    private IReadOnlyList<CareerTrophies> TrophyRooms()
    {
        var rooms = new List<CareerTrophies>();
        foreach (var summary in _store.List())
        {
            try
            {
                rooms.Add(TrophyRoom.For(_store.Load(summary.Id).Career, _catalog));
            }
            catch (Exception ex) when (ex is IOException or JsonException or InvalidDataException)
            {
                Log($"trophy room: {summary.Name} not read: {ex.Message}");
            }
        }
        return rooms;
    }

    /// <summary>The unlock pop-ups have been shown. Not playing: the career keeps its place in the list.</summary>
    private object See(JsonElement args)
    {
        var career = Load(args);
        if (Achievements.MarkSeen(career)) _store.Save(career);
        return new { };
    }

    private object Change(JsonElement args, Action<Career> change)
    {
        var career = Load(args);
        change(career);
        career.LastPlayedAt = DateTimeOffset.Now;
        _store.Save(career);
        return CareerView(career);
    }

    /// <summary>Opens a career, making the season's sponsor and guest drive offers the first time it's opened before the season starts.</summary>
    private object GetCareer(JsonElement args)
    {
        var career = Load(args);
        var sponsors = Sponsorship.EnsureOffers(career, _catalog, _settings.BuiltLiveries,
            _settings.CustomSponsors.Select(s => s.ToSponsor()).ToList(), language: Language);
        var guests = VenueCars.Fix(career, _catalog);
        guests |= GuestDrives.EnsureOffers(career, _catalog, _install);
        guests |= TestDays.EnsureOffers(career, _catalog, _install);
        var customTeam = CareerActions.RecognizeCustomTeam(career);
        var phrases = CareerActions.AddPhrases(career);
        var reviews = CareerActions.RepairElmsReviews(career, _catalog);
        var debriefs = Debriefs.Backfill(career, _install?.ResultsFolder);
        var inbox = Inbox.Start(career, DateTimeOffset.Now);
        var rf2 = RefreshSims(career);
        if (sponsors || guests || customTeam || phrases || reviews || debriefs || inbox || rf2) _store.Save(career);
        return CareerView(career);
    }

    /// <summary>The career for the page, after checking for achievements its latest change earned.</summary>
    private object CareerView(Career career)
    {
        // A New Game+ season's rounds get their floor as soon as they exist; then the weather, which follows the floor's wet rounds.
        if ((Achievements.Update(career, _catalog, DateTimeOffset.Now).Count > 0) | Floor.Fill(career) | Weather.Fill(career)) _store.Save(career);
        WriteBriefing(career);
        return CareerViewData(career);
    }

    /// <summary>
    /// Keeps briefing.json next to the saves up to date with the career on screen, for companion
    /// apps. A file that can't be written (locked by a reader) waits for the next change.
    /// </summary>
    private void WriteBriefing(Career career)
    {
        try
        {
            BriefingFile.For(career, ContentCatalog.Default, Updates.CurrentLabel, DateTimeOffset.Now, AiStrengthNow(),
                career.DriverId is { } driverId ? Drivers.Load(driverId) : null)
                .Write(CareerStore.DefaultRoot);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log($"briefing.json not written: {ex.Message}");
        }
    }

    private object CareerViewData(Career career)
    {
        var driver = career.DriverId is { } driverId ? Drivers.Load(driverId) : null;
        return new
        {
            career,
            // Every achievement and progress on the ones still to earn; what's earned is in the career (unseen ones pop up).
            canRetire = Retirement.CanRetire(career),
            // 1.5.1: the briefing's temperatures in LMU's own units.
            fahrenheit = _install is not null && WeatherProof.Fahrenheit(_install.SettingsFile) == true,
            atLastResort = Retirement.AtLastResort(career),
            // Guest drives are raced in LMU, so without it there's no guest-drive perk to ask for.
            guestDrives = _install is not null,
            // 2.0: which LMP2 calendar the next season's builder starts on.
            suggestFullWec = FactorySeatRules.SuggestFullWec(career, LmuLadder.Lmp2, TierLadder.Default, _catalog),
            // 2.0: the series each offer's seat is in, highest first, and the championship its calendar comes from.
            seats = career.Kind != CareerKind.FactorySeat ? null : career.Offers.Concat(career.EarlyOffers).DistinctBy(o => o.Id).ToDictionary(o => o.Id, o => new
            {
                names = FactorySeatRules.SeatsOf(o, TierLadder.Default, _catalog).Select(s => s.Name).ToList(),
                championship = o.SeriesId is { Length: > 0 } id ? TierLadder.Default.Get(id)?.Championship : null,
            }),
            // 2.0: each season's championship, so the seasons table can tell ELMS, WEC and IMSA GT3 apart.
            seasonSeries = career.Kind != CareerKind.FactorySeat ? null
                : career.PastSeasons.Append(career.CurrentSeason)
                    .Select(s => (s.Number, Series: s.Contract?.SeriesId is { Length: > 0 } id ? TierLadder.Default.Get(id) : null))
                    .Where(x => x.Series is not null)
                    .ToDictionary(x => x.Number.ToString(), x => new { name = x.Series!.Name, championship = x.Series.Championship }),
            // 2.0: the series the season is raced in, highest first.
            series = career.Kind != CareerKind.FactorySeat ? null
                : FactorySeatRules.SeriesIn(career.CurrentSeason, TierLadder.Default, _catalog).OrderByDescending(s => s.Tier).Select(s => s.Name).ToList(),
            achievements = new
            {
                all = Achievements.For(career),
                progress = Achievements.Progress(career, _catalog),
            },
            sponsors = career.CurrentSeason.Sponsors.Select(d => new
            {
                deal = d,
                text = Sponsorship.Describe(d, career.CurrentSeason),
                pays = Sponsorship.Pays(career.CurrentSeason, d.Reward),
                progress = Sponsorship.Progress(career.CurrentSeason, d),
                liveryRounds = Sponsorship.LiveryRounds(career.CurrentSeason, d) is var (custom, counted) ? new { custom, counted } : null,
            }),
            sponsorOffers = (career.CurrentSeason.SponsorOffers ?? []).Select(d => new { deal = d, text = Sponsorship.Describe(d, career.CurrentSeason), pays = Sponsorship.Pays(career.CurrentSeason, d.Reward) }),
            // What "+2" and "-2" are really worth this season.
            payShare = Sponsorship.Pays(career.CurrentSeason, 100) / 100,
            costShare = -Sponsorship.Pays(career.CurrentSeason, -100) / 100,
            canSignSponsors = !career.ChampionshipOnly && Sponsorship.CanSign(career.CurrentSeason),
            maxSponsors = Sponsorship.MaxDealsFor(career.CurrentSeason),
            // 1.5: Preferred garage space's premium look, in the make's colour; null without the perk.
            garage = Garage.For(career, _catalog),
            pace = PaceCheck.Summarize(career.CurrentSeason),
            roundPace = career.CurrentSeason.Rounds.Select(PaceCheck.For).OfType<RoundPace>(),
            standings = career.CurrentSeason.Standings(),
            // Standings of each championship raced beside the season's own (IMSA), by id.
            seriesStandings = career.CurrentSeason.Series.ToDictionary(s => s.Id, s => career.CurrentSeason.Standings(s.Id)),
            // Loyalty with each make and team, strongest first; how the current team is doing.
            loyalty = career.Loyalty
                .Select(l => new
                {
                    l.Kind, l.Id, l.Points, l.Burned, l.Left, l.LastSeason,
                    name = Loyalties.Name(career, l, _catalog),
                    stage = Loyalties.Stage(l.Points),
                    hypercar = Loyalties.HasHypercar(l, _catalog),
                })
                .OrderByDescending(l => l.Points),
            // For each offer on the table: what signing it does to the loyalty left behind, and the
            // standing the player already has with the make or team it's with.
            // 1.5: where the player stands now, for mid-season talks (the review has it after the season).
            championshipPosition = MidSeason.Position(career.CurrentSeason),
            offerNotes = career.Offers.Concat(career.EarlyOffers.Where(MidSeason.IsOpen)).Select(o => new
            {
                o.Id,
                leaving = career.CurrentSeason.Review is null ? null
                    : Loyalties.Preview(career, career.CurrentSeason, o, _catalog, o.Kind == OfferKind.Promotion) is { } p
                        ? new { name = Loyalties.Name(career, p.From, _catalog), p.Departure, before = p.From.Points, after = p.PointsAfter, burns = p.Burns }
                        : null,
                joining = Loyalties.Key(o.CarClass, o.CarFolder, o.TeamName, _catalog) is { } key && Loyalties.Find(career, key.Kind, key.Id) is { } with
                    && (Loyalties.Key(career.CurrentSeason, _catalog) != key)
                    ? new { name = Loyalties.Name(career, with, _catalog), stage = Loyalties.Stage(with.Points), with.Kind, with.Burned }
                    : null,
                rival = Rivals.IsRivalTeam(career, o.TeamName),
                // 2.0: a seat in another discipline, where the driver's reputation counts for less.
                crossing = FactorySeatRules.Crossing(career, o, driver, TierLadder.Default, _catalog),
            }).ToList(),
            // Mid-season offers that lapse once the next round counts.
            lastCall = MidSeason.LastCall(career, career.CurrentSeason.Rounds.FirstOrDefault(r => r.State == RoundState.Armed)
                ?? career.CurrentSeason.Rounds.FirstOrDefault(r => r.State == RoundState.Upcoming)).Select(o => o.Id).ToList(),
            teamStatus = career.ChampionshipOnly ? (TeamStatus?)null
                : Teams.Status(career, career.CurrentSeason.Contract?.TeamName is { Length: > 0 } team ? team : career.CurrentSeason.Car.TeamName,
                    career.CurrentSeason.Car.CarClass, career.CurrentSeason.Contract?.Tier ?? 2),
            carName = _catalog.CarOf(career.CurrentSeason.Car)?.Name ?? career.CurrentSeason.Car.CarType,
            // 1.5.1: each round's championship (WEC, ELMS or null) for LMU's season to pick, and whether
            // the car's number is from the other one's grid, so any livery counts there.
            roundChampionships = career.CurrentSeason.Rounds.Select(r => new
            {
                r.Number,
                championship = Championships.Of(r, _catalog),
                anyLivery = Championships.AnyLivery(career.CurrentSeason, r, _catalog),
            }),
            resultsFolder = _install?.ResultsFolder,
            ladder = LadderView(career),
            // 2.0: the sim the season is raced in, so LMU's own words (makes, IMSA, the roads) show only there.
            seasonSim = _catalog.CarOf(career.CurrentSeason.Car)?.Sim ?? Sim.Lmu,
            road = career.Kind == CareerKind.FactorySeat ? RoadView(career) : null,
            // 2.0: each class's sim and discipline, for offer cards and crossover labels.
            classes = TierLadder.Default.Series.GroupBy(s => s.CarClass, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => new { sim = g.First().Sim, discipline = g.First().Discipline }),
            unread = Inbox.Unread(career),
            // The next race's stakes, history here, practice and AI Strength advice.
            preparation = career.CurrentSeason.NextRound is { } next ? Preparation.For(career, next, AiStrengthNow()) : null,
            // The season review worked out now, until the real one is written.
            projectedReputation = !career.ChampionshipOnly && career.CurrentSeason.Review is null && career.CurrentSeason.ChampionshipRounds.Any(r => r.State == RoundState.Completed)
                ? Progression.Review(career.CurrentSeason, career.Reputation) is var review ? review.ReputationAfter - review.ReputationBefore : (decimal?)null
                : null,
            // The numbers behind each debrief in the inbox, by "season-round".
            debriefs = career.PastSeasons.Append(career.CurrentSeason)
                .SelectMany(s => s.Rounds.Select(r => (Season: s, Round: r)))
                .Where(x => career.Inbox.Any(m => m.Kind == MessageKind.Debrief && m.Season == x.Season.Number && m.Round == x.Round.Number))
                .Select(x => (Key: $"{x.Season.Number}-{x.Round.Number}", Report: DebriefReport.For(x.Round)))
                .Where(x => x.Report is not null)
                .ToDictionary(x => x.Key, x => x.Report),
        };
    }

    /// <summary>What the next step up the ladder asks for, for the off-season and career screens.</summary>
    private object LadderView(Career career)
    {
        var next = career.GteClassic ? null : Progression.NextClass(career.CurrentSeason.Car.CarClass,
            carClass => _catalog.Cars.Any(c => c.Class == carClass && Progression.CanOffer(c, career, _install)), career.Path);
        return new
        {
            next,
            threshold = next is null ? (decimal?)null : Progression.Threshold(next),
            prototypeSeasons = Progression.StrongPrototypeSeasons(career),
            prototypeSeasonsNeeded = Progression.PrototypeSeasonsForHypercar,
        };
    }

    /// <summary>
    /// A Factory Seat driver's own road: the tiers of their discipline with what's playable in each,
    /// where they are, and what the pace still asks of the tier before a step up.
    /// </summary>
    private object? RoadView(Career career)
    {
        var ladder = TierLadder.Default;
        if (FactorySeatRules.Current(career.CurrentSeason, ladder, _catalog) is not { } current) return null;
        var pace = (career.DriverId is { } driverId ? Drivers.Load(driverId)?.Pace : null) ?? Pace.ProperCareer;
        var inDiscipline = ladder.Series.Where(s => s.Discipline == current.Discipline && s.Era == Era.Modern && s.StandIn is null
            && FactorySeatRules.Playable(s, career, ladder, _catalog)).ToList();
        return new
        {
            discipline = current.Discipline,
            tier = current.Tier,
            steps = inDiscipline.GroupBy(s => s.Tier).OrderBy(g => g.Key)
                .Select(g => new { tier = g.Key, classes = g.Select(s => s.CarClass).Distinct().ToList(), series = g.Select(s => s.Name).ToList() }),
            seriesNeeded = FactorySeatRules.HeldNeed(career, pace, current, ladder, _catalog),
            seriesRaced = FactorySeatRules.RacedIn(career, current.Tier, ladder, _catalog).Count,
            // A season with nothing raced yet isn't one the player has raced.
            seasonsAt = FactorySeatRules.SeasonsAt(career, current.Tier, ladder, _catalog)
                - (career.CurrentSeason.Rounds.Any(r => r.State == RoundState.Completed) ? 0 : 1),
            topTierReputation = FactorySeatTuning.TopTierReputation,
        };
    }

    /// <summary>Reviews the finished season and makes the offers for the next, the first time it's asked.</summary>
    private object EndSeason(JsonElement args)
    {
        var career = Load(args);
        var pace = career.DriverId is { } driverId ? Drivers.Load(driverId)?.Pace : null;
        if (Progression.EndSeason(career, _catalog, _install, pace: pace)) _store.Save(career);
        return CareerView(career);
    }

    /// <summary>Signs an offer and starts the next season on the calendar from the season builder.</summary>
    /// <summary>
    /// Starts the race weekend, noting LMU's AI settings as they are now: New Game+ checks against
    /// them, and every career's pace check reads the race's AI Strength from them.
    /// </summary>
    private void Arm(Career career)
    {
        var round = RoundFlow.Arm(career.CurrentSeason, DateTimeOffset.Now);
        if (_install is not null && round.Sim == Sim.Lmu) round.AiAtStart = AiProof.Settings(_install.SettingsFile);
        RoundEvents.Armed(_store.Root, career, round, DateTimeOffset.Now);
    }

    private static Lineups LineupsOf(string value) =>
        Enum.TryParse<Lineups>(value, ignoreCase: true, out var lineups) ? lineups : Lineups.Open;

    private static WeatherMode WeatherModeOf(string value) =>
        Enum.TryParse<WeatherMode>(value, ignoreCase: true, out var mode) ? mode : WeatherMode.Off;

    /// <summary>LMU's AI Strength as of its last exit (Settings.JSON); null when it can't be read.</summary>
    private int? AiStrengthNow() => _install is null ? null : AiProof.Settings(_install.SettingsFile)?.Strength;

    private static int? OptInt(JsonElement args, string name) =>
        args.ValueKind == JsonValueKind.Object && args.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetInt32() : null;

    /// <summary>The next round's pit plans at a length, fewest stops first, the usual one marked (picking it sends no fuel).</summary>
    private static object PitPlans(Career career, int? minutes)
    {
        var usual = RoundFlow.UsualPlan(career.CurrentSeason, minutes).Stints;
        return RoundFlow.PitOptions(career.CurrentSeason, minutes).Select(f => new
        {
            fuel = f.FuelMultiplier,
            f.Stints,
            stops = f.Stints - 1,
            stintMinutes = (int)Math.Round(f.RaceMinutes / (double)f.Stints),
            usual = f.Stints == usual,
        });
    }

    /// <summary>A retired career keeps its records but races no more.</summary>
    private static Career StillRacing(Career career) =>
        career.RetiredAt is null ? career : throw new PlayerError("This career has retired: start a New Game+ career to race again.");

    /// <summary>Retires a career into the Hall of Fame: its achievements unlock head starts for New Game+.</summary>
    private object RetireCareer(JsonElement args)
    {
        var career = Load(args);
        var entry = Retirement.Retire(career, _catalog, DateTimeOffset.Now);
        _hall.Add(entry);
        _store.Save(career);
        return new { entry, headStarts = HeadStarts.Unlocked(_hall.Entries()) };
    }

    /// <summary>
    /// 1.5: walking away from the last-resort seats. A career that meets the Hall of Fame rule
    /// retires into it as usual; one that doesn't is "Retired, no seat".
    /// </summary>
    private object RetireNoSeat(JsonElement args)
    {
        var career = Load(args);
        if (!Retirement.AtLastResort(career)) throw new PlayerError("You can only walk away like this when no better seat is left.");
        if (Retirement.CanRetire(career)) return RetireCareer(args);
        Retirement.RetireNoSeat(career, DateTimeOffset.Now);
        _store.Save(career);
        return new { entry = (object?)null, headStarts = HeadStarts.Unlocked(_hall.Entries()) };
    }

    private object StartNextSeason(JsonElement args)
    {
        var career = StillRacing(Load(args));
        var offer = career.Offers.FirstOrDefault(o => o.Id == Str(args, "offerId"))
            ?? throw new KeyNotFoundException("That offer isn't on the table any more.");
        var rounds = args.GetProperty("rounds").EnumerateArray().Select(r => RoundFor(Merge(r, offer.CarClass))).ToList();

        Progression.StartNextSeason(career, offer.Id, rounds, _catalog, career.DriverId is { } driverId ? Drivers.Load(driverId) : null);
        career.LastPlayedAt = DateTimeOffset.Now;
        _store.Save(career);
        return new { id = career.Id };
    }

    /// <summary>A championship-only career's next season: any car, on the calendar from the season builder.</summary>
    private object StartFreeSeason(JsonElement args)
    {
        var career = Load(args);
        var car = _catalog.Cars.FirstOrDefault(c => c.Folder == Str(args, "carFolder"))
            ?? throw new KeyNotFoundException($"No car \"{Str(args, "carFolder")}\".");
        var rounds = args.GetProperty("rounds").EnumerateArray().Select(r => RoundFor(Merge(r, car.Class))).ToList();

        Progression.StartFreeSeason(career, car, Str(args, "carNumber"), Str(args, "teamName"), rounds);
        career.LastPlayedAt = DateTimeOffset.Now;
        _store.Save(career);
        return new { id = career.Id };
    }

    private object? DeleteCareer(JsonElement args)
    {
        var id = Guid.Parse(Str(args, "id"));
        _store.Delete(id);
        try { BriefingFile.RemoveFor(CareerStore.DefaultRoot, id); } catch (IOException) { }
        return null;
    }

    private object ExportCareer(JsonElement args)
    {
        var career = Load(args);
        var file = _window.PickSaveFile(T("Export career"),
            string.Concat(career.Name.Split(Path.GetInvalidFileNameChars())) + ".career.json", CareerSave);
        if (file is null) return new { exported = false };
        _store.Export(career.Id, file);
        return new { exported = true };
    }

    /// <summary>Saves a picture the page drew (a PNG, as base64) where the player picks.</summary>
    private object SaveImage(JsonElement args)
    {
        var file = _window.PickSaveFile(T("Save image"),
            string.Concat(Str(args, "fileName").Split(Path.GetInvalidFileNameChars())), new FileFilter(T("PNG image"), "*.png"));
        if (file is null) return new { saved = false };
        File.WriteAllBytes(file, Convert.FromBase64String(Str(args, "png")));
        return new { saved = true };
    }

    private object ImportCareer()
    {
        if (_window.PickOpenFile(T("Import career"), CareerSave, T("All files")) is not { } file) return new { imported = false };
        var career = _store.Import(file);
        return new { imported = true, id = career.Id };
    }

    private object AcceptRound(JsonElement args)
    {
        var career = StillRacing(Load(args));
        var evaluation = CareerActions.CheckArmedRound(_store, career, ArmedResultsFolder(career), ArmedSavesFolder(career));
        var round = career.CurrentSeason.ArmedRound;

        // A test day is judged on its practice laps, which the check above has just read.
        if (round?.Test is not null)
        {
            CareerActions.CompleteTest(_store, career, ResultsFolder, _install, DateTimeOffset.Now);
            _store.Save(career);
            return new { view = CareerView(career), noticed = (TeamInterest?)null };
        }

        CareerActions.AcceptArmedRound(_store, career, evaluation,
            takeDnf: args.TryGetProperty("takeDnf", out var dnf) && dnf.GetBoolean(),
            acceptDifferences: args.TryGetProperty("acceptDifferences", out var despite) && despite.GetBoolean(),
            DateTimeOffset.Now, _install);

        // A big win can get the player noticed by a better team, and a result above expectations by a sponsor.
        var noticed = round is null ? null : Progression.NoticeResult(career, round, _catalog, _install);
        var approach = round is null ? null : Sponsorship.Approach(career, round, _catalog, _settings.BuiltLiveries,
            _settings.CustomSponsors.Select(s => s.ToSponsor()).ToList(), Language, DateTimeOffset.Now);
        // 1.5: a team a tier or class up can offer next season's seat, answered in the inbox.
        var offered = round is null ? null : MidSeason.AfterRace(career, round, _catalog, _install, DateTimeOffset.Now,
            pace: career.DriverId is { } driverId ? Drivers.Load(driverId)?.Pace : null);
        if (noticed is not null || approach is not null || offered is not null) _store.Save(career);
        return new { view = CareerView(career), noticed };
    }

    private static object EvaluationView(RoundEvaluation evaluation) => new
    {
        status = evaluation.Status,
        savedAs = evaluation.SavedAs,
        practiceChanged = evaluation.PracticeChanged,
        race = CheckView(evaluation.Race),
        qualifying = CheckView(evaluation.Qualifying),
        ignored = evaluation.Ignored.Select(CheckView),
        racedBeforeStart = CheckView(evaluation.RacedBeforeStart),
    };

    private static object? CheckView(SessionCheck? check) => check is null ? null : new
    {
        file = check.FileName,
        writtenAt = check.WrittenAt,
        kind = check.Session.Kind,
        verdict = check.Verdict,
        reasons = check.Reasons,
        wrongCar = check.WrongCar,
        track = check.Session.TrackCourse,
        complete = check.Session.IsComplete,
        player = check.Session.Player is { } p ? new { p.Name, p.CarType, p.CarNumber, p.ClassPosition, p.Status, p.Laps } : null,
    };

    private static string Str(JsonElement args, string name) =>
        args.ValueKind == JsonValueKind.Object && args.TryGetProperty(name, out var v) ? v.GetString() ?? "" : "";

    private static IReadOnlyCollection<string> Strings(JsonElement args, string name) =>
        args.ValueKind == JsonValueKind.Object && args.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array
            ? v.EnumerateArray().Select(x => x.GetString() ?? "").ToList()
            : [];
}
