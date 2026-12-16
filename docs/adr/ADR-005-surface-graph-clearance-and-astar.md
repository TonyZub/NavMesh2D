# ADR-005: SurfaceGraph (CSR), AgentProfile, Geometric Clearance Model, Spatial Index & Zero-GC A*

**Статус:** Принято (Спринт 2 / M2)  
**Дата:** 2026-12-16  
**Связанные разделы плана:** Разделы 6, 7, 10, 11, 12, 13, 15, 18 (вопросы 4, 7) [PlatformNavigation2D_Development_Plan.md](../PlatformNavigation2D_Development_Plan.md)  
**Связанные документы:** [ADR-001](ADR-001-coordinate-spaces.md), [ADR-002](ADR-002-surface-graph-and-spans.md), [ADR-003](ADR-003-agent-orientation-and-gravity.md), [ADR-004](ADR-004-static-bake-and-extended-colliders.md), [CodingStandards.md](../architecture/CodingStandards.md)  
**Затронутые роли:** `core`, `unity`, `editor`, `qa`

---

## 1. Контекст

Поверх нормализованных `DirectedSurfaceSpan` (M1.1) и сериализации статического Bake (M1.2, `ADR-004`) веха **M2 (Core Pathfinding)** вводит:
1. Профили агентов (`AgentProfile` в `Core.Profiles` и `NavigationAgentType2D` в `Unity`) для всех 4 архетипов будущего Interactive Showcase (`#13`): `GroundWalker`, `AgileJumper`, `HeavyBrute`, `WallCeilingCrawler`.
2. Модель геометрического clearance вдоль длинных сегментов (с разбиением на проходимые подинтервалы) и на выпуклых/вогнутых углах + `MaxStepHeight`.
3. Плотную CSR-топологию `SurfaceGraph` (`Core.Graph`) и Spatial Index для zero-GC проекции произвольной точки на ближайшую допустимую поверхность.
4. Zero-GC алгоритм A\* (`SurfacePathfinder` + `PathQueryContext`), математически оптимальный относительно эталонного Dijkstra-оракула.

---

## 2. Рассмотренные варианты

### 2.1. Стратегия Clearance: per-profile baked variants vs единый граф с runtime-фильтрацией (вопрос 4 разд. 18)
- **Вариант A — Единый общий граф на все размеры агентов + скалярный `minClearance` на каждый `DirectedSurfaceSpan`:**
  - *Плюсы:* один граф в ассете.
  - *Минусы:* **ломается на реальной геометрии платформеров** — например, в `Golden_04_NarrowPassage.unity` нижний пол `LowerFloorPlatform` является *одним* 18-метровым `DirectedSurfaceSpan`, над центральной частью которого (`x ∈ [-2, +4]`) нависает низкий потолок высотой `1.0`, а справа на полу стоит стена `RightChimneyWall` (`x ∈ [5.5, 7.0]`). Один скаляр `minClearance` на весь сегмент заблокировал бы пол целиком даже для `GroundWalker`, а разбиение с отступами `±Radius` зависит от конкретного `Radius` агента. К тому же допустимость переходов на углах и `MaxStepHeight` напрямую зависит от сочетания `(Radius, Height, OrientationMode, AttachmentMode, MaxStepHeight)`.
- **Вариант B — Запечённые варианты `SurfaceGraph` по структурным классам профилей (`Per-Profile Baked Variants` в `BakedSurfaceData.GraphVariants[]`) + аннотации `MeasuredClearance` на подинтервалах + runtime-фильтрация `AreaMask` и `AreaCostMultipliers` (выбран):**
  - *Плюсы:* полностью решает задачу точного интервального разбиения длинных сегментов (`WalkableSubspan`) и переходов на углах/ступеньках; runtime A\* работает по чистому CSR без геометрических проверок и с **0 B GC**; смена `AreaMask` и `AreaCostMultipliers` работает динамически в runtime без перезапечки; в типичном 2D-платформере 1–4 класса агентов занимают десятки килобайт.
  - *Минусы:* добавление нового размерного класса требует включения его `NavigationAgentType2D` в список запекаемых профилей `NavigationSurface2D` и повторного Bake (автоматически отслеживается через `IsBakeStale`).

### 2.2. Пространственный индекс для `TryFindNearestSurfacePoint`
- **Вариант A — Линейный перебор всех `WalkableSubspan`:**
  - *Плюсы:* простейший код.
  - *Минусы:* $O(M)$ на каждый запрос, плохо масштабируется на большие уровни с сотнями платформ.
