using System.Text.Json.Serialization;
using LmuCareer.Core.Scoring;

namespace LmuCareer.Core.Careers;

public enum DriverRating { Bronze, Silver, Gold, Platinum }

public enum RoundState { Upcoming, Armed, Completed, Skipped }

/// <summary>
/// The road to Hypercar: GT (LMGT3, then a make's Hypercar) or prototypes (LMP3, LMP2, Hypercar).
/// Picked with a new career; a career from before 1.3 picks once, at the end of a season.
/// </summary>
public enum CareerPath { Gt, Prototype }

/// <summary>
/// Which rules a career plays by. LmuCareer comes first so saves from before 2.0, which have no
/// kind, load as the career they always were.
/// </summary>
public enum CareerKind { LmuCareer, FactorySeat }

public enum TryoutState { Pending, Settled }

/// <summary>The car the player races this season, as LMU writes it in the results files.</summary>
public sealed record CareerCar(string CarType, string CarClass, string CarNumber, string TeamName)
{
    /// <summary>Other names LMU uses for the same car on different season grids (Toyota GR010 and TR010).</summary>
    public IReadOnlyList<string> OtherCarTypes { get; init; } = [];

    /// <summary>The player races their Race Control custom team car: any number on it counts.</summary>
    public bool CustomTeam { get; init; }

    /// <summary>The car's folder under LMU's Installed\Vehicles, e.g. BMW_M4_LMGT3_2023; empty on saves from before 1.1.</summary>
    public string Folder { get; init; } = "";

    /// <summary>
    /// 1.5.1: the championship (WEC or ELMS) whose grid <see cref="CarNumber"/> is from, set when a race
    /// teaches the career the number. Null on older saves: see <see cref="Championships.NumberHome"/>.
    /// </summary>
    public string? NumberChampionship { get; init; }

    /// <summary>
    /// The player gave the team its name (a junior seat). RaceRoom liveries carry teams of their
    /// own, and the race would otherwise rename it after the livery the player happened to pick.
    /// </summary>
    public bool TeamNamed { get; init; }

    public bool IsCarType(string carType) =>
        carType.Equals(CarType, StringComparison.OrdinalIgnoreCase)
        || OtherCarTypes.Contains(carType, StringComparer.OrdinalIgnoreCase);
}

public sealed class Round
{
    public int Number { get; set; }

    /// <summary>The catalog event this round stands in for; empty for a custom event.</summary>
    public string EventId { get; set; } = "";

    public string EventName { get; set; } = "";

    public Sim Sim { get; set; }

    /// <summary>The track's folder under Installed\Locations, e.g. Spa_2023.</summary>
    public string TrackFolder { get; set; } = "";

    /// <summary>The layout's file name without .mas, e.g. layoutSpaELMS. Sessions are matched on this.</summary>
    public string LayoutFile { get; set; } = "";

    /// <summary>
    /// The layout name as LMU writes it as TrackCourse in results files. Only used to match rounds
    /// with no layout file; several layouts can share one name.
    /// </summary>
    public string TrackCourse { get; set; } = "";

    /// <summary>Time of day the real race starts, "HH:mm", for the briefing.</summary>
    public string StartTime { get; set; } = "";

    /// <summary>
    /// 1.5.1: a custom event's month (1 to 12), as picked when it was made. Catalog rounds leave it
    /// null and take the catalog's; use <see cref="Content.CalendarBuilder.MonthOf"/>. Before 1.5.1
    /// the month was used to place the round, then dropped.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? Month { get; set; }

    /// <summary>Length of the real-world race this round stands in for.</summary>
    public double RealDurationHours { get; set; }

    /// <summary>For a race run to a lap count, its rough length: what the scoring weighs it by.</summary>
    public int RaceMinutes { get; set; }

    /// <summary>
    /// 2.0: a race run to a lap count, as rF2's IndyCar races are; sessions are then matched on laps,
    /// not minutes. Null for a timed race.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? RaceLaps { get; set; }

    public int Stints { get; set; } = 2;
    public double TimeScale { get; set; } = 1;
    public double FuelMultiplier { get; set; } = 1;
    public double TireMultiplier { get; set; } = 1;
    public decimal PointsWeight { get; set; } = 1;

