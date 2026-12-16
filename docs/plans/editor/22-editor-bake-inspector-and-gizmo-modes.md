# План реализации #22: Custom Inspector `NavigationSurface2D` (Bake/Clear/Validate) и режимы Scene View Gizmos (Geometry / Walkability / Clearance / Graph)

**Задача:** `#22` (Спринт 2 — Волна S2-P3, M1.2 + M2 Editor UX)  
**Зона записи:** `NavMesh2D/Packages/com.platformnavigation2d/Editor/`  
**Опорные документы:** `docs/adr/ADR-004-static-bake-and-extended-colliders.md`, `docs/adr/ADR-005-surface-graph-clearance-and-astar.md`, `docs/architecture/CodingStandards.md`, `docs/architecture/AssemblyLayout.md` (разд. 4.3), `docs/PlatformNavigation2D_Development_Plan.md` (разд. 12).

---

## 1. Проверка контрактов после завершения `#21` (`unity`)
Перед стартом кодинга убедиться в точных именах полей/методов, добавленных `unity` в `#21`:
- `NavigationAgentType2D` (`PlatformNavigation2D.Unity.World`): `ToCoreProfile(...)`, `BakeProfileHash`, сериализуемое имя/поля;
- `NavigationSurface2D`: сериализуемое поле списка профилей (`_agentTypes` / `AgentTypes`), перегрузка `BuildBakedData(...)` (строит ли она `BakedGraphVariantData[]` внутри себя или нужно передавать готовые варианты/профили);
- Пресеты агентов в `NavMesh2D/Assets/Settings/Navigation/` (`Agent_GroundWalker`, `Agent_AgileJumper`, `Agent_HeavyBrute`, `Agent_WallCeilingCrawler`).

---

## 2. Структура файлов в `PlatformNavigation2D.Editor`

