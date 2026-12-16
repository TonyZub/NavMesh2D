# Дорожная карта Спринта 4 (M4 Dynamic World) — ЗАВЕРШЁН (PASS, 107/107 тестов, 0 B GC)

Главный проектный документ: [PlatformNavigation2D_Development_Plan.md](file:///C:/Unity/Projects/NavMesh2D/NavMesh2D/docs/PlatformNavigation2D_Development_Plan.md) · Итоги Спринта 3: [roadmap-sprint3.md](file:///C:/Unity/Projects/NavMesh2D/NavMesh2D/docs/tasks/roadmap-sprint3.md).

Отчёт приёмки Спринта 4: [Sprint4_Verification_Report.md](file:///C:/Unity/Projects/NavMesh2D/NavMesh2D/docs/qa/Sprint4_Verification_Report.md) · Бенчмарк динамики: [M4_Baseline_2026-12-16.md](file:///C:/Unity/Projects/NavMesh2D/NavMesh2D/Benchmarks/results/M4_Baseline_2026-12-16.md) (`IdleFlush` `p50 = 0.0000 ms`, `DoorToggle` `p50 = 0.0008 ms`, `IslandMove` `p50 = 0.0045 ms`, `MultiIslandAStar` `p50 = 0.0035 ms` — везде **`0 B GC`**).

---

## Выполненные задачи Спринта 4 (`#31–#37`)

### Волна S4-P0 — Архитектурный контракт M4
- [x] **#31 `[architect]`** (`Done`, `0663ab0`) — `ADR-007`: локальные острова `NavigationIsland` + `IslandTransform2D`, динамические меж-островные мосты, двери/преграды `ObstacleBlocker2D` / `NavigationObstacle2D`, мульти-островной zero-GC A* и батчевая селективная инвалидация путей.

### Волна S4-P1 — Ядро M4 (`Core` Dynamic Islands, Obstacles & Multi-Island Search)
- [x] **#32 `[core]`** (`Done`, `079f607`) — Мульти-островной динамический мир (`DynamicNavigationWorld`, `NavigationIsland`, `IslandTransform2D`, `DynamicBridgeBuilder`, `ObstacleBlocker2D`, `WorldChangeSet`).
- [x] **#33 `[core]`** (`Done`, `065eee6`) — Мульти-островной поиск пути A* (`0 B GC/query`), островное следование в `SurfacePathFollower` (`IIslandTransformProvider`) и селективная проверка `IsRemainingPathAffected`.

### Волна S4-P2 — Компоненты Unity M4, `Golden_08` и динамика в `InteractiveShowcase`
- [x] **#34 `[unity]`** (`Done`, `3b7bceb`, `0d7cb43`) — `SurfaceMobility.DynamicIsland` в `NavigationSurface2D`, `NavigationObstacle2D`, батчевый `FlushDynamicUpdates` в `NavigationWorld2D`, селективный реплан в `NavigationAgent2D`, сцена `Golden_08_DynamicPlatformsAndDoors.unity` и добавление двери (`F`) + подвижной платформы в `InteractiveShowcase.unity` (`Samples~/InteractiveShowcase/`).

### Волна S4-P3 — M4 Editor UX и Документация
- [x] **#35 `[editor]`** (`Done`, `39447df`) — `NavigationObstacle2DEditor` (`Handles` бокса с `Undo`), поддержка локального Bake `DynamicIsland` (вкл. Prefab Mode) в `NavigationSurface2DEditor` и рендерер динамических Gizmos `SurfaceDynamicGizmoRenderer` (`0 B GC` на `Repaint`).
- [x] **#36 `[architect]`** (`Done`, `15e6fe3`) — Документация M4 Dynamic World (`Documentation~/`, `README.md`, `CHANGELOG.md`).

### Волна S4-P4 — Финальный QA Gate Спринта 4 (`#37`)
- [x] **#37 `[qa]`** (`Done`, `206a1eb`) — Финальный QA Gate M4 (`107/107` тестов зелёные, композитный `DijkstraOracle`, регрессия 1-ULP вращения `DynamicIsland`, PlayMode-сценарии `Golden_08` и `InteractiveShowcase`, `M4_Baseline` `0 B GC`).

---

## Финальная веха основного плана — Спринт 5 (M5 Performance, Editor Window `Navigation 2D`, CI & Release Candidate `0.1.0`)
1. **`[architect]` ADR-008:** бюджетированный планировщик пакетных запросов пути (`PathRequestScheduler` с лимитом запросов/времени на кадр для 500–1000 агентов + измеренное решение по Jobs/Burst: не усложнять без доказанного узкого места при `22 µs` на запрос!), спецификация главного окна редактора `Window -> AI -> Navigation 2D` и критерии Release Candidate `0.1.0`.
2. **`[core]` + `[unity]` M5 Batched `PathRequestScheduler` & High-Agent-Count Scaling:** zero-GC очередь отложенных запросов пути с приоритетами и бюджетом на кадр в `Core.Search` + интеграция в `NavigationWorld2D` / `NavigationAgent2D` для масштабирования на 500–1000 одновременных агентов без спайков кадра, плюс глобальные настройки `NavigationSettings2D` и опциональный runtime debug-оверлей `NavigationDebug2D`.
3. **`[editor]` M5 Главное окно редактора `Navigation 2D` и завершение инспекторов:** централизованное окно `Navigation 2D` (вкладки `Surfaces / Bake All`, `Agent Types`, `Areas`, `Diagnostics & Validation`, пакетный Bake/Validate всей сцены, переход к проблемным точкам) и Custom Inspector для `NavigationWorld2D`.
4. **`[harness]` + `[architect]` CI Workflow и финальная полировка пакета `0.1.0`:** GitHub Actions workflow проверки структуры пакета/линтинга/тестов (`.github/workflows/`), матрица совместимости Unity 6, финальная ревизия `package.json` (`0.1.0`), `README.md`, `Documentation~/` и `CHANGELOG.md`.
5. **`[qa]` M5 Final Release Candidate Gate (`0.1.0`):** стресс-бенчмарки масштабирования `10 / 100 / 500 / 1000` агентов (`CPU ms/frame`, `p50/p95/p99` query latency, память на span/edge, `0 B GC/frame`), полный регрессионный прогон всех Golden Scenes `Golden_01..08` + `InteractiveShowcase` и итоговый публичный отчёт `ReleaseCandidate_0.1.0_Report.md`.
