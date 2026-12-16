# Sprint 5 / M5.2 (`#41`) — Unity Scheduler Integration, `NavigationSettings2D`, `NavigationDebug2D` & v0.1.0 Plan

**Role:** `unity`  
**Issue:** `#41` — M5.2 Unity: `NavigationSettings2D`, интеграция `PathRequestScheduler`, `NavigationDebug2D` и версия `0.1.0`  
**Spec / ADR:** [ADR-008-path-scheduler-burst-evaluation-and-v01-release.md](../../adr/ADR-008-path-scheduler-burst-evaluation-and-v01-release.md), [CodingStandards.md](../../architecture/CodingStandards.md)  
**Preconditions:** Wait for `core` to complete `#40` (`PathRequestScheduler`, `EstimateMemoryBytes`, `NavigationCoreInfo.PackageVersion = "0.1.0"`) and for `manager` to issue `[TASK] #41`. Do **not** modify `NavMesh2D/` until `#40` finishes so `unity` editor lock remains free.

---

## 1. Pre-Implementation API Audit (On `[TASK] #41`)

Read the exact Core M5 public signatures committed by `core` in `#40`:
- `PlatformNavigation2D.Core.Search`:
  - `PathRequestPriority` (`High = 0`, `Normal = 1`, `Low = 2`)
  - `PathRequestTicket` (`Invalid`, `SlotIndex`, `Generation`, `IsValid`)
  - `IPathRequestReceiver` (`void OnScheduledPathCompleted(PathRequestTicket ticket, NavigationPathResult result)`)
  - `IPathWorldResolver` (`bool TryResolveDynamicWorld(BakeHash128 profileHash, out DynamicNavigationWorld world)`)
  - `PathSchedulerTelemetry` (`PendingCount`, `ProcessedInLastBatch`, `CoalescedCount`, `CancelledCount`, `TotalCompletedCount`, `LastBatchDurationMilliseconds`, `Capacity`)
  - `PathRequestScheduler` (constructor, `Enqueue(...)`, `CancelRequest(...)`, `CancelRequestsForRequester(...)`, `ProcessNextBatch(IPathWorldResolver, int, double)`, `Warmup(int)`, `Telemetry`, `PendingCount`, `Clear()`)
- `PlatformNavigation2D.Core.Graph`:
  - `GraphMemoryEstimate`
  - `SurfaceGraph.EstimateMemoryBytes()` / `DynamicNavigationWorld.EstimateMemoryBytes()`
- `PlatformNavigation2D.Core`:
  - `NavigationCoreInfo.PackageVersion` (`"0.1.0"`)

---

## 2. Workstream Breakdown

### Step 1 — `PathExecutionMode`, `NavigationSettings2D`, and `NavigationWorldTelemetrySnapshot`

**New Files (`Runtime/Unity/World/`):**
1. **`PathExecutionMode.cs`**:
   - `public enum PathExecutionMode : byte { Immediate = 0, Scheduled = 1 }`
2. **`NavigationSettings2D.cs`** (`ScriptableObject`):
   - `[CreateAssetMenu(fileName = "NavigationSettings2D", menuName = "Platform Navigation 2D/Navigation Settings 2D")]`
   - Serialized fields (validated in `OnValidate()`):
     - `PathExecutionMode _executionMode = PathExecutionMode.Immediate;`
     - `int _maxPathRequestsPerFrame = 32;` (`>= 1`)
     - `float _maxPathBudgetMillisecondsPerFrame = 1.5f;` (`>= 0f`, `0` = count-only budget)
     - `int _initialSchedulerCapacity = 128;` (`>= 16`)
     - Dynamic bridge settings (`_bridgeMaxHorizontalGap`, `_bridgeWalkMaxVerticalDelta`, `_bridgeAllowAutoDropBridges`, `_bridgeMaxAutoDropHeight`, `_bridgeNodeReuseEpsilon`, `_bridgeBroadphasePadding`) + `public DynamicBridgeConfig ToBridgeConfig()`
     - `NavigationAreaCatalog2D _defaultAreaCatalog;`
   - Public read-only/get-set properties matching `ADR-008` §3.2.2 with full XML documentation.
