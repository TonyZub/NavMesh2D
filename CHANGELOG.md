# Changelog

All notable changes to **Platform Navigation 2D** (`com.platformnavigation2d`) are documented in this file.

The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and the package adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added
- **M1.2 — Extended 2D Colliders & Static Bake Serialization (`ADR-004`):**
  - Added `RawEdgeSource2D` (`EdgeCollider2D` open chains with `EdgeSurfacePolicy` and `UnsupportedEdgeRadius` warning), `CompositeEdgeCanceller` (`CompositeCollider2D` `Outlines` and `Polygons` half-edge cancellation), Unity 6 `composite`/`compositeOperation` deduplication (avoiding `CS0618`), and `PlatformEffector2D` → `OneWayEffectorInfo` (`IsOneWayPlatform`) mapping.
  - Added `PlatformNavigation2D.Core.Serialization`: `BakeFormatVersion`, deterministic 128-bit `BakeHash128` & `BakeHashCalculator`, `SerializedSurfaceSpan`, `BakedSurfaceHeader`, `BakedSourceRecord`, `BakedSurfaceData`, `BakedGraphVariantData`, and `BakeDataValidator`.
  - Added `NavigationBakeAsset2D` (`ScriptableObject`), `NavigationSurface2D.IsBakeStale` / `BuildBakedData`, and `Golden_06_CompositeTilemapAndOneWay.unity`.
  - Established C# 9.0 collection overload disambiguation rule in `CodingStandards.md` and added `T[]` overloads eliminating `CS0121`.
- **M2 — SurfaceGraph (CSR), AgentProfile, Clearance, Spatial Index & Zero-GC A* (`ADR-005`):**
  - Added `PlatformNavigation2D.Core.Profiles`: `AgentProfile`, `AreaCostTable`, `AgentOrientationMode`, and `SurfaceAttachmentMode`.
  - Added `PlatformNavigation2D.Core.Graph`: `WalkableSubspan` (interval clearance splitting with solid-interior exclusion), convex/concave corner and `MaxStepHeight` (`TraversalKind.Step`) transitions, CSR `SurfaceGraph`, `SurfaceGraphBuilder`, and zero-GC CSR `UniformGrid2D` (`TryFindNearestSurfacePoint`).
  - Added `PlatformNavigation2D.Core.Search`: `SurfacePathfinder`, reusable `PathQueryContext` (indexed binary min-heap, generation stamps, virtual start/goal nodes, admissible `MinAreaCostMultiplier`-scaled Euclidean heuristic), `PathRequest`, `PathStatus`, `PathWaypoint`, and `NavigationPathResult` (**0 B GC/query**, `p50 = 22.6 µs`, verified against independent `DijkstraOracle`).
  - Added `NavigationAgentType2D`, `NavigationAreaCatalog2D`, `SurfaceSample2D`, `NavigationPathBuffer2D`, `NavigationWorld2D`, and 4 calibrated agent presets (`Agent_GroundWalker`, `Agent_AgileJumper`, `Agent_HeavyBrute`, `Agent_WallCeilingCrawler`).
  - Added `NavigationSurface2DEditor` (`Bake`/`Clear`/`Validate`, `Undo/Redo`, `Stale Bake` banner, statistics) and Scene View Gizmo modes (`Geometry`, `Walkability`, `Clearance`, `Graph`).
- **M3 — Traversal Links, State Machine, Runtime Agent API & Interactive Showcase (`ADR-006`):**
  - Added `OffMeshLink2D` / `RawOffMeshLink2D`, `TraversalCapabilities`, `IJumpReachabilityValidator` / `ParabolicJumpReachabilityValidator`, anchor snapping into `SurfaceGraph`, $O(1)$ zero-GC `SetLinkEnabled`, `TopologyVersion`, `HasActiveNonMetricEdges`, and backward-compatible `SerializedOffMeshLink2D` / `_linkIndexPlusOne`.
  - Added `PlatformNavigation2D.Core.Traversal`: `TraversalSegment` / `TraversalSegmentBuffer` / `TraversalSegmentBuilder`, token-guarded zero-GC `TraversalStateMachine` (`Idle` → `Pending` → `Approaching` → `Executing` → `Completed`/`Failed`/`Cancelled`/`TimedOut`), `SurfacePathFollower`, and debounced `RepathScheduler`.
  - Added `NavigationModifier2D`, `NavigationLink2D`, controller-independent `IMovementAdapter2D`, reference `KinematicSurfaceAdapter2D` (no `Rigidbody2D` required), `NavigationAgent2D` (clean `Update` orchestrator, `0 B GC/frame` target), `NavigationWorld2D.SetLinkEnabledBySourceId`, and `Golden_07_TraversalLinksAndDrops.unity`.
  - Added isolated **Interactive Example Showcase** (`PlatformNavigation2D.Samples`: `SamplePlayerController2D`, 4 NPC archetypes with `SampleNpcBrain2D`, sample jump/crawler adapters, HUD, and `InteractiveShowcase.unity`), exported to `Samples~/InteractiveShowcase/` and registered under `"samples"` in `package.json`.
  - Added M3 Editor UX: `NavigationLink2DEditor` (Scene View anchor `Handles`, snap preview, `Undo`), `NavigationAgent2DEditor` (live PlayMode diagnostics and controls), and `SurfaceDebugDisplayMode.Links` / `Runtime` zero-GC Scene View Gizmos.
  - Added UPM package documentation in `NavMesh2D/Packages/com.platformnavigation2d/Documentation~/` (`index.md`, `InteractiveShowcase.md`) and updated root `README.md`.
