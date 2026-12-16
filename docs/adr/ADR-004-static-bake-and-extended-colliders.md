# ADR-004: Static Bake Serialization Format, Versioning, BakeHash, Extended M1.2 Colliders & C# 9.0 Overload Rules

**Статус:** Принято (Спринт 2 / M1.2)  
**Дата:** 2026-12-16  
**Связанные разделы плана:** Разделы 5, 6, 9, 11, 16, 18 (вопрос 2) [PlatformNavigation2D_Development_Plan.md](../PlatformNavigation2D_Development_Plan.md)  
**Связанные документы:** [ADR-001](ADR-001-coordinate-spaces.md), [ADR-002](ADR-002-surface-graph-and-spans.md), [ADR-003](ADR-003-agent-orientation-and-gravity.md), [CodingStandards.md](../architecture/CodingStandards.md), [AssemblyLayout.md](../architecture/AssemblyLayout.md)  
**Затронутые роли:** `core`, `unity`, `editor`, `qa`

---

## 1. Контекст

По итогам Спринта 1 (`48/48` тестов, `0 B` GC/run на M0 baseline) стабилизирован геометрический фундамент для `BoxCollider2D` и `PolygonCollider2D`. Для завершения вехи **M1 (Geometry & Static Bake)** и подготовки к **M2 (SurfaceGraph & A\*)** необходимо зафиксировать три архитектурных стыка:

1. **Расширение геометрических источников (M1.2):** поддержка `EdgeCollider2D` (открытые цепочки), `CompositeCollider2D` (включая связку `TilemapCollider2D` + `CompositeCollider2D` без дублирования поглощённых коллайдеров) и `PlatformEffector2D` (односторонние платформы).
2. **Сериализация статического Bake, версионирование и `BakeHash`:** чистый формат хранения в `PlatformNavigation2D.Core.Serialization` (без ссылок на `UnityEngine.Object`), обёртка `NavigationBakeAsset2D : ScriptableObject` в `PlatformNavigation2D.Unity.World`, детерминированное определение `IsBakeStale` в редакторе и протокол несовместимости/миграции версий.
3. **Эргономика публичного API в C# 9.0 (по находке QA из `#12`):** исключение неоднозначности перегрузки `CS0121` при передаче массивов `T[]` в методы с перегрузками `(ReadOnlySpan<T>)` и `(IReadOnlyList<T>)`.

---

## 2. Рассмотренные варианты

### 2.1. Обработка `EdgeCollider2D.edgeRadius` в v1
- **Вариант A — Всегда строить аппроксимированную капсульную оболочку (offset polyline + скруглённые торцы):**
  - *Плюсы:* геометрически повторяет толщину капсулы Physics2D.
  - *Минусы:* многократно увеличивает число `DirectedSurfaceSpan` на каждом стыке/торце, меняет высоту поверхности относительно исходной полилинии дизайнера, усложняет связывание с `PlatformEffector2D` и порождает самопересечения на острых углах.
- **Вариант B — Осевая полилиния (centerline `OpenChain`) в v1 + явная диагностика при `edgeRadius > 0` (выбран):**
  - *Плюсы:* полностью согласуется с уже принятой политикой `BoxCollider2D.edgeRadius` в `GeometryExtractor2D` (`GeometryDiagnosticCode.UnsupportedEdgeRadius`), сохраняет минимальное и точное число spans, не создаёт ложных самопересечений и однозначно комбинируется с `PlatformEffector2D`.
  - *Минусы:* визуальная толщина `edgeRadius > 0` не расширяет навигационную грань в v1 (явно предупреждается диагностикой `UnsupportedEdgeRadius`).

### 2.2. Обработка `CompositeCollider2D` (`Outlines` vs `Polygons`) и дедупликация дочерних коллайдеров
- **Вариант A — Поддержать только `GeometryType.Outlines` и падать/игнорировать `GeometryType.Polygons`:**
  - *Плюсы:* проще адаптер.
  - *Минусы:* пользователи часто переключают `CompositeCollider2D` в `Polygons` (например, для стабильной физики или raycast); полный отказ ухудшает UX и нарушает принцип «работает из коробки».
