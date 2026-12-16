# План реализации Спринта 3 (`unity`): `#27` (M3.3 Unity Runtime) и `#13` (Interactive Showcase)

**Основание:** `docs/adr/ADR-006-traversal-links-state-machine-and-agent-api.md`, `docs/architecture/AssemblyLayout.md`, `docs/architecture/CodingStandards.md`, issues `#27` и `#13`.  
**Зависимости:** готовые контракты `core` из `#25` (`Core.Graph` / `Core.Profiles` / `Core.Serialization` — `TraversalCapabilities`, `RawOffMeshLink2D`, `OffMeshLink2D`, `SetLinkEnabled`, `TopologyVersion`) и `#26` (`Core.Traversal` — `TraversalSegment`, `TraversalStateMachine`, `SurfacePathFollower`, `RepathScheduler`).

---

## Часть 1 — Задача `#27` (M3.3 Unity Runtime + `Golden_07`)

### 1.1. Новые и обновляемые файлы в `NavMesh2D/Packages/com.platformnavigation2d/Runtime/Unity/`
1. **`Components/NavigationModifier2D.cs`** (`PlatformNavigation2D.Unity.Components`):
   - Поля: `_areaId` (`[Range(0, 31)]`), `_overrideArea` (`true`), `_ignoreFromNavigation` (`false`), `_applyToChildren` (`true`).
   - Свойства `AreaId`, `OverrideArea`, `IgnoreFromNavigation`, `ApplyToChildren`, `OnValidate()` (clamp `0..31`), без `Update`.
2. **`Components/NavigationLink2D.cs`** (`PlatformNavigation2D.Unity.Components`):
   - Поля (`SerializedProperty`-дружественные для `NavigationLink2DEditor` в `#28`): `_startOffset`, `_endOffset`, `_traversalKind` (`Jump`), `_isBidirectional` (`true`), `_areaId`, `_costMultiplier` (`>= 1f`), `_costOverride` (`0f`), `_isNonMetric`, `_maxAnchorSnapDistance` (`1.5f`), `_maxAllowedAgentRadius`, `_maxAllowedAgentHeight`, `_requiredCapabilities`, `_executorId`, `_linkEnabled` (`true`), `_validationPolicy`.
   - Свойства `WorldStart`, `WorldEnd`, `LinkEnabled` (в PlayMode вызывает `NavigationWorld2D.Active?.SetLinkEnabledBySourceId(GetInstanceID(), value)` за $O(1)$ без ребэйка), метод `ToRawLink()`.
   - `OnEnable` / `OnDisable` (безопасное уведомление активного мира при смене активности в PlayMode), `OnValidate` (валидация диапазонов).
3. **`Adapters/Collider2DSourceAdapter.cs`** (расширение):
   - Разрешение ближайшего активного `NavigationModifier2D` на коллайдере или предках (с `ApplyToChildren == true`): `IgnoreFromNavigation` исключает коллайдер; `OverrideArea` подменяет `areaId` до формирования `Raw*Source2D` (автоматически попадает в `SourceInputHash` и `IsBakeStale`).
   - Сбор активных `NavigationLink2D` из иерархии в переиспользуемый буфер `List<RawOffMeshLink2D>` и передача в `BakeHashCalculator` / `SurfaceGraphBuilder` (с сохранением 100% обратной совместимости вызовов без линков).
4. **`World/NavigationAgentType2D.cs`** (обновление):
   - Добавить `[SerializeField] private TraversalCapabilities _traversalCapabilities` (с дефолтом `TraversalCapabilities.All` для обратной совместимости + передача в `AgentProfile` и `ApplyPreset`).
   - Обновить 4 ассета пресетов в `NavMesh2D/Assets/Settings/Navigation/` согласно ADR-006 разд. 3.1.1:
     - `Agent_GroundWalker`: `Drop | Teleport`;
     - `Agent_AgileJumper`: `Jump | Drop | Teleport`;
     - `Agent_HeavyBrute`: `Drop | Teleport`;
     - `Agent_WallCeilingCrawler`: `Drop | Climb | Teleport`.
