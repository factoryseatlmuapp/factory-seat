using LmuCareer.Core.Careers;
using LmuCareer.Core.Content;
using static LmuCareer.Core.Tests.ProgressionTests;

namespace LmuCareer.Core.Tests;

/// <summary>1.5 mid-season offers: who calls and when, deadlines, signing early, and the release clause.</summary>
public class MidSeasonTests
{
    private static readonly ContentCatalog Catalog = ContentCatalog.Default;
    private static readonly DateTimeOffset Now = new(2026, 11, 11, 20, 0, 0, TimeSpan.Zero);

    /// <summary>A random whose NextDouble always gives one value: 0 = every chance hits, 0.999 = none does.</summary>
    private sealed class Roll(double value) : Random
    {
        public override double NextDouble() => value;
    }

    private static readonly Random Always = new Roll(0);
    private static readonly Random Never = new Roll(0.999);

    private static Round Upcoming(int number) => new() { Number = number, EventName = $"Round {number}" };

    /// <summary>A 1.5 season of <paramref name="total"/> rounds with the first <paramref name="counted"/> counted at these ranks.</summary>
    private static Career Running(int counted, int total, Func<int, int> rank, int tier = 2, int seasonsLeft = 1, params Perk[] perks)
    {
        var rounds = Enumerable.Range(1, total).Select(n => n <= counted ? Counted(n, rank(n)) : Upcoming(n)).ToArray();
        var career = CareerWith(0, "GT3", rounds);
        career.CurrentSeason.ReputationRules = Progression.CurrentReputationRules;
        career.CurrentSeason.Contract = new Contract
        {
            TeamName = "Sample Racing",
            Tier = tier,
            TargetPosition = Progression.TargetFor(tier),
            SeasonsLeft = seasonsLeft,
            Perks = [.. perks],
        };
        return career;
    }

    private static Round Last(Career career) => career.CurrentSeason.Rounds.Last(r => r.State == RoundState.Completed);

    /// <summary>Counts the next upcoming round at <paramref name="rank"/>, as accepting it would (inbox included).</summary>
    private static Round CountNext(Career career, int rank, decimal weight = 1)
    {
        var rounds = career.CurrentSeason.Rounds;
        var index = rounds.FindIndex(r => r.State == RoundState.Upcoming);
        var round = Counted(rounds[index].Number, rank, weight: weight);
        rounds[index] = round;
        Inbox.AfterRace(career, round, Now);
        return round;
    }

    [Fact]
    public void Strong_form_after_round_two_brings_an_offer_from_a_tier_up_with_a_deadline()
    {
        var career = Running(2, 6, _ => 1);

        var message = MidSeason.AfterRace(career, Last(career), Catalog, null, Now, Always);

        Assert.NotNull(message);
        var offer = Assert.Single(career.EarlyOffers);
        Assert.Equal(EarlyOfferStatus.Open, offer.Early);
        Assert.Equal(1, offer.Tier);
        Assert.Equal("GT3", offer.CarClass);
        Assert.NotEqual("Sample Racing", offer.TeamName);
        Assert.Equal(4, offer.AnswerBy);          // the round after next
        Assert.Equal("Round 4", offer.AnswerByEvent);
        Assert.NotNull(offer.Budget);             // haggling is open
        Assert.Equal(offer.Id, message!.OfferId);
        Assert.Contains(career.Inbox, m => m.Kind == MessageKind.TeamOffer && m.OfferId == offer.Id);
    }

    [Fact]
    public void No_call_up_while_missing_the_current_teams_target()
    {
        // P2 is inside what the team a tier up asks for (top 3), but this team asked for the win.
        var career = Running(2, 6, _ => 2);
        career.CurrentSeason.Contract!.TargetPosition = 1;
        Assert.Null(MidSeason.AfterRace(career, Last(career), Catalog, null, Now, Always));

        career.CurrentSeason.Contract.TargetPosition = 2;
        Assert.NotNull(MidSeason.AfterRace(career, Last(career), Catalog, null, Now, Always));
    }

