# Live PlayMode FPS Drop & Stutter Investigation — `InteractiveShowcase.unity`

- **Date:** `2026-12-17`
- **Unity Version:** `6000.3.10f1` (`WindowsEditor`, `Mono`, URP 2D `UniversalRenderPipelineAsset`)
- **Scene:** `Assets/Samples/PlatformNavigation2D/Scenes/InteractiveShowcase.unity` (commit `10ff8d5`)
- **Hardware:** `Intel(R) Core(TM) i7-14700KF / 31.9 GB RAM / Windows 11 Pro`
- **Method:** Live Unity 6 Editor PlayMode profiling via `Unity.Profiling.ProfilerRecorder` across `6` full `2.50 s` real-time scenarios (`~1,700` frames each, `> 10,000` frames total), a `6`-phase subsystem ablation study (`GC Allocated In Frame` & `PlayerLoop`), and per-method `Stopwatch` + `GC.GetAllocatedBytesForCurrentThread()` micro-benchmarks.

---

## 1. Captured Live Unity Editor State (User's Active Environment)

| Setting / Window | Observed Live Value |
|---|---|
| Open `EditorWindow`s | `Game` (`1631×856`, focused), `Hierarchy`, `Inspector` (`513×856`), `Console`, `Scene` (docked tab), `Project`, `Animation`, `Animator`, `MCP for Unity` |
| `Selection.activeObject` | `Showcase_Agent_GroundWalker` (`NavigationAgentType2D`) |
| `QualitySettings` | `Level = 0 (Very Low)`, **`vSyncCount = 0`**, `GameView.vSyncEnabled = False`, `Application.targetFrameRate = -1` |
| Physics & Timing | `Time.fixedDeltaTime = 0.02 s (50 Hz)`, `Time.maximumDeltaTime = 0.333 s`, `Physics2D.simulationMode = FixedUpdate`, `autoSyncTransforms = False` |
| Render Pipeline | `UniversalRP` (`m_UseSRPBatcher = True`, `m_SupportsHDR = True`, `m_RenderScale = 1.00`), **`0` `Light2D` / `Volume`**, **`45` `SpriteRenderer`s on `URP/2D/Sprite-Lit-Default`** (`BG_Cavern_NearMist` `Tiled` `56×4.2`, `BG_Cavern_Far` `56×24`, `BG_Cavern_Mid` `56×20`) |
| `SurfaceDebugSettings` | `IsEnabled = True`, `DisplayMode = Geometry`, `ShowSpanIds = True`, `ShowOutwardNormals = True`, `ShowUnselectedSurfaces = True` (`52` baked spans) |

---

## 2. Live PlayMode Measurements (`2.50 s` Real-Time per Scenario, Real Run + 4 Jumps)

| Scenario | Frames (`2.5s`) | `MainThread` avg / p95 / p99 / **max** (`ms`) | `PlayerLoop` avg / **max** (`ms`) | `BehUpd` / `LateUpd` / `Phys2D` / `UGUI` avg (`ms`) | `GC/Frame` avg / max (`B`) | `GC.Collect` Spikes (`max ms`) | `PathCalc` (`Complete` / `Unreach`) | `ObjChg` / `GeoVerΔ` |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| **A. Idle (`Patrol`, `FullArena`)** | `1722` | `1.45 / 1.70 / 2.03 / 2.62` | `0.56 / 2.41` | `0.04 / 0.03 / 0.00 / 0.01` | `30,261 / 197,301` | `0` (`0.00`) | `3` (`3 / 0`) | `0 / 0` |
| **B. Move+Jump (`Patrol`, `FullArena`)** | `1713` | `1.46 / 1.62 / 2.02 / 10.78` | `0.58 / 9.57` | `0.03 / 0.03 / 0.00 / 0.01` | `30,027 / 56,894` | **`2` (`4.61`)** | `2` (`2 / 0`) | `0 / 0` |
| **C. Move+Jump (`Patrol`, `FollowPlayer`)** | `1699` | `1.47 / 1.87 / 2.13 / 2.43` | `0.55 / 0.97` | `0.03 / 0.03 / 0.00 / 0.01` | `31,585 / 80,002` | `0` (`0.00`) | `4` (`4 / 0`) | `0 / 0` |
| **D. Move+Jump (`ChasePlayer`, `FullArena`)** | `1784` | `1.40 / 1.62 / 2.06 / 11.08` | `0.51 / 9.90` | `0.03 / 0.02 / 0.00 / 0.00` | `30,871 / 59,082` | **`1` (`4.95`)** | **`305` (`9 / 296`)** | `0 / 0` |
| **E. Move+Jump (`ChasePlayer`, `Player` in Inspector)** | `1746` | `1.43 / 1.72 / 2.17 / 12.11` | `0.52 / 10.58` | `0.03 / 0.02 / 0.00 / 0.00` | `30,677 / 109,948` | **`2` (`4.59`)** | **`370` (`7 / 363`)** | `0 / 0` |
| **F. Move+Jump (`ChasePlayer`, `Navigation2DWindow` Open)** | `1087` | **`2.30 / 2.83 / 3.17 / 3.54`** | `0.56 / 1.06` | `0.04 / 0.03 / 0.00 / 0.00` | **`46,798 / 75,768`** | `0` (`0.00`) | **`294` (`6 / 288`)** | `0 / 0` |

