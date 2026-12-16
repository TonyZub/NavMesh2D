# Sprint 6 (`#49`) — Interactive Showcase Ori-Inspired Art Integration & New UX Plan

**Role:** `unity`  
**Spec:** [ShowcaseArtAndUxSpec.md](../../architecture/ShowcaseArtAndUxSpec.md) (Section 4)  
**Preconditions:** Wait for `art` to complete `#47` (4 character sprite sheets in `Art/Characters/`) and `#48` (20 environment/UI sprites in `Art/Environment/` & `Art/UI/`), and for `manager` to assign `[TASK] #49`. Do **not** modify `NavMesh2D/` before `[TASK] #49` so the `unity` editor lock remains free for `art`.

---

## 1. Assembly Definition Update (`PlatformNavigation2D.Samples.asmdef`)

- Add `"UnityEngine.UI"` **only** to `NavMesh2D/Assets/Samples/PlatformNavigation2D/PlatformNavigation2D.Samples.asmdef` (and mirror identically to `NavMesh2D/Packages/com.platformnavigation2d/Samples~/InteractiveShowcase/PlatformNavigation2D.Samples.asmdef`).
- Use built-in `UnityEngine.UI.Text` + `Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf")` so importing `Samples~/InteractiveShowcase` into any clean Unity 6 project works immediately without TMP Essential Resources.
- Keep `PlatformNavigation2D.Core`, `PlatformNavigation2D.Unity`, and `PlatformNavigation2D.Editor` completely free of `UnityEngine.UI` references.

---

## 2. New & Updated Sample Scripts (`Assets/Samples/PlatformNavigation2D/Scripts/`)

All scripts follow `CodingStandards.md` (3-line header, XML docs on public symbols, classic block `namespace`, `<= 120` chars/line, `UTF-8` no BOM, `LF`, thin `Update` orchestrators, `0 B GC/frame` in navigation core & animators).

### 2.1. Modular Ladder & `TraversalKind.Ladder`
1. **`Scripts/World/SampleLadder2D.cs` (`PlatformNavigation2D.Samples.World`):**
   - Serialized `int _middleSectionCount` (`>= 1`, default `3`), sprite references (`Env_Ladder_Bottom`, `Env_Ladder_Middle`, `Env_Ladder_Top`), `float _sectionHeight = 1.0f`.
   - Builds/updates visual child sprites cleanly (`sortingOrder = 8`), aligns a bidirectional `NavigationLink2D` (`TraversalKind.Ladder`, `IsBidirectional = true`, `RequiredCapabilities = TraversalCapabilities.Ladder`) from bottom floor anchor to top ledge anchor, and sizes a trigger `BoxCollider2D` (`isTrigger = true`, automatically ignored by `GeometryExtractor2D` per ADR-001) for player climbing.
   - Public properties: `BottomY`, `TopY`, `CenterX`, `Link`, `RebuildVisuals()`.
2. **`Scripts/Adapters/SamplePhysicsJumpAdapter2D.cs`:**
   - Add explicit `TraversalKind.Ladder` branch in `BeginTraversal`, `ComputeDuration`, `EvaluateArc`, `TickTraversal`, and `CancelTraversal` (smooth vertical climb at `_climbSpeed = 3.5f`, safely disabling/restoring `Rigidbody2D.gravityScale` if a `Rigidbody2D` is attached).
3. **`Scripts/Player/SamplePlayerController2D.cs`:**
   - Track overlapping `SampleLadder2D` triggers (`OnTriggerEnter2D` / `OnTriggerExit2D`).
   - Expose `bool IsClimbingLadder`, `Vector2 CurrentVelocity`, `bool FacingRight`.
   - Pressing `W`/`S` (or `Up`/`Down`) inside a ladder trigger enters ladder climb (`gravityScale = 0`, vertical speed `4.0 m/s`, gentle X alignment to `ladder.CenterX`); `Space` dismounts with a jump; exiting top/bottom restores normal physics.
   - Add **`C`** hotkey (Input System + Legacy fallback) to toggle camera mode on `SampleShowcaseCamera2D`, and update **`Tab`** to cycle `Patrol -> ChasePlayer -> MoveToBeacon`.

### 2.2. Right-Click Target Beacon (`Click-to-Move`)
1. **`Scripts/AI/SampleNpcBrain2D.cs`:**
   - Extend `SampleNpcMode` enum: `Patrol = 0`, `ChasePlayer = 1`, `MoveToBeacon = 2`.
   - Add optional `SampleTargetBeacon2D _targetBeacon` reference; in `MoveToBeacon`, steer `_agent.SetDestination(_targetBeacon.TargetPosition)`.
   - Expose current semantic state helper for `SampleNpcWorldBadge2D` (zero-GC enum/string lookup).