    [Fact]
    public void No_offer_before_round_two_on_the_last_round_or_off_form()
    {
        var early = Running(1, 6, _ => 1);
        Assert.Null(MidSeason.AfterRace(early, Last(early), Catalog, null, Now, Always));

        var last = Running(6, 6, _ => 1);
        Assert.Null(MidSeason.AfterRace(last, Last(last), Catalog, null, Now, Always));

        var slow = Running(3, 6, _ => 8);   // a front-runner wants top 3
        Assert.Null(MidSeason.AfterRace(slow, Last(slow), Catalog, null, Now, Always));
    }

    [Fact]
    public void Form_only_sometimes_calls_but_a_double_points_win_always_does()
    {
        var form = Running(2, 6, _ => 1);
        Assert.Null(MidSeason.AfterRace(form, Last(form), Catalog, null, Now, Never));

        var big = Running(2, 6, _ => 1);
        var rounds = big.CurrentSeason.Rounds;
        rounds[1] = Counted(2, 1, weight: 2);
        Assert.NotNull(MidSeason.AfterRace(big, rounds[1], Catalog, null, Now, Never));
        Assert.Contains("Le Mans", big.EarlyOffers[0].Reason);
    }

    [Fact]
    public void Seasons_before_the_new_rules_and_championship_only_careers_get_none()
    {
        var old = Running(2, 6, _ => 1);
        old.CurrentSeason.ReputationRules = 0;
        Assert.Null(MidSeason.AfterRace(old, Last(old), Catalog, null, Now, Always));

        var champ = Running(2, 6, _ => 1);
        champ.ChampionshipOnly = true;
        Assert.Null(MidSeason.AfterRace(champ, Last(champ), Catalog, null, Now, Always));
    }

    [Fact]
    public void At_most_two_a_season()
    {
        var career = Running(2, 8, _ => 1);
        MidSeason.AfterRace(career, Last(career), Catalog, null, Now, Always);
        for (var i = 0; i < 4; i++)
            MidSeason.AfterRace(career, CountNext(career, 1), Catalog, null, Now, Always);

        Assert.Equal(MidSeason.MaxOffers, career.EarlyOffers.Count);
        Assert.Equal(2, career.EarlyOffers.Select(o => o.TeamName).Distinct().Count());
    }

    [Fact]
    public void An_unanswered_offer_lapses_when_its_round_counts_with_a_line_in_the_inbox()
    {
        var career = Running(2, 6, _ => 1);
        MidSeason.AfterRace(career, Last(career), Catalog, null, Now, Always);
        var offer = career.EarlyOffers[0];

        CountNext(career, 1);
        Assert.Equal(EarlyOfferStatus.Open, offer.Early);

        CountNext(career, 1);
        Assert.Equal(EarlyOfferStatus.Lapsed, offer.Early);
        var note = Assert.Single(career.Inbox, m => m.Kind == MessageKind.OfferLapsed);
        Assert.Contains(note.Body, line => line.Text == MidSeason.LapsedLine);
        Assert.Throws<PlayerError>(() => MidSeason.Sign(career, offer.Id, Now));
    }

    [Fact]
    public void Signing_early_finishes_the_season_and_makes_that_deal_the_only_offer()
    {
        var career = Running(2, 6, _ => 1);
        MidSeason.AfterRace(career, Last(career), Catalog, null, Now, Always);
        MidSeason.AfterRace(career, CountNext(career, 1), Catalog, null, Now, Always);
        Assert.Equal(2, career.EarlyOffers.Count);
        var signed = career.EarlyOffers[0];

        MidSeason.Sign(career, signed.Id, Now);

        Assert.Equal(EarlyOfferStatus.Signed, signed.Early);
        Assert.Equal(EarlyOfferStatus.Declined, career.EarlyOffers[1].Early);
        Assert.Null(signed.Budget);
        Assert.Contains(career.Inbox, m => m.Kind == MessageKind.SignedEarly);
        // No more calls once signed.
        Assert.Null(MidSeason.AfterRace(career, CountNext(career, 1), Catalog, null, Now, Always));

        while (career.CurrentSeason.NextRound is not null) CountNext(career, 1);
        Progression.EndSeason(career, Catalog, install: null, seed: 1);

        var offer = Assert.Single(career.Offers);
        Assert.Same(signed, offer);
        Assert.False(Negotiation.CanCounter(offer));
        Assert.DoesNotContain(career.CurrentSeason.Review!.Items, i => i.Label.Contains(signed.TeamName));

        var next = Progression.StartNextSeason(career, offer.Id, [Upcoming(1)], Catalog);
        Assert.Equal(signed.TeamName, next.Contract!.TeamName);
        Assert.Empty(career.EarlyOffers);
    }