- **Вариант B — Плоский `UniformGrid2D` в CSR-формате (`CellOffsets[]` + `SubspanIndices[]`) с расширяющимися кольцами поиска (выбран):**
  - *Плюсы:* плоские `int[]` массивы нативно сериализуются внутри `NavigationBakeAsset2D`, не требуют дерева указателей и рекурсии; поиск расширяющимися кольцами вокруг `queryPoint` до `maxDistance` выполняется строго с **0 B GC** (повторная проверка `Subspan` на границе ячейки идемпотентна по `distSq < bestDistSq`, не требуя даже временного массива `visited`!); раннее отсечение по радиусу кольца даёт $O(1)$ в среднем.
  - *Минусы:* на сильно неравномерных уровнях с огромными пустыми областями требует ограничения максимального числа ячеек (`MaxGridCells = 65536`, адаптивный `CellSize`), что легко контролируется при сборке.

---

## 3. Решение

### 3.1. Профили агентов (`PlatformNavigation2D.Core.Profiles`, задача `#19`)

#### 3.1.1. Режимы ориентации и прикрепления (продолжение ADR-003)
- **`AgentOrientationMode` (`public enum : byte`):**
  - `GroundOnly = 0` — только поверхности с $\theta \le \text{MaxGroundSlopeDegrees}$.
  - `GroundAndWalls = 1` — пол ($\theta \le \text{MaxGroundSlopeDegrees}$) и стены ($\theta \in [\text{MinWallAngleDegrees}, \text{MaxWallAngleDegrees}]$).
  - `FullSurfaceWrap = 2` — непрерывное движение по полу, стенам и потолку ($\theta \in [0^\circ, 180^\circ]$).
  - `Custom = 3` — явные флаги `CanWalkGround`, `CanClimbWalls`, `CanTraverseCeilings` + диапазоны углов.
- **`SurfaceAttachmentMode` (`public enum : byte`):**
  - `GravityBound = 0` — удержание гравитацией (переход только между допустимыми наземными сегментами и ступеньками `MaxStepHeight`).
  - `WallAdhesion = 1` — переходы через углы между полом и стенами.
  - `FullSurfaceAdhesion = 2` — огибание выпуклых и вогнутых углов по полному контуру `0°..180°` (пол ↔ стена ↔ потолок).

#### 3.1.2. `AreaCostTable` и `AgentProfile`
- **`AreaCostTable` (`public sealed class`):**
  - Неизменяемая таблица из 32 множителей стоимости областей `0..31` (каждый `>= MinAreaCostMultiplier = 0.01f`, конечный, по умолчанию `1f`).
  - `AreaCostTable.Default` — статический синглтон с `1f` для всех 32 областей (0 аллокаций при создании профилей со стандартными стоимостями).
  - `float GetCostMultiplier(byte areaId)` и `float ComputeMinCostMultiplier(int areaMask)` (возвращает минимум среди включённых битов `areaMask`, или `1f` если маска пуста).
- **`AgentProfile` (`public readonly struct`):**
  - **Структурные параметры (влияют на топологию и clearance запечённого `SurfaceGraph`, входят в `ComputeBakeProfileHash()`):**
    - `float Radius` (`> 0f`, полуширина агента вдоль касательной поверхности $\vec{t}$, полная ширина = `2 * Radius`)
    - `float Height` (`> 0f`, габарит агента вдоль наружной нормали $\vec{n}$ над поверхностью)
    - `float MaxGroundSlopeDegrees` (`[0f, 89f]`, строго `< 90°` по ADR-003)
    - `float MinWallAngleDegrees` (`[0f, 180f]`, по умолчанию `45f`)
    - `float MaxWallAngleDegrees` (`[MinWallAngleDegrees, 180f]`, по умолчанию `135f`)
    - `float MinCeilingAngleDegrees` (`[90f, 180f]`, по умолчанию `135f`, используется в режиме `Custom`)
    - `AgentOrientationMode OrientationMode`
    - `SurfaceAttachmentMode AttachmentMode`
    - `bool CanWalkGround`, `bool CanClimbWalls`, `bool CanTraverseCeilings` (согласуются с `OrientationMode` в конструкторе/фабриках)
    - `float MaxStepHeight` (`>= 0f`, максимальная высота ступеньки вдоль антигравитации $-\hat{G}$)
  - **Параметры маршрутизации (оцениваются в runtime на запросах A\*, НЕ требуют перезапечки графа):**
    - `int AreaMask` (32-битная маска разрешённых областей `0..31`, по умолчанию `~0`)
    - `AreaCostTable AreaCosts` (при `null` трактуется как `AreaCostTable.Default`)
  - **Методы `AgentProfile`:**
    - `bool CanStandOnSurfaceAngle(float angleDegrees)` (с численным допуском `AngleToleranceDegrees = 0.25f` на границах вроде `45°` и `90°`)
    - `bool CanUseArea(byte areaId)`
    - `float GetAreaCostMultiplier(byte areaId)`
    - `float ComputeMinAreaCostMultiplier(int areaMask)`
    - `BakeHash128 ComputeBakeProfileHash()` — детерминированный 128-битный хеш **только структурных параметров** (ключ выбора варианта графа в `BakedSurfaceData.GraphVariants[]`).