### Subsystem Ablation Study (`60` Measured Frames Each, Live PlayMode)

| Phase | `MainThread` avg / max (`ms`) | `PlayerLoop` avg (`ms`) | `GC Allocated In Frame` (`B/frame`, `allocs/frame`) |
|---|---:|---:|---:|
| `1_Baseline_AllOn` | `1.32 / 1.56` | `0.47` | `29,849 B` (`455`) |
| `2_NoHudCanvas` | `1.30 / 1.62` | `0.44` | `29,888 B` (`456`) |
| `3_NoHud_NoWorldBadges` | `1.33 / 2.07` | `0.42` | `33,071 B` (`455`) |
| `4_NoHud_NoBadges_NoNPCs_NoPlayer` | `1.28 / 1.84` | `0.41` | **`31,019 B` (`451`)** |
| `5_AllOn_GameViewGizmosON` | `1.40 / 2.08` | `0.52` | `31,241 B` (`456`) |
| `6_AllOn_PlayerSelected_GameViewGizmosON` | `1.39 / 2.02` | `0.51` | `30,778 B` (`455`) |

### Per-Method Micro-Benchmarks (Live PlayMode, `Stopwatch` + `GC.GetAllocatedBytesForCurrentThread`)

- `NavigationWorld2D.FlushDynamicUpdates()` with `MovingPlatform_DynamicIsland` moving every frame (`200` calls): **`0.0350 ms/call`**, **`0 B GC`**.
- `SampleShowcaseHud.RefreshHudLabels()` (`100` calls): **`0.0052 ms/call`**, **`0 B GC`**.
- `SampleRuntimePathVisualizer2D.RefreshAllPathLines()` (`100` calls): **`0.0016 ms/call`**, **`0 B GC`**.
- `NavigationSurface2D.IsBakeStale` (`2` surfaces, `100` calls): **`0.057 ms/call`** (`0 B GC`, called twice per `OnGUI` cycle on `Navigation2DWindow` `Surfaces & Baking` tab).
- `MCPForUnity` `EditorApplication.update`: `TransportCommandDispatcher.ProcessQueue = 0.0004 ms (0 B)`, `EditorStateCache.OnUpdate = 0.0015 ms (0 B)`.

---

## 3. Ranked Root Causes & Recommended Fixes

### 1. [HIGH — Core Runtime Bug] `RepathScheduler` Debounce Bypass When `hasValidPath == false` (`ChasePlayer` A\* Storm on Jumps)
- **Location:** `Runtime/Core/Traversal/RepathScheduler.cs:236-240`
- **Confirmed Evidence:** In `ChasePlayer` mode during player running and jumping (`Scenarios D/E/F`), A\* path calculations explode **`150×`** from `2–4` queries (`Patrol`) to **`305–370` queries in `2.5 s` (`122–148 A*/sec`)**, of which **`97–98%` (`296–363`) return `Unreachable`** (`NPC_WallCeilingCrawler=124`, `NPC_HeavyBrute=124`, `NPC_GroundWalker=80`, `NPC_AgileJumper=42`).
- **Why:** Line 238 checks `&& hasValidPath` before enforcing `MinRepathIntervalSeconds` (`0.25 s`). Whenever the player jumps/climbs onto an island unreachable for a given NPC (or above projection distance), `hasValidPath` turns `false`, completely disabling the `0.25 s` debounce and re-running synchronous A\* on every `0.25 m` movement of the player.
- **Recommended Fix (`core`):** Remove `&& hasValidPath` from the `MinRepathIntervalSeconds` guard in `RepathScheduler.ShouldRepathNow` (explicit topology invalidations already set `_isForced = true` via `ForceRepath()`, which bypasses the timer cleanly).

