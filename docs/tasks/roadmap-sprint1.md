# Дорожная карта и очередь задач — Platform Navigation 2D

Главный проектный документ: [PlatformNavigation2D_Development_Plan.md](file:///C:/Unity/Projects/NavMesh2D/NavMesh2D/docs/PlatformNavigation2D_Development_Plan.md).

## Ключевые архитектурные и продуктовые установки
1. **Идентификатор пакета и namespace:** `com.platformnavigation2d` (`NavMesh2D/Packages/com.platformnavigation2d/`), корневой namespace библиотеки — `PlatformNavigation2D`.
2. **Качество кода публичного репозитория (`docs/architecture/CodingStandards.md`):**
   - Ни одна кодовая задача (`P1+`) не стартует до принятия стандарта код-стайла от `architect`.
   - Человекочитаемый Unity C#, вынос сложной логики в отдельные методы, запрет сырой логики в `Update`/`FixedUpdate`/`LateUpdate`, комментарии только в действительно сложных местах, обязательные XML-комментарии (`/// <summary>`) на публичном API для пользователей, единая краткая шапка в начале каждого скрипта.
3. **Example / Showcase блок (`PlatformNavigation2D.Samples`):**
   - Отдельный демонстрационный геймплейный модуль с управляемым игроком и несколькими разнотипными NPC (наземный преследователь, прыгун по `Jump`/`Drop` линкам, крупный NPC для демонстрации clearance, ползающий по стенам/потолку NPC) и лёгким демо-AI.
   - Строго изолирован в отдельном namespace и отдельной сборке `.asmdef`, чтобы не загрязнять runtime библиотеки.

---

## Спринт 1 (M0 + Geometry Foundation)

### Волна P0 — Стандарты, архитектура и инфраструктура (без брони Unity)
- **#1 `[harness]`** — Полномочия `manager` на доске (`set_ready`, `set_done`), зона `packages-lock.json` и фиксация правила `CodingStandards.md` в `CLAUDE.md`.
- **#2 `[architect]`** — Стандарт код-стайла C# и документации (`docs/architecture/CodingStandards.md`) — **блокер для всех кодовых задач P1+**.
- **#3 `[architect]`** — Манифест `package.json`, схема сборок `docs/architecture/AssemblyLayout.md` (включая изоляцию `PlatformNavigation2D.Samples`) и стартовые `ADR-001..003` (Coordinate Spaces, Surface Graph & Spans, Agent Orientation).

### Волна P1 — Каркас сборок UPM-пакета и тестов (Задача A)
- **#4 `[core]`** — Сборка `Runtime/Core` (`PlatformNavigation2D.Core.asmdef`).
- **#5 `[unity]`** — Сборка `Runtime/Unity` (`PlatformNavigation2D.Unity.asmdef`) + каркас сборки `PlatformNavigation2D.Samples`.
- **#6 `[editor]`** — Сборка `Editor` (`PlatformNavigation2D.Editor.asmdef`).
- **#7 `[qa]`** — Тестовый каркас `Tests/EditMode`, `Tests/PlayMode` со smoke-тестами + заготовка `Benchmarks/` и `docs/qa/`.

### Волна P2 — Геометрическое ядро и Golden Scenes (Задачи B, C, E)
- **#8 `[core]`** — `DirectedSurfaceSpan` и нормализация контуров (`ContourNormalizer`: winding, holes, mirrored scale, epsilon-merge, collinear merge, детерминизм).
- **#9 `[core]`** — `GeometryExtractor2D` для `BoxCollider2D` и `PolygonCollider2D` (multi-path, holes, transforms, фильтрация).
- **#10 `[unity]`** — Базовый компонент `NavigationSurface2D` и 5 эталонных сцен (`Golden_01_SlopeRamp`, `Golden_02_ConcaveCave`, `Golden_03_CeilingLoop`, `Golden_04_NarrowPassage`, `Golden_05_DisconnectedPlatforms`).

### Волна P3 — Визуальная диагностика и приёмка Спринта 1 (Задача D + QA Gate)
- **#11 `[editor]`** — Debug Gizmos для извлечённых контуров и `DirectedSurfaceSpan` в Scene View (нормали со стрелками/тиками, ориентация, `span id`, фильтры шума).
- **#12 `[qa]`** — Полная верификация Geometry Foundation (EditMode-тесты геометрии, автопроверка 5 Golden Scenes, M0 Benchmark Baseline).

---

## Витринный демо-блок (сквозной трек → финал на M3)
- **#13 `[unity]`** — **Interactive Example Showcase (`PlatformNavigation2D.Samples`)**: демо-сцена с контроллером игрока и разнотипными NPC (Ground Walker, Agile Jumper, Heavy Brute, Wall/Ceiling Crawler) и лёгким демо-AI в отдельном namespace (каркас в P1, полная реализация сразу после базового A* в M2 и Traversal API в M3).
