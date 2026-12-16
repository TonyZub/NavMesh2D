# Benchmark Scenarios

Каталог для фиксированных конфигураций и сидов бенчмарк-сценариев, добавляемых на этапах **M1–M5**:

- **M1:** Geometry extraction & static bake (5 Golden Scenes + стресс-контуры 1k/5k сегментов).
- **M2:** Core A* vs Dijkstra-оракул, clearance, nearest-surface queries.
- **M3:** Steady-state path following & traversal (10 / 100 агентов, контроль `0 B/frame` GC).
- **M4:** Dynamic rigid islands, doors & local rebake updates.
- **M5:** Полная матрица масштабирования 10 / 100 / 500 / 1000 агентов в Player Build.

См. регламент замеров в [docs/qa/BenchmarkMethodology.md](../../docs/qa/BenchmarkMethodology.md).
