# Platform Navigation 2D

A production-oriented Unity Package Manager (UPM) package for **2D surface-based navigation in platformers** targeting **Unity 6 (`6000.3.10f1`)**.

> **Status:** `0.1.0-preview.1` — Milestones **M0 (Architecture)**, **M1 (Geometry & Static Bake)**, **M2 (Core Pathfinding)**, **M3 (Traversal Links, Runtime API & Interactive Showcase)**, and **M4 (Dynamic World: Local Islands, Obstacles/Doors & Selective Invalidation)** implemented.

---

## Why Platform Navigation 2D?

Standard 3D NavMesh tools map poorly to 2D platformers with thin edges, concave caves, overhangs, one-way platforms, wall/ceiling crawlers, and jump/drop links. **Platform Navigation 2D** treats `Collider2D` shapes purely as geometric inputs and compiles them into a deterministic, per-profile **Directed Surface Graph**:

- **Pure, scene-independent algorithmic core (`PlatformNavigation2D.Core`)** — contour normalization, winding/hole resolution, clearance subdivision, CSR `SurfaceGraph`, `UniformGrid2D` spatial index, A* search, and `TraversalStateMachine` have zero dependencies on `MonoBehaviour`, `GameObject`, `Collider2D`, `Rigidbody2D`, or `UnityEditor`.
- **Full 2D Collider & Static Bake pipeline (M1)** — supports `BoxCollider2D`, `PolygonCollider2D` (multi-path holes), `EdgeCollider2D` (open chains), `CompositeCollider2D` (`Outlines` & `Polygons` with Tilemap deduplication), and `PlatformEffector2D` (one-way platforms), serialized into `NavigationBakeAsset2D` with deterministic 128-bit `BakeHash128` stale detection.
- **Explicit orientation model (`0°..180°`) & geometric clearance (M2)** — inclination is computed as `angle(outwardNormal, -normalize(gravity))` (`0°` floor, `90°` wall, `180°` ceiling) paired with `AgentOrientationMode` (`GroundOnly`, `GroundAndWalls`, `FullSurfaceWrap`, `Custom`), interval clearance splitting (`WalkableSubspan`), convex/concave corner transitions, and `MaxStepHeight`.
- **Zero-GC optimal A* & Traversal Runtime API (M2–M3)** — `SurfacePathfinder` + `PathQueryContext` (verified optimal against an independent `DijkstraOracle` at **0 B GC/query**), manual `NavigationLink2D` (`Jump`, `Drop`, `Climb`, `Ladder`, `RidePlatform`, `Teleport`, `Custom`) with $O(1)$ runtime `LinkEnabled` toggling, token-guarded `TraversalStateMachine`, debounced `RepathScheduler`, and controller-independent `NavigationAgent2D` + `IMovementAdapter2D` (no `Rigidbody2D` required; **0 B GC/frame** on 100 agents).
- **Dynamic World without full world rebakes (M4)** — locally baked rigid islands (`SurfaceMobility.DynamicIsland`, `NavigationIsland`, `IslandTransform2D`) that translate/rotate and dock via automatic inter-island bridges (`DynamicBridgeBuilder`), runtime doors/barriers (`NavigationObstacle2D` / `ObstacleBlocker2D`) toggling blocked edges at **0 B GC**, composite multi-island A*, batched `NavigationWorld2D.FlushDynamicUpdates()`, and selective `PathInvalidated` (`WorldChangeSet` + `IsRemainingPathAffected`) so unaffected agents keep moving without A* spikes.
- **Zero third-party runtime dependencies** — depends only on Unity's built-in `com.unity.modules.physics2d`.
- **Isolated Interactive Showcase (`PlatformNavigation2D.Samples`)** — playable demo scene with a player controller and 4 distinct NPC archetypes packaged in `Samples~/InteractiveShowcase/` using strictly the library's public API.

---

## Quick Start