5. **`Components/NavigationSurface2D.cs`** (обновление):
   - Сбор `NavigationLink2D` (дочерние при `_includeChildren` + опциональный явный список `_links`), передача в `ComputeCurrentSourceHash` и `BuildBakedData` (в `SurfaceGraphBuilder` с линками).
6. **`World/NavigationWorld2D.cs`** (обновление):
   - `bool SetLinkEnabledBySourceId(int linkSourceId, bool enabled)` — $O(1)$ обновление по кэшированным графам без аллокаций;
   - `bool TryGetGraphTopologyVersion(NavigationAgentType2D agentType, out int topologyVersion, out int bakeRevision)` — 0 B GC проверка устаревания пути для `NavigationAgent2D`;
   - поддержка линков в fallback-сборке `AllowRuntimeGraphFallback`.
7. **`Adapters/IMovementAdapter2D.cs`** и **`Adapters/KinematicSurfaceAdapter2D.cs`** (`PlatformNavigation2D.Unity.Adapters`):
   - `IMovementAdapter2D` точно по контракту ADR-006 разд. 3.3.3.
   - `KinematicSurfaceAdapter2D : MonoBehaviour, IMovementAdapter2D` — чистый кинематический адаптер через `transform.position` / `transform.up` (без `Rigidbody2D`!), поддерживает `Walk`, `Step`, параболический `Jump`, `Drop`, `Climb`/`Ladder`, мгновенный `Teleport`, флаг `AlignUpToSurfaceNormal` (для стен/потолка), строгая защита `executionToken` при `CancelTraversal`, 0 B GC.
8. **`Components/NavigationAgent2D.cs`** (`PlatformNavigation2D.Unity.Components`):
   - Публичный API точно по ADR-006 разд. 3.3.4 (`SetDestination`, `TryGetPath`, `Stop`, `Resume`, `CancelTraversal`, `ReportTraversalFailed`, `SetMovementAdapter`, события `PathCalculated`, `TraversalStarted`, `TraversalFinished`, `PathInvalidated`, свойства `AgentType`, `World`, `AreaMask`, `PathStatus`, `RemainingDistance`, `HasPath`, `IsStopped`, `CurrentTraversal`, `Destination`, `CurrentPath`, `RepathPolicy`, `FailurePolicy`).
   - Статический реестр `ActiveAgents` с очисткой в `[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]`.
   - Кэширование делегатов `_onAdapterCompleted` / `_onAdapterFailed`, `NavigationPathBuffer2D`, `SurfacePathFollower`, `RepathScheduler` в `Awake` → `Update()` строго 4–5 строк оркестратора и **0 B GC/frame в steady-state**.

### 1.2. Эталонная сцена `Golden_07_TraversalLinksAndDrops.unity`
- Папка `NavMesh2D/Assets/Scenes/Golden/`:
  - `Golden_07_TraversalLinksAndDrops.unity` + `Golden_07_BakeAsset.asset`:
    - Левая, центральная и правая платформы на разных высотах с разрывами;
    - Двусторонний `NavigationLink2D` (`Jump`) между левой и центральной платформой;
    - Односторонний высокий `NavigationLink2D` (`Drop`, `IsBidirectional = false`) с высокой площадки вниз;
    - Опциональный `NavigationLink2D` (`Teleport`) для проверки неметрических рёбер и `SetLinkEnabled`;
    - Зона повышенной стоимости (`NavigationModifier2D` с `AreaId = 1` / `"Difficult"` из `DefaultAreaCatalog.asset`) на коротком пути с более дешёвым обходом;
    - `NavigationSurface2D` со всеми 4 пресетами + `NavigationWorld2D` + запечённый `Golden_07_BakeAsset.asset` (`IsBakeStale == false`).

### 1.3. Верификация `#27`
- `refresh_unity` + `read_console` (0 ошибок/предупреждений).
- Живая проверка в Unity 6: `Golden_07` (запечённые линки, `AgileJumper` прыгает через разрыв, `GroundWalker` не использует `Jump`-линк, `Drop` односторонний, `SetLinkEnabledBySourceId` мгновенно переключает проходимость, `NavigationModifier2D` меняет `AreaId`), `NavigationAgent2D` + `KinematicSurfaceAdapter2D` без `Rigidbody2D`, 0 B GC/frame в steady-state.
- Полный прогон EditMode + PlayMode тестов (`run_tests`), освобождение брони `unity`.

