# Sprint 4 / M4.3 (`#34`) — Unity Dynamic World Integration Plan

**Role:** `unity`  
**Issue:** `#34` — M4.3: Unity runtime (`NavigationObstacle2D`, `DynamicIsland` in `NavigationSurface2D`, batched `FlushDynamicUpdates`, selective agent replan, `Golden_08`, Showcase door & moving platform)  
**Spec / ADR:** [ADR-007-dynamic-world-islands-obstacles-and-invalidation.md](../../adr/ADR-007-dynamic-world-islands-obstacles-and-invalidation.md), [CodingStandards.md](../../architecture/CodingStandards.md)  
**Preconditions:** Wait for `core` to complete `#32` and `#33` and for `manager` to issue `[TASK] #34`. Do **not** touch `NavMesh2D/` before receiving `[TASK] #34` so the `unity` editor lock remains free for `core`.

---

## 1. Pre-Implementation API Audit (Immediately on `[TASK] #34`)

Before editing any file in `Runtime/Unity/`, read the exact Core M4 public signatures implemented by `core` in `#32` and `#33`:
- `PlatformNavigation2D.Core.Graph`:
  - `SurfaceMobility`
  - `IslandTransform2D` (factories, `ApproximatelyEquals`, `LocalToWorldPoint`, `LocalToWorldDirection`)
  - `NavigationIsland` (`IslandId`, `SourceId`, `LocalGraph`, `Transform`, `IsActive`, `WorldBounds`)
  - `DynamicBridgeConfig`, `DynamicBridgeEdge`
  - `ObstacleBlocker2D`
  - `WorldChangeFlags`, `WorldChangeRecord`, `WorldChangeSet`
  - `DynamicNavigationWorld` (`AddIsland`/`RegisterIsland`, `UpdateIslandTransform`, `SetIslandActive`, `RebuildIsland`, `RemoveIsland`, `RegisterObstacle`/`UpdateObstacle`/`SetObstacleBlocking`/`RemoveObstacle`, `SetLinkEnabled`, `FlushPendingUpdates`, `TryFindNearestSurfacePoint`, `WorldTopologyVersion`, `TotalNodeCount`, `IIslandTransformProvider`)
- `PlatformNavigation2D.Core.Serialization`:
  - `BakedSurfaceHeader` (`IsLocalSpace` / `_isLocalSpace`)
  - `BakedSurfaceData.CreateFromLists(...)` (local-space overload/parameter)
  - `BakeHashCalculator.ComputeSourceInputHashFromLists(...)` (`isLocalSpace` parameter)
- `PlatformNavigation2D.Core.Search` & `PlatformNavigation2D.Core.Traversal`:
  - `SurfacePathfinder.FindPath(DynamicNavigationWorld, in PathRequest, PathQueryContext, NavigationPathResult)`
  - `PathWaypoint` (`IslandId`, `LocalPosition`, `LocalNormal`)
  - `TraversalSegment` (`StartIslandId`, `EndIslandId`, `StartLocalPosition`, `EndLocalPosition`, ...)
  - `IIslandTransformProvider`
  - `SurfacePathFollower.Tick(Vector2, float, IIslandTransformProvider)`
  - `SurfacePathFollower.IsRemainingPathAffected(DynamicNavigationWorld, int, PathStatus, Vector2)`

Verify C# 9.0 constraints (classic block-scoped `namespace`, no `CS0618` obsolete Unity APIs, no `ReadOnlySpan<T>` vs `IReadOnlyList<T>` same-arity overload ambiguity, max 120 chars/line, UTF-8 without BOM, LF).

---

## 2. Workstream Breakdown

### Step 1 — Local-Space Extraction & `DynamicIsland` in `Collider2DSourceAdapter`, `NavigationBakeAsset2D`, `NavigationLink2D`, and `NavigationSurface2D`

