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

All controls work via keyboard (`Input System` and legacy `Input` fallback) or via the clickable on-screen HUD (`SampleShowcaseHud`):

| Input | Action | What It Demonstrates |
|---|---|---|
| **`A` / `D`** (or Left/Right) | Move player horizontally | Moving dynamic target with debounced `NavigationAgent2D.SetDestination` (`RepathScheduler`). |
| **`Space`** (`S` fast-fall) | Jump / fast-fall | Multi-elevation target tracking across platforms. |
| **`E`** (or HUD button) | Toggle Jump Bridge `NavigationLink2D` | $O(1)$ runtime `LinkEnabled` toggling (`0 B` GC, no rebake), `PathInvalidated`, and automatic replanning. |
| **`Tab`** (or HUD button) | Switch NPC AI between `Patrol` and `ChasePlayer` | Live goal switching across 4 distinct agent profiles. |
| **`V`** (or HUD button) | Toggle runtime path visualization | Live path polylines (`SampleRuntimePathVisualizer2D`) showing route differences between archetypes. |

---

## 3. Four NPC Archetypes on One Level

The showcase level combines slopes, a `1.0`-tall narrow tunnel with a wide `3.0`-tall alternate route, elevated gaps with `Jump` and one-way `Drop` links, and a closed wall/ceiling loop:

| NPC Prefab | Agent Preset | Adapter | Highlighted Capabilities |
|---|---|---|---|
| `NPC_GroundWalker` | `Showcase_Agent_GroundWalker` (`Radius 0.30`, `Height 0.85`, `45°` slope, no `Jump`) | `KinematicSurfaceAdapter2D` (no `Rigidbody2D`) | Walks slopes and passes cleanly through the `1.0`-tall narrow tunnel; uses `Drop` links without jumping. |
| `NPC_AgileJumper` | `Showcase_Agent_AgileJumper` (`Radius 0.25`, `Height 0.80`, `50°` slope, `Jump \| Drop`) | `SamplePhysicsJumpAdapter2D` | Traverses `Jump` and one-way `Drop` `NavigationLink2D`s; immediately replans when the bridge link is disabled (`E`). |
| `NPC_HeavyBrute` | `Showcase_Agent_HeavyBrute` (`Radius 0.55`, `Height 1.80`, `30°` slope, no `Jump`) | `KinematicSurfaceAdapter2D` (no `Rigidbody2D`) | Rejected by geometric clearance inside the `1.0`-tall tunnel (`1.80 > 1.0`) and routes around via the wide corridor. |
| `NPC_WallCeilingCrawler` | `Showcase_Agent_WallCeilingCrawler` (`Radius 0.30`, `Height 0.70`, `FullSurfaceWrap` `0°..180°`) | `SampleCrawlerMovementAdapter2D` | Walks continuously across floors (`0°`), vertical walls (`90°`), and inverted ceilings (`180°`) using normal-aligned gravity compensation. |

---

## 4. Architectural Isolation

- `PlatformNavigation2D.Samples.asmdef` references only `PlatformNavigation2D.Core` and `PlatformNavigation2D.Unity` (with zero `InternalsVisibleTo`).
- The library (`Core`, `Unity`, `Editor`) has zero knowledge of `SamplePlayerController2D`, `SampleNpcBrain2D`, or any showcase scene asset.
- Every script in the showcase follows the repository's `CodingStandards.md` (clean `Update` orchestration, zero-GC steady-state design, and explicit controller adapters).
