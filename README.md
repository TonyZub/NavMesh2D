# Platform Navigation 2D

A production-oriented Unity Package Manager (UPM) package for **2D surface-based navigation in platformers** targeting **Unity 6 (`6000.3.10f1`)**.

> **Release:** **`v0.1.0`** — Complete **M0–M5** implementation certified with **`120/120` tests** at `v0.1.0` RC (expanded on `main` to **`137/137` package tests** — `110` EditMode + `27` PlayMode — plus `6` MediaProduction capture tests = **`143/143` automated Unity tests**), **`0` console errors/warnings**, **`0 B GC`** across steady-state extraction, A\*, dynamic doors, and **`1000` simultaneous agents**, and **zero third-party runtime dependencies**.  
> See [Release Candidate `v0.1.0` Verification Certificate](docs/qa/ReleaseCandidate_0.1.0_Report.md) and [Launch Media QA Report](docs/qa/MediaPipeline_Launch001_QA_Report.md).

<!-- media-pipeline:start -->
[![Agents navigating platforms, slopes, walls, ceilings, and dynamic surfaces in InteractiveShowcase](docs/media/overview.gif)](https://www.youtube.com/watch?v=K8b09WHN63s)

> ▶ **[Watch the Full 1080p Showcase Video on YouTube (0:58)](https://www.youtube.com/watch?v=K8b09WHN63s)**

### Features in Action

| Agent-specific clearance | Wall & ceiling crawlers (`0°..180°`) |
| --- | --- |
| ![Small GroundWalker taking a narrow tunnel while HeavyBrute takes an alternate route](docs/media/profiles.gif) | ![WallCeilingCrawler smoothly transitioning across floor, vertical wall, and ceiling](docs/media/crawler.gif) |

| Custom traversal links (jumps & drops) | Moving platforms & rider transport |
| --- | --- |
| ![AgileJumper executing a NavigationLink2D parabolic jump across upper platforms](docs/media/traversal.gif) | ![GroundWalker riding a moving platform that dynamically bridges navigation islands without rebaking](docs/media/moving-platform.gif) |
<!-- media-pipeline:end -->

---

## Why Platform Navigation 2D?

Standard 3D NavMesh tools map poorly to 2D platformers with thin edges, concave caves, overhangs, one-way platforms, wall/ceiling crawlers, jump/drop links, and moving platforms. **Platform Navigation 2D** treats `Collider2D` shapes purely as geometric inputs and compiles them into a deterministic, per-profile **Directed Surface Graph**:

- **Pure, scene-independent algorithmic core (`PlatformNavigation2D.Core`)** — contour normalization, winding/hole resolution, clearance subdivision, CSR `SurfaceGraph`, `UniformGrid2D` spatial index, multi-island dynamic world, optimal A\*, budgeted `PathRequestScheduler`, and `TraversalStateMachine` have zero dependencies on `MonoBehaviour`, `GameObject`, `Collider2D`, `Rigidbody2D`, or `UnityEditor`.
- **Full 2D Collider & Static Bake pipeline (M1)** — supports `BoxCollider2D`, `PolygonCollider2D` (multi-path holes), `EdgeCollider2D` (open chains), `CompositeCollider2D` (`Outlines` & `Polygons` with Tilemap deduplication), and `PlatformEffector2D` (one-way platforms), serialized into `NavigationBakeAsset2D` with deterministic 128-bit `BakeHash128` stale detection.
- **Explicit orientation model (`0°..180°`) & geometric clearance (M2)** — surface inclination is `angle(outwardNormal, -normalize(gravity))` (`0°` floor, `90°` wall, `180°` ceiling) paired with `AgentOrientationMode` (`GroundOnly`, `GroundAndWalls`, `FullSurfaceWrap`, `Custom`), interval clearance splitting (`WalkableSubspan`), convex/concave corner transitions, and `MaxStepHeight`.
- **Zero-GC optimal A\* & Traversal Runtime API (M2–M3)** — `SurfacePathfinder` + `PathQueryContext` (100% optimal vs independent `DijkstraOracle` at **0 B GC/query**), manual `NavigationLink2D` (`Jump`, `Drop`, `Climb`, `Ladder`, `RidePlatform`, `Teleport`, `Custom`) with $O(1)$ runtime `LinkEnabled` toggling, token-guarded `TraversalStateMachine`, debounced `RepathScheduler`, and controller-independent `NavigationAgent2D` + `IMovementAdapter2D` (works without `Rigidbody2D`).
- **Dynamic World without full world rebakes (M4)** — locally baked rigid islands (`SurfaceMobility.DynamicIsland`, `NavigationIsland`, `IslandTransform2D`) that translate/rotate and dock via automatic inter-island bridges (`DynamicBridgeBuilder`), runtime doors/barriers (`NavigationObstacle2D` / `ObstacleBlocker2D`) toggling blocked edges at **0 B GC**, composite multi-island A\*, batched `NavigationWorld2D.FlushDynamicUpdates()`, and selective `PathInvalidated` (`WorldChangeSet` + `IsRemainingPathAffected`).
- **Scaling to 1000+ Agents without Burst/External Deps (M5)** — budgeted zero-GC `PathRequestScheduler` (`High`/`Normal`/`Low` priority FIFO, $O(1)$ coalescing per `RequesterId`, instant cancellation, frame count/time budgets), `NavigationSettings2D`, `NavigationDebug2D` telemetry overlay, and **`Window → AI → Navigation 2D`** unified editor window.
- **Isolated Interactive Showcase (`PlatformNavigation2D.Samples`)** — playable demo scene with a player controller, 4 distinct NPC archetypes, interactive door, and moving platform packaged in `Samples~/InteractiveShowcase/` using strictly the library's public API.

---

## Verified Benchmarks (`v0.1.0`)

Measured on **Unity `6000.3.10f1`** (`WindowsEditor`, `Mono`, Intel Core i7-14700KF / 31.9 GB RAM). Full protocols and raw Unity Test Runner output: [M5 Scaling & RC Report](Benchmarks/results/M5_Scaling_2026-12-16.md).

![Verified v0.1.0 steady-state 1,000-agent benchmark: 0.73 ms/frame p50, 0 B GC/frame](docs/media/benchmark.png)

### 1. Steady-State Agent Scaling (`10 / 100 / 500 / 1000` Concurrent Agents)

*`NavigationAgent2D` + `KinematicSurfaceAdapter2D` (no `Rigidbody2D`), `90` warmup / `180` measured frames:*

| Active Agents | p50 (`ms/frame`) | p95 (`ms/frame`) | p99 (`ms/frame`) | Amortized (`µs/agent`) | Share of 60 FPS (`16.67 ms`) | Steady-State GC |
|---:|---:|---:|---:|---:|---:|---:|
| **10** | `0.0065` | `0.0075` | `0.0619` | `0.65 µs` | `0.04%` | **`0 B / frame`** |
| **100** | `0.0652` | `0.0871` | `0.1879` | `0.65 µs` | `0.39%` | **`0 B / frame`** |
| **500** | `0.3597` | `0.4055` | `0.5136` | `0.72 µs` | `2.16%` | **`0 B / frame`** |
| **1000** | `0.7329` | `0.8405` | `1.0531` | `0.73 µs` | `4.40%` | **`0 B / frame`** |

### 2. Simultaneous `500`-Request Burst (`Immediate` vs `Scheduled`)

*`120`-platform terrace (`240` nodes, `478` edges), `500/500 Complete` in both modes:*

| Execution Mode | Configuration | Enqueue (`ms`) | Batch p50 (`ms/frame`) | Peak Single Frame (`ms`) | Spike Reduction | GC Alloc |
|---|---|---:|---:|---:|---:|---:|
| **`Immediate`** | 500 queries in 1 frame | — | `14.8668` | **`14.8668`** | `1.00×` | **`0 B`** |
| **`Scheduled`** | `MaxRequestsPerFrame = 32` (`16` frames) | `0.1750` | `0.9342` | **`1.1693`** | **`12.71×`** | **`0 B`** |

### 3. Core Geometry, Pathfinding, Dynamic World & Graph Memory (`M0–M5`)

| Benchmark | Scenario | p50 | p95 | p99 | Steady-State GC |
|---|---|---:|---:|---:|---:|
| [M0 Geometry](Benchmarks/results/M0_Baseline_2026-12-16.md) | 224-vertex concave polygon + hole, mirrored scale (`500` runs) | `0.9589 ms` | `1.5840 ms` | `4.0084 ms` | **`0 B`** |
| [M2 Pathfinding](Benchmarks/results/M2_Baseline_2026-12-16.md) | CSR A\* on `240` nodes / `478` edges (`1000` queries) | `0.0365 ms` | `0.0864 ms` | `0.1228 ms` | **`0 B`** |
| [M4 Dynamic World](Benchmarks/results/M4_Baseline_2026-12-16.md) | Idle Flush / Door Toggle / Island Move / Multi-Island A\* | `0.0000` / `0.0008` / `0.0069` / `0.0053 ms` | `<= 0.0079 ms` | `<= 0.0083 ms` | **`0 B`** |
| **Graph Memory** | `SurfaceGraph.EstimateMemoryBytes()` (`480` spans / `240` nodes / `478` edges) | **`64,020 B` (`62.52 KB`)** | **`133.38 B/span`** | **`266.75 B/node`** · **`133.93 B/edge`** | Reflection-free |

> **Why zero external Burst/Collections dependencies in `v0.1.0`?** At `0.73 ms/frame` for `1000` simultaneous agents and `1.17 ms` peak for a budgeted `500`-request burst (all at `0 B GC`), managed zero-GC C# leaves >90% of a 60 FPS budget free while avoiding third-party dependencies and `NativeArray` lifetime hazards. All CSR arrays remain blittable-compatible for an optional Burst backend in `0.2.0+` if ever warranted (see [ADR-008](docs/adr/ADR-008-path-scheduler-burst-evaluation-and-v01-release.md)).

---

## Quick Start

1. **Create a Navigation Surface:** Add `NavigationSurface2D` to the root GameObject containing your 2D level colliders (`BoxCollider2D`, `PolygonCollider2D`, `EdgeCollider2D`, `CompositeCollider2D` / `Tilemap`, optional `PlatformEffector2D` and `NavigationModifier2D`).
2. **Assign Agent Profiles & Bake:** Assign `NavigationAgentType2D` presets (`Agent_GroundWalker`, `Agent_AgileJumper`, `Agent_HeavyBrute`, `Agent_WallCeilingCrawler`) and click **Bake** in `NavigationSurface2DEditor` or batch-bake from **`Window → AI → Navigation 2D`**.
3. **Add Off-Mesh Traversal Links (Optional):** Place `NavigationLink2D` across gaps, drops, or teleports (`Jump`, `Drop`, `Climb`, `Teleport`, `Custom`), adjust Start/End `Handles` in Scene View, and re-bake. Toggle `link.LinkEnabled` at runtime in $O(1)$.
4. **Add `NavigationWorld2D` & `NavigationSettings2D`:** Add `NavigationWorld2D` (plus optional `NavigationAreaCatalog2D`, `NavigationSettings2D` for `Immediate` vs budgeted `Scheduled` pathing, and `NavigationDebug2D` for live runtime telemetry).
5. **Add Dynamic Platforms & Doors (Optional):** Set `NavigationSurface2D.Mobility = SurfaceMobility.DynamicIsland` on moving platform prefabs for reusable local-space bakes; attach `NavigationObstacle2D` to doors/gates and toggle `obstacle.IsBlocking` at runtime (`0 B GC`, no rebake).
6. **Drive an Agent:** Add `NavigationAgent2D` + `KinematicSurfaceAdapter2D` (works without `Rigidbody2D`) — or your own `IMovementAdapter2D` — and call `agent.SetDestination(targetPosition)`:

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
            // Debounced by RepathScheduler and optionally budgeted by PathRequestScheduler.
            _agent.SetDestination(_target.position);
        }
    }
}
```

Full walkthrough: [Documentation~/index.md](NavMesh2D/Packages/com.platformnavigation2d/Documentation~/index.md).

---

## Interactive Example Showcase

An isolated, playable demo lives in `NavMesh2D/Assets/Samples/PlatformNavigation2D/` and is packaged as a UPM sample at `NavMesh2D/Packages/com.platformnavigation2d/Samples~/InteractiveShowcase/` (**Window → Package Manager → Platform Navigation 2D → Samples → Interactive Showcase → Import**). Watch all mechanics in action in the **[Full 1080p Showcase Video on YouTube (0:58)](https://www.youtube.com/watch?v=K8b09WHN63s)**.

![Dynamic doors and obstacles updating navigation at 0 B GC without rebaking](docs/media/dynamic-door.gif)

Open **`InteractiveShowcase.unity`** and press **Play**:
- **Controls:** `A` / `D` move · `Space` jump · `W` / `S` modular ladder climb (`S` fast-fall) · `Right-Click` Click-to-Move `TargetBeacon` · `E` toggle the Jump Bridge `NavigationLink2D` (`PathInvalidated` + live replan) · `F` toggle the Gate Door `NavigationObstacle2D` (`0 B GC` edge blocking/unblocking) · `C` camera mode (`Overview` / `Follow`) + `Scroll` zoom · `Tab` switch NPCs between `Patrol`, `ChasePlayer`, and `MoveToBeacon` · `V` toggle runtime path lines (all controls and live dynamic platform dock state are also displayed on the uGUI HUD).
- **Dynamic World Elements:** interactive gate door (`SampleDoorController2D` + `NavigationObstacle2D`) and kinematic moving platform shuttle (`SampleMovingPlatform2D` + `SurfaceMobility.DynamicIsland`) with automatic bridge docking, selective invalidation, and zero-GC rider transport carrying both the player and NPCs (`NavigationAgent2D.RideDynamicIslands`).
- **4 Distinct NPC Archetypes:**
  - **Ground Walker** (`Height 0.85`, `45°` slope, ladder-capable, no jump) — traverses slopes, climbs the modular ladder, rides the moving platform, and passes through the `1.0`-tall narrow tunnel.
  - **Agile Jumper** (`Jump | Drop | Ladder` capabilities) — leaps across gaps, climbs ladders, and drops down one-way ledges using `NavigationLink2D` and `SamplePhysicsJumpAdapter2D`.
  - **Heavy Brute** (`Radius 0.55`, `Height 1.80`, `30°` slope) — blocked by clearance in the `1.0`-tall tunnel and automatically takes the wide alternate route.
  - **Wall / Ceiling Crawler** (`FullSurfaceWrap`, `0°..180°`) — wraps continuously across floors, walls (`90°`), and ceilings (`180°`) via `SampleCrawlerMovementAdapter2D`.

See [Documentation~/InteractiveShowcase.md](NavMesh2D/Packages/com.platformnavigation2d/Documentation~/InteractiveShowcase.md).

---

## Editor UX (`Navigation 2D` Window, Inspectors & Scene View Gizmos)

| Unity 6 Editor Workflow — Baked `SurfaceGraph`, `Navigation 2D` Window & Surface Inspector | Custom Unity 6 Inspectors — Agent Profiles, Runtime Agent & Traversal Links |
| --- | --- |
| ![Unity 6 Editor Workflow — Baked SurfaceGraph, Navigation 2D Window & Surface Inspector](docs/media/editor.png) | ![Custom Unity 6 Inspectors — Agent Profiles, Runtime Agent & Traversal Links](docs/media/inspectors.png) |

- **Main Editor Window (`Window → AI → Navigation 2D` / `Tools → Platform Navigation 2D → Navigation 2D Window`):** 4 tabs (`Surfaces & Baking` with batch `Bake All Static`/`Bake All`/`Validate All`/`Clear All`, `Agent Types & Areas`, `Diagnostics`, and `Debug & Telemetry`).
- **Custom Inspectors:** `NavigationSurface2DEditor` (`Static` & `DynamicIsland` Prefab Mode bake, `Stale Bake` banner, `Undo`), `NavigationLink2DEditor` (Scene View anchor `Handles` + snap preview), `NavigationObstacle2DEditor` (OBB `Handles` + PlayMode `IsBlocking` toggle), `NavigationAgent2DEditor` (live PlayMode diagnostics & controls), and `NavigationWorld2DEditor` (settings, telemetry, manual `Flush Dynamic Updates`).
- **Scene View Gizmos (`SurfaceDebugOverlay`):** zero-GC `Repaint` visualization across all 6 modes: **`Geometry`**, **`Walkability`**, **`Clearance`**, **`Graph`**, **`Links`**, and **`Runtime`**.

---

## Unity 6 Compatibility Matrix

| Dimension | `v0.1.0` Specification |
|---|---|
| **Unity Version** | Unity 6 (`6000.3.x`, verified on `6000.3.10f1`) |
| **C# Compiler Target** | C# 9.0 (`-langversion:9.0`), `allowUnsafeCode: false` |
| **Runtime Dependencies** | Built-in `com.unity.modules.physics2d: 1.0.0` only (**0** external runtime dependencies) |
| **Domain Reload Disabled** | Supported (`RuntimeInitializeLoadType.SubsystemRegistration` resets) |
| **Render Pipeline** | Pipeline-agnostic (tested with URP 2D) |
| **Automated CI Audit** | `.github/workflows/ci.yml` + `.github/scripts/verify_package.py` (`package.json`, `.asmdef` DAG, `CodingStandards.md`, `.meta` GUIDs, `Samples~` sync, optional `unity-test-runner`) |

---

## Package & Repository Layout

```text
NavMesh2D/                                 # Unity 6 project root (6000.3.10f1)
├── Assets/
│   ├── MediaProduction/                   # Dev-only capture tooling & 6 EditMode capture tests (excluded from UPM)
│   ├── Scenes/Golden/                     # Golden regression scenes (Golden_01..08)
│   ├── Settings/Navigation/               # 4 reference NavigationAgentType2D presets & AreaCatalog
│   └── Samples/PlatformNavigation2D/      # Interactive Showcase dev copy (PlatformNavigation2D.Samples)
└── Packages/
    └── com.platformnavigation2d/          # Embedded UPM package (v0.1.0)
        ├── package.json                   # Registers Samples~/InteractiveShowcase
        ├── Runtime/
        │   ├── Core/                      # Geometry, Profiles, Graph, Search, Traversal, Serialization
        │   └── Unity/                     # Components, Adapters, World
        ├── Editor/                        # Navigation2DWindow, Custom Inspectors, Baking, Debug Gizmos
        ├── Tests/                         # 137 package tests (143 total incl. 6 MediaProduction capture tests)
        │   ├── EditMode/                  # 110 tests: geometry, Dijkstra oracle, scheduler, dynamic world, window, showcase audits
        │   └── PlayMode/                  # 27 tests: world, agents, scheduled mode, dynamic world, showcase & island riding
        ├── Samples~/InteractiveShowcase/  # Exported UPM sample package
        └── Documentation~/                # UPM package Quick Start & Showcase guides
