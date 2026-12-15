# ADR-001: Coordinate Spaces, Transform Normalization, Core/Collider2D Boundary, EdgeCollider2D & PlatformEffector2D

**Статус:** Принято (M0 / Спринт 1)  
**Дата:** 2026-12-16  
**Связанные разделы плана:** Разделы 3, 5, 9, 16, 17, 18 (вопрос 2) [PlatformNavigation2D_Development_Plan.md](../PlatformNavigation2D_Development_Plan.md)  
**Связанные документы:** [AssemblyLayout.md](../architecture/AssemblyLayout.md), [CodingStandards.md](../architecture/CodingStandards.md), [ADR-002](ADR-002-surface-graph-and-spans.md)  
**Затронутые роли:** `core`, `unity`, `editor`, `qa`

---

## 1. Контекст

`Platform Navigation 2D` строит независимый ориентированный граф поверхностей на базе 2D-коллайдеров Unity (`BoxCollider2D`, `PolygonCollider2D`, а на последующих этапах — `EdgeCollider2D`, `CompositeCollider2D` и `PlatformEffector2D`).

На этапе геометрического фундамента необходимо однозначно зафиксировать четыре взаимосвязанных вопроса:
1. В каких пространствах координат живут исходные контуры, статический граф и динамические острова, и как трансформируются `offset`, `position`, `rotation`, неравномерный и отрицательный `lossyScale` (включая вложенные родительские `Transform`).
2. Где проходит граница между чистым ядром `Runtime/Core` и Unity-типами `Collider2D` / `Transform` / `MonoBehaviour`, чтобы геометрический код оставался полностью тестируемым вне сцены.
3. Как согласовывать направление обхода (winding) и наружные нормали для внешних контуров, внутренних отверстий (`holes`) и отражённых трансформаций (`scale.x < 0` / `scale.y < 0`).
4. Какую семантику «поверхности» имеют разомкнутые цепочки (`EdgeCollider2D`) и односторонние платформы (`PlatformEffector2D`).

---

## 2. Рассмотренные варианты

### 2.1. Граница между `Runtime/Core` и `Collider2D`
- **Вариант A — Чтение `Collider2D` напрямую внутри `Runtime/Core`:**
  - *Плюсы:* нет отдельного слоя-адаптера.
  - *Минусы:* нарушает базовый архитектурный принцип (разд. 3 и 16 плана) — ядро начинает зависеть от `Collider2D`, `Transform`, `GameObject`, `Physics2D`; юнит-тесты нормализации и извлечения геометрии невозможны без создания сцены и `GameObject`; усложняется будущий перенос hot path на Burst/Jobs.
- **Вариант B — Чистые DTO-дескрипторы и алгоритмы в `Runtime/Core` + тонкий адаптер `Collider2DSourceAdapter` в `Runtime/Unity` (выбран):**
  - *Плюсы:* `Runtime/Core` на 100% не зависит от сцены, `MonoBehaviour` и `Collider2D`; вся геометрическая математика (вкл. `offset`, матрицы, mirrored scale, фильтрацию, holes, winding, детерминизм) живёт в одном месте в `Core` и покрывается быстрыми EditMode-тестами без `GameObject`; слой `Unity` содержит лишь тонкий адаптер без геометрической логики.
  - *Минусы:* небольшой промежуточный слой DTO (`RawBoxSource2D`, `RawContourSource2D`), который окупается сразу же на тестах, сериализации и динамических островах.

### 2.2. Пространство координат графа
- **Вариант A — Хранить все вершины графа в локальном пространстве каждого коллайдера и трансформировать на лету при каждом запросе A\*:**
  - *Плюсы:* упрощает сдвиг отдельного объекта.
  - *Минусы:* резкий рост стоимости пространственных запросов и A\* для статического мира; невозможно объединять/индексировать статические поверхности в едином мировом spatial index без повторных матричных преобразований.
- **Вариант B — Единое мировое пространство для статического мира + локальное пространство острова для динамических твёрдых тел (выбран):**
  - *Плюсы:* нулевые накладные расходы на преобразование координат в static world A\*; прозрачная модель для динамических `NavigationIsland` в M4 (один `LocalToWorld` на остров).
  - *Минусы:* при изменении `Transform` статического коллайдера требуется пересборка/инвалидация статического bake (ожидаемо и отслеживается через stale-hash).