    /// <summary>Share of the laps the player must drive to score driver points; 0 = no minimum.</summary>
    public double MinimumDriveShare { get; set; }

    public RoundState State { get; set; } = RoundState.Upcoming;
    public DateTimeOffset? ArmedAt { get; set; }
    public RoundResult? Result { get; set; }

    /// <summary>A one-off guest drive for another team: run like any round, but outside the championship.</summary>
    public bool Guest { get; set; }

    /// <summary>For a guest drive: the car raced, which isn't the season's.</summary>
    public CareerCar? GuestCar { get; set; }

    /// <summary>For a guest drive: the team's numbers on LMU's grid, to find its livery.</summary>
    public IReadOnlyList<string> GuestNumbers { get; set; } = [];

    /// <summary>Practice run since the weekend started, read for pace; null until there's been some.</summary>
    public PracticeRead? Practice { get; set; }

    /// <summary>
    /// The championship the round counts for: empty for the season's own, or the id of one of
    /// <see cref="Season.Series"/> (imsa) raced alongside it.
    /// </summary>
    public string SeriesId { get; set; } = "";

    /// <summary>
    /// 2.0: an IMSA round in GT3 counts in this class, "GTD" or "GTD Pro": the field is split by
    /// team when the result is read. Null everywhere else.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? GtClass { get; set; }

    /// <summary>
    /// A test day rather than a race: practice laps in another team's car (<see cref="GuestCar"/>),
    /// at their invitation. Outside every championship, like a guest drive.
    /// </summary>
    public TestDay? Test { get; set; }

    /// <summary>New Game+: the AI Strength, weather and damage this round must be raced at. Null otherwise.</summary>
    public RoundFloor? Floor { get; set; }

    /// <summary>1.5.1: the weather rolled for the weekend, when the career has random weather on. Null otherwise.</summary>
    public RoundWeather? Weather { get; set; }

    /// <summary>
    /// 1.5.1: the fewest cars in the player's class (the player included) for a race to count without
    /// asking, set when the weekend starts (<see cref="RoundMatcher.MinClassGrid"/>). Null for a weekend
    /// started before 1.5.1, which isn't checked.
    /// </summary>
    public int? MinClassGrid { get; set; }

    /// <summary>LMU's AI settings as Settings.JSON had them when the weekend started (every career since 1.5; New Game+ only before).</summary>
    public Content.AiSettingsSeen? AiAtStart { get; set; }

    /// <summary>
    /// Since 1.5: the AI Strength LMU proves the race was run at (the weekend's save, else
    /// Settings.JSON), for the pace check's suggested number. Null when nothing proved it.
    /// </summary>
    public int? AiStrength { get; set; }
}

/// <summary>A team trying the player out: a practice session in their car, against a lap time.</summary>
public sealed class TestDay
{
    public string TeamName { get; set; } = "";
    public string CarClass { get; set; } = "";

    /// <summary>1 = front-running or factory team, 2 = midfield, 3 = back of the grid.</summary>
    public int Tier { get; set; } = 2;

    /// <summary>Why they called, e.g. "your win at the Daytona 24 Hours"; empty for a pre-season test.</summary>
    public string Reason { get; set; } = "";

    /// <summary><see cref="Reason"/> to translate.</summary>
    public Phrase? ReasonText { get; set; }

    /// <summary>The player impresses within this share of the fastest AI lap in class (0.01 = 1%).</summary>
    public double PassShare { get; set; }

    /// <summary>Practice laps the team wants to see before it judges.</summary>
    public int MinLaps { get; set; } = TestDays.MinLaps;

    /// <summary>How it went, once the test is done; null until then.</summary>
    public TestResult? Result { get; set; }

    /// <summary>New Game+: how the practice measured up to the test's floor. Below it, the test earns no offer.</summary>
    public FloorCheck? Floor { get; set; }

    /// <summary>1.5: the mid-season offer this test day is meant to sway; empty for any other test.</summary>
    public string OfferId { get; set; } = "";

