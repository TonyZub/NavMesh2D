# Sprint 4 Verification Report — M4 Dynamic World QA Gate

- **Issue:** `#37` (`[S4-P4] Финальный QA Gate Спринта 4 (M4 Dynamic World): мульти-островной Dijkstra, двери/платформы и M4 Benchmark`)
- **Milestone:** **M4 — Dynamic World (Rigid Islands, Dynamic Bridges, Obstacles & Selective Invalidation)**
- **Date:** `2026-12-16`
- **Verified Commit SHA:** `0d7cb43`
- **Unity Version:** `6000.3.10f1` (`WindowsEditor`, `Mono`)
- **Verdict:** **PASS (107/107 tests green, 0 errors, 0 warnings)**

## 1. Test Execution Summary

| Test Suite | Total | Passed | Failed | Skipped | Duration | Console Errors / Warnings |
|---|---:|---:|---:|---:|---:|---:|
| `PlatformNavigation2D.Tests.EditMode` | 92 | **92** | 0 | 0 | `10.27 s` | `0 / 0` |
| `PlatformNavigation2D.Tests.PlayMode` | 15 | **15** | 0 | 0 | `12.19 s` | `0 / 0` |
| **Total** | **107** | **107** | **0** | **0** | **`22.46 s`** | **`0 / 0`** |

## 2. M4 Verification Coverage Matrix

| Requirement (ADR-007 / `#37`) | Test Coverage | Status |
|---|---|---|
| Composite Multi-Island Dijkstra Oracle (`100%` cost optimality) | `DijkstraOracle.Solve(DynamicNavigationWorld, ...)` + `MultiIslandAStar_DeterministicAndSeededFuzz_MatchesCompositeDijkstraOracle100Percent` (deterministic teleport non-metric fallback + 80 seeded fuzz mutations across docking, doors, island deactivation) | **PASS** |
| Shared Local `SurfaceGraph` across multiple `DynamicIsland` poses & obstacle isolation | `SharedLocalGraph_TwoDynamicIslandsAtDifferentPoses_TransformsPointsAndIsolatesObstacles` + `Golden08Scene_EditModeValidation_HasStaticDynamicIslandsSharedBakeAndObstacle` | **PASS** |
| Pose-invariant `DynamicIsland` local bake hash (translation + Z-rotation) | `SharedLocalGraph_TwoDynamicIslandsAtDifferentPoses_TransformsPointsAndIsolatesObstacles` (caught real 1-ULP `lossyScale` rotation bug, fixed by `unity` in `0d7cb43`) | **PASS** |
| Docking / undocking bridges without rebaking `SurfaceGraph` | `DynamicIsland_DockingAndUndocking_CreatesAndRemovesBridgesWithoutRebake` + PlayMode `Golden08_MovingPlatformDocks_OpensPathAndAgentCrossesWithoutRebake` | **PASS** |
| Rotation slope filtering (`GroundOnly` 60° tilt -> invalid, 0° -> restored) | `DynamicIsland_RotationSlopeFiltering_DisablesSteepPlatformAndRestoresWhenLeveled` | **PASS** |
| Local `RebuildIsland()` isolation | `DynamicIsland_LocalRebuildIsland_ReplacesOnlyTargetIslandAndUpdatesConnectivity` | **PASS** |
| `ObstacleBlocker2D` toggling & `0 B GC` | `ObstacleBlocker2D_StationaryToggle_TogglesBypassAndAllocatesZeroBytesAfterWarmup` + PlayMode `Golden08_PlayModeFlushDynamicUpdates_IdleAndStationaryDoorToggleAllocateZeroGc` | **PASS** |
| Selective invalidation (`WorldChangeSet` / `IsRemainingPathAffected`) | `SelectiveInvalidation_RightSideChange_InvalidatesAffectedAgentOnlyAndHandlesUnreachable` + PlayMode `Golden08_DoorClosedAndOpened_InvalidatesAffectedAgentOnlyAndResumesOrBypasses` (`agentA` invalidated & bypasses / ground-only pauses & resumes, distant `agentB` receives `0` invalidations) | **PASS** |
| Mid-walk island deactivation safety (`RetractableBridge`) | PlayMode `Golden08_RetractableBridgeDeactivatedMidWalk_SafelyRecoversWithoutExceptions` (0 exceptions, finite pose, safe replan) | **PASS** |
| Updated `InteractiveShowcase.unity` & `Samples~/InteractiveShowcase/` sync | PlayMode `InteractiveShowcaseScene_LoadsAndSimulatesAllFourNpcArchetypesWithoutErrors` (`Door_LowerGate`, `MovingPlatform_DynamicIsland` movement, player + 4 NPCs) + EditMode `ShowcasePackageIsolation_LibraryHasZeroSampleReferencesAndUpmExportIsValid` | **PASS** |
| M4 Benchmark Baseline (`0 B GC` idle & door toggle) | `DynamicWorldBenchmarkTests` (`IdleFlush`, `DoorToggle`, `IslandMove`, `MultiIslandAStar` all `0 B GC`, `p99 <= 0.0061 ms`) | **PASS** |

