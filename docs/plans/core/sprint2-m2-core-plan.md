# План реализации Спринта 2 (M2 Core): `#19` и `#20`

**Роль:** `core`  
**Контракты:** [ADR-005](../../adr/ADR-005-surface-graph-clearance-and-astar.md), [ADR-004](../../adr/ADR-004-static-bake-and-extended-colliders.md), [ADR-003](../../adr/ADR-003-agent-orientation-and-gravity.md), [CodingStandards.md](../../architecture/CodingStandards.md)  
**Зона записи:** `NavMesh2D/Packages/com.platformnavigation2d/Runtime/Core/`  
**Порядок выполнения:** строго `#19` (Profiles + Clearance + SurfaceGraph + Serialization) → `#20` (Zero-GC A* Search)

---

## Часть 1 — Задача `#19`: `Core.Profiles`, `Core.Graph` и сериализация `BakedGraphVariantData`

### 1.1. `PlatformNavigation2D.Core.Profiles` (`Runtime/Core/Profiles/`)
1. `AgentOrientationMode.cs` — `enum : byte` (`GroundOnly`, `GroundAndWalls`, `FullSurfaceWrap`, `Custom`).
2. `SurfaceAttachmentMode.cs` — `enum : byte` (`GravityBound`, `WallAdhesion`, `FullSurfaceAdhesion`).
3. `AreaCostTable.cs` — неизменяемая таблица 32 множителей (`MinAreaCostMultiplier = 0.01f`), статический синглтон `Default`, `GetCostMultiplier(byte)`, `ComputeMinCostMultiplier(int areaMask)`.
4. `AgentProfile.cs` — `readonly struct` со структурными параметрами (`Radius`, `Height`, `MaxGroundSlopeDegrees ∈ [0, 89]`, `MinWallAngleDegrees`, `MaxWallAngleDegrees`, `MinCeilingAngleDegrees`, `OrientationMode`, `AttachmentMode`, `CanWalkGround`, `CanClimbWalls`, `CanTraverseCeilings`, `MaxStepHeight`) и runtime-параметрами (`AreaMask`, `AreaCosts`), 4 эталонных пресета (`DefaultGroundWalker`, `DefaultAgileJumper`, `DefaultHeavyBrute`, `DefaultWallCeilingCrawler`), `CanStandOnSurfaceAngle` (с допуском `0.25°`), `CanUseArea`, `GetAreaCostMultiplier`, `ComputeMinAreaCostMultiplier`, `ComputeBakeProfileHash()` (128-битный детерминированный хеш **только** структурных параметров через `BakeHashCalculator`).