3. **`NavigationWorldTelemetrySnapshot.cs`** (`public readonly struct`):
   - Zero-GC snapshot returned by `NavigationWorld2D.CaptureTelemetrySnapshot()`:
     - `PathExecutionMode ExecutionMode`
     - `int ActiveAgentCount`
     - `int SurfaceCount`
     - `int IslandCount`
     - `int ActiveIslandCount`
     - `int DynamicBridgeCount`
     - `int ObstacleCount`
     - `int ActiveObstacleCount`
     - `int CachedProfileWorldCount`
     - `int WorldTopologyVersion`
     - `long EstimatedMemoryBytes`
     - `PathSchedulerTelemetry Scheduler`

---

### Step 2 — `PathRequestScheduler` & Telemetry Integration in `NavigationWorld2D`

**File:** `NavMesh2D/Packages/com.platformnavigation2d/Runtime/Unity/World/NavigationWorld2D.cs`

**Design Details (per `ADR-008` §3.2.3):**
1. Implement `IPathWorldResolver` (`TryResolveDynamicWorld(BakeHash128 profileHash, out DynamicNavigationWorld world)` — zero-GC scan of `_dynamicWorlds`!).
2. Add `[SerializeField] private NavigationSettings2D _settings;` and public properties:
   - `NavigationSettings2D Settings`
   - `PathExecutionMode EffectiveExecutionMode` (falls back to `Immediate` if `_settings == null`)
   - `int EffectiveMaxRequestsPerFrame` (falls back to `32`)
   - `double EffectiveMaxBudgetMilliseconds` (falls back to `1.5`)
   - `PathSchedulerTelemetry SchedulerTelemetry`
   - Fallback `_areaCatalog` to `_settings.DefaultAreaCatalog` when `_areaCatalog == null`.
   - Fallback `BridgeConfig` to `_settings.ToBridgeConfig()` when `_settings != null`.
3. Single shared `PathRequestScheduler _scheduler` initialized lazily/in `Awake` with `_settings != null ? _settings.InitialSchedulerCapacity : 128`, reset cleanly in `OnDisable`/`OnDestroy` (cancels/clears stale entries so disabled domain reload never leaks state).
4. **Thin 3-line `Update()` orchestrator:**
   ```csharp
   private void Update()
   {
       ProcessScheduledPathRequests();
   }
   ```
   - First guard clause inside `ProcessScheduledPathRequests()`: `if (_scheduler == null || _scheduler.PendingCount == 0) return;` — strictly `0 B GC` and negligible overhead on idle frames and in `Immediate` mode!
   - When pending > 0: calls `EnsureDynamicStateFlushedForCurrentFrame()`, then `_scheduler.ProcessNextBatch(this, EffectiveMaxRequestsPerFrame, EffectiveMaxBudgetMilliseconds)`.
5. Public scheduling & telemetry API:
   - `PathRequestTicket EnqueuePathRequest(int requesterId, in PathRequest request, BakeHash128 profileHash, PathRequestPriority priority, NavigationPathResult destinationBuffer, IPathRequestReceiver receiver)`
   - Convenience overload accepting `NavigationAgentType2D` / `NavigationPathBuffer2D` if helpful (without causing `CS0121` overload ambiguity).
   - `bool CancelPathRequest(PathRequestTicket ticket)`
   - `bool CancelPathRequestsForRequester(int requesterId)`
   - `int ProcessScheduledRequestsNow(int maxRequests = -1, double maxMilliseconds = -1.0)` (ensures dynamic flush + runs scheduler batch immediately for deterministic EditMode/PlayMode tests and scripts).
   - `NavigationWorldTelemetrySnapshot CaptureTelemetrySnapshot()` (strictly `0 B GC`: sums active agents, islands, bridges, obstacles, topology version, `DynamicNavigationWorld.EstimateMemoryBytes()`, and `_scheduler.Telemetry`).
6. Update `Warmup(...)` to also call `_scheduler.Warmup(totalNodes + 16)` so first scheduled batch allocates `0 B GC`!

