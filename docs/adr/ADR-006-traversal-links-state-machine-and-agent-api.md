# ADR-006: Traversal Links (OffMeshLink2D), Zero-GC Traversal State Machine, NavigationAgent2D / IMovementAdapter2D & Interactive Showcase

**Статус:** Принято (Спринт 3 / M3)  
**Дата:** 2026-12-16  
**Связанные разделы плана:** Разделы 3, 8, 10, 11, 12, 13, 14, 16, 18 (вопросы 5, 7, 8) [PlatformNavigation2D_Development_Plan.md](../PlatformNavigation2D_Development_Plan.md)  
**Связанные документы:** [ADR-003](ADR-003-agent-orientation-and-gravity.md), [ADR-004](ADR-004-static-bake-and-extended-colliders.md), [ADR-005](ADR-005-surface-graph-clearance-and-astar.md), [AssemblyLayout.md](../architecture/AssemblyLayout.md), [CodingStandards.md](../architecture/CodingStandards.md)  
**Затронутые роли:** `core`, `unity`, `editor`, `qa`, `architect`

---

## 1. Контекст

По итогам Спринта 2 (`73/73` тестов, `0 B` GC/query, `p50 = 22.6 µs`, оптимальность A\* доказана независимым Dijkstra-оракулом) завершены вехи **M1.2 (Static Bake)** и **M2 (Core Pathfinding)**. Веха **M3 (Traversal & Runtime API + `#13` Interactive Example Showcase)** должна превратить статический граф поверхностей в полноценную runtime-навигацию платформера:

1. **Off-Mesh / Traversal Links (`OffMeshLink2D`, `NavigationLink2D`, `NavigationModifier2D`):** переходы между разорванными поверхностями (`Jump`, `Drop`, `Climb`, `Ladder`, `RidePlatform`, `Teleport`, `Custom`), односторонние и двусторонние связи, runtime enable/disable без перезапечки геометрии и безопасная работа неметрических `Teleport`-рёбер с A\*.
2. **Семантические сегменты маршрута и Zero-GC `TraversalStateMachine` (`Core.Traversal`):** декомпозиция пути в типизированные действия, `SurfacePathFollower` (пол/стены/потолок), атомарная отмена посередине прыжка без двойного завершения и гонок, тайм-аут зависшего манёвра, восстановление/реплан и debounce-политика `RepathScheduler` для частых `SetDestination`.
3. **Контроллер-независимый Unity Runtime API (`IMovementAdapter2D`, `KinematicSurfaceAdapter2D`, `NavigationAgent2D`):** агент **не обязан** иметь `Rigidbody2D`, `Update` остаётся чистым коротким оркестратором со строго **0 B GC/frame в steady-state**.
4. **Архитектурная рамка витринного демо `#13` (`PlatformNavigation2D.Samples`):** игрок + 4 архетипа NPC в изолированной сборке с экспортом в `Samples~/InteractiveShowcase/`.

---

## 2. Рассмотренные варианты

### 2.1. Источник `Jump`/`Drop` линков и проверка достижимости в M3 (вопрос 5 разд. 18)
- **Вариант A — Автоматическая генерация всех прыжков по умолчанию на каждом Bake:**
  - *Плюсы:* меньше ручной расстановки на уровне.
  - *Минусы:* реальная достижимость прыжка в платформере критически зависит от контроллера игры (переменная высота прыжка по удержанию кнопки, coyote time, air drag, двойной прыжок, внешние силы); ложные авто-линки ведут к массовым срывам NPC и нарушают принцип «не обещать точность произвольного custom controller» (разд. 8 плана).
- **Вариант B — Ручные `NavigationLink2D` как основной надёжный источник M3 + контракт `IJumpReachabilityValidator` с консервативным параболическим валидатором (выбран):**
  - *Плюсы:* 100% предсказуемый дизайн уровней, детерминированная привязка якорей к `WalkableSubspan`, опциональная валидация траектории по явно объявленным допущениям (`ParabolicJumpReachabilityValidator`) и готовый интерфейс для поэтапной автогенерации в будущем.
  - *Минусы:* дизайнер размещает `NavigationLink2D` вручную (удобно ускоряется интерактивными `Handles` в `#28`).

### 2.2. Хранение и runtime-переключение `OffMeshLink2D` в `SurfaceGraph`
- **Вариант A — Перестраивать CSR-массивы `SurfaceGraph` при каждом `SetLinkEnabled(linkId, false)`:**
  - *Плюсы:* в массиве рёбер только активные элементы.
  - *Минусы:* дорого, порождает GC-аллокации и несовместимо с мгновенным открытием/закрытием дверей и мостов в runtime.
- **Вариант B — Запекать `OffMeshLink2D` в CSR-варианты графа + отдельная плотная таблица состояний `bool[] _linkEnabledStates`, счётчик `_activeNonMetricLinkCount` и монотонный `TopologyVersion` (выбран):**
  - *Плюсы:* `SetLinkEnabled` выполняется за $O(1)$ и **0 B GC**, без мутации `GraphEdge[]`; при отключении последнего `Teleport`-линка `HasActiveNonMetricEdges` автоматически становится `false`, возвращая A\* полную скорость евклидовой эвристики; `TopologyVersion` позволяет агентам за $O(1)$ обнаруживать устаревание активного пути (`PathInvalidated`).
  - *Минусы:* добавление принципиально нового геометрического линка в runtime требует либо пересборки графа (`AllowRuntimeGraphFallback` / `Rebuild`), либо предварительного запекания линка с `IsEnabled = false` (динамические якоря движущихся платформ — отдельный этап M4).