**Files:**
- `NavMesh2D/Packages/com.platformnavigation2d/Runtime/Unity/Adapters/Collider2DSourceAdapter.cs`
- `NavMesh2D/Packages/com.platformnavigation2d/Runtime/Unity/World/NavigationBakeAsset2D.cs`
- `NavMesh2D/Packages/com.platformnavigation2d/Runtime/Unity/Components/NavigationLink2D.cs`
- `NavMesh2D/Packages/com.platformnavigation2d/Runtime/Unity/Components/NavigationSurface2D.cs`

**Design Details:**
1. **`Collider2DSourceAdapter`:**
   - Support an optional `bool extractInLocalSpace = false` (or `Matrix4x4? targetWorldToLocal`) path in `ExtractFromHierarchy`, `ComputeSourceInputHashFromHierarchy`, and `ExtractForBakeFromHierarchy` (preserving all existing M1–M3 signatures unchanged for 100% backwards compatibility).
   - When `extractInLocalSpace == true`:
     - Compute `Matrix4x4 spaceMatrix = root.worldToLocalMatrix` once.
     - For every collected collider (`BoxCollider2D`, `PolygonCollider2D`, `EdgeCollider2D`, `CompositeCollider2D`), pass `spaceMatrix * collider.transform.localToWorldMatrix` as `localToWorld` into `RawBoxSource2D` / `RawContourSource2D` / `RawEdgeSource2D`.
     - Pass `isLocalSpace: true` to `BakeHashCalculator.ComputeSourceInputHashFromLists(...)` so moving or rotating the `DynamicIsland` root `Transform` (or instantiating the same prefab at another position) produces the **exact same `SourceInputHash`** and **never marks the local `NavigationBakeAsset2D` stale**.
   - **Gravity invariant for local bake:** Use canonical `EffectiveGravityDirection` (unrotated world gravity) during local-space bake, matching `ADR-007` §3.1.3 (`|RotationRadians| <= 1°` assumes local gravity equals world gravity; runtime rotation computes `G_local = Transform.WorldToLocalDirection(G_world)`).
2. **`NavigationLink2D`:**
   - Add `ToRawLink(in Matrix4x4 worldToLocal)` (keeping parameterless `ToRawLink()` for world space) that transforms `WorldStart` and `WorldEnd` via `worldToLocal.MultiplyPoint3x4(...)` when collected by a `DynamicIsland` surface.
3. **`NavigationBakeAsset2D`:**
   - Expose `public bool IsLocalSpace => _data != null && _data.Header.IsLocalSpace;` (matching exact Core header property).
4. **`NavigationSurface2D`:**
   - Add serialized fields (per `ADR-007` §3.5.1):
     - `[SerializeField] private SurfaceMobility _mobility = SurfaceMobility.Static;`
     - `[Min(0f)] [SerializeField] private float _transformChangeThreshold = IslandTransform2D.DefaultPositionEpsilon;` (`0.01f`)
     - `[Min(0f)] [SerializeField] private float _rotationChangeThresholdDegrees = 0.5f;`
   - Add public properties: `Mobility`, `TransformChangeThreshold`, `RotationChangeThresholdDegrees`, `IsDynamicIsland => _mobility == SurfaceMobility.DynamicIsland`.
   - Add `public IslandTransform2D GetCurrentIslandTransform()` (`Identity` for `Static`; `IslandTransform2D.FromMatrix4x4(transform.localToWorldMatrix)` or position+Z-angle for `DynamicIsland`).
   - Add `public void RequestLocalRebuild()` — notifies `NavigationWorld2D.NotifySurfaceLocalRebuildRequested(this)` to rebuild **only this island's local graph** without rebuilding the static world or other islands.
   - Update `CollectRawLinks`, `ExtractSpans`, `ComputeCurrentSourceHash`, and `BuildBakedData` to operate in local space whenever `_mobility == SurfaceMobility.DynamicIsland` and pass `isLocalSpace: true` to `BakedSurfaceData.CreateFromLists(...)`.
   - Keep **zero `Update()`** on `NavigationSurface2D`. Notify `NavigationWorld2D` in `OnEnable`, `OnDisable`, and `OnDestroy`.
   - Sanitize thresholds in `OnValidate()`.