.github/                                   # CI workflow & UPM package verifier script
Benchmarks/                                # Reproducible M0–M5 benchmark scenarios & results
MediaProduction/                           # Automated Node/TypeScript CLI, Remotion & FFmpeg media pipeline (dev-only)
docs/
├── PlatformNavigation2D_Development_Plan.md
├── architecture/                          # AssemblyLayout.md, CodingStandards.md, ShowcaseArtAndUxSpec.md
├── adr/                                   # ADR-001 through ADR-008
├── media/                                 # Approved README showcase GIFs & 1080p PNG cards (14.47 MiB)
├── media-pipeline/                        # Decisions.md, Setup.md, CaptureGuide.md & pipeline plan
└── qa/                                    # Sprint verification reports, RC v0.1.0 & launch-001 QA reports
```

---

## Architecture & Engineering Documentation

| Document | Scope |
|---|---|
| [Release Candidate `v0.1.0` Report](docs/qa/ReleaseCandidate_0.1.0_Report.md) | Historical `v0.1.0` RC certification (`120/120` tests, `verify_package.py` PASS, `M0–M5` benchmarks) |
| [Launch Media QA Report](docs/qa/MediaPipeline_Launch001_QA_Report.md) | Current `main` automated media & regression QA (`137/137` package tests, `launch-001` video/GIF/PNG audit) |
| [Media Pipeline Decisions & Guides](docs/media-pipeline/Decisions.md) | Automated capture/render architecture, Schema v1 contracts, [Setup.md](docs/media-pipeline/Setup.md), and [CaptureGuide.md](docs/media-pipeline/CaptureGuide.md) |
| [Package Quick Start](NavMesh2D/Packages/com.platformnavigation2d/Documentation~/index.md) | UPM Quick Start, Dynamic World, `PathRequestScheduler`, Editor tools & benchmarks |
| [Interactive Showcase Guide](NavMesh2D/Packages/com.platformnavigation2d/Documentation~/InteractiveShowcase.md) | Importing/running `InteractiveShowcase.unity`, controls, dynamic elements & 4 NPC archetypes |
| [Development Plan](docs/PlatformNavigation2D_Development_Plan.md) | Vision, requirements, architecture layers, risks, M0–M6 roadmap (all 10 ADR questions closed) |
| [Coding Standards](docs/architecture/CodingStandards.md) | Mandatory C# 9.0 conventions, file headers, XML docs, lifecycle & zero-GC rules |
| [Assembly Layout](docs/architecture/AssemblyLayout.md) | `.asmdef` contracts, namespaces, dependency DAG, and `Samples` isolation |
| [ADR-001: Coordinate Spaces](docs/adr/ADR-001-coordinate-spaces.md) | Coordinate spaces, mirrored transforms, `Core`/`Collider2D` boundary, `Edge`/`Effector` |
| [ADR-002: Surface Graph & Spans](docs/adr/ADR-002-surface-graph-and-spans.md) | `DirectedSurfaceSpan`, geometry vs routing nodes, deterministic ordering & invariants |
| [ADR-003: Agent Orientation & Gravity](docs/adr/ADR-003-agent-orientation-and-gravity.md) | `0..180°` inclination formula, orientation modes, global gravity in v1 |
| [ADR-004: Static Bake & Extended Colliders](docs/adr/ADR-004-static-bake-and-extended-colliders.md) | `Core.Serialization`, `BakeHash128`, `NavigationBakeAsset2D`, M1.2 colliders, C# 9.0 overloads |
| [ADR-005: SurfaceGraph, Clearance & A\*](docs/adr/ADR-005-surface-graph-clearance-and-astar.md) | Per-profile CSR variants, `WalkableSubspan` clearance, `UniformGrid2D`, zero-GC A\* |
| [ADR-006: Traversal Links & Agent API](docs/adr/ADR-006-traversal-links-state-machine-and-agent-api.md) | `OffMeshLink2D`, `TraversalStateMachine`, `RepathScheduler`, `NavigationAgent2D` & `IMovementAdapter2D` |
| [ADR-007: Dynamic World](docs/adr/ADR-007-dynamic-world-islands-obstacles-and-invalidation.md) | `NavigationIsland`, `IslandTransform2D`, dynamic bridges, `NavigationObstacle2D`, selective invalidation |
| [ADR-008: PathRequestScheduler & v0.1.0](docs/adr/ADR-008-path-scheduler-burst-evaluation-and-v01-release.md) | Budgeted scheduler, Jobs/Burst M0–M4 evaluation, `Navigation2DWindow`, API stability & benchmark suite |
| [Changelog](CHANGELOG.md) | Versioned history of releases and changes |

---

## Installation

- **Development workspace:** Open `NavMesh2D/` in Unity Hub (`6000.3.10f1`). The embedded package at `NavMesh2D/Packages/com.platformnavigation2d/` loads automatically.
- **Consumer projects (UPM Git URL):**
  ```text
  https://github.com/TonyZub/NavMesh2D.git?path=/NavMesh2D/Packages/com.platformnavigation2d
  ```
  To run package tests in a consumer project, add `"testables": ["com.platformnavigation2d"]` to `Packages/manifest.json`.

---

## Roadmap Status

| Milestone | Status | Key Deliverable |
|---|---|---|
| **M0** | Done | `package.json`, `CodingStandards.md`, `AssemblyLayout.md`, `ADR-001..003`, test & benchmark harness |
| **M1** | Done | `ContourNormalizer`, `DirectedSurfaceSpan`, `Box`/`Polygon`/`Edge`/`Composite`/`Effector` extraction, `NavigationBakeAsset2D`, `BakeHash128`, Golden Scenes `01..06` |
| **M2** | Done | `AgentProfile` (4 presets), clearance `WalkableSubspan`, CSR `SurfaceGraph`, `UniformGrid2D`, zero-GC A\* + `DijkstraOracle`, `NavigationWorld2D`, Editor Bake/Gizmos |
| **M3** | Done | `OffMeshLink2D`, zero-GC `TraversalStateMachine` & `SurfacePathFollower`, `NavigationAgent2D`, `IMovementAdapter2D`, `NavigationLink2D`, `NavigationModifier2D`, `#13` Interactive Showcase (`Samples~`), M3 Editor UX |
| **M4** | Done | Dynamic World: local `NavigationIsland` (`DynamicIsland`), dynamic inter-island bridges, `NavigationObstacle2D` (`0 B GC` doors), multi-island zero-GC A\*, batched `FlushDynamicUpdates`, selective `PathInvalidated`, `Golden_08` & dynamic Showcase |
| **M5** | **Done (`v0.1.0`)** | Budgeted zero-GC `PathRequestScheduler`, `NavigationSettings2D`, `NavigationDebug2D`, `Navigation2DWindow`, CI pipeline, `10/100/500/1000` agent benchmarks (`0 B GC`), `120/120` tests PASS, `v0.1.0` release |
| **M6** | Future (Separate) | Optional NPC AI perception/behavior layer (strictly decoupled from navigation core) |

---

## License

This project is licensed under the [MIT License](LICENSE).
