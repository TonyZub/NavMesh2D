# Benchmark Scenario: M0_ComplexPolygon224v

Воспроизводимый базовый сценарий (M0 / Спринт 1) для измерения задержки и аллокаций памяти конвейера `GeometryExtractor2D` + `ContourNormalizer` на сложной многоконтурной геометрии.

## Параметры генерации

- **Test Class / Method:** `PlatformNavigation2D.Tests.EditMode.Geometry.GeometryExtractionBenchmarkTests.Benchmark_ComplexPolygon224VerticesWithHole_RecordsLatencyAndZeroSteadyStateGc`
- **PRNG Seed:** `20260001` (`System.Random(20260001)`)
- **Входная геометрия (224 вершины, 1 источник, 2 замкнутых контура):**
  - Внешний невыпуклый звёздчатый контур: `160` вершин (`r ∈ [14, 22]`).
  - Внутреннее отверстие (`hole`): `64` вершины (`r ∈ [4, 8]`).
  - Трансформация: `offset = (0.5, -0.25)`, `position = (5, -3, 0)`, `rotation = 12.5°`, отражённый неравномерный масштаб `scale = (-1.2, 1.1, 1.0)` (`det(A) < 0`).
- **Опции:** `GeometryExtractionFilter.Default`, `ContourNormalizationOptions.Default` (включая `DetectSelfIntersections = true` и `MaxCollinearDeviation = 5e-3f`).
- **Выход:** `223` валидных `DirectedSurfaceSpan`, `0` диагностик, все 7 инвариантов ADR-002 подтверждены перед началом серии замеров.

## Протокол замера

- **Warmup:** `60` полных итераций `GeometryExtractor2D.Extract(...)` (прогрев JIT и внутренних переиспользуемых буферов).
- **Очистка GC перед серией:** `GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();`.
- **Измеряемая серия:** `500` последовательных итераций; время каждой итерации фиксируется через `Stopwatch.GetTimestamp()`, аллокации — через `GC.GetAllocatedBytesForCurrentThread()`.
- **Метрики:** `p50 (median)`, `p95`, `p99` (ms), `totalGC` (B), `gcPerRun` (B).
