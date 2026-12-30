using LmuCareer.Core.Results;
using LmuCareer.Core.Scoring;

namespace LmuCareer.Core.Careers;

/// <summary>A result the paddock talks about. Good and bad ones get different interview questions.</summary>
public enum Moment
{
    FirstWin,
    Win,
    TookLead,
    Comeback,
    BigPodium,
    LostLead,
    Disqualified,
    Retired,
}

public enum InterviewTone { Humble, Confident, BlameTeam }

/// <summary>One way an answer can land: reputation now, and what the next round can still cost.</summary>
public sealed class InterviewOutcome
{
    /// <summary>Out of 100, when the dice are rolled.</summary>
    public int Chance { get; set; }
    public int Now { get; set; }

    /// <summary>Lost if the next championship round misses: the podium after a good moment, the target after a bad one.</summary>
    public int Bet { get; set; }

    public Phrase Effect { get; set; } = new Phrase("");
}

/// <summary>One answer the player can give, with what it says and what it does to reputation.</summary>
public sealed class InterviewOption
{
    public InterviewTone Tone { get; set; }
    public Phrase Line { get; set; } = new Phrase("");

    /// <summary>What it does when the dice aren't rolled: the first of <see cref="Outcomes"/>.</summary>
    public Phrase Effect { get; set; } = new Phrase("");

    /// <summary>How it can land; the first is the one it always gets without the dice. Empty on older saves.</summary>
    public List<InterviewOutcome> Outcomes { get; set; } = [];
}

/// <summary>The interview question in an inbox message, and how it was answered.</summary>
public sealed class InterviewQuestion
{
    public Moment Moment { get; set; }
    public Phrase Question { get; set; } = new Phrase("");
    public List<InterviewOption> Options { get; set; } = [];
    public InterviewTone? Answer { get; set; }

    /// <summary>How the answer landed; null on answers from before the dice.</summary>
    public InterviewOutcome? Landed { get; set; }

    /// <summary>The next race counted before it was answered: it no longer can be.</summary>
    public bool Lapsed { get; set; }
}

/// <summary>An answer given, kept with the season for its review.</summary>
public sealed class InterviewAnswer
{
    public int Round { get; set; }
    public string EventName { get; set; } = "";
    public Moment Moment { get; set; }
    public InterviewTone Tone { get; set; }

    /// <summary>Which of the answer's outcomes it got (0 = the usual one), and what that's worth. Null on older saves.</summary>
    public int Variant { get; set; }
    public int? Now { get; set; }
    public int Bet { get; set; }
}

/// <summary>
/// The press after a race: a headline for a notable moment, and one interview question after the
/// big ones. Interview answers are reputation only, paid at the season review.
/// </summary>
public static class Paddock
{
    /// <summary>A round worth this many points or more is a big one (Le Mans, Daytona, Sebring, Qatar, Petit).</summary>
    public const decimal BigRound = 1.5m;

    /// <summary>Places gained from the grid, finishing in the top 5, that make a comeback.</summary>
    public const int ComebackPlaces = 8;

    public static bool IsGood(Moment moment) => moment is Moment.FirstWin or Moment.Win or Moment.TookLead or Moment.Comeback or Moment.BigPodium;

    /// <summary>Everything notable about the round just counted, most newsworthy first.</summary>
    public static IReadOnlyList<Moment> MomentsOf(Career career, Round round)
    {
        var me = round.Result?.Entries.FirstOrDefault(e => e.Entry.IsPlayer);
        if (me is null) return [];
        var moments = new List<Moment>();
        var season = career.CurrentSeason;

        if (me.ClassRank == 1)
        {
            var wonBefore = career.PastSeasons.Append(season).SelectMany(s => s.Rounds)
                .Any(r => r != round && r.State == RoundState.Completed && r.Result?.Entries.FirstOrDefault(e => e.Entry.IsPlayer)?.ClassRank == 1);
            moments.Add(wonBefore ? Moment.Win : Moment.FirstWin);
        }

        if (!round.Guest)
        {
            var (before, after) = Leader(season, round);
            if (!before && after) moments.Add(Moment.TookLead);
            if (before && !after) moments.Add(Moment.LostLead);
        }

        if (me.ClassRank is { } finish && finish <= 5 && me.Entry.ClassGridPosition - finish >= ComebackPlaces)
            moments.Add(Moment.Comeback);
        if (me.ClassRank is 2 or 3 && round.PointsWeight >= BigRound) moments.Add(Moment.BigPodium);
        if (me.Entry.Status == FinishStatus.Dq) moments.Add(Moment.Disqualified);
        else if (me.Entry.Status == FinishStatus.Dnf) moments.Add(Moment.Retired);
        return moments;
    }

