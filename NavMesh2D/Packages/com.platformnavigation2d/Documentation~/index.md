# Platform Navigation 2D — Package Documentation

**Package:** `com.platformnavigation2d` (`0.1.0`)  
**Unity Baseline:** Unity 6 (`6000.3.10f1`, `"unity": "6000.3"`)  
**C# Language Level:** C# 9.0 (`-langversion:9.0`)  
**Required Built-in Module:** `com.unity.modules.physics2d` (zero third-party runtime dependencies)

---

## 1. Architecture Overview

**Platform Navigation 2D** compiles Unity 2D colliders into a deterministic, per-profile **Directed Surface Graph** separated into clean assemblies:

| Assembly | Purpose |
|---|---|
| `PlatformNavigation2D.Core` | Pure C# geometry extraction, contour normalization, `AgentProfile`, clearance subdivision (`WalkableSubspan`), CSR `SurfaceGraph` (`EstimateMemoryBytes()`), `UniformGrid2D`, dynamic islands (`NavigationIsland`, `IslandTransform2D`, `DynamicBridgeBuilder`, `ObstacleBlocker2D`, `DynamicNavigationWorld`), zero-GC multi-island A* (`SurfacePathfinder`), budgeted `PathRequestScheduler`, `TraversalStateMachine`, `SurfacePathFollower`, `RepathScheduler`, and `Core.Serialization`. Zero `MonoBehaviour`/`Collider2D`/`Rigidbody2D`/`UnityEditor` dependencies. |
| `PlatformNavigation2D.Unity` | Unity runtime components (`NavigationSurface2D`, `NavigationModifier2D`, `NavigationLink2D`, `NavigationObstacle2D`, `NavigationAgent2D`, `NavigationDebug2D`, `NavigationWorld2D`), ScriptableObjects (`NavigationBakeAsset2D`, `NavigationAgentType2D`, `NavigationAreaCatalog2D`, `NavigationSettings2D`), `Collider2DSourceAdapter`, `IMovementAdapter2D`, and `KinematicSurfaceAdapter2D`. |
| `PlatformNavigation2D.Editor` | Editor-only (`includePlatforms: ["Editor"]`) `Navigation2DWindow` (`Window → AI → Navigation 2D`), Custom Inspectors, Bake utilities (including Prefab Mode for `DynamicIsland`), and zero-GC Scene View Gizmos (`SurfaceDebugOverlay`). |
| `PlatformNavigation2D.Samples` | Optional isolated demo package (`Samples~/InteractiveShowcase`) using strictly the public API of the library. |

---

## 2. Quick Start (`Surface -> Bake -> World -> Links -> Agent -> Adapter`)

### Step 1 — Set up `NavigationSurface2D`
1. Create a root `GameObject` holding your level's 2D colliders (`BoxCollider2D`, `PolygonCollider2D` including holes, `EdgeCollider2D`, `CompositeCollider2D` / `TilemapCollider2D` with `CompositeOperation = Merge`, and optional `PlatformEffector2D` one-way platforms).
2. Add **`NavigationSurface2D`** (`Add Component → Platform Navigation 2D → Navigation Surface 2D`).
3. Configure `Included Layers`, `Area Id` (`0..31`), and optionally attach **`NavigationModifier2D`** to individual colliders or sub-trees to override their `Area Id` (e.g., expensive hazard/mud zones) or exclude them from navigation.

### Step 2 — Create Agent Profiles & Bake
1. Create one or more **`NavigationAgentType2D`** assets (`Create → Platform Navigation 2D → Agent Type 2D`):
   - Set physical dimensions (`Radius`, `Height`), `MaxGroundSlopeDegrees` (`0..89°`), `OrientationMode` (`GroundOnly`, `GroundAndWalls`, `FullSurfaceWrap`, `Custom`), `AttachmentMode`, `MaxStepHeight`, and `TraversalCapabilityMask` (`Jump`, `Drop`, `Climb`, `Teleport`, etc.).
   - Surface inclination is measured in `[0°, 180°]` relative to `-normalize(gravity)`: `0°` = flat floor, `90°` = vertical wall, `180°` = inverted ceiling.