    /// <summary>A rookie tryout: one of the season 1 tests that decides the player's first team.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool Tryout { get; set; }
}

public sealed record TestResult(int Laps, double PlayerBest, double AiBest, bool Passed)
{
    /// <summary>Seconds off the fastest AI lap; negative when the player was quicker.</summary>
    public double Gap => Math.Round(PlayerBest - AiBest, 3);
}

/// <summary>A pre-season test day on offer, before the season's first round counts.</summary>
public sealed class TestOffer
{
    public string Id { get; set; } = "";
    public string TeamName { get; set; } = "";
    public string CarClass { get; set; } = "";
    public string CarFolder { get; set; } = "";
    public int Tier { get; set; }
    public IReadOnlyList<string> Numbers { get; set; } = [];

    /// <summary>The catalog event whose track and layout the test runs on.</summary>
    public string VenueEventId { get; set; } = "";

    /// <summary>1.5: the test the Development driver perk guarantees, in the player's own team's car a class up.</summary>
    public bool Development { get; set; }

    public bool Accepted { get; set; }
}

public sealed class RoundResult
{
    /// <summary>New Game+: how the race measured up to the round's floor. Null on a normal career.</summary>
    public FloorCheck? Floor { get; set; }

    /// <summary>1.5.1: how LMU's weather measured up to the briefing's. A note only; null without random weather.</summary>
    public WeatherCheck? Weather { get; set; }

    public string RaceFile { get; set; } = "";
    public string? QualifyingFile { get; set; }
    public DateTimeOffset AcceptedAt { get; set; }

    /// <summary>The race was quit before the flag and the player chose to take the DNF.</summary>
    public bool QuitEarly { get; set; }

    /// <summary>Accepted even though a setting didn't match the briefing.</summary>
    public IReadOnlyList<string> AcceptedDespite { get; set; } = [];

    /// <summary>Penalties race control gave the player (drive-throughs, stop-and-gos), not counting a disqualification.</summary>
    public int PlayerPenalties { get; set; }

    /// <summary>Every car's scored result. Lap-by-lap records are kept for the player's car only.</summary>
    public IReadOnlyList<ScoredEntry> Entries { get; set; } = [];

    /// <summary>
    /// The rest of what the debrief needs; null on a round counted before 1.2 whose results file
    /// was gone by the time the career was opened in it.
    /// </summary>
    public RaceDebrief? Debrief { get; set; }
}

/// <summary>The deal the player races a season under: who for, and what the team expects.</summary>
public sealed class Contract
{
    public string TeamName { get; set; } = "";

    /// <summary>1 = front-running or factory team, 2 = midfield, 3 = back of the grid.</summary>
    public int Tier { get; set; } = 2;

    /// <summary>The team's target: finish the season this high or better in the class drivers' standings.</summary>
    public int TargetPosition { get; set; } = Progression.DefaultTarget;

    /// <summary>The team's numbers on LMU's grid, to find its livery; empty when any livery will do.</summary>
    public IReadOnlyList<string> Numbers { get; set; } = [];

    /// <summary>Seasons the contract runs, this one included: 2 on a two-season deal's first season.</summary>
    public int SeasonsLeft { get; set; } = 1;

    /// <summary>A Hypercar seat won on reputation alone, not through a ladder or a make.</summary>
    public bool ReputationDoor { get; set; }

    /// <summary>
    /// What the season's reputation gains and losses are multiplied by. Null = the team's prestige
    /// opening (<see cref="Progression.Prestige"/>); a negotiated deal sets its own.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public decimal? GainModifier { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public decimal? LossModifier { get; set; }

    /// <summary>1.5: the perks signed with the deal.</summary>
    public List<Perk> Perks { get; set; } = [];

    /// <summary>New Game+: when the team let the player go mid-season; the rest of its rounds were skipped.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public DateTimeOffset? LetGoAt { get; set; }

    /// <summary>
    /// 2.0: the series the deal is for, from the tier ladder. GT3 alone can't tell them apart: the
    /// same car races the ELMS, the WEC, GTD and GTD Pro. Null for an LMU career's deals.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? SeriesId { get; set; }
}