    /// <summary>Whether the player led their class's drivers' standings before this round and after it.</summary>
    private static (bool Before, bool After) Leader(Season season, Round round)
    {
        var counted = season.SeriesRounds(round.SeriesId).Where(r => r.State == RoundState.Completed && r.Result is not null).ToList();
        var carClass = season.CarFor(round).CarClass;
        bool Leads(IEnumerable<Round> rounds)
        {
            var table = Standings.Build(rounds.Select(r => r.Result!.Entries).ToList())
                .FirstOrDefault(s => s.CarClass.Equals(carClass, StringComparison.OrdinalIgnoreCase));
            return table?.Drivers.FirstOrDefault() is { IsPlayer: true, Points: > 0 };
        }
        return (Leads(counted.Where(r => r != round)), Leads(counted));
    }

    /// <summary>The press headline for the round, or null when nothing in it was news.</summary>
    public static InboxMessage? Press(Career career, Round round, DateTimeOffset now)
    {
        var moments = MomentsOf(career, round);
        var season = career.CurrentSeason;
        var title = WonTitle(season, round);
        if (moments.Count == 0 && !title) return null;
        var me = round.Result!.Entries.First(e => e.Entry.IsPlayer);
        var driver = ("driver", (object?)DriverName(career, me.Entry));
        var @event = ("event", (object?)round.EventName);
        var team = season.TeamFor(round);

        var headline = title ? Phrase.Of("{driver} is the {class} champion", driver, ("class", season.CarFor(round).CarClass)) : moments[0] switch
        {
            Moment.FirstWin => Phrase.Of("{driver} takes a first career win at the {event}", driver, @event),
            Moment.Win when team.Length > 0 => Phrase.Of("{driver} wins the {event} for {team}", driver, @event, ("team", team)),
            Moment.Win => Phrase.Of("{driver} wins the {event}", driver, @event),
            Moment.TookLead => Phrase.Of("{driver} takes the {class} championship lead", driver, ("class", season.CarFor(round).CarClass)),
            Moment.Comeback => Phrase.Of("From P{grid} to P{finish}: {driver} storms through the field at the {event}",
                ("grid", me.Entry.ClassGridPosition), ("finish", me.ClassRank), driver, @event),
            Moment.BigPodium => Phrase.Of("Podium for {driver} at the {event}", driver, @event),
            Moment.LostLead => Phrase.Of("{driver} loses the championship lead at the {event}", driver, @event),
            Moment.Disqualified => Phrase.Of("{driver} disqualified from the {event}", driver, @event),
            _ => Phrase.Of("Heartbreak at the {event}: {driver} retires", @event, driver),
        };

        var body = new List<Phrase>();
        if (!round.Guest)
        {
            var table = season.StandingsFor(round);
            var position = (table?.Drivers.ToList().FindIndex(d => d.IsPlayer) ?? -1) + 1;
            var rounds = season.SeriesRounds(round.SeriesId).ToList();
            var done = rounds.Count(r => r.State == RoundState.Completed);
            if (position > 0)
                body.Add(Phrase.Of("After {done} of {total} rounds, {driver} is P{n} in the {class} championship.",
                    ("done", done), ("total", rounds.Count), driver, ("n", position), ("class", season.CarFor(round).CarClass)));
        }
        else body.Add(Phrase.Of("A guest drive, outside the championship."));

        return Message(season, round, MessageKind.Press, now, Phrase.Of("Paddock press"), headline, body);
    }