2. Assign your `NavigationAgentType2D` assets to **`NavigationSurface2D → Agent Types`**.
3. Click **Bake** in `NavigationSurface2DEditor` or batch-bake the entire scene from **`Window → AI → Navigation 2D`** to create or update **`NavigationBakeAsset2D`**.
   - Automatic **Stale Bake** detection (`IsBakeStale`) flags changes to colliders, modifiers, links, or agent profiles via a deterministic 128-bit `BakeHash128`.

### Step 3 — Add Off-Mesh Links (`NavigationLink2D`)
1. Add **`NavigationLink2D`** to connect gaps, drops, ladders, or portals.
2. Choose `TraversalKind` (`Jump`, `Drop`, `Climb`, `Ladder`, `RidePlatform`, `Teleport`, `Custom`), `IsBidirectional` (`OneWay` vs `Bidirectional`), optional agent dimension limits, and required `TraversalCapabilities`.
3. Drag the **Start** and **End** anchors in Scene View using interactive `Handles` (with live surface-snap preview and `Undo`), then click **Bake**.
4. Toggle `link.LinkEnabled = false / true` at runtime in $O(1)$ without rebaking geometry. Active agents whose routes depend on the toggled topology receive `PathInvalidated` and automatically replan.

### Step 4 — Configure `NavigationWorld2D` & `NavigationSettings2D`
1. Add **`NavigationWorld2D`** to your scene and optionally assign a **`NavigationAreaCatalog2D`** (names & default cost multipliers for areas `0..31`) and **`NavigationSettings2D`** (`Create → Platform Navigation 2D → Navigation Settings 2D`).
2. `NavigationWorld2D` collects active `NavigationSurface2D` (`Static` and `DynamicIsland`) and `NavigationObstacle2D` components, caches per-profile `DynamicNavigationWorld` instances, pools `PathQueryContext` buffers for **0 B GC/query**, and exposes:
   - `TrySamplePosition(Vector2 worldPosition, NavigationAgentType2D agentType, float maxDistance, out SurfaceSample2D hit)`
   - `TryCalculatePath(Vector2 start, Vector2 destination, NavigationAgentType2D agentType, NavigationPathBuffer2D resultBuffer, bool allowPartialPath = false, float maxProjectionDistance = 5f)`
   - `EnqueuePathRequest(...)` / `CancelPathRequest(PathRequestTicket)` / `ProcessScheduledRequestsNow(...)`
   - `FlushDynamicUpdates()` and `CaptureTelemetrySnapshot()`

### Step 5 — Drive Agents with `NavigationAgent2D` & `IMovementAdapter2D`
1. Add **`NavigationAgent2D`** to your character `GameObject` and assign its `NavigationAgentType2D`.
2. Add **`KinematicSurfaceAdapter2D`** (moves `Transform` directly with zero `Rigidbody2D` requirement, supporting floors, walls, ceilings, steps, parabolic jumps, drops, and teleports) **or** attach your own custom component implementing **`IMovementAdapter2D`**.
3. Call `agent.SetDestination(worldTarget)` from gameplay or AI code:

```csharp
using UnityEngine;
using PlatformNavigation2D.Unity.Components;
using PlatformNavigation2D.Core.Search;
using PlatformNavigation2D.Core.Traversal;

public sealed class ExampleNavigator : MonoBehaviour
{
    [SerializeField] private NavigationAgent2D _agent;
    [SerializeField] private Transform _target;

    private void OnEnable()
    {
        _agent.PathCalculated += HandlePathCalculated;
        _agent.TraversalStarted += HandleTraversalStarted;
        _agent.TraversalFinished += HandleTraversalFinished;
        _agent.PathInvalidated += HandlePathInvalidated;
    }

    private void OnDisable()
    {
        _agent.PathCalculated -= HandlePathCalculated;
        _agent.TraversalStarted -= HandleTraversalStarted;
        _agent.TraversalFinished -= HandleTraversalFinished;
        _agent.PathInvalidated -= HandlePathInvalidated;
    }

    private void Update()
    {
        if (_target != null)
        {
            // Debounced by RepathScheduler — safe to call every frame without running A* every Update.
            _agent.SetDestination(_target.position);
        }
    }

    private void HandlePathCalculated(NavigationAgent2D agent, PathStatus status) { }
    private void HandleTraversalStarted(NavigationAgent2D agent, ActiveTraversalInfo info) { }
    private void HandleTraversalFinished(NavigationAgent2D agent, ActiveTraversalInfo info, TraversalOutcome outcome) { }
    private void HandlePathInvalidated(NavigationAgent2D agent) { }
}
```

