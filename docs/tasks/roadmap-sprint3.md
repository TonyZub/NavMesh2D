# Дорожная карта Спринта 3 (M3 Traversal & Runtime API + `#13` Interactive Example Showcase)

Главный проектный документ: [PlatformNavigation2D_Development_Plan.md](file:///C:/Unity/Projects/NavMesh2D/NavMesh2D/docs/PlatformNavigation2D_Development_Plan.md) · Итоги Спринта 2: [roadmap-sprint2.md](file:///C:/Unity/Projects/NavMesh2D/NavMesh2D/docs/tasks/roadmap-sprint2.md) (`73/73` тестов, `0 B` GC/query, `p50 = 22.6 µs`).

## Цель Спринта 3
Реализовать веху **M3 (Traversal Links, Traversal State Machine, контроллер-независимый Runtime API `NavigationAgent2D` + `IMovementAdapter2D`)** и собрать полноценный витринный блок **`#13` Interactive Example Showcase** в изолированном пространстве имён `PlatformNavigation2D.Samples` с управляемым игроком и 4 разнотипными NPC (`GroundWalker`, `AgileJumper`, `HeavyBrute`, `WallCeilingCrawler`).

---

## Очередь задач Спринта 3 (`#24–#30` + `#13`)

### Волна S3-P0 — Архитектурный контракт M3 (`architect`, без брони Unity)
- **#24 `[architect]`** — `ADR-006`: модель `OffMeshLink2D` (`Jump`/`Drop`/`Climb`/`Teleport`/`Custom`, `OneWay`/`Bidirectional`), семантические сегменты маршрута, zero-GC `TraversalStateMachine` (`Pending -> Approaching -> Executing -> Completed/Failed/Cancelled/TimedOut`), debounce-политика `SetDestination`, контракты `NavigationAgent2D`, `NavigationLink2D`, `NavigationModifier2D`, `IMovementAdapter2D` и архитектура витрины `#13`.

### Волна S3-P1 — Ядро M3 (`Core.Graph` Links & `Core.Traversal`)
- **#25 `[core]`** — `OffMeshLink2D` в `SurfaceGraph`, `Core.Serialization` и `SurfacePathfinder` (якоря, `OneWay`, `SetLinkEnabled`, `HasNonMetricEdges` для `Teleport`, `0 B` GC/query).
- **#26 `[core]`** — Модуль `Core.Traversal`: `TraversalSegment` декомпозиция пути, `SurfacePathFollower` (пол/стены/потолок), zero-GC `TraversalStateMachine` (атомарная отмена в прыжке, тайм-аут, восстановление/replan) и `RepathScheduler`.

### Волна S3-P2 — Unity Runtime API (`NavigationLink2D`, `NavigationModifier2D`, `NavigationAgent2D`)
- **#27 `[unity]`** — Компоненты `NavigationModifier2D`, `NavigationLink2D`, контракт `IMovementAdapter2D` + референсный `KinematicSurfaceAdapter2D` (работает без `Rigidbody2D`), главный компонент `NavigationAgent2D` (чистый оркестратор `Update` и `0 B GC/frame`) и сцена `Golden_07_TraversalLinksAndDrops.unity`.

### Волна S3-P3 — Interactive Example Showcase (`#13`) и M3 Editor UX (`#28`)
- **#13 `[unity]`** — **Interactive Example Showcase (`PlatformNavigation2D.Samples`)**: игровая сцена `InteractiveShowcase.unity` с контроллером игрока (`SamplePlayerController2D`), 4 разнотипными NPC (`GroundWalker`, `AgileJumper`, `HeavyBrute`, `WallCeilingCrawler`) и их лёгким демо-AI, HUD-оверлеем путей/состояний и экспортом в `Samples~/InteractiveShowcase/`.
- **#28 `[editor]`** — Custom Inspectors для `NavigationLink2D` (с `Handles` перетаскивания якорей и `Undo`) и `NavigationAgent2D` (live PlayMode диагностика) + режимы Scene View Gizmos `Links` и `Runtime` (`0 B GC` на `Repaint`).

### Волна S3-P4 — Упаковка UPM Sample, Документация и Финальный QA Gate Спринта 3
- **#29 `[architect]`** — Регистрация `Samples~/InteractiveShowcase` в `package.json` и обновление `README.md`, `Documentation~/` и `CHANGELOG.md`.
- **#30 `[qa]`** — Финальный QA Gate Спринта 3 (M3 + `#13` Showcase): расширение `DijkstraOracle` на `OffMeshLink2D`, EditMode/PlayMode тесты `TraversalStateMachine`, отмены посередине прыжка, восстановления после `Failed`, одностороннего `Drop`, замер **`0 B GC/frame` на steady-state path following** и интеграционный PlayMode-прогон `InteractiveShowcase.unity`.