- **Вариант B — Нативная поддержка `Outlines` (предпочтительный режим без швов) + отмена парных внутренних рёбер для `Polygons` в `Core` + обязательный пропуск поглощённых коллайдеров через Unity 6 API `compositeOperation`/`composite` (выбран):**
  - *Плюсы:* оба режима `CompositeCollider2D` дают чистые внешние контуры и отверстия без внутренних фантомных граней; используется актуальный API Unity 6 (`collider.composite != null` / `collider.compositeOperation != CompositeOperation.None`) без deprecated-предупреждений `CS0618` на `usedByComposite`.
  - *Минусы:* при `Polygons` с Т-образными стыками (T-junctions) между выпуклыми подполигонами частичные перекрытия швов требуют дополнительной нормализации (фиксируем диагностику-подсказку рекомендовать `Outlines` при наличии непарных стыков, одновременно чисто схлопывая все точные парные швы).

### 2.3. Формат сериализации Bake и совместимость с Unity `ScriptableObject`
- **Вариант A — Бинарный `byte[]` blob в `NavigationBakeAsset2D`:**
  - *Плюсы:* компактный файл на диске.
  - *Минусы:* непрозрачные диффы в git, ручной парсинг endianness/версий каждого поля, сложнее инспектировать в Debug Inspector.
- **Вариант B — Чистые `[Serializable]` DTO-структуры с `[SerializeField]`-полями в `Core.Serialization`, нативно сериализуемые Unity внутри `NavigationBakeAsset2D` (выбран):**
  - *Плюсы:* нулевые сторонние зависимости, полная совместимость с Unity Asset Serializer (`ScriptableObject`), `JsonUtility` и Domain Reload, прозрачная структура, быстрая загрузка без распаковки сложных графов объектов и задел под вложенные варианты `SurfaceGraph` из `ADR-005`.
  - *Минусы:* `DirectedSurfaceSpan` как `readonly struct` с auto-properties не сериализуется Unity напрямую, поэтому в `Core.Serialization` выделяется зеркальный `SerializedSurfaceSpan` с `[SerializeField]`-полями и дешёвой 1:1 конвертацией.

### 2.4. Алгоритм `BakeHash` для `IsBakeStale`
- **Вариант A — Стандартный `System.HashCode` / `string.GetHashCode()`:**
  - *Отвергнуто:* в .NET `HashCode` и `string.GetHashCode()` рандомизируются на каждый запуск процесса (per-process seed) — гарантированно ложные `IsBakeStale` после перезапуска Unity.
- **Вариант B — Детерминированный 128-битный `BakeHash128` (двухканальный 64-битный FNV-1a + `fmix64` finalizer) по канонически отсортированной геометрии, настройкам и нормализованной гравитации (выбран):**
  - *Плюсы:* 0 B GC, не зависит от `GetInstanceID()`, порядка объектов в иерархии, локали/культуры, ОС и перезапусков Unity; ничтожно малая вероятность коллизии ($2^{-128}$); IEEE-754 `-0.0f` нормализуется в `+0.0f`.
  - *Минусы:* требует аккуратной канонической сортировки входных источников перед хешированием (идентично принципу ADR-002).

---

## 3. Решение

### 3.1. Расширение `PlatformNavigation2D.Core.Geometry` (задача `#17`)

#### 3.1.1. `RawEdgeSource2D` (`EdgeCollider2D` / `OpenChain`)
В `PlatformNavigation2D.Core.Geometry` вводится чистая неизменяемая структура `RawEdgeSource2D` (`readonly struct`), симметричная `RawBoxSource2D`:

| Поле | Тип | Назначение |
|---|---|---|
| `SourceId` | `int` | Идентификатор источника (в Unity: `edgeCollider.GetInstanceID()`). |
| `LocalPoints` | `ReadOnlyMemory<Vector2>` | Последовательность точек открытой полилинии в локальных координатах (`EdgeCollider2D.points`). |
| `Offset` | `Vector2` | Локальное смещение (`Collider2D.offset`), прибавляемое до `LocalToWorld`. |
| `LocalToWorld` | `Matrix4x4` | Аффинная матрица перевода в целевое пространство `T`. |
| `AreaId` | `byte` | Индекс навигационной области `[0, 31]` (по умолчанию `0`). |
| `EdgePolicy` | `EdgeSurfacePolicy` | Политика сторон (`BothSides` по умолчанию, `RightSideOnly`, `LeftSideOnly`). |
| `IsEnabled` | `bool` | Активность источника (`collider.enabled && activeInHierarchy`). |
| `IsTrigger` | `bool` | Признак триггера (`collider.isTrigger`). |
| `Layer` | `int` | Слой Unity `[0, 31]`. |
| `Effector` | `OneWayEffectorInfo` | Опциональный фильтр односторонней платформы (`PlatformEffector2D`). |
| `BaseFlags` | `SurfaceSpanFlags` | Базовые флаги (например, `IsDynamic`). |
| `EdgeRadius` | `float` | `EdgeCollider2D.edgeRadius` в локальных единицах (по умолчанию `0f`). |

