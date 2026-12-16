# План реализации #42: M5.3 Editor — Главное окно `Navigation2DWindow`, инспектор `NavigationWorld2DEditor` и v0.1.0

**Задача:** `#42` (Спринт 5 — Волна S5-P3, M5.3 Editor UX — Release Candidate `0.1.0`)  
**Зона записи:** `NavMesh2D/Packages/com.platformnavigation2d/Editor/`  
**Опорные документы:** `docs/adr/ADR-008-path-scheduler-burst-evaluation-and-v01-release.md`, `docs/architecture/CodingStandards.md`, `docs/architecture/AssemblyLayout.md` (разд. 4.3), `docs/PlatformNavigation2D_Development_Plan.md` (разд. 12).

---

## 1. Проверка контрактов после `#40` (`core`) и `#41` (`unity`)
Перед началом реализации сверить точные имена и сигнатуры:
- `NavigationCoreInfo.PackageVersion == "0.1.0"` (и `NavigationEditorInfo.PackageVersion`).
- `NavigationSettings2D`, `PathExecutionMode`, `NavigationWorldTelemetrySnapshot` (`ActiveAgents`, `Islands`, `Bridges`, `Obstacles`, `WorldTopologyVersion`, `Scheduler`, `EstimatedMemoryBytes`) и `PathSchedulerTelemetry` (`PendingCount`, `ProcessedInLastBatch`, `CoalescedCount`, `CancelledCount`, `TotalCompletedCount`, `LastBatchDurationMilliseconds`, `Capacity`).
- `NavigationWorld2D`: `_settings`, `_surfaces`, `_obstacles`, `_areaCatalog`, `Settings`, `EffectiveExecutionMode`, `SchedulerTelemetry`, `CaptureTelemetrySnapshot()`, `FlushDynamicUpdates()`, `ProcessScheduledRequestsNow(...)`.

---

## 2. Структура файлов в `PlatformNavigation2D.Editor`

### 2.1. `Editor/Windows/` (`namespace PlatformNavigation2D.Editor.Windows`)
1. **`Navigation2DWindow.cs`** (`public sealed class Navigation2DWindow : EditorWindow`)
   - Пункты меню:
     - `[MenuItem("Window/AI/Navigation 2D", false, 200)]`
     - `[MenuItem("Tools/Platform Navigation 2D/Navigation 2D Window", false, 10)]`
   - Статический метод `public static Navigation2DWindow OpenWindow()` (используется и из меню, и из кнопки в `NavigationWorld2DEditor`, и из smoke-тестов `qa` `#43`!).
   - Подписки в `OnEnable`/`OnDisable`: `EditorApplication.hierarchyChanged`, `EditorSceneManager.sceneOpened/sceneClosed`, `Undo.undoRedoPerformed`, throttled `EditorApplication.update` (`0.15s` в PlayMode для живой телеметрии).
   - **4 вкладки (`GUILayout.Toolbar`):**
     1. **`Surfaces & Baking`:**
        - Пакетная панель: **`Bake All Static`**, **`Bake All`**, **`Validate All`**, **`Clear All`** (с `Undo` и progress bar через `NavigationSurfaceBakeUtility`);
        - Кэшированный список всех `NavigationSurface2D` в открытых сценах (имя, `Static` / `DynamicIsland`, статус `Up to date` / `Stale` / `Space Mismatch` / `Invalid` / `Not Baked`, `Spans / Variants`), кнопки **`Select`**, **`Frame`**, **`Bake`** для каждой строки.
     2. **`Agent Types & Areas`:**
        - Кэшированный поиск ассетов проекта (`NavigationAgentType2D`, `NavigationAreaCatalog2D`, `NavigationSettings2D`) через `AssetDatabase.FindAssets` (пересканируется по кнопке **`Refresh Assets`** и при `OnEnable`, без ежекадрового сканирования!);
        - Для каждого `NavigationAgentType2D`: имя, `R / H`, `OrientationMode`, `MaxSlope`, `Step`, кнопки **`Select`** и **`Preview`** (назначает `SurfaceDebugSettings.ActiveAgentType` и включает `Walkability`, если был `Geometry`);
        - Списки `NavigationAreaCatalog2D` и `NavigationSettings2D` с параметрами (`ExecutionMode`, `MaxRequests/Frame`, `Budget ms`) и кнопкой **`Select`**.
     3. **`Diagnostics`:**
        - Сводная валидация активных сцен (кнопка **`Run Scene Validation`**):
          - наличие и активность `NavigationWorld2D` в сцене;
          - незапечённые, устаревшие (`Stale`) и невалидные `NavigationSurface2D`;
          - все `GeometryDiagnostic` (Error/Warning/Info) с кнопкой **`Frame`** к `diagnostic.Position` (с учётом `IslandTransform2D`!);
          - непривязанные (`Unresolved` по `TryFindNearestSurfacePoint`) или отключённые `NavigationLink2D` с кнопкой **`Select`** / **`Frame`**;
          - активные/открытые `NavigationObstacle2D` с кнопкой **`Select`** / **`Frame`**.
     4. **`Debug & Telemetry`:**
        - Управление `SurfaceDebugSettings` (`IsEnabled`, 6 режимов `DisplayMode`, `ActiveAgentType`, `PreferBakedGraphs`, `ShowContours`, `ShowTraversalDirection`, `ShowOutwardNormals`, `ShowSpanIds`, `ShowSurfaceAngles`, `ShowDiagnostics`, `ShowObstacles`, `ShowDynamicBridges`, `ShowOnlySelectedAgentRuntime`, `NormalLength`, `MaxLabelDistance`, `Reset`);
        - Живая карточка телеметрии `NavigationWorld2D.CaptureTelemetrySnapshot()` (`ExecutionMode`, `ActiveAgents`, `Islands`, `Bridges`, `Obstacles`, `WorldTopologyVersion`, `EstimatedMemoryKB`, `PathRequestScheduler`: `Pending / Processed / Coalesced / Cancelled / Completed / LastBatchMs / Capacity`) + кнопка **`Flush Dynamic Updates`**.
   - Декомпозиция: вынести чистый вспомогательный тип `NavigationWindowDiagnosticEntry` (при необходимости — в отдельный файл `Editor/Windows/NavigationWindowDiagnosticEntry.cs` по правилу «один основной тип на файл» из `CodingStandards.md`!).