#### 3.1.3. Четыре эталонных пресета архетипов (под `Golden_01..06` и Showcase `#13`)
Значения откалиброваны под геометрию эталонных сцен (`Golden_01_SlopeRamp`: `0°/20°/45°/90°`; `Golden_03_CeilingLoop`: `0°..180°`, внутренний зал `10×6`; `Golden_04_NarrowPassage`: широкий зал высотой `3.0`, узкий туннель высотой `1.0`, правый дымоход шириной `1.5`):

| Ассет (`NavigationAgentType2D`) | `Radius` (ширина) | `Height` | `MaxGroundSlope` | `OrientationMode` | `AttachmentMode` | `MaxStepHeight` | Ключевое поведение |
|---|---:|---:|---:|---|---|---:|---|
| `Agent_GroundWalker` | `0.30` (`0.60`) | `0.85` | `45°` | `GroundOnly` | `GravityBound` | `0.40` | Ходит по `0°/20°/45°` (`Golden_01`), **проходит** узкий туннель `1.0` (`Golden_04`), не лезет на стены/потолок (`Golden_03`). |
| `Agent_AgileJumper` | `0.25` (`0.50`) | `0.80` | `50°` | `GroundOnly` | `GravityBound` | `0.45` | Мобильный наземный агент; база для `Jump`/`Drop` линков в M3 (`#13`). |
| `Agent_HeavyBrute` | `0.55` (`1.10`) | `1.80` | `30°` | `GroundOnly` | `GravityBound` | `0.35` | Проходит `0°/20°`, отсекает `45°/90°` (`Golden_01`); проходит широкий зал `3.0`, но **отсекается по clearance** в узком туннеле `1.0` (`Golden_04`). |
| `Agent_WallCeilingCrawler` | `0.30` (`0.60`) | `0.70` | `45°` | `FullSurfaceWrap` | `FullSurfaceAdhesion` | `0.30` | Проходит замкнутые внешний и внутренний контуры `0°→90°→180°` (`Golden_03_CeilingLoop`) и вертикальный дымоход `1.5` (`Golden_04`). |

---

### 3.2. Модель геометрического Clearance и разбиение сегментов (`Core.Graph`, задача `#19`)

Для заданного `AgentProfile` и нормализованного набора `DirectedSurfaceSpan[]` (и единичного вектора гравитации $\vec{G}$) `SurfaceGraphBuilder` выполняет три последовательных этапа:

#### Этап 1 — Фильтрация сегментов по ориентации
- Для каждого сегмента `S` вычисляется $\theta = S.\text{ComputeSurfaceAngleDegrees}(\vec{G})$.
- Если `!profile.CanStandOnSurfaceAngle(theta)`, сегмент не создаёт проходимых `WalkableSubspan`, но остаётся в списке **блокирующих препятствий** для проверки clearance других сегментов (если `(S.Flags & SurfaceSpanFlags.IsOneWayPlatform) == 0`).

#### Этап 2 — Интервальный Clearance вдоль сегмента (`WalkableSubspan`)
- Вводится локальный ортонормированный базис сегмента `S`: начало `S.Start`, касательная $\vec{t} = S.\text{Tangent}$, наружная нормаль $\vec{n} = S.\text{OutwardNormal}$, длина $L = S.\text{Length}$.
- Константы допусков:
  - `ClearanceSkinEpsilon = 0.02f` — минимальный отступ от поверхности по $\vec{n}$, исключающий ложное самокасание ступней с опорным полом и коллинеарными соседями;
  - `MinWalkableSubspanLength = 0.01f` — минимальная длина сохраняемого проходимого подинтервала;
  - эффективный боковой полугабарит $R_{\text{eff}} = \max(\text{profile.Radius} - \text{ClearanceSkinEpsilon},\; 0)$.
- **Множество блокирующих сегментов:** все сегменты $O \neq S$, у которых `(O.Flags & SurfaceSpanFlags.IsOneWayPlatform) == 0` (односторонние платформы не блокируют прохождение и не срезают высоту потолка!).
  - *Исключение для смежного выпуклого/вогнутого соседа на том же контуре:* если `O` — непосредственный сосед `S` на том же контуре (`S.End ≈ O.Start` или `O.End ≈ S.Start`), и **оба** сегмента проходимы для `profile`, и угол между ними допустим для `profile.AttachmentMode`, то при вычислении блокировки `O` отсекает край сегмента `S` естественным образом до точки поворота (см. Этап 3 ниже), где оба подинтервала соединяются переходным ребром.
- Для каждого блокирующего сегмента `O`, чей AABB пересекает расширенный AABB объёма `S`:
  1. Точки `O.Start` и `O.End` переводятся в локальные координаты `(u, v)` сегмента `S`:
     $u = (p - S.\text{Start}) \cdot \vec{t}$, $v = (p - S.\text{Start}) \cdot \vec{n}$.
  2. Отрезок `O` в координатах `(u, v)` отсекается полосой $v \in [\text{ClearanceSkinEpsilon},\; \text{profile.Height} - \text{ClearanceSkinEpsilon}]$.
  3. Если отсечённый отрезок не пуст и покрывает $[u_{\min}, u_{\max}]$, добавляется запретный интервал центра агента:
     $$[u_{\min} - R_{\text{eff}},\; u_{\max} + R_{\text{eff}}] \cap [0,\; L]$$