## 3. Defects Caught & Resolved During QA Gate

1. **Bug (Fixed in `0d7cb43` by `unity`):** `Collider2DSourceAdapter.ResolveColliderMatrix` (`Runtime/Unity/Adapters/Collider2DSourceAdapter.cs`) read `localSpaceRoot.lossyScale` when extracting `DynamicIsland` colliders. Rotating a root `Transform` (e.g. `Quaternion.Euler(0, 0, 12)`) introduced 1-ULP float drift (`0.99999994f`) from Unity's matrix decomposition, causing bit-exact `BakeHashCalculator.WriteFloat` to produce a mismatched `SourceInputHash` and flipping `NavigationSurface2D.IsBakeStale` to `true` on rotated `DynamicIsland` surfaces (violating ADR-007 section 3.1.1).
   - **Resolution:** `unity` replaced `lossyScale` with exact ancestor-chain `ComputeExactHierarchyScale2D` (`0d7cb43`). Re-verified in Unity 6: `92/92 EditMode + 15/15 PlayMode = 107/107` PASS.

## 4. Benchmark Summary (M4 + M0/M2/M3 Regressions)

Full report: [Benchmarks/results/M4_Baseline_2026-12-16.md](../../Benchmarks/results/M4_Baseline_2026-12-16.md)

| Benchmark | p50 | p95 | p99 | GC Alloc |
|---|---:|---:|---:|---:|
| `M4_IdleFlush` (`n=1000`) | `0.0000 ms` | `0.0001 ms` | `0.0002 ms` | **`0 B`** |
| `M4_DoorToggle` (`n=1000`) | `0.0008 ms` | `0.0008 ms` | `0.0009 ms` | **`0 B`** |
| `M4_IslandMove` (`n=500`) | `0.0045 ms` | `0.0048 ms` | `0.0061 ms` | **`0 B`** |
| `M4_MultiIslandAStar` (`n=500`) | `0.0035 ms` | `0.0051 ms` | `0.0059 ms` | **`0 B`** |
| `M3_SteadyStateFollowing` (`100` agents) | `0.0651 ms/frame` | `0.0781 ms/frame` | `0.0957 ms/frame` | **`0 B`** |
| `M2_PathfindingBaseline` (`1000` queries) | `0.0211 ms` | `0.0491 ms` | `0.0591 ms` | **`0 B`** |
| `M0_ComplexPolygon224v` (`500` runs) | `0.6447 ms` | `0.6950 ms` | `0.7822 ms` | **`0 B`** |

## 5. Artifacts Added / Updated

- `NavMesh2D/Packages/com.platformnavigation2d/Tests/EditMode/Search/DijkstraOracle.cs` (composite `DynamicNavigationWorld` oracle)
- `NavMesh2D/Packages/com.platformnavigation2d/Tests/EditMode/Dynamic/DynamicNavigationWorldTests.cs`
- `NavMesh2D/Packages/com.platformnavigation2d/Tests/EditMode/Dynamic/DynamicWorldBenchmarkTests.cs`
- `NavMesh2D/Packages/com.platformnavigation2d/Tests/EditMode/Traversal/NavigationModifierAndShowcaseIsolationTests.cs` (`Samples~/InteractiveShowcase` M4 sync check)
- `NavMesh2D/Packages/com.platformnavigation2d/Tests/PlayMode/DynamicWorldPlayModeTests.cs`
- `NavMesh2D/Packages/com.platformnavigation2d/Tests/PlayMode/InteractiveShowcasePlayModeTests.cs` (`Door_LowerGate` & `MovingPlatform_DynamicIsland` runtime verification)
- `Benchmarks/scenarios/M4_DynamicUpdateBaseline.md`
- `Benchmarks/results/M4_Baseline_2026-12-16.md`
- `docs/qa/Sprint4_Verification_Report.md`
- `docs/qa/README.md`