2. **`Scripts/World/SampleTargetBeacon2D.cs` (`PlatformNavigation2D.Samples.World`):**
   - Listens for Right-Click (`Mouse.current.rightButton.wasPressedThisFrame` / `Input.GetMouseButtonDown(1)`) or arena Left-Click outside uGUI (`EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()`), placing the beacon cleanly without conflicting with HUD buttons.
   - Converts pointer to 2D world point via active `Camera`, optionally snaps visual marker to nearest walkable surface via `NavigationWorld2D.TrySamplePosition(..., maxDistance: 3.0f, out SurfaceSample2D hit)` while keeping target valid.
   - Gently bobs & pulses `FX_TargetBeacon.png` (`sortingOrder = 15`, `0 B GC`) and switches all bound `SampleNpcBrain2D` instances to `SampleNpcMode.MoveToBeacon`.
   - Public `PlaceBeacon(Vector2 worldPos)` (also used when cycling to `MoveToBeacon` via `Tab` if no beacon was placed yet, or from PlayMode tests).

### 2.3. Frame-by-Frame Character Animation (`0 B GC/frame`)
- **`Scripts/Visuals/SampleCharacterAnimator2D.cs` (`PlatformNavigation2D.Samples.Visuals`):**
  - Lightweight code-driven sprite animator (no `AnimatorController` overhead):
    - Holds `Sprite[]` arrays for `Idle`, `Run`, `Jump`, `Fall`, `ClimbLadder` + optional parallel `Sprite[]` arrays for `EyesGlow` child `SpriteRenderer` (`sortingOrder + 1`, `#FFFFFF` un-tinted).
    - Reads state from `NavigationAgent2D` (`CurrentTraversal`, velocity delta) or `SamplePlayerController2D` (`IsGrounded`, `IsClimbingLadder`, velocity) and swaps `Body` + `EyesGlow` sprites in lockstep (`0 B GC`).
    - Handles `flipX` along local tangent (including inverted `WallCeilingCrawler` on `180°` ceilings).

### 2.4. Horizontal World-Space NPC Badges
- **`Scripts/UI/SampleNpcWorldBadge2D.cs` (`PlatformNavigation2D.Samples.UI`):**
  - World-Space uGUI `Canvas` (`scale = 0.01`, `sortingOrder = 35`) anchored at `transform.position + Vector3.up * _verticalOffset` (`+0.80f` spirits/crawler, `+1.35f` HeavyBrute).
  - In `LateUpdate`: pins `rotation = Quaternion.identity` and world offset `(0, _verticalOffset)` so `WallCeilingCrawler` badges stay upright and horizontal on `90°` walls and `180°` ceilings!
  - Uses `UI_BadgeFrame_9Slice.png` + two `UnityEngine.UI.Text` labels (`LegacyRuntime.ttf`): archetype name in accent color + semantic action (`Walk`, `Step`, `Jump`, `Drop`, `Ladder`, `Wall 90°`, `Ceiling 180°`, `Blocked / Reroute`, `Idle`), updating text only on state change (throttled `>= 0.15s`).

### 2.5. Modern uGUI Canvas HUD & Dual-Mode Camera with Parallax
1. **`Scripts/UI/SampleShowcaseHud.cs` (`PlatformNavigation2D.Samples.UI`):**
   - Replaces `OnGUI` with a clean Screen-Space Overlay uGUI `Canvas` (`CanvasScaler` `1920x1080`, `match = 0.5`, `UI_BadgeFrame_9Slice.png`, `LegacyRuntime.ttf`, `EventSystem` with Input System / Standalone module).
   - Top-left compact panel: title, interactive buttons **`Mode (Tab)`**, **`Bridge Link [E]`**, **`Gate [F]`**, **`Camera [C]`**, **`Paths [V]`**, moving platform dock label, and live status rows for all 4 NPC archetypes.
   - Bottom compact controls hint bar per spec §4.6.
   - Preserves backwards-compatible `Configure(...)` signature for `InteractiveShowcasePlayModeTests`.
2. **`Scripts/Visuals/SampleShowcaseCamera2D.cs` (`PlatformNavigation2D.Samples.Visuals`):**
   - `ShowcaseCameraMode { FullArena = 0, FollowPlayer = 1 }` (default `FullArena`, `orthographicSize = 9.2f`; `FollowPlayer` uses `Vector3.SmoothDamp`, `orthographicSize = 5.8f`, clamped to cavern bounds).
   - Mouse scroll zoom (`[4.5f, 13.0f]`) in both modes.
   - Lightweight 0 B GC parallax shifting `BG_Cavern_Mid` (`0.20f`) and `BG_Cavern_NearMist` (`0.35f`).