### Implementing a Custom `IMovementAdapter2D`
`NavigationAgent2D` never couples to `Rigidbody2D` or forces a specific physics controller. Implement `IMovementAdapter2D`:
- `MoveAlongSurface(in SurfaceFollowCommand command, float deltaTime)` — follow `command.DesiredDirection` and `command.DesiredSurfaceNormal` along `Walk`/`Step` segments (world positions automatically follow moving `DynamicIsland` transforms).
- `BeginTraversal(in ActiveTraversalInfo traversal, Action<int> onCompleted, Action<int> onFailed)` — start `Jump`/`Drop`/`Climb`/`Teleport`/`Custom` execution and store `traversal.ExecutionToken`.
- `TickTraversal(in ActiveTraversalInfo traversal, float deltaTime)` — advance execution; invoke `onCompleted(token)` upon landing or `onFailed(token)` if blocked/missed.
- `CancelTraversal(int executionToken)` — atomically abort the matching traversal and ensure stale callbacks are never raised.

---

## 3. Dynamic World (Local Islands, Obstacles/Doors & Selective Invalidation)

### Baking a Reusable Moving Platform Prefab (`SurfaceMobility.DynamicIsland`)
1. On your moving platform prefab (in Prefab Mode or directly in a scene), add **`NavigationSurface2D`** and set **`Mobility = SurfaceMobility.DynamicIsland`**.
2. Assign the required `NavigationAgentType2D` presets and click **Bake**.
   - Geometry and CSR graphs are baked in the **local coordinate space** of the island root (`BakedSurfaceHeader.IsLocalSpace == true`).
   - Multiple runtime instances share one immutable `NavigationBakeAsset2D`, and moving or rotating an instance's `Transform` never marks the local bake stale.
3. Moving or rotating the platform updates `IslandTransform2D`, tight world `AABB`, gravity-relative slope validity, and local inter-island bridges (`DynamicBridgeBuilder`) without geometry extraction or full world rebakes.
4. Deactivating or destroying an island immediately updates connectivity; editing collider shapes on one island only requires `surface.RequestLocalRebuild()`.

### Dynamic Doors & Temporary Barriers (`NavigationObstacle2D`)
1. Add **`NavigationObstacle2D`** (`Add Component → Platform Navigation 2D → Navigation Obstacle 2D`) to a door, gate, or barrier.
2. Derive its 2D OBB from an attached `BoxCollider2D`/`Collider2D` (`UseAttachedColliderBounds = true`) or resize it manually with Scene View `Handles`.
3. Toggle **`obstacle.IsBlocking = true / false`** at runtime: affected edges and subspans update via cached refcounts at **0 B GC** without running `GeometryExtractor2D` (including doors placed in the middle of a single long `WalkableSubspan`).

### Batched Updates & Selective Path Invalidation
- Island moves/toggles and `NavigationObstacle2D` changes are applied in **one batch per frame** (`NavigationWorld2D.FlushDynamicUpdates()`), incrementing `WorldTopologyVersion` and recording a `WorldChangeRecord` in `WorldChangeSet`.
- Each `NavigationAgent2D` runs zero-GC `SurfacePathFollower.IsRemainingPathAffected(...)` strictly on its **remaining** segments — unaffected distant agents incur **0 `PathInvalidated` events and 0 A* queries**.

---

