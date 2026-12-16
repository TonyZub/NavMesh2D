# Platform Navigation 2D — Package Documentation

**Package:** `com.platformnavigation2d` (`0.1.0-preview.1`)  
**Unity Baseline:** Unity 6 (`6000.3.10f1`, `"unity": "6000.3"`)  
**Required Built-in Module:** `com.unity.modules.physics2d` (zero third-party runtime dependencies)

---

## 1. Architecture Overview

**Platform Navigation 2D** compiles Unity 2D colliders into a deterministic, per-profile **Directed Surface Graph** separated into clean assemblies:

| Assembly | Purpose |
|---|---|
| `PlatformNavigation2D.Core` | Pure C# geometry extraction, contour normalization, `AgentProfile`, clearance subdivision (`WalkableSubspan`), CSR `SurfaceGraph`, `UniformGrid2D`, dynamic islands (`NavigationIsland`, `IslandTransform2D`, `DynamicBridgeBuilder`, `ObstacleBlocker2D`, `DynamicNavigationWorld`), zero-GC multi-island A* (`SurfacePathfinder`), `TraversalStateMachine`, `SurfacePathFollower`, `RepathScheduler`, and `Core.Serialization`. Zero `MonoBehaviour`/`Collider2D`/`Rigidbody2D`/`UnityEditor` dependencies. |
| `PlatformNavigation2D.Unity` | Unity runtime components (`NavigationSurface2D`, `NavigationModifier2D`, `NavigationLink2D`, `NavigationObstacle2D`, `NavigationAgent2D`, `NavigationWorld2D`), ScriptableObjects (`NavigationBakeAsset2D`, `NavigationAgentType2D`, `NavigationAreaCatalog2D`), `Collider2DSourceAdapter`, `IMovementAdapter2D`, and `KinematicSurfaceAdapter2D`. |
| `PlatformNavigation2D.Editor` | Editor-only (`includePlatforms: ["Editor"]`) Custom Inspectors, Bake utilities (including Prefab Mode for `DynamicIsland`), and zero-GC Scene View Gizmos (`SurfaceDebugOverlay`). |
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
3. Click **Bake** in the `NavigationSurface2D` Custom Inspector to create or update a **`NavigationBakeAsset2D`**.
   - The Inspector displays span/node/edge/profile counts, deterministic 128-bit `BakeHash128`, diagnostics (`GeometryDiagnostic`), and an automatic **Stale Bake** warning (`IsBakeStale`) whenever colliders, modifiers, links, or agent profiles change.

### Step 3 — Add Off-Mesh Links (`NavigationLink2D`)
1. Add **`NavigationLink2D`** to connect gaps, drops, ladders, or portals.
2. Choose `TraversalKind` (`Jump`, `Drop`, `Climb`, `Ladder`, `RidePlatform`, `Teleport`, `Custom`), `IsBidirectional` (`OneWay` vs `Bidirectional`), optional agent dimension limits, and required `TraversalCapabilities`.
3. Drag the **Start** and **End** anchors directly in the Scene View using the interactive `Handles` (with live surface-snap preview and full `Undo` support), then click **Bake** on `NavigationSurface2D`.
4. At runtime, toggle `link.LinkEnabled = false / true` in $O(1)$ without rebaking geometry. Active agents whose paths rely on the toggled topology receive `PathInvalidated` and automatically replan.

### Step 4 — Add `NavigationWorld2D`
1. Add **`NavigationWorld2D`** to your scene and optionally assign a **`NavigationAreaCatalog2D`** (defining area names and default traversal cost multipliers for areas `0..31`).
2. `NavigationWorld2D` automatically collects active `NavigationSurface2D` (`Static` and `DynamicIsland`) and `NavigationObstacle2D` components, caches per-profile `DynamicNavigationWorld` instances, pools `PathQueryContext` buffers for **0 B GC/query**, and exposes direct queries:
   - `TrySamplePosition(Vector2 worldPosition, NavigationAgentType2D agentType, float maxDistance, out SurfaceSample2D hit)`
   - `TryCalculatePath(Vector2 start, Vector2 destination, NavigationAgentType2D agentType, NavigationPathBuffer2D resultBuffer, bool allowPartialPath = false, float maxProjectionDistance = 5f)`
   - `FlushDynamicUpdates()` (automatically invoked lazily once per frame before agent checks/queries, or callable explicitly for deterministic tests)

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

See `SamplePhysicsJumpAdapter2D` and `SampleCrawlerMovementAdapter2D` in the [Interactive Showcase](InteractiveShowcase.md) for reference adapters.

---

## 3. Dynamic World (Local Islands, Obstacles/Doors & Selective Invalidation)

### Baking a Reusable Moving Platform Prefab (`SurfaceMobility.DynamicIsland`)
1. On your moving platform prefab (in Prefab Mode or directly in a scene), add **`NavigationSurface2D`** and set **`Mobility = SurfaceMobility.DynamicIsland`**.
2. Assign the required `NavigationAgentType2D` presets and click **Bake** in `NavigationSurface2DEditor`.
   - Geometry and CSR graphs are baked in the **local coordinate space** of the island root (`BakedSurfaceHeader.IsLocalSpace == true`).
   - Multiple runtime instances of the prefab share the exact same immutable `NavigationBakeAsset2D`, and moving the instance's `Transform` never marks the bake stale.
