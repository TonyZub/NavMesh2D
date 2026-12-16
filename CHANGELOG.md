# Changelog

All notable changes to **Platform Navigation 2D** (`com.platformnavigation2d`) are documented in this file.

The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and the package adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Planned
- Post-`0.1.0` roadmap: optional Burst/Jobs extension backend (`0.2.0+`, only if profiled on large graphs), moving-platform intercept prediction, and separate M6 NPC AI layer.

## [0.1.0] - 2026-12-16

First complete release covering **Milestones M0 through M5** and the isolated **Interactive Example Showcase** (`120/120` EditMode + PlayMode tests passing on Unity `6000.3.10f1`, `0` console errors/warnings, `0` third-party runtime dependencies, `0 B GC` in steady-state pathfinding, following, dynamic updates, and scheduling).

### Added
- **M1.2 — Extended 2D Colliders & Static Bake Serialization (`ADR-004`):**
  - `RawEdgeSource2D` (`EdgeCollider2D` open chains with `EdgeSurfacePolicy` and `UnsupportedEdgeRadius` warning), `CompositeEdgeCanceller` (`CompositeCollider2D` `Outlines` and `Polygons` half-edge cancellation), Unity 6 `composite`/`compositeOperation` deduplication (avoiding `CS0618`), and `PlatformEffector2D` → `OneWayEffectorInfo` (`IsOneWayPlatform`) mapping.
  - `PlatformNavigation2D.Core.Serialization`: `BakeFormatVersion`, deterministic 128-bit `BakeHash128` & `BakeHashCalculator`, `SerializedSurfaceSpan`, `BakedSurfaceHeader`, `BakedSourceRecord`, `BakedSurfaceData`, `BakedGraphVariantData`, and `BakeDataValidator`.
  - `NavigationBakeAsset2D` (`ScriptableObject`), `NavigationSurface2D.IsBakeStale` / `BuildBakedData`, `Golden_06_CompositeTilemapAndOneWay.unity`, and C# 9.0 collection overload disambiguation rule (`CodingStandards.md`).
- **M2 — SurfaceGraph (CSR), AgentProfile, Clearance, Spatial Index & Zero-GC A\* (`ADR-005`):**
  - `PlatformNavigation2D.Core.Profiles`: `AgentProfile`, `AreaCostTable`, `AgentOrientationMode`, and `SurfaceAttachmentMode`.
  - `PlatformNavigation2D.Core.Graph`: `WalkableSubspan` (interval clearance splitting with solid-interior exclusion), convex/concave corner and `MaxStepHeight` (`TraversalKind.Step`) transitions, CSR `SurfaceGraph`, `SurfaceGraphBuilder`, and zero-GC CSR `UniformGrid2D` (`TryFindNearestSurfacePoint`).
  - `PlatformNavigation2D.Core.Search`: `SurfacePathfinder`, reusable `PathQueryContext` (indexed binary min-heap, generation stamps, virtual start/goal nodes, admissible `MinAreaCostMultiplier`-scaled Euclidean heuristic), `PathRequest`, `PathStatus`, `PathWaypoint`, and `NavigationPathResult` (`0 B GC/query`, verified optimal against independent `DijkstraOracle`).
  - `NavigationAgentType2D`, `NavigationAreaCatalog2D`, `SurfaceSample2D`, `NavigationPathBuffer2D`, `NavigationWorld2D`, 4 calibrated agent presets (`Agent_GroundWalker`, `Agent_AgileJumper`, `Agent_HeavyBrute`, `Agent_WallCeilingCrawler`), `NavigationSurface2DEditor`, and Scene View Gizmo modes (`Geometry`, `Walkability`, `Clearance`, `Graph`).
- **M3 — Traversal Links, State Machine, Runtime Agent API & Interactive Showcase (`ADR-006`):**
  - `OffMeshLink2D` / `RawOffMeshLink2D`, `TraversalCapabilities`, `IJumpReachabilityValidator` / `ParabolicJumpReachabilityValidator`, anchor snapping into `SurfaceGraph`, $O(1)$ zero-GC `SetLinkEnabled`, `TopologyVersion`, `HasActiveNonMetricEdges`, and backward-compatible `SerializedOffMeshLink2D` / `_linkIndexPlusOne`.
  - `PlatformNavigation2D.Core.Traversal`: `TraversalSegment` / `TraversalSegmentBuffer` / `TraversalSegmentBuilder`, token-guarded zero-GC `TraversalStateMachine` (`Idle` → `Pending` → `Approaching` → `Executing` → `Completed`/`Failed`/`Cancelled`/`TimedOut`), `SurfacePathFollower`, and debounced `RepathScheduler`.
  - `NavigationModifier2D`, `NavigationLink2D`, controller-independent `IMovementAdapter2D`, reference `KinematicSurfaceAdapter2D` (no `Rigidbody2D` required), `NavigationAgent2D` (clean `Update` orchestrator, `0 B GC/frame`), `NavigationWorld2D.SetLinkEnabledBySourceId`, and `Golden_07_TraversalLinksAndDrops.unity`.
  - Isolated **Interactive Example Showcase** (`PlatformNavigation2D.Samples`: `SamplePlayerController2D`, 4 NPC archetypes with `SampleNpcBrain2D`, sample jump/crawler adapters, HUD, and `InteractiveShowcase.unity`), exported to `Samples~/InteractiveShowcase/` and registered under `"samples"` in `package.json`.
  - M3 Editor UX: `NavigationLink2DEditor` (Scene View anchor `Handles`, snap preview, `Undo`), `NavigationAgent2DEditor` (live PlayMode diagnostics and controls), and `SurfaceDebugDisplayMode.Links` / `Runtime` zero-GC Scene View Gizmos.