---

### Step 2 — New `NavigationObstacle2D` Component

**New File:**
- `NavMesh2D/Packages/com.platformnavigation2d/Runtime/Unity/Components/NavigationObstacle2D.cs`

**Design Details (per `ADR-007` §3.3 & §3.5.2):**
- `[DisallowMultipleComponent]`, `[AddComponentMenu("Platform Navigation 2D/Navigation Obstacle 2D")]`.
- Static registry `ActiveObstacles` (`IReadOnlyList<NavigationObstacle2D>`) with `[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]` reset for disabled Domain Reload and `editor` gizmos (`#35`).
- Serialized fields:
  - `[SerializeField] private bool _useAttachedColliderBounds = true;`
  - `[SerializeField] private Vector2 _size = new Vector2(1f, 2f);`
  - `[SerializeField] private Vector2 _offset = Vector2.zero;`
  - `[SerializeField] private bool _isBlocking = true;`
  - `[SerializeField] private int _affectedAreaMask = AgentProfile.AllAreasMask;`
  - `[SerializeField] private bool _expandByAgentRadius = true;`
- Public properties with clean validation and change notifications:
  - `UseAttachedColliderBounds`, `Size`, `Offset`, `AffectedAreaMask`, `ExpandByAgentRadius`.
  - `IsBlocking` setter: early-outs if unchanged; sets `_isBlocking = value` and calls `NavigationWorld2D.NotifyObstacleBlockingChanged(this)` — strictly **`0 B GC`**, no immediate graph rebuild.
  - `MarkGeometryDirty()` for runtime resizing/offset edits.
- **Unity `Collider2D` disabled-bounds pitfall:**
  - When `_useAttachedColliderBounds == true`:
    - Cache attached `Collider2D` (`TryGetComponent`) once in `Awake`/`OnEnable`/`OnValidate`.
    - If it is a `BoxCollider2D`, derive exact oriented 2D OBB (`center`, `halfExtents`, `rotationRadians`) from `box.offset`, `box.size`, and `transform.localToWorldMatrix` (this works reliably even when the `BoxCollider2D` is disabled while a door is open!).
    - For other `Collider2D` types, use `collider.bounds` when `collider.enabled && gameObject.activeInHierarchy`, falling back to cached last valid extents or `_size`/`_offset` when the collider is disabled.
- Zero `Update()` loop on `NavigationObstacle2D`. Lifecycle hooks `OnEnable`, `OnDisable`, `OnDestroy` notify `NavigationWorld2D`.
- Public pure helper `GetWorldObstacleBox(out Vector2 center, out Vector2 halfExtents, out float rotationRadians)` so both `NavigationWorld2D` and `editor` (`#35` gizmos/inspector) share one exact OBB calculation.

---

### Step 3 — Batched Dynamic World Orchestration in `NavigationWorld2D`

**Files:**
- `NavMesh2D/Packages/com.platformnavigation2d/Runtime/Unity/World/NavigationWorld2D.cs`
- `NavMesh2D/Packages/com.platformnavigation2d/Runtime/Unity/World/NavigationPathBuffer2D.cs` (if helper needed for dynamic island awareness)

**Design Details (per `ADR-007` §3.4 & §3.5.3):**
1. **Registries & Serialization:**
   - Static registries: `ActiveWorlds`, `SceneSurfaces`, `SceneObstacles` — all cleared in `[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]`.
   - Serialized fields:
     - Optional explicit `_obstacles` (`NavigationObstacle2D[]`) + `_autoCollectActiveObstacles = true`.
     - Serialized dynamic bridge docking settings (`_bridgeMaxHorizontalGap = 0.55f`, `_bridgeWalkMaxVerticalDelta = 0.12f`, `_bridgeAllowAutoDrop = false`, `_bridgeMaxAutoDropHeight = 3.0f`) mapped to `DynamicBridgeConfig`.
   - Public registration API: `RegisterObstacle`, `UnregisterObstacle`, `RegisteredObstacles`, `SetObstacles`.
