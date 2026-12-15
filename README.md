# Platform Navigation 2D

A production-oriented Unity Package Manager (UPM) package for **2D surface-based navigation in platformers** targeting **Unity 6 (`6000.3.10f1`)**.

> **Status:** `0.1.0-preview.1` — Milestone M0 (Architecture & Standards) / Sprint 1 (Geometry Foundation).

---

## Why Platform Navigation 2D?

Standard 3D NavMesh solutions map poorly to 2D platformers with thin edges, concave caves, overhangs, one-way platforms, wall/ceiling crawlers, and jump/drop links. **Platform Navigation 2D** treats `Collider2D` shapes purely as geometric inputs and compiles them into an independent, deterministic **Directed Surface Graph**:

- **Pure, scene-independent algorithmic core (`PlatformNavigation2D.Core`)** — contour normalization, winding/hole resolution, directed spans, graph topology, and A* search have zero dependencies on `MonoBehaviour`, `GameObject`, `Collider2D`, or `UnityEditor`, and are fully unit-testable outside Unity scenes.
- **Explicit orientation model (`0°..180°`)** — surface inclination is computed as `angle(outwardNormal, -normalize(gravity))` (0° floor, 90° wall, 180° ceiling), paired with agent orientation modes rather than fictitious `360°` slopes.
- **Controller-independent traversal** — navigation emits semantic traversal segments and actions (`Walk`, `Step`, `Jump`, `Drop`, `Climb`, `Custom`) instead of coupling directly to `Rigidbody2D.AddForce`.
- **Zero third-party runtime dependencies** — no `Unity.Mathematics`, `Unity.Collections`, or `Unity.Burst` until justified by profiling and an ADR.
- **Zero-GC steady-state target** — pooled query contexts, CSR adjacency, and clean Unity lifecycle orchestration.
- **Isolated Interactive Showcase (`PlatformNavigation2D.Samples`)** — an optional demo module (controllable player + Ground Walker, Agile Jumper, Heavy Brute, and Wall/Ceiling Crawler NPCs) living in its own assembly and namespace with strict one-way dependencies on the library's public API.

---

## Package & Repository Layout

```text
NavMesh2D/                                 # Unity 6 project root (6000.3.10f1)
├── Assets/
│   ├── Scenes/Golden/                     # 5 regression golden scenes (Sprint 1)
│   └── Samples/PlatformNavigation2D/      # Interactive Showcase (dev copy, PlatformNavigation2D.Samples)
└── Packages/
    └── com.platformnavigation2d/          # Embedded UPM package
        ├── package.json
        ├── Runtime/
        │   ├── Core/                      # Pure geometry, graph, search, traversal core
        │   └── Unity/                     # MonoBehaviour components, ScriptableObjects, Collider2D adapters
        ├── Editor/                        # Custom Inspectors, Navigation 2D window, Scene Gizmos
        ├── Tests/
        │   ├── EditMode/                  # Pure core, geometry, invariants, golden scene validation
        │   └── PlayMode/                  # Agent lifecycle, traversal, dynamic world tests
        ├── Samples~/                      # Exported UPM samples for external consumers
        └── Documentation~/                # UPM package documentation
Benchmarks/                                # Reproducible latency & GC allocation benchmark suites
docs/
├── PlatformNavigation2D_Development_Plan.md
├── architecture/
│   ├── AssemblyLayout.md                  # Exact .asmdef graph, namespaces, and Samples isolation
│   └── CodingStandards.md                 # Mandatory C# style, XML docs, and zero-GC rules
└── adr/
    ├── ADR-001-coordinate-spaces.md       # Local/world spaces, transforms, Core/Collider2D boundary, Edge/Effector
    ├── ADR-002-surface-graph-and-spans.md # DirectedSurfaceSpan, geometry vs routing nodes, determinism
    └── ADR-003-agent-orientation-and-gravity.md # 0..180° surface angle, orientation modes, global gravity v1
```

---

## Architecture & Engineering Documentation

| Document | Scope |
|---|---|
| [Development Plan](docs/PlatformNavigation2D_Development_Plan.md) | Vision, requirements, architecture layers, risks, and M0–M6 roadmap |
| [Coding Standards](docs/architecture/CodingStandards.md) | Mandatory C# conventions, file headers, XML docs, lifecycle & zero-GC rules |
| [Assembly Layout](docs/architecture/AssemblyLayout.md) | `.asmdef` contracts, namespaces, dependency graph, and `Samples` isolation |
| [ADR-001: Coordinate Spaces & Geometry Sources](docs/adr/ADR-001-coordinate-spaces.md) | Coordinate conventions, mirrored transforms, `Core`/`Collider2D` boundary, `EdgeCollider2D` & `PlatformEffector2D` |
| [ADR-002: Surface Graph & DirectedSurfaceSpan](docs/adr/ADR-002-surface-graph-and-spans.md) | `DirectedSurfaceSpan` model, geometry vs routing nodes, deterministic ordering & invariants |
| [ADR-003: Agent Orientation & Gravity](docs/adr/ADR-003-agent-orientation-and-gravity.md) | `0..180°` inclination formula, orientation modes, global gravity in v1 |
| [Changelog](CHANGELOG.md) | Versioned history of API, architecture, and format changes |

---

## Requirements & Setup

- **Unity:** `6000.3.10f1` (Unity 6 `6000.3.x` baseline).
- **Required built-in module:** `com.unity.modules.physics2d`.
- **Development setup:** Open the `NavMesh2D/` directory in Unity Hub. The package at `NavMesh2D/Packages/com.platformnavigation2d/` is loaded automatically as an embedded UPM package.
- **External UPM installation (once published):** Add via Package Manager Git URL:
  ```text
  https://github.com/TonyZub/NavMesh2D.git?path=/NavMesh2D/Packages/com.platformnavigation2d
  ```

---

## Roadmap

| Milestone | Focus | Key Deliverable |
|---|---|---|
| **M0** | Architecture & Standards | `package.json`, `CodingStandards.md`, `AssemblyLayout.md`, `ADR-001..003`, test & benchmark harness |
| **M1** | Geometry & Static Bake | `ContourNormalizer`, `DirectedSurfaceSpan`, `GeometryExtractor2D`, `NavigationSurface2D`, 5 Golden Scenes, Scene Gizmos |
| **M2** | Core Pathfinding | `SurfaceGraph` (CSR), A* + Dijkstra test oracle, `AgentProfile`, clearance, nearest-surface query |
| **M3** | Traversal, Runtime API & Showcase | `NavigationAgent2D`, `NavigationLink2D`, traversal state machine, movement adapter, Interactive Showcase demo |
| **M4** | Dynamic World | Local island graphs, moving transforms, dynamic link state, incremental invalidation |
| **M5** | Performance & Polish | Profiling, optional Jobs/Burst (via ADR), Custom Inspectors, reproducible benchmarks, release candidate |
| **M6** | Optional NPC AI | Separate perception/behavior layer (strictly decoupled from navigation core) |

---

## License

This project is licensed under the [MIT License](LICENSE).
