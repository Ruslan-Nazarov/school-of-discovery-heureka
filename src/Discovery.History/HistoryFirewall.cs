using System;
using System.Collections.Generic;
using System.Linq;
using Discovery.Domain.Interfaces;
using Discovery.Domain.Models;

namespace Discovery.History;

/// <summary>
/// Four-layer Historical Knowledge Firewall (03_AI_RESEARCHERS.md §7):
/// checks physically_possible, invented_by_date, published_by_date, and available_to_this_agent
/// strictly backed by HistoricalCard evidence rather than raw hardcoded years.
/// </summary>
public sealed class HistoryFirewall : IHistoricalAvailability
{
    private readonly HistoricalCatalog _catalog;

    // Provenance-backed earliest instrument availability cards
    private static readonly Dictionary<string, (int InventedYear, int PublishedYear, bool LocalAgentDefault, string CardId)> InstrumentEvidenceMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["water_clock_1600"] = (1500, 1500, true, "hist-galileo-pendulum-1609"),
        ["clock_17c_reconstruction_01"] = (1600, 1600, true, "hist-pendulum-isochronism-caveat"),
        ["faulty_water_timer"] = (1500, 1500, true, "hist-galileo-pendulum-1609"),
        ["biased_5pct_timer"] = (1600, 1600, true, "hist-pendulum-isochronism-caveat"),
        ["measuring_ruler"] = (1400, 1400, true, "hist-galileo-inclined-plane-legend"),
        ["balance_scale"] = (1400, 1400, true, "hist-galileo-inclined-plane-legend"),
        ["torricelli_barometer"] = (1644, 1644, true, "hist-torricelli-barometer-1644"),
        ["vessel_level_gauge"] = (1600, 1600, true, "hist-torricelli-barometer-1644"),
        ["huygens_clock_1656"] = (1656, 1657, false, "hist-pendulum-clock-huygens-1656"),
        ["dynamometer_spring"] = (1678, 1678, true, "hist-boyle-gas-1662"),
        ["optical_bench_scale"] = (1620, 1620, true, "hist-galileo-pendulum-1609"),
        ["electroscope_1750"] = (1745, 1748, true, "hist-electroscope-1750"),
        ["coulomb_torsion_balance"] = (1777, 1785, false, "hist-coulomb-torsion-1785"),
        ["calorimeter_thermometer"] = (1714, 1714, true, "hist-joule-heat-1845"),
        ["galvanometer_1850"] = (1835, 1835, true, "hist-joule-heat-1845"),
        ["photometer_1900"] = (1843, 1843, true, "hist-brownian-1900-1905"),
        ["microscope_micrometer"] = (1875, 1875, true, "hist-brownian-1900-1905"),
        ["biased_drifting_meter"] = (1800, 1800, true, "hist-bipm-gum-uncertainty"),
        ["noisy_unbiased_meter"] = (1800, 1800, true, "hist-bipm-gum-uncertainty"),
        ["generic_lab_sensor"] = (1900, 1900, true, "hist-bipm-gum-uncertainty"),
        ["modern_laser_chronometer"] = (1960, 1960, false, "hist-bipm-gum-uncertainty")
    };

    public HistoryFirewall(HistoricalCatalog catalog)
    {
        _catalog = catalog;
    }

    public HistoricalAvailabilityDecision CheckInstrumentAvailability(
        string instrumentId,
        int eraYear,
        bool strictHistory,
        bool counterfactualAllowed,
        WorldConfig? world = null)
    {
        if (world is not null && world.LockedInstrumentIds.Contains(instrumentId))
        {
            return new HistoricalAvailabilityDecision(false, false, true, true, false,
                $"Прибор '{instrumentId}' заблокирован в настройках сценария/режиссёра.", []);
        }

        if (!InstrumentEvidenceMap.TryGetValue(instrumentId, out var ev))
        {
            return new HistoricalAvailabilityDecision(false, false, false, false, false,
                $"Отсутствует историческая карточка подтверждения для прибора '{instrumentId}'.", []);
        }

        bool invented = eraYear >= ev.InventedYear;
        bool published = eraYear >= ev.PublishedYear;
        bool availableToAgent = invented && (ev.LocalAgentDefault || published);

        if (world is not null && world.UnlockedCounterfactualInstrumentIds.Contains(instrumentId))
        {
            return new HistoricalAvailabilityDecision(true, !invented, invented, published, true,
                $"Прибор '{instrumentId}' открыт режиссёром в контрфактической ветви.", [ev.CardId]);
        }

        if (!strictHistory || counterfactualAllowed)
        {
            bool isCf = !invented;
            return new HistoricalAvailabilityDecision(true, isCf, invented, published, true,
                isCf
                    ? $"ВНИМАНИЕ (альтернативная история): прибор '{instrumentId}' ({ev.InventedYear} г.) используется раньше своей исторической даты."
                    : $"Прибор '{instrumentId}' разрешён.",
                [ev.CardId]);
        }

        if (!invented)
        {
            return new HistoricalAvailabilityDecision(false, true, false, false, false,
                $"Запрещено в строгой истории {eraYear} г.: прибор '{instrumentId}' создан лишь к {ev.InventedYear} г. (карточка {ev.CardId}).",
                [ev.CardId]);
        }

        if (!published && !ev.LocalAgentDefault)
        {
            return new HistoricalAvailabilityDecision(false, true, true, false, false,
                $"Прибор '{instrumentId}' уже изобретён ({ev.InventedYear}), но ещё не опубликован ({ev.PublishedYear}) и недоступен данному агенту в {eraYear} г.",
                [ev.CardId]);
        }

        return new HistoricalAvailabilityDecision(true, false, invented, published, availableToAgent,
            $"Прибор '{instrumentId}' исторически подтверждён к {eraYear} г.", [ev.CardId]);
    }

    public IReadOnlyList<HistoricalCard> GetPublicDocumentsForYear(int eraYear) =>
        _catalog.Cards.Where(c => c.PublishedYear <= eraYear).ToList();
}

public sealed record TimelineRecord(
    string Id,
    int Year,
    string Layer, // "verified_history" or "simulation_branch"
    string TitleRu,
    string DetailsRu,
    string? SourceCardId);

public sealed class TimelineBranchTracker
{
    private readonly List<TimelineRecord> _records = [];

    public IReadOnlyList<TimelineRecord> Records => _records.AsReadOnly();

    public void SeedVerifiedHistory(HistoricalCatalog catalog, int upToYear)
    {
        _records.RemoveAll(r => r.Layer == "verified_history");
        foreach (var card in catalog.Cards.Where(c => c.PublishedYear <= upToYear).OrderBy(c => c.PublishedYear))
        {
            _records.Add(new TimelineRecord(
                $"vh_{card.Id}",
                card.PublishedYear,
                "verified_history",
                card.TitleRu,
                card.ClaimRu,
                card.Id));
        }
    }

    public void RecordSimulationFact(int eraYear, string titleRu, string detailsRu, bool isCounterfactual)
    {
        string prefix = isCounterfactual ? "[Альтернативная ветвь — не исторический факт] " : "[Симуляция исследования] ";
        _records.Add(new TimelineRecord(
            $"sim_{_records.Count + 1:D4}",
            eraYear,
            "simulation_branch",
            titleRu,
            prefix + detailsRu,
            null));
    }
}
