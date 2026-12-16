# План верификации Sprint 4 QA Gate — Задача #37 (M4 Dynamic World)

**Роль:** `qa`  
**Issue:** `#37` (`[S4-P4] Финальный QA Gate Спринта 4 (M4 Dynamic World)`)  
**Опорные документы:** `ADR-007`, `CodingStandards.md`, `AssemblyLayout.md`, `BenchmarkMethodology.md`  
**Старт реализации:** сразу после `[TASK] #37` от `manager` (когда `editor` завершит `#35` и освободит бронь `unity`, а `architect` завершит `#36`).

---

## 1. EditMode-тесты (`NavMesh2D/Packages/com.platformnavigation2d/Tests/EditMode/`)

### 1.1. Расширение `Tests/EditMode/Search/DijkstraOracle.cs` на композитный `DynamicNavigationWorld`
- Добавить независимый метод `DijkstraOracle.Solve(DynamicNavigationWorld world, in PathRequest request)`:
  - Проекция `Start` и `Goal` через `world.TryFindNearestSurfacePoint` (с учётом активных островов, `IslandTransform2D` и `ObstacleBlocker2D`).
  - Глобальные узлы `0 .. world.TotalNodeCount - 1` + виртуальные `virtualStart = TotalNodeCount`, `virtualGoal = TotalNodeCount + 1`.
  - Подключение `virtualStart` / `virtualGoal` ко всем базовым узлам того же `(IslandId, SubspanId)` (и транзитным узлам мостов на этом подинтервале), проверяя `!world.IntersectsAnyActiveObstacle(...)` для виртуальных отрезков (включая прямое ребро при совпадении `(IslandId, SubspanId)`).
  - Обход как локальных CSR-рёбер каждого активного острова (с проверкой `IsLocalEdgeTraversable` — `_edgeBlockCounts`, `_subspanRotationValid`, `IsEdgeTraversable`, `AreaMask`, `CapabilityMask`), так и исходящих `DynamicBridgeEdge` (`!IsBlocked`, `AreaMask`, `CapabilityMask`).

### 1.2. `Tests/EditMode/Dynamic/DynamicNavigationWorldTests.cs`
1. **Разделяемый локальный `SurfaceGraph` (`DynamicIsland`):**
   - Два инстанса `NavigationIsland` разделяют один `SurfaceGraph` с разными `IslandTransform2D` (трансляция и поворот): проверка преобразований `LocalToWorldPoint`/`Direction`, независимости per-instance `_edgeBlockCounts`/`_subspanRotationValid`, сохранения `IsBakeStale == false` для локального `NavigationBakeAsset2D` при сдвиге корня.
2. **Стыковка и разрыв меж-островных мостов (`DynamicBridgeBuilder`):**
   - Сдвиг динамического острова в док между двумя статическими берегами создаёт мосты и открывает `PathStatus.Complete`; сдвиг из дока разрывает мосты и возвращает `Unreachable` без вызова `SurfaceGraphBuilder`.
   - Поворот `GroundOnly`-острова на `60°` отсекает наклонившиеся поверхности без ребэйка; возврат в `0°` восстанавливает проходимость.
   - Локальный `RebuildIsland()` заменяет граф ровно одного острова, не трогая остальные.
3. **Мульти-островной A\* vs композитный `DijkstraOracle`:**
   - Серия детерминированных и property-based запросов (`seed = 20260701`) через 3+ островов (static + 2 dynamic islands), с переключением `ObstacleBlocker2D`, деактивацией острова (`SetIslandActive(false)`), дверью посередине длинного `WalkableSubspan` и обходным путём — **100% совпадение статусов и оптимальной стоимости A\* с `DijkstraOracle`**.
4. **`ObstacleBlocker2D` и `0 B GC` на переключении двери:**
   - Мгновенная блокировка/разблокировка рёбер и подинтервалов при `SetObstacleBlocking` + `FlushPendingUpdates` со строго `0 B GC` после warmup.
5. **Селективная инвалидация (`WorldChangeSet` & `SurfacePathFollower.IsRemainingPathAffected`):**
   - Закрытие двери или сдвиг острова в правой части карты даёт `IsRemainingPathAffected == true` для пересекающего их агента и строго **`false`** для агента на удалённом левом острове;
   - Открытие двери или стыковка острова даёт `true` для агента в состоянии `Unreachable`/`Partial`.

