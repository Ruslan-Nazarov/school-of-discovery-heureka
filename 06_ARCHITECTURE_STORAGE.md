# 06. АРХИТЕКТУРА, ХРАНЕНИЕ, ИНТЕГРАЦИИ И БЕЗОПАСНОСТЬ

## 1. Технологический выбор
**Godot 4.7.2 .NET (Godot C#)**: наличие 2D/3D-сцен, интерактивных приборов и Windows-export, знакомая производственная игровая модель, возможность выпускать офлайн. По официальному архиву 4.7.2 — стабильный выпуск от 18.08.2026; Windows 10 указан как минимально поддерживаемая ОС для нативного проекта в документации. В качестве совместимого fallback использовать renderer Compatibility для машин без современного Vulkan. Проверить на целевом ПК, не полагаться только на справку Godot.

**.NET C# pure libraries**: physical engine, instrument model, stats, agent engine, event model, SQLite abstraction. Версию runtime выбирать с поддержкой Windows 10 и фиксировать в `global.json`/проектах; для пользователя собрать self-contained поставку при необходимости, без требований ручной установки SDK.

**SQLite**: локальное ACID-хранилище, WAL, ограничения FK, миграции и backup/restore. JSON схемы — для переносимого экспорта/импорта, не замена БД.

**Graph/UI**: Godot Control + CanvasItem, свои графики с подписанными шкалами, обработка неопределённости. Не использовать готовые рендеренные графические картинки вместо построения из данных.

**LLM adapters**: интерфейс HTTP-клиента только после явного пользовательского включения; JSON Schema validated tools. Не привязывать предметную логику к одному вендору.

## 2. Модульная схема
```text
Discovery.Desktop/             Godot presentation (UI, scenes, animation, sound)
Discovery.Domain/              entities, units, invariants, typed values, commands
Discovery.Physics/             deterministic scientific models, integrators, validation
Discovery.Instruments/         calibration, noise, measurement, uncertainty
Discovery.DiscoveryEngine/     hypotheses, model fitting, design of experiments
Discovery.Agents/              blind agents, LLM provider contracts, permissions
Discovery.History/             chronology, historical availability, source catalog
Discovery.Persistence/         SQLite, event store, migrations, backups
Discovery.Content/             JSON data import/validation, localized scenarios
Discovery.Exports/             CSV/JSON/HTML notebook reports
Discovery.Tests/               unit/integration/science/property/scenario tests
Discovery.WinPackaging/        Windows export, installer, smoke tests
```
Зависимости направлены от представления к домену, **не** наоборот. Движки не должны импортировать Godot API. Godot считывает snapshot с ограниченной частотой и интерполирует картинку.

## 3. Потоки команд и событий
```text
UI user input ──▶ Command Validator (permissions, resources, era)
                 ├──▶ Laboratory Orchestrator ──▶ PhysicalTruthEngine
                 │                                └──▶ InstrumentEngine
                 ├──▶ Scientific Notebook         └──▶ ObservationEvent
                 └──▶ AgentEngine ▶ Tool Gateway ─────────┘
                                  ▼
                          Hypothesis Registry
                                  ▼
                             Event Store
                                  ▼
                           UI/View Models
```

Команды имеют `id`, `session_id`, `correlation_id`, `actor_id`, `type`, `payload`, `expected_version`, `issued_at`; события `id`, `aggregate_id`, `schema_version`, `occurred_at`, `sim_time`, `world_version`, `payload`, `hash`. При replay сторонние LLM ответы подставляются из зафиксированного журнала, а не запрашиваются заново. Replay physics использует те же seed/version.

## 4. Схема данных (логическая)
Таблицы: `projects`, `sessions`, `eras`, `world_configs`, `instruments`, `calibrations`, `apparatus_instances`, `experiment_runs`, `observations`, `measurement_groups`, `hypotheses`, `predictions`, `evaluations`, `agents`, `agent_memories`, `tool_calls`, `historical_claims`, `sources`, `evidence_links`, `discoveries`, `events`, `snapshots`, `branches`, `schema_migrations`, `user_settings`. FK enforced; события иммутабельны, коррекции через новые события; большие массивы по файлам с SHA-256 и ссылкой в БД; backup должен содержать и те, и другие.

### Важные поля
- `project`: UUID, name, created_at, updated_at, content_version, physics_version, mode, default_seed.
- `world_config`: JSON canonical, authoritative physical constants and environmental parameters; доступ только `Physics`.
- `observation`: run, instrument, calibr_version, measured_quantity, value_SI, unit_original, uncertainty, timestamp, provenance.
- `prediction`: hypothesis_id, range, predicted_value, uncertainty, created_before_run_id, immutable_sha256.
- `source`: name, type, url/bibliography, authors, date, confidence, rights_status.
- `agent_memory`: only observations accessible under permissions, hypotheses, assistance sources; no physical truth payload.
- `event`: versioned envelope with hash, parent_seq; backups separate from append-only continuity.

## 5. DTO / версии / миграции
- JSON schemas из `schemas/`. Версия `1.0.0`, семантическое версионирование данных, документированные миграции; **не** принимать чужой JSON без проверки размера, глубины, enum, допустимых переменных и ссылок.
- Экспорты включают `manifest.json`, `experiment.json`, `observations.csv`, `provenance.json`, `README.txt` — компактный archive с контрольными суммами.
- Сохранение проектов атомарное: SQLite transaction + stable ID + fsync/atomic rename для больших артефактов. Регулярное backup и тест принудительного аварийного завершения.
- Старые сохранения автоматически мигрируют только с предварительным backup; отказ миграции не портит исходный проект.

## 6. Численная воспроизводимость
- Seeded PRNG с зафиксированным алгоритмом (например, PCG32 с явно описанным состоянием и тестовыми векторами; нельзя надеяться на реализацию `System.Random` без фиксации контракта).
- Отдельные потоки случайности для физического environment, инструмента и агентской эвристики — чтобы вызов диалога не сдвинул дальнейшие измерения.
- Фиксированная разрядность и политика float; результаты на одной сборке идентичны с допуском `epsilon`, на разных платформах проверяемы в заданной научной точности.
- Версия physical model и алгоритма PRNG входит в хэш воспроизведения; при переходе версии сравнения мигрируют явно.

## 7. Команды API (предметные)
| Команда | Вход | Выход | Ошибки |
|---|---|---|---|
| `CreateProject` | mode, era, seed | project_id, config | invalid_era |
| `PlaceInstrument` | catalog_id, position | apparatus_id | unavailable, out_of_budget |
| `ConfigureApparatus` | physical quantities | revision | invalid_dimension, unsafe_range |
| `CalibrateInstrument` | instrument_id, method, references | calibration_id, diagnostics | unsupported_reference |
| `StartExperiment` | setup_revision, plan, repeats | run_id | permission, insufficient_budget |
| `Observe` | run_id, instrument_id | observation | instrument_out_of_range |
| `ProposeHypothesis` | AST, unit/coverage, author | hypothesis_id | dimension_mismatch |
| `CommitPrediction` | hypothesis_id, test_plan | hash, prediction_id | already_seen_test_data |
| `EvaluatePrediction` | prediction_id, measured_points | evaluation | insufficient_evidence |
| `PublishDiscovery` | evidence ids, scope | discovery_id, limitations | weak_or_missing_provenance |
| `Snapshot / Fork / Replay` | project id, revision | restored state / branch | incompatible_version |

## 8. Безопасность
- Никаких обязательных сетевых соединений; опциональная внешняя LLM соединяется только с явным согласием, настройкой proxy и отображением объёма отправляемых данных.
- URL/HTML/Markdown из сценариев экранировать; не исполнять пользовательский JS/C#/shell. Переменные формул — AST с ограниченными операциями, пределом глубины/вычислений/памяти; запрет произвольного reflection.
- Защита от prompt injection в загруженном контенте; инструменты LLM имеют whitelist и лимиты, user confirmation для дорогостоящих действий.
- Нет удалённого кода или автообновлений «молча», обновления с проверкой подписи, возможность полностью офлайн.
- API secrets через OS credential APIs, логирование с маскированием, экспорт без секретов.
- Перемещение и удаление архивов ограничить папкой проекта; никакого выполнения путей из untrusted JSON без нормализации.
- Подпись сборки Windows желательна для распространения, версионный changelog и список зависимостей обязательны.

## 9. CI и сборка
`dotnet restore` → `dotnet build -c Release` → `dotnet test -c Release` → `godot --headless --path Discovery.Desktop --editor --quit` → `godot --headless --path Discovery.Desktop --export-release "Windows Desktop" ...` на Windows runner (или документированный эквивалент). Зафиксировать Godot editor/.NET/export templates и lockfile пакетов. Наряду с unit-тестами — ручная проверка full-screen, DPI, звука, смены окон и перезапуска.

## 10. Производительность
SimTime/tick — отдельный поток, state snapshots — для UI. Нагрузка агентских расчётов в background task с cancellation token; запрет обновлять Godot UI из фонового thread без dispatch. При скорости ×16 не обязательно рисовать каждый шаг, физические вычисления идут корректно; если нагрузка слишком велика, снижать частоту рендера, а не точность вычислений молча.

## 11. Версия движка и распространение
Проверить лицензии кода Godot, сторонних пакетов, аудио, 3D моделей, изображений и шрифтов до включения в установщик. Включить `THIRD_PARTY_NOTICES`. Для коммерческого использования не принимать ассеты с запретом распространения или неясной лицензией.