### 2.3. Обработка отражённых трансформаций (`Mirrored Transforms`) и Winding
- **Вариант A — Проверять `transform.localScale.x < 0 ^ transform.localScale.y < 0` и вручную переворачивать массив вершин:**
  - *Плюсы:* кажется простым на одном объекте.
  - *Минусы:* ломается при отрицательном `scale` у родительского `Transform` в иерархии, при нетривиальном вложении `holes` и не страхует от изначально произвольного порядка вершин у `PolygonCollider2D`.
- **Вариант B — Полное аффинное преобразование через `Matrix4x4 localToWorld`, проверка 2D-определителя $\det(A)$ для вырождения + восстановление канонического winding в целевом пространстве через глубину вложенности (even-odd) и ориентированную площадь (выбран):**
  - *Плюсы:* корректно обрабатывает произвольную иерархию родительских `Transform`, неравномерный scale, `scale.x < 0`, `scale.y < 0`, оба `< 0`, поворот на любой угол и произвольный исходный порядок вершин коллайдера; гарантирует единую формулу наружной нормали для внешних контуров и отверстий.
  - *Минусы:* требует расчёта вложенности контуров для multi-path полигонов (тривиально и быстро для типичных 2D-коллайдеров).

---

## 3. Решение

### 3.1. Пространства координат (Coordinate Spaces)
В пакете определены три явных 2D-пространства координат (правая система XY: `+X` вправо, `+Y` вверх; координата `Z` при 2D-проекции отбрасывается):

1. **Collider Local Space (`L`):** пространство сырых вершин/размеров коллайдера до применения `Collider2D.offset` и `Transform`.
   - Для `BoxCollider2D`: прямоугольник размера `Size = (w, h)` центрирован вокруг `Offset` в пространстве объекта: углы до матрицы `LocalToWorld` равны `Offset + (±w/2, ±h/2)`.
     - *Примечание (M1 baseline):* `BoxCollider2D.edgeRadius == 0` является базовым случаем Спринта 1. При `edgeRadius > 0` в M1 допускается либо расширение на `edgeRadius` с диагностическим предупреждением, либо контролируемая аппроксимация скруглённых углов в последующем инкременте.
   - Для `PolygonCollider2D` / `EdgeCollider2D`: каждая вершина `p_local` смещается на `Offset`:
     $$p_{\text{obj}} = p_{\text{local}} + \text{offset}$$
2. **Target Graph Space (`T`):**
   - Для **статического мира (M1–M3):** **World Space (`W`)**, преобразование задаётся матрицей `Transform.localToWorldMatrix` (используется 2D-аффинная проекция XY-плоскости):
     $$x_w = m_{00} x_{\text{obj}} + m_{01} y_{\text{obj}} + m_{03}, \qquad y_w = m_{10} x_{\text{obj}} + m_{11} y_{\text{obj}} + m_{13}$$
   - Для **динамического жёсткого острова (`NavigationIsland`, M4):** **Island Local Space (`I`)**, преобразование задаётся матрицей `islandTransform.worldToLocalMatrix * colliderTransform.localToWorldMatrix`, а в runtime обновляется только матрица `LocalToWorld` самого острова.
3. **Устойчивость и валидация матрицы преобразования:**
   Верхняя левая $2 \times 2$ подматрица:
   $$A = \begin{pmatrix} m_{00} & m_{01} \\ m_{10} & m_{11} \end{pmatrix}, \qquad \det(A) = m_{00} m_{11} - m_{01} m_{10}$$
   - Если $|\det(A)| \le \epsilon_{\det}$ (по умолчанию `MinDeterminantEpsilon = 1e-6f`, например нулевой `scale.x`/`scale.y` или поворот на 90° вокруг X/Y, схлопывающий фигуру в отрезок): источник **отбрасывается** и фиксируется диагностика `GeometryDiagnosticCode.DegenerateTransform`.
   - Если $\det(A) < 0$: трансформация меняет ориентацию (нечётное число отрицательных осей масштаба с учётом всей иерархии родителей).
   - Если компоненты матрицы содержат `NaN` или `Infinity`: источник отбрасывается с диагностикой `GeometryDiagnosticCode.DegenerateTransform`.
   - Если у источника присутствует ощутимый наклон вне плоскости XY (ненулевые `m20`/`m21` выше допуска), допускается предупреждение `GeometryDiagnosticCode.NonPlanarTransform` в диагностике редактора.

