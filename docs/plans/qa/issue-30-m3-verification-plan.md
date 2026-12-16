# План верификации Sprint 3 QA Gate — Задача #30 (M3 + #13 Interactive Showcase)

**Роль:** `qa`  
**Issue:** `#30` (`[S3-P4] Финальный QA Gate Спринта 3 (M3 + #13 Showcase)`)  
**Опорные документы:** `ADR-006`, `CodingStandards.md`, `AssemblyLayout.md`, `BenchmarkMethodology.md`  
**Старт реализации:** сразу после `[TASK] #30` от `manager` (когда `editor` освободит бронь `unity` по `#28` и `architect` завершит `#29`).

---

## 1. EditMode-тесты (`NavMesh2D/Packages/com.platformnavigation2d/Tests/EditMode/`)

### 1.1. Обновление `Tests/EditMode/Search/DijkstraOracle.cs` + новые тесты `OffMeshLinkOracleTests.cs`
- Расширить `DijkstraOracle.Solve` по `ADR-006`:
  - проверять `graph.IsEdgeTraversable(edge)` (учёт `SetLinkEnabled(linkId, false)` в runtime);
  - проверять `edge.CapabilityMask == 0u || (profile.TraversalCapabilityMask & edge.CapabilityMask) == edge.CapabilityMask`.
- Создать **`Tests/EditMode/Search/OffMeshLinkOracleTests.cs`**:
  - `Jump` (двунаправленный и односторонний), `Drop` (односторонний), `Teleport` (`HasActiveNonMetricEdges == true`), `SetLinkEnabled(false)` (обнуление `HasActiveNonMetricEdges` + рост `TopologyVersion`), фильтрация по `TraversalCapabilities` (`GroundWalker` без `Jump` vs `AgileJumper` с `Jump`), фильтрация по `MaxAllowedAgentRadius`/`MaxAllowedAgentHeight`, валидация `ParabolicJumpReachabilityValidator`.
  - 100% совпадение оптимальной стоимости `SurfacePathfinder` и `DijkstraOracle` на всех сценариях (вкл. `Golden_07_TraversalLinksAndDrops.unity`).

### 1.2. `Tests/EditMode/Traversal/` — Чистые EditMode-тесты `Core.Traversal` и `NavigationModifier2D`
1. **`TraversalStateMachineTests.cs`:**
   - Полный цикл `Idle -> Pending -> Approaching -> Executing (ExecutionToken > 0) -> Completed`.
   - Защита от двойного завершения: повторный `TryComplete(token)`, `TryFail(token)` после `Completed`, старый `token` -> `false` (no-op).
   - Атомарная отмена `Cancel()` в фазе `Executing`: возвращает `wasExecuting == true` и старый токен, переводит в `Cancelled`, последующие `TryComplete(oldToken)` / `TryFail(oldToken)` возвращают `false`.
   - Тайм-аут `TickExecuting`: при `ElapsedSeconds >= TimeoutSeconds` переходит в `TimedOut`, инвалидирует старый токен.
2. **`SurfacePathFollowerAndRepathTests.cs`:**
   - `SurfacePathFollower`: движение вдоль пола (`0°`), стены (`90°`), потолка (`180°`); $O(1)$ расчёт `RemainingDistance` на каждом тике; переключение `MoveAlongSurface -> StartTraversal -> ContinueTraversal -> Completed -> Arrived`.
   - Политики отказа (`ReplanImmediately`, `ReplanAfterCooldown`, `StopOnFailure`, `MaxConsecutiveFailures`) при `Failed` и `TimedOut`.
   - `RepathScheduler`: debounce при ежекадровом `RequestDestination` (`MinRepathIntervalSeconds`), игнорирование микродвижений ниже `DestinationChangeThreshold`, откладывание при `DeferDuringActiveTraversal`, обход debounce через `ForceRepath`.
   - Проверка `0 B GC` на серии тиков `SurfacePathFollower.Tick` + `RepathScheduler` в steady-state.
3. **`NavigationModifierAndShowcaseIsolationTests.cs`:**
   - `NavigationModifier2D`: `OverrideArea` меняет `AreaId` spans, влияет на стоимость A\* маршрута (`AreaCostTable`) и на `SourceInputHash` (`IsBakeStale == true`); `IgnoreFromNavigation` исключает коллайдер.
   - Валидация `Golden_07_TraversalLinksAndDrops.unity` (0 диагностик, `Jump`, `Drop`, `Teleport`, `IgnoredDecoration`, `Platform_HazardArea`).
   - Архитектурная изоляция `#13`: `PlatformNavigation2D.Core`, `PlatformNavigation2D.Unity`, `PlatformNavigation2D.Editor` имеют **0** ссылок на `PlatformNavigation2D.Samples`; наличие синхронизированной папки `Packages/com.platformnavigation2d/Samples~/InteractiveShowcase/` и валидной секции `"samples"` в `package.json`.