**Правила обработки `RawEdgeSource2D` в `GeometryExtractor2D`:**
1. Применяются стандартные `GeometryExtractionFilter` и `ValidateTransform` ($\det(A)$, конечность, `NonPlanarTransform`).
2. Если `LocalPoints.Length < 2` или любая точка не конечна → отброс с диагностикой `GeometryDiagnosticCode.DegenerateContour`.
3. **Политика `EdgeRadius` в v1:** извлекается **осевая полилиния** (`ContourKind.OpenChain`), без капсульного смещения. Если `EdgeRadius > 0f`, фиксируется диагностика `GeometryDiagnosticCode.UnsupportedEdgeRadius` (`Severity.Warning`).
4. После трансформации контур передаётся в `ContourNormalizer` с `ContourKind.OpenChain` и `isMirrored = det(A) < 0`:
   - `BothSides` (без эффектора) порождает оба направленных сегмента $A \to B$ и $B \to A$ с флагом `SurfaceSpanFlags.IsOpenEdge` в детерминированном порядке;
   - `RightSideOnly` / `LeftSideOnly` инвертируются при `isMirrored == true` (см. ADR-001 и существующий `ContourNormalizer.ResolveEffectiveEdgePolicy`);
   - При активном `Effector.IsOneWay == true` сохраняются только стороны, попадающие в дугу `SurfaceArcDegrees` вокруг `AllowedNormalWorld`, с флагами `SurfaceSpanFlags.IsOpenEdge | SurfaceSpanFlags.IsOneWayPlatform`.

#### 3.1.2. Композитные контуры (`CompositeCollider2D`: `Outlines` и `Polygons`)
В `PlatformNavigation2D.Core.Geometry` добавляется флаг/параметр происхождения или enum `CompositePathTopology` (либо `bool CancelSharedInternalEdges` на `RawContourSource2D` / `ContourInput2D` со значением по умолчанию `false` для полной обратной совместимости Спринта 1):

- **Режим `CompositeCollider2D.GeometryType.Outlines` (рекомендуемый по умолчанию):**
  - Каждый замкнутый путь из `composite.GetPath(pathIndex, scratch)` передаётся как `RawContourSource2D` с `Kind = ContourKind.ClosedSolid`, `CancelSharedInternalEdges = false` и **единым `SourceId = composite.GetInstanceID()`**.
  - `ContourNormalizer` автоматически разрешает произвольную глубину вложенности `even-odd` (внешние границы CCW, внутренние полости/отверстия `Tilemap` — CW с флагом `IsHoleBoundary`).
- **Режим `CompositeCollider2D.GeometryType.Polygons`:**
  - `CompositeCollider2D` выдаёт выпуклые подполигоны; каждый путь передаётся с единым `SourceId` и `CancelSharedInternalEdges = true`.
  - В `Core.Geometry` до шага нормализации контуров данного `SourceId` выполняется чистый детерминированный проход **отмены внутренних парных рёбер (half-edge cancellation)**:
    1. Каждый подполигон ориентируется CCW в пространстве `T` (отбрасывая вырожденные с площадью $\le \text{MinContourArea}$).
    2. При необходимости вставляются T-junction вершины (если вершина одного подполигона лежит на внутреннем ребре другого в пределах `VertexMergeEpsilon`), затем все направленные рёбра $A \to B$, имеющие парное встречное ребро $B \to A$ того же `SourceId` в пределах `VertexMergeEpsilon`, взаимно уничтожаются.
    3. Оставшиеся граничные направленные рёбра сшиваются в замкнутые петли и подаются в стандартный `ContourNormalizer` (где `even-odd` winding и коллинеарное упрощение превращают их в точно такие же чистые spans, как в режиме `Outlines`).