- **M4 — Dynamic World: Local Islands, Obstacles/Doors, Multi-Island A\* & Selective Invalidation (`ADR-007`):**
  - `SurfaceMobility` (`Static` vs `DynamicIsland`), `IslandTransform2D`, `NavigationIsland` (shared local `SurfaceGraph` + per-instance edge/subspan block counts and gravity-rotation validation), `DynamicBridgeConfig`/`DynamicBridgeEdge`/`DynamicBridgeBuilder`, `ObstacleBlocker2D` (`0 B GC` toggle & mid-subspan blocking), `WorldChangeFlags`/`WorldChangeRecord`/`WorldChangeSet`, and composite `DynamicNavigationWorld` (`FlushPendingUpdates`, `RebuildIsland`, `SetObstacleBlocking`).
  - Multi-island zero-GC A\* in `SurfacePathfinder`, island-local tracking via `IIslandTransformProvider` in `SurfacePathFollower`, and zero-GC selective `IsRemainingPathAffected`.
  - `SurfaceMobility.DynamicIsland` + `RequestLocalRebuild()` on `NavigationSurface2D`, `NavigationObstacle2D` component, batched `NavigationWorld2D.FlushDynamicUpdates()`, selective `PathInvalidated` in `NavigationAgent2D`, `Golden_08_DynamicPlatformsAndDoors.unity`, interactive gate door (`F`, `SampleDoorController2D`) + moving platform shuttle (`SampleMovingPlatform2D`) in `InteractiveShowcase.unity` (synced to `Samples~/InteractiveShowcase/`).
  - M4 Editor UX: `NavigationObstacle2DEditor`, `DynamicIsland` local-space & Prefab Mode bake support in `NavigationSurface2DEditor`, and `SurfaceDynamicGizmoRenderer`.
- **M5 — Scaling, PathRequestScheduler, Editor Window, CI & Release Packaging (`ADR-008`):**
  - Budgeted zero-GC `PathRequestScheduler` (`PathRequestPriority`, generational `PathRequestTicket`, `IPathRequestReceiver`, `IPathWorldResolver`, $O(1)$ coalescing per `RequesterId`, instant cancellation, request/time budgets, `PathSchedulerTelemetry`) and reflection-free `SurfaceGraph.EstimateMemoryBytes()` / `GraphMemoryEstimate` (`133.38 B/span`, `266.75 B/node`, `133.93 B/edge`).
  - `PathExecutionMode` (`Immediate` / `Scheduled`), `NavigationSettings2D`, `NavigationWorld2D` scheduler integration & `NavigationWorldTelemetrySnapshot`, double-buffered `NavigationAgent2D.IsPathPending` (`0 B GC/frame`), and `NavigationDebug2D` runtime telemetry overlay.
  - Main editor window **`Navigation2DWindow`** (`Window → AI → Navigation 2D` and `Tools → Platform Navigation 2D → Navigation 2D Window`, 4 tabs: `Surfaces & Baking`, `Agent Types & Areas`, `Diagnostics`, `Debug & Telemetry`) and `NavigationWorld2DEditor`.
  - GitHub Actions CI pipeline (`.github/workflows/ci.yml` + `.github/scripts/verify_package.py`) auditing manifest, `.asmdef` DAG, `CodingStandards.md`, layer boundaries, `.meta` GUIDs, and `Samples~` sync.
  - Published `M0–M5` benchmarks (`1000` simultaneous agents at `p50 = 0.7329 ms/frame` with `0 B GC/frame`; `500`-request burst peak reduced `12.71×` from `14.87 ms` to `1.17 ms` in `Scheduled(32)` mode) and `ReleaseCandidate_0.1.0_Report.md`.

### Changed
- Bumped package manifest (`package.json`) and assembly identity constants (`NavigationCoreInfo`, `NavigationUnityInfo`, `NavigationEditorInfo`, `NavigationSamplesInfo`) from `0.1.0-preview.1` to **`0.1.0`**.
- Updated `README.md` and `Documentation~/` (`index.md`, `InteractiveShowcase.md`) with full `v0.1.0` Quick Start, Dynamic World, `PathRequestScheduler`, Editor Window, `M0–M5` benchmarks, and Unity 6 compatibility matrix.

## [0.1.0-preview.1] - 2026-12-16

### Added
- Initial embedded UPM package manifest `NavMesh2D/Packages/com.platformnavigation2d/package.json` for Unity `6000.3` with zero third-party runtime dependencies (`com.unity.modules.physics2d` only).
- Mandatory C# 9.0 coding and documentation standards (`docs/architecture/CodingStandards.md`) and assembly layout with `PlatformNavigation2D.Samples` isolation (`docs/architecture/AssemblyLayout.md`).
- M0/M1.1 Geometry Foundation (`DirectedSurfaceSpan`, `SurfaceOrientationMath`, `ContourNormalizer`, `GeometryExtractor2D`, `Collider2DSourceAdapter`, `NavigationSurface2D`, Golden Scenes `01..05`, Debug Gizmos, `48/48` tests, `0 B GC/run`).
- Foundational Architecture Decision Records (`ADR-001`, `ADR-002`, `ADR-003`).