3. At runtime, move or rotate the platform normally (kinematic script, animation, or `Transform`). Whenever the platform moves past `TransformChangeThreshold` (or docks adjacent to a static shore or another island):
   - `NavigationWorld2D.FlushDynamicUpdates()` updates only that island's `IslandTransform2D`, tight world `AABB`, gravity-relative orientation validity (for rotated platforms), and local inter-island bridges (`DynamicBridgeBuilder`) — **no geometry extraction and no full world rebake**.
4. If a platform's collider shape is edited or destroyed at runtime:
   - Disabling or destroying the `GameObject` immediately deactivates the island and cleanly triggers replans for affected agents.
   - Modifying collider shapes on a single dynamic island requires calling `surface.RequestLocalRebuild()`, which rebuilds **only that island**.

### Dynamic Doors & Temporary Barriers (`NavigationObstacle2D`)
1. Add **`NavigationObstacle2D`** (`Add Component → Platform Navigation 2D → Navigation Obstacle 2D`) to a door, gate, or temporary barrier.
2. Either derive its 2D OBB automatically from an attached `BoxCollider2D`/`Collider2D` (`UseAttachedColliderBounds = true`) or configure manual `Size` and `Offset` using the interactive Scene View `Handles`.
3. Toggle **`obstacle.IsBlocking = true / false`** at runtime:
   - Affected graph edges and subspans are cached per obstacle and toggled via preallocated reference counts — **strictly 0 B GC** and **no `GeometryExtractor2D` execution**.
   - Even when a door stands in the middle of a single long `WalkableSubspan`, agents on either side can still step back to reach a detour while direct passage through the closed door is blocked.

### Batched Updates & Selective Path Invalidation
- All island moves, island activations/deactivations, and `NavigationObstacle2D` toggles are queued and applied in **one batch per frame** (`NavigationWorld2D.FlushDynamicUpdates()`), incrementing a monotonic `WorldTopologyVersion` and appending a `WorldChangeRecord` to a fixed-size ring buffer (`WorldChangeSet`).
- Each `NavigationAgent2D` checks `SurfacePathFollower.IsRemainingPathAffected(...)` strictly against its **remaining** segments:
  - Agents whose remaining route crosses a deactivated/rebuilt island, a broken inter-island bridge, or a newly blocked obstacle receive `PathInvalidated` and automatically replan.
  - Unaffected agents in other regions of the level perform a cheap $O(1)$ / AABB rejection check and keep walking with **0 `PathInvalidated` events and 0 A* queries**.

---

## 4. Editor Tools & Scene View Visualization

Open the Scene View overlay (**Platform Navigation 2D**) to inspect static and dynamic geometry, profiles, links, obstacles, and live agents with zero-GC `Repaint` rendering and distance culling:

| Display Mode | What It Shows |
|---|---|
| **`Geometry`** | Normalized `DirectedSurfaceSpan` contours (world space and `IslandTransform2D`-transformed dynamic islands), traversal direction ticks, outward normals, interior hole boundaries, and `GeometryDiagnostic` markers. |
| **`Walkability`** | Walkable subspans vs slope-blocked and clearance-blocked intervals for the selected `NavigationAgentType2D`. |
| **`Clearance`** | Measured headroom envelopes along outward normals and tight corridor warnings for the selected agent profile. |
| **`Graph`** | Baked CSR `SurfaceGraph` routing nodes, directed `Walk`/`Step` edges, and dynamic inter-island bridges. |
| **`Links`** | Scene `NavigationLink2D`, baked `OffMeshLink2D` (parabolic `Jump` arcs, `Drop` arrows, dashed `Teleport` lines, `OneWay` chevrons, `Disabled` states), dynamic inter-island bridges, and `NavigationObstacle2D` blockers (hatched cross for blocking doors vs dashed outline for open doors). |
| **`Runtime`** | Active PlayMode `NavigationAgent2D` paths, target destinations, active `CurrentTraversal` segments, dynamic bridges/obstacles, and attachment surface normals (with selected-agent noise filter). |

Custom Inspectors are provided for:
- **`NavigationSurface2DEditor`** — `Static` and local-space `DynamicIsland` baking (including Prefab Mode), `Clear` / `Validate`, `Undo/Redo`, `Stale Bake` banner, mobility badge, statistics, and diagnostics.
- **`NavigationLink2DEditor`** — `SerializedProperty` editing and interactive Scene View anchor `Handles` with surface snap preview and `Undo`.
- **`NavigationObstacle2DEditor`** — `SerializedProperty` editing, interactive Scene View OBB resize/move `Handles` with `Undo`, and a quick PlayMode `IsBlocking` toggle button.
- **`NavigationAgent2DEditor`** — profile/policy configuration plus live PlayMode status (`PathStatus`, `TraversalState`, `RemainingDistance`, and `Stop` / `Resume` / `Cancel Traversal` controls).

---

## 5. Next Steps

- Try the playable demo (including the interactive door and moving platform) in [InteractiveShowcase.md](InteractiveShowcase.md).
- For architectural specifications and design trade-offs, see `docs/adr/ADR-001` through `ADR-007` in the repository root.
