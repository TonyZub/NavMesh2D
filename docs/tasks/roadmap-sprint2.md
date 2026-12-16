# Дорожная карта Спринта 2 (M1.2 Static Bake + M2 Core Pathfinding) — ЗАВЕРШЁН (PASS, 73/73 тестов, 0 B GC/query)

Главный проектный документ: [PlatformNavigation2D_Development_Plan.md](file:///C:/Unity/Projects/NavMesh2D/NavMesh2D/docs/PlatformNavigation2D_Development_Plan.md) · Итоги Спринта 1: [roadmap-sprint1.md](file:///C:/Unity/Projects/NavMesh2D/NavMesh2D/docs/tasks/roadmap-sprint1.md).

Отчёт приёмки Спринта 2: [Sprint2_Verification_Report.md](file:///C:/Unity/Projects/NavMesh2D/NavMesh2D/docs/qa/Sprint2_Verification_Report.md) · Бенчмарк A*: [M2_Baseline_2026-12-16.md](file:///C:/Unity/Projects/NavMesh2D/NavMesh2D/Benchmarks/results/M2_Baseline_2026-12-16.md) (`240` узлов, `478` рёбер, `1000` запросов: `p50 = 0.0226 ms`, `p95 = 0.0501 ms`, `p99 = 0.0967 ms`, **`GC = 0 B/query`**, 100% совпадение оптимальной стоимости с `DijkstraOracle`).

---

## Выполненные задачи Спринта 2 (`#15–#23`)

### Волна S2-P0 — Архитектурные контракты
- [x] **#15 `[architect]`** (`Done`, `02e012b`) — `ADR-004`: формат Static Bake (`Core.Serialization` + `NavigationBakeAsset2D`), `BakeHash128` / `IsBakeStale`, контракты `EdgeCollider2D`, `CompositeCollider2D` (`Tilemap`) и `PlatformEffector2D`, правило перегрузок C# 9.0.
- [x] **#16 `[architect]`** (`Done`, `5fdc805`) — `ADR-005`: `AgentProfile`, интервальный clearance (`WalkableSubspan`), CSR `SurfaceGraph`, `UniformGrid2D` Spatial Index и контракт zero-GC поиска пути A*.

### Волна S2-P1 — Завершение M1.2 (Расширенная геометрия и сериализация Bake)
- [x] **#17 `[core]`** (`Done`, `a7aae50`) — `RawEdgeSource2D`, `CompositeEdgeCanceller`, точные перегрузки `T[]` без `CS0121` и модуль `Core.Serialization`.
- [x] **#18 `[unity]`** (`Done`, `69e2df0`) — `EdgeCollider2D`, `CompositeCollider2D` (`Tilemap` без `CS0618`), `PlatformEffector2D` в `Collider2DSourceAdapter`, `NavigationBakeAsset2D`, `IsBakeStale` и сцена `Golden_06_CompositeTilemapAndOneWay.unity`.

### Волна S2-P2 — Ядро M2 (SurfaceGraph, Clearance, Spatial Index, A* и Runtime World)
- [x] **#19 `[core]`** (`Done`, `a893ab5`) — `Core.Profiles` (`AgentProfile`, 4 пресета, `AreaCostTable`), `Core.Graph` (`SurfaceGraphBuilder`, CSR `SurfaceGraph`, `UniformGrid2D`) и сериализация `BakedGraphVariantData`.
- [x] **#20 `[core]`** (`Done`, `97b1087`) — `Core.Search`: zero-GC поиск пути A* (`SurfacePathfinder`, `PathQueryContext` с бинарной min-кучей и generation-сбросом).
- [x] **#21 `[unity]`** (`Done`, `1171f8a`) — `NavigationAgentType2D`, `NavigationAreaCatalog2D`, сервис `NavigationWorld2D` (`TrySamplePosition`, `TryCalculatePath`) и 4 пресета архетипов (`Agent_GroundWalker`, `Agent_AgileJumper`, `Agent_HeavyBrute`, `Agent_WallCeilingCrawler`).

### Волна S2-P3 — Editor UX и Финальный QA Gate Спринта 2
- [x] **#22 `[editor]`** (`Done`, `a4310e5`) — Custom Inspector `NavigationSurface2D` (`Bake / Clear / Validate`, `Undo/Redo`, `Stale Bake`) и 4 режима Scene View Gizmos / `SurfaceDebugOverlay` (`Geometry`, `Walkability`, `Clearance`, `Graph`).
- [x] **#23 `[qa]`** (`Done`, `7abc5ad`) — Финальный QA Gate M1.2 + M2 (`73/73` тестов зелёные, `DijkstraOracle`, `Golden_01..06` x 4 профиля, `M2_PathfindingBaseline` с `0 B` GC/query).

---

## Следующая веха в очереди — Спринт 3 (M3 Traversal & Runtime API + `#13` Interactive Example Showcase)
1. **`[architect]` ADR-006:** Off-Mesh / Traversal Links (`Walk`, `Step`, `Jump`, `Drop`, ручные и авто-кандидаты), Traversal State Machine (`Pending -> Approaching -> Executing -> Completed/Failed/Cancelled/TimedOut`), контракты `NavigationAgent2D`, `NavigationLink2D`, `IMovementAdapter2D` и debounce-политики `SetDestination`.
2. **`[core]` M3 Core Traversal & OffMesh Links:** интеграция `OffMeshLink2D` (`Jump`/`Drop`/`Custom`, one-way/bidirectional) в `SurfaceGraph` и `SurfacePathfinder`, структуры сегментов пути/действий и чистое ядро Traversal State Machine / Path Follower.
3. **`[unity]` M3 Unity Components (`NavigationAgent2D`, `NavigationLink2D`, `NavigationModifier2D` + Movement Adapter API):** публичный runtime API агента (`SetDestination`, `Stop`, `Resume`, `CancelTraversal`, `PathStatus`, `RemainingDistance`, события жизненного цикла traversal).
4. **`[unity]` `#13` Interactive Example Showcase (`PlatformNavigation2D.Samples`):** живая демо-сцена в `Assets/Samples/PlatformNavigation2D/` (и синхронизация в `Samples~/InteractiveShowcase/`) с отзывчивым контроллером игрока (`SamplePlayerController2D`), 4 разнотипными NPC (`GroundWalker`, `AgileJumper`, `HeavyBrute`, `WallCeilingCrawler`), лёгким демо-AI преследования/патруля и HUD-визуализацией путей.
5. **`[editor]` + `[qa]` M3 Editor UX & PlayMode Verification Gate:** инспекторы и Gizmos для `NavigationLink2D` и активного пути `NavigationAgent2D` + PlayMode-тесты спавна/отмены прыжка/one-way drop/работы демо-сцены и steady-state `0 B GC/frame` на path following.