- Объединение всех запретных интервалов вычитается из $[0, L]$, давая набор свободных интервалов $[a_k, b_k]$.
- **Защита от перекрытия твёрдых тел (Solid Interior Exclusion):** для каждого свободного интервала $[a_k, b_k]$ берётся контрольная точка $p_{\text{mid}} = S.\text{Start} + \frac{a_k + b_k}{2}\vec{t} + \min(0.05f, \text{Height} \cdot 0.25f)\vec{n}$. Если $p_{\text{mid}}$ лежит строго внутри любого другого замкнутого твёрдого контура (проверка even-odd по `ClosedSolid` контурам других `SourceId`, не являющихся `OneWay`), интервал отбрасывается (исключает «подземные» участки пола под стоящей на нём стеной вроде `RightChimneyWall` в `Golden_04_NarrowPassage`).
- Для каждого выжившего интервала вычисляется `MeasuredClearance` (минимальное расстояние $v > \text{ClearanceSkinEpsilon}$ до ближайшего блокирующего сегмента над интервалом, ограниченное `MaxMeasuredClearance = 100f` для визуализации Clearance в Editor `#22`) и создаётся `WalkableSubspan` с парой узлов (`StartNodeId` при `t = a_k / L`, `EndNodeId` при `t = b_k / L`) и парой встречных `Walk`-рёбер между ними.

#### Этап 3 — Переходы на углах (выпуклых и вогнутых) и ступеньках (`MaxStepHeight`)
1. **Смежные сегменты контура (`S1.End ≈ S2.Start` в пределах `CornerJoinEpsilon = 1e-3f`):**
   - Под конвенцией ADR-001 (твёрдое тело слева от $\vec{t}$, свободное пространство справа):
     - $\vec{t}_1 \times \vec{t}_2 > 0$ — **выпуклый угол** (внешний поворот вокруг твёрдого тела);
     - $\vec{t}_1 \times \vec{t}_2 < 0$ — **вогнутый угол** (внутренний поворот, например стык пола со склоном в `Golden_01` или внутренний угол пещеры в `Golden_03`).
   - **Допустимость ориентации/прикрепления на угле:**
     - `GravityBound`: переход разрешён, если оба сегмента проходимы для `profile` (оба в пределах `MaxGroundSlopeDegrees`).
     - `WallAdhesion`: переход разрешён, если оба сегмента проходимы для `profile` (пол ↔ пол, пол ↔ стена, стена ↔ стена).
     - `FullSurfaceAdhesion`: переход разрешён между любыми двумя проходимыми сегментами (пол ↔ стена ↔ потолок).
   - **Выпуклый угол:** если последний подинтервал `S1` доходит до `EndT == 1f` (в пределах `1e-4f`), а первый подинтервал `S2` начинается с `StartT == 0f`, и дуга поворота агента вокруг вершины угла $C$ (проверка свободной окружности радиуса `Radius` и контрольной точки по биссектрисе $C + \text{Height} \cdot \text{normalize}(\vec{n}_1 + \vec{n}_2)$ при необходимости; точнее — проверка, что сегмент-перемычка и центр агента $C + R_{\text{eff}}\vec{b}$ не пересекают сторонние блокирующие сегменты $O \notin \{S_1, S_2\}$) свободна, создаются двунаправленные `Walk`-рёбра между `lastSubspan(S1).EndNodeId` и `firstSubspan(S2).StartNodeId` с `BaseDistance = Vector2.Distance(p1, p2)`.
   - **Вогнутый угол:** на вогнутом угле соседний сегмент `S2` входит в положительную $v$-полосу `S1`, естественно подрезая конец `S1` до точки поворота $p_1$ (на расстоянии $\le d_{\text{pivot}}$ от вершины $C$) и начало `S2` до точки $p_2$ (на расстоянии $\le d_{\text{pivot}}$ от $C$), где $d_{\text{pivot}} = \text{profile.Radius} + \text{profile.Height} \cdot |\sin(\text{turnAngle})| + \text{ClearanceSkinEpsilon}$ (ограничено разумным порогом, чтобы не перепрыгивать посторонние стены — фактически проверяется, что отрезок $p_1 \to p_2$ не пересекает ни одного стороннего блокирующего сегмента $O \notin \{S_1, S_2\}$ и что между `p1` и `C`, а также `C` и `p2` нет блокировок от $O \notin \{S_1, S_2\}$!). Если проверка пройдена — создаются двунаправленные `Walk`-рёбра `p1 <-> p2` с `BaseDistance = Vector2.Distance(p1, p2)` (строго евклидово расстояние, гарантирующее допустимость эвристики A\*!).