### 2.6. Art-Aware Door & Link Pad Visuals
- Update **`SampleDoorController2D.cs`** to swap `Env_Gate_Closed` / `Env_Gate_Open` sprites when assigned (falling back gracefully to tint if unassigned).
- Add lightweight **`SampleLinkPadVisual2D.cs`** (or helper) swapping `Env_LinkPad_Active` / `Env_LinkPad_Disabled` when `NavigationLink2D.LinkEnabled` toggles (`E`).

---

## 3. Scene Redesign (`InteractiveShowcase.unity`), Presets, Prefabs & Sync

1. **Agent Profile Capabilities (`Assets/Samples/PlatformNavigation2D/Settings/Showcase_Agent_*.asset`):**
   - `Showcase_Agent_GroundWalker`: `Drop | Ladder | Teleport` (`42`)
   - `Showcase_Agent_AgileJumper`: `Jump | Drop | Ladder | Teleport` (`43`)
   - `Showcase_Agent_HeavyBrute`: `Drop | Teleport` (`34`)
   - `Showcase_Agent_WallCeilingCrawler`: `Drop | Climb | Teleport` (`38`)
2. **Organic Arena Geometry (`InteractiveShowcase.unity`):**
   - Replace flat solid rectangles with Ori-inspired organic platforms (`Env_Platform_MossPlateau`, `Env_Slope_Gentle20`, `Env_Slope_Steep45`, `Env_RockColumn_TunnelWall` forming `1.0m` narrow tunnel & `3.0m` wide bypass, `Env_CeilingArch_Biolum` for `180°` crawler ceiling, `Env_OneWayBridge_Wood` with `PlatformEffector2D`, `Env_DynamicPlatform_Lift` + `Env_DockPylon`s, `SampleLadder2D` with `TraversalKind.Ladder`, `Door_LowerGate` with `Env_Gate_Closed`/`Open`, `LinkPad` crystals, 3-layer parallax cavern background `BG_Cavern_Far/Mid/NearMist`).
   - Fit clean 12–24 vertex `PolygonCollider2D` shapes matching the bioluminescent edges so `Showcase_BakeAsset.asset` bakes with **0 diagnostics** and `IsBakeStale == false`.
   - Wire all 4 animated character prefabs (`Char_Spirit_Body_Sheet` + `EyesGlow` for Player/Walker/Jumper, `Char_HeavyBrute_Sheet`, `Char_Crawler_Sheet`) + `SampleNpcWorldBadge2D` + `SampleTargetBeacon2D` + uGUI `SampleShowcaseHud` + `SampleShowcaseCamera2D`.
   - Keep canonical GameObject names (`Player`, `NPC_GroundWalker`, `NPC_AgileJumper`, `NPC_HeavyBrute`, `NPC_WallCeilingCrawler`, `NavigationWorld`, `NavigationSurfaceRoot`, `Door_LowerGate`, `MovingPlatform_DynamicIsland`, `Link_Jump_LeftToCenter_Toggleable`) intact so existing tests keep working seamlessly.
3. **Sync to UPM Sample (excluding `Art/`, which is owned by `art`):**
   - Mirror all non-`Art/` files (`Scripts/`, `Scenes/`, `Prefabs/`, `Settings/`, `PlatformNavigation2D.Samples.asmdef`, `NavigationSamplesInfo.cs` + `.meta`) from `Assets/Samples/PlatformNavigation2D/` -> `Packages/com.platformnavigation2d/Samples~/InteractiveShowcase/` 1:1 (preserving `.meta` GUIDs and never modifying `Art/`), and verify `python .github/scripts/verify_package.py` passes with 0 errors.

---

## 4. Verification Checklist (On `#49`)

- `refresh_unity` + `read_console`: `0` errors, `0` warnings, `0` Missing Sprite/Script refs.
- `python .github/scripts/verify_package.py`: PASSED (`0` errors, `Samples~` 1:1 synced).
- Live PlayMode check in `InteractiveShowcase.unity`:
  - `Showcase_BakeAsset.asset` & `Showcase_MovingPlatformBakeAsset.asset`: `HasValidBake == true`, `IsBakeStale == false`, `DiagnosticCount == 0`.
  - All 4 NPCs navigate & move (`GroundWalker` & `AgileJumper` use `TraversalKind.Ladder`, `HeavyBrute` avoids `1.0m` tunnel & ladder, `WallCeilingCrawler` traverses `180°` arch).
  - `SampleTargetBeacon2D.PlaceBeacon(...)` switches all 4 NPCs to `MoveToBeacon`; badges stay horizontal (`rotation == identity`); `Door` (`F`), `Link` (`E`), `Camera` (`C`), `MovingPlatform` all work cleanly.
- Full EditMode + PlayMode test suite (`run_tests`): 100% green (`0` failed).
- Return Editor to `SampleScene.unity`, release `unity` lock, commit via `crew commit 49`, move `#49` to `In review`, send `[DONE] #49` to `manager` and `[FYI]` to `qa` (`#50`).