### 2.3. Передача управления движению: прямой вызов `Rigidbody2D` vs `IMovementAdapter2D`
- **Вариант A — Встроить `Rigidbody2D.linearVelocity` / `AddForce` прямо в `NavigationAgent2D`:**
  - *Отвергнуто:* нарушает разд. 3 и 11 плана («агент не обязан иметь `Rigidbody2D`»; несовместимо с кинематическими контроллерами, custom raycast-контроллерами и потолочными ползунами).
- **Вариант B — Интерфейс `IMovementAdapter2D` + эталонный `KinematicSurfaceAdapter2D` без `Rigidbody2D` + примеры физических/потолочных адаптеров в `PlatformNavigation2D.Samples` (выбран):**
  - *Плюсы:* полная независимость от физической модели, чистая тестируемость `Core.Traversal` в EditMode без сцены и простая интеграция с любым пользовательским контроллером.
  - *Минусы:* пользователю с кастомной физикой нужно реализовать короткий адаптер (в качестве эталона поставляются `KinematicSurfaceAdapter2D` и sample-адаптеры).

---

## 3. Решение

### 3.1. Модель `OffMeshLink2D`, CSR-интеграция и сериализация (`Core.Graph`, `Core.Profiles`, `Core.Serialization`, задача `#25`)

#### 3.1.1. Битовая маска способностей (`TraversalCapabilities`) в `Core.Profiles`
Чтобы `GroundWalker`, `HeavyBrute`, `AgileJumper` и `WallCeilingCrawler` естественно фильтровали допустимые переходы на общем наборе `NavigationLink2D`:
- **`TraversalCapabilities` (`[Flags] public enum : uint`):**
  - `None = 0`
  - `Jump = 1u << 0`
  - `Drop = 1u << 1`
  - `Climb = 1u << 2`
  - `Ladder = 1u << 3`
  - `RidePlatform = 1u << 4`
  - `Teleport = 1u << 5`
  - `Custom0 = 1u << 16`, `Custom1 = 1u << 17`, `Custom2 = 1u << 18`, `Custom3 = 1u << 19`
  - `All = 0xFFFFFFFFu`
- В `AgentProfile` добавляется поле **`uint TraversalCapabilityMask`** (значение по умолчанию в существующих конструкторах — `TraversalCapabilities.All` для 100% обратной совместимости с 73 тестами Спринта 2; входит в `ComputeBakeProfileHash()` только при явном отличии? **Уточнение:** чтобы не ломать существующие хеши пресетов без линков и одновременно позволять запекать разные наборы линков, `TraversalCapabilityMask` включается в `ComputeBakeProfileHash()` — а если `NavigationLink2D` в сцене проверяются **и при запечке** по габаритам `MaxAllowedAgentRadius`/`MaxAllowedAgentHeight`, **и в runtime** по `CapabilityMask` в `SurfacePathfinder`, то изменение `TraversalCapabilityMask` работает мгновенно без смены хеша запечённого `Golden_06_BakeAsset.asset`! **Решение:** `CapabilityMask` проверяется в `SurfacePathfinder` на каждом ребре (`edge.CapabilityMask == 0u || (profile.TraversalCapabilityMask & edge.CapabilityMask) == edge.CapabilityMask`), поэтому `ComputeBakeProfileHash()` остаётся **100% совместимым** со Спринтом 2, а габаритные/якорные фильтры `OffMeshLink2D` применяются при сборке `SurfaceGraph`!).
- Рекомендуемые маски способностей для 4 эталонных пресетов (`NavigationAgentType2D` в `#21`/`#27`/`#13`):
  - `Agent_GroundWalker`: `Drop | Teleport` (не прыгает через разрывы);
  - `Agent_AgileJumper`: `Jump | Drop | Teleport` (использует прыжковые и drop-линки);
  - `Agent_HeavyBrute`: `Drop | Teleport` (крупный агент, не прыгает);
  - `Agent_WallCeilingCrawler`: `Drop | Climb | Teleport` (ползает по стенам/потолку, спускается по drop/climb).

