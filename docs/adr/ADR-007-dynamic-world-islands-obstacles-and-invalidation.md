# ADR-007: Dynamic World — Local Islands (NavigationIsland), Dynamic Obstacles/Doors, Multi-Island Zero-GC A* & Selective Path Invalidation

**Статус:** Принято (Спринт 4 / M4)  
**Дата:** 2026-12-16  
**Связанные разделы плана:** Разделы 6, 9, 11, 12, 13, 14, 15, 16, 18 (вопросы 6, 8) [PlatformNavigation2D_Development_Plan.md](../PlatformNavigation2D_Development_Plan.md)  
**Связанные документы:** [ADR-001](ADR-001-coordinate-spaces.md), [ADR-002](ADR-002-surface-graph-and-spans.md), [ADR-003](ADR-003-agent-orientation-and-gravity.md), [ADR-004](ADR-004-static-bake-and-extended-colliders.md), [ADR-005](ADR-005-surface-graph-clearance-and-astar.md), [ADR-006](ADR-006-traversal-links-state-machine-and-agent-api.md), [CodingStandards.md](../architecture/CodingStandards.md)  
**Затронутые роли:** `core`, `unity`, `editor`, `qa`, `architect`

---

## 1. Контекст

Вехи **M0–M3** (`94/94` тестов, `0 B GC/query`, `0 B GC/frame` на `100` агентах, `InteractiveShowcase`) завершили статическую геометрию, CSR `SurfaceGraph`, A\*, `OffMeshLink2D` и runtime-агента `NavigationAgent2D`. Веха **M4 (Dynamic World)** добавляет динамику уровня без деградации производительности и без полных пересборок мира:

1. **Локально запечённые динамические поверхности (`NavigationIsland` / `SurfaceMobility.DynamicIsland`):** подвижные платформы, лифты, мостики и префабы с собственным локальным `SurfaceGraph`, обновляющие `IslandTransform2D`, мировой `AABB` и стыковочные меж-островные переходы **без пересборки геометрии и CSR-структуры острова**.
2. **Динамические препятствия и двери (`ObstacleBlocker2D` / `NavigationObstacle2D`):** механизм runtime-блокировки топологии (отдельный от collision avoidance), позволяющий открывать/закрывать двери и шлюзы без запуска `GeometryExtractor2D` и со строго **`0 B GC`** при переключении состояния.
3. **Мульти-островной zero-GC поиск пути A\* и следование по движущемуся острову:** композитный поиск по статическому миру + активным динамическим островам + меж-островным мостам с доказанно допустимой эвристикой (100% совпадение с композитным `DijkstraOracle`) и привязкой сегментов к `(IslandId, LocalPosition)`.
4. **Батчевое обновление мира и селективная инвалидация маршрутов:** одно батчевое применение изменений за кадр (`FlushDynamicUpdates`), монотонная версия `WorldTopologyVersion`, кольцевая история `WorldChangeSet` и проверка `IsRemainingPathAffected`, исключающая массовый спам A\* у далёких агентов.

---

## 2. Рассмотренные варианты

### 2.1. Подвижные платформы: полный runtime rebake vs локальные жёсткие острова (`NavigationIsland`) (вопрос 6 разд. 18)
- **Вариант A — Полная пересборка `GeometryExtractor2D` + `SurfaceGraphBuilder` всего уровня при сдвиге платформы:**
  - *Отвергнуто:* нарушает разд. 9 и 14 плана, вызывает скачки CPU на десятки миллисекунд и мешает масштабировать мир.
- **Вариант B — Предзапечённый локальный `SurfaceGraph` в координатах корня острова + `IslandTransform2D` + локальные меж-островные мосты + точечный `RebuildIsland()` при изменении формы (выбран):**
  - *Плюсы:* жёсткое 2D-перемещение и поворот являются изометрией (сохраняют длины рёбер и CSR внутри острова неизменными); несколько инстансов одного префаба платформы разделяют один `NavigationBakeAsset2D`; обновление при сдвиге сводится к пересчёту `IslandTransform2D`, мирового `AABB` и стыков только с пересекающимися островами; при разрушении/смене формы перестраивается ровно один остров (`RebuildIsland`).
  - *Минусы:* не поддерживает произвольную runtime-деформацию/масштабирование без вызова `RebuildIsland()` и при большом повороте `GroundOnly`-острова не создаёт *новые* walkable-поверхности из граней, которые при запечке были вертикальными стенами (явно фиксируется как граница поддержки M4).