### 2. [HIGH — Editor Playtest Stutter & Frame Pacing] Uncapped Editor VSync (`~700 FPS`) Amplifying `30 KB/frame` URP/Editor GC Into `1 Hz` Stop-the-World Spikes + `50 Hz` Physics vs `unscaledDeltaTime` Camera Desync
- **Confirmed Evidence:**
  - The ablation study (`Phase 1` vs `Phase 4`) proves **`PlatformNavigation2D` + all Showcase scripts/UI/NPCs/Player cost only `0.06 ms/frame` (`60 µs`) and `~0 B` steady-state GC**.
  - However, Unity 6 Editor + URP RenderGraph / GameView allocates **`~30 KB/frame` (`~455 allocs/frame`)** unconditionally. Because `vSyncCount = 0` (`GameView.vSyncEnabled = False`), the Editor runs at **`~680–710 FPS`**, generating **`~21 MB/sec`** of managed garbage and firing **`GC.Collect` (`4.61–4.95 ms`) every ~1.2 seconds**, spiking `MainThread` from **`1.4 ms` to `10.8–12.1 ms` (`8.5×` frame-time jump)** right during movement/jumps (`Scenarios B, D, E`).
  - Compounding visual judder during movement/jumps: `SampleShowcaseCamera2D.LateUpdate()` (`line 110`) steps `SmoothDamp` and parallax (`BG_Cavern_Mid`, `BG_Cavern_NearMist`) with **unclamped `Time.unscaledDeltaTime`**, while `Player` `Rigidbody2D` uses `50 Hz` `FixedUpdate` (`0.02 s`) + `RigidbodyInterpolation2D.Interpolate` (scaled `Time.deltaTime`) and switches `gravityScale = 0f <-> 2.6f` on stop/start (`SamplePlayerController2D.cs:563,568`). Any `10–12 ms` GC spike causes camera/parallax to lurch disproportionately (`CamJitter = 1` observed in `Scenario C`).
- **Recommended Fix (`unity` + Playtest Config):**
  1. In `SampleShowcaseCamera2D.LateUpdate()`, replace `Time.unscaledDeltaTime` with `Mathf.Min(Time.deltaTime, 0.05f)` (aligned with `Rigidbody2D` interpolation time and clamped against GC spikes).
  2. Recommend / enable **GameView VSync** (`vSyncCount = 1` in `QualitySettings` or GameView toolbar) during Editor playtests (cuts Editor/URP GC rate `11×` from `21 MB/s` to `1.8 MB/s` and eliminates `50 Hz` vs `700 Hz` micro-tearing).

### 3. [MEDIUM — Editor UX] `Navigation2DWindow` `Surfaces & Baking` Tab Adds `+0.87 ms/frame` (`-38%` FPS) & `+16 KB/frame` GC When Open
- **Location:** `Editor/Windows/Navigation2DWindow.cs:309-347` (`DrawSurfaceRow` -> `ResolveSurfaceStatusLabel` -> `surface.IsBakeStale`)
- **Confirmed Evidence:** Opening `Navigation2DWindow` (`Scenario F`) increased `MainThread` from `1.43 ms` to **`2.30 ms` (`+61%` frame time)** and `GC/Frame` from `30.7 KB` to **`46.8 KB/frame` (`+52%` GC)** due to uncached `IsBakeStale` (`0.057 ms/call` × Layout + Repaint) and per-repaint IMGUI string allocations.
- **Recommended Fix (`editor`):** Cache `IsBakeStale` per `NavigationSurfaceSceneDrawer.GeometryVersion` (and skip stale-hash recomputation during PlayMode), plus cache formatted row strings.

### 4. [LOW — GPU Overdraw / Spec Compliance] All `45` Scene Sprites Use `URP/2D/Sprite-Lit-Default` With `0` `Light2D` Components
- **Confirmed Evidence:** `45/45` `SpriteRenderer`s (including full-screen `BG_Cavern_Far` `56×24`, `BG_Cavern_Mid` `56×20`, and `Tiled` `BG_Cavern_NearMist` `56×4.2`) use `Universal Render Pipeline/2D/Sprite-Lit-Default` with `0` `Light2D` in the scene (`drawCalls = 60`, `batches = 57`), despite `ShowcaseArtAndUxSpec.md` section 1.1 specifying Unlit `Sprites/Default`.
- **Recommended Fix (`unity`):** Switch showcase `SpriteRenderer` materials to `URP/2D/Sprite-Unlit-Default` / `Sprites/Default` to reduce fragment shader cost on overlapping full-screen backgrounds and lower GPU frame times on weaker GPUs.