2. **Ступеньки (`TraversalKind.Step`, `profile.MaxStepHeight > 0`):**
   - Для граничных узлов подинтервалов (где агент может сойти/подняться на смежный наземный сегмент, например через вертикальный уступ-подступенок или соседнюю платформу):
     - Если узел $u$ (наземный сегмент `S1`) и узел $v$ (наземный сегмент `S2`, оба проходят `angle <= MaxGroundSlopeDegrees` и не связаны напрямую `Walk`-ребром) удовлетворяют:
       - проекция смещения $(v - u)$ на антигравитацию $\Delta h = (v - u) \cdot (-\hat{G})$ лежит в $(0,\; \text{profile.MaxStepHeight}]$;
       - горизонтальное расстояние $|(v - u) \cdot \vec{t}_{\text{horiz}}| \le \text{StepMaxHorizontalGap}$ (по умолчанию `Mathf.Max(0.05f, profile.Radius * 0.5f)` — учитывает подрезку у вертикального подступенка на `Radius`!);
       - отрезок подъёма и swept-объём над верхней точкой свободны от посторонних блокирующих препятствий;
     - Создаются двунаправленные рёбра `TraversalKind.Step` (`u -> v` и `v -> u`) с `BaseDistance = Vector2.Distance(u.Position, v.Position)` и `CostMultiplier = 1f`.

---

### 3.3. Топология `SurfaceGraph` (CSR) и Spatial Index (`PlatformNavigation2D.Core.Graph`, задача `#19`)

#### 3.3.1. Структуры графа
- **`TraversalKind` (`public enum : byte`):**
  `Walk = 0`, `Step = 1`, `Jump = 2`, `Drop = 3`, `Climb = 4`, `Ladder = 5`, `RidePlatform = 6`, `Teleport = 7`, `Custom = 8`.
- **`WalkableSubspan` (`public readonly struct`):**
  `int Id`, `int SpanId`, `float StartT`, `float EndT`, `int StartNodeId`, `int EndNodeId`, `float MeasuredClearance`, `byte AreaId`, `SurfaceSpanFlags Flags`.
- **`SurfaceNode` (`public readonly struct`):**
  `int Id`, `int SpanId`, `int SubspanId`, `float ParametricT`, `Vector2 Position`, `Vector2 OutwardNormal`, `byte AreaId`.
- **`GraphEdge` (`public readonly struct`):**
  `int FromNodeId`, `int ToNodeId`, `int SpanId` (`DirectedSurfaceSpan.InvalidId` для переходов между разными spans), `float BaseDistance` (`>= Vector2.Distance(from, to)`), `float CostMultiplier` (`>= 1f` для метрических рёбер Walk/Step), `TraversalKind Kind`, `uint CapabilityMask`, `byte AreaId`, `bool IsOneWay`, `bool IsEnabled`.
- **`SurfacePoint` (`public readonly struct`):**
  `int SpanId`, `int SubspanId`, `float ParametricT`, `Vector2 Position`, `Vector2 OutwardNormal`, `byte AreaId`, `float Distance`.
- **`UniformGrid2D` (`public sealed class`, CSR-сетка):**
  - `Rect Bounds`, `float CellSize`, `int Columns`, `int Rows`, `int[] CellOffsets` (длина `Columns * Rows + 1`), `int[] SubspanIndices`.
  - Константа защиты памяти: `MaxGridCells = 65536`, `MinCellSize = 0.5f`, `MaxCellSize = 16f`.
- **`SurfaceGraph` (`public sealed class`):**
  - Плотные массивы: `DirectedSurfaceSpan[] Spans`, `WalkableSubspan[] Subspans`, `SurfaceNode[] Nodes`, `int[] NodeEdgeOffsets` (`Length == Nodes.Length + 1`), `GraphEdge[] Edges`, `UniformGrid2D SpatialIndex`.
  - Метаданные: `BakeHash128 ProfileHash`, `Vector2 GravityDirection`, `Rect WorldBounds`, `bool HasNonMetricEdges` (`false` в M2, задел под `Teleport` в M3/M4).
  - Read-only индексаторы/свойства (`SpanCount`, `SubspanCount`, `NodeCount`, `EdgeCount`, `GetNodeEdgeRange(int nodeId, out int start, out int count)`).
  - **Spatial Query (strictly 0 B GC):**
    - `bool TryFindNearestSurfacePoint(Vector2 queryPoint, float maxDistance, int areaMask, out SurfacePoint projection)`
    - `bool TryFindNearestSurfacePoint(Vector2 queryPoint, float maxDistance, in AgentProfile profile, out SurfacePoint projection)`
    - Поиск расширяющимися кольцами ячеек `UniformGrid2D` от ячейки `queryPoint` до `min(maxDistance, currentBestDistance)`; детерминированный tie-break при равном `distSq` (в пределах `1e-6f`) — наименьший `SubspanId`.

