# Дорожная карта Спринта 5 (M5 Performance, Editor Window `Navigation 2D`, CI & Release Candidate `0.1.0`) — ЗАВЕРШЁН (PASS, 120/120 тестов, v0.1.0)

Главный проектный документ: [PlatformNavigation2D_Development_Plan.md](file:///C:/Unity/Projects/NavMesh2D/NavMesh2D/docs/PlatformNavigation2D_Development_Plan.md) · Предыдущие спринты: [Спринт 1](file:///C:/Unity/Projects/NavMesh2D/NavMesh2D/docs/tasks/roadmap-sprint1.md) · [Спринт 2](file:///C:/Unity/Projects/NavMesh2D/NavMesh2D/docs/tasks/roadmap-sprint2.md) · [Спринт 3](file:///C:/Unity/Projects/NavMesh2D/NavMesh2D/docs/tasks/roadmap-sprint3.md) · [Спринт 4](file:///C:/Unity/Projects/NavMesh2D/NavMesh2D/docs/tasks/roadmap-sprint4.md).

Релизный сертификат: [ReleaseCandidate_0.1.0_Report.md](file:///C:/Unity/Projects/NavMesh2D/NavMesh2D/docs/qa/ReleaseCandidate_0.1.0_Report.md) · Бенчмарк масштабирования: [M5_Scaling_2026-12-16.md](file:///C:/Unity/Projects/NavMesh2D/NavMesh2D/Benchmarks/results/M5_Scaling_2026-12-16.md) (`120/120` тестов зелёные, `1000` агентов `p50 = 0.7329 ms/frame` с **`0 B GC/frame`**, всплеск `500` запросов `14.87 ms -> 1.17 ms` = **`12.71x`** снижение спайка, память `133.38 B/span`).

---

## Выполненные задачи Спринта 5 (`#38–#44`)

### Волна S5-P0 — Архитектура M5 и Автоматизация CI
- [x] **#38 `[architect]`** (`Done`, `73c8c8e`) — `ADR-008`: контракт zero-GC `PathRequestScheduler`, оценка Jobs/Burst по цифрам M0–M4, окно `Navigation 2D`, матрица стабильного API и Benchmark Suite (все 10 вопросов разд. 18 плана закрыты).
- [x] **#39 `[harness]`** (`Done`, `13a895f`) — GitHub Actions CI (`.github/workflows/ci.yml` + `.github/scripts/verify_package.py`).

### Волна S5-P1 — Ядро M5 (`Core.Search.PathRequestScheduler`)
- [x] **#40 `[core]`** (`Done`, `e0d8db8`) — `PathRequestScheduler` (3 приоритетные FIFO-очереди, $O(1)$ коалесценция, `0 B GC`), `GraphMemoryEstimate` / `EstimateMemoryBytes()` и версия `"0.1.0"`.

### Волна S5-P2 — Unity M5 (`NavigationSettings2D`, Scheduled Agents & `NavigationDebug2D`)
- [x] **#41 `[unity]`** (`Done`, `94a57bb`) — `NavigationSettings2D`, интеграция `PathRequestScheduler` (`Immediate` / `Scheduled`, `IsPathPending`, `0 B GC/frame`) в `NavigationWorld2D` и `NavigationAgent2D`, `NavigationDebug2D` и версия `"0.1.0"`.

### Волна S5-P3 — Главное окно редактора `Navigation 2D` и `NavigationWorld2DEditor`
- [x] **#42 `[editor]`** (`Done`, `4c0b5f6`) — Центральное окно `Navigation2DWindow` (`Window -> AI -> Navigation 2D`, 4 вкладки), `NavigationWorld2DEditor` и версия `"0.1.0"`.

### Волна S5-P4 — Масштабные бенчмарки `10..1000` агентов и Release Candidate QA Gate
- [x] **#43 `[qa]`** (`Done`, `d3b3331`) — Финальный QA Gate `v0.1.0` (`120/120` тестов зелёные, бенчмарк `10 / 100 / 500 / 1000` агентов, `verify_package.py` PASS и `ReleaseCandidate_0.1.0_Report.md`).

### Волна S5-P5 — Финальная упаковка релиза `v0.1.0`
- [x] **#44 `[architect]`** (`Done`) — Версия `"0.1.0"` в `package.json`, таблицы бенчмарков `M0–M5` и матрица совместимости в `README.md` / `Documentation~/`, релизный блок `[0.1.0]` в `CHANGELOG.md`.

---

## Итог основного плана разработки (`M0 → M5`)
Все 6 этапов основного плана (`M0` Research/ADR, `M1` Geometry & Static Bake, `M2` Core Pathfinding, `M3` Traversal & Runtime API + Interactive Showcase, `M4` Dynamic World, `M5` Performance, Editor UX, CI & Release `v0.1.0` — всего **44 задачи `#1–#44`**) полностью реализованы, проверены в живом Unity `6000.3.10f1` и закрыты в `Done`. Опциональный этап `M6 (NPC AI: vision/hearing/behavior)` оставлен отдельным модулем будущего развития согласно разделу 14 плана.