2. **Per-Profile `DynamicNavigationWorld` Management:**
   - Replace/extend single-surface query path with a cached `DynamicWorldEntry` per active `ProfileHash`:
     - Holds `BakeHash128 ProfileHash`, `AgentProfile Profile`, `DynamicNavigationWorld World`, plus reusable per-island and per-obstacle binding lists (`List<IslandBinding>`, `List<ObstacleBinding>`).
   - **Shared `LocalGraph` across `DynamicIsland` prefab instances:**
     - Maintain a lightweight shared-graph cache keyed by `(NavigationBakeAsset2D, Revision, ProfileHash)` so multiple `DynamicIsland` instances referencing the same `NavigationBakeAsset2D` share a single immutable `SurfaceGraph LocalGraph` (zero duplicate deserialization!), while each `NavigationIsland` instance owns its own per-instance `_edgeBlockCounts`/`_subspanBlockCounts`/`_subspanRotationValid` in Core!
   - **Static & Dynamic surface registration:**
     - Synchronize every active `NavigationSurface2D` (`Static` and `DynamicIsland`) into each `DynamicNavigationWorld`.
     - Preserve `TryGetGraph(...)` and `TryGetGraphTopologyVersion(...)` compatibility for existing M2/M3 callers and editor tools, and add:
       - `TryGetDynamicWorld(NavigationAgentType2D agentType, out DynamicNavigationWorld dynamicWorld)`
       - `TryGetDynamicWorld(in AgentProfile profile, out DynamicNavigationWorld dynamicWorld)`
       - `TryGetWorldTopologyVersion(NavigationAgentType2D agentType, out int topologyVersion, out int bakeRevision)`
       - `TryGetWorldTopologyVersion(in AgentProfile profile, out int topologyVersion, out int bakeRevision)`
3. **Batched `FlushDynamicUpdates()` & Lazy 1/Frame Gate:**
   - **No `Update()` method on `NavigationWorld2D`!**
   - `public bool FlushDynamicUpdates()`:
     - Polls all registered `DynamicIsland` surfaces via `transform.hasChanged` (clearing `transform.hasChanged = false`) and compares against last synced `IslandTransform2D` with `surface.TransformChangeThreshold` and `surface.RotationChangeThresholdDegrees * Mathf.Deg2Rad`.
     - Polls all registered `NavigationObstacle2D` components:
       - Fast path: if only `IsBlocking` changed and `!obstacle.transform.hasChanged` and `!geometryDirty`, calls `dynamicWorld.SetObstacleBlocking(obstacleId, isBlocking)` — **strictly `0 B GC`**!
       - Geometry/transform path: if `transform.hasChanged` or `geometryDirty`, recomputes OBB via `GetWorldObstacleBox(...)` and updates `ObstacleBlocker2D` in each `DynamicNavigationWorld`.
     - Processes any pending `RequestLocalRebuild()` flags by rebuilding only that surface's local `SurfaceGraph` and calling `dynamicWorld.RebuildIsland(islandId, newLocalGraph)`.
     - Processes newly enabled/disabled surfaces and obstacles (`SetIslandActive`, `SetObstacleBlocking` / removal).
     - Calls `dynamicWorld.FlushPendingUpdates()` on each active `DynamicWorldEntry`.
     - Records `_lastFlushedFrame = Time.frameCount`.
     - Returns `true` if any world topology version incremented.
   - `public bool EnsureDynamicStateFlushedForCurrentFrame()`:
     - In PlayMode, if `_hasFlushedAtLeastOnce && _lastFlushedFrame == Time.frameCount`, returns `false` immediately in `O(1)` with `0 B GC`.
     - Otherwise delegates to `FlushDynamicUpdates()`.
   - **Explicit `FlushDynamicUpdates()`** always executes immediately (even within the same frame), enabling deterministic unit/PlayMode tests and immediate script-driven queries after toggling a door or moving a platform.
