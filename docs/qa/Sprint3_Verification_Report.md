# Sprint 3 Verification Report — M3 Traversal & Runtime API + #13 Interactive Showcase (QA Gate)

**Дата:** `2026-12-16`  
**Задача:** `#30` (финальный QA-гейт Спринта 3 — веха **M3** и витринный блок **`#13` Interactive Showcase**)  
**Среда проверки:** Unity `6000.3.10f1` (`WindowsEditor`), Unity Test Framework `1.6.0`, прогон через `unityEditorMCP`  
**Проверяемый baseline кода:** коммит `f836cbd` (`#24..#29`, `#13`, включая оперативный фикс найденного QA бага реентрантности `NavigationAgent2D`)  
**Вердикт Sprint 3 DoD:** **PASS (94/94 тестов зелёные, 0 ошибок и предупреждений в консоли, 0 B GC/frame)**

---

## 1. Сводка прогона тестов в Unity 6

| Сборка | Режим | Всего | Passed | Failed | Skipped | Консоль (`error`/`warning`) |
|---|---|---:|---:|---:|---:|---|
| `PlatformNavigation2D.Tests.EditMode` | EditMode | 83 | **83** | 0 | 0 | 0 / 0 |
| `PlatformNavigation2D.Tests.PlayMode` | PlayMode | 11 | **11** | 0 | 0 | 0 / 0 |
| **Итого** | **EditMode + PlayMode** | **94** | **94** | **0** | **0** | **0 / 0** |

### Новые наборы верификации Спринта 3
- **`Tests/EditMode/Search/DijkstraOracle.cs` + `OffMeshLinkOracleTests.cs` (3 теста):**
  - `DijkstraOracle` расширен на `graph.IsEdgeTraversable(edge)`, `TraversalCapabilityMask` и якорные узлы `OffMeshLink2D` внутри `WalkableSubspan`.
  - Доказана оптимальность A\* vs Dijkstra на `Jump`, одностороннем `Drop`, неметрическом `Teleport` (`HasActiveNonMetricEdges`), runtime-переключении `SetLinkEnabled` (рост `TopologyVersion`, обнуление `HasActiveNonMetricEdges`), фильтрах `TraversalCapabilities` и `MaxAllowedAgentRadius/Height`, а также `ParabolicJumpReachabilityValidator`.
- **`Tests/EditMode/Traversal/TraversalStateMachineTests.cs` (3 теста):**
  - Полный цикл `Idle -> Pending -> Approaching -> Executing (ExecutionToken > 0) -> Completed`, защита от двойного завершения и старых токенов, атомарная отмена `Cancel()` в фазе `Executing`, срабатывание `TimedOut`.
- **`Tests/EditMode/Traversal/SurfacePathFollowerAndRepathTests.cs` (4 теста):**
  - `SurfacePathFollower` на полу (`0°`), стене (`90°`) и потолке (`180°`) с $O(1)$ расчётом `RemainingDistance`; политики восстановления при `Failed` и `TimedOut`; `RepathScheduler` (debounce, `DestinationChangeThreshold`, `DeferDuringActiveTraversal`, `ForceRepath`); **`0 B GC`** за 500 тиков.
- **`Tests/EditMode/Traversal/NavigationModifierAndShowcaseIsolationTests.cs` (3 теста):**
  - `NavigationModifier2D`: `OverrideArea` меняет `AreaId`, стоимость маршрута A\* и `SourceInputHash` (`IsBakeStale == true`); `IgnoreFromNavigation` исключает коллайдер.
  - `Golden_07_TraversalLinksAndDrops.unity`: 0 диагностик, 4+ линков, CSR-инварианты и 100% совпадение A\* с `DijkstraOracle`.
  - Изоляция `#13`: `Core`, `Unity`, `Editor` не имеют ссылок на `PlatformNavigation2D.Samples`; проверено наличие `Samples~/InteractiveShowcase/Scenes/InteractiveShowcase.unity` и секции `"samples"` в `package.json`.
