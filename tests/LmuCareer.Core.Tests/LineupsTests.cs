using LmuCareer.Core.Careers;
using LmuCareer.Core.Content;
using static LmuCareer.Core.Tests.ProgressionTests;

namespace LmuCareer.Core.Tests;

public class LineupsTests
{
    private static readonly ContentCatalog Catalog = ContentCatalog.Default;

    private static Career Hyper(Lineups lineups)
    {
        var career = CareerWith(0, "Hyper");
        career.Lineups = lineups;
        return career;
    }

    [Fact]
    public void Open_offers_any_car_true_to_life_only_this_years()
    {
        var porsche = Catalog.Car("Porsche_963_2023")!; // left WEC after 2025
        var genesis = Catalog.Car("Genesis_GMR001_2026")!;
        Assert.True(Progression.CanOffer(porsche, Hyper(Lineups.Open), install: null));
        Assert.False(Progression.CanOffer(porsche, Hyper(Lineups.TrueToLife), install: null));
        Assert.True(Progression.CanOffer(genesis, Hyper(Lineups.TrueToLife), install: null));
    }

    [Fact]
    public void Gte_classic_is_the_2023_grid()
    {
        var career = Hyper(Lineups.TrueToLife);
        career.GteClassic = true;
        Assert.Equal(2023, RealLineups.Year(career));
        Assert.True(Progression.CanOffer(Catalog.Car("Ferrari_488GTE_LM_2023")!, career, install: null));
    }

    [Fact]
    public void Championship_only_has_nothing_to_filter()
    {
        var career = Hyper(Lineups.TrueToLife);
        career.ChampionshipOnly = true;
        Assert.True(Progression.CanOffer(Catalog.Car("SGC_007_2023")!, career, install: null));
    }

    [Fact]
    public void A_team_with_its_own_years_only_calls_in_them()
    {
        var wtr = Catalog.Team("Cadillac WTR", "Hyper")!; // a Le Mans 2025 one-off
        Assert.True(RealLineups.TeamFits(wtr, Hyper(Lineups.Open)));
        Assert.False(RealLineups.TeamFits(wtr, Hyper(Lineups.TrueToLife)));
        Assert.DoesNotContain(RealLineups.Teams(Catalog, Hyper(Lineups.TrueToLife)), t => t.Name == "Cadillac WTR");
        // GT3: Iron Lynx's Huracán (2024 only) can't be offered in 2026; its Mercedes can.
        var gt3 = CareerWith(0, "GT3");
        gt3.Lineups = Lineups.TrueToLife;
        Assert.False(Progression.CanOffer(Catalog.Car("Lamborghini_Huracan_GT3_2024")!, gt3, install: null));
        Assert.True(Progression.CanOffer(Catalog.Car("Mercedes_AMGGT3Evo_2025")!, gt3, install: null));
    }

    [Fact]
    public void True_to_life_season_offers_only_come_from_this_years_grid()
    {
        for (var seed = 0; seed < 40; seed++)
        {
            var career = CareerWith(80, "GT3", Season(8, _ => 1));
            career.Lineups = Lineups.TrueToLife;
            Progression.EndSeason(career, Catalog, install: null, seed: seed);
            Assert.NotEmpty(career.Offers);
            foreach (var offer in career.Offers.Where(o => o.Kind != OfferKind.ReSign))
            {
                Assert.True(RealLineups.CarFits(Catalog.Car(offer.CarFolder)!, career), offer.CarFolder);
                Assert.True(RealLineups.TeamFits(Catalog.Team(offer.TeamName, offer.CarClass)!, career), offer.TeamName);
            }
        }
    }

    [Fact]
    public void Imsa_guest_drives_come_in_cars_that_ran_in_imsa()
    {
        var daytona = Catalog.Event("daytona-24")!;
        var career = Hyper(Lineups.TrueToLife);
        Assert.False(RealLineups.GuestCarFits(Catalog.Car("Ferrari_499P_2023")!, daytona, career));
        Assert.True(RealLineups.GuestCarFits(Catalog.Car("Cadillac_V-lmdh_2023")!, daytona, career));
        Assert.True(RealLineups.GuestCarFits(Catalog.Car("Ferrari_499P_2023")!, daytona, Hyper(Lineups.Open)));

        for (var seed = 0; seed < 20; seed++)
        {
            var gt3 = CareerWith(50, "GT3");
            gt3.Lineups = Lineups.TrueToLife;
            gt3.CurrentSeason.Rounds = CalendarBuilder.DefaultSeason(Catalog, "GT3", DriverRating.Silver, gt3.OwnedContent);
            GuestDrives.EnsureOffers(gt3, Catalog, install: null, seed: seed);
            foreach (var offer in gt3.CurrentSeason.GuestOffers!)
                Assert.Contains(RealLineups.Year(gt3), Catalog.Car(offer.CarFolder)!.Imsa ?? []);
        }
    }

    [Fact]
    public void Every_imsa_year_and_team_year_is_one_the_car_could_race()
    {
        foreach (var team in Catalog.Teams.Where(t => t.Years is not null))
            Assert.All(team.Years!, y => Assert.Contains(team.Cars.Count > 0 ? team.Cars.Select(Catalog.Car) : Catalog.Cars.Where(c => c.Class == team.Class), c => c!.Seasons!.Values.Any(s => s.Contains(y))));
        Assert.All(Catalog.Cars.Where(c => c.Imsa is not null), c => Assert.All(c.Imsa!, y => Assert.InRange(y, 2023, RealLineups.CurrentYear)));
    }
}
