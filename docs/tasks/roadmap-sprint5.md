# Дорожная карта Спринта 5 (M5 Performance, Editor Window `Navigation 2D`, CI & Release Candidate `0.1.0`)

Главный проектный документ: [PlatformNavigation2D_Development_Plan.md](file:///C:/Unity/Projects/NavMesh2D/NavMesh2D/docs/PlatformNavigation2D_Development_Plan.md) · Итоги Спринта 4: [roadmap-sprint4.md](file:///C:/Unity/Projects/NavMesh2D/NavMesh2D/docs/tasks/roadmap-sprint4.md) (`107/107` тестов, `0 B` GC).

## Цель Спринта 5 (Финальная веха основного плана `M0 → M5`)
Завершить веху **M5 (Performance & Release Polish)** и выпустить **Release Candidate `v0.1.0`**: реализовать бюджетированный zero-GC планировщик пакетных запросов `PathRequestScheduler` для масштабирования на `500–1000` агентов без пиков кадра, глобальные настройки `NavigationSettings2D` и телеметрию `NavigationDebug2D`, центральное окно редактора `Window -> AI -> Navigation 2D`, автоматизированный GitHub Actions CI, масштабные бенчмарки `10 / 100 / 500 / 1000` агентов и финальную релизную документацию `0.1.0`.

---

## Очередь задач Спринта 5 (`#38–#44`)

### Волна S5-P0 — Архитектура M5 и Автоматизация CI (параллельно, без брони Unity)
- **#38 `[architect]`** — `ADR-008`: контракт zero-GC `PathRequestScheduler`, обоснование отказа от внешних runtime-зависимостей Jobs/Burst в `0.1.0` по замерам M0–M4, спецификация `NavigationSettings2D` / `NavigationDebug2D` / окна `Navigation 2D`, матрица стабильного публичного API и эталонного Benchmark Suite (вопросы 9–10 плана).
- **#39 `[harness]`** — GitHub Actions CI конвейер (`.github/workflows/ci.yml` + `.github/scripts/verify_package.py`: аудит `package.json`, DAG `.asmdef`, шапок `CodingStandards.md`, границ слоёв, `.meta` GUID, синхронности `Samples~`, `crew check`/`crew test`/`crew scan-secrets` + условный job `unity-test-runner`).

### Волна S5-P1 — Ядро M5 (`Core.Search.PathRequestScheduler`)
- **#40 `[core]`** — Бюджетированный планировщик пакетных запросов `PathRequestScheduler` (приоритеты, $O(1)$ коалесценция повторных целей, отмена тикетов, лимит запросов/времени на батч, `0 B GC`, `SurfaceGraph.EstimateMemoryBytes()`) и версия `0.1.0` в `NavigationCoreInfo`.

### Волна S5-P2 — Unity M5 (`NavigationSettings2D`, Scheduled Agents & `NavigationDebug2D`)
- **#41 `[unity]`** — `NavigationSettings2D`, интеграция `PathRequestScheduler` (`Immediate` / `Scheduled`, `IsPathPending`) в `NavigationWorld2D` и `NavigationAgent2D` (`0 B GC/frame`), телеметрический компонент `NavigationDebug2D` и версия `0.1.0` в `Unity` / `Samples`.

### Волна S5-P3 — Главное окно редактора `Navigation 2D` и `NavigationWorld2DEditor`
- **#42 `[editor]`** — Центральное окно `Navigation2DWindow` (`Window -> AI -> Navigation 2D`: вкладки `Surfaces & Baking`, `Agent Types & Areas`, `Diagnostics`, `Debug & Telemetry`), инспектор `NavigationWorld2DEditor` и версия `0.1.0` в `NavigationEditorInfo`.

### Волна S5-P4 — Масштабные бенчмарки `10..1000` агентов и Release Candidate QA Gate
- **#43 `[qa]`** — Финальный QA Gate `v0.1.0`: тесты `PathRequestScheduler` и `Navigation2DWindow`, масштабный бенчмарк `10 / 100 / 500 / 1000` агентов (`CPU ms/frame`, всплеск `500` запросов `Immediate` vs `Scheduled`, память графа на span/node/edge, **`0 B GC/frame`**), сквозной прогон всех `Golden_01..08` + `InteractiveShowcase` + `verify_package.py` и выпуск `ReleaseCandidate_0.1.0_Report.md`.

### Волна S5-P5 — Финальная упаковка релиза `v0.1.0`
- **#44 `[architect]`** — Перевод `package.json` на версию `"0.1.0"`, публикация сводных таблиц бенчмарков `10..1000` агентов и матрицы совместимости Unity 6 в `README.md` и `Documentation~/`, финальный релизный блок `[0.1.0]` в `CHANGELOG.md`.
