# Platform Navigation 2D — Technical Design & Development Roadmap

**Версия документа:** 0.6 (Sprint 5 architecture baseline: ADR-008 PathRequestScheduler, Jobs/Burst evaluation, Navigation2DWindow & v0.1.0 release criteria — all 10 ADR questions resolved)  
**Дата:** 16 декабря 2026  
**Статус:** актуальная архитектурная спецификация (изменения публичных контрактов — через ADR)  
**Аудитория:** разработчик проекта, команда ролей ai-crew, технические ревьюеры

> Этот документ — рабочий источник требований, а не утверждение, что все решения уже подтверждены. Изменения фиксируются через ADR. Начать с M0/M1, не реализовывать весь roadmap за один проход.

## 1. Назначение и позиционирование

Проект: Platform Navigation 2D (рабочее название). Production-oriented пакет для Unity 6, обеспечивающий навигацию по поверхностям в 2D-платформерах. Цель — инженерное портфолио уровня Senior/Lead/Tools/Engine Programmer, а не максимизация продаж. Приоритеты: корректность, расширяемость, понятный API, измеримая производительность, удобный Editor UX, воспроизводимые тесты.

Принцип: исходные Collider2D служат геометрическим источником; навигационная модель — независимый оптимизированный граф ориентированных поверхностей и переходов. Статические данные запекаются. Для динамических объектов допускается предварительная генерация локального графа с обновлением его Transform в runtime; изменения формы требуют локальной перестройки. Не следует утверждать, что динамическую геометрию невозможно запекать вообще.

Не цели первой версии: полноценный NPC Behavior Tree, сетевой детерминизм, DOTS-only API, универсальная 3D-навигация, произвольные пользовательские физические модели с гарантированной достижимостью, гарантированное превосходство Unity NavMesh по скорости.

## 2. Требования и критерии успеха

Функциональные требования (MUST): PolygonCollider2D, BoxCollider2D, EdgeCollider2D, CompositeCollider2D; статический Bake; Surface Graph; несколько Agent Types; угол уклона и движение по стенам/потолкам; проверка габаритов; односторонние и двусторонние links; ходьба, прыжок, падение; SetDestination; path status; Gizmos и диагностика; сериализация baked-данных; EditMode и PlayMode тесты.

SHOULD: Tilemap через Collider2D/CompositeCollider2D; динамические поверхности с локальными графами; инкрементальные обновления; async/path request scheduler; Burst/Jobs при доказанном выигрыше; custom traversal adapters; документация и benchmark suite.

LATER: движущиеся платформы с прогнозом точки встречи; телепорты/лифты/лестницы; NPC perception/behavior; полноценный runtime baking сложных модификаций; 2.5D.

Definition of Done для релиза: demo с произвольными контурами; прохождение регрессионных сценариев; zero allocations на steady-state path following в целевой конфигурации (проверить профилировщиком); корректная отмена и завершение traversal; документированный API; поддерживаемая версия Unity и матрица совместимости; воспроизводимые бенчмарки с исходниками.

## 3. Принципы архитектуры

Разделить: (A) Geometry Extraction, (B) Graph Build & Bake, (C) Runtime Navigation World, (D) Search Core, (E) Agent & Traversal Execution, (F) Unity Editor, (G) optional NPC AI. Не смешивать MonoBehaviour и внутренние структуры алгоритмов. Геометрия хранится в локальных координатах источника, baked world graph — в выбранном пространстве; все преобразования координат явно документируются.

Поток: Collider2D -> contour extraction -> contour normalization -> directed surface spans -> clearance and adjacency -> candidate links -> capability validation -> optimized graph -> serialized bake asset -> runtime graph queries -> path segments/actions -> movement adapter.

Независимость от контроллера: навигация возвращает семантические действия и точки/условия завершения, а не напрямую вызывает Rigidbody2D.AddForce. Базовый sample controller допустим только как пример.

## 4. Пакеты, структура репозитория и Example Showcase