    [Fact]
    public void Turning_an_offer_down_costs_nothing_and_leaves_the_off_season_as_usual()
    {
        var career = Running(2, 6, _ => 1);
        MidSeason.AfterRace(career, Last(career), Catalog, null, Now, Always);
        var offer = career.EarlyOffers[0];

        MidSeason.Decline(career, offer.Id);
        while (career.CurrentSeason.NextRound is not null) CountNext(career, 1);
        Progression.EndSeason(career, Catalog, install: null, seed: 1);

        Assert.Equal(EarlyOfferStatus.Declined, offer.Early);
        Assert.True(career.Offers.Count > 1);
        Assert.DoesNotContain(career.Offers, o => o.Early is not null);
    }

    [Fact]
    public void Under_a_longer_contract_only_a_release_clause_lets_teams_call()
    {
        var held = Running(2, 6, _ => 1, seasonsLeft: 2);
        Assert.Null(MidSeason.AfterRace(held, Last(held), Catalog, null, Now, Always));

        var free = Running(2, 6, _ => 1, seasonsLeft: 2, perks: Perk.ReleaseClause);
        Assert.NotNull(MidSeason.AfterRace(free, Last(free), Catalog, null, Now, Always));
    }

    [Fact]
    public void A_release_clause_opens_the_off_season_to_the_class_s_other_teams()
    {
        int Moves(params Perk[] perks)
        {
            var career = Running(6, 6, _ => 2, seasonsLeft: 2, perks: perks);
            Progression.EndSeason(career, Catalog, install: null, seed: 1);
            return career.Offers.Count(o => o.Kind == OfferKind.Move);
        }

        Assert.Equal(0, Moves());
        Assert.True(Moves(Perk.ReleaseClause) > 0);
    }

    [Fact]
    public void A_mid_season_offer_can_be_talked_over_on_current_form()
    {
        var career = Running(2, 6, _ => 1);
        MidSeason.AfterRace(career, Last(career), Catalog, null, Now, Always);
        var offer = career.EarlyOffers[0];

        var outcome = Negotiation.Counter(career, offer.Id, offer.GainModifier!.Value, offer.LossModifier!.Value, offer.Perks, Catalog, null, new Roll(0.999));

        Assert.Equal(CounterOutcome.Accepted, outcome);
        Assert.True(offer.Agreed);
        Assert.Empty(career.Offers);   // no fallback seat mid-season

        MidSeason.Sign(career, offer.Id, Now);
        Assert.Equal(EarlyOfferStatus.Signed, offer.Early);
    }

    // ---------- Teams sway you (test days) ----------

    /// <summary>An offer that came with a test day, and that test's round.</summary>
    private static (Career Career, TeamOffer Offer, Round Test) Invited()
    {
        var career = Running(2, 6, _ => 1);
        MidSeason.AfterRace(career, Last(career), Catalog, null, Now, Always);
        var offer = career.EarlyOffers[0];
        var test = career.CurrentSeason.Rounds.Single(r => r.Test?.OfferId == offer.Id);
        return (career, offer, test);
    }

    private static void RunTest(Round round, bool good)
    {
        round.State = RoundState.Armed;
        round.ArmedAt = Now;
        round.Practice = new PracticeRead(1, 10, good ? 99.9 : 105, 100, "AI 1", null);
    }

    [Fact]
    public void An_offer_can_come_with_a_test_day_before_its_deadline()
    {
        var (career, offer, test) = Invited();
        var rounds = career.CurrentSeason.Rounds;
        var deadline = career.CurrentSeason.ChampionshipRounds.ElementAt(offer.AnswerBy - 1);

        Assert.True(rounds.IndexOf(test) < rounds.IndexOf(deadline));
        Assert.Equal(offer.TeamName, test.Test!.TeamName);
        Assert.Equal(0, test.PointsWeight);
        Assert.Contains(career.Inbox.Single(m => m.OfferId == offer.Id).Body, l => l.ToString().Contains("test day"));
    }

