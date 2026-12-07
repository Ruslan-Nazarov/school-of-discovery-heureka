using System;
using System.Collections.Generic;
using Discovery.Domain;
using Discovery.Domain.Models;

namespace Discovery.Instruments;

public sealed class InstrumentCatalog
{
    private readonly Dictionary<string, InstrumentProfile> _profiles;

    public InstrumentCatalog()
    {
        InstrumentProfile[] list =
        [
            new("water_clock_1600", "Водяные часы (клепсидра) с пульсомером", "Water Clepsydra Timer", 1500,
                "period", "s", "s", 0.2, 120.0, 0.02, 0.015, 0.015, 0.0002, 0.025, 0.15,
                "Сличение со звёздным маятником/равным объёмом воды", 1.5, false,
                "Историческая реконструкция (Галилей ~1600): высокая случайная ошибка и небольшой сдвиг масштаба.", BiasModelKind.Drift),

            new("clock_17c_reconstruction_01", "Лабораторный хронометр XVII в. (реконструкция)", "17th-c. Reconstruction Timer", 1600,
                "period", "s", "s", 0.1, 300.0, 0.005, 0.0, 0.0, 0.0, 0.01, 0.0,
                "Проверка хода по эталонному секундному интервалу", 2.5, false,
                "Откалиброванный хронометр для сценариев E01–E03.", BiasModelKind.Additive),

            new("faulty_water_timer", "Неисправный сбитый хронометр", "Miscalibrated Drifting Timer", 1600,
                "period", "s", "s", 0.1, 300.0, 0.01, 0.18, 0.08, 0.002, 0.015, 0.25,
                "Кросс-калибровка с эталонным секундомером", 1.0, false,
                "Имеет систематический сдвиг (+0.18 с) и завышение масштаба (+8%), создаёт ложную зависимость при измерениях.", BiasModelKind.Drift),

            new("biased_5pct_timer", "Секундомер со скрытым смещением +5%", "Biased +5% Timer", 1600,
                "period", "s", "s", 0.05, 600.0, 0.001, 0.0, 0.05, 0.0, 0.004, 0.0,
                "Двухточечная калибровка по эталону частоты", 1.5, false,
                "Постоянная мультипликативная ошибка +5% не исчезает при 1000 повторениях.", BiasModelKind.Multiplicative),

            new("huygens_clock_1656", "Маятниковые часы Гюйгенса (конца 1656 г.)", "Huygens Pendulum Clock (1656)", 1656,
                "clock_drift_total", "s", "s", -500.0, 500.0, 0.002, 0.0, 0.0, 0.0, 0.004, 0.0,
                "Астрономическая сверка солнечных суток", 4.0, false,
                "Исторически подтверждены с конца 1656 г.; запрещены в строгой реконструкции 1600 и 1650 гг.", BiasModelKind.None),

            new("modern_laser_chronometer", "Современный лазерный хронометр", "Modern Laser Chronometer", 1960,
                "period", "s", "s", 0.001, 10000.0, 0.0001, 0.0, 0.0, 0.0, 0.0002, 0.0,
                "Кварцевый/атомный эталон времени", 6.0, true,
                "Современный метрологический прибор: запрещён в строгом историческом режиме.", BiasModelKind.None),

            new("measuring_ruler", "Латунная масштабная линейка", "Brass Scale Ruler", 1500,
                "extension", "m", "m", 0.001, 10.0, 0.0005, 0.0, 0.0, 0.0, 0.0004, 0.0,
                "Сравнение с эталонной мерой длины", 1.0, false,
                "Линейка с делениями 1 мм (разрешение 0.5 мм).", BiasModelKind.None),

            new("balance_scale", "Рычажные лабораторные весы с разновесами", "Analytical Balance Scale", 1450,
                "net_torque", "N*m", "N*m", -50.0, 50.0, 0.005, 0.0, 0.0, 0.0, 0.004, 0.0,
                "Тарирование нулевой точки коромысла", 1.5, false,
                "Точное измерение равновесия моментов и масс.", BiasModelKind.Additive),

            new("dynamometer_spring", "Пружинный динамометр", "Spring Dynamometer", 1678,
                "force", "N", "N", 0.0, 500.0, 0.02, 0.0, 0.005, 0.0, 0.025, 0.0,
                "Калибровка эталонной гирей 1 кг", 1.8, false,
                "Измеряет силу тяги, трения и выталкивания.", BiasModelKind.Multiplicative),

            new("torricelli_barometer", "Ртутный барометр / манометр", "Torricelli Mercury Manometer", 1644,
                "pressure", "Pa", "Pa", 500.0, 2000000.0, 50.0, 0.0, 0.002, 0.0, 80.0, 0.1,
                "Обнуление по атмосферному давлению на уровне моря", 2.0, false,
                "Барометрическая трубка и U-образный манометр (с 1644 г.).", BiasModelKind.Additive),

            new("vessel_level_gauge", "Мерная шкала уровня жидкости", "Fluid Column Scale", 1600,
                "equilibrium_height_2", "m", "m", 0.0, 5.0, 0.001, 0.0, 0.0, 0.0, 0.0015, 0.0,
                "Выверка по отвесу и уровню", 1.2, false,
                "Градуированная стеклянная трубка с миллиметровой шкалой.", BiasModelKind.None),

            new("electroscope_1750", "Золотолистный электроскоп со шкалой", "Gold-leaf Electroscope", 1750,
                "electroscope_angle_deg", "deg", "deg", 0.0, 85.0, 0.5, 0.0, 0.0, 0.0, 0.8, 0.05,
                "Заземление корпуса перед замером", 2.0, false,
                "Полуколичественный индикатор электрического заряда XVIII в.", BiasModelKind.None),

            new("coulomb_torsion_balance", "Крутильные весы для зарядов", "Torsion Balance", 1777,
                "force", "N", "N", 1e-6, 10.0, 0.0005, 0.0, 0.0, 0.0, 0.002, 0.0,
                "Калибровка угла закручивания нити", 3.5, false,
                "Чувствительные крутильные весы (исторически с 1777–1785 гг.; в 1750 только как реконструкция).", BiasModelKind.None),

            new("optical_bench_scale", "Оптическая скамья и угломер", "Optical Bench & Goniometer", 1620,
                "image_distance", "m", "m", -20.0, 20.0, 0.001, 0.0, 0.0, 0.0, 0.002, 0.0,
                "Юстировка по параллельному пучку", 2.0, false,
                "Измерение фокусных расстояний и углов преломления.", BiasModelKind.None),

            new("galvanometer_1850", "Астатический гальванометр / амперметр", "Astatic Galvanometer", 1835,
                "current", "A", "A", 0.0, 50.0, 0.001, 0.0, 0.003, 0.0, 0.0025, 0.0,
                "Проверка нуля магнитной стрелки", 2.0, false,
                "Измерение тока в ветвях электрической цепи.", BiasModelKind.Additive),

            new("calorimeter_thermometer", "Лабораторный ртутный термометр", "Precision Thermometer", 1714,
                "delta_temperature", "K", "K", -50.0, 500.0, 0.01, 0.0, 0.0, 0.0, 0.02, 0.05,
                "Проверка по точке таяния льда и кипения воды", 1.8, false,
                "Измерение температурного перепада с точностью 0.02 К.", BiasModelKind.Additive),

            new("microscope_micrometer", "Микроскоп с микрометрической сеткой", "Micrometer Microscope", 1875,
                "msd", "m^2", "m^2", 0.0, 1e-4, 1e-13, 0.0, 0.0, 0.0, 1.5e-12, 0.0,
                "Калибровка по объект-микрометру", 3.5, false,
                "Оптическое измерение смещений микрочастиц.", BiasModelKind.None),

            new("photometer_1900", "Фотометр (люксметр) со шкалой", "Bench Photometer", 1843,
                "illuminance", "lx", "lx", 0.05, 50000.0, 0.1, 0.0, 0.0, 0.0, 0.4, 0.0,
                "Выверка нулевой темноты и эталонной свечи", 2.2, false,
                "Измерение освещённости от точечного источника.", BiasModelKind.None),

            new("biased_drifting_meter", "Прибор А (точный, но со сдвигом и дрейфом)", "Instrument A (Biased/Drifting)", 1800,
                "period", "s", "s", 0.05, 100.0, 0.001, 0.14, 0.04, 0.003, 0.003, 0.1,
                "Сличение с эталоном для снятия смещения и дрейфа", 1.5, false,
                "Используется в E24 для демонстрации систематической ошибки.", BiasModelKind.Drift),

            new("noisy_unbiased_meter", "Прибор Б (без смещения, но с высоким шумом)", "Instrument B (Unbiased/Noisy)", 1800,
                "period", "s", "s", 0.05, 100.0, 0.005, 0.0, 0.0, 0.0, 0.045, 0.0,
                "Снижение случайной ошибки за счёт серии повторений", 1.5, false,
                "Используется в E24 для кросс-калибровки с Прибором А.", BiasModelKind.None),

            new("generic_lab_sensor", "Универсальный прецизионный датчик", "Precision Lab Sensor", 1900,
                "response_y", "arb", "arb", -1e6, 1e6, 0.001, 0.0, 0.0, 0.0, 0.05, 0.0,
                "Сброс базовой линии", 2.0, false,
                "Используется в E23 и универсальных измерениях.", BiasModelKind.None)
        ];

        _profiles = new Dictionary<string, InstrumentProfile>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in list) _profiles[p.Id] = p;
    }

    public IReadOnlyCollection<InstrumentProfile> All => _profiles.Values;

    public InstrumentProfile Get(string instrumentId)
    {
        if (!_profiles.TryGetValue(instrumentId, out var profile))
            throw new InstrumentOutOfRangeException($"Неизвестный прибор: '{instrumentId}'.");
        return profile;
    }

    public bool TryGet(string instrumentId, out InstrumentProfile? profile) =>
        _profiles.TryGetValue(instrumentId, out profile);
}