Все файлы строго в `NavMesh2D/Packages/com.platformnavigation2d/Editor/`, по одному основному типу на файл, классический блочный `namespace` (C# 9.0), 3-строчная шапка, полная XML-документация на публичном API, UTF-8 без BOM, `LF`.

### 2.1. `Editor/Baking/` (`namespace PlatformNavigation2D.Editor.Baking`)
1. **`SurfaceBakeValidationReport.cs`** (`public readonly struct`)
   - Содержит `BakeValidationStatus AssetStatus`, `bool HasBakedAsset`, `bool IsBakeStale`, `bool UsesZeroGravityFallback`, `int LiveSpanCount`, `int BakedSpanCount`, `int SourceCount`, `int ContourCount`, `int ProfileVariantCount`, `int TotalNodes`, `int TotalEdges`, `int ErrorCount`, `int WarningCount`, `int InfoCount`, `BakeHash128 LiveSourceHash`, `BakeHash128 BakedSourceHash`, `BakeHash128 BakedContentHash`.
2. **`NavigationSurfaceBakeUtility.cs`** (`public static class`)
   - `Bake(NavigationSurface2D surface, List<GeometryDiagnostic> diagnosticsOut = null)`:
     - Если `surface.BakedAsset == null`, создаёт новый `NavigationBakeAsset2D` через `AssetDatabase.CreateAsset` по детерминированному уникальному пути (рядом со сценой/префабом или в `Assets/NavigationBakes/`), привязывает к компоненту с `Undo.RecordObject(surface, ...)` и `PrefabUtility.RecordPrefabInstancePropertyModifications(surface)`.
     - Собирает `BakedSurfaceData` (включая `BakedGraphVariantData[]` для всех настроенных `NavigationAgentType2D`, либо `AgentProfile.DefaultGroundWalker`, если список пуст).
     - Записывает данные в `NavigationBakeAsset2D` под `Undo.RecordObject(asset, ...)`, вызывает `EditorUtility.SetDirty(asset)` и `AssetDatabase.SaveAssetIfDirty(asset)`.
     - Инвалидирует кэш `NavigationSurfaceSceneDrawer.ForceRefreshAll()`.
   - `Clear(NavigationSurface2D surface)`:
     - Очищает `BakedAsset` под `Undo.RecordObject`, помечает dirty и сохраняет `AssetDatabase.SaveAssetIfDirty(asset)`, обновляет Scene View.
   - `Validate(NavigationSurface2D surface, List<GeometryDiagnostic> diagnosticsOut)`:
     - Проверяет `NavigationBakeAsset2D.Validate(verifyContentHash: true)`, `IsBakeStale`, fallback нулевой гравитации (`ADR-003`), запускает живое извлечение для сбора актуальных `GeometryDiagnostic` и возвращает `SurfaceBakeValidationReport`.
   - `BakeMultiple(NavigationSurface2D[] surfaces)` и `ClearMultiple(NavigationSurface2D[] surfaces)` с `EditorUtility.DisplayProgressBar` (`try/finally ClearProgressBar`) для multi-object editing.

### 2.2. `Editor/Inspectors/` (`namespace PlatformNavigation2D.Editor.Inspectors`)
3. **`NavigationSurface2DEditor.cs`** (`[CustomEditor(typeof(NavigationSurface2D))]`, `[CanEditMultipleObjects]`)
   - Работа строго через `SerializedObject` / `SerializedProperty` (полная поддержка `Undo/Redo`, multi-object selection, Prefab overrides и Prefab Mode).
   - **Статус-баннер запечки** (кэшируемый по версии геометрии сцены, чтобы не пересчитывать хэш на каждый `OnInspectorGUI`):
     - `Up to date` (валидный ассет, `IsBakeStale == false`);
     - `Stale — source geometry or profiles changed` (`IsBakeStale == true`);
     - `Invalid / Unsupported Bake` (`BakeValidationStatus != Valid`: `UnsupportedVersionTooOld`, `UnsupportedVersionTooNew`, `CorruptedData`);
     - `Not Baked` (`BakedAsset == null` или `!HasData`);
     - Предупреждение о нулевой `Physics2D.gravity` без override (ADR-003).
   - **Панель действий:** кнопки `Bake`, `Clear`, `Validate` (работают для 1 и N выбранных поверхностей).
   - **Секция статистики Bake:** `Spans`, `Contours`, `Sources`, `Profiles`, суммарные `Subspans / Nodes / Edges`, версия формата, `Source Hash` / `Content Hash` (сокращённый + кнопка копирования полного hex).
   - **Список запечённых вариантов (`GraphVariants`):** имя профиля, `Subspans`, `Nodes`, `Edges`, кнопка `Inspect` (выбирает профиль в `SurfaceDebugSettings` и переключает режим Gizmos на `Walkability` / `Graph`).
   - **Секция `Geometry Diagnostics`:** счётчики Error/Warning/Info, список записей с типом, кодом, сообщением и кнопкой `Frame` (наводит Scene View на `diagnostic.Position`).
   - **Свойства компонента:** отрисовка всех `SerializedProperty` без потери новых полей.

### 2.3. `Editor/Debug/` (`namespace PlatformNavigation2D.Editor.Debug`)
4. **`SurfaceDebugDisplayMode.cs`** (`public enum SurfaceDebugDisplayMode : byte`)
   - `Geometry = 0`, `Walkability = 1`, `Clearance = 2`, `Graph = 3`.
5. **Обновление `SurfaceDebugSettings.cs`:**
   - `DisplayMode` (`SurfaceDebugDisplayMode`, `EditorPrefs`);
   - `ActiveAgentType` (`NavigationAgentType2D`, сохранение по Asset GUID в `EditorPrefs`);
   - `PreferBakedGraphs` (`bool`, по умолчанию `true` — читать готовые `BakedGraphVariantData` без пересчёта геометрии, с fallback на кэшированный `SurfaceGraphBuilder`).
6. **Обновление `SurfaceDebugPalette.cs`:**
   - Цвета и геометрические константы для `Walkability` (проходимый / заблокированный уклоном / заблокированный габаритами), `Clearance` (tight / comfortable / blocked), `Graph` (узлы, `Walk`-рёбра, `Step`-рёбра, `OneWay`, disabled).
7. **Обновление `SurfaceDebugGeometryCache.cs` и `SurfaceDebugSummary.cs`:**
   - Кэш `SurfaceGraph` по `(surfaceInstanceId, profileHash, bakeRevision / sceneVersion)`:
     - При наличии валидного `BakedGraphVariantData` с совпадающим `ProfileHash` — однократное восстановление `variant.ToSurfaceGraph(...)`, **0 пересчёта геометрии и 0 B GC на `EventType.Repaint`**;
     - При отсутствии бэйка/варианта — однократная сборка `SurfaceGraphBuilder.BuildFromList(...)` до следующей инвалидации геометрии (с флагом `IsFromBakedGraph = false` / `Live Preview`).
   - Расширение `SurfaceDebugSummary`: `SubspanCount`, `NodeCount`, `EdgeCount`, `IsFromBakedGraph`, `IsBakeStale`.
   - Экспорт `GeometryVersion` для дешёвой инвалидации кэша статуса в `NavigationSurface2DEditor`.
8. **`SurfaceGraphGizmoRenderer.cs`** (`public static class`)
   - Декомпозированная zero-GC (переиспользуемые `Vector3[]` буферы, кэш строк меток) отрисовка трёх новых режимов с кодированием **цветом + геометрической формой** и 2D/3D distance culling:
     - **`Walkability`:**
       - Проходимые `WalkableSubspan`: сплошная контрастная полоса + концевые маркеры-засечки;
       - Непроходимые по уклону/ориентации сегменты (`!profile.CanStandOnSurfaceAngle`): приглушённый пунктир;
       - Участки допустимого по углу сегмента, отсечённые по clearance (разность `[0, 1]` и интервалов `WalkableSubspan` этого `SpanId`): штриховая красная/оранжевая линия + `X`-тики блокировки.
     - **`Clearance`:**
       - Для каждого `WalkableSubspan`: коридор высоты вдоль `OutwardNormal` до `min(MeasuredClearance, maxVisualHeight)` с «крышкой» на уровне препятствия;
       - Tight clearance (`MeasuredClearance < profile.Height * 1.35f`) — предупредительный янтарный + двойная горизонтальная засечка сверху; комфортный clearance — бирюзово-зелёный; заблокированные габаритами участки — красный контур с крестиками;
       - Опциональные distance-culled метки высоты (`MeasuredClearance`) при `ShowSpanIds`.
     - **`Graph`:**
       - Узлы `SurfaceNode`: ромбы (на стыках/концах) + distance-culled `N#id` при `ShowSpanIds`;
       - Рёбра `GraphEdge` (смещены слегка по `OutwardNormal`, чтобы не сливаться с коллайдерами): `Walk` — сплошные линии со стрелками, `Step` — выделенные ступенчатые/дуговые пунктирные связи с двойной стрелкой, `IsOneWay` — усиленный шеврон.
9. **Обновление `NavigationSurfaceSceneDrawer.cs` и `SurfaceDebugOverlay.cs`:**
   - Маршрутизация `DisplayMode` в `SurfaceSpanGizmoRenderer` (`Geometry`) или `SurfaceGraphGizmoRenderer` (`Walkability` / `Clearance` / `Graph`);
   - В `SurfaceDebugOverlay`: выбор режима (`Geometry` / `Walkability` / `Clearance` / `Graph`), выбор `NavigationAgentType2D` (с быстрыми кнопками профилей поверхности), статус источника (`Baked` / `Stale` / `Live Preview`) и сводка `Spans / Subspans / Nodes / Edges`.

---

## 3. План верификации в Unity 6 (`unityEditorMCP`)
1. `refresh_unity(mode="force", scope="all", compile="request", wait_for_ready=true)` + `read_console(types=["error", "warning"])` → **0 ошибок и 0 предупреждений**.
2. Проверка `NavigationSurfaceBakeUtility` (`Bake` / `Validate` / `Clear` + `Undo.PerformUndo` / `Undo.PerformRedo` + `IsBakeStale` до и после правки трансформа/коллайдера) на временной тестовой сцене/копии без изменения Golden Scenes в `Assets/`.
3. Проверка всех 4 режимов Gizmos (`Geometry`, `Walkability`, `Clearance`, `Graph`) на всех 6 Golden Scenes (`Golden_01_SlopeRamp`..`Golden_06_CompositeTilemapAndOneWay`) с 4 профилями (`Agent_GroundWalker`, `Agent_AgileJumper`, `Agent_HeavyBrute`, `Agent_WallCeilingCrawler`):
   - `Golden_04_NarrowPassage`: `GroundWalker` имеет проходимый туннель, у `HeavyBrute` туннель отсечён по clearance;
   - `Golden_03_CeilingLoop`: у `WallCeilingCrawler` замкнутый `SurfaceGraph` по полу/стенам/потолку, у `GroundWalker` — только пол;
   - `Golden_06_CompositeTilemapAndOneWay`: `IsOneWayPlatform` и композитные контуры визуализируются корректно;
   - `read_console` чистый (0 ошибок/предупреждений), активная сцена восстановлена, временные тестовые ассеты удалены, `crew release unity` выполнен.
