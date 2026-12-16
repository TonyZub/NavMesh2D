# Дорожная карта и статус задач — Platform Navigation 2D

Главный проектный документ: [PlatformNavigation2D_Development_Plan.md](file:///C:/Unity/Projects/NavMesh2D/NavMesh2D/docs/PlatformNavigation2D_Development_Plan.md).

## Ключевые архитектурные и продуктовые установки
1. **Идентификатор пакета и namespace:** `com.platformnavigation2d` (`NavMesh2D/Packages/com.platformnavigation2d/`), корневой namespace библиотеки — `PlatformNavigation2D`.
2. **Качество кода публичного репозитория ([CodingStandards.md](file:///C:/Unity/Projects/NavMesh2D/NavMesh2D/docs/architecture/CodingStandards.md)):**
   - Человекочитаемый Unity C# (C# 9.0 под Unity `6000.3.10f1`), вынос сложной логики в отдельные методы, запрет сырой логики в `Update`/`FixedUpdate`/`LateUpdate`, комментарии только в действительно сложных местах, обязательные XML-комментарии (`/// <summary>`) на публичном API, единая 3-строчная шапка в начале каждого скрипта.
3. **Example / Showcase блок (`PlatformNavigation2D.Samples`):**
   - Отдельный демонстрационный геймплейный модуль с управляемым игроком и 4 архетипами NPC (Ground Walker, Agile Jumper, Heavy Brute, Wall/Ceiling Crawler) и лёгким демо-AI в изолированной сборке `PlatformNavigation2D.Samples.asmdef`.

---

## Спринт 1 (M0 + Geometry Foundation) — ЗАВЕРШЁН (PASS, 48/48 тестов, 0 B GC/run)

Отчёт приёмки: [Sprint1_Verification_Report.md](file:///C:/Unity/Projects/NavMesh2D/NavMesh2D/docs/qa/Sprint1_Verification_Report.md) · Бенчмарк: [M0_Baseline_2026-12-16.md](file:///C:/Unity/Projects/NavMesh2D/NavMesh2D/Benchmarks/results/M0_Baseline_2026-12-16.md) (`224v polygon+hole`: `p50 = 0.9284 ms`, `p95 = 1.5448 ms`, `GC = 0 B/run`).

### Волна P0 — Стандарты, архитектура и инфраструктура
- [x] **#1 `[harness]`** (`Done`, `63a1590`) — Полномочия `manager` на доске (`set_ready`, `set_done`), зона `packages-lock.json` и правило `CodingStandards.md` в `CLAUDE.md`.
- [x] **#2 `[architect]`** (`Done`, `1b01ea9`, `6b83c37`) — Стандарт код-стайла C# и документации (`docs/architecture/CodingStandards.md`).
- [x] **#3 `[architect]`** (`Done`, `3f2aa7d`) — Манифест `package.json`, схема сборок `docs/architecture/AssemblyLayout.md` (включая `PlatformNavigation2D.Samples`) и `ADR-001..003`.
- [x] **#14 `[harness]`** (`Done`, `f72bb6d`) — Подключение `unityEditorMCP` (порт `8083`, 49 инструментов) для живой верификации в Unity 6.

### Волна P1 — Каркас сборок UPM-пакета и тестов (Задача A)
- [x] **#4 `[core]`** (`Done`, `1f4c99d`, `06b0c84`) — Сборка `Runtime/Core` (`PlatformNavigation2D.Core.asmdef`).
- [x] **#5 `[unity]`** (`Done`, `8e13fb8`) — Сборка `Runtime/Unity` (`PlatformNavigation2D.Unity.asmdef`) + каркас `PlatformNavigation2D.Samples.asmdef`.
- [x] **#6 `[editor]`** (`Done`, `74d3d2e`) — Сборка `Editor` (`PlatformNavigation2D.Editor.asmdef`).
- [x] **#7 `[qa]`** (`Done`, `348edfd`) — Тестовый каркас `Tests/EditMode`, `Tests/PlayMode`, smoke-тесты + `Benchmarks/` и `docs/qa/BenchmarkMethodology.md`.

### Волна P2 — Геометрическое ядро и Golden Scenes (Задачи B, C, E)
- [x] **#8 `[core]`** (`Done`, `277645d`) — `DirectedSurfaceSpan`, `SurfaceOrientationMath` и `ContourNormalizer`.
- [x] **#9 `[core]`** (`Done`, `a6d45e3`) — `GeometryExtractor2D` для `Box` и `Polygon` (`RawBoxSource2D`, `RawContourSource2D`, `GeometryExtractionFilter`).
- [x] **#10 `[unity]`** (`Done`, `df32cbe`) — `Collider2DSourceAdapter`, `NavigationSurface2D` и 5 эталонных сцен `Golden_01..05`.

### Волна P3 — Визуальная диагностика и приёмка Спринта 1 (Задача D + QA Gate)
- [x] **#11 `[editor]`** (`Done`, `a49f620`) — Scene View Debug Gizmos, distance culling и `SurfaceDebugOverlay`.
- [x] **#12 `[qa]`** (`Done`, `9ca5ca8`) — Финальная верификация Geometry Foundation (`48/48` тестов зелёные) + M0 Benchmark Baseline.

---

## Следующие вехи в очереди
- **Спринт 2 (M1.2 Завершение Static Bake + M2 Core Pathfinding):**
  1. `ADR-004` (Формат сериализации Bake, bake hash, версионирование) и `ADR-005` (Топология `SurfaceGraph` CSR, spatial index, `AgentProfile` и модель clearance).
  2. Поддержка `EdgeCollider2D`, `CompositeCollider2D` (вкл. Tilemap) и `PlatformEffector2D` (one-way surfaces).
  3. Сериализуемый `NavigationBakeAsset2D`, детерминированный bake hash, индикация dirty/stale состояния и кнопка Bake/Clear/Validate в Custom Inspector `NavigationSurface2D`.
  4. Топология `SurfaceGraph` (CSR adjacency, spatial index ближайшей поверхности), `AgentProfile` + swept/corner clearance, поиск пути A* с admissible heuristic и эталонный Dijkstra-оракул в `Tests/`.
- **#13 `[unity]` (`Backlog` → M3)** — **Interactive Example Showcase (`PlatformNavigation2D.Samples`)**: демо-сцена с контроллером игрока и 4 разнотипными NPC (Ground Walker, Agile Jumper, Heavy Brute, Wall/Ceiling Crawler) и лёгким демо-AI.