#### 3.1.2. Чистые дескрипторы линков (`PlatformNavigation2D.Core.Graph`)
- **`RawOffMeshLink2D` (`public readonly struct`):**
  - `int SourceId` (в Unity: `NavigationLink2D.GetInstanceID()`, исключён из `SourceInputHash`);
  - `Vector2 StartPosition`, `Vector2 EndPosition` (мировые координаты якорей);
  - `TraversalKind Kind` (`Jump`, `Drop`, `Climb`, `Ladder`, `RidePlatform`, `Teleport`, `Custom`);
  - `bool IsBidirectional` (`false` = `OneWay` Start → End; `true` = Start ↔ End);
  - `byte AreaId` (`0..31`, по умолчанию `0`);
  - `float CostMultiplier` (`>= 1f` для метрических линков, по умолчанию `1f`);
  - `float ExplicitCost` (`<= 0f` = автоматическая метрическая стоимость по длине; `> 0f` = явная фиксированная стоимость);
  - `bool IsNonMetric` (автоматически `true` для `TraversalKind.Teleport` либо при `ExplicitCost > 0f && ExplicitCost < euclideanDistance`);
  - `bool IsEnabled` (начальное состояние активности, по умолчанию `true`);
  - `float MaxAnchorSnapDistance` (`> 0f`, по умолчанию `1.5f` world units);
  - `float MaxAllowedAgentRadius` (`<= 0f` = без ограничения);
  - `float MaxAllowedAgentHeight` (`<= 0f` = без ограничения);
  - `uint RequiredCapabilityMask` (по умолчанию выводится из `Kind`: `Jump -> TraversalCapabilities.Jump`, `Drop -> Drop`, `Climb -> Climb`, `Ladder -> Ladder`, `RidePlatform -> RidePlatform`, `Teleport -> Teleport`, `Custom -> None`, либо задаётся явно);
  - `int ExecutorId` (неотрицательный идентификатор кастомного исполнителя для `TraversalKind.Custom`, по умолчанию `0`).
- **`OffMeshLink2D` (`public readonly struct`, разрешённый линк внутри `SurfaceGraph`):**
  - `public const int InvalidId = -1;`
  - `int Id` (`0..LinkCount-1`), `int SourceId`, `int StartNodeId`, `int EndNodeId`, `SurfacePoint StartSurface`, `SurfacePoint EndSurface`, `TraversalKind Kind`, `bool IsBidirectional`, `byte AreaId`, `float BaseDistance`, `float CostMultiplier`, `bool IsNonMetric`, `bool DefaultEnabled`, `uint RequiredCapabilityMask`, `int ExecutorId`.
- **`GraphEdge` и `PathWaypoint` (обратно совместимое расширение):**
  - В `GraphEdge` добавляется `int LinkId` (по умолчанию `OffMeshLink2D.InvalidId = -1` в конструкторе; для Walk/Step всегда `-1`).
  - В `PathWaypoint` добавляется `int LinkId` (по умолчанию `OffMeshLink2D.InvalidId = -1`).

#### 3.1.3. Привязка якорей, сборка графа и runtime `SetLinkEnabled`
1. **Каноническая сортировка линков в `SurfaceGraphBuilder`:** входные `RawOffMeshLink2D` сортируются геометрически без `SourceId`: `(StartPosition.x, StartPosition.y, EndPosition.x, EndPosition.y, Kind, IsBidirectional, AreaId, CostMultiplier, ExplicitCost, RequiredCapabilityMask, ExecutorId)`.
2. **Фильтрация и привязка якорей (Anchor Snapping):**
   - Линк пропускается для профиля, если `MaxAllowedAgentRadius > 0 && profile.Radius > MaxAllowedAgentRadius` или `MaxAllowedAgentHeight > 0 && profile.Height > MaxAllowedAgentHeight`.
   - Для `StartPosition` и `EndPosition` выполняется `TryFindNearestSurfacePoint` в радиусе `MaxAnchorSnapDistance` по всем `WalkableSubspan` профиля (при неудаче линк не добавляется, а при запросе диагностики возвращается `OffMeshLinkValidationCode.StartAnchorUnresolved` / `EndAnchorUnresolved`).
   - Если `Kind != TraversalKind.Teleport` и `StartSurface.Position ≈ EndSurface.Position` (`sqrDistance <= 1e-6f`), линк отбрасывается (`DegenerateLink`).
   - **Инъекция якорных узлов:** если проекция якоря лежит в пределах `AnchorNodeReuseEpsilon = 1e-3f` от существующего `SurfaceNode` на том же `WalkableSubspan`, узел переиспользуется; иначе в середину `WalkableSubspan` вставляется новый `SurfaceNode` с разбиением цепочки `Walk`-рёбер вдоль этого `WalkableSubspan` (сохраняя точные евклидовы длины и сортировку по `ParametricT`).
3. **Генерация рёбер и неметрических весов:**
   - Вычисляется `euclideanDistance = Vector2.Distance(startSurface.Position, endSurface.Position)`.
   - Если `ExplicitCost > 0f`: `baseDistance = ExplicitCost`, `costMultiplier = 1f`, `isNonMetric = raw.IsNonMetric || raw.Kind == TraversalKind.Teleport || ExplicitCost < euclideanDistance`.
   - Иначе: `baseDistance = euclideanDistance`, `costMultiplier = Mathf.Max(1f, raw.CostMultiplier)`, `isNonMetric = raw.IsNonMetric || raw.Kind == TraversalKind.Teleport`.
   - Добавляется ребро `StartNodeId -> EndNodeId` с `LinkId = link.Id`, `IsOneWay = !raw.IsBidirectional`, `IsEnabled = true` (фактическая активность контролируется через `_linkEnabledStates[link.Id]`). При `IsBidirectional == true` добавляется симметричное обратное ребро `EndNodeId -> StartNodeId` с тем же `LinkId`.
