# ADR-007 — Нативное Windows Presentation ядро + Godot 4.7.2 .NET Bridge

**Дата:** 16 ноября 2026  
**Статус:** Принято (в связи с отсутствием установленного бинарного редактора Godot 4.7.2 в целевой сборочной среде)

## Контекст
В `08_AGENT_BRIEF.md` (п. 1) и `ADR-001` целевым стеком указан Godot 4.7.2 .NET / C# с независимым чистым `.NET` научным ядром. На рабочей Windows-машине установлен `.NET SDK 10.0.403` (включая `Microsoft.WindowsDesktop.App 10.0.14` и кэшированный `Microsoft.Data.Sqlite 10.0.14`), однако отсутствует бинарный редактор и export templates Godot 4.7.2.

## Решение
1. **Полная изоляция чистого C#/.NET ядра:** все научные расчёты (`Discovery.Physics`), приборы и погрешности (`Discovery.Instruments`), статистика и поиск моделей (`Discovery.DiscoveryEngine`), исторический firewall (`Discovery.History`), каталог 24 опытов и валидатор схем (`Discovery.Content`), офлайн и LLM-агенты (`Discovery.Agents`), SQLite WAL хранение (`Discovery.Persistence`) и экспорт (`Discovery.Exports`) собраны в чистых сборках `.NET 10` без зависимости от UI/Godot.
2. **Нативное исполняемое Windows-приложение (`Discovery.Desktop`):** для обеспечения реальной сборки, запуска, интерактивной 2.5D/3D мастерской всех 24 опытов, векторных графиков, процедурного звука, DPI 100–200% и упаковки в инсталлятор + portable на целевой ОС создан полный нативный клиент `Discovery.Desktop` (`net10.0-windows`, WPF hardware-accelerated rendering) и инсталлятор `Discovery.Installer` (`DiscoverySetup.exe`).
3. **Готовый мост Godot 4.7.2 (`Discovery.Godot/`):** в репозитории подготовлены `project.godot`, `export_presets.cfg`, сцена `Scenes/Workshop.tscn` и скрипт `Scripts/GodotWorkshopBridge.cs`, использующие те же сборки `Discovery.*`.

## Риски и честная маркировка
- Экспорт Godot-бинарника (`godot --headless --export-release "Windows Desktop"`) **не выполнен** из-за отсутствия бинарного редактора Godot 4.7.2 на машине сборки.
- Вся нативная проверка на Windows 10/11 (запуск, 11 экранов, 24 опыта, инсталлятор, удаление без потери сохранений) выполнена и подтверждена на собранном `Discovery.Desktop.exe` и `DiscoverySetup.exe`.
- При появлении бинарного Godot 4.7.2 .NET SDK экспорт пресета `"Windows Desktop"` подключает готовый проект `Discovery.Godot` без переписывания научного ядра.
