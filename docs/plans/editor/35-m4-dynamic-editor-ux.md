# План реализации #35: M4 Editor UX — Инспектор `NavigationObstacle2D`, локальный Bake `DynamicIsland` и Gizmos динамики

**Задача:** `#35` (Спринт 4 — Волна S4-P3, M4 Editor UX)  
**Зона записи:** `NavMesh2D/Packages/com.platformnavigation2d/Editor/`  
**Опорные документы:** `docs/adr/ADR-007-dynamic-world-islands-obstacles-and-invalidation.md`, `docs/architecture/CodingStandards.md`, `docs/architecture/AssemblyLayout.md` (разд. 4.3), `docs/PlatformNavigation2D_Development_Plan.md` (разд. 12).

---

## 1. Проверка контрактов после завершения `#34` (`unity`)
Перед стартом кодинга сверить точные имена полей/свойств/методов из `#34`:
- `NavigationObstacle2D`: `_useAttachedColliderBounds`, `_size`, `_offset`, `_isBlocking`, `_affectedAreaMask`, `_expandByAgentRadius`, `IsBlocking`, `ToObstacleBlocker(...)`, статический реестр (если есть).
- `NavigationSurface2D`: `Mobility` (`SurfaceMobility.Static` / `SurfaceMobility.DynamicIsland`), `IsLocalSpace`, `GetIslandTransform2D()`, `RequestLocalRebuild()`, локальный `BuildBakedData` / `ExtractSpans` (проверить, возвращает ли `ExtractSpans` локальные или мировые координаты при `DynamicIsland`).
- `NavigationWorld2D`: доступ к `DynamicNavigationWorld` (для чтения `DynamicBridgeEdges`, `GetGlobalNodeWorldPosition`, `Islands`, `Obstacles`) для визуализации динамических мостов без пересчёта геометрии!
- `Golden_08_DynamicPlatformsAndDoors.unity` и обновлённый `InteractiveShowcase.unity`.

---

## 2. Структура изменений в `PlatformNavigation2D.Editor`

### 2.1. `Editor/Inspectors/` (`namespace PlatformNavigation2D.Editor.Inspectors`)
1. **`NavigationObstacle2DEditor.cs`** (`[CustomEditor(typeof(NavigationObstacle2D))]`, `[CanEditMultipleObjects]`)
   - **Inspector GUI** строго через `SerializedObject` / `SerializedProperty` (`Undo/Redo`, multi-object editing, Prefab Mode):
     - Статус-плашка: `Blocking (Closed)` vs `Passable (Open)`, режим геометрии (`Attached Collider Bounds` vs `Explicit Box Size`), `Expand By Agent Radius`;
     - В PlayMode (и EditMode): кнопка быстрого переключения **`Toggle Blocking (Open / Close)`** (в PlayMode вызывает `obstacle.IsBlocking = !obstacle.IsBlocking` с 0 B GC, в EditMode обновляет через `SerializedProperty` с `Undo`!);
     - Стандартная отрисовка всех сериализуемых свойств.
   - **Scene View (`OnSceneGUI`)** для выбранного `NavigationObstacle2D`:
     - Интерактивные `Handles.FreeMoveHandle` (4 ручки на сторонах бокса + опциональная центральная ручка смещения) когда `_useAttachedColliderBounds == false` с полной поддержкой `Undo.RecordObject(obstacle, ...)` и `PrefabUtility.RecordPrefabInstancePropertyModifications(obstacle)`;
     - Визуализация самого OBB препятствия (штриховка/крест для блокирующего vs пунктир для открытого) через `SurfaceDynamicGizmoRenderer.DrawObstacle(...)`.

2. **Обновление `NavigationSurface2DEditor.cs` и `NavigationSurfaceBakeUtility.cs`:**
   - Явная плашка **`Mobility: Static World`** vs **`Mobility: Dynamic Island (Local Space)`** (с пояснением, что ассет хранит локальные координаты острова и переиспользуется между инстансами префаба, а перемещение корня не делает bake stale);
   - При наличии несоответствия `surface.Mobility == DynamicIsland` и `asset.Header.IsLocalSpace == false` (или наоборот) — явное предупреждение `Stale / Space Mismatch`;
   - В PlayMode для `DynamicIsland` — дополнительная кнопка **`Rebuild Island`** (вызывает `surface.RequestLocalRebuild()`).
   - В `NavigationSurfaceBakeUtility`: проверка корректности создания/сохранения локального `NavigationBakeAsset2D` как в обычной сцене со сдвинутым/повёрнутым корнем `DynamicIsland`, так и в **Prefab Mode** (`PrefabStageUtility.GetCurrentPrefabStage()`).

