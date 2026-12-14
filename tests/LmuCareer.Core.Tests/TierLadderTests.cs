using LmuCareer.Core.Careers;
using LmuCareer.Core.Content;

namespace LmuCareer.Core.Tests;

public sealed class TierLadderTests
{
    private static readonly TierLadder Ladder = TierLadder.Default;

    private static SeriesInfo S(string id) => Ladder.Get(id)!;

    [Fact]
    public void Every_LMU_series_names_a_class_LMU_Career_knows()
    {
        Assert.NotEmpty(Ladder.Series);
        Assert.All(Ladder.Series.Where(s => s.Sim == Sim.Lmu), s => Assert.Contains(s.CarClass, LmuLadder.Classes.Append(LmuLadder.Gte), StringComparer.OrdinalIgnoreCase));
        Assert.Equal(Ladder.Series.Count, Ladder.Series.Select(s => s.Id).Distinct().Count());
    }

    [Fact]
    public void LMU_tiers_follow_the_ladder_map()
    {
        Assert.Equal(Tier.Mid, S("lmu-elms-lmp3").Tier);
        Assert.Equal(Tier.Advanced, S("lmu-elms-lmp2").Tier);
        Assert.Equal(Tier.Advanced, S("lmu-wec-lmgt3").Tier);
        Assert.Equal(Tier.Expert, S("lmu-wec-hyper").Tier);
        Assert.Equal(Era.Historic, S("lmu-wec-gte").Era);
    }

    [Fact]
    public void Inside_a_discipline_a_seat_is_one_tier_up_at_most()
    {
        Assert.True(TierLadder.CanMove(S("lmu-elms-lmp3"), S("lmu-elms-lmp2")));
        Assert.False(TierLadder.CanMove(S("lmu-elms-lmp3"), S("lmu-wec-hyper")));
        Assert.True(TierLadder.CanMove(S("lmu-elms-lmp2"), S("lmu-wec-hyper")));
    }

    [Fact]
    public void From_another_discipline_a_seat_is_the_same_tier_or_lower()
    {
        Assert.False(TierLadder.CanMove(S("lmu-elms-lmp3"), S("lmu-wec-lmgt3")));
        Assert.True(TierLadder.CanMove(S("lmu-elms-lmp2"), S("lmu-wec-lmgt3")));
        Assert.True(TierLadder.CanMove(S("lmu-wec-hyper"), S("lmu-wec-lmgt3")));
        Assert.False(TierLadder.CanMove(S("lmu-wec-lmgt3"), S("lmu-wec-hyper")));
    }

    [Fact]
    public void With_only_LMU_playable_the_alpha_starts_at_Mid()
    {
        Assert.Equal(Tier.Mid, Ladder.StartTier(s => s.Sim == Sim.Lmu));
        Assert.Equal(Tier.Junior, new TierLadder([new SeriesInfo { Id = "frj", Sim = Sim.RaceRoom, Tier = Tier.Junior }, S("lmu-elms-lmp3")]).StartTier(_ => true));
    }

    [Fact]
    public void A_historic_series_is_never_where_a_career_starts() =>
        Assert.Equal(Tier.Mid, new TierLadder([S("lmu-wec-gte") with { Tier = Tier.Junior }, S("lmu-elms-lmp3")]).StartTier(_ => true));
}
