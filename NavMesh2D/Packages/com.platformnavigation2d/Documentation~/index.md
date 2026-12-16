# Platform Navigation 2D — Package Documentation

**Package:** `com.platformnavigation2d` (`0.1.0-preview.1`)  
**Unity Baseline:** Unity 6 (`6000.3.10f1`, `"unity": "6000.3"`)  
**Required Built-in Module:** `com.unity.modules.physics2d` (zero third-party runtime dependencies)

---

## 1. Architecture Overview

**Platform Navigation 2D** compiles Unity 2D colliders into a deterministic, per-profile **Directed Surface Graph** separated into clean assemblies:

| Assembly | Purpose |
|---|---|
| `PlatformNavigation2D.Core` | Pure C# geometry extraction, contour normalization, `AgentProfile`, clearance subdivision (`WalkableSubspan`), CSR `SurfaceGraph`, `UniformGrid2D`, zero-GC A* (`SurfacePathfinder`), `TraversalStateMachine`, `SurfacePathFollower`, `RepathScheduler`, and `Core.Serialization`. Zero `MonoBehaviour`/`Collider2D`/`Rigidbody2D`/`UnityEditor` dependencies. |
| `PlatformNavigation2D.Unity` | Unity runtime components (`NavigationSurface2D`, `NavigationModifier2D`, `NavigationLink2D`, `NavigationAgent2D`, `NavigationWorld2D`), ScriptableObjects (`NavigationBakeAsset2D`, `NavigationAgentType2D`, `NavigationAreaCatalog2D`), `Collider2DSourceAdapter`, `IMovementAdapter2D`, and `KinematicSurfaceAdapter2D`. |
| `PlatformNavigation2D.Editor` | Editor-only (`includePlatforms: ["Editor"]`) Custom Inspectors, Bake utilities, and zero-GC Scene View Gizmos (`SurfaceDebugOverlay`). |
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
2. `NavigationWorld2D` automatically collects active `NavigationSurface2D` components, caches per-profile `SurfaceGraph` instances, pools `PathQueryContext` buffers for **0 B GC/query**, and exposes direct queries:
   - `TrySamplePosition(Vector2 worldPosition, NavigationAgentType2D agentType, float maxDistance, out SurfaceSample2D hit)`
   - `TryCalculatePath(Vector2 start, Vector2 destination, NavigationAgentType2D agentType, NavigationPathBuffer2D resultBuffer, bool allowPartialPath = false, float maxProjectionDistance = 5f)`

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
    }

    private void OnDisable()
    {
        _agent.PathCalculated -= HandlePathCalculated;
        _agent.TraversalStarted -= HandleTraversalStarted;
        _agent.TraversalFinished -= HandleTraversalFinished;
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
}
```

### Implementing a Custom `IMovementAdapter2D`
`NavigationAgent2D` never couples to `Rigidbody2D` or forces a specific physics controller. Implement `IMovementAdapter2D`:
- `MoveAlongSurface(in SurfaceFollowCommand command, float deltaTime)` — follow `command.DesiredDirection` and `command.DesiredSurfaceNormal` along `Walk`/`Step` segments.
- `BeginTraversal(in ActiveTraversalInfo traversal, Action<int> onCompleted, Action<int> onFailed)` — start `Jump`/`Drop`/`Climb`/`Teleport`/`Custom` execution and store `traversal.ExecutionToken`.
- `TickTraversal(in ActiveTraversalInfo traversal, float deltaTime)` — advance execution; invoke `onCompleted(token)` upon landing or `onFailed(token)` if blocked/missed.
- `CancelTraversal(int executionToken)` — atomically abort the matching traversal and ensure stale callbacks are never raised.

See `SamplePhysicsJumpAdapter2D` and `SampleCrawlerMovementAdapter2D` in the [Interactive Showcase](InteractiveShowcase.md) for production-style reference adapters.

---

## 3. Editor Tools & Scene View Visualization

Open the Scene View overlay (**Platform Navigation 2D**) to inspect baked geometry, profiles, links, and live agents with zero-GC `Repaint` rendering and distance culling:

| Display Mode | What It Shows |
|---|---|
| **`Geometry`** | Normalized `DirectedSurfaceSpan` contours, traversal direction ticks, outward normals, interior hole boundaries, and `GeometryDiagnostic` markers. |
| **`Walkability`** | Walkable subspans vs slope-blocked and clearance-blocked intervals for the selected `NavigationAgentType2D`. |
| **`Clearance`** | Measured headroom envelopes along outward normals and tight corridor warnings for the selected agent profile. |
| **`Graph`** | Baked CSR `SurfaceGraph` routing nodes and directed `Walk`/`Step` edges. |
| **`Links`** | Scene `NavigationLink2D` and baked `OffMeshLink2D` transitions: parabolic `Jump` arcs, `Drop` arrows, dashed `Teleport` lines, `OneWay` chevrons, and `Disabled` states. |
| **`Runtime`** | Active PlayMode `NavigationAgent2D` paths, target destinations, active `CurrentTraversal` segments, and attachment surface normals (with selected-agent noise filter). |

Custom Inspectors are provided for:
- **`NavigationSurface2DEditor`** — `Bake` / `Clear` / `Validate`, `Undo/Redo`, `Stale Bake` banner, statistics, and diagnostics.
- **`NavigationLink2DEditor`** — `SerializedProperty` editing and interactive Scene View anchor `Handles` with surface snap preview and `Undo`.
- **`NavigationAgent2DEditor`** — profile/policy configuration plus live PlayMode status (`PathStatus`, `TraversalState`, `RemainingDistance`, and `Stop` / `Resume` / `Cancel Traversal` controls).

---

## 4. Next Steps

- Try the playable demo in [InteractiveShowcase.md](InteractiveShowcase.md).
- For architectural specifications and design trade-offs, see `docs/adr/ADR-001` through `ADR-006` in the repository root.
