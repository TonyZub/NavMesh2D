# Execution Plan — Issue #43: Sprint 5 M5 Final RC Gate (`0.1.0`)

- **Role:** `qa`
- **Issue:** `#43` (`[S5-P4] M5 Final RC Gate (0.1.0): Бенчмарк 10/100/500/1000 агентов, тесты Scheduler/Window и релизный отчёт`)
- **Specifications:** `docs/adr/ADR-008-path-scheduler-burst-evaluation-and-v01-release.md`, `docs/PlatformNavigation2D_Development_Plan.md` (разд. 2, 10, 13, 14, 16), `docs/architecture/CodingStandards.md`, `docs/qa/BenchmarkMethodology.md`.
- **Dependencies:** `#38` (ADR-008), `#39` (`verify_package.py` CI audit), `#40` (`PathRequestScheduler` & `EstimateMemoryBytes`), `#41` (`NavigationSettings2D`, `Scheduled` mode, `NavigationDebug2D`, `0.1.0`), `#42` (`Navigation2DWindow`, `NavigationWorld2DEditor`, `Editor 0.1.0`).

---

## 1. Test & Benchmark Implementation Scope (Strictly in `qa` Zone)

### 1.1. Version `0.1.0` Identity Verification
- Update `NavMesh2D/Packages/com.platformnavigation2d/Tests/EditMode/PackageAssemblySmokeTests.cs`:
  - Assert `NavigationCoreInfo.PackageVersion == "0.1.0"`, `NavigationUnityInfo.PackageVersion == "0.1.0"`, `NavigationEditorInfo.PackageVersion == "0.1.0"`.
- Update `NavMesh2D/Packages/com.platformnavigation2d/Tests/PlayMode/PackageRuntimeSmokeTests.cs`:
  - Assert `NavigationCoreInfo.PackageVersion == "0.1.0"` and `NavigationUnityInfo.PackageVersion == "0.1.0"`.

### 1.2. EditMode `PathRequestScheduler` & Memory Estimate Tests
- Create `NavMesh2D/Packages/com.platformnavigation2d/Tests/EditMode/Search/PathRequestSchedulerTests.cs`:
  1. `PriorityOrder_HighNormalLow_ExecutesStrictlyByPriorityWithFifoWithinTier`:
     - Enqueues mixed `Low`, `Normal`, `High` tickets with `IPathRequestReceiver` recording completion order -> asserts strict `High` (FIFO) -> `Normal` (FIFO) -> `Low` (FIFO).
  2. `Coalescence_SameRequesterIdUpdatedInPlace_PreservesSingleSlotUpdatesPriorityAndTarget`:
     - Repeated `Enqueue` with same non-zero `requesterId` updates goal/priority in-place, increments `CoalescedCount`, keeps `PendingCount == 1`, returns same ticket, and executes only the latest target.
  3. `Cancellation_ByTicketAndByRequester_PreventsExecutionAndInvalidatesStaleTicket`:
     - Cancels pending ticket via `CancelRequest` and `CancelRequestsForRequester`; asserts `IsPending == false`, `CancelledCount` incremented, receiver never invoked, double-cancel returns `false`.
  4. `BatchBudget_MaxRequestsAndTimeLimit_ProcessesIncrementallyWithoutStarvation`:
     - Enqueues 50 requests, processes in batches of `maxRequests = 12` (`12 + 12 + 12 + 12 + 2`), asserts exact counts, reentrancy-safe `Enqueue` inside `OnScheduledPathCompleted`, and guaranteed minimum 1 request even with tiny `maxMilliseconds`.
  5. `SteadyState_1000Tickets_DeliversAccuratePathsAndAllocatesZeroBytes`:
     - Warms up scheduler & `NavigationPathResult` pool, then runs 1000 enqueue+process cycles (using zero-GC `IPathRequestReceiver`) and asserts `TotalCompletedCount` delta == 1000, every result `Complete`, and **`totalGC == 0 B`**.
  6. `SurfaceGraphMemoryEstimate_MatchesComponentsAndReportsPerSpanNodeEdge`:
     - Verifies `SurfaceGraph.EstimateMemoryBytes() == estimate.TotalBytes`, `TotalBytes > 0`, `BytesPerSpan > 0`, `BytesPerNode > 0`, `BytesPerEdge > 0`, and `DynamicNavigationWorld.EstimateMemoryBytes() >= graph.EstimateMemoryBytes()`.

### 1.3. EditMode `Navigation2DWindow` & `NavigationDebug2D` Smoke Tests
- Create `NavMesh2D/Packages/com.platformnavigation2d/Tests/EditMode/Debug/Navigation2DWindowSmokeTests.cs`:
  - Opens `Navigation2DWindow` via public API/menu method (inspect exact signature from `#42` once `editor` finishes), switches across all 4 tabs, triggers scene validation/refresh summary on a temporary scene surface + world + obstacle without exceptions, verifies `NavigationDebug2D.RefreshTelemetryTextNow()` formats snapshot text cleanly, and closes the window & cleans up objects in `[TearDown]`.