#### 3.1.3. Правила адаптера Unity (`Collider2DSourceAdapter`, задача `#18`)
1. **Обязательное исключение поглощённых коллайдеров (`CompositeCollider2D` / `TilemapCollider2D`):**
   - Для избежания дублирования геометрии и `CS0618` (в Unity 6 свойство `Collider2D.usedByComposite` устарело), адаптер проверяет для каждого не-композитного `Collider2D`:
     ```csharp
     private static bool IsAbsorbedByComposite(Collider2D collider)
     {
         if (collider is CompositeCollider2D)
         {
             return false;
         }

         if (collider.composite != null)
         {
             return true;
         }

         return collider.compositeOperation != Collider2D.CompositeOperation.None
             && HasActiveCompositeInParents(collider.transform);
     }
     ```
   - Поглощённый `BoxCollider2D`, `PolygonCollider2D` или `TilemapCollider2D` **пропускается**, а объединённая геометрия считывается ровно один раз из самого `CompositeCollider2D`.
   - `TilemapCollider2D`, **не** привязанный к `CompositeCollider2D`, не имеет простого `GetPath`-API для сырых контуров; в M1.2 для Tilemap официально поддерживается стандартная связка Unity **`TilemapCollider2D` (`CompositeOperation = Merge`) + `CompositeCollider2D`**. (Если обнаружен standalone `TilemapCollider2D` без `CompositeCollider2D`, адаптер может фиксировать предупреждение `GeometryDiagnosticCode.UnsupportedColliderType` в диагностике, не падая исключением.)
2. **Поддержка `EdgeCollider2D`:**
   - Считывается через `edge.GetPoints(_pathScratch)` (zero-GC буфер!), `edge.offset`, `edge.transform.localToWorldMatrix`, `edge.edgeRadius`, политика сторон `NavigationSurface2D.DefaultEdgePolicy` (по умолчанию `EdgeSurfacePolicy.BothSides`) и `ResolveOneWayEffector(edge)`.
3. **Маппинг `PlatformEffector2D` → `OneWayEffectorInfo`:**
   - Если `!collider.usedByEffector` → `OneWayEffectorInfo.None`.
   - Иначе берётся `PlatformEffector2D` на том же `GameObject` (`collider.TryGetComponent(out PlatformEffector2D effector)`).
   - Если `effector == null || !effector.enabled || !effector.useOneWay` → `OneWayEffectorInfo.None`.
   - Если `effector.useColliderMask && effector.colliderMask == 0` → эффектор не взаимодействует ни с одним слоем (возвращается `OneWayEffectorInfo(true, Vector2.up, 0f)`, отсекая все поверхности, либо предупреждение; в обычном случае `colliderMask` в Unity фильтрует слои *входящих агентов*, а не самого коллайдера-платформы — послойная фильтрация агентов для эффектора документируется как ограничение v1).
   - **Мировая нормаль эффектора (`AllowedNormalWorld`):**
     ```csharp
     Vector3 up3 = collider.transform.up;
     Vector2 baseUp = new Vector2(up3.x, up3.y);
     if (baseUp.sqrMagnitude <= SurfaceOrientationMath.MinVectorLengthSquared)
     {
         baseUp = Vector2.up;
     }
     else
     {
         baseUp.Normalize();
     }

     float radians = effector.rotationalOffset * Mathf.Deg2Rad;
     float cos = Mathf.Cos(radians);
     float sin = Mathf.Sin(radians);
     Vector2 allowedNormalWorld = new Vector2(
         (baseUp.x * cos) - (baseUp.y * sin),
         (baseUp.x * sin) + (baseUp.y * cos));
     ```
     Передаётся `new OneWayEffectorInfo(true, allowedNormalWorld, effector.surfaceArc)`.
   - **Примечание для `#18`:** проверить совпадение направления `AllowedNormalWorld` (вкл. ненулевой `rotationalOffset` и `scale.y < 0`) на живом `PlatformEffector2D` в `Golden_06_CompositeTilemapAndOneWay.unity`.

---

### 3.2. Сериализация Static Bake, версионирование и `BakeHash`

