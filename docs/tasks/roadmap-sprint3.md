# Дорожная карта Спринта 3 (M3 Traversal & Runtime API + `#13` Interactive Showcase) — ЗАВЕРШЁН (PASS, 94/94 тестов, 0 B GC/frame)

Главный проектный документ: [PlatformNavigation2D_Development_Plan.md](file:///C:/Unity/Projects/NavMesh2D/NavMesh2D/docs/PlatformNavigation2D_Development_Plan.md) · Итоги Спринта 2: [roadmap-sprint2.md](file:///C:/Unity/Projects/NavMesh2D/NavMesh2D/docs/tasks/roadmap-sprint2.md).

Отчёт приёмки Спринта 3: [Sprint3_Verification_Report.md](file:///C:/Unity/Projects/NavMesh2D/NavMesh2D/docs/qa/Sprint3_Verification_Report.md) · Бенчмарк Path Following: [M3_Baseline_2026-12-16.md](file:///C:/Unity/Projects/NavMesh2D/NavMesh2D/Benchmarks/results/M3_Baseline_2026-12-16.md) (`10` агентов: `p50 = 0.0056 ms/frame`, `100` агентов: `p50 = 0.0571 ms/frame`, **`GC = 0 B/frame`**).

---

## Выполненные задачи Спринта 3 (`#24–#30` + `#13`)

### Волна S3-P0 — Архитектурный контракт M3
- [x] **#24 `[architect]`** (`Done`, `7c3a6ad`) — `ADR-006`: `OffMeshLink2D`, `TraversalCapabilities`, zero-GC `TraversalStateMachine` / `SurfacePathFollower` / `RepathScheduler`, контракты `NavigationAgent2D` / `IMovementAdapter2D` и архитектура витрины `#13`.

### Волна S3-P1 — Ядро M3 (`Core.Graph` Links & `Core.Traversal`)
- [x] **#25 `[core]`** (`Done`, `230f5a4`) — `OffMeshLink2D`, инъекция якорей в `SurfaceGraph`, $O(1)$ `SetLinkEnabled` / `TopologyVersion` / `HasActiveNonMetricEdges`, `ParabolicJumpReachabilityValidator`, сериализация и поддержка линков в `SurfacePathfinder`.
- [x] **#26 `[core]`** (`Done`, `6c1d280`) — Модуль `Core.Traversal`: `TraversalSegmentBuffer`, токен-защищённая `TraversalStateMachine`, `SurfacePathFollower` и `RepathScheduler` (`0 B GC`).

### Волна S3-P2 — Unity Runtime API (`NavigationLink2D`, `NavigationModifier2D`, `NavigationAgent2D`)
- [x] **#27 `[unity]`** (`Done`, `b7db8e9`, `f836cbd`) — `NavigationModifier2D`, `NavigationLink2D`, `IMovementAdapter2D` + `KinematicSurfaceAdapter2D` (без `Rigidbody2D`), `NavigationAgent2D` (`0 B GC/frame`) и сцена `Golden_07_TraversalLinksAndDrops.unity`.

### Волна S3-P3 — Interactive Example Showcase (`#13`) и M3 Editor UX (`#28`)
- [x] **#13 `[unity]`** (`Done`, `36a94b8`) — **Interactive Example Showcase (`PlatformNavigation2D.Samples`)**: `InteractiveShowcase.unity`, `SamplePlayerController2D`, 4 архетипа NPC (`GroundWalker`, `AgileJumper`, `HeavyBrute`, `WallCeilingCrawler`) с демо-AI и адаптерами, HUD и экспорт в `Samples~/InteractiveShowcase/`.
- [x] **#28 `[editor]`** (`Done`, `d3ada7c`) — Custom Inspectors `NavigationLink2DEditor` (`Handles` якорей, `Undo`, Snap Preview) и `NavigationAgent2DEditor` (PlayMode Live Diagnostics) + режимы Gizmos `Links` и `Runtime` (`0 B GC` на `Repaint`).

### Волна S3-P4 — Упаковка UPM Sample, Документация и Финальный QA Gate Спринта 3
- [x] **#29 `[architect]`** (`Done`, `5ccb304`) — Регистрация `Samples~/InteractiveShowcase` в `package.json`, гайды `Documentation~/` и обновление `README.md` / `CHANGELOG.md`.
- [x] **#30 `[qa]`** (`Done`, `c65b2ae`) — Финальный QA Gate M3 + `#13` (`94/94` тестов зелёные, `DijkstraOracle` с линками, регрессия отмены в прыжке, PlayMode-прогон `InteractiveShowcase.unity` и `M3_Baseline` `0 B GC/frame`).

---

## Следующие вехи по плану разработки
- **Спринт 4 (M4 Dynamic World):** локальные графы динамических поверхностей (`NavigationIsland` + обновление `Transform` без полного ребэйка мира), динамические линки/движущиеся платформы (ожидание и стыковка), `NavigationObstacle2D` (двери/блокаторы рёбер и локальная инвалидация с версионированным репланом активных агентов).
- **Спринт 5 (M5 Performance & Release Polish):** окно редактора `Navigation 2D`, пакетный планировщик запросов `PathRequestScheduler` (и Jobs/Burst при доказанном выигрыше), матрица совместимости / CI и релиз-кандидат `0.1.0`.