    /// <summary>The round that settled the championship, with the player on top of it.</summary>
    private static bool WonTitle(Season season, Round round) =>
        !round.Guest && season.SeriesRounds(round.SeriesId).All(r => r.State is RoundState.Completed or RoundState.Skipped)
        && season.StandingsFor(round)?.Drivers.FirstOrDefault()?.IsPlayer == true;

    /// <summary>One question after a big moment in a championship round; null when there's nothing to ask.</summary>
    public static InboxMessage? Interview(Career career, Round round, DateTimeOffset now)
    {
        if (round.Guest || career.ChampionshipOnly) return null;
        // Answers count at the season's review, and the season's last round brings it straight away:
        // a question then could never be answered in time.
        if (!career.CurrentSeason.Rounds.Any(r => !r.Guest && r != round && r.State is RoundState.Upcoming or RoundState.Armed)) return null;
        var moments = MomentsOf(career, round);
        // Asked about: wins and the lead, a podium or a retirement at a big round, losing the lead. A comeback makes the news but isn't asked about.
        var askable = moments.Where(m => m switch
        {
            Moment.FirstWin or Moment.Win or Moment.TookLead or Moment.BigPodium or Moment.LostLead => true,
            Moment.Disqualified or Moment.Retired => round.PointsWeight >= BigRound,
            _ => false,
        }).ToList();
        if (askable.Count == 0) return null;
        var asked = askable[0];

        var season = career.CurrentSeason;
        var @event = ("event", (object?)round.EventName);
        var (question, humble, confident) = Question(career, round, asked);

        var good = IsGood(asked);
        var blamedAlready = season.Interviews.Any(a => a.Tone == InterviewTone.BlameTeam);
        var options = new List<InterviewOption>
        {
            Option(InterviewTone.Humble, humble,
                Outcome(75, 1, 0, Phrase.Of("Safe: +1 reputation")),
                Outcome(25, 0, 0, Phrase.Of("No change: the paddock found it bland"))),
            good
                ? Option(InterviewTone.Confident, confident,
                    Outcome(50, 2, 2, Phrase.Of("+2 now, −2 if you miss the podium in the next round")),
                    Outcome(50, 3, 3, Phrase.Of("The quote goes viral: +3 now, −3 if you miss the podium in the next round")))
                : Option(InterviewTone.Confident, confident,
                    Outcome(50, 1, 2, Phrase.Of("+1 now, −2 if you miss the team's target again in the next round")),
                    Outcome(50, 0, 2, Phrase.Of("It sounds like denial: no change now, −2 if you miss the team's target again in the next round"))),
        };
        if (!good)
        {
            var line = Phrase.Of("The car wasn't where it needed to be. The team has work to do.");
            options.Add(blamedAlready
                ? Option(InterviewTone.BlameTeam, line, Outcome(100, -3, 0, Phrase.Of("−3: you've blamed the team once already this season")))
                : Option(InterviewTone.BlameTeam, line,
                    Outcome(50, 0, 0, Phrase.Of("No change, once: a second time this season costs 3")),
                    Outcome(50, -1, 0, Phrase.Of("The team reads it: −1, and a second time this season costs 3"))));
        }

        var message = Message(season, round, MessageKind.Interview, now, Phrase.Of("Paddock press"),
            Phrase.Of("One question after the {event}", @event), [question]);
        message.Interview = new InterviewQuestion { Moment = asked, Question = question, Options = options };
        return message;
    }