#### 3.2.1. Типы в `PlatformNavigation2D.Core.Serialization` (задача `#17`)
Все типы в `Core.Serialization` помечены `[Serializable]`, используют сериализуемые Unity поля (`[SerializeField] private ...`) и **не содержат ссылок на `UnityEngine.Object`**.

1. **`BakeFormatVersion` (`public static class`):**
   - `public const int Current = 1;`
   - `public const int MinSupported = 1;`
2. **`BakeHash128` (`[Serializable] public struct : IEquatable<BakeHash128>`):**
   - `[SerializeField] private ulong _low;`
   - `[SerializeField] private ulong _high;`
   - `public ulong Low => _low;`, `public ulong High => _high;`, `public bool IsEmpty => _low == 0UL && _high == 0UL;`
   - `public string ToHexString()` — 32 символа нижнего регистра (`_high` затем `_low`, без привязки к культуре).
   - Полная реализация `Equals`, `GetHashCode`, `==`, `!=`, `ToString()`.
3. **`SerializedNormalizationOptions` (`[Serializable] public struct`):**
   - Сериализуемая проекция `ContourNormalizationOptions` (`_vertexMergeEpsilon`, `_minEdgeLength`, `_minContourArea`, `_maxCollinearDeviation`, `_detectSelfIntersections`) с методами `FromOptions` / `ToOptions`.
4. **`SerializedSurfaceSpan` (`[Serializable] public struct`):**
   - Сериализуемая 1:1 проекция всех 11 полей `DirectedSurfaceSpan` (`_id`, `_sourceId`, `_contourIndex`, `_segmentIndex`, `_start`, `_end`, `_outwardNormal`, `_length`, `_bounds`, `_areaId`, `_flags`) с методами `FromSpan(in DirectedSurfaceSpan)` и `ToSpan()`.
5. **`BakedSourceKind` (`public enum : byte`):** `Unknown = 0`, `Box = 1`, `Polygon = 2`, `Edge = 3`, `Composite = 4`.
6. **`BakedSourceRecord` (`[Serializable] public struct`):**
   - Метаданные источника для диагностики и статистики (без `GameObject`/`Collider2D`):
     `_sourceId` (`int`), `_sourceName` (`string`), `_kind` (`BakedSourceKind`), `_areaId` (`byte`), `_spanCount` (`int`), `_worldBounds` (`Rect`).
7. **`BakedSurfaceHeader` (`[Serializable] public struct`):**
   - `_formatVersion` (`int`), `_sourceInputHash` (`BakeHash128`), `_contentHash` (`BakeHash128`), `_gravityDirection` (`Vector2`, единичный вектор), `_normalizationOptions` (`SerializedNormalizationOptions`), `_sourceCount` (`int`), `_contourCount` (`int`), `_spanCount` (`int`), `_diagnosticCount` (`int`), `_worldBounds` (`Rect`).
8. **`BakedSurfaceData` (`[Serializable] public sealed class`):**
   - `[SerializeField] private BakedSurfaceHeader _header;`
   - `[SerializeField] private SerializedSurfaceSpan[] _spans;`
   - `[SerializeField] private BakedSourceRecord[] _sources;`
   - `[SerializeField] private BakedGraphVariantData[] _graphVariants;` — **зарезервированный слот под запечённые варианты `SurfaceGraph` по профилям из `ADR-005`** (в `#17`/`#18` хранит `Array.Empty<BakedGraphVariantData>()`, в `#19` заполняется сериализованным CSR-графом и spatial index без ломки `FormatVersion == 1`).
   - В `#17` тип `BakedGraphVariantData` объявляется как минимальный `[Serializable]` контейнер-заглушка (`_profileHash`, `_profileName`) либо расширяется полями CSR в `#19` в рамках `FormatVersion = 1` (до публикации `0.1.0`).
9. **`BakeValidationStatus` (`public enum : byte`) и `BakeDataValidator` (`public static class`):**
   - Статусы: `Valid`, `NullData`, `UnsupportedVersionTooOld`, `UnsupportedVersionTooNew`, `CorruptedData`.
   - `BakeDataValidator.Validate(BakedSurfaceData data, bool verifyContentHash = true)` проверяет:
     - `data != null`;
     - `FormatVersion` в `[BakeFormatVersion.MinSupported, BakeFormatVersion.Current]`;
     - ненулевые массивы, совпадение `_spans.Length == _header.SpanCount`;
     - инварианты spans (`Id == index`, конечность координат/нормалей, `Length > 0`, `AreaId <= 31`);
     - при `verifyContentHash == true`: совпадение `BakeHashCalculator.ComputeContentHash(data)` с `data.Header.ContentHash`.