## 4. Scaling, Budgeted Path Scheduling & Runtime Telemetry

### `PathRequestScheduler` & `NavigationSettings2D`
For scenes with `100–1000` simultaneous agents, assign a **`NavigationSettings2D`** asset on `NavigationWorld2D` and set **`ExecutionMode = PathExecutionMode.Scheduled`**:
- **`MaxPathRequestsPerFrame`** (default `32`) and **`MaxPathBudgetMillisecondsPerFrame`** (default `1.5 ms`) cap per-frame pathfinding CPU work, preventing frame spikes during simultaneous mass repaths (`12.71×` peak spike reduction measured on a `500`-request burst).
- **Priorities (`PathRequestPriority`: `High`, `Normal`, `Low`)** process urgent agents first with FIFO fairness inside each bucket.
- **$O(1)$ Coalescing per `RequesterId`:** repeated `SetDestination` calls from the same agent while its ticket is pending update the slot in place without growing the queue.
- **Double-Buffered Safe Cancellation:** `NavigationAgent2D` exposes `IsPathPending`, keeps following its existing path while a new ticket is queued, and cancels pending tickets automatically on `Stop()`, `OnDisable()`, or `OnDestroy()` — **0 B GC/frame** in both `Immediate` and `Scheduled` modes.

### `NavigationDebug2D` Runtime Telemetry
Attach optional **`NavigationDebug2D`** (`Add Component → Platform Navigation 2D → Navigation Debug 2D`) for a lightweight on-screen runtime summary (`ExecutionMode`, `ActiveAgents`, `Islands`, `Bridges`, `Obstacles`, `WorldTopologyVersion`, `PathRequestScheduler` pending/processed/coalesced/cancelled counters, `LastBatchMs`, and `SurfaceGraph` memory estimate in KB).

---

## 5. Editor Tools (`Navigation2DWindow`, Inspectors & Scene View Gizmos)

### Main Editor Window (`Window → AI → Navigation 2D`)
Also accessible via `Tools → Platform Navigation 2D → Navigation 2D Window`, organized into 4 tabs:
- **`Surfaces & Baking`** — lists all scene `NavigationSurface2D` components (`Static` / `DynamicIsland`, `Up to date` / `Stale` / `Not Baked`, `Spans / Variants`) with `Select`/`Frame`/`Bake` and batch **`Bake All Static`**, **`Bake All`**, **`Validate All`**, and **`Clear All`** actions.
- **`Agent Types & Areas`** — discovers project `NavigationAgentType2D`, `NavigationAreaCatalog2D`, and `NavigationSettings2D` assets with one-click Scene View preview selection.
- **`Diagnostics`** — scene-wide validation checking `NavigationWorld2D` presence, stale/unbaked surfaces, `GeometryDiagnostic` issues, unresolved/disabled `NavigationLink2D`, and active `NavigationObstacle2D` with `Frame` buttons.
- **`Debug & Telemetry`** — `SurfaceDebugSettings` controls plus live PlayMode `NavigationWorld2D` & `PathRequestScheduler` telemetry.

### Custom Inspectors & Scene View Gizmos
Custom Inspectors are included for **`NavigationSurface2DEditor`**, **`NavigationLink2DEditor`**, **`NavigationObstacle2DEditor`**, **`NavigationAgent2DEditor`**, and **`NavigationWorld2DEditor`**.

Scene View Overlay (**Platform Navigation 2D**, zero-GC `Repaint` with distance culling):

| Display Mode | What It Shows |
|---|---|
| **`Geometry`** | Normalized `DirectedSurfaceSpan` contours (world space and `IslandTransform2D`-transformed dynamic islands), outward normals, hole boundaries, and `GeometryDiagnostic` markers. |
| **`Walkability`** | Walkable subspans vs slope-blocked and clearance-blocked intervals for the selected `NavigationAgentType2D`. |
| **`Clearance`** | Measured headroom envelopes along outward normals and tight corridor warnings. |
| **`Graph`** | Baked CSR `SurfaceGraph` routing nodes, directed `Walk`/`Step` edges, and dynamic inter-island bridges. |
| **`Links`** | Scene `NavigationLink2D`, baked `OffMeshLink2D` (`Jump` arcs, `Drop` arrows, dashed `Teleport`, `OneWay` chevrons, `Disabled`), dynamic inter-island bridges, and `NavigationObstacle2D` blockers (hatched cross vs dashed open outline). |
| **`Runtime`** | Active PlayMode `NavigationAgent2D` paths, target destinations, `CurrentTraversal` segments, dynamic bridges/obstacles, and attachment normals. |