---

## 4. Hypotheses Ruled Out by Live Data

- **`ObjectChangeEvents.changesPublished` / `NavigationSurfaceSceneDrawer.GeometryVersion`:** Confirmed **`0`** events and **`GeoVerDelta = 0`** across all `>10,000` live PlayMode frames — `SurfaceDebugGeometryCache` is **not** invalidated by player/NPC/platform motion in PlayMode.
- **`NavigationWorld2D` / `NavigationAgent2D` / `Sample*` runtime CPU & GC:** Total combined cost of all package + showcase scripts is **`0.06 ms/frame`** and **`~0 B/frame` GC** (proven by 6-phase ablation).
- **`MCPForUnity` bridge `EditorApplication.update`:** `0.0019 ms/call`, `0 B GC`.
- **`Player` selected in `InspectorWindow` (`Scenario E`):** Negligible direct CPU delta (`1.43 ms` vs `1.40 ms`), though it can trigger extra Inspector repaints if folded open on large arrays.

> **Environment Note:** During the final auxiliary floating-`SceneView` test (`Phase0..2`), the local `MCPForUnity` HTTP server was restarted (`OnHttpServerToggleClicked` in `Editor.log`), closing the MCP SSE session before `manage_editor(stop)` could be sent; the profiling callback self-unhooked and restored `SurfaceDebugSettings` / camera / `targetFrameRate` after `5.25 s`, and all primary datasets (`Scenarios A–F`, `6`-phase ablation, per-method micro-benchmarks) were already captured cleanly with `0` console errors. Please ensure PlayMode is exited in Unity Editor if still active.

---

## 5. Post-Fix Verification (`Before vs After` — Sprint 8 QA Gate `#57`)

- **Verification Date:** `2026-12-17`
- **Verified Commits:**
  - `#54` (`adbdbf6`, `core`): Enforce `MinRepathIntervalSeconds` debounce in `RepathScheduler.ShouldRepathNow` when `hasValidPath == false`.
  - `#55` (`281351a`, `editor`): Cache `IsBakeStale` (by `GeometryVersion` / PlayMode skip) and formatted row strings in `Navigation2DWindow` and `NavigationSurface2DEditor`.
  - `#56` (`8a6b98f`, `unity`): Sync `SampleShowcaseCamera2D.LateUpdate()` to `Mathf.Min(Time.deltaTime, 0.05f)`, set `QualitySettings` `vSyncCount = 1` + `globalTextureMipmapLimit = 0`, switch all `45` showcase `SpriteRenderer`s & prefabs to Unlit `Sprites/Default`, sync `Samples~/InteractiveShowcase/`.
  - `#58` (`d013d3c`, `core`): Add `RepathScheduler.RequestDebouncedRepath()` preserving pending unblock retries across stationary `RequestDestination(...)` calls. *(Discovered during `#57` intermediate live profiling on `8a6b98f`.)*
  - `#59` (`9c5297b`, `unity`): Route `NavigationAgent2D.CheckGraphInvalidation()` `waitingForUnblock` (`!hasUsablePath`) through `RequestDebouncedRepath()` without emitting `PathInvalidated`, and align showcase NPCs to `_minRepathIntervalSeconds = 0.25 s`.
- **Unity Version & Protocol:** `6000.3.10f1` (`WindowsEditor`), `InteractiveShowcase.unity` live PlayMode (`0.35 s` warmup + `2.50 s` measured per scenario, real run + 4 jumps, **no** floating `SceneView` created).

### 5.1 Static Environment Audit (`Before 10ff8d5` vs `After 9c5297b`)