/// <summary>A team that noticed a big result mid-season: it makes an offer when the season ends.</summary>
public sealed class TeamInterest
{
    public string TeamName { get; set; } = "";
    public string CarClass { get; set; } = "";
    public string CarFolder { get; set; } = "";
    public int Tier { get; set; }
    public IReadOnlyList<string> Numbers { get; set; } = [];

    /// <summary>What caught their eye, e.g. "your win at the Le Mans 24 Hours".</summary>
    public string Reason { get; set; } = "";

    /// <summary><see cref="Reason"/> to translate; null on saves from before translations.</summary>
    public Phrase? ReasonText { get; set; }

    /// <summary>The player impressed at the team's test day: the offer is a two-season deal.</summary>
    public bool Tested { get; set; }
}

/// <param name="Label">The item in English, as saves from before translations have it.</param>
public sealed record ReputationItem(string Label, decimal Points)
{
    /// <summary><see cref="Label"/> to translate; null on saves from before translations.</summary>
    public Phrase? Text { get; init; }

    // A factory, not a second constructor: saves are read through the one constructor.
    public static ReputationItem For(Phrase text, decimal points) => new(text.ToString(), points) { Text = text };

    // The phrase is the label in translatable form: items with the same label and points are the same.
    public bool Equals(ReputationItem? other) => other is not null && Label == other.Label && Points == other.Points;

    public override int GetHashCode() => HashCode.Combine(Label, Points);
}

/// <summary>How a finished season went, and what it did to the player's reputation.</summary>
public sealed class SeasonReview
{
    public int? ChampionshipPosition { get; set; }
    public int TargetPosition { get; set; }
    public bool TargetMet { get; set; }
    public decimal ReputationBefore { get; set; }
    public decimal ReputationAfter { get; set; }
    public IReadOnlyList<ReputationItem> Items { get; set; } = [];

    /// <summary>A short season counts for less: this share of the season-long items applied.</summary>
    public double SeasonWeight { get; set; } = 1;
}

public enum OfferKind
{
    /// <summary>The player's current team, for another season.</summary>
    ReSign,

    /// <summary>Another team in the class the player raced.</summary>
    Move,

    /// <summary>A seat one step up the ladder.</summary>
    Promotion,
}

/// <summary>A one-off seat at a classic endurance race, outside the championship.</summary>
public sealed class GuestOffer
{
    public string Id { get; set; } = "";
    public string EventId { get; set; } = "";
    public string EventName { get; set; } = "";
    public string TeamName { get; set; } = "";
    public string CarClass { get; set; } = "";
    public string CarFolder { get; set; } = "";
    public int Tier { get; set; }
    public IReadOnlyList<string> Numbers { get; set; } = [];

    /// <summary>A seat a class above the player's: a team trying them out.</summary>
    public bool Audition { get; set; }

    public bool Accepted { get; set; }
}

/// <summary>A seat for next season, offered at the end of the last.</summary>
public sealed class TeamOffer
{
    public string Id { get; set; } = "";
    public OfferKind Kind { get; set; }
    public string TeamName { get; set; } = "";
    public string CarClass { get; set; } = "";
    public string CarFolder { get; set; } = "";
    public int Tier { get; set; }
    public int TargetPosition { get; set; }
    public IReadOnlyList<string> Numbers { get; set; } = [];

    /// <summary>Only for a re-sign: the number the player raced last season, kept.</summary>
    public string CarNumber { get; set; } = "";

    /// <summary>How many seasons the deal runs: 1, or 2 for a longer commitment.</summary>
    public int Seasons { get; set; } = 1;

    /// <summary>For a re-sign: the player is already contracted for next season, on these terms.</summary>
    public bool UnderContract { get; set; }

    /// <summary>For a team that noticed the player mid-season: what caught its eye.</summary>
    public string Reason { get; set; } = "";

    /// <summary><see cref="Reason"/> to translate; null on saves from before translations.</summary>
    public Phrase? ReasonText { get; set; }

    /// <summary>How the team is doing: what it can afford, such as running IMSA as well.</summary>
    public TeamStatus Status { get; set; } = TeamStatus.Stable;