---

## Часть 2 — Задача `#13` (Interactive Showcase в `PlatformNavigation2D.Samples` + экспорт в `Samples~/`)

### 2.1. Строгая изоляция (`AssemblyLayout.md` разд. 5)
- Рабочая папка: `NavMesh2D/Assets/Samples/PlatformNavigation2D/` (сборка `PlatformNavigation2D.Samples`, **только публичный API** `PlatformNavigation2D.Core` и `PlatformNavigation2D.Unity`, опционально `Unity.InputSystem` при наличии в `PlatformNavigation2D.Samples.asmdef` — без обратной зависимости из библиотеки).
- После PlayMode-проверки синхронизация самодостаточной копии в `NavMesh2D/Packages/com.platformnavigation2d/Samples~/InteractiveShowcase/` (регистрация `"samples"` в `package.json` остаётся за `architect` в `#29`).

### 2.2. Скрипты Showcase (строго по `CodingStandards.md`, шапка `com.platformnavigation2d (Samples)`)
1. `Scripts/Player/SamplePlayerController2D.cs` (`PlatformNavigation2D.Samples.Player`):
   - Чистый 2D-контроллер игрока (движение, прыжок, спуск/падение, клавиша переключения демонстрационного `NavigationLink2D` для живой демонстрации `PathInvalidated` + реплана, поддержка нового Input System / fallback `Input` через аккуратный метод чтения ввода без простыни в `Update`).
2. `Scripts/Adapters/SampleCrawlerMovementAdapter2D.cs` и `Scripts/Adapters/SamplePhysicsJumpAdapter2D.cs` (`PlatformNavigation2D.Samples.Adapters`):
   - Эталонные пользовательские реализации `IMovementAdapter2D`:
     - `SampleCrawlerMovementAdapter2D` — компенсация гравитации (`Rigidbody2D.gravityScale = 0` или кинематическая адгезия) и плавный поворот к `DesiredSurfaceNormal` (`0° → 90° → 180°`);
     - `SamplePhysicsJumpAdapter2D` — демонстрация интеграции с физическим/дуговым прыжком и drop-линками.
3. `Scripts/AI/SampleNpcBrain2D.cs` (`PlatformNavigation2D.Samples.AI`):
   - Лёгкий демо-AI (`Patrol` / `ChasePlayer` через `NavigationAgent2D.SetDestination` с переключением режима и чистой декомпозицией).
4. `Scripts/UI/SampleShowcaseHud.cs` (`PlatformNavigation2D.Samples.UI`) и `Scripts/UI/SampleRuntimePathVisualizer2D.cs`:
   - Наглядный HUD со статусами всех 4 архетипов NPC (`PathStatus`, `CurrentTraversal`, `RemainingDistance`, состояние переключаемого линка) и переключателем runtime-линий путей.

### 2.3. Сцена и префабы Showcase
- `Scenes/InteractiveShowcase.unity` (+ запечённый `InteractiveShowcaseBake.asset`):
  - Объединённый 2D-уровень с читаемыми спрайтами/геометрией: пологие и крутые склоны, узкий туннель (`1.0` ед.) с широким обходом (`3.0` ед.), разрывы с `Jump`/`Drop` линками (один переключаемый игроком), замкнутый контур «пол → стена → потолок»;
  - Префабы в `Prefabs/`: `Player`, `NPC_GroundWalker`, `NPC_AgileJumper`, `NPC_HeavyBrute`, `NPC_WallCeilingCrawler`.
- Проверка в Unity 6: чистая компиляция, PlayMode-симуляция на `InteractiveShowcase.unity` (0 ошибок/предупреждений, все 4 NPC строят и проходят свои маршруты, 0 обратных ссылок из библиотеки), копирование в `Samples~/InteractiveShowcase/`.