    [Fact]
    public void A_good_test_moves_the_offer_up_one_step_and_the_talks_keep_it()
    {
        var (career, offer, test) = Invited();
        var (gain, budget) = (offer.GainModifier!.Value, offer.Budget!.Value);
        RunTest(test, good: true);

        Assert.True(TestDays.Complete(career, Now).Passed);

        Assert.True(offer.Swayed);
        Assert.Equal(gain + MidSeason.SwayStep, offer.GainModifier);
        Assert.Equal(budget + MidSeason.SwayStep, offer.Budget);
        Assert.Empty(career.Interest);   // the offer moved; no end-of-season interest on top
        Assert.Equal(CounterOutcome.Accepted, Negotiation.Counter(career, offer.Id, offer.GainModifier!.Value, offer.LossModifier!.Value,
            offer.Perks, Catalog, null, new Roll(0.999)));
    }

    [Fact]
    public void A_poor_test_leaves_the_offer_as_it_was()
    {
        var (career, offer, test) = Invited();
        var gain = offer.GainModifier;
        RunTest(test, good: false);

        Assert.False(TestDays.Complete(career, Now).Passed);

        Assert.False(offer.Swayed);
        Assert.Equal(gain, offer.GainModifier);
        Assert.Equal(EarlyOfferStatus.Open, offer.Early);
    }

    [Fact]
    public void The_news_after_a_test_carries_the_offer_to_answer()
    {
        var (career, offer, test) = Invited();
        RunTest(test, good: true);
        TestDays.Complete(career, Now);
        Assert.Equal(offer.Id, career.Inbox[^1].OfferId);

        // Turned down before the test ran: nothing left to show.
        var (gone, declined, late) = Invited();
        RunTest(late, good: true);
        declined.Early = EarlyOfferStatus.Declined;
        TestDays.Complete(gone, Now);
        Assert.Null(gone.Inbox[^1].OfferId);
    }

    [Fact]
    public void An_offers_last_call_is_the_round_that_lapses_it()
    {
        var (career, offer, test) = Invited();
        var own = career.CurrentSeason.ChampionshipRounds.ToList();
        var deadline = own[offer.AnswerBy - 1];

        Assert.Empty(MidSeason.LastCall(career, test));
        Assert.Empty(MidSeason.LastCall(career, own[offer.AnswerBy - 2]));
        Assert.Equal(offer, Assert.Single(MidSeason.LastCall(career, deadline)));

        MidSeason.Decline(career, offer.Id);
        Assert.Empty(MidSeason.LastCall(career, deadline));
    }

    [Fact]
    public void At_the_gains_ceiling_a_sway_lowers_losses_then_adds_a_perk()
    {
        var offer = new TeamOffer { Tier = 2, GainModifier = 1.3m, LossModifier = 1.1m, Perks = [], Budget = 0.3m };
        MidSeason.Sway(offer);
        Assert.Equal(1.3m, offer.GainModifier);
        Assert.Equal(1.0m, offer.LossModifier);

        var full = new TeamOffer { Tier = 2, GainModifier = 1.3m, LossModifier = 1.0m, Perks = [], Budget = 0.3m };
        MidSeason.Sway(full);
        Assert.Single(full.Perks);
        Assert.Equal(0.4m, full.Budget);
    }

    [Fact]
    public void Turning_an_offer_down_or_signing_takes_its_test_day_off_the_calendar()
    {
        var (declined, offer, _) = Invited();
        MidSeason.Decline(declined, offer.Id);
        Assert.DoesNotContain(declined.CurrentSeason.Rounds, r => r.Test is not null);

        var (signed, other, _) = Invited();
        MidSeason.Sign(signed, other.Id, Now);
        Assert.DoesNotContain(signed.CurrentSeason.Rounds, r => r.Test is not null);
    }
}
