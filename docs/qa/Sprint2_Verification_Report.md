# Sprint 2 Verification Report — M1.2 Static Bake & M2 Core Pathfinding (QA Gate)

**Дата:** `2026-12-16`  
**Задача:** `#23` (финальный QA-гейт Спринта 2 — вехи **M1.2** и **M2**)  
**Среда проверки:** Unity `6000.3.10f1` (`WindowsEditor`), Unity Test Framework `1.6.0`, прогон через `unityEditorMCP`  
**Проверяемый baseline кода:** коммит `a4310e5` (`#15..#22`: ADR-004/005, `Core.Serialization`, `Core.Profiles`, `Core.Graph`, `Core.Search`, `Unity.World`, `Editor` Inspector & Gizmos)  
**Вердикт Sprint 2 DoD:** **PASS (73/73 тестов зелёные, 0 ошибок и предупреждений в консоли, 0 B GC/query)**

---

## 1. Сводка прогона тестов в Unity 6

| Сборка | Режим | Всего | Passed | Failed | Skipped | Консоль (`error`/`warning`) |
|---|---|---:|---:|---:|---:|---|
| `PlatformNavigation2D.Tests.EditMode` | EditMode | 70 | **70** | 0 | 0 | 0 / 0 |
| `PlatformNavigation2D.Tests.PlayMode` | PlayMode | 3 | **3** | 0 | 0 | 0 / 0 |
| **Итого** | **EditMode + PlayMode** | **73** | **73** | **0** | **0** | **0 / 0** |

### Новые наборы верификации Спринта 2
- **`Tests/EditMode/Search/DijkstraOracle.cs` + `SurfacePathfinderOracleTests.cs` (7 тестов):**
  - Независимый $O(V^2)$ эталонный оракул Дейкстры без эвристики и без общего кода с `SurfacePathfinder`.
  - Доказана математическая оптимальность стоимости A\* против Dijkstra (`|cost_A* - cost_Dijkstra| <= 1e-3f`):
    - старт/цель на одном `WalkableSubspan` (как прямой оптимальный сегмент, так и обход дорогой области `cost = 10` через дешёвый мост `cost = 1`);
    - `OneWay`-переходы (достижимо вперёд, `Unreachable` назад);
    - неметрические телепорты (`HasNonMetricEdges == true` — безопасное отключение эвристики);
    - `Unreachable` и `AllowPartialPath == true` (`Partial` до ближайшего достижимого узла);
    - `InvalidGraph`, `InvalidStart`, `InvalidGoal`, фильтрация `AreaMask`;
    - **60 property-based fuzz-запросов** (`seed=20260501`) на многоуровневом графе с 3 областями, случайными множителями `AreaCostTable`, one-way и отключёнными рёбрами — 100% совпадение статусов и оптимальной стоимости с Dijkstra.
- **`Tests/EditMode/Graph/SurfaceGraphInvariantAssertions.cs` + `SurfaceGraphClearanceAndProfileTests.cs` (11 тестов):**
  - Проверка всех 4 откалиброванных ассетов пресетов в `Assets/Settings/Navigation/` (`Agent_GroundWalker`, `Agent_AgileJumper`, `Agent_HeavyBrute`, `Agent_WallCeilingCrawler`).
  - `Golden_01_SlopeRamp`: `GroundWalker` (`45°`) допускает `0°/20°/45°` и отсекает `90°`; `HeavyBrute` (`30°`) допускает `0°/20°` и отсекает `45°/90°`.
  - `Golden_03_CeilingLoop`: `WallCeilingCrawler` строит `Complete` оптимальный путь от пола (`0°`) через стену (`90°`) на потолок (`180°`) (совпадает с `DijkstraOracle`); `GroundWalker` ограничен полом.
  - `Golden_04_NarrowPassage`: `GroundWalker` (`Height 0.85`) проходит узкий туннель (`1.0`, `Complete` и оптимально по `DijkstraOracle`); `HeavyBrute` (`Height 1.80`) гарантированно блокируется по clearance (`Unreachable`/`InvalidGoal`).
  - `Golden_01..06` x все 4 профиля (24 графа): подтверждены все инварианты CSR (`ADR-002 #8`) и 100% совпадение `UniformGrid2D.TryFindNearestSurfacePoint` с линейным brute-force перебором.
  - Синтетическая проверка `MaxStepHeight`: `TraversalKind.Step` соединяет ступеньку `0.35` при `MaxStepHeight = 0.40` и блокирует её при `MaxStepHeight = 0.20`.
