# Дорожная карта Спринта 2 (M1.2 Static Bake + M2 Core Pathfinding)

Главный проектный документ: [PlatformNavigation2D_Development_Plan.md](file:///C:/Unity/Projects/NavMesh2D/NavMesh2D/docs/PlatformNavigation2D_Development_Plan.md) · Итоги Спринта 1: [roadmap-sprint1.md](file:///C:/Unity/Projects/NavMesh2D/NavMesh2D/docs/tasks/roadmap-sprint1.md) (`48/48` тестов, `0 B` GC/run).

## Цель Спринта 2
Завершить веху **M1 (Static Bake & все базовые 2D-коллайдеры)** и реализовать веху **M2 (SurfaceGraph CSR, AgentProfile, Clearance, Spatial Index и Zero-GC поиск пути A*)** с полной проверкой оптимальности через эталонный Dijkstra-оракул и визуализацией проходимости в редакторе.

---

## Очередь задач Спринта 2 (`#15–#23`)

### Волна S2-P0 — Архитектурные контракты (`architect`, без брони Unity)
- **#15 `[architect]`** — `ADR-004`: формат сериализации Static Bake (`Core.Serialization` + `NavigationBakeAsset2D`), версионирование, детерминированный `BakeHash` (`IsBakeStale`), расширение геометрии M1.2 (`EdgeCollider2D`, `CompositeCollider2D` с фильтрацией `usedByComposite`, `PlatformEffector2D`) и устранение неоднозначности перегрузок `T[]` в C# 9.0.
- **#16 `[architect]`** — `ADR-005`: топология `SurfaceGraph` (CSR adjacency + Spatial Index), `AgentProfile` (под все 4 архетипа будущего демо `#13`), модель геометрического clearance вдоль сегментов и на углах, контракт zero-GC поиска пути A* (`SurfacePathfinder` + `PathQueryContext`).

### Волна S2-P1 — Завершение M1.2 (Расширенная геометрия и сериализация Bake)
- **#17 `[core]`** — Расширение `Core.Geometry` (`RawEdgeSource2D` / `OpenChain`, композитные контуры, `OneWay`, чистые перегрузки C# 9.0) и реализация `Core.Serialization` (сериализуемые структуры Bake, `FormatVersion`, `BakeHashCalculator`).
- **#18 `[unity]`** — Поддержка `EdgeCollider2D`, `CompositeCollider2D` (`Tilemap`, пропуск `usedByComposite`) и `PlatformEffector2D` в `Collider2DSourceAdapter`, реализация `NavigationBakeAsset2D`, интеграция `IsBakeStale` в `NavigationSurface2D` и сцена `Golden_06_CompositeTilemapAndOneWay.unity`.

### Волна S2-P2 — Ядро M2 (SurfaceGraph, Clearance, Spatial Index, A* и Runtime World)
- **#19 `[core]`** — `Core.Profiles` (`AgentProfile`) и `Core.Graph` (расчёт проходимости и clearance на сегментах/углах, сборка CSR `SurfaceGraph`, Spatial Index `TryFindNearestSurfacePoint`, сериализация графа).
- **#20 `[core]`** — `Core.Search`: zero-GC поиск пути A* (`SurfacePathfinder`, `PathQueryContext` с бинарной кучей, admissible heuristic, `AreaMask`/`AreaCost`, `OneWay`, статусы `Complete`/`Partial`/`Unreachable`/`Invalid`).
- **#21 `[unity]`** — `NavigationAgentType2D`, `NavigationAreaCatalog2D`, сценовый сервис `NavigationWorld2D` (`TrySamplePosition`, `TryCalculatePath`) и 4 эталонных пресета профилей под будущее демо (`GroundWalker`, `AgileJumper`, `HeavyBrute`, `WallCeilingCrawler`).

### Волна S2-P3 — Editor UX и Финальный QA Gate Спринта 2
- **#22 `[editor]`** — Custom Inspector `NavigationSurface2D` (`Bake / Clear / Validate`, `Undo/Redo`, индикация `Stale Bake`, статистика) и режимы Scene View Gizmos / `SurfaceDebugOverlay` (`Geometry`, `Walkability`, `Clearance`, `Graph`) по выбранному `NavigationAgentType2D`.
- **#23 `[qa]`** — Финальный QA Gate M1.2 + M2: эталонный **Dijkstra-оракул** оптимальности A*, property-based fuzz графа, регрессионные тесты `Golden_01..06` (вкл. отсечение `HeavyBrute` в `Golden_04_NarrowPassage` и потолочный маршрут `WallCeilingCrawler` в `Golden_03_CeilingLoop`), тесты `NavigationBakeAsset2D` и бенчмарк `M2_PathfindingBaseline` (`0 B` GC/query).

---

## Следующая веха после Спринта 2
- **Спринт 3 (M3 Traversal & Runtime API + `#13` Interactive Example Showcase):** `NavigationAgent2D`, `NavigationLink2D` (`Walk`/`Jump`/`Drop`), Traversal State Machine, адаптеры движения и полноценная интерактивная демо-сцена в `PlatformNavigation2D.Samples` с игроком и 4 разнотипными NPC.