### 1.4. PlayMode `Scheduled` Execution Mode & `M5_Scaling_10_100_500_1000` Benchmarks
- Create `NavMesh2D/Packages/com.platformnavigation2d/Tests/PlayMode/ScheduledPathfindingPlayModeTests.cs`:
  1. `NavigationWorld2D_ScheduledModeWithBudget_SpreadsBurstAcrossFramesWithoutLoss`:
     - Creates `NavigationSettings2D` with `ExecutionMode = PathExecutionMode.Scheduled`, `MaxPathRequestsPerFrame = 8`, `MaxPathBudgetMillisecondsPerFrame = 0f` (count-limited).
     - Spawns `40` `NavigationAgent2D` + `KinematicSurfaceAdapter2D` (`High`/`Normal`/`Low` mix), assigns destinations in a single frame -> asserts `IsPathPending == true` initially, verifies queue drains across multiple frames (`<= 8` per frame), all 40 receive `PathStatus.Complete` with zero dropped requests, and `High`-priority agents receive paths before `Low`-priority agents.
  2. `NavigationAgent2D_StopAndDestroyWhilePending_CancelsScheduledTicketSafely`:
     - Enqueues scheduled paths with budget `1`, immediately calls `Stop()` on one agent and `Destroy()` on another -> verifies `IsPathPending == false`, `CancelledCount >= 2`, zero exceptions on subsequent frames.
  3. `NavigationDebug2D_PlayModeTelemetrySnapshot_ReportsLiveWorldAndSchedulerMetrics`:
     - Attaches `NavigationDebug2D` (`ShowOverlay = false` to avoid headless GUI noise, calls `RefreshTelemetryTextNow()`), verifies `LastSnapshot` matches `ActiveAgents`, `Islands`, `Scheduler.TotalCompletedCount`, `EstimatedMemoryBytes > 0`, and formatted `CachedOverlayText` contains `"0.1.0"`.
- Create `NavMesh2D/Packages/com.platformnavigation2d/Tests/PlayMode/M5ScalingBenchmarkTests.cs` (`[Category("Benchmark")]`):
  1. `Benchmark_M5Scaling_10_100_500_1000Agents_SteadyStateZeroGcAndLinearCpu`:
     - Measures `10`, `100`, `500`, and `1000` simultaneous `NavigationAgent2D` + `KinematicSurfaceAdapter2D` stepping across a baked multi-platform world (`120` warmup frames, `180` measured frames for 500/1000 and `300` for 10/100 — fast yet statistically clean).
     - Logs `[M5_SCALING]` `p50 / p95 / p99` ms/frame and **`totalGC / gcPerFrame`**, with hard assertion **`totalGC == 0 B` (`0 B/frame`)** for every tier (`10`, `100`, `500`, `1000`)!
  2. `Benchmark_M5Burst500Requests_ImmediateVsScheduled32_EliminatesSingleFrameSpikeAndRecordsMemory`:
     - Builds a realistic `240`-node / `478`-edge multi-level graph (`seed=20260005`), records exact `SurfaceGraph.GetMemoryEstimate()` (`TotalBytes`, `BytesPerSpan`, `BytesPerNode`, `BytesPerEdge`).
     - Runs a simultaneous burst of **`500` path requests**:
       - `Immediate`: measures single-frame spike CPU time (`ms`) across all 500 queries in 1 frame.
       - `Scheduled (MaxRequestsPerFrame = 32)`: measures per-frame batch CPU `p50 / p95 / p99 / peakFrameMs` over `ceil(500/32) = 16` frames and verifies `peakScheduledFrameMs < immediateBurstMs` and **`0 B GC`**!

---

## 2. Verification & CI Audit Steps
1. `refresh_unity` (`force`, `compile: request`) -> `read_console` = `0 errors`, `0 warnings`.
2. Full `PlatformNavigation2D.Tests.EditMode` run -> 100% PASS.
3. Full `PlatformNavigation2D.Tests.PlayMode` run -> 100% PASS (including `Golden_01..08`, `InteractiveShowcase.unity`, `M3`, `M5_Scaling_10_100_500_1000`).
4. Verify `SampleScene.unity`, EditMode (`is_playing: false`), `read_console` = `0 errors / 0 warnings`, then `crew release unity`.
5. Run CI package auditor: `python .github/scripts/verify_package.py` -> must exit `0` (`PASSED`) and verify zero warnings/errors.

---

## 3. Release Candidate Documentation & Submission
1. Create `Benchmarks/scenarios/M5_Scaling_10_100_500_1000.md`.
2. Create `Benchmarks/results/M5_Scaling_2026-12-16.md` with exact Unity 6 numbers (`10/100/500/1000` steady-state, `500`-request `Immediate` vs `Scheduled(32)` burst, `EstimateMemoryBytes`, and `M0/M2/M3/M4` regression table).
3. Create `docs/qa/ReleaseCandidate_0.1.0_Report.md` (full RC certification across M0–M5, `Golden_01..08`, `InteractiveShowcase.unity`, `verify_package.py`, API stability, and zero-GC compliance) and update `docs/qa/README.md`.
4. Comment on `#43` via `crew board comment 43`, commit via `crew commit 43`, move `#43` to `In review`, send `[DONE] #43` to `manager`, and resume background `crew wait`.