---

### Step 3 — Double-Buffered `Scheduled` Mode & `IsPathPending` in `NavigationAgent2D`

**File:** `NavMesh2D/Packages/com.platformnavigation2d/Runtime/Unity/Components/NavigationAgent2D.cs`

**Design Details (per `ADR-008` §3.2.4):**
1. Implement `IPathRequestReceiver` explicitly (`void IPathRequestReceiver.OnScheduledPathCompleted(PathRequestTicket ticket, NavigationPathResult result)` — zero delegate allocations, strictly `0 B GC`).
2. Add serialized & public members:
   - `[Tooltip("Scheduling priority when NavigationWorld2D runs in PathExecutionMode.Scheduled.")]`
   - `[SerializeField] private PathRequestPriority _pathPriority = PathRequestPriority.Normal;`
   - `public PathRequestPriority PathPriority { get; set; }`
   - `public bool IsPathPending => _pendingTicket.IsValid;`
3. **Preallocated double buffer (`_scheduledPathBuffer`):**
   - Allocate `_scheduledPathBuffer = new NavigationPathBuffer2D()` once in `EnsureInitialized()` (alongside `_currentPath`).
   - In `ExecuteRepath(Vector2 targetDestination)`:
     - If `world.EffectiveExecutionMode == PathExecutionMode.Scheduled`:
       - Ensure profile's `DynamicNavigationWorld` exists in `world` (`world.TryGetDynamicWorld(profile, out _)` or pass `profileHash` after resolving profile).
       - Call `_pendingTicket = world.EnqueuePathRequest(GetInstanceID(), request, profileHash, _pathPriority, _scheduledPathBuffer.CoreResult, this)`!
       - Store `_pendingTargetDestination = targetDestination`, `_pendingWorld = world`, `_pendingProfileHash = profileHash`.
       - Because `_scheduler` coalesces by `requesterId == GetInstanceID()` in `O(1)`, repeated `SetDestination` / `ForceRepath` while waiting updates the slot in place with **`0 B GC`**!
       - Meanwhile the agent keeps following its valid `_currentPath` uninterrupted!
       - Mark `_repathScheduler.NotifyRepathCompleted(targetDestination, succeeded: true)` OR keep scheduler aware so it doesn't spam `EnqueuePathRequest` every single frame while a ticket for the same destination is already pending! (Important detail: when `SetDestination` moves beyond threshold while `_pendingTicket.IsValid`, `RepathScheduler` triggers `ExecuteRepath` which coalesces in `O(1)`; when destination hasn't changed and `_pendingTicket.IsValid`, `ProcessScheduledRepath` should NOT re-enqueue redundantly every frame unless destination/force changed!). Let's verify exact interaction with `RepathScheduler` so idle waiting frames do **0** redundant work and **0 B GC**!
     - If `world.EffectiveExecutionMode == PathExecutionMode.Immediate`:
       - Cancel any stale `_pendingTicket` if mode switched at runtime, and run existing synchronous `TryCalculatePath` path (100% identical to M3/M4).
4. **Atomic completion callback (`OnScheduledPathCompleted`):**
   - Guard: if `!_pendingTicket.IsValid || !ticket.Equals(_pendingTicket) || _isStopped || !isActiveAndEnabled`, ignore safely.
   - Clear `_pendingTicket = PathRequestTicket.Invalid`.
   - Swap or copy `_scheduledPathBuffer` into `_currentPath` (even better: **pointer swap** `(_currentPath, _scheduledPathBuffer) = (_scheduledPathBuffer, _currentPath)` -> `O(1)`, zero element copying, `0 B GC`! Only note: keep `TryGetPath(out NavigationPathBuffer2D path)` valid since callers read `CurrentPath` fresh each frame).
   - Resolve `DynamicNavigationWorld` + topology/bake version, update `_pathFollower.SetPath(_currentPath.CoreResult, dynamicWorld, out cancelled)`, notify adapter if cancelled, call `_repathScheduler.NotifyRepathCompleted(_pendingTargetDestination, _currentPath.HasPath)`, and invoke `PathCalculated?.Invoke(this, _currentPath.Status)`.
