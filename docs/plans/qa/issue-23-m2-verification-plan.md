# План верификации Sprint 2 QA Gate — Задача #23 (M1.2 + M2)

**Роль:** `qa`  
**Issue:** `#23` (`[S2-P3] Финальный QA Gate Спринта 2 (M1.2+M2)`)  
**Опорные документы:** `ADR-004`, `ADR-005`, `CodingStandards.md`, `AssemblyLayout.md`, `BenchmarkMethodology.md`  
**Ожидаемый момент старта реализации:** после `[TASK] #23` от `manager` и освобождения брони `unity` от `editor` (`#22`).

---

## 1. Тестовые файлы (зона `NavMesh2D/Packages/com.platformnavigation2d/Tests/`)

### 1.1. `Tests/EditMode/Search/` — Эталонный Dijkstra-оракул и оптимальность A\*
1. **`DijkstraOracle.cs`** (публичный helper с XML-doc):
   - Полностью независимая эталонная реализация алгоритма Дейкстры ($O(V^2)$ / простой линейный поиск минимума без эвристики и без переиспользования кода `SurfacePathfinder`/`PathQueryContext`) над `SurfaceGraph`.
   - Реализует точную топологию виртуальных узлов `virtualStart`/`virtualGoal` из `ADR-005` (включая прямое ребро при `startHit.SubspanId == goalHit.SubspanId`, `AreaMask`, `AreaCosts`, `IsEnabled`, `IsOneWay`).
   - Возвращает `DijkstraOracleResult` (`IsReachable`, `OptimalCost`, `StartProjection`, `GoalProjection`, `ExpandedNodes`).
2. **`SurfacePathfinderOracleTests.cs`**:
   - Детерминированные кейсы сверки `SurfacePathfinder` vs `DijkstraOracle`:
     - старт и цель на одном и том же `WalkableSubspan` (включая дорогой участок, когда обход через дешёвую область оптимальнее прямого пути);
     - разные множители `AreaCostTable` (дорогая область `cost = 5.0` vs обход `cost = 1.0`);
     - `OneWay`-рёбра (прохождение по направлению vs обход/недостижимость против направления);
     - `HasNonMetricEdges == true` (телепорт — A\* отключает эвристику и остаётся оптимальным vs Dijkstra);
     - недостижимые острова (`PathStatus.Unreachable`) и `AllowPartialPath == true` (`PathStatus.Partial`);
     - `InvalidStart`, `InvalidGoal`, `InvalidGraph`, `MaxExpandedNodes`;
     - property-based fuzz на фиксированном `seed = 20260501`: серия случайных графов/платформ с разными `AreaId` и случайными `AreaCostTable` (50+ запросов) — доказательство `|astar.TotalCost - dijkstra.OptimalCost| <= 1e-4f`, `astar.ExpandedNodes <= dijkstra.ExpandedNodes` (для допустимой эвристики), инвариантов валидности `Waypoints` (непрерывность, непустота, конечность, старт/финиш).

### 1.2. `Tests/EditMode/Graph/` — Инварианты CSR, Clearance, Профили и Golden Scenes M2
1. **`SurfaceGraphInvariantAssertions.cs`** (публичный helper с XML-doc):
   - Проверка инварианта #8 `ADR-002` и контрактов `ADR-005`:
     - `NodeEdgeOffsets.Length == NodeCount + 1`, монотонность, `NodeEdgeOffsets[0] == 0`, `NodeEdgeOffsets[NodeCount] == EdgeCount`;
     - `FromNodeId` всех рёбер в срезе узла `u` равен `u`, `ToNodeId ∈ [0, NodeCount)`, `BaseDistance >= 0`, `CostMultiplier >= 0`, конечность всех чисел;
     - корректность `UniformGrid2D` CSR (`CellOffsets`, `SubspanIndices` в границах `SubspanCount`);
     - сверка `SurfaceGraph.TryFindNearestSurfacePoint` (grid) с линейным brute-force перебором всех `Subspans` (гарантия отсутствия пропусков SpatialIndex).
2. **`SurfaceGraphClearanceAndProfileTests.cs`**:
   - `Golden_01_SlopeRamp.unity`:
     - `Agent_GroundWalker` (`MaxGroundSlope = 45°`): ходит по `0°/20°/45°`, не лезет на `90°`;
     - `Agent_HeavyBrute` (`MaxGroundSlope = 30°`): ходит по `0°/20°`, отсекает `45°` и `90°`.
   - `Golden_03_CeilingLoop.unity`:
     - `Agent_WallCeilingCrawler`: строит `PathStatus.Complete` маршрут от пола (`0°`) через стену (`90°`) к потолку (`180°`) как по внешнему, так и по внутреннему контуру;
     - `Agent_GroundWalker`: ограничен полом, потолок недостижим (`InvalidGoal` / `Unreachable`).
   - `Golden_04_NarrowPassage.unity`:
     - `Agent_GroundWalker` (`Height = 0.85`): находит сквозной `Complete`-путь через узкий туннель (`1.0`);
     - `Agent_HeavyBrute` (`Height = 1.80`): отсекается по clearance в узком туннеле (нижний проход разорван: `Unreachable` / `Partial` без пути сквозь туннель).
   - `Golden_02_ConcaveCave.unity`, `Golden_05_DisconnectedPlatforms.unity`, `Golden_06_CompositeTilemapAndOneWay.unity`: проверка CSR-инвариантов, `UniformGrid2D` vs brute-force и всех 4 пресетов `Assets/Settings/Navigation/Agent_*.asset`.
   - Отдельный синтетический тест `MaxStepHeight` (`TraversalKind.Step` при ступеньке `<= MaxStepHeight` и отказ при `> MaxStepHeight`).