### 2.2. Двери и преграды (`NavigationObstacle2D`): геометрический carving vs блокировка рёбер и подинтервальная проверка
- **Вариант A — Геометрическое вырезание (polygon boolean carving) в runtime при каждом закрытии двери:**
  - *Отвергнуто:* дорого, подвержено проблемам численной устойчивости, создаёт GC-аллокации и избыточно для дверей/шлюзов.
- **Вариант B — Предаллоцированные счётчики блокировок на `GraphEdge` / `WalkableSubspan` + проверка пересечения OBB двери на виртуальных отрезках старта/цели (выбран):**
  - *Плюсы:* переключение существующей двери (`IsBlocking = true/false`) работает за $O(k)$ (`k` = число затронутых рёбер, обычно `1..4`) со строго **`0 B GC`**; корректно работает даже когда дверь стоит **посередине одного длинного `WalkableSubspan`** (агент перед дверью может развернуться к ближайшему узлу обхода, но не может пройти сквозь закрытую дверь по прямому виртуальному ребру `V_start -> V_goal`).
  - *Минусы:* при движущемся obstacle список затронутых рёбер пересчитывается через пространственный запрос по AABB (по-прежнему без `GeometryExtractor2D` и с переиспользуемыми буферами).

### 2.3. Инвалидация путей активных агентов: глобальный сброс vs селективная проверка по `WorldChangeSet` (вопрос 8 разд. 18)
- **Вариант A — При любом сдвиге платформы или переключении двери инвалидировать пути всех `NavigationAgent2D` в сцене:**
  - *Отвергнуто:* при 100+ агентах вызывает лавину одновременных A\*-запросов в одном кадре у агентов, находящихся в другом конце карты.
- **Вариант B — Кольцевой буфер `WorldChangeRecord` (привязанный к `WorldTopologyVersion`) + zero-GC проверка `SurfacePathFollower.IsRemainingPathAffected` только по оставшимся сегментам пути (выбран):**
  - *Плюсы:* на спокойных кадрах проверка сводится к одному сравнению `int` ($O(1)$, `0 B GC`); при изменении в правой части карты агенты в левой изолированной зоне вообще не получают `PathInvalidated` и не запускают A\*; при исчезновении/отключении острова под агентом или закрытии двери впереди по пути агент реагирует на том же кадре.
  - *Минусы:* при более чем `ChangeHistoryCapacity` (`16`) батчей изменений за период, пока агент был остановлен, срабатывает безопасный консервативный реплан.

---

## 3. Решение

### 3.1. Локальные острова и жёсткие 2D-трансформации (`PlatformNavigation2D.Core.Graph`, задача `#32`)

#### 3.1.1. Режим мобильности и пространства координат (развитие ADR-001)
- **`SurfaceMobility` (`public enum : byte`):**
  - `Static = 0` — статический мир (по умолчанию, 100% обратная совместимость с M1–M3): геометрия и граф запекаются в мировом пространстве `W`, `IslandTransform2D = Identity`, `IslandId = StaticIslandId (0)` для основного статического острова.
  - `DynamicIsland = 1` — динамический жёсткий остров (`IslandId > 0`): все коллайдеры и локальные линки острова переводятся в **локальное пространство корня острова (`I`)** через `islandRoot.worldToLocalMatrix * collider.transform.localToWorldMatrix`.
- **Обратно совместимая сериализация (`BakedSurfaceHeader`):**
  - Добавляется `[SerializeField] private bool _isLocalSpace;` (значение по умолчанию `false` для всех статических ассетов M1–M3).
  - В `BakeHashCalculator`: при `isLocalSpace == false` хеш побитово совпадает со Спринтами 2–3 (все 94 существующих теста и `Golden_06`/`Golden_07`/`InteractiveShowcase` сохраняют валидность без перезапечки); при `isLocalSpace == true` в хеш пишется тег локального пространства, а исходная геометрия хешируется в локальном пространстве острова (поэтому сдвиг корневого `Transform` префаба `DynamicIsland` **НЕ делает локальный `NavigationBakeAsset2D` stale!**).