    /// <summary>
    /// The press knows the season so far: a run of wins builds on itself, a win after a bad race is a
    /// bounce back, a bad race after a win is a fall, and the standings and rounds left come into it.
    /// Phrasings rotate so the same moment isn't asked the same way every time. The humble and
    /// confident answers answer that question, not just the moment behind it.
    /// </summary>
    internal static (Phrase Question, Phrase Humble, Phrase Confident) Question(Career career, Round round, Moment asked)
    {
        var season = career.CurrentSeason;
        var @event = ("event", (object?)round.EventName);
        var races = season.SeriesRounds(round.SeriesId)
            .Where(r => !r.Guest && r.Test is null && r.State == RoundState.Completed && r.Result is not null && r.Number <= round.Number)
            .OrderBy(r => r.Number)
            .Select(r => (Round: r, Me: r.Result!.Entries.FirstOrDefault(e => e.Entry.IsPlayer)))
            .ToList();
        var before = races.Count >= 2 ? races[^2] : default;
        var lastWasWin = before.Me?.ClassRank == 1;
        static bool Out(ScoredEntry? me) => me is null || me.Entry.Status is FinishStatus.Dnf or FinishStatus.Dq || me.ClassRank is null;
        // Bad is out of the race, or behind both the team's target and the top 5.
        var lastWasBad = before.Round is not null && (Out(before.Me) || before.Me!.ClassRank > Math.Max(season.Contract?.TargetPosition ?? 5, 5));
        var lastResult = Out(before.Me) ? Phrase.Of("A retirement") : Phrase.Of("P{n}", ("n", before.Me!.ClassRank));
        var lastEvent = ("last", (object?)before.Round?.EventName);

        var streak = 0;
        for (var i = races.Count - 1; i >= 0 && races[i].Me?.ClassRank == 1; i--) streak++;
        var badRun = 0;
        for (var i = races.Count - 1; i >= 0 && Out(races[i].Me); i--) badRun++;

        var table = season.StandingsFor(round)?.Drivers.ToList() ?? [];
        var position = table.FindIndex(d => d.IsPlayer) + 1;
        var leader = table.FirstOrDefault();
        var second = table.Skip(1).FirstOrDefault();
        var mine = position > 0 ? table[position - 1] : null;
        var left = season.SeriesRounds(round.SeriesId).Count(r => !r.Guest && r.Test is null && r.State is RoundState.Upcoming or RoundState.Armed);
        var leads = position == 1 && second is not null;
        var gapAhead = leads && second is not null ? mine!.Points - second.Points : 0;
        var gapBehind = !leads && mine is not null && leader is not null ? leader.Points - mine.Points : 0;
        var leftPart = Phrase.Count(left, "{n} round to go", "{n} rounds to go");
        // Fixed per round, not random: the question is the same however often the round is replayed.
        var pick = season.Number * 7 + round.Number;

        Phrase Rotate(params Phrase[] options) => options[pick % options.Length];
        // Answer pairs rotate too, on their own count, so a long run of wins doesn't get the same reply
        // to every question.
        (Phrase, Phrase, Phrase) AskAny(Phrase question, params (Phrase Humble, Phrase Confident)[] answers)
        {
            var (humble, confident) = answers[pick % answers.Length];
            return (question, humble, confident);
        }
        static Phrase Points(decimal gap) => gap == decimal.Truncate(gap)
            ? Phrase.Count((int)gap, "{n} point", "{n} points")
            : Phrase.Of("{n} points", ("n", gap));
        // Level on points, the order is down to countback: "0 points behind" reads like a mistake.
        var tied = leads ? gapAhead == 0 : position > 1 && gapBehind == 0;

        static (Phrase, Phrase, Phrase) Ask(Phrase question, Phrase humble, Phrase confident) => (question, humble, confident);
        const string WinHumble = "The team gave me a great car. I just tried not to waste it."; // phrase
        const string WinConfident = "We were the class of the field. Expect more of the same."; // phrase
        const string OutHumble = "That's on me. I'll learn from it and come back stronger."; // phrase
        const string OutConfident = "One bad day changes nothing. We'll be back on top next time."; // phrase

        switch (asked)
        {
            case Moment.FirstWin:
                return lastWasBad
                    ? Ask(Phrase.Of("{result} at the {last}, and now your first win. What turned it around?", lastEvent).With("result", lastResult),
                        Phrase.Of("We went back over everything after the {last}. The team found the answers.", lastEvent),
                        Phrase.Of("The {last} was a blip. This is where we belong.", lastEvent))
                    : Ask(Phrase.Of("Your first win! What made the difference at the {event}?", @event),
                        Phrase.Of(WinHumble), Phrase.Of("It took a while to come, but it won't be the last."));

            case Moment.Win:
                // A dominant season is mostly this branch, so it has the most ways to ask and to answer.
                if (streak >= 3)
                    return AskAny(Rotate([
                            Phrase.Of("That's {n} wins in a row. Is anyone going to stop you?", ("n", streak)),
                            Phrase.Of("{n} straight wins. What's going so well?", ("n", streak)),
                            Phrase.Of("{n} in a row now, with the {event} added to the list. Where's the limit?", @event, ("n", streak)),
                            Phrase.Of("Another win makes it {n} in a row. Do the others have an answer?", ("n", streak)),
                            .. leads && !tied
                                ? [Phrase.Of("{n} wins in a row, and you lead by {gap}. Can anyone catch you now?", ("n", streak)).With("gap", Points(gapAhead))]
                                : Array.Empty<Phrase>()]),
                        (Phrase.Of("It's the whole team. Every one of these is theirs as much as mine."),
                            Phrase.Of("We've found something the others haven't. I don't see it stopping.")),
                        (Phrase.Of("I'm not counting. We take them one at a time."),
                            Phrase.Of("Nobody's stopped us yet, and I don't see that changing.")),
                        (Phrase.Of("The car's been perfect. My job is not to mess it up."),
                            Phrase.Of("While the car's this good, they'll have to come and take it from us.")));
                if (streak == 2)
                    return AskAny(Rotate(
                            Phrase.Of("Back-to-back wins. What's going so well?"),
                            Phrase.Of("Two wins in a row, the {last} and now the {event}. What's clicked?", lastEvent, @event),
                            Phrase.Of("The {last}, now the {event}. Is this the start of a run?", lastEvent, @event)),
                        (Phrase.Of("The team keeps giving me a great car. I'm just trying not to waste it."),
                            Phrase.Of("Everything's clicked. Two in a row, and we want more.")),
                        (Phrase.Of("Two good weekends, that's all. We start from zero again next time."),
                            Phrase.Of("It's a run if we keep it going, and we will.")));
                if (lastWasBad)
                    return Ask(Phrase.Of("{result} at the {last}, and now a win. What changed?", lastEvent).With("result", lastResult),
                        Phrase.Of("We went back over everything after the {last}. The team found the answers.", lastEvent),
                        Phrase.Of("Nothing changed. The {last} was a blip, and this is where we belong.", lastEvent));
                if (leads && tied)
                    return Ask(Phrase.Of("A win at the {event}, and you're level on points at the top. Can you pull away?", @event),
                        Phrase.Of("We just keep doing what we're doing and let the points add up."),
                        Phrase.Of("Yes. Next time we'll be clear of them."));
                if (leads && left > 0 && left <= 2)
                    return Ask(Phrase.Of("A win, a lead of {gap}, and {left}. Can you close it out?").With("gap", Points(gapAhead)).With("left", leftPart),
                        Phrase.Of("Nothing's done until the last flag. We keep our heads down."),
                        Phrase.Of("We'll close it out. It's ours to lose."));
                if (leads)
                    return AskAny(Rotate(
                            Phrase.Of("A win at the {event}, and you lead the championship by {gap}. What's working so well?", @event).With("gap", Points(gapAhead)),
                            Phrase.Of("Another win. With {left}, how do you keep this going?").With("left", leftPart),
                            Phrase.Of("Top of the table, {gap} clear, and a win at the {event}. Is anyone close enough to worry you?", @event).With("gap", Points(gapAhead))),
                        (Phrase.Of("There's a long way to go. We take it one race at a time."),
                            Phrase.Of("Let them chase us. We're not slowing down.")),
                        (Phrase.Of("I only worry about our car. The rest takes care of itself."),
                            Phrase.Of("The lead's ours, and we intend to keep it.")));
                if (position > 1 && leader is not null && tied)
                    return Ask(Phrase.Of("A win puts you level on points with {leader}. Can you get ahead?", ("leader", leader.Name)),
                        Phrase.Of("We just need to keep scoring and see where it lands."),
                        Phrase.Of("We will. They know we're coming."));
                if (position > 1 && leader is not null)
                    return Ask(Rotate(
                            Phrase.Of("A win moves you to P{n} in the championship, {gap} behind {leader}. Can you catch them?", ("n", position), ("leader", leader.Name)).With("gap", Points(gapBehind)),
                            Phrase.Of("Winning at the {event} keeps you in the fight: P{n}, {gap} off the lead. Is the title on?", @event, ("n", position)).With("gap", Points(gapBehind))),
                        Phrase.Of("We just need to keep scoring and see where it lands."),
                        Phrase.Of("We're coming for the title. They know it."));
                return AskAny(Rotate(
                        Phrase.Of("Another win at the {event}. What's working so well?", @event),
                        Phrase.Of("You made the {event} look easy. Was it?", @event)),
                    (Phrase.Of(WinHumble), Phrase.Of(WinConfident)),
                    (Phrase.Of("It's never easy. The team did a lot of work you don't see."),
                        Phrase.Of("It felt easy, and that's the scary part for everyone else.")));

            case Moment.TookLead:
                if (lastWasBad)
                    return Ask(Phrase.Of("{result} at the {last}, and now you lead the championship. How did you turn it around?", lastEvent).With("result", lastResult),
                        Phrase.Of("We went back over everything after the {last}. The team found the answers.", lastEvent),
                        Phrase.Of("The {last} was a blip. The top of the table is where we belong.", lastEvent));
                if (tied && left > 0)
                    return Ask(Phrase.Of("You're level on points at the top, ahead on countback, with {left}. Can you hold on to it?").With("left", leftPart),
                        Phrase.Of("There's a long way to go. We take it one race at a time."),
                        Phrase.Of("We'll hold on, and we'll pull clear."));
                return left > 0
                    ? Ask(Phrase.Of("You lead the championship by {gap} with {left}. Can you hold on to it?").With("gap", Points(gapAhead)).With("left", leftPart),
                        Phrase.Of("There's a long way to go. We take it one race at a time."),
                        Phrase.Of("Let them chase us. We're not giving it back."))
                    : Ask(Phrase.Of("You lead the championship now. Can you hold on to it?"),
                        Phrase.Of("There's a long way to go. We take it one race at a time."),
                        Phrase.Of("Let them chase us. We're not giving it back."));

            case Moment.LostLead:
                if (leader is null || leader.IsPlayer)
                    return Ask(Phrase.Of("You've lost the championship lead. What happens now?"),
                        Phrase.Of("They did a better job. We need to answer that."), Phrase.Of("It's a long season. We'll take it back."));
                return tied
                    ? Ask(Phrase.Of("{leader} is level on points with you, and ahead on countback, with {left}. What happens now?", ("leader", leader.Name)).With("left", leftPart),
                        Phrase.Of("They did a better job. We need to answer that."), Phrase.Of("Nothing's changed. Level is level, and we'll come out on top."))
                    : Ask(Phrase.Of("{leader} is ahead now, by {gap} with {left}. What happens now?", ("leader", leader.Name)).With("gap", Points(gapBehind)).With("left", leftPart),
                        Phrase.Of("They did a better job. We need to answer that."), Phrase.Of("It's a long season. We'll take it back."));

            case Moment.BigPodium:
                if (lastWasBad)
                    return Ask(Phrase.Of("{result} at the {last}, and now a podium at the {event}. Is the season back on track?", lastEvent, @event).With("result", lastResult),
                        Phrase.Of("It's a step. The team worked hard after the {last} to get us here.", lastEvent),
                        Phrase.Of("We're back. The {last} was a blip.", lastEvent));
                if (lastWasWin)
                    return Ask(Phrase.Of("A win at the {last}, a podium at the {event}. Happy with that, or did you want more?", lastEvent, @event),
                        Phrase.Of("Points are points. A podium keeps us in it."),
                        Phrase.Of("We wanted the win. We'll take it back next time."));
                return Ask(Phrase.Of("A podium at the {event}. Are you happy with that?", @event),
                    Phrase.Of("Very. The team did a great job to get us up there."),
                    Phrase.Of("Happy, but a podium isn't what we came for. The win is next."));

            case Moment.Disqualified:
                return lastWasWin
                    ? Ask(Phrase.Of("A win at the {last}, and now disqualified from the {event}. What went wrong?", lastEvent, @event),
                        Phrase.Of("We got it wrong, and we accept it. It won't happen again."),
                        Phrase.Of("We were quick enough to win again. One bad call changes nothing."))
                    : Ask(Phrase.Of("Disqualified from the {event}. What went wrong?", @event),
                        Phrase.Of("We got it wrong, and we accept it. It won't happen again."), Phrase.Of(OutConfident));

            default:
                if (badRun >= 2)
                    return Ask(Phrase.Of("That's {n} races in a row without a finish. What's going wrong?", ("n", badRun)),
                        Phrase.Of("That's on me as much as anyone. We have to get back to basics."),
                        Phrase.Of("The pace is there. The finishes will come."));
                if (lastWasWin)
                    return Ask(Phrase.Of("From a win at the {last} to out of the {event}. What happened?", lastEvent, @event),
                        Phrase.Of("That's racing. I'll learn from it and come back stronger."),
                        Phrase.Of("We won the {last}. One bad day changes nothing.", lastEvent));
                if (leads && tied)
                    return Ask(Phrase.Of("Out of the {event}, and you're level on points at the top. Worried?", @event),
                        Phrase.Of("A little. I'll learn from it and come back stronger."),
                        Phrase.Of("Not at all. We're still on top."));
                if (leads)
                    return Ask(Phrase.Of("Out of the {event}, and the lead is down to {gap}. Worried?", @event).With("gap", Points(gapAhead)),
                        Phrase.Of("A little. I'll learn from it and come back stronger."),
                        Phrase.Of("Not at all. We still lead, and one bad day changes nothing."));
                return Ask(Phrase.Of("Out of the {event}. What happened?", @event), Phrase.Of(OutHumble), Phrase.Of(OutConfident));
        }
    }