4. **Runtime управление активностью на `SurfaceGraph` (0 B GC):**
   - `OffMeshLink2D[] _links`, `bool[] _linkEnabledStates` (инициализируются из `DefaultEnabled`), `int _activeNonMetricLinkCount`, `int _topologyVersion`.
   - `public int TopologyVersion { get; }` — инкрементируется при каждом фактическом изменении состояния линка.
   - `public bool HasActiveNonMetricEdges => _hasStaticNonMetricEdges || _activeNonMetricLinkCount > 0;` — свойство `HasNonMetricEdges` делегирует к `HasActiveNonMetricEdges` (сохраняя 100% совместимость API!).
   - `public bool IsLinkEnabled(int linkId)` / `public bool SetLinkEnabled(int linkId, bool enabled)` / `public bool TryFindLinkBySourceId(int sourceId, out int linkId)` — $O(1)$ / линейный по числу линков без аллокаций.
   - `public bool IsEdgeTraversable(in GraphEdge edge)` — `edge.IsEnabled && (edge.LinkId < 0 || _linkEnabledStates[edge.LinkId])`.
5. **Интеграция с `SurfacePathfinder` (`Core.Search`):**
   - При раскрытии ребра `e`: проверяются `graph.IsEdgeTraversable(e)`, `AreaMask` и `CapabilityMask` (`e.CapabilityMask == 0u || (request.Profile.TraversalCapabilityMask & e.CapabilityMask) == e.CapabilityMask`).
   - При `graph.HasActiveNonMetricEdges == true` эвристика автоматически обнуляется (`heuristicScale = 0f`), гарантируя 100% совпадение стоимости с `DijkstraOracle` даже при произвольных телепортах.
   - В фазе упрощения коллинеарных точек `PathWaypoint` **запрещено** удалять точки, у которых `IncomingTraversal != TraversalKind.Walk` или `LinkId != OffMeshLink2D.InvalidId` (а также их стартовые точки входа в линк).
6. **Обратно совместимая сериализация (`Core.Serialization`):**
   - В `SerializedGraphEdge` добавляется `[SerializeField] private int _linkIndexPlusOne;` (`0` → `LinkId = -1`, `k > 0` → `LinkId = k - 1`), чтобы старые `v1`-ассеты (`Golden_06_BakeAsset.asset`) безопасно десериализовались без смещения `0`-го линка.
   - В `BakedGraphVariantData` добавляется `[SerializeField] private SerializedOffMeshLink2D[] _links;` (по умолчанию пустой массив).
   - `BakeFormatVersion.Current` на этапе `0.1.0-preview.1` остаётся `1`, а `BakeHashCalculator` при `links.Length == 0` выдаёт побитово идентичный хеш Спринта 2 (сохраняя `Golden_06_BakeAsset.asset` валидным и не-stale); при `links.Length > 0` к `SourceInputHash` и `ContentHash` добавляется тегированный канонический блок всех линков (любое смещение/изменение `NavigationLink2D` гарантированно выставляет `IsBakeStale == true`).
7. **Контракт валидатора достижимости прыжков (`IJumpReachabilityValidator`):**
   - В `Core.Graph` определяются `JumpReachabilityParams` (`MaxJumpSpeed`, `MaxHorizontalSpeed`, `GravityMagnitude`, `LandingTolerance`, `TrajectorySampleCount`), `JumpValidationResult` (`IsReachable`, `RequiredAirTimeSeconds`, `ApexPoint`, `BlockedPoint`) и `IJumpReachabilityValidator` с чистой zero-GC реализацией `ParabolicJumpReachabilityValidator` (выборка параболы + проверка пересечения с не-one-way блокирующими spans).
   - В M3 ручные `NavigationLink2D` по умолчанию используют `LinkValidationPolicy.AnchorsOnly`; при `LinkValidationPolicy.ParabolicEnvelope` вызывается `ParabolicJumpReachabilityValidator` с явно документированными допущениями баллистической модели.

---

### 3.2. Семантические сегменты маршрута, `TraversalStateMachine`, `SurfacePathFollower` и `RepathScheduler` (`PlatformNavigation2D.Core.Traversal`, задача `#26`)

Модуль `PlatformNavigation2D.Core.Traversal` — чистый C# без ссылок на `MonoBehaviour`/`Transform`/`Rigidbody2D`, 100% тестируемый в EditMode и строго **0 B GC в steady-state**.

#### 3.2.1. `TraversalSegment` и `TraversalSegmentBuffer`
- **`TraversalSegment` (`public readonly struct`):**
  - `int Index`, `TraversalKind Kind`, `int LinkId`, `int ExecutorId`, `byte AreaId`
  - `Vector2 StartPosition`, `Vector2 EndPosition`
  - `Vector2 StartNormal`, `Vector2 EndNormal`
  - `int StartSpanId`, `int EndSpanId`
  - `float Length` (`Vector2.Distance(StartPosition, EndPosition)`)
  - `bool IsLinearSurfaceMotion => Kind == TraversalKind.Walk || Kind == TraversalKind.Step;`
  - `bool RequiresExternalExecutor => !IsLinearSurfaceMotion;`