#### 3.1.2. `IslandTransform2D` (`public readonly struct : IEquatable<IslandTransform2D>`)
Жёсткая 2D-изометрия без масштабирования и сдвига (сохраняет все `BaseDistance` в CSR графа точными!):
- Поля: `Vector2 Position`, `float RotationRadians`, предвычисленные `float Cos`, `float Sin`, `bool IsIdentity`.
- Фабрики: `IslandTransform2D.Identity`, `FromPositionRotation(Vector2 position, float rotationRadians)`, `FromMatrix4x4(in Matrix4x4 matrix)` (извлекает XY-трансляцию и Z-угол).
- Методы (0 B GC):
  - `Vector2 LocalToWorldPoint(Vector2 local)` / `Vector2 WorldToLocalPoint(Vector2 world)`
  - `Vector2 LocalToWorldDirection(Vector2 localDir)` / `Vector2 WorldToLocalDirection(Vector2 worldDir)`
  - `Rect TransformBounds(Rect localBounds)` — точный мировой AABB по 4 углам `localBounds`.
  - `bool ApproximatelyEquals(in IslandTransform2D other, float positionEpsilon, float rotationRadiansEpsilon)` — сравнение с порогом (`DefaultPositionEpsilon = 0.01f`, `DefaultRotationRadiansEpsilon = 0.0087f` ≈ `0.5°`).

#### 3.1.3. `NavigationIsland` и граница поддержки поворота относительно гравитации (вопрос 6 разд. 18)
`NavigationIsland` (`public sealed class` в `PlatformNavigation2D.Core.Graph`) хранит runtime-экземпляр острова (при этом `SurfaceGraph` может разделяться между несколькими инстансами префаба!):
- `int IslandId` (`0` = статический мир, `> 0` = динамический остров; `InvalidId = -1`);
- `int SourceId` (в Unity: `NavigationSurface2D.GetInstanceID()`);
- `SurfaceMobility Mobility`;
- `SurfaceGraph LocalGraph` (неизменяемая локальная CSR-топология и `UniformGrid2D` — разделяемая между инстансами!);
- `IslandTransform2D Transform` и актуальный `Rect WorldBounds`;
- `bool IsActive` (моментальное отключение при `SetActive(false)` / `Destroy` без ребэйка!);
- `int GlobalNodeOffset` (диапазон узлов острова в композитном мире);
- **Предаллоцированное runtime-состояние экземпляра (0 B GC, изолировано от разделяемого `LocalGraph`!):**
  - `ushort[] _edgeBlockCounts` (длина `LocalGraph.EdgeCount`) — счётчики активных `ObstacleBlocker2D`;
  - `ushort[] _subspanBlockCounts` (длина `LocalGraph.SubspanCount`) — счётчики активных препятствий на подинтервале;
  - `bool[] _subspanRotationValid` (длина `LocalGraph.SubspanCount`, заполняется при повороте острова) — проверка угла наклона относительно глобальной гравитации (`ADR-003`)!
- **Точное правило при повороте острова:**
  - При `|RotationRadians| <= 0.0175 rad` (`~1°`, чисто трансляционные/доковые платформы): все подинтервалы валидны как при запечке (`_hasRotationOverride = false`, нулевой оверхед).
  - При `|RotationRadians| > 1°`: вычисляется локальный вектор гравитации $\vec{G}_{\text{local}} = \text{Transform.WorldToLocalDirection}(\vec{G}_{\text{world}})$ и для каждого `WalkableSubspan` (без пересборки CSR!) обновляется `_subspanRotationValid[s] = profile.CanStandOnSurfaceAngle(angle(span.OutwardNormal, G_local))`. Участки, наклонившиеся круче `MaxGroundSlopeDegrees`, временно отсекаются в A\* без ребэйка.
  - **Граница локальной пересборки (`RebuildIsland`):** изменение формы коллайдеров, неравномерный scale, добавление/удаление дочерних коллайдеров на острове либо поворот `GroundOnly`-коробки на 90° с ожиданием появления *новых* поверхностей на бывших стенах требуют локальной пересборки **только этого острова** (`RebuildIsland(islandId, newLocalGraph)`) — статический мир и остальные острова при этом не перестраиваются.

---

### 3.2. Динамические меж-островные мосты (`DynamicBridgeEdge` & `DynamicBridgeBuilder`, задача `#32`)

- **`DynamicBridgeConfig` (`public readonly struct`):**
  - `float MaxHorizontalGap` (по умолчанию `0.55f` world units — стыковочный зазор между платформой в доке и берегом);
  - `float WalkMaxVerticalDelta` (по умолчанию `0.12f` — порог классификации как `TraversalKind.Walk`);
  - `float MaxStepHeightOverride` (`<= 0f` = использовать `profile.MaxStepHeight` для `TraversalKind.Step`);
  - `bool AllowAutoDropBridges` (по умолчанию `false` в базовом стыковочном режиме, опционально `true` для спрыгиваний до `MaxAutoDropHeight = 3.0f`);
  - `float NodeReuseEpsilon` (по умолчанию `0.08f` — переиспользование граничного `SurfaceNode` без создания временного якорного узла);
  - `float BroadphasePadding` (по умолчанию `MaxHorizontalGap + 0.5f`).