    /// <summary>A Hypercar seat offered on reputation alone.</summary>
    public bool ReputationDoor { get; set; }

    /// <summary>
    /// The team that runs the player in IMSA beside this seat: this team itself, a partner team of
    /// the same make, or empty when the deal is for the one championship.
    /// </summary>
    public string ImsaTeam { get; set; } = "";

    /// <summary>2.0: a seat in another series at the driver's own tier: not a step up, not the same series.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool Lateral { get; set; }

    /// <summary>2.0: the seat's series from the tier ladder; with <see cref="ImsaTeam"/>, IMSA beside it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? SeriesId { get; set; }

    /// <summary>
    /// 1.5: what the season's reputation gains and losses are multiplied by under this deal. The team
    /// opens at its prestige (<see cref="Progression.Prestige"/>). Null on offers made before 1.5.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public decimal? GainModifier { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public decimal? LossModifier { get; set; }

    /// <summary>1.5: what the team adds to the deal, told as story on the card. At most <see cref="Negotiation.MaxPerks"/>.</summary>
    public List<Perk> Perks { get; set; } = [];

    /// <summary>1.5: how much the team will give (modifiers past its opening plus perks); null = no haggling (offers from before 1.5).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public decimal? Budget { get; set; }

    /// <summary>Counters the player has made, at most <see cref="Negotiation.MaxCounters"/>.</summary>
    public int Counters { get; set; }

    /// <summary>The team took the player's ask: sign on these terms.</summary>
    public bool Agreed { get; set; }

    /// <summary>The team's last reply was its final offer: sign it or don't.</summary>
    public bool FinalOffer { get; set; }

    /// <summary>The team walked away during the talks: it can't be signed.</summary>
    public bool WalkedAway { get; set; }

    /// <summary>Only back-marker seats left after a season that fell short: no haggling; take one or retire.</summary>
    public bool LastResort { get; set; }

    /// <summary>The team's last word in the talks; null before any counter.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Phrase? Reply { get; set; }

    /// <summary>The player's last counter, kept beside the team's answer so the card shows what moved; null before any counter.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public AskedTerms? Asked { get; set; }

    /// <summary>1.5: an offer made mid-season, and what became of it; null for an off-season offer.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public EarlyOfferStatus? Early { get; set; }

    /// <summary>For a mid-season offer: the season's own round (1st, 2nd...) whose counting ends it, and that round's event.</summary>
    public int AnswerBy { get; set; }
    public string AnswerByEvent { get; set; } = "";

    /// <summary>1.5: a good test day before the deadline moved this offer up a step.</summary>
    public bool Swayed { get; set; }
}

/// <summary>What became of a mid-season offer.</summary>
public enum EarlyOfferStatus { Open, Signed, Declined, Lapsed }

/// <summary>How a team is doing, from its standing on the grid and its last season's results.</summary>
public enum TeamStatus { Struggling, Stable, Growing, FrontRunnerBudget }

public enum ObjectiveKind
{
    /// <summary>Be classified in every round of the season.</summary>
    FinishEveryRound,

    /// <summary>At least <see cref="SponsorDeal.Count"/> class podiums.</summary>
    Podiums,

    /// <summary>At least <see cref="SponsorDeal.Count"/> class wins.</summary>
    Wins,

    /// <summary>At least <see cref="SponsorDeal.Count"/> class poles.</summary>
    Poles,

    /// <summary>A class podium at one named round.</summary>
    PodiumAt,

    /// <summary>Finish the season in the top <see cref="SponsorDeal.Count"/> of the class standings.</summary>
    ChampionshipTop,

    /// <summary>No disqualification and at most one penalty all season.</summary>
    CleanSeason,

    /// <summary>Finish the season ahead of <see cref="SponsorDeal.Rival"/> in the class standings.</summary>
    BeatRival,
}

/// <summary>A personal sponsor's deal for one season: one objective, paid in reputation when met.</summary>
public sealed class SponsorDeal
{
    public string SponsorId { get; set; } = "";
    public string Name { get; set; } = "";
    public ObjectiveKind Objective { get; set; }
    public int Count { get; set; }

