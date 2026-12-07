# 10. ПРОВЕРЕННЫЕ ИСТОЧНИКИ И АРХИТЕКТУРНЫЕ РЕШЕНИЯ

Составлено 16 ноября 2026. Указанные ссылки использовать для сверки ключевых технических и исторических фактов; при создании исторической базы источники должны привязываться к **конкретным** утверждениям, не только к общему списку.

## A. Технологии
1. Godot official archive — Godot 4.7.2 stable, релиз 18.08.2026; 4.8 beta на дату проектирования: https://godotengine.org/download/archive/
2. Godot Windows Downloads — доступна `.NET` редакция Godot 4.7.2: https://godotengine.org/download/windows/
3. Godot System Requirements — для exported native project минимально Windows 10; режим Compatibility для менее мощных GPU: https://docs.godotengine.org/en/latest/about/system_requirements.html
4. Godot C#/.NET 4.7 — официальная поддержка C# desktop-сборок: https://docs.godotengine.org/en/4.7/tutorials/scripting/c_sharp/index.html
5. Godot Export for Windows / Projects: https://docs.godotengine.org/en/stable/tutorials/export/exporting_for_windows.html и https://docs.godotengine.org/en/4.7/tutorials/export/exporting_projects.html

## B. История научных приборов
6. Stanford Encyclopedia of Philosophy — Galileo Galilei, редакция весна 2026: https://plato.stanford.edu/archives/spr2026/entries/galileo/
7. Museo Galileo — инструменты и отдельно оговорённые неопределённости относительно отдельных демонстрационных установок: https://www.museogalileo.it/en/galileo/instruments-en.html
8. The Galileo Project (Rice University), pendulum clock; предупреждение об изохронизме конечной амплитуды: https://galileo.library.rice.edu/sci/instruments/pendulum.html
9. Metropolitan Museum — Huygens first clock end of 1656, theoretical publication 1673: https://www.metmuseum.org/de/essays/european-clocks-in-the-seventeenth-and-eighteenth-century

## C. Наука о данных, измерения, эпистемология
10. BIPM — JCGM 100:2008, *Guide to the expression of uncertainty in measurement*: https://www.bipm.org/en/doi/10.59161/jcgm100-2008e
11. BIPM, JCGM guides 2026, в том числе исправления/дополнения: https://www.bipm.org/en/web/guest/publications/guides
12. Stanford Encyclopedia, *Theory and Observation in Science* (обновлено в январе 2026), о теоретической обусловленности наблюдений: https://plato.stanford.edu/entries/science-theory-observation/
13. ScienceAgentBench, 2024, проверка возможностей LLM научных агентов и слабости end-to-end claims: https://arxiv.org/abs/2410.05080
14. *Large Language Model Agents for Autonomous Scientific Research*, обзор 2026, ограниченность end-to-end автономного открытия: https://www.mdpi.com/3043-0097/1/2/8

## D. Architecture Decision Records (ADR)

### ADR-001 — Godot 4.7.2 .NET вместо Electron/Tauri
**Контекст:** продукт визуально ближе к игре и экспериментальному 3D/2.5D пространству, чем к деловому desktop.  
**Решение:** Godot для сцены/интеракций, чистая библиотека C#/.NET для научного ядра.  
**Плюсы:** доступность игрового рендера, сцен, анимаций, кроссплатформенных сборок; разделённые unit tests без рендера.  
**Минусы:** научный UI требует собственных качественных контролов/графиков; упаковку .NET и сохранение SQLite нужно проверить.  
**Отложено:** если Godot не обеспечивает читаемый исследовательский UI, допускается внешний компонент только с подробным ADR без двух несогласованных систем сохранения.

### ADR-002 — Три разделённых движка вместо одного игрового симулятора
**Решение:** физическая истина, прибор и исследовательская модель независимы.  
**Причина:** renderer/game physics не отвечает за метрологическую достоверность; агенты не должны видеть скрытую истину.  
**Цена:** больше кода, но тестопригодность и честная научная механика.

### ADR-003 — Blind Scientist + LLM-assisted
**Решение:** алгоритмический исследователь как офлайн базовый режим; языковой интеллект — как дополнение, не доказательство самостоятельного первооткрытия.  
**Причина:** LLM несёт ранее изученные закономерности в весах; запрет сообщать знание в системном промпте не гарантирует его отсутствия.  
**Качество:** контрольный prospective test и полная трасса агента.

### ADR-004 — Научный результат имеет тип достоверности
`historical_fact`, `simulated_measurement`, `model_prediction`, `algorithmic_hypothesis`, `LLM_opinion`, `user_hypothesis` — раздельные метки.  
**Причина:** пользователь должен отличать данные, реконструкцию и текстовую генерацию.

### ADR-005 — Offline-first / privacy by default
**Решение:** весь научный цикл без сети, API optional, нулевой outbound трафик до согласия.  
**Причина:** контроль источников, приватность и работа без инфраструктуры.

### ADR-006 — Не выдавать «максимально качественно» за всемогущество
**Решение:** поддерживать 24 научно валидированных исследовательских сценария с явными моделями и пределами, а не обещать точную произвольную физику любой самостоятельно построенной установки.  
**Причина:** честность вычислений важнее эффектной, но неподтверждённой «универсальности».

### ADR-007 — Нативное Windows Presentation ядро + Godot 4.7.2 .NET Bridge
**Решение:** при отсутствии бинарного редактора Godot 4.7.2 на машине сборки чистое `.NET 10` научное ядро (`Discovery.*`) упаковано в нативное Windows x64 приложение `Discovery.Desktop` (WPF hardware-accelerated 2.5D/3D viewport + процедурный звук + инсталлятор `DiscoverySetup.exe`), а проект `Discovery.Godot` (сцена и C#-мост к тому же ядру) подготовлен для экспорта на машине с Godot 4.7.2. Подробнее: `docs/ADR-007-Native-Windows-Presentation-And-Godot-Bridge.md`.  
**Причина:** строгий запрет на фиктивную сдачу требует реально собранного, запускаемого и проверенного на Windows приложения вместо неподтверждённых заявлений.

## E. Перед выпуском
Проверить действительные лицензии всех third-party assets; сверить исторический каталог с привязками к индивидуальным источникам; проверить на реальном Windows 10/11 hardware. По документам источники подтверждают **базовые решения**, не качество несуществующей пока сборки.