- **`DynamicBridgeEdge` (`public readonly struct`):**
  - `int BridgeId`, `int FromIslandId`, `int FromLocalNodeId`, `int ToIslandId`, `int ToLocalNodeId` (либо индекс динамического якорного узла на `WalkableSubspan` принимающего острова), `TraversalKind Kind` (`Walk`, `Step`, `Drop`, `Jump`), `float BaseDistance` (строго `Vector2.Distance(worldFrom, worldTo)`), `float CostMultiplier` (`>= 1f`), `byte AreaId`, `uint CapabilityMask`, `bool IsOneWay`, `bool IsNonMetric`, `bool IsBlocked`.
- **Алгоритм перестроения мостов (`DynamicBridgeBuilder`, 0 B GC в steady-state):**
  1. Выполняется только для островов, помеченных грязными в текущем батче (сдвиг/поворот за порог, активация, деактивация, локальный rebuild).
  2. Удаляются старые мосты, инцидентные грязным островам (с переиспользованием плотных пулов списков без аллокаций).
  3. Для каждого активного грязного острова `A` ищутся все активные острова `B != A`, чьи `WorldBounds` пересекают расширенный `A.WorldBounds` (`BroadphasePadding`).
  4. Для каждого валидного граничного узла `u` на `A` его мировая позиция `worldU` проецируется в локальное пространство `B` через `B.TryFindNearestSurfacePointWorld(worldU, maxSearchRadius, ...)`:
     - если найденная точка `hitB` попадает в допуски `(horizontalGap <= MaxHorizontalGap, verticalDelta <= maxStepHeight)` и отрезок `worldU -> hitB.WorldPosition` не пересекает активные `ObstacleBlocker2D`, создаётся двунаправленный мост `Walk` или `Step` (привязываясь к ближайшему существующему узлу `B` в пределах `NodeReuseEpsilon`, либо к предаллоцированному транзитному якорному узлу на `hitB.SubspanId`, связанному точными `Walk`-рёбрами с `StartNodeId` и `EndNodeId` этого подинтервала);
     - симметрично проверяются граничные узлы `B`, попадающие в расширенный `A.WorldBounds`.
  5. Все динамические мосты индексируются в компактной CSR-структуре поверх базовых узлов (или в per-node dynamic adjacency list из пула) для $O(1)$ обхода в A\*.

---

### 3.3. Динамические препятствия и двери (`ObstacleBlocker2D` & `NavigationObstacle2D`, задачи `#32`, `#34`)

- **`ObstacleBlocker2D` (`public readonly struct` в `PlatformNavigation2D.Core.Graph`):**
  - `int ObstacleId`, `int SourceId`, `Vector2 Center`, `Vector2 HalfExtents`, `float RotationRadians` (`Cos`/`Sin`), `Rect WorldBounds`, `bool IsBlocking`, `int AffectedAreaMask` (по умолчанию `~0`), `bool ExpandByAgentRadius` (по умолчанию `true`).
  - Чистые zero-GC геометрические тесты:
    - `bool ContainsPoint(Vector2 worldPoint, float inflateRadius)` (перевод в локальный OBB и проверка `|x| <= hx + r && |y| <= hy + r`);
    - `bool IntersectsSegment(Vector2 worldA, Vector2 worldB, float inflateRadius)` (точный slab-тест отрезка против расширенного 2D OBB).
