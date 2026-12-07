using System;
using System.Collections.Generic;
using Discovery.Domain.Models;

namespace Discovery.History;

public sealed record HistoricalCard(
    string Id,
    string TitleRu,
    string TitleEn,
    int EarliestDateYear,
    int LatestDateYear,
    int InventedYear,
    int PublishedYear,
    string DatePrecision,
    string ClaimRu,
    HistoricalConfidence Confidence,
    EvidenceLevel EvidenceLevel,
    IReadOnlyList<string> SourceUrls,
    string Bibliography,
    bool KnownToAllAgents,
    IReadOnlyList<string> RelatedInstrumentIds,
    IReadOnlyList<string> RelatedExperimentCodes,
    string DistributionNotesRu);

public sealed record HistoricalEraDefinition(
    string Id,
    int CampaignYear,
    string NameRu,
    string NameEn,
    string MainConflictRu,
    string LearningGoalRu,
    string LightingThemeHex,
    string AtmosphereDescriptionRu);

public sealed class HistoricalCatalog
{
    public IReadOnlyList<HistoricalEraDefinition> Eras { get; } =
    [
        new("era_1600", 1600, "Позднее Возрождение", "Late Renaissance",
            "Движение, падение, наблюдение и измерение времени без точных часов",
            "От качественного описания к количественной зависимости",
            "#D9984A", "Тёплый свечной свет, дерево, латунь и водяная клепсидра"),
        new("era_1650", 1650, "Механическая революция", "Mechanical Revolution",
            "Воздух, давление, вакуум и точность хода часов",
            "Контроль постоянных факторов и отделение систематических ошибок",
            "#C8A97E", "Высокие окна мастерской, ртутные трубки и маятниковые стенды"),
        new("era_1750", 1750, "Электрическое столетие", "Century of Electricity",
            "Статические заряды, взаимодействие веществ и оптические среды",
            "Контролируемые сравнения и выявление эмпирических зависимостей",
            "#7CA5B8", "Стекло, янтарь, шёлк, золотые листки электроскопа и оптика"),
        new("era_1850", 1850, "Энергия и машины", "Energy and Machines",
            "Теплота, механическая работа, упругость и электрические цепи",
            "Модельные законы и границы применимости идеализации",
            "#B86B43", "Паровая и газовая лампа, гальванометры, медные катушки и калориметр"),
        new("era_1900", 1900, "Новая физика", "New Physics",
            "Свет, случайные процессы, микроскопическое движение и статистика",
            "Почему данные требуют вероятностной модели и оценки неопределённости",
            "#4B84A5", "Электрическая дуговая лампа, микроскоп, фотометр и журналы статистики")
    ];