---

## 6. Verified Benchmarks (`v0.1.0`) & Compatibility Matrix

Measured on **Unity `6000.3.10f1`** (`WindowsEditor`, `Mono`, Intel Core i7-14700KF / 31.9 GB RAM; `120/120` EditMode + PlayMode tests passing):

| Benchmark | Scenario | p50 | p95 / p99 | GC Alloc |
|---|---|---:|---:|---:|
| **`M0_ComplexPolygon224v`** | 224-vertex concave polygon + hole, mirrored scale (`500` runs) | `0.9589 ms` | `1.5840` / `4.0084 ms` | **`0 B`** |
| **`M2_PathfindingBaseline`** | CSR A* on `240` nodes / `478` edges (`1000` queries) | `0.0365 ms` | `0.0864` / `0.1228 ms` | **`0 B`** |
| **`M4_DynamicUpdateBaseline`** | Idle Flush / Door Toggle / Island Move / Multi-Island A* | `0.0000` / `0.0008` / `0.0069` / `0.0053 ms` | `p99 <= 0.0083 ms` | **`0 B`** |
| **`M5_Scaling` (`10` agents)** | Steady-state path following (`180` frames) | `0.0065 ms/frame` | `0.0075` / `0.0619 ms` | **`0 B/frame`** |
| **`M5_Scaling` (`100` agents)** | Steady-state path following (`180` frames) | `0.0652 ms/frame` | `0.0871` / `0.1879 ms` | **`0 B/frame`** |
| **`M5_Scaling` (`500` agents)** | Steady-state path following (`180` frames) | `0.3597 ms/frame` | `0.4055` / `0.5136 ms` | **`0 B/frame`** |
| **`M5_Scaling` (`1000` agents)** | Steady-state path following (`180` frames, `0.73 µs/agent`) | `0.7329 ms/frame` | `0.8405` / `1.0531 ms` | **`0 B/frame`** |
| **`M5` 500-Request Burst** | `Immediate` (1 frame) vs `Scheduled (32/frame)` (`12.71×` spike reduction) | `14.8668 ms` → `0.9342 ms` | Peak `14.8668 ms` → **`1.1693 ms`** | **`0 B`** |
| **`SurfaceGraph` Memory** | `480` spans / `240` nodes / `478` edges (`EstimateMemoryBytes`) | **`64,020 B` (`62.52 KB`)** | `133.38 B/span` · `266.75 B/node` · `133.93 B/edge` | Reflection-free |

### Compatibility Matrix

| Dimension | Supported in `v0.1.0` |
|---|---|
| **Unity Version** | Unity 6 (`6000.3.x`, verified baseline `6000.3.10f1`) |
| **C# Compiler Target** | C# 9.0 (`-langversion:9.0`), `allowUnsafeCode: false` |
| **Runtime Dependencies** | Built-in `com.unity.modules.physics2d: 1.0.0` only (**0** third-party / Burst / Collections / Mathematics dependencies) |
| **Enter Play Mode Options** | Domain Reload Disabled supported (`SubsystemRegistration` static resets) |
| **Render Pipeline** | Pipeline-agnostic (tested with URP 2D; Gizmos use Unity `Handles`) |

---

## 7. Next Steps

- Try the playable demo (Player, 4 NPC archetypes, interactive door, and moving platform) in [InteractiveShowcase.md](InteractiveShowcase.md).
- For architectural specifications and design trade-offs, see `docs/adr/ADR-001` through `ADR-008` in the repository root.