    /// <summary>For <see cref="ObjectiveKind.PodiumAt"/>: the round and its event name.</summary>
    public int RoundNumber { get; set; }
    public string EventName { get; set; } = "";

    /// <summary>For <see cref="ObjectiveKind.BeatRival"/>: the AI driver to beat.</summary>
    public string Rival { get; set; } = "";

    public decimal Reward { get; set; }

    /// <summary>The player says they run the sponsor's livery: worth a little extra, met or not.</summary>
    public bool RunningLivery { get; set; }

    /// <summary>For a deal signed mid-season: how many rounds its objective covers ("2 podiums in the last 4 rounds"); 0 for the whole season.</summary>
    public int OverRounds { get; set; }

    /// <summary>A local brand: a small deal with a simple objective.</summary>
    public bool Local { get; set; }

    /// <summary>The sponsor's name in its own script, when it has one (Korean brands).</summary>
    public string? LocalName { get; set; }

    /// <summary>
    /// For a deal signed mid-season: the round it was signed after. Its objective counts only the
    /// rounds after that one; 0 for a deal signed before the season.
    /// </summary>
    public int SignedAfterRound { get; set; }
}

/// <summary>
/// A second championship raced in the same season, such as IMSA beside the WEC: its own car, team
/// and deal, and its own standings.
/// </summary>
public sealed class SeriesEntry
{
    /// <summary>The id its rounds carry in <see cref="Round.SeriesId"/>, e.g. imsa.</summary>
    public string Id { get; set; } = "";

    public string Name { get; set; } = "";
    public CareerCar Car { get; set; } = new("", "", "", "");
    public Contract? Contract { get; set; }
}

public sealed class Season
{
    public int Number { get; set; }
    public CareerCar Car { get; set; } = new("", "", "", "");

    /// <summary>Other championships raced this season, beside the season's own; empty for most seasons.</summary>
    public List<SeriesEntry> Series { get; set; } = [];
    public string Teammate { get; set; } = "";

    /// <summary>Null on saves from before contracts existed; the default target applies.</summary>
    public Contract? Contract { get; set; }

    /// <summary>Written once, when the season's review is first opened.</summary>
    public SeasonReview? Review { get; set; }

    /// <summary>One-off guest drives on offer before the season's first round counts; null until they're made.</summary>
    public List<GuestOffer>? GuestOffers { get; set; }

    /// <summary>Deals on offer before the season's first round counts; null until they're made.</summary>
    public List<SponsorDeal>? SponsorOffers { get; set; }

    /// <summary>Pre-season test days on offer before the season's first round counts; null until they're made.</summary>
    public List<TestOffer>? TestOffers { get; set; }

    /// <summary>Season 1 started with rookie tryouts; null when the player picked their own team.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public TryoutState? Tryouts { get; set; }

    /// <summary>
    /// 2 for a season whose sponsors run on 1.2's rules (offers that grow with reputation, local
    /// brands, approaches mid-season); 0 for one that started before them.
    /// </summary>
    public int SponsorRules { get; set; }

    /// <summary>
    /// <see cref="Progression.CurrentReputationRules"/> for a season reviewed on 1.5's reputation rules
    /// (no gain cap, team prestige, race-length scaling, giant-killer, Triple Crown); 0 for one that
    /// started before them. A running season never changes rules: careers pick them up at the next season.
    /// </summary>
    public int ReputationRules { get; set; }

    /// <summary>Interview answers given this season, settled at its review.</summary>
    public List<InterviewAnswer> Interviews { get; set; } = [];

    /// <summary>Deals the player signed, at most <see cref="Sponsorship.MaxDeals"/>.</summary>
    public List<SponsorDeal> Sponsors { get; set; } = [];

    public List<Round> Rounds { get; set; } = [];

    /// <summary>The rounds that count for the season's own championship: not guest drives, nor another series' rounds.</summary>
    [JsonIgnore]
    public IEnumerable<Round> ChampionshipRounds => SeriesRounds("");