4. **Zero-GC Queries & Warmup:**
   - `TryCalculatePathInternal`: calls `EnsureDynamicStateFlushedForCurrentFrame()`, resolves `DynamicNavigationWorld`, ensures `_queryContext` capacity, and executes `_pathfinder.FindPath(dynamicWorld, request, _queryContext, resultBuffer.CoreResult)`.
   - `TrySamplePositionInternal`: calls `EnsureDynamicStateFlushedForCurrentFrame()`, queries `dynamicWorld.TryFindNearestSurfacePoint(...)`, and maps `IslandId` back to its owning `NavigationSurface2D` for `SurfaceSample2D`.
   - `SetLinkEnabled` / `SetLinkEnabledBySourceId`: routes through `DynamicNavigationWorld` (recording `LinkToggled` in `WorldChangeSet` so selective invalidation catches link toggles too!).
   - `Warmup`: resolves `DynamicNavigationWorld`, runs initial `FlushDynamicUpdates()`, and pre-sizes `_queryContext.EnsureCapacity(dynamicWorld.TotalNodeCount + 2)` + internal scratch buffers so steady-state idle frames, door toggles, and A\* queries allocate **`0 B GC`**.

---

### Step 4 — Selective Invalidation & Moving-Island Following in `NavigationAgent2D`

**File:**
- `NavMesh2D/Packages/com.platformnavigation2d/Runtime/Unity/Components/NavigationAgent2D.cs`

**Design Details (per `ADR-007` §3.4.2, §3.4.3, §3.5.4):**
1. **Selective `CheckGraphInvalidation()`:**
   - Always call `world.EnsureDynamicStateFlushedForCurrentFrame()` before reading topology version (max 1 flush/frame across all agents in the scene, `0 B GC` on idle frames).
   - Resolve `DynamicNavigationWorld` and `worldTopologyVersion` + combined bake revision.
   - Fast path: if `worldTopologyVersion == _trackedTopologyVersion && bakeRevision == _trackedBakeRevision`, return immediately (`O(1)`, `0 B GC`).
   - When version changed:
     - Determine whether agent cares: either `_currentPath.HasPath` is `true`, **or** the agent has a requested destination with `_currentPath.Status == PathStatus.Unreachable || _currentPath.Status == PathStatus.Partial` (so a previously blocked agent wakes up when a door opens or a platform docks!).
     - Call `bool affected = _pathFollower.IsRemainingPathAffected(dynamicWorld, _trackedTopologyVersion, _currentPath.Status, _repathScheduler.RequestedDestination)` (strictly `0 B GC`).
     - If `bakeRevision != _trackedBakeRevision`, treat as affected.
     - Always advance `_trackedTopologyVersion = worldTopologyVersion` and `_trackedBakeRevision = bakeRevision`.
     - **Only if `affected` is `true`**:
       - Invoke `PathInvalidated?.Invoke(this)`.
       - If `_repathScheduler.HasDestination`, call `_repathScheduler.ForceRepath()`.
2. **Moving-Island Following in `StepPathFollowing(float deltaTime)`:**
   - Resolve `DynamicNavigationWorld` (`IIslandTransformProvider`, zero-GC lookup) and invoke `_pathFollower.Tick(actorPosition, deltaTime, dynamicWorld)`.
   - When an island underneath an agent deactivates mid-traversal/mid-walk and `SurfacePathFollower` emits `RequestReplan` (or `CancelTraversal` if active):
     - Cleanly notify `_movementAdapter` + `TraversalFinished` (if a traversal was cancelled) and schedule immediate replan via `_repathScheduler.ForceRepath()` without throwing or getting stuck.
3. **Cache `AgentProfile` lookup:**
   - Avoid repeated allocations or redundant hash recomputation in `Update()` when `AgentType` and `AreaMask` haven't changed (strictly `0 B GC/frame`).

---

### Step 5 — Golden Scene `Golden_08_DynamicPlatformsAndDoors.unity`