### 3.2. Конвенция Winding и формула `OutwardNormal`
Для всех замкнутых твёрдых контуров (`ContourKind.ClosedSolid`) после перевода в целевое пространство `T`:

1. Вычисляется ориентированная удвоенная площадь (формула шнурков / shoelace):
   $$2A = \sum_{i=0}^{n-1} (x_i y_{i+1} - x_{i+1} y_i), \quad (x_n, y_n) = (x_0, y_0)$$
   - $A > 0$ — обход против часовой стрелки (**CCW**).
   - $A < 0$ — обход по часовой стрелке (**CW**).
   - $|A| \le \epsilon_{\text{area}}$ — вырожденный контур (отбрасывается с диагностикой `DegenerateContour`).
2. Для многоконтурного источника (`PolygonCollider2D` с несколькими paths) определяется глубина вложенности каждого контура `depth` в пространстве `T` (число других замкнутых контуров того же источника, строго содержащих представительную точку данного контура — правило чётности **even-odd**):
   - **Чётная глубина (`depth % 2 == 0`):** внешняя граница твёрдого тела (включая твёрдый остров внутри пещеры) → принудительно ориентируется **CCW** ($A > 0$).
   - **Нечётная глубина (`depth % 2 == 1`):** внутреннее отверстие / полость (`hole`, например пещера в `Golden_02_ConcaveCave`) → принудительно ориентируется **CW** ($A < 0$), помечается флагом `SurfaceSpanFlags.IsHoleBoundary`.
3. **Универсальная формула наружной нормали (в свободное пространство):**
   При принятой ориентации (CCW для твёрдого внешнего контура, CW для внутреннего отверстия) **твёрдое тело всегда находится СЛЕВА от направленного ребра $Start \to End$, а свободное пространство — СПРАВА**.
   Следовательно, для каждого направленного сегмента:
   $$\vec{t} = \frac{End - Start}{\|End - Start\|}, \qquad \vec{n}_{\text{outward}} = (t_y,\ -t_x)$$
   *Проверка:*
   - Верхняя грань квадрата $(1,1) \to (0,1)$ (CCW): $\vec{t} = (-1, 0) \Rightarrow \vec{n}_{\text{outward}} = (0, +1)$ (пол, смотрит вверх в свободное пространство).
   - Нижняя грань внутренней пещеры $(1,0) \to (0,0)$ (CW): $\vec{t} = (-1, 0) \Rightarrow \vec{n}_{\text{outward}} = (0, +1)$ (пол внутри пещеры, смотрит вверх в свободное пространство пещеры).
   - Верхняя грань внутренней пещеры $(0,1) \to (1,1)$ (CW): $\vec{t} = (+1, 0) \Rightarrow \vec{n}_{\text{outward}} = (0, -1)$ (потолок пещеры, смотрит вниз в свободное пространство).
   - Отражённый объект (`scale.x = -1, scale.y = 1`): после матричного преобразования исходный CCW-квадрат становится CW, но шаг (2) определяет `depth == 0` и разворачивает его обратно в CCW — нормали снова гарантированно смотрят наружу!

### 3.3. Граница между `Runtime/Core` и `Runtime/Unity` (`Collider2D`)
`Runtime/Core` **не имеет** ссылок на `Collider2D`, `Transform`, `GameObject` или `MonoBehaviour`. Взаимодействие слоёв строится через чистые дескрипторы в `PlatformNavigation2D.Core.Geometry`:

- **`RawBoxSource2D`** (`readonly struct`):
  - `int SourceId` (стабильный ID источника; из Unity передаётся `collider.GetInstanceID()` для диагностики и маппинга)
  - `byte AreaId` (0..31, по умолчанию `0`)
  - `Vector2 Size` (локальный размер `BoxCollider2D.size`)
  - `Vector2 Offset` (локальное смещение `Collider2D.offset`)
  - `Matrix4x4 LocalToWorld` (матрица преобразования в целевое пространство `T`)
  - `bool IsEnabled` (в Unity: `collider.enabled && collider.gameObject.activeInHierarchy`)
  - `bool IsTrigger` (`collider.isTrigger`)
  - `int Layer` (`0..31`, из `collider.gameObject.layer`)
  - `OneWayEffectorInfo Effector` (по умолчанию `IsOneWay = false`)