    /// <summary>The rounds of one championship: the season's own for an empty id.</summary>
    public IEnumerable<Round> SeriesRounds(string seriesId) => Rounds.Where(r => !r.Guest && r.SeriesId == seriesId);

    /// <summary>The other series a round counts for; null for the season's own rounds and guest drives.</summary>
    public SeriesEntry? SeriesOf(Round round) =>
        round.SeriesId.Length == 0 ? null : Series.FirstOrDefault(s => s.Id == round.SeriesId);

    /// <summary>The car the player races in a round: a guest drive's, a series', or the season's.</summary>
    public CareerCar CarFor(Round round) => round.GuestCar ?? SeriesOf(round)?.Car ?? Car;

    /// <summary>The deal a round is raced under: the season's, a series', or none for a guest drive.</summary>
    public Contract? ContractFor(Round round) =>
        round.Guest ? null : round.SeriesId.Length == 0 ? Contract : SeriesOf(round)?.Contract;

    /// <summary>The team the player races for in a round, as far as it's known.</summary>
    public string TeamFor(Round round)
    {
        if (round.Guest) return round.GuestCar?.TeamName ?? "";
        return ContractFor(round)?.TeamName is { Length: > 0 } contracted ? contracted : CarFor(round).TeamName;
    }

    /// <summary>The class table a round counts towards, in its own championship.</summary>
    public ClassStandings? StandingsFor(Round round) =>
        Standings(round.SeriesId).FirstOrDefault(s => s.CarClass.Equals(CarFor(round).CarClass, StringComparison.OrdinalIgnoreCase));

    [JsonIgnore]
    public Round? ArmedRound => Rounds.FirstOrDefault(r => r.State == RoundState.Armed);

    /// <summary>The round to run next: the armed one, or else the first that hasn't been run.</summary>
    [JsonIgnore]
    public Round? NextRound => ArmedRound ?? Rounds.FirstOrDefault(r => r.State == RoundState.Upcoming);

    [JsonIgnore]
    public bool IsFinished => Rounds.Count > 0 && NextRound is null;

    /// <summary>A round's number as the player counts them: test days sit in the calendar but aren't races.</summary>
    public int RaceNumber(Round round) => Rounds.Count(r => r.Test is null && r.Number <= round.Number);

    /// <summary>
    /// The standings of one championship: the season's own for an empty id. 1.5.1: the player's
    /// results all count for the career car's team. LMU writes the team of whichever livery was
    /// raced, so a round counted in another team's livery (or any livery in the other championship)
    /// gave that team the player's points and win in the teams' table.
    /// </summary>
    public IReadOnlyList<ClassStandings> Standings(string seriesId = "")
    {
        var team = (seriesId.Length == 0 ? Car : Series.FirstOrDefault(s => s.Id == seriesId)?.Car ?? Car).TeamName;
        return Scoring.Standings.Build(SeriesRounds(seriesId)
            .Where(r => r.State == RoundState.Completed && r.Result is not null)
            .Select(r => team.Length == 0 ? r.Result!.Entries : r.Result!.Entries
                .Select(e => e.Entry.IsPlayer && e.Entry.TeamName != team ? e with { Entry = e.Entry with { TeamName = team } } : e)
                .ToList())
            .ToList());
    }
}

public sealed class Career
{
    /// <summary>2: the sim and kind fields. 1.5 still reads a version 2 save, it just doesn't see them.</summary>
    public const int CurrentSchemaVersion = 2;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;
    public Guid Id { get; set; } = Guid.NewGuid();
    public CareerKind Kind { get; set; }