Утверждённый UPM Package ID: **`com.platformnavigation2d`**, корневой namespace библиотеки: **`PlatformNavigation2D`**, базовая версия Unity: **`6000.3.10f1`** (`"unity": "6000.3"`). Полная схема `.asmdef` и правил изоляции зафиксирована в [docs/architecture/AssemblyLayout.md](architecture/AssemblyLayout.md), единый стандарт C# — в [docs/architecture/CodingStandards.md](architecture/CodingStandards.md).

Структура репозитория и embedded UPM-пакета:
- `NavMesh2D/Packages/com.platformnavigation2d/package.json`
- `NavMesh2D/Packages/com.platformnavigation2d/Runtime/Core/{Geometry,Graph,Search,Profiles,Traversal,Serialization}/` (`PlatformNavigation2D.Core.asmdef`)
- `NavMesh2D/Packages/com.platformnavigation2d/Runtime/Unity/{Components,Adapters,World}/` (`PlatformNavigation2D.Unity.asmdef`)
- `NavMesh2D/Packages/com.platformnavigation2d/Editor/{Inspectors,Windows,Debug,Baking}/` (`PlatformNavigation2D.Editor.asmdef`)
- `NavMesh2D/Packages/com.platformnavigation2d/Tests/{EditMode,PlayMode,Performance}/` (`PlatformNavigation2D.Tests.EditMode.asmdef`, `PlatformNavigation2D.Tests.PlayMode.asmdef`)
- `NavMesh2D/Packages/com.platformnavigation2d/Samples~/` (экспортируемая UPM-версия примеров)
- `NavMesh2D/Packages/com.platformnavigation2d/Documentation~/`
- `NavMesh2D/Assets/Scenes/Golden/` (5 эталонных регрессионных сцен Спринта 1)
- `NavMesh2D/Assets/Samples/PlatformNavigation2D/` (`PlatformNavigation2D.Samples.asmdef` — живая рабочая копия Example Showcase)
- `Benchmarks/` ; `docs/architecture/` ; `docs/adr/` ; `.github/workflows/` ; `README.md` ; `CHANGELOG.md` ; `LICENSE`.

Отдельные зависимости (`Unity.Mathematics`, `Unity.Collections`, `Unity.Burst`) не подключаются до отдельного ADR, подтверждённого замерами.

### 4.1. Изолированный блок Example / Interactive Showcase (`PlatformNavigation2D.Samples`)

Помимо самой библиотеки навигации проект включает наглядный демонстрационный геймплейный блок (**Interactive Showcase**), предназначенный для живой демонстрации возможностей пакета и проверки эргономики публичного API:
- **Контроллер игрока (`SamplePlayerController2D`):** отзывчивое управление по платформам (движение, прыжок, спуск/падение), позволяющее игроку свободно перемещаться по уровню и служить динамической целью для NPC.
- **Четыре разнотипных NPC с лёгким демонстрационным AI (`PlatformNavigation2D.Samples.AI`):**
  1. *Ground Walker* — базовый наземный агент (ходьба по уклонам и ступеням);
  2. *Agile Jumper* — мобильный агент, использующий `Jump` / `Drop` переходы и односторонние спрыгивания;
  3. *Heavy Brute* — крупногабаритный агент, демонстрирующий фильтрацию по clearance (обход узких проходов);
  4. *Wall / Ceiling Crawler* — агент с режимом движения по стенам и потолку (`90°`/`180°` по ADR-003 с компенсацией гравитации в sample-адаптере движения).
- **Строгая изоляция от библиотеки:** весь код Showcase живёт в отдельной сборке `PlatformNavigation2D.Samples.asmdef` и namespace `PlatformNavigation2D.Samples.*`, обращается к библиотеке **исключительно через публичный API** (без `InternalsVisibleTo`) и имеет строго одностороннюю зависимость (`Samples → Unity/Core`). Сборки библиотеки ничего не знают о Showcase; полноценный reusable NPC AI (perception/behavior tree) по-прежнему относится к отдельной вехе M6.
- **Сроки:** каркас сборки `PlatformNavigation2D.Samples` создаётся в Спринте 1 (M0/P1), полноценная интерактивная сцена и NPC собираются итеративно по готовности базового A* (M2) и Traversal API (M3), затем экспортируются в `Samples~/InteractiveShowcase/`.

