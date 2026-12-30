using LmuCareer.Core.Content;
using LmuCareer.Core.Results;
using LmuCareer.Core.Scoring;

namespace LmuCareer.Core.Careers;

/// <summary>The steps of running a round that touch the results folder and the save.</summary>
public static class CareerActions
{
    /// <summary>
    /// Checks every results file written since the armed round was started. Older files are never
    /// read: they can't count.
    /// </summary>
    /// <param name="savesFolder">
    /// LMU's race weekend saves (UserData\Saves\Race Weekend Saves). LMU logs a race saved to
    /// finish later exactly like one that was quit, so a save written since the round started is
    /// what tells them apart, however long after it the player left (sat in the menus, or loaded
    /// the save another day and backed out without saving again).
    /// </param>
    public static RoundEvaluation CheckArmedRound(CareerStore store, Career career, string resultsFolder, string? savesFolder = null)
    {
        var season = career.CurrentSeason;
        var round = season.ArmedRound ?? throw new InvalidOperationException("No round is armed.");
        var armedAt = round.ArmedAt!.Value;

        var checks = ReadChecks(store, career, round, resultsFolder, armedAt, until: null);
        var evaluation = RoundFlow.Evaluate(checks);
        RoundEvents.Sessions(store.Root, career, round, checks);

        // Practice since the weekend started is read for pace, and kept with the round.
        if (Preparation.ReadPractice(checks, round, season.CarFor(round)) is { } practice && practice != round.Practice)
        {
            round.Practice = practice;
            store.Save(career);
            evaluation = evaluation with { PracticeChanged = true };
        }

        // A test day is judged on practice laps; races don't come into it.
        if (round.Test is not null)
            return evaluation with { Status = TestDays.IsReady(round) ? RoundStatus.TestReady : RoundStatus.Waiting, Race = null, Qualifying = null };

        if (evaluation.Status == RoundStatus.QuitEarly && evaluation.Race is { } race
            && SaveSince(savesFolder, armedAt) is { } save)
        {
            return evaluation with { Status = RoundStatus.SavedToResume, SavedAs = save };
        }

        // Raced first and started the weekend after: offer the race rather than make them run it again.
        if (evaluation.Status == RoundStatus.Waiting)
        {
            var before = RoundFlow.Evaluate(ReadChecks(store, career, round, resultsFolder, armedAt - EarlyWindow, until: armedAt));
            if (before.Status is RoundStatus.Ready or RoundStatus.NeedsConfirmation)
                return evaluation with { RacedBeforeStart = before.Race };
        }
        return evaluation;
    }

    /// <summary>How long before the weekend started a finished race can still be offered to count.</summary>
    public static readonly TimeSpan EarlyWindow = TimeSpan.FromHours(1);

    /// <summary>
    /// Counts a race run shortly before the weekend started: the weekend is moved back to start
    /// <see cref="EarlyWindow"/> earlier, so that race (and its qualifying) are read like any other.
    /// </summary>
    public static void CountRaceBeforeStart(Round round, RoundEvaluation evaluation)
    {
        if (round.State != RoundState.Armed || round.ArmedAt is not { } armedAt)
            throw new InvalidOperationException("Only the armed round can count an earlier race.");
        if (evaluation.RacedBeforeStart is null)
            throw new PlayerError("There's no race from just before the weekend started to count.");
        round.ArmedAt = armedAt - EarlyWindow;
    }

    /// <summary>Checks the results files written from <paramref name="from"/> (and before <paramref name="until"/>) against the round.</summary>
    /// <summary>
    /// Judges the armed test day from the practice since its weekend started; in New Game+, its
    /// sessions are checked against the test's floor first.
    /// </summary>
    public static TestResult CompleteTest(CareerStore store, Career career, string resultsFolder, Content.LmuInstall? install, DateTimeOffset now)
    {
        var round = career.CurrentSeason.ArmedRound ?? throw new InvalidOperationException("No round is armed.");
        if (round.Test is { } test && career.IsNewGamePlus)
        {
            var checks = ReadChecks(store, career, round, resultsFolder, round.ArmedAt!.Value, until: null);
            test.Floor = FloorChecks.ForTest(career, round, Preparation.PracticeSessions(checks, round, career.CurrentSeason.CarFor(round)), install);
        }
        var result = TestDays.Complete(career, now);
        RoundEvents.TestJudged(store.Root, career, round, result.Passed, now);
        return result;
    }

