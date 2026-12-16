# Release Candidate `v0.1.0` Verification Certificate — Platform Navigation 2D

- **Package:** `com.platformnavigation2d`
- **Target Release:** **`0.1.0`** (Issue `#43` — Sprint 5 Final RC QA Gate; final `package.json` version bump and public README/CHANGELOG packaging follow in `#44`)
- **Date:** `2026-12-16`
- **Verified Commit SHA:** `4c0b5f6` (all M0–M5 features `#1..#42`)
- **Unity Version:** `6000.3.10f1` (`WindowsEditor`, `Mono`)
- **Hardware:** `Intel(R) Core(TM) i7-14700KF / 31.9 GB RAM / Windows 11 Pro`
- **Final Release Gate Verdict:** **CERTIFIED PASS (`120/120` Unity tests PASS, `0` console errors/warnings, `verify_package.py` PASS)**

---

## 1. End-to-End Automated Test Results (Unity `6000.3.10f1`)

| Suite | Total | Passed | Failed | Skipped | Duration | Console Errors / Warnings |
|---|---:|---:|---:|---:|---:|---:|
| `PlatformNavigation2D.Tests.EditMode` | 100 | **100** | 0 | 0 | `19.41 s` | `0 / 0` |
| `PlatformNavigation2D.Tests.PlayMode` | 20 | **20** | 0 | 0 | `15.11 s` | `0 / 0` |
| **Combined Unity Test Runner** | **120** | **120** | **0** | **0** | **`34.52 s`** | **`0 / 0`** |

## 2. CI Package Audit (`.github/scripts/verify_package.py`)

Executed against the full repository including all new M5 tests and `.meta` files:

```text
[PASS] Package Manifest: package.json (com.platformnavigation2d@0.1.0-preview.1)
[PASS] Assembly Definitions & DAG: 7 .asmdef files (6 unique assemblies, DAG verified)
[PASS] C# CodingStandards & Layer Boundaries: 185 .cs files audited
[PASS] Unity .meta Integrity & GUID Uniqueness: 200 package entries, 200 .meta files, 200 unique GUIDs
[PASS] Samples Synchronization: 10 synced Samples files (.cs/.asmdef)

Package verification PASSED (0 errors).
```

> **Note for `#44` (`architect`):** Assembly version constants (`NavigationCoreInfo`, `NavigationUnityInfo`, `NavigationEditorInfo`, `NavigationSamplesInfo`) are already synchronized and verified at `"0.1.0"` by `PackageAssemblySmokeTests` and `PackageRuntimeSmokeTests`; `package.json` remains `"0.1.0-preview.1"` until `#44` performs the final release manifest bump.

---

## 3. Milestone-by-Milestone Certification Matrix (M0–M5 + Showcase)

| Milestone | Scope Verified | Evidence | Verdict |
|---|---|---|---|
| **M0 — Geometry Foundation** | `Collider2D` extraction (`Box`, `Polygon`, `Edge`, `Composite`), holes, mirrored negative scales, collinear merging, orientation/gravity (`ADR-001..003`), `Golden_01..05` | EditMode `Geometry/*` + `M0_ComplexPolygon224v` (`0 B GC`) | **PASS** |
| **M1 — Surface Graph & Static Bake** | Walkability/clearance filtering across 4 agent profiles, CSR topology invariants, `NavigationBakeAsset2D` deterministic hashing & `IsBakeStale`, `Golden_06` | EditMode `Graph/*`, `Serialization/*` | **PASS** |
| **M2 — Multi-Profile A\* Search** | Admissible A\* + exact O(V²) `DijkstraOracle` equivalence across deterministic + seeded fuzz queries, area masks & costs, `0 B GC/query` | EditMode `Search/SurfacePathfinderOracleTests`, `M2_PathfindingBaseline` (`0 B GC`) | **PASS** |
| **M3 — Off-Mesh Links & Traversal API** | `OffMeshLink2D`, `NavigationModifier2D`, `TraversalStateMachine`, `SurfacePathFollower`, `RepathScheduler`, `NavigationAgent2D` (Rigidbody2D-free), `Golden_07`, `InteractiveShowcase.unity` (Player + 4 NPCs) | EditMode `Search/OffMeshLinkOracleTests`, `Traversal/*`, PlayMode `NavigationAgent2DPlayModeTests`, `InteractiveShowcasePlayModeTests`, `M3` (`0 B GC/frame`) | **PASS** |
| **M4 — Dynamic World** | Shared local `SurfaceGraph` across `DynamicIsland` poses, pose-invariant local bake (translation + rotation), docking/undocking bridges without rebake, rotation slope filtering, `RebuildIsland()`, `ObstacleBlocker2D` (`0 B GC`), selective invalidation (`WorldChangeSet`), composite `DijkstraOracle`, `Golden_08_DynamicPlatformsAndDoors.unity` | EditMode `Dynamic/*`, PlayMode `DynamicWorldPlayModeTests`, `M4_DynamicUpdateBaseline` (`0 B GC`) | **PASS** |
| **M5 — Scheduler, Editor UX & Scaling** | `PathRequestScheduler` (priority FIFO, O(1) coalescence, cancellation, budgets, reentrancy, 1000 tickets `0 B GC`), `NavigationSettings2D`, `PathExecutionMode.Scheduled` (`IsPathPending`, double buffering, Stop/Destroy cancel), `NavigationDebug2D`, `Navigation2DWindow` (4 tabs + scene diagnostics), `SurfaceGraph.EstimateMemoryBytes()`, `10/100/500/1000` agent scaling + 500-request burst | EditMode `Search/PathRequestSchedulerTests`, `Debug/Navigation2DWindowSmokeTests`, PlayMode `ScheduledPathfindingPlayModeTests`, `M5ScalingBenchmarkTests` | **PASS** |