| Check | Before (`10ff8d5`) | After (`9c5297b`) | Status |
|---|---|---|---|
| `QualitySettings` (`Level` / `vSyncCount` / `globalTextureMipmapLimit`) | `0` / `0` / default | `3` / **`1`** / **`0`** | **PASS** |
| Showcase `SpriteRenderer` Shaders (`45` total) | `45/45` `URP/2D/Sprite-Lit-Default` | **`45/45` `Sprites/Default`** (`0` Lit) | **PASS** |
| Draw Calls / Batches / SetPass (FullArena) | `60 / 57 / —` | **`37–39 / 35–36 / 27–28`** (`-35%..-48%`) | **PASS** |
| Showcase NPC `MinRepathIntervalSeconds` | `0.15 s` (`4` NPCs) | **`0.25 s`** (`4` NPCs) | **PASS** |
| `SampleShowcaseCamera2D.LateUpdate` delta | Unclamped `Time.unscaledDeltaTime` | **`Mathf.Min(Time.deltaTime, 0.05f)`** | **PASS** |

### 5.2 Secondary Root Cause Caught During Intermediate Verification (`8a6b98f` → `#58`/`#59`)

Initial post-fix live profiling on `8a6b98f` confirmed `#55` and `#56` passed, while revealing a **secondary debounce bypass** in `ChasePlayer`:
- `MovingPlatform_DynamicIsland` emits `WorldChangeFlags.BridgesChanged` `~11–25×/s` while oscillating.
- For any NPC already in `PathStatus.Unreachable` (`waitingForUnblock == true`), `SurfacePathFollower.IsRemainingPathAffected` matched `OpeningFlags` (`BridgesChanged`) and `NavigationAgent2D.CheckGraphInvalidation()` called `_repathScheduler.ForceRepath()`, bypassing `MinRepathIntervalSeconds`.
- **Observed on `8a6b98f`:** `PathCalc = 98–194` in `2.50 s` (`NPC_WallCeilingCrawler`: `PathInvalidated = 28`, `PathCalc = 44`).
- **Resolved by `#58` (`d013d3c`) + `#59` (`9c5297b`):** `PathInvalidated = 0` for waiting-for-unblock agents, and `PathCalc` dropped cleanly to the exact theoretical `0.25 s` debounce ceiling (`<= 10` per NPC, **`35–40` total across all 4 NPCs**).

### 5.3 Live PlayMode `Before vs After` Comparison (`2.50 s` Real-Time, Real Run + 4 Jumps)

| Scenario (`2.50 s`) | Metric | Before (`10ff8d5`) | After (`9c5297b`) | Delta |
|---|---|---:|---:|---:|
| **A. Idle (`Patrol`, `FullArena`)** | `MainThread` avg / p95 / max (`ms`) | `1.45 / 1.70 / 2.62` | **`1.29 / 1.53 / 2.39`** | **`-11%`** avg |
| | `GC/Frame` avg (`B`) / `GC.Collect` | `30,261` / `0` | **`17,162`** / **`0`** | **`-43%` GC** |
| **B. Move+Jump (`Patrol`, `FullArena`)** | `MainThread` avg / p95 / max (`ms`) | `1.46 / 1.62 / 10.78` | **`1.30 / 1.58 / 2.57`** | **`-11%`** avg, **`-76%`** max |
| | `GC/Frame` avg (`B`) / `GC.Collect` | `30,027` / `2 (4.61 ms)` | **`17,162`** / **`0 (0.00 ms)`** | **`-43%` GC**, **`0` spikes** |
| **C. Move+Jump (`Patrol`, `FollowPlayer`)** | `MainThread` avg / p95 (`ms`) | `1.47 / 1.87` | **`1.34 / 1.58`** | **`-9%`** avg, **`-16%`** p95 |
| | `Draw / Batch` / `CamJitter` | `60 / 57` / `1` | **`31 / 28`** / **`0`** | **`-48%` draws**, **`0` jitter** |
| **D. Move+Jump (`ChasePlayer`, `FullArena`)** | **`PathCalc` (`Complete / Unreach` / `Inv`)** | **`305` (`9 / 296`)** | **`35` (`14 / 21`, `Inv=0`)** | **`-88.5%` (`8.7×` fewer)** |
| | `MainThread` avg / max (`ms`) | `1.40 / 11.08` | **`1.25 / 2.05`** | **`-11%`** avg, **`-81%`** max |
| | `GC/Frame` avg (`B`) / `GC.Collect` | `30,871` / `1 (4.95 ms)` | **`17,172`** / **`0 (0.00 ms)`** | **`-44%` GC**, **`0` spikes** |
| **F. `ChasePlayer` + `Navigation2DWindow` (Forced per-frame `Repaint`)** | `MainThread` avg / p95 (`ms`) | `2.30 / 2.83` | **`1.82 / 2.17`** | **`-21%`** avg, **`-23%`** p95 |
| | `GC/Frame` avg (`B`) / `PathCalc` | `46,798` / `294` | **`30,886`** / **`35` (`Inv=0`)** | **`-34%` GC**, **`-88.1%` A\*** |
| **F2. `ChasePlayer` + `Navigation2DWindow` (Normal `0.15 s` throttle)** | `MainThread` avg / p95 (`ms`) | `2.30 / 2.83` | **`1.28 / 1.48`** | **`-44%`** (`~0 ms` overhead) |
| | `GC/Frame` avg (`B`) / `PathCalc` | `46,798` / `294` | **`17,164`** / **`40` (`Inv=0`)** | **`-63%` GC** (`~0 B` overhead) |
| **G. `ChasePlayer` + `GameView.vSyncEnabled = True` (`165 Hz`)** | `MainThread` avg / p95 / max (`ms`) | *(uncapped ~700 FPS)* | **`6.06 / 6.58 / 7.21`** | Razor-flat `165 Hz` pacing |
| | `GC.Collect` / `PathCalc` / `CamJitter` | `1–2 spikes` / `305–370` | **`0 (0.00 ms)`** / **`40` (`Inv=0`)** / **`0`** | **`0` GC spikes**, **`<= 40` A\*** |

