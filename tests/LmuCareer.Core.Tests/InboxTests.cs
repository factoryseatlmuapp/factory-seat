using System.Globalization;
using System.Text;
using LmuCareer.Core.Careers;
using LmuCareer.Core.Results;

namespace LmuCareer.Core.Tests;

public sealed class InboxTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "lmucareer-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    private static readonly DateTimeOffset Now = new(2026, 10, 16, 20, 0, 0, TimeSpan.Zero);

    /// <summary>Laps back to back from the green flag; a pit lap is given as its number.</summary>
    private static string Laps(double[] times, int[]? pits = null, double[]? energy = null, double s1 = 30)
    {
        var xml = new StringBuilder();
        var et = 100.0;
        for (var i = 0; i < times.Length; i++)
        {
            var n = i + 1;
            var pit = pits?.Contains(n) == true ? " pit=\"1\"" : "";
            var ve = energy is null ? "" : string.Create(CultureInfo.InvariantCulture, $" ve=\"{energy[i]}\"");
            xml.Append(string.Create(CultureInfo.InvariantCulture,
                $"<Lap num=\"{n}\" p=\"1\" et=\"{et}\" s1=\"{s1}\" s2=\"30\" s3=\"{times[i] - s1 - 30}\" topspeed=\"250\" fcompound=\"0,Medium\"{ve}{pit}>{times[i]}</Lap>"));
            et += times[i];
        }
        return xml.ToString();
    }

    private static Career CareerWith(ResultsXml race, int target = 6, int rounds = 3, int count = 1, Perk[]? perks = null)
    {
        var career = new Career
        {
            Name = "Inbox run",
            CreatedAt = Now,
            LastPlayedAt = Now,
            CurrentSeason = new Season
            {
                Number = 1,
                Car = new CareerCar("Lexus RCF LMGT3", "GT3", "69", "Sample Racing"),
                Contract = new Contract { TeamName = "Sample Racing", TargetPosition = target, Perks = [.. perks ?? []] },
                Rounds = Enumerable.Range(1, rounds).Select(n => new Round
                {
                    Number = n, EventName = $"Round {n} 6 Hours", TrackCourse = "Circuit de la Sarthe",
                    RaceMinutes = 30, FuelMultiplier = 3.5, TireMultiplier = 3.5,
                }).ToList(),
            },
        };
        for (var i = 0; i < count; i++)
        {
            var round = RoundFlow.Arm(career.CurrentSeason, Now.AddDays(i));
            var check = RoundMatcher.Check(race.Parse($"race{i}.xml"), Now.AddDays(i).AddHours(1), round, career.CurrentSeason.Car);
            CareerActions.AcceptArmedRound(new CareerStore(Path.Combine(Path.GetTempPath(), "lmucareer-inbox-" + Guid.NewGuid().ToString("N"))),
                career, RoundFlow.Evaluate([check]), takeDnf: false, acceptDifferences: false, Now.AddDays(i).AddHours(1));
        }
        return career;
    }

    private static ResultsXml Field(int playerPos = 1, string? playerLaps = null) => new ResultsXml()
        .Car("Sam Sample", player: true, number: "69", team: "Sample Racing", classPos: playerPos, laps: 14,
            lapsXml: playerLaps ?? Laps(Enumerable.Repeat(100.0, 14).ToArray()))
        .Car("Dan Harper", classPos: playerPos == 1 ? 2 : 1, laps: 14);

    [Fact]
    public void Stints_split_at_pit_laps_and_only_clean_laps_count()
    {
        // Lap 1 is the start, lap 7 the pit lap, lap 8 the out-lap, lap 11 a spin: none of those count.
        double[] times = [110, 100, 100, 100, 100, 100, 130, 104, 100, 100, 125, 100, 100, 100];
        var career = CareerWith(Field(playerLaps: Laps(times, pits: [7])));
        var report = DebriefReport.For(career.CurrentSeason.Rounds[0])!;

        Assert.Equal(2, report.Stints.Count);
        Assert.Equal((1, 7), (report.Stints[0].FirstLap, report.Stints[0].LastLap));
        Assert.Equal((8, 14), (report.Stints[1].FirstLap, report.Stints[1].LastLap));
        Assert.Equal(5, report.Stints[0].CleanLaps);
        Assert.Equal(5, report.Stints[1].CleanLaps);
        Assert.Equal(100, report.Stints[1].Average);
        Assert.Equal("Medium", report.Stints[0].Compound);
        Assert.Equal(1, report.Lap1Position);
    }

    [Fact]
    public void Engineer_blames_the_tires_only_when_the_tank_was_not_empty()
    {
        double[] fading = [110, 100, 100, 100, 100, 101.5, 101.5, 101.5];
        var tyres = DebriefReport.For(CareerWith(Field(playerLaps: Laps(fading))).CurrentSeason.Rounds[0])!;
        Assert.Contains(Inbox.EngineerNotes(tyres), n => n.Text.Contains("tire wear"));

        double[] energy = [0.9, 0.8, 0.7, 0.6, 0.4, 0.2, 0.1, 0.03];
        var empty = DebriefReport.For(CareerWith(Field(playerLaps: Laps(fading, energy: energy))).CurrentSeason.Rounds[0])!;
        var notes = Inbox.EngineerNotes(empty);
        Assert.Contains(notes, n => n.Text.Contains("virtual energy ran low"));
        Assert.DoesNotContain(notes, n => n.Text.Contains("tire wear"));
    }

    [Fact]
    public void Winning_the_title_in_the_last_round_makes_the_news_and_the_boss_says_so()
    {
        var mail = CareerWith(Field(), rounds: 1).Inbox;

        Assert.Contains(mail, m => m.Subject.ToString().EndsWith("is the GT3 champion"));
        Assert.Contains(mail, m => m.Body.Any(p => p.Text.StartsWith("And that makes you the champion.")));
    }

    [Fact]
    public void The_boss_says_whether_the_target_was_met_after_the_last_round()
    {
        var met = CareerWith(Field(playerPos: 2), target: 6, rounds: 1).Inbox;
        var missed = CareerWith(Field(playerPos: 2), target: 1, rounds: 1).Inbox;

        Assert.Contains(met, m => m.Body.Any(p => p.Text.EndsWith("and you delivered.")));
        Assert.Contains(missed, m => m.Body.Any(p => p.Text.EndsWith("and we didn't get it.")));
        Assert.DoesNotContain(met.Concat(missed), m => m.Subject.ToString().Contains("champion"));
    }

    [Fact]
    public void A_race_with_no_grid_never_says_it_started_p0()
    {
        var report = DebriefReport.For(CareerWith(Field(playerLaps: Laps([100, 100, 100]))).CurrentSeason.Rounds[0])! with { GridPosition = 0 };

        var first = Inbox.EngineerNotes(report)[0].ToString();

        Assert.DoesNotContain("P0", first);
        Assert.StartsWith("P1 after lap 1, finished P", first);
    }

    /// <summary>One lap's XML with its own first and third sectors (the second is 30 s).</summary>
    private static string Lap(int n, double et, double time, double s1) => string.Create(CultureInfo.InvariantCulture,
        $"<Lap num=\"{n}\" p=\"1\" et=\"{et}\" s1=\"{s1}\" s2=\"30\" s3=\"{time - s1 - 30:0.000}\" topspeed=\"250\" fcompound=\"0,Medium\">{time}</Lap>");

    [Fact]
    public void An_expert_engineer_lists_every_sector_the_ideal_lap_and_where_the_pace_went()
    {
        // Lap 3 has the best first sector, lap 4 the best lap; from lap 6 the pace fades.
        (double Time, double S1)[] laps = [(110, 40), (100.5, 30.5), (100.5, 30.0), (100.3, 30.3), (100.5, 30.5), (102, 31), (102, 31), (102, 31)];
        var et = 100.0;
        var xml = string.Concat(laps.Select((l, i) => { var lap = Lap(i + 1, et, l.Time, l.S1); et += l.Time; return lap; }));
        var race = new ResultsXml()
            .Car("Sam Sample", player: true, number: "69", team: "Sample Racing", classPos: 1, laps: 8, lapsXml: xml, best: 100.3)
            .Car("Dan Harper", classPos: 2, laps: 8, lapsXml: Laps(Enumerable.Repeat(99.8, 8).ToArray(), s1: 29.8));

        var career = CareerWith(race, perks: [Perk.ExpertEngineer]);
        var report = DebriefReport.For(career.CurrentSeason.Rounds[0])!;
        Assert.Equal(100.0, report.IdealLap);
        Assert.Equal(6, report.Stints[0].FadeFromLap);

        var expert = Inbox.EngineerNotes(report, expert: true).Select(n => n.ToString()).ToList();
        Assert.Contains("Sector by sector against the best AI: S1 +0.200, S2 ±0.000, S3 ±0.000.", expert);
        Assert.Contains("Your best sectors put together make a 1:40.000: 0.300 s still out there.", expert);
        Assert.Contains("It started going from lap 6.", expert);
        var debrief = career.Inbox.Single(m => m.Kind == MessageKind.Debrief);
        Assert.Equal("Your expert engineer", debrief.From.ToString());

        var plain = Inbox.EngineerNotes(report).Select(n => n.ToString()).ToList();
        Assert.DoesNotContain(plain, n => n.StartsWith("Sector by sector") || n.StartsWith("Your best sectors") || n.StartsWith("It started going"));
    }

    [Fact]
    public void Engineer_counts_contacts_from_a_real_hit_and_calls_a_clean_race_clean()
    {
        var bumpy = Field()
            .Event("""<Incident et="150.0">Sam Sample(1) reported contact (40.0) with another vehicle Dan Harper(2)</Incident>""")
            .Event("""<Incident et="300.0">Dan Harper(2) reported contact (900.0) with another vehicle Sam Sample(1)</Incident>""")
            .Event("""<Incident et="301.0">Sam Sample(1) reported contact (850.0) with another vehicle Dan Harper(2)</Incident>""")
            .Event("""<Incident et="600.0">Sam Sample(1) reported contact (2500.0) with another vehicle Dan Harper(2)</Incident>""");
        var notes = Inbox.EngineerNotes(DebriefReport.For(CareerWith(bumpy).CurrentSeason.Rounds[0])!).Select(n => n.ToString()).ToList();
        // The brush at 40 doesn't count, and both cars' reports at 300 s are one contact.
        Assert.Contains("2 contacts with other cars, 1 of them hard.", notes);

        var clean = Inbox.EngineerNotes(DebriefReport.For(CareerWith(Field()).CurrentSeason.Rounds[0])!).Select(n => n.ToString());
        Assert.Contains("A clean race: no penalties, no contacts, no track limits strikes.", clean);
    }

    [Fact]
    public void A_counted_race_brings_its_mail_with_the_interview_then_the_debrief_on_top()
    {
        // A first win: the press and an interview join the engineer, the team principal and the manager.
        var career = CareerWith(Field());

        Assert.Equal([MessageKind.TeamPrincipal, MessageKind.Press, MessageKind.Debrief, MessageKind.Interview],
            career.Inbox.Select(m => m.Kind));
        Assert.Equal(4, Inbox.Unread(career));
        Assert.All(career.Inbox, m => Assert.Equal((1, 1), (m.Season, m.Round)));
        Assert.Equal("Debrief: Round 1 6 Hours", career.Inbox[^2].Subject.ToString());

        // Writing a round's mail again replaces it rather than doubling up.
        Inbox.AfterRace(career, career.CurrentSeason.Rounds[0], Now);
        Assert.Equal(4, career.Inbox.Count);
    }

    [Fact]
    public void Team_principal_measures_the_result_against_the_target()
    {
        var won = CareerWith(Field()).Inbox.Single(m => m.Kind == MessageKind.TeamPrincipal).Body.Select(b => b.ToString()).ToList();
        Assert.Equal("A win. That's exactly what we signed you for.", won[0]);
        Assert.Equal("You're P1 in the championship. Our target is top 6: on course.", won[1]);
        Assert.Equal("2 rounds to go.", won[2]);

        // Two cars in the class: P2 against a target of 1 isn't enough.
        var short_ = CareerWith(Field(playerPos: 2), target: 1).Inbox.Single(m => m.Kind == MessageKind.TeamPrincipal).Body.Select(b => b.ToString()).ToList();
        Assert.Equal("A podium. That's what we want to see.", short_[0]);
        Assert.Equal("You're P2 in the championship. Our target is top 1: 1 place to find.", short_[1]);

        var last = CareerWith(Field(), rounds: 1).Inbox.Single(m => m.Kind == MessageKind.TeamPrincipal).Body.Select(b => b.ToString());
        Assert.Contains("That's the season. We'll talk at the review.", last);
    }

    [Fact]
    public void Reputation_so_far_rides_at_the_foot_of_the_debrief()
    {
        var body = CareerWith(Field()).Inbox.Single(m => m.Kind == MessageKind.Debrief).Body.Select(b => b.ToString().Replace(',', '.')).ToList();
        var review = Progression.Review(CareerWith(Field()).CurrentSeason, 0);

        var at = body.IndexOf($"Reputation this season so far: +{review.ReputationAfter - review.ReputationBefore:0.#}");
        Assert.True(at > 0);
        Assert.StartsWith("Paid at the season review.", body[at + 1]);
        Assert.Contains(body, b => b.StartsWith("1 class win: +"));
    }

    [Fact]
    public void A_career_from_before_the_inbox_opens_with_mail_once()
    {
        var career = CareerWith(Field(), count: 2);
        career.Inbox.Clear();
        career.InboxStarted = false;

        Assert.True(Inbox.Start(career, Now));
        // The last round counted, not every round: a second win, so press and an interview too.
        Assert.Equal(4, career.Inbox.Count);
        Assert.All(career.Inbox, m => Assert.Equal(2, m.Round));
        Assert.False(Inbox.Start(career, Now));

        var fresh = new Career { CurrentSeason = new Season { Number = 1, Rounds = [new Round { Number = 1 }] } };
        Assert.True(Inbox.Start(fresh, Now));
        Assert.Empty(fresh.Inbox);
        Assert.True(fresh.InboxStarted);
    }

    [Fact]
    public void Messages_are_marked_read_one_at_a_time_or_all_at_once_and_survive_a_save()
    {
        var career = CareerWith(Field());
        Inbox.MarkRead(career, career.Inbox[^1].Id);
        Assert.Equal(3, Inbox.Unread(career));
        Inbox.MarkRead(career, null);
        Assert.Equal(0, Inbox.Unread(career));

        var store = new CareerStore(_root);
        store.Save(career);
        var loaded = store.Load(career.Id).Career;
        Assert.True(loaded.InboxStarted);
        Assert.Equal(career.Inbox.Select(m => (m.Id, m.Kind, m.Read)), loaded.Inbox.Select(m => (m.Id, m.Kind, m.Read)));
        Assert.Equal(career.Inbox[^1].Body.Select(b => b.ToString()), loaded.Inbox[^1].Body.Select(b => b.ToString()));
    }
}