### 1.3. `Tests/EditMode/Serialization/` — Тесты M1.2 (Extended Colliders, BakeAsset, Stale, C# 9.0)
1. **`StaticBakeAndExtendedCollidersTests.cs`**:
   - **Проверка C# 9.0 без `CS0121` (`ADR-004` разд. 3.3):** прямой вызов `ContourNormalizer.Normalize(ContourInput2D[], ...)`, `GeometryExtractor2D.Extract(RawBoxSource2D[], RawContourSource2D[], ...)` и 3-источникового `Extract(boxes, contours, edges, ...)` с массивами без `.AsSpan()`.
   - **`EdgeCollider2D`:** `BothSides` (2 противоположных span с `IsOpenEdge`), `RightSideOnly` / `LeftSideOnly` (вкл. зеркальный `scale.x < 0`), диагностика `UnsupportedEdgeRadius` при `edgeRadius > 0`.
   - **`CompositeCollider2D` (`Outlines` и `Polygons`) + `TilemapCollider2D`:** отсутствие дублирования поглощённых коллайдеров (`composite != null` / `compositeOperation != None`), отмена внутренних парных рёбер в режиме `Polygons`.
   - **`PlatformEffector2D`:** корректность `IsOneWayPlatform`, фильтрация нижней грани и торцов, `rotationalOffset`.
   - **`NavigationBakeAsset2D` & `IsBakeStale` & `FormatVersion`:**
     - round-trip сериализация через `JsonUtility` (и проверка `Golden_06_BakeAsset.asset` + 4 граф-вариантов);
     - `IsBakeStale == false` сразу после Bake и при перестановке порядка дочерних объектов / смене `SourceId`;
     - `IsBakeStale == true` после сдвига/поворота коллайдера и после изменения структурных параметров `AgentType`;
     - `BakeDataValidator.Validate` возвращает `UnsupportedVersionTooOld` / `UnsupportedVersionTooNew` / `CorruptedData` при подмене `FormatVersion` или искажении данных без исключений в runtime.
   - Валидация `Golden_06_CompositeTilemapAndOneWay.unity` (0 диагностик, `HasValidBake`, 4 запечённых варианта графа).

### 1.4. `Tests/PlayMode/` — PlayMode-тесты `NavigationWorld2D`
1. **`NavigationWorld2DPlayModeTests.cs`**:
   - Создание сцены с `NavigationSurface2D` (коллайдеры + запечённый `NavigationBakeAsset2D`) и `NavigationWorld2D`;
   - `Warmup`, `TryGetGraph`, `TrySamplePosition`, `TryCalculatePath` (`Complete`, `Unreachable`, `Partial`) в реальном PlayMode с `yield return null`;
   - Проверка `0 B` GC allocations на серии повторных `TrySamplePosition` + `TryCalculatePath` в PlayMode после `Warmup`;
   - Полная очистка всех созданных `GameObject` и `ScriptableObject` в `[TearDown]`.

### 1.5. `Tests/EditMode/Search/PathfindingBenchmarkTests.cs` — M2 Benchmark Baseline (`[Category("Benchmark")]`)
- Сценарий **`M2_PathfindingBaseline`** (фиксированный `seed = 20260002`, многоуровневый граф/сцена с 200+ узлами и несколькими областями):
  - `Warmup`: `100` запросов (прогрев `PathQueryContext`, `NavigationPathResult` и JIT);
  - `GC.Collect` + `1000` последовательных запросов `SurfacePathfinder.FindPath`;
  - Вычисление и вывод `p50`, `p95`, `p99` latency (`ms` / `µs`), `expandedNodes` (`p50`/`p95`/`max`), `totalGC` и `gcPerQuery`;
  - Жёсткий ассерт **`totalAllocatedBytes == 0L`** (**`0 B` GC/query** в steady-state).

---

## 2. Отчёты и критерии закрытия `#23`
- `Benchmarks/scenarios/M2_PathfindingBaseline.md` — спецификация сценария.
- `Benchmarks/results/M2_Baseline_2026-12-16.md` — фактические цифры из Unity `6000.3.10f1`.
- `docs/qa/Sprint2_Verification_Report.md` — сводный отчёт верификации Sprint 2 DoD (M1.2 + M2).
- Обновление `docs/qa/README.md`.
- Полный прогон в Unity 6 (`refresh_unity` -> `run_tests` EditMode + PlayMode -> `read_console` = 0 errors/warnings -> восстановление `SampleScene.unity` -> `crew release unity`).
- Сдача: `crew board comment 23` -> `crew commit 23` -> `crew board move 23 "In review"` -> `[DONE] #23` для `manager`.