## 5. Геометрия: извлечение и нормализация

Поддержать PolygonCollider2D (несколько paths), BoxCollider2D, EdgeCollider2D (открытые цепочки), CompositeCollider2D (контуры, holes, geometry type), CapsuleCollider2D/CircleCollider2D — на более позднем этапе либо через контролируемую аппроксимацию. Учитывать transform scale, rotation, offset, отрицательный scale, winding, trigger filtering, enabled, layer masks.

Нормализация: epsilon-based merge близких вершин; удаление нулевых рёбер; объединение почти коллинеарных сегментов с ограничением геометрической ошибки; детектирование самопересечений/дубликатов; согласованная ориентация контуров и нормалей; детерминированная сортировка. Важна разница между геометрией твердого тела и односторонними платформами (PlatformEffector2D).

Контуры не следует безусловно трактовать как «землю»: у каждого directed span есть наружная нормаль, сторона свободного пространства, материал/area и источник. Не делать поиск по каждой исходной вершине; разделить geometry vertices и routing nodes. Изменения коллайдера должны инвалидировать соответствующий граф, не обязательно весь мир.

## 6. Surface Graph и данные

Предлагаемые сущности: SurfaceSpan(id, sourceId, endpoints/polyline range, outwardNormal, length, areaId, clearance metadata, bounds); SurfaceNode(id, spanId, parametric position); GraphEdge(from,to,cost, traversalKind, capabilityMask, oneWay, dynamicState); NavigationIsland(id, transform, graph ranges); OffMeshLink2D(id, endpoints, direction, traversal type); AgentProfile(id, shape, orientation mode, movement capabilities).

Для последовательных участков использовать сжатую полилинию и параметрическое положение, а не тысячи узлов на прямой. Для поиска по сегментам допустим implicit adjacency. Рассмотреть двухуровневый граф: острова/порталы для грубого поиска, локальные spans для уточнения. Хранение: SoA/плотные массивы, integer ids, CSR adjacency (offsets + edge array), spatial index для поиска ближайшей допустимой поверхности.

Версионирование baked format, hash исходной геометрии/профиля, source mapping для диагностики и пересборки. Никаких ссылок на GameObject в чистом ядре. Протокол миграции данных при изменении формата.

## 7. Agent Types, углы, ориентация и clearance

Определить гравитационный вектор G (мировой либо локальный), outward normal N, угол отклонения поверхности от «пола» как angle(N, -normalize(G)) в диапазоне 0..180 градусов. 0 — пол, 90 — стена, 180 — потолок. Число 360 не подходит как обычный max slope: полная круговая проходимость выражается отдельным orientation mode / флагами и правилами прикрепления.

AgentProfile: radius/height или shape provider; MaxGroundSlope (например 20°), CanClimbWalls, CanTraverseCeilings, AttachmentMode, MaxStepHeight, JumpProfile, DropPolicy, AreaMask, cost overrides. Отдельно проверять: (1) можно ли находиться на span, (2) можно ли перейти на соседний span, (3) хватает ли clearance вдоль движения и на углах.

Выпуклые и вогнутые углы: проверять swept collision формы агента и требуемую ориентацию. Для разных размеров агентов либо отдельные baked graph variants, либо clearance annotations и runtime filtering. Для MVP рекомендованы профили/варианты Bake по размерным классам. Для агента, ходящего по потолку, обычная Rigidbody2D-гравитация должна быть компенсирована внешним контроллером; навигация не обещает физическую адгезию.

## 8. Traversal Links и физическая достижимость

Семантические переходы: Walk, Step, Jump, Drop, Climb, Ladder, RidePlatform, Teleport, Custom. Каждый link хранит from/to anchors, направление (one-way/bidirectional), profile restrictions, cost, activation state, validation policy и runtime executor id. Ручные links — первая версия; автоматическая генерация Jump/Drop — поэтапно.