- **`Tests/PlayMode/NavigationAgent2DPlayModeTests.cs` (6 тестов PlayMode):**
  - Спавн и движение `NavigationAgent2D` + `KinematicSurfaceAdapter2D` **без `Rigidbody2D`** + чистая отписка из `ActiveAgents` при деспавне.
  - Частый ежекадровый `SetDestination` — подтверждён debounce без спама A\*.
  - `Jump` + односторонний `Drop` — успешный проход вперёд (ровно по 1 `TraversalStarted` и `TraversalFinished(..., Completed)`), обратный путь против одностороннего `Drop` -> `Unreachable`.
  - Атомарная отмена посередине прыжка (`CancelTraversal` из `TraversalStarted`) и восстановление после `ReportTraversalFailed()` — 0 двойных завершений, нет «зомби-прыжка», автоматический реплан.
  - `WallCeilingCrawler` в PlayMode — реальное движение с пола (`0°`) по стене (`90°`) на потолок (`180°`).
  - **M3 Benchmark (`10` и `100` агентов):** `0 B GC/frame` за 300 кадров после 120 кадров warmup.
- **`Tests/PlayMode/InteractiveShowcasePlayModeTests.cs` (2 теста PlayMode):**
  - Загрузка `InteractiveShowcase.unity` в PlayMode с `0` ошибок/предупреждений: подтверждены `Player`, `NavigationWorld2D`, валидный `NavigationSurface2D` и все 4 архетипа NPC (`NPC_GroundWalker`, `NPC_AgileJumper`, `NPC_HeavyBrute`, `NPC_WallCeilingCrawler`); за `1.6 s` симуляции все 4 NPC строят валидные пути и активно перемещаются без исключений и `NaN`.
  - Загрузка `Golden_07_TraversalLinksAndDrops.unity` в PlayMode с активными `NavigationLink2D`.

---

## 2. Найденный и закрытый дефект в ходе QA Gate

- **Дефект (найден QA в `NavigationAgent2DPlayModeTests`, исправлен `unity` в `f836cbd`):**
  - В `NavigationAgent2D.StepPathFollowing` (`case StartTraversal`) вызов `CancelTraversal()` / `Stop()` / `ReportTraversalFailed()` внутри подписчика `TraversalStarted` не предотвращал последующий вызов `_movementAdapter.BeginTraversal(...)`, что приводило к «зомби-прыжку» на целевую платформу с уже отменённым токеном.
  - После фикса (`HandleStartTraversal` проверяет `!_isStopped && isActiveAndEnabled && IsExecutionTokenActive(token)`, `CancelTraversal` очищает прерванный путь и останавливает адаптер) регрессионный тест `NavigationAgent2D_CancelMidJumpAndReportFailure_NoDoubleFinishAndRecoversViaReplan` проходит на 100% зелено.

---

## 3. M3 Benchmark Baseline (`0 B GC/frame`)

Полный протокол: [Benchmarks/results/M3_Baseline_2026-12-16.md](../../Benchmarks/results/M3_Baseline_2026-12-16.md) (сценарий [M3_AgentSteadyStateFollowing](../../Benchmarks/scenarios/M3_AgentSteadyStateFollowing.md)).

- **10 агентов (PlayMode, 120 warmup / 300 measured frames):** `p50 = 0.0056 ms/frame`, `p95 = 0.0058 ms/frame`, `p99 = 0.0058 ms/frame`, **`GC = 0 B/frame`**.
- **100 агентов (PlayMode, 120 warmup / 300 measured frames):** `p50 = 0.0571 ms/frame`, `p95 = 0.0578 ms/frame`, `p99 = 0.0629 ms/frame`, **`GC = 0 B/frame`**.
- **Регрессия M0/M2:** `M0 = 0.6508 ms (0 B GC)`, `M2 = 0.0142 ms (0 B GC)` — регрессии нет.

---

## 4. Вердикт Sprint 3 DoD (M3 + `#13` Showcase)

Все критерии вехи **M3** и блока **`#13` Interactive Showcase** подтверждены:
- 94/94 тестов (`83` EditMode + `11` PlayMode) зелёные, `read_console` = `0` ошибок и `0` предупреждений.
- Агент полностью независим от `Rigidbody2D`, отмена в прыжке и восстановление после сбоя работают атомарно без гонок, steady-state path following даёт **`0 B GC/frame`** на 10 и 100 агентах.
- `InteractiveShowcase.unity` запускается чисто, все 4 архетипа NPC функционируют, `PlatformNavigation2D.Samples` строго изолирован и экспортирован в `Samples~/InteractiveShowcase/` с регистрацией в `package.json`.
- Пакет готов к переходу к Спринту 4 (**M4 — Dynamic World**).