- **`TraversalSegmentBuffer` (`public sealed class`):**
  - Переиспользуемый буфер (`List<TraversalSegment>` + массив префиксных/суффиксных длин `float[] _remainingFromSegmentEnd` для $O(1)$ расчёта `RemainingDistance`).
  - `TraversalSegmentBuilder.Build(NavigationPathResult path, SurfaceGraph graph, TraversalSegmentBuffer destination)` — заполняет сегменты из `path.Waypoints[i] -> path.Waypoints[i + 1]` без аллокаций (после warmup).

#### 3.2.2. Zero-GC `TraversalStateMachine`
- **`TraversalState` (`public enum : byte`):**
  `Idle = 0`, `Pending = 1`, `Approaching = 2`, `Executing = 3`, `Completed = 4`, `Failed = 5`, `Cancelled = 6`, `TimedOut = 7`.
- **`TraversalOutcome` (`public enum : byte`):**
  `Completed = 0`, `Failed = 1`, `Cancelled = 2`, `TimedOut = 3`.
- **`ActiveTraversalInfo` (`public readonly struct`):**
  `int ExecutionToken`, `TraversalState State`, `TraversalSegment Segment`, `float ElapsedSeconds`, `float TimeoutSeconds`, `bool IsActive`.
- **Граф допустимых переходов и жёсткие инварианты (разд. 8 плана):**
  ```text
  Idle ──(QueueSegment)──► Pending
                             │
                ┌────────────┴────────────┐
                ▼ (dist > arrivalRadius)  ▼ (dist <= arrivalRadius)
           Approaching ──(arrived)──► Executing (allocates ExecutionToken = ++_nextToken)
                │                         │
                │ (Cancel)     ┌──────────┼──────────┬──────────┐
                ▼              ▼          ▼          ▼          ▼
            Cancelled      Completed   Failed   Cancelled   TimedOut
  ```
  1. **Защита от двойного завершения:** `TryComplete(int executionToken)` и `TryFail(int executionToken)` возвращают `true` и инициируют исход **строго один раз** — только если `State == TraversalState.Executing` И `executionToken == ActiveToken`. Повторный вызов, вызов после `Cancel()` или вызов со старым токеном — безопасный no-op (`return false`), не меняющий состояние и не генерирующий повторное событие.
  2. **Атомарная отмена в прыжке (`Cancel()`):** если `State` равен `Pending`, `Approaching` или `Executing`, немедленно инкрементируется барьер токена (старый `ExecutionToken` становится недействительным), `State` переходит в `Cancelled`, и возвращается флаг `wasExecuting` + отменённый `executionToken`, чтобы агент немедленно вызвал `adapter.CancelTraversal(token)`.
  3. **Тайм-аут:** на каждом `Tick(deltaTime)` в состоянии `Executing` увеличивается `ElapsedSeconds`; при `TimeoutSeconds > 0f && ElapsedSeconds >= TimeoutSeconds` состояние атомарно переходит в `TimedOut`, старый токен инвалидируется, адаптер получает `CancelTraversal(token)`, и срабатывает политика восстановления.

#### 3.2.3. `SurfacePathFollower` и `RepathScheduler`
- **`SurfaceFollowCommandKind` (`public enum : byte`):**
  `None = 0`, `MoveAlongSurface = 1`, `StartTraversal = 2`, `ContinueTraversal = 3`, `CancelTraversal = 4`, `Arrived = 5`, `RequestReplan = 6`.
- **`SurfaceFollowCommand` (`public readonly struct`):**
  `SurfaceFollowCommandKind Kind`, `Vector2 DesiredDirection`, `Vector2 DesiredSurfaceNormal`, `Vector2 TargetPoint`, `float RemainingDistance`, `TraversalKind CurrentKind`, `ActiveTraversalInfo Traversal`.
- **`TraversalFailurePolicy` (`public enum : byte`):**
  `ReplanImmediately = 0`, `ReplanAfterCooldown = 1`, `StopOnFailure = 2`.
- **`SurfacePathFollower` (`public sealed class`, 0 B GC):**
  - Хранит `TraversalSegmentBuffer`, индекс активного сегмента, `TraversalStateMachine`, параметры `WaypointArrivalRadius` (по умолчанию `0.12f`), `LinkApproachRadius` (по умолчанию `0.15f`), `DefaultTraversalTimeoutSeconds` (по умолчанию `5.0f`), `FailurePolicy`, `FailureReplanCooldownSeconds` (`0.25f`).
  - `SetPath(NavigationPathResult path, SurfaceGraph graph)`: если сейчас `Executing`, сначала безопасно отменяет активный манёвр; загружает новые сегменты в буфер.
  - `SurfaceFollowCommand Tick(Vector2 currentPosition, float deltaTime)`:
    - Для `Walk`/`Step`: ведёт агента к `EndPosition` текущего сегмента, вычисляя единичную касательную `DesiredDirection` и целевую `DesiredSurfaceNormal` (поддерживает 0° пол, 90° стену и 180° потолок), переходит к следующему сегменту при достижении `WaypointArrivalRadius` и выдаёт `Arrived` на последнем сегменте.
    - Для `Jump`/`Drop`/`Climb`/`Ladder`/`RidePlatform`/`Teleport`/`Custom`: переводит `TraversalStateMachine` через `Approaching` (подводит к `StartPosition`) → `Executing` (выдаёт `StartTraversal` ровно 1 кадр) → `ContinueTraversal` пока адаптер не вызовет `NotifyTraversalCompleted(token)` или `NotifyTraversalFailed(token)` (либо не сработает `TimedOut`).
    - После `Completed`: мгновенно переходит к следующему сегменту маршрута (или `Arrived`).
    - После `Failed`/`TimedOut`: применяет `FailurePolicy` (`RequestReplan` сразу или после cooldown, либо `None`/stop).
  - `RemainingDistance`: точный остаток пути (`Vector2.Distance(currentPosition, segment.EndPosition) + suffixRemaining`), $O(1)$, 0 B GC.
