# Benchmark Scenario: M2_PathfindingBaseline

Воспроизводимый базовый сценарий (M2 / Спринт 2) для измерения задержки поиска пути A\*, числа раскрытых узлов и аллокаций памяти `SurfacePathfinder.FindPath` в установившемся режиме (steady-state).

## Параметры генерации

- **Test Class / Method:** `PlatformNavigation2D.Tests.EditMode.Search.PathfindingBenchmarkTests.Benchmark_M2PathfindingBaseline1000Queries_RecordsQuantilesAndZeroSteadyStateGc`
- **PRNG Seed:** `20260002` (`System.Random(20260002)`)
- **Граф:** 120 связанных разноуровневых платформ с перепадами высот в пределах `MaxStepHeight = 0.40` и 3 областями стоимости (`Area 0 = 1.0`, `Area 1 = 2.0`, `Area 2 = 3.5`), построенных через реальный пайплайн `GeometryExtractor2D` + `SurfaceGraphBuilder`.
- **Размер графа:** `240` узлов (`SurfaceNode`), `478` направленных CSR-рёбер (`GraphEdge`, `Walk` + `Step`).
- **Профиль:** `GroundOnly` / `GravityBound`, `Radius = 0.30`, `Height = 0.85`, `MaxGroundSlope = 45°`, `MaxStepHeight = 0.40`.

## Протокол замера

- **Warmup:** `PathQueryContext.EnsureCapacity(graph.NodeCount)` + `100` полных запросов `SurfacePathfinder.FindPath` (прогрев JIT и буферов `NavigationPathResult`).
- **Очистка GC перед серией:** `GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();`.
- **Измеряемая серия:** `1000` детерминированных пар `(Start, Goal)` по случайным `WalkableSubspan` (100% достижимы, `complete = 1000/1000`); время каждого запроса фиксируется через `Stopwatch.GetTimestamp()`, суммарные аллокации — через `GC.GetAllocatedBytesForCurrentThread()`.
- **Жёсткий инвариант QA:** `totalGC == 0 B` (`0 B/query`).
