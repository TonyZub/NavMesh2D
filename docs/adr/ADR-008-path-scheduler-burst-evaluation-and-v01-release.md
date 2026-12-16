# ADR-008: PathRequestScheduler, Jobs/Burst Evaluation (M0–M4 Data), NavigationSettings2D / NavigationDebug2D, Navigation2DWindow & v0.1.0 Release Baseline

**Статус:** Принято (Спринт 5 / M5 — Release Candidate `0.1.0`)  
**Дата:** 2026-12-16  
**Связанные разделы плана:** Разделы 2, 10, 11, 12, 14, 15, 16, 18 (вопросы 9, 10) [PlatformNavigation2D_Development_Plan.md](../PlatformNavigation2D_Development_Plan.md)  
**Связанные документы:** [ADR-004](ADR-004-static-bake-and-extended-colliders.md), [ADR-005](ADR-005-surface-graph-clearance-and-astar.md), [ADR-006](ADR-006-traversal-links-state-machine-and-agent-api.md), [ADR-007](ADR-007-dynamic-world-islands-obstacles-and-invalidation.md), [AssemblyLayout.md](../architecture/AssemblyLayout.md), [CodingStandards.md](../architecture/CodingStandards.md)  
**Затронутые роли:** `core`, `unity`, `editor`, `qa`, `architect`, `harness`

---

## 1. Контекст

По итогам Спринтов 1–4 (`107/107` зелёных EditMode + PlayMode тестов, `0` ошибок/предупреждений в Unity `6000.3.10f1`) полностью реализованы вехи **M0–M4** и витрина **`#13` Interactive Showcase**. Для завершения финальной вехи основного плана **M5 (Performance, Editor Window `Navigation 2D`, API Stability & Release Candidate `0.1.0`)** необходимо принять и зафиксировать четыре инженерных решения:

1. **Оценка необходимости `Unity.Burst` / `Unity.Jobs` / `Unity.Collections` / `Unity.Mathematics` в `0.1.0`** на основе фактических замеров M0–M4.
2. **Контракт бюджетированного zero-GC `PathRequestScheduler` (`Core.Search`), `SurfaceGraph.EstimateMemoryBytes()`, `NavigationSettings2D` и `NavigationDebug2D` (`Runtime/Unity`)** для масштабирования на `500–1000` агентов без спайка одного кадра.
3. **Спецификация центрального окна редактора `Navigation2DWindow` (`Window -> AI -> Navigation 2D`) и `NavigationWorld2DEditor`**.
4. **Матрица стабильности публичного API `0.1.0` и эталонный публичный Benchmark Suite** (закрытие вопросов 9 и 10 раздела 18 плана разработки).

---

## 2. Анализ замеров M0–M4 и решение по Jobs / Burst

### 2.1. Фактические baseline-метрики (`Unity 6000.3.10f1`, WindowsEditor `Mono`, i7-14700KF)

| Этап | Сценарий | p50 | p95 | p99 | Steady-State GC |
|---|---|---:|---:|---:|---:|
| M0 | `M0_ComplexPolygon224v` (bake-time, 500 runs) | `0.6447 ms` | `0.6950 ms` | `0.7822 ms` | **`0 B`** |
| M2 | `M2_PathfindingBaseline` (240 узлов, 478 рёбер, 1000 запросов) | `21.1 µs` | `49.1 µs` | `59.1 µs` | **`0 B`** |
| M3 | `M3_SteadyStateFollowing` (10 агентов / 100 агентов, 300 кадров) | `5.6 µs` / `65.1 µs` | `5.8 µs` / `78.1 µs` | `5.8 µs` / `95.7 µs` | **`0 B`** |
| M4 | `M4_IdleFlush` (1000 вызовов) | `0.0 µs` | `0.1 µs` | `0.2 µs` | **`0 B`** |
| M4 | `M4_DoorToggle` (переключение двери, 1000 вызовов) | `0.8 µs` | `0.8 µs` | `0.9 µs` | **`0 B`** |
| M4 | `M4_IslandMove` (сдвиг острова + мосты, 500 вызовов) | `4.5 µs` | `4.8 µs` | `6.1 µs` | **`0 B`** |
| M4 | `M4_MultiIslandAStar` (композитный мир, 500 запросов) | `3.5 µs` | `5.1 µs` | `5.9 µs` | **`0 B`** |