---

## 2. PlayMode-тесты (`NavMesh2D/Packages/com.platformnavigation2d/Tests/PlayMode/`)

### 2.1. `NavigationAgent2DPlayModeTests.cs`
- **Спавн/деспавн без `Rigidbody2D`:** `NavigationAgent2D` + `KinematicSurfaceAdapter2D` (`GetComponent<Rigidbody2D>() == null`), успешное прохождение маршрута и корректная очистка `NavigationAgent2D.ActiveAgents` при деспавне.
- **Частый `SetDestination` (debounce):** ежекадровый вызов `SetDestination` на протяжении 20+ кадров с `MinRepathIntervalSeconds = 0.2f` вызывает `PathCalculated` существенно реже, чем каждый кадр (нет спама A\*).
- **`Golden_07_TraversalLinksAndDrops.unity`:**
  - `AgileJumper` выполняет успешный `Jump` через пропасть и односторонний `Drop` сверху вниз (`TraversalStarted` -> ровно 1 `TraversalFinished` с `Completed`);
  - обратный путь против одностороннего `Drop` не использует этот линк (обход либо `Unreachable`).
- **Атомарная отмена mid-jump и восстановление после `ReportTraversalFailed()`:**
  - при входе в `Executing` на `Jump`-линке вызываем `agent.CancelTraversal()` -> ровно 1 `TraversalFinished(..., Cancelled)`, ноль двойных завершений;
  - при входе в `Executing` вызываем `agent.ReportTraversalFailed()` -> ровно 1 `TraversalFinished(..., Failed)` и автоматический реплан (`PathCalculated` повторно вызывается, агент не зависает).
- **Wall/Ceiling Crawler в PlayMode:** `Agent_WallCeilingCrawler` + `KinematicSurfaceAdapter2D` (`AlignUpToSurfaceNormal = true`) проходит маршрут по стене (`90°`) и потолку (`180°`) в PlayMode.
- **Жёсткий замер `0 B GC/frame` (M3 Benchmark / DoD разд. 2 и 16):**
  - прогрев агента (`Warmup` + N кадров движения), затем серия steady-state кадров `Update` path following с замером `ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame")` и/или `GC.GetAllocatedBytesForCurrentThread()` на каждый тик — ассерт **`0 B GC/frame`** + фиксация `p50/p95/p99` CPU времени кадра для 10 и 100 агентов (в отдельном M3 benchmark-тесте!).

### 2.2. `InteractiveShowcasePlayModeTests.cs`
- Загрузка `Assets/Samples/PlatformNavigation2D/Scenes/InteractiveShowcase.unity` в PlayMode (`EditorSceneManager.LoadSceneInPlayMode` или `SceneManager`, с проверкой очистки/возврата):
  - старт сцены без ошибок и предупреждений (`LogAssert.NoUnexpectedReceived()` / `read_console`);
  - наличие игрока (`Player`) и всех 4 NPC (`NPC_GroundWalker`, `NPC_AgileJumper`, `NPC_HeavyBrute`, `NPC_WallCeilingCrawler`) с активными `NavigationAgent2D`;
  - симуляция N кадров PlayMode (например, 60–90 кадров): проверка, что NPC строят валидные пути (`HasPath` / `PathCalculated`) и фактически смещаются от стартовых позиций без исключений и NaN.

---

## 3. Отчёты, бенчмарк и закрытие `#30`
- `Benchmarks/scenarios/M3_AgentSteadyStateFollowing.md`
- `Benchmarks/results/M3_Baseline_2026-12-16.md` (10 / 100 агентов CPU ms/frame, `GC bytes/frame = 0 B`, регрессия M0/M2)
- `docs/qa/Sprint3_Verification_Report.md` и обновление `docs/qa/README.md`
- Полный прогон в Unity 6 (`refresh_unity` -> EditMode + PlayMode -> `read_console` = 0 errors/warnings -> восстановление `SampleScene.unity` -> `crew release unity`).
- Сдача: `crew board comment 30` -> `crew commit 30` -> `crew board move 30 "In review"` -> `[DONE] #30` для `manager`.