    private static List<SessionCheck> ReadChecks(
        CareerStore store, Career career, Round round, string resultsFolder, DateTimeOffset from, DateTimeOffset? until)
    {
        var season = career.CurrentSeason;

        // Files this career has already counted, by the round that counted them.
        var counted = career.PastSeasons.Append(season)
            .SelectMany(s => s.Rounds)
            .Where(r => r.Result is not null)
            .SelectMany(r => new[] { (File: r.Result!.RaceFile, Round: r), (File: r.Result.QualifyingFile ?? "", Round: r) })
            .Where(x => x.File.Length > 0)
            .GroupBy(x => CareerStore.ClaimKey(x.Round.Sim, x.File), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().Round, StringComparer.OrdinalIgnoreCase);

        var checks = new List<SessionCheck>();
        if (!Directory.Exists(resultsFolder)) return checks;
        var sim = Sims.SimAdapter.For(round.Sim);
        foreach (var file in new DirectoryInfo(resultsFolder).EnumerateFiles(sim.ResultsPattern)
            .Where(f => f.LastWriteTimeUtc >= from.UtcDateTime && (until is null || f.LastWriteTimeUtc < until.Value.UtcDateTime))
            .OrderBy(f => f.LastWriteTimeUtc))
        {
            SessionResult session;
            try
            {
                session = sim.Read(file.FullName);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or System.Xml.XmlException)
            {
                // The sim may still be writing it; it'll be read on the next check.
                continue;
            }

            if (round.Sim == Sim.Rf2) session = Sims.Rf2Adapter.InCareerClass(session, season.CarFor(round), ContentCatalog.Default);
            var writtenAt = new DateTimeOffset(file.LastWriteTimeUtc);
            checks.Add(counted.TryGetValue(CareerStore.ClaimKey(round.Sim, file.Name), out var countedFor)
                ? new SessionCheck(session, writtenAt, MatchVerdict.Ignored,
                    [Phrase.Of("already counted for round {number} ({event})", ("number", career.PastSeasons.Append(season).First(s => s.Rounds.Contains(countedFor)).RaceNumber(countedFor)), ("event", countedFor.EventName))])
                : RoundMatcher.Check(session, writtenAt, round, season.CarFor(round), store.ClaimedByOther(round.Sim, file.Name, career.Id), startedAt: from,
                    anyLivery: Championships.AnyLivery(season, round, Content.ContentCatalog.Default)));
        }
        return checks;
    }

    /// <summary>
    /// The newest race weekend save written since the round started, by name. A save written after
    /// the part-way results still counts: resuming a save and saving again rewrites the same file,
    /// so a long race saved more than once always has a save newer than its last results.
    /// </summary>
    private static string? SaveSince(string? savesFolder, DateTimeOffset armedAt)
    {
        if (savesFolder is null || !Directory.Exists(savesFolder)) return null;
        var save = new DirectoryInfo(savesFolder).EnumerateFiles("*.json")
            .Where(f => f.LastWriteTimeUtc >= armedAt.UtcDateTime)
            .MaxBy(f => f.LastWriteTimeUtc);
        if (save is null) return null;

        // LMU names saves "<id>-<the name the player typed>.json".
        var name = Path.GetFileNameWithoutExtension(save.Name);
        var dash = name.IndexOf('-');
        return dash > 0 && name[..dash].All(char.IsDigit) ? name[(dash + 1)..] : name;
    }

    /// <summary>
    /// Swaps the first season's car for another in the same class, until its first round has
    /// counted. The number and team stay: a Race Control custom team keeps its number across cars,
    /// and a livery player's next race sets them anyway. From the second season on, the car comes
    /// with the seat the player signed for.
    /// </summary>
    public static void ChangeCar(Career career, CarInfo car)
    {
        var season = career.CurrentSeason;
        if (career.PastSeasons.Count > 0 || season.Tryouts is not null)
            throw new PlayerError("The car comes with your seat; a different car means a different offer next season.");
        if (season.Rounds.Any(r => r.State == RoundState.Completed))
            throw new PlayerError("The season has started; the car is set until next season.");
        if (!car.Class.Equals(season.Car.CarClass, StringComparison.OrdinalIgnoreCase))
            throw new PlayerError("The season is built for {class}; pick a car in that class.", ("class", season.Car.CarClass));

        season.Car = season.Car with
        {
            CarType = car.CarTypes.FirstOrDefault() ?? "",
            OtherCarTypes = car.CarTypes.Skip(1).ToList(),
            Folder = car.Folder,
        };
    }

    /// <summary>
    /// A race at the round's track that was ignored only because it was in another car: worth
    /// telling the player about, since it looks like their race.
    /// </summary>
    public static SessionCheck? WrongCarRace(RoundEvaluation evaluation) =>
        evaluation.Ignored
            .Where(c => c.Session.Kind == SessionKind.Race && c.WrongCar)
            .MaxBy(c => c.WrittenAt);