**New Assets:**
- `NavMesh2D/Assets/Scenes/Golden/Golden_08_DynamicPlatformsAndDoors.unity`
- `NavMesh2D/Assets/Scenes/Golden/Golden_08_StaticBakeAsset.asset`
- `NavMesh2D/Assets/Scenes/Golden/Golden_08_MovingPlatformBakeAsset.asset`
- `NavMesh2D/Assets/Scenes/Golden/Golden_08_BridgeBakeAsset.asset`

**Scene Layout (deterministic, clean, self-verifying):**
1. **`NavigationWorld2D`** with `DefaultAreaCatalog.asset` and auto-collection of surfaces & obstacles.
2. **Static Main Geometry (`SurfaceMobility.Static`, baked into `Golden_08_StaticBakeAsset.asset`):**
   - Left shore (`x = -12..-3, y = 0`) and right shore (`x = 3..12, y = 0`) separated by a `6u` chasm.
   - Lower corridor on the right shore (`x = 3..12, y = 0`) + upper bypass ledge (`x = 3..12, y = 2.6`) reachable via steps/jump links so closing the door at `x = 7.5, y = 0` forces a clean bypass route instead of dead-ending.
   - Isolated distant platform (`x = -26..-18, y = 0`) for testing **selective invalidation** (changes to door/platform on the main arena must NOT invalidate agents patrolling the distant platform).
3. **Moving Platform (`SurfaceMobility.DynamicIsland`, baked in local space into `Golden_08_MovingPlatformBakeAsset.asset`):**
   - Width `5.4u` (docking gap `<= 0.35u` at left shore `x = -0.3` and right shore `x = +0.3`, well within `DefaultMaxHorizontalGap = 0.55f`).
   - Second `DynamicIsland` instance (`SecondaryPlatform_SharedAsset`) referencing the **exact same `Golden_08_MovingPlatformBakeAsset.asset`** at another position to prove zero-stale asset sharing across prefab/scene instances!
4. **Door/Gate (`NavigationObstacle2D`):**
   - Placed at `(7.5, 1.0)` directly across the middle of the long lower right-shore `WalkableSubspan`, with `BoxCollider2D`, `_useAttachedColliderBounds = true`, `_isBlocking = true`, `_expandByAgentRadius = true`.
5. **Deactivatable Bridge (`SurfaceMobility.DynamicIsland`, local bake in `Golden_08_BridgeBakeAsset.asset`):**
   - Spanning a secondary gap (`x = 12.2..16.8, y = 0`) to right outpost (`x = 17..22, y = 0`), allowing instant `SetActive(false)` testing while an agent is crossing it.
6. All 4 canonical `NavigationAgentType2D` presets (`GroundWalker`, `HighJumper`, `WallClimber`, `SmallCrawler`) baked into every bake asset.

---

### Step 6 — Interactive Showcase M4 Upgrade + `Samples~/` Sync

**New Sample Scripts (in `NavMesh2D/Assets/Samples/PlatformNavigation2D/Scripts/World/`):**
1. `SampleMovingPlatform2D.cs`:
   - Smoothly shuttles a `DynamicIsland` platform between `_pointA` and `_pointB` with configurable `_moveSpeed` and `_dockDwellSeconds` (`0 B GC` in `Update`).
   - Exposes `IsDocked`, `DockLabel` (`"Left Dock"` / `"Moving"` / `"Right Dock"`), and `MoveToDock(bool dockA)` for deterministic testing.
2. `SampleDoorController2D.cs`:
   - Wraps `NavigationObstacle2D` + optional visual `SpriteRenderer` + optional `Collider2D`.
   - `ToggleDoor()` / `SetClosed(bool closed)` flips `NavigationObstacle2D.IsBlocking`, updates door tint/visual height, and toggles physical collider cleanly (`0 B GC`).

**Updated Sample Scripts:**
1. `SamplePlayerController2D.cs`:
   - Add `[SerializeField] private SampleDoorController2D _doorController;`.
   - Bind **`F`** key (`Keyboard.current.fKey.wasPressedThisFrame` / `Input.GetKeyDown(KeyCode.F)`) to `ToggleDoor()`.