- **Механизм `0 B GC` переключения двери в `DynamicNavigationWorld`:**
  1. Каждое зарегистрированное препятствие хранит предаллоцированные кэш-списки `AffectedEdges` `(IslandId, EdgeIndex)` и `AffectedSubspans` `(IslandId, SubspanIndex)` (пересчитываются только при регистрации, изменении геометрии/позиции препятствия или сдвиге/ребэйке пересекающегося острова).
  2. При переключении `SetObstacleBlocking(obstacleId, isBlocking)` на неподвижной двери:
     - кэш затронутых рёбер/подинтервалов НЕ пересобирается;
     - для каждого закэшированного ребра/подинтервала инкрементируется (`+1`) или декрементируется (`-1`) `_edgeBlockCounts` / `_subspanBlockCounts` на соответствующем `NavigationIsland`, обновляются флаги затронутых `DynamicBridgeEdge` и в `WorldChangeSet` записывается `DirtyWorldBounds = obstacle.WorldBounds` + `ObstacleClosed` / `ObstacleOpened`!
     - Итог: **$O(k)$ операций, 0 геометрических пересечений, строго `0 B GC`**!
  3. **Корректная блокировка двери посередине длинного `WalkableSubspan`:**
     - Рёбра, пересекающие активное препятствие, имеют `_edgeBlockCounts[e] > 0` и отсекаются в A\* / `DijkstraOracle`.
     - Если у `WalkableSubspan` флаг `_subspanBlockCounts[s] > 0`, то `TryFindNearestSurfacePoint` не допускает проекцию *внутрь* расширенного OBB активного препятствия, а при генерации виртуальных рёбер старта/цели (`V_start -> StartNode/EndNode/V_goal` и `StartNode/EndNode -> V_goal`) проверяется `!IntersectsActiveObstacle(worldA, worldB)`! Это позволяет агенту перед закрытой дверью свободно отойти к ближайшему узлу обходного маршрута, одновременно полностью блокируя проход сквозь закрытую дверь даже в пределах одного подинтервала.

---

### 3.4. Мульти-островной Zero-GC A\*, островное следование и селективная инвалидация (`#32`, `#33`)

#### 3.4.1. `DynamicNavigationWorld` (`PlatformNavigation2D.Core.Graph`)
Чистый C#-контейнер композитного мира для одного `AgentProfile` (обновляется батчем, читается в A\* с `0 B GC`):
- Хранит список `NavigationIsland` (`Static` + `DynamicIsland`), динамические мосты `DynamicBridgeEdge`, зарегистрированные `ObstacleBlocker2D`, единый `WorldTopologyVersion` и кольцевой буфер `WorldChangeRecord[16]` (структура `WorldChangeSet`).
- Батчевый метод `bool FlushPendingUpdates()` — применяет все накопленные с начала кадра грязные сдвиги островов, активации/деактивации, переключения препятствий и локальные пересборки за один проход, инкрементирует `WorldTopologyVersion` и возвращает `true`, если топология изменилась (`0 B GC` на спокойных кадрах и при переключении дверей/сдвиге островов после прогрева!).
- Унифицированные zero-GC методы для `SurfacePathfinder` и композитного `DijkstraOracle`:
  - `int TotalNodeCount` (базовые узлы активных/зарегистрированных островов + динамические якорные узлы мостов);
  - `bool TryFindNearestSurfacePoint(Vector2 worldQuery, float maxDistance, int areaMask, out WorldSurfacePoint projection)` (включает `int IslandId`, `SurfacePoint LocalPoint`, `Vector2 WorldPosition`, `Vector2 WorldNormal`);
  - `Vector2 GetGlobalNodeWorldPosition(int globalNodeId)`, `Vector2 GetGlobalNodeWorldNormal(int globalNodeId)`, `bool IsGlobalEdgeTraversable(...)`, `bool HasActiveNonMetricEdges`.

#### 3.4.2. Расширение `SurfacePathfinder`, `PathWaypoint` и `TraversalSegment` (`#33`)
- **`SurfacePathfinder.FindPath(DynamicNavigationWorld world, in PathRequest request, PathQueryContext context, NavigationPathResult destination)`:**
  - Использует тот же `PathQueryContext` (индексированная min-куча, generation-счётчик, виртуальные узлы `V_start = TotalNodeCount`, `V_goal = TotalNodeCount + 1`, **строго `0 B GC/query`**).
  - При раскрытии глобального узла `u` обходит:
    1. локальные CSR-рёбра острова `u` (фильтруя по `IsActive`, `_subspanRotationValid`, `_edgeBlockCounts[e] == 0`, `IsEdgeTraversable`, `AreaMask`, `CapabilityMask`);
    2. динамические меж-островные мосты, исходящие из `u` (фильтруя по `!bridge.IsBlocked`, `AreaMask`, `CapabilityMask`).
  - **Допустимая эвристика:** `h(u) = Vector2.Distance(worldPos(u), goalHit.WorldPosition) * (world.HasActiveNonMetricEdges ? 0f : minAreaCost)` — строго допустима благодаря изометрии `IslandTransform2D` и евклидовой `BaseDistance` мостов (100% совпадение оптимальной стоимости с композитным `DijkstraOracle`).
  - Одно-островной метод `SurfacePathfinder.FindPath(SurfaceGraph, ...)` сохраняется без изменений (`IslandId = 0`).