### 2.2. `Editor/Debug/` (`namespace PlatformNavigation2D.Editor.Debug`)
3. **Трансформация `IslandTransform2D` в `SurfaceSpanGizmoRenderer`, `SurfaceGraphGizmoRenderer` и `SurfaceLinkGizmoRenderer`:**
   - При отрисовке `NavigationSurface2D` с `Mobility == SurfaceMobility.DynamicIsland` и локальных `BakedSurfaceData` (`IsLocalSpace == true`) все локальные точки (`Start`, `End`, `Midpoint`, `Node.Position`, `Link.StartSurface/EndSurface`) и нормали (`OutwardNormal`, `Tangent`) переводятся в актуальные мировые координаты через `IslandTransform2D.LocalToWorldPoint` / `LocalToWorldDirection` (строго **0 B GC** на `Repaint`!).
   - В `SurfaceDebugGeometryCache`: для `DynamicIsland` сдвиг/поворот корневого `Transform` **НЕ вызывает** переизвлечение коллайдеров и пересборку `SurfaceGraph` — кэшированный локальный граф остаётся валидным, а рендереры просто применяют актуальный `IslandTransform2D`!
4. **`SurfaceDynamicGizmoRenderer.cs`** (`public static class`) — **0 B GC на `EventType.Repaint`**:
   - Переиспользуемые статические `Vector3[]` буферы (OBB 5 точек, штриховка/крест, стрелки мостов);
   - **`DrawObstacle(in ObstacleBlocker2D blocker, float planeZ, Camera camera, bool isSelected)`** (цвет + форма):
     - Активное препятствие (`IsBlocking == true`): сплошной красный/оранжевый OBB контур + диагональная перечёркивающая штриховка `X` внутри бокса + опциональный пунктирный контур расширения по `Radius` активного профиля;
     - Открытое препятствие (`IsBlocking == false`): приглушённый зелёно-серый пунктирный OBB контур + ромб «открыто» в центре.
   - **`DrawDynamicBridges(DynamicNavigationWorld dynamicWorld, float planeZ, Camera camera, bool isSelected)`**:
     - Итерируется по `dynamicWorld.DynamicBridgeEdges` (использует `dynamicWorld.GetGlobalNodeWorldPosition` без аллокаций);
     - Рисует меж-островные мосты (`edge.IsInterIsland`): характерная двойная стыковочная скобка/дуга (`Walk` бирюзовый, `Step` золотой, `Blocked` красный пунктир + `X`) с направленными шевронами и distance-culled меткой `Bridge`.
   - **`DrawIslandBoundsBadge(...)`**: при `DynamicIsland` в режимах `Geometry`/`Graph`/`Links` тонкая пунктирная рамка мирового `WorldBounds` острова с угловыми уголками (отличает движущийся остров от статического мира).
5. **Обновление `SurfaceDebugSettings.cs`, `SurfaceDebugPalette.cs`, `SurfaceDebugSummary.cs`, `NavigationSurfaceSceneDrawer.cs`, `SurfaceDebugOverlay.cs`:**
   - Кэшированный список `SceneObstacles` (`NavigationObstacle2D`) без `FindObjectsByType` каждый кадр;
   - Переключатели шума `ShowObstacles` (по умолчанию `true`) и `ShowDynamicBridges` (по умолчанию `true`);
   - В `NavigationSurfaceSceneDrawer`:
     - Отрисовка `NavigationObstacle2D` в режимах `Geometry`, `Walkability`, `Clearance`, `Graph`, `Links`, `Runtime` (при `ShowObstacles`);
     - Отрисовка `DynamicBridgeEdge` из активного `NavigationWorld2D` (или временного кэшированного `DynamicNavigationWorld` для EditMode preview при наличии `DynamicIsland`!) в режимах `Graph`, `Links`, `Runtime` (при `ShowDynamicBridges`);
   - В `SurfaceDebugOverlay`: отображение счётчиков динамических островов, активных дверей (`Obstacles`) и мостов (`Bridges`), плюс тогглы `Obstacles` / `Bridges`.

---

## 3. План верификации в Unity 6 (`unityEditorMCP`)
1. `refresh_unity(mode="force", scope="all", compile="request", wait_for_ready=true)` + `read_console(types=["error", "warning"])` → **0 ошибок и 0 предупреждений**.
2. Проверка локального Bake `DynamicIsland` со сдвинутым/повёрнутым корнем (подтвердить `Header.IsLocalSpace == true`, `IsBakeStale == false` после перемещения корня!).
3. Проверка `NavigationObstacle2DEditor` (`CreateEditor`, `Undo/Redo` размера/смещения бокса, переключение `IsBlocking`).
4. Проверка всех 6 режимов Gizmos + препятствий + динамических мостов на `Golden_08_DynamicPlatformsAndDoors.unity` и `InteractiveShowcase.unity` (`0` ошибок/предупреждений в Console, восстановление `SampleScene.unity`, `crew release unity`).