---

## 4. Golden Scenes & Interactive Showcase Inventory (`9/9` Verified)

1. `Golden_01_FlatAndSlopes.unity` — **PASS** (EditMode geometry + 4 profiles)
2. `Golden_02_StepsAndGaps.unity` — **PASS** (EditMode geometry + 4 profiles)
3. `Golden_03_LowCeilingAndNarrowCorridor.unity` — **PASS** (EditMode geometry + clearance + 4 profiles)
4. `Golden_04_WallAndCeilingWrap.unity` — **PASS** (EditMode geometry + crawler wrap + 4 profiles)
5. `Golden_05_ComplexPolygonAndHoles.unity` — **PASS** (EditMode geometry + hole nesting + 4 profiles)
6. `Golden_06_ExtendedCollidersAndOneWay.unity` — **PASS** (EditMode `EdgeCollider2D`, `CompositeCollider2D`, `PlatformEffector2D` + PlayMode)
7. `Golden_07_TraversalLinksAndDrops.unity` — **PASS** (EditMode Dijkstra across links + PlayMode)
8. `Golden_08_DynamicPlatformsAndDoors.unity` — **PASS** (EditMode shared bake + PlayMode docking, door selective invalidation, bridge retraction, `0 B GC` flush)
9. `InteractiveShowcase.unity` (`Assets/Samples/...` & synced `Samples~/InteractiveShowcase/`) — **PASS** (PlayMode Player + 4 NPC archetypes + `Door_LowerGate` + `MovingPlatform_DynamicIsland` + strict UPM isolation)

---

## 5. Performance & Memory Certification Summary (`M0–M5`)

Full benchmark dataset: [Benchmarks/results/M5_Scaling_2026-12-16.md](../../Benchmarks/results/M5_Scaling_2026-12-16.md)

| Metric | Result (`Unity 6000.3.10f1`, WindowsEditor `Mono`) | GC Alloc |
|---|---:|---:|
| **Steady-State Following — `10` agents** | `p50 = 0.0065 ms/frame`, `p99 = 0.0619 ms/frame` | **`0 B/frame`** |
| **Steady-State Following — `100` agents** | `p50 = 0.0652 ms/frame`, `p99 = 0.1879 ms/frame` | **`0 B/frame`** |
| **Steady-State Following — `500` agents** | `p50 = 0.3597 ms/frame`, `p99 = 0.5136 ms/frame` | **`0 B/frame`** |
| **Steady-State Following — `1000` agents** | `p50 = 0.7329 ms/frame`, `p99 = 1.0531 ms/frame` | **`0 B/frame`** |
| **`500`-Request Burst — `Immediate` (1 frame)** | `14.8668 ms` single-frame spike (`500/500 Complete`) | **`0 B`** |
| **`500`-Request Burst — `Scheduled` (`32/frame`)** | `p50 = 0.9342 ms`, `peak = 1.1693 ms` (**`12.71×` reduction**) | **`0 B`** |
| **`PathRequestScheduler` — `1000` tickets** | `1000/1000 Complete`, strict priority FIFO & O(1) coalescence | **`0 B`** |
| **Dynamic World (`M4` Idle / Door / Island Move)** | `p50 = 0.0000 / 0.0008 / 0.0069 ms` | **`0 B`** |
| **`SurfaceGraph` Memory Density (`240` nodes / `478` edges)** | `64,020 B` (`62.52 KB`), `133.38 B/span`, `266.75 B/node`, `133.93 B/edge` | Reflection-free |

---

## 6. Engineering Constraints Compliance (Plan Section 16 & ADR-008)

- **Zero external runtime dependencies:** Only `com.unity.modules.physics2d` (`verify_package.py` PASS).
- **Zero reflection in hot paths:** Verified across `Core` search, scheduling, invalidation, and `EstimateMemoryBytes()`.
- **Strict layer isolation:** `Core` -> zero `UnityEngine.MonoBehaviour`/`Collider2D`/`UnityEditor` refs; `Runtime` -> zero `Editor` refs; `Library/Editor` -> zero `Samples` refs (`verify_package.py` + `PackageAssemblySmokeTests` PASS).
- **Zero steady-state GC allocations:** Enforced by hard NUnit assertions across `M0`, `M2`, `M3`, `M4`, and `M5` (`10 / 100 / 500 / 1000` agents, `1000` scheduler tickets, `500`-request burst).
- **Unity `6000.3.10f1` verified:** Clean compilation, `120/120` tests PASS, `0` console errors/warnings.

**Sign-off:** Ready for `#44` (`architect` final `v0.1.0` manifest bump, README/Docs benchmark tables, and `CHANGELOG.md`).