- **`Tests/EditMode/Serialization/StaticBakeAndExtendedCollidersTests.cs` (5 тестов):**
  - Прямой вызов перегрузок C# 9.0 с массивами `T[]` без `.AsSpan()` (подтверждено отсутствие `CS0121` по `ADR-004`).
  - `EdgeCollider2D` (`BothSides`, `IsOpenEdge`, `UnsupportedEdgeRadius`, `PlatformEffector2D` -> `IsOneWayPlatform`).
  - `CompositeCollider2D` (`Polygons`) + поглощённые дочерние `BoxCollider2D`: 0 дублирования и чистое устранение внутреннего шва (`4` внешних span на объединённом `4x2` блоке).
  - `NavigationBakeAsset2D`: round-trip через `JsonUtility`, проверка `IsBakeStale` (стабильность при перестановке иерархии, немедленное срабатывание при сдвиге коллайдера), отклонение несовместимых версий `UnsupportedVersionTooOld` / `UnsupportedVersionTooNew` и искажённого `ContentHash` (`CorruptedData`).
  - `Golden_06_CompositeTilemapAndOneWay.unity` + `Golden_06_BakeAsset.asset`: `Validate() == Valid`, 4 запечённых граф-варианта, `HasValidBake == true`, `IsBakeStale == false`, наличие `IsOpenEdge` и `IsOneWayPlatform`, 0 диагностик.
- **`Tests/PlayMode/NavigationWorld2DPlayModeTests.cs` (1 тест PlayMode):**
  - Реальный жизненный цикл `NavigationWorld2D` + `NavigationSurface2D` с запечённым `NavigationBakeAsset2D` в PlayMode (`Warmup`, `TryGetGraph`, `TrySamplePosition`, `TryCalculatePath` для `Complete`/`Unreachable`/`Partial`) + подтверждено **`0 B` GC** на 200 парах запросов после warmup.
- **`Tests/EditMode/Search/PathfindingBenchmarkTests.cs` (1 тест, `[Category("Benchmark")]`):**
  - Воспроизводимый бенчмарк `M2_PathfindingBaseline` (1000 запросов A\* после warmup с жёстким ассертом `0 B` GC).

---

## 2. M2 Benchmark Baseline (и регрессия M0)

Полный протокол: [Benchmarks/results/M2_Baseline_2026-12-16.md](../../Benchmarks/results/M2_Baseline_2026-12-16.md) (сценарий [M2_PathfindingBaseline](../../Benchmarks/scenarios/M2_PathfindingBaseline.md)).

- **M2 Pathfinding (`240` узлов, `478` рёбер, `100` warmup / `1000` запросов A\*, Unity `6000.3.10f1` Editor, i7-14700KF):**
  - `p50 = 0.0226 ms` (`22.6 µs`), `p95 = 0.0501 ms`, `p99 = 0.0967 ms`
  - `expandedNodes (p50 / p95 / max) = 97 / 216 / 240`
  - **`totalGC = 0 B` (`0 B/query`)** — цель ADR-005 достигнута.
- **M0 Geometry Regression (`224v` полигон + отверстие):**
  - `p50 = 0.9301 ms`, `p95 = 1.4317 ms`, `p99 = 2.4604 ms`, **`totalGC = 0 B` (`0 B/run`)** — регрессии относительно Спринта 1 нет.

---

## 3. Вердикт Sprint 2 DoD (M1.2 + M2)

Все критерии вех **M1.2** и **M2** подтверждены автоматизированными тестами в живом Unity 6 без дефектов:
- 73/73 тестов EditMode + PlayMode зелёные (`0` ошибок и `0` предупреждений в консоли).
- Математическая оптимальность A\* относительно независимого Dijkstra-оракула подтверждена.
- Точный интервальный clearance (`Golden_04`), полная петля пол/стены/потолок (`Golden_03`), фильтрация уклонов (`Golden_01`), расширенные коллайдеры и сериализация Bake (`Golden_06`) подтверждены.
- Zero-GC инвариант (`0 B/query`) подтверждён как в EditMode (`1000` запросов), так и в PlayMode (`200` пар запросов `NavigationWorld2D`).
- Пакет готов к переходу к Спринту 3 (**M3 — Traversal & Runtime API + Interactive Showcase**).
