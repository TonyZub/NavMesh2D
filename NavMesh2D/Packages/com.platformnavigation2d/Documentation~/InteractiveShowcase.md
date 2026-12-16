# Interactive Showcase — Platform Navigation 2D

The **Interactive Showcase** (`Samples~/InteractiveShowcase`) is a self-contained, playable 2D platformer demo built exclusively on the **public API** of `com.platformnavigation2d` inside an isolated assembly (`PlatformNavigation2D.Samples`).

---

## 1. Importing & Opening the Demo

### From Unity Package Manager (Consumer Projects)
1. Open **Window → Package Manager** and select **Platform Navigation 2D**.
2. Expand the **Samples** tab and click **Import** next to **Interactive Showcase**.
3. Open `Assets/Samples/Platform Navigation 2D/0.1.0-preview.1/Interactive Showcase/Scenes/InteractiveShowcase.unity` and press **Play**.

### Inside the Development Repository
- Open `NavMesh2D/Assets/Samples/PlatformNavigation2D/Scenes/InteractiveShowcase.unity` directly and press **Play**.

---

## 2. Controls & HUD

All controls work via keyboard (`Input System` and legacy `Input` fallback) or via the clickable on-screen HUD (`SampleShowcaseHud`), which also displays live status for the dynamic platform dock and all four NPCs:

| Input | Action | What It Demonstrates |
|---|---|---|
| **`A` / `D`** (or Left/Right) | Move player horizontally | Moving dynamic target with debounced `NavigationAgent2D.SetDestination` (`RepathScheduler`). |
| **`Space`** (`S` fast-fall) | Jump / fast-fall | Multi-elevation target tracking across platforms. |
| **`E`** (or HUD `Link: ON/OFF`) | Toggle Jump Bridge `NavigationLink2D` | $O(1)$ runtime `LinkEnabled` toggling (`0 B` GC, no rebake), `PathInvalidated`, and automatic replanning. |
| **`F`** (or HUD `Door: CLOSED/OPEN`) | Toggle Gate Door `NavigationObstacle2D` | `0 B GC` dynamic obstacle edge blocking/unblocking via `SampleDoorController2D`, selective `PathInvalidated`, and live detouring. |
| **`Tab`** (or HUD `Patrol / Chase`) | Switch NPC AI between `Patrol` and `ChasePlayer` | Live goal switching across 4 distinct agent profiles. |
| **`V`** (or HUD `Paths: ON/OFF`) | Toggle runtime path visualization | Live path polylines (`SampleRuntimePathVisualizer2D`) showing route differences between archetypes and dynamic detours. |

---

## 3. Four NPC Archetypes & Dynamic World Elements

The showcase level combines slopes, a `1.0`-tall narrow tunnel with a wide `3.0`-tall alternate route, elevated gaps with `Jump` and one-way `Drop` links, a closed wall/ceiling loop, an interactive gate door, and a moving platform shuttle:

| NPC Prefab | Agent Preset | Adapter | Highlighted Capabilities |
|---|---|---|---|
| `NPC_GroundWalker` | `Showcase_Agent_GroundWalker` (`Radius 0.30`, `Height 0.85`, `45°` slope, no `Jump`) | `KinematicSurfaceAdapter2D` (no `Rigidbody2D`) | Walks slopes and passes cleanly through the `1.0`-tall narrow tunnel; uses `Drop` links and dynamic bridges without jumping. |
| `NPC_AgileJumper` | `Showcase_Agent_AgileJumper` (`Radius 0.25`, `Height 0.80`, `50°` slope, `Jump \| Drop`) | `SamplePhysicsJumpAdapter2D` | Traverses `Jump` and one-way `Drop` `NavigationLink2D`s; immediately replans when the bridge link (`E`) or gate door (`F`) toggles. |
| `NPC_HeavyBrute` | `Showcase_Agent_HeavyBrute` (`Radius 0.55`, `Height 1.80`, `30°` slope, no `Jump`) | `KinematicSurfaceAdapter2D` (no `Rigidbody2D`) | Rejected by geometric clearance inside the `1.0`-tall tunnel (`1.80 > 1.0`) and routes around via the wide corridor. |
| `NPC_WallCeilingCrawler` | `Showcase_Agent_WallCeilingCrawler` (`Radius 0.30`, `Height 0.70`, `FullSurfaceWrap` `0°..180°`) | `SampleCrawlerMovementAdapter2D` | Walks continuously across floors (`0°`), vertical walls (`90°`), and inverted ceilings (`180°`) using normal-aligned gravity compensation. |

### Interactive Dynamic World Elements (M4)
- **Interactive Gate Door (`SampleDoorController2D` + `NavigationObstacle2D`):** Press **`F`** (or click **`Door: CLOSED / OPEN`** in the HUD) to block or unblock the main passage in $O(1)$ with `0 B GC`. Only agents whose remaining route crosses the door receive `PathInvalidated` and automatically reroute via the alternate path.
- **Moving Platform Shuttle (`SampleMovingPlatform2D` + `SurfaceMobility.DynamicIsland`):** Uses its own locally baked `Showcase_MovingPlatformBakeAsset.asset` and cycles deterministically between `Left Dock` and `Right Dock` with dwell pauses (shown live in the HUD as `Dynamic Platform: Left Dock / Transit / Right Dock`). When docked, `DynamicBridgeBuilder` connects inter-island bridges automatically without full world rebaking.

---

## 4. Architectural Isolation

- `PlatformNavigation2D.Samples.asmdef` references only `PlatformNavigation2D.Core` and `PlatformNavigation2D.Unity` (with zero `InternalsVisibleTo`).
- The library (`Core`, `Unity`, `Editor`) has zero knowledge of `SamplePlayerController2D`, `SampleNpcBrain2D`, `SampleDoorController2D`, `SampleMovingPlatform2D`, or any showcase scene asset.
- Every script in the showcase follows the repository's `CodingStandards.md` (clean `Update` orchestration, zero-GC steady-state design, and explicit controller adapters).
