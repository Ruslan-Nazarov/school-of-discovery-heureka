using System.Linq;
using Discovery.Domain.Models;
using Discovery.History;
using Xunit;

namespace Discovery.Tests;

public sealed class HistoricalAuthenticityTests
{
    private readonly HistoricalCatalog _catalog = new();
    private readonly HistoryFirewall _firewall;

    public HistoricalAuthenticityTests()
    {
        _firewall = new HistoryFirewall(_catalog);
    }

    [Fact]
    public void HIS_01_MuseumAndAcademicCardsHaveSourcesAndConfidence()
    {
        Assert.True(_catalog.Cards.Count >= 10);
        Assert.All(_catalog.Cards, c =>
        {
            Assert.NotEmpty(c.SourceUrls);
            Assert.False(string.IsNullOrWhiteSpace(c.Bibliography));
        });
    }

    [Fact]
    public void HIS_02_HuygensClockBlockedInStrict1600And1650_AllowedAsCounterfactual()
    {
        var dec1600 = _firewall.CheckInstrumentAvailability("huygens_clock_1656", 1600, strictHistory: true, counterfactualAllowed: false);
        var dec1650 = _firewall.CheckInstrumentAvailability("huygens_clock_1656", 1650, strictHistory: true, counterfactualAllowed: false);
        var dec1660 = _firewall.CheckInstrumentAvailability("huygens_clock_1656", 1660, strictHistory: true, counterfactualAllowed: false);
        var decCf = _firewall.CheckInstrumentAvailability("huygens_clock_1656", 1600, strictHistory: false, counterfactualAllowed: true);

        Assert.False(dec1600.Allowed);
        Assert.False(dec1650.Allowed);
        Assert.True(dec1660.Allowed);
        Assert.True(decCf.Allowed);
        Assert.True(decCf.RequiresCounterfactualFlag);
    }

    [Fact]
    public void HIS_03_Horologium1673NotIn1650PublicDocuments()
    {
        var docs1650 = _firewall.GetPublicDocumentsForYear(1650);
        Assert.DoesNotContain(docs1650, c => c.Id == "hist-huygens-horologium-1673");
    }

    [Fact]
    public void HIS_04_SimulationDiscoverySeparatedFromVerifiedHistory()
    {
        var timeline = new TimelineBranchTracker();
        timeline.SeedVerifiedHistory(_catalog, 1600);
        int verifiedCount = timeline.Records.Count(r => r.Layer == "verified_history");
        timeline.RecordSimulationFact(1600, "Раннее открытие агентом", "Степенная модель 0.5", isCounterfactual: true);

        Assert.Equal(verifiedCount, timeline.Records.Count(r => r.Layer == "verified_history"));
        Assert.Contains(timeline.Records, r => r.Layer == "simulation_branch" && r.DetailsRu.Contains("Альтернативная ветвь"));
    }

    [Fact]
    public void HIS_05_InventedVsPublishedVsAvailableDistinct()
    {
        // End of 1656: invented = true, published = false (1657)
        var dec = _firewall.CheckInstrumentAvailability("huygens_clock_1656", 1656, strictHistory: true, counterfactualAllowed: false);
        Assert.True(dec.InventedByDate);
        Assert.False(dec.PublishedByDate);
        Assert.False(dec.AvailableToAgent);
    }

    [Fact]
    public void HIS_06_GalileoInclinedPlaneBellsLegendMarkedDisputedNotConfirmed()
    {
        var card = _catalog.Cards.First(c => c.Id == "hist-galileo-inclined-plane-legend");
        Assert.NotEqual(HistoricalConfidence.Confirmed, card.Confidence);
        Assert.Equal(HistoricalConfidence.DisputedDateOrAttribution, card.Confidence);
    }
}