- **Островная привязка `PathWaypoint` и `TraversalSegment`:**
  - `PathWaypoint`: добавляются `int IslandId` (по умолчанию `0`), `Vector2 LocalPosition`, `Vector2 LocalNormal` (существующий конструктор сохраняется с `IslandId = 0`, `LocalPosition = Position`, `LocalNormal = OutwardNormal`).
  - `TraversalSegment`: добавляются `int StartIslandId`, `int EndIslandId`, `int StartSubspanId`, `int EndSubspanId`, `Vector2 StartLocalPosition`, `Vector2 EndLocalPosition`, `Vector2 StartLocalNormal`, `Vector2 EndLocalNormal` (с обратно совместимым конструктором по умолчанию `IslandId = 0`).
- **Следование по подвижному острову (`SurfacePathFollower`):**
  - Вводится тонкий интерфейс `IIslandTransformProvider` (`bool TryGetIslandTransform(int islandId, out IslandTransform2D transform)`), реализуемый `DynamicNavigationWorld`.
  - Перегрузка `SurfacePathFollower.Tick(Vector2 currentPosition, float deltaTime, IIslandTransformProvider transformProvider)`:
    - для `StartIslandId > 0` / `EndIslandId > 0` пересчитывает актуальные мировые координаты и нормали сегмента через `transform.LocalToWorldPoint` / `LocalToWorldDirection` (0 B GC);
    - если остров стал неактивным (`TryGetIslandTransform == false`), безопасно отменяет активный манёвр и выдаёт `SurfaceFollowCommandKind.RequestReplan`.

#### 3.4.3. Селективная инвалидация (`WorldChangeSet` & `IsRemainingPathAffected`)
- **`WorldChangeFlags` (`[Flags] public enum : ushort`):**
  `None = 0`, `IslandTransformChanged = 1 << 0`, `IslandActivated = 1 << 1`, `IslandDeactivated = 1 << 2`, `IslandRebuilt = 1 << 3`, `BridgesChanged = 1 << 4`, `ObstacleClosed = 1 << 5`, `ObstacleOpened = 1 << 6`, `LinkToggled = 1 << 7`.
- **`WorldChangeRecord` (`public readonly struct`):**
  `int Version`, `WorldChangeFlags Flags`, `int IslandId` (`InvalidId` если изменение глобальное/obstacle), `int ObstacleId` (`InvalidId` если не obstacle), `Rect DirtyWorldBounds`.
- **`SurfacePathFollower.IsRemainingPathAffected(DynamicNavigationWorld world, int lastObservedVersion, PathStatus currentPathStatus, Vector2 goalPosition)` (0 B GC):**
  1. Если `lastObservedVersion == world.WorldTopologyVersion` → немедленно `false` ($O(1)$).
  2. Если `world.WorldTopologyVersion - lastObservedVersion > world.ChangeHistoryCapacity` → консервативно `true`.
  3. Если `currentPathStatus` равен `Unreachable` или `Partial`: вернуть `true`, если среди новых записей есть открывающее изменение (`IslandActivated | BridgesChanged | ObstacleOpened | LinkToggled`) — чтобы заблокированный агент сам продолжил путь при открытии двери или подходе платформы!
  4. Для оставшихся сегментов `i = CurrentSegmentIndex .. Segments.Count - 1`:
     - остров сегмента (`StartIslandId` или `EndIslandId`) деактивирован/перестроен (`!world.IsIslandActive(...)` или флаг `IslandDeactivated | IslandRebuilt`) → `true`;
     - сегмент является меж-островным мостом (`StartIslandId != EndIslandId`), и хотя бы один из островов сдвинулся (`IslandTransformChanged | BridgesChanged`) → `true`;
     - на сегменте есть внутри-островное `Walk`-движение, и его мировая рамка `segBounds` пересекает `record.DirtyWorldBounds` при `ObstacleClosed | LinkToggled` (плюс подтверждение, что отрезок/субспан реально заблокирован активным препятствием или отключённым линком) → `true`;
     - остров сегмента повернулся так, что `StartSubspanId` или `EndSubspanId` больше не проходит `_subspanRotationValid` → `true`.
  5. Иначе → `false` (далёкие и незатронутые агенты продолжают движение без `PathInvalidated` и без A\*!).

---

### 3.5. Unity Runtime API, `Golden_08` и динамика в `InteractiveShowcase` (`#34`, `#35`)