### 2.2. Рассмотренные варианты и решение по Burst/Jobs в `0.1.0`
- **Вариант A — Подключить `Unity.Burst` + `Unity.Collections` + `Unity.Mathematics` в обязательные `dependencies` `package.json` в `0.1.0`:**
  - *Плюсы:* потенциальное ускорение одиночного A\* на гигантских графах (`10,000+` узлов) и перенос на worker threads.
  - *Минусы:* добавляет 3 тяжёлых внешних пакета в `package.json`, усложняет жизненный цикл `NativeArray` (риск утечек при disabled domain reload / выгрузке сцен), увеличивает время компиляции проекта и **не устраняет главную причину спайка** при синхронной лавине `500` запросов в одном кадре, если нет планировщика бюджетов. При текущих `3.5–22.6 µs` на запрос A\* и `65 µs/frame` на `100` агентов запас до бюджета 60 FPS (`16.67 ms`) составляет **более двух порядков**.
- **Вариант B — Оставить `0.1.0` полностью без внешних runtime-зависимостей (только `com.unity.modules.physics2d`), решить всплески `500–1000` агентов бюджетированным zero-GC `PathRequestScheduler` и сохранить blittable/CSR-совместимость для опционального Burst-бэкенда `0.2.0+` (выбран):**
  - *Плюсы:* нулевые сторонние зависимости (максимальная переносимость UPM-пакета), гарантированная безопасность памяти при Domain Reload Disabled, полное устранение path-request stampede через лимит `MaxRequestsPerFrame` / `MaxBudgetMsPerFrame` и $O(1)$ коалесценцию. Все структуры CSR (`DirectedSurfaceSpan`, `WalkableSubspan`, `SurfaceNode`, `GraphEdge`, `UniformGrid2D`, `ObstacleBlocker2D`, `IslandTransform2D`) уже плоские и blittable-совместимые — при появлении подтверждённого кейса (`10,000+` узлов / `5,000+` агентов) опциональный пакет `com.platformnavigation2d.burst` подключается без ломки публичного API.

---

## 3. Решение

### 3.1. Zero-GC `PathRequestScheduler` и `EstimateMemoryBytes` (`PlatformNavigation2D.Core.Search` / `Core.Graph`, задача `#40`)

#### 3.1.1. Контракты тикетов, приоритетов и получателя
- **`PathRequestPriority` (`public enum : byte`):** `High = 0`, `Normal = 1`, `Low = 2`.
- **`PathRequestTicket` (`public readonly struct : IEquatable<PathRequestTicket>`):**
  - `public static readonly PathRequestTicket Invalid = default;`
  - `public int SlotIndex { get; }`
  - `public uint Generation { get; }` (`0u` — невалидный тикет; для любого активного тикета `>= 1u`, поэтому `default(PathRequestTicket).IsValid == false`).
  - `public bool IsValid => Generation != 0u;`
- **`IPathRequestReceiver` (zero-GC интерфейс доставки без замыканий и делегатов):**
  ```csharp
  public interface IPathRequestReceiver
  {
      void OnScheduledPathCompleted(PathRequestTicket ticket, NavigationPathResult result);
  }
  ```
- **`IPathWorldResolver` (zero-GC разрешение мульти-профильного мира для единого бюджета кадра в `NavigationWorld2D`):**
  ```csharp
  public interface IPathWorldResolver
  {
      bool TryResolveDynamicWorld(BakeHash128 profileHash, out DynamicNavigationWorld world);
  }
  ```
- **`PathSchedulerTelemetry` (`public readonly struct`):**
  `int PendingCount`, `int ProcessedInLastBatch`, `long CoalescedCount`, `long CancelledCount`, `long TotalCompletedCount`, `double LastBatchDurationMilliseconds`, `int Capacity`.

