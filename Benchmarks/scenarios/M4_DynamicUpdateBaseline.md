# Benchmark Scenario — M4 Dynamic World Update Baseline

- **Scenario ID:** `M4_DynamicUpdateBaseline`
- **Milestone:** `M4 (Sprint 4 — Dynamic World: Islands, Obstacles & Selective Invalidation)`
- **Deterministic Seed:** `20260004`
- **Automated Test:** `PlatformNavigation2D.Tests.EditMode.Dynamic.DynamicWorldBenchmarkTests.Benchmark_M4DynamicUpdateBaseline_RecordsQuantilesAndEnforcesZeroGcOnIdleAndDoorToggle`
- **Companion PlayMode Check:** `PlatformNavigation2D.Tests.PlayMode.DynamicWorldPlayModeTests.Golden08_PlayModeFlushDynamicUpdates_IdleAndStationaryDoorToggleAllocateZeroGc`

## World Topology

- `1` static island (`4` disconnected platforms: left shore, right corridor, far outpost, distant isolated platform).
- `4` `SurfaceMobility.DynamicIsland` rigid islands (`1` moving dock/undock shuttle platform, `1` static-pose bridge island, `2` auxiliary floating islands sharing one local `SurfaceGraph`).
- `4` stationary `ObstacleBlocker2D` door/gate blockers registered across the world.
- Total composite world size when docked: `5` islands, `16` base nodes, `8` active dynamic inter-island bridge edges.

## Measured Workloads

1. **Idle Flush (`IdleFlush`):** `100` warmup + `1000` measured calls to `DynamicNavigationWorld.FlushPendingUpdates()` with zero pending transforms or obstacle changes. Hard assertion: **`0 B` total GC**.
2. **Stationary Door Toggle (`DoorToggle`):** `100` warmup + `1000` measured cycles of `SetObstacleBlocking(doorId, !blocking)` + `FlushPendingUpdates()`. Hard assertion: **`0 B` total GC**.
3. **Moving Island Dock/Undock (`IslandMove`):** `100` warmup + `500` measured cycles of `UpdateIslandTransform(movingIslandId, pose)` alternating between docked and undocked poses + `FlushPendingUpdates()` (triggers incremental dynamic bridge rebuild + obstacle refresh). Measures `p50/p95/p99/max` ms and total GC bytes.
4. **Multi-Island A\* Query (`MultiIslandAStar`):** `100` warmup + `500` deterministic cross-island `SurfacePathfinder.FindPath(world, ...)` queries crossing dynamic bridges. Hard assertion: **`0 B` total GC**.

## Pass Criteria (ADR-007 & Plan Section 16)

- `IdleFlush`: `totalGC == 0 B`.
- `DoorToggle`: `totalGC == 0 B`.
- `MultiIslandAStar`: `totalGC == 0 B`, `500/500` `PathStatus.Complete`.
- PlayMode `NavigationWorld2D.FlushDynamicUpdates()` on `Golden_08_DynamicPlatformsAndDoors.unity`: `0 B GC` on both idle frames and stationary `NavigationObstacle2D.IsBlocking` toggles.