    private static InterviewOption Option(InterviewTone tone, Phrase line, params InterviewOutcome[] outcomes) =>
        new() { Tone = tone, Line = line, Effect = outcomes[0].Effect, Outcomes = [.. outcomes] };

    private static InterviewOutcome Outcome(int chance, int now, int bet, Phrase effect) =>
        new() { Chance = chance, Now = now, Bet = bet, Effect = effect };

    /// <summary>
    /// Records the player's answer to an interview still open. With dice, the answer lands one of
    /// its outcomes by chance; without, it gets the usual one. Either way, what it got is kept, so
    /// changing the setting later never changes an answer already given.
    /// </summary>
    public static void Answer(Career career, string messageId, InterviewTone tone, Random? dice = null)
    {
        var message = career.Inbox.FirstOrDefault(m => m.Id == messageId)
            ?? throw new PlayerError("That message isn't in your inbox any more.");
        if (message.Interview is not { } interview) throw new PlayerError("That message isn't an interview.");
        if (interview.Answer is not null) throw new PlayerError("You've already answered that one.");
        if (interview.Lapsed || message.Season != career.CurrentSeason.Number || career.CurrentSeason.Review is not null)
            throw new PlayerError("Too late: the next race has counted since.");
        if (interview.Options.All(o => o.Tone != tone)) throw new PlayerError("That answer isn't one of the options.");

        var option = interview.Options.First(o => o.Tone == tone);
        var variant = dice is null || option.Outcomes.Count < 2 ? 0 : Roll(option.Outcomes, dice);
        var landed = option.Outcomes.ElementAtOrDefault(variant);

        interview.Answer = tone;
        interview.Landed = landed;
        message.Read = true;
        var round = career.CurrentSeason.Rounds.FirstOrDefault(r => r.Number == message.Round);
        career.CurrentSeason.Interviews.Add(new InterviewAnswer
        {
            Round = message.Round,
            EventName = round?.EventName ?? "",
            Moment = interview.Moment,
            Tone = tone,
            Variant = variant,
            Now = landed?.Now,
            Bet = landed?.Bet ?? 0,
        });
    }