#### 3.1.2. Внутренняя структура и гарантии `0 B GC` (`PathRequestScheduler`)
- **Пул слотов `RequestSlot[] _slots`** (начальная ёмкость `DefaultInitialCapacity = 128`, расширение `2×` только при превышении в warmup):
  - Каждый слот хранит `RequesterId`, `PathRequest`, `PathRequestPriority`, `BakeHash128 ProfileHash`, `NavigationPathResult DestinationBuffer`, `IPathRequestReceiver Receiver`, опциональный `Action<PathRequestTicket, NavigationPathResult> Callback`, `uint Generation`, `byte State` (`Free = 0`, `Pending = 1`, `Executing = 2`), интрузивные индексы `PrevSlot` / `NextSlot`.
- **Три интрузивные двусвязные FIFO-очереди** (`_head[3]`, `_tail[3]` для `High`/`Normal`/`Low`) + интрузивный стек свободных слотов `_freeHead`:
  - $O(1)$ постановка, $O(1)$ извлечение по строгому приоритету с FIFO-справедливостью внутри одного приоритета, $O(1)$ произвольная отмена без «мёртвых» элементов в очереди.
- **$O(1)$ коалесценция по `RequesterId`:**
  - Предвыделенный словарь `Dictionary<int, int> _requesterToSlot` (емкость `initialCapacity`, обновление/удаление существующих слотов без аллокаций).
  - При `Enqueue(requesterId != 0, ...)`: если у данного `requesterId` уже есть слот в состоянии `Pending`, его `Request`, `ProfileHash`, `DestinationBuffer`, `Receiver`/`Callback` обновляются **на месте за $O(1)$** (при смене `Priority` слот переносится в нужный список за $O(1)$), увеличивается `CoalescedCount`, и возвращается тот же `PathRequestTicket`!
- **Мгновенная отмена:**
  - `bool CancelRequest(PathRequestTicket ticket)` (проверяет `ticket.IsValid && slot.State == Pending && slot.Generation == ticket.Generation`) и `bool CancelRequestsForRequester(int requesterId)`.
  - Слот мгновенно отцепляется из очереди, удаляется из `_requesterToSlot`, его `Generation` увеличивается (делая старый тикет недействительным) и возвращается в `_freeHead` за $O(1)$ и **`0 B GC`**.