2. `SampleShowcaseHud.cs`:
   - Update controls line: `"Move: A/D | Jump: Space | Link: E | Door: F | AI: Tab | Paths: V"`.
   - Add interactive `"Door: CLOSED"` / `"Door: OPEN"` button calling `_player.ToggleDoor()`.
   - Display moving platform dock status (`"Platform: Left Dock / Moving / Right Dock"`).
3. `SampleRuntimePathVisualizer2D.cs`:
   - Resolve `NavigationWorld2D.Active` `IIslandTransformProvider` (zero-GC) so path waypoints belonging to a moving `DynamicIsland` (`IslandId > 0`) render smoothly in live world coordinates as the platform moves!

**Updated Scene & Assets (`Assets/Samples/PlatformNavigation2D/`):**
- Add the interactive `DoorGate` (`SampleDoorController2D` + `NavigationObstacle2D`) on a main showcase corridor that has an alternate upper route.
- Add the `MovingPlatform` (`SurfaceMobility.DynamicIsland` + `SampleMovingPlatform2D` + self-contained `Showcase_MovingPlatformBakeAsset.asset` inside `Assets/Samples/PlatformNavigation2D/Data/`).
- Re-bake `Showcase_BakeAsset.asset` if static layout adjusted; verify zero external asset references outside `Assets/Samples/PlatformNavigation2D/`.
- Mirror updated `Assets/Samples/PlatformNavigation2D/` cleanly to `NavMesh2D/Packages/com.platformnavigation2d/Samples~/InteractiveShowcase/` (preserving `.meta` GUIDs and zero extraneous files).

---

## 3. Verification Checklist (Before Submitting `#34`)

1. **Static Code Quality Check:**
   - Every new/modified `.cs` file: 3-line license header, XML docs on all public symbols, classic block `namespace`, `UTF-8` (no BOM), `LF`, `max_line_len <= 120`, zero `CS0618` / compiler warnings.
2. **Unity Compilation (`refresh_unity` + `read_console`):**
   - `0` errors, `0` warnings across all assemblies (`Core`, `Unity`, `Editor`, `Samples`, `Tests`).
3. **Live Verification via `execute_code` in Unity:**
   - `Golden_08_DynamicPlatformsAndDoors.unity`:
     - Verify local bake `IsLocalSpace == true` and `IsBakeStale == false` even after moving/rotating the `DynamicIsland` instance and on the second shared-asset instance.
     - Verify moving platform docking bridges left/right shore (`Complete` when docked, `Unreachable` when undocked).
     - Verify closing/opening `NavigationObstacle2D` forces bypass route vs direct corridor, and mid-subspan blocking prevents tunneling through closed door.
     - Verify deactivating bridge island underneath an agent triggers replan cleanly without exceptions.
     - Verify distant isolated agent receives `0` `PathInvalidated` events when door toggles or platform moves.
     - Verify `0 B GC` after warmup on idle `FlushDynamicUpdates()`, door toggle `IsBlocking` flip, and agent `ManualTick`.
   - `InteractiveShowcase.unity`:
     - Verify `NavigationWorld2D`, `SampleDoorController2D` (`F`), `SampleMovingPlatform2D` (`DynamicIsland`), `SampleShowcaseHud`, and all 4 NPC archetypes build valid paths and react live to door toggle & platform docking.
     - Verify `Samples~/InteractiveShowcase/` matches `Assets/Samples/PlatformNavigation2D/` with zero broken GUIDs.
4. **Full Test Suite (`run_tests`):**
   - All existing EditMode & PlayMode tests (including new `#32`/`#33` Core tests) pass 100%.
5. **Editor Handover:**
   - Exit PlayMode, return to saved `SampleScene.unity`, confirm `read_console` has 0 errors/warnings, commit via `crew commit 34 "..." --only ...`, post report via `crew board comment 34`, release lock (`crew release unity`), move `#34` to `In review`, send `[DONE] #34` to `manager` and `[FYI]` to `editor` (`#35`) & `qa` (`#37`).