Для прыжков проверять не только разность высот: trajectory envelope, collision sweep, air control, gravity, jump hold, start velocity, landing tolerance. Модель прыжка зависит от контроллера. Предусмотреть JumpReachabilityProvider с явно объявленными допущениями; если модель неизвестна — ручной link или консервативная оценка. Не обещать точность произвольного custom controller.

Traversal state machine: Pending -> Approaching -> Executing -> Completed / Failed / Cancelled / TimedOut. Replan policy при сбое. Для лестниц и лифтов — длительные действия; path follower должен ждать завершения. События OnPathCalculated, OnTraversalStarted, OnTraversalFinished, OnPathInvalidated. Исключить двойное завершение, потерю владения контроллером и гонки при отмене.

## 9. Статика, динамика и препятствия

Статический Bake: геометрия фиксирована, предварительно вычисляются spans, допустимые transitions, clearance и spatial index. Сохранить bake asset в проекте. При изменении исходных объектов в Editor отмечать dirty.

Dynamic rigid surfaces: можно заранее запечь локальный graph prefab/объекта; при перемещении обновлять transform, AABB и связи с окружающим миром. Изменение формы/разрушение: локальная пересборка affected island. Изменение состояния двери: enable/disable edge без пересборки геометрии. Moving platforms: начальная поддержка через динамические link anchors и ожидание; прогноз движения и перехват — позже.

Obstacle carving и runtime topology edits — отдельные механизмы; не смешивать их с кратковременным collision avoidance. Dynamic updates должны быть batched, versioned, отменяемыми, безопасными при активных запросах. Устаревший path помечать invalid и перепланировать по политике агента.

## 10. Pathfinding и производительность

Базовая версия: корректный A* с admissible heuristic; Dijkstra как эталон для тестов оптимальности; path status Complete/Partial/Invalid; area costs и one-way links. Стоимость перехода может учитывать расстояние, длительность и штрафы, но heuristic не должна переоценивать фактическую стоимость. Для nonmetric teleport edges использовать безопасную эвристику (вплоть до 0).

Оптимизации только после baseline: CSR, бинарная куча, pooled query contexts, route smoothing на поверхности, hierarchical graph, caching с version key, batched path requests, Jobs/Burst. Burst не использовать с managed polymorphism внутри job: преобразовать traversal providers в blittable descriptors и capability masks.

Метрики: median/p95/p99 query latency, expanded nodes, bake duration, runtime graph update ms, CPU ms/frame при 10/100/500/1000 агентах, GC bytes/frame, peak allocations, memory per span/edge, traversal success rate. Сравнение с Unity NavMesh — только в эквивалентных сценариях и на одинаковом железе/Unity version; 2D jump scenarios не являются честным прямым сравнением.

## 11. Unity API и компоненты

Компоненты: NavigationSurface2D (source inclusion, static/dynamic, area, bake scope), NavigationAgent2D (profile, area mask, destination, repath policy, path status), NavigationLink2D (anchors, direction, traversal id, enabled), NavigationModifier2D (area/cost override), NavigationObstacle2D (blocker/update policy), NavigationWorld2D (scene settings, runtime service), NavigationDebug2D (optional overlay).

ScriptableObjects: NavigationSettings2D, NavigationAgentType2D, NavigationAreaCatalog2D, NavigationBakeAsset2D. Пример API:
agent.SetDestination(Vector2 destination);
agent.TryGetPath(out NavigationPath path);
agent.Stop(); agent.Resume(); agent.CancelTraversal();
agent.PathStatus; agent.RemainingDistance; agent.CurrentTraversal;

Нужны lifecycle contracts: Awake/OnEnable/OnDisable/OnDestroy, сцены additive, domain reload disabled, prefab overrides, multi-scene baking. Объект-агент не обязан иметь Rigidbody2D. Поведение SetDestination при частом вызове: debounce/repath policy, не немедленный A* каждый Update.