- **Бюджетированное выполнение батча (`ProcessNextBatch`):**
  - Три чистых перегрузки (без `CS0121` по правилу C# 9.0 `ADR-004`):
    1. `int ProcessNextBatch(DynamicNavigationWorld world, int maxRequests, double maxMilliseconds = 0.0)`
    2. `int ProcessNextBatch(SurfaceGraph graph, int maxRequests, double maxMilliseconds = 0.0)`
    3. `int ProcessNextBatch(IPathWorldResolver worldResolver, int maxRequests, double maxMilliseconds = 0.0)`
  - Для измерения времени используется `Stopwatch.GetTimestamp()` и `Stopwatch.Frequency` (**0 B GC**, без `new Stopwatch()`).
  - Гарантия прогресса: при `PendingCount > 0` и `maxRequests >= 1` выполняется как минимум 1 запрос до проверки `maxMilliseconds` (чтобы отладочные тормоза кадра не заморозили очередь навсегда).
  - Защита от реентрантности: перед вызовом `FindPath` и `OnScheduledPathCompleted` слот освобождается (с инкрементом `Generation`), поэтому вызов `Enqueue` или `Cancel` прямо из колбэка завершения полностью безопасен.
  - `Warmup(int maxGraphNodeCount)` заранее прогревает внутренний `PathQueryContext`.

#### 3.1.3. Оценка памяти графа (`SurfaceGraph.EstimateMemoryBytes()` и `GraphMemoryEstimate`)
В `PlatformNavigation2D.Core.Graph` добавляется `GraphMemoryEstimate` (`public readonly struct`) и методы `SurfaceGraph.EstimateMemoryBytes()` / `SurfaceGraph.GetMemoryEstimate()` (а также `DynamicNavigationWorld.EstimateMemoryBytes()`):
- Вычисляется без reflection и без `Marshal.SizeOf` — по точным константным размерам структур (размер полей + накладные расходы массивов):
  - `SpansBytes`, `SubspansBytes`, `NodesBytes`, `EdgesBytes` (вкл. `NodeEdgeOffsets`), `LinksBytes`, `SpatialIndexBytes`, `TotalBytes`, а также удельные свойства `BytesPerSpan`, `BytesPerNode`, `BytesPerEdge`.

---

### 3.2. Unity Runtime: `NavigationSettings2D`, Scheduled-режим и `NavigationDebug2D` (задача `#41`)

1. **`PathExecutionMode` (`public enum : byte` в `PlatformNavigation2D.Unity.World`):**
   - `Immediate = 0` — синхронное выполнение A\* (по умолчанию; 100% обратная совместимость со всеми `107` существующими тестами).
   - `Scheduled = 1` — постановка запросов в бюджетированный `PathRequestScheduler` на `NavigationWorld2D`.
2. **`NavigationSettings2D : ScriptableObject`** (`Runtime/Unity/World/NavigationSettings2D.cs`):
   - `[CreateAssetMenu(fileName = "NavigationSettings2D", menuName = "Platform Navigation 2D/Navigation Settings 2D")]`
   - Поля (`OnValidate()` гарантирует безопасные диапазоны):
     - `PathExecutionMode ExecutionMode` (default `Immediate`)
     - `int MaxPathRequestsPerFrame` (default `32`, min `1`)
     - `float MaxPathBudgetMillisecondsPerFrame` (default `1.5f`, min `0f`, `0` = только лимит по числу запросов)
     - `int InitialSchedulerCapacity` (default `128`, min `16`)
     - Параметры стыковочных мостов (`MaxHorizontalGap`, `WalkMaxVerticalDelta`, `AllowAutoDropBridges`, `MaxAutoDropHeight`, `NodeReuseEpsilon`, `BroadphasePadding`) + `DynamicBridgeConfig ToBridgeConfig()`
     - `NavigationAreaCatalog2D DefaultAreaCatalog`
3. **`NavigationWorld2D` (`Runtime/Unity/World/NavigationWorld2D.cs`):**
   - Ссылка `[SerializeField] private NavigationSettings2D _settings;` + свойства `Settings`, `EffectiveExecutionMode`, `EffectiveMaxRequestsPerFrame`, `EffectiveMaxBudgetMilliseconds`, `SchedulerTelemetry`.
   - Реализует `IPathWorldResolver` и владеет одним `PathRequestScheduler` (единый бюджет на кадр для всех профилей!).
   - Чистый 3-строчный оркестратор `Update()` вызывает `ProcessScheduledPathRequests()`:
     - На первом guard clause `if (_scheduler.PendingCount == 0) return;` — **нулевые накладные расходы и `0 B GC` на спокойных кадрах и в режиме `Immediate`**.
     - При наличии ожидающих запросов выполняет `EnsureDynamicStateFlushedForCurrentFrame()`, затем `_scheduler.ProcessNextBatch(this, EffectiveMaxRequestsPerFrame, EffectiveMaxBudgetMilliseconds)`.
   - Публичные методы:
     - `PathRequestTicket EnqueuePathRequest(...)`
     - `bool CancelPathRequest(PathRequestTicket ticket)` / `bool CancelPathRequestsForRequester(int requesterId)`
     - `int ProcessScheduledRequestsNow(int maxRequests = -1, double maxMilliseconds = -1.0)`
     - `NavigationWorldTelemetrySnapshot CaptureTelemetrySnapshot()` (0 B GC readonly struct с `ActiveAgents`, `Islands`, `Bridges`, `Obstacles`, `WorldTopologyVersion`, `Scheduler`, `EstimatedMemoryBytes`).
4. **`NavigationAgent2D` (`Runtime/Unity/Components/NavigationAgent2D.cs`):**
   - Реализует `IPathRequestReceiver` (явная реализация, **0 B GC**).
   - Новые члены: `PathRequestPriority PathPriority` (default `Normal`), `bool IsPathPending`.
   - **Двойная буферизация в `Scheduled`-режиме:** агент хранит предаллоцированный `_scheduledPathBuffer` (создаётся один раз в `Awake`), поэтому пока тикет ждёт своей очереди, агент продолжает идти по действующему `_currentPath` без его порчи. При доставке результата `OnScheduledPathCompleted(ticket, result)` (с проверкой `ticket == _pendingTicket && !_isStopped && isActiveAndEnabled`) новый путь атомарно переносится в `_currentPath`, сбрасывается `_pendingTicket` и вызывается `PathCalculated`.
   - В `Stop()`, `OnDisable()`, `OnDestroy()` активный `_pendingTicket` немедленно отменяется через `world.CancelPathRequest(_pendingTicket)`.
5. **`NavigationDebug2D : MonoBehaviour`** (`Runtime/Unity/Components/NavigationDebug2D.cs`):
   - Лёгкий опциональный компонент runtime-оверлея (`AddComponentMenu("Platform Navigation 2D/Navigation Debug 2D")`):
     - Не определяет `Update()`; обновляет кешированный текстовый буфер не чаще `RefreshIntervalSeconds` (по умолчанию `0.25f`) при отрисовке `OnGUI` (при выключенном `ShowOverlay` — нулевые накладные расходы).
     - Отображает `ExecutionMode`, `ActiveAgents`, `Islands`, `Bridges`, `Obstacles`, `WorldTopologyVersion`, `Pending / Processed / Coalesced / Cancelled`, `LastBatchMs` и `EstimatedMemoryKB`.

---

### 3.3. Главное окно редактора `Navigation2DWindow` и `NavigationWorld2DEditor` (задача `#42`)

- **`Navigation2DWindow : EditorWindow`** (`Editor/Windows/Navigation2DWindow.cs`):
  - Пункты меню: **`Window/AI/Navigation 2D`** и **`Tools/Platform Navigation 2D/Navigation 2D Window`**.
  - 4 вкладки (переключатель `GUILayout.Toolbar`):
    1. **`Surfaces & Baking`:** таблица всех `NavigationSurface2D` в открытых сценах (имя, `Static`/`DynamicIsland`, статус `Up to date` / `Stale` / `Not Baked`, `Spans / Variants`, кнопки `Select`, `Frame`, `Bake`), пакетная панель **`Bake All Static`**, **`Bake All`**, **`Validate All`**, **`Clear All`** (с поддержкой `Undo`).
    2. **`Agent Types & Areas`:** поиск ассетов проекта (`NavigationAgentType2D`, `NavigationAreaCatalog2D`, `NavigationSettings2D`) через `AssetDatabase.FindAssets` (с кэшированием и кнопкой `Refresh`, без ежекадрового сканирования), просмотр параметров и кнопка **Preview in Scene View** (назначает профиль в `SurfaceDebugSettings`).
    3. **`Diagnostics`:** сводная валидация сцены (наличие `NavigationWorld2D`, устаревшие/незапечённые поверхности, список `GeometryDiagnostic`, непривязанные/отключённые `NavigationLink2D`, активные `NavigationObstacle2D`) с кнопкой `Frame` к проблемному объекту.
    4. **`Debug & Telemetry`:** настройки `SurfaceDebugSettings` (`DisplayMode`, переключатели нормалей/ID/фильтра выбранного агента) + живая PlayMode-карточка `NavigationWorldTelemetrySnapshot` (острова, мосты, препятствия, агенты, очередь `PathRequestScheduler`, `LastBatchMs`, память графа).
- **`NavigationWorld2DEditor : UnityEditor.Editor`** (`Editor/Inspectors/NavigationWorld2DEditor.cs`):
  - Инспектор через `SerializedProperty` (`_settings`, `_surfaces`, `_areaCatalog`, `_autoCollectActiveSurfaces`, `_allowRuntimeGraphFallback`), кнопка **`Open Navigation 2D Window`**, живая телеметрия в PlayMode и кнопка **`Flush Dynamic Updates`**.

---

### 3.4. Стабильность публичного API `v0.1.0`, версионирование и эталонный Benchmark Suite (вопросы 9 и 10 разд. 18)

#### 3.4.1. Матрица публичного API `v0.1.0` (закрывает вопрос 9 разд. 18)

| Категория | Пространства имён и типы | Политика совместимости |
|---|---|---|
| **Стабильный публичный API (`0.1.0`)** | `Unity.Components` (`NavigationSurface2D`, `NavigationModifier2D`, `NavigationLink2D`, `NavigationObstacle2D`, `NavigationAgent2D`, `NavigationDebug2D`); `Unity.World` (`NavigationWorld2D`, `NavigationBakeAsset2D`, `NavigationAgentType2D`, `NavigationAreaCatalog2D`, `NavigationSettings2D`, `PathExecutionMode`, `SurfaceSample2D`, `NavigationPathBuffer2D`); `Unity.Adapters` (`IMovementAdapter2D`, `KinematicSurfaceAdapter2D`, `Collider2DSourceAdapter`); `Core.Geometry`, `Core.Profiles`, `Core.Graph`, `Core.Search`, `Core.Traversal`, `Core.Serialization` | SemVer: любое ломающее изменение публичных сигнатур или формата Bake оформляется через ADR + запись в `CHANGELOG.md` + повышение минорной/мажорной версии. |
| **Точки расширения / Preview (`0.1.x`)** | `IJumpReachabilityValidator` / `ParabolicJumpReachabilityValidator` (база будущей автогенерации прыжков), будущий опциональный Burst-бэкенд (`0.2.0+`), будущий отдельный пакет M6 NPC AI | Аддитивное расширение без ломки стабильного API `0.1.0`. |
| **Не является библиотечным контрактом** | `PlatformNavigation2D.Samples.*` (витрина `Samples~/InteractiveShowcase`), внутренние рендереры `Editor.Debug` | Изолированы; библиотека не имеет обратных зависимостей. |

#### 3.4.2. Канонический набор публичных эталонных бенчмарков (закрывает вопрос 10 разд. 18)
Утверждённый публичный эталонный набор в `Benchmarks/` (воспроизводится через Unity Test Runner `[Category("Benchmark")]` и публикуется с указанием CPU, RAM, версии Unity и числа warmup/measured прогонов):
1. **`M0_ComplexPolygon224v`** — извлечение и нормализация вогнутого полигона `224` вершин с отверстием и отражённым scale (`0 B GC/run`).
2. **`M2_PathfindingBaseline`** — CSR A\* (`240` узлов, `478` рёбер, `1000` запросов, `0 B GC/query`).
3. **`M3_AgentSteadyStateFollowing`** — steady-state следование `NavigationAgent2D` (`0 B GC/frame`).
4. **`M4_DynamicUpdateBaseline`** — `IdleFlush`, `DoorToggle`, `IslandMove`, `MultiIslandAStar` (`0 B GC`).
5. **`M5_Scaling_10_100_500_1000`** — масштабирование `10 / 100 / 500 / 1000` одновременных агентов (`CPU ms/frame` p50/p95/p99 и **`0 B GC/frame`**), всплеск `500` одновременных запросов (`Immediate` vs `Scheduled` при `MaxRequestsPerFrame = 32`) и удельная память `SurfaceGraph.EstimateMemoryBytes()` (`bytes/span`, `bytes/node`, `bytes/edge`).

#### 3.4.3. Версия `0.1.0` и критерии готовности Release Candidate
- Единая строка версии **`"0.1.0"`** синхронизируется по всему пакету:
  - `NavigationCoreInfo.PackageVersion` (`#40`), `NavigationUnityInfo.PackageVersion` & `NavigationSamplesInfo.PackageVersion` (`#41`), `NavigationEditorInfo.PackageVersion` (`#42`), `package.json` (`#44`).
- Критерии приемки `v0.1.0`: 100% зелёные EditMode + PlayMode тесты (включая `Golden_01..08`, `InteractiveShowcase.unity`, `DijkstraOracle`, `PathRequestScheduler` и `Navigation2DWindow`), `0` ошибок/предупреждений консоли Unity `6000.3.10f1`, 100% зелёный CI-аудит `.github/scripts/verify_package.py` + `crew check` + `crew test` + `crew scan-secrets`, и опубликованные цифры `M0–M5` в `README.md`, `Documentation~/`, `CHANGELOG.md` и `docs/qa/ReleaseCandidate_0.1.0_Report.md`.

---

## 4. Последствия

### Позитивные
- Пакет выходит в `v0.1.0` с **нулевыми сторонними runtime-зависимостями**, доказанной производительностью (`0 B GC`) и защитой от лавинообразных запросов A\* на `500–1000` агентах.
- Закрыты последние открытые вопросы (9 и 10) раздела 18 проектного плана — все 10 вопросов закрыты через `ADR-001..008`.
- Редактор получает единую точку входа (`Window -> AI -> Navigation 2D`) и живую диагностику мира/планировщика.

### Компромиссы и ограничения
- В режиме `Scheduled` путь приходит с задержкой `1..N` кадров при массовом всплеске запросов (управляется приоритетами `High`/`Normal`/`Low` и `MaxPathRequestsPerFrame`); дефолтный режим `Immediate` сохраняет мгновенное поведение для малых/средних сцен.
- Многопоточный Burst/Jobs бэкенд осознанно перенесён на `0.2.0+` (только при доказанной потребности на сверхкрупных графах).

---

## 5. Затронутые роли и контракты

| Роль | Обязательства по ADR-008 |
|---|---|
| `harness` (`#39`) | Автоматизировать аудит UPM-пакета (`.github/workflows/ci.yml` + `.github/scripts/verify_package.py`: `package.json`, DAG `.asmdef`, `CodingStandards.md`, границы слоёв, `.meta` GUID, синхронность `Samples~`). |
| `core` (`#40`) | Реализовать `PathRequestPriority`, `PathRequestTicket`, `IPathRequestReceiver`, `IPathWorldResolver`, `PathSchedulerTelemetry`, `PathRequestScheduler` ($O(1)$ коалесценция, отмена, бюджеты, `0 B GC`), `GraphMemoryEstimate` / `SurfaceGraph.EstimateMemoryBytes()` и обновить `NavigationCoreInfo.PackageVersion = "0.1.0"`. |
| `unity` (`#41`) | Реализовать `PathExecutionMode`, `NavigationSettings2D`, интеграцию `PathRequestScheduler` и `NavigationWorldTelemetrySnapshot` в `NavigationWorld2D`, двойную буферизацию и `IsPathPending` / `PathPriority` в `NavigationAgent2D` (`0 B GC/frame`), `NavigationDebug2D`, обновить `NavigationUnityInfo` / `NavigationSamplesInfo` до `"0.1.0"` и синхронизировать `Samples~/InteractiveShowcase/`. |
| `editor` (`#42`) | Реализовать `Navigation2DWindow` (`Window/AI/Navigation 2D` и `Tools/Platform Navigation 2D/Navigation 2D Window`, 4 вкладки), `NavigationWorld2DEditor` и обновить `NavigationEditorInfo.PackageVersion = "0.1.0"`. |
| `qa` (`#43`) | Покрыть тестами `PathRequestScheduler` (приоритеты, коалесценция, отмена, бюджеты, `0 B GC`), PlayMode `Scheduled` агентов, `Navigation2DWindow` smoke, выполнить `M5_Scaling_10_100_500_1000` (вкл. `Immediate` vs `Scheduled` на 500 запросах и `EstimateMemoryBytes`) и выпустить `docs/qa/ReleaseCandidate_0.1.0_Report.md`. |
| `architect` (`#44`) | После `#43` обновить `package.json` до `"0.1.0"`, опубликовать сводные таблицы бенчмарков `M0–M5` и матрицу совместимости в `README.md` / `Documentation~/`, оформить релиз `[0.1.0]` в `CHANGELOG.md`. |
