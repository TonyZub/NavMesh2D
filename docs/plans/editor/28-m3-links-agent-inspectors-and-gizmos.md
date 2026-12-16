# План реализации #28: M3 Editor UX — Инспекторы `NavigationLink2D` / `NavigationAgent2D` и режимы Gizmos (`Links`, `Runtime`)

**Задача:** `#28` (Спринт 3 — Волна S3-P3, M3 Editor UX)  
**Зона записи:** `NavMesh2D/Packages/com.platformnavigation2d/Editor/`  
**Опорные документы:** `docs/adr/ADR-006-traversal-links-state-machine-and-agent-api.md`, `docs/architecture/CodingStandards.md`, `docs/architecture/AssemblyLayout.md` (разд. 4.3), `docs/PlatformNavigation2D_Development_Plan.md` (разд. 12).

---

## 1. Подтверждённые контракты после `#27` (`unity`, коммит `b7db8e9`)
- `NavigationLink2D`: `_startOffset`, `_endOffset`, `_startAnchorTransform`, `_endAnchorTransform`, `_traversalKind`, `_isBidirectional`, `_areaId`, `_costMultiplier`, `_costOverride`, `_isNonMetric`, `_maxAnchorSnapDistance`, `_maxAllowedAgentRadius`, `_maxAllowedAgentHeight`, `_useCustomCapabilities`, `_requiredCapabilities`, `_executorId`, `_linkEnabled`, `_validationPolicy`, `WorldStart`, `WorldEnd`, `LinkEnabled`, `ToRawLink()`. При наличии `_startAnchorTransform` / `_endAnchorTransform` `FreeMoveHandle` двигает сам `Transform` под `Undo.RecordObject(anchorTransform, ...)`, иначе пересчитывает локальный `_startOffset` / `_endOffset` через `InverseTransformPoint` под `Undo.RecordObject(link, ...)`.
- `NavigationSurface2D`: публичный zero-GC метод `CollectRawLinks(List<RawOffMeshLink2D>)` используется в `SurfaceDebugGeometryCache` при построении live-preview `SurfaceGraph` с линками.
- `NavigationAgent2D`: `ActiveAgents`, `AgentType`, `World`, `AreaMask`, `PathStatus`, `RemainingDistance`, `HasPath`, `IsStopped`, `CurrentTraversal` (`ActiveTraversalInfo`), `Destination`, `CurrentPath` (`NavigationPathBuffer2D`), `Stop()`, `Resume()`, `CancelTraversal()`, `ManualTick(float)`.
- `Golden_07_TraversalLinksAndDrops.unity` для живой проверки в Unity 6.

---

## 2. Структура файлов в `PlatformNavigation2D.Editor`

### 2.1. `Editor/Inspectors/` (`namespace PlatformNavigation2D.Editor.Inspectors`)
1. **`NavigationLink2DEditor.cs`** (`[CustomEditor(typeof(NavigationLink2D))]`, `[CanEditMultipleObjects]`)
   - **Inspector GUI** строго через `SerializedObject` / `SerializedProperty` (`Undo/Redo`, multi-object editing, Prefab Mode):
     - Верхняя плашка статуса линка (`Enabled` / `Disabled`, `OneWay` vs `Bidirectional`, `Non-Metric` индикатор для `Teleport` / `ExplicitCost`);
     - Компактные кнопки действий: `Swap Start / End` (меняет `_startOffset` и `_endOffset` через `SerializedProperty` с `Undo`), `Snap Anchors To Surface` (проецирует `WorldStart`/`WorldEnd` на ближайший `SurfacePoint` через `SurfaceDebugGeometryCache` / `SurfaceGraph` и записывает локальные смещения через `Undo`);
     - Стандартная отрисовка всех сериализуемых свойств линка с авто-инвалидацией Scene View при правке.
   - **Scene View (`OnSceneGUI`)** для выбранного `NavigationLink2D`:
     - Интерактивные `Handles.FreeMoveHandle` (в плоскости XY) на `WorldStart` и `WorldEnd` с полной поддержкой `Undo.RecordObject(link, "Move NavigationLink2D Anchor")` + `PrefabUtility.RecordPrefabInstancePropertyModifications(link)`;
     - Визуальный **Snap Preview**: показывает проекцию якорей `Start`/`End` на ближайшую поверхность (в радиусе `MaxAnchorSnapDistance`) — зелёный кружок + пунктир до поверхности, если якорь разрешён, и красный крест `Unresolved`, если вне радиуса!
     - Предпросмотр траектории/направления самого линка (`Jump` параболическая дуга, `Drop` ступенька вниз, `Teleport` пунктир, стрелки `OneWay`/`Bidirectional`).

2. **`NavigationAgent2DEditor.cs`** (`[CustomEditor(typeof(NavigationAgent2D))]`, `[CanEditMultipleObjects]`)
   - **Inspector GUI** через `SerializedObject` / `SerializedProperty` (конфигурация профиля, `World`, `AreaMask`, `RepathPolicy`, `FailurePolicy`, адаптер);
   - **Live Runtime Diagnostics** панель (активна в `EditorApplication.isPlaying`, с подпиской на `EditorApplication.update` → периодический `Repaint()` только для выбранного агента в PlayMode):
     - `PathStatus`, `HasPath`, `IsStopped`, `RemainingDistance`, `Waypoints / Segments count`;
     - `CurrentTraversal`: `State` (`Idle`/`Approaching`/`Executing`/...), `Kind`, `ExecutionToken`, `Elapsed / Timeout`;
     - Кнопки живого управления/теста: **`Stop`**, **`Resume`**, **`Cancel Traversal`** (активна при `CurrentTraversal.IsActive`).