#### 3.2.2. Детерминированный `BakeHashCalculator` (`PlatformNavigation2D.Core.Serialization`)
- **Алгоритм:** двухканальный 64-битный потоковый FNV-1a с двумя независимыми seed-константами (`OffsetBasisLow = 0xcbf29ce484222325UL`, `OffsetBasisHigh = 0x84222325cbf29ce4UL`, `Prime = 0x100000001b3UL`) + финализатор `SplitMix64` / `MurmurHash3 fmix64` с перекрёстным перемешиванием двух половин.
- **Канонизация чисел с плавающей точкой:** перед подачей любого `float` в хеш `-0.0f` приводится к `+0.0f` (`value == 0f ? 0f : value`), `NaN` — к канонической битовой маске, затем извлекаются точные IEEE-754 биты (zero-GC, независимо от культуры и архитектуры).
- **`ComputeSourceInputHash(...)`:** принимает:
  1. `BakeFormatVersion.Current`;
  2. `GeometryExtractionFilter` (`LayerMaskBits`, `IncludeTriggers`, `IncludeDisabled`);
  3. `ContourNormalizationOptions`;
  4. нормализованный `Vector2 gravityDirection`;
  5. опциональный отсортированный список хешей профилей агентов (`ReadOnlySpan<BakeHash128> profileHashes`, пустой в M1.2, заполняемый в M2);
  6. все **прошедшие фильтр** входные источники (`boxes`, `contours`, `edges`), **канонически отсортированные по их мировому AABB и трансформированным вершинам** (без использования `SourceId` / `GetInstanceID()`, кроме tie-breaker не влияющего на корректную геометрию — точнее, `SourceId` **вообще исключается** из `SourceInputHash`!).
  - В хеш каждого включённого источника входят: тип (`Box`/`Contour`/`Edge`), трансформированные вершины в пространстве `T`, `AreaId`, `Kind`, `EdgePolicy`, `BaseFlags`, `Effector` (`IsOneWay`, нормализованный `AllowedNormalWorld`, `SurfaceArcDegrees`), `EdgeRadius`, `CancelSharedInternalEdges`.
  - **Гарантии:**
    - Любой сдвиг, поворот, масштаб, правка вершины коллайдера, смена слоя/триггера/активности, изменение `PlatformEffector2D` или настроек `NavigationSurface2D` меняет `SourceInputHash` → `IsBakeStale == true`.
    - Перезапуск Unity (смена `GetInstanceID()`) и перестановка объектов в иерархии **не меняют** `SourceInputHash` → `IsBakeStale == false`.
- **`ComputeContentHash(BakedSurfaceData data)`:** детерминированный `BakeHash128` по массиву `SerializedSurfaceSpan` (без `SourceId`), `GravityDirection`, `NormalizationOptions` и `GraphVariants`.

#### 3.2.3. Протокол версионирования и миграции
- При загрузке `BakedSurfaceData`:
  - `version == BakeFormatVersion.Current` → данные используются напрямую.
  - `MinSupported <= version < Current` → запускается чистый детерминированный `BakeDataMigrator` в `Core.Serialization` (в `v1` не требуется, точка расширения заложена).
  - `version < MinSupported` или `version > Current` → валидатор возвращает `UnsupportedVersionTooOld` / `UnsupportedVersionTooNew`; runtime **не падает** и **не использует** несовместимые данные, `NavigationSurface2D.HasValidBake == false`, `IsBakeStale == true`, а Custom Inspector (`editor`, `#22`) выводит явное предупреждение и кнопку **Bake**.