#### 3.3.2. Сериализация `SurfaceGraph` внутри `BakedSurfaceData` (интеграция с ADR-004)
В `PlatformNavigation2D.Core.Serialization` слот `BakedGraphVariantData` (`ADR-004`) содержит:
- `_profileName` (`string`), `_profileHash` (`BakeHash128`), `_worldBounds` (`Rect`), `_hasNonMetricEdges` (`bool`);
- сериализуемые плоские массивы `[SerializeField]`: `SerializedWalkableSubspan[]`, `SerializedSurfaceNode[]`, `int[] _nodeEdgeOffsets`, `SerializedGraphEdge[]`, `SerializedUniformGrid2D` (`_bounds`, `_cellSize`, `_columns`, `_rows`, `_cellOffsets`, `_subspanIndices`).
- `BakedGraphVariantData.ToSurfaceGraph(DirectedSurfaceSpan[] sharedSpans, Vector2 gravityDirection)` восстанавливает готовый `SurfaceGraph` без пересборки геометрии и clearance!

---

### 3.4. Контракт Zero-GC поиска пути A\* (`PlatformNavigation2D.Core.Search`, задача `#20`)

#### 3.4.1. Типы запроса и результата
- **`PathStatus` (`public enum : byte`):**
  `Complete = 0`, `Partial = 1`, `Unreachable = 2`, `InvalidStart = 3`, `InvalidGoal = 4`, `InvalidGraph = 5`.
- **`PathRequest` (`public readonly struct`):**
  `Vector2 Start`, `Vector2 Goal`, `AgentProfile Profile`, `int AreaMask`, `float MaxProjectionDistance` (по умолчанию `5f`), `bool AllowPartialPath` (по умолчанию `false`), `int MaxExpandedNodes` (по умолчанию `0` — без лимита).
- **`PathWaypoint` (`public readonly struct`):**
  `Vector2 Position`, `Vector2 OutwardNormal`, `int SpanId`, `int SubspanId`, `float ParametricT`, `byte AreaId`, `TraversalKind IncomingTraversal`.
- **`NavigationPathResult` (`public sealed class`, переиспользуемый буфер — 0 B GC):**
  - `PathStatus Status`, `SurfacePoint StartProjection`, `SurfacePoint GoalProjection`, `float TotalCost`, `float TotalDistance`, `int ExpandedNodes`.
  - `IReadOnlyList<PathWaypoint> Waypoints` (внутренний переиспользуемый `List<PathWaypoint>`), `int WaypointCount`, `Clear()`.

#### 3.4.2. `PathQueryContext` и `SurfacePathfinder` (Zero-GC A\*)
- **`PathQueryContext` (`public sealed class`):**
  - Выделяет массивы ёмкостью `graph.NodeCount + 2` (2 виртуальных узла: `virtualStart = nodeCount`, `virtualGoal = nodeCount + 1`) с авторасширением только при росте графа (после warmup — **0 B GC/query**):
    - `_gScore`, `_fScore`, `_parentNode`, `_parentTraversal`, `_nodeGeneration` (`uint[]`), `_nodeState` (`byte[]`: `0 = Unseen`, `1 = Open`, `2 = Closed`);
    - Индексированная бинарная min-куча (`_heapNodes`, `_heapPositions`) для $O(\log V)$ `Push` / `PopMin` / `DecreaseKey` без дубликатов узлов;
    - Счётчик поколений `_generation` (`++_generation` на каждый запрос — $O(1)$ сброс состояния без `Array.Clear` по всему графу; `Array.Clear` только при переполнении `uint.MaxValue`).
  - Метод `EnsureCapacity(int nodeCount)` позволяет выполнить явный прогрев (warmup) перед игровым циклом и бенчмарками.
- **Топология виртуальных узлов старта и цели (гарантия оптимальности против Dijkstra!):**
  1. Проецируются `Start` → `startHit` и `Goal` → `goalHit` с использованием `request.AreaMask` (при неудаче — `InvalidStart` / `InvalidGoal`).
  2. Из `virtualStart` добавляются виртуальные исходящие ребра к `startSubspan.StartNodeId` и `startSubspan.EndNodeId` с точным весом `Vector2.Distance(startHit.Position, node.Position) * areaCost(startHit.AreaId)`.
  3. **Случай одного и того же `WalkableSubspan` (`startHit.SubspanId == goalHit.SubspanId`):** из `virtualStart` дополнительно добавляется прямое виртуальное ребро `virtualStart -> virtualGoal` со стоимостью `Vector2.Distance(startHit.Position, goalHit.Position) * areaCost(startHit.AreaId)`.
     - *Почему это строго оптимально:* на однородной стоимости A\* раскрывает `virtualGoal` немедленно; если же обход через соседнюю более дешёвую область действительно дешевле прямого отрезка по дорогой области (например, болото `cost = 10`), A\* найдёт именно более дешёвый обход и совпадёт с Dijkstra-оракулом!
  4. Когда A\* раскрывает `goalSubspan.StartNodeId` или `goalSubspan.EndNodeId`, дополнительно релаксируется виртуальное ребро в `virtualGoal` со стоимостью `Vector2.Distance(node.Position, goalHit.Position) * areaCost(goalHit.AreaId)`.