## 12. Editor UX и визуальная диагностика

Custom Inspectors и Editor Window «Navigation 2D»: список источников, agent types, areas, кнопка Bake/Clear/Validate, прогресс, предупреждения, статистика spans/edges/islands, bake hash и stale state. Scene Gizmos: surface normals, доступные/недоступные участки по выбранному профилю, clearance, traversal links и направление, текущий путь, точки ошибок и причину invalid.

Цвета + формы/иконки (не полагаться только на цвет). Режимы отображения: Geometry, Walkability, Links, Clearance, Agent Reachability, Runtime. Контроль шума: distance culling, выбор одного агента, фильтры слоёв. Ошибки: self-intersection, degenerate contour, disconnected island, unreachable link, invalid scale, stale bake. Undo/Redo, Prefab Mode, serialized properties, batch editing, multi-object selection.

## 13. Тестирование и верификация

EditMode: winding/holes, open edges, collinear merge, mirrored transforms, normal correctness, slope 0/20/90/180, clearance in narrow tunnel, convex/concave corners, one-way links, path optimality vs Dijkstra, unreachable target, area mask, serialization version.

PlayMode: spawn/despawn agents, repeated SetDestination, cancellation mid-jump, failed landing, moving platform, destroyed surface, door open/close, additive scenes, multiple profiles, no Rigidbody2D agent, controller adapter integration.

Property-based/fuzz: random polygons with validation, randomized graph queries, graph invariants (valid ids, symmetric only when expected, no NaN costs), deterministic bake hash on same input. Golden scenes and regression snapshots. Performance tests run in player build (not only Editor), warm-up and controlled hardware. CI compile/test supported Unity versions if licenses/runners permit.

## 14. Этапы и контрольные точки

M0 — Research/ADR (1–2 недели): выбрать Unity 6 LTS baseline, геометрический формат, типы агентов, модель координат, jump assumptions; spike на PolygonCollider2D/CompositeCollider2D. Выход: ADRs, benchmark harness, 3 тестовых сцены.

M1 — Geometry & Static Bake (3–5 недель): extract/normalize contours, directed spans, normals, serialize bake, gizmos. Acceptance: сложный полигон и отверстия отображаются корректно, детерминированный bake, edit tests.

M2 — Core Pathfinding (2–4 недели): graph topology, A*, areas, agent profiles, clearance, nearest-surface query. Acceptance: разные размеры/уклоны, path optimality, invalid statuses.

M3 — Traversal & Runtime API (3–5 недель): Walk/Jump/Drop, manual links, agent component, movement adapter, state machine. Acceptance: demo с несколькими агентами, one-way drop, failed jump recovery.

M4 — Dynamic World (3–6 недель): local island graphs, moving transforms, dynamic links, door/obstacle changes, incremental invalidation. Acceptance: без полного bake при перемещении платформы; корректный replan.

M5 — Performance & Polish (3–6 недель): profiling, Jobs/Burst по результатам, custom inspectors, docs, package samples, CI, benchmarks, release candidate. Acceptance: опубликованные цифры, воспроизводимые тесты, sample package.

M6 (отдельно) — NPC AI: vision/hearing/behavior, не блокирует навигационный релиз. Сроки ориентировочные, при full-time работе опытного Unity-разработчика; сложная динамика может потребовать больше времени.

## 15. Риски и способы снижения

R1 Геометрическая сложность (holes, overlaps, effectors): ранний spike, invariants, golden scenes. R2 Разные контроллеры: adapter API, reference controller, conservative reachability. R3 Clearance на углах: swept-shape validation и size-specific bake. R4 Dynamic topology: local islands + versioning, не обещать full runtime rebake MVP. R5 Burst complexity: сначала простой корректный baseline, затем data-oriented refactor. R6 Scope creep NPC AI: отдельный package/roadmap. R7 Производительность vs NavMesh: честные apples-to-apples benchmarks. R8 Editor usability: usability testing с новым пользователем и документация.