    private static int Roll(List<InterviewOutcome> outcomes, Random dice)
    {
        var roll = dice.NextDouble() * outcomes.Sum(o => o.Chance);
        for (var i = 0; i < outcomes.Count; i++)
        {
            roll -= outcomes[i].Chance;
            if (roll < 0) return i;
        }
        return outcomes.Count - 1;
    }

    /// <summary>A championship round counted: questions from earlier rounds can't be answered any more.</summary>
    public static void LapseOpenQuestions(Career career, Round round)
    {
        if (round.Guest) return;
        foreach (var m in career.Inbox.Where(m => m.Interview is { Answer: null, Lapsed: false }
            && (m.Season < career.CurrentSeason.Number || (m.Season == career.CurrentSeason.Number && m.Round < round.Number))))
        {
            m.Interview!.Lapsed = true;
        }
    }

    /// <summary>What the season's interviews are worth at its review: the answers, and the bets the next round settled.</summary>
    public static IEnumerable<ReputationItem> ReviewItems(Season season)
    {
        var target = season.Contract?.TargetPosition ?? Progression.DefaultTarget;
        var blamed = false;
        foreach (var answer in season.Interviews.OrderBy(a => a.Round))
        {
            var @event = ("event", (object?)answer.EventName);
            var good = IsGood(answer.Moment);

            // Answers from before the dice were worth fixed amounts, worked out here.
            var now = answer.Now ?? answer.Tone switch
            {
                InterviewTone.Humble => 1,
                InterviewTone.Confident => good ? 2 : 1,
                _ => blamed ? -3 : 0,
            };
            var bet = answer.Now is null ? (answer.Tone == InterviewTone.Confident ? 2 : 0) : answer.Bet;

            if (now != 0)
            {
                yield return ReputationItem.For(answer.Tone switch
                {
                    InterviewTone.Humble => Phrase.Of("Humble interview after the {event}", @event),
                    InterviewTone.Confident when answer.Variant == 1 && good => Phrase.Of("Confident interview after the {event} went viral", @event),
                    InterviewTone.Confident => Phrase.Of("Confident interview after the {event}", @event),
                    _ when blamed => Phrase.Of("Blamed the team again after the {event}", @event),
                    _ => Phrase.Of("Blamed the team after the {event}, and the team read it", @event),
                }, now);
            }
            if (answer.Tone == InterviewTone.BlameTeam) blamed = true;
            if (bet == 0) continue;

            // The bet: the next championship round that counted, in either series, settles it.
            var next = season.Rounds.Where(r => !r.Guest)
                .Where(r => r.Number > answer.Round && r.State == RoundState.Completed && r.Result is not null)
                .OrderBy(r => r.Number).FirstOrDefault();
            var rank = next?.Result!.Entries.FirstOrDefault(e => e.Entry.IsPlayer)?.ClassRank;
            if (next is not null && (good ? rank is not (1 or 2 or 3) : rank is null || rank > target))
                yield return ReputationItem.For(good
                    ? Phrase.Of("Talked big after the {event}, then missed the podium", @event)
                    : Phrase.Of("Promised a comeback after the {event}, then missed the target again", @event), -bet);
        }
    }

    private static string DriverName(Career career, EntryResult player) =>
        career.DriverName is { Length: > 0 } name ? name : player.Name;

    private static InboxMessage Message(Season season, Round round, MessageKind kind, DateTimeOffset now, Phrase from, Phrase subject, List<Phrase> body) => new()
    {
        Id = InboxMessage.IdFor(season.Number, round.Number, kind),
        Kind = kind,
        Season = season.Number,
        Round = round.Number,
        At = now,
        From = from,
        Subject = subject,
        Body = body,
    };
}