- **Допустимая эвристика (Admissible Heuristic):**
  - `minAreaCost = request.Profile.ComputeMinAreaCostMultiplier(request.AreaMask)` (строго `> 0f`).
  - Если `graph.HasNonMetricEdges`: `heuristicScale = 0f` (безопасный откат к Дейкстре для телепортов, разд. 10 плана).
  - Иначе: `heuristicScale = minAreaCost`, и для любого узла `u`:
    $$h(u) = \text{Vector2.Distance}(u.\text{Position},\; \text{goalHit.Position}) \times \text{heuristicScale}$$
  - Для каждого ребра `e`: если `!e.IsEnabled` или `!((1 << e.AreaId) & request.AreaMask) != 0`, ребро пропускается; иначе `edgeCost = e.BaseDistance * e.CostMultiplier * request.Profile.GetAreaCostMultiplier(e.AreaId)`.
  - Поскольку `BaseDistance >= EuclideanLength`, `CostMultiplier >= 1f` и `areaCost >= minAreaCost`, выполняется $h(u) \le h^*(u)$ — **доказанная оптимальность стоимости пути A\* относительно независимого Dijkstra-оракула**.
  - Детерминированный tie-break в min-куче: при равном `fScore` (в пределах `1e-5f`) предпочтение отдаётся большему `gScore` (быстрее к цели), затем меньшему `nodeId`.
- **Обработка `AllowPartialPath` (`PathStatus.Partial`):**
  - Во время поиска отслеживается достижимый закрытый узел с минимальной евклидовой дистанцией до `goalHit.Position` (tie-break: меньший `gScore`, затем меньший `nodeId`). Если `virtualGoal` недостижим и `AllowPartialPath == true`, восстанавливается оптимальный путь до этого ближайшего узла со статусом `PathStatus.Partial`.
- **Очистка промежуточных коллинеарных точек:**
  - При восстановлении `Waypoints` промежуточная точка `B` между `A` и `C` удаляется, только если все три лежат на одной прямой (отклонение $\le 10^{-4}$), имеют одинаковые `OutwardNormal` (`dot >= 1 - 1e-4`), `AreaId` и `IncomingTraversal == TraversalKind.Walk`. Углы, `Step`-переходы, смена `AreaId`, старт и финиш сохраняются всегда.

---

### 3.5. Unity Runtime API (`PlatformNavigation2D.Unity.World`, задача `#21`)

1. **`NavigationAgentType2D : ScriptableObject`** (`Runtime/Unity/World/`):
   - Инспекторная обёртка над всеми структурными полями `AgentProfile` + `AreaMask` + опциональные переопределения стоимостей областей.
   - `OnValidate()` зажимает все поля в валидные границы (`Radius >= 0.01f`, `Height >= 0.01f`, `MaxGroundSlopeDegrees ∈ [0, 89]`, `MaxStepHeight >= 0`).
   - `AgentProfile ToCoreProfile(NavigationAreaCatalog2D catalog = null)` и `BakeHash128 BakeProfileHash`.
2. **`NavigationAreaCatalog2D : ScriptableObject`** (`Runtime/Unity/World/`):
   - Имена и базовые множители стоимости для 32 областей `0..31` (область `0` = `"Walkable"`, множитель `1f`).
   - Конвертация в `AreaCostTable` (кэшируется, пересобирается при `OnValidate`).
3. **`NavigationSurface2D` (дополнение в `#21`):**
   - Добавляется список запекаемых профилей `[SerializeField] private NavigationAgentType2D[] _agentTypes;` (если пуст, при Bake используется профиль `AgentProfile.DefaultGroundWalker`), и хеши этих профилей включаются в `SourceInputHash` (чтобы правка габаритов/уклона профиля автоматически делала `IsBakeStale == true`).
4. **`SurfaceSample2D` (`readonly struct`) и `NavigationPathBuffer2D` (`sealed class`, обёртка над `NavigationPathResult`):**
   - Предоставляют чистый геймплейный API в `PlatformNavigation2D.Unity.World` без навязывания внутренних деталей `Core.Search` (или напрямую реэкспортируют/оборачивают `SurfacePoint` / `NavigationPathResult`).