    public IReadOnlyList<HistoricalCard> Cards { get; } =
    [
        new("hist-galileo-pendulum-1609", "Исследования маятника Галилеем", "Galileo's Pendulum Studies",
            1602, 1638, 1602, 1638, "range",
            "Галилей исследовал зависимость периода маятника от длины около 1602–1609 гг., но систематическая публикация результатов вышла лишь в 1638 г. («Беседы и математические доказательства»).",
            HistoricalConfidence.Confirmed, EvidenceLevel.Academic,
            ["https://plato.stanford.edu/archives/spr2026/entries/galileo/"],
            "Stanford Encyclopedia of Philosophy (Spring 2026 Edition), 'Galileo Galilei'.",
            false, ["water_clock_1600"], ["E01"],
            "В 1600 г. не было всеобщей публикации; локальный исследователь может заново выявить зависимость, не приписывая себе историческое первенство."),

        new("hist-galileo-inclined-plane-legend", "Наклонная плоскость и колокольчики (реконструкция)", "Galileo's Inclined Plane Reconstruction",
            1604, 1638, 1604, 1638, "approximate",
            "Согласно предупреждению Museo Galileo, не сохранилось прямых документальных подтверждений конкретной демонстрационной установки наклонной плоскости с колокольчиками — это правдоподобная историческая реконструкция.",
            HistoricalConfidence.DisputedDateOrAttribution, EvidenceLevel.Museum,
            ["https://www.museogalileo.it/en/galileo/instruments-en.html"],
            "Museo Galileo, 'Galileo's Instruments' — caveats on surviving demonstration apparatus.",
            false, ["water_clock_1600", "measuring_ruler"], ["E02"],
            "Помечается как реконструкция/спорная атрибуция; запрещено выдавать легендарную сцену за безусловно подтверждённый факт."),

        new("hist-pendulum-isochronism-caveat", "Ограничение изохронности при больших углах", "Finite-Amplitude Isochronism Caveat",
            1602, 1673, 1602, 1673, "range",
            "Строгое равенство периодов при различных амплитудах неверно: изохронность является приближением лишь для малых углов колебаний.",
            HistoricalConfidence.Confirmed, EvidenceLevel.Academic,
            ["https://galileo.library.rice.edu/sci/instruments/pendulum.html"],
            "Rice University, The Galileo Project: 'Pendulum Clock'.",
            false, ["water_clock_1600", "clock_17c_reconstruction_01"], ["E01", "E10"],
            "Ограничение должно выявляться эмпирически при увеличении θ0 до 60°."),

        new("hist-pendulum-clock-huygens-1656", "Маятниковые часы Гюйгенса", "Huygens Pendulum Clock",
            1656, 1656, 1656, 1657, "year",
            "Первая практическая модель маятниковых часов Христиана Гюйгенса относится к концу 1656 года; полная теория маятника опубликована в Horologium Oscillatorium в 1673 году.",
            HistoricalConfidence.Confirmed, EvidenceLevel.Museum,
            ["https://www.metmuseum.org/de/essays/european-clocks-in-the-seventeenth-and-eighteenth-century"],
            "The Metropolitan Museum of Art, 'European Clocks in the Seventeenth and Eighteenth Centuries'.",
            false, ["huygens_clock_1656"], ["E10"],
            "Недоступно в строгой реконструкции 1600 и 1650 гг.; доступно лишь при включении контрфактической ветви."),

        new("hist-huygens-horologium-1673", "Теория маятника в Horologium Oscillatorium (1673)", "Huygens Horologium Oscillatorium (1673)",
            1673, 1673, 1656, 1673, "year",
            "Полная математическая теория физического и циклоидального маятника опубликована Х. Гюйгенсом в 1673 году.",
            HistoricalConfidence.Confirmed, EvidenceLevel.Museum,
            ["https://www.metmuseum.org/de/essays/european-clocks-in-the-seventeenth-and-eighteenth-century"],
            "The Metropolitan Museum of Art; C. Huygens, Horologium Oscillatorium (Paris, 1673).",
            false, ["huygens_clock_1656"], ["E01", "E10"],
            "Публикация 1673 г. строго закрыта для эпох 1600 и 1650 гг."),

        new("hist-torricelli-barometer-1644", "Ртутная трубка Торричелли (1644)", "Torricelli Barometer (1644)",
            1643, 1644, 1643, 1644, "year",
            "Опыт со стеклянной трубкой и ртутью Э. Торричелли (1643–1644) продемонстрировал вес воздушного столба и гидростатическое равновесие.",
            HistoricalConfidence.Confirmed, EvidenceLevel.Academic,
            ["https://www.museogalileo.it/en/galileo/instruments-en.html"],
            "Museo Galileo archive; письмо Торричелли Риччи (1644).",
            false, ["torricelli_barometer"], ["E06", "E07", "E09"],
            "Доступен к 1650 г. в научных центрах Италии/Франции, требует учёта регионального распространения."),

        new("hist-boyle-gas-1662", "Опыты Бойля по сжатию воздуха (1660–1662)", "Boyle's Air Compression Experiments",
            1660, 1662, 1660, 1662, "range",
            "Закон обратной пропорциональности давления и объёма при постоянной температуре сформулирован Р. Бойлем (1662) с участием Р. Гука.",
            HistoricalConfidence.Confirmed, EvidenceLevel.Secondary,
            ["https://plato.stanford.edu/entries/science-theory-observation/"],
            "R. Boyle, New Experiments Physico-Mechanical (1660/1662).",
            false, ["torricelli_barometer"], ["E09"],
            "В 1650 г. закон Бойля ещё не опубликован; агент может получить эмпирическую гипотезу p∝1/V."),

        new("hist-electroscope-1750", "Ранние электроскопы середины XVIII века", "Mid-18th-Century Electroscopes",
            1745, 1787, 1745, 1748, "range",
            "Индикаторы статического заряда использовались с середины XVIII в.; золотолистный электроскоп Беннета усовершенствован к 1787 г.",
            HistoricalConfidence.PlausibleReconstruction, EvidenceLevel.Reconstruction,
            ["https://www.museogalileo.it/en/galileo/instruments-en.html"],
            "Реконструкция электростатического индикатора XVIII в.",
            false, ["electroscope_1750"], ["E11"],
            "Для 1750 г. применяется учебный полуколичественный профиль с явной пометкой реконструкции."),

        new("hist-coulomb-torsion-1785", "Крутильные весы Кулона (1777–1785)", "Coulomb Torsion Balance (1785)",
            1777, 1785, 1777, 1785, "range",
            "Количественные измерения закона обратных квадратов на крутильных весах опубликованы Ш. Кулоном в 1785 г.",
            HistoricalConfidence.Confirmed, EvidenceLevel.Secondary,
            ["https://plato.stanford.edu/entries/science-theory-observation/"],
            "C.-A. de Coulomb, Premier Mémoire sur l'électricité et le magnétisme (1785).",
            false, ["coulomb_torsion_balance"], ["E12"],
            "В кампании 1750 г. закон Кулона не публикуется как исторический факт — допускается лишь как исследовательская гипотеза/реконструкция."),

        new("hist-joule-heat-1845", "Опыты Джоуля по механическому эквиваленту тепла (1843–1850)", "Joule Mechanical Equivalent of Heat",
            1843, 1850, 1843, 1850, "range",
            "Джеймс Джоуль экспериментально связал механическую работу лопастного колеса с нагревом воды в калориметре (1843–1850).",
            HistoricalConfidence.Confirmed, EvidenceLevel.Secondary,
            ["https://www.bipm.org/en/doi/10.59161/jcgm100-2008e"],
            "J. P. Joule, On the Mechanical Equivalent of Heat (Phil. Trans. 1850).",
            false, ["calorimeter_thermometer"], ["E18", "E19"],
            "Доступно в эпоху 1850 г."),

        new("hist-brownian-1900-1905", "Броуновское движение: наблюдения vs теория (1827–1905)", "Brownian Motion History",
            1827, 1908, 1827, 1905, "range",
            "Случайное движение частиц в жидкости наблюдалось Р. Броуном в 1827 г., но количественная диффузионная теория Эйнштейна и Смолуховского появилась лишь в 1905–1906 гг.",
            HistoricalConfidence.Confirmed, EvidenceLevel.Academic,
            ["https://plato.stanford.edu/entries/science-theory-observation/"],
            "A. Einstein (1905), M. Smoluchowski (1906), J. Perrin (1908).",
            false, ["microscope_micrometer"], ["E20"],
            "В 1900 г. наблюдаемо как случайное смещение без готового молекулярно-кинетического вывода в знаниях эпохи."),

        new("hist-bipm-gum-uncertainty", "Выражение неопределённости измерений (BIPM GUM)", "BIPM JCGM 100:2008 GUM",
            1993, 2026, 1993, 2008, "range",
            "Стандартизованное разделение случайной (Type A) и систематической составляющих неопределённости измерения.",
            HistoricalConfidence.Confirmed, EvidenceLevel.Primary,
            ["https://www.bipm.org/en/doi/10.59161/jcgm100-2008e"],
            "BIPM JCGM 100:2008 (GUM) & 2026 guides.",
            false, ["modern_laser_chronometer"], ["E23", "E24"],
            "Внеисторический метрологический стандарт для современной аналитической панели UI.")
    ];

    public HistoricalEraDefinition GetEra(int year)
    {
        HistoricalEraDefinition best = Eras[0];
        int minDiff = int.MaxValue;
        foreach (var e in Eras)
        {
            int d = Math.Abs(e.CampaignYear - year);
            if (d < minDiff) { minDiff = d; best = e; }
        }
        return best;
    }
}