ADR decisions to record: graph granularity, per-profile bake vs clearance filtering, gravity model, one-way platform handling, moving-platform scheduling, serialization format, threading strategy, path invalidation semantics.

## 16. Правила работы Codex и Claude Code

Прежде чем писать код: прочитать документ, осмотреть репозиторий и текущие asmdef/package.json; сформулировать краткий implementation plan и критерии проверки. Не переписывать архитектуру молча. Любое изменение публичного API/формата bake — через ADR и CHANGELOG.

Работать маленькими PR/коммитами по одной вертикальной функции. Для каждой задачи: (1) tests first или параллельно, (2) implementation, (3) Unity compilation, (4) EditMode/PlayMode tests, (5) профилирование при изменении hot path, (6) docs/sample. Не выдавать код за проверенный без запуска соответствующих тестов. Если Unity Editor недоступен, явно указать, что проверка не выполнена.

Не добавлять сторонние runtime зависимости без согласования. Не использовать reflection в hot path. Не смешивать редакторские классы с Runtime. Не допускать GC allocations в Update после warmup без измеренной причины. Не создавать generic NPC AI раньше M6. Не обещать 360° через MaxSlopeAngle; моделировать orientation modes. Данные геометрии и search core должны быть тестируемы вне сцены.

Шаблон задания агенту: «Контекст: разделы X/Y. Цель: ... Ограничения: ... Изменяемые файлы: ... Acceptance tests: ... Не делать: ... Перед реализацией предложи план. После — перечисли изменённые файлы, тесты и известные ограничения». Для параллельной работы: один агент — geometry/bake, другой — tests/benchmark/editor UX; пересекающиеся API согласовывать через ADR до изменения.

## 17. Первый рабочий спринт

Задача A: создать UPM package skeleton, asmdefs, package.json, README, tests scaffolding.
Задача B: написать GeometryExtractor2D для PolygonCollider2D и BoxCollider2D; не включать Composite до стабилизации базового интерфейса.
Задача C: определить DirectedSurfaceSpan и тесты winding/normal/mirrored transform.
Задача D: реализовать Debug Gizmos, показывающие извлечённые contours, outward normals, id.
Задача E: создать golden scenes: slope ramp, concave cave, ceiling loop, narrow passage, disconnected platforms.
Задача F: документировать ADR-001 Coordinate Spaces, ADR-002 Surface Graph, ADR-003 Agent Orientation.

Sprint DoD: открывается в выбранной Unity 6 версии, пакет компилируется без ошибок, тесты на геометрию зелёные, normals визуально корректны, нет pathfinding до готовности geometry foundation. Первый промпт агенту: «Прочитай PlatformNavigation2D_Development_Plan.md. Реализуй только M0 и задачу A первого спринта. Сначала предложи план и структуру файлов, затем создай минимальный компилируемый UPM skeleton с EditMode test assembly. Не начинай GeometryExtractor без отдельного подтверждения».

## 18. Открытые вопросы для ADR