5. **`NavigationWorld2D : MonoBehaviour`** (`Runtime/Unity/World/`):
   - Связывает активные `NavigationSurface2D` (поддерживает привязку через инспектор + регистрацию в `OnEnable`/`OnDisable`), опциональный `NavigationAreaCatalog2D` и кэш восстановленных `SurfaceGraph` по `ProfileHash` (с авто-инвалидацией при росте `NavigationBakeAsset2D.Revision`).
   - Управляет переиспользуемым `PathQueryContext` (zero-GC в steady-state; без сырой логики в `Update` — `Update` не объявляется вообще!).
   - Корректно работает при `Enter Play Mode Options` (disabled domain reload): очищает статические кэши в `[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]` (если используются) и сбрасывает инстансный кэш в `OnDisable`/`OnDestroy`.
   - Публичный zero-GC API:
     - `bool TryGetGraph(NavigationAgentType2D agentType, out SurfaceGraph graph)`
     - `bool TrySamplePosition(Vector2 worldPosition, NavigationAgentType2D agentType, float maxDistance, out SurfaceSample2D hit)`
     - `bool TryCalculatePath(Vector2 start, Vector2 destination, NavigationAgentType2D agentType, NavigationPathBuffer2D resultBuffer, bool allowPartialPath = false, float maxProjectionDistance = 5f)`

---

## 4. Последствия

### Позитивные
- Однозначно решён вопрос 4 раздела 18 плана: per-profile baked CSR variants + `WalkableSubspan` дают точный clearance на длинных сегментах и вогнутых/выпуклых углах при **0 B GC** на runtime-запросах A\*.
- Математически доказана оптимальность A\* относительно независимого Dijkstra-оракула (включая разные `AreaCostMultipliers`, `OneWay` и старт/цель на одном сегменте).
- 4 эталонных пресета (`GroundWalker`, `AgileJumper`, `HeavyBrute`, `WallCeilingCrawler`) откалиброваны под существующие `Golden_01..05` и напрямую переиспользуются в Interactive Showcase (`#13`) в Спринте 3.

### Компромиссы и ограничения
- На этапе M2 в `SurfaceGraph` присутствуют переходы `Walk` и `Step`; ручные/автоматические `Jump` и `Drop` (`NavigationLink2D`) подключаются в Спринте 3 (M3) поверх тех же CSR-структур и `TraversalKind`.
- Динамические перемещаемые острова (`NavigationIsland` runtime transforms) и инкрементальная пересборка остаются этапом M4.
- Для очень больших карт при редком изменении `AgentProfile` требуется повторный Bake соответствующего профиля в `NavigationSurface2D`.

---

## 5. Затронутые роли и контракты

| Роль | Обязательства по ADR-005 |
|---|---|
| `core` (`#19`, `#20`) | Реализовать `Core.Profiles` (`AgentOrientationMode`, `SurfaceAttachmentMode`, `AreaCostTable`, `AgentProfile`), `Core.Graph` (`TraversalKind`, `WalkableSubspan`, `SurfaceNode`, `GraphEdge`, `SurfacePoint`, `UniformGrid2D`, `SurfaceGraph`, `SurfaceGraphBuilder` с 3-фазным clearance, углами и `MaxStepHeight`), сериализацию `BakedGraphVariantData` в `Core.Serialization`, а также `Core.Search` (`PathStatus`, `PathRequest`, `PathWaypoint`, `NavigationPathResult`, `PathQueryContext`, `SurfacePathfinder` с 0 B GC после warmup). Соблюдать правило перегрузок C# 9.0 из `ADR-004`. |
| `unity` (`#21`) | Реализовать `NavigationAgentType2D`, `NavigationAreaCatalog2D`, `SurfaceSample2D`, `NavigationPathBuffer2D`, `NavigationWorld2D` в `Runtime/Unity/World/`, интегрировать список `_agentTypes` в `NavigationSurface2D` и создать 4 ассета пресетов в `NavMesh2D/Assets/Settings/Navigation/` (`Agent_GroundWalker`, `Agent_AgileJumper`, `Agent_HeavyBrute`, `Agent_WallCeilingCrawler`). |
| `editor` (`#22`) | Реализовать Custom Inspector `NavigationSurface2D` (`Bake`/`Clear`/`Validate`, `Undo/Redo`, `Stale Bake`, статистика `Spans`/`Nodes`/`Edges`/`Profiles`/`BakeHash`) и режимы Gizmos (`Geometry`, `Walkability`, `Clearance`, `Graph`) по выбранному `NavigationAgentType2D`, читая `SurfaceGraph.Subspans`/`Nodes`/`Edges` без пересчёта геометрии и с 0 B GC на `Repaint`. |
| `qa` (`#23`) | Реализовать независимый Dijkstra-оракул, fuzz-проверку оптимальности A\*, тесты clearance на `Golden_04_NarrowPassage` (`GroundWalker` vs `HeavyBrute`), петли на `Golden_03_CeilingLoop` (`WallCeilingCrawler`), уклонов на `Golden_01_SlopeRamp`, PlayMode-тесты `NavigationWorld2D` и бенчмарк `M2_PathfindingBaseline` (1000 запросов, ассерт **0 B GC/query**). |