### 1.2. `PlatformNavigation2D.Core.Graph` (`Runtime/Core/Graph/`)
1. `TraversalKind.cs` — `enum : byte` (`Walk`, `Step`, `Jump`, `Drop`, `Climb`, `Ladder`, `RidePlatform`, `Teleport`, `Custom`).
2. `WalkableSubspan.cs` — `readonly struct` (`Id`, `SpanId`, `StartT`, `EndT`, `StartNodeId`, `EndNodeId`, `MeasuredClearance`, `AreaId`, `Flags`).
3. `SurfaceNode.cs` — `readonly struct` (`Id`, `SpanId`, `SubspanId`, `ParametricT`, `Position`, `OutwardNormal`, `AreaId`).
4. `GraphEdge.cs` — `readonly struct` (`FromNodeId`, `ToNodeId`, `SpanId`, `BaseDistance`, `CostMultiplier`, `Kind`, `CapabilityMask`, `AreaId`, `IsOneWay`, `IsEnabled`).
5. `SurfacePoint.cs` — `readonly struct` (`SpanId`, `SubspanId`, `ParametricT`, `Position`, `OutwardNormal`, `AreaId`, `Distance`).
6. `UniformGrid2D.cs` — CSR-сетка (`Bounds`, `CellSize`, `Columns`, `Rows`, `CellOffsets`, `SubspanIndices`), защита `MaxGridCells = 65536` (`MinCellSize = 0.5f`, `MaxCellSize = 16f`), zero-GC поиск расширяющимися кольцами `TryFindNearestSurfacePoint` с ранним отсечением по радиусу и детерминированным tie-break по наименьшему `SubspanId`.
7. `SurfaceGraph.cs` — плотные массивы `Spans`, `Subspans`, `Nodes`, `NodeEdgeOffsets`, `Edges`, `SpatialIndex`, метаданные (`ProfileHash`, `GravityDirection`, `WorldBounds`, `HasNonMetricEdges`), `GetNodeEdgeRange`, zero-GC `TryFindNearestSurfacePoint(queryPoint, maxDistance, areaMask | profile, out projection)`.
8. `SurfaceGraphBuilder.cs` — чистая детерминированная сборка в 3 этапа (с правилом перегрузок C# 9.0 без `CS0121`: `Build(ReadOnlySpan<DirectedSurfaceSpan>, ...)` и `BuildFromList(IReadOnlyList<DirectedSurfaceSpan>, ...)`):
   - **Этап 1:** фильтрация по `profile.CanStandOnSurfaceAngle(theta)`. Непроходимые не-`OneWay` сегменты сохраняются как блокирующие препятствия.
   - **Этап 2 (Clearance + Solid Interior Exclusion):**
     - Локальный базис `(u, v)` сегмента, `ClearanceSkinEpsilon = 0.02f`, `R_eff = max(Radius - skin, 0)`, отсечение блокирующих сегментов полосой `v ∈ [skin, Height - skin]`, слияние и вычитание запретных интервалов из `[0, L]`.
     - **Защита от перекрытия твёрдых тел с учётом отверстий:** для средней приподнятой точки интервала проверяется чётность вложенности (`count % 2 == 1`) по замкнутым не-`OneWay` контурам каждого *другого* `SourceId` — гарантирует отсечение «подземного» пола под `RightChimneyWall` (`Golden_04`), не отбрасывая платформы внутри пещер (`Golden_02`).
     - Вычисление `MeasuredClearance` (`<= 100f`), создание `WalkableSubspan`, пары `SurfaceNode` и встречных `Walk`-рёбер.
   - **Этап 3 (Углы и ступеньки):**
     - Выпуклые углы (`t1 × t2 > 0`): проверка свободного поворота вокруг вершины `C` от посторонних препятствий `O ∉ {S1, S2}` → двунаправленные `Walk`-рёбра.
     - Вогнутые углы (`t1 × t2 < 0`): проверка `dist(p1, C) <= d_pivot`, `dist(p2, C) <= d_pivot` и отсутствия пересечения перемычки `p1 -> p2` с `O ∉ {S1, S2}` → двунаправленные `Walk`-рёбра с `BaseDistance = Vector2.Distance(p1, p2)`.
     - Ступеньки (`TraversalKind.Step`, `MaxStepHeight > 0`): между наземными граничными узлами разных сегментов с `Δh ∈ (0, MaxStepHeight]` и горизонтальным зазором `<= max(0.05f, Radius + 0.05f)` (учитывает подрезку у вертикального подступенка на `R_eff`) и свободной траекторией подъёма → двунаправленные `Step`-рёбра.
   - Упаковка исходящих рёбер в канонически отсортированный CSR (`NodeEdgeOffsets`, `Edges`) и построение `UniformGrid2D`.

### 1.3. Сериализация `SurfaceGraph` (`Runtime/Core/Serialization/`)
- Расширение `BakedGraphVariantData.cs` (в рамках `BakeFormatVersion.Current == 1`) + 4 вспомогательных `[Serializable]` структуры (1 файл на тип):
  - `SerializedWalkableSubspan.cs`
  - `SerializedSurfaceNode.cs`
  - `SerializedGraphEdge.cs`
  - `SerializedUniformGrid2D.cs`
- Методы `BakedGraphVariantData.FromSurfaceGraph(string profileName, SurfaceGraph graph)` и `ToSurfaceGraph(DirectedSurfaceSpan[] sharedSpans, Vector2 gravityDirection)`.
- Обновление `BakeHashCalculator.ComputeContentHash` (включение полей графа варианта) и `BakeHashCalculator.ComputeAgentProfileHash` (структурные поля `AgentProfile`) + проверка инвариантов CSR в `BakeDataValidator`.

---

## Часть 2 — Задача `#20`: `PlatformNavigation2D.Core.Search` (Zero-GC A*)

1. `PathStatus.cs` — `enum : byte` (`Complete`, `Partial`, `Unreachable`, `InvalidStart`, `InvalidGoal`, `InvalidGraph`).
2. `PathRequest.cs` — `readonly struct` (`Start`, `Goal`, `Profile`, `AreaMask`, `MaxProjectionDistance = 5f`, `AllowPartialPath = false`, `MaxExpandedNodes = 0`).
3. `PathWaypoint.cs` — `readonly struct` (`Position`, `OutwardNormal`, `SpanId`, `SubspanId`, `ParametricT`, `AreaId`, `IncomingTraversal`).
4. `NavigationPathResult.cs` — переиспользуемый буфер результата (`Status`, `StartProjection`, `GoalProjection`, `TotalCost`, `TotalDistance`, `ExpandedNodes`, `Waypoints`, `WaypointCount`, `Clear()`).
5. `PathQueryContext.cs` — переиспользуемый контекст поиска (`EnsureCapacity(int nodeCount)` для прогрева, массивы на `nodeCount + 2` с двумя виртуальными узлами `virtualStart`/`virtualGoal`, поколенческий сброс `_generation` без `Array.Clear`, индексированная бинарная min-куча `_heapNodes`/`_heapPositions` с `Push`/`PopMin`/`DecreaseKey` и детерминированным tie-break: `fScore` → больший `gScore` → меньший `nodeId`).
6. `SurfacePathfinder.cs` — чистый zero-GC A*:
   - Валидация графа (`InvalidGraph`), проекция `Start`/`Goal` (`InvalidStart`/`InvalidGoal`).
   - Виртуальные рёбра из `virtualStart` в `startSubspan.StartNodeId`/`EndNodeId`, прямое виртуальное ребро `virtualStart -> virtualGoal` при совпадении `SubspanId` (гарантирует оптимальность против Dijkstra даже при обходе дорогой области!), виртуальные рёбра из `goalSubspan.StartNodeId`/`EndNodeId` в `virtualGoal`.
   - Admissible эвристика `h(u) = (HasNonMetricEdges ? 0f : Distance(u, goal) * minAreaCost)`.
   - Поддержка `AreaMask`, `IsEnabled`, `AreaCostMultipliers`, `MaxExpandedNodes`, `AllowPartialPath` (`PathStatus.Partial` до ближайшего достижимого закрытого узла).
   - Восстановление пути с удалением строго коллинеарных промежуточных `Walk`-точек (сохраняя углы, `Step`, смену нормали и `AreaId`).

---

## План верификации (под бронью `unity` после выдачи `#19` / `#20`)
1. Компиляция в Unity 6 (`6000.3.10f1`) через `unityEditorMCP` → `read_console` (0 ошибок, 0 предупреждений), все `.meta`-файлы сгенерированы.
2. Полный прогон `EditMode` тестов (`run_tests`).
3. Живая верификация `#19` в Unity Editor (`execute_code`):
   - `Golden_01_SlopeRamp` (`GroundWalker` vs `HeavyBrute`), `Golden_03_CeilingLoop` (`WallCeilingCrawler` замкнутая петля 0°→90°→180°), `Golden_04_NarrowPassage` (`GroundWalker` проходит туннель `1.0`, `HeavyBrute` отсекается, `RightChimneyWall` исключает подземный пол);
   - CSR-инварианты (`NodeEdgeOffsets[0] == 0`, монотонность, `NodeEdgeOffsets[N] == Edges.Length`, все `BaseDistance >= 0`);
   - `JsonUtility` round-trip `BakedGraphVariantData` → `ToSurfaceGraph` и `BakeDataValidator.Validate == Valid`;
   - Проба C# 9.0 `CS0121` (`csc.dll -langversion:9.0`) для всех новых методов.
4. Живая верификация `#20` в Unity Editor (`execute_code`):
   - Сравнение стоимости A* с мини-Дейкстрой на графах с разными `AreaCosts`, `OneWay`, обходом дорогого сегмента (старт и цель на одном `Subspan`), `Partial` и `Unreachable`;
   - Замер `GC.GetTotalAllocatedBytes(true)` после warmup на 1000 запросов `SurfacePathfinder.FindPath` → строго **0 B GC**.