- **`RepathPolicy` (`public readonly struct`) и `RepathScheduler` (`public sealed class`, 0 B GC):**
  - `MinRepathIntervalSeconds` (по умолчанию `0.15f`) — минимальный интервал между повторными запусками A\* при частых `SetDestination`;
  - `DestinationChangeThreshold` (по умолчанию `0.25f` world units) — порог смещения цели, ниже которого повторный A\* не запрашивается, если путь уже актуален;
  - `DeferDuringActiveTraversal` (по умолчанию `true`) — откладывает реплан до завершения текущего `Executing`-манёвра, если не запрошена принудительная отмена;
  - `RequestDestination(Vector2 destination)` / `ForceRepath()` / `ShouldRepathNow(float deltaTime, bool hasValidPath, bool isExecutingTraversal, out Vector2 targetDestination)` — чистая детерминированная логика, гарантирующая, что частый вызов `SetDestination` каждый кадр **не запускает A\* каждый `Update`**.

---

### 3.3. Публичный Unity Runtime API (`PlatformNavigation2D.Unity`, задача `#27`)

#### 3.3.1. `NavigationModifier2D : MonoBehaviour` (`Runtime/Unity/Components/`)
- Поля: `[SerializeField] private int _areaId = 0;` (`[Range(0, 31)]`), `[SerializeField] private bool _overrideArea = true;`, `[SerializeField] private bool _ignoreFromNavigation = false;`, `[SerializeField] private bool _applyToChildren = true;`.
- `Collider2DSourceAdapter` при сборе коллайдеров разрешает ближайший активный `NavigationModifier2D` на коллайдере или его предке (с `ApplyToChildren == true`): если `IgnoreFromNavigation`, коллайдер исключается; если `OverrideArea`, применяется `modifier.AreaId` вместо базового `NavigationSurface2D.AreaId`.
- Изменение параметров `NavigationModifier2D` меняет `AreaId` / набор источников → автоматически отражается в `SourceInputHash` и `IsBakeStale`.

#### 3.3.2. `NavigationLink2D : MonoBehaviour` (`Runtime/Unity/Components/`)
- Поля (все редактируются через `SerializedProperty` и `Handles` в `#28`):
  - `_startOffset` (`Vector2`, по умолчанию `(-1, 0)`), `_endOffset` (`Vector2`, по умолчанию `(1, 0)`) — локальные координаты относительно `transform`;
  - `_traversalKind` (`TraversalKind`, по умолчанию `Jump`), `_isBidirectional` (`bool`, по умолчанию `true`), `_areaId` (`0..31`), `_costMultiplier` (`>= 1f`, по умолчанию `1f`), `_costOverride` (`0f` = авто), `_isNonMetric` (`bool`), `_maxAnchorSnapDistance` (`1.5f`), `_maxAllowedAgentRadius` (`0f` = без лимита), `_maxAllowedAgentHeight` (`0f` = без лимита), `_requiredCapabilities` (`TraversalCapabilities`), `_executorId` (`int`), `_linkEnabled` (`bool`, по умолчанию `true`), `_validationPolicy`.
- Методы и свойства: `WorldStart`, `WorldEnd`, `LinkEnabled` (при изменении в PlayMode вызывает `NavigationWorld2D.SetLinkEnabledBySourceId(GetInstanceID(), value)` за $O(1)$ без ребэйка), `ToRawLink()`.
- `NavigationSurface2D` собирает активные `NavigationLink2D` (из иерархии или явно назначенного списка, аналогично коллайдерам), передаёт их в `SurfaceGraphBuilder` при Bake и в `BakeHashCalculator` для `IsBakeStale`.

#### 3.3.3. `IMovementAdapter2D` и `KinematicSurfaceAdapter2D` (`Runtime/Unity/Adapters/`)
- **`IMovementAdapter2D`:**
  ```csharp
  public interface IMovementAdapter2D
  {
      Vector2 CurrentPosition { get; }
      bool IsExecutingTraversal { get; }
      void MoveAlongSurface(in SurfaceFollowCommand command, float deltaTime);
      void StopMovement();
      void BeginTraversal(in ActiveTraversalInfo traversal, Action<int> onCompleted, Action<int> onFailed);
      void TickTraversal(in ActiveTraversalInfo traversal, float deltaTime);
      void CancelTraversal(int executionToken);
  }
  ```