### 1.3. `Tests/EditMode/Dynamic/DynamicWorldBenchmarkTests.cs` (`[Category("Benchmark")]`)
- **`M4_DynamicUpdateBaseline`** (`seed = 20260004`, композитный мир: статический уровень + динамические острова + дверь `ObstacleBlocker2D`):
  - Сценарий A — **Спокойные кадры (`FlushPendingUpdates` без изменений):** `100` warmup + `1000` замеров, жёсткий ассерт **`0 B GC/frame`**.
  - Сценарий B — **Переключение двери (`SetObstacleBlocking(true/false)` + `FlushPendingUpdates`):** `100` warmup + `1000` переключений, замер `p50/p95/p99` ms и жёсткий ассерт **`0 B GC`**.
  - Сценарий C — **Сдвиг динамического острова (`UpdateIslandTransform` + `FlushPendingUpdates`):** `100` warmup + `500` сдвигов (док <-> расстыковка), замер `p50/p95/p99` ms и GC.

---

## 2. PlayMode-тесты (`NavMesh2D/Packages/com.platformnavigation2d/Tests/PlayMode/`)

### 2.1. `DynamicWorldPlayModeTests.cs`
1. **Перемещение платформы `DynamicIsland` в док без полного Bake (`Golden_08_DynamicPlatformsAndDoors.unity`):**
   - Загрузка `Golden_08_DynamicPlatformsAndDoors.unity` в PlayMode; проверка 0 диагностик, `StaticWorld` + `MovingPlatform` + `MovingPlatform_SharedInstance` + `RetractableBridge` + `Door_CorridorGate` + `DistantIsolatedPlatform`;
   - Пока `MovingPlatform` вне дока — путь между `LeftShore` и `RightOutpost` недостижим; сдвигаем `MovingPlatform.transform.position` в док (`FlushDynamicUpdates`, БЕЗ вызова `BuildBakedData`/Bake) — `NavigationAgent2D` строит `Complete`-путь и реально переходит через динамическую платформу на целевой берег!
2. **Дверь `NavigationObstacle2D` открыта / закрыта перед бегущим агентом + селективная инвалидация:**
   - Агент A бежит через `Door_CorridorGate` (сначала открыта), агент B спокойно патрулирует `DistantIsolatedPlatform`.
   - Закрываем `Door_CorridorGate.IsBlocking = true` прямо перед бегущим агентом A -> агент A получает **ровно 1 `PathInvalidated`** и перестраивает маршрут (обход по `RightShore_UpperBypass` или `Unreachable` и возобновление при открытии двери), а агент B на `DistantIsolatedPlatform` получает **0 `PathInvalidated`**!
3. **Деактивация / уничтожение поверхности (`SetActive(false)` / `Destroy`):**
   - Отключаем `RetractableBridge` (`SetActive(false)`) во время движения агента -> ноль исключений, безопасная отмена/реплан.
4. **Обновлённая `InteractiveShowcasePlayModeTests.cs`:**
   - Дополнить проверку `InteractiveShowcase.unity`: наличие `Door_LowerGate` (`NavigationObstacle2D`), `MovingPlatform_DynamicIsland` (`SurfaceMobility.DynamicIsland`), переключение `Door_LowerGate.IsBlocking` во время симуляции без ошибок/исключений и проверка синхронизации `Samples~/InteractiveShowcase/Scenes/InteractiveShowcase.unity`.

---

## 3. Отчёты и закрытие `#37`
- `Benchmarks/scenarios/M4_DynamicUpdateBaseline.md`
- `Benchmarks/results/M4_Baseline_2026-12-16.md`
- `docs/qa/Sprint4_Verification_Report.md` и обновление `docs/qa/README.md`
- Полный прогон в Unity 6 (`refresh_unity` -> EditMode + PlayMode -> `read_console` = 0 errors/warnings -> восстановление `SampleScene.unity` -> `crew release unity`).
- Сдача: `crew board comment 37` -> `crew commit 37` -> `crew board move 37 "In review"` -> `[DONE] #37` для `manager`.