### 2.2. `Editor/Debug/` (`namespace PlatformNavigation2D.Editor.Debug`)
3. **Обновление `SurfaceDebugDisplayMode.cs`:**
   - Добавить `Links = 4` и `Runtime = 5`.
4. **Обновление `SurfaceDebugSettings.cs` и `SurfaceDebugPalette.cs`:**
   - Настройки контроля шума:
     - `bool ShowOnlySelectedAgentRuntime` (по умолчанию `false` — показывать пути всех `NavigationAgent2D.ActiveAgents` или только выбранного агента);
     - `bool ShowLinkSnapPreview` (по умолчанию `true`);
   - Цвета и геометрические константы для `Links` (`Jump`, `Drop`, `Climb`/`Ladder`, `Teleport`, `Custom`, `Disabled`) и `Runtime` (`PathLine`, `WaypointNode`, `DestinationMarker`, `ActiveTraversalHighlight`, `AttachmentNormal`).
5. **`SurfaceLinkGizmoRenderer.cs`** (`public static class`) — **0 B GC на `EventType.Repaint`**:
   - Переиспользуемые статические `Vector3[]` буферы (для параболической кривой `JumpArcBuffer[17]`, сегментов, шевронов, ромбов, крестов);
   - Рисует:
     - Все активные сценовые `NavigationLink2D` (кэшированный список без `FindObjectsByType` каждый кадр!) И запечённые `OffMeshLink2D` из `SurfaceGraph.Links` (с различением `IsLinkEnabled(linkId)`);
     - **Цвет + геометрическая форма (разд. 12 плана):**
       - `Jump`: параболическая дуга (`JumpArcBuffer`) + направленные шевроны;
       - `Drop`: горизонтальный вынос + вертикальная стрелка вниз (ступенчатый профиль `┐↓`);
       - `Teleport`: пунктирная прямая + концентрические ромбы на концах;
       - `Climb`/`Ladder`/`RidePlatform`/`Custom`: прямая линия с характерными поперечными засечками/маркерами;
       - `OneWay` vs `Bidirectional`: одинарный усиленный шеврон на `t = 0.55` vs симметричная пара шевронов на `t = 0.35` и `t = 0.65`;
       - `Disabled`: приглушённый серый пунктир + перечёркивающий `X` в центре;
     - Distance-culled подписи (`L#id Jump` и т.д. через кэшированные строки).
6. **`SurfaceRuntimeGizmoRenderer.cs`** (`public static class`) — **0 B GC на `EventType.Repaint`**:
   - Итерируется по `NavigationAgent2D.ActiveAgents` (учитывает `ShowOnlySelectedAgentRuntime` и выделение `Selection.transforms`);
   - Рисует активный маршрут (`agent.CurrentPath.Waypoints`), целевую точку `agent.Destination` (двойной ромб/флажок), выделенный текущий сегмент `agent.CurrentTraversal.Segment` (дуга для `Jump`, стрелка для `Drop`, яркий контур для `Walk`/`Step`) и вектор нормали прикрепления агента (`DesiredSurfaceNormal` / `CurrentTraversal.Segment.StartNormal` / `transform.up`), плюс distance-culled компактную метку статуса.
   - При выборе `NavigationAgent2D` в PlayMode режим `Runtime` также может отображаться поверх любого другого режима (или при явном выборе `DisplayMode.Runtime`), с контролем шума.
7. **Обновление `NavigationSurfaceSceneDrawer.cs` и `SurfaceDebugOverlay.cs`:**
   - Кэшированный список `NavigationLink2D` (инвалидируется по `hierarchyChanged` / `ObjectChangeEvents` / `sceneOpened`);
   - Маршрутизация `DisplayMode.Links` → `SurfaceLinkGizmoRenderer` и `DisplayMode.Runtime` → `SurfaceRuntimeGizmoRenderer` (а также показ маршрута выбранного агента в PlayMode при включённом `IsEnabled`);
   - В `SurfaceDebugOverlay`: 6 режимов (`Geom | Walk | Clear | Graph | Links | Run`), переключатель `Selected Agent Only` в режиме `Runtime`, сводка числа линков и активных агентов.

---

## 3. План верификации в Unity 6 (`unityEditorMCP`)
1. `refresh_unity(mode="force", scope="all", compile="request", wait_for_ready=true)` + `read_console(types=["error", "warning"])` → **0 ошибок и 0 предупреждений**.
2. Проверка привязки `NavigationLink2DEditor` и `NavigationAgent2DEditor`, `Undo/Redo` сдвига якорей `NavigationLink2D`, и всех 6 режимов (`Geometry`, `Walkability`, `Clearance`, `Graph`, `Links`, `Runtime`) на `Golden_07_TraversalLinksAndDrops.unity` + Golden Scenes `01..06`.
3. Проверка отсутствия ошибок в Console, восстановление `SampleScene.unity`, освобождение брони `unity`.
