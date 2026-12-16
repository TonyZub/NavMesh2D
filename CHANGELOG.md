# Changelog

All notable changes to **Platform Navigation 2D** (`com.platformnavigation2d`) are documented in this file.

The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and the package adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added
- Recorded `ADR-004` (`docs/adr/ADR-004-static-bake-and-extended-colliders.md`): M1.2 contracts for `EdgeCollider2D` (`RawEdgeSource2D`, centerline policy + `UnsupportedEdgeRadius`), `CompositeCollider2D` (`Outlines` and `Polygons` half-edge cancellation + Unity 6 `compositeOperation` deduplication), `PlatformEffector2D` mapping, `Core.Serialization` static bake format (`BakeFormatVersion`, `BakeHash128`, `BakeHashCalculator`, `BakedSurfaceData`, `BakeDataValidator`), `NavigationBakeAsset2D`, and the C# 9.0 `ReadOnlySpan<T>`/`IReadOnlyList<T>` overload disambiguation rule (added to `CodingStandards.md`).
- Recorded `ADR-005` (`docs/adr/ADR-005-surface-graph-clearance-and-astar.md`): M2 contracts for `AgentProfile` & 4 calibrated Showcase archetype presets (`GroundWalker`, `AgileJumper`, `HeavyBrute`, `WallCeilingCrawler`), per-profile baked CSR `SurfaceGraph` variants with interval clearance splitting (`WalkableSubspan`) and convex/concave corner + `MaxStepHeight` transitions, CSR `UniformGrid2D` spatial index (`TryFindNearestSurfacePoint`), zero-GC A* (`SurfacePathfinder` + `PathQueryContext` with virtual start/goal nodes and admissible `MinAreaCostMultiplier`-scaled Euclidean heuristic), and `NavigationWorld2D` / `NavigationAgentType2D` / `NavigationAreaCatalog2D`. Updated `docs/PlatformNavigation2D_Development_Plan.md` (resolved Q4 and M2 portion of Q7).
- Recorded `ADR-006` (`docs/adr/ADR-006-traversal-links-state-machine-and-agent-api.md`): M3 contracts for `OffMeshLink2D` / `RawOffMeshLink2D` (`Jump`/`Drop`/`Climb`/`Teleport`/`Custom`, `TraversalCapabilities`, $O(1)$ `SetLinkEnabled`, `TopologyVersion`, `HasActiveNonMetricEdges`, `IJumpReachabilityValidator`), zero-GC `Core.Traversal` (`TraversalSegment`, token-guarded `TraversalStateMachine`, `SurfacePathFollower`, `RepathScheduler`), controller-independent Unity Runtime API (`NavigationModifier2D`, `NavigationLink2D`, `IMovementAdapter2D`, `KinematicSurfaceAdapter2D` without `Rigidbody2D`, `NavigationAgent2D` with clean `Update` orchestrator and `0 B GC/frame`), and `#13` Interactive Example Showcase architecture. Updated `docs/PlatformNavigation2D_Development_Plan.md` (resolved Q5, Q7, and Q8).

### Planned
- Sprint 3 / M3: `OffMeshLink2D`, `Core.Traversal` (`TraversalStateMachine`, `SurfacePathFollower`, `RepathScheduler`), `NavigationLink2D`, `NavigationModifier2D`, `IMovementAdapter2D`, `KinematicSurfaceAdapter2D`, `NavigationAgent2D`, `Golden_07_TraversalLinksAndDrops`, Editor `Links`/`Runtime` Gizmos & Inspectors, `#13` Interactive Showcase (`PlatformNavigation2D.Samples` -> `Samples~/InteractiveShowcase/`), and M3 QA Gate (`0 B GC/frame`).

## [0.1.0-preview.1] - 2026-12-16

### Added
- Created embedded UPM package manifest `NavMesh2D/Packages/com.platformnavigation2d/package.json` for Unity `6000.3` with zero third-party runtime dependencies (built-in `com.unity.modules.physics2d` only).
- Established mandatory C# coding and documentation standards in `docs/architecture/CodingStandards.md`.
- Defined assembly architecture, namespaces, dependency rules, and `PlatformNavigation2D.Samples` isolation in `docs/architecture/AssemblyLayout.md`.
- Recorded foundational Architecture Decision Records:
  - `ADR-001`: Coordinate spaces, transform normalization (including mirrored transforms), `Core`/`Collider2D` boundary, and `EdgeCollider2D`/`PlatformEffector2D` semantics.
  - `ADR-002`: `DirectedSurfaceSpan` data model, separation of geometry vertices and routing nodes, deterministic ordering, and graph invariants.
  - `ADR-003`: Surface angle convention `angle(N, -normalize(G))` in `0..180°`, agent orientation modes (replacing fictitious `360°` slopes), and global gravity in v1.
- Added project `README.md`, `CHANGELOG.md`, and updated `docs/PlatformNavigation2D_Development_Plan.md` with ratified package naming and the isolated Interactive Showcase block.