1. **Create a Navigation Surface:** Add `NavigationSurface2D` to the root GameObject containing your 2D level colliders (`BoxCollider2D`, `PolygonCollider2D`, `EdgeCollider2D`, `CompositeCollider2D` / `Tilemap`, optional `PlatformEffector2D` and `NavigationModifier2D` for area overrides).
2. **Assign Agent Profiles & Bake:** Assign one or more `NavigationAgentType2D` assets (for example `Agent_GroundWalker`, `Agent_AgileJumper`, `Agent_HeavyBrute`, `Agent_WallCeilingCrawler`) on `NavigationSurface2D` and click **Bake** in the Custom Inspector to generate/update a `NavigationBakeAsset2D`. The Inspector automatically detects stale bakes (`IsBakeStale`) whenever colliders, modifiers, links, or agent profiles change.
3. **Add Off-Mesh Traversal Links (Optional):** Place `NavigationLink2D` components across gaps, ledges, or portals (`Jump`, `Drop`, `Climb`, `Teleport`, `Custom`; `OneWay` or `Bidirectional`), drag Start/End anchors in Scene View, and re-bake. Toggle `link.LinkEnabled` at runtime in $O(1)$ with zero rebake.
4. **Register a Runtime World:** Add `NavigationWorld2D` to your scene (optionally referencing a `NavigationAreaCatalog2D`). It caches baked `SurfaceGraph` variants and pools `PathQueryContext` instances for zero-GC queries.
5. **Add Dynamic Platforms & Doors (Optional, M4):** Set `NavigationSurface2D.Mobility = SurfaceMobility.DynamicIsland` on moving platform prefabs and bake a reusable local-space `NavigationBakeAsset2D`; attach `NavigationObstacle2D` to doors/gates and toggle `obstacle.IsBlocking` at runtime (`0 B GC`, no rebake). `NavigationWorld2D.FlushDynamicUpdates()` applies changes in one batch per frame and selectively invalidates only affected agents.
6. **Drive an Agent:** Add `NavigationAgent2D` + `KinematicSurfaceAdapter2D` (works without `Rigidbody2D`) — or your own `IMovementAdapter2D` implementation — assign a `NavigationAgentType2D`, and call `agent.SetDestination(targetPosition)`:

```csharp
using UnityEngine;
using PlatformNavigation2D.Unity.Components;

public sealed class SimpleChaser : MonoBehaviour
{
    [SerializeField] private NavigationAgent2D _agent;
    [SerializeField] private Transform _target;

    private void Update()
    {
        if (_target != null)
        {
            // Debounced internally by RepathScheduler (does not run A* every frame).
            _agent.SetDestination(_target.position);
        }
    }
}
```

For a detailed walkthrough, Editor Gizmos guide, and custom `IMovementAdapter2D` examples, see [Documentation~/index.md](NavMesh2D/Packages/com.platformnavigation2d/Documentation~/index.md).

---

## Interactive Example Showcase

An isolated, playable demo lives in `NavMesh2D/Assets/Samples/PlatformNavigation2D/` and is exported as a UPM package sample at `NavMesh2D/Packages/com.platformnavigation2d/Samples~/InteractiveShowcase/` (importable via **Window → Package Manager → Platform Navigation 2D → Samples → Interactive Showcase → Import**).

Open **`InteractiveShowcase.unity`** and press **Play**:
- **Controls:** `A` / `D` move · `Space` jump (`S` fast-fall) · `E` toggle the Jump Bridge `NavigationLink2D` (`PathInvalidated` + live replan) · `F` toggle the Gate Door `NavigationObstacle2D` (`0 B GC` edge blocking/unblocking) · `Tab` toggle all NPCs between `Patrol` and `ChasePlayer` · `V` toggle runtime path lines (all toggles and live dynamic platform dock state are also shown on the HUD).
- **Dynamic World Elements:** an interactive gate door (`SampleDoorController2D` + `NavigationObstacle2D`) and a kinematic moving platform shuttle (`SampleMovingPlatform2D` + `SurfaceMobility.DynamicIsland`) cycling between docks with live inter-island bridge docking and selective agent replanning.
- **4 Distinct NPC Archetypes:**
  - **Ground Walker** (`Height 0.85`, `45°` slope, no jump) — traverses slopes and fits through the `1.0`-tall narrow tunnel.
  - **Agile Jumper** (`Jump | Drop` capabilities) — leaps across gaps and drops down one-way ledges using `NavigationLink2D` and `SamplePhysicsJumpAdapter2D`.
  - **Heavy Brute** (`Radius 0.55`, `Height 1.80`, `30°` slope) — blocked by clearance in the narrow tunnel (`1.0 < 1.80`) and automatically routes around it.
  - **Wall / Ceiling Crawler** (`FullSurfaceWrap`, `0°..180°`) — wraps continuously across floors, vertical walls (`90°`), and ceilings (`180°`) via `SampleCrawlerMovementAdapter2D`.

See [Documentation~/InteractiveShowcase.md](NavMesh2D/Packages/com.platformnavigation2d/Documentation~/InteractiveShowcase.md) for full details.

---

## Editor Tools & Scene View Diagnostics