    /// <summary>The driver a Factory Seat career races as; an LMU career keeps its driver inside the career.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Guid? DriverId { get; set; }
    public string Name { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset LastPlayedAt { get; set; }

    /// <summary>The player's driver name in LMU; informational, since matching goes by car.</summary>
    public string DriverName { get; set; } = "";

    /// <summary>The driver's country, as an ISO code ("US", "DE"): local sponsors come from it. Null on careers from before 1.2 until it's set.</summary>
    public string? Nationality { get; set; }

    /// <summary>
    /// Seasons and points only, picked when the career is made: no reputation, sponsors, offers,
    /// guest drives or interviews, and any car between seasons.
    /// </summary>
    public bool ChampionshipOnly { get; set; }

    /// <summary>
    /// A GTE Classic career: the 2023 WEC, in GTE. Privateer (Am) seats to start, factory (Pro)
    /// seats to earn; no ladder out of GTE.
    /// </summary>
    public bool GteClassic { get; set; }

    /// <summary>1.5.1: random weather, rolled for each weekend for the player to set in LMU. Off on older careers.</summary>
    public WeatherMode Weather { get; set; }

    /// <summary>1.5.1: who can call, any team in any car (open) or only the real grid's (true to life). Open on older careers.</summary>
    public Lineups Lineups { get; set; }

    public DriverRating Rating { get; set; } = DriverRating.Silver;
    public decimal Reputation { get; set; }

    /// <summary>The road to Hypercar; null on a career from before 1.3 until the player picks one (the old single ladder until then).</summary>
    public CareerPath? Path { get; set; }

    /// <summary>DLC packs the player has ticked as owned.</summary>
    public List<string> OwnedContent { get; set; } = [];

    /// <summary>
    /// 2.0: the rFactor 2 track and car folders installed, as last scanned. rF2 only installs what
    /// the player owns, so this is their rF2 content. Null when rF2 isn't installed or wasn't found.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? Rf2Content { get; set; }

    public bool OwnsRf2(string folder) => Rf2Content?.Contains(folder, StringComparer.OrdinalIgnoreCase) == true;

    /// <summary>
    /// 2.0: RaceRoom was found on this PC at the last check. It installs every car and track,
    /// owned or not, so what the player owns there is their ticks plus RaceRoom's free content.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool RaceRoom { get; set; }

    /// <summary>
    /// LMU, where guest drives are raced, isn't on this PC: no team offers guest-drive priority.
    /// Set by the host each time the career is loaded, so it follows the PC, not the save.
    /// </summary>
    [JsonIgnore]
    public bool NoLmu { get; set; }

    public Season CurrentSeason { get; set; } = new();
    public List<Season> PastSeasons { get; set; } = [];

    /// <summary>Seats on offer for next season, once the current one has been reviewed.</summary>
    public List<TeamOffer> Offers { get; set; } = [];

    /// <summary>Teams that noticed a big result this season; their offers come at the season's end.</summary>
    public List<TeamInterest> Interest { get; set; } = [];

    /// <summary>1.5: offers made during the current season, open or answered; at most <see cref="MidSeason.MaxOffers"/>.</summary>
    public List<TeamOffer> EarlyOffers { get; set; } = [];

    /// <summary>The player's standing with each make and team they've raced for; empty on careers from before 1.3.</summary>
    public List<Loyalty> Loyalty { get; set; } = [];

    /// <summary>AI drivers the player has a rivalry with, oldest first.</summary>
    public List<Rival> Rivals { get; set; } = [];

    /// <summary>Mail from the team, the engineer and the paddock, oldest first.</summary>
    public List<InboxMessage> Inbox { get; set; } = [];

    /// <summary>False on a career from before the inbox, until its first open writes its starting mail.</summary>
    public bool InboxStarted { get; set; }

    /// <summary>Achievements earned, in the order they were.</summary>
    public List<EarnedAchievement> Achievements { get; set; } = [];

    /// <summary>False on a career from before achievements, until its first check backfills them.</summary>
    public bool AchievementsStarted { get; set; }

    /// <summary>New Game+: the raised floor and head starts. Null on a normal career.</summary>
    public NewGamePlusState? NewGamePlus { get; set; }

    /// <summary>When the career retired into the Hall of Fame: it races no more.</summary>
    public DateTimeOffset? RetiredAt { get; set; }

    /// <summary>1.5: retired from the last-resort offers without a Hall of Fame place ("Retired, no seat").</summary>
    public bool RetiredNoSeat { get; set; }

    /// <summary>New Game+ and still on the floor (not turned normal by flagged rounds).</summary>
    [JsonIgnore]
    public bool IsNewGamePlus => NewGamePlus is { EndedAt: null };
}
