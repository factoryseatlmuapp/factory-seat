using LmuCareer.Core.Results;
using LmuCareer.Core.Scoring;

namespace LmuCareer.Core.Careers;

public enum RoundStatus
{
    /// <summary>No session for the round has been written yet.</summary>
    Waiting,

    /// <summary>A finished race matches the briefing and can be scored.</summary>
    Ready,

    /// <summary>A finished race is right apart from a setting or two; the player decides whether it counts.</summary>
    NeedsConfirmation,

    /// <summary>The race was quit before the flag; the player reruns it or takes the DNF.</summary>
    QuitEarly,

    /// <summary>
    /// The race was left part-way after saving it in LMU to finish later. Nothing to decide until
    /// the finished race turns up, though the player can still take the DNF if they abandon it.
    /// </summary>
    SavedToResume,

    /// <summary>A test day has enough practice laps for the team to judge; the player reports back.</summary>
    TestReady,
}

/// <param name="SavedAs">For <see cref="RoundStatus.SavedToResume"/>: the name LMU saved the race weekend under.</param>
public sealed record RoundEvaluation(
    RoundStatus Status,
    SessionCheck? Race,
    SessionCheck? Qualifying,
    IReadOnlyList<SessionCheck> Ignored,
    string? SavedAs = null)
{
    /// <summary>This check read practice the round hadn't seen yet (the career was saved with it).</summary>
    public bool PracticeChanged { get; init; }

    /// <summary>
    /// While nothing has turned up since the weekend started: a finished race for the round run
    /// shortly before it, which the player can choose to count.
    /// </summary>
    public SessionCheck? RacedBeforeStart { get; init; }

    /// <summary>The race stopped before the flag, quit or saved: counting it means taking the DNF.</summary>
    public bool EndedEarly => Status is RoundStatus.QuitEarly or RoundStatus.SavedToResume;
}

/// <summary>Arming, evaluating and accepting a round.</summary>
public static class RoundFlow
{
    /// <summary>Starts the race weekend for the season's next round, so results written from now on can count.</summary>
    public static Round Arm(Season season, DateTimeOffset now)
    {
        var round = season.NextRound ?? throw new InvalidOperationException("The season has no rounds left.");
        if (round.State == RoundState.Armed) return round;

        round.State = RoundState.Armed;
        round.ArmedAt = now;
        round.MinClassGrid = RoundMatcher.GridCheckAtArm;
        return round;
    }

    public static void Disarm(Round round)
    {
        if (round.State != RoundState.Armed) return;
        round.State = RoundState.Upcoming;
        round.ArmedAt = null;
    }

    /// <summary>
    /// Changes how long the season's next round is raced, before its weekend starts: Time Scale,
    /// Fuel Usage, Tyre Wear and stints follow, as in the season builder. Null minutes puts back
    /// its usual length.
    /// </summary>
    /// <param name="fuel">
    /// 1.5 ("more stops"): the Fuel Usage of one of <see cref="PitOptions"/>, for more or fewer
    /// stops than usual; null for the usual plan. Tyre Wear follows it.
    /// </param>
    public static Round SetLength(Season season, int? minutes, int? fuel = null)
    {
        var round = season.NextRound ?? throw new InvalidOperationException("The season has no rounds left.");
        if (round.State != RoundState.Upcoming)
            throw new PlayerError("The race weekend has started. Cancel the weekend first to change the race length.");
        if (minutes is < 5 or > 1440) throw new PlayerError("A race runs between 5 minutes and 24 hours.");
        var carClass = season.CarFor(round).CarClass;
        if (fuel is { } f && Content.CalendarBuilder.PitOptions(round, minutes, carClass).All(o => o.FuelMultiplier != f))
            throw new PlayerError("That pit plan isn't one this race length offers.");
        Content.CalendarBuilder.ApplyLength(round, minutes, carClass, fuel);
        return round;
    }

    /// <summary>1.5: the pit plans the season's next round can be raced on at a length (null = its usual one), fewest stops first.</summary>
    public static IReadOnlyList<Content.RaceFormat> PitOptions(Season season, int? minutes)
    {
        var round = season.NextRound ?? throw new InvalidOperationException("The season has no rounds left.");
        return Content.CalendarBuilder.PitOptions(round, minutes, season.CarFor(round).CarClass);
    }

    /// <summary>The season's next round's usual plan at a length (null = its usual one).</summary>
    public static Content.RaceFormat UsualPlan(Season season, int? minutes)
    {
        var round = season.NextRound ?? throw new InvalidOperationException("The season has no rounds left.");
        return Content.CalendarBuilder.UsualPlan(round, minutes, season.CarFor(round).CarClass);
    }