- **Custom Inspectors:** `NavigationSurface2D` (`Static` & local-space `DynamicIsland` Bake including Prefab Mode, `Clear` / `Validate`, `Undo/Redo`, `Stale Bake` detection, span/node/edge/hash statistics), `NavigationLink2D` (interactive Start/End `Handles` with surface snap preview & `Undo`), `NavigationObstacle2D` (interactive OBB `Handles`, `Undo`, and live PlayMode `IsBlocking` toggle), and `NavigationAgent2D` (live PlayMode diagnostics and `Stop`/`Resume`/`Cancel Traversal` controls).
- **Scene View Gizmos (`SurfaceDebugOverlay`):** zero-GC `Repaint` visualization with distance culling and profile selection across diagnostic modes:
  - **`Geometry`** — normalized `DirectedSurfaceSpan` contours (world space & transformed `DynamicIsland` space), outward normals, hole boundaries, and geometry diagnostics.
  - **`Walkability`** — walkable vs slope-blocked and clearance-blocked intervals for the selected `NavigationAgentType2D`.
  - **`Clearance`** — measured clearance envelopes along outward normals highlighting tight corridors.
  - **`Graph`** — CSR `SurfaceGraph` routing nodes, directed `Walk`/`Step` edges, and dynamic inter-island bridges.
  - **`Links` & `Runtime`** — `NavigationLink2D` arcs/arrows/one-way chevrons/disabled states, active/open `NavigationObstacle2D` blockers, dynamic inter-island bridges, and live PlayMode agent paths & active traversals.

---

## Measured Baseline Benchmarks

Verified on Unity `6000.3.10f1` (`WindowsEditor`, i7-14700KF):

| Benchmark | Scenario | p50 | p95 | p99 | Steady-State GC |
|---|---|---:|---:|---:|---:|
| [M0 Geometry Baseline](Benchmarks/results/M0_Baseline_2026-12-16.md) | 224-vertex concave polygon + hole, mirrored scale (500 runs) | `0.93 ms` | `1.43 ms` | `2.46 ms` | **`0 B / run`** |
| [M2 Pathfinding Baseline](Benchmarks/results/M2_Baseline_2026-12-16.md) | CSR A* on 240 nodes / 478 edges (1000 queries after warmup) | `22.6 µs` | `50.1 µs` | `96.7 µs` | **`0 B / query`** |
| [M3 Agent Following Baseline](Benchmarks/results/M3_Baseline_2026-12-16.md) | Steady-state `NavigationAgent2D` path following — 10 / 100 agents (300 frames) | `5.6 µs` / `57.1 µs` | `5.8 µs` / `57.8 µs` | `5.8 µs` / `62.9 µs` | **`0 B / frame`** |

---

## Package & Repository Layout

```text
NavMesh2D/                                 # Unity 6 project root (6000.3.10f1)
├── Assets/
│   ├── Scenes/Golden/                     # Golden regression scenes (Golden_01..08)
│   ├── Settings/Navigation/               # 4 reference NavigationAgentType2D presets & AreaCatalog
│   └── Samples/PlatformNavigation2D/      # Interactive Showcase dev copy (PlatformNavigation2D.Samples)
└── Packages/
    └── com.platformnavigation2d/          # Embedded UPM package
        ├── package.json                   # Registers Samples~/InteractiveShowcase
        ├── Runtime/
        │   ├── Core/                      # Geometry, Profiles, Graph, Search, Traversal, Serialization
        │   └── Unity/                     # Components, Adapters, World (ScriptableObjects & NavigationWorld2D)
        ├── Editor/                        # Custom Inspectors, Baking, Debug Gizmos & Overlay
        ├── Tests/
        │   ├── EditMode/                  # Core geometry, Dijkstra oracle, clearance, serialization, traversal
        │   └── PlayMode/                  # NavigationWorld2D, NavigationAgent2D, traversal & showcase tests
        ├── Samples~/InteractiveShowcase/  # Exported UPM sample package
        └── Documentation~/                # UPM package Quick Start & Showcase guides
Benchmarks/                                # Reproducible latency & GC allocation benchmark suites
docs/
├── PlatformNavigation2D_Development_Plan.md
├── architecture/                          # AssemblyLayout.md, CodingStandards.md
├── adr/                                   # ADR-001 through ADR-007
└── qa/                                    # Verification reports & benchmark methodology
```

---

## Architecture & Engineering Documentation