#### 3.2.4. Unity-обёртка `NavigationBakeAsset2D` и интеграция с `NavigationSurface2D` (задача `#18`)
- **`NavigationBakeAsset2D : ScriptableObject`** в `NavMesh2D/Packages/com.platformnavigation2d/Runtime/Unity/World/NavigationBakeAsset2D.cs` (`namespace PlatformNavigation2D.Unity.World`):
  - `[SerializeField] private BakedSurfaceData _data;`
  - Свойства: `HasData`, `Data`, `FormatVersion`, `SourceInputHash`, `ContentHash`, `SpanCount`, `Revision` (монотонный runtime-счётчик изменений).
  - Методы:
    - `BakeValidationStatus Validate(bool verifyContentHash = true)`
    - `int CopySpansTo(List<DirectedSurfaceSpan> destination)` (очищает и заполняет буфер без лишних аллокаций)
    - `void SetBakedData(BakedSurfaceData data)` (присваивает данные и увеличивает `Revision`)
    - `void Clear()`
- **Расширение `NavigationSurface2D` (`PlatformNavigation2D.Unity.Components`):**
  - Новые сериализуемые поля:
    - `[SerializeField] private NavigationBakeAsset2D _bakedAsset;`
    - `[SerializeField] private EdgeSurfacePolicy _defaultEdgePolicy = EdgeSurfacePolicy.BothSides;`
  - Новые публичные члены:
    - `NavigationBakeAsset2D BakedAsset { get; set; }`
    - `EdgeSurfacePolicy DefaultEdgePolicy { get; set; }`
    - `bool HasValidBake` — `_bakedAsset != null && _bakedAsset.Validate(verifyContentHash: false) == BakeValidationStatus.Valid`
    - `BakeHash128 ComputeCurrentSourceHash()` — вычисляет живой `SourceInputHash` для текущих коллайдеров и настроек компонента (с поддержкой опциональных хешей профилей агентов в M2)
    - `bool IsBakeStale` — `!HasValidBake || !_bakedAsset.SourceInputHash.Equals(ComputeCurrentSourceHash())`
    - `BakedSurfaceData BuildBakedData(List<GeometryDiagnostic> diagnostics = null)` — выполняет полное извлечение, расчёт хешей и сборку `BakedSurfaceData` (вызывается кнопкой Bake в `#22` и тестами в `#18`/`#23`).
  - Существующие методы `RefreshSpans()` и `ExtractSpans(...)` сохраняются полностью совместимыми с Спринтом 1 (дополнительно начиная извлекать `EdgeCollider2D`, `CompositeCollider2D` и `PlatformEffector2D`).

---

### 3.3. Правило эргономики перегрузок C# 9.0 (`ReadOnlySpan<T>` vs `IReadOnlyList<T>`)

В Unity `6000.3.10f1` (`-langversion:9.0`) массив `T[]` имеет неявные преобразования равного ранга как к `ReadOnlySpan<T>`, так и к `IReadOnlyList<T>`. Наличие двух одноимённых перегрузок с этими типами вызывает ошибку компиляции **`CS0121`** при передаче `T[]` (находка QA `#12`).