- **`RawContourSource2D`** (`readonly struct`):
  - `int SourceId`, `byte AreaId`
  - `ContourKind Kind` (`ClosedSolid` | `OpenChain`)
  - `EdgeSurfacePolicy EdgePolicy` (используется для `OpenChain`, по умолчанию `BothSides`)
  - `Vector2 Offset`, `Matrix4x4 LocalToWorld`
  - `bool IsEnabled`, `bool IsTrigger`, `int Layer`
  - `OneWayEffectorInfo Effector`
  - Ссылка на буфер вершин в локальных координатах (`ReadOnlyMemory<Vector2>` или диапазон `int VertexStart, int VertexCount` в общем массиве/списке — без лишних аллокаций на каждый path)
- **`GeometryExtractionFilter`** (`readonly struct`):
  - `int LayerMaskBits` (битовая маска слоёв; default `~0`, т.е. все слои; в Unity мапится из `LayerMask.value`)
  - `bool IncludeTriggers` (default `false` — триггеры исключаются по умолчанию)
  - `bool IncludeDisabled` (default `false`)
- **`GeometryExtractor2D`** (живёт в `PlatformNavigation2D.Core.Geometry`, зона `core`):
  - Выполняет фильтрацию по `GeometryExtractionFilter` (`IsEnabled`, `IsTrigger`, `((1 << Layer) & LayerMaskBits) != 0`).
  - Разворачивает `RawBoxSource2D` в 4 вершины локального CCW-прямоугольника.
  - Переводит вершины с учётом `Offset` и `LocalToWorld`, проверяет $\det(A)$.
  - Делегирует нормализацию, разрешение `holes`, winding и каноническую сортировку в `ContourNormalizer`.
  - Возвращает нормализованные `DirectedSurfaceSpan` и список `GeometryDiagnostic`.
- **`Collider2DSourceAdapter`** (живёт в `PlatformNavigation2D.Unity.Adapters`, зона `unity`):
  - Тонкий адаптер без геометрических алгоритмов.
  - В Спринте 1 поддерживает `BoxCollider2D` и `PolygonCollider2D` (все paths через переиспользуемый `List<Vector2>` и `polygon.GetPath(pathIndex, scratchBuffer)`).
  - Передаёт собранные `RawBoxSource2D` / `RawContourSource2D` в `Core.Geometry.GeometryExtractor2D`.
  - *Ограничение Спринта 1 (разд. 17 плана):* `CompositeCollider2D`, `EdgeCollider2D`, `CapsuleCollider2D` и `CircleCollider2D` в Спринт 1 не включаются и добавляются в последующих инкрементах M1 после стабилизации базового интерфейса.

### 3.4. Трактовка `EdgeCollider2D` и `PlatformEffector2D` (контракт для M1.2+)
Чтобы не перепроектировать модель `DirectedSurfaceSpan` при добавлении `EdgeCollider2D` и `PlatformEffector2D`, их семантика фиксируется заранее:

1. **`EdgeCollider2D` (`ContourKind.OpenChain`):**
   - Разомкнутая полилиния имеет нулевую толщину и не имеет «внутренности» — вычислить winding через знак площади невозможно.
   - По умолчанию (`EdgeSurfacePolicy.BothSides`, если не активен `PlatformEffector2D`) каждый нормализованный сегмент $A \to B$ порождает **два противоположно направленных `DirectedSurfaceSpan`** с флагом `SurfaceSpanFlags.IsOpenEdge`:
     - прямой $A \to B$ с нормалью $\vec{n}_R = (t_y, -t_x)$;
     - обратный $B \to A$ с нормалью $\vec{n}_L = -\vec{n}_R = (-t_y, t_x)$.
   - *Почему это удобно:* порядок расстановки точек `EdgeCollider2D` дизайнером (слева направо или справа налево) не ломает навигацию: наземный агент (ADR-003) автоматически использует верхнюю сторону, а потолочный агент — нижнюю. При необходимости односторонней тонкой грани без эффектора допускаются явные режимы `RightSideOnly` / `LeftSideOnly` (с учётом знака $\det(A)$ при отражении!).
