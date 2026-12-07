using System.Collections.Generic;

namespace Discovery.Content;

public enum AppLanguage { Ru, En }

public static class LocalizationService
{
    private static readonly Dictionary<string, (string Ru, string En)> Strings = new()
    {
        ["AppTitle"] = ("Школа открытий", "School of Discovery"),
        ["Subtitle"] = ("Историческая научная лаборатория и экспериментальная мастерская", "Historical Science Laboratory & Research Workshop"),
        ["NavHome"] = ("Главная / Музей", "Home / Museum"),
        ["NavCreator"] = ("Новая экспедиция", "New Expedition"),
        ["NavWorkshop"] = ("Мастерская", "Workshop"),
        ["NavApparatus"] = ("Установка", "Apparatus"),
        ["NavMeasurements"] = ("Измерения", "Measurements"),
        ["NavHypotheses"] = ("Гипотезы", "Hypotheses"),
        ["NavResearchers"] = ("ИИ-исследователи", "AI Researchers"),
        ["NavHistory"] = ("Историч. библиотека", "Historical Library"),
        ["NavAtlas"] = ("Атлас открытий", "Discovery Atlas"),
        ["NavReports"] = ("Отчёты и экспорт", "Reports & Export"),
        ["NavSettings"] = ("Настройки", "Settings"),
        ["BtnRun"] = ("Запустить", "Run"),
        ["BtnPause"] = ("Пауза", "Pause"),
        ["BtnStep"] = ("Шаг", "Step"),
        ["BtnReset"] = ("Сброс", "Reset"),
        ["BtnMeasure"] = ("Измерить", "Measure"),
        ["BtnCalibrate"] = ("Калибровать", "Calibrate"),
        ["BtnCompare"] = ("Сравнить гипотезы", "Compare Hypotheses"),
        ["BtnSave"] = ("Сохранить", "Save"),
        ["BtnExport"] = ("Экспорт", "Export"),
        ["OfflineBadge"] = ("АВТОНОМНЫЙ ОФЛАЙН-РЕЖИМ", "OFFLINE AUTONOMOUS MODE"),
        ["CounterfactualBadge"] = ("АЛЬТЕРНАТИВНАЯ ИСТОРИЧЕСКАЯ ВЕТВЬ", "COUNTERFACTUAL SIMULATION BRANCH"),
        ["LlmDisclosure"] = ("LLM_assisted: модель могла знать закон до эксперимента", "LLM_assisted: model may have pretrained knowledge")
    };

    public static string T(string key, AppLanguage lang = AppLanguage.Ru) =>
        Strings.TryGetValue(key, out var pair) ? (lang == AppLanguage.En ? pair.En : pair.Ru) : key;
}