5. **Lifecycle cancellation:**
   - Cancel `_pendingTicket` via `CancelPendingPathRequest()` in `Stop()`, `OnDisable()`, `OnDestroy()`, and when `World` or `AgentType` changes.

---

### Step 4 — `NavigationDebug2D` Runtime Overlay Component

**New File:** `NavMesh2D/Packages/com.platformnavigation2d/Runtime/Unity/Components/NavigationDebug2D.cs`

**Design Details (per `ADR-008` §3.2.5):**
- `[DisallowMultipleComponent]`, `[AddComponentMenu("Platform Navigation 2D/Navigation Debug 2D")]`.
- No `Update()` loop!
- Serialized settings:
  - `NavigationWorld2D _world` (falls back to `NavigationWorld2D.Active`)
  - `bool _showOverlay = true`
  - `float _refreshIntervalSeconds = 0.25f` (`>= 0.05f`)
  - `Vector2 _screenOffset = new Vector2(12f, 12f)`
- Reusable `StringBuilder _textBuilder` refreshed only when `Time.unscaledTime >= _nextRefreshTime` while `_showOverlay` is `true`.
- Displays:
  - `Mode` (`Immediate` / `Scheduled`), `TopologyVersion`, `Active Agents`
  - `Islands` (`active/total`), `Bridges`, `Obstacles` (`active/total`)
  - `Scheduler`: `Pending`, `LastBatch`, `Coalesced`, `Cancelled`, `Completed`, `LastBatchMs`
  - `Estimated Graph Memory` (`KB`)
- When `_showOverlay == false`, `OnGUI` returns immediately on line 1 (zero overhead).

---

### Step 5 — Version `"0.1.0"` Identity & `Samples~/` Sync

**Files:**
- `NavMesh2D/Packages/com.platformnavigation2d/Runtime/Unity/NavigationUnityInfo.cs` — verify `PackageVersion == NavigationCoreInfo.PackageVersion` (`"0.1.0"`).
- `NavMesh2D/Assets/Samples/PlatformNavigation2D/NavigationSamplesInfo.cs` — add `public const string PackageVersion = NavigationCoreInfo.PackageVersion;` with XML doc.
- Mirror `NavMesh2D/Assets/Samples/PlatformNavigation2D/` -> `NavMesh2D/Packages/com.platformnavigation2d/Samples~/InteractiveShowcase/` cleanly.

---

## 3. Verification Checklist (Before Submitting `#41`)

1. Static CodingStandards check across all new/modified `.cs` files (`UTF-8` no BOM, `LF`, `<= 120` chars/line, C# 9.0 block `namespace`, XML docs on all public symbols).
2. Unity compilation (`refresh_unity` + `read_console`): `0` errors, `0` warnings.
3. Live verification (`execute_code`):
   - `NavigationSettings2D` creation, validation, and `ToBridgeConfig()`.
   - `NavigationWorld2D` in `PathExecutionMode.Scheduled`: enqueue 50 agents with mixed `High`/`Normal`/`Low` priorities at `MaxPathRequestsPerFrame = 8`, verify incremental batch draining, `IsPathPending` lifecycle, `SetDestination` coalescing (`CoalescedCount > 0`), `Stop()` cancellation (`CancelledCount > 0`), `CaptureTelemetrySnapshot()`, and **`0 B GC/frame`** in both `Immediate` and `Scheduled` modes!
   - `NavigationUnityInfo.PackageVersion == "0.1.0"` and `NavigationSamplesInfo.PackageVersion == "0.1.0"`.
4. Full EditMode + PlayMode test suite (`run_tests`): 100% green (`0` failures).
5. Editor handover: return to `SampleScene.unity`, `0` console errors/warnings, `crew board comment 41`, `crew commit 41`, `crew release unity`, `crew board move 41 "In review"`, `[DONE] #41` to `manager` + `[FYI]` to `editor` (`#42`) & `qa` (`#43`).