- **M4 — Dynamic World: Local Islands, Dynamic Obstacles/Doors, Multi-Island A* & Selective Invalidation (`ADR-007`):**
  - Recorded `ADR-007` (`docs/adr/ADR-007-dynamic-world-islands-obstacles-and-invalidation.md`) and resolved open questions Q6 and Q8 in `docs/PlatformNavigation2D_Development_Plan.md`.
  - Added `PlatformNavigation2D.Core.Graph` dynamic world model: `SurfaceMobility` (`Static` vs `DynamicIsland`), `IslandTransform2D`, `NavigationIsland` (shared local `SurfaceGraph` + per-instance edge/subspan block counts and gravity-rotation validation), `DynamicBridgeConfig`/`DynamicBridgeEdge`/`DynamicBridgeBuilder`, `ObstacleBlocker2D` (`0 B GC` toggle & mid-subspan blocking), `WorldChangeFlags`/`WorldChangeRecord`/`WorldChangeSet`, and composite `DynamicNavigationWorld` (`FlushPendingUpdates`, `RebuildIsland`, `SetObstacleBlocking`).
  - Extended `SurfacePathfinder`, `PathWaypoint`, `TraversalSegment`, and `SurfacePathFollower` for multi-island zero-GC A* (admissible heuristic across islands and bridges), island-local coordinate tracking via `IIslandTransformProvider`, and selective zero-GC `IsRemainingPathAffected`.
  - Added Unity runtime M4 integration: `SurfaceMobility.DynamicIsland` + `RequestLocalRebuild()` on `NavigationSurface2D`, `NavigationObstacle2D` component, batched `NavigationWorld2D.FlushDynamicUpdates()`, selective `PathInvalidated` in `NavigationAgent2D`, `Golden_08_DynamicPlatformsAndDoors.unity`, and an interactive gate door (`F`, `SampleDoorController2D`) + moving platform shuttle (`SampleMovingPlatform2D`) in `InteractiveShowcase.unity` (synced to `Samples~/InteractiveShowcase/`).
  - Added M4 Editor UX (`#35`): `NavigationObstacle2DEditor` (Scene View OBB `Handles`, `Undo`, PlayMode `IsBlocking` toggle), `DynamicIsland` local-space bake & Prefab Mode support in `NavigationSurface2DEditor`, and `SurfaceDynamicGizmoRenderer` (`IslandTransform2D` dynamic islands, active/open obstacle gizmos, and inter-island bridges at `0 B GC` on `Repaint`).
  - Updated M4 documentation in `README.md`, `Documentation~/index.md`, and `Documentation~/InteractiveShowcase.md`.

### Planned
- Sprint 4 / M4 QA Gate (`#37`): composite `DijkstraOracle` across multiple islands, dynamic island/door/selective invalidation tests, and `M4_DynamicUpdateBaseline` (`0 B GC`).
- Milestone M5: Profiling, optional Jobs/Burst (via ADR), player-build benchmarks, and `0.1.0` release candidate.

## [0.1.0-preview.1] - 2026-12-16

### Added
- Created embedded UPM package manifest `NavMesh2D/Packages/com.platformnavigation2d/package.json` for Unity `6000.3` with zero third-party runtime dependencies (built-in `com.unity.modules.physics2d` only).
- Established mandatory C# coding and documentation standards in `docs/architecture/CodingStandards.md` (including Unity 6 `-langversion:9.0` block-scoped namespace requirement).
- Defined assembly architecture, namespaces, dependency rules, and `PlatformNavigation2D.Samples` isolation in `docs/architecture/AssemblyLayout.md`.
- Implemented M0/M1.1 Geometry Foundation (`PlatformNavigation2D.Core.Geometry`: `DirectedSurfaceSpan`, `SurfaceOrientationMath`, `ContourNormalizer`, `GeometryExtractor2D`), `Collider2DSourceAdapter`, `NavigationSurface2D`, 5 Golden Scenes (`Golden_01..05`), Debug Gizmos, and M0 Benchmark Baseline (`48/48` tests, `0 B` GC/run).
- Recorded foundational Architecture Decision Records (`ADR-001` Coordinate Spaces, `ADR-002` Surface Graph & Spans, `ADR-003` Agent Orientation & Gravity).
- Added project `README.md`, `CHANGELOG.md`, and updated `docs/PlatformNavigation2D_Development_Plan.md`.