    /// <summary>
    /// Scores the armed round and saves the career. What the career didn't know about the car
    /// (LMU's name for the model, the number and team it raced as) is learned from the race, and a
    /// race the player counted under a different number makes that number the career car's.
    /// </summary>
    public static ScoredRace AcceptArmedRound(
        CareerStore store, Career career, RoundEvaluation evaluation, bool takeDnf, bool acceptDifferences, DateTimeOffset now,
        Content.LmuInstall? install = null)
    {
        var season = career.CurrentSeason;
        var round = season.ArmedRound ?? throw new InvalidOperationException("No round is armed.");
        // LMU's settings and saves say nothing about a race in another sim.
        if (round.Sim != Sim.Lmu) install = null;
        // 1.5.1: worked out before the round counts, since a counted round can tell where the number is from.
        var catalog = Content.ContentCatalog.Default;
        var keepNumber = Championships.AnyLivery(season, round, catalog);
        var home = round.Guest ? null : Championships.NumberHome(season, season.CarFor(round), catalog);
        var scored = RoundFlow.Accept(round, evaluation, now, takeDnf, acceptDifferences);
        round.AiStrength = FloorChecks.Proof(round, install).Strength;
        FloorChecks.AfterRace(career, round, scored.Race, evaluation.Qualifying?.Session, now, install);
        if (round.Result is { } counted) counted.Weather = Weather.Check(round, install, evaluation.Qualifying is not null);

        if (scored.Race.Player is { } player)
        {
            // A guest drive or another series' round learns about its own car; the season's stays as it was.
            // 1.5.1: a round in the other championship than the number's (WEC or ELMS) keeps the number.
            var championship = Championships.Of(round, catalog);
            if (round.GuestCar is { } guest) round.GuestCar = Learn(guest, player, false, championship, null);
            else if (season.SeriesOf(round) is { } series) series.Car = Learn(series.Car, player, keepNumber, championship, home);
            else season.Car = Learn(season.Car, player, keepNumber, championship, home);
        }

        Inbox.AfterRace(career, round, now);
        Rivals.AfterRace(career, round, now);
        career.LastPlayedAt = now;
        store.Save(career);
        RoundEvents.Counted(store.Root, career, round, now);
        return scored;
    }

    /// <summary>
    /// Names the player's team when the sim never did: a junior seat in rFactor 2 or RaceRoom.
    /// Only an unnamed team, so a real team's name from the results can't be overwritten.
    /// </summary>
    public static void NameTeam(Season season, string name)
    {
        name = name.Trim();
        if (name.Length == 0) throw new PlayerError("Give your team a name.");
        var current = season.Contract?.TeamName is { Length: > 0 } contracted ? contracted : season.Car.TeamName;
        if (current.Length > 0) throw new PlayerError("Your team already has a name.");
        if (season.Contract is not null) season.Contract.TeamName = name;
        season.Car = season.Car with { TeamName = name, TeamNamed = true };
    }

    /// <param name="keepNumber">1.5.1: raced in the other championship than the number's: the number stays, pinned to <paramref name="home"/>.</param>
    internal static CareerCar Learn(CareerCar car, Results.EntryResult player, bool keepNumber, string? championship, string? home)
    {
        if (car.CarType.Length == 0) car = car with { CarType = player.CarType };
        if (keepNumber) return car.NumberChampionship is null && home is not null ? car with { NumberChampionship = home } : car;
        var team = car.TeamNamed || player.TeamName.Length == 0 ? car.TeamName : player.TeamName;
        if (player.CarNumber != car.CarNumber || player.IsCustomTeam != car.CustomTeam)
            return car with { CarNumber = player.CarNumber, TeamName = team, CustomTeam = player.IsCustomTeam, NumberChampionship = championship };
        if (car.NumberChampionship is null && championship is not null) car = car with { NumberChampionship = championship };
        return car.TeamName.Length == 0 ? car with { TeamName = team } : car;
    }

