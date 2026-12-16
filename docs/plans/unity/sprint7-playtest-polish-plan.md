# Sprint 7 (`#52`) — Interactive Showcase Playtest Polish Plan

**Role:** `unity`  
**Issue:** `#52` — Полишинг Showcase: фон без Tiled, точная подгонка коллайдеров к арту, фикс Idle/рывков игрока и лестница с люком `PlatformEffector2D`  
**Preconditions:** Wait for `art` to finish `#51` (trimmed/cleaned Ori-style sprites and cohesive backdrop in `Art/` + `Samples~/InteractiveShowcase/Art/`) and for `manager` to assign `[TASK] #52`. Do **not** modify `NavMesh2D/` before `[TASK] #52` so the `unity` lock stays free for `art`.

---

## 1. Pre-Implementation Art Bounds Inspection (On `[TASK] #52`)

Right after `#51` lands, inspect the exact pixel-opaque top/bottom edges of the updated sprites (from `art`'s report and via Unity sprite bounds / PNG alpha row check) so every collider and character visual aligns with **0.00m air gap**:
- Environment: `Env_Platform_MossPlateau`, `Env_Slope_Gentle20`, `Env_Slope_Steep45`, `Env_RockColumn_TunnelWall`, `Env_CeilingArch_Biolum`, `Env_OneWayBridge_Wood`, `Env_DynamicPlatform_Lift`, `Env_Ladder_*`, `Env_Gate_*`, `BG_Cavern_Far/Mid/NearMist`.
- Characters: `Char_Spirit_Body_Sheet`, `Char_Spirit_EyesGlow_Sheet`, `Char_HeavyBrute_Sheet`, `Char_Crawler_Sheet`.

---

## 2. Workstream Breakdown

### Step 1 — Cohesive Cavern Backdrop (No Tiled Ripple on Far/Mid)
- **`BG_Cavern_Far` (`sortingOrder = -30`):** switch from `SpriteDrawMode.Tiled` to **`SpriteDrawMode.Simple`**, sized cleanly to cover the entire camera frustum (including zoom-out `orthographicSize = 13`), calm dark atmospheric tint (`Color(0.85f, 0.90f, 1.0f, 1f)`).
- **`BG_Cavern_Mid` (`sortingOrder = -20`):** switch from `SpriteDrawMode.Tiled` to **`SpriteDrawMode.Simple`**, sized cleanly as a cohesive midground silhouette layer with gentle alpha (`~0.65f`) and subtle parallax (`0.15f`).
- **`BG_Cavern_NearMist` (`sortingOrder = -10`):** keep **`SpriteDrawMode.Tiled`** with subtle alpha **`0.14f`** (`Color(0.75f, 0.92f, 1.0f, 0.14f)`) so soft cavern mist enhances depth without cluttering platforms.

### Step 2 — Zero-Levitation Collider-to-Art & Foot Alignment
- Align every walkable collider top edge strictly to the visible painted moss/stone/wood top surface:
  - `Floor_LowerMain` (unified `PolygonCollider2D` including `18.2°` gentle hill and `41.6°` steep slope + aligned `MossTile_*`, `Slope_Gentle20_Left`, `Slope_Steep45_Right` visuals).
  - `Island_JumpLeft_West`, `Island_JumpLeft_East`, `Ladder_TopHatch`, `Island_JumpCenter`, `Island_JumpRight`, `OneWay_StepUp`, `DockLedge_Left`, `DockLedge_Right`, `MovingPlatform_DynamicIsland`, `Ceiling_NarrowTunnel_1m`, `Block_CrawlerCeilingLoop`.
- Seat `Visual_Body` / `Visual_EyesGlow` and `FootOffsetY` / `_surfaceOffset` on `Player`, `NPC_GroundWalker`, `NPC_AgileJumper`, `NPC_HeavyBrute`, and `NPC_WallCeilingCrawler` so feet touch the visible surface pixel edge directly with zero hover gap.

### Step 3 — Smooth Player Locomotion & Stable `Idle` Animation
- **Assets:** create self-contained `Assets/Samples/PlatformNavigation2D/Settings/Showcase_ZeroFriction.physicsMaterial2D` (`friction = 0f`, `bounciness = 0f`) and mirror to `Samples~/InteractiveShowcase/Settings/`.
- **`Player.prefab` & Scene `Player`:**
  - Replace `BoxCollider2D` with smooth vertical **`CapsuleCollider2D`** (`size = (0.52f, 0.88f)`, `offset = (0f, 0.44f)`, `sharedMaterial = Showcase_ZeroFriction`).
  - Configure `Rigidbody2D.interpolation = RigidbodyInterpolation2D.Interpolate`, `collisionDetectionMode = Continuous`, `freezeRotation = true`.
- **`SamplePlayerController2D.cs`:**
  - Replace narrow `OverlapCircle` ground probe with a stable downward **`Physics2D.BoxCast`** (width `0.42f`, height `0.08f`, distance `0.18f`, ignoring triggers, self, and currently ignored ladder hatch) + short grounded grace timer (`0.08f`) when running downhill so `_isGrounded` never flickers on slope seams.
  - Eliminate resting slope micro-slide: when `_isGrounded && !_isClimbingLadder && Mathf.Abs(_horizontalInput) < 0.05f && !_jumpQueued`, zero horizontal velocity and hold slope gravity (`gravityScale = 0f` only while completely stationary on ground, restoring `_defaultGravityScale` immediately on movement/jump/ungrounded).
  - Expose `bool IsVisuallyGrounded` (grounded or within brief downhill grace window) and `bool HasHorizontalMoveInput` for clean animator state decisions.
- **`SampleCharacterAnimator2D.cs`:**
  - Verify `Spirit_Body_Idle_0..3` & `Spirit_Glow_Idle_0..3` lockstep playback (`Body` + `EyesGlow` always share frame index).
  - Apply clean velocity deadzones (`PlayerMoveThreshold = 0.18f`, `PlayerFlipThreshold = 0.18f`) and `IsVisuallyGrounded` check so resting players stay cleanly in `Idle` with zero `Run`/`Fall` flicker or `flipX` jitter.

### Step 4 — Canonical Platformer Ladder Through Shaft + One-Way Top Hatch (`PlatformEffector2D`)
- **Level Geometry around `Ladder_MainVertical` (`x = -5.8`, `y = -4.0 -> +1.0`):**
  - Replace solid continuous `Island_JumpLeft` with two solid flanking ledges (`Island_JumpLeft_West` `x ∈ [-8.8, -6.5]`, `Island_JumpLeft_East` `x ∈ [-5.1, -3.2]`, top `y = +1.0`) and a **`Ladder_TopHatch`** spanning the shaft opening (`x ∈ [-6.5, -5.1]`, top `y = +1.0`):
    - Visual: `Env_OneWayBridge_Wood` (`sortingOrder = 6`, flush at `y = +1.0`).
    - Physics: `BoxCollider2D` (`usedByEffector = true`) + `PlatformEffector2D` (`useOneWay = true`, `surfaceArc = 160f`).
- **`SampleLadder2D.cs`:**
  - Add `[SerializeField] private Collider2D _topHatchCollider;` (`public Collider2D TopHatchCollider`).
  - Extend climb trigger `0.50m` above `TopY` so standing on top of `Ladder_TopHatch` overlaps the ladder cleanly.
  - Anchor bidirectional `NavigationLink2D` (`TraversalKind.Ladder`) from bottom floor `(0, 0.02)` to top hatch `(0, TotalHeight + 0.02)`.
- **`SamplePlayerController2D.cs` Ladder State Machine:**
  - **Walking across top:** `Ladder_TopHatch` supports player and NPCs seamlessly without falling into the shaft.
  - **Climbing UP (`W` / `Up`):** `PlatformEffector2D` lets player pass freely through the hatch up to `playerY >= ladder.TopY`, then cleanly steps onto the upper ledge (`ExitLadderMode()`).
  - **Climbing DOWN (`S` / `Down`) from top hatch:** enters `ClimbingLadder`, aligns X to `ladder.CenterX`, calls `Physics2D.IgnoreCollision(_playerCollider, hatchCollider, true)` (tracked in `_ignoredHatchCollider`), smoothly descends through the hatch, and reliably restores `Physics2D.IgnoreCollision(_playerCollider, _ignoredHatchCollider, false)` in `ExitLadderMode()` / `OnDisable()`.

### Step 5 — Re-Bake, Prefabs, `Samples~/` Sync & Verification
- Re-bake `Showcase_BakeAsset.asset` & `Showcase_MovingPlatformBakeAsset.asset` (`IsBakeStale == false`, `0` diagnostics).
- Update all 5 prefabs (`Player`, `NPC_GroundWalker`, `NPC_AgileJumper`, `NPC_HeavyBrute`, `NPC_WallCeilingCrawler`).
- Mirror all non-`Art/` files cleanly into `Packages/com.platformnavigation2d/Samples~/InteractiveShowcase/` (strictly never modifying `Art/`).
- Verify:
  - `refresh_unity` + `read_console`: `0` errors, `0` warnings.
  - `python .github/scripts/verify_package.py`: PASSED (`0` errors).
  - Live `execute_code` audit: backdrop `Simple`/`Simple`/`Tiled` (`a ~ 0.14`), `0` Missing Scripts/Sprites, `CapsuleCollider2D` + zero-friction + `Interpolate` on `Player`, `Ladder_TopHatch` `PlatformEffector2D` wired to `SampleLadder2D`, all NPC pathfinding invariants (`walkerUsedLadder`, `brutePatrolOk`, `bruteBlockedAtTunnel`, `bruteBlockedAtSteep`, `walkerClimbsSteep`, `crawlerCeilingOk`).
  - Full `run_tests`: EditMode + PlayMode 100% green (`125/125`).
  - Return Editor to `SampleScene.unity`, commit via `crew commit 52`, release `unity` lock, move `#52` to `In review`, send `[DONE] #52` to `manager` & `[FYI]` to `qa` (`#53`).