**Принятое правило для всего репозитория (фиксируется также в [CodingStandards.md](../architecture/CodingStandards.md)):**
1. **Для всех новых публичных API (M1.2 / M2+):** **запрещено** объявлять одноимённые перегрузки с одинаковой арностью, различающиеся только заменой `ReadOnlySpan<T>` на `IReadOnlyList<T>`.
   - Основной zero-GC метод принимает **`ReadOnlySpan<T>`** (безошибочно принимает `T[]`, `Span<T>`, `ReadOnlySpan<T>`).
   - Если нужна поддержка `List<T>` или `IReadOnlyList<T>`, используется один из двух вариантов:
     - либо перегрузка с конкретным типом **`List<T>`** (не конфликтует с `T[]` в C# 9.0);
     - либо явный суффикс имени метода, например **`ExtractFromLists(IReadOnlyList<...>)`** / **`BuildFromList(IReadOnlyList<...>)`**.
2. **Для существующих методов Спринта 1 (`ContourNormalizer.Normalize` и `GeometryExtractor2D.Extract`, задача `#17`):**
   - Сохранить существующие перегрузки `ReadOnlySpan<T>` и `IReadOnlyList<T>` для 100% обратной совместимости с 48 тестами Спринта 1.
   - Добавить перегрузки с точным типом массива `T[]`:
     - `ContourNormalizer.Normalize(ContourInput2D[] inputs, ...)` → делегирует в `ReadOnlySpan<ContourInput2D>`;
     - `GeometryExtractor2D.Extract(RawBoxSource2D[] boxes, RawContourSource2D[] contours, ...)` → делегирует в `ReadOnlySpan<...>` (обрабатывая `null` как `ReadOnlySpan<T>.Empty`).
     - В C# 9.0 точное совпадение типа `T[]` строго побеждает оба неявных преобразования, полностью устраняя `CS0121` для массивов без поломки существующих вызовов с `.AsSpan()` и `List<T>`.
   - Новый 3-источниковый метод M1.2 с `RawEdgeSource2D` оформляется строго по п. 1:
     - `GeometryExtractor2D.Extract(ReadOnlySpan<RawBoxSource2D> boxes, ReadOnlySpan<RawContourSource2D> contours, ReadOnlySpan<RawEdgeSource2D> edges, ...)`
     - `GeometryExtractor2D.ExtractFromLists(IReadOnlyList<RawBoxSource2D> boxes, IReadOnlyList<RawContourSource2D> contours, IReadOnlyList<RawEdgeSource2D> edges, ...)`

---

## 4. Последствия

### Позитивные
- Полностью закрывается веха **M1.2**: `Box`, `Polygon`, `Edge`, `Composite` (`Tilemap`) и `PlatformEffector2D` работают через единый чистый пайплайн `Core.Geometry`.
- `NavigationBakeAsset2D` сериализуется стандартным механизмом Unity без сторонних библиотек, не зависит от `GetInstanceID()` для `IsBakeStale` и уже содержит слот для запечённого `SurfaceGraph` (`ADR-005`).
- Полностью исключается ошибка `CS0121` в C# 9.0 как в Спринте 1, так и во всех будущих API M2–M5.

### Компромиссы и ограничения
- `EdgeCollider2D.edgeRadius > 0` и `BoxCollider2D.edgeRadius > 0` в v1 извлекаются по базовой геометрии с диагностическим предупреждением `UnsupportedEdgeRadius`.
- `TilemapCollider2D` поддерживается в стандартной связке с `CompositeCollider2D` (standalone `TilemapCollider2D` без композита — за рамками M1.2).
- `PlatformEffector2D.colliderMask` для избирательной послойной проницаемости разных агентов не моделируется в v1 (односторонняя поверхность трактуется единообразно для всех агентов).

---

## 5. Затронутые роли и контракты

| Роль | Обязательства по ADR-004 |
|---|---|
| `core` (`#17`) | Добавить `RawEdgeSource2D`, поддержку `CancelSharedInternalEdges` (`CompositeCollider2D.Polygons`), перегрузки без `CS0121` (`Normalize(ContourInput2D[])`, `Extract(RawBoxSource2D[], RawContourSource2D[])`, 3-источниковые `Extract` / `ExtractFromLists`), а также пространство `PlatformNavigation2D.Core.Serialization` (`BakeFormatVersion`, `BakeHash128`, `BakeHashCalculator`, `SerializedSurfaceSpan`, `BakedSurfaceHeader`, `BakedSourceRecord`, `BakedSurfaceData`, `BakedGraphVariantData`, `BakeDataValidator`). |
| `unity` (`#18`) | Расширить `Collider2DSourceAdapter` поддержкой `EdgeCollider2D`, `CompositeCollider2D` (`Outlines` и `Polygons`, пропуск поглощённых коллайдеров через `composite` / `compositeOperation` без `CS0618`) и `PlatformEffector2D`; реализовать `NavigationBakeAsset2D` (`Runtime/Unity/World/`) и `BakedAsset` / `IsBakeStale` / `BuildBakedData` в `NavigationSurface2D`; создать `Golden_06_CompositeTilemapAndOneWay.unity`. |
| `editor` (`#22`) | Опираться на `NavigationSurface2D.IsBakeStale`, `HasValidBake`, `BuildBakedData`, `NavigationBakeAsset2D.Header` и `BakeDataValidator` в Custom Inspector (`Bake / Clear / Validate`, `Undo/Redo`, статистика и предупреждение Stale Bake). |
| `qa` (`#23`) | Проверить отсутствие `CS0121` при прямом вызове с `T[]`, round-trip сериализацию `NavigationBakeAsset2D`, срабатывание `IsBakeStale` при сдвиге коллайдера и его стабильность при смене `SourceId`, валидацию `FormatVersion`, отсутствие дублей при `TilemapCollider2D + CompositeCollider2D`, а также `Golden_06_CompositeTilemapAndOneWay.unity`. |