| Document | Scope |
|---|---|
| [Package Quick Start](NavMesh2D/Packages/com.platformnavigation2d/Documentation~/index.md) | End-to-end UPM Quick Start (`Surface -> Bake -> World -> Links -> Agent -> Adapter`) |
| [Interactive Showcase Guide](NavMesh2D/Packages/com.platformnavigation2d/Documentation~/InteractiveShowcase.md) | Importing and running `InteractiveShowcase.unity`, controls, and the 4 NPC archetypes |
| [Development Plan](docs/PlatformNavigation2D_Development_Plan.md) | Vision, requirements, architecture layers, risks, and M0–M6 roadmap |
| [Coding Standards](docs/architecture/CodingStandards.md) | Mandatory C# 9.0 conventions, file headers, XML docs, lifecycle & zero-GC rules |
| [Assembly Layout](docs/architecture/AssemblyLayout.md) | `.asmdef` contracts, namespaces, dependency DAG, and `Samples` isolation |
| [ADR-001: Coordinate Spaces](docs/adr/ADR-001-coordinate-spaces.md) | Coordinate spaces, mirrored transforms, `Core`/`Collider2D` boundary, `Edge`/`Effector` |
| [ADR-002: Surface Graph & Spans](docs/adr/ADR-002-surface-graph-and-spans.md) | `DirectedSurfaceSpan`, geometry vs routing nodes, deterministic ordering & invariants |
| [ADR-003: Agent Orientation & Gravity](docs/adr/ADR-003-agent-orientation-and-gravity.md) | `0..180°` inclination formula, orientation modes, global gravity in v1 |
| [ADR-004: Static Bake & Extended Colliders](docs/adr/ADR-004-static-bake-and-extended-colliders.md) | `Core.Serialization`, `BakeHash128`, `NavigationBakeAsset2D`, M1.2 colliders, C# 9.0 overloads |
| [ADR-005: SurfaceGraph, Clearance & A*](docs/adr/ADR-005-surface-graph-clearance-and-astar.md) | Per-profile CSR variants, `WalkableSubspan` clearance, `UniformGrid2D`, zero-GC A* |
| [ADR-006: Traversal Links & Agent API](docs/adr/ADR-006-traversal-links-state-machine-and-agent-api.md) | `OffMeshLink2D`, `TraversalStateMachine`, `RepathScheduler`, `NavigationAgent2D` & `IMovementAdapter2D` |
| [ADR-007: Dynamic World (Islands & Obstacles)](docs/adr/ADR-007-dynamic-world-islands-obstacles-and-invalidation.md) | `NavigationIsland`, `IslandTransform2D`, dynamic bridges, `NavigationObstacle2D`, multi-island A* & selective invalidation |
| [Changelog](CHANGELOG.md) | Versioned history of API, architecture, and format changes |

---

## Requirements & Installation

- **Unity:** `6000.3.10f1` (Unity 6 `6000.3.x` baseline).
- **Required built-in module:** `com.unity.modules.physics2d`.
- **Development setup:** Open `NavMesh2D/` in Unity Hub. `NavMesh2D/Packages/com.platformnavigation2d/` loads automatically as an embedded UPM package.
- **External UPM installation (Git URL):**
  ```text
  https://github.com/TonyZub/NavMesh2D.git?path=/NavMesh2D/Packages/com.platformnavigation2d
  ```
  To run package tests in a consumer project, add `"testables": ["com.platformnavigation2d"]` to `Packages/manifest.json`.

---

## Roadmap

| Milestone | Status | Key Deliverable |
|---|---|---|
| **M0** | Done | `package.json`, `CodingStandards.md`, `AssemblyLayout.md`, `ADR-001..003`, test & benchmark harness |
| **M1** | Done | `ContourNormalizer`, `DirectedSurfaceSpan`, `Box`/`Polygon`/`Edge`/`Composite`/`Effector` extraction, `NavigationBakeAsset2D`, `BakeHash128`, Golden Scenes `01..06` |
| **M2** | Done | `AgentProfile` (4 presets), clearance `WalkableSubspan`, CSR `SurfaceGraph`, `UniformGrid2D`, zero-GC A* + `DijkstraOracle`, `NavigationWorld2D`, Editor Bake/Gizmos |
| **M3** | Done | `OffMeshLink2D`, zero-GC `TraversalStateMachine` & `SurfacePathFollower`, `NavigationAgent2D`, `IMovementAdapter2D`, `NavigationLink2D`, `NavigationModifier2D`, `#13` Interactive Showcase (`Samples~`), M3 Editor UX (`94/94` tests, `0 B GC/frame`) |
| **M4** | In Verification | Dynamic World: local `NavigationIsland` (`DynamicIsland`), dynamic inter-island bridges, `NavigationObstacle2D` (`0 B GC` doors), multi-island zero-GC A*, batched `FlushDynamicUpdates`, selective `PathInvalidated`, `Golden_08` & dynamic Showcase |
| **M5** | Planned | Performance & Polish: profiling, optional Jobs/Burst (via ADR), player-build benchmarks, release candidate |
| **M6** | Planned (Separate) | Optional NPC AI perception/behavior layer (strictly decoupled from navigation core) |

---

## License

This project is licensed under the [MIT License](LICENSE).