    public static void Skip(Round round)
    {
        if (round.State == RoundState.Completed) throw new InvalidOperationException("The round has already been run.");
        round.State = RoundState.Skipped;
        round.ArmedAt = null;
    }

    /// <summary>
    /// Picks the session that decides the round. A finished, matching race wins; restarts leave
    /// several race files, and the last finished one counts.
    /// </summary>
    public static RoundEvaluation Evaluate(IEnumerable<SessionCheck> checks)
    {
        var all = checks.ToList();
        var relevant = all.Where(c => c.Verdict != MatchVerdict.Ignored).ToList();
        var races = relevant.Where(c => c.Session.Kind == SessionKind.Race).OrderByDescending(c => c.WrittenAt).ToList();

        var (status, race) =
            races.FirstOrDefault(c => c.Verdict == MatchVerdict.Match && c.Session.IsComplete) is { } ready ? (RoundStatus.Ready, ready)
            : races.FirstOrDefault(c => c.Session.IsComplete) is { } near ? (RoundStatus.NeedsConfirmation, near)
            : races.FirstOrDefault() is { } quit ? (RoundStatus.QuitEarly, quit)
            : (RoundStatus.Waiting, (SessionCheck?)null);

        var qualifying = relevant
            .Where(c => c.Session.Kind == SessionKind.Qualifying && (race is null || c.WrittenAt <= race.WrittenAt))
            .MaxBy(c => c.WrittenAt);

        return new RoundEvaluation(status, race, qualifying,
            all.Where(c => c.Verdict == MatchVerdict.Ignored).ToList());
    }

    /// <summary>Scores the round from the evaluation and stores the result in it.</summary>
    /// <param name="takeDnf">Required for a race that was quit before the flag.</param>
    /// <param name="acceptDifferences">Required for a race whose settings didn't fully match the briefing.</param>
    public static ScoredRace Accept(
        Round round, RoundEvaluation evaluation, DateTimeOffset now, bool takeDnf = false, bool acceptDifferences = false)
    {
        if (round.State != RoundState.Armed) throw new InvalidOperationException("Only the armed round can be accepted.");
        var check = evaluation.Race ?? throw new InvalidOperationException("There's no race to accept yet.");

        if (evaluation.EndedEarly && !takeDnf)
            throw new InvalidOperationException("The race was quit early: rerun it or take the DNF.");
        if (check.Verdict == MatchVerdict.NearMiss && !acceptDifferences)
            throw new InvalidOperationException("The race doesn't match the briefing: " + string.Join("; ", check.Reasons));

        var race = Classified(check.Session);
        var qualifying = evaluation.Qualifying?.Session;
        if (round.GtClass is { } seat)
        {
            race = ImsaGt.Split(race, seat, Content.ContentCatalog.Default);
            if (qualifying is not null) qualifying = ImsaGt.Split(qualifying, seat, Content.ContentCatalog.Default);
        }
        var scored = RaceScorer.Score(race, qualifying,
            weight: round.PointsWeight,
            playerMinimumDriveShare: Features.AiDriverSwaps ? round.MinimumDriveShare : 0,
            roundName: round.EventName);

        round.State = RoundState.Completed;
        round.Result = new RoundResult
        {
            RaceFile = check.FileName,
            QualifyingFile = evaluation.Qualifying?.FileName,
            AcceptedAt = now,
            QuitEarly = evaluation.EndedEarly,
            AcceptedDespite = check.Verdict == MatchVerdict.NearMiss ? check.Reasons.Select(r => r.ToString()).ToList() : [],
            PlayerPenalties = race.Player is { } player
                // A disqualification is logged as a penalty too, but the DQ result already counts it.
                ? race.Events.Count(e => e.Kind == RaceEventKind.Penalty && e.Text != "Disqualify" && e.Driver is { } driver
                    && Standings.NameKey(driver) == Standings.NameKey(player.Name))
                : 0,
            Entries = scored.Entries
                .Select(e => e.Entry.IsPlayer ? e : e with { Entry = e.Entry with { LapRecords = [] } })
                .ToList(),
            Debrief = Debriefs.From(race),
        };
        return scored;
    }

    /// <summary>
    /// When the player leaves, LMU gives cars still running no finish status: the whole field if
    /// they quit, the cars still on their last lap if they took the flag and left straight away.
    /// The running order at that moment stands: the others count as finished where they were.
    /// A player who quit is a DNF; one who was disqualified before quitting stays disqualified.
    /// </summary>
    private static SessionResult Classified(SessionResult race) => race with
    {
        Entries = race.Entries
            .Select(e => e.Status != FinishStatus.None ? e
                : e with { Status = e.IsPlayer ? FinishStatus.Dnf : FinishStatus.Finished })
            .ToList(),
    };
}