- **`KinematicSurfaceAdapter2D : MonoBehaviour, IMovementAdapter2D`:**
  - Работает напрямую через `transform.position` / `transform.up` — **не требует `Rigidbody2D`!**
  - Параметры: `MoveSpeed` (`4f`), `StepSpeed` (`3.5f`), `JumpSpeed` (`5.5f`), `JumpArcHeight` (`1.2f`), `DropGravity` (`20f`), `ClimbSpeed` (`3f`), `AlignUpToSurfaceNormal` (`false` для наземных, `true` для ползунов по стенам/потолку).
  - Полностью zero-GC, безопасно отменяет текущий манёвр в `CancelTraversal(int executionToken)` и гарантированно не вызывает `onCompleted`/`onFailed` после отмены.

#### 3.3.4. `NavigationAgent2D : MonoBehaviour` (`Runtime/Unity/Components/`)
- **Публичный API (разд. 11 плана):**
  - Свойства: `AgentType` (`NavigationAgentType2D`), `World` (`NavigationWorld2D`), `AreaMask` (`int`), `PathStatus`, `RemainingDistance`, `HasPath`, `IsStopped`, `CurrentTraversal` (`ActiveTraversalInfo`), `Destination` (`Vector2`), `CurrentPath` (`NavigationPathBuffer2D`, read-only view), `RepathPolicy`, `FailurePolicy`.
  - Методы: `SetDestination(Vector2 destination)`, `TryGetPath(NavigationPathBuffer2D destinationBuffer)`, `Stop()`, `Resume()`, `CancelTraversal()`, `ReportTraversalFailed()`, `SetMovementAdapter(IMovementAdapter2D adapter)`.
  - События:
    - `public event Action<NavigationAgent2D, PathStatus> PathCalculated;`
    - `public event Action<NavigationAgent2D, ActiveTraversalInfo> TraversalStarted;`
    - `public event Action<NavigationAgent2D, ActiveTraversalInfo, TraversalOutcome> TraversalFinished;`
    - `public event Action<NavigationAgent2D> PathInvalidated;`
- **Обязательная чистота `Update` и Zero-GC (`CodingStandards.md` разд. 5):**
  - Делегаты `_onAdapterCompleted` / `_onAdapterFailed`, `NavigationPathBuffer2D` и `SurfacePathFollower` создаются/кэшируются **один раз в `Awake`**.
  - `Update()` содержит только 4–5 строк оркестрации (`if (!CanTickAgent()) return; float dt = Time.deltaTime; CheckGraphInvalidation(); ProcessScheduledRepath(dt); StepPathFollowing(dt);`) и даёт **строго 0 B GC/frame в steady-state**.
  - Статический реестр `ActiveAgents` для Editor Runtime Gizmos (`#28`) очищается через `[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]` (поддержка disabled domain reload).

#### 3.3.5. Дополнение `NavigationWorld2D` (`Runtime/Unity/World/`)
- Добавляются:
  - `bool SetLinkEnabledBySourceId(int linkSourceId, bool enabled)` — обновляет состояние линка во всех закэшированных `SurfaceGraph` (0 B GC, инкрементирует `TopologyVersion`);
  - `bool TryGetGraphTopologyVersion(NavigationAgentType2D agentType, out int topologyVersion, out int bakeRevision)` — позволяет `NavigationAgent2D` проверять устаревание пути за $O(1)$ с 0 B GC;
  - поддержка сбора `NavigationLink2D` в fallback-режиме (`AllowRuntimeGraphFallback`).

---

### 3.4. Архитектурные рамки `#13` Interactive Example Showcase (`PlatformNavigation2D.Samples`)

Подтверждается двухступенчатая схема из [AssemblyLayout.md](../architecture/AssemblyLayout.md) (разд. 5):
- **Рабочая сборка:** `NavMesh2D/Assets/Samples/PlatformNavigation2D/PlatformNavigation2D.Samples.asmdef` (`rootNamespace: PlatformNavigation2D.Samples`, ссылки на `PlatformNavigation2D.Core`, `PlatformNavigation2D.Unity` и опционально `Unity.InputSystem`). **Никаких** `InternalsVisibleTo` и **никаких** обратных ссылок из библиотеки в `Samples`.
- **Состав демо-сцены `InteractiveShowcase.unity`:**
  1. `Scripts/Player/SamplePlayerController2D.cs` (`PlatformNavigation2D.Samples.Player`): управляемый игрок (бег, прыжок, спуск/падение, опциональная клавиша переключения одного `NavigationLink2D` в живом геймплее для демонстрации `PathInvalidated` + реплана).
  2. `Scripts/AI/SampleNpcBrain2D.cs` (`PlatformNavigation2D.Samples.AI`): лёгкий витринный демо-AI (патруль/преследование игрока через публичный `NavigationAgent2D.SetDestination` с debounce) для всех 4 архетипов NPC на одном объединённом уровне (склоны, узкий туннель `1.0`, широкий обход `3.0`, разрыв с `Jump`/`Drop` линками, замкнутый потолочный контур):
     - **Ground Walker** (`Agent_GroundWalker`) — ходит по полу/склонам и проходит узкий туннель;
     - **Agile Jumper** (`Agent_AgileJumper`) — прыгает и спрыгивает по `NavigationLink2D` (`Jump`/`Drop`);
     - **Heavy Brute** (`Agent_HeavyBrute`) — обходит узкий туннель по широкому маршруту из-за clearance (`Height = 1.80`);
     - **Wall / Ceiling Crawler** (`Agent_WallCeilingCrawler`) — движется по стенам (`90°`) и потолку (`180°`).
  3. `Scripts/Adapters/` (`PlatformNavigation2D.Samples.Adapters`): примеры пользовательских реализаций `IMovementAdapter2D` (вкл. компенсацию гравитации и адгезию для `Wall / Ceiling Crawler` и физический/дуговой прыжок), демонстрирующие независимость библиотеки от контроллера.
  4. `Scripts/UI/SampleShowcaseHud.cs` (`PlatformNavigation2D.Samples.UI`): наглядный HUD со статусами всех 4 NPC (`PathStatus`, `CurrentTraversal`, `RemainingDistance`) и переключателем runtime-визуализации путей.