- **Per-Agent `PathCalc` Breakdown (`Scenario D` / `G` on `9c5297b`):**
  - `Scenario D`: `NPC_WallCeilingCrawler = 10/10`, `NPC_HeavyBrute = 10/5`, `NPC_GroundWalker = 10/5`, `NPC_AgileJumper = 5/1` (`total = 35`, `Inv = 0`).
  - `Scenario G`: `NPC_WallCeilingCrawler = 10/10`, `NPC_HeavyBrute = 10/5`, `NPC_GroundWalker = 10/5`, `NPC_AgileJumper = 10/4` (`total = 40`, `Inv = 0`).
  - Every agent strictly obeys `MinRepathIntervalSeconds = 0.25 s` (`<= 10` queries in `2.50 s`).
- **Editor Playtest Note on VSync:** `QualitySettings.vSyncCount = 1` applies automatically in standalone player builds; in Unity Editor PlayMode, the `GameView` window maintains an independent per-window `VSync` toggle (`GameView.vSyncEnabled`) which defaults to `False` until toggled on in the GameView toolbar (as verified in Scenario G above).

### 5.4 Automated Regression Suite & CI Audits (`#57` Final Gate)

- **New Automated Tests Added in `#57`:**
  1. `RepathScheduler_AfterFailedPlanWithNoValidPath_StrictlyEnforcesMinRepathIntervalAndHonorsForceRepath` (`Tests/EditMode/Traversal/SurfacePathFollowerAndRepathTests.cs`)
  2. `RepathScheduler_RequestDebouncedRepath_EnforcesIntervalAndSurvivesStationaryDestinationRequests` (`Tests/EditMode/Traversal/SurfacePathFollowerAndRepathTests.cs`)
  3. `InteractiveShowcaseScene_AllSpriteRenderers_UseValidUnlitMaterialWithoutSpriteLitShader` (`Tests/EditMode/Traversal/ShowcaseArtPackAndSceneAuditTests.cs`)
  4. `Golden08_UnreachableAgent_WaitingForUnblockDuringBridgeChurn_ObeysDebounceWithoutInvalidationStorm` (`Tests/PlayMode/DynamicWorldPlayModeTests.cs`)
- **Unity `6000.3.10f1` Full Test Suites:**
  - `PlatformNavigation2D.Tests.EditMode`: **`109/109` PASS** (`0` failed, `0` skipped, `11.40 s`)
  - `PlatformNavigation2D.Tests.PlayMode`: **`25/25` PASS** (`0` failed, `0` skipped, `23.35 s`)
  - **Combined Total:** **`134/134` PASS**, `read_console`: **`0` errors, `0` warnings**.
- **CI & Hygiene Audits:**
  - `python .github/scripts/verify_package.py`: **PASSED (`0` errors)** (`198` `.cs` files, `201` `.meta` / unique GUIDs, `16` synced `Samples~` files, `48` PNGs).
  - `crew scan-secrets`: **PASSED (`0` findings, `841` files)**.

