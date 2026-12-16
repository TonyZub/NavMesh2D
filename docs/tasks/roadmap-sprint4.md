# Дорожная карта Спринта 4 (M4 Dynamic World)

Главный проектный документ: [PlatformNavigation2D_Development_Plan.md](file:///C:/Unity/Projects/NavMesh2D/NavMesh2D/docs/PlatformNavigation2D_Development_Plan.md) · Итоги Спринта 3: [roadmap-sprint3.md](file:///C:/Unity/Projects/NavMesh2D/NavMesh2D/docs/tasks/roadmap-sprint3.md) (`94/94` тестов, `0 B` GC/frame, витрина `InteractiveShowcase` готова).

## Цель Спринта 4
Реализовать веху **M4 (Dynamic World)**: локально запечённые динамические поверхности (`NavigationIsland` / `SurfaceMobility.DynamicIsland`), перемещающиеся и отключаемые без полного ребэйка мира, динамические двери и преграды (`NavigationObstacle2D`), мульти-островной поиск пути A* и батчевую селективную инвалидацию активных маршрутов (`PathInvalidated` -> replan), а также обогатить интерактивную витрину `InteractiveShowcase.unity` живой дверью-шлюзом и подвижной платформой.

---

## Очередь задач Спринта 4 (`#31–#37`)

### Волна S4-P0 — Архитектурный контракт M4 (`architect`, без брони Unity)
- **#31 `[architect]`** — `ADR-007`: локальные острова `NavigationIsland` + `IslandTransform2D`, динамические меж-островные мосты, двери/преграды `ObstacleBlocker2D` / `NavigationObstacle2D`, мульти-островной zero-GC A* и батчевая селективная инвалидация путей.

### Волна S4-P1 — Ядро M4 (`Core` Dynamic Islands, Obstacles & Multi-Island Search)
- **#32 `[core]`** — Мульти-островной динамический мир (`NavigationIsland`, `IslandTransform2D`, динамические меж-островные мосты, `ObstacleBlocker2D`, `WorldChangeSet` / `WorldTopologyVersion`).
- **#33 `[core]`** — Мульти-островной поиск пути A* (`0 B GC/query`), локально-островное следование в `SurfacePathFollower` и селективная проверка `IsRemainingPathAffected`.

### Волна S4-P2 — Компоненты Unity M4, `Golden_08` и динамика в `InteractiveShowcase`
- **#34 `[unity]`** — `SurfaceMobility.DynamicIsland` в `NavigationSurface2D`, компонент `NavigationObstacle2D`, батчевый `FlushDynamicUpdates` в `NavigationWorld2D`, селективный реплан в `NavigationAgent2D`, сцена `Golden_08_DynamicPlatformsAndDoors.unity` и добавление шлюза-двери (`F`) + подвижной платформы в `InteractiveShowcase.unity` (с синхронизацией `Samples~/InteractiveShowcase/`).

### Волна S4-P3 — M4 Editor UX и Документация
- **#35 `[editor]`** — `NavigationObstacle2DEditor` (`Handles` редактирования бокса с `Undo`), поддержка запечки локальных `DynamicIsland` (вкл. Prefab Mode) в `NavigationSurface2DEditor` и визуализация динамических островов/препятствий/меж-островных мостов в Scene Gizmos (`0 B GC` на `Repaint`).
- **#36 `[architect]`** — Документация M4 Dynamic World (`Documentation~/`, `README.md`, `CHANGELOG.md`).

### Волна S4-P4 — Финальный QA Gate Спринта 4 (`#37`)
- **#37 `[qa]`** — Финальный QA Gate M4: композитный `DijkstraOracle` по нескольким островам, EditMode/PlayMode тесты перемещения платформы без полного Bake, открытия/закрытия двери перед бегущим агентом, разрушения/деактивации мостика, селективности `PathInvalidated`, проверка обновлённой `InteractiveShowcase.unity` и бенчмарк `M4_DynamicUpdateBaseline` (`0 B GC`).