1. **`NavigationSurface2D` (`Runtime/Unity/Components/`):**
   - Новые поля: `[SerializeField] private SurfaceMobility _mobility = SurfaceMobility.Static;`, `[SerializeField] private float _transformChangeThreshold = 0.01f;`, `[SerializeField] private float _rotationChangeThresholdDegrees = 0.5f;`.
   - При `_mobility == SurfaceMobility.DynamicIsland`:
     - `BuildBakedData` извлекает геометрию и локальные линки в локальных координатах `transform` (`_isLocalSpace = true`), поэтому ассет `NavigationBakeAsset2D` переиспользуется между инстансами префаба и корректно запекается в Prefab Mode (`#35`)!
     - `OnEnable` / `OnDisable` / `OnDestroy` регистрируют/деактивируют остров в `NavigationWorld2D` (ставя грязный флаг без немедленной пересборки).
     - Опрос изменения `transform` выполняется централизованно из `NavigationWorld2D.FlushDynamicUpdates()` по списку зарегистрированных `DynamicIsland` (сравнением `transform.hasChanged` + порога `ApproximatelyEquals` — **никакого лишнего `Update()` на самом `NavigationSurface2D`**!).
     - Публичный метод `RequestLocalRebuild()` перестраивает локальный граф **только этого острова** и обновляет его в `NavigationWorld2D`.
2. **`NavigationObstacle2D : MonoBehaviour` (`Runtime/Unity/Components/`):**
   - Поля: `[SerializeField] private bool _useAttachedColliderBounds = true;`, `[SerializeField] private Vector2 _size = new Vector2(1f, 2f);`, `[SerializeField] private Vector2 _offset = Vector2.zero;`, `[SerializeField] private bool _isBlocking = true;`, `[SerializeField] private int _affectedAreaMask = ~0;`, `[SerializeField] private bool _expandByAgentRadius = true;`.
   - Свойство `IsBlocking` (при изменении помечает препятствие грязным в `NavigationWorld2D` — `0 B GC`, и при наличии привязанного `Collider2D` может опционально синхронизироваться пользовательским скриптом двери).
   - Поддержка `OnEnable` / `OnDisable` / `OnDestroy` и `SubsystemRegistration` (safe при disabled domain reload).
3. **`NavigationWorld2D` (`Runtime/Unity/World/`):**
   - Управляет `DynamicNavigationWorld` на каждый активный `ProfileHash`, регистрирует `NavigationSurface2D` (`Static` и `DynamicIsland`) и `NavigationObstacle2D`.
   - Публичный метод **`bool FlushDynamicUpdates()`**:
     - Опрашивает зарегистрированные `DynamicIsland` и `NavigationObstacle2D` на смещение/изменение состояния, применяет батч в каждом закэшированном `DynamicNavigationWorld` и фиксирует `_lastFlushedFrame = Time.frameCount`.
     - Автоматически вызывается лениво не более **одного раза за кадр** (`EnsureDynamicStateFlushedForCurrentFrame()`) перед первой проверкой агента или запросом пути, оставляя `NavigationWorld2D` без собственного пустого `Update` и гарантируя **`0 B GC/frame`** на спокойных кадрах и при переключении дверей!
4. **`NavigationAgent2D` (`Runtime/Unity/Components/`):**
   - В `CheckGraphInvalidation()`: вызывает `world.EnsureDynamicStateFlushedForCurrentFrame()`, проверяет `world.TryGetWorldTopologyVersion(...)` и при изменении версии вызывает `SurfacePathFollower.IsRemainingPathAffected(...)` — `PathInvalidated` и `ForceRepath()` срабатывают **только для затронутых агентов**!
   - Передаёт `DynamicNavigationWorld` как `IIslandTransformProvider` в `SurfacePathFollower.Tick(...)`.
5. **Эталонная сцена `Golden_08_DynamicPlatformsAndDoors.unity` и обновление `InteractiveShowcase.unity`:**
   - `Golden_08`: два статических берега + подвижная платформа `DynamicIsland` с локальным `NavigationBakeAsset2D` + дверь-шлюз `NavigationObstacle2D` с обходным путём + отключаемый мостик.
   - `InteractiveShowcase.unity` (+ синхронизация `Samples~/InteractiveShowcase/`): добавляются интерактивная дверь-шлюз `NavigationObstacle2D` (клавиша **`F`** + кнопка в `SampleShowcaseHud`) и подвижная платформа `DynamicIsland`, курсирующая с остановками в доках — демонстрируя живую перестройку маршрутов NPC без полного ребэйка!