    /// <summary>
    /// Careers saved before translations hold their season reviews and offer reasons as English
    /// text only. A review is worked out from the season's results alone, so working it out again
    /// gives each item its phrase back; an item that doesn't come out the same is left as it was.
    /// </summary>
    /// <returns>True when phrases were added (the career needs saving).</returns>
    public static bool AddPhrases(Career career)
    {
        var changed = false;
        foreach (var season in career.PastSeasons.Append(career.CurrentSeason))
        {
            if (season.Review is not { } review || review.Items.All(i => i.Text is not null)) continue;
            var fresh = Progression.Review(season, review.ReputationBefore).Items;
            var items = review.Items
                .Select(i => i.Text is null && fresh.FirstOrDefault(f => f.Label == i.Label)?.Text is { } text ? i with { Text = text } : i)
                .ToList();
            if (items.Zip(review.Items).Any(pair => pair.First.Text != pair.Second.Text))
            {
                review.Items = items;
                changed = true;
            }
        }

        const string winAt = "your win at the ";
        Phrase? Reason(string reason) => reason.StartsWith(winAt, StringComparison.Ordinal)
            ? Phrase.Of("your win at the {event}", ("event", reason[winAt.Length..]))
            : null;
        foreach (var offer in career.Offers.Where(o => o.ReasonText is null && Reason(o.Reason) is not null))
        {
            offer.ReasonText = Reason(offer.Reason);
            changed = true;
        }
        foreach (var interest in career.Interest.Where(i => i.ReasonText is null && Reason(i.Reason) is not null))
        {
            interest.ReasonText = Reason(interest.Reason);
            changed = true;
        }
        return changed;
    }

    /// <summary>
    /// Before 1.5.3 an ELMS LMP2 season was reviewed on its Le Mans table alone (#37), so a title
    /// could close as NC or P17 with the target missed. 1.5.3 fixed the table but kept the saved
    /// review. Here a reviewed LMP2 season whose title position no longer matches its standings is
    /// reviewed again, and the difference in reputation and loyalty is paid now. Only LMP2: any
    /// other class's position can't have moved for this reason, and re-scoring it would move
    /// reputation over unrelated rule changes.
    /// </summary>
    /// <returns>True when a review was redone (the career needs saving).</returns>
    public static bool RepairElmsReviews(Career career, ContentCatalog catalog)
    {
        var changed = false;
        foreach (var season in career.PastSeasons.Append(career.CurrentSeason))
        {
            if (season.Review is not { } old || season.Car.CarClass != LmuLadder.Lmp2) continue;
            var table = season.Standings().FirstOrDefault(s => s.CarClass.Equals(season.Car.CarClass, StringComparison.OrdinalIgnoreCase));
            var index = table?.Drivers.ToList().FindIndex(d => d.IsPlayer) ?? -1;
            int? position = index >= 0 ? index + 1 : null;
            if (position == old.ChampionshipPosition) continue;

            var oldLoyalty = Loyalties.SeasonGain(season);
            // Review() adds the season's race costs back onto what it's given; the saved figure already has them.
            var raceCosts = season.Rounds.Sum(r => r.Result?.Floor?.ReputationCost ?? 0);
            var fresh = Progression.Review(season, old.ReputationBefore - raceCosts);
            if (career.ChampionshipOnly)
            {
                fresh.Items = [];
                fresh.ReputationAfter = fresh.ReputationBefore;
            }
            season.Review = fresh;

            var owed = fresh.ReputationAfter - old.ReputationAfter;
            if (owed != 0 && !career.ChampionshipOnly)
            {
                career.Reputation = Math.Clamp(career.Reputation + owed, 0, 100);
                career.Rating = Progression.RatingFor(career.Reputation);
            }
            if (Loyalties.Key(season, catalog) is { } key && Loyalties.Find(career, key.Kind, key.Id) is { } loyalty)
            {
                var rate = loyalty.Burned ? Loyalties.BurnedRate : 1;
                loyalty.Points = Math.Clamp(loyalty.Points + (Loyalties.SeasonGain(season) - oldLoyalty) * rate, 0, Loyalties.Max);
            }
            changed = true;
        }
        return changed;
    }

    /// <summary>
    /// Careers saved before custom team cars were recognised: if the season's last counted race was
    /// in the custom team car under the career's number, the car is that custom team car.
    /// </summary>
    /// <returns>True when the car changed (the career needs saving).</returns>
    public static bool RecognizeCustomTeam(Career career)
    {
        var season = career.CurrentSeason;
        if (season.Car.CustomTeam) return false;
        var last = season.ChampionshipRounds.LastOrDefault(r => r.State == RoundState.Completed)
            ?? career.PastSeasons.LastOrDefault()?.ChampionshipRounds.LastOrDefault(r => r.State == RoundState.Completed);
        var player = last?.Result?.Entries.FirstOrDefault(e => e.Entry.IsPlayer)?.Entry;
        if (player is null || !player.IsCustomTeam || player.CarNumber != season.Car.CarNumber) return false;
        season.Car = season.Car with { CustomTeam = true };
        return true;
    }
}