- **Упаковка UPM (задачи `#13` + `#29`):** после стабилизации и PlayMode-проверки самодостаточная папка экспортируется в `NavMesh2D/Packages/com.platformnavigation2d/Samples~/InteractiveShowcase/` и регистрируется в секции `"samples"` файла `package.json` в задаче `#29`.

---

## 4. Последствия

### Позитивные
- Полностью закрывается веха **M3 (Traversal & Runtime API)** при строгом соблюдении `0 B GC/query` и `0 B GC/frame` в steady-state.
- Исключены гонки и двойное завершение при отмене прыжка (`ExecutionToken` + атомарный `Cancel()`), а частые `SetDestination` не вызывают A\* каждый кадр (`RepathScheduler`).
- Агент полностью независим от `Rigidbody2D`, а все алгоритмы `Core.Traversal` тестируются в EditMode без создания сцен.
- Сохранена 100% обратная совместимость с 73 тестами и `Golden_06_BakeAsset.asset` Спринта 2.

### Компромиссы и ограничения
- Автоматическая генерация `Jump`/`Drop` линков и динамические движущиеся платформы с изменяемыми мировыми якорями остаются за рамками M3 (ручные `NavigationLink2D` + `IJumpReachabilityValidator` в M3; динамические острова и якоря в M4).
- Полноценный reusable NPC AI (perception / behavior tree) остаётся отдельной вехой M6; `PlatformNavigation2D.Samples.AI` служит исключительно витринным примером использования публичного API.

---

## 5. Затронутые роли и контракты

| Роль | Обязательства по ADR-006 |
|---|---|
| `core` (`#25`, `#26`) | В `#25`: `TraversalCapabilities`, `RawOffMeshLink2D`, `OffMeshLink2D`, `OffMeshLinkValidationCode`, `IJumpReachabilityValidator`/`ParabolicJumpReachabilityValidator`, привязка якорей и `SetLinkEnabled`/`TopologyVersion`/`HasActiveNonMetricEdges` в `SurfaceGraph`, `LinkId` в `GraphEdge`/`PathWaypoint`, обратно совместимая сериализация `SerializedOffMeshLink2D`/`_linkIndexPlusOne`. В `#26`: `Core.Traversal` (`TraversalSegment`, `TraversalSegmentBuffer`, `TraversalSegmentBuilder`, `TraversalState`, `TraversalOutcome`, `ActiveTraversalInfo`, `TraversalStateMachine`, `SurfaceFollowCommand`, `SurfacePathFollower`, `RepathPolicy`, `RepathScheduler` — все 0 B GC). |
| `unity` (`#27`, `#13`) | В `#27`: `NavigationModifier2D`, `NavigationLink2D`, `IMovementAdapter2D`, `KinematicSurfaceAdapter2D` (без `Rigidbody2D`), `NavigationAgent2D` (чистый оркестратор `Update`, 0 B GC/frame, события и lifecycle), `SetLinkEnabledBySourceId` в `NavigationWorld2D`, `Golden_07_TraversalLinksAndDrops.unity`. В `#13`: `InteractiveShowcase.unity`, `SamplePlayerController2D`, 4 архетипа NPC (`SampleNpcBrain2D`), адаптеры в `PlatformNavigation2D.Samples.Adapters`, HUD и экспорт в `Samples~/InteractiveShowcase/`. |
| `editor` (`#28`) | `NavigationLink2DEditor` (`Handles` якорей + `Undo` + snap preview), `NavigationAgent2DEditor` (live PlayMode диагностика + кнопки управления), режимы `Links` (дуги `Jump`, стрелки `Drop`, пунктир `Teleport`, шевроны `OneWay`, `Disabled`) и `Runtime` (активные пути и `CurrentTraversal`, 0 B GC на `Repaint`). |
| `architect` (`#29`) | После готовности `Samples~/InteractiveShowcase/` зарегистрировать `"samples"` в `package.json`, обновить `README.md`, `Documentation~/` и `CHANGELOG.md`. |
| `qa` (`#30`) | Расширить `DijkstraOracle` на `OffMeshLink2D` и `SetLinkEnabled`; покрыть EditMode/PlayMode тестами `TraversalStateMachine` (нет двойного завершения, атомарная отмена в прыжке, тайм-аут, восстановление после `Failed`, debounce `RepathScheduler`), `NavigationAgent2D` без `Rigidbody2D`, односторонний `Drop`, **жёсткий замер `0 B GC/frame` в steady-state path following** и интеграционный PlayMode-прогон `InteractiveShowcase.unity`. |