1) ~~Baseline: конкретная версия Unity 6 LTS и поддерживаемые минорные версии.~~ **Решено (M0):** baseline `6000.3.10f1` (`"unity": "6000.3"` в `package.json`, см. [AssemblyLayout.md](architecture/AssemblyLayout.md)).
2) ~~Что означает «поверхность» для EdgeCollider2D и PlatformEffector2D?~~ **Решено:** см. [ADR-001](adr/ADR-001-coordinate-spaces.md) и детализацию M1.2 (вкл. `edgeRadius`, `CompositeCollider2D` и `PlatformEffector2D`) в [ADR-004](adr/ADR-004-static-bake-and-extended-colliders.md).
3) ~~Нужна ли произвольная локальная гравитация в v1 или только глобальная?~~ **Решено:** только глобальная гравитация в v1, см. [ADR-003](adr/ADR-003-agent-orientation-and-gravity.md).
4) ~~Профили агентов запекаются отдельно или общий граф + clearance?~~ **Решено (M2):** per-profile baked CSR-варианты `SurfaceGraph` внутри `NavigationBakeAsset2D` (`WalkableSubspan` + `MeasuredClearance`), а `AreaMask` и `AreaCostMultipliers` оцениваются в runtime без перезапечки — см. [ADR-005](adr/ADR-005-surface-graph-clearance-and-astar.md).
5) ~~Jump reachability: физическая модель reference controller или ручные links по умолчанию?~~ **Решено (M3):** ручные `NavigationLink2D` с привязкой якорей по умолчанию + опциональный консервативный валидатор `IJumpReachabilityValidator` / `ParabolicJumpReachabilityValidator` — см. [ADR-006](adr/ADR-006-traversal-links-state-machine-and-agent-api.md).
6) ~~Динамические коллайдеры: bake локальных островов в Editor и runtime transform; где граница поддержки runtime topology changes?~~ **Решено (M4):** локально запечённые `NavigationIsland` (`SurfaceMobility.DynamicIsland`) обновляют `IslandTransform2D`, мировой `AABB`, ориентацию по гравитации и динамические меж-островные мосты без пересборки CSR; двери/преграды (`NavigationObstacle2D`) переключают рёбра за `0 B GC` без `GeometryExtractor2D`; деформация формы коллайдеров и смена масштаба требуют локального `RequestLocalRebuild()` только этого острова — см. [ADR-007](adr/ADR-007-dynamic-world-islands-obstacles-and-invalidation.md).
7) ~~Как определяется area cost для переходов разной природы?~~ **Решено (M2–M3):** метрические переходы (`Walk`/`Step`/`Jump`/`Drop`/`Climb`) используют `BaseDistance * CostMultiplier * AreaCostMultiplier(AreaId)` с допустимой эвристикой; неметрические и `Teleport`-линки выставляют `IsNonMetric = true`, переводя A* в безопасный режим `heuristicScale = 0` при активных неметрических рёбрах ([ADR-005](adr/ADR-005-surface-graph-clearance-and-astar.md), [ADR-006](adr/ADR-006-traversal-links-state-machine-and-agent-api.md)).
8) ~~Как репланировать при изменении geometry version и отмене traversal?~~ **Решено (M3–M4):** батчевый `FlushDynamicUpdates` с `WorldTopologyVersion` + кольцевым `WorldChangeSet` и селективной проверкой `SurfacePathFollower.IsRemainingPathAffected` (инвалидирует только затронутые оставшиеся сегменты без спама A* у далёких агентов), плюс токен-защищённая отмена `CancelTraversal()`, `TraversalFailurePolicy` и `RepathScheduler` — см. [ADR-006](adr/ADR-006-traversal-links-state-machine-and-agent-api.md) и [ADR-007](adr/ADR-007-dynamic-world-islands-obstacles-and-invalidation.md).
9) ~~Какие функции должны быть публичными API, а какие experimental?~~ **Решено (M5 / v0.1.0):** матрица стабильного публичного API `0.1.0` (`Unity.Components/World/Adapters`, `Core.*`) vs точек расширения (`IJumpReachabilityValidator`, будущий опциональный Burst-бэкенд `0.2.0+`, отдельный пакет M6 NPC AI) и изоляция `Samples` зафиксированы в [ADR-008](adr/ADR-008-path-scheduler-burst-evaluation-and-v01-release.md).
10) ~~Какой набор benchmark scenes считать публичным эталоном?~~ **Решено (M5 / v0.1.0):** утверждён канонический публичный Benchmark Suite из 5 воспроизводимых сценариев (`M0_ComplexPolygon224v`, `M2_PathfindingBaseline`, `M3_AgentSteadyStateFollowing`, `M4_DynamicUpdateBaseline`, `M5_Scaling_10_100_500_1000`) + удельная память `SurfaceGraph.EstimateMemoryBytes()` — см. [ADR-008](adr/ADR-008-path-scheduler-burst-evaluation-and-v01-release.md).

Все 10 исходных архитектурных вопросов закрыты записями `ADR-001`–`ADR-008` для релиза `v0.1.0`.