---

## 4. Последствия

### Позитивные
- Полностью закрывается веха **M4 (Dynamic World)** и открытый вопрос 6 раздела 18 плана.
- Движение платформ и переключение дверей выполняются без полного Bake со строго **`0 B GC`** в покое и при переключении `NavigationObstacle2D`.
- Селективная инвалидация защищает от массовых скачков CPU при большом числе агентов.
- 100% обратная совместимость с 94 тестами M0–M3 и существующими статическими `NavigationBakeAsset2D`.

### Компромиссы и ограничения
- Прогнозирование точки перехвата непрерывно движущейся платформы в прыжке (`moving-platform intercept prediction`) остаётся вне рамок M4 (`LATER`, разд. 2 и 9 плана); в M4 платформы стыкуются в доках/остановках либо перевозят агента, уже находящегося на острове.
- Произвольная деформация коллайдеров в runtime требует явного `NavigationSurface2D.RequestLocalRebuild()` (перестраивается только один остров, не весь мир).
- При повороте `GroundOnly`-острова на большой угол наклонившиеся поверхности отключаются без ребэйка, но генерация новых проходимых граней из бывших вертикальных стен требует `RebuildIsland()` (или профиля `FullSurfaceWrap`).

---

## 5. Затронутые роли и контракты

| Роль | Обязательства по ADR-007 |
|---|---|
| `core` (`#32`, `#33`) | В `#32`: `SurfaceMobility`, `IslandTransform2D`, `NavigationIsland` (разделяемый `LocalGraph`, per-instance `_edgeBlockCounts`/`_subspanBlockCounts`/`_subspanRotationValid`), `DynamicBridgeConfig`/`DynamicBridgeEdge`/`DynamicBridgeBuilder`, `ObstacleBlocker2D`, `WorldChangeFlags`/`WorldChangeRecord`/`WorldChangeSet`, `DynamicNavigationWorld` (`FlushPendingUpdates`, `RebuildIsland`, `SetObstacleBlocking`), `_isLocalSpace` в `BakedSurfaceHeader` (обратно совместимо со Спринтом 2–3). В `#33`: мульти-островной `SurfacePathfinder.FindPath(DynamicNavigationWorld, ...)` (`0 B GC/query`, допустимая эвристика), `IslandId`/локальные координаты в `PathWaypoint`/`TraversalSegment`, `IIslandTransformProvider` в `SurfacePathFollower` и zero-GC `IsRemainingPathAffected`. |
| `unity` (`#34`) | `SurfaceMobility.DynamicIsland` + `RequestLocalRebuild()` в `NavigationSurface2D`, компонент `NavigationObstacle2D`, батчевый `FlushDynamicUpdates` (лениво 1 раз за кадр + явный вызов) в `NavigationWorld2D`, селективный реплан и следование по острову в `NavigationAgent2D`, сцена `Golden_08_DynamicPlatformsAndDoors.unity`, а также дверь (`F`) и подвижная платформа в `InteractiveShowcase.unity` (+ синхронизация в `Samples~/InteractiveShowcase/`). |
| `editor` (`#35`) | `NavigationObstacle2DEditor` (`Handles` + `Undo` + PlayMode toggle `IsBlocking`), поддержка локального Bake `DynamicIsland` (вкл. Prefab Mode) в `NavigationSurface2DEditor`/`NavigationSurfaceBakeUtility`, отрисовка динамических островов через `IslandTransform2D`, активных/открытых `NavigationObstacle2D` (штриховка/крест vs пунктир) и динамических меж-островных мостов (`0 B GC` на `Repaint`). |
| `architect` (`#36`) | После `#34/#35` обновить `Documentation~/index.md`, `Documentation~/InteractiveShowcase.md`, `README.md` и `CHANGELOG.md` для M4 Dynamic World. |
| `qa` (`#37`) | Расширить `DijkstraOracle` на мульти-островной `DynamicNavigationWorld` (острова + мосты + `ObstacleBlocker2D`); покрыть EditMode/PlayMode тестами переиспользование локального ассета `DynamicIsland`, стыковку/разрыв мостов, дверь перед бегущим агентом, отключение мостика под агентом, селективность `PathInvalidated`, обновлённую `InteractiveShowcase.unity` и бенчмарк `M4_DynamicUpdateBaseline` (`0 B GC/frame` и `0 B GC` на переключении двери). |