2. **`PlatformEffector2D` (`OneWayEffectorInfo`):**
   - Когда у `Collider2D` включён `usedByEffector == true` и на том же `GameObject` активен `PlatformEffector2D` с `useOneWay == true`:
     - В `Unity`-адаптере вычисляется мировое направление «верха» эффектора `AllowedNormalWorld`: ось `transform.up` в XY-плоскости, повёрнутая на `rotationalOffset` (в градусах против часовой стрелки, с нормализацией в XY) — требуется верификация PlayMode-тестом против Physics2D Unity 6 при реализации M1.2.
     - Допустимый полуугол: `halfArc = clamp(surfaceArc, 0°, 360°) * 0.5f`.
     - В `Core` для каждого сегмента-кандидата проверяется `angle(outwardNormal, AllowedNormalWorld) <= halfArc`:
       - сегменты **внутри дуги** сохраняются и помечаются флагом `SurfaceSpanFlags.IsOneWayPlatform` (по ним можно ходить сверху, но снизу они проницаемы при проверке траектории прыжка/clearance);
       - сегменты **вне дуги** (нижняя грань и торцы односторонней платформы) **исключаются** из проходимых поверхностей и не блокируют прохождение снизу вверх.

---

## 4. Последствия

### Позитивные
- `Runtime/Core` остаётся чистым, детерминированным и тестируемым в EditMode без создания `GameObject` и сцен.
- Единая формула `outwardNormal = (t.y, -t.x)` работает для внешних контуров, пещер/отверстий и зеркально отражённых `Transform` без ветвлений по знаку `localScale`.
- `EdgeCollider2D` и `PlatformEffector2D` встраиваются в ту же модель `DirectedSurfaceSpan` без ломки контрактов Спринта 1.

### Компромиссы и ограничения
- Присутствует минимальный мост `Collider2DSourceAdapter` в `Runtime/Unity`, который `core` и `unity` обязаны синхронизировать при добавлении новых типов коллайдеров (`CompositeCollider2D`, `EdgeCollider2D`).
- `BoxCollider2D.edgeRadius > 0` и непланарные 3D-повороты вне плоскости XY не являются целью Спринта 1 (диагностируются или обрабатываются в последующих инкрементах).
- Определение вложенности multi-path полигонов предполагает, что исходные контуры одного `PolygonCollider2D` корректны (без самопересечений); самопересекающиеся контуры должны выявляться диагностикой валидатора.

---

## 5. Затронутые роли и контракты

| Роль | Обязательства по ADR-001 |
|---|---|
| `core` | Реализовать `RawBoxSource2D`, `RawContourSource2D`, `GeometryExtractionFilter`, `ContourNormalizationOptions`, `OneWayEffectorInfo`, `GeometryDiagnostic`, `ContourNormalizer` и `GeometryExtractor2D` в `Runtime/Core/Geometry/` без ссылок на `Collider2D`/`Transform`/`MonoBehaviour`. Обеспечить even-odd winding (CCW outer / CW hole) и `outwardNormal = (t.y, -t.x)`. |
| `unity` | Реализовать тонкий `Collider2DSourceAdapter` в `Runtime/Unity/Adapters/` для `BoxCollider2D` и `PolygonCollider2D` (с переиспользуемым буфером `GetPath`), использовать его в `NavigationSurface2D`. Создать 5 Golden Scenes, включая `Golden_02_ConcaveCave` (holes) и `Golden_05_DisconnectedPlatforms` (rotation + `scale.x < 0`). |
| `editor` | Отображать `outwardNormal` и диагностику (`DegenerateTransform`, `DegenerateContour`, `IsHoleBoundary`) в Scene View Gizmos. |
| `qa` | Покрыть EditMode-тестами: чистый `Core` без сцены (offset, rotation, non-uniform scale, `scale.x < 0`, `scale.y < 0`, оба `< 0`, parent negative scale, zero scale, holes, фильтрация `enabled`/`isTrigger`/`LayerMask`) и сквозную проверку 5 Golden Scenes. |