### 2.2. `Editor/Inspectors/` (`namespace PlatformNavigation2D.Editor.Inspectors`)
2. **`NavigationWorld2DEditor.cs`** (`[CustomEditor(typeof(NavigationWorld2D))]`, `[CanEditMultipleObjects]`)
   - Работа строго через `SerializedObject` / `SerializedProperty` (`Undo/Redo`, Prefab Mode);
   - Верхняя плашка конфигурации (`ExecutionMode: Immediate / Scheduled`, лимиты `MaxRequestsPerFrame` / `MaxBudgetMs`, привязка `NavigationSettings2D` и `AreaCatalog`) + кнопка **`Open Navigation 2D Window`**;
   - В PlayMode (throttled `0.15s` repaint): карточка **Live World & Scheduler Telemetry** из `CaptureTelemetrySnapshot()` + кнопки **`Flush Dynamic Updates`** и **`Process Queue Now`** (в `Scheduled`-режиме);
   - Стандартная отрисовка всех сериализуемых свойств `NavigationWorld2D`.

### 2.3. Версия сборки Editor
3. **`Editor/NavigationEditorInfo.cs`:**
   - Убедиться, что `NavigationEditorInfo.PackageVersion == "0.1.0"` (через `NavigationCoreInfo.PackageVersion`, либо явная проверка после `#40`).

---

## 3. План верификации в Unity 6 (`unityEditorMCP`)
1. `refresh_unity(mode="force", scope="all", compile="request", wait_for_ready=true)` + `read_console(types=["error", "warning"])` → **0 ошибок и 0 предупреждений**.
2. Проверка `NavigationEditorInfo.PackageVersion == "0.1.0"`.
3. Проверка `Navigation2DWindow.OpenWindow()`: открытие окна, переключение всех 4 вкладок (`Surfaces & Baking`, `Agent Types & Areas`, `Diagnostics`, `Debug & Telemetry`), вызов `Validate All` / `Run Scene Validation` на `Golden_08_DynamicPlatformsAndDoors.unity` и `InteractiveShowcase.unity`, закрытие окна.
4. Проверка `Editor.CreateEditor(world)` → `NavigationWorld2DEditor` на `Golden_08` и `InteractiveShowcase`.
5. Восстановление `SampleScene.unity`, `read_console` = 0 ошибок/предупреждений, освобождение брони `unity`.
